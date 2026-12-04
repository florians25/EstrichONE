/** Materialbestellungen: Klartext für E-Mail und Hilfsfunktionen; der Bestellschein selbst kommt als PDF vom Server. Ohne UI5-Abhängigkeit. */
import { parseDay } from "./days";
import { money, quantity } from "./format";
import type { CompanyResponse, OrderCatalogResponse, OrderResponse } from "./models";

export const day = (v: string | null) => (v ? parseDay(v).toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit", year: "numeric" }) : "–");

export function deliveryAddress(o: Pick<OrderResponse, "deliveryStreet" | "deliveryPostalCode" | "deliveryCity">): string {
	return [o.deliveryStreet, [o.deliveryPostalCode, o.deliveryCity].filter(Boolean).join(" ")].filter(Boolean).join(", ");
}

/** Summe; fehlen Preise, ist sie nur ein Teilbetrag und wird mit * gekennzeichnet. */
export function orderTotal(o: Pick<OrderResponse, "total" | "lines">): string {
	if (o.total == null) return "–";
	return o.lines.some((l) => l.unitPrice == null) ? `${money(o.total)}*` : money(o.total);
}

export function orderText(o: OrderResponse, company: CompanyResponse | null): string {
	const lines = o.lines.map((l) => `${l.position}. ${quantity(l.quantity)} ${l.unit}  ${l.description}${l.articleNumber ? ` (Art.-Nr. ${l.articleNumber})` : ""}`);
	return [
		"Guten Tag,", "",
		`hiermit bestellen wir${o.supplierCustomerNumber ? ` (Kundennummer ${o.supplierCustomerNumber})` : ""}:`, "",
		...lines, "",
		`Liefertermin: ${o.deliveryDate ? day(o.deliveryDate) : "nach Absprache"}${o.deliveryTime ? `, ${o.deliveryTime}` : ""}`,
		deliveryAddress(o) ? `Lieferadresse: ${deliveryAddress(o)}` : null,
		o.siteContact ? `Ansprechpartner vor Ort: ${o.siteContact}` : null,
		o.bauakteNumber ? `Bauvorhaben: ${o.bauakteNumber} ${o.bauakteTitle ?? ""}`.trim() : null,
		o.notes ? `\nHinweise: ${o.notes}` : null,
		"", "Bitte bestätigen Sie uns den Liefertermin.", "", "Mit freundlichen Grüßen", company?.name ?? "",
		company?.phone ? `Tel. ${company.phone}` : null,
	].filter((l) => l !== null).join("\n");
}

export function mailto(o: OrderResponse, company: CompanyResponse | null): string {
	const subject = `Bestellung ${o.number}${o.bauakteTitle ? `: ${o.bauakteTitle}` : ""}`;
	return `mailto:${encodeURIComponent(o.supplierEmail ?? "")}?subject=${encodeURIComponent(subject)}&body=${encodeURIComponent(orderText(o, company))}`;
}

export function escape(value: string | null | undefined): string {
	return (value ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c] ?? c);
}

/** Hinweis zur Artikelquelle im Bestellformular. */
export const sourceText: Record<OrderCatalogResponse["source"], string> = {
	lexware: "Material kommt ausschließlich aus Lexware Office (Artikel und Leistungen). Der Materialstamm ist für Bestellungen ausgeblendet.",
	materials: "Artikel aus dem Materialstamm.",
	both: "Artikel aus dem Materialstamm und aus Lexware Office (Artikel und Leistungen).",
};

/**
 * Adresse der Materialliste (Bauakte) bzw. Kommissionierliste (Disposition). Der Zeitstempel sorgt dafür, dass der Browser nie ein
 * älteres PDF ohne die zuletzt eingetragenen Zeilen zeigt.
 */
export function materialListUrl(query: Record<string, string | null | undefined>, stamp: number = Date.now()): string {
	const params = new URLSearchParams(Object.entries(query).filter((e): e is [string, string] => !!e[1]));
	params.set("t", String(stamp));
	return `/api/v1/material-requests/list.pdf?${params.toString()}`;
}
