import PortalBase from "./PortalBase";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import type ObjectPageLayout from "sap/uxap/ObjectPageLayout";
import type ObjectPageSection from "sap/uxap/ObjectPageSection";
import { problemMessage } from "../../util/api";
import { fileSize } from "../../util/format";
import { calendarUrl, mapsUrl, portalMessage, portalSite } from "../../util/portal";
import { openFileViewer, openGallery, openUploadDialog } from "../../util/portalDialogs";
import type { RouteMatch } from "../../util/router";
import {
	agendaDay, appointmentText, appointmentTime, day, matchesFile, messageTime, periodText, portalFileUrl, siteAddress,
	type PortalContact, type PortalFile, type PortalSiteDetail,
} from "../../util/subcontractors";

interface FileRow extends PortalFile { meta: string; icon: string; section: "plans" | "documents" | "mine" }

const iconOf = (f: PortalFile) => f.kind === "photo" ? "sap-icon://camera" : f.contentType === "application/pdf" || f.name.toLowerCase().endsWith(".pdf")
	? "sap-icon://pdf-attachment" : f.contentType.startsWith("image/") ? "sap-icon://attachment-photo" : "sap-icon://document";

/**
 * Subunternehmerportal: Baustelle als Objektseite mit Reitern (Übersicht, Pläne und Dokumente, Fotos, Termine, Nachrichten), Vorschau
 * im Portal, Galerie, Hochladen per Ziehen und Ablegen, Chatverlauf mit Lesestatus, Kalenderexport und Route.
 * @namespace estrichone.controller.portal
 */
export default class Site extends PortalBase {
	private id = "";
	private files: FileRow[] = [];

	onInit(): void {
		this.local({ d: null, busy: false, address: "", period: "", next: "", markers: [], route: null, news: [], upcoming: [], docs: [], docFilter: "all",
			docQuery: "", docNew: 0, myDocs: 0, photos: [], photoNew: 0, agenda: [], messages: [], message: "" });
		this.portalModel();
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const changed = this.id !== match.params.id;
		this.id = match.params.id;
		if (changed) {
			this.model().setProperty("/docQuery", "");
			this.model().setProperty("/docFilter", "all");
		}
		await this.loadProfile().catch(() => undefined);
		await this.load();
		const tab = match.query.get("reiter");
		const page = this.v().byId("portalObjectPage") as ObjectPageLayout;
		const target = { dokumente: "psDocuments", fotos: "psPhotos", termine: "psAppointments", nachrichten: "psMessages" }[tab ?? ""];
		if (target) page.setSelectedSection(this.v().byId(target) as ObjectPageSection);
		else if (changed) page.setSelectedSection(this.v().byId("psOverview") as ObjectPageSection);
	}

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			this.apply(await portalSite(this.id));
		} catch (error) {
			this.showError(error);
			this.nav("/portal", true);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private row(f: PortalFile, section: FileRow["section"]): FileRow {
		return { ...f, section, icon: iconOf(f), meta: [f.own ? "Von Ihnen hochgeladen" : null, fileSize(f.sizeBytes), day(f.createdAt.slice(0, 10))].filter(Boolean).join(", ") };
	}

	private apply(d: PortalSiteDetail): void {
		const m = this.model();
		const today = new Date().toISOString().slice(0, 10);
		const upcoming = d.appointments.filter((a) => (a.endDate ?? a.date) >= today);
		const next = upcoming[0];
		const docUploads = d.uploads.filter((f) => f.kind !== "photo");
		this.files = [...d.plans.map((f) => this.row(f, "plans")), ...d.documents.map((f) => this.row(f, "documents")),
			...docUploads.map((f) => this.row({ ...f, group: "Meine Uploads" }, "mine"))];
		const photos = [...d.photos, ...d.uploads.filter((f) => f.kind === "photo")]
			.sort((a, b) => b.createdAt.localeCompare(a.createdAt))
			.map((f) => ({ ...f, thumbUrl: portalFileUrl(this.id, f.id, f.hasPreview ? "thumb" : "original") }));
		m.setData({
			...m.getData(),
			d,
			address: siteAddress(d.site) || "Adresse folgt",
			period: periodText(d.site.validFrom, d.site.validUntil) + (d.site.endsInDays != null ? (d.site.endsInDays === 0 ? ", endet heute" : `, endet in ${d.site.endsInDays} Tag${d.site.endsInDays === 1 ? "" : "en"}`) : ""),
			next: next ? `${appointmentText(next)}: ${next.title}` : "",
			route: mapsUrl(d.site),
			markers: d.site.latitude != null && d.site.longitude != null
				? [{ id: d.site.id, latitude: d.site.latitude, longitude: d.site.longitude, label: d.site.title, popup: [{ text: d.site.title, strong: true }, { text: siteAddress(d.site) }] }]
				: [],
			news: [...this.files.filter((f) => f.isNew), ...photos.filter((f) => f.isNew).map((f) => this.row(f, "documents"))],
			upcoming: upcoming.slice(0, 3).map((a) => ({ ...a, when: `${appointmentText(a)}${a.note ? `. ${a.note}` : ""}` })),
			docNew: this.files.filter((f) => f.isNew).length,
			myDocs: docUploads.length,
			photos,
			photoNew: photos.filter((f) => f.isNew).length,
			agenda: d.appointments.map((a) => ({ ...a, dayKey: a.date, past: (a.endDate ?? a.date) < today,
				timeText: [appointmentTime(a), a.note].filter(Boolean).join(". ") })),
			messages: d.messages.map((msg) => ({
				...msg, sender: msg.fromOffice ? `${msg.authorName}, Büro` : msg.authorName,
				meta: msg.fromOffice ? messageTime(msg.createdAt) : `${messageTime(msg.createdAt)}, ${msg.readAt ? "gelesen" : "gesendet"}`,
			})),
		});
		this.applyDocs();
	}

	applyDocs(): void {
		const m = this.model();
		const filter = String(m.getProperty("/docFilter"));
		const q = String(m.getProperty("/docQuery") ?? "");
		m.setProperty("/docs", this.files.filter((f) => matchesFile(f, q)
			&& (filter === "all" || (filter === "new" ? !!f.isNew : f.section === filter))));
	}

	onDocSearch(event: Event): void {
		this.model().setProperty("/docQuery", String((event.getParameters() as { newValue?: string }).newValue ?? ""));
		this.applyDocs();
	}

	agendaHeader(group: { key: string }): GroupHeaderListItem {
		return new GroupHeaderListItem({ title: agendaDay(group.key) });
	}

	onOpenFile(event: Event): void {
		const file = (event.getSource() as Control).getBindingContext("view")?.getObject() as FileRow;
		if (file.kind === "photo") {
			const photos = this.model().getProperty("/photos") as PortalFile[];
			openGallery(this.id, photos, Math.max(0, photos.findIndex((p) => p.id === file.id)));
			return;
		}
		const list = (this.model().getProperty("/docs") as FileRow[]).some((f) => f.id === file.id) ? this.model().getProperty("/docs") as FileRow[] : this.files;
		openFileViewer(this.id, list, Math.max(0, list.findIndex((f) => f.id === file.id)));
	}

	onPhoto(event: Event): void {
		const photo = (event.getSource() as Control).getBindingContext("view")?.getObject() as PortalFile;
		const photos = this.model().getProperty("/photos") as PortalFile[];
		openGallery(this.id, photos, Math.max(0, photos.findIndex((p) => p.id === photo.id)));
	}

	onUpload(): void {
		openUploadDialog(this.id, (count) => {
			this.toast(count === 1 ? "Datei hochgeladen. Das Büro wird benachrichtigt." : `${count} Dateien hochgeladen. Das Büro wird benachrichtigt.`);
			void this.load();
		});
	}

	onRoute(): void {
		const url = this.model().getProperty("/route") as string | null;
		if (url) window.open(url, "_blank", "noopener");
	}

	onCalendar(): void {
		window.location.assign(calendarUrl(this.id));
	}

	onCall(event: Event): void {
		const c = (event.getSource() as Control).getBindingContext("view")?.getObject() as PortalContact;
		if (c.phone) window.location.href = `tel:${c.phone.replace(/[^\d+]/g, "")}`;
	}

	onMail(event: Event): void {
		const c = (event.getSource() as Control).getBindingContext("view")?.getObject() as PortalContact;
		const d = this.model().getProperty("/d") as PortalSiteDetail;
		if (c.email) window.location.href = `mailto:${c.email}?subject=${encodeURIComponent(`Baustelle ${[d.site.number, d.site.title].filter(Boolean).join(" ")}`)}`;
	}

	async onSend(): Promise<void> {
		const text = String(this.model().getProperty("/message") ?? "").trim();
		if (!text) return;
		try {
			await portalMessage(this.id, text);
			this.model().setProperty("/message", "");
			this.toast("Nachricht gesendet. Das Büro wird benachrichtigt.");
			await this.load();
		} catch (error) {
			this.showError(new Error(problemMessage(error)));
		}
	}
}
