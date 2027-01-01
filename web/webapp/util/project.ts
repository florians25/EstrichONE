/**
 * Kennwerte des Bauvorhabens (Feld „project“ der Bauakte, auch im Sync): Auswahllisten, Formularfelder,
 * Anzeige in den Basisdaten und Badges im Kopf.
 */
import Input from "sap/m/Input";
import Select from "sap/m/Select";
import Item from "sap/ui/core/Item";
import CheckBox from "sap/m/CheckBox";
import TextArea from "sap/m/TextArea";
import DatePicker from "sap/m/DatePicker";
import Label from "sap/m/Label";
import MultiComboBox from "sap/m/MultiComboBox";
import { formTitle } from "./formLayout";
import type Control from "sap/ui/core/Control";
import { area, parseNumber } from "./format";
import { floorChoices, joinFloors } from "./floors";
import type { Field } from "./forms";
import { textMaxLength, type FormSchema, type SchemaField } from "./formSchema";

export interface BauakteProject {
	/** Neubau, Sanierung, Anbau … (Werteliste „projectType“). */
	projectType?: string | null;
	objectType?: string | null;
	totalArea?: number | null;
	screedType?: string | null;
	/** Ausgleichsschicht auf der Bodenplatte (Werteliste „baseLeveling“), zusätzlich zur Estrichart. */
	baseLeveling?: string | null;
	construction?: string | null;
	nominalThicknessMm?: number | null;
	strengthClass?: string | null;
	underfloorHeating?: boolean | null;
	heatingType?: string | null;
	insulation?: string | null;
	insulationThicknessMm?: number | null;
	floors?: string | null;
	priority?: string | null;
	waterOnSite?: boolean | null;
	powerOnSite?: boolean | null;
	/** Wunschtermin des Kunden (ISO-Datum); die Ausführung ergibt sich aus der Planung. */
	desiredDate?: string | null;
	buildingAccess?: string | null;
	mixingSite?: string | null;
	/** Fotos zum Mischplatz (Datei-IDs dieser Bauakte). */
	mixingSitePhotoIds?: string[] | null;
	semiTrailerAccess?: boolean | null;
	semiTrailerNote?: string | null;
	waterOnSiteLocation?: string | null;
	powerOnSiteLocation?: string | null;
	residualSand?: string | null;
	/** Eigene Felder aus dem Formular-Designer. */
	custom?: Record<string, unknown> | null;
}

export const objectTypes: Record<string, string> = {
	efh: "Einfamilienhaus", mfh: "Mehrfamilienhaus", commercial: "Gewerbe", industrial: "Industrie/Halle",
	public: "Öffentlicher Bau", renovation: "Sanierung", other: "Sonstiges",
};
export const screedTypes: Record<string, string> = {
	ct: "Zementestrich (CT)", caf: "Calciumsulfat-Fließestrich (CAF)", as: "Gussasphalt (AS)", dry: "Trockenestrich", other: "Sonstiges",
};
export const baseLevelings: Record<string, string> = {
	eps075: "EPS-Estrich WLG 075", eps038: "EPS-Estrich WLG 038", cement: "Zementärer Ausgleich",
};
export const screedShort: Record<string, string> = { ct: "CT", caf: "CAF", as: "AS", dry: "Trockenestrich", other: "Sonstiges" };
export const constructions: Record<string, string> = {
	bonded: "Verbundestrich", separatingLayer: "Auf Trennlage", floating: "Schwimmend", heated: "Heizestrich",
};
export const priorities: Record<string, { text: string; state: string }> = {
	low: { text: "Niedrig", state: "None" }, normal: { text: "Normal", state: "None" },
	high: { text: "Hoch", state: "Warning" }, urgent: { text: "Dringend", state: "Error" },
};
const heatingTypes = ["Warmwasser-Fußbodenheizung", "Elektrische Fußbodenheizung", "Trockensystem", "Kapillarrohrsystem", "Sonstige"];
const strengthClasses = ["C20-F3", "C25-F4", "C30-F5", "C35-F5", "CA-C25-F4", "CA-C30-F5", "IC10", "IC15"];

const opts = (map: Record<string, string>) => Object.entries(map).map(([key, text]) => ({ key, text }));
const yesNo = (v: boolean | null | undefined) => (v === true ? "ja" : v === false ? "nein" : "–");

/** Felder für openForm (Kennwerte bearbeiten). */
export function projectFields(): Field[] {
	return [
		{ key: "objectType", label: "Objektart", type: "select", options: opts(objectTypes), placeholder: "–" },
		{ key: "floors", label: "Geschosse", maxLength: 100, placeholder: "z. B. KG, EG, OG" },
		{ key: "totalArea", label: "Gesamtfläche", type: "number", min: 0, max: 1_000_000, unit: "m²" },
		{ key: "priority", label: "Priorität", type: "select", options: Object.entries(priorities).map(([key, p]) => ({ key, text: p.text })), placeholder: "–" },
		{ key: "s1", label: "Estrich", type: "section" },
		{ key: "screedType", label: "Estrichart", type: "select", options: opts(screedTypes), placeholder: "–" },
		{ key: "baseLeveling", label: "Ausgleich Bodenplatte", type: "select", options: opts(baseLevelings), placeholder: "–" },
		{ key: "construction", label: "Konstruktion", type: "select", options: opts(constructions), placeholder: "–" },
		{ key: "nominalThicknessMm", label: "Nenndicke", type: "integer", min: 0, max: 1000, unit: "mm" },
		{ key: "strengthClass", label: "Festigkeitsklasse", maxLength: 30, suggestions: strengthClasses, placeholder: "z. B. C25-F4" },
		{ key: "underfloorHeating", label: "Fußbodenheizung", type: "switch" },
		{ key: "heatingType", label: "Art der Fußbodenheizung", maxLength: 100, suggestions: heatingTypes, visibleWhen: "underfloorHeating" },
		{ key: "insulation", label: "Dämmung", maxLength: 100, placeholder: "z. B. EPS 035 DEO" },
		{ key: "insulationThicknessMm", label: "Dämmdicke", type: "integer", min: 0, max: 1000, unit: "mm" },
		{ key: "s2", label: "Baustelle", type: "section" },
		{ key: "waterOnSite", label: "Wasser vor Ort", type: "switch" },
		{ key: "powerOnSite", label: "Strom vor Ort", type: "switch" },
	];
}

/** Werte aus openForm in das Sync-/API-Format bringen. */
export function projectFromValues(v: Record<string, unknown>): BauakteProject {
	const s = (k: string) => (typeof v[k] === "string" && (v[k] as string).trim() ? (v[k] as string).trim() : null);
	const n = (k: string) => (typeof v[k] === "number" && Number.isFinite(v[k]) ? (v[k] as number) : null);
	const b = (k: string) => (typeof v[k] === "boolean" ? (v[k] as boolean) : null);
	return {
		objectType: s("objectType"), totalArea: n("totalArea"), screedType: s("screedType"), baseLeveling: s("baseLeveling"), construction: s("construction"),
		nominalThicknessMm: n("nominalThicknessMm"), strengthClass: s("strengthClass"), underfloorHeating: b("underfloorHeating"),
		heatingType: s("heatingType"), insulation: s("insulation"), insulationThicknessMm: n("insulationThicknessMm"),
		floors: s("floors"), priority: s("priority"), waterOnSite: b("waterOnSite"), powerOnSite: b("powerOnSite"),
	};
}

/** Lesbare Werte für die Basisdaten. */
export function projectView(p: BauakteProject | null | undefined): Record<string, string> {
	const q = p ?? {};
	return {
		objectType: q.objectType ? objectTypes[q.objectType] ?? q.objectType : "–",
		totalArea: q.totalArea != null ? area(q.totalArea) : "–",
		screedType: q.screedType ? screedTypes[q.screedType] ?? q.screedType : "–",
		baseLeveling: q.baseLeveling ? baseLevelings[q.baseLeveling] ?? q.baseLeveling : "–",
		construction: q.construction ? constructions[q.construction] ?? q.construction : "–",
		thickness: q.nominalThicknessMm != null ? `${q.nominalThicknessMm} mm` : "–",
		strengthClass: q.strengthClass || "–",
		heating: q.underfloorHeating ? `ja${q.heatingType ? `, ${q.heatingType}` : ""}` : yesNo(q.underfloorHeating),
		insulation: [q.insulation, q.insulationThicknessMm != null ? `${q.insulationThicknessMm} mm` : null].filter(Boolean).join(", ") || "–",
		floors: q.floors || "–",
		priority: q.priority ? priorities[q.priority]?.text ?? q.priority : "–",
		utilities: `Wasser ${yesNo(q.waterOnSite)}, Strom ${yesNo(q.powerOnSite)}`,
	};
}

/** Steuerelemente für den Anlage-Assistenten (Abschnitt „Estrich-Kennwerte“). */
export function projectWizardControls(prefix: string): { content: Control[]; read: () => BauakteProject; period: () => { start: string | null; end: string | null } } {
	const select = (id: string, map: Record<string, string>) => {
		const s = new Select(`${prefix}${id}`, { width: "100%", forceSelection: false, items: [new Item({ key: "", text: "–" })] });
		for (const [key, text] of Object.entries(map)) s.addItem(new Item({ key, text }));
		return s;
	};
	const objectType = select("ObjectType", objectTypes);
	const screedType = select("ScreedType", screedTypes);
	const baseLeveling = select("BaseLeveling", baseLevelings);
	const construction = select("Construction", constructions);
	const priority = select("Priority", Object.fromEntries(Object.entries(priorities).map(([k, v]) => [k, v.text])));
	const totalArea = new Input(`${prefix}TotalArea`, { width: "100%", description: "m²", fieldWidth: "70%", textAlign: "End" });
	const thickness = new Input(`${prefix}Thickness`, { width: "100%", description: "mm", fieldWidth: "70%", textAlign: "End", type: "Number" });
	const strength = new Input(`${prefix}Strength`, { width: "100%", maxLength: 30, placeholder: "z. B. C25-F4", showSuggestion: true,
		suggestionItems: strengthClasses.map((t) => new Item({ text: t })) });
	const heating = new CheckBox(`${prefix}Heating`, { text: "Fußbodenheizung (Heizestrich)" });
	const insulation = new Input(`${prefix}Insulation`, { width: "100%", maxLength: 100, placeholder: "Art, z. B. EPS 035 DEO" });
	const insulationMm = new Input(`${prefix}InsulationMm`, { width: "100%", description: "mm", fieldWidth: "70%", textAlign: "End", type: "Number" });
	const floors = floorPicker(`${prefix}Floors`);
	const start = new DatePicker(`${prefix}Start`, { width: "100%", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy" });
	const end = new DatePicker(`${prefix}End`, { width: "100%", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy" });
	const water = new CheckBox(`${prefix}Water`, { text: "Wasser vor Ort" });
	const power = new CheckBox(`${prefix}Power`, { text: "Strom vor Ort" });
	const l = (text: string, c: Control) => new Label({ text, labelFor: c });
	const int = (i: Input) => { const v = parseNumber(i.getValue()); return v == null ? null : Math.round(v); };
	return {
		content: [
			formTitle("Estrich-Kennwerte"),
			l("Objektart", objectType), objectType,
			l("Gesamtfläche", totalArea), totalArea,
			l("Estrichart", screedType), screedType,
			l("Ausgleich Bodenplatte", baseLeveling), baseLeveling,
			l("Konstruktion", construction), construction,
			l("Nenndicke", thickness), thickness,
			l("Festigkeitsklasse", strength), strength,
			new Label({ text: "" }), heating,
			l("Dämmung", insulation), insulation,
			l("Dämmdicke", insulationMm), insulationMm,
			l("Geschosse", floors), floors,
			l("Ausführung von", start), start,
			l("bis", end), end,
			l("Priorität", priority), priority,
			new Label({ text: "Vor Ort" }), water, power,
		],
		read: () => ({
			objectType: objectType.getSelectedKey() || null, totalArea: parseNumber(totalArea.getValue()),
			screedType: screedType.getSelectedKey() || null, baseLeveling: baseLeveling.getSelectedKey() || null,
			construction: construction.getSelectedKey() || (heating.getSelected() ? "heated" : null),
			nominalThicknessMm: int(thickness), strengthClass: strength.getValue().trim() || null,
			underfloorHeating: heating.getSelected() ? true : null, heatingType: null,
			insulation: insulation.getValue().trim() || null, insulationThicknessMm: int(insulationMm),
			floors: joinFloors(floors.getSelectedKeys()), priority: priority.getSelectedKey() || null,
			waterOnSite: water.getSelected() ? true : null, powerOnSite: power.getSelected() ? true : null,
		}),
		period: () => ({ start: start.getValue() || null, end: end.getValue() || null }),
	};
}

/** Mehrfachauswahl der Geschosse (übliche Liste, Reihenfolge des Baus); Ergebnis als „KG, EG, OG“ über joinFloors. */
function floorPicker(id: string): MultiComboBox {
	return new MultiComboBox(id, { width: "100%", placeholder: "Geschosse wählen", showSelectAll: false,
		items: floorChoices(null, []).map((f) => new Item({ key: f, text: f })) });
}

/** Optionen für schemaWizardControls. */
export interface WizardControlOptions {
	/** Ja/Nein-Felder als Auswahl „Keine Angabe, Ja, Nein“ statt Ankreuzfeld (damit „nein“ ausdrückbar ist). */
	yesNo?: boolean;
	/** Zusätzliches Element unter einem Feld (z. B. Fotos zum Mischplatz). */
	extra?: (field: SchemaField) => Control | null;
	/** Gruppenüberschriften weglassen (eine Gruppe je Formular). */
	noTitles?: boolean;
}

/** Steuerelemente für den Anlage-Assistenten aus dem Formular-Schema (Gruppen als Zwischenüberschriften). */
export function schemaWizardControls(schema: FormSchema, prefix: string, onChange: () => void, options: WizardControlOptions = {}):
	{ content: Control[]; read: () => Record<string, unknown>; missing: () => string[] } {
	const content: Control[] = [];
	const readers: { field: SchemaField; read: () => unknown; parts: Control[] }[] = [];
	const visible = (f: SchemaField): boolean => {
		if (!f.showIf) return true;
		const owner = readers.find((r) => r.field.key === f.showIf);
		return !owner || owner.read() === true;
	};
	const applyVisibility = () => {
		for (const r of readers) for (const c of r.parts) c.setVisible(visible(r.field));
	};
	const changed = () => {
		applyVisibility();
		onChange();
	};
	for (const g of schema.groups) {
		if (!options.noTitles) content.push(formTitle(g.label));
		for (const f of g.fields) {
			const id = `${prefix}F_${f.key}`;
			let control: Control;
			let read: () => unknown;
			const options_ = f.list ? schema.lists[f.list] ?? [] : [];
			switch (f.type) {
				case "select": {
					const sel = new Select(id, { width: "100%", forceSelection: false, items: [new Item({ key: "", text: "–" }), ...options_.map((o) => new Item({ key: o.key, text: o.label }))] });
					sel.attachChange(changed);
					control = sel; read = () => sel.getSelectedKey() || null; break;
				}
				case "boolean": {
					if (options.yesNo) {
						const sel = new Select(id, { width: "100%", forceSelection: false, selectedKey: "", items: [
							new Item({ key: "", text: "Keine Angabe" }), new Item({ key: "yes", text: "Ja" }), new Item({ key: "no", text: "Nein" })] });
						sel.attachChange(changed);
						control = sel; read = () => (sel.getSelectedKey() === "yes" ? true : sel.getSelectedKey() === "no" ? false : null); break;
					}
					const cb = new CheckBox(id, { text: f.label });
					cb.attachSelect(changed);
					control = cb; read = () => (cb.getSelected() ? true : null); break;
				}
				case "date": {
					const dp = new DatePicker(id, { width: "100%", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy" });
					dp.attachChange(changed);
					control = dp; read = () => dp.getValue() || null; break;
				}
				case "textarea": {
					const ta = new TextArea(id, { rows: 3, width: "100%", maxLength: f.builtin ? 1000 : 2000, placeholder: f.help ?? "", growing: true, growingMaxLines: 8 });
					ta.attachLiveChange(changed);
					control = ta; read = () => ta.getValue().trim() || null; break;
				}
				case "number": case "integer": {
					const inp = new Input(id, { width: "100%", description: f.unit ?? "", fieldWidth: f.unit ? "70%" : "100%", textAlign: "End" });
					inp.attachLiveChange(changed);
					control = inp; read = () => { const v = parseNumber(inp.getValue()); return v == null ? null : f.type === "integer" ? Math.round(v) : v; }; break;
				}
				default: {
					if (f.key === "floors" && f.path === "project.floors" && f.type === "text") {
						// Geschosse werden gewählt, nicht getippt.
						const mc = floorPicker(id);
						mc.attachSelectionFinish(changed);
						control = mc; read = () => joinFloors(mc.getSelectedKeys()); break;
					}
					const inp = new Input(id, { width: "100%", maxLength: textMaxLength(f), placeholder: f.help ?? "", showSuggestion: options_.length > 0,
						suggestionItems: options_.map((o) => new Item({ text: o.label })) });
					inp.attachLiveChange(changed);
					control = inp; read = () => inp.getValue().trim() || null;
				}
			}
			const label = new Label({ text: f.type === "boolean" && !options.yesNo ? "" : f.label, labelFor: control, required: !!f.required });
			const parts: Control[] = [label, control];
			const extra = options.extra?.(f);
			if (extra) parts.push(new Label({ text: "" }), extra);
			content.push(...parts);
			const field = f;
			readers.push({ field, read: () => (visible(field) ? read() : null), parts });
		}
	}
	applyVisibility();
	return {
		content,
		read: () => Object.fromEntries(readers.map((r) => [r.field.key, r.read()])),
		missing: () => readers.filter((r) => r.field.required && visible(r.field) && (r.read() === null || r.read() === "")).map((r) => r.field.label),
	};
}
