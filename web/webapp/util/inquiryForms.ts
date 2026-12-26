/** Webformulare für Anfragen: Bausteine des Editors und Prüfung vor dem Speichern (ohne UI5, mit Vitest geprüft). */
import type { InquiryFieldKind, InquiryFormDto, InquiryFormField, InquiryEntry, InquiryStatus } from "./models";
import { inquiryStatus } from "./labels";

export const fieldKinds: { key: InquiryFieldKind; text: string }[] = [
	{ key: "text", text: "Kurzer Text" }, { key: "textarea", text: "Langer Text" }, { key: "select", text: "Auswahl" }, { key: "checkbox", text: "Ja oder nein" },
	{ key: "number", text: "Zahl" }, { key: "date", text: "Datum" }, { key: "phone", text: "Telefon" }, { key: "email", text: "E-Mail" },
];
const kindText: Record<InquiryFieldKind, string> = { ...Object.fromEntries(fieldKinds.map((k) => [k.key, k.text])) as Record<InquiryFieldKind, string>, files: "Dateien" };

/** Felder, die direkt in die Angaben der Anfrage übernommen werden. */
export const standardFields: InquiryFormField[] = [
	{ key: "name", label: "Name", kind: "text", required: true, half: true },
	{ key: "firstName", label: "Vorname", kind: "text", half: true },
	{ key: "company", label: "Firma", kind: "text", half: true },
	{ key: "email", label: "E-Mail", kind: "email", required: true, half: true },
	{ key: "phone", label: "Telefon", kind: "phone", half: true },
	{ key: "subject", label: "Anliegen", kind: "text" },
	{ key: "siteStreet", label: "Straße und Hausnummer der Baustelle", kind: "text" },
	{ key: "sitePostalCode", label: "PLZ", kind: "text", half: true },
	{ key: "siteCity", label: "Ort", kind: "text", half: true },
	{ key: "areaSquareMeters", label: "Fläche in m²", kind: "number", half: true },
	{ key: "screedType", label: "Gewünschter Estrich", kind: "select", options: ["Beratung gewünscht", "Zementestrich", "Calciumsulfatestrich", "Heizestrich", "Schnellestrich", "Sichtestrich"] },
	{ key: "desiredStart", label: "Wunschtermin", kind: "date", half: true },
	{ key: "message", label: "Nachricht", kind: "textarea" },
	{ key: "files", label: "Fotos und Pläne", kind: "files" },
];

/** Was beim Umwandeln in eine Bauakte noch fehlt; der Dialog fragt genau das ab. */
/** Estricharten zur Auswahl in Anfragen, dieselben wie im Webformular; eigene Bezeichnungen bleiben möglich. */
export const inquiryScreeds = (standardFields.find((f) => f.key === "screedType")?.options ?? []).filter((o) => o !== "Beratung gewünscht");

export type MissingKey = "callerName" | "phone" | "email" | "siteStreet" | "sitePostalCode" | "siteCity" | "areaSquareMeters" | "screedType" | "desiredStart";
export function missingDetails(c: { callerName?: string | null; company?: string | null; callerPhone?: string | null; callerEmail?: string | null; siteStreet?: string | null; sitePostalCode?: string | null;
	siteCity?: string | null; areaSquareMeters?: number | null; screedType?: string | null; desiredStart?: string | null }): MissingKey[] {
	const values: [MissingKey, unknown][] = [["callerName", c.callerName], ["phone", c.callerPhone], ["email", c.callerEmail], ["siteStreet", c.siteStreet], ["sitePostalCode", c.sitePostalCode],
		["siteCity", c.siteCity], ["areaSquareMeters", c.areaSquareMeters], ["screedType", c.screedType], ["desiredStart", c.desiredStart]];
	return values.filter(([, v]) => v === null || v === undefined || v === "").map(([k]) => k);
}

const missingText: Record<MissingKey, string> = { callerName: "Name", phone: "Telefon", email: "E-Mail", siteStreet: "Straße der Baustelle", sitePostalCode: "PLZ", siteCity: "Ort", areaSquareMeters: "Fläche", screedType: "Estrich", desiredStart: "Wunschtermin" };
export const missingNames = (keys: MissingKey[]): string => keys.map((k) => missingText[k]).join(", ");

export const isStandard = (key: string): boolean => standardFields.some((f) => f.key === key);

export interface FieldRow extends InquiryFormField {
	standard: boolean;
	kindText: string;
	/** Auswahlmöglichkeiten, eine je Zeile. */
	optionText: string;
	/** Für die Rückmeldung unverzichtbar (Name). */
	fixed: boolean;
	open: boolean;
}

export const toRow = (f: InquiryFormField, open = false): FieldRow => ({
	...f, help: f.help ?? "", placeholder: f.placeholder ?? "", required: !!f.required, half: !!f.half, standard: isStandard(f.key), kindText: kindText[f.kind], optionText: (f.options ?? []).join("\n"),
	fixed: f.key === "name", open,
});

export function toField(row: FieldRow): InquiryFormField {
	const options = row.kind === "select" ? row.optionText.split("\n").map((o) => o.trim()).filter(Boolean) : null;
	return { key: row.key, label: row.label.trim(), kind: row.kind, required: !!row.required, half: !!row.half, help: row.help?.trim() || null, options, placeholder: row.placeholder?.trim() || null };
}

/** Neuer eindeutiger Schlüssel für ein eigenes Feld. */
export function newKey(rows: { key: string }[]): string {
	for (let n = 1; ; n++) if (!rows.some((r) => r.key === `frage${n}`)) return `frage${n}`;
}

/** Noch nicht verwendete Standardfelder für „Feld hinzufügen“. */
export const unusedStandard = (rows: { key: string }[]): InquiryFormField[] => standardFields.filter((f) => !rows.some((r) => r.key === f.key));

export function move<T>(list: T[], index: number, by: number): T[] {
	const to = index + by;
	if (index < 0 || to < 0 || to >= list.length) return list;
	const next = [...list];
	[next[index], next[to]] = [next[to], next[index]];
	return next;
}

export const lines = (text: string): string[] => text.split(/[\n,;]+/).map((s) => s.trim()).filter(Boolean);

const mail = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Auswahl „keine feste Person“: Der Server führt sie als null. */
export const CENTRAL = "zentrale";
export const withCentral = <T extends { id: string; displayName: string }>(people: T[]): (T | { id: string; displayName: string })[] => [{ id: CENTRAL, displayName: "Zentrale (keine feste Person)" }, ...people];

export type FormDraft = Pick<InquiryFormDto, "name" | "title" | "confirmByMail" | "statusPage" | "color" | "privacyUrl" | "responsibleUserId"> & { fields: FieldRow[]; sitesText: string; notifyText: string };

/** Erster Fehler als Satz oder null. */
export function checkForm(d: FormDraft): string | null {
	if (!d.name.trim()) return "Bitte einen Namen für das Formular angeben.";
	if (!d.title.trim()) return "Bitte eine Überschrift angeben.";
	if (!d.fields.some((f) => f.key === "email" || f.key === "phone")) return "Das Formular braucht „E-Mail“ oder „Telefon“, damit Sie antworten können.";
	if ((d.confirmByMail || d.statusPage) && !d.fields.some((f) => f.key === "email")) return "Für Bestätigung und Kundenportal braucht das Formular das Feld „E-Mail“.";
	const unnamed = d.fields.findIndex((f) => !f.label.trim());
	if (unnamed >= 0) return `Feld ${unnamed + 1} hat noch keine Bezeichnung.`;
	const empty = d.fields.find((f) => f.kind === "select" && !toField(f).options?.length);
	if (empty) return `„${empty.label}“ braucht mindestens eine Auswahlmöglichkeit.`;
	const wrong = lines(d.notifyText).find((e) => !mail.test(e));
	if (wrong) return `Ungültige E-Mail-Adresse: ${wrong}`;
	if (!d.responsibleUserId) return "Bitte „Zentrale“ oder eine zuständige Person wählen.";
	if (d.responsibleUserId === CENTRAL && !lines(d.notifyText).length) return "Für die Zentrale bitte mindestens eine E-Mail-Adresse angeben.";
	if (!/^#[0-9a-f]{6}$/i.test(d.color)) return "Die Farbe ist ungültig (Beispiel: #0f62fe).";
	if (d.privacyUrl?.trim() && !/^https?:\/\//i.test(d.privacyUrl.trim())) return "Die Adresse der Datenschutzerklärung muss mit https:// beginnen.";
	return null;
}

export type PresetKey = "short" | "site" | "callback";
const standard = (key: string): InquiryFormField => standardFields.find((f) => f.key === key)!;

export const formPresets: { key: PresetKey; name: string; description: string; icon: string; fields: (string | InquiryFormField)[]; title: string; intro: string }[] = [
	{ key: "site", name: "Bauvorhaben anfragen", icon: "sap-icon://building", title: "Anfrage Estricharbeiten",
		description: "Projektart, Estrich, Fläche, Zeitraum, Kontakt, Baustelle sowie Fotos und Pläne",
		intro: "Beschreiben Sie kurz Ihr Bauvorhaben. Je genauer die Angaben, desto schneller können wir Ihnen ein Angebot machen.",
		fields: [
			{ key: "projectType", label: "Projektart", kind: "select", options: ["Neubau", "Sanierung", "Anbau / Erweiterung", "Gewerbe / Industrie", "Sonstiges"] },
			{ ...standard("screedType"), label: "Estrichart" },
			{ ...standard("areaSquareMeters"), label: "Ungefähre Fläche (m²)", placeholder: "z. B. 120" },
			{ ...standard("desiredStart"), required: false },
			{ key: "underfloorHeating", label: "Fußbodenheizung vorhanden oder geplant", kind: "checkbox" },
			{ ...standard("firstName"), required: true }, { ...standard("name"), label: "Nachname" }, "email", "phone",
			{ ...standard("siteStreet"), required: true }, { ...standard("sitePostalCode"), required: true }, { ...standard("siteCity"), required: true },
			{ ...standard("message"), label: "Ihre Nachricht", required: true, placeholder: "Beschreiben Sie kurz Ihr Vorhaben" }, "files",
		] },
	{ key: "short", name: "Kontaktformular", icon: "sap-icon://email", title: "Nehmen Sie Kontakt auf", description: "Name, E-Mail, Telefon und Nachricht",
		intro: "Schreiben Sie uns. Wir melden uns in Kürze.", fields: ["name", "email", "phone", "subject", "message"] },
	{ key: "callback", name: "Rückrufbitte", icon: "sap-icon://call", title: "Rückruf vereinbaren", description: "Nur Name, Telefon und kurzes Anliegen",
		intro: "Hinterlassen Sie Ihre Nummer. Wir rufen Sie zurück.", fields: ["name", "phone", "subject"] },
];

export function presetFields(key: PresetKey): FieldRow[] {
	const preset = formPresets.find((p) => p.key === key)!;
	return preset.fields.map((k) => {
		const f = typeof k === "string" ? standard(k) : k;
		// Ohne E-Mail im Formular ist das Telefon die einzige Rückmeldemöglichkeit.
		return toRow({ ...f, required: f.required || (f.key === "phone" && !preset.fields.includes("email")) });
	});
}

/** Zeile im Verlauf einer Anfrage. */
export function entryView(e: InquiryEntry): { icon: string; title: string; text: string; tone: string } {
	const status = e.status ? inquiryStatus[e.status as InquiryStatus].text : "";
	switch (e.kind) {
		case "received": return { icon: "sap-icon://inbox", title: "Anfrage eingegangen", text: e.text ?? "", tone: "created" };
		case "statusChanged": return { icon: "sap-icon://process", title: `Status: ${status}`, text: "", tone: "status" };
		case "note": return { icon: "sap-icon://notes", title: "Interne Notiz", text: e.text ?? "", tone: "note" };
		case "messageToCustomer": return { icon: "sap-icon://paper-plane", title: "Nachricht an den Kunden", text: e.text ?? "", tone: "comment" };
		case "customerMessage": return { icon: "sap-icon://comment", title: "Nachricht des Kunden", text: e.text ?? "", tone: "comment" };
		case "mail": {
			// „Eingangsbestätigung nicht gesendet: Grund“ in Titel und Grund teilen
			const [title, ...reason] = (e.text ?? "E-Mail").split(": ");
			return { icon: "sap-icon://email", title, text: reason.join(": "), tone: "" };
		}
		case "assigned": return { icon: "sap-icon://person-placeholder", title: `Zuständig: ${e.text ?? ""}`, text: "", tone: "" };
		case "converted": return { icon: "sap-icon://folder-full", title: `Bauakte ${e.text ?? ""} angelegt`.replace("  ", " "), text: "", tone: "status" };
	}
}
