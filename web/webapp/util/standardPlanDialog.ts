/**
 * Standard-Arbeitsplan pflegen: wiederkehrende Einplanungen einzelner Personen auf interne Bereiche, z. B. „Martina Keller arbeitet montags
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
import { del, get, problemMessage, put } from "./api";
import { openForm } from "./forms";
import { uuidv7 } from "./ids";
import { session } from "./session";
import { showToast } from "./toast";
import { planningChanged } from "./assignmentDialog";
import type { PlanArea, StandardRule } from "./cockpitModels";

export const WEEKDAYS = ["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"] as const;

/** Wochentage als Bitmaske (Mo = 1 … So = 64) aus Kürzeln. */
export const maskOf = (days: string[]): number => days.reduce((m, d) => m | (1 << WEEKDAYS.indexOf(d as (typeof WEEKDAYS)[number])), 0);
export const daysOf = (mask: number): string[] => WEEKDAYS.filter((_, i) => (mask & (1 << i)) !== 0);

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

/** Regel anlegen oder bearbeiten; liefert die gespeicherte Regel oder null. */
export async function editStandardRule(options: StandardPlanOptions, rule: StandardRule | null): Promise<StandardRule | null> {
	const workday = session.workday();
	const id = rule?.id ?? uuidv7();
	let saved: StandardRule | null = null;
	await openForm({
		title: rule ? "Regel bearbeiten" : "Regel hinzufügen",
		width: "34rem",
		intro: "Die Person erscheint an diesen Tagen automatisch im Plan. Urlaub, Krankheit und Einsätze auf Baustellen gehen vor.",
		initial: {
			userId: rule?.userId ?? options.userId ?? null, areaId: rule?.areaId ?? options.areaId ?? options.areas[0]?.id ?? null,
			days: rule ? daysOf(rule.weekdays) : ["Mo", "Mi"], timed: rule ? !!rule.startTime : true,
			startTime: rule?.startTime ?? workday.start, endTime: rule?.endTime ?? workday.end, validFrom: rule?.validFrom ?? null, validTo: rule?.validTo ?? null,
			notes: rule?.notes ?? "",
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
		],
		submitText: "Speichern",
		submit: async (v) => {
			saved = await put<StandardRule>(`planning/standard/${id}`, {
				userId: v.userId, areaId: v.areaId, weekdays: maskOf((v.days as string[]) ?? []), startTime: v.timed ? v.startTime || null : null,
				endTime: v.timed ? v.endTime || null : null, validFrom: v.validFrom || null, validTo: v.validTo || null, notes: v.notes || null,
			});
			planningChanged();
			showToast(`Standard-Arbeitsplan gespeichert: ${saved.userName}, ${saved.summary}`);
			return true;
		},
	});
	return saved;
}

/** Übersicht aller Regeln mit Suche, Hinzufügen, Bearbeiten und Löschen. */
export async function openStandardPlan(options: StandardPlanOptions): Promise<void> {
	const canEdit = session.has("planning.manage");
	let rules: StandardRule[] = [];
	const list = new List({ mode: canEdit ? "Delete" : "None", noDataText: "Noch kein Standard-Arbeitsplan. Mit „Regel hinzufügen“ anlegen.", growing: true });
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
		MessageBox.confirm(`Regel „${rule.summary}“ für ${rule.userName} löschen? Bereits vergangene Tage bleiben im Plan unverändert sichtbar, solange die Regel besteht; nach dem Löschen entfällt sie ganz. Zum Beenden ab einem Tag stattdessen „Gültig bis“ setzen.`, {
			title: "Regel löschen", actions: ["Löschen", MessageBox.Action.CANCEL], emphasizedAction: "Löschen",
			onClose: async (action: string) => {
				if (action !== "Löschen") return;
				try {
					await del(`planning/standard/${rule.id}`);
					planningChanged();
					showToast(`Regel gelöscht: ${rule.userName}, ${rule.summary}`);
					await reload();
				} catch (error) {
					MessageBox.error(problemMessage(error));
				}
			},
		});
	});
	const dialog = new Dialog({
		title: "Standard-Arbeitsplan", contentWidth: "40rem", contentHeight: "28rem", resizable: true,
		content: [new VBox({ items: [
			new Text({ text: "Wiederkehrende Einplanungen auf interne Bereiche, z. B. Bürozeiten. Sie erscheinen automatisch in Cockpit, Wochenplan, Arbeitsplan und Apps. Abwesenheiten und Einsätze auf Baustellen gehen vor; im Cockpit lässt sich ein einzelner Tag entplanen." }).addStyleClass("eoMuted sapUiSmallMarginBottom"),
			search, list,
		] }).addStyleClass("sapUiSmallMargin")],
		buttons: [
			...(canEdit ? [new Button({ text: "Regel hinzufügen", icon: "sap-icon://add", type: "Emphasized", press: async () => { if (await editStandardRule(options, null)) await reload(); } })] : []),
			new Button({ text: "Schließen", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	});
	dialog.addStyleClass("eoStdDialog");
	dialog.open();
	await reload();
}
