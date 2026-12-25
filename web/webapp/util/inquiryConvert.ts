/** Anfrage in eine Bauakte umwandeln: Angaben vor dem Anlegen prüfen und ergänzen. */
import { post } from "./api";
import { openForm } from "./forms";
import type { ConvertInquiryResponse, InquiryDetail } from "./models";

export function convertInquiry(detail: InquiryDetail, match: { id: string; line: string } | null): Promise<ConvertInquiryResponse | null> {
	const c = detail.inquiry;
	return openForm<ConvertInquiryResponse>({
		title: "In Bauakte umwandeln", width: "44rem", submitText: "Bauakte anlegen",
		initial: { title: c.subject && c.siteCity ? `${c.subject}, ${c.siteCity}` : c.subject ?? c.company ?? c.callerName ?? "", customerId: c.customerId ?? match?.id ?? null,
			siteStreet: c.siteStreet, sitePostalCode: c.sitePostalCode, siteCity: c.siteCity, status: "planned", copyFiles: true, notify: true },
		fields: [
			{ key: "title", label: "Bauvorhaben", required: true, maxLength: 200 },
			{ key: "customerId", label: "Kunde", type: "customer", displayText: c.customerName ?? match?.line,
				help: `Ohne Auswahl wird „${c.company ?? c.callerName ?? "der Anfragende"}“ als neuer Kunde angelegt.` },
			{ key: "siteStreet", label: "Straße", maxLength: 200 },
			{ key: "sitePostalCode", label: "PLZ", maxLength: 10 },
			{ key: "siteCity", label: "Ort", maxLength: 100 },
			{ key: "status", label: "Stand", type: "segmented", options: [{ key: "planned", text: "Beauftragt" }, { key: "inquiry", text: "Noch kein Auftrag" }] },
			...(detail.files.length ? [{ key: "copyFiles", label: detail.files.length === 1 ? "Datei übernehmen" : `${detail.files.length} Dateien übernehmen`, type: "switch" as const }] : []),
			...(detail.updateMails === "on" ? [{ key: "notify", label: "Kunden per E-Mail benachrichtigen", type: "switch" as const }] : []),
			{ key: "info", type: "info", help: "Nachricht, Fläche, Estrich, Wunschtermin und Zusatzangaben stehen danach in der Beschreibung der Bauakte." },
		],
		submit: (v) => {
			const text = (k: string) => (v[k] ? String(v[k]).trim() : null);
			return post<ConvertInquiryResponse>(`calls/${c.id}/convert`, { title: text("title"), customerId: text("customerId"), createCustomer: true, siteStreet: text("siteStreet"),
				sitePostalCode: text("sitePostalCode"), siteCity: text("siteCity"), status: v.status ?? "planned", copyFiles: v.copyFiles !== false, notifyCustomer: v.notify !== false });
		},
	});
}
