import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type { RouteMatch } from "../../util/router";
import { del, get, post, put } from "../../util/api";
import { dateTime } from "../../util/format";
import { uuidv7 } from "../../util/ids";
import { bauaktePhase, phaseFlow } from "../../util/labels";
import {
	actionKinds, actionText, outcomes, presets, triggers, triggerText,
	type AutomationAction, type AutomationActionKind, type AutomationDraft, type AutomationOptions, type AutomationPreview, type AutomationRule, type AutomationRun, type AutomationTrigger,
} from "../../util/automations";
import type { BauaktePhase } from "../../util/models";

const phaseName = (p: BauaktePhase): string => bauaktePhase[p]?.text ?? p;
const blankAction = (kind: AutomationActionKind): AutomationAction & { key: string; daysText: string } =>
	({ key: uuidv7(), kind, title: "", text: "", toResponsible: kind === "createTask" || kind === "notify", userId: "", roleId: "", dueInDays: null, daysText: "", phase: null });

/** Verwaltung, Automatisierungen: Regeln, Vorlagen, Probelauf und Laufprotokoll. @namespace estrichone.controller.admin */
export default class Automations extends BaseController {
	private options: AutomationOptions = { placeholders: [], customerMailsAllowed: false, users: [], roles: [] };

	onInit(): void {
		const phases = [...phaseFlow, ...(Object.keys(bauaktePhase) as BauaktePhase[]).filter((p) => !phaseFlow.includes(p))].map((key) => ({ key, text: phaseName(key) }));
		this.local({
			busy: false, tab: "regeln", rules: [], runs: [], edit: null, isNew: false, preview: null, options: this.options, placeholders: "",
			triggers: Object.entries(triggers).map(([key, t]) => ({ key, text: t.text, group: t.timed ? "Zeitpunkt" : "Ereignis" })),
			actionKinds: Object.entries(actionKinds).map(([key, a]) => ({ key, ...a })), phases, targetPhases: phases.filter((p) => !["completed", "declined", "cancelled"].includes(p.key)),
			presets: presets.map((p) => ({ key: p.key, name: p.rule.name, description: p.description, icon: actionKinds[p.rule.actions[0].kind].icon })),
		});
	}

	onRouteMatched(match: RouteMatch): void {
		this.model().setProperty("/tab", match.query.get("reiter") === "protokoll" ? "protokoll" : "regeln");
		this.model().setProperty("/edit", null);
		void this.load();
	}

	onTab(): void {
		this.setQuery({ reiter: String(this.model().getProperty("/tab")) });
		void this.load();
	}

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		const [options, rules, runs] = await Promise.all([
			this.run(() => get<AutomationOptions>("automations/options")), this.run(() => get<AutomationRule[]>("automations")), this.run(() => get<AutomationRun[]>("automations/runs")),
		]);
		m.setProperty("/busy", false);
		if (options) {
			this.options = options;
			m.setProperty("/options", { ...options, users: [{ id: "", name: "Niemand bestimmtes" }, ...options.users], roles: [{ id: "", name: "Keine Rolle" }, ...options.roles] });
			m.setProperty("/placeholders", `Platzhalter: ${options.placeholders.map((p) => p.key).join(", ")}`);
		}
		const names = {
			phase: phaseName, user: (id: string) => this.options.users.find((u) => u.id === id)?.name ?? "ehemalige Person", role: (id: string) => this.options.roles.find((r) => r.id === id)?.name ?? "gelöschte Rolle",
		};
		if (rules) {
			m.setProperty("/rules", rules.map((r) => ({
				...r, when: triggerText(r, phaseName), then: r.actions.map((a) => actionText(a, names)).join("\n"),
				ran: r.runs === 0 ? "in 30 Tagen nicht ausgelöst" : `${r.runs} mal in 30 Tagen${r.lastRunAt ? `, zuletzt ${dateTime(r.lastRunAt)}` : ""}`,
			})));
		}
		if (runs) m.setProperty("/runs", runs.map((r) => ({ ...r, when: dateTime(r.at), outcomeText: outcomes[r.outcome].text, outcomeState: outcomes[r.outcome].state })));
	}

	private context<T>(event: Event): T {
		return (event.getSource() as Control).getBindingContext("view")?.getObject() as T;
	}

	private path(event: Event): string {
		return (event.getSource() as Control).getBindingContext("view")?.getPath() ?? "";
	}

	private body(rule: AutomationDraft): AutomationDraft {
		return {
			name: rule.name.trim(), enabled: rule.enabled, trigger: rule.trigger, days: triggers[rule.trigger].timed ? rule.days : null, phases: rule.phases,
			actions: rule.actions.map((a) => ({
				kind: a.kind, title: a.title?.trim() || null, text: a.text?.trim() || null, toResponsible: a.toResponsible === true, userId: a.userId || null, roleId: a.roleId || null,
				dueInDays: a.dueInDays ?? null, phase: a.phase || null,
			})),
		};
	}

	async onToggle(event: Event): Promise<void> {
		const rule = this.context<AutomationRule>(event);
		await this.run(() => put(`automations/${rule.id}`, this.body(rule)), rule.enabled ? `„${rule.name}“ ist eingeschaltet und gilt ab jetzt.` : `„${rule.name}“ ist ausgeschaltet.`);
		await this.load();
	}

	private open(rule: AutomationDraft & { id?: string }): void {
		const m = this.model();
		m.setProperty("/isNew", !rule.id);
		m.setProperty("/preview", null);
		m.setProperty("/edit", {
			...rule, id: rule.id ?? uuidv7(), daysText: rule.days === null ? "" : String(rule.days), timed: triggers[rule.trigger].timed === true,
			actions: rule.actions.map((a) => ({ ...blankAction(a.kind), ...a, userId: a.userId ?? "", roleId: a.roleId ?? "", phase: a.phase ?? "", daysText: a.dueInDays === null || a.dueInDays === undefined ? "" : String(a.dueInDays) })),
		});
	}

	onNew(): void {
		this.open({ name: "", enabled: false, trigger: "statusChanged", days: null, phases: [], actions: [blankAction("createTask")] });
	}

	onPreset(event: Event): void {
		const key = this.context<{ key: string }>(event).key;
		this.open(structuredClone(presets.find((p) => p.key === key)!.rule));
	}

	onEdit(event: Event): void {
		this.open(this.context<AutomationRule>(event));
	}

	onTrigger(): void {
		const m = this.model();
		m.setProperty("/edit/timed", triggers[m.getProperty("/edit/trigger") as AutomationTrigger].timed === true);
		m.setProperty("/preview", null);
	}

	onAddAction(): void {
		const m = this.model();
		const actions = m.getProperty("/edit/actions") as AutomationAction[];
		if (actions.length < 5) m.setProperty("/edit/actions", [...actions, blankAction("notify")]);
	}

	onRemoveAction(event: Event): void {
		const index = Number(this.path(event).split("/").pop());
		const m = this.model();
		m.setProperty("/edit/actions", (m.getProperty("/edit/actions") as AutomationAction[]).filter((_, i) => i !== index));
	}

	/** Eingaben prüfen und in die Form der Schnittstelle bringen. */
	private draft(): AutomationDraft | null {
		const edit = this.model().getProperty("/edit") as Omit<AutomationDraft, "actions"> & { daysText: string; actions: (AutomationAction & { daysText: string })[] };
		const number = (text: string): number | null => (/^\d{1,3}$/.test(text.trim()) ? Number(text) : null);
		if (!edit.name.trim()) {
			this.toast("Bitte der Regel einen Namen geben.");
			return null;
		}
		if (edit.actions.some((a) => a.daysText.trim() && number(a.daysText) === null)) {
			this.toast("Bitte die Frist als ganze Zahl in Tagen angeben.");
			return null;
		}
		return this.body({ ...edit, days: number(edit.daysText), actions: edit.actions.map((a) => ({ ...a, dueInDays: a.kind === "createTask" ? number(a.daysText) : null })) });
	}

	async onPreview(): Promise<void> {
		const rule = this.draft();
		if (!rule) return;
		const preview = await this.run(() => post<AutomationPreview>("automations/preview", rule));
		if (!preview) return;
		const count = preview.total === 0 ? "keine Bauakte" : preview.total === 1 ? "1 Treffer" : `${preview.total} Treffer`;
		this.model().setProperty("/preview", { text: `Probelauf ${preview.period}: ${count}. Es wurde nichts ausgeführt.`, items: preview.items.map((i) => ({ ...i, when: dateTime(i.at) })) });
	}

	async onSave(): Promise<void> {
		const rule = this.draft();
		if (!rule) return;
		const saved = await this.run(() => put<AutomationRule>(`automations/${String(this.model().getProperty("/edit/id"))}`, rule));
		if (!saved) return;
		this.toast(rule.enabled ? "Regel gespeichert. Sie gilt ab jetzt." : "Regel gespeichert. Sie ist noch ausgeschaltet.");
		this.model().setProperty("/edit", null);
		await this.load();
	}

	onCancel(): void {
		this.model().setProperty("/edit", null);
	}

	async onDelete(): Promise<void> {
		const edit = this.model().getProperty("/edit") as AutomationRule;
		if (!(await this.confirm(`Regel „${edit.name}“ mit ihrem Laufprotokoll löschen? Bereits angelegte Aufgaben bleiben erhalten.`, { title: "Regel löschen", action: "Löschen", danger: true }))) return;
		await this.run(() => del(`automations/${edit.id}`), "Regel gelöscht.");
		this.model().setProperty("/edit", null);
		await this.load();
	}
}
