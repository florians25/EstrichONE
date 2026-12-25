import type { MailLogRow, MailStatus } from "./infraModels";
import { dateTime } from "./format";

/** Bezeichnungen, Zustände und Filter des Versandprotokolls. */

const sources: Record<string, string> = {
	"test": "Testmail", "user.welcome": "Zugangsdaten", "user.password_reset": "Passwort zurückgesetzt", "approval.requested": "Freigabe angefordert",
	"approval.decided": "Freigabe entschieden", "helpdesk.ticket_updated": "Helpdesk", "acceptance.customer_approval": "Abnahme", "material.order": "Bestellung",
	"subcontractor.invitation": "Subunternehmerportal", "subcontractor.shared": "Subunternehmerportal", "subcontractor.documents": "Subunternehmerportal",
	"subcontractor.reply": "Subunternehmerportal", "subcontractor.password_reset": "Subunternehmerportal", "archive.failed": "Archivierung",
	"customer.message": "Nachricht an Kunden", "customer.document": "Unterlagen an Kunden", "customer.documents": "Unterlagen an Kunden", "customer.protocol": "Protokoll an Kunden",
	"customer.contact": "Nachricht an Kunden", "customer.confirmation": "Bestätigung", "customer.portal": "Subunternehmerportal", "customer.mailing": "Rundschreiben",
	"customer.automation": "Automatisierung", "customer.inquiry": "Anfrage", "customer.customerportal": "Kundenportal", "inquiry.received": "Eingang einer Anfrage",
	"notice": "Ankündigung", "letter": "Brief an Kunden", "timesheets": "Stundenzettel",
};
export const sourceText = (source: string | null): string => (source && sources[source]) ?? "Benachrichtigung";

const states: Record<MailStatus, { text: string; state: string }> = {
	queued: { text: "Wartet", state: "Information" }, sent: { text: "Gesendet", state: "Success" },
	failed: { text: "Fehlgeschlagen", state: "Error" }, skipped: { text: "Nicht gesendet", state: "Warning" },
};

export const statusFilters: { key: "" | MailStatus; text: string }[] = [
	{ key: "", text: "Alle" }, { key: "queued", text: "Wartet" }, { key: "sent", text: "Gesendet" }, { key: "failed", text: "Fehlgeschlagen" }, { key: "skipped", text: "Nicht gesendet" },
];

/** „"Name" <adresse>“ als „Name, adresse“; mehrere Empfänger bleiben durch Semikolon getrennt. */
export const addressText = (list: string | null): string | null =>
	list && list.replace(/"?([^"<>,;]+)"?\s*<([^<>]+)>/g, (_, name: string, address: string) => (name.trim() === address ? address : `${name.trim()}, ${address}`)).replace(/([^\s,;]+@[^\s,;]+),\s*/g, "$1; ");

/** Aktionen, die für alle gewählten Zeilen gelten; sonst bleibt die Schaltfläche gesperrt. */
export function allowed(rows: Pick<MailLogRow, "status" | "hasContent">[]): { retry: boolean; cancel: boolean; delete: boolean } {
	const every = (test: (r: Pick<MailLogRow, "status" | "hasContent">) => boolean) => rows.length > 0 && rows.every(test);
	return {
		retry: every((r) => (r.status === "failed" || r.status === "queued") && r.hasContent), cancel: every((r) => r.status === "queued"), delete: every((r) => r.status !== "queued"),
	};
}

export interface MailLogView extends MailLogRow { time: string; toText: string; statusText: string; statusState: string; statusNote: string; sourceText: string; originText: string }

export function toView(r: MailLogRow): MailLogView {
	const tries = r.attempts > 1 ? `${r.attempts} Versuche` : "";
	const note = r.status === "queued" ? (r.attempts > 0 && r.nextAttemptAt ? `Nächster Versuch ${dateTime(r.nextAttemptAt)}` : "") : r.status === "sent" ? dateTime(r.sentAt) : "";
	return {
		...r, time: dateTime(r.createdAt), toText: addressText(r.to) ?? "", statusText: states[r.status].text, statusState: states[r.status].state, statusNote: [note, tries].filter(Boolean).join(", "),
		sourceText: sourceText(r.source), originText: r.senderName ?? "Automatisch",
	};
}

/** Angaben für das Fenster mit den Einzelheiten; leere entfallen. */
export function details(r: MailLogView): [string, string][] {
	const from = [r.fromName, r.fromAddress].filter(Boolean).join(", ");
	return ([
		["Status", r.statusText], ["Grund", r.error], ["Empfänger", r.toText], ["Kopie", addressText(r.cc)], ["Blindkopie", addressText(r.bcc)], ["Betreff", r.subject], ["Anhänge", r.attachmentNames],
		["Art", r.sourceText], ["Ausgelöst von", r.originText], ["Absender", from || "Standard-Absender"], ["Antwort an", r.replyTo], ["Erstellt", r.time],
		["Gesendet", r.sentAt ? dateTime(r.sentAt) : null], ["Versuche", r.attempts ? String(r.attempts) : null], ["Nächster Versuch", r.nextAttemptAt ? dateTime(r.nextAttemptAt) : null],
	] as [string, string | null][]).filter((x): x is [string, string] => !!x[1]);
}
