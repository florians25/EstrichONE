/**
 * Angaben einer Materialanforderung für die Anzeige (Bauakte und Disposition): Lieferart, Verlauf des Stands, Foto.
 * Ohne UI5-Abhängigkeit, in Vitest geprüft.
 */
import type { MaterialDeliveryMode, MaterialRequestLine, OrderArticle } from "./models";

export const deliveryModes: { key: MaterialDeliveryMode; text: string }[] = [
	{ key: "site", text: "Lieferung auf die Baustelle" },
	{ key: "pickup", text: "Abholung im Lager" },
];

export function deliveryModeText(mode: MaterialDeliveryMode | null | undefined): string {
	return mode === "pickup" ? "Abholung im Lager" : "Lieferung auf die Baustelle";
}

/** Verlauf je Eintrag in einer Zeile: „21.12.2026, 07:42: Angefordert (Name)“, Vermerk dahinter. Leer ohne Verlauf. */
export function historyLines(line: Pick<MaterialRequestLine, "history">): string[] {
	return (line.history ?? []).map((e) => {
		const at = new Intl.DateTimeFormat("de-DE", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" }).format(new Date(e.at));
		const who = e.byName ? ` (${e.byName})` : "";
		return `${at}: ${e.statusText}${who}${e.note ? `, ${e.note}` : ""}`;
	});
}

/** Verlauf ab der Entscheidung des Büros; die Anforderung selbst steht schon mit Name und Zeit in der Zeile. */
export function decisionLines(line: Pick<MaterialRequestLine, "history">): string[] {
	return historyLines({ history: (line.history ?? []).slice(1) });
}

/** Vorschau des Fotos (Anzeigegröße) bzw. leer. */
export function photoUrl(line: Pick<MaterialRequestLine, "photoFileId">): string {
	return line.photoFileId ? `/api/v1/files/${line.photoFileId}/content?variant=display` : "";
}

/** „bei Baustoffhandel Muster“: Händler aus der Bestellung bzw. aus „Bestellt bei“; sonst leer. */
export function merchantText(line: Pick<MaterialRequestLine, "orderedFrom" | "supplierName">): string {
	const name = line.orderedFrom ?? line.supplierName;
	return name ? `bei ${name}` : "";
}

/** Artikelsuche: jedes Wort muss in Bezeichnung, Artikelnummer oder Lieferant vorkommen; höchstens limit Treffer. */
export function matchArticles<T extends Pick<OrderArticle, "name" | "articleNumber" | "supplierName">>(articles: T[], text: string, limit = 15): T[] {
	const words = text.toLowerCase().split(/\s+/).filter(Boolean);
	return articles.filter((a) => words.every((w) => `${a.name} ${a.articleNumber ?? ""} ${a.supplierName ?? ""}`.toLowerCase().includes(w))).slice(0, limit);
}

/** Eine Zeile im Fenster „Material anfordern“. */
export interface RequestDraft {
	id: string;
	text: string;
	article: Pick<OrderArticle, "id" | "name" | "source" | "articleNumber"> | null;
	quantity: number;
	unit: string;
	notes: string;
	photoFileId: string | null;
	/** Schon bestellt (nur Büro), bei welchem Händler. */
	ordered?: boolean;
	orderedFrom?: string;
}

/** Zeilen für den Server: Termin und Lieferart gelten für alle; ein nachträglich geänderter Text löst den Bezug zum Artikel. */
export function requestLines(drafts: RequestDraft[], neededBy: string, deliveryMode: MaterialDeliveryMode) {
	return drafts.filter((d) => d.text.trim()).map((d) => {
		const description = d.text.trim();
		const article = d.article?.name.trim() === description ? d.article : null;
		return {
			id: d.id, description, quantity: Number(d.quantity), unit: d.unit.trim() || "Stk", notes: d.notes.trim() || null, neededBy: neededBy || null, deliveryMode,
			catalogItemId: article?.source === "lexware" ? article.id : null, materialId: article?.source === "material" ? article.id : null,
			articleNumber: article?.articleNumber ?? null, photoFileId: d.photoFileId,
			...(d.ordered ? { status: "ordered" as const, orderedFrom: d.orderedFrom?.trim() ?? "" } : {}),
		};
	});
}
