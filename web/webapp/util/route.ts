/** Route zu einer Adresse: am Handy und Tablet direkt in der Karten-App, am PC im Browser. */

export interface Place { latitude?: number | null; longitude?: number | null; address?: string | null }

export interface Agent { userAgent: string; maxTouchPoints?: number }

const current = (): Agent => typeof navigator === "undefined" ? { userAgent: "" } : navigator;

/** Ziel für die Karten-App: Koordinaten, sonst Adresse. */
function destination(place: Place): string {
	return place.latitude != null && place.longitude != null ? `${place.latitude},${place.longitude}` : place.address?.trim() ?? "";
}

/**
 * Link in die Karten-App des Geräts: Apple Karten auf iPhone und iPad, auf Android die eingestellte Karten-App.
 * Am PC null; das iPad meldet sich als Mac und ist nur an der Touch-Bedienung zu erkennen.
 */
export function mapsAppUrl(place: Place, agent: Agent = current()): string | null {
	const target = destination(place);
	if (!target) return null;
	if (/iPhone|iPad|iPod/.test(agent.userAgent) || (/Macintosh/.test(agent.userAgent) && (agent.maxTouchPoints ?? 0) > 1)) {
		return `maps://?daddr=${encodeURIComponent(target)}`;
	}
	return /Android/.test(agent.userAgent) ? `geo:0,0?q=${encodeURIComponent(target)}` : null;
}

/** Route in der Karten-App, am PC der Kartendienst `desktop` (Vorgabe: Google Maps). */
export function routeTo(place: Place, desktop?: string | null, agent: Agent = current()): string | null {
	const target = destination(place);
	return mapsAppUrl(place, agent) ?? desktop
		?? (target ? `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(target)}` : null);
}

/** Webseiten im neuen Tab; Karten-App ohne neuen Tab, sonst bliebe dort eine leere Seite zurück. */
export const routeTarget = (url: string | null | undefined): string => /^https?:/.test(url ?? "") ? "_blank" : "";

export function openRoute(url: string | null | undefined): void {
	if (!url) return;
	if (routeTarget(url)) window.open(url, "_blank", "noopener");
	else window.location.href = url;
}
