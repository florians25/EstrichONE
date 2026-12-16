/**
 * Wichtigste Angaben der Bauakte (Verwaltung › Stammdaten): bis zu fünf Felder der Basisdaten in fester Reihenfolge, die
 * Web und Apps ganz oben zeigen; der Rest steht unter „Alle Basisdaten“. Bemerkungen sind nicht wählbar, sie stehen immer
 * separat. Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */

/** Wählbares Feld (GET forms/bauakte/key-fields). */
export interface KeyFieldOption { key: string; label: string; type: string; group: string }

/** Antwort von GET bzw. PUT forms/bauakte/key-fields. */
export interface KeyFieldSettings {
	keyFields: string[];
	isDefault: boolean;
	defaultKeyFields: string[];
	maxCount: number;
	available: KeyFieldOption[];
	version: number;
}

/** Feldtypen lesbar (Spalte „Typ“, z. B. bei den Kurzfragen im Tagesbericht). */
export const fieldTypeNames: Record<string, string> = {
	boolean: "Ja/Nein", number: "Zahl", integer: "Ganze Zahl", text: "Text", textarea: "Mehrzeiliger Text", select: "Auswahl", date: "Datum", time: "Uhrzeit",
	photo: "Foto",
};

/** Zeilen der Tabelle: Platz, Bezeichnung, Gruppe und Typ; unbekannte Schlüssel (Feld entfernt) entfallen. */
export function keyFieldRows(keys: string[], available: KeyFieldOption[]): { key: string; position: number; label: string; group: string; typeText: string }[] {
	const byKey = new Map(available.map((a) => [a.key, a]));
	return keys.filter((k) => byKey.has(k)).map((k, i) => ({ key: k, position: i + 1, label: byKey.get(k)!.label, group: byKey.get(k)!.group,
		typeText: fieldTypeNames[byKey.get(k)!.type] ?? byKey.get(k)!.type }));
}

/** Feld um eine Stelle verschieben (dir −1 nach oben, +1 nach unten); am Rand bleibt alles, wie es ist. */
export function moveKeyField(keys: string[], key: string, dir: number): string[] {
	const out = [...keys];
	const i = out.indexOf(key);
	const j = i + dir;
	if (i < 0 || j < 0 || j >= out.length) return out;
	[out[i], out[j]] = [out[j], out[i]];
	return out;
}
