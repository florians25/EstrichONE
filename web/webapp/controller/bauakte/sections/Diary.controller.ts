import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Dialog from "sap/m/Dialog";
import type VBox from "sap/m/VBox";
import Button from "sap/m/Button";
import MessageStrip from "sap/m/MessageStrip";
import type MultiComboBox from "sap/m/MultiComboBox";
import ListItem from "sap/ui/core/ListItem";
import { syncPush } from "../../../util/api";
import { akte } from "../../../util/akteStore";
import { addDays, isoDay } from "../../../util/days";
import { date, dateTime, longDay, timeRange, weatherNames } from "../../../util/format";
import { openForm, type Option } from "../../../util/forms";
import { diaryMediaOptions, diaryMediaProblem } from "../../../util/diaryMedia";
import {
	customValueText, dailyReportOf, diaryFacts, diarySearchText, diaryStatus, diaryStatusView, hasHindrance, latestOpenTasks, precipitationNames,
	REPORT_PARTS, REPORT_PRESETS, reportPath, shorten, staffNames, windNames, type DailyReportConfig, type ReportRequest,
} from "../../../util/diary";
import { openDiaryDialog } from "../../../util/diaryDialog";
import { createDiaryOfficeEditor, type DiaryOfficeEditor } from "../../../util/diaryOfficeEditor";
import { formSchema, type FormSchema } from "../../../util/formSchema";
import { guessType, kindOf, uploadFile, videoDuration } from "../../../util/upload";
import { uuidv7 } from "../../../util/ids";
import { openLightbox } from "../../../util/lightbox";
import { fileMedia } from "../../../util/media";
import { openPreview } from "../../../util/previewDialog";
import { akteContextOf } from "../../../util/akteHeader";
import type { DiaryEntry, FileResponse, RoomOverview } from "../../../util/models";
import { session } from "../../../util/session";
import { currentRoute } from "../../../util/navigation";
import { problemMessage } from "../../../util/api";
import { shortPersonNames } from "../../../util/personName";

interface MediaRef { id: string; thumb: string; kind: string; alt: string }

/** Zeile der Übersicht (Eintrag mit Anzeigetexten). */
type Row = DiaryEntry & {
	authorName: string; authorShort: string; crewText: string; textShort: string; openShort: string; mediaCount: number; status: string; statusText: string; statusState: string;
	statusIcon: string; hindranceText: string; hindrance: boolean; search: string; persons: string[];
};

const number = (v: number) => v.toLocaleString("de-DE", { maximumFractionDigits: 2 });

/**
 * Bautagebuch der Bauakte (eigener Abschnitt im Web): Übersicht aller Tagesberichte als Tabelle mit Filtern nach Zeitraum, Person und Status,
 * ein Klick auf einen Tag öffnet alle Angaben im Fenster (Adresse &tag=JJJJ-MM-TT, mit Vor und Zurück zum benachbarten Tag). Büro und
 * Bauleitung (Recht „Alle Bauakten bearbeiten“) ergänzen dort Personal, Leistungen, Behinderungen und weitere Angaben und vermerken Tage
 * als geprüft. Die App bleibt bei der schnellen Erfassung. Bericht und
 * Behinderungsprotokoll als PDF im ERP-Formularstil.
 * @namespace estrichone.controller.bauakte.sections
 */
export default class Diary extends SectionBase {
	protected watches = ["diary", "files", "rooms"];
	private files: FileResponse[] = [];
	private rooms: RoomOverview | null = null;
	private schema: FormSchema | null = null;
	private report: DailyReportConfig = dailyReportOf(null);
	private editor: DiaryOfficeEditor | null = null;

	protected init(): void {
		const model = new JSONModel({ all: [], shown: [], query: "", from: "", to: "", person: "", status: "", hindrances: false, persons: [], shownText: "",
			reviewCount: 0, detail: null, openTasks: null, title: "", editing: false, nav: { prev: null, next: null } });
		model.setSizeLimit(5000);
		this.v().setModel(model, "dy");
		this.dayDialog().setEscapeHandler((handler: { resolve: () => void; reject: () => void }) => {
			void this.leaveEditing().then((ok) => (ok ? handler.resolve() : handler.reject()));
		});
	}

	private dy(): JSONModel {
		return this.v().getModel("dy") as JSONModel;
	}

	async show(bauakteId: string): Promise<void> {
		await super.show(bauakteId);
		this.openFromAddress();
	}

	/** Adresse &tag=JJJJ-MM-TT öffnet den Tag im Fenster (Verweis aus E-Mail, Lesezeichen, Neu laden). */
	private openFromAddress(): void {
		const day = currentRoute()?.query.get("tag");
		if (!day || this.dy().getProperty("/detail/day") === day) return;
		const row = (this.dy().getProperty("/all") as Row[]).find((r) => r.day === day);
		if (row) this.showDetail(row);
		else this.setQuery({ tag: null });
	}

	/** Büro und Bauleitung: fremde Tagesberichte ergänzen und prüfen. */
	private office(): boolean {
		return session.has("diary.write") && session.has("bauakten.edit_all") && this.writable();
	}

	private mediaRefs(ids: (string | null | undefined)[]): MediaRef[] {
		return ids.map((id) => this.files.find((f) => f.id === id)).filter((f): f is FileResponse => !!f && f.state === "stored" && (f.kind === "photo" || f.kind === "video"))
			.map((f) => ({ id: f.id, thumb: fileMedia(f).thumb, kind: fileMedia(f).kind, alt: f.caption ?? `${f.kind === "video" ? "Video" : "Foto"} vom ${dateTime(f.capturedAt ?? f.createdAt)}` }));
	}

	protected async load(): Promise<void> {
		const id = this.bauakteId;
		if (!session.moduleOn("diary")) return;
		const [diary, files, rooms, schema] = await Promise.all([akte.diary(id), akte.files(id), akte.rooms(id).catch(() => null), formSchema("bautagebuch")]);
		void session.people().catch(() => []);
		this.files = files;
		this.rooms = rooms;
		this.schema = schema;
		this.report = dailyReportOf(schema?.dailyReport);
		const rows: Row[] = [...diary].sort((a, b) => b.day.localeCompare(a.day) || b.createdAt.localeCompare(a.createdAt)).map((e) => {
			const status = diaryStatus(e);
			const view = diaryStatusView[status];
			const authorName = session.name(e.authorUserId);
			const staff = staffNames(e);
			const crewParts = [e.crew, staff.length ? shortPersonNames(staff).join(", ") : diaryFacts(e)[0]].filter(Boolean);
			return {
				...e, authorName, authorShort: session.shortName(e.authorUserId), crewText: crewParts.join(": "), textShort: shorten(e.text), openShort: shorten(e.openTasks, 80),
				mediaCount: (e.photoFileIds?.length ?? 0) + (e.videoFileIds?.length ?? 0), status, statusText: view.text, statusState: view.state, statusIcon: view.icon,
				hindrance: hasHindrance(e), hindranceText: e.hindranceNotice ? "Behinderungsanzeige" : e.hindrances ? "Behinderung" : e.concerns ? "Bedenken" : "",
				search: `${diarySearchText(e)} ${date(e.day)} ${authorName.toLowerCase()} ${(e.crew ?? "").toLowerCase()}`, persons: [authorName, ...staff],
			};
		});
		const m = this.dy();
		m.setProperty("/all", rows);
		const persons = [...new Set(rows.flatMap((r) => r.persons))].sort((a, b) => a.localeCompare(b, "de"));
		m.setProperty("/persons", [{ key: "", text: "Alle Personen" }, ...persons.map((p) => ({ key: p, text: p }))]);
		if (m.getProperty("/person") && !persons.includes(m.getProperty("/person") as string)) m.setProperty("/person", "");
		m.setProperty("/reviewCount", rows.filter((r) => r.status === "review").length);
		const open = latestOpenTasks(diary);
		m.setProperty("/openTasks", open ? { text: open.openTasks, meta: `Aus dem Tagesbericht vom ${date(open.day)}, ${session.shortName(open.authorUserId)}` } : null);
		this.refresh();
		const current = m.getProperty("/detail/id") as string | undefined;
		if (current) this.showDetail(rows.find((r) => r.id === current) ?? null, false);
	}

	refresh(): void {
		const m = this.dy();
		const q = String(m.getProperty("/query") ?? "").trim().toLowerCase();
		const from = String(m.getProperty("/from") ?? "");
		const to = String(m.getProperty("/to") ?? "");
		const person = String(m.getProperty("/person") ?? "");
		const status = String(m.getProperty("/status") ?? "");
		const onlyHindrances = m.getProperty("/hindrances") === true;
		const all = m.getProperty("/all") as Row[];
		const shown = all.filter((e) => (!q || e.search.includes(q)) && (!from || e.day >= from) && (!to || e.day <= to) && (!person || e.persons.includes(person))
			&& (!status || e.status === status) && (!onlyHindrances || e.hindrance));
		m.setProperty("/shown", shown);
		m.setProperty("/shownText", shown.length === all.length ? `${all.length === 1 ? "1 Tag" : `${all.length} Tage`}` : `${shown.length} von ${all.length} Tagen`);
		this.updateNav();
	}

	onFilterReset(): void {
		const m = this.dy();
		for (const k of ["/query", "/from", "/to", "/person", "/status"]) m.setProperty(k, "");
		m.setProperty("/hindrances", false);
		this.refresh();
	}

	onShowReview(): void {
		this.dy().setProperty("/status", "review");
		this.refresh();
	}

	private rowOf(event: Event): Row | null {
		const item = (event as unknown as { getParameter(n: string): Control | undefined }).getParameter("listItem") ?? (event.getSource() as Control);
		return (item.getBindingContext("dy")?.getObject() as Row | undefined) ?? null;
	}

	onSelect(event: Event): void {
		this.showDetail(this.rowOf(event));
	}

	// Fenster des Tages

	private dayDialog(): Dialog {
		return this.byId("diaryDetail") as Dialog;
	}

	/** Schließen (Knopf, Escape über den escapeHandler aus init): beim Bearbeiten erst nach Rückfrage zu ungespeicherten Änderungen. */
	async onCloseDetail(): Promise<void> {
		if (await this.leaveEditing()) this.dayDialog().close();
	}

	onDetailClosed(): void {
		this.stopEditing();
		this.dy().setProperty("/detail", null);
		this.setQuery({ tag: null });
	}

	/** Tage in der Reihenfolge der Tabelle (gefiltert; ist der Tag ausgefiltert, alle Tage). Neueste zuerst. */
	private navList(): Row[] {
		const m = this.dy();
		const id = m.getProperty("/detail/id") as string | undefined;
		const shown = m.getProperty("/shown") as Row[];
		return shown.some((r) => r.id === id) ? shown : (m.getProperty("/all") as Row[]);
	}

	private updateNav(): void {
		const m = this.dy();
		const id = m.getProperty("/detail/id") as string | undefined;
		const list = id ? this.navList() : [];
		const index = list.findIndex((r) => r.id === id);
		m.setProperty("/nav", { prev: index >= 0 ? list[index + 1]?.id ?? null : null, next: index > 0 ? list[index - 1].id : null });
	}

	/** Vorheriger Tag (älter). */
	onPrevDay(): void {
		this.stepDay("prev");
	}

	/** Nächster Tag (neuer). */
	onNextDay(): void {
		this.stepDay("next");
	}

	private stepDay(direction: "prev" | "next"): void {
		const id = this.dy().getProperty(`/nav/${direction}`) as string | null;
		const row = id ? this.navList().find((r) => r.id === id) : null;
		if (!row) return;
		this.showDetail(row);
		// Am ersten bzw. letzten Tag ist der gedrückte Knopf gesperrt: Fokus bleibt im Fenster (Escape, Tastatur).
		const same = this.byId(direction === "prev" ? "diaryDetailPrev" : "diaryDetailNext") as Button;
		const other = this.byId(direction === "prev" ? "diaryDetailNext" : "diaryDetailPrev") as Button;
		setTimeout(() => (same.getEnabled() ? same : other.getEnabled() ? other : this.dayDialog()).focus(), 0);
	}

	/** Zeigt den Tag im Fenster; `fresh` (Wechsel des Tages) scrollt nach oben. Ohne Tag schließt das Fenster. */
	private showDetail(e: Row | null, fresh = true): void {
		const m = this.dy();
		if (!e) {
			if (this.dayDialog().isOpen()) this.dayDialog().close();
			else m.setProperty("/detail", null);
			return;
		}
		const fields = (this.schema?.groups ?? []).flatMap((g) => g.fields).filter((f) => f.type !== "section");
		const answers = fields.filter((f) => (!f.showIf || e.values?.[f.showIf] === true) && f.type !== "photo").map((f) => {
			const v = customValueText(f, e.values?.[f.key], this.schema?.lists);
			return v ? { text: `${f.label}${f.label.trim().endsWith("?") ? "" : ":"} ${v}` } : null;
		}).filter(Boolean);
		const texts = [
			{ label: "Was wurde gemacht?", text: e.text },
			{ label: "Was ist noch zu tun?", text: e.openTasks },
			{ label: "Sonstige Anmerkungen", text: e.remarks },
			{ label: "Behinderungen", text: e.hindrances },
			{ label: "Bedenken und Mängel", text: e.concerns },
			{ label: "Anordnungen und Besonderheiten", text: e.instructions },
			{ label: "Besondere Vorkommnisse", text: e.incidents },
			{ label: "Besucher", text: e.visitors },
			{ label: "Geräte und Fahrzeuge", text: (e.equipment ?? []).join(", ") },
		].filter((t) => t.text?.trim());
		const hours = (e.staff ?? []).reduce((s, x) => s + (x.hours ?? 0), 0);
		// Anhänge: Lieferscheine und Foto-Felder, die keine Bilder oder Videos sind.
		const attachmentIds = [...(e.deliveries ?? []).map((d) => d.fileId), ...Object.values(e.values ?? {}).flatMap((v) => (Array.isArray(v) ? v as string[] : []))];
		const attachments = [...new Set(attachmentIds)].map((id) => this.files.find((f) => f.id === id)).filter((f): f is FileResponse => !!f && f.kind !== "photo" && f.kind !== "video");
		const photoValues = Object.values(e.values ?? {}).flatMap((v) => (Array.isArray(v) ? v as string[] : []));
		const weather = [e.weather ? weatherNames[e.weather] : null, e.temperatureCelsius != null ? `morgens ${e.temperatureCelsius} °C` : null,
			e.temperatureNoonCelsius != null ? `mittags ${e.temperatureNoonCelsius} °C` : null,
			e.precipitation ? `Niederschlag ${precipitationNames[e.precipitation]}` : null, e.wind ? `Wind ${windNames[e.wind]}` : null].filter(Boolean).join(", ");
		const own = e.authorUserId === session.userId && session.has("diary.write") && this.writable();
		m.setProperty("/detail", {
			...e, own, canComplete: own || this.office(), canReview: this.office(),
			createdText: dateTime(e.createdAt), timeText: timeRange(e.startTime, e.endTime),
			editedText: e.editedByUserId ? `${session.name(e.editedByUserId)}${e.editedAt ? `, ${dateTime(e.editedAt)}` : ""}` : e.editedAt ? dateTime(e.editedAt) : "",
			reviewedText: e.reviewedAt ? `${session.name(e.reviewedByUserId ?? "")}, ${dateTime(e.reviewedAt)}` : "",
			texts, answers,
			staff: (e.staff ?? []).map((s) => ({ ...s, hoursText: s.hours != null ? number(s.hours) : "" })),
			staffTotal: e.staff?.length ? `${e.staff.length === 1 ? "1 Person" : `${e.staff.length} Personen`}${hours > 0 ? `, zusammen ${number(hours)} Std.` : ""}` : "",
			work: (e.work ?? []).map((w) => ({ ...w, screedText: [w.screedType, w.thicknessMm ? `${w.thicknessMm} mm` : null].filter(Boolean).join(", "),
				areaText: w.areaSquareMeters != null ? `${number(w.areaSquareMeters)} m²` : "" })),
			media: this.mediaRefs([...(e.photoFileIds ?? []), ...(e.videoFileIds ?? []), ...photoValues]),
			attachments,
			deliveries: (e.deliveries ?? []).map((d) => ({ title: [d.quantity != null ? number(d.quantity) : null, d.unit, d.material].filter(Boolean).join(" "),
				description: [d.supplier, d.deliveryNote ? `Lieferschein ${d.deliveryNote}` : null].filter(Boolean).join(", ") })),
			weatherText: weather,
			signedText: e.hasSignature ? `Unterschrieben von ${e.signedByName ?? "unbekannt"}${e.signedAt ? ` am ${dateTime(e.signedAt)}` : ""}` : "",
		});
		this.updateTitle();
		this.updateNav();
		const dialog = this.dayDialog();
		if (!dialog.isOpen()) {
			// Großzügig auf großen Bildschirmen, auf Telefonbreite bildschirmfüllend.
			dialog.setStretch(window.innerWidth < 600);
			dialog.open();
		} else if (fresh) {
			dialog.getDomRef()?.querySelector(".sapMDialogSection")?.scrollTo({ top: 0 });
		}
		this.setQuery({ tag: e.day });
	}

	private updateTitle(): void {
		const m = this.dy();
		const day = longDay(m.getProperty("/detail/day") as string);
		m.setProperty("/title", m.getProperty("/editing") ? `${day}: ergänzen` : day);
	}

	private detail(): Row {
		return this.dy().getProperty("/detail") as Row;
	}

	onMedia(event: Event): void {
		const ref = (event.getSource() as Control).getBindingContext("dy")?.getObject() as MediaRef;
		const list = (this.dy().getProperty("/detail/media") as MediaRef[]).map((r) => this.files.find((f) => f.id === r.id)).filter((f): f is FileResponse => !!f);
		openLightbox(list, list.findIndex((f) => f.id === ref.id));
	}

	onAttachment(event: Event): void {
		const file = (event.getSource() as Control).getBindingContext("dy")?.getObject() as FileResponse;
		const docs = this.dy().getProperty("/detail/attachments") as FileResponse[];
		openPreview({ files: docs, index: Math.max(0, docs.findIndex((d) => d.id === file.id)),
			context: akteContextOf((this.v().getModel("akte") as JSONModel | undefined)?.getData() as Parameters<typeof akteContextOf>[0]) });
	}

	// Erfassen und bearbeiten

	/** „Foto oder Video hinzufügen“: hochladen und im Feld gleich auswählen (wie in der Dokumentation bisher). */
	private upload(dialog: Dialog, field: MultiComboBox): Control[] {
		const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiTinyMarginTop");
		const input = document.createElement("input");
		input.type = "file";
		input.accept = "image/*,video/mp4,video/quicktime";
		input.multiple = true;
		input.addEventListener("change", async () => {
			const files = [...(input.files ?? [])];
			input.value = "";
			if (!files.length) return;
			strip.setVisible(false);
			dialog.setBusy(true);
			const problems: string[] = [];
			try {
				for (const file of files) {
					const problem = diaryMediaProblem(file);
					if (problem) {
						problems.push(problem);
						continue;
					}
					const durationSeconds = kindOf(file.type || guessType(file.name)) === "video" ? await videoDuration(file) : null;
					const uploaded = await uploadFile(file, { bauakteId: this.bauakteId, caption: "Bautagebuch", durationSeconds });
					this.files.push(uploaded);
					const [option] = diaryMediaOptions([uploaded]);
					field.addItem(new ListItem({ key: option.key, text: option.text, additionalText: option.additionalText }));
					field.setSelectedKeys([...field.getSelectedKeys(), uploaded.id]);
				}
			} catch (error) {
				problems.push(error instanceof Error ? error.message : String(error));
			} finally {
				dialog.setBusy(false);
				akte.invalidate(this.bauakteId, "files");
			}
			if (problems.length) {
				strip.setText(problems.join(" "));
				strip.setVisible(true);
			}
		});
		return [
			new Button({ text: "Foto oder Video hinzufügen", icon: "sap-icon://add-photo", press: () => input.click() }).addStyleClass("sapUiSmallMarginBegin sapUiTinyMarginTop"),
			strip,
		];
	}

	private mediaOptions(): Option[] {
		return diaryMediaOptions(this.files.filter((f) => f.kind === "photo" || f.kind === "video"));
	}

	private async diaryForm(entry: DiaryEntry | null): Promise<void> {
		const b = this.bauakte();
		const saved = await openDiaryDialog({
			entry, schema: this.schema, objectType: (b?.project as { objectType?: string | null } | null | undefined)?.objectType ?? null,
			day: isoDay(new Date()), media: this.mediaOptions(), report: this.report,
			upload: (dialog, field) => this.upload(dialog, field),
			isVideo: (id) => this.files.some((f) => f.id === id && f.kind === "video"),
			save: async (values, day) => {
				if (entry) await syncPush("diary.update", entry.id, { changes: values, base: {} }, uuidv7());
				else await syncPush("diary.create", uuidv7(), { bauakteId: this.bauakteId, day, ...values }, uuidv7());
			},
		});
		if (saved) {
			this.toast(entry ? "Tagesbericht gespeichert" : "Tagesbericht erfasst");
			akte.invalidate(this.bauakteId, "diary");
		}
	}

	onAddDiary(): void {
		void this.diaryForm(null);
	}

	onEdit(): void {
		void this.diaryForm(this.detail());
	}

	/** Bearbeiten: Ergänzungen von Büro und Bauleitung im selben Fenster, Speichern und Abbrechen in der Fußleiste. */
	async onComplete(): Promise<void> {
		const entry = this.detail();
		const people = (await session.people().catch(() => [])).filter((p) => p.isActive).map((p) => p.displayName);
		this.stopEditing();
		this.editor = createDiaryOfficeEditor({ entry, sections: this.report.webSections, rooms: this.rooms?.rooms ?? [], people });
		(this.byId("diaryDetailEdit") as VBox).addItem(this.editor.content);
		this.dy().setProperty("/editing", true);
		this.updateTitle();
	}

	async onCompleteSave(): Promise<void> {
		const editor = this.editor;
		if (!editor) return;
		const result = editor.collect();
		if ("error" in result) return;
		const entry = this.detail();
		const dialog = this.dayDialog();
		dialog.setBusy(true);
		try {
			await syncPush("diary.update", entry.id, { changes: result.changes, base: {} }, uuidv7());
		} catch (error) {
			editor.showError(problemMessage(error));
			return;
		} finally {
			dialog.setBusy(false);
		}
		this.stopEditing();
		this.toast("Tagesbericht ergänzt");
		akte.invalidate(this.bauakteId, "diary");
	}

	async onCompleteCancel(): Promise<void> {
		if (await this.leaveEditing()) this.stopEditing();
	}

	/** Darf der Bearbeitungsbereich verlassen werden? Bei Änderungen nur nach Rückfrage. */
	private async leaveEditing(): Promise<boolean> {
		if (!this.editor?.dirty()) return true;
		return this.confirm("Die Änderungen an diesem Tagesbericht sind noch nicht gespeichert. Verwerfen?",
			{ title: "Ungespeicherte Änderungen", action: "Verwerfen", danger: true });
	}

	private stopEditing(): void {
		this.editor?.destroy();
		this.editor = null;
		this.dy().setProperty("/editing", false);
		if (this.dy().getProperty("/detail")) this.updateTitle();
	}

	async onReview(): Promise<void> {
		const entry = this.detail();
		const reviewed = !entry.reviewedAt;
		await this.run(() => syncPush("diary.update", entry.id, { changes: { reviewed }, base: {} }, uuidv7()),
			reviewed ? "Als geprüft markiert" : "Prüfvermerk aufgehoben");
		akte.invalidate(this.bauakteId, "diary");
	}

	async onDelete(): Promise<void> {
		const entry = this.detail();
		if (!(await this.confirm(`Tagesbericht vom ${date(entry.day)} löschen?`, { action: "Löschen", danger: true }))) return;
		await this.run(() => syncPush("diary.delete", entry.id, {}, uuidv7()), "Tagesbericht gelöscht");
		this.showDetail(null);
		akte.invalidate(this.bauakteId, "diary");
	}

	// Berichte

	private download(path: string, stored: boolean): void {
		const a = document.createElement("a");
		a.href = `/api/v1/${path}`;
		a.download = "";
		a.click();
		this.toast(stored ? "PDF wird erstellt und unter „Protokolle / Bautagebuch“ abgelegt …" : "PDF wird erstellt …");
		if (stored) setTimeout(() => akte.invalidate(this.bauakteId, "files"), 4000);
	}

	onDayPdf(): void {
		const e = this.detail();
		this.download(reportPath(this.bauakteId, { kind: "tagebuch", from: e.day, to: e.day, parts: REPORT_PARTS.map((p) => p.key) }), false);
	}

	onHindranceReport(): void {
		const m = this.dy();
		this.download(reportPath(this.bauakteId, { kind: "behinderungen", from: (m.getProperty("/from") as string) || null, to: (m.getProperty("/to") as string) || null,
			parts: [], store: true }), true);
	}

	/**
	 * Druckdialog: Art (Bautagebuch oder Behinderungsprotokoll), Zeitraum (Tag, Zeitraum, ganze Bauakte), Elemente mit Schnellauswahl, jeder Tag
	 * auf neuer Seite, in der Bauakte ablegen. Vorbelegt mit dem gefilterten Zeitraum der Übersicht.
	 */
	async onDiaryPrint(): Promise<void> {
		const m = this.dy();
		const today = isoDay(new Date());
		const days = (m.getProperty("/shown") as DiaryEntry[]).map((e) => e.day).sort();
		const from = String(m.getProperty("/from") || "") || (days[0] ?? addDays(today, -30));
		const to = String(m.getProperty("/to") || "") || (days[days.length - 1] ?? today);
		const partFields = REPORT_PARTS.map((p) => ({ key: `part_${p.key}`, label: p.label, type: "checkbox" as const }));
		const request = await openForm<ReportRequest>({
			title: "Bautagebuch drucken", width: "40rem", submitText: "PDF erstellen",
			initial: { kind: m.getProperty("/hindrances") ? "behinderungen" : "tagebuch", scope: from === to ? "day" : "range", from, to, preset: "all",
				pagePerDay: false, store: true, ...Object.fromEntries(REPORT_PARTS.map((p) => [`part_${p.key}`, true])) },
			fields: [
				{ key: "kind", label: "Bericht", type: "segmented", options: [{ key: "tagebuch", text: "Bautagebuch" }, { key: "behinderungen", text: "Behinderungsprotokoll" }] },
				{ key: "scope", label: "Umfang", type: "segmented", options: [{ key: "day", text: "Ein Tag" }, { key: "range", text: "Zeitraum" }, { key: "all", text: "Ganze Bauakte" }],
					onChange: (v, form) => {
						if (v === "all") { form.set("from", null); form.set("to", null); }
						if (v === "day") form.set("to", form.get("from") || today);
						if (v !== "all" && !form.get("from")) form.set("from", today);
						if (v === "range" && !form.get("to")) form.set("to", today);
					} },
				{ key: "from", label: "Von bzw. Tag", type: "date", onChange: (v, form) => { if (form.get("scope") === "day") form.set("to", v); } },
				{ key: "to", label: "Bis", type: "date" },
				{ key: "preset", label: "Auswahl", type: "segmented", options: Object.entries(REPORT_PRESETS).map(([key, p]) => ({ key, text: p.label })),
					onChange: (v, form) => {
						const parts = REPORT_PRESETS[String(v)]?.parts ?? [];
						for (const p of REPORT_PARTS) form.set(`part_${p.key}`, parts.includes(p.key));
					} },
				{ key: "elements", label: "Elemente", type: "section" },
				...partFields,
				{ key: "options", label: "Optionen", type: "section" },
				{ key: "pagePerDay", label: "Jeden Tag auf neuer Seite", type: "switch" },
				{ key: "store", label: "In der Bauakte ablegen", type: "switch", help: "Unter Protokolle / Bautagebuch, je Druck eine neue Fassung." },
			],
			submit: async (v) => {
				const parts = REPORT_PARTS.map((p) => p.key).filter((k) => v[`part_${k}`]);
				if (v.kind === "tagebuch" && !parts.length) throw new Error("Bitte mindestens ein Element wählen.");
				const all = v.scope === "all";
				return { kind: v.kind as ReportRequest["kind"], from: all ? null : (v.from as string) || null, to: all ? null : (v.scope === "day" ? v.from : v.to) as string || null,
					parts, pagePerDay: !!v.pagePerDay, store: !!v.store };
			},
		});
		if (!request) return;
		this.download(reportPath(this.bauakteId, request), !!request.store);
	}
}

