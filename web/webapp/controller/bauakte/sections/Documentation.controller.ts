import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get, syncPush } from "../../../util/api";
import { akte } from "../../../util/akteStore";
import { addDays, isoDay } from "../../../util/days";
import { area, dateTime } from "../../../util/format";
import { openInitialInspectionWizard } from "../../../util/inspectionWizard";
import { openForm } from "../../../util/forms";
import { uuidv7 } from "../../../util/ids";
import { binderNames, checkTitles, inspectionResult } from "../../../util/labels";
import { openLightbox } from "../../../util/lightbox";
import { fileMedia } from "../../../util/media";
import type { FileResponse, Inspection, RoomOverview } from "../../../util/models";
import { session } from "../../../util/session";
import { acceptanceResults, type AcceptanceResult } from "../../../util/acceptanceWizard";
import { runAcceptance, showAcceptanceLink } from "../../../util/acceptanceFlow";
import { akteContextOf } from "../../../util/akteHeader";
import { openPreview } from "../../../util/previewDialog";
import { post } from "../../../util/api";
import { initialInspectionState, waiverText } from "../../../util/inspectionWaiver";
import { askWaiveInitialInspection, setInitialInspectionWaiver } from "../../../util/inspectionWaiverDialog";
import type { BauakteDetail } from "../../../util/models";
import EventBus from "sap/ui/core/EventBus";
import { assignmentKinds } from "../../../util/labels";
import { draftOf, newDraft, openAssignment, planningLookups } from "../../../util/assignmentDialog";
import { openEventDialog } from "../../../util/calendarDialog";
import type { CalendarOccurrence } from "../../../util/planningModels";
import {
	appointmentText, initialAppointments, initialStatus, initialStatusView, isInitialInspectionDocument, relevantAppointment, type InitialAppointment,
} from "../../../util/initialInspectionPlan";

interface AcceptanceDto {
	id: string;
	performedAt: string;
	performedByUserId: string;
	clientName: string | null;
	contractorName: string | null;
	result: AcceptanceResult;
	state: "recorded" | "awaitingCustomer" | "completed";
	customerLinkExpiresAt: string | null;
	customerEmail: string | null;
	customerDecision: "approved" | "rejected" | null;
	customerDecidedAt: string | null;
	customerDecisionName: string | null;
	customerComment: string | null;
	pdfFileId: string | null;
}

const acceptanceStates: Record<AcceptanceDto["state"], { text: string; state: string }> = {
	recorded: { text: "Unterschrift des Kunden fehlt", state: "Warning" },
	awaitingCustomer: { text: "Wartet auf Freigabe durch den Kunden", state: "Information" },
	completed: { text: "Abgeschlossen, PDF unter „Abnahmen“", state: "Success" },
};

interface PhotoRef {
	id: string;
	thumb: string;
	kind: string;
	alt: string;
}

/**
 * Baustellendokumentation: Erstbegehung (Status, Termin, Protokolle, Fotos und Dokumente), CM-Messungen mit Belegreife, Abnahmen und
 * Berichte zum Drucken. Das Bautagebuch hat einen eigenen Abschnitt (Diary). Erfassen läuft wie in den Apps über den Sync.
 * @namespace estrichone.controller.bauakte.sections
 */
export default class Documentation extends SectionBase {
	protected watches = ["inspections", "files", "rooms", "planning"];
	private photos: FileResponse[] = [];
	private rooms: RoomOverview | null = null;
	private appointment: InitialAppointment | null = null;

	protected init(): void {
		const today = isoDay(new Date());
		const model = new JSONModel({ tab: "erstbegehung", cm: [], initial: [], latest: null,
			checks: [], latestPhotos: [], initialDocs: [], initialAll: [], initialCount: "", cmCount: "",
			ib: { status: "open", statusText: "", statusState: "None", statusIcon: "", appointment: null, appointmentText: "", doneText: "", canPlan: false },
			reportFrom: addDays(today, -90), reportTo: today, reportPhotos: true, reportWork: true });
		model.setSizeLimit(5000);
		this.v().setModel(model, "dc");
		// Einsatz oder Termin gespeichert (auch aus Planung/Kalender): Termin der Erstbegehung neu ermitteln.
		EventBus.getInstance().subscribe("estrichone", "planningChanged", () => {
			if (this.bauakteId) akte.invalidate(this.bauakteId, "planning");
		});
		// Aus dem Anlage-Assistenten oder einem Hinweis: Reiter „Erstbegehung“ vorn.
		EventBus.getInstance().subscribe("bauakte", "docuTab", (_c: string, _e: string, data: object) => {
			const { id, tab } = data as { id: string; tab: string };
			if (id === this.bauakteId || !this.bauakteId) model.setProperty("/tab", tab);
		});
	}

	private dc(): JSONModel {
		return this.v().getModel("dc") as JSONModel;
	}

	private photoRefs(ids: string[] | null | undefined, source: FileResponse[] = this.photos): PhotoRef[] {
		return (ids ?? []).map((id) => source.find((p) => p.id === id)).filter((p): p is FileResponse => !!p && p.state === "stored").map((p) => ({
			id: p.id, thumb: fileMedia(p).thumb, kind: fileMedia(p).kind,
			alt: p.caption ?? `${p.kind === "video" ? "Video" : "Foto"} vom ${dateTime(p.capturedAt ?? p.createdAt)}`,
		}));
	}

	private showAcceptances(list: AcceptanceDto[]): void {
		const m = this.dc();
		m.setProperty("/acceptanceCount", String(list.length));
		m.setProperty("/acceptances", list.map((a) => ({
			...a,
			resultText: acceptanceResults[a.result].text, resultState: acceptanceResults[a.result].state,
			stateText: acceptanceStates[a.state].text, stateState: acceptanceStates[a.state].state,
			line: `${dateTime(a.performedAt)}, ${[a.clientName, a.contractorName].filter(Boolean).join(" / ") || session.shortName(a.performedByUserId)}`,
			customerLine: a.customerDecision
				? `Kunde ${a.customerDecision === "approved" ? "hat freigegeben" : "hat abgelehnt"}: ${a.customerDecisionName} am ${dateTime(a.customerDecidedAt)}${a.customerComment ? `: „${a.customerComment}“` : ""}`
				: a.state === "awaitingCustomer" && a.customerLinkExpiresAt ? `Link gültig bis ${dateTime(a.customerLinkExpiresAt)}${a.customerEmail ? `, an ${a.customerEmail}` : ""}` : "",
		})));
	}

	private acceptanceOf(event: Event): AcceptanceDto {
		return (event.getSource() as Control).getBindingContext("dc")?.getObject() as AcceptanceDto;
	}

	async onAddAcceptance(): Promise<void> {
		if (await runAcceptance(this.bauakteId, (this.v().getModel("akte") as JSONModel | undefined)?.getData() as Parameters<typeof runAcceptance>[1])) {
			this.dc().setProperty("/tab", "abnahmen");
		}
	}

	async onAcceptanceLink(event: Event): Promise<void> {
		const a = this.acceptanceOf(event);
		const email = await openForm<string | null>({
			title: "Freigabelink für den Kunden", submitText: "Link erstellen", initial: { email: a.customerEmail ?? "" },
			intro: "Ein neuer Link ersetzt einen früheren. Der Kunde sieht nur dieses Protokoll und kann freigeben oder mit Begründung ablehnen.",
			fields: [{ key: "email", label: "E-Mail-Adresse (optional)", type: "email", maxLength: 320 }],
			submit: async (v) => (v.email as string) || "",
		});
		if (email === null) return;
		try {
			const link = await post<{ url: string; expiresAt: string; emailed: boolean }>(`acceptances/${a.id}/customer-link`, { email: email || null });
			showAcceptanceLink(link);
			void this.reload();
		} catch (error) {
			this.showError(error);
		}
	}

	async onAcceptancePdf(event: Event): Promise<void> {
		const a = this.acceptanceOf(event);
		const file = await get<FileResponse>(`files/${a.pdfFileId}`).catch(() => null);
		if (!file) return;
		openPreview({ files: [file], index: 0, context: akteContextOf((this.v().getModel("akte") as JSONModel | undefined)?.getData() as Parameters<typeof akteContextOf>[0]) });
	}

	protected async load(): Promise<void> {
		const id = this.bauakteId;
		// Einstellungen › Module: abgeschaltete Teile (Prüfungen, Abnahmen) nicht abfragen; erster sichtbarer Reiter vorn.
		const on = { erstbegehung: session.moduleOn("inspections"), pruefungen: session.moduleOn("inspections"), abnahmen: session.moduleOn("acceptance") };
		const tab = this.dc().getProperty("/tab") as keyof typeof on;
		if (on[tab] === false) this.dc().setProperty("/tab", (Object.keys(on) as (keyof typeof on)[]).find((k) => on[k]) ?? "berichte");
		const today = isoDay(new Date());
		const canSeePlan = on.erstbegehung && session.has("planning.read");
		const [inspections, files, rooms, acceptances, planning, events] = await Promise.all([
			on.pruefungen ? akte.inspections(id) : Promise.resolve([] as Awaited<ReturnType<typeof akte.inspections>>),
			akte.files(id), akte.rooms(id).catch(() => null),
			on.abnahmen ? get<AcceptanceDto[]>(`bauakten/${id}/acceptances`).catch(() => [] as AcceptanceDto[]) : Promise.resolve([] as AcceptanceDto[]),
			canSeePlan ? akte.planning(id).catch(() => null) : Promise.resolve(null),
			canSeePlan ? get<CalendarOccurrence[]>("calendar/events", { from: addDays(today, -120), to: addDays(today, 270) }).catch(() => [] as CalendarOccurrence[])
				: Promise.resolve([] as CalendarOccurrence[]),
		]);
		this.showAcceptances(acceptances);
		this.photos = files.filter((f) => f.kind === "photo");
		this.rooms = rooms;
		const m = this.dc();
		const all = [...inspections].sort((a, b) => b.performedAt.localeCompare(a.performedAt));
		const initial = all.filter((i) => i.kind === "initialInspection");
		const latest = initial[0] ?? null;
		m.setProperty("/initial", initial);
		const cm = all.filter((i) => i.kind === "cmMeasurement");
		m.setProperty("/cm", cm);
		m.setProperty("/cmCount", String(cm.length));
		m.setProperty("/initialCount", String(initial.length));
		m.setProperty("/latest", latest);
		m.setProperty("/latestText", latest ? `Erfasst am ${dateTime(latest.performedAt)}` : "");
		m.setProperty("/latestResult", latest ? inspectionResult(latest) : null);
		m.setProperty("/checks", latest && !latest.notRequired ? Object.keys(checkTitles).map((k) => ({ title: checkTitles[k], result: latest.checks[k] ?? null })) : []);
		m.setProperty("/latestPhotos", this.photoRefs(latest?.photoFileIds));
		m.setProperty("/initialAll", initial.map((i) => ({
			...i, resultText: inspectionResult(i).text, resultTone: inspectionResult(i).tone,
			line: `${dateTime(i.performedAt)}, ${session.shortName(i.performedByUserId)}${i.correctsInspectionId ? ", Korrektur" : ""}`,
		})));
		m.setProperty("/initialDocs", files.filter(isInitialInspectionDocument)
			.sort((a, b) => b.createdAt.localeCompare(a.createdAt))
			.map((f) => ({ ...f, meta: `${dateTime(f.createdAt)}, ${f.caption ?? "Protokoll"}` })));
		this.appointment = relevantAppointment(initialAppointments(id, planning?.assignments ?? [], events), today);
		this.showWaiver(this.bauakte(), all);
		m.setProperty("/screeds", [...new Set((rooms?.rooms ?? []).map((r) => r.screedTypeName).filter(Boolean))].join(", "));
		m.setProperty("/areaText", rooms ? area(rooms.totalAreaSquareMeters) : "–");
		m.setProperty("/heatingText", rooms?.rooms.length ? (rooms.rooms.some((r) => r.underfloorHeating) ? "ja" : "nein") : "unbekannt");
	}

	private openPhoto(event: Event, list: PhotoRef[]): void {
		const ref = (event.getSource() as Control).getBindingContext("dc")?.getObject() as PhotoRef;
		const files = list.map((r) => this.photos.find((p) => p.id === r.id)).filter((p): p is FileResponse => !!p);
		openLightbox(files, files.findIndex((f) => f.id === ref.id));
	}

	onInspectionPhoto(event: Event): void {
		this.openPhoto(event, this.dc().getProperty("/latestPhotos") as PhotoRef[]);
	}

	// Prüfungen

	/** „Erstbegehung nicht erforderlich“: Schaltfläche nur ohne erfasste Erstbegehung, sonst Vermerk mit „Rückgängig“. */
	private showWaiver(b: BauakteDetail | null | undefined, inspections: Inspection[]): void {
		const m = this.dc();
		const state = initialInspectionState(b, inspections);
		m.setProperty("/initialState", state);
		m.setProperty("/waiverText", state === "waived" ? waiverText(b) : "");
		// Reiter „Erstbegehung“: erfasst vor Vermerk vor Termin.
		const status = initialStatus(b, inspections, this.appointment);
		const view = initialStatusView[status];
		const latest = m.getProperty("/latest") as Inspection | null;
		m.setProperty("/ib", {
			status, statusText: view.text, statusState: view.state, statusIcon: view.icon,
			appointment: this.appointment, appointmentText: appointmentText(this.appointment),
			doneText: latest ? `${dateTime(latest.performedAt)}, ${session.shortName(latest.performedByUserId)}` : "",
			canPlan: session.has("planning.manage"),
		});
	}

	protected onBauakteUpdated(b: BauakteDetail): void {
		this.showWaiver(b, (this.dc().getProperty("/initial") as Inspection[] | undefined) ?? []);
	}

	async onWaiveInitial(): Promise<void> {
		if (await askWaiveInitialInspection(this.bauakteId)) this.toast("Vermerkt: Keine Erstbegehung erforderlich");
	}

	async onUndoWaiver(): Promise<void> {
		try {
			await setInitialInspectionWaiver(this.bauakteId, false);
			this.toast("Vermerk aufgehoben. Die Erstbegehung ist wieder offen.");
		} catch (error) {
			this.showError(error);
		}
	}

	private async initialForm(corrects: Inspection | null): Promise<void> {
		const saved = await openInitialInspectionWizard({ bauakteId: this.bauakteId, photos: [...this.photos], corrects });
		if (saved) {
			this.toast("Erstbegehung gespeichert");
			akte.invalidate(this.bauakteId, "inspections", "work", "files");
		}
	}

	onAddInitial(): void {
		this.dc().setProperty("/tab", "erstbegehung");
		void this.initialForm(null);
	}

	/** Termin der Erstbegehung: vorhandenen Einsatz oder Kalendertermin öffnen, sonst Einsatz (Terminart Erstbegehung) planen. */
	async onPlanInitial(): Promise<void> {
		const a = this.appointment;
		try {
			if (a?.source === "calendar") {
				await openEventDialog({ eventId: a.id });
				return;
			}
			if (a?.source === "assignment") {
				const view = ((await akte.planning(this.bauakteId)).assignments ?? []).find((x) => x.id === a.id);
				if (view) {
					const { crews } = await planningLookups();
					await openAssignment(draftOf(view, crews));
					return;
				}
			}
			const b = this.bauakte();
			const draft = newDraft(addDays(isoDay(new Date()), 1), null, { id: b.id, label: `${b.number ?? "neu"}, ${b.title}` });
			// Speichern meldet „planningChanged“; die Einsätze der Akte werden dann neu geladen.
			// Vorbelegt mit der zuständigen Person (sonst mit dem eigenen Benutzer); Kolonne lässt sich ergänzen.
			const who = b.responsibleUserId ?? session.userId;
			await openAssignment({ ...draft, kind: "initialInspection", activity: assignmentKinds.initialInspection.activity, startTime: "08:00:00",
				userIds: who ? [who] : [] });
		} catch (error) {
			this.showError(error);
		}
	}

	/** Neuestes Erstbegehungsprotokoll bzw. ein bestimmtes als PDF (Server erzeugt es aus den erfassten Daten). */
	private openInitialPdf(inspectionId?: string): void {
		const query = inspectionId ? `?inspectionId=${encodeURIComponent(inspectionId)}` : "";
		window.open(`/api/v1/bauakten/${this.bauakteId}/initial-inspection.pdf${query}`, "_blank", "noopener");
	}

	onInitialPdf(): void {
		this.openInitialPdf((this.dc().getProperty("/latest") as Inspection | null)?.id);
	}

	onInitialPdfOf(event: Event): void {
		const item = (event.getSource() as Control).getBindingContext("dc")?.getObject() as Inspection;
		this.openInitialPdf(item.id);
	}

	onInitialDoc(event: Event): void {
		const file = (event.getSource() as Control).getBindingContext("dc")?.getObject() as FileResponse;
		const docs = this.dc().getProperty("/initialDocs") as FileResponse[];
		openPreview({ files: docs, index: Math.max(0, docs.findIndex((d) => d.id === file.id)),
			context: akteContextOf((this.v().getModel("akte") as JSONModel | undefined)?.getData() as Parameters<typeof akteContextOf>[0]) });
	}

	onCorrectInitial(): void {
		void this.initialForm(this.dc().getProperty("/latest") as Inspection);
	}

	async onAddCm(): Promise<void> {
		this.dc().setProperty("/tab", "pruefungen");
		const rooms = (this.rooms?.rooms ?? []).map((r) => ({ key: [r.name, r.floor].filter(Boolean).join(" "), text: [r.name, r.floor].filter(Boolean).join(" ") }));
		const firstRoom = this.rooms?.rooms[0];
		const saved = await openForm({
			title: "CM-Messung erfassen",
			intro: "Der Grenzwert für die Belegreife ergibt sich aus Bindemittel und Beheizung (CT 2,0/1,8 CM-%, CA 0,5/0,3 CM-%).",
			initial: { binder: "cement", heated: firstRoom?.underfloorHeating ?? false, thicknessMm: firstRoom?.thicknessMillimeters ?? null },
			fields: [
				{ key: "location", label: "Messstelle (Raum)", type: "combo", options: rooms, required: true, placeholder: "z. B. Bad OG" },
				{ key: "binder", label: "Bindemittel", type: "select", required: true, options: Object.entries(binderNames).map(([key, text]) => ({ key, text })) },
				{ key: "heated", label: "Beheizter Estrich", type: "switch" },
				{ key: "thicknessMm", label: "Estrichdicke", type: "integer", unit: "mm", min: 10, max: 300 },
				{ key: "measuredCmPercent", label: "Messwert", type: "number", unit: "CM-%", required: true, min: 0, max: 20 },
				{ key: "remarks", label: "Bemerkung", type: "textarea", maxLength: 4000 },
			],
			submit: async (v) => {
				await syncPush("inspection.create", uuidv7(), {
					bauakteId: this.bauakteId, kind: "cmMeasurement", location: v.location, binder: v.binder, heated: !!v.heated,
					thicknessMm: v.thicknessMm ?? null, measuredCmPercent: v.measuredCmPercent, remarks: v.remarks || null,
				}, uuidv7());
				return true;
			},
		});
		if (saved) {
			this.toast("CM-Messung gespeichert");
			akte.invalidate(this.bauakteId, "inspections");
		}
	}

	// Berichte

	private download(path: string, stored: boolean, folder = "Protokolle / Berichte"): void {
		const a = document.createElement("a");
		a.href = `/api/v1/${path}`;
		a.download = "";
		a.click();
		this.toast(stored ? `PDF wird erstellt und unter „${folder}“ abgelegt …` : "PDF wird erstellt …");
		if (stored) setTimeout(() => akte.invalidate(this.bauakteId, "files"), 4000);
	}

	/** Baustellenbericht als Server-PDF (Zeitraum, Fotos, Aufgaben wählbar). */
	onReport(): void {
		const m = this.dc();
		const parts = ["uebersicht", "raeume", "tagebuch", "pruefungen", ...(m.getProperty("/reportWork") ? ["maengel"] : []), ...(m.getProperty("/reportPhotos") ? ["fotos"] : [])];
		const query = new URLSearchParams({ parts: parts.join(","), maxPhotos: m.getProperty("/reportPhotos") ? "40" : "0" });
		if (m.getProperty("/reportFrom")) query.set("from", m.getProperty("/reportFrom") as string);
		if (m.getProperty("/reportTo")) query.set("to", m.getProperty("/reportTo") as string);
		this.download(`bauakten/${this.bauakteId}/report.pdf?${query.toString()}`, true);
	}

	onAcceptance(): void {
		this.download(`bauakten/${this.bauakteId}/acceptance-form.pdf`, false);
	}

	onSheet(): void {
		this.download(`bauakten/${this.bauakteId}/report.pdf?parts=uebersicht,raeume&maxPhotos=0`, true);
	}
}
