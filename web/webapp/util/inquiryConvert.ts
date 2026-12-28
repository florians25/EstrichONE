/** Anfrage in eine Bauakte umwandeln: Angaben prüfen; was in der Anfrage fehlt, fragt der Dialog in einem eigenen Abschnitt ab. */
import { suggestedTitle } from "./customerMatch";
import { post } from "./api";
import { openForm, type Field } from "./forms";
import { inquiryScreeds, missingDetails, type MissingKey } from "./inquiryForms";
import { itemsOf, valueLists } from "./valueLists";
import type { ConvertInquiryResponse, InquiryDetail } from "./models";

const mail = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

const askFor: Record<MissingKey, Field> = {
	callerName: { key: "callerName", label: "Ansprechpartner", maxLength: 200 },
	phone: { key: "phone", label: "Telefon", maxLength: 50 },
	email: { key: "email", label: "E-Mail", type: "email", maxLength: 254, validate: (v) => (v && !mail.test(String(v).trim()) ? "Bitte eine gültige E-Mail-Adresse angeben." : null) },
	siteStreet: { key: "siteStreet", label: "Straße", maxLength: 200 },
	sitePostalCode: { key: "sitePostalCode", label: "PLZ", maxLength: 10 },
	siteCity: { key: "siteCity", label: "Ort", maxLength: 100 },
	areaSquareMeters: { key: "areaSquareMeters", label: "Fläche", type: "number", unit: "m²", min: 0, max: 1000000 },
	screedType: { key: "screedType", label: "Estrich", type: "combo", maxLength: 100, placeholder: "Bitte wählen", suggestions: inquiryScreeds },
	desiredStart: { key: "desiredStart", label: "Wunschtermin", type: "date" },
};

export async function convertInquiry(detail: InquiryDetail, match: { id: string; line: string } | null): Promise<ConvertInquiryResponse | null> {
	const c = detail.inquiry;
	const projectTypes = itemsOf(await valueLists(), "projectType");
	const answered = detail.answers.find((a) => a.label.trim().toLowerCase() === "projektart")?.value.trim().toLowerCase();
	const projectType = projectTypes.find((t) => answered && [t.label, t.shortLabel].some((x) => x?.toLowerCase() === answered))?.key ?? null;
	const missing = missingDetails(c);
	const newCustomer = !c.customerId && !match;
	const site = (["siteStreet", "sitePostalCode", "siteCity"] as const).filter((k) => !missing.includes(k)).map((k) => askFor[k]);
	return openForm<ConvertInquiryResponse>({
		title: "In Bauakte umwandeln", width: "44rem", submitText: "Bauakte anlegen",
		initial: { title: suggestedTitle({ name: c.company ?? c.callerName ?? c.customerName, isCompany: !!c.company }, { street: c.siteStreet, city: c.siteCity }) || (c.subject ?? ""), customerId: c.customerId ?? match?.id ?? null,
			siteStreet: c.siteStreet, sitePostalCode: c.sitePostalCode, siteCity: c.siteCity, status: "planned", copyFiles: true, notify: true, siteAddressForCustomer: false, projectType },
		fields: [
			...(missing.length ? [
				{ key: "missing", type: "section" as const, label: "Diese Angaben fehlen noch" },
				...missing.map((k) => askFor[k]),
				{ key: "missingInfo", type: "info" as const, help: "Was Sie noch nicht wissen, lassen Sie leer. Sie können es später in der Bauakte ergänzen." },
				{ key: "check", type: "section" as const, label: "Bauakte" },
			] : []),
			{ key: "title", label: "Bauvorhaben", required: true, maxLength: 200 },
			...(projectTypes.length ? [{ key: "projectType", label: "Projektart", type: "select" as const, options: projectTypes.map((t) => ({ key: t.key, text: t.label })), placeholder: "Keine Angabe" }] : []),
			{ key: "customerId", label: "Kunde", type: "customer", displayText: c.customerName ?? match?.line,
				help: `Ohne Auswahl wird „${c.company ?? c.callerName ?? "der Anfragende"}“ als neuer Kunde angelegt.` },
			...(newCustomer ? [{ key: "siteAddressForCustomer", label: "Baustelle ist auch Kundenanschrift", type: "switch" as const, help: "Gilt nur, wenn ein neuer Kunde angelegt wird." }] : []),
			...site,
			{ key: "status", label: "Stand", type: "segmented", options: [{ key: "planned", text: "Beauftragt" }, { key: "inquiry", text: "Noch kein Auftrag" }] },
			...(detail.files.length ? [{ key: "copyFiles", label: detail.files.length === 1 ? "Datei übernehmen" : `${detail.files.length} Dateien übernehmen`, type: "switch" as const }] : []),
			...(detail.updateMails === "on" ? [{ key: "notify", label: "Kunden per E-Mail benachrichtigen", type: "switch" as const }] : []),
			{ key: "info", type: "info", help: "Alle bekannten Angaben stehen danach direkt in den Feldern der Bauakte, alles Übrige in den Bemerkungen. Der Hinweis auf die Anfrage bleibt dort dauerhaft stehen." },
		],
		submit: (v) => {
			const text = (k: string) => (v[k] ? String(v[k]).trim() : null);
			return post<ConvertInquiryResponse>(`calls/${c.id}/convert`, { title: text("title"), customerId: text("customerId"), createCustomer: true, siteStreet: text("siteStreet"),
				sitePostalCode: text("sitePostalCode"), siteCity: text("siteCity"), status: v.status ?? "planned", copyFiles: v.copyFiles !== false, notifyCustomer: v.notify !== false,
				callerName: text("callerName"), phone: text("phone"), email: text("email"), areaSquareMeters: v.areaSquareMeters ?? null, screedType: text("screedType"),
				desiredStart: text("desiredStart"), siteAddressForCustomer: v.siteAddressForCustomer === true, projectType: text("projectType") });
		},
	});
}
