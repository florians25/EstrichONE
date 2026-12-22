/**
 * Digitales Aufmaß: Datentypen der Schnittstelle, Zeilen für die Oberfläche und Anzeigetexte. Gerechnet wird nur auf dem Server
 * (nach der gewählten Normausgabe); hier entstehen Eingabezeilen und Texte. Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */
import { uuidv7 } from "./ids";

export type MeasurementKind = "area" | "opening" | "edgeStrip" | "movementJoint" | "controlJoint" | "profile" | "edge" | "interruption" | "step" | "measuringPoint" | "fixture";

export interface MeasurementLine { kind: MeasurementKind; text: string | null; count: number; expression: string; target?: MeasurementKind | null; perimeter?: string | null }
export interface MeasurementArea {
	id: string; roomId: string | null; floor: string | null; name: string; screedType: string | null; thicknessMillimeters: number | null; heated: boolean;
	thicknessPoints: number[]; lines: MeasurementLine[]; note?: string | null;
}
export interface LineResult { quantity: number | null; deducted: boolean | null; workingLength: number | null; problem: string | null }
export interface AreaResult {
	id: string; lines: LineResult[]; gross: number; deduction: number; net: number; averageThickness: number | null; minThickness: number | null;
	maxThickness: number | null; volume: number | null;
}
export interface MeasurementResult {
	areas: AreaResult[]; gross: number; deduction: number; overmeasured: number; net: number; volume: number; workingLength: number;
	totals: { kind: MeasurementKind; unit: string; quantity: number }[]; hasProblems: boolean;
}
export interface MeasurementRules { normId: string | null; standard: string; edition: string; openingLimit: number; interruptionLimit: number }
export interface MeasurementSummary {
	id: string; number: number; title: string; measuredOn: string; basis: "site" | "plan"; status: "draft" | "final"; net: number; volume: number; areaCount: number;
	rules: string; createdByName: string | null; updatedAt: string; fileId: string | null; version: number;
}
export interface Measurement {
	id: string; bauakteId: string; number: number; title: string; measuredOn: string; basis: "site" | "plan"; status: "draft" | "final"; note: string | null;
	rules: MeasurementRules; areas: MeasurementArea[]; result: MeasurementResult; finalizedAt: string | null; fileId: string | null; version: number;
}
export interface NormEdition {
	id: string; standard: string; edition: string; title: string; status: "valid" | "draft" | "withdrawn"; note: string | null; openingLimit: number | null;
	interruptionLimit: number | null; builtIn: boolean; billingBasis: boolean;
}

export const kinds: { key: MeasurementKind; text: string; unit: string }[] = [
	{ key: "area", text: "Fläche", unit: "m²" },
	{ key: "opening", text: "Aussparung", unit: "m²" },
	{ key: "edgeStrip", text: "Randdämmstreifen", unit: "m" },
	{ key: "movementJoint", text: "Bewegungsfuge", unit: "m" },
	{ key: "controlJoint", text: "Scheinfuge", unit: "m" },
	{ key: "profile", text: "Profil, Schiene", unit: "m" },
	{ key: "edge", text: "Kante, Sockel, Kehle", unit: "m" },
	{ key: "interruption", text: "Unterbrechung", unit: "m" },
	{ key: "step", text: "Stufe", unit: "St" },
	{ key: "measuringPoint", text: "CM-Messstelle", unit: "St" },
	{ key: "fixture", text: "Durchführung, Einbauteil", unit: "St" },
];
/** Längenmaße, zu denen eine Unterbrechung gehören kann. */
export const lengthKinds = kinds.filter((k) => k.unit === "m" && k.key !== "interruption");
export const kindOf = (key: MeasurementKind) => kinds.find((k) => k.key === key) ?? kinds[0];

export const normStatus: Record<NormEdition["status"], { text: string; state: string }> = {
	valid: { text: "Gültig", state: "Success" }, draft: { text: "Entwurf", state: "Warning" }, withdrawn: { text: "Zurückgezogen", state: "None" },
};

export const decimals = (value: number, digits = 2) => value.toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: digits });

/** Zeile in der Oberfläche: Eingaben als Text, dazu das Ergebnis des Servers. */
export interface LineRow {
	kind: MeasurementKind; text: string; count: string; expression: string; target: string; perimeter: string;
	resultText: string; remark: string; state: "None" | "Error" | "Warning" | "Success"; askPerimeter: boolean;
}
export interface AreaRow {
	id: string; roomId: string | null; floor: string; name: string; screedType: string; thickness: string; heated: boolean; points: string; note: string;
	lines: LineRow[]; title: string; netText: string; detail: string; expanded: boolean;
}

const parse = (text: string): number | null => {
	const clean = text.trim().replace(/\./g, text.includes(",") ? "" : ".").replace(",", ".");
	return /^-?\d+(\.\d+)?$/.test(clean) ? Number(clean) : null;
};

export const newLine = (kind: MeasurementKind): LineRow => ({
	kind, text: "", count: "1", expression: "", target: kind === "interruption" ? "edgeStrip" : "", perimeter: "", resultText: "", remark: "", state: "None", askPerimeter: false,
});

export const newArea = (name: string, floor = ""): AreaRow => ({
	id: uuidv7(), roomId: null, floor, name, screedType: "", thickness: "", heated: false, points: "", note: "", lines: [newLine("area")], title: "", netText: "", detail: "", expanded: true,
});

/** Messpunkte „62; 65 70“ → [62, 65, 70]; ungültige Angaben entfallen. */
export function parsePoints(text: string): number[] {
	return text.split(/[\s;,/]+/).map((p) => Number(p)).filter((n) => Number.isInteger(n) && n >= 1 && n <= 500);
}

export function toRows(sheet: Measurement, expanded: ReadonlySet<string>): AreaRow[] {
	return sheet.areas.map((a, i) => withResult({
		id: a.id, roomId: a.roomId, floor: a.floor ?? "", name: a.name, screedType: a.screedType ?? "", thickness: a.thicknessMillimeters?.toString() ?? "", heated: a.heated,
		points: a.thicknessPoints.join("; "), note: a.note ?? "", title: "", netText: "", detail: "", expanded: expanded.has(a.id),
		lines: a.lines.map((l) => ({ ...newLine(l.kind), text: l.text ?? "", count: l.count.toLocaleString("de-DE", { useGrouping: false }), expression: l.expression, target: l.target ?? "",
			perimeter: l.perimeter ?? "" })),
	}, sheet.result.areas[i]));
}

/** Ergebnisse des Servers in eine Zeile übernehmen (Eingaben bleiben). */
export function withResult(area: AreaRow, result: AreaResult | undefined): AreaRow {
	const title = [area.floor, area.name].filter((s) => s.trim()).join(", ");
	if (!result) return { ...area, title };
	const thickness = result.averageThickness === null ? "" : `${area.points ? "im Mittel " : ""}${result.averageThickness.toLocaleString("de-DE")} mm`;
	return {
		...area, title, netText: `${decimals(result.net)} m²`,
		detail: [area.screedType, thickness, area.heated ? "Heizestrich" : "", result.volume === null ? "" : `${decimals(result.volume)} m³`,
			area.points ? `min. ${result.minThickness} mm, max. ${result.maxThickness} mm` : ""].filter(Boolean).join(", "),
		lines: area.lines.map((line, i) => ({ ...line, ...lineResult(line, result.lines[i]) })),
	};
}

function lineResult(line: LineRow, r: LineResult | undefined): Pick<LineRow, "resultText" | "remark" | "state" | "askPerimeter"> {
	if (!r) return { resultText: "", remark: "", state: "None", askPerimeter: false };
	const unit = kindOf(line.kind).unit;
	const askPerimeter = line.kind === "opening" && r.deducted === true;
	// Leere neue Zeile: noch kein Fehler, nur noch nicht ausgefüllt.
	if (r.problem) return { resultText: "", remark: line.expression.trim() ? r.problem : "Rechenansatz fehlt noch", state: line.expression.trim() ? "Error" : "Warning", askPerimeter };
	const quantity = r.quantity ?? 0;
	if (r.deducted === false) return { resultText: `0,00 ${unit}`, remark: `${decimals(quantity)} ${unit} übermessen`, state: "Success", askPerimeter };
	if (r.deducted === true) {
		return { resultText: `-${decimals(quantity)} ${unit}`, remark: r.workingLength === null ? "Abzug" : `Abzug, Anarbeiten ${decimals(r.workingLength)} m`, state: "None", askPerimeter };
	}
	return { resultText: `${decimals(quantity, unit === "St" && Number.isInteger(quantity) ? 0 : 2)} ${unit}`, remark: "", state: "None", askPerimeter };
}

/** Eingaben an den Server; Anzahl ohne gültige Zahl gilt als 1. */
export function toAreas(rows: readonly AreaRow[]): MeasurementArea[] {
	return rows.map((a) => ({
		id: a.id, roomId: a.roomId, floor: a.floor.trim() || null, name: a.name.trim(), screedType: a.screedType.trim() || null,
		thicknessMillimeters: parse(a.thickness) === null ? null : Math.round(parse(a.thickness) as number), heated: a.heated, thicknessPoints: parsePoints(a.points),
		note: a.note.trim() || null,
		lines: a.lines.map((l) => ({
			kind: l.kind, text: l.text.trim() || null, count: parse(l.count) ?? 1, expression: l.expression.trim(),
			target: l.kind === "interruption" ? (l.target || null) as MeasurementKind | null : null, perimeter: l.kind === "opening" ? l.perimeter.trim() || null : null,
		})),
	}));
}

/** Kennzahlen über dem Aufmaß. */
export function figures(result: MeasurementResult): { label: string; value: string; unit: string }[] {
	return [
		{ label: "Fläche", value: decimals(result.net), unit: "m²" },
		{ label: "Abgezogen", value: decimals(result.deduction), unit: "m²" },
		{ label: "Übermessen", value: decimals(result.overmeasured), unit: "m²" },
		{ label: "Volumen", value: decimals(result.volume), unit: "m³" },
		...(result.workingLength > 0 ? [{ label: "Anarbeiten", value: decimals(result.workingLength), unit: "m" }] : []),
		...result.totals.map((t) => ({ label: kindOf(t.kind).text, value: decimals(t.quantity, t.unit === "St" && Number.isInteger(t.quantity) ? 0 : 2), unit: t.unit === "St" ? "Stück" : t.unit })),
	];
}

export const rulesText = (r: MeasurementRules) =>
	`Gerechnet nach ${r.standard}:${r.edition}. Aussparungen bis ${decimals(r.openingLimit)} m² je Stück und Unterbrechungen bis ${decimals(r.interruptionLimit)} m je Stück werden übermessen, `
	+ "größere vollständig abgezogen. Fugen werden übermessen.";
