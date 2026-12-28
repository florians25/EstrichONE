/**
 * Heute und Tagesübersicht: Einsätze eines Tages je Kolonne gruppieren, eigene Einsätze aufbereiten, Tagesbezeichnungen bilden.
 * Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */
import { routeTo } from "./route";
import type { InternalEntry } from "./cockpitModels";
import { addDays } from "./days";
import { time, weekdayDate } from "./format";
import { assignmentKinds } from "./labels";
import type { AssignmentKind, AssignmentView, ResourceKind } from "./models";
import type { StaffingConflict } from "./cockpitModels";
import { shortPeople } from "./personName";

export interface DayAssignment extends AssignmentView {
	startText: string;
	endText: string;
	siteText: string;
	kindText: string;
	kindIcon: string;
	kindColor: string;
	peopleText: string;
	resourceText: string;
	warningText: string;
	warningTooltip: string;
}

export interface DayCrew {
	key: string;
	name: string;
	color: string;
	countText: string;
	warningText: string;
	items: DayAssignment[];
}

/** „Heute“, „Morgen“, „Gestern“, sonst „in 3 Tagen“ / „vor 2 Tagen“. */
export function relativeDay(day: string, today: string): string {
	if (day === today) return "Heute";
	if (day === addDays(today, 1)) return "Morgen";
	if (day === addDays(today, -1)) return "Gestern";
	const diff = Math.round((Date.parse(`${day}T12:00:00`) - Date.parse(`${today}T12:00:00`)) / 86_400_000);
	return diff > 0 ? `in ${diff} Tagen` : `vor ${-diff} Tagen`;
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** Einsätze nach Kolonne (Name), darin nach Beginn; ganztägige zuerst, Einsätze ohne Kolonne am Ende. */
export function groupByCrew(assignments: AssignmentView[]): DayCrew[] {
	const crews = new Map<string, DayCrew>();
	const sorted = [...assignments].sort((a, b) => (a.startTime ?? "").localeCompare(b.startTime ?? ""));
	for (const a of sorted) {
		const key = a.crewId ?? "";
		let crew = crews.get(key);
		if (!crew) {
			crew = { key, name: a.crewName ?? "Ohne Kolonne", color: a.crewColor ?? "", countText: "", warningText: "", items: [] };
			crews.set(key, crew);
		}
		const kind = assignmentKinds[a.kind] ?? assignmentKinds.other;
		crew.items.push({
			...a,
			startText: a.startTime ? time(a.startTime) : "ganztags",
			endText: a.startTime && a.endTime ? `bis ${time(a.endTime)}` : "",
			siteText: [a.bauakteNumber, a.bauakteTitle].filter(Boolean).join(" "),
			kindText: a.activity && a.activity !== kind.activity ? `${kind.text}, ${a.activity}` : kind.text,
			kindIcon: kind.icon,
			kindColor: kind.color,
			peopleText: shortPeople(a.people),
			resourceText: a.resources.map((r) => r.name).join(", "),
			warningText: a.warnings.length ? plural(a.warnings.length, "Hinweis", "Hinweise") : "",
			warningTooltip: a.warnings.join("\n"),
		});
	}
	const list = [...crews.values()].sort((a, b) => (a.key === "" ? 1 : b.key === "" ? -1 : a.name.localeCompare(b.name, "de")));
	for (const crew of list) {
		const people = new Set(crew.items.flatMap((i) => i.people.map((p) => p.id)));
		crew.countText = [plural(crew.items.length, "Einsatz", "Einsätze"), people.size ? plural(people.size, "Person", "Personen") : ""]
			.filter(Boolean).join(", ");
		const warnings = crew.items.reduce((n, i) => n + i.warnings.length, 0);
		crew.warningText = warnings ? plural(warnings, "Hinweis", "Hinweise") : "";
	}
	return list;
}

// ---------------------------------------------------------------------------------------------------------------------
// Heute: „Meine Einsätze heute“ aus der Tagesbesetzung, „Nächste Einsätze“, für die Planung die Tagesübersicht (GET planning/today).

export interface TodayAssignment {
	assignmentId: string;
	day: string;
	order: number;
	startTime: string | null;
	endTime: string | null;
	kind: AssignmentKind;
	activity: string;
	bauakteId: string;
	number: string | null;
	title: string;
	address: string | null;
	latitude: number | null;
	longitude: number | null;
	navigationUrl: string | null;
	siteContactName: string | null;
	siteContactPhone: string | null;
	notes: string | null;
	people: { id: string; name: string }[];
	resources: { id: string; name: string; kind: ResourceKind }[];
	crewId: string | null;
	crewName: string | null;
	crewColor: string | null;
	warnings: string[];
	conflicts: StaffingConflict[];
	change: "new" | "changed" | null;
	isMine: boolean;
	version: number;
}

export interface TodayOverview {
	assignments: TodayAssignment[];
	unstaffed: number;
	withConflicts: number;
	absent: { id: string; name: string; absenceNote: string | null }[];
	free: { id: string; name: string }[];
	/** Interne Bereiche des Tages (z. B. VERW Bürozeit). */
	internal?: InternalEntry[] | null;
}

export interface TodayPlan {
	day: string;
	holiday: string | null;
	released: boolean;
	myAbsence: string | null;
	mine: TodayAssignment[];
	upcoming: TodayAssignment[];
	overview: TodayOverview | null;
	canPlan: boolean;
	/** Eigene Einplanungen auf interne Bereiche am Tag. */
	mineInternal?: InternalEntry[] | null;
}

export interface TodayRow extends TodayAssignment {
	timeText: string;
	dayText: string;
	siteText: string;
	kindText: string;
	kindIcon: string;
	kindColor: string;
	/** Mitarbeitende im Einsatz; bei eigenen Einsätzen ohne die angemeldete Person („mit …“). */
	peopleText: string;
	/** Nebeninfo: Kolonne und Fahrzeuge bzw. Geräte. */
	sideText: string;
	staffText: string;
	staffState: "None" | "Warning" | "Error";
	conflictText: string;
}

/** Uhrzeit eines Einsatzes: „07:00 bis 12:00“, „ab 07:00“ oder „ganztags“. */
export function timeText(start: string | null, end: string | null): string {
	if (!start) return "ganztags";
	return end ? `${time(start)} bis ${time(end)}` : `ab ${time(start)}`;
}

/** Zeilen für Heute. `me` ist die angemeldete Person: sie erscheint nicht unter „Mitarbeitende“. */
export function todayRows(items: TodayAssignment[], today: string, me: string | null): TodayRow[] {
	return items.map((a) => {
		const kind = assignmentKinds[a.kind] ?? assignmentKinds.other;
		const others = a.people.filter((p) => p.id !== me);
		const peopleText = a.isMine
			? others.length ? `mit ${shortPeople(others)}` : "allein eingeteilt"
			: shortPeople(a.people);
		const conflicts = a.conflicts.map((c) => c.text);
		return {
			...a,
			navigationUrl: routeTo(a, a.navigationUrl),
			timeText: timeText(a.startTime, a.endTime),
			dayText: a.day === today ? "Heute" : `${relativeDay(a.day, today)}, ${weekdayDate(a.day)}`,
			siteText: [a.number, a.title].filter(Boolean).join(" "),
			kindText: a.activity && a.activity !== kind.activity ? `${kind.text}, ${a.activity}` : kind.text,
			kindIcon: kind.icon,
			kindColor: kind.color,
			peopleText,
			sideText: [a.crewName, ...a.resources.map((r) => r.name)].filter(Boolean).join(", "),
			staffText: a.people.length ? plural(a.people.length, "Person", "Personen") : "niemand eingeteilt",
			staffState: !a.people.length ? "Error" : conflicts.length ? "Warning" : "None",
			conflictText: conflicts.join(" "),
		};
	});
}

/** Untertitel der Tagesübersicht, z. B. „6 Einsätze, 1 ohne Besetzung, 2 mit Konflikten“. */
export function overviewSubtitle(o: TodayOverview): string {
	if (!o.assignments.length) return "Nichts eingeplant";
	return [
		plural(o.assignments.length, "Einsatz", "Einsätze"),
		o.unstaffed ? `${o.unstaffed} ohne Besetzung` : "",
		o.withConflicts ? `${o.withConflicts} mit ${o.withConflicts === 1 ? "Konflikt" : "Konflikten"}` : "",
	].filter(Boolean).join(", ");
}
