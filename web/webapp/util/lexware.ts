/**
 * Lexware Office: Typen der API und die Logik der Oberfläche (Art, Status und Summen der Belege, Texte der Dublettenprüfung
 * und der Abgleichübersicht). Rechnungen und Angebote entstehen ausschließlich in Lexware Office; EstrichONE zeigt sie nur an
 * und ordnet sie Bauakten zu. Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */
import { date } from "./format";

export interface LexwareStatus {
	enabled: boolean;
	configured: boolean;
	canRead: boolean;
	canAssign: boolean;
	canManage: boolean;
	/** Vorgabe für „Mit Lexware Office abgleichen“ bei neuen Kunden (Modul an und Einstellung gesetzt). */
	syncDefault?: boolean;
	/** Recht lexware.open: Belege als PDF öffnen (fehlt bei älteren Servern). */
	canOpen?: boolean;
	/** Rechte lexware.contacts und contacts.edit: Kunden aus Lexware Office übernehmen. */
	canImport?: boolean;
}

export interface LexwareTaxTypeRejection { voucherType: string; voucherName: string; taxType: string; taxTypeName: string; at: string }
export interface LexwareTaxTypes { smallBusiness: boolean | null; profileTaxType: string | null; checkedAt: string | null; rejections: LexwareTaxTypeRejection[] }

/** Stand der erlaubten Steuerarten als Text (Verwaltung › Lexware Office). */
export function taxTypesText(t: LexwareTaxTypes | null, format: (iso: string) => string): string {
	if (!t) return "";
	const parts: string[] = [];
	if (t.smallBusiness === true || t.profileTaxType === "vatfree") parts.push("Ihr Unternehmen ist in Lexware Office als Kleinunternehmer nach § 19 UStG eingerichtet. Belege werden steuerfrei gesendet.");
	else if (t.checkedAt) parts.push("Laut Profil in Lexware Office gilt die Regelbesteuerung. Angeboten werden Netto, Bauleistung nach § 13b UStG und Steuerfrei.");
	else parts.push("Das Profil wurde noch nicht geprüft.");
	for (const r of t.rejections) parts.push(`Abgelehnt am ${format(r.at)}: ${r.taxTypeName} für ${r.voucherName}.`);
	if (t.checkedAt) parts.push(`Zuletzt geprüft: ${format(t.checkedAt)}.`);
	return parts.join(" ");
}

export interface LexwareAutoAssigned { linkId: string; bauakteId: string; bauakteNumber: string | null; bauakteTitle: string | null; type: string; number: string | null; reason: string; linkedAt: string }

export interface LexwareSettings {
	moduleEnabled: boolean;
	hasApiKey: boolean;
	baseUrl: string;
	customBaseUrl: boolean;
	organizationName: string | null;
	lastTestAt: string | null;
	lastTestOk: boolean | null;
	lastTestError: string | null;
	linkedCustomers: number;
	linkedInvoices: number;
	keyHelpUrl: string;
	version: number;
	taxTypes?: LexwareTaxTypes | null;
	autoAssign?: boolean; autoAssignSingleOpen?: boolean;
	newCustomersSync: boolean;
	/** Kundenabgleich als Grundeinstellung (aus, alle 2 Stunden, sofort bei Änderungen). */
	customerSync?: CustomerSync;
	/** Neue Kontakte aus Lexware Office beim Kundenabgleich als Kunden übernehmen. */
	importNewContacts?: boolean;
	customerSyncStatus?: LexwareCustomerSyncStatus | null;
	/** Materialabgleich als Grundeinstellung (aus, alle 2 Stunden, sofort bei Änderungen); zunächst aus. */
	materialSync?: CustomerSync;
	/** Neue Materialien in Lexware Office als Ware anlegen (nur nach dem Einschalten angelegte). */
	materialCreateInLexware?: boolean;
	materialSyncStatus?: LexwareMaterialSyncStatus | null;
	/** Konfliktregel des Kundenabgleichs: Lexware Office hat Vorrang (Vorgabe) oder Abweichung zur Entscheidung. */
	conflictRule?: ConflictRule;
	/** Nächtlicher Kundenabgleich mit Vorrang für Lexware Office. */
	nightly?: LexwareNightlyStatus | null;
	/** Übernahme von Löschungen aus Lexware Office: Sicherheitsgrenze und Kunden mit Markierung „In Lexware gelöscht“. */
	deletions?: LexwareDeletionGuard | null;
	/** Richtung des Änderungsabgleichs verknüpfter Kunden. */
	changeSync: ChangeSync;
	lastChangeSyncAt: string | null;
	lastChangeSyncError: string | null;
	customersWithDeviations: number;
	/** Neue Kunden ohne Treffer automatisch in Lexware Office anlegen. */
	autoCreate: boolean;
	/** Richtung des Artikelabgleichs (Modul „Lexware Office: Artikel“). */
	articleSync: "fromLexware" | "both" | "off";
	lastArticleSyncAt: string | null;
	lastArticleSyncError: string | null;
	catalogItems: number;
	articlesWithDeviations: number;
	/** Regeln des Moduls „Status der Bauakte automatisch“. */
	statusOnQuotationAccepted: boolean;
	statusOnInvoicesPaid: boolean;
}

/** Stand der automatischen Anlage eines Kunden in Lexware Office. */
export interface LexwareCreationState { state: "pending" | "duplicates" | "failed" | "manual" | string; error: string | null; at: string | null }

export type ChangeSync = "both" | "toLexware" | "fromLexware" | "off";
export type DeviationSource = "estrichOne" | "lexware";
/** Abweichung in einem abgeglichenen Feld mit den Werten beider Seiten. */
export interface LexwareDeviationField { field: string; label: string; estrichOne: string | null; lexware: string | null }
export type SyncStateKey = "synced" | "deviations" | "pending" | "error" | "missing" | "archived" | "disabled" | "paused" | "off";
/** Stand des Änderungsabgleichs einer Verknüpfung. */
export interface LexwareSyncState { state: SyncStateKey | string; syncedAt: string | null; deviations: LexwareDeviationField[]; error: string | null }
export interface LexwareDeviationItem {
	customer: LexwareCustomerSummary; lexwareContactId: string; lexwareName: string | null; lexwareUrl: string; fields: LexwareDeviationField[]; syncedAt: string | null;
	/** Kontakt in Lexware Office gelöscht (`missing`) oder archiviert (`archived`), Kunde wegen Bauakten erhalten. */
	gone?: "missing" | "archived" | null;
}

/** Sicherheitsgrenze beim Übernehmen von Löschungen aus Lexware Office. */
export interface LexwareDeletionGuard { maxCustomers: number; maxPercent: number; blockedAt: string | null; blocked: string | null; kept: number }

export interface LexwareTestResponse { ok: boolean; organizationName: string | null; error: string | null; at: string }

export interface LexwareContactSummary {
	id: string;
	name: string;
	isCompany: boolean;
	customerNumber: string | null;
	street: string | null;
	postalCode: string | null;
	city: string | null;
	email: string | null;
	phone: string | null;
	url: string;
	linkedContactId: string | null;
	linkedContactName: string | null;
}

export interface LexwareCustomerSummary {
	id: string;
	name: string;
	isCompany: boolean;
	customerNumber: string | null;
	street: string | null;
	postalCode: string | null;
	city: string | null;
	email: string | null;
	phone: string | null;
	archived: boolean;
	linkedLexwareContactId: string | null;
	syncEnabled?: boolean;
	/** Stand der automatischen Anlage: pending, duplicates, failed, manual. */
	creation?: string | null;
	creationError?: string | null;
}

export interface Match { score: number; reasons: string[]; strong: boolean }
export interface LexwareContactCandidate extends Match { contact: LexwareContactSummary }
export interface LexwareCustomerCandidate extends Match { customer: LexwareCustomerSummary }

export type LexwareLinkOrigin = "linked" | "createdInLexware" | "importedFromLexware";
export interface LexwareContactLink { lexwareContactId: string; name: string | null; number: string | null; url: string; origin: LexwareLinkOrigin; linkedAt: string }
export interface CustomerLexware { contactId: string; link: LexwareContactLink | null; canEdit: boolean; syncEnabled: boolean; sync?: LexwareSyncState | null; creation?: LexwareCreationState | null }
export interface LexwareCandidates { candidates: LexwareContactCandidate[]; loadedAt: string | null }
export interface CreateLexwareContactResponse { created: boolean; link: LexwareContactLink | null; candidates: LexwareContactCandidate[] }
export interface ImportLexwareContactResponse { imported: boolean; contactId: string | null; customerNumber: string | null; candidates: LexwareCustomerCandidate[] }
export interface LexwareContactList { items: LexwareContactSummary[]; page: number; pageSize: number; total: number; loadedAt: string }

export interface LexwareLinkedPair { customer: LexwareCustomerSummary; lexware: LexwareContactSummary | null; missingInLexware: boolean; sync?: LexwareSyncState | null }
export interface LexwareSuggestion extends Match { customer: LexwareCustomerSummary; lexware: LexwareContactSummary; unique: boolean }
export interface LexwareInternalDuplicate {
	system: "estrichOne" | "lexware";
	firstId: string; firstName: string; firstNumber: string | null;
	secondId: string; secondName: string; secondNumber: string | null;
	score: number; reasons: string[];
}
export interface LexwareReconciliation {
	loadedAt: string;
	linked: number; onlyEstrichOne: number; onlyLexware: number; possibleDuplicates: number; uniqueMatches: number;
	linkedItems: LexwareLinkedPair[]; onlyEstrichOneItems: LexwareCustomerSummary[]; onlyLexwareItems: LexwareContactSummary[];
	suggestions: LexwareSuggestion[]; internalDuplicates: LexwareInternalDuplicate[]; truncated: boolean;
	/** Kunden, die bewusst nur in EstrichONE bleiben („Mit Lexware Office abgleichen“ aus). */
	excluded: number; excludedItems: LexwareCustomerSummary[];
	/** Verknüpfte Kunden mit offenen Abweichungen (beide Seiten haben ein Feld unterschiedlich). */
	deviations?: number; deviationItems?: LexwareDeviationItem[];
	changeSync?: ChangeSync; changeSyncError?: string | null;
}

export type VoucherType = "invoice" | "quotation" | "creditnote" | "orderconfirmation" | "deliverynote";
export type VoucherStatus = "draft" | "open" | "overdue" | "paid" | "paidoff" | "voided" | "accepted" | "rejected";

/** Beleg aus Lexware Office, der einer Bauakte zugeordnet ist. */
export interface LexwareVoucher {
	id: string; lexwareId: string; type: VoucherType | string; number: string | null; title: string | null; voucherDate: string | null; dueDate: string | null;
	netAmount: number | null; grossAmount: number | null; currency: string; status: VoucherStatus | string; contactName: string | null; url: string;
	syncedAt: string | null; syncError: string | null;
	/** Grund der automatischen Zuordnung, z. B. „automatisch zugeordnet: Bauaktennummer im Beleg“. */
	autoAssigned?: string | null;
}
export interface LexwareBauakteCustomer { id: string; name: string; lexwareContactId: string | null; syncEnabled: boolean }
export interface BauakteLexware {
	bauakteId: string; configured: boolean; canAssign: boolean; customer: LexwareBauakteCustomer | null; vouchers: LexwareVoucher[]; syncError: string | null;
	/** Verknüpfter Lexware-Kontakt des Kunden (aus dem zuletzt abgeglichenen Stand); fehlt ohne Verknüpfung. */
	contact?: LexwareBauakteContact | null;
	/** Summen der zugeordneten Belege als Textzeile. */
	summary?: string | null;
	/** Recht lexware.open: Belege als PDF öffnen (fehlt bei älteren Servern; dann entscheidet der Server beim Öffnen). */
	canOpen?: boolean;
}
export interface LexwareBauakteContact {
	lexwareContactId: string; name: string | null; number: string | null; url: string; street: string | null; postalCode: string | null; city: string | null;
	email: string | null; differingFields: string[]; sync: LexwareSyncState;
}
/** Beleg aus der Belegliste von Lexware Office (Kunde, Zuordnungsdialog). */
export interface LexwareVoucherItem {
	lexwareId: string; type: VoucherType | string; number: string | null; voucherDate: string | null; dueDate: string | null; grossAmount: number | null;
	currency: string; status: VoucherStatus | string; contactName: string | null; url: string; assignedBauakteId: string | null; assignedBauakte: string | null;
	suggested: boolean;
	/** Kurzer Grund des Vorschlags, z. B. „Adresse stimmt überein“ (ältere Server: fehlt). */
	suggestionReason?: string | null;
	score?: number;
}
export interface CustomerVouchers { linked: boolean; vouchers: LexwareVoucherItem[]; loadedAt: string | null }
export interface BauakteVoucherCandidates { customerLinked: boolean; vouchers: LexwareVoucherItem[] }

/** Belegvorschlag: Beleg eines Kunden mit offener Bauakte, dessen Zuordnung nicht sicher ist. */
export interface VoucherSuggestion {
	lexwareId: string; type: VoucherType | string; number: string | null; voucherDate: string | null; grossAmount: number | null; currency: string; status: string;
	url: string; customerId: string; customerName: string; suggestedBauakteId: string | null; reason: string | null;
	bauakten: { id: string; number: string | null; title: string; city: string | null }[]; dismissedAt: string | null;
}

export interface SuggestionRow extends VoucherSuggestion {
	titleText: string; dateText: string; grossText: string; statusText: string; statusState: string; customerUrl: string;
	/** Gewählte Bauakte; leer, wenn der Benutzer noch wählen muss. */
	choice: string;
	options: { key: string; text: string }[];
}

export function suggestionRow(s: VoucherSuggestion): SuggestionRow {
	const status = voucherStatus(s.status, s.type);
	const options = s.bauakten.map((b) => ({ key: b.id, text: [[b.number, b.title].filter(Boolean).join(" "), b.city].filter(Boolean).join(", ") }));
	return {
		...s, titleText: voucherTitle(s), dateText: s.voucherDate ? date(s.voucherDate) : "", grossText: euro(s.grossAmount, s.currency), statusText: status.text, statusState: status.state,
		customerUrl: `/kunden/${s.customerId}`, choice: s.suggestedBauakteId ?? "",
		options: s.suggestedBauakteId ? options : [{ key: "", text: "Bauakte wählen" }, ...options],
	};
}

/** Suche in Belegnummer, Kunde und Bauakten. */
export function filterSuggestions(rows: SuggestionRow[], search: string): SuggestionRow[] {
	const q = search.trim().toLowerCase();
	return q ? rows.filter((r) => [r.titleText, r.customerName, ...r.options.map((o) => o.text)].some((v) => v.toLowerCase().includes(q))) : rows;
}

type State = "None" | "Success" | "Warning" | "Error" | "Information";

const voucherTypes: Record<string, string> = {
	invoice: "Rechnung", quotation: "Angebot", creditnote: "Gutschrift", orderconfirmation: "Auftragsbestätigung", deliverynote: "Lieferschein",
};

/** Belege mit Zahlungsbedeutung (offen, überfällig, bezahlt): nur Rechnung und Gutschrift. */
export const payableVoucher = (type: string | null | undefined) => type === "invoice" || type === "creditnote";

/** Belegart als Text. */
export function voucherTypeText(type: string | null | undefined): string {
	return voucherTypes[type ?? ""] ?? "Beleg";
}

/**
 * Status eines Belegs als Text und Farbe je Belegart. Rechnung und Gutschrift: Entwurf, Offen, Überfällig, Bezahlt,
 * Storniert. Angebot: Entwurf, Offen (noch nicht angenommen), Angenommen, Abgelehnt. Auftragsbestätigung und Lieferschein
 * haben keine Zahlungsbedeutung: festgeschrieben heißt „Erstellt“, nie „Offen“. Unbekannte Werte neutral.
 */
export function voucherStatus(status: string | null | undefined, type?: string | null): { text: string; state: State; icon: string } {
	if ((type === "orderconfirmation" || type === "deliverynote") && (status === "open" || status === "overdue" || status === "paid" || status === "paidoff")) {
		return { text: "Erstellt", state: "None", icon: "sap-icon://document" };
	}
	switch (status) {
		case "draft": return { text: "Entwurf", state: "None", icon: "sap-icon://edit" };
		case "open": return { text: "Offen", state: "Information", icon: "sap-icon://pending" };
		case "overdue": return { text: "Überfällig", state: "Error", icon: "sap-icon://alert" };
		case "paid": case "paidoff": return { text: "Bezahlt", state: "Success", icon: "sap-icon://sys-enter-2" };
		case "accepted": return { text: "Angenommen", state: "Success", icon: "sap-icon://accept" };
		case "rejected": return { text: "Abgelehnt", state: "Error", icon: "sap-icon://decline" };
		case "voided": return { text: "Storniert", state: "Warning", icon: "sap-icon://cancel" };
		default: return { text: "Unbekannt", state: "None", icon: "sap-icon://question-mark" };
	}
}

/** Zweites Datum eines Belegs: bei Rechnungen die Fälligkeit, bei Angeboten „gültig bis“. */
export function dueLabel(type: string | null | undefined): string {
	return type === "quotation" ? "gültig bis" : "fällig";
}

/** Betrag in Euro (deutsche Schreibweise); leer, wenn Lexware noch keinen Betrag kennt. */
export function euro(value: number | null | undefined, currency = "EUR"): string {
	if (value === null || value === undefined || Number.isNaN(value)) return "";
	return value.toLocaleString("de-DE", { style: "currency", currency: currency || "EUR" });
}

/** Belegnummer; Entwürfe haben in Lexware noch keine. */
export function voucherNumber(v: { number: string | null; status: string }): string {
	return v.number || (v.status === "draft" ? "wird automatisch vergeben" : "ohne Nummer");
}

/**
 * Summen einer Belegliste als dezenter Text: Rechnungen offen, davon überfällig, bezahlt; Angebote nach Stand. Entwürfe und
 * stornierte Belege zählen nicht in die Beträge.
 */
export function voucherSummary(vouchers: { type: string; status: string; grossAmount: number | null }[]): string {
	const of = (type: string, statuses: string[]) => vouchers.filter((v) => v.type === type && statuses.includes(v.status));
	const sum = (list: { grossAmount: number | null }[]) => list.reduce((total, v) => total + (v.grossAmount ?? 0), 0);
	const parts: string[] = [];
	const invoices = vouchers.filter((v) => v.type === "invoice");
	if (invoices.length > 0) {
		const open = of("invoice", ["open", "overdue"]);
		const overdue = of("invoice", ["overdue"]);
		const paid = of("invoice", ["paid", "paidoff"]);
		const drafts = of("invoice", ["draft"]);
		const details = [
			open.length > 0 ? `offen ${euro(sum(open))}` : "", overdue.length > 0 ? `davon überfällig ${euro(sum(overdue))}` : "",
			paid.length > 0 ? `bezahlt ${euro(sum(paid))}` : "", drafts.length > 0 ? `${drafts.length} im Entwurf` : "",
		].filter(Boolean);
		parts.push(`${invoices.length} ${invoices.length === 1 ? "Rechnung" : "Rechnungen"}${details.length ? `: ${details.join(", ")}` : ""}`);
	}
	const quotations = vouchers.filter((v) => v.type === "quotation");
	if (quotations.length > 0) {
		const details = [
			of("quotation", ["open"]).length > 0 ? `${of("quotation", ["open"]).length} offen` : "",
			of("quotation", ["accepted"]).length > 0 ? `angenommen ${euro(sum(of("quotation", ["accepted"])))}` : "",
			of("quotation", ["rejected"]).length > 0 ? `${of("quotation", ["rejected"]).length} abgelehnt` : "",
		].filter(Boolean);
		parts.push(`${quotations.length} ${quotations.length === 1 ? "Angebot" : "Angebote"}${details.length ? `: ${details.join(", ")}` : ""}`);
	}
	const others = vouchers.length - invoices.length - quotations.length;
	if (others > 0) parts.push(`${others} ${others === 1 ? "weiterer Beleg" : "weitere Belege"}`);
	return parts.join(". ");
}

/** Hinweis im Zuordnungsdialog: schon einer Bauakte zugeordnet (dieser oder einer anderen). */
export function assignedText(item: Pick<LexwareVoucherItem, "assignedBauakteId" | "assignedBauakte">, bauakteId: string): string {
	if (!item.assignedBauakteId) return "";
	return item.assignedBauakteId === bauakteId ? "Dieser Bauakte bereits zugeordnet" : `Zugeordnet: Bauakte ${item.assignedBauakte ?? ""}`.trim();
}

/** Fehlertext einer fehlgeschlagenen Abfrage für die Anzeige in einer Tabelle. */
export function problemText(error: unknown): string {
	const problem = (error as { problem?: { detail?: string; title?: string } } | null)?.problem;
	return problem?.detail ?? problem?.title ?? (error instanceof Error ? error.message : "Die Belege konnten nicht geladen werden.");
}

/** Anschrift in einer Zeile. */
export function placeText(c: { street?: string | null; postalCode?: string | null; city?: string | null }): string {
	return [c.street, [c.postalCode, c.city].filter(Boolean).join(" ")].filter(Boolean).join(", ");
}

/** Übereinstimmung als Text und Farbe: eindeutiges Merkmal, wahrscheinlich, möglich; ohne Gründe nur Suchtreffer. */
export function matchLabel(match: Match): { text: string; state: State } {
	if (match.reasons.length === 0) return { text: "Suchtreffer", state: "None" };
	const reasons = match.reasons.join(", ");
	if (match.strong) return { text: reasons, state: "Error" };
	return { text: reasons, state: match.score >= 70 ? "Warning" : "Information" };
}

const origins: Record<LexwareLinkOrigin, string> = {
	linked: "verknüpft", createdInLexware: "aus EstrichONE in Lexware Office angelegt", importedFromLexware: "aus Lexware Office übernommen",
};

export const SYNC_LABEL = "Mit Lexware Office abgleichen";
export const SYNC_HELP = "Aus: Der Kunde bleibt nur in EstrichONE und wird weder mit Lexware Office verknüpft noch dort angelegt.";

/** Schalter im Kunden-Formular nur mit eingeschaltetem Modul und dem Recht, Lexware Office zu sehen. */
export function syncFieldVisible(modules: Record<string, boolean | undefined>, permissions?: Record<string, boolean | undefined>): boolean {
	return modules.lexware === true && (permissions === undefined || permissions["invoices.read"] === true);
}

/** Vorbelegung des Schalters: beim Bearbeiten der Stand des Kunden, beim Anlegen die Vorgabe aus den Einstellungen. */
export function syncInitial(contact: { lexwareSync?: boolean } | null, status: Pick<LexwareStatus, "syncDefault"> | null | undefined): boolean {
	return contact ? contact.lexwareSync === true : status?.syncDefault === true;
}

/** Stand des Abgleichs in der Kundenansicht. */
export function syncStateText(syncEnabled: boolean, link: LexwareContactLink | null): { text: string; state: State; hint: string } {
	if (syncEnabled) return { text: "Abgleich eingeschaltet", state: link ? "Success" : "Information", hint: "" };
	return link
		? { text: "Abgleich ausgeschaltet", state: "Warning",
			hint: "Der Abgleich ist ausgeschaltet, die Verknüpfung besteht aber noch. Der Kontakt und seine Rechnungen liegen weiter in Lexware Office. Lösen Sie die Verknüpfung, wenn der Kunde ganz in EstrichONE bleiben soll." }
		: { text: "Nur in EstrichONE", state: "None", hint: "Dieser Kunde bleibt nur in EstrichONE. Schalten Sie den Abgleich ein, um ihn mit Lexware Office zu verknüpfen." };
}

/** Kurztext zur Verknüpfung eines Kunden. */
export function linkText(link: LexwareContactLink | null): string {
	if (!link) return "Nicht mit Lexware Office verknüpft";
	return [link.name ?? "Lexware-Kontakt", link.number ? `Kundennummer ${link.number}` : "", origins[link.origin] ?? ""].filter(Boolean).join(", ");
}

/** Frage vor dem bewussten Neuanlegen trotz möglicher Dubletten. */
export function createAnywayQuestion(name: string, count: number, target: "lexware" | "estrichOne"): string {
	const where = target === "lexware" ? "in Lexware Office" : "in EstrichONE";
	return `Die Prüfung hat ${count === 1 ? "einen möglichen doppelten Eintrag" : `${count} mögliche doppelte Einträge`} ${where} gefunden. `
		+ `Möchten Sie „${name}“ trotzdem neu anlegen? Doppelte Einträge lassen sich später nur von Hand zusammenführen.`;
}

/** Zähler der Abgleichübersicht als Kacheln. */
export function reconciliationFigures(r: LexwareReconciliation | null): { key: string; label: string; value: string; state: State; hint: string }[] {
	if (!r) return [];
	return [
		{ key: "linked", label: "Verknüpft", value: String(r.linked), state: "Success", hint: "Kunde und Lexware-Kontakt gehören zusammen" },
		{ key: "deviations", label: "Abweichungen", value: String(r.deviations ?? 0), state: (r.deviations ?? 0) > 0 ? "Warning" : "None",
			hint: r.changeSync === "off" ? "Änderungsabgleich ausgeschaltet" : "Unterschiedliche Angaben, Sie entscheiden" },
		{ key: "suggestions", label: "Mögliche Dubletten", value: String(r.possibleDuplicates), state: r.possibleDuplicates > 0 ? "Warning" : "None",
			hint: r.uniqueMatches > 0 ? `${r.uniqueMatches} davon eindeutig` : "Vor dem Anlegen prüfen" },
		{ key: "onlyEstrichOne", label: "Nur in EstrichONE", value: String(r.onlyEstrichOne), state: "None", hint: "Abgleich an, noch kein Kontakt in Lexware Office" },
		{ key: "excluded", label: "Nur in EstrichONE (bewusst)", value: String(r.excluded ?? 0), state: "None", hint: "Abgleich für diese Kunden ausgeschaltet" },
		{ key: "onlyLexware", label: "Nur in Lexware", value: String(r.onlyLexware), state: "None", hint: "Noch kein Kunde in EstrichONE" },
	];
}

/** Eindeutige Treffer für die Massenaktion „Eindeutige Treffer verknüpfen“. */
export function uniquePairs(r: LexwareReconciliation | null): { contactId: string; lexwareContactId: string }[] {
	return (r?.suggestions ?? []).filter((s) => s.unique).map((s) => ({ contactId: s.customer.id, lexwareContactId: s.lexware.id }));
}

/** Ergebnis des letzten Verbindungstests als Text. */
export function lastTestText(s: Pick<LexwareSettings, "lastTestAt" | "lastTestOk" | "lastTestError" | "organizationName">, at: (iso: string) => string): string {
	if (!s.lastTestAt) return "";
	if (s.lastTestOk) return `Letzter Verbindungstest am ${at(s.lastTestAt)} erfolgreich${s.organizationName ? `: ${s.organizationName}` : "."}`;
	return `Letzter Verbindungstest am ${at(s.lastTestAt)} fehlgeschlagen: ${s.lastTestError ?? "ohne Angabe"}`;
}

/** Abschnitte in Kunde und Bauakte nur mit eingeschaltetem Modul und Leserecht. */
export function lexwareVisible(modules: Record<string, boolean | undefined>, permissions: Record<string, boolean | undefined>): boolean {
	return modules.lexware === true && permissions["invoices.read"] === true;
}

// ---------- Änderungsabgleich verknüpfter Kunden ----------

/** Richtungen des Änderungsabgleichs für die Auswahl in den Einstellungen. */
export type CustomerSync = "off" | "interval" | "immediate";

/** Stand des Kundenabgleichs (GET settings/integrations/lexware/customer-sync). */
export interface LexwareCustomerSyncStatus {
	mode: CustomerSync;
	importNewContacts: boolean;
	running: boolean;
	lastAt: string | null;
	lastResult: string | null;
	lastError: string | null;
	contactsAt: string | null;
	contactsCount: number;
	nextAt: string | null;
}

export const customerSyncOptions: { key: CustomerSync; text: string }[] = [
	{ key: "immediate", text: "Sofort bei Änderungen" },
	{ key: "interval", text: "Alle 2 Stunden" },
	{ key: "off", text: "Aus" },
];

/** Erläuterung zur gewählten Grundeinstellung des Kundenabgleichs. */
export function customerSyncHelp(mode: CustomerSync | string | null | undefined): string {
	switch (mode) {
		case "interval": return "Alle 2 Stunden gleicht EstrichONE die Kunden im Hintergrund mit Lexware Office ab. Änderungen aus EstrichONE gehen beim nächsten Lauf nach Lexware Office.";
		case "off": return "EstrichONE gleicht Kunden nicht von selbst ab. Mit „Jetzt abgleichen“ starten Sie einen Abgleich von Hand. Listen und Suche fragen Lexware Office dann wieder direkt.";
		default: return "Angelegte und geänderte Kunden gehen sofort nach Lexware Office. Änderungen aus Lexware Office holt EstrichONE spätestens alle 15 Minuten.";
	}
}

/** „Letzter Abgleich …“ mit Ergebnis, Fehler oder laufendem Abgleich. */
export function customerSyncStand(status: LexwareCustomerSyncStatus | null | undefined, at: (iso: string) => string): { text: string; state: State } {
	if (!status) return { text: "", state: "None" };
	if (status.running) return { text: "Der Kundenabgleich läuft gerade.", state: "Information" };
	if (!status.lastAt) {
		return { text: status.mode === "off" ? "Noch kein Kundenabgleich." : "Der erste Kundenabgleich läuft in Kürze im Hintergrund.", state: "None" };
	}
	if (status.lastError) {
		return { text: `Letzter Abgleich ${at(status.lastAt)} fehlgeschlagen: ${status.lastError} Der nächste Lauf versucht es erneut.`, state: "Error" };
	}
	return { text: `Letzter Abgleich ${at(status.lastAt)}${status.lastResult ? `: ${status.lastResult}` : ""}`, state: "Success" };
}

/** Nächster geplanter Lauf und Stand der lokalen Kontaktliste. */
export type ConflictRule = "lexware" | "decide";

/** Nächtlicher Kundenabgleich (Uhrzeit „HH:mm“, Europe/Berlin). */
export interface LexwareNightlyStatus {
	enabled: boolean;
	at: string;
	lastAt: string | null;
	lastResult: string | null;
	lastError: string | null;
	nextAt: string | null;
}

export const conflictRuleOptions: { key: ConflictRule; text: string }[] = [
	{ key: "lexware", text: "Lexware Office hat Vorrang" },
	{ key: "decide", text: "Abweichung zur Entscheidung anzeigen" },
];

/** Erklärung der Konfliktregel. */
export function conflictRuleHelp(rule: ConflictRule | undefined): string {
	return rule === "decide"
		? "Ändern beide Seiten dasselbe Feld unterschiedlich, überschreibt EstrichONE nichts. Der Unterschied steht im Kundenabgleich unter „Abweichungen“ zur Entscheidung."
		: "Ändern beide Seiten dasselbe Feld unterschiedlich, gilt der Wert aus Lexware Office und wird in EstrichONE übernommen.";
}

/** Uhrzeit „HH:mm“ (00:00 bis 23:59). */
export function validNightlyAt(value: string | null | undefined): boolean {
	return /^([01]?\d|2[0-3]):[0-5]\d$/.test(String(value ?? "").trim());
}

/** Stand des nächtlichen Abgleichs als Satz. */
export function nightlyStand(n: LexwareNightlyStatus | null | undefined, at: (iso: string) => string): { text: string; state: "None" | "Error" } {
	if (!n) return { text: "", state: "None" };
	if (n.lastError) return { text: `Letzter nächtlicher Abgleich fehlgeschlagen: ${n.lastError}`, state: "Error" };
	const parts: string[] = [];
	if (n.lastAt) parts.push(`Letzter nächtlicher Abgleich ${at(n.lastAt)}${n.lastResult ? `: ${n.lastResult}` : ""}`);
	if (n.enabled && n.nextAt) parts.push(`Nächster Lauf ${at(n.nextAt)}`);
	return { text: parts.join(". "), state: "None" };
}

/** Warnung der Sicherheitsgrenze und Hinweis auf erhaltene Kunden für die Einstellungen. */
export function deletionStand(d: LexwareDeletionGuard | null | undefined, at: (iso: string) => string): { text: string; state: "None" | "Warning" } {
	if (!d) return { text: "", state: "None" };
	if (d.blockedAt) return { text: `Löschungen angehalten am ${at(d.blockedAt)}: ${d.blocked ?? ""}`.trim(), state: "Warning" };
	if (d.kept > 0) {
		return { text: `${d.kept === 1 ? "1 Kunde ist" : `${d.kept} Kunden sind`} in Lexware gelöscht, bleiben wegen Bauakten aber erhalten. `
			+ "Sie stehen im Reiter „Kundenabgleich“ bei den Abweichungen zur Entscheidung.", state: "Warning" };
	}
	return { text: "", state: "None" };
}

export function customerSyncNext(status: LexwareCustomerSyncStatus | null | undefined, at: (iso: string) => string): string {
	if (!status) return "";
	const parts: string[] = [];
	if (status.nextAt && status.mode !== "off") parts.push(`Nächster vollständiger Abgleich: ${at(status.nextAt)}`);
	if (status.contactsAt) parts.push(`Lokale Kontaktliste: ${status.contactsCount} ${status.contactsCount === 1 ? "Kontakt" : "Kontakte"}, Stand ${at(status.contactsAt)}`);
	return parts.join(". ");
}

// ---------- Materialabgleich (Materialstamm mit Waren in Lexware Office) ----------

/** Stand des Materialabgleichs (GET settings/integrations/lexware/material-sync). */
export interface LexwareMaterialSyncStatus {
	mode: CustomerSync;
	createInLexware: boolean;
	running: boolean;
	lastAt: string | null;
	lastResult: string | null;
	lastError: string | null;
	articlesAt: string | null;
	articlesCount: number;
	linked: number;
	withDeviations: number;
	nextAt: string | null;
}

/** Erläuterung zur gewählten Grundeinstellung des Materialabgleichs. */
export function materialSyncHelp(mode: CustomerSync | string | null | undefined): string {
	switch (mode) {
		case "interval": return "Alle 2 Stunden gleicht EstrichONE verknüpfte Materialien im Hintergrund mit den Waren in Lexware Office ab.";
		case "immediate": return "Geänderte Materialien gehen sofort nach Lexware Office. Änderungen aus Lexware Office holt EstrichONE spätestens alle 15 Minuten.";
		default: return "EstrichONE gleicht Materialien nicht von selbst ab. Mit „Jetzt abgleichen“ starten Sie einen Abgleich von Hand.";
	}
}

/** „Letzter Abgleich …“ des Materialabgleichs. */
export function materialSyncStand(status: LexwareMaterialSyncStatus | null | undefined, at: (iso: string) => string): { text: string; state: State } {
	if (!status) return { text: "", state: "None" };
	if (status.running) return { text: "Der Materialabgleich läuft gerade.", state: "Information" };
	if (!status.lastAt) {
		return { text: status.mode === "off" ? "Noch kein Materialabgleich." : "Der erste Materialabgleich läuft in Kürze im Hintergrund.", state: "None" };
	}
	if (status.lastError) {
		return { text: `Letzter Abgleich ${at(status.lastAt)} fehlgeschlagen: ${status.lastError} Der nächste Lauf versucht es erneut.`, state: "Error" };
	}
	return { text: `Letzter Abgleich ${at(status.lastAt)}${status.lastResult ? `: ${status.lastResult}` : ""}`, state: status.withDeviations > 0 ? "Warning" : "Success" };
}

/** Verknüpfte Materialien, nächster Lauf und Stand der lokalen Artikelliste. */
export function materialSyncNext(status: LexwareMaterialSyncStatus | null | undefined, at: (iso: string) => string): string {
	if (!status) return "";
	const parts: string[] = [`${status.linked} ${status.linked === 1 ? "Material" : "Materialien"} verknüpft`
		+ (status.withDeviations > 0 ? `, ${status.withDeviations} mit Abweichungen` : "")];
	if (status.nextAt && status.mode !== "off") parts.push(`Nächster vollständiger Abgleich: ${at(status.nextAt)}`);
	if (status.articlesAt) parts.push(`Lokale Artikelliste: ${status.articlesCount} Artikel, Stand ${at(status.articlesAt)}`);
	return parts.join(". ");
}

/** Artikel aus Lexware Office in der Vorschau „Material aus Lexware übernehmen“. */
export interface LexwareMaterialArticle {
	id: string; title: string; description: string | null; articleNumber: string | null; unit: string | null;
	netPrice: number | null; taxRate: number | null; url: string;
}

export interface LexwareMaterialMatch { materialId: string; name: string; number: string | null; unit: string; linked: boolean; reasons: string[] }

export interface LexwareMaterialPreviewItem { article: LexwareMaterialArticle; state: "new" | "duplicate" | "linked"; match: LexwareMaterialMatch | null }

export interface LexwareMaterialPreview {
	loadedAt: string; total: number; new: number; linked: number; duplicates: number; services: number; items: LexwareMaterialPreviewItem[];
}

export interface LexwareMaterialImportResult { created: number; linked: number; skipped: number; issues: { lexwareArticleId: string; name: string; reason: string }[] }

/** Abgleichstand eines Materials. */
export interface LexwareMaterialState {
	materialId: string; state: "none" | "synced" | "deviations" | "missing" | "archived" | "error"; lexwareArticleId: string | null; url: string | null;
	syncedAt: string | null; deviations: { field: string; label: string; estrichOne: string | null; lexware: string | null }[]; error: string | null; origin: string | null;
}

/** Anzeige des Abgleichstands am Material. */
export function materialStateText(s: LexwareMaterialState | null | undefined): { text: string; state: State } {
	switch (s?.state) {
		case "synced": return { text: "Mit Lexware Office abgeglichen", state: "Success" };
		case "deviations": return { text: `${s.deviations.length === 1 ? "Eine Abweichung" : `${s.deviations.length} Abweichungen`} zu Lexware Office`, state: "Warning" };
		case "missing": return { text: "Der Artikel ist in Lexware Office nicht mehr vorhanden. In EstrichONE bleibt alles erhalten.", state: "Error" };
		case "archived": return { text: "Der Artikel ist in Lexware Office archiviert und wird nicht mehr abgeglichen.", state: "Warning" };
		case "error": return { text: `Abgleich fehlgeschlagen: ${s.error ?? "unbekannter Fehler"} Der nächste Lauf versucht es erneut.`, state: "Error" };
		default: return { text: "Nicht mit Lexware Office verknüpft", state: "None" };
	}
}

/** Wert einer Abweichung am Material: Preis als Betrag, Steuersatz in Prozent, sonst Text. */
export function materialDeviationValue(field: string, value: string | null | undefined): string {
	if (!value?.trim()) return "leer";
	const n = Number(value);
	if (field === "netPrice" && Number.isFinite(n)) return euro(n);
	if (field === "taxRate" && Number.isFinite(n)) return `${n.toLocaleString("de-DE")} %`;
	return value;
}

/** Zeilen der Übernahme: „Alle übernehmen“ nimmt nur neue Waren; mögliche Dubletten bleiben zur Entscheidung stehen. */
export function materialImportItems(rows: { state: string; selected?: boolean; article: { id: string }; action?: string; match?: { materialId: string } | null }[],
	all: boolean): { lexwareArticleId: string; action: string; materialId?: string }[] {
	return rows.filter((r) => r.state !== "linked" && (all ? r.state === "new" : r.selected === true)).map((r) => {
		if (r.state === "duplicate" && r.action === "link" && r.match) return { lexwareArticleId: r.article.id, action: "link", materialId: r.match.materialId };
		return { lexwareArticleId: r.article.id, action: r.state === "duplicate" && r.action === "createAnyway" ? "createAnyway" : "create" };
	});
}

/** Zeile der Vorschau im Dialog „Material aus Lexware übernehmen“. */
export interface MaterialImportRow {
	id: string; article: LexwareMaterialArticle; state: "new" | "duplicate" | "linked"; selected: boolean; selectable: boolean;
	action: "create" | "createAnyway" | "link"; match: LexwareMaterialMatch | null; matchText: string; reasons: string; stateText: string; stateState: State;
	priceText: string; numberText: string;
}

/** Vorschau in Zeilen: neue Waren vorausgewählt, Dubletten mit Vorschlag „verknüpfen“ (wenn der Treffer frei ist). */
export function materialPreviewRows(preview: LexwareMaterialPreview): MaterialImportRow[] {
	return preview.items.map((i) => ({
		id: i.article.id, article: i.article, state: i.state, selected: i.state === "new", selectable: i.state !== "linked",
		action: i.state === "duplicate" ? (i.match && !i.match.linked ? "link" : "createAnyway") : "create",
		match: i.match, matchText: i.match ? [i.match.number, i.match.name].filter(Boolean).join(" ") : "", reasons: i.match?.reasons.join(", ") ?? "",
		stateText: i.state === "new" ? "Neu" : i.state === "linked" ? "Bereits verknüpft" : "Mögliche Dublette",
		stateState: i.state === "new" ? "Information" : i.state === "linked" ? "Success" : "Warning",
		priceText: [i.article.netPrice == null ? "" : euro(i.article.netPrice), i.article.unit ? `je ${i.article.unit}` : ""].filter(Boolean).join(" "),
		numberText: i.article.articleNumber ? `Artikelnummer ${i.article.articleNumber}` : "",
	}));
}

/** Filter der Vorschau. */
export function filterMaterialRows(rows: MaterialImportRow[], filter: "open" | "new" | "duplicate" | "linked", query: string): MaterialImportRow[] {
	const q = query.trim().toLowerCase();
	return rows.filter((r) => (filter === "open" ? r.state !== "linked" : r.state === filter)
		&& (!q || [r.article.title, r.article.articleNumber, r.article.description, r.matchText].some((v) => v?.toLowerCase().includes(q))));
}

/** Kurzfassung der Vorschau. */
export function materialPreviewSummary(p: LexwareMaterialPreview): string {
	const parts = [`${p.total} ${p.total === 1 ? "Ware" : "Waren"} in Lexware Office`, `${p.new} neu`, `${p.duplicates} ${p.duplicates === 1 ? "mögliche Dublette" : "mögliche Dubletten"}`,
		`${p.linked} bereits verknüpft`];
	const text = parts.join(", ") + ".";
	return p.services > 0 ? `${text} ${p.services} ${p.services === 1 ? "Leistung wird" : "Leistungen werden"} nicht angeboten; Leistungen pflegen Sie unter „Artikel und Leistungen“.` : text;
}

/** Ergebnis der Übernahme als Satz. */
export function materialImportText(r: LexwareMaterialImportResult): string {
	const parts = [`${r.created} ${r.created === 1 ? "Material" : "Materialien"} angelegt`];
	if (r.linked > 0) parts.push(`${r.linked} verknüpft`);
	if (r.skipped > 0) parts.push(`${r.skipped} übersprungen`);
	return parts.join(", ");
}

export const changeSyncOptions: { key: ChangeSync; text: string }[] = [
	{ key: "both", text: "Beide Richtungen" },
	{ key: "toLexware", text: "Nur von EstrichONE nach Lexware Office" },
	{ key: "fromLexware", text: "Nur von Lexware Office nach EstrichONE" },
	{ key: "off", text: "Aus" },
];

/** Erläuterung zur gewählten Richtung. */
export function changeSyncHelp(direction: ChangeSync | string | null | undefined): string {
	switch (direction) {
		case "toLexware": return "Änderungen an verknüpften Kunden in EstrichONE gehen nach Lexware Office. Änderungen aus Lexware Office erscheinen als Abweichung und werden nicht von selbst übernommen.";
		case "fromLexware": return "Änderungen am Kontakt in Lexware Office kommen nach EstrichONE. Änderungen aus EstrichONE erscheinen als Abweichung und werden nicht von selbst übertragen.";
		case "off": return "Spätere Änderungen werden nicht abgeglichen. Verknüpfungen und Belege bleiben unverändert sichtbar.";
		default: return "Ändert nur eine Seite ein Feld, wird die Änderung auf der anderen Seite übernommen. Ändern beide Seiten dasselbe Feld unterschiedlich, entscheiden Sie im Kundenabgleich.";
	}
}

/** Stand des letzten vollständigen Änderungsabgleichs für die Einstellungen. */
export function changeSyncStand(s: Pick<LexwareSettings, "changeSync" | "lastChangeSyncAt" | "lastChangeSyncError">, at: (iso: string) => string): { text: string; state: State } {
	if (s.changeSync === "off") return { text: "", state: "None" };
	if (s.lastChangeSyncError) return { text: `Der letzte Änderungsabgleich ist fehlgeschlagen: ${s.lastChangeSyncError}`, state: "Error" };
	return s.lastChangeSyncAt ? { text: `Letzter vollständiger Änderungsabgleich: ${at(s.lastChangeSyncAt)}`, state: "None" }
		: { text: "Der erste Änderungsabgleich läuft in Kürze im Hintergrund.", state: "None" };
}

/** Stand des Änderungsabgleichs als Text und Farbe (Kunde, Abgleichübersicht). */
export function changeSyncState(sync: LexwareSyncState | null | undefined, at: (iso: string) => string): { text: string; state: State; icon: string; hint: string } {
	if (!sync) return { text: "", state: "None", icon: "", hint: "" };
	const last = sync.syncedAt ? `Letzter Abgleich: ${at(sync.syncedAt)}` : "Noch nicht abgeglichen";
	const count = sync.deviations.length;
	switch (sync.state) {
		case "synced": return { text: "Abgeglichen", state: "Success", icon: "sap-icon://sys-enter-2", hint: last };
		case "deviations": return { text: count === 1 ? "1 Abweichung offen" : `${count} Abweichungen offen`, state: "Warning", icon: "sap-icon://alert",
			hint: `${last}. Beide Seiten haben unterschiedliche Angaben. Es wurde nichts überschrieben.` };
		case "pending": return { text: "Abgleich steht aus", state: "Information", icon: "sap-icon://pending", hint: `${last}. Der Abgleich läuft in Kürze im Hintergrund.` };
		case "error": return { text: "Abgleich fehlgeschlagen", state: "Error", icon: "sap-icon://error", hint: `${last}. ${sync.error ?? ""}`.trim() };
		case "missing": return { text: "In Lexware gelöscht", state: "Error", icon: "sap-icon://alert",
			hint: "Der verknüpfte Kontakt wurde in Lexware Office gelöscht. Kunden ohne Bauakte löscht EstrichONE beim nächsten Abgleich ebenfalls; "
				+ "mit Bauakten bleibt der Kunde erhalten. Lösen Sie dann die Verknüpfung oder archivieren Sie den Kunden." };
		case "archived": return { text: "In Lexware archiviert", state: "Warning", icon: "sap-icon://alert",
			hint: "Der verknüpfte Kontakt ist in Lexware Office archiviert. Kunden ohne Bauakte löscht EstrichONE beim nächsten Abgleich; "
				+ "mit Bauakten bleibt der Kunde erhalten. Lösen Sie dann die Verknüpfung oder archivieren Sie den Kunden." };
		case "paused": return { text: "Abgleich ruht", state: "None", icon: "", hint: "Archivierte Kunden werden nicht abgeglichen. Der Kontakt in Lexware Office bleibt unverändert." };
		case "off": return { text: "Änderungsabgleich ausgeschaltet", state: "None", icon: "", hint: "Der Änderungsabgleich ist in den Einstellungen von Lexware Office ausgeschaltet." };
		default: return { text: "", state: "None", icon: "", hint: "" };
	}
}

/** Wert einer Abweichung für die Anzeige. */
export function deviationValue(value: string | null | undefined): string {
	return value?.trim() ? value : "(leer)";
}

/** Abweichungen in einer Zeile, z. B. „Straße: Altweg 1 / Neuweg 2“. */
export function deviationSummary(fields: LexwareDeviationField[]): string {
	return fields.map((f) => `${f.label}: ${deviationValue(f.estrichOne)} / ${deviationValue(f.lexware)}`).join("; ");
}

/** Auswahl im Dialog als Anfrage: nur entschiedene Felder; ohne Entscheidung nichts. */
export function resolveRequest(choices: Record<string, DeviationSource | "open" | "" | undefined>): { fields: Record<string, DeviationSource> } | null {
	const fields = Object.fromEntries(Object.entries(choices).filter(([, source]) => source === "estrichOne" || source === "lexware")) as Record<string, DeviationSource>;
	return Object.keys(fields).length > 0 ? { fields } : null;
}

// ---------- Beleg als PDF ----------

/** Für Entwürfe stellt Lexware Office kein PDF bereit. */
export function pdfAvailable(voucher: { status: string }): boolean {
	return voucher.status !== "draft";
}

export const PDF_DRAFT_HINT = "Für Entwürfe stellt Lexware Office kein PDF bereit.";

/** Adresse des Beleg-PDFs: am Kunden über die Lexware-ID, an der Bauakte über die Zuordnung. */
export function voucherPdfPath(owner: { customerId: string; lexwareId: string } | { bauakteId: string; linkId: string }): string {
	return "customerId" in owner
		? `lexware/customers/${owner.customerId}/vouchers/${encodeURIComponent(owner.lexwareId)}/document`
		: `bauakten/${owner.bauakteId}/lexware/vouchers/${owner.linkId}/document`;
}

/** PDF eines Eingangsbelegs aus Lexware Office (Recht „Eingangsbelege sehen“, unabhängig vom Hochladen und vom Verkauf). */
export function purchasePdfPath(lexwareId: string, type: string): string {
	return `purchases/vouchers/${encodeURIComponent(lexwareId)}/document${type === "purchasecreditnote" ? "?type=purchasecreditnote" : ""}`;
}

/** Titel der PDF-Anzeige, z. B. „Rechnung RE1042“. */
export function voucherTitle(v: { type: string; number: string | null }): string {
	return v.number ? `${voucherTypeText(v.type)} ${v.number}` : voucherTypeText(v.type);
}

// ---------- Lexware Office in der Übersicht der Bauakte ----------

export interface BauakteLexwareBlock {
	/** Block zeigen: Kunde verknüpft. */
	linked: boolean;
	/** Dezenter Hinweis statt Block: Kunde vorhanden, nicht verknüpft, Nutzer darf verknüpfen. */
	unlinkedHint: boolean;
	customerId: string;
	name: string; number: string; address: string; addressDiffers: boolean; email: string; emailDiffers: boolean; nameDiffers: boolean;
	stateText: string; stateState: State; stateHint: string; summary: string; url: string;
}

const DIFFERS = "weicht von EstrichONE ab";
export const differsText = (differs: boolean) => (differs ? DIFFERS : "");

/** Kompakter Block „Lexware Office“ in der Übersicht der Bauakte (nur Anzeige, ohne Aufruf bei Lexware Office). */
export function bauakteLexwareBlock(data: BauakteLexware | null, at: (iso: string) => string): BauakteLexwareBlock {
	const empty: BauakteLexwareBlock = {
		linked: false, unlinkedHint: false, customerId: data?.customer?.id ?? "", name: "", number: "", address: "", addressDiffers: false, email: "", emailDiffers: false,
		nameDiffers: false, stateText: "", stateState: "None", stateHint: "", summary: "", url: "",
	};
	const c = data?.contact;
	if (!data || !c) return { ...empty, unlinkedHint: !!data?.customer && data.configured && data.canAssign };
	const differs = (...fields: string[]) => fields.some((f) => c.differingFields.includes(f));
	const state = changeSyncState(c.sync, at);
	const quiet = !state.text && c.sync.state === "disabled";
	return {
		...empty, linked: true, name: c.name ?? "Lexware-Kontakt", number: c.number ?? "", address: placeText(c), addressDiffers: differs("street", "postalCode", "city"),
		email: c.email ?? "", emailDiffers: differs("email"), nameDiffers: differs("name"),
		stateText: quiet ? "Abgleich ausgeschaltet" : state.text, stateState: state.state,
		stateHint: c.sync.state === "synced" || c.sync.state === "deviations" ? (c.sync.syncedAt ? `Zuletzt abgeglichen: ${at(c.sync.syncedAt)}` : "") : state.hint,
		summary: data.summary || voucherSummary(data.vouchers) || "Dieser Bauakte ist noch kein Beleg zugeordnet.", url: c.url,
	};
}

/** Zuordnungsdialog: Vorschläge oben (mit Grund), darunter die übrigen Belege; bei der Suche nur die Treffer. */
export function splitCandidates<T extends Pick<LexwareVoucherItem, "suggested" | "suggestionReason">>(vouchers: T[], searched: boolean):
{ suggestions: (T & { reason: string })[]; others: T[] } {
	if (searched) return { suggestions: [], others: vouchers };
	return {
		suggestions: vouchers.filter((v) => v.suggested).map((v) => ({ ...v, reason: v.suggestionReason || "Nennt diese Bauakte" })),
		others: vouchers.filter((v) => !v.suggested),
	};
}

/** Hinweis über den Vorschlägen bzw. ohne Treffer. */
export function candidatesInfo(customerLinked: boolean, suggestions: number, searched: boolean): string {
	if (searched) return "";
	if (suggestions > 0) return suggestions === 1 ? "Ein Beleg passt zu dieser Bauakte und steht oben als Vorschlag." : `${suggestions} Belege passen zu dieser Bauakte und stehen oben als Vorschläge.`;
	return customerLinked ? "" : "Der Kunde der Bauakte ist nicht mit Lexware Office verknüpft, und kein neuer Beleg passt zu Adresse, Kunde oder Bauvorhaben. Suchen Sie den Beleg über seine Nummer.";
}

// ---------- Prüfung beim Anlegen eines Kunden ----------

export interface LexwareContactCheck { checked: boolean; message: string | null; candidates: LexwareContactCandidate[]; canImport: boolean }

export const LEXWARE_EXISTS_WARNING = "Achtung: Dieser Kunde ist bereits in Lexware Office vorhanden.";
export const LEXWARE_CHECK_UNAVAILABLE = "Die Prüfung in Lexware Office ist derzeit nicht möglich.";

/** Die Prüfung läuft mit eingeschaltetem Modul und hinterlegtem Schlüssel, unabhängig vom Schalter „Mit Lexware Office abgleichen“. */
export function lexwareCheckActive(modules: Record<string, boolean | undefined>, status: Pick<LexwareStatus, "configured"> | null | undefined): boolean {
	return modules.lexware === true && status?.configured === true;
}

/** Eingaben des Dialogs „Neuer Kunde“ als Anfrage; ohne Name und E-Mail-Adresse wird nicht geprüft. */
export function lexwareCheckRequest(draft: { kind: string; name: string; street?: string | null; postalCode?: string | null; city?: string | null; phones?: string[]; emails?: string[]; vatId?: string | null }):
Record<string, string | null> | null {
	const text = (value: string | null | undefined) => value?.trim() || null;
	const name = text(draft.name);
	const email = text(draft.emails?.[0]);
	if ((name?.length ?? 0) < 3 && !email) return null;
	return { name, kind: draft.kind === "company" ? "company" : "person", email, phone: text(draft.phones?.[0]), street: text(draft.street),
		postalCode: text(draft.postalCode), city: text(draft.city), vatId: text(draft.vatId) };
}

/** Warnung über den Treffern, in Einzahl und Mehrzahl. */
export function lexwareCheckText(check: LexwareContactCheck | null): { warning: string; note: string } {
	if (!check) return { warning: "", note: "" };
	if (!check.checked) return { warning: "", note: check.message ? `${check.message} Beim Anlegen wird erneut geprüft.` : "" };
	const n = check.candidates.length;
	return { warning: n === 0 ? "" : n === 1 ? LEXWARE_EXISTS_WARNING : `${LEXWARE_EXISTS_WARNING} Es gibt ${n} passende Kontakte.`, note: "" };
}

/** Zeile zu einem Treffer: Kundennummer und Anschrift. */
export function lexwareCandidateLine(c: LexwareContactSummary): string {
	return [c.customerNumber ? `Kundennummer ${c.customerNumber}` : "ohne Kundennummer", placeText(c), c.email].filter(Boolean).join(", ");
}

/** Was mit einem Treffer möglich ist: übernehmen, auf den vorhandenen Kunden verweisen oder nur warnen. */
export function lexwareCandidateAction(c: LexwareContactSummary, canImport: boolean): "import" | "linked" | "none" {
	return c.linkedContactId ? "linked" : canImport ? "import" : "none";
}

// ---------- Automatische Anlage in Lexware Office ----------

/** Stand der automatischen Anlage als Text und Farbe (Kunde, Liste „Nur in EstrichONE“). */
export function creationStateText(state: string | null | undefined, error?: string | null): { text: string; state: State; hint: string; retry: boolean } {
	switch (state) {
		case "pending": return { text: "Anlage in Lexware Office ausstehend", state: "Information", retry: false,
			hint: "Der Kunde wird in Kürze im Hintergrund in Lexware Office angelegt, wenn es dort keinen ähnlichen Kontakt gibt." };
		case "duplicates": return { text: "Nicht automatisch angelegt: ähnlicher Kontakt in Lexware Office", state: "Warning", retry: false,
			hint: "In Lexware Office gibt es einen ähnlichen Kontakt. Prüfen Sie die Treffer und verknüpfen Sie den Kunden oder legen Sie ihn bewusst neu an." };
		case "failed": return { text: "Anlage in Lexware Office fehlgeschlagen", state: "Error", retry: true,
			hint: `${error ?? ""} EstrichONE versucht es später erneut.`.trim() };
		default: return { text: "", state: "None", hint: "", retry: false };
	}
}

/** Rückfrage der Massenaktion „Abgleich einschalten“ mit der Zahl der Kunden, die dadurch in Lexware Office neu angelegt würden. */
export function enableSyncQuestion(preview: { changed: number; wouldCreate: number; withMatches: number }): string {
	const who = preview.changed === 1 ? "den ausgewählten Kunden" : `${preview.changed} ausgewählte Kunden`;
	const created = preview.wouldCreate === 0 ? "Dadurch wird in Lexware Office kein Kunde neu angelegt."
		: preview.wouldCreate === 1 ? "Dadurch wird 1 Kunde automatisch in Lexware Office neu angelegt, weil es dort keinen ähnlichen Kontakt gibt."
			: `Dadurch werden ${preview.wouldCreate} Kunden automatisch in Lexware Office neu angelegt, weil es dort keinen ähnlichen Kontakt gibt.`;
	const matches = preview.withMatches === 0 ? ""
		: preview.withMatches === 1 ? " 1 Kunde hat dort einen ähnlichen Kontakt und erscheint unter „Mögliche Dubletten“."
			: ` ${preview.withMatches} Kunden haben dort einen ähnlichen Kontakt und erscheinen unter „Mögliche Dubletten“.`;
	return `Abgleich mit Lexware Office für ${who} einschalten? ${created}${matches}`;
}

// ---------- Verbindliche Prüfung beim Anlegen (der Server prüft vor dem Speichern) ----------

export const LEXWARE_CHECK_RUNNING = "Prüfung in Lexware Office läuft";
export const UNCHECKED_QUESTION = "Möchten Sie den Kunden ohne Prüfung in Lexware Office anlegen? Gibt es ihn dort schon, entsteht ein doppelter Eintrag.";

/** Ablehnung der Kundenanlage durch den Server: Treffer in Lexware Office oder Prüfung nicht möglich; sonst `null`. */
export function creationProblem(error: { code?: string; problem?: Record<string, unknown> } | null | undefined):
{ kind: "exists"; check: LexwareContactCheck } | { kind: "unavailable"; detail: string } | null {
	if (error?.code === "LEXWARE_CUSTOMER_EXISTS") {
		const candidates = Array.isArray(error.problem?.candidates) ? error.problem?.candidates as LexwareContactCandidate[] : [];
		return { kind: "exists", check: { checked: true, message: null, candidates, canImport: error.problem?.canImport === true } };
	}
	if (error?.code === "LEXWARE_CHECK_UNAVAILABLE") {
		return { kind: "unavailable", detail: String(error.problem?.detail ?? LEXWARE_CHECK_UNAVAILABLE) };
	}
	return null;
}

/** Rückfrage mit den Treffern, wenn ein Kunde außerhalb des Dialogs „Neuer Kunde“ angelegt wird. */
export function existsQuestion(check: LexwareContactCheck): string {
	const hits = check.candidates.slice(0, 5).map((c) => `${c.contact.name}: ${[lexwareCandidateLine(c.contact), c.reasons.join(", ")].filter(Boolean).join(", ")}`);
	return `${LEXWARE_EXISTS_WARNING}\n\n${hits.join("\n")}\n\n`
		+ "Zum Übernehmen wählen Sie unter Kunden „Aus Lexware übernehmen“. Möchten Sie den Kunden trotzdem neu anlegen, ohne Verknüpfung mit Lexware Office?";
}
