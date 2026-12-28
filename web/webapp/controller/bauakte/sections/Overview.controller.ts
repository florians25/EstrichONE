import SectionBase from "./SectionBase";
import { get, post, problemMessage } from "../../../util/api";
import EventBus from "sap/ui/core/EventBus";
import { siteLocationInfo } from "../../../util/siteLocation";
import { fileIcon } from "../../../util/documents";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { akte } from "../../../util/akteStore";
import { saveBauakte } from "../../../util/bauakte";
import { isoDay, parseDay } from "../../../util/days";
import { cmNumber, date, dateTime } from "../../../util/format";
import { assignmentKinds, bauaktePhase, phaseOf } from "../../../util/labels";
import type { BauakteDetail, FileResponse } from "../../../util/models";
import { navTo } from "../../../util/navigation";
import { session } from "../../../util/session";
import { openLightbox } from "../../../util/lightbox";
import { fileMedia } from "../../../util/media";
import { openActivityDialog } from "../../../util/activityDialog";
import { akteContextOf } from "../../../util/akteHeader";
import { openForm } from "../../../util/forms";
import { openMapDialog } from "../../../util/mapDialog";
import { bauakteSchema, formFields, initialValues, writeValues } from "../../../util/formSchema";
import { SITE_NOTES_PLACEHOLDER, type FreeTextBlock } from "../../../util/freeText";
import { MAX_FIELD_PHOTOS, pickImages } from "../../../util/sitePhotos";
import { uploadFile } from "../../../util/upload";
import MessageBox from "sap/m/MessageBox";
import { routeTo } from "../../../util/route";

/** Übersicht: Objektbilder, Standort (im Büro per Klick setzen), Kennzahlen, Notizen, Aufgaben, Stammdaten, Aktivitäten. @namespace estrichone.controller.bauakte.sections */
export default class Overview extends SectionBase {
	protected watches = ["files", "work", "notes", "inspections", "planning", "diary", "history", "rooms"];
	private photos: FileResponse[] = [];
	private locationTimer: ReturnType<typeof setTimeout> | undefined;
	private locationPolls = 0;

	protected init(): void {
		const model = new JSONModel({ hero: [], upcoming: [], markers: [], picking: false, picked: null, hasLocation: false, locationInfo: null, pinned: [], work: [], activity: [], approvals: [], latestDocs: [] });
		model.setSizeLimit(1000);
		this.v().setModel(model, "ov");
	}

	private ov(): JSONModel {
		return this.v().getModel("ov") as JSONModel;
	}

	protected onBauakteUpdated(b: BauakteDetail): void {
		this.location(b);
	}

	private location(b: BauakteDetail | undefined, picked: [number, number] | null = null): void {
		// Beim ersten Öffnen kann der Abschnitt vor der Bauakte geladen sein; load() holt den Standort nach.
		if (!b) return;
		const m = this.ov();
		const position = picked ?? (b.latitude !== null && b.longitude !== null ? [b.latitude, b.longitude] as [number, number] : null);
		m.setProperty("/hasLocation", !!position);
		m.setProperty("/markers", position ? [{ id: b.id, latitude: position[0], longitude: position[1], color: bauaktePhase[phaseOf(b)].color, label: b.title }] : []);
		m.setProperty("/coordinates", position
			? `${position[0].toLocaleString("de-DE", { maximumFractionDigits: 5 })}, ${position[1].toLocaleString("de-DE", { maximumFractionDigits: 5 })}` : "");
		const info = siteLocationInfo(b, this.writable());
		m.setProperty("/locationInfo", info);
		this.watchGeocoding(b.id, info.pending);
	}

	/** Ermittlung im Hintergrund: die Bauakte einige Male nachladen, bis der Standort da ist (ohne die Bearbeitung zu stören). */
	private watchGeocoding(id: string, pending: boolean): void {
		clearTimeout(this.locationTimer);
		if (!pending) {
			this.locationPolls = 0;
			return;
		}
		if (this.locationPolls >= 6) return;
		this.locationPolls++;
		this.locationTimer = setTimeout(() => {
			if (id !== this.bauakteId) return;
			void get<BauakteDetail>(`bauakten/${id}`).then((fresh) => {
				const current = this.bauakte();
				if (id !== this.bauakteId || !current || fresh.version <= current.version) {
					this.watchGeocoding(id, true);
					return;
				}
				EventBus.getInstance().publish("bauakte", "updated", { bauakte: fresh });
			}).catch(() => undefined);
		}, 3000 * this.locationPolls);
	}

	/** „Standort aus Adresse übernehmen“ bzw. nach einem Fehler „Erneut versuchen“. */
	async onLocationFromAddress(): Promise<void> {
		const b = this.bauakte();
		if (!b) return;
		this.v().setBusy(true);
		try {
			const updated = await post<BauakteDetail>(`bauakten/${b.id}/location/from-address`);
			EventBus.getInstance().publish("bauakte", "updated", { bauakte: updated });
			this.toast(this.t("overview.locationFromAddressDone"));
		} catch (error) {
			MessageBox.warning(problemMessage(error));
		} finally {
			this.v().setBusy(false);
		}
	}

	protected async load(): Promise<void> {
		const id = this.bauakteId;
		const m = this.ov();
		const today = isoDay(new Date());
		const b = this.bauakte();
		if (b) {
			this.location(b);
		} else {
			// Das Modell der Bauakte erreicht den Abschnitt erst mit dem Einhängen der Ansicht: dann den Standort nachholen.
			const view = this.v();
			const retry = () => {
				const later = this.bauakte();
				if (!later) return;
				view.detachModelContextChange(retry);
				if (id === this.bauakteId) this.location(later);
			};
			view.attachModelContextChange(retry);
		}
		m.setProperty("/picking", false);
		const [files, work, notes, inspections, planning, history, diary] = await Promise.allSettled([
			akte.files(id), session.has("work.read") ? akte.work(id) : Promise.resolve([]), akte.notes(id), akte.inspections(id),
			session.has("planning.read") ? akte.planning(id) : Promise.resolve(null), akte.history(id), akte.diary(id),
		]);
		if (files.status === "fulfilled") {
			this.photos = files.value.filter((f) => f.kind === "photo" && f.state === "stored");
			m.setProperty("/photoText", `${this.photos.length} ${this.photos.length === 1 ? "Foto" : "Fotos"}`);
			m.setProperty("/hero", [...this.photos].sort((a, b) => (b.capturedAt ?? b.createdAt).localeCompare(a.capturedAt ?? a.createdAt)).slice(0, 10).map((p) => ({
				id: p.id, url: fileMedia(p).thumb,
				alt: p.caption ?? `Foto vom ${dateTime(p.capturedAt ?? p.createdAt)}`,
			})));
			const docs = files.value.filter((f) => f.kind === "document");
			m.setProperty("/latestDocs", [...docs].filter((d) => d.state === "stored").sort((a, b) => b.createdAt.localeCompare(a.createdAt)).slice(0, 5)
				.map((d) => ({ ...d, icon: fileIcon(d.contentType, d.originalName) })));
			m.setProperty("/documentCount", String(docs.length));
			m.setProperty("/documentFooter", docs.length ? `zuletzt ${date(docs.map((d) => d.createdAt).sort().pop() ?? null)}` : "noch keine");
		}
		// Freigaben gehören zu Dokumenten: ohne „Dokumente sehen“ (Bauarbeiter) keine Abfrage.
		if (session.has("documents.read")) {
			void get<{ items: { file: { id: string; originalName: string }; approvalAssignee: string | null }[] }>("documents", { bauakteId: id, approval: "pending" })
				.then((r) => m.setProperty("/approvals", r.items.map((i) => ({ id: i.file.id, name: i.file.originalName, assignee: i.approvalAssignee ?? "" }))))
				.catch(() => m.setProperty("/approvals", []));
		} else {
			m.setProperty("/approvals", []);
		}
		if (work.status === "fulfilled") {
			const open = work.value.filter((w) => w.status !== "done");
			const overdue = open.filter((w) => w.dueDate && w.dueDate < today).length;
			m.setProperty("/openWork", String(open.length));
			m.setProperty("/overdue", overdue);
			const defects = open.filter((w) => w.kind === "defect").length;
			m.setProperty("/workFooter", [defects ? `${defects} ${defects === 1 ? "Mangel" : "Mängel"}` : "", overdue ? `${overdue} überfällig` : ""].filter(Boolean).join(", "));
			m.setProperty("/work", open.slice(0, 6));
		}
		if (notes.status === "fulfilled") {
			m.setProperty("/pinned", notes.value.filter((n) => n.isPinned));
		}
		if (inspections.status === "fulfilled") {
			const sorted = [...inspections.value].sort((a, b) => b.performedAt.localeCompare(a.performedAt));
			const cm = sorted.find((i) => i.kind === "cmMeasurement");
			const initial = sorted.find((i) => i.kind === "initialInspection");
			m.setProperty("/hasInitial", !!initial);
			if (cm) {
				m.setProperty("/inspectionValue", cmNumber(cm.measuredCmPercent));
				m.setProperty("/inspectionScale", "CM-%");
				m.setProperty("/inspectionColor", cm.isReadyForCovering ? "Good" : "Critical");
				m.setProperty("/inspectionFooter", `${cm.isReadyForCovering ? "Belegreif" : "Noch nicht belegreif"}, ${cm.location ?? ""}`);
			} else {
				m.setProperty("/inspectionValue", initial ? "✓" : "–");
				m.setProperty("/inspectionScale", "");
				m.setProperty("/inspectionColor", "Neutral");
				const waived = !initial && !!this.bauakte()?.initialInspectionWaived;
				m.setProperty("/inspectionFooter", initial ? `Erstbegehung ${dateTime(initial.performedAt)}`
					: waived ? "Keine Erstbegehung erforderlich" : "Erstbegehung noch nicht ausgeführt");
			}
		}
		if (planning.status === "fulfilled" && planning.value) {
			const upcoming = planning.value.assignments.filter((a) => a.day >= today)
				.sort((a, b) => (a.day + (a.startTime ?? "")).localeCompare(b.day + (b.startTime ?? "")));
			const next = upcoming[0];
			m.setProperty("/upcoming", upcoming.slice(0, 5).map((a) => ({
				dayText: parseDay(a.day).toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit" }),
				time: a.startTime?.slice(0, 5) ?? "", kind: assignmentKinds[a.kind]?.text ?? a.activity ?? "", crew: a.crewName ?? "",
			})));
			m.setProperty("/nextValue", next ? parseDay(next.day).toLocaleDateString("de-DE", { day: "2-digit", month: "2-digit" }) : "–");
			m.setProperty("/nextFooter", next ? `${next.startTime?.slice(0, 5) ?? ""} ${assignmentKinds[next.kind]?.text ?? ""}${next.crewName ? `, ${next.crewName}` : ""}` : "nicht eingeplant");
		}
		if (history.status === "fulfilled") {
			m.setProperty("/activity", [...history.value].sort((a, b) => b.at.localeCompare(a.at)).slice(0, 8));
		}
		if (diary.status === "fulfilled") {
			m.setProperty("/diaryCount", String(diary.value.length));
			const last = [...diary.value].sort((a, b) => b.day.localeCompare(a.day))[0];
			m.setProperty("/diaryFooter", last ? `zuletzt ${date(last.day)}` : "noch kein Eintrag");
		}
	}

	onGallery(): void {
		if (this.photos.length) {
			openLightbox(this.photos, 0);
		}
	}

	onPick(): void {
		this.ov().setProperty("/picking", true);
		this.ov().setProperty("/picked", null);
	}

	onPicked(event: Event): void {
		const p = event as unknown as { getParameter(n: string): number };
		const picked: [number, number] = [p.getParameter("latitude"), p.getParameter("longitude")];
		this.ov().setProperty("/picked", picked);
		this.location(this.bauakte(), picked);
	}

	onPickCancel(): void {
		this.ov().setProperty("/picking", false);
		this.location(this.bauakte());
	}

	async onPickSave(): Promise<void> {
		const picked = this.ov().getProperty("/picked") as [number, number] | null;
		if (!picked) return;
		try {
			await saveBauakte(this.bauakte(), { latitude: picked[0], longitude: picked[1] });
			this.ov().setProperty("/picking", false);
			this.toast(this.t("overview.locationSaved"));
		} catch (error) {
			this.showError(error);
		}
	}

	private section(key: string): void {
		navTo(`/bauakten/${this.bauakteId}?abschnitt=${key}`);
	}

	onToDiary(): void {
		this.section("bautagebuch");
	}

	onToPhotos(): void {
		this.section("fotos");
	}

	onToWork(): void {
		this.section("aufgaben");
	}

	onToDocumentation(): void {
		this.section("dokumentation");
	}

	onToAssignments(): void {
		this.section("einsaetze");
	}

	onToDocuments(): void {
		this.section("dokumente");
	}

	async onActivities(): Promise<void> {
		try {
			openActivityDialog(await akte.history(this.bauakteId),
				akteContextOf((this.v().getModel("akte") as JSONModel | undefined)?.getData() as Parameters<typeof akteContextOf>[0]));
		} catch (error) {
			this.showError(error);
		}
	}

	onToNotes(): void {
		this.section("notizen");
	}

	onOpenDoc(event: Event): void {
		const id = (event.getSource() as Control).getBindingContext("ov")?.getProperty("id") as string;
		navTo(`/bauakten/${this.bauakteId}/datei/${id}?abschnitt=dokumente`);
	}

	/** „Mehr anzeigen“ bzw. „Weniger anzeigen“ an einem langen Textblock. */
	onToggleFreeText(event: Event): void {
		const ctx = (event.getSource() as Control).getBindingContext("akte");
		if (!ctx) return;
		(ctx.getModel() as JSONModel).setProperty(`${ctx.getPath()}/expanded`, !ctx.getProperty("expanded"));
	}

	/** Einen Freitext bearbeiten: mehrzeiliger Editor, der mit dem Text mitwächst. */
	async onEditFreeText(event: Event): Promise<void> {
		const block = (event.getSource() as Control).getBindingContext("akte")?.getObject() as FreeTextBlock | undefined;
		if (!block) return;
		const schema = block.source === "schema" ? await bauakteSchema() : null;
		if (block.source === "schema" && !schema) return;
		const saved = await openForm<BauakteDetail>({
			title: `${block.label} bearbeiten`, width: "56rem", initial: { value: block.text },
			fields: [{ key: "value", type: "textarea", rows: 16, help: block.fixed ? `Bleibt immer stehen: ${block.fixed}` : undefined, maxLength: block.maxLength, placeholder: block.key === "siteNotes" ? SITE_NOTES_PLACEHOLDER : undefined }],
			submit: (v) => {
				const current = this.bauakte();
				const value = typeof v.value === "string" && v.value.trim() ? v.value.trim() : null;
				return schema
					? saveBauakte(current, writeValues(schema, { [block.key]: value }, current.project))
					: saveBauakte(current, block.path === "siteNotes" ? { siteNotes: value } : { description: value });
			},
		});
		if (saved) this.toast("Gespeichert");
	}

	/** Kennwerte des Bauvorhabens bearbeiten – Felder aus dem Formular-Schema. */
	async onEditProject(): Promise<void> {
		const schema = await bauakteSchema();
		if (!schema) return;
		const b = this.bauakte();
		const saved = await openForm<BauakteDetail>({
			title: "Kennwerte bearbeiten", large: true, initial: initialValues(schema, b), fields: formFields(schema, b),
			submit: (v) => {
				const current = this.bauakte();
				return saveBauakte(current, writeValues(schema, v, current.project));
			},
		});
		if (saved) this.toast("Gespeichert");
	}

	onShowMap(): void {
		const b = this.bauakte();
		if (!b) return;
		const place = [b.street, [b.postalCode, b.city].filter(Boolean).join(" ")].filter(Boolean).join(", ") || "Baustelle";
		openMapDialog(place, this.ov().getProperty("/markers") as unknown[],
			b.latitude !== null && b.longitude !== null
				? routeTo(b, `https://www.openstreetmap.org/directions?to=${b.latitude}%2C${b.longitude}`) : null);
	}

	/** Feld mit Fotos (z. B. Mischplatz) aus dem Bindungskontext: Schlüssel in project und Bezeichnung. */
	private fieldPhotoBlock(event: Event, depth: number): { key: string; field: string } | null {
		const ctx = (event.getSource() as Control).getBindingContext("akte");
		if (!ctx) return null;
		// Kontext des Feldes: …/fieldPhotos/n (Schaltfläche am Feld) oder …/fieldPhotos/n/photos/m (Foto).
		const path = ctx.getPath().split("/").slice(0, depth === 0 ? undefined : -2).join("/");
		return (ctx.getModel() as JSONModel).getProperty(path) as { key: string; field: string } | null;
	}

	private async saveFieldPhotos(key: string, change: (ids: string[]) => string[]): Promise<void> {
		const current = this.bauakte();
		const ids = ((current.project as Record<string, unknown> | null)?.[key] as string[] | null | undefined) ?? [];
		await saveBauakte(current, { project: { ...(current.project ?? {}), [key]: change([...ids]) } });
	}

	/** Fotos zum Feld hochladen (Beschriftung = Feld) und im Projekt vermerken. */
	onAddFieldPhotos(event: Event): void {
		const block = this.fieldPhotoBlock(event, 0);
		if (!block) return;
		pickImages(async (files) => {
			const view = this.v();
			view.setBusy(true);
			try {
				const added: string[] = [];
				for (const file of files) added.push((await uploadFile(file, { bauakteId: this.bauakteId, caption: block.field })).id);
				await this.saveFieldPhotos(block.key, (ids) => [...ids, ...added].slice(0, MAX_FIELD_PHOTOS));
				this.toast(added.length === 1 ? "Foto gespeichert" : `${added.length} Fotos gespeichert`);
			} catch (error) {
				MessageBox.error(problemMessage(error));
			} finally {
				view.setBusy(false);
			}
		});
	}

	/** Foto vom Feld lösen; die Datei bleibt unter „Fotos“ der Bauakte. */
	async onRemoveFieldPhoto(event: Event): Promise<void> {
		const block = this.fieldPhotoBlock(event, 2);
		const id = (event.getSource() as Control).getBindingContext("akte")?.getProperty("id") as string | undefined;
		if (!block || !id) return;
		try {
			await this.saveFieldPhotos(block.key, (ids) => ids.filter((x) => x !== id));
			this.toast("Foto entfernt");
		} catch (error) {
			MessageBox.error(problemMessage(error));
		}
	}

	onOpenFieldPhoto(event: Event): void {
		const block = this.fieldPhotoBlock(event, 2);
		const id = (event.getSource() as Control).getBindingContext("akte")?.getProperty("id") as string | undefined;
		if (!block || !id) return;
		const ids = ((this.bauakte()?.project as Record<string, unknown> | null)?.[block.key] as string[] | null | undefined) ?? [];
		const list = ids.map((x) => this.photos.find((p) => p.id === x)).filter((p): p is FileResponse => !!p);
		if (list.length) openLightbox(list, Math.max(0, list.findIndex((p) => p.id === id)));
	}

	onOpenPhoto(event: Event): void {
		const id = (event.getSource() as Control).getBindingContext("ov")?.getProperty("id") as string;
		openLightbox(this.photos, Math.max(0, this.photos.findIndex((p) => p.id === id)));
	}
}
