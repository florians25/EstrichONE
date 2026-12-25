/** Kundenmailings: Postausgang, Rundschreiben, Vorlagen und Einwilligungen (ohne UI5, dadurch testbar). */
export type MailingPurpose = "information" | "advertising";
export type MailingConsentState = "allowed" | "blocked";
export type CustomerMailState = "queued" | "sent" | "failed" | "notSent";

export interface OutboxEntry {
	id: string; to: string; subject: string; category: string | null; state: CustomerMailState; automatic: boolean; canRetry: boolean; createdAt: string; sentAt: string | null;
	error: string | null; attachments: string | null; bauakteId: string | null; bauakte: string | null; contactId: string | null; customer: string | null; senderName: string | null;
}
export interface OutboxPage { items: OutboxEntry[]; total: number; page: number; pageSize: number; open: number; failed: number }
export interface MailingSummary {
	id: string; subject: string; purpose: MailingPurpose; createdAt: string; createdByName: string | null; recipients: number; sent: number; open: number; failed: number;
}
export interface MailingRecipient { contactId: string; name: string; address: string; state: CustomerMailState | null; sentAt: string | null; problem: string | null }
export interface MailingDetail { summary: MailingSummary; body: string; recipients: MailingRecipient[] }
export interface AudienceRow {
	contactId: string; name: string; customerNumber: string | null; city: string | null; address: string | null; consent: MailingConsentState | null; excluded: string | null;
}
export interface Audience { rows: AudienceRow[]; selectable: number; maxRecipients: number }
export interface MailingTemplate { id: string; name: string; subject: string; body: string; purpose: MailingPurpose }
export interface MailingConsent { state: MailingConsentState | null; note: string | null; recordedAt: string | null; recordedByName: string | null }

export const mailStates: Record<CustomerMailState, { text: string; state: string }> = {
	queued: { text: "Wird gesendet", state: "Information" },
	sent: { text: "Gesendet", state: "Success" },
	failed: { text: "Fehlgeschlagen", state: "Error" },
	notSent: { text: "Nicht gesendet", state: "Warning" },
};

/** Herkunft einer E-Mail im Postausgang. */
export const mailCategories: Record<string, string> = {
	"customer.message": "Nachricht", "customer.document": "Dokument", "customer.confirmation": "Bestätigung", "customer.portal": "Subunternehmerportal", "customer.customerportal": "Kundenportal",
	"customer.mailing": "Rundschreiben", "customer.automation": "Automatisierung",
};

export const purposes: Record<MailingPurpose, { text: string; hint: string }> = {
	information: { text: "Information", hint: "Hinweise zum laufenden Geschäft, z. B. Betriebsurlaub oder geänderte Rufnummer. Kunden mit Sperrvermerk erhalten nichts." },
	advertising: {
		text: "Werbung",
		hint: "Angebote und Aktionen. Nur Kunden mit vermerkter Einwilligung sind wählbar; der Hinweis auf das Widerspruchsrecht wird automatisch angehängt.",
	},
};

/** Versandstand eines Rundschreibens in einem Satz. */
export function progressText(m: Pick<MailingSummary, "recipients" | "sent" | "open" | "failed">): { text: string; state: string } {
	if (m.failed > 0) return { text: `${m.sent} von ${m.recipients} gesendet, ${m.failed} nicht zugestellt`, state: "Error" };
	if (m.open > 0) return { text: `${m.sent} von ${m.recipients} gesendet`, state: "Information" };
	return { text: m.recipients === 1 ? "An 1 Kunden gesendet" : `An ${m.recipients} Kunden gesendet`, state: "Success" };
}

export const consentText = (consent: MailingConsentState | null): string =>
	consent === "allowed" ? "Einwilligung in Werbung" : consent === "blocked" ? "Keine Rundschreiben" : "Nichts vermerkt";

/** Auswahl aus der Kundenliste für die nächste Öffnung des Rundschreibens. */
let handedOver: string[] | null = null;
export const handOverSelection = (contactIds: string[]): void => { handedOver = contactIds; };
export function takeSelection(): string[] | null {
	const ids = handedOver;
	handedOver = null;
	return ids;
}
