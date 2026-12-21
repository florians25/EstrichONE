/**
 * Bestätigungen per E-Mail (Sign and Confirm): Dokument der Bauakte an Kunden oder Beteiligte senden, die über einen persönlichen
 * Link bestätigen oder ablehnen. Der Link erscheint nie im Büro, nur in der E-Mail an den Empfänger.
 */
import MessageStrip from "sap/m/MessageStrip";
import VBox from "sap/m/VBox";
import Label from "sap/m/Label";
import Input from "sap/m/Input";
import Text from "sap/m/Text";
import { get, post } from "./api";
import { openForm, type Option } from "./forms";

export type ConfirmationState = "open" | "expired" | "confirmed" | "rejected" | "revoked" | "invalidated";

export interface ConfirmationResponse {
	id: string;
	bauakteId: string;
	bauakteNumber: string | null;
	bauakteTitle: string;
	fileId: string;
	documentName: string;
	documentSha256: string;
	recipientEmail: string;
	recipientName: string | null;
	message: string | null;
	requestedByUserId: string;
	requestedByName: string | null;
	requestedAt: string;
	expiresAt: string;
	state: ConfirmationState;
	decidedAt: string | null;
	decisionName: string | null;
	decisionComment: string | null;
	requireCode: boolean;
	decisionCodeVerified: boolean;
	evidenceFileId: string | null;
	firstOpenedAt: string | null;
	openCount: number;
	sendCount: number;
	lastSentAt: string | null;
	closedAt: string | null;
}

export interface ConfirmationSettings {
	requireCode: boolean;
	validityDays: number;
	attachDocument: boolean;
	mailConfigured: boolean;
	/** Fester Absender (Firma und Postfach des Kontos). */
	sender?: string | null;
}

export interface ConfirmationEvent {
	at: string;
	kind: string;
	text: string;
	ip: string | null;
	userAgent: string | null;
	detail: string | null;
}

export const confirmationStates: Record<ConfirmationState, { text: string; state: "Warning" | "Success" | "Error" | "None" | "Information"; icon: string }> = {
	open: { text: "Bestätigung offen", state: "Warning", icon: "sap-icon://pending" },
	expired: { text: "Bestätigung abgelaufen", state: "None", icon: "sap-icon://lateness" },
	confirmed: { text: "Bestätigt", state: "Success", icon: "sap-icon://accept" },
	rejected: { text: "Bestätigung abgelehnt", state: "Error", icon: "sap-icon://decline" },
	revoked: { text: "Bestätigung widerrufen", state: "None", icon: "sap-icon://undo" },
	invalidated: { text: "Ungültig (Dokument geändert)", state: "Error", icon: "sap-icon://alert" },
};

/** Hinweis zur Rechtsnatur, in Dialog, Liste und Handbuch gleich. */
export const signatureNotice =
	"Die Bestätigung ist eine einfache elektronische Signatur nach eIDAS: geeignet als Nachweis der Kenntnisnahme und Zustimmung, " +
	"keine qualifizierte Signatur und kein Ersatz für die gesetzliche Schriftform.";

const isEmail = (value: string): boolean => /^[^\s@,;<>]+@[^\s@,;<>]+\.[^\s@,;<>]+$/.test(value);

/** Dialog „Bestätigung anfordern“; liefert die angelegten Anfragen oder null (abgebrochen). */
export async function requestConfirmation(bauakteId: string, file: { id: string; originalName: string }): Promise<ConfirmationResponse[] | null> {
	const [suggestions, settings] = await Promise.all([
		get<{ email: string; name: string | null; source: string }[]>(`bauakten/${bauakteId}/confirmation-recipients`).catch(() => []),
		get<ConfirmationSettings>("confirmations/settings").catch(() => null),
	]);
	const days = settings?.validityDays ?? 14;
	const due = new Date(Date.now() + days * 86_400_000);
	const dueText = `${due.getFullYear()}-${String(due.getMonth() + 1).padStart(2, "0")}-${String(due.getDate()).padStart(2, "0")}`;
	const options: Option[] = suggestions.map((s) => ({ key: s.email, text: s.name ? `${s.name} <${s.email}>` : s.email, additionalText: s.source }));
	const names = new Map(suggestions.map((s) => [s.email, s.name]));
	return openForm<ConfirmationResponse[]>({
		title: "Bestätigung anfordern", submitText: "Senden", width: "38rem",
		intro: `Dokument: ${file.originalName}\nJeder Empfänger erhält eine E-Mail mit einem persönlichen Link, der nur für dieses Dokument und nur einmal gilt.`,
		initial: { recipients: suggestions.length === 1 ? [suggestions[0].email] : [], expiresOn: dueText },
		fields: [
			{ key: "recipients", label: "Empfänger", type: "multi", options, placeholder: options.length ? "Kunde, Ansprechpartner oder Beteiligte" : "Keine Adressen in der Bauakte" },
			{ key: "more", label: "Weitere E-Mail-Adressen", placeholder: "name@beispiel.de, durch Komma getrennt", maxLength: 1000,
				validate: (v) => {
					const list = String(v ?? "").split(/[,;\s]+/).filter(Boolean);
					const bad = list.find((e) => !isEmail(e));
					return bad ? `Ungültige E-Mail-Adresse: ${bad}` : null;
				} },
			{ key: "message", label: "Nachricht (optional)", type: "textarea", rows: 3, maxLength: 2000, placeholder: "z. B. Bitte bestätigen Sie die Abnahme bis Freitag." },
			{ key: "expiresOn", label: "Antwort bis", type: "date", required: true },
		],
		extra: () => {
			// Sign and Confirm: Absender fest, damit nur der persönliche Link zählt und nichts an andere Postfächer geht.
			const sender = new VBox({ items: [
				new Label({ text: "Senden als", labelFor: "cfSender" }),
				new Input("cfSender", { value: settings?.sender ?? "Postfach des E-Mail-Kontos", enabled: false, width: "100%" }),
				new Text({ text: "Bei Bestätigungsanfragen fest: Die Mail kommt immer aus dem Postfach des E-Mail-Kontos mit dem Firmennamen. Gültig ist nur die Antwort über den persönlichen Link." })
					.addStyleClass("eoMuted"),
			] });
			const strips: import("sap/ui/core/Control").default[] = [sender, new MessageStrip({ type: "Information", showIcon: true, text: signatureNotice })];
			if (settings?.requireCode) strips.push(new MessageStrip({ type: "None", showIcon: true, text: "Vor dem Bestätigen gibt der Empfänger einen Code ein, den er per E-Mail erhält." }));
			if (settings && !settings.mailConfigured) strips.unshift(new MessageStrip({ type: "Error", showIcon: true, text: "Es ist kein E-Mail-Konto eingerichtet (Einstellungen, E-Mail). Ohne E-Mail-Konto ist keine Anfrage möglich." }));
			for (const s of strips) s.addStyleClass("sapUiSmallMarginTop");
			return strips;
		},
		submit: (v) => {
			const chosen = (v.recipients as string[] | undefined) ?? [];
			const more = String(v.more ?? "").split(/[,;\s]+/).filter(Boolean);
			const emails = [...new Set([...chosen, ...more].map((e) => e.trim()))];
			if (!emails.length) throw new Error("Bitte mindestens einen Empfänger wählen oder eine E-Mail-Adresse eingeben.");
			return post<ConfirmationResponse[]>(`bauakten/${bauakteId}/confirmations`, {
				fileId: file.id, recipients: emails.map((email) => ({ email, name: names.get(email) ?? null })),
				message: (v.message as string) || null, expiresOn: (v.expiresOn as string) || null,
			});
		},
	});
}

export function revokeConfirmation(c: ConfirmationResponse): Promise<ConfirmationResponse> {
	return post<ConfirmationResponse>(`confirmations/${c.id}/revoke`);
}

export function resendConfirmation(c: ConfirmationResponse): Promise<ConfirmationResponse> {
	return post<ConfirmationResponse>(`confirmations/${c.id}/resend`);
}

/** Zeile für Listen: Text des Stands mit Name bzw. Frist. */
export function confirmationLine(c: ConfirmationResponse, format: (v: string | null) => string): string {
	switch (c.state) {
		case "confirmed": return `Bestätigt von ${c.decisionName ?? c.recipientEmail} am ${format(c.decidedAt)}`;
		case "rejected": return `Abgelehnt von ${c.decisionName ?? c.recipientEmail} am ${format(c.decidedAt)}`;
		case "open": return `Gesendet ${format(c.lastSentAt ?? c.requestedAt)}, Antwort bis ${format(c.expiresAt)}${c.firstOpenedAt ? ", Link geöffnet" : ", noch nicht geöffnet"}`;
		case "expired": return `Frist am ${format(c.expiresAt)} abgelaufen`;
		case "revoked": return `Widerrufen am ${format(c.closedAt)}`;
		default: return `Ungültig seit ${format(c.closedAt)}: Das Dokument wurde geändert oder gelöscht`;
	}
}
