import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import type JSONContext from "sap/ui/model/Context";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type SegmentedButton from "sap/m/SegmentedButton";
import type PlanViewer from "../../../control/PlanViewer";
import { get, post, problemMessage, put } from "../../../util/api";
import { akte } from "../../../util/akteStore";
import { akteContextOf } from "../../../util/akteHeader";
import { documentRows, fileIcon, type DocumentRow } from "../../../util/documents";
import { floorChoices } from "../../../util/floors";
import { openForm } from "../../../util/forms";
import { uuidv7 } from "../../../util/ids";
import { documentCategories } from "../../../util/labels";
import { session } from "../../../util/session";
import { openUploadDialog } from "../../../util/uploadDialog";
import type { Measurement, MeasurementSummary } from "../../../util/measurements";
import {
	distance, emptyPlan, isPlanFile, measure, metersPerPoint, nextName, parseMeters, scaleOf, shapeTexts, toMeasurementAreas,
	type PlanData, type PlanMarkup, type PlanPoint, type PlanShape, type PlanSummary, type PlanTool, type ShapeKind,
} from "../../../util/plans";

const SAVE_DELAY = 500;
const MAX_UNDO = 50;

interface ShapeRow { id: string; name: string; floor: string; valueText: string; icon: string; kind: ShapeKind; page: number }

/** Digitale Baupläne: Dokumente der Bauakte öffnen, Maßstab setzen, messen, markieren und Flächen in das Aufmaß übernehmen. @namespace estrichone.controller.bauakte.sections */
export default class Plans extends SectionBase {
	protected watches = ["files"];
	private file: DocumentRow | null = null;
	private data: PlanData = emptyPlan();
	private version = 0;
	private undo: PlanData[] = [];
	private timer: ReturnType<typeof setTimeout> | undefined;
	private saving: Promise<void> = Promise.resolve();
	private dirty = false;

	protected init(): void {
		const model = new JSONModel({ list: [], onlyPlans: true, open: false, shapes: [], tool: "select", page: 1, pages: 1, hint: "", problem: "", saveText: "" });
		model.setSizeLimit(5000);
		this.v().setModel(model, "pl");
	}

	private pl(): JSONModel {
		return this.v().getModel("pl") as JSONModel;
	}

	private viewer(): PlanViewer {
		return this.byId("planViewer") as unknown as PlanViewer;
	}

	async show(bauakteId: string): Promise<void> {
		if (bauakteId !== this.bauakteId) {
			await this.flush();
			this.close();
		}
		await super.show(bauakteId);
	}

	protected async load(): Promise<void> {
		const id = this.bauakteId;
		const [files, rooms, summaries] = await Promise.all([akte.files(id), akte.rooms(id), get<PlanSummary[]>(`bauakten/${id}/plans`)]);
		if (id !== this.bauakteId) return;
		const counts = new Map(summaries.map((s) => [s.fileId, s.shapes]));
		const rows = documentRows(files).filter((f) => !f.superseded && isPlanFile(f.contentType));
		const plans = rows.filter((f) => f.categoryKey === "plan");
		const m = this.pl();
		m.setProperty("/all", rows.map((r) => ({ ...r, categoryText: documentCategories[r.categoryKey].text, shapes: counts.get(r.id) ?? 0,
			versionText: r.versionCount > 1 ? `Fassung ${r.versionNumber}` : "", icon: fileIcon(r.contentType, r.originalName) })));
		// Ohne eigene Pläne gleich alle Dokumente zeigen, sonst wirkt der Reiter leer.
		if (!m.getProperty("/loaded")) m.setProperty("/onlyPlans", plans.length > 0 || rows.length === 0);
		m.setProperty("/loaded", true);
		m.setProperty("/floors", floorChoices(this.bauakte()?.project?.floors, rooms.rooms.map((r) => r.floor), null));
		m.setProperty("/canEdit", this.writable() && session.has("plans.edit"));
		m.setProperty("/canUpload", this.writable() && session.has("files.upload"));
		m.setProperty("/canMeasure", this.writable() && session.has("measurements.edit") && session.moduleOn("measurements"));
		this.filter();
	}

	private filter(): void {
		const m = this.pl();
		const all = m.getProperty("/all") as (DocumentRow & { shapes: number })[];
		m.setProperty("/list", m.getProperty("/onlyPlans") ? all.filter((r) => r.categoryKey === "plan" || r.shapes > 0) : all);
	}

	onFilter(event: Event): void {
		this.pl().setProperty("/onlyPlans", (event.getSource() as SegmentedButton).getSelectedKey() === "plans");
		this.filter();
	}

	onUpload(): void {
		openUploadDialog({
			title: "Plan hochladen", bauakteId: this.bauakteId, kind: "documents", category: "plan", folder: null,
			context: akteContextOf((this.v().getModel("akte") as JSONModel | undefined)?.getData() as Parameters<typeof akteContextOf>[0]),
			onUploaded: (count) => {
				this.toast(`${count} ${count === 1 ? "Datei" : "Dateien"} hochgeladen.`);
				akte.invalidate(this.bauakteId, "files");
			},
		});
	}

	async onOpen(event: Event): Promise<void> {
		const row = ((event.getSource() as Control).getBindingContext("pl") as JSONContext).getObject() as DocumentRow;
		const markup = await this.run(() => get<PlanMarkup>(`plans/${row.id}`));
		if (!markup) return;
		// Neue Fassung ohne Messungen: die der letzten gemessenen Vorfassung anbieten.
		const measured = new Set((await this.run(() => get<PlanSummary[]>(`bauakten/${this.bauakteId}/plans`)) ?? []).map((s) => s.fileId));
		const previous = markup.version === 0 ? row.chain.slice(row.chain.indexOf(row.id) + 1).find((id) => measured.has(id)) : undefined;
		this.file = row;
		this.data = markup.data;
		this.version = markup.version;
		this.undo = [];
		const m = this.pl();
		m.setProperty("/title", row.originalName);
		m.setProperty("/fileId", row.id);
		m.setProperty("/previous", previous ?? "");
		m.setProperty("/page", 1);
		m.setProperty("/pages", 1);
		m.setProperty("/pdf", row.contentType === "application/pdf");
		m.setProperty("/loadError", "");
		m.setProperty("/problem", "");
		m.setProperty("/saveText", "");
		m.setProperty("/open", true);
		this.setTool("select");
		this.refresh();
		this.v().setBusy(true);
		try {
			await this.viewer().open(`/api/v1/files/${row.id}/content`, row.contentType);
		} finally {
			this.v().setBusy(false);
		}
	}

	onOpened(event: Event): void {
		this.pl().setProperty("/pages", (event.getParameters() as { pages: number }).pages);
	}

	onFailed(): void {
		this.pl().setProperty("/loadError", "Der Plan lässt sich hier nicht anzeigen. Bitte das Dokument im Reiter „Dokumente“ öffnen.");
	}

	async onBack(): Promise<void> {
		if (!(await this.flush()) && !(await this.confirm("Die letzten Messungen sind nicht gespeichert. Trotzdem verlassen?", { action: "Verlassen", danger: true }))) return;
		this.close();
		await this.reload();
	}

	private close(): void {
		clearTimeout(this.timer);
		this.dirty = false;
		this.file = null;
		this.pl().setProperty("/open", false);
	}

	private page(): number {
		return this.pl().getProperty("/page") as number;
	}

	/** Liste, Summe und Zeichnung aus den Daten der aktuellen Seite aufbauen. */
	private refresh(): void {
		const m = this.pl();
		const page = this.page();
		const scale = scaleOf(this.data, page);
		const shapes = this.data.shapes.filter((s) => s.page === page);
		const values = new Map(shapes.map((s) => [s.id, measure(s, scale?.metersPerUnit)]));
		m.setProperty("/shapes", shapes.map((s): ShapeRow => ({
			id: s.id, name: s.name, floor: s.floor ?? "", kind: s.kind, page: s.page, icon: shapeTexts[s.kind].icon, valueText: values.get(s.id)!.text || s.note || "",
		})));
		const area = shapes.reduce((sum, s) => sum + (values.get(s.id)!.area ?? 0), 0);
		m.setProperty("/sumText", area > 0 ? `${area.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} m²` : "");
		m.setProperty("/scaleText", scale ? scale.label : "Kein Maßstab");
		m.setProperty("/hasScale", !!scale);
		m.setProperty("/canUndo", this.undo.length > 0);
		m.setProperty("/areaCount", this.data.shapes.filter((s) => s.kind === "area").length);
		this.viewer().setMetersPerUnit(scale?.metersPerUnit ?? 0).setShapes(shapes);
		this.hint();
	}

	private hint(points = 0, text = ""): void {
		const m = this.pl();
		const tool = m.getProperty("/tool") as PlanTool;
		const hints: Record<PlanTool, string> = {
			select: "", pin: "Auf die Stelle klicken.",
			scale: points ? "Jetzt auf das Ende der bekannten Strecke klicken." : "Auf den Anfang einer Strecke klicken, deren Länge Sie kennen, z. B. eine Maßkette.",
			area: points < 3 ? "Ecken der Fläche nacheinander anklicken." : "Weitere Ecken anklicken. Fertig mit Doppelklick oder Klick auf die erste Ecke.",
			length: points < 2 ? "Punkte der Strecke nacheinander anklicken." : "Fertig mit Doppelklick.",
		};
		m.setProperty("/hint", [text, hints[tool]].filter(Boolean).join("  "));
		m.setProperty("/points", points);
	}

	onDrawing(event: Event): void {
		const { points, text } = event.getParameters() as { points: number; text: string };
		this.hint(points, text);
	}

	private setTool(tool: PlanTool): void {
		this.pl().setProperty("/tool", tool);
		this.viewer().setTool(tool);
		this.hint();
	}

	onTool(event: Event): void {
		const tool = (event.getSource() as SegmentedButton).getSelectedKey() as PlanTool;
		// Ohne Maßstab ergibt eine Messung keine Zahl: erst den Maßstab festlegen.
		if ((tool === "area" || tool === "length") && !scaleOf(this.data, this.page())) {
			this.toast("Bitte zuerst den Maßstab festlegen.");
			this.setTool("scale");
			return;
		}
		this.setTool(tool);
	}

	onFinishDrawing(): void {
		this.viewer().finishDrawing();
	}

	onCancelDrawing(): void {
		this.viewer().cancelDrawing();
	}

	onZoomIn(): void {
		this.viewer().zoomBy(1.4);
	}

	onZoomOut(): void {
		this.viewer().zoomBy(1 / 1.4);
	}

	onFit(): void {
		this.viewer().fit();
	}

	private async goTo(page: number): Promise<void> {
		const m = this.pl();
		if (page < 1 || page > (m.getProperty("/pages") as number) || page === this.page()) return;
		m.setProperty("/page", page);
		this.viewer().setShapes([]);
		await this.viewer().showPage(page);
		this.refresh();
	}

	onPreviousPage(): void {
		void this.goTo(this.page() - 1);
	}

	onNextPage(): void {
		void this.goTo(this.page() + 1);
	}

	private change(data: PlanData): void {
		this.undo = [...this.undo.slice(1 - MAX_UNDO), this.data];
		this.data = data;
		this.changed();
	}

	private changed(): void {
		this.refresh();
		this.dirty = true;
		this.pl().setProperty("/saveText", "Wird gespeichert …");
		clearTimeout(this.timer);
		this.timer = setTimeout(() => void this.save(), SAVE_DELAY);
	}

	onUndo(): void {
		const before = this.undo.pop();
		if (!before) return;
		this.data = before;
		this.changed();
	}

	private save(): Promise<void> {
		const target = this.file?.id;
		this.saving = this.saving.then(async () => {
			if (!this.file || this.file.id !== target || !this.dirty) return;
			this.dirty = false;
			const m = this.pl();
			try {
				const saved = await put<PlanMarkup>(`plans/${target}`, { version: this.version, data: this.data });
				if (this.file?.id !== target) return;
				this.version = saved.version;
				m.setProperty("/problem", "");
				if (!this.dirty) m.setProperty("/saveText", "Gespeichert");
			} catch (error) {
				if (this.file?.id !== target) return;
				this.dirty = true;
				m.setProperty("/saveText", "Nicht gespeichert");
				m.setProperty("/problem", problemMessage(error));
			}
		});
		return this.saving;
	}

	/** Offene Änderungen sofort speichern; falsch, wenn etwas ungespeichert blieb. */
	private async flush(): Promise<boolean> {
		clearTimeout(this.timer);
		await this.save();
		return !this.dirty;
	}

	async onDrawn(event: Event): Promise<void> {
		const { tool, points } = event.getParameters() as { tool: PlanTool; points: PlanPoint[] };
		if (tool === "scale") return this.askLength(distance(points[0], points[1]));
		if (tool === "select") return;
		const shape: PlanShape = { id: uuidv7(), page: this.page(), kind: tool, points, name: nextName(this.data.shapes, tool), floor: this.lastFloor(), note: null, color: null };
		this.change({ ...this.data, shapes: [...this.data.shapes, shape] });
		if (tool !== "length") await this.edit(shape.id);
	}

	/** Meist liegt ein Plan je Geschoss vor: das zuletzt gewählte weiterverwenden. */
	private lastFloor(): string | null {
		return [...this.data.shapes].reverse().find((s) => s.page === this.page() && s.floor)?.floor ?? null;
	}

	private setScale(metersPerUnit: number, label: string): void {
		const page = this.page();
		this.change({ ...this.data, scales: [...this.data.scales.filter((s) => s.page !== page), { page, metersPerUnit, label }] });
		this.setTool("select");
	}

	private async askLength(units: number): Promise<void> {
		const meters = await openForm<number>({
			title: "Maßstab festlegen", submitText: "Übernehmen", initial: {},
			fields: [{ key: "length", label: "Länge der Strecke in Metern", required: true, placeholder: "z. B. 5,25",
				validate: (v) => (parseMeters(String(v ?? "")) === null ? "Bitte eine Länge größer null eingeben." : null),
				help: "Je länger die Strecke, desto genauer werden die Messungen." }],
			submit: (v) => Promise.resolve(parseMeters(String(v.length))!),
		});
		if (meters && units > 0) this.setScale(meters / units, `Über ${meters.toLocaleString("de-DE")} m`);
	}

	async onScaleRatio(): Promise<void> {
		const ratio = await openForm<number>({
			title: "Maßstab aus dem Plan", submitText: "Übernehmen", initial: { ratio: "100" },
			intro: "Gilt nur, wenn das PDF in Originalgröße vorliegt. Bitte danach eine bekannte Strecke nachmessen.",
			fields: [{ key: "ratio", label: "Maßstab", type: "select", required: true, options: ["10", "20", "25", "50", "75", "100", "200", "250", "500"].map((key) => ({ key, text: `1:${key}` })) }],
			submit: (v) => Promise.resolve(Number(v.ratio)),
		});
		if (ratio) this.setScale(metersPerPoint(ratio), `1:${ratio}`);
	}

	private async edit(id: string): Promise<void> {
		const shape = this.data.shapes.find((s) => s.id === id);
		if (!shape) return;
		const saved = await openForm<Partial<PlanShape>>({
			title: shapeTexts[shape.kind].text, initial: { name: shape.name, floor: shape.floor ?? "", note: shape.note ?? "" },
			fields: [
				{ key: "name", label: "Bezeichnung", required: true, maxLength: 80, placeholder: "z. B. Wohnzimmer" },
				{ key: "floor", label: "Geschoss", type: "combo", options: (this.pl().getProperty("/floors") as string[]).map((f) => ({ key: f, text: f })) },
				{ key: "note", label: "Bemerkung", type: "textarea", rows: 3, maxLength: 500 },
			],
			submit: (v) => Promise.resolve({ name: String(v.name).trim(), floor: String(v.floor ?? "").trim() || null, note: String(v.note ?? "").trim() || null }),
		});
		if (saved) this.change({ ...this.data, shapes: this.data.shapes.map((s) => (s.id === id ? { ...s, ...saved } : s)) });
	}

	private select(id: string): void {
		this.pl().setProperty("/selected", id);
		this.viewer().setSelected(id);
	}

	onShapePress(event: Event): void {
		const { id } = event.getParameters() as { id: string };
		const again = id && id === this.pl().getProperty("/selected");
		this.select(id);
		if (again && this.pl().getProperty("/canEdit")) void this.edit(id);
	}

	private row(event: Event): ShapeRow {
		return ((event.getSource() as Control).getBindingContext("pl") as JSONContext).getObject() as ShapeRow;
	}

	onRowPress(event: Event): void {
		const row = this.row(event);
		this.select(row.id);
		const shape = this.data.shapes.find((s) => s.id === row.id);
		if (shape) this.viewer().reveal(shape);
	}

	onEditShape(event: Event): void {
		void this.edit(this.row(event).id);
	}

	onDeleteShape(event: Event): void {
		const row = this.row(event);
		this.change({ ...this.data, shapes: this.data.shapes.filter((s) => s.id !== row.id) });
		this.toast(`„${row.name}“ gelöscht. „Rückgängig“ holt sie zurück.`);
	}

	async onAdoptPrevious(): Promise<void> {
		const previous = await this.run(() => get<PlanMarkup>(`plans/${this.pl().getProperty("/previous") as string}`));
		if (!previous) return;
		this.change(previous.data);
		this.pl().setProperty("/previous", "");
		this.toast("Messungen übernommen. Bitte prüfen, ob sie zur neuen Fassung passen.");
	}

	onDismissPrevious(): void {
		this.pl().setProperty("/previous", "");
	}

	async onToMeasurement(): Promise<void> {
		if (!(await this.flush())) return;
		const areas = this.data.shapes.filter((s) => s.kind === "area").map((s) => ({ shape: s, value: measure(s, scaleOf(this.data, s.page)?.metersPerUnit) })).filter((a) => a.value.area !== null);
		if (!areas.length) {
			this.toast("Keine Fläche mit Maßstab vorhanden.", { type: "warning" });
			return;
		}
		const drafts = (await this.run(() => get<MeasurementSummary[]>(`bauakten/${this.bauakteId}/measurements`)) ?? []).filter((s) => s.status === "draft");
		const result = await openForm<Measurement>({
			title: "Flächen in das Aufmaß übernehmen", submitText: "Übernehmen", initial: { target: "new", areas: areas.map((a) => a.shape.id), edges: true },
			fields: [
				{ key: "target", label: "Ziel", type: "select", required: true, options: [{ key: "new", text: "Neues Aufmaß" }, ...drafts.map((d) => ({ key: d.id, text: `Nr. ${d.number}, ${d.title}` }))] },
				{ key: "areas", label: "Flächen", type: "checks", required: true, options: areas.map((a) => ({ key: a.shape.id, text: `${a.shape.name}, ${a.value.text}` })) },
				{ key: "edges", label: "Umfang als Randdämmstreifen übernehmen", type: "switch" },
			],
			submit: async (v) => {
				const added = toMeasurementAreas(this.data, v.areas as string[], !!v.edges);
				const sheet = v.target === "new"
					? await post<Measurement>(`bauakten/${this.bauakteId}/measurements`, { id: uuidv7(), title: `Aufmaß ${this.file!.originalName.replace(/\.[^.]+$/, "")}`.slice(0, 200), measuredOn: null, basis: "plan", fromRooms: false })
					: await get<Measurement>(`measurements/${v.target as string}`);
				return put<Measurement>(`measurements/${sheet.id}`, { version: sheet.version, title: sheet.title, measuredOn: sheet.measuredOn, basis: sheet.basis, note: sheet.note,
					normId: sheet.rules.normId, areas: [...sheet.areas, ...added] });
			},
		});
		if (result) {
			akte.invalidate(this.bauakteId, "measurements");
			this.toast(`Flächen in „${result.title}“ übernommen.`);
		}
	}
}
