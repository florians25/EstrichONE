/**
 * Reine Hilfsfunktionen des Anlage-Assistenten (ohne UI5, mit Vitest geprüft): Aufteilung des Formular-Schemas,
 * Beteiligte und Termin der Erstbegehung.
 */
import { fieldsOf, type FormSchema } from "./formSchema";

/** Lokale Zeit ohne Zeitzone (wie der Terminkalender: yyyy-MM-ddTHH:mm:00). */
const iso = (d: Date): string => {
	const p = (n: number) => String(n).padStart(2, "0");
	return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}:00`;
};

/** Termine bei der Anlage: Wunschtermin des Kunden und Priorität. Der Ausführungszeitraum ergibt sich aus der Planung. */
const scheduleFields = ["desiredDate", "priority"];
/** Bei der Anlage nicht erfragt (ergibt sich aus der Einsatzplanung; in der Bauakte weiter bearbeitbar). */
const notOnCreate = ["plannedStart", "plannedEnd"];
/** Eingebaute Baustellenbedingungen (Gruppe „Baustelle“), auch wenn sie im Designer in eine andere Gruppe verschoben sind. */
export const siteConditionKeys = ["buildingAccess", "mixingSite", "semiTrailerAccess", "semiTrailerNote", "waterOnSite", "waterOnSiteLocation",
	"powerOnSite", "powerOnSiteLocation", "residualSand"];

type Fields = FormSchema["groups"][number]["fields"];

/**
 * Formular-Schema auf die Schritte des Anlage-Assistenten verteilen:
 *  - object: Objekt und Estrich (alle übrigen Felder in den Gruppen der Stammdaten),
 *  - conditions: Baustellenbedingungen (Gruppe „Baustelle“ und die eingebauten Bedingungen),
 *  - schedule: Termine (Wunschtermin, Priorität),
 *  - texts: Freitexte (mehrzeilige Felder), erst im letzten Schritt.
 * Ausführung von/bis entfällt bei der Anlage.
 */
export function splitSchema(schema: FormSchema): { object: FormSchema; conditions: FormSchema; schedule: FormSchema; texts: FormSchema } {
	const all = fieldsOf(schema);
	const isText = (f: Fields[number]) => f.type === "textarea";
	const scheduleList = scheduleFields.map((k) => all.find((f) => f.key === k && !isText(f))).filter((f) => !!f) as Fields;
	const isSiteGroup = (g: FormSchema["groups"][number]) => g.key === "baustelle" || g.label.trim().toLowerCase() === "baustelle";
	const conditionList = schema.groups.flatMap((g) => g.fields.filter((f) => !isText(f) && !scheduleFields.includes(f.key) && !notOnCreate.includes(f.key)
		&& (isSiteGroup(g) || (f.builtin && siteConditionKeys.includes(f.key)))));
	const used = new Set([...scheduleList, ...conditionList].map((f) => f.key));
	const groupsWhere = (keep: (f: Fields[number]) => boolean) =>
		schema.groups.map((g) => ({ ...g, fields: g.fields.filter(keep) })).filter((g) => g.fields.length > 0);
	return {
		object: { ...schema, groups: groupsWhere((f) => !isText(f) && !used.has(f.key) && !notOnCreate.includes(f.key)) },
		conditions: { ...schema, groups: conditionList.length ? [{ key: "baustelle", label: "Baustellenbedingungen", fields: conditionList }] : [] },
		schedule: { ...schema, groups: scheduleList.length ? [{ key: "termine", label: "Termine", fields: scheduleList }] : [] },
		texts: { ...schema, groups: groupsWhere(isText) },
	};
}

/** Angaben zu einem Beteiligten (Bauleitung, Architekt) aus dem Assistenten. */
export interface PartyDraft { name: string; company: string; phone: string; email: string }

/** Anfrage für PUT bauakten/{id}/parties/{partyId}; `null`, wenn nichts erfasst ist. Ohne Namen gilt die Firma als Name. */
export function partyBody(role: string, d: PartyDraft): Record<string, unknown> | null {
	const t = (v: string) => v.trim() || null;
	const name = t(d.name) ?? t(d.company);
	if (!name) return null;
	return { role, contactId: null, name, company: t(d.company), phone: t(d.phone), email: t(d.email), note: null, version: null };
}

/** Wahl zur Erstbegehung im Assistenten. */
export type InspectionChoice = "later" | "appointment" | "now" | "waived";
export const inspectionChoices: { key: InspectionChoice; text: string }[] = [
	{ key: "later", text: "Später planen" },
	{ key: "appointment", text: "Termin für die Erstbegehung eintragen" },
	{ key: "now", text: "Direkt im Anschluss durchführen (z. B. jetzt beim Kunden vor Ort)" },
	{ key: "waived", text: "Erstbegehung nicht erforderlich" },
];

/** Beginn und Ende eines Termins aus Datum (yyyy-MM-dd), Uhrzeit (HH:mm) und Dauer in Minuten (lokale Zeit). */
export function appointmentSpan(day: string, time: string, minutes: number): { start: string; end: string } | null {
	const d = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day);
	const t = /^(\d{1,2}):(\d{2})$/.exec(time);
	if (!d || !t) return null;
	const start = new Date(Number(d[1]), Number(d[2]) - 1, Number(d[3]), Number(t[1]), Number(t[2]));
	return { start: iso(start), end: iso(new Date(start.getTime() + minutes * 60_000)) };
}
