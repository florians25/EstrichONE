/**
 * Subunternehmerportal im Browser: Profil (einmal je Sitzung), Baustellen, Upload und Nachrichten. Alle Prüfungen
 * (Freigabe, Zeitraum, Bereiche) macht der Server; hier nur Abruf und Darstellung.
 */
import { routeTo, type Agent } from "./route";
import { api, csrfHeaders, get, post } from "./api";
import { contentTypeOf } from "./looseUpload";
import type { PortalFile, PortalProfile, PortalSite, PortalSiteDetail, SubcontractorMessage } from "./subcontractors";

let profile: Promise<PortalProfile> | null = null;

export function portalProfile(force = false): Promise<PortalProfile> {
	if (force) profile = null;
	profile ??= get<PortalProfile>("portal/me").catch((error: unknown) => {
		profile = null;
		throw error;
	});
	return profile;
}

export function resetPortal(): void {
	profile = null;
}

export const portalSites = (): Promise<PortalSite[]> => get<PortalSite[]>("portal/sites");

export const portalSite = (id: string): Promise<PortalSiteDetail> => get<PortalSiteDetail>(`portal/sites/${id}`);

/** Foto oder Dokument hochladen (ganz, der Server prüft Typ und Größe). */
export function portalUpload(siteId: string, file: File, kind: "photo" | "document", caption?: string): Promise<PortalFile> {
	return api<PortalFile>(`portal/sites/${siteId}/files`, {
		method: "POST", query: { kind, name: file.name, caption: caption || undefined }, raw: file,
		headers: { "Content-Type": contentTypeOf(file) },
	});
}

export const portalMessage = (siteId: string, text: string): Promise<SubcontractorMessage> =>
	post<SubcontractorMessage>(`portal/sites/${siteId}/messages`, { text });

/** Route zur Baustelle (OpenStreetMap), mit Standort oder Adresse. */
export function routeUrl(site: Pick<PortalSite, "latitude" | "longitude" | "street" | "postalCode" | "city">): string | null {
	if (site.latitude != null && site.longitude != null) {
		return `https://www.openstreetmap.org/directions?to=${site.latitude}%2C${site.longitude}`;
	}
	const address = [site.street, site.postalCode, site.city].filter(Boolean).join(" ");
	return address ? `https://www.openstreetmap.org/search?query=${encodeURIComponent(address)}` : null;
}

/** Verständliche Meldung zur Anmeldung im Portal. */
export function loginMessage(code: string | undefined, fallback: string): string {
	switch (code) {
		case "INVALID_CREDENTIALS": return "E-Mail-Adresse oder Passwort ist nicht korrekt. Bitte prüfen Sie die Eingabe (Groß- und Kleinschreibung beim Passwort).";
		case "LOGIN_LOCKED": return "Zu viele Fehlversuche. Die Anmeldung ist für einige Minuten gesperrt. Über „Passwort vergessen?“ legen Sie ein neues Passwort fest.";
		case "USER_DISABLED": return "Ihr Zugang ist gesperrt. Bitte wenden Sie sich an Ihren Ansprechpartner im Büro.";
		case "TWO_FACTOR_INVALID": return "Der Bestätigungscode ist falsch oder abgelaufen. Bitte geben Sie den aktuellen Code ein.";
		default: return fallback;
	}
}

/** Kalenderdatei (ICS) aller Termine bzw. einer Baustelle. */
export function calendarUrl(siteId?: string): string {
	return siteId ? `/api/v1/portal/sites/${encodeURIComponent(siteId)}/appointments.ics` : "/api/v1/portal/appointments.ics";
}

/** Route zur Baustelle: am Handy in der Karten-App, am Mac Apple Karten, sonst Google Maps im Browser. */
export function mapsUrl(site: { latitude: number | null; longitude: number | null; street: string | null; postalCode: string | null; city: string | null },
	agent: Agent = typeof navigator === "undefined" ? { userAgent: "" } : navigator): string | null {
	const address = [site.street, site.postalCode, site.city].filter(Boolean).join(" ");
	const target = site.latitude != null && site.longitude != null ? `${site.latitude},${site.longitude}` : address;
	const apple = target && agent.userAgent.includes("Macintosh") ? `https://maps.apple.com/?daddr=${encodeURIComponent(target)}` : null;
	return routeTo({ latitude: site.latitude, longitude: site.longitude, address }, apple, agent);
}

/** Hochladen mit Fortschritt (XMLHttpRequest statt fetch, damit der Fortschritt messbar ist). */
export function portalUploadWithProgress(siteId: string, file: File, kind: "photo" | "document", onProgress: (fraction: number) => void,
	caption?: string): Promise<PortalFile> {
	return new Promise((resolve, reject) => {
		const query = new URLSearchParams({ kind, name: file.name });
		if (caption) query.set("caption", caption);
		const xhr = new XMLHttpRequest();
		xhr.open("POST", `/api/v1/portal/sites/${encodeURIComponent(siteId)}/files?${query.toString()}`);
		xhr.withCredentials = true;
		xhr.setRequestHeader("Content-Type", contentTypeOf(file));
		xhr.setRequestHeader("Accept", "application/json");
		for (const [k, v] of Object.entries(csrfHeaders("POST"))) xhr.setRequestHeader(k, v);
		xhr.upload.onprogress = (e) => { if (e.lengthComputable) onProgress(e.loaded / e.total); };
		xhr.onerror = () => reject(new Error("Verbindung beim Hochladen unterbrochen. Bitte erneut versuchen."));
		xhr.onload = () => {
			if (xhr.status >= 200 && xhr.status < 300) {
				onProgress(1);
				resolve(JSON.parse(xhr.responseText) as PortalFile);
				return;
			}
			let message = xhr.status === 413 ? "Die Datei ist zu groß." : `Hochladen fehlgeschlagen (Status ${xhr.status}).`;
			try {
				const problem = JSON.parse(xhr.responseText) as { title?: string; detail?: string };
				message = problem.detail ?? problem.title ?? message;
			} catch {
				// keine Problembeschreibung
			}
			reject(new Error(message));
		};
		xhr.send(file);
	});
}

/** Art eines Uploads: Bilder als Foto, alles andere als Dokument. */
export function uploadKind(file: Pick<File, "type" | "name">): "photo" | "document" {
	return /^image\/(jpeg|png|heic|heif|webp)$/i.test(file.type) || /\.(jpe?g|png|heic|heif|webp)$/i.test(file.name) ? "photo" : "document";
}
