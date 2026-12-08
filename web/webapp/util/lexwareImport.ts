/**
 * „Kunden aus Lexware übernehmen“ (Sammelübernahme): Vorschau, Auswahl, Auftrag und Fortschritt. Ohne UI5-Abhängigkeit
 * (mit Vitest geprüft). Der Server prüft jede Übernahme erneut: bereits verknüpfte Kontakte werden übersprungen,
 * „Neu anlegen“ legt bei einer inzwischen gefundenen Dublette nichts an.
 */
import type { LexwareContactSummary, LexwareCustomerCandidate } from "./lexware";

export type ImportState = "new" | "linked" | "duplicate";
export type ImportAction = "create" | "createAnyway" | "link";
export type ImportFilter = "open" | "new" | "duplicate" | "linked";

export interface LexwareImportPreviewItem { contact: LexwareContactSummary; state: ImportState; match: LexwareCustomerCandidate | null }
export interface LexwareImportPreview {
	loadedAt: string; total: number; new: number; linked: number; duplicates: number; items: LexwareImportPreviewItem[]; truncated: boolean;
}
export interface LexwareImportIssue { lexwareContactId: string; name: string; reason: string }
export interface LexwareImportJobStatus {
	running: boolean; total: number; processed: number; created: number; linked: number; skipped: number; failed: number;
	startedAt: string | null; finishedAt: string | null; message: string | null; issues: LexwareImportIssue[];
}
export interface LexwareImportItem { lexwareContactId: string; action: ImportAction; contactId?: string }

export interface ImportRow {
	id: string; name: string; number: string; place: string; email: string; state: ImportState; stateText: string;
	stateState: "None" | "Success" | "Warning" | "Information";
	matchName: string; matchReasons: string; matchId: string | null; matchLinked: boolean;
	selected: boolean; selectable: boolean; action: ImportAction; search: string;
}

const STATE_TEXT: Record<ImportState, { text: string; state: ImportRow["stateState"] }> = {
	new: { text: "Neu", state: "Success" },
	duplicate: { text: "Mögliche Dublette", state: "Warning" },
	linked: { text: "Bereits verknüpft", state: "None" },
};

function place(c: { street?: string | null; postalCode?: string | null; city?: string | null }): string {
	return [c.street, [c.postalCode, c.city].filter(Boolean).join(" ")].filter(Boolean).join(", ");
}

/**
 * Zeilen der Vorschau. Neue Kunden sind vorausgewählt; mögliche Dubletten nicht (bewusst entscheiden: mit dem Treffer
 * verknüpfen, wenn erlaubt und der Treffer noch frei ist, sonst trotzdem neu anlegen); bereits verknüpfte sind nicht wählbar.
 */
export function previewRows(preview: LexwareImportPreview, canLink: boolean): ImportRow[] {
	return preview.items.map(({ contact, state, match }) => {
		const matchLinked = !!match?.customer.linkedLexwareContactId;
		const action: ImportAction = state === "duplicate" && canLink && !matchLinked ? "link" : state === "duplicate" ? "createAnyway" : "create";
		const row: ImportRow = {
			id: contact.id, name: contact.name, number: contact.customerNumber ?? "", place: place(contact), email: contact.email ?? "",
			state, stateText: STATE_TEXT[state].text, stateState: STATE_TEXT[state].state,
			matchName: match ? [match.customer.customerNumber, match.customer.name].filter(Boolean).join(" ") : "",
			matchReasons: state === "duplicate" && match ? match.reasons.join(", ") : "",
			matchId: match?.customer.id ?? null, matchLinked,
			selected: state === "new", selectable: state !== "linked", action, search: "",
		};
		row.search = [row.name, row.number, row.place, row.email, row.matchName].join(" ").toLowerCase();
		return row;
	});
}

/** Zeilen je Filter und Suche. „open“: alles, was sich übernehmen lässt (neu und mögliche Dubletten). */
export function filterRows(rows: ImportRow[], filter: ImportFilter, query: string): ImportRow[] {
	const terms = query.trim().toLowerCase().split(/\s+/).filter(Boolean);
	return rows.filter((r) => (filter === "open" ? r.state !== "linked" : r.state === filter) && terms.every((t) => r.search.includes(t)));
}

/** Auftrag aus der Auswahl: nur wählbare Zeilen; „link“ nur mit freiem Treffer, sonst bewusst neu anlegen. */
export function importItems(rows: ImportRow[]): LexwareImportItem[] {
	return rows.filter((r) => r.selected && r.selectable).map((r) =>
		r.action === "link" && r.matchId && !r.matchLinked
			? { lexwareContactId: r.id, action: "link", contactId: r.matchId }
			: { lexwareContactId: r.id, action: r.action === "link" ? "createAnyway" : r.action });
}

/**
 * „Alle übernehmen“: alle neuen Kunden anlegen, unabhängig von Auswahl, Filter und Suche. Mögliche Dubletten bleiben
 * sicherheitshalber stehen (weder verknüpft noch angelegt); über sie entscheiden Sie einzeln. Bereits verknüpfte werden nie angelegt.
 */
export function allItems(rows: ImportRow[]): LexwareImportItem[] {
	return rows.filter((r) => r.state === "new" && r.selectable).map((r) => ({ lexwareContactId: r.id, action: "create" }));
}

/** Text der Schaltfläche „Alle übernehmen“ mit Anzahl der neuen Kunden. */
export function allText(rows: ImportRow[]): string {
	const n = allItems(rows).length;
	return n === 0 ? "Alle übernehmen" : `Alle übernehmen (${n})`;
}

function count(n: number, one: string, many: string): string {
	return `${n} ${n === 1 ? one : many}`;
}

/** Kopfzeile der Vorschau, z. B. „120 Kunden in Lexware Office: 80 neu, 30 bereits verknüpft, 10 mögliche Dubletten“. */
export function previewSummary(preview: LexwareImportPreview): string {
	return `${count(preview.total, "Kunde", "Kunden")} in Lexware Office: ${preview.new} neu, ${preview.linked} bereits verknüpft, `
		+ `${count(preview.duplicates, "mögliche Dublette", "mögliche Dubletten")}`;
}

/** Text der Schaltfläche „Übernehmen“ mit Anzahl. */
export function startText(selected: number): string {
	return selected === 0 ? "Ausgewählte übernehmen" : `${count(selected, "Kunden", "Kunden")} übernehmen`;
}

/** Fortschritt in Prozent (0 bis 100). */
export function progressPercent(status: LexwareImportJobStatus): number {
	return status.total > 0 ? Math.min(100, Math.round((status.processed / status.total) * 100)) : status.running ? 0 : 100;
}

/** Fortschritt als Text, z. B. „45 von 120 bearbeitet“. */
export function progressText(status: LexwareImportJobStatus): string {
	return `${status.processed} von ${status.total} bearbeitet`;
}

/** Ergebnis als Satz, z. B. „80 Kunden angelegt, 5 verknüpft, 3 übersprungen.“ */
export function resultText(status: LexwareImportJobStatus): string {
	const parts = [
		`${count(status.created, "Kunde", "Kunden")} angelegt`,
		`${status.linked} verknüpft`,
		`${status.skipped} übersprungen`,
		status.failed > 0 ? `${status.failed} fehlgeschlagen` : "",
	].filter(Boolean);
	return `${parts.join(", ")}.`;
}
