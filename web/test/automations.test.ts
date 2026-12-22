import { describe, expect, it } from "vitest";
import { actionText, presets, triggers, triggerText } from "../webapp/util/automations";
import { handOverSelection, progressText, takeSelection } from "../webapp/util/mailings";

const names = { phase: (p: string) => ({ quoted: "Angebot erstellt", ordered: "Beauftragt" })[p] ?? p, user: () => "Anna Muster", role: () => "Büro" };

describe("Automatisierungen in Worten", () => {
	it("beschreibt Auslöser mit Tagen und Status", () => {
		expect(triggerText({ trigger: "daysInStatus", days: 14, phases: ["quoted"] }, names.phase)).toBe("Seit 14 Tagen im Status „Angebot erstellt“");
		expect(triggerText({ trigger: "daysBeforeStart", days: 1, phases: [] }, names.phase)).toBe("1 Tag vor Ausführungsbeginn");
		expect(triggerText({ trigger: "statusChanged", days: null, phases: ["quoted", "ordered"] }, names.phase)).toBe("Status wechselt auf „Angebot erstellt“ oder „Beauftragt“");
	});

	it("beschreibt Aktionen mit Empfänger und Frist", () => {
		expect(actionText({ kind: "createTask", title: "Nachfassen", toResponsible: true, dueInDays: 2 }, names)).toBe("Aufgabe „Nachfassen“ für zuständige Person, Frist 2 Tage");
		expect(actionText({ kind: "notify", title: "Mangel", roleId: "r" }, names)).toBe("Hinweis „Mangel“ an Rolle Büro");
	});

	it("legt Vorlagen ausgeschaltet und vollständig an", () => {
		for (const { rule } of presets) {
			expect(rule.enabled).toBe(false);
			expect(rule.actions.every((a) => !!a.title)).toBe(true);
			expect(rule.days !== null).toBe(triggers[rule.trigger].timed === true);
		}
	});
});

describe("Kundenmailings", () => {
	it("fasst den Versandstand zusammen", () => {
		expect(progressText({ recipients: 5, sent: 5, open: 0, failed: 0 })).toEqual({ text: "An 5 Kunden gesendet", state: "Success" });
		expect(progressText({ recipients: 5, sent: 3, open: 1, failed: 1 }).state).toBe("Error");
	});

	it("übergibt die Auswahl der Kundenliste genau einmal", () => {
		handOverSelection(["a"]);
		expect(takeSelection()).toEqual(["a"]);
		expect(takeSelection()).toBeNull();
	});
});
