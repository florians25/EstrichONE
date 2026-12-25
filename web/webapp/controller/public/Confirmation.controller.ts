import BaseController from "../BaseController";
import Device from "sap/ui/Device";
import type HTML from "sap/ui/core/HTML";
import { api, problemMessage } from "../../util/api";
import { setCompanyContact, type CompanyContact } from "../../util/companyContact";
import { date, dateTime } from "../../util/format";
import type { RouteMatch } from "../../util/router";

interface PublicView {
	companyName: string;
	hasCompanyLogo: boolean;
	bauakteNumber: string | null;
	bauakteTitle: string;
	documentName: string;
	documentSize: number;
	documentSha256: string;
	recipientName: string | null;
	recipientEmail: string;
	message: string | null;
	requestedByName: string | null;
	expiresAt: string;
	requireCode: boolean;
	codeActive: boolean;
	contact?: CompanyContact | null;
}

interface Result {
	state: "confirmed" | "rejected";
	decidedAt: string;
	name: string;
	documentName: string;
	companyName: string;
}

/**
 * Bestätigungsseite hinter dem Link aus der E-Mail (ohne Anmeldung): Dokument ansehen, bestätigen oder mit Grund ablehnen.
 * Ein ungültiger Link zeigt nur eine allgemeine Meldung. Der Link ist das einzige Geheimnis; er wird nicht gespeichert.
 * @namespace estrichone.controller.public
 */
export default class Confirmation extends BaseController {
	private token = "";

	onInit(): void {
		this.local({ v: null, state: "loading", busy: false, mode: "confirm", name: "", comment: "", reason: "", code: "", accepted: false, error: "",
			codeSent: false, codeInfo: "", result: null, doneText: "", previewUrl: "", status: {} }, "pub");
	}

	private base(): string {
		return `public/confirmations/${encodeURIComponent(this.token)}`;
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		this.token = match.params.token ?? "";
		const m = this.model("pub");
		m.setData({ ...m.getData(), v: null, state: "loading", busy: true, error: "", result: null, accepted: false, code: "", previewUrl: "",
			mode: match.query.get("antwort") === "ablehnen" ? "reject" : "confirm" });
		document.title = "Bitte um Bestätigung";
		try {
			const v = await api<PublicView>(this.base(), { quiet: true });
			m.setProperty("/v", v);
			m.setProperty("/status", { text: `Antwort offen bis ${date(v.expiresAt)}`, state: "Information" });
			setCompanyContact(this.v(), v.contact, v.documentName);
			m.setProperty("/name", v.recipientName ?? "");
			m.setProperty("/codeSent", v.codeActive);
			m.setProperty("/state", "open");
			this.showPreview();
		} catch (error) {
			m.setProperty("/state", "invalid");
			m.setProperty("/error", problemMessage(error));
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private documentUrl(download = false): string {
		return `/api/v1/${this.base()}/document${download ? "?download=true" : ""}`;
	}

	/** Vorschau nur auf großen Bildschirmen; auf Telefonen öffnet „Dokument öffnen“ den PDF-Betrachter des Geräts. */
	private showPreview(): void {
		const wide = Device.system.desktop && window.innerWidth >= 900;
		const url = wide ? this.documentUrl() : "";
		this.model("pub").setProperty("/previewUrl", url);
		const html = this.byId("confPreview") as HTML | undefined;
		html?.setContent(url ? `<iframe class="eoConfirmPreview" title="Vorschau des Dokuments" src="${url}"></iframe>` : "<div></div>");
	}

	/** Am Handy direkt zum Formular. */
	onJump(): void {
		this.v().byId("confDecision")?.getDomRef()?.scrollIntoView({ behavior: "smooth", block: "start" });
	}

	onPrint(): void {
		window.print();
	}

	onOpenDocument(): void {
		window.open(this.documentUrl(), "_blank", "noopener");
	}

	onDownload(): void {
		const a = document.createElement("a");
		a.href = this.documentUrl(true);
		a.download = String(this.model("pub").getProperty("/v/documentName") ?? "Dokument.pdf");
		a.click();
	}

	async onSendCode(): Promise<void> {
		const m = this.model("pub");
		m.setProperty("/busy", true);
		m.setProperty("/error", "");
		try {
			const sent = await api<{ sentTo: string; expiresAt: string }>(`${this.base()}/code`, { method: "POST", quiet: true });
			m.setProperty("/codeSent", true);
			m.setProperty("/codeInfo", `Code an ${sent.sentTo} gesendet, gültig bis ${dateTime(sent.expiresAt)} Uhr.`);
		} catch (error) {
			m.setProperty("/error", problemMessage(error));
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private async decide(confirm: boolean): Promise<void> {
		const m = this.model("pub");
		const name = String(m.getProperty("/name") ?? "").trim();
		const comment = String(m.getProperty(confirm ? "/comment" : "/reason") ?? "").trim();
		m.setProperty("/busy", true);
		m.setProperty("/error", "");
		try {
			const result = await api<Result>(`${this.base()}/decision`, {
				method: "POST", quiet: true,
				body: { confirm, accepted: confirm && m.getProperty("/accepted") === true, name, comment: comment || null, code: confirm ? String(m.getProperty("/code") ?? "") || null : null },
			});
			m.setProperty("/result", result);
			m.setProperty("/doneText", result.state === "confirmed"
				? `„${result.documentName}“ ist bestätigt. ${result.companyName} erhält einen Nachweis. Sie können diese Seite schließen.`
				: `Ihre Antwort zu „${result.documentName}“ wurde an ${result.companyName} übermittelt. Sie erhalten eine Rückmeldung.`);
			m.setProperty("/status", result.state === "confirmed" ? { text: "Bestätigt", state: "Success" } : { text: "Beantwortet", state: "Warning" });
			m.setProperty("/state", "done");
			m.setProperty("/previewUrl", "");
			(this.byId("confPreview") as HTML | undefined)?.setContent("<div></div>");
		} catch (error) {
			m.setProperty("/error", problemMessage(error));
			if ((error as { status?: number }).status === 404) m.setProperty("/state", "invalid");
		} finally {
			m.setProperty("/busy", false);
		}
	}

	onConfirm(): void {
		void this.decide(true);
	}

	onReject(): void {
		void this.decide(false);
	}
}
