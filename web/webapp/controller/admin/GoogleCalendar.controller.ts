import BaseController from "../BaseController";
import { get, put } from "../../util/api";
import { showToast } from "../../util/toast";
import type { GoogleCalendarSettings } from "../../util/planningModels";

/** Verwaltung › Integrationen › Google Kalender: OAuth-Client für die Verbindung je Benutzer. @namespace estrichone.controller.admin */
export default class GoogleCalendar extends BaseController {
	onInit(): void {
		this.local({ s: null, loaded: false, busy: false, secret: "", statusText: "", statusType: "Information" });
	}

	onRouteMatched(): void {
		void this.load();
	}

	private apply(s: GoogleCalendarSettings): void {
		const m = this.model();
		m.setProperty("/s", { ...s });
		m.setProperty("/secret", "");
		m.setProperty("/loaded", true);
		m.setProperty("/statusType", s.configured && s.enabled ? "Success" : "Information");
		m.setProperty("/statusText", !s.configured
			? "Noch nicht eingerichtet: Client-ID und Clientschlüssel fehlen."
			: s.enabled
				? `Eingerichtet und freigegeben. ${s.connectedUsers === 1 ? "Ein Benutzer hat" : `${s.connectedUsers} Benutzer haben`} Google Kalender verbunden.`
				: "Eingerichtet, aber für Benutzer noch nicht freigegeben.");
	}

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			this.apply(await get<GoogleCalendarSettings>("calendar/google/settings"));
		} catch (error) {
			m.setProperty("/statusType", "Error");
			m.setProperty("/statusText", (error as Error).message);
		}
		m.setProperty("/busy", false);
	}

	async onSave(): Promise<void> {
		const m = this.model();
		const s = m.getProperty("/s") as GoogleCalendarSettings;
		const secret = String(m.getProperty("/secret") ?? "").trim();
		const saved = await this.run(() => put<GoogleCalendarSettings>("calendar/google/settings", {
			clientId: s.clientId?.trim() || null, clientSecret: secret || null, enabled: s.enabled,
		}));
		if (saved) {
			this.apply(saved);
			showToast("Einstellungen gespeichert");
		}
	}

	onCopyRedirect(): void {
		const uri = (this.model().getProperty("/s") as GoogleCalendarSettings | null)?.redirectUri;
		if (uri) void navigator.clipboard?.writeText(uri).then(() => showToast("Weiterleitungs-URI kopiert"));
	}
}
