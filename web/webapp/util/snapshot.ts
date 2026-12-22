/** Ohne UI5-Abhängigkeit (mit Vitest geprüft). */

/** Vergleichbarer Text eines Eingabestands; Dateien zählen mit Name und Größe. */
export function snapshotOf(values: unknown): string {
	return JSON.stringify(values, (_key, value: unknown) => (value instanceof Blob ? `${(value as File).name ?? ""}/${value.size}` : value)) ?? "";
}
