/** Typen des Disponenten-Cockpits (contracts/openapi: GetPlanningCockpit, GetDayPlan, ApplyPlanBatch …), siehe docs/planung-api.md. */
import type { AbsenceView, AssignmentKind, AssignmentView as BaseAssignment } from "./models";
import type { CalendarOccurrence, PersonRef, ResourceRef } from "./planningModels";
import { addDays, mondayOf, parseDay } from "./days";

/** Konflikt einer eingeteilten Person: doppelt eingeteilt, abwesend (Urlaub, krank, Schule) oder Termin. */
export interface StaffingConflict { userId: string; kind: "double" | "absence" | "appointment"; text: string; otherAssignmentId?: string | null }

export interface PlanAssignment extends BaseAssignment {
	/** Veraltet, immer leer: die Tagesbesetzung steht vollständig in `people`. */
	excludedUserIds?: string[] | null;
	conflicts?: StaffingConflict[] | null;
	/** Fahrtreihenfolge (0 = nach Uhrzeit). */
	sequence?: number;
	/** Seit der Freigabe: neu bzw. geändert. */
	change?: "new" | "changed" | null;
}

export interface PlanReleaseItem { assignmentId: string; version: number; title: string; crewName: string | null; activity: string }
export interface PlanReleaseInfo { day: string; releasedAt: string; releasedByName: string; note: string | null; changedCount: number; removed: PlanReleaseItem[] }
export interface CockpitDay { day: string; isWorkday: boolean; holiday: string | null; release: PlanReleaseInfo | null }
export interface CockpitMember { id: string; name: string; absenceNote: string | null }
export interface CockpitCell {
	day: string; members: CockpitMember[]; vehicles: ResourceRef[]; rosterChanged: boolean; rosterNote: string | null; assignmentIds: string[];
	plannedMinutes: number; capacityMinutes: number; availableMembers: number; warnings: string[];
}
export interface CockpitCrew {
	id: string; name: string; color: string | null; leaderUserId: string | null; leaderName: string | null; members: PersonRef[]; vehicles: ResourceRef[];
	cells: CockpitCell[];
}
export interface CockpitBoard {
	from: string; to: string; days: CockpitDay[]; crews: CockpitCrew[]; assignments: PlanAssignment[]; absences: AbsenceView[];
	appointments: CalendarOccurrence[]; canPlan: boolean;
	/** Einplanungen auf interne Bereiche (z. B. VERW). */
	internal?: InternalEntry[] | null;
	/** Aktive interne Bereiche (Zeilen unter den Kolonnen). */
	areas?: PlanArea[] | null;
}

/** Interner Planbereich (Stammdaten), z. B. VERW Verwaltung. */
export interface PlanArea { id: string; code: string; name: string; color: string | null; isActive: boolean; sortOrder: number; version: number }

/** Einplanung auf einen internen Bereich an einem Tag (ohne Uhrzeit: ganztägig). */
export interface InternalEntry {
	id: string; areaId: string; areaCode: string; areaName: string; areaColor: string | null; day: string; startTime: string | null; endTime: string | null;
	people: PersonRef[]; notes: string | null; warnings: string[]; conflicts: StaffingConflict[]; version: number;
	/** Eintrag aus dem Standard-Arbeitsplan (nicht gespeichert): Regel, aus der er stammt. */
	standardRuleId?: string | null;
}

/** Regel des Standard-Arbeitsplans (GET planning/standard). Wochentage als Bitmaske: Mo = 1, Di = 2, Mi = 4 … So = 64. */
export interface StandardRule {
	id: string; userId: string; userName: string; areaId: string; areaCode: string; areaName: string; areaColor: string | null; weekdays: number;
	startTime: string | null; endTime: string | null; validFrom: string | null; validTo: string | null; notes: string | null; summary: string; version: number;
}

/** Speicherbare Form einer Regel (für Rückgängig). */
export function toSaveRule(r: StandardRule): Record<string, unknown> {
	return { userId: r.userId, areaId: r.areaId, weekdays: r.weekdays, startTime: r.startTime, endTime: r.endTime, validFrom: r.validFrom, validTo: r.validTo, notes: r.notes };
}

/** Speicherbare Form einer Einplanung auf einen internen Bereich. */
export function toSaveInternal(e: InternalEntry, people: string[] = e.people.map((p) => p.id)): Record<string, unknown> {
	return { areaId: e.areaId, day: e.day, startTime: e.startTime, endTime: e.endTime, userIds: people, notes: e.notes };
}

export interface DayPlanStop {
	assignmentId: string; order: number; sequence: number; startTime: string | null; endTime: string | null; kind: AssignmentKind; activity: string;
	bauakteId: string; number: string | null; title: string; address: string | null; latitude: number | null; longitude: number | null;
	siteContactName: string | null; siteContactPhone: string | null; navigationUrl: string | null; notes: string | null; people: PersonRef[];
	resources: ResourceRef[]; warnings: string[]; change: string | null; version: number;
}
export interface DayPlanCrew {
	id: string; name: string; color: string | null; leaderName: string | null; members: CockpitMember[]; vehicles: ResourceRef[]; rosterChanged: boolean;
	rosterNote: string | null; isMine: boolean; stops: DayPlanStop[]; warnings: string[];
}
export interface DayPlan {
	day: string; holiday: string | null; release: PlanReleaseInfo | null; canPlan: boolean; myCrewIds: string[]; crews: DayPlanCrew[];
	withoutCrew: DayPlanStop[]; absent: CockpitMember[]; free: PersonRef[]; internal?: InternalEntry[] | null;
}

/**
 * Einsatz speichern. `staffUserIds` ist die vollständige Tagesbesetzung; ohne Angabe schlägt der Server die Besetzung der Kolonne
 * vor (Vorbesetzung des Tages, andere Einsätze der Kolonne am Tag, sonst Stammbesetzung) und ergänzt `userIds`.
 */
export interface SaveAssignment {
	bauakteId: string; day: string; startTime: string | null; endTime: string | null; activity: string; crewId: string | null; userIds: string[];
	resourceIds: string[]; notes: string | null; kind: AssignmentKind; staffUserIds?: string[] | null;
}

export type PlanOperation =
	| { op: "upsert"; id: string; assignment: SaveAssignment; sequence?: number }
	| { op: "move"; id: string; day?: string; changeCrew?: boolean; crewId?: string | null; setTime?: boolean; startTime?: string | null; endTime?: string | null; sequence?: number;
		staffUserIds?: string[] }
	| { op: "delete"; id: string };

export interface PlanBatchResult { assignments: PlanAssignment[]; deletedIds: string[]; warnings: string[]; dryRun: boolean }

/** Speicherbare Form eines Einsatzes (für Kopieren und Rückgängig) mit der vollständigen Tagesbesetzung. */
export function toSave(a: PlanAssignment): SaveAssignment {
	return {
		bauakteId: a.bauakteId, day: a.day, startTime: a.startTime, endTime: a.endTime, activity: a.activity, crewId: a.crewId,
		userIds: [], staffUserIds: a.people.map((p) => p.id), resourceIds: a.resources.map((r) => r.id), notes: a.notes, kind: a.kind,
	};
}

/** Tagesbesetzung um eine Person ergänzen bzw. ohne sie (Reihenfolge bleibt). */
export function withPerson(ids: string[], id: string, present: boolean): string[] {
	return present ? (ids.includes(id) ? ids : [...ids, id]) : ids.filter((x) => x !== id);
}

/** Status einer Person an einem Tag für die Einteilung: abwesend (Urlaub …), eingeteilt (Baustellen) oder frei. */
export interface PersonDay { id: string; name: string; state: "absent" | "busy" | "free"; text: string }

export function personDay(person: { id: string; name: string }, day: string, absences: AbsenceView[], assignments: PlanAssignment[],
	absenceText: (a: AbsenceView) => string, internal: InternalEntry[] = []): PersonDay {
	const absence = absences.find((a) => a.userId === person.id && a.from <= day && day <= a.to);
	if (absence) return { ...person, state: "absent", text: absenceText(absence) };
	const sites = assignments.filter((a) => a.day === day && a.people.some((p) => p.id === person.id));
	const areas = internal.filter((i) => i.day === day && i.people.some((p) => p.id === person.id));
	if (sites.length || areas.length) {
		const names = [...new Set([...sites.map((a) => a.crewName ?? a.bauakteTitle), ...areas.map((i) => i.areaCode)])];
		return { ...person, state: "busy", text: `eingeteilt: ${names.join(", ")}` };
	}
	return { ...person, state: "free", text: "frei" };
}

/** Minuten wie im Server (CockpitService.Minutes): ganztägig 8 h, ohne Ende bis 16 Uhr. */
export function minutes(start: string | null, end: string | null): number {
	if (!start) return 480;
	const m = (t: string) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5));
	if (!end) return Math.min(480, Math.max(60, 16 * 60 - m(start)));
	return Math.max(30, m(end) - m(start));
}

/** Stunden mit deutschem Komma, z. B. „5,5“ (auf eine Nachkommastelle). */
export const hours = (min: number): string => (Math.round(min / 6) / 10).toLocaleString("de-DE");

export const hhmm = (t: string | null | undefined): string => (t ? t.slice(0, 5) : "");
export const toTime = (min: number): string => `${String(Math.floor(min / 60)).padStart(2, "0")}:${String(min % 60).padStart(2, "0")}:00`;
export const ofTime = (t: string): number => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5));

/** Zeitraum in Minuten seit Mitternacht. */
export interface Span { start: number; end: number }

/**
 * Freier Platz einer Kolonne an der Stelle `at` (Klick in die Zeitachse): die Lücke zwischen den vorhandenen Einsätzen innerhalb der
 * Tagesarbeitszeit, bei leerem Tag der ganze Arbeitstag. Außerhalb der Arbeitszeit bzw. ohne brauchbare Lücke zwei Stunden ab dort.
 */
export function freeSlot(jobs: Span[], at: number, work: Span, limit: number): Span {
	const gapStart = Math.max(work.start, ...jobs.filter((j) => j.end <= at).map((j) => j.end));
	const gapEnd = Math.min(work.end, ...jobs.filter((j) => j.start > at).map((j) => j.start));
	const inside = jobs.some((j) => j.start <= at && at < j.end);
	if (!inside && at >= work.start - 60 && at < gapEnd && gapEnd - gapStart >= 60) return { start: gapStart, end: gapEnd };
	const start = Math.floor(at / 30) * 30;
	return { start, end: Math.max(start + 30, Math.min(start + 120, limit, ...jobs.filter((j) => j.start >= start + 30).map((j) => j.start))) };
}

/**
 * Sichtbare Stunden der Zeitachse: Arbeitstag mit zwei Stunden Luft am Ende, erweitert um frühere und spätere Einsätze, damit der Tag
 * ohne waagerechten Bildlauf auf den Bildschirm passt.
 */
export function dayHours(jobs: Span[], work: Span): [number, number] {
	const from = Math.min(work.start, ...jobs.map((j) => j.start));
	const to = Math.max(work.end + 120, ...jobs.map((j) => j.end + 60));
	return [Math.max(0, Math.floor(from / 60)), Math.min(24, Math.ceil(to / 60))];
}

const dayDiff = (a: string, b: string) => Math.round((parseDay(b).getTime() - parseDay(a).getTime()) / 86_400_000);

/** Sichtbare Tage je Ansicht: Tag, Woche (Mo–So), 2 Wochen, Monat (1.–letzter). */
export function cockpitDays(mode: "day" | "week" | "twoWeeks" | "month", anchor: string): string[] {
	if (mode === "day") return [anchor];
	if (mode === "week" || mode === "twoWeeks") {
		const monday = mondayOf(anchor);
		return Array.from({ length: mode === "week" ? 7 : 14 }, (_, i) => addDays(monday, i));
	}
	const first = `${anchor.slice(0, 7)}-01`;
	const f = parseDay(first);
	const count = new Date(f.getFullYear(), f.getMonth() + 1, 0).getDate();
	return Array.from({ length: count }, (_, i) => addDays(first, i));
}

/** Samstag oder Sonntag. */
export const isWeekend = (day: string): boolean => { const d = parseDay(day).getDay(); return d === 0 || d === 6; };

/**
 * Sichtbare Tage im Raster: Sa/So nur, wenn das Wochenende eingeblendet ist – oder wenn dort Einsätze liegen
 * (die gehen sonst unbemerkt verloren). Die Tagesansicht zeigt immer ihren Tag.
 */
export function visibleDays<T extends { day: string }>(days: T[], assignments: { day: string }[], showWeekend: boolean): T[] {
	if (showWeekend || days.length <= 1) return days;
	const busy = new Set(assignments.map((a) => a.day));
	return days.filter((d) => !isWeekend(d.day) || busy.has(d.day));
}

/** Nächster bzw. vorheriger Tag der Tagesansicht; ohne Wochenende werden Sa/So übersprungen. */
export function stepDay(day: string, direction: number, showWeekend: boolean): string {
	let next = addDays(day, direction);
	while (!showWeekend && isWeekend(next)) next = addDays(next, direction);
	return next;
}

/** Dringlichkeit eines Bauvorhabens im Vorrat nach geplantem Beginn. */
export function urgencyOf(b: { plannedStart: string | null }, today: string): "overdue" | "soon" | "later" | "none" {
	if (!b.plannedStart) return "none";
	if (b.plannedStart < today) return "overdue";
	return dayDiff(today, b.plannedStart) <= 7 ? "soon" : "later";
}

