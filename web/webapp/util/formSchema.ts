/**
 * Formular-Schema der Basisdaten (B7): Gruppen und Felder aus dem Formular-Designer. Wird im Anlage-Assistenten,
 * beim Bearbeiten der Kennwerte, in den Basisdaten der Übersicht und für die Badges im Kopf verwendet.
 */
import { get } from "./api";
import { area, date } from "./format";
import { floorChoices, joinFloors, parseFloors } from "./floors";
import type { Field } from "./forms";
import type { BauakteDetail } from "./models";
import type { BauakteProject } from "./project";

export type SchemaFieldType = "text" | "textarea" | "number" | "integer" | "select" | "boolean" | "date" | "check" | "time" | "photo" | "section";

export interface SchemaField {
	key: string;
	label: string;
	type: SchemaFieldType;
	path: string;
	list?: string | null;
	unit?: string | null;
	required?: boolean;
	help?: string | null;
	badge?: boolean;
	builtin?: boolean;
	/** Erstbegehung: Fotos je Punkt anbieten. Bauakte (eingebaut, z. B. Mischplatz): Fotos zum Feld unter `<path>PhotoIds`. */
	photos?: boolean;
	/** Nur anzeigen, wenn das Ja/Nein-Feld mit diesem Schlüssel auf „ja“ steht (z. B. Ort des Wasseranschlusses). */
	showIf?: string | null;
	/** Erstbegehung: Ziel in den Basisdaten (z. B. project.totalArea). */
	target?: string | null;
	/** Nur Bautagebuch: ausgeblendet (Werte bleiben erhalten). */
	inactive?: boolean;
	/** Nur Bautagebuch: nur für diese Objektarten der Bauakte (leer: alle). */
	objectTypes?: string[] | null;
}

export interface SchemaGroup { key: string; label: string; fields: SchemaField[] }
export interface ListOption { key: string; label: string; shortLabel: string | null }
export interface FormSchema {
	id: string; key: string; version: number; groups: SchemaGroup[]; lists: Record<string, ListOption[]>;
	/** Nur „bauakte“: Wichtigste Angaben in Anzeigereihenfolge (Verwaltung › Stammdaten); fehlt bei älteren Servern. */
	keyFields?: string[] | null;
	/** Nur „bautagebuch“: Tagesbericht-Einstellungen (Stammdaten › Tagesbericht); fehlt bei älteren Servern. */
	dailyReport?: import("./diary").DailyReportConfig | null;
}

/** Höchstzahl der Wichtigsten Angaben. */
export const KEY_FIELDS_MAX = 10;
/** Vorgabe des Servers, falls er noch keine Auswahl liefert (ältere Server). */
export const DEFAULT_KEY_FIELDS = ["projectType", "screedType", "baseLeveling", "construction", "nominalThicknessMm", "totalArea", "underfloorHeating", "heatingType", "strengthClass",
	"desiredDate"];

/** Für die Wichtigsten Angaben wählbar: alle Felder außer mehrzeiligen Texten (die stehen als Textblöcke). */
export function isKeyFieldSelectable(f: SchemaField): boolean {
	return f.type !== "textarea";
}

/** Wichtigste Angaben: Schlüssel in Anzeigereihenfolge, nur vorhandene wählbare Felder, höchstens zehn. */
export function keyFieldKeys(schema: FormSchema): string[] {
	const available = new Set(fieldsOf(schema).filter(isKeyFieldSelectable).map((f) => f.key));
	return [...new Set(schema.keyFields ?? DEFAULT_KEY_FIELDS)].filter((k) => available.has(k)).slice(0, KEY_FIELDS_MAX);
}

/** Wichtigste Angaben mit lesbaren Werten; leere Felder stehen mit „Keine Angabe“ da, damit die Reihe immer gleich aussieht. */
export function keyFacts(schema: FormSchema, b: Pick<BauakteDetail, "project" | "plannedStart" | "plannedEnd"> | null): { key: string; label: string; value: string }[] {
	const byKey = new Map(fieldsOf(schema).map((f) => [f.key, f]));
	// Felder „nur bei Ja“ (z. B. Art der Fußbodenheizung) entfallen, solange das Ja/Nein-Feld nicht auf „ja“ steht.
	const shown = (f: SchemaField) => isShown(schema, f, (key) => readValue(b, byKey.get(key)?.path ?? ""));
	return keyFieldKeys(schema).map((k) => byKey.get(k)!).filter(shown).map((f) => {
		const v = readValue(b, f.path);
		return { key: f.key, label: f.label, value: v === null || v === undefined || v === "" ? "Keine Angabe" : displayValue(schema, f, v) };
	});
}

const cached = new Map<string, Promise<FormSchema | null>>();

/** Formular-Schema der Stammdaten („bauakte“, „erstbegehung“), zwischengespeichert. */
export function formSchema(key: string, force = false): Promise<FormSchema | null> {
	if (force || !cached.has(key)) {
		cached.set(key, get<FormSchema>(`forms/${key}`).catch(() => {
			cached.delete(key);
			return null;
		}));
	}
	return cached.get(key)!;
}

export function bauakteSchema(force = false): Promise<FormSchema | null> {
	return formSchema("bauakte", force);
}

/** Wert eines Feldes aus der Bauakte lesen (path: project.x, project.custom.x oder Feld der Bauakte). */
export function readValue(b: Pick<BauakteDetail, "project" | "plannedStart" | "plannedEnd"> | null, path: string): unknown {
	if (!b) return null;
	const parts = path.split(".");
	let cur: unknown = b;
	for (const p of parts) cur = cur && typeof cur === "object" ? (cur as Record<string, unknown>)[p] : undefined;
	return cur ?? null;
}

/** Formularwerte (Schlüssel = Feldschlüssel) in project/custom und Bauakten-Felder schreiben. */
export function writeValues(schema: FormSchema, values: Record<string, unknown>, base: BauakteProject | null | undefined):
	{ project: BauakteProject; plannedStart?: string | null; plannedEnd?: string | null } {
	const project: BauakteProject & { custom?: Record<string, unknown> } = { ...(base ?? {}), custom: { ...((base as { custom?: Record<string, unknown> } | null)?.custom ?? {}) } };
	const out: { project: BauakteProject; plannedStart?: string | null; plannedEnd?: string | null } = { project };
	for (const f of fieldsOf(schema)) {
		if (!(f.key in values)) continue;
		let v = values[f.key];
		if (isFloorsField(f) && Array.isArray(v)) v = joinFloors(v as string[]);
		if (typeof v === "string") v = v.trim() || null;
		if (v === undefined || (typeof v === "number" && !Number.isFinite(v))) v = null;
		if (f.type === "integer" && typeof v === "number") v = Math.round(v);
		if (f.path.startsWith("project.custom.")) {
			const key = f.path.slice("project.custom.".length);
			if (v === null) delete project.custom![key]; else project.custom![key] = v;
		} else if (f.path.startsWith("project.")) {
			(project as Record<string, unknown>)[f.path.slice("project.".length)] = v;
		} else if (f.path === "plannedStart" || f.path === "plannedEnd") {
			out[f.path] = v as string | null;
		}
	}
	// Freitext „nur bei Ja“ (z. B. Ort Wasseranschluss) entfällt, wenn das Ja/Nein-Feld auf „nein“ steht (wie auf dem Server). Auswahlwerte
	// (z. B. Art der Fußbodenheizung) bleiben gespeichert und sind dann nur ausgeblendet.
	for (const f of fieldsOf(schema)) {
		const owner = f.showIf ? fieldsOf(schema).find((x) => x.key === f.showIf) : undefined;
		if (owner && f.type !== "select" && owner.key in values && values[owner.key] === false && f.path.startsWith("project.")
			&& !f.path.startsWith("project.custom.")) {
			(project as Record<string, unknown>)[f.path.slice("project.".length)] = null;
		}
	}
	if (!Object.keys(project.custom!).length) delete project.custom;
	return out;
}

/** Feld sichtbar? Felder mit `showIf` nur, wenn das zugehörige Ja/Nein-Feld auf „ja“ steht. */
export function isShown(schema: FormSchema, f: SchemaField, values: (key: string) => unknown): boolean {
	if (!f.showIf) return true;
	return !fieldsOf(schema).some((x) => x.key === f.showIf) || values(f.showIf) === true;
}

/** Weg der Foto-IDs eines Feldes mit Fotos (z. B. „mixingSitePhotoIds“ in project); sonst null. */
export function photoKey(f: SchemaField): string | null {
	return f.photos && f.builtin && f.path.startsWith("project.") && !f.path.startsWith("project.custom.") ? `${f.path.slice("project.".length)}PhotoIds` : null;
}

/** Eingebautes Feld „Geschosse“ (Text „KG, EG, OG“), im Formular als Mehrfachauswahl. */
function isFloorsField(f: SchemaField): boolean {
	return f.key === "floors" && f.path === "project.floors" && f.type === "text";
}

export function fieldsOf(schema: FormSchema): SchemaField[] {
	return schema.groups.flatMap((g) => g.fields);
}

/** Felder für openForm (Gruppen als Abschnitte). */
export function formFields(schema: FormSchema, current?: Pick<BauakteDetail, "project" | "plannedStart" | "plannedEnd"> | null): Field[] {
	const out: Field[] = [];
	for (const g of schema.groups) {
		out.push({ key: `__${g.key}`, label: g.label, type: "section" });
		for (const f of g.fields) {
			const keep = current ? readValue(current, f.path) as string | null : null;
			const options = f.list ? (schema.lists[f.list] ?? []).map((o) => ({ key: o.key, text: o.label })) : undefined;
			if (options && keep && !options.some((o) => o.key === keep)) options.push({ key: keep, text: keep });
			const base: Field = { key: f.key, label: f.label, required: !!f.required, help: f.help ?? undefined, unit: f.unit ?? undefined,
				visibleWhen: f.showIf && fieldsOf(schema).some((x) => x.key === f.showIf) ? f.showIf : undefined };
			switch (f.type) {
				case "select": out.push(f.builtin && f.key === "strengthClass"
					? { ...base, maxLength: 30, suggestions: options?.map((o) => o.text) }
					: { ...base, type: "select", options, placeholder: "–" }); break;
				// Geschosse werden gewählt, nicht getippt (gespeichert wie bisher als „KG, EG, OG“).
				case "text": if (isFloorsField(f)) {
					out.push({ ...base, type: "multi", placeholder: "Geschosse wählen", options: floorChoices(keep, []).map((x) => ({ key: x, text: x })) });
					break;
				}
				out.push({ ...base, maxLength: textMaxLength(f), suggestions: f.list ? (schema.lists[f.list] ?? []).map((o) => o.label) : undefined }); break;
				case "textarea": out.push({ ...base, type: "textarea", rows: 4, maxLength: f.builtin ? 1000 : 2000 }); break;
				case "number": out.push({ ...base, type: "number", min: 0, max: 1_000_000 }); break;
				case "integer": out.push({ ...base, type: "integer", min: 0, max: 100_000 }); break;
				case "boolean": out.push({ ...base, type: "switch" }); break;
				case "date": out.push({ ...base, type: "date" }); break;
			}
		}
	}
	return out;
}

/** Höchstlänge eines Textfeldes wie auf dem Server (eingebaute Baustellenbedingungen länger als übrige eingebaute Felder). */
export function textMaxLength(f: SchemaField): number {
	if (!f.builtin) return 2000;
	if (["buildingAccess", "mixingSite", "semiTrailerNote"].includes(f.key)) return 1000;
	if (["waterOnSiteLocation", "powerOnSiteLocation"].includes(f.key)) return 200;
	return 100;
}

/** Startwerte für openForm aus der Bauakte. */
export function initialValues(schema: FormSchema, b: Pick<BauakteDetail, "project" | "plannedStart" | "plannedEnd"> | null): Record<string, unknown> {
	const out: Record<string, unknown> = {};
	for (const f of fieldsOf(schema)) {
		const v = readValue(b, f.path);
		if (v !== null && v !== undefined) out[f.key] = isFloorsField(f) ? parseFloors(String(v)) : v;
	}
	return out;
}

/** Lesbarer Wert für Anzeige und Badges. */
export function displayValue(schema: FormSchema, f: SchemaField, v: unknown): string {
	if (v === null || v === undefined || v === "") return "–";
	if (f.type === "boolean") return v ? "ja" : "nein";
	if (f.type === "date") return date(String(v));
	if (f.type === "select" && f.list) return (schema.lists[f.list] ?? []).find((o) => o.key === v)?.label ?? String(v);
	if (f.type === "number") return f.unit === "m²" ? area(Number(v)) : `${new Intl.NumberFormat("de-DE", { maximumFractionDigits: 2 }).format(Number(v))}${f.unit ? ` ${f.unit}` : ""}`;
	if (f.type === "integer") return `${v}${f.unit ? ` ${f.unit}` : ""}`;
	return String(v);
}

/** Gruppen mit lesbaren Werten für die Basisdaten-Anzeige. */
export function viewGroups(schema: FormSchema, b: Pick<BauakteDetail, "project" | "plannedStart" | "plannedEnd"> | null,
	options: { skipTextareas?: boolean; skipKeys?: Iterable<string>; skipEmpty?: boolean } = {}): { label: string; rows: { label: string; value: string }[] }[] {
	// Mehrzeilige Freitexte stehen auf Wunsch als eigene Textblöcke (util/freeText.ts) statt in der Spaltenansicht,
	// die Wichtigsten Angaben auf Wunsch nur oben (skipKeys). Leere Felder entfallen auf Wunsch (skipEmpty), Gruppen ohne
	// Werte damit ganz.
	const skip = new Set(options.skipKeys ?? []);
	const empty = (v: unknown) => v === null || v === undefined || v === "";
	return schema.groups
		.map((g) => ({ label: g.label, rows: g.fields.filter((f) => !(options.skipTextareas && f.type === "textarea") && !skip.has(f.key)
			&& !(options.skipEmpty && empty(readValue(b, f.path)))
			&& isShown(schema, f, (key) => readValue(b, fieldsOf(schema).find((x) => x.key === key)?.path ?? "")))
			.map((f) => ({ label: f.label, value: displayValue(schema, f, readValue(b, f.path)) })) }))
		.filter((g) => g.rows.length > 0);
}

