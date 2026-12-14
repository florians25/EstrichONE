import { describe, expect, it } from "vitest";
import { keepsVisible } from "../webapp/util/dialogFooterRules";

describe("Fußleiste der Dialoge", () => {
	it("hält Schließen, Abbrechen und die Hauptaktion sichtbar", () => {
		expect(keepsVisible("Schließen", "Default")).toBe(true);
		expect(keepsVisible(" Abbrechen ", undefined)).toBe(true);
		expect(keepsVisible("Speichern", "Emphasized")).toBe(true);
	});

	it("lässt weitere Aktionen in den Überlauf wandern", () => {
		expect(keepsVisible("In Lexware Office öffnen", "Default")).toBe(false);
		expect(keepsVisible("", "Transparent")).toBe(false);
		expect(keepsVisible(null, null)).toBe(false);
	});

	it("Abbrechen weiter vorn ist eine Aktion (Anfrage abbrechen), nur der letzte Knopf beendet den Dialog", () => {
		expect(keepsVisible("Abbrechen", "Default", false)).toBe(false);
		expect(keepsVisible("Schließen", "Default", true)).toBe(true);
		expect(keepsVisible("In Bauakte umwandeln", "Emphasized", false)).toBe(true);
	});
});
