/** Ausdrucke kommen als PDF vom Server (gleiches Layout wie Download und E-Mail-Anhang); Druckseiten zeigen es eingebettet. Ohne UI5-Abhängigkeit. */
import { ensureSession } from "./api";
import { escape } from "./orders";

export function pdfFrame(url: string, title: string): string {
	return `<iframe class="eoPrintPdf" title="${escape(title)}" src="${escape(url)}"></iframe>`;
}

/**
 * PDF im eigenen Tab öffnen; dort zeigt und druckt der PDF-Betrachter des Browsers. Der Tab öffnet sich sofort im Klick
 * (sonst hält ihn der Popup-Blocker nach dem Warten zurück) und lädt das PDF, sobald die Sitzung frisch ist: Ein neuer Tab
 * sendet nur das Cookie, ein abgelaufenes Zugriffstoken ergäbe sonst eine Fehlermeldung statt des PDFs.
 * Ergebnis false: Der Browser hat den Tab blockiert.
 */
export function openPdf(url: string, ready: () => Promise<unknown> = ensureSession): boolean {
	const tab = window.open("", "_blank");
	if (!tab) return false;
	try {
		tab.opener = null; // wie noopener: Die PDF-Seite erhält keinen Zugriff auf EstrichONE.
	} catch {
		// Manche Browser erlauben das nicht; unkritisch, die Seite gehört zu EstrichONE.
	}
	void ready().then(() => tab.location.replace(url), () => tab.close());
	return true;
}

export type ReportKind = "bericht" | "abnahme" | "blatt";

/** Bauakte als PDF: Bericht für einen Zeitraum (von/bis, Fotos oder Aufgaben abwählbar), Abnahme-Vordruck oder Bauaktenblatt. */
export function reportUrl(id: string, kind: ReportKind, query: URLSearchParams): string {
	if (kind === "abnahme") return `/api/v1/bauakten/${id}/acceptance-form.pdf`;
	if (kind === "blatt") return `/api/v1/bauakten/${id}/report.pdf?parts=uebersicht,raeume&maxPhotos=0`;
	const parts = ["uebersicht", "raeume", "tagebuch", "pruefungen"];
	if (query.get("aufgaben") !== "0") parts.push("maengel");
	if (query.get("fotos") !== "0") parts.push("fotos");
	const params = new URLSearchParams({ parts: parts.join(",") });
	const from = query.get("von");
	const to = query.get("bis");
	if (from) params.set("from", from);
	if (to) params.set("to", to);
	return `/api/v1/bauakten/${id}/report.pdf?${params.toString()}`;
}
