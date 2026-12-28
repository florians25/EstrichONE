/**
 * Dauereinsätze (Standard-Arbeitsplan) pflegen: wiederkehrende Einplanungen einzelner Personen auf interne Bereiche, z. B. „Martina Keller arbeitet montags
 * und mittwochs von 09:00 bis 15:00 Uhr in der Verwaltung“. Die Einträge erscheinen ohne weiteres Planen in Cockpit, Wochenplan, Arbeitsplan
 * und Apps; Abwesenheiten und Baustellen gehen vor (siehe docs/planung-api.md, „Standard-Arbeitsplan“).
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import SearchField from "sap/m/SearchField";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import MessageBox from "sap/m/MessageBox";
import type Event from "sap/ui/base/Event";
import { del, get, post, problemMessage, put } from "./api";
import { openForm } from "./forms";
import { uuidv7 } from "./ids";
import { session } from "./session";
import { showToast } from "./toast";
import { planningChanged } from "./assignmentDialog";
import { openAreaPlan } from "./areaPlanDialog";
import { isoDay } from "./days";
import { daysOf, maskOf, WEEKDAYS } from "./weekdays";
import type { PlanArea, StandardRule } from "./cockpitModels";

const date = (d: string | null) => (d ? `${d.slice(8, 10)}.${d.slice(5, 7)}.${d.slice(0, 4)}` : "");

/** Gültigkeit als Text, z. B. „ab 01.01.2027“, „bis 30.06.2027“. */
export function validity(r: Pick<StandardRule, "validFrom" | "validTo">): string {
	if (r.validFrom && r.validTo) return `vom ${date(r.validFrom)} bis ${date(r.validTo)}`;
	if (r.validFrom) return `ab ${date(r.validFrom)}`;
	if (r.validTo) return `bis ${date(r.validTo)}`;
	return "unbefristet";
}

export interface StandardPlanOptions {
	areas: PlanArea[];
	people: { id: string; name: string }[];
	/** Nur Regeln dieser Person anzeigen (Vorauswahl beim Anlegen). */
	userId?: string;
	/** Vorbelegung beim Anlegen (z. B. Bereich der Zeile). */
	areaId?: string;
}

export interface NewStandardRules {
	areaId: string; userIds: string[]; weekdays: number; start: string | null; end: string | null; validFrom: string | null; validTo: string | null; notes: string | null;
}

/** Dauereinsatz für mehrere Personen speichern, je Person eine Regel; bisherige Einträge zur selben Zeit weichen den neuen Zeiten. */
export async function saveStandardRules(value: NewStandardRules, ids: string[] = value.userIds.map(() => uuidv7()), replacesRuleId?: string): Promise<StandardRule[]> {
	const saved: StandardRule[] = [];
	for (const [i, userId] of value.userIds.entries()) {
		saved.push(await put<StandardRule>(`planning/standard/${ids[i]}`, {
			userId, areaId: value.areaId, weekdays: value.weekdays, startTime: value.start, endTime: value.end, validFrom: value.validFrom, validTo: value.validTo,
			notes: value.notes, replaceExisting: true, replacesRuleId,
		}));
	}
	planningChanged();
	return saved;
}

/** Dauereinsatz anlegen: Personen, Wochentage und Uhrzeit in einem Dialog; false bei Abbruch. */
async function addStandardRules(options: StandardPlanOptions): Promise<boolean> {
	const result = await openAreaPlan({
		areas: options.areas, people: options.people, areaId: options.areaId ?? options.areas[0]?.id ?? "", day: isoDay(new Date()), entry: null, status: () => [],
		showWeekend: true, weekly: true,
	});
	if (!result || result.kind === "delete") return false;
	try {
		if (result.kind === "weekly") {
			const saved = await saveStandardRules(result);
			showToast(saved.length === 1 ? `Dauereinsatz gespeichert: ${saved[0].userName}, ${saved[0].summary}` : `Dauereinsatz für ${saved.length} Personen gespeichert: ${saved[0].summary}`);
		} else {
			await post("planning/internal", { areaId: result.areaId, userIds: result.userIds, days: result.days, startTime: result.start, endTime: result.end, notes: result.notes });
			planningChanged();
			showToast("Einplanung gespeichert");
		}
		return true;
	} catch (error) {
		MessageBox.error(problemMessage(error));
		return true;
	}
}

/** Dauereinsatz bearbeiten; liefert die gespeicherte Regel oder null. */
async function editStandardRule(options: StandardPlanOptions, rule: StandardRule): Promise<StandardRule | null> {
	const workday = session.workday();
	let saved: StandardRule | null = null;
	await openForm({
		title: "Dauereinsatz bearbeiten",
		width: "34rem",
		intro: "Die Person erscheint an diesen Tagen automatisch im Plan. Urlaub, Krankheit und Einsätze auf Baustellen gehen vor.",
		initial: {
			userId: rule.userId, areaId: rule.areaId, days: daysOf(rule.weekdays), timed: !!rule.startTime, startTime: rule.startTime ?? workday.start,
			endTime: rule.endTime ?? workday.end, validFrom: rule.validFrom, validTo: rule.validTo, notes: rule.notes ?? "", replace: true,
		},
		fields: [
			{ key: "userId", label: "Person", type: "select", required: true, options: options.people.map((p) => ({ key: p.id, text: p.name })) },
			{ key: "areaId", label: "Bereich", type: "select", required: true, options: options.areas.map((a) => ({ key: a.id, text: `${a.code}  ${a.name}` })) },
			{ key: "days", label: "Wochentage", type: "checks", options: WEEKDAYS.map((d) => ({ key: d, text: d })),
				validate: (v) => ((v as string[] | null)?.length ? null : "Bitte mindestens einen Wochentag wählen.") },
			{ key: "timed", label: "Mit Uhrzeit", type: "switch", help: "Aus: ganztägig" },
			{ key: "startTime", label: "Von", type: "time", visibleWhen: "timed" },
			{ key: "endTime", label: "Bis", type: "time", visibleWhen: "timed",
				validate: (v, all) => (all.timed && (!v || !all.startTime || String(v) <= String(all.startTime)) ? "Das Ende muss nach dem Beginn liegen." : null) },
			{ key: "validFrom", label: "Gültig ab (optional)", type: "date" },
			{ key: "validTo", label: "Gültig bis (optional)", type: "date",
				validate: (v, all) => (v && all.validFrom && String(v) < String(all.validFrom) ? "„Gültig bis“ liegt vor „Gültig ab“." : null) },
			{ key: "notes", label: "Hinweis", type: "textarea", rows: 2, maxLength: 500, placeholder: "z. B. Angebote und Rechnungen" },
			{ key: "replace", label: "Einzeln geänderte Tage anpassen", type: "switch", help: "Ein: Die neuen Zeiten gelten ab heute auch an Tagen, die von Hand geändert wurden." },
		],
		submitText: "Speichern",
		submit: async (v) => {
			saved = await put<StandardRule>(`planning/standard/${rule.id}`, {
				userId: v.userId, areaId: v.areaId, weekdays: maskOf((v.days as string[]) ?? []), startTime: v.timed ? v.startTime || null : null,
				endTime: v.timed ? v.endTime || null : null, validFrom: v.validFrom || null, validTo: v.validTo || null, notes: v.notes || null, replaceExisting: !!v.replace,
			});
			planningChanged();
			showToast(`Dauereinsatz gespeichert: ${saved.userName}, ${saved.summary}`);
			return true;
		},
	});
	return saved;
}

/** Übersicht aller Regeln mit Suche, Hinzufügen, Bearbeiten und Löschen. */
export async function openStandardPlan(options: StandardPlanOptions): Promise<void> {
	const canEdit = session.has("planning.manage");
	let rules: StandardRule[] = [];
	const list = new List({ mode: canEdit ? "Delete" : "None", noDataText: "Noch keine Dauereinsätze. Mit „Dauereinsatz anlegen“ beginnen.", growing: true });
	list.addStyleClass("eoStdList");
	const search = new SearchField({ placeholder: "Person oder Bereich", width: "100%", liveChange: () => fill() });
	const fill = () => {
		const q = (search.getValue() ?? "").trim().toLowerCase();
		list.destroyItems();
		for (const r of rules.filter((x) => (!options.userId || x.userId === options.userId)
			&& (!q || `${x.userName} ${x.areaCode} ${x.areaName}`.toLowerCase().includes(q)))) {
			const item = new StandardListItem({
				title: r.userName, description: `${r.summary}${r.notes ? `, ${r.notes}` : ""}`, info: validity(r), icon: "sap-icon://date-time",
				type: canEdit ? "Navigation" : "Inactive", wrapping: true,
				press: async () => { if (await editStandardRule(options, r)) await reload(); },
			});
			item.data("rule", r.id);
			list.addItem(item);
		}
	};
	const reload = async () => {
		try {
			rules = await get<StandardRule[]>("planning/standard");
		} catch (error) {
			MessageBox.error(problemMessage(error));
		}
		fill();
	};
	list.attachEvent("delete", (e: Event) => {
		const item = e.getParameter("listItem" as never) as unknown as StandardListItem;
		const rule = rules.find((r) => r.id === item.data("rule"));
		if (!rule) return;
		MessageBox.confirm(`Dauereinsatz „${rule.summary}“ für ${rule.userName} löschen? Bereits vergangene Tage bleiben im Plan unverändert sichtbar, solange der Dauereinsatz besteht; nach dem Löschen entfallen sie ganz. Zum Beenden ab einem Tag stattdessen „Gültig bis“ setzen.`, {
			title: "Dauereinsatz löschen", actions: ["Löschen", MessageBox.Action.CANCEL], emphasizedAction: "Löschen",
			onClose: async (action: string) => {
				if (action !== "Löschen") return;
				try {
					await del(`planning/standard/${rule.id}`);
					planningChanged();
					showToast(`Dauereinsatz gelöscht: ${rule.userName}, ${rule.summary}`);
					await reload();
				} catch (error) {
					MessageBox.error(problemMessage(error));
				}
			},
		});
	});
	const dialog = new Dialog({
		title: "Dauereinsätze", contentWidth: "40rem", contentHeight: "28rem", resizable: true,
		content: [new VBox({ items: [
			new Text({ text: "Feste Zeiten an gewählten Wochentagen, z. B. Bürozeiten der Verwaltung. Sie erscheinen automatisch in Cockpit, Wochenplan, Arbeitsplan und Apps. Abwesenheiten und Einsätze auf Baustellen gehen vor; im Cockpit lässt sich ein einzelner Tag entplanen." }).addStyleClass("eoMuted sapUiSmallMarginBottom"),
			search, list,
		] }).addStyleClass("sapUiSmallMargin")],
		buttons: [
			...(canEdit ? [new Button({ text: "Dauereinsatz anlegen", icon: "sap-icon://add", type: "Emphasized", press: async () => { if (await addStandardRules(options)) await reload(); } })] : []),
			new Button({ text: "Schließen", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	});
	dialog.addStyleClass("eoStdDialog");
	dialog.open();
	await reload();
}
