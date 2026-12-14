/**
 * Regeln für die Fußleiste von Dialogen (ohne UI5, Vitest). sap.m.Dialog legt Knöpfe aus `buttons` in eine
 * OverflowToolbar. Reicht die Breite nicht, wandern Knöpfe in das Menü „…“, und zwar von hinten: Ausgerechnet
 * „Schließen“ oder „Abbrechen“ (immer zuletzt) verschwand dann im Überlauf. Schließen, Abbrechen und die Hauptaktion
 * bleiben deshalb immer sichtbar; ins Menü wandern nur weitere Aktionen.
 */

/** Texte der Knöpfe, die einen Dialog beenden. */
export const closingTexts = new Set(["Schließen", "Abbrechen", "Fertig", "Zurück", "Nein", "OK"]);

/** Bleibt der Knopf immer in der Fußleiste? Schließen/Abbrechen und die hervorgehobene Hauptaktion. */
export function keepsVisible(text: string | null | undefined, type: string | null | undefined): boolean {
	return type === "Emphasized" || closingTexts.has(String(text ?? "").trim());
}
