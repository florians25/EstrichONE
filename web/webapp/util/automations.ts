/** Automatisierungen: Regeln in Worten, Vorlagen und Grundwerte (ohne UI5, dadurch testbar). */
import type { BauaktePhase } from "./models";

export type AutomationTrigger = "bauakteCreated" | "statusChanged" | "defectCreated" | "acceptanceCompleted" | "confirmationConfirmed" | "confirmationRejected" | "materialRequested"
	| "measurementFinalized" | "subcontractorFeedback" | "mailFailed" | "daysBeforeStart" | "daysInStatus" | "daysWithoutChange";
export type AutomationActionKind = "createTask" | "notify" | "changeStatus" | "mailCustomer";
export type AutomationOutcome = "done" | "skipped" | "failed";

export interface AutomationAction {
	kind: AutomationActionKind; title?: string | null; text?: string | null; toResponsible?: boolean; userId?: string | null; roleId?: string | null; dueInDays?: number | null;
	phase?: BauaktePhase | null;
}
export interface AutomationDraft { name: string; enabled: boolean; trigger: AutomationTrigger; days: number | null; phases: BauaktePhase[]; actions: AutomationAction[] }
export interface AutomationRule extends AutomationDraft { id: string; activeSince: string | null; lastRunAt: string | null; runs: number; failed: number }
export interface AutomationRun { id: string; ruleId: string; ruleName: string; bauakteId: string; bauakte: string; at: string; outcome: AutomationOutcome; message: string }
export interface AutomationPreview { period: string; total: number; items: { bauakteId: string; bauakte: string; at: string }[] }
export interface AutomationTarget { id: string; name: string }
export interface AutomationOptions { placeholders: { key: string; description: string }[]; customerMailsAllowed: boolean; users: AutomationTarget[]; roles: AutomationTarget[] }

export const triggers: Record<AutomationTrigger, { text: string; timed?: boolean }> = {
	bauakteCreated: { text: "Bauakte wird angelegt" },
	statusChanged: { text: "Status der Bauakte ändert sich" },
	defectCreated: { text: "Mangel wird erfasst" },
	acceptanceCompleted: { text: "Abnahme wird abgeschlossen" },
	confirmationConfirmed: { text: "Kunde bestätigt ein Dokument" },
	confirmationRejected: { text: "Kunde lehnt ein Dokument ab" },
	materialRequested: { text: "Material wird angefordert" },
	measurementFinalized: { text: "Aufmaß wird abgeschlossen" },
	subcontractorFeedback: { text: "Subunternehmer meldet sich" },
	mailFailed: { text: "E-Mail an den Kunden schlägt fehl" },
	daysBeforeStart: { text: "Tage vor Ausführungsbeginn", timed: true },
	daysInStatus: { text: "Tage im selben Status", timed: true },
	daysWithoutChange: { text: "Tage ohne Änderung an der Bauakte", timed: true },
};

export const actionKinds: Record<AutomationActionKind, { text: string; icon: string }> = {
	createTask: { text: "Aufgabe anlegen", icon: "sap-icon://task" },
	notify: { text: "Benachrichtigen", icon: "sap-icon://bell" },
	changeStatus: { text: "Status ändern", icon: "sap-icon://process" },
	mailCustomer: { text: "E-Mail an den Kunden", icon: "sap-icon://email" },
};

export const outcomes: Record<AutomationOutcome, { text: string; state: string }> = {
	done: { text: "Ausgeführt", state: "Success" }, skipped: { text: "Übersprungen", state: "Warning" }, failed: { text: "Fehlgeschlagen", state: "Error" },
};

const list = (parts: string[]): string => (parts.length < 2 ? parts.join("") : `${parts.slice(0, -1).join(", ")} oder ${parts[parts.length - 1]}`);

/** „Wenn …“ in einem Satz. */
export function triggerText(rule: Pick<AutomationDraft, "trigger" | "days" | "phases">, phaseName: (p: BauaktePhase) => string): string {
	const days = rule.days === 1 ? "1 Tag" : `${rule.days ?? 0} Tage`;
	const phases = list(rule.phases.map((p) => `„${phaseName(p)}“`));
	switch (rule.trigger) {
		case "statusChanged": return phases ? `Status wechselt auf ${phases}` : triggers.statusChanged.text;
		case "daysInStatus": return phases ? `Seit ${rule.days === 1 ? "1 Tag" : `${rule.days ?? 0} Tagen`} im Status ${phases}` : `Seit ${rule.days === 1 ? "1 Tag" : `${rule.days ?? 0} Tagen`} im selben Status`;
		case "daysBeforeStart": return `${days} vor Ausführungsbeginn${phases ? `, Status ${phases}` : ""}`;
		case "daysWithoutChange": return `Seit ${rule.days === 1 ? "1 Tag" : `${rule.days ?? 0} Tagen`} keine Änderung${phases ? `, Status ${phases}` : ""}`;
		default: return `${triggers[rule.trigger].text}${phases ? `, Status ${phases}` : ""}`;
	}
}

/** „Dann …“ je Aktion. */
export function actionText(action: AutomationAction, names: { phase: (p: BauaktePhase) => string; user: (id: string) => string; role: (id: string) => string }): string {
	const to = [action.toResponsible ? "zuständige Person" : "", action.userId ? names.user(action.userId) : "", action.roleId ? `Rolle ${names.role(action.roleId)}` : ""].filter(Boolean).join(", ");
	switch (action.kind) {
		case "createTask": return `Aufgabe „${action.title ?? ""}“${to ? ` für ${to}` : ""}${action.dueInDays || action.dueInDays === 0 ? `, Frist ${action.dueInDays === 1 ? "1 Tag" : `${action.dueInDays} Tage`}` : ""}`;
		case "notify": return `Hinweis „${action.title ?? ""}“ an ${to || "niemanden"}`;
		case "changeStatus": return `Status auf „${action.phase ? names.phase(action.phase) : ""}“`;
		default: return `E-Mail „${action.title ?? ""}“ an den Kunden`;
	}
}

const draft = (name: string, trigger: AutomationTrigger, days: number | null, phases: BauaktePhase[], ...actions: AutomationAction[]): AutomationDraft => ({ name, enabled: false, trigger, days, phases, actions });

/** Vorlagen für den Alltag im Estrichbetrieb; sie werden ausgeschaltet angelegt und lassen sich anpassen. */
export const presets: { key: string; description: string; rule: AutomationDraft }[] = [
	{ key: "offer", description: "Angebote, auf die der Kunde nicht reagiert, geraten nicht in Vergessenheit.",
		rule: draft("Angebot nachfassen", "daysInStatus", 14, ["quoted"], { kind: "createTask", title: "Angebot {Nummer} nachfassen", text: "{Kunde}, {Baustelle}", toResponsible: true, dueInDays: 2 }) },
	{ key: "prepare", description: "Vor dem Einbau prüfen, ob die Baustelle bereit ist.",
		rule: draft("Baustelle vorbereiten", "daysBeforeStart", 5, ["ordered", "planned"], { kind: "createTask", title: "Baustelle {Nummer} vorbereiten",
			text: "Mischplatz, Zufahrt, Strom und Wasser klären. Höhenpunkte und Heizkreise prüfen. Material und Pumpe bestätigen.", toResponsible: true, dueInDays: 2 }) },
	{ key: "remind", description: "Der Kunde erhält rechtzeitig vor dem Einbau eine Erinnerung mit den nötigen Vorbereitungen.",
		rule: draft("Kunden an Einbau erinnern", "daysBeforeStart", 3, ["planned"], { kind: "mailCustomer", title: "Ihr Estricheinbau am {Beginn}",
			text: "{Anrede}\n\nam {Beginn} beginnen wir mit dem Einbau des Estrichs, Baustelle {Baustelle}. Bitte sorgen Sie dafür, dass die Räume geräumt und besenrein sind und Strom, Wasser und die Zufahrt frei sind.\n\nBei Fragen melden Sie sich gern." }) },
	{ key: "defect", description: "Die zuständige Person erfährt sofort von neuen Mängeln.",
		rule: draft("Mangel melden", "defectCreated", null, [], { kind: "notify", title: "Neuer Mangel, Bauakte {Nummer}", text: "{Bauvorhaben}, {Baustelle}", toResponsible: true }) },
	{ key: "invoice", description: "Nach der Abnahme wird die Rechnung nicht vergessen.",
		rule: draft("Rechnung nach Abnahme", "statusChanged", null, ["accepted"], { kind: "createTask", title: "Rechnung für {Nummer} vorbereiten", text: "{Kunde}, {Bauvorhaben}", toResponsible: true, dueInDays: 3 }) },
	{ key: "idle", description: "Bauakten ohne Bewegung fallen auf.",
		rule: draft("Stille Bauakten prüfen", "daysWithoutChange", 30, ["inquiry", "ordered"], { kind: "notify", title: "Bauakte {Nummer} seit 30 Tagen ohne Änderung", text: "{Bauvorhaben}, Status {Status}", toResponsible: true }) },
];
