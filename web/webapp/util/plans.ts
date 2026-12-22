/**
 * Digitale Baupläne: Maßstab, Messungen und Markierungen auf einem Plan (PDF-Seite oder Bild). Punkte stehen in Seiteneinheiten
 * (PDF: Punkt, Bild: Pixel), unabhängig von Zoom und Bildschirm. Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */
import type { MeasurementArea } from "./measurements";
import { uuidv7 } from "./ids";

export type PlanPoint = [number, number];
export type ShapeKind = "area" | "length" | "pin";
export type PlanTool = "select" | "scale" | ShapeKind;

export interface PlanShape { id: string; page: number; kind: ShapeKind; points: PlanPoint[]; name: string; floor?: string | null; note?: string | null; color?: string | null }
/** `metersPerUnit`: Meter je Seiteneinheit, gesetzt über eine bekannte Strecke oder den angegebenen Maßstab. */
export interface PlanScale { page: number; metersPerUnit: number; label: string }
export interface PlanData { scales: PlanScale[]; shapes: PlanShape[] }
export interface PlanMarkup { fileId: string; data: PlanData; version: number; updatedAt: string | null; updatedByName: string | null }
export interface PlanSummary { fileId: string; shapes: number; updatedAt: string; updatedByName: string | null }

export const emptyPlan = (): PlanData => ({ scales: [], shapes: [] });

/** Farben der Messungen: Fläche, Strecke, Markierung. */
export const shapeColors: Record<ShapeKind, string> = { area: "#0070f2", length: "#aa0808", pin: "#c35500" };
export const shapeTexts: Record<ShapeKind, { text: string; icon: string }> = {
	area: { text: "Fläche", icon: "sap-icon://draw-rectangle" }, length: { text: "Strecke", icon: "sap-icon://measure" }, pin: { text: "Markierung", icon: "sap-icon://map" },
};

export const distance = (a: PlanPoint, b: PlanPoint): number => Math.hypot(b[0] - a[0], b[1] - a[1]);
export const pathLength = (points: PlanPoint[]): number => points.slice(1).reduce((sum, p, i) => sum + distance(points[i], p), 0);

/** Flächeninhalt eines Vielecks in Seiteneinheiten² (gaußsche Trapezformel). */
export function polygonArea(points: PlanPoint[]): number {
	let sum = 0;
	for (let i = 0; i < points.length; i++) {
		const [x1, y1] = points[i];
		const [x2, y2] = points[(i + 1) % points.length];
		sum += x1 * y2 - x2 * y1;
	}
	return Math.abs(sum) / 2;
}

function crosses(a: PlanPoint, b: PlanPoint, c: PlanPoint, d: PlanPoint): boolean {
	const side = (p: PlanPoint, q: PlanPoint, r: PlanPoint) => Math.sign((q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0]));
	return side(a, b, c) * side(a, b, d) < 0 && side(c, d, a) * side(c, d, b) < 0;
}

/** Überschneiden sich Kanten, ist der Flächeninhalt nicht aussagekräftig. */
export function selfIntersecting(points: PlanPoint[]): boolean {
	const n = points.length;
	for (let i = 0; i < n; i++) {
		for (let j = i + 2; j < n; j++) {
			if (i === 0 && j === n - 1) continue;
			if (crosses(points[i], points[i + 1], points[j], points[(j + 1) % n])) return true;
		}
	}
	return false;
}

/** Rechter Winkel: Richtung zum letzten Punkt auf 45°-Schritte ziehen. */
export function snapAngle(from: PlanPoint, to: PlanPoint): PlanPoint {
	const step = Math.PI / 4;
	const angle = Math.round(Math.atan2(to[1] - from[1], to[0] - from[0]) / step) * step;
	const length = (to[0] - from[0]) * Math.cos(angle) + (to[1] - from[1]) * Math.sin(angle);
	return [from[0] + length * Math.cos(angle), from[1] + length * Math.sin(angle)];
}

export const scaleOf = (data: PlanData, page: number): PlanScale | undefined => data.scales.find((s) => s.page === page);

const number = (value: number, digits = 2) => value.toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: digits });

export interface ShapeValue { area: number | null; length: number | null; text: string }

/** Maß einer Messung; ohne Maßstab bleibt es offen. */
export function measure(shape: PlanShape, metersPerUnit: number | null | undefined): ShapeValue {
	if (shape.kind === "pin") return { area: null, length: null, text: "" };
	if (!metersPerUnit) return { area: null, length: null, text: "Maßstab fehlt" };
	if (shape.kind === "length") {
		const length = pathLength(shape.points) * metersPerUnit;
		return { area: null, length, text: `${number(length)} m` };
	}
	if (selfIntersecting(shape.points)) return { area: null, length: null, text: "Kanten kreuzen sich" };
	const area = polygonArea(shape.points) * metersPerUnit ** 2;
	return { area, length: pathLength([...shape.points, shape.points[0]]) * metersPerUnit, text: `${number(area)} m²` };
}

/** Meter je Seiteneinheit aus dem Maßstab 1:n (PDF: 1 Punkt = 1/72 Zoll); nur bei maßstäblichen PDFs. */
export const metersPerPoint = (ratio: number): number => (0.0254 / 72) * ratio;

/** Zahl mit Komma oder Punkt, größer null. */
export function parseMeters(text: string): number | null {
	const value = Number(text.trim().replace(/\s*m$/, "").replace(",", "."));
	return text.trim() && Number.isFinite(value) && value > 0 ? value : null;
}

/** Nächster freier Name, z. B. „Fläche 3“. */
export function nextName(shapes: PlanShape[], kind: ShapeKind): string {
	const text = shapeTexts[kind].text;
	const used = new Set(shapes.map((s) => s.name));
	let i = 1;
	while (used.has(`${text} ${i}`)) i++;
	return `${text} ${i}`;
}

/** Messungen als Flächen für das Aufmaß: je Fläche eine Zeile mit dem gemessenen Wert; der Umfang wird als Randdämmstreifen vorgeschlagen. */
export function toMeasurementAreas(data: PlanData, shapeIds: string[], withEdges: boolean): MeasurementArea[] {
	const plain = (value: number) => value.toFixed(2).replace(".", ",");
	return data.shapes.filter((s) => s.kind === "area" && shapeIds.includes(s.id)).flatMap((s) => {
		const value = measure(s, scaleOf(data, s.page)?.metersPerUnit);
		if (value.area === null || value.length === null) return [];
		return [{
			id: uuidv7(), roomId: null, floor: s.floor || null, name: s.name, screedType: null, thicknessMillimeters: null, heated: false, thicknessPoints: [], note: null,
			lines: [
				{ kind: "area" as const, text: "aus Bauplan", count: 1, expression: plain(value.area) },
				...(withEdges ? [{ kind: "edgeStrip" as const, text: "Umfang aus Bauplan", count: 1, expression: plain(value.length) }] : []),
			],
		}];
	});
}

export const isPlanFile = (contentType: string): boolean => contentType === "application/pdf" || /^image\/(jpeg|png|webp)$/.test(contentType);
