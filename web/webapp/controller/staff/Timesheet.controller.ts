import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Input from "sap/m/Input";
import Button from "sap/m/Button";
import CheckBox from "sap/m/CheckBox";
import DatePicker from "sap/m/DatePicker";
import HBox from "sap/m/HBox";
import Label from "sap/m/Label";
import OverflowToolbar from "sap/m/OverflowToolbar";
import ResponsivePopover from "sap/m/ResponsivePopover";
import Text from "sap/m/Text";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import VBox from "sap/m/VBox";
import type Table from "sap/m/Table";
import SelectDialog from "sap/m/SelectDialog";
import StandardListItem from "sap/m/StandardListItem";
import JSONModel from "sap/ui/model/json/JSONModel";
import { get, post, put } from "../../util/api";
import { openForm } from "../../util/forms";
import type { RouteMatch } from "../../util/router";
import {
	copyToFollowingDays, copyUntilWeek, dayPayload, defaultCopyOptions, kindOptions, money, monthKey, parseAmount, recalc, sameAsPrevious, statusIcon, statusState, toRow,
	totals, type CopyOptions, type EditRow, type TimesheetHeader, type TimesheetResponse,
} from "../../util/timesheets";
import { downloadBlob } from "../../util/timesheetDialogs";

interface SiteOption { id: string; number: string | null; title: string; city: string | null; text: string }

const HEADER_NUMBERS = ["hourlyRate", "supplement", "pieceRate", "dailyHours", "vacationEntitlement", "vacationCarryOver", "vacationHours", "unpaidDays",
	"holidayHours", "sickPayHours", "otherPaidHours", "badWeatherHours", "badWeatherFactor", "christmasBonus", "advancePayment"] as const;

const num = (value: number | null | undefined, digits = 2) =>
	value === null || value === undefined ? "" : value.toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: digits });
const days = (value: number) => value.toLocaleString("de-DE", { maximumFractionDigits: 2 });

/**
 * Stundenzettel eines Mitarbeiters für einen Monat, aufgebaut wie die Excel: alle Tage vorbelegt, Wochenenden und Feiertage
 * gekennzeichnet, Eingabe per Tastatur wie in Excel. Büro bearbeitet alles, die Akkordpflege nur Akkord, Anzahl Arbeiter und m².
 * @namespace estrichone.controller.staff
 */
export default class Timesheet extends BaseController {
	private sheet: TimesheetResponse | null = null;
	private keys = (event: KeyboardEvent) => this.onKey(event);

	onInit(): void {
		this.local({
			s: null, heading: "", hint: "", rows: [], kinds: kindOptions, sites: [], h: {}, ph: {}, totals: {}, wages: [], year: {}, history: [], busy: false,
			dirty: false, editAll: false, editPiece: false, tab: "tage", statusState: "None", statusIcon: "", rateText: "", grossText: "", remainingText: "", lockText: "",
			advanceText: "", timeWageText: "", paidHoursText: "",
		});
		document.addEventListener("keydown", this.keys);
	}

	onExit(): void {
		document.removeEventListener("keydown", this.keys);
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const id = match.params.id;
		this.model().setProperty("/tab", "tage");
		await this.load(id);
		if (this.model().getProperty("/editAll") && !(this.model().getProperty("/sites") as SiteOption[]).length) {
			get<SiteOption[]>("timesheets/sites", { limit: 200 }).then((sites) => this.model().setProperty("/sites", sites)).catch(() => undefined);
		}
	}

	private async load(id: string): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			this.apply(await get<TimesheetResponse>(`timesheets/${id}`));
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	/** Antwort des Servers übernehmen (nach Laden, Speichern, Ablaufschritt). */
	private apply(s: TimesheetResponse): void {
		this.sheet = s;
		const m = this.model();
		const editAll = s.can.editAll;
		const editPiece = s.can.editAll || s.can.editPiecework;
		m.setProperty("/s", s);
		m.setProperty("/editAll", editAll);
		m.setProperty("/editPiece", editPiece);
		m.setProperty("/heading", `${s.employeeName}, ${s.monthTitle}`);
		m.setProperty("/statusState", statusState(s.status));
		m.setProperty("/statusIcon", statusIcon(s.status));
		m.setProperty("/hint", [s.personnelNumber ? `Personalnummer ${s.personnelNumber}` : "", s.statusText,
			s.closedAt ? `abgeschlossen am ${new Date(s.closedAt).toLocaleDateString("de-DE")}${s.closedByName ? ` von ${s.closedByName}` : ""}` : "",
			s.sentToAdvisorAt ? `an den Steuerberater gesendet am ${new Date(s.sentToAdvisorAt).toLocaleDateString("de-DE")}` : ""].filter(Boolean).join(", "));
		m.setProperty("/lockText", s.can.editPiecework && !s.can.editAll
			? "Akkordpflege: Sie können die Spalten Akkord, Anzahl Arbeiter und m² sowie den Akkordsatz bearbeiten. Danach „Akkord gepflegt, zurück an das Büro“."
			: s.status === "piecework" && !s.can.editPiecework
				? `Der Stundenzettel ist zur Akkordpflege bei ${s.pieceworkUserName ?? "der Akkordpflege"}. Zum Ändern holen Sie ihn zurück.`
				: s.status === "closed" ? "Der Stundenzettel ist abgeschlossen. Zum Ändern öffnen Sie ihn wieder (mit Grund)." : "");
		m.setProperty("/rateText", num(s.hourlyRateEffective));
		m.setProperty("/grossText", num(s.wages.gross));
		m.setProperty("/remainingText", days(s.yearSummary.vacationRemaining));
		m.setProperty("/advanceText", money(s.wages.advance));
		m.setProperty("/timeWageText", num(s.wages.timeWageHours));
		m.setProperty("/paidHoursText", num(s.wages.paidHours));
		const h: Record<string, string> = { notes: s.header.notes ?? "" };
		for (const key of HEADER_NUMBERS) h[key] = num(s.header[key]);
		m.setProperty("/h", h);
		const line = (key: string) => s.wages.lines.find((l) => l.key === key);
		const computed = (key: string, unit: string) => {
			const l = line(key);
			return l?.computed ? `aus den Tagen: ${num(l.quantity)} ${unit}` : `aus den Tagen`;
		};
		m.setProperty("/ph", {
			hourlyRate: `${num(s.hourlyRateEffective)} (${s.rateSource})`, supplement: num(s.supplementEffective), dailyHours: num(s.dailyHoursEffective),
			vacationEntitlement: days(s.yearSummary.entitlement), vacationCarryOver: days(s.yearSummary.carryOver),
			vacation: computed("vacation", "h"), unpaid: computed("unpaid", "Tage"), holiday: computed("holiday", "h"), sickPay: computed("sickPay", "h"),
			otherPaid: computed("otherPaid", "h"), badWeather: computed("badWeather", "h"),
		});
		m.setProperty("/wages", s.wages.lines.map((l) => ({
			...l, quantityText: l.quantity === null ? "" : l.quantityIsMoney ? money(l.quantity) : num(l.quantity), factorText: money(l.factor), amountText: money(l.amount),
		})));
		const y = s.yearSummary;
		const months = Array.from({ length: 6 }, (_, i) => ({
			m1: new Date(2000, i, 1).toLocaleDateString("de-DE", { month: "long" }), d1: String(y.mealDays[i] ?? 0),
			m2: new Date(2000, i + 6, 1).toLocaleDateString("de-DE", { month: "long" }), d2: String(y.mealDays[i + 6] ?? 0),
		}));
		m.setProperty("/year", {
			entitlement: `${days(y.entitlement)} Tage`, carryOver: `${days(y.carryOver)} Tage`, total: `${days(y.totalEntitlement)} Tage`,
			taken: `${days(y.vacationTaken)} Tage`, remaining: `${days(y.vacationRemaining)} Tage`,
			vacation: y.vacation.map((p) => ({ ...p, daysText: days(p.days), runningText: days(p.running) })),
			sick: y.sick.map((p) => ({ ...p, daysText: days(p.days), runningText: days(p.running) })), meals: months,
			sickCertified: y.sickCertifiedTotal ? `Insgesamt ${days(y.sickTotal)} Tage, davon mit AU ${days(y.sickCertifiedTotal)} Tage` : "",
		});
		m.setProperty("/history", s.history.map((e) => ({
			...e, meta: `${new Date(e.at).toLocaleString("de-DE", { dateStyle: "short", timeStyle: "short" })}, ${e.userName}`,
			icon: ({ handed_over: "sap-icon://forward", returned: "sap-icon://response", closed: "sap-icon://complete", reopened: "sap-icon://unlocked",
				sent: "sap-icon://email", recalled: "sap-icon://undo" } as Record<string, string>)[e.action] ?? "sap-icon://edit",
		})));
		m.setProperty("/rows", s.days.map((d) => recalc(toRow(d), s.hourlyRateEffective, s.supplementEffective, s.header.pieceRate)));
		this.updateTotals();
		m.setProperty("/dirty", false);
	}

	private rate(): { rate: number; supplement: number; pieceRate: number | null } {
		const h = this.model().getProperty("/h") as Record<string, string>;
		const s = this.sheet!;
		return {
			rate: parseAmount(h.hourlyRate) ?? s.hourlyRateEffective,
			supplement: parseAmount(h.supplement) ?? s.supplementEffective,
			pieceRate: parseAmount(h.pieceRate) ?? null,
		};
	}

	private updateTotals(): void {
		const m = this.model();
		const { rate, supplement } = this.rate();
		const t = totals(m.getProperty("/rows") as EditRow[], rate, supplement);
		m.setProperty("/totals", {
			durationText: t.durationText, hoursText: num(t.minutes / 60), pieceText: money(t.piece), areaText: num(t.area), wageText: money(t.wage),
			totalText: money(t.total), awayText: String(t.away),
		});
	}

	onCell(e: Event): void {
		const context = (e.getSource() as Control).getBindingContext("view");
		if (!context) return;
		const m = this.model();
		const { rate, supplement, pieceRate } = this.rate();
		m.setProperty(context.getPath(), recalc(context.getObject() as EditRow, rate, supplement, pieceRate));
		this.updateTotals();
		m.setProperty("/dirty", true);
	}

	onHeader(): void {
		const m = this.model();
		const { rate, supplement, pieceRate } = this.rate();
		m.setProperty("/rows", (m.getProperty("/rows") as EditRow[]).map((r) => recalc(r, rate, supplement, pieceRate)));
		this.updateTotals();
		m.setProperty("/dirty", true);
	}

	onDirty(): void {
		this.model().setProperty("/dirty", true);
	}

	/** Freitext in der Baustelle löst die Verknüpfung zur Bauakte. */
	onSiteTyped(e: Event): void {
		const context = (e.getSource() as Control).getBindingContext("view");
		if (context) this.model().setProperty(`${context.getPath()}/bauakteId`, null);
		this.model().setProperty("/dirty", true);
	}

	onSiteSelected(e: Event): void {
		const item = (e as unknown as { getParameter: (n: string) => { getKey: () => string; getText: () => string } | null }).getParameter("selectedItem");
		const context = (e.getSource() as Control).getBindingContext("view");
		if (!item || !context) return;
		this.model().setProperty(`${context.getPath()}/bauakteId`, item.getKey());
		this.model().setProperty(`${context.getPath()}/site`, item.getText());
		this.model().setProperty("/dirty", true);
	}

	/** Auswahl aus allen Bauakten (Suche auf dem Server). */
	onSiteHelp(e: Event): void {
		const source = e.getSource() as Input;
		const context = source.getBindingContext("view");
		if (!context) return;
		const model = new JSONModel({ items: this.model().getProperty("/sites") });
		const dialog = new SelectDialog({
			title: "Baustelle aus Bauakten wählen", noDataText: "Keine Bauakte gefunden.",
			items: { path: "/items", template: new StandardListItem({ title: "{text}", description: "{city}" }) },
			search: (ev: Event) => {
				const value = String((ev as unknown as { getParameter: (n: string) => unknown }).getParameter("value") ?? "");
				get<SiteOption[]>("timesheets/sites", { search: value, limit: 100 }).then((items) => model.setProperty("/items", items)).catch(() => undefined);
			},
			confirm: (ev: Event) => {
				const selected = (ev as unknown as { getParameter: (n: string) => StandardListItem | null }).getParameter("selectedItem");
				const site = selected?.getBindingContext()?.getObject() as SiteOption | undefined;
				if (site) {
					this.model().setProperty(`${context.getPath()}/bauakteId`, site.id);
					this.model().setProperty(`${context.getPath()}/site`, site.text);
					this.model().setProperty("/dirty", true);
				}
			},
			afterClose: () => dialog.destroy(),
		} as never);
		dialog.setModel(model);
		this.v().addDependent(dialog);
		dialog.open("");
	}

	onTakeSuggestion(e: Event): void {
		const context = (e.getSource() as Control).getBindingContext("view");
		if (!context) return;
		const row = context.getObject() as EditRow;
		const value = row.suggestionText.replace(/\s*€$/, "");
		const m = this.model();
		const { rate, supplement, pieceRate } = this.rate();
		m.setProperty(context.getPath(), recalc({ ...row, pieceText: value }, rate, supplement, pieceRate));
		this.updateTotals();
		m.setProperty("/dirty", true);
	}

	/** Kopieren je Tag: kleines Popover „Auf folgende Tage übernehmen“ mit Zieldatum, Feldern und Überschreiben. */
	onCopyOpen(e: Event): void {
		const source = e.getSource() as Button;
		const context = source.getBindingContext("view");
		if (!context || !this.model().getProperty("/editAll")) return;
		const row = context.getObject() as EditRow;
		const rows = this.model().getProperty("/rows") as EditRow[];
		const last = rows[rows.length - 1].date;
		const date = (iso: string) => new Date(Number(iso.slice(0, 4)), Number(iso.slice(5, 7)) - 1, Number(iso.slice(8, 10)));
		const next = rows.find((r) => r.date > row.date)?.date ?? last;
		(this.byId("tsCopy") as Control | undefined)?.destroy();
		const until = new DatePicker({ id: this.createId("tsCopyUntil"), valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", value: copyUntilWeek(row.date, last),
			minDate: date(next), maxDate: date(last), width: "100%" });
		const box = (text: string, selected: boolean, key: string) =>
			new CheckBox({ text, selected, wrapping: true }).data("copy", key);
		const o = defaultCopyOptions;
		const boxes = [box("Zeiten (Anfang, Ende, Pause)", o.times, "times"), box("Baustelle", o.site, "site"), box("Akkord, Anzahl Arbeiter und m²", o.piece, "piece"),
			box("Ausw. (Verpflegungsaufwand)", o.away, "away")];
		const overwrite = box("Vorhandene Einträge überschreiben", o.overwrite, "overwrite");
		const summary = [row.startText && row.endText ? `${row.startText} bis ${row.endText}` : row.startText || row.endText,
			row.pauseText ? `Pause ${row.pauseText}` : "", row.site].filter(Boolean).join(", ");
		const popover = new ResponsivePopover({
			id: this.createId("tsCopy"), title: "Auf folgende Tage übernehmen", placement: "Left", contentWidth: "22rem",
			content: [new VBox({ items: [
				new Text({ text: `Von ${row.dayText}: ${summary}` }),
				new Label({ text: "Übernehmen bis", labelFor: until }).addStyleClass("sapUiSmallMarginTop"), until,
				new HBox({ wrap: "Wrap", items: [
					new Button({ text: "Rest der Woche", press: () => until.setValue(copyUntilWeek(row.date, last)) }).addStyleClass("sapUiTinyMarginEnd"),
					new Button({ text: "Bis Monatsende", press: () => until.setValue(last) }),
				] }).addStyleClass("sapUiTinyMarginTop"),
				new Label({ text: "Felder" }).addStyleClass("sapUiSmallMarginTop"), ...boxes, overwrite,
				new Text({ text: "Wochenenden, Feiertage und Tage mit Urlaub, Krankheit oder anderer Art werden übersprungen." }).addStyleClass("eoMuted sapUiTinyMarginTop"),
			] }).addStyleClass("sapUiSmallMargin")],
			footer: new OverflowToolbar({ content: [new ToolbarSpacer(),
				new Button({ text: "Übernehmen", type: "Emphasized", press: () => {
					const options = Object.fromEntries([...boxes, overwrite].map((b) => [b.data("copy") as string, b.getSelected()])) as unknown as CopyOptions;
					if (this.copyDays(row.date, until.getValue() || last, options)) popover.close();
				} }),
				new Button({ text: "Abbrechen", press: () => popover.close() })] }),
			afterClose: () => popover.destroy(),
		});
		this.v().addDependent(popover);
		popover.openBy(source);
	}

	/** Übernimmt die Felder des Tages; Summen neu, gespeichert wird wie bei jeder Eingabe. False, wenn das Zieldatum ungültig ist. */
	private copyDays(sourceDate: string, until: string, options: CopyOptions): boolean {
		if (!/^\d{4}-\d{2}-\d{2}$/.test(until)) {
			this.toast("Bitte wählen Sie ein gültiges Datum.");
			return false;
		}
		const m = this.model();
		const { rows, dates } = copyToFollowingDays(m.getProperty("/rows") as EditRow[], sourceDate, until, options);
		if (!dates.length) {
			this.toast("Keine passenden Tage", { type: "info" });
			return true;
		}
		const { rate, supplement, pieceRate } = this.rate();
		m.setProperty("/rows", rows.map((r) => (dates.includes(r.date) ? recalc(r, rate, supplement, pieceRate) : r)));
		this.updateTotals();
		m.setProperty("/dirty", true);
		this.toast(`Zeiten auf ${dates.length} ${dates.length === 1 ? "Tag" : "Tage"} übernommen`);
		return true;
	}

	/** „Wie Vortag“ (auch Strg+D): Zeiten und Baustelle des letzten erfassten Arbeitstags in einen leeren Tag. */
	onSameAsPrevious(e: Event): void {
		const context = (e.getSource() as Control).getBindingContext("view");
		if (context) this.fillLikePrevious((context.getObject() as EditRow).date);
	}

	private fillLikePrevious(date: string): void {
		const m = this.model();
		if (!m.getProperty("/editAll")) return;
		const rows = m.getProperty("/rows") as EditRow[];
		const filled = sameAsPrevious(rows, date);
		if (!filled) {
			this.toast(rows.find((r) => r.date === date && (r.startText || r.endText || r.pauseText || r.site))
				? "Wie Vortag ist nur in leeren Tagen möglich." : "Vor diesem Tag ist kein Arbeitstag mit Zeiten erfasst.", { type: "info" });
			return;
		}
		const { rate, supplement, pieceRate } = this.rate();
		m.setProperty("/rows", rows.map((r) => (r.date === date ? recalc(filled, rate, supplement, pieceRate) : r)));
		this.updateTotals();
		m.setProperty("/dirty", true);
	}

	/** Tastatur wie in Excel: Enter bzw. Pfeil nach unten zum nächsten Tag, Pfeil nach oben zum vorigen; Strg+S speichert, Strg+D wie Vortag. */
	private onKey(event: KeyboardEvent): void {
		const page = this.v().getDomRef();
		const target = event.target as HTMLElement | null;
		if (!page || !target || !page.contains(target)) return;
		if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "s") {
			event.preventDefault();
			if (this.model().getProperty("/dirty")) void this.onSave();
			return;
		}
		const grid = this.v().byId("tsDays")?.getDomRef();
		if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "d" && grid?.contains(target)) {
			event.preventDefault();
			const tr = target.closest("tr");
			const item = (this.v().byId("tsDays") as Table).getItems().find((i) => i.getDomRef() === tr);
			const row = item?.getBindingContext("view")?.getObject() as EditRow | undefined;
			if (row) {
				// Eingabe im Feld zuerst übernehmen (wie Enter), dann den Tag füllen.
				(target as HTMLInputElement).blur?.();
				this.fillLikePrevious(row.date);
				(target as HTMLInputElement).focus?.();
			}
			return;
		}
		if (!grid?.contains(target) || !["Enter", "ArrowDown", "ArrowUp"].includes(event.key) || target.tagName !== "INPUT") return;
		const cell = target.closest("[data-col]");
		const row = target.closest("tr");
		// Offene Vorschlagsliste der Baustelle: Pfeiltasten gehören der Liste.
		if (!cell || !row || target.getAttribute("aria-expanded") === "true") return;
		const col = cell.getAttribute("data-col");
		const down = event.key !== "ArrowUp" && !(event.key === "Enter" && event.shiftKey);
		let next = (down ? row.nextElementSibling : row.previousElementSibling) as HTMLElement | null;
		while (next && !next.querySelector(`[data-col="${col}"] input:not([readonly])`)) {
			next = (down ? next.nextElementSibling : next.previousElementSibling) as HTMLElement | null;
		}
		const input = next?.querySelector<HTMLInputElement>(`[data-col="${col}"] input`);
		if (input) {
			event.preventDefault();
			input.focus();
			input.select();
		}
	}

	private header(): TimesheetHeader {
		const h = this.model().getProperty("/h") as Record<string, string>;
		const result: Record<string, unknown> = { notes: h.notes?.trim() || null };
		for (const key of HEADER_NUMBERS) {
			const value = parseAmount(h[key]);
			if (value === undefined) throw new Error(`Bitte prüfen Sie den Wert „${h[key]}“ in den Kopfdaten.`);
			result[key] = value;
		}
		return result as unknown as TimesheetHeader;
	}

	async onSave(): Promise<void> {
		const s = this.sheet;
		if (!s) return;
		const saved = await this.run(async () => put<TimesheetResponse>(`timesheets/${s.id}`, {
			header: this.header(), days: dayPayload(this.model().getProperty("/rows") as EditRow[]), version: s.version,
		}), "Stundenzettel gespeichert.");
		if (saved) this.apply(saved);
	}

	onDiscard(): void {
		if (this.sheet) this.apply(this.sheet);
	}

	onBack(): void {
		const s = this.sheet;
		this.nav(s ? `/stundenzettel?monat=${monthKey(s.year, s.month)}` : "/stundenzettel");
	}

	private async saveFirst(): Promise<boolean> {
		if (!this.model().getProperty("/dirty")) return true;
		await this.onSave();
		return !this.model().getProperty("/dirty");
	}

	private async step(action: string, body: Record<string, unknown> = {}, success = ""): Promise<void> {
		const s = this.sheet;
		if (!s) return;
		const result = await this.run(() => post<TimesheetResponse>(`timesheets/${s.id}/workflow`, { action, ...body }), success);
		if (result) this.apply(result);
	}

	async onHandOver(): Promise<void> {
		if (!await this.saveFirst()) return;
		const people = await this.run(() => get<{ id: string; name: string }[]>("timesheets/piecework-users"));
		if (!people) return;
		if (!people.length) {
			this.showError(new Error("Niemand hat das Recht „Akkord pflegen“. Weisen Sie einer Person die Rolle „Akkordpflege“ zu (Verwaltung › Benutzer)."));
			return;
		}
		const s = this.sheet!;
		const result = await openForm({
			title: "Zur Akkordpflege übergeben", submitText: "Übergeben",
			intro: "Die Person wird benachrichtigt und kann danach nur die Spalten Akkord, Anzahl Arbeiter und m² bearbeiten. Bis zur Rückgabe ist der Stundenzettel für das Büro gesperrt.",
			fields: [
				{ key: "userId", label: "Akkordpflege durch", type: "select", required: true, options: people.map((p) => ({ key: p.id, text: p.name })) },
				{ key: "comment", label: "Hinweis", type: "textarea", rows: 2, maxLength: 1000 },
			],
			initial: { userId: s.pieceworkUserId ?? people[0].id },
			submit: (v) => post<TimesheetResponse>(`timesheets/${s.id}/workflow`, { action: "handOver", userId: v.userId, comment: v.comment || null }),
		});
		if (result) {
			this.apply(result);
			this.toast("Zur Akkordpflege übergeben.");
		}
	}

	async onReturn(): Promise<void> {
		if (!await this.saveFirst()) return;
		await this.step("return", {}, "Zurück an das Büro gegeben.");
	}

	async onRecall(): Promise<void> {
		if (await this.confirm("Den Stundenzettel aus der Akkordpflege zurückholen? Die Akkordpflege kann ihn danach nicht mehr bearbeiten.", { action: "Zurückholen" })) {
			await this.step("recall", {}, "Zurückgeholt.");
		}
	}

	async onClose(): Promise<void> {
		if (!await this.saveFirst()) return;
		if (await this.confirm("Stundenzettel abschließen? Danach ist er gesperrt; Stundenlohn und Zuschlag werden festgeschrieben.", { action: "Abschließen" })) {
			await this.step("close", {}, "Abgeschlossen.");
		}
	}

	async onReopen(): Promise<void> {
		const s = this.sheet;
		if (!s) return;
		const result = await openForm({
			title: "Wieder öffnen", submitText: "Wieder öffnen",
			fields: [{ key: "comment", label: "Grund", type: "textarea", rows: 2, required: true, maxLength: 1000 }],
			submit: (v) => post<TimesheetResponse>(`timesheets/${s.id}/workflow`, { action: "reopen", comment: v.comment }),
		});
		if (result) this.apply(result);
	}

	async onRefill(): Promise<void> {
		const s = this.sheet;
		if (!s || !await this.saveFirst()) return;
		const result = await this.run(() => post<TimesheetResponse>(`timesheets/${s.id}/refill`), "Aus Abwesenheiten, Feiertagen und Planung aktualisiert.");
		if (result) this.apply(result);
	}

	async onPdf(): Promise<void> {
		const s = this.sheet;
		if (!s) return;
		await this.run(() => downloadBlob(`timesheets/${s.id}/pdf`, {}, `Stundenzettel_${monthKey(s.year, s.month)}_${s.employeeName.replace(/\W+/g, "_")}.pdf`));
	}

	async onExcel(): Promise<void> {
		const s = this.sheet;
		if (!s) return;
		await this.run(() => downloadBlob(`timesheets/${s.id}/xlsx`, {}, `Stundenzettel_${monthKey(s.year, s.month)}_${s.employeeName.replace(/\W+/g, "_")}.xlsx`));
	}
}
