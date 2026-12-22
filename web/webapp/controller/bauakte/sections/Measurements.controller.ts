import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Input from "sap/m/Input";
import type Table from "sap/m/Table";
import type ColumnListItem from "sap/m/ColumnListItem";
import { apiUrl, del, get, post, problemMessage, put } from "../../../util/api";
import { akte } from "../../../util/akteStore";
import { floorChoices } from "../../../util/floors";
import { openForm } from "../../../util/forms";
import { uuidv7 } from "../../../util/ids";
import { session } from "../../../util/session";
import { openPdf } from "../../../util/serverPdf";
import {
	decimals, figures, kinds, lengthKinds, newArea, newLine, rulesText, toAreas, toRows, withResult,
	type AreaRow, type LineRow, type Measurement, type MeasurementKind, type MeasurementSummary, type NormEdition,
} from "../../../util/measurements";
import type { ScreedTypeResponse } from "../../../util/models";

/** Pause nach der letzten Eingabe, bevor gespeichert und gerechnet wird. */
const SAVE_DELAY = 500;

/** Digitales Aufmaß: Liste je Bauakte und ein geöffnetes Aufmaß, das jede Eingabe selbst speichert. @namespace estrichone.controller.bauakte.sections */
export default class Measurements extends SectionBase {
	protected watches = ["measurements"];
	private sheet: Measurement | null = null;
	private timer: ReturnType<typeof setTimeout> | undefined;
	private saving: Promise<void> = Promise.resolve();
	private dirty = false;

	protected init(): void {
		const model = new JSONModel({ list: [], open: false, areas: [], figures: [], kinds, lengthKinds, floors: [], types: [], problem: "", saveText: "" });
		model.setSizeLimit(5000);
		this.v().setModel(model, "ms");
	}

	private ms(): JSONModel {
		return this.v().getModel("ms") as JSONModel;
	}

	async show(bauakteId: string): Promise<void> {
		if (bauakteId !== this.bauakteId) this.close();
		await super.show(bauakteId);
	}

	protected async load(): Promise<void> {
		const id = this.bauakteId;
		const [list, rooms, types] = await Promise.all([get<MeasurementSummary[]>(`bauakten/${id}/measurements`), akte.rooms(id),
			get<ScreedTypeResponse[]>("screed-types")]);
		if (id !== this.bauakteId) return;
		const m = this.ms();
		m.setProperty("/list", list.map((s) => ({ ...s, volumeText: `${decimals(s.volume)} m³` })));
		m.setProperty("/floors", floorChoices(this.bauakte()?.project?.floors, rooms.rooms.map((r) => r.floor), null));
		m.setProperty("/types", [...new Set(types.filter((t) => t.isActive).map((t) => t.name))]);
		m.setProperty("/canEdit", this.writable() && session.has("measurements.edit"));
	}

	private apply(sheet: Measurement, expanded?: ReadonlySet<string>): void {
		this.sheet = sheet;
		const m = this.ms();
		const open = expanded ?? new Set((m.getProperty("/areas") as AreaRow[]).filter((a) => a.expanded).map((a) => a.id));
		m.setProperty("/sheet", sheet);
		m.setProperty("/areas", toRows(sheet, open));
		this.applyResult(sheet);
		m.setProperty("/open", true);
	}

	private applyResult(sheet: Measurement): void {
		const m = this.ms();
		const canEdit = m.getProperty("/canEdit") === true;
		m.setProperty("/figures", figures(sheet.result));
		m.setProperty("/rulesText", rulesText(sheet.rules));
		m.setProperty("/editable", canEdit && sheet.status === "draft");
		m.setProperty("/canApply", canEdit && session.has("bauakten.edit") && sheet.areas.length > 0);
	}

	private close(): void {
		clearTimeout(this.timer);
		if (this.dirty) void this.save();
		this.sheet = null;
		this.ms().setProperty("/open", false);
		this.ms().setProperty("/problem", "");
		this.ms().setProperty("/saveText", "");
	}

	private changed(): void {
		if (!this.sheet || this.sheet.status === "final") return;
		this.dirty = true;
		this.ms().setProperty("/saveText", "Wird gespeichert …");
		clearTimeout(this.timer);
		this.timer = setTimeout(() => void this.save(), SAVE_DELAY);
	}

	/** Speichern nacheinander (jede Antwort liefert die nächste Version); während des Speicherns Getipptes bleibt stehen. */
	private save(): Promise<void> {
		const target = this.sheet?.id;
		this.saving = this.saving.then(async () => {
			const sheet = this.sheet;
			if (!sheet || sheet.id !== target || !this.dirty) return;
			this.dirty = false;
			const m = this.ms();
			try {
				const saved = await put<Measurement>(`measurements/${sheet.id}`, {
					version: sheet.version, title: sheet.title, measuredOn: sheet.measuredOn, basis: sheet.basis, note: sheet.note, normId: sheet.rules.normId,
					areas: toAreas(m.getProperty("/areas") as AreaRow[]),
				});
				if (this.sheet?.id !== saved.id) return;
				this.sheet = saved;
				m.setProperty("/problem", "");
				m.setProperty("/sheet", saved);
				const rows = m.getProperty("/areas") as AreaRow[];
				if (!this.dirty) m.setProperty("/areas", rows.map((a) => withResult(a, saved.result.areas.find((r) => r.id === a.id))));
				this.applyResult(saved);
				if (!this.dirty) m.setProperty("/saveText", "Gespeichert");
			} catch (error) {
				this.dirty = true;
				m.setProperty("/saveText", "Nicht gespeichert");
				m.setProperty("/problem", problemMessage(error));
			}
		});
		return this.saving;
	}

	/** Offene Eingaben sichern, bevor etwas anderes mit dem Aufmaß geschieht. Ergebnis false: nicht gespeichert. */
	private async flush(): Promise<boolean> {
		clearTimeout(this.timer);
		await this.save();
		return !this.dirty;
	}

	onChange(): void {
		this.changed();
	}

	private rowContext(event: Event): { path: string; row: unknown } {
		const context = (event.getSource() as Control).getBindingContext("ms")!;
		return { path: context.getPath(), row: context.getObject() };
	}

	onKind(event: Event): void {
		const { path, row } = this.rowContext(event);
		const line = row as LineRow;
		if (line.kind === "interruption" && !line.target) this.ms().setProperty(`${path}/target`, "edgeStrip");
		this.changed();
	}

	private addLine(path: string, kind: MeasurementKind, focus: Table | undefined): void {
		const m = this.ms();
		m.setProperty(`${path}/lines`, [...m.getProperty(`${path}/lines`) as LineRow[], newLine(kind)]);
		this.changed();
		setTimeout(() => {
			const items = focus?.getItems() as ColumnListItem[] | undefined;
			(items?.[items.length - 1]?.getCells()[3] as Input | undefined)?.focus();
		}, 50);
	}

	onAddLine(event: Event): void {
		const button = event.getSource() as Control;
		const panel = button.getParent()?.getParent() as unknown as { getContent(): Control[] };
		this.addLine(this.rowContext(event).path, button.data("kind") as MeasurementKind, panel.getContent().find((c) => c.isA("sap.m.Table")) as Table | undefined);
	}

	/** Enter im Rechenansatz: nächste Zeile derselben Art. */
	onNextLine(event: Event): void {
		const { path, row } = this.rowContext(event);
		const line = row as LineRow;
		if (!line.expression.trim()) return;
		const area = path.replace(/\/lines\/\d+$/, "");
		const lines = this.ms().getProperty(`${area}/lines`) as LineRow[];
		if (lines[lines.length - 1] === line) this.addLine(area, line.kind, (event.getSource() as Control).getParent()?.getParent() as Table);
	}

	onRemoveLine(event: Event): void {
		const { path, row } = this.rowContext(event);
		const area = path.replace(/\/lines\/\d+$/, "");
		this.ms().setProperty(`${area}/lines`, (this.ms().getProperty(`${area}/lines`) as LineRow[]).filter((l) => l !== row));
		this.changed();
	}

	onAddArea(): void {
		const m = this.ms();
		const areas = m.getProperty("/areas") as AreaRow[];
		m.setProperty("/areas", [...areas, newArea(`Fläche ${areas.length + 1}`, areas[areas.length - 1]?.floor ?? "")]);
		this.changed();
	}

	async onRemoveArea(event: Event): Promise<void> {
		const { row } = this.rowContext(event);
		const area = row as AreaRow;
		if (area.lines.some((l) => l.expression.trim()) && !(await this.confirm(`„${area.title}“ mit allen Zeilen entfernen?`, { action: "Entfernen", danger: true }))) return;
		this.ms().setProperty("/areas", (this.ms().getProperty("/areas") as AreaRow[]).filter((a) => a.id !== area.id));
		this.changed();
	}

	private async open(id: string): Promise<void> {
		const sheet = await this.run(() => get<Measurement>(`measurements/${id}`));
		// Wenige Flächen gleich aufgeklappt, bei vielen nur die erste.
		if (sheet) this.apply(sheet, new Set(sheet.areas.slice(0, sheet.areas.length <= 3 ? 3 : 1).map((a) => a.id)));
	}

	onOpen(event: Event): void {
		void this.open((this.rowContext(event).row as MeasurementSummary).id);
	}

	async onBack(): Promise<void> {
		if (!(await this.flush()) && !(await this.confirm("Die letzten Eingaben sind nicht gespeichert. Trotzdem verlassen?", { action: "Verlassen", danger: true }))) return;
		this.dirty = false;
		this.close();
		await this.reload();
	}

	async onCreate(): Promise<void> {
		const rooms = (await akte.rooms(this.bauakteId)).rooms.length;
		const created = await openForm<Measurement>({
			title: "Aufmaß anlegen", submitText: "Anlegen", initial: { basis: "site", fromRooms: rooms > 0 },
			fields: [
				{ key: "title", label: "Bezeichnung", placeholder: "z. B. Aufmaß Erdgeschoss", maxLength: 200 },
				{ key: "basis", label: "Grundlage", type: "segmented", options: [{ key: "site", text: "Baustelle" }, { key: "plan", text: "Zeichnung" }] },
				...(rooms ? [{ key: "fromRooms", label: "Räume der Bauakte übernehmen", type: "switch" as const, help: rooms === 1 ? "1 Raum mit Fläche und Aufbau" : `${rooms} Räume mit Fläche und Aufbau` }] : []),
			],
			submit: (v) => post<Measurement>(`bauakten/${this.bauakteId}/measurements`, { id: uuidv7(), title: v.title || null, measuredOn: null, basis: v.basis, fromRooms: !!v.fromRooms }),
		});
		if (created) await this.open(created.id);
	}

	async onDetails(): Promise<void> {
		if (!(await this.flush()) || !this.sheet) return;
		const sheet = this.sheet;
		const norms = (await this.run(() => get<NormEdition[]>("norms")) ?? []).filter((n) => n.billingBasis || n.id === sheet.rules.normId);
		const saved = await openForm<Measurement>({
			title: "Angaben zum Aufmaß", initial: { ...sheet, normId: sheet.rules.normId },
			fields: [
				{ key: "title", label: "Bezeichnung", required: true, maxLength: 200 },
				{ key: "measuredOn", label: "Aufgemessen am", type: "date", required: true },
				{ key: "basis", label: "Grundlage", type: "segmented", options: [{ key: "site", text: "Baustelle" }, { key: "plan", text: "Zeichnung" }] },
				{ key: "normId", label: "Abrechnungsregeln", type: "select", required: true, options: norms.map((n) => ({ key: n.id, text: `${n.standard}:${n.edition}` })),
					help: "Nur gültige Ausgaben. Das Aufmaß behält seine Ausgabe, auch wenn später eine neue erscheint." },
				{ key: "note", label: "Bemerkungen", type: "textarea", rows: 3, maxLength: 4000 },
			],
			submit: (v) => put<Measurement>(`measurements/${sheet.id}`, { version: sheet.version, title: v.title, measuredOn: v.measuredOn, basis: v.basis, note: v.note || null, normId: v.normId,
				areas: sheet.areas }),
		});
		if (saved) this.apply(saved);
	}

	async onFinalize(): Promise<void> {
		if (!(await this.flush()) || !this.sheet) return;
		const id = this.sheet.id;
		if (!(await this.confirm("Aufmaß abschließen? Das Aufmaßblatt wird als PDF in den Dokumenten der Bauakte abgelegt. Änderungen sind danach erst nach dem Wiederöffnen möglich.", { action: "Abschließen" }))) return;
		const done = await this.run(() => post<Measurement>(`measurements/${id}/finalize`), "Aufmaß abgeschlossen und in den Dokumenten abgelegt.");
		if (done) {
			this.apply(done);
			akte.invalidate(this.bauakteId, "files");
		}
	}

	async onReopen(): Promise<void> {
		const sheet = await this.run(() => post<Measurement>(`measurements/${this.sheet!.id}/reopen`), "Aufmaß wieder geöffnet.");
		if (sheet) this.apply(sheet);
	}

	async onApplyRooms(): Promise<void> {
		if (!(await this.flush()) || !this.sheet) return;
		const id = this.sheet.id;
		if (!(await this.confirm("Flächen, Dicken und Estricharten in „Räume und Flächen“ übernehmen? Verknüpfte Räume werden aktualisiert, neue Räume angelegt.", { action: "Übernehmen" }))) return;
		const sheet = await this.run(() => post<Measurement>(`measurements/${id}/apply-rooms`), "Flächen in die Räume übernommen.");
		if (sheet) {
			this.apply(sheet);
			akte.invalidate(this.bauakteId, "rooms");
		}
	}

	async onDelete(): Promise<void> {
		if (!this.sheet || !(await this.confirm(`Aufmaß „${this.sheet.title}“ löschen?`, { action: "Löschen", danger: true }))) return;
		clearTimeout(this.timer);
		await this.saving;
		const id = this.sheet.id;
		await this.run(async () => {
			await del(`measurements/${id}`);
			this.dirty = false;
			this.close();
			await this.load();
		}, "Aufmaß gelöscht.");
	}

	async onPdf(): Promise<void> {
		const id = this.sheet!.id;
		if (!openPdf(apiUrl(`measurements/${id}/sheet.pdf`), () => this.flush())) this.toast("Der Browser hat das neue Fenster blockiert.", { type: "warning" });
	}

	async onExcel(): Promise<void> {
		if (await this.flush()) window.location.assign(apiUrl(`measurements/${this.sheet!.id}/sheet.xlsx`));
	}
}
