/**
 * Farben des Kalenders: zwölf gut unterscheidbare Farben (gleiche Palette wie Server und Apps), lesbare Schrift nach WCAG
 * und die Anfragen, mit denen der Kalender Einsätze der Baustellenplanung anlegt und verschiebt.
 */
import { contrastRatio, textColorOn } from "./calendarLayout";

export interface PaletteColor { key: string; text: string }

/**
 * Kalenderfarben in der Reihenfolge des Farbkreises. Jede Farbe erreicht mit weißer oder dunkler Schrift mindestens
 * 4,5 : 1 (WCAG AA), in hellen wie dunklen Themes. Der Server vergibt daraus die Farbe je Bauakte bzw. Kolonne.
 */
export const palette: PaletteColor[] = [
	{ key: "#AA0808", text: "Rot" }, { key: "#E57373", text: "Koralle" }, { key: "#E76500", text: "Orange" }, { key: "#F2C230", text: "Gelb" },
	{ key: "#8D6E00", text: "Ocker" }, { key: "#188918", text: "Grün" }, { key: "#00838F", text: "Petrol" }, { key: "#0064D9", text: "Blau" },
	{ key: "#1B3B6F", text: "Dunkelblau" }, { key: "#7800A4", text: "Violett" }, { key: "#C0399F", text: "Magenta" }, { key: "#5D6D7E", text: "Graphit" },
];

/** Name einer Farbe der Palette (sonst der Farbwert), z. B. für Tooltips und Screenreader. */
export function colorName(hex: string | null | undefined): string {
	if (!hex) return "";
	return palette.find((p) => p.key.toUpperCase() === hex.toUpperCase())?.text ?? hex.toUpperCase();
}

/**
 * Farbe einer Terminkachel: eigene Terminfarbe vor Kategoriefarbe vor Kalenderfarbe. Bei „Farben nach Terminart“ ersetzt die
 * Farbe der Terminart Kategorie und Kalender; die eigene Terminfarbe gilt immer.
 */
export function eventColor(o: { color?: string | null; categoryColor?: string | null }, calendarColor: string, kindColor?: string | null): string {
	if (o.color) return o.color;
	if (kindColor !== undefined) return kindColor ?? calendarColor;
	return o.categoryColor || calendarColor;
}

/** Filter der Kategorien: Termine ausgeblendeter Kategorien entfallen, Termine ohne Kategorie bleiben. */
export function categoryVisible(o: { categoryId?: string | null }, hidden: ReadonlySet<string>): boolean {
	return !o.categoryId || !hidden.has(o.categoryId);
}

/** Kontrast der lesbaren Schrift auf der Farbe (für Tests und Hinweise). */
export function readableContrast(hex: string): number {
	return contrastRatio(hex, textColorOn(hex));
}

/** Farbwahl der Einsätze in der Ebene Baustellenplanung. */
export type PlanningColorBy = "bauakte" | "crew" | "layer";
export const planningColorModes: { key: PlanningColorBy; text: string }[] = [
	{ key: "bauakte", text: "Je Bauakte" }, { key: "crew", text: "Je Kolonne" }, { key: "layer", text: "Eine Farbe" },
];

/** Eintrag der Farblegende: jede Bauakte bzw. Kolonne der Ansicht einmal, sortiert nach Text. */
export function planningLegend(items: { layer: string; color: string; bauakteId: string | null; bauakteNumber: string | null; bauakteTitle: string | null;
	crewId: string | null; crewName: string | null }[], colorBy: PlanningColorBy, limit = 10): { key: string; color: string; text: string }[] {
	if (colorBy === "layer") return [];
	const seen = new Map<string, { key: string; color: string; text: string }>();
	for (const i of items) {
		if (i.layer !== "planning") continue;
		const key = colorBy === "crew" ? i.crewId ?? "ohne" : i.bauakteId ?? "";
		if (!key || seen.has(key)) continue;
		const text = colorBy === "crew" ? i.crewName ?? "Ohne Kolonne" : [i.bauakteNumber, i.bauakteTitle].filter(Boolean).join(" ");
		seen.set(key, { key, color: i.color, text });
	}
	return [...seen.values()].sort((a, b) => a.text.localeCompare(b.text, "de")).slice(0, limit);
}

const pad = (n: number) => String(n).padStart(2, "0");
const dayOf = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const timeOf = (d: Date) => `${pad(d.getHours())}:${pad(d.getMinutes())}:00`;

/**
 * Anfrage zum Verschieben eines Einsatzes (`POST planning/assignments/{id}/move`) aus dem Kalender. Ganztägig bleibt ohne
 * Uhrzeit; ein Einsatz ohne geplantes Ende behält das offene Ende, wenn nur verschoben (nicht in der Dauer geändert) wird.
 */
export function assignmentMove(item: { allDay: boolean; startTime?: string | null; endTime?: string | null }, start: Date, end: Date, resized = false):
	{ day: string; startTime: string | null; endTime: string | null } {
	if (item.allDay) return { day: dayOf(start), startTime: null, endTime: null };
	const keepOpenEnd = !resized && !item.endTime;
	const sameDay = dayOf(start) === dayOf(end);
	return { day: dayOf(start), startTime: timeOf(start), endTime: keepOpenEnd || !sameDay ? null : timeOf(end) };
}

export interface CalendarAssignmentInput {
	bauakteId: string | null;
	kind: string;
	day: string;
	allDay: boolean;
	startTime: string | null;
	endTime: string | null;
	activity: string;
	crewId: string | null;
	userIds: string[];
	resourceIds: string[];
	notes: string;
}

/** Prüft die Angaben eines Einsatzes aus dem Kalender; liefert die Meldung oder null. */
export function assignmentProblem(v: CalendarAssignmentInput): string | null {
	if (!v.bauakteId) return "Bitte eine Bauakte wählen.";
	if (!/^\d{4}-\d{2}-\d{2}$/.test(v.day)) return "Bitte den Tag angeben.";
	if (!v.activity.trim()) return "Bitte die Tätigkeit angeben (z. B. „Estrich einbringen EG“).";
	if (!v.crewId && v.userIds.length === 0) return "Bitte mindestens einen Mitarbeiter einteilen oder eine Kolonne wählen.";
	if (!v.allDay && v.startTime && v.endTime && v.endTime <= v.startTime) return "Das Ende muss nach dem Beginn liegen.";
	return null;
}

/** Anfrage `PUT planning/assignments/{id}`: derselbe Einsatz wie in der Plantafel, mit vollständiger Tagesbesetzung. */
export function assignmentRequest(v: CalendarAssignmentInput): Record<string, unknown> {
	return {
		bauakteId: v.bauakteId, kind: v.kind, day: v.day, startTime: v.allDay ? null : v.startTime || null, endTime: v.allDay ? null : v.endTime || null,
		activity: v.activity.trim(), crewId: v.crewId || null, userIds: [], staffUserIds: [...new Set(v.userIds)], resourceIds: [...new Set(v.resourceIds)],
		notes: v.notes.trim() || null,
	};
}
