/**
 * Reiterleiste der Bauakte: Gruppen und Zähler. Vor dem ersten sichtbaren Reiter jeder weiteren Gruppe steht eine Trennlinie,
 * der Zähler am Reiter selbst. Ausgegeben als CSS-Variablen am Seitenelement (style.css „Reiterleiste der Bauakte“), damit
 * Name, Tastaturbedienung und Überlauf der Standardleiste unverändert bleiben.
 */
export const akteTabGroups: string[][] = [
	["uebersicht", "kontakte", "dokumente", "notizen"],
	["einsaetze", "aufgaben", "fotos", "dokumentation", "bautagebuch"],
	["raeume", "aufmass", "plaene", "material"],
	["rechnungen", "kundenportal", "subunternehmer"],
];

/** Reiter, vor denen eine Trennlinie steht: der erste sichtbare jeder Gruppe, außer ganz vorn. */
export function groupStarts(visible: readonly string[]): string[] {
	return akteTabGroups.map((keys) => keys.find((k) => visible.includes(k))).filter((k): k is string => !!k).slice(1);
}

/** CSS-Variablen für alle Reiter; Zähler nur, wenn größer als null (über 99: „99+“). */
export function tabVariables(visible: readonly string[], counts: Readonly<Record<string, number | undefined>>): Record<string, string> {
	const starts = groupStarts(visible);
	const values: Record<string, string> = {};
	for (const key of akteTabGroups.flat()) {
		const count = counts[key] ?? 0;
		values[`--eoLine-${key}`] = starts.includes(key) ? "1" : "0";
		values[`--eoCount-${key}`] = count > 0 ? `"${count > 99 ? "99+" : String(count)}"` : "none";
	}
	return values;
}
