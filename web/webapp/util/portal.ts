/**
 * Subunternehmerportal im Browser: Profil (einmal je Sitzung), Baustellen, Upload und Nachrichten. Alle Prüfungen
 * (Freigabe, Zeitraum, Bereiche) macht der Server; hier nur Abruf und Darstellung.
 */
import { api, get, post } from "./api";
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
