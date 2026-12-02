import PortalBase from "./PortalBase";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type FeedInput from "sap/m/FeedInput";
import MessageBox from "sap/m/MessageBox";
import { problemMessage } from "../../util/api";
import { fileSize } from "../../util/format";
import { portalMessage, portalSite, portalUpload, routeUrl } from "../../util/portal";
import type { RouteMatch } from "../../util/router";
import {
	appointmentText, day, periodText, portalFileUrl, siteAddress, type PortalFile, type PortalSiteDetail, type SubcontractorAppointment,
} from "../../util/subcontractors";

/** Subunternehmerportal: eine Baustelle mit Karte, Ansprechpartnern, Hinweisen, Terminen, Plänen, Dokumenten, Uploads, Nachrichten. @namespace estrichone.controller.portal */
export default class Site extends PortalBase {
	private id = "";

	onInit(): void {
		this.local({ d: null, busy: false, address: "", period: "", next: "", contact: null, markers: [], appointments: [], plans: [], documents: [],
			photos: [], uploads: [], messages: [], route: null });
		this.portalModel();
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		this.id = match.params.id;
		await this.loadProfile().catch(() => undefined);
		await this.load();
	}

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const d = await portalSite(this.id);
			this.apply(d);
		} catch (error) {
			this.showError(error);
			this.nav("/portal", true);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private file(f: PortalFile): Record<string, unknown> {
		return {
			...f, meta: `${fileSize(f.sizeBytes)}, ${day(f.createdAt.slice(0, 10))}`, url: portalFileUrl(this.id, f.id),
			downloadUrl: portalFileUrl(this.id, f.id, "download"), thumbUrl: f.hasPreview ? portalFileUrl(this.id, f.id, "thumb") : portalFileUrl(this.id, f.id),
		};
	}

	private apply(d: PortalSiteDetail): void {
		const m = this.model();
		const today = new Date().toISOString().slice(0, 10);
		const upcoming = (a: SubcontractorAppointment) => (a.endDate ?? a.date) >= today;
		const next = d.appointments.find(upcoming);
		m.setData({
			...m.getData(),
			d,
			address: siteAddress(d.site) || "Adresse folgt",
			period: periodText(d.site.validFrom, d.site.validUntil),
			next: next ? `${appointmentText(next)}: ${next.title}` : "",
			contact: d.contacts[0] ?? null,
			route: routeUrl(d.site),
			markers: d.site.latitude != null && d.site.longitude != null
				? [{ id: d.site.id, latitude: d.site.latitude, longitude: d.site.longitude, label: d.site.title, popup: [{ text: d.site.title, strong: true }, { text: siteAddress(d.site) }] }]
				: [],
			appointments: d.appointments.map((a) => ({ ...a, when: appointmentText(a), stateText: upcoming(a) ? "Geplant" : "Vergangen", stateState: upcoming(a) ? "Information" : "None" })),
			plans: d.plans.map((f) => this.file(f)),
			documents: d.documents.map((f) => this.file(f)),
			photos: d.photos.map((f) => this.file(f)),
			uploads: d.uploads.map((f) => this.file(f)),
			messages: [...d.messages].reverse().map((msg) => ({
				...msg, sender: msg.fromOffice ? `${msg.authorName} (Büro)` : msg.authorName,
				time: new Date(msg.createdAt).toLocaleString("de-DE", { dateStyle: "short", timeStyle: "short" }),
			})),
		});
	}

	onRoute(): void {
		const url = this.model().getProperty("/route") as string | null;
		if (url) window.open(url, "_blank", "noopener");
	}

	onPhoto(event: Event): void {
		const photo = (event.getSource() as Control).getBindingContext("view")?.getObject() as { url: string };
		window.open(photo.url, "_blank", "noopener");
	}

	onUploadPhoto(): void {
		this.pick("image/*", true, "photo");
	}

	onUploadDocument(): void {
		this.pick(".pdf,.jpg,.jpeg,.png,.heic,.doc,.docx,.xls,.xlsx,.txt", true, "document");
	}

	/** Dateiauswahl des Browsers (am Handy auch Kamera) und Upload nacheinander. */
	private pick(accept: string, multiple: boolean, kind: "photo" | "document"): void {
		const input = document.createElement("input");
		input.type = "file";
		input.accept = accept;
		input.multiple = multiple;
		input.addEventListener("change", () => {
			const files = Array.from(input.files ?? []);
			if (files.length) void this.upload(files, kind);
		});
		input.click();
	}

	private async upload(files: File[], kind: "photo" | "document"): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		const failed: string[] = [];
		for (const file of files) {
			try {
				await portalUpload(this.id, file, kind);
			} catch (error) {
				failed.push(`${file.name}: ${problemMessage(error)}`);
			}
		}
		m.setProperty("/busy", false);
		const done = files.length - failed.length;
		if (done > 0) this.toast(done === 1 ? "Datei hochgeladen. Das Büro wird benachrichtigt." : `${done} Dateien hochgeladen. Das Büro wird benachrichtigt.`);
		if (failed.length) MessageBox.error(failed.join("\n"), { title: "Nicht hochgeladen" });
		await this.load();
	}

	async onPost(event: Event): Promise<void> {
		const text = String(event.getParameter("value" as never) ?? "").trim();
		if (!text) return;
		try {
			await portalMessage(this.id, text);
			(this.v().byId("portalFeedInput") as FeedInput).setValue("");
			this.toast("Nachricht gesendet");
			await this.load();
		} catch (error) {
			this.showError(error);
		}
	}
}
