/**
 * Mehrere Artikel des Materialstamms entfernen: Texte für Bestätigung und Ergebnis (ohne UI5, Vitest). Der Server löscht
 * nur Artikel ohne Verwendung; Artikel aus Bestellungen, Materialanforderungen oder „Artikel und Leistungen“ setzt er
 * inaktiv, damit Belege vollständig bleiben (wie Löschen oder Archivieren bei Kunden).
 */

export interface BulkRemoveMaterialItem { id: string; name: string | null; action: "deleted" | "deactivated" | "notFound"; reason: string | null }

export interface BulkRemoveMaterialsResponse { deleted: number; deactivated: number; notFound: number; items: BulkRemoveMaterialItem[] }

const articles = (n: number) => `${n} Artikel`;

/** Bestätigung mit Anzahl, z. B. „25 Artikel löschen?“. */
export function bulkRemoveQuestion(count: number, all: boolean): string {
	const what = all ? `Alle ${articles(count)} der Liste` : articles(count);
	return `${what} löschen?\n\nArtikel, die in Bestellungen, Materialanforderungen oder unter „Artikel und Leistungen“ verwendet werden, `
		+ "bleiben erhalten und werden stattdessen inaktiv gesetzt. In Lexware Office wird nichts gelöscht.";
}

/** Ergebnis als Satz, z. B. „20 Artikel gelöscht, 5 Artikel inaktiv gesetzt (in Verwendung)“. */
export function bulkRemoveSummary(r: Pick<BulkRemoveMaterialsResponse, "deleted" | "deactivated" | "notFound">): string {
	const parts = [`${articles(r.deleted)} gelöscht`];
	if (r.deactivated) parts.push(`${articles(r.deactivated)} inaktiv gesetzt (in Verwendung)`);
	if (r.notFound) parts.push(`${articles(r.notFound)} nicht mehr vorhanden`);
	return parts.join(", ");
}

/** Einzelheiten zu inaktiv gesetzten Artikeln (Name und Verwendung), höchstens `limit` Zeilen. */
export function bulkRemoveDetails(items: BulkRemoveMaterialItem[], limit = 15): string {
	const kept = items.filter((i) => i.action === "deactivated");
	const lines = kept.slice(0, limit).map((i) => `${i.name ?? "Artikel"}: ${i.reason ?? "in Verwendung"}`);
	if (kept.length > limit) lines.push(`und ${kept.length - limit} weitere`);
	return lines.join("\n");
}

/** Auf einmal höchstens so viele Artikel je Aufruf (wie der Server). */
export const maxBulk = 10000;

/** Ausgewählte IDs in Blöcke zu höchstens `size` teilen. */
export function chunks<T>(items: T[], size = maxBulk): T[][] {
	const out: T[][] = [];
	for (let i = 0; i < items.length; i += size) out.push(items.slice(i, i + size));
	return out;
}
