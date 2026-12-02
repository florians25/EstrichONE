import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Table from "sap/m/Table";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Table2 from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Text from "sap/m/Text";
import Toolbar from "sap/m/Toolbar";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import Title from "sap/m/Title";
import JSONModel from "sap/ui/model/json/JSONModel";
import { del, get, post, put } from "../../util/api";
import { openForm } from "../../util/forms";
import { uuidv7 } from "../../util/ids";
import type { RouteMatch } from "../../util/router";
import {
	defaultMonth, money, monthKey, parseMonthKey, statusIcon, statusState, timesheetsOffice, type MyTimesheetItem, type TimesheetListItem, type TimesheetResponse,
} from "../../util/timesheets";
import { downloadBlob } from "../../util/timesheetDialogs";

interface RateView { id: string; employeeId: string; employeeName: string; validFrom: string; hourlyRate: number; supplement: number; note: string | null; version: number }
interface SettingsView { advisorName: string | null; advisorEmail: string | null; defaultBreakMinutes: number; mailConfigured: boolean }

const days = (value: number) => value.toLocaleString("de-DE", { maximumFractionDigits: 2 });
const hours = (value: number) => value.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/**
 * Personal › Stundenzettel: Monatsübersicht aller Mitarbeiter mit Status (Büro), übergebene Stundenzettel (Akkordpflege) bzw.
 * die eigenen Stundenzettel (Mitarbeiter). Sammel-PDF, Excel und Versand an den Steuerberater, Stundenlöhne und Einstellungen.
 * @namespace estrichone.controller.staff
 */
export default class Timesheets extends BaseController {
	private items: TimesheetListItem[] = [];

	onInit(): void {
		const m = defaultMonth(new Date());
		this.local({
			title: "Stundenzettel", subtitle: "", office: false, canEdit: false, canRelease: false, busy: false, monthKey: monthKey(m.year, m.month),
			filter: { status: "", search: "" }, rows: [], mine: [], countText: "", progress: "", selectedOpen: false,
		});
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const m = this.model();
		const office = timesheetsOffice.some((p) => this.has(p)) || this.has("timesheets.piecework");
		const pieceOnly = !timesheetsOffice.some((p) => this.has(p)) && this.has("timesheets.piecework");
		m.setProperty("/office", office);
		m.setProperty("/canEdit", this.has("timesheets.edit"));
		m.setProperty("/canRelease", this.has("timesheets.release"));
		m.setProperty("/title", pieceOnly ? "Stundenzettel: Akkordpflege" : office ? "Stundenzettel" : "Meine Stundenzettel");
		m.setProperty("/subtitle", pieceOnly
			? "Vom Büro übergebene Stundenzettel. Pflegen Sie Akkord, Anzahl Arbeiter und m² und geben Sie den Stundenzettel zurück."
			: office
				? ""
				: "Ihre Stundenzettel, sobald das Büro sie angelegt hat. Öffnen Sie einen Monat für alle Tage und das PDF.");
		const month = parseMonthKey(match.query.get("monat"));
		if (month) m.setProperty("/monthKey", monthKey(month.year, month.month));
		await this.load();
	}

	private month(): { year: number; month: number } {
		return parseMonthKey(this.model().getProperty("/monthKey") as string) ?? defaultMonth(new Date());
	}

	onRefresh(): void { void this.load(); }

	onMonth(): void {
		this.setQuery({ monat: this.model().getProperty("/monthKey") as string });
		void this.load();
	}

	onFilter(): void { this.render(); }

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			if (m.getProperty("/office")) {
				const { year, month } = this.month();
				this.items = await get<TimesheetListItem[]>("timesheets", { year, month });
				this.render();
			} else {
				const mine = await get<MyTimesheetItem[]>("timesheets/mine");
				m.setProperty("/mine", mine.map((t) => ({
					...t, statusState: statusState(t.status), statusIcon: statusIcon(t.status), hoursText: `${hours(t.hours)} h`, pieceText: money(t.piece),
					remainingText: `${days(t.vacationRemaining)} Tage`,
				})));
			}
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private render(): void {
		const m = this.model();
		const status = m.getProperty("/filter/status") as string;
		const search = (m.getProperty("/filter/search") as string).trim().toLowerCase();
		const rows = this.items.filter((r) => (!status || (status === "none" ? !r.status : r.status === status))
			&& (!search || r.employeeName.toLowerCase().includes(search) || (r.personnelNumber ?? "").toLowerCase().includes(search)));
		m.setProperty("/rows", rows.map((r) => ({
			...r, statusState: statusState(r.status), statusIcon: statusIcon(r.status), hoursText: r.status ? `${hours(r.hours)} h` : "", pieceText: r.status ? money(r.piece) : "",
			grossText: r.status ? money(r.gross) : "", absenceText: r.status ? `${days(r.vacationDays)} / ${days(r.sickDays)} Tage` : "",
			sentText: r.sentToAdvisorAt ? `An Steuerberater ${new Date(r.sentToAdvisorAt).toLocaleDateString("de-DE")}` : "",
		})));
		m.setProperty("/countText", rows.length === 1 ? "1 Mitarbeiter" : `${rows.length} Mitarbeiter`);
		const created = this.items.filter((r) => r.status);
		const closed = this.items.filter((r) => r.status === "closed").length;
		m.setProperty("/progress", this.items.length
			? `${created.length} von ${this.items.length} Stundenzetteln angelegt, ${closed} abgeschlossen, `
				+ `${this.items.filter((r) => r.status === "piecework").length} in der Akkordpflege.`
			: "");
		(this.v().byId("tsTable") as Table | undefined)?.removeSelections(true);
		this.onSelection();
	}

	private selected(): TimesheetListItem[] {
		const table = this.v().byId("tsTable") as Table | undefined;
		return (table?.getSelectedContexts() ?? []).map((c) => c.getObject() as TimesheetListItem);
	}

	onSelection(): void {
		this.model().setProperty("/selectedOpen", this.selected().some((r) => r.status === "draft" || r.status === "pieceworkDone"));
	}

	async onOpen(e: Event): Promise<void> {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as TimesheetListItem;
		if (row.timesheetId) {
			this.nav(`/stundenzettel/${row.timesheetId}`);
			return;
		}
		if (!this.has("timesheets.edit")) return;
		const { year, month } = this.month();
		const created = await this.run(() => post<TimesheetResponse>("timesheets", { employeeId: row.employeeId, year, month }));
		if (created) this.nav(`/stundenzettel/${created.id}`);
	}

	onOpenMine(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as MyTimesheetItem;
		this.nav(`/stundenzettel/${row.id}`);
	}

	async onCreateMonth(): Promise<void> {
		const { year, month } = this.month();
		const result = await this.run(() => post<{ created: number }>("timesheets/month", { year, month }));
		if (result) {
			this.toast(result.created ? `${result.created} Stundenzettel angelegt und vorbelegt.` : "Alle Mitarbeiter haben bereits einen Stundenzettel.");
			await this.load();
		}
	}

	async onBulkHandOver(): Promise<void> {
		const ids = this.selected().filter((r) => r.timesheetId && (r.status === "draft" || r.status === "pieceworkDone")).map((r) => r.timesheetId!);
		if (!ids.length) return;
		const people = await get<{ id: string; name: string }[]>("timesheets/piecework-users").catch(() => []);
		if (!people.length) {
			this.showError(new Error("Niemand hat das Recht „Akkord pflegen“. Weisen Sie einer Person die Rolle „Akkordpflege“ zu (Verwaltung › Benutzer)."));
			return;
		}
		const done = await openForm({
			title: ids.length === 1 ? "Zur Akkordpflege übergeben" : `${ids.length} Stundenzettel zur Akkordpflege übergeben`,
			submitText: "Übergeben",
			intro: "Die Person wird benachrichtigt und kann danach nur die Spalten Akkord, Anzahl Arbeiter und m² bearbeiten.",
			fields: [
				{ key: "userId", label: "Akkordpflege durch", type: "select", required: true, options: people.map((p) => ({ key: p.id, text: p.name })) },
				{ key: "comment", label: "Hinweis", type: "textarea", rows: 2, maxLength: 1000 },
			],
			initial: { userId: people[0].id },
			submit: (v) => post<{ done: number; problems: string[] }>("timesheets/workflow", { ids, action: "handOver", userId: v.userId, comment: v.comment || null }),
		});
		if (done) {
			this.toast(`${done.done} Stundenzettel übergeben.${done.problems.length ? ` Nicht möglich: ${done.problems.join(" ")}` : ""}`);
			await this.load();
		}
	}

	async onBulkClose(): Promise<void> {
		const ids = this.selected().filter((r) => r.timesheetId && (r.status === "draft" || r.status === "pieceworkDone")).map((r) => r.timesheetId!);
		if (!ids.length || !await this.confirm(`${ids.length} Stundenzettel abschließen? Danach sind sie gesperrt; Stundenlohn und Zuschlag werden festgeschrieben.`,
			{ action: "Abschließen" })) return;
		const done = await this.run(() => post<{ done: number; problems: string[] }>("timesheets/workflow", { ids, action: "close" }));
		if (done) {
			this.toast(`${done.done} Stundenzettel abgeschlossen.${done.problems.length ? ` Nicht möglich: ${done.problems.join(" ")}` : ""}`);
			await this.load();
		}
	}

	async onAdvisorPdf(): Promise<void> {
		const { year, month } = this.month();
		const open = this.items.some((r) => r.status && r.status !== "closed");
		const includeOpen = open && await this.confirm("Nicht alle Stundenzettel sind abgeschlossen. Sollen offene als Entwurf mit in das PDF?",
			{ action: "Mit Entwürfen" });
		await this.run(() => downloadBlob("timesheets/advisor.pdf", { year, month, includeOpen: includeOpen || undefined },
			`Lohnunterlagen_${monthKey(year, month)}.pdf`));
	}

	async onAdvisorExcel(): Promise<void> {
		const { year, month } = this.month();
		await this.run(() => downloadBlob("timesheets/advisor.xlsx", { year, month, includeOpen: true }, `Stundenzettel_${monthKey(year, month)}.xlsx`));
	}

	async onAdvisorSend(): Promise<void> {
		const { year, month } = this.month();
		const settings = await this.run(() => get<SettingsView>("timesheets/settings"));
		if (!settings) return;
		if (!settings.advisorEmail) {
			this.showError(new Error("Bitte hinterlegen Sie zuerst die E-Mail-Adresse des Steuerberaters (Einstellungen)."));
			return;
		}
		const closed = this.items.filter((r) => r.status === "closed").length;
		const missing = this.items.filter((r) => r.status !== "closed").map((r) => r.employeeName);
		const result = await openForm({
			title: "An den Steuerberater senden",
			submitText: "Senden",
			intro: `Das Sammel-PDF mit ${closed} abgeschlossenen Stundenzetteln geht an ${settings.advisorName ? `${settings.advisorName}, ` : ""}${settings.advisorEmail}.`
				+ (missing.length ? ` Noch nicht abgeschlossen: ${missing.join(", ")}.` : "")
				+ (settings.mailConfigured ? "" : " Es ist kein E-Mail-Konto eingerichtet (Verwaltung › E-Mail)."),
			fields: [{ key: "message", label: "Nachricht (optional)", type: "textarea", rows: 3, maxLength: 2000 }],
			submit: (v) => post<{ to: string; timesheets: number }>("timesheets/advisor/send", { year, month, message: v.message || null }),
		});
		if (result) {
			this.toast(`${result.timesheets} Stundenzettel an ${result.to} gesendet.`);
			await this.load();
		}
	}

	async onSettings(): Promise<void> {
		const settings = await this.run(() => get<SettingsView>("timesheets/settings"));
		if (!settings) return;
		await openForm({
			title: "Einstellungen der Stundenzettel",
			fields: [
				{ key: "advisorName", label: "Steuerberater", maxLength: 200, placeholder: "z. B. Kanzlei Muster" },
				{ key: "advisorEmail", label: "E-Mail des Steuerberaters", type: "email", maxLength: 320, help: "Empfänger für „An Steuerberater senden“ (PDF im Anhang)." },
				{ key: "defaultBreakMinutes", label: "Pause beim Übernehmen aus der Planung", type: "integer", unit: "Minuten", min: 0, max: 240,
					help: "Wird bei geplanten Einsätzen über sechs Stunden vorgeschlagen." },
			],
			initial: { ...settings },
			submit: (v) => put<SettingsView>("timesheets/settings", { advisorName: v.advisorName || null, advisorEmail: v.advisorEmail || null,
				defaultBreakMinutes: v.defaultBreakMinutes ?? 30 }),
		}).then((saved) => saved && this.toast("Einstellungen gespeichert."));
	}

	/** Stundenlöhne je Mitarbeiter mit „gültig ab“ (Stammdaten der Stundenzettel). */
	async onRates(): Promise<void> {
		const model = new JSONModel({ rates: [] });
		const reload = async () => {
			const rates = await get<RateView[]>("timesheets/rates");
			model.setProperty("/rates", rates.map((r) => ({
				...r, validText: new Date(`${r.validFrom}T00:00:00`).toLocaleDateString("de-DE"), rateText: money(r.hourlyRate),
				supplementText: r.supplement ? money(r.supplement) : "",
			})));
		};
		const employees = this.items.map((r) => ({ key: r.employeeId, text: r.employeeName }));
		const edit = async (rate?: RateView) => {
			const saved = await openForm({
				title: rate ? "Stundenlohn ändern" : "Stundenlohn hinzufügen",
				fields: [
					{ key: "employeeId", label: "Mitarbeiter", type: "select", required: true, options: employees, editable: !rate },
					{ key: "validFrom", label: "Gültig ab", type: "date", required: true },
					{ key: "hourlyRate", label: "Stundenlohn", type: "number", unit: "€", required: true, min: 0, max: 1000 },
					{ key: "supplement", label: "Zuschlag je Stunde", type: "number", unit: "€", min: -1000, max: 1000, help: "Spalte „Zuschlag“ des Stundenzettels (optional)." },
					{ key: "note", label: "Bemerkung", maxLength: 500 },
				],
				initial: rate ? { ...rate } : { employeeId: employees[0]?.key, validFrom: `${monthKey(this.month().year, this.month().month)}-01` },
				leftButton: (dialog) => rate ? new Button({ text: "Löschen", type: "Reject", press: async () => {
					await del(`timesheets/rates/${rate.id}`);
					dialog.close();
					await reload();
				} }) : undefined,
				submit: (v) => put<RateView>(`timesheets/rates/${rate?.id ?? uuidv7()}`, {
					employeeId: v.employeeId, validFrom: v.validFrom, hourlyRate: v.hourlyRate, supplement: v.supplement ?? 0, note: v.note || null, version: rate?.version,
				}),
			});
			if (saved) await reload();
		};
		const table = new Table2({
			items: { path: "/rates", template: new ColumnListItem({ type: "Active", press: (ev: Event) => {
				void edit((ev.getSource() as Control).getBindingContext()?.getObject() as RateView);
			}, cells: [new Text({ text: "{employeeName}" }), new Text({ text: "{validText}" }), new Text({ text: "{rateText}" }), new Text({ text: "{supplementText}" }),
				new Text({ text: "{note}" })] }) },
			columns: [new Column({ header: new Text({ text: "Mitarbeiter", wrapping: false }) }), new Column({ header: new Text({ text: "Gültig ab", wrapping: false }), width: "8rem" }),
				new Column({ header: new Text({ text: "Stundenlohn", wrapping: false }), width: "8rem", hAlign: "End" }),
				new Column({ header: new Text({ text: "Zuschlag", wrapping: false }), width: "7rem", hAlign: "End" }), new Column({ header: new Text({ text: "Bemerkung", wrapping: false }), minScreenWidth: "40rem", demandPopin: true })],
			noDataText: "Noch keine Stundenlöhne. Ohne Eintrag gilt der Stundensatz aus dem Personalstamm.",
			headerToolbar: new Toolbar({ content: [new Title({ text: "Stundenlöhne mit „gültig ab“", level: "H2" }), new ToolbarSpacer(),
				new Button({ text: "Hinzufügen", icon: "sap-icon://add", press: () => void edit() })] }),
		});
		const dialog = new Dialog({
			title: "Stundenlöhne", contentWidth: "48rem", content: [table], resizable: true,
			endButton: new Button({ text: "Schließen", press: () => dialog.close() }), afterClose: () => { dialog.destroy(); void this.load(); },
		});
		dialog.setModel(model);
		this.v().addDependent(dialog);
		await reload().catch((error) => this.showError(error));
		dialog.open();
	}
}
