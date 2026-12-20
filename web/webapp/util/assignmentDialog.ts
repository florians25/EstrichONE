/** Einsatz planen oder bearbeiten (Plantafel, Vorrat, Bauakte). Hinweise (Urlaub, Doppelbelegung) bleiben sichtbar. */
import Button from "sap/m/Button";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import { showToast } from "./toast";
import Link from "sap/m/Link";
import EventBus from "sap/ui/core/EventBus";
import { del, get, problemMessage, put } from "./api";
import { KEEP_OPEN, openForm } from "./forms";
import { absenceKinds, assignmentKinds, offeredAssignmentKinds } from "./labels";
import type { AssignmentKind, AssignmentView, CrewResponse, PlanningRange, ResourceResponse } from "./models";
import { navTo } from "./navigation";
import { session } from "./session";
import { uuidv7 } from "./ids";
import { openEventDialog } from "./calendarDialog";
import { parseLocal } from "./planningModels";
import { expandDays, weekDays } from "./daysDialog";

const dayLabel = (d: string) => new Date(`${d}T12:00:00`).toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit" }).replace(".,", ",");

export interface AssignmentDraft {
	id: string;
	existing: boolean;
	bauakteId: string | null;
	bauakteLabel: string | null;
	kind: AssignmentKind;
	day: string;
	startTime: string | null;
	endTime: string | null;
	activity: string;
	crewId: string | null;
	/** Tagesbesetzung: alle eingeteilten Personen (Kolonnen haben keine festen Personen). */
	userIds: string[];
	resourceIds: string[];
	notes: string;
	warnings: string[];
}

export function newDraft(day: string, crewId: string | null, bauakte?: { id: string; label: string }): AssignmentDraft {
	return {
		id: uuidv7(), existing: false, bauakteId: bauakte?.id ?? null, bauakteLabel: bauakte?.label ?? null, kind: "screed", day, startTime: session.workday().start,
		endTime: session.workday().end, activity: bauakte ? assignmentKinds.screed.activity : "", crewId, userIds: [], resourceIds: [], notes: "", warnings: [],
	};
}

/** Vorhandenen Einsatz bearbeiten: die Tagesbesetzung steht vollständig im Einsatz. */
export function draftOf(a: AssignmentView, _crews?: CrewResponse[]): AssignmentDraft {
	return {
		id: a.id, existing: true, bauakteId: a.bauakteId, bauakteLabel: `${a.bauakteNumber ?? "neu"}, ${a.bauakteTitle}`, kind: a.kind, day: a.day,
		startTime: a.startTime, endTime: a.endTime, activity: a.activity, crewId: a.crewId,
		userIds: a.people.map((p) => p.id), resourceIds: a.resources.map((r) => r.id), notes: a.notes ?? "", warnings: a.warnings,
	};
}

/** Vorschlag für die Besetzung einer Kolonne am Tag: andere Einsätze der Kolonne an dem Tag, sonst die Stammbesetzung. */
export function suggestStaff(crewId: string, day: string, crews: CrewResponse[], range: PlanningRange | null, exceptId?: string): string[] {
	const sameDay = (range?.assignments ?? []).filter((a) => a.crewId === crewId && a.day === day && a.id !== exceptId);
	if (sameDay.length) return [...new Set(sameDay.flatMap((a) => a.people.map((p) => p.id)))];
	return crews.find((c) => c.id === crewId)?.memberUserIds ?? [];
}

/** Status je Person am Tag für die Auswahl: abwesend, schon woanders eingeteilt oder frei. */
export function staffStatus(day: string, range: PlanningRange | null, exceptId?: string): Map<string, string> {
	const status = new Map<string, string>();
	for (const a of range?.assignments ?? []) {
		if (a.day !== day || a.id === exceptId) continue;
		for (const p of a.people) status.set(p.id, `eingeteilt: ${a.crewName ?? a.bauakteTitle}`);
	}
	for (const a of range?.absences ?? []) {
		if (a.from <= day && day <= a.to) status.set(a.userId, a.kind === "sick" || a.masked ? "abwesend" : absenceKinds[a.kind] ?? "abwesend");
	}
	return status;
}

export const planningChanged = () => EventBus.getInstance().publish("estrichone", "planningChanged");

let lookups: Promise<{ crews: CrewResponse[]; resources: ResourceResponse[] }> | null = null;
export function planningLookups(force = false): Promise<{ crews: CrewResponse[]; resources: ResourceResponse[] }> {
	if (force || !lookups) {
		lookups = Promise.all([get<CrewResponse[]>("planning/crews"), get<ResourceResponse[]>("planning/resources")])
			.then(([crews, resources]) => ({ crews, resources }));
		lookups.catch(() => { lookups = null; });
	}
	return lookups;
}

export async function openAssignment(draft: AssignmentDraft): Promise<void> {
	const canPlan = session.has("planning.manage");
	const { crews, resources } = await planningLookups();
	const people = (await session.people()).filter((p) => p.isActive);
	// Tagesbesetzung: Abwesenheiten und Einteilungen des Tages sichtbar machen (ohne Planungsrecht nicht nötig).
	const range = await get<PlanningRange>("planning/range", { from: draft.day, to: draft.day }).catch(() => null);
	const status = staffStatus(draft.day, range, draft.id);
	if (!draft.existing && draft.crewId && draft.userIds.length === 0) draft.userIds = suggestStaff(draft.crewId, draft.day, crews, range, draft.id);
	let current = draft;
	// Neuer Einsatz: gleich an mehreren Tagen der Woche (und auf Wunsch der Folgewoche) planen.
	const repeat = !draft.existing && canPlan;
	let conflictsShown = "";
	await openForm({
		title: draft.existing ? "Einsatz bearbeiten" : "Einsatz planen",
		width: "44rem",
		readOnly: !canPlan,
		initial: { ...draft },
		fields: [
			{ key: "bauakteId", label: "Bauakte", type: "bauakte", required: true, displayText: draft.bauakteLabel ?? undefined },
			{ key: "kind", label: "Terminart", type: "select", required: true, options: offeredAssignmentKinds((k) => session.moduleOn(k), draft.kind).map(([key, v]) => ({ key, text: v.text })),
				onChange: (value, form) => {
					const activity = String(form.get("activity") ?? "");
					if (!activity || Object.values(assignmentKinds).some((k) => k.activity === activity)) {
						form.set("activity", assignmentKinds[value as AssignmentKind]?.activity ?? "");
					}
				} },
			{ key: "day", label: "Tag", type: "date", required: true },
			...(repeat ? [
				{ key: "moreDays", label: "Auch an diesen Tagen", type: "checks" as const, options: weekDays(draft.day).map((d) => ({ key: d, text: dayLabel(d) })),
					help: "Baustellen mehrfach in der Woche: weitere Tage anhaken, der Einsatz wird für jeden Tag angelegt." },
				{ key: "nextWeek", label: "Nächste Woche", type: "checkbox" as const, placeholder: "Gleiche Tage auch in der nächsten Woche" },
			] : []),
			{ key: "startTime", label: "Beginn", type: "time" },
			{ key: "endTime", label: "Ende (optional)", type: "time",
				validate: (v, all) => (v && all.startTime && String(v) <= String(all.startTime) ? "Ende nach Beginn" : null) },
			{ key: "activity", label: "Tätigkeit", required: true, placeholder: "z. B. Estrich einbringen EG", maxLength: 200 },
			{ key: "crewId", label: "Kolonne", type: "select", placeholder: "keine",
				options: crews.filter((c) => c.isActive).map((c) => ({ key: c.id, text: c.name })),
				onChange: (value, form) => {
					// Noch niemand eingeteilt: Besetzung der Kolonne vorschlagen (andere Einsätze am Tag, sonst Stammbesetzung).
					if (value && !((form.get("userIds") as string[] | null) ?? []).length) {
						form.set("userIds", suggestStaff(String(value), String(form.get("day") ?? draft.day), crews, range, draft.id));
					}
				} },
			{ key: "userIds", label: "Eingeteilte Personen (Tagesbesetzung)", type: "multi",
				options: people.map((p) => ({ key: p.id, text: p.displayName, additionalText: status.get(p.id) ?? "frei" })),
				validate: (v, all) => (all.crewId || (v as string[] | null)?.length ? null : "Bitte mindestens eine Person einteilen oder eine Kolonne wählen.") },
			{ key: "resourceIds", label: "Fahrzeuge und Geräte", type: "multi", options: resources.filter((r) => r.isActive).map((r) => ({ key: r.id, text: r.name })) },
			{ key: "notes", label: "Hinweise", type: "textarea", rows: 2, maxLength: 2000 },
		],
		extra: (dialog) => {
			const content = [];
			if (!draft.existing && !draft.bauakteId && canPlan) {
				// C1: Ohne Bauvorhaben wird nicht „irgendwas“ eingeplant, sondern ein Termin im Kalender angelegt.
				content.push(new Link({
					text: "Kein Bauvorhaben? Stattdessen Termin anlegen (z. B. Schulung, Werkstatt, Besprechung)",
					press: () => {
						dialog.close();
						const start = parseLocal(`${draft.day}T${draft.startTime ?? session.workday().start}`);
						const end = draft.endTime ? parseLocal(`${draft.day}T${draft.endTime}`) : new Date(start.getTime() + 2 * 3600_000);
						void openEventDialog({ defaults: { start, end, crewIds: draft.crewId ? [draft.crewId] : [], participantUserIds: draft.userIds } });
					},
				}));
			}
			if (draft.bauakteId) {
				content.push(new Link({ text: "Bauakte öffnen", press: () => { dialog.close(); navTo(`/bauakten/${draft.bauakteId}?abschnitt=einsaetze`); } }));
			}
			const strip = new MessageStrip({ type: "Warning", showIcon: true, text: `Hinweise: ${draft.warnings.join(" ")}`, visible: draft.warnings.length > 0 });
			strip.data("role", "status", true);
			content.push(strip);
			return content;
		},
		leftButton: draft.existing && canPlan ? (dialog) => new Button({
			text: "Löschen", type: "Reject", icon: "sap-icon://delete", press: () => {
				MessageBox.confirm("Einsatz löschen?", { actions: ["Löschen", MessageBox.Action.CANCEL], emphasizedAction: "Löschen", onClose: async (action: string) => {
					if (action !== "Löschen") return;
					try {
						await del(`planning/assignments/${current.id}`);
						planningChanged();
						dialog.close();
					} catch (error) {
						MessageBox.error(problemMessage(error));
					}
				} });
			},
		}) : undefined,
		submit: async (v, { warn }) => {
			const body = (day: unknown) => ({
				bauakteId: v.bauakteId, kind: v.kind, day, startTime: v.startTime || null, endTime: v.endTime || null, activity: v.activity,
				crewId: v.crewId || null, userIds: [], staffUserIds: v.userIds ?? [], resourceIds: v.resourceIds ?? [], notes: v.notes || null,
			});
			const extra = repeat && !current.existing ? expandDays((v.moreDays as string[] | null) ?? [], v.nextWeek === true, String(v.day)) : [];
			if (extra.length) {
				// Konflikte an den weiteren Tagen vor dem Speichern zeigen; erneutes „Speichern“ plant trotzdem ein.
				const other = await get<PlanningRange>("planning/range", { from: extra[0], to: extra[extra.length - 1] }).catch(() => null);
				const names = new Map(people.map((p) => [p.id, p.displayName]));
				const conflicts = extra.flatMap((d) => {
					const s = staffStatus(d, other);
					return ((v.userIds as string[] | null) ?? []).filter((id) => s.has(id)).map((id) => `${names.get(id) ?? "Person"} am ${dayLabel(d)}: ${s.get(id)}.`);
				});
				const key = `${extra.join()}|${conflicts.join()}`;
				if (conflicts.length && conflictsShown !== key) {
					conflictsShown = key;
					warn([...conflicts, "Zum Einplanen trotz Konflikten erneut „Speichern“ wählen."]);
					return KEEP_OPEN;
				}
			}
			const saved = await put<AssignmentView>(`planning/assignments/${current.id}`, body(v.day));
			for (const d of extra) await put<AssignmentView>(`planning/assignments/${uuidv7()}`, body(d));
			if (extra.length) {
				planningChanged();
				showToast(`Einsatz an ${extra.length + 1} Tagen geplant`);
				return true;
			}
			planningChanged();
			current = { ...current, existing: true, warnings: saved.warnings };
			if (saved.warnings.length > 0) {
				// Hinweise sichtbar lassen; die Planung entscheidet, ob sie so bleibt.
				warn(saved.warnings);
				showToast("Gespeichert. Bitte die Hinweise prüfen.");
				return KEEP_OPEN;
			}
			showToast("Einsatz gespeichert");
			return true;
		},
	});
}

