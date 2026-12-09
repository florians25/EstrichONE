/**
 * Standort der Baustelle: Herkunft (von Hand oder aus der Baustellenadresse) und Stand der automatischen Ermittlung,
 * wie ihn der Server liefert. Reine Logik für die Übersicht der Bauakte (getestet in test/siteLocation.test.ts).
 */
import type { BauakteDetail } from "./models";

export type LocationSource = "none" | "manual" | "address";
export type GeocodeState = "none" | "pending" | "failed" | "notFound" | "disabled";

export interface SiteLocationInfo {
	/** Kurze Zeile unter der Adresse (Herkunft oder Stand), leer ohne Hinweis. */
	text: string;
	/** Hinweisleiste (MessageStrip) bei Problemen; null ohne Leiste. */
	strip: { type: "Information" | "Warning"; text: string } | null;
	/** „Standort aus Adresse übernehmen“ bzw. „Erneut versuchen“ anbieten. */
	fromAddress: string | null;
	/** Ermittlung läuft im Hintergrund: Ansicht nach kurzer Zeit neu laden. */
	pending: boolean;
}

type Located = Pick<BauakteDetail, "street" | "postalCode" | "city" | "latitude" | "longitude"> & {
	locationSource?: LocationSource | null;
	geocodeState?: GeocodeState | null;
};

/** Wie der Server: Straße und PLZ oder Ort. */
export function geocodable(b: Pick<BauakteDetail, "street" | "postalCode" | "city">): boolean {
	const filled = (v: string | null | undefined) => !!v && v.trim().length > 0;
	return filled(b.street) && (filled(b.postalCode) || filled(b.city));
}

export function siteLocationInfo(b: Located, canEdit: boolean): SiteLocationInfo {
	const hasLocation = b.latitude !== null && b.longitude !== null;
	const source = b.locationSource ?? (hasLocation ? "manual" : "none");
	const state = b.geocodeState ?? "none";
	const offer = (text: string) => (canEdit && geocodable(b) ? text : null);
	switch (state) {
		case "pending":
			return { text: "Standort wird aus der Adresse ermittelt.", strip: null, fromAddress: null, pending: true };
		case "failed":
			return {
				text: "", pending: false, fromAddress: offer("Erneut versuchen"),
				strip: { type: "Warning", text: "Der Standort konnte nicht aus der Adresse ermittelt werden, weil der Kartendienst nicht erreichbar war. EstrichONE versucht es automatisch später erneut." },
			};
		case "notFound":
			return {
				text: "", pending: false, fromAddress: null,
				strip: { type: "Warning", text: "Der Kartendienst hat die Baustellenadresse nicht gefunden. Bitte prüfen Sie die Adresse oder legen Sie den Standort in der Karte fest." },
			};
		case "disabled":
			return {
				text: "", pending: false, fromAddress: null,
				strip: { type: "Information", text: "Die automatische Standortermittlung ist ausgeschaltet (Einstellungen, Darstellung und Karte). Sie können den Standort in der Karte festlegen." },
			};
	}
	if (!hasLocation) return { text: "", strip: null, fromAddress: null, pending: false };
	if (source === "address") return { text: "Aus der Baustellenadresse ermittelt", strip: null, fromAddress: null, pending: false };
	return { text: "Von Hand festgelegt", strip: null, fromAddress: offer("Standort aus Adresse übernehmen"), pending: false };
}
