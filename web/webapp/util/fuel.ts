/**
 * Tankbelege (Modul „Tankbelege“): Bezeichnungen, Status, Filter, Positionen mit Literpreisprüfung, Summen je Mitarbeiter
 * und Monat und Auswertung je Fahrzeug.
 * Ohne UI5-Abhängigkeit – mit Vitest geprüft.
 */
import type { Tone } from "./labels";

export type FuelType = "diesel" | "petrol" | "adBlue" | "other";
export type FuelPaymentMethod = "fuelCard" | "companyCard" | "private";
export type FuelReceiptStatus = "new" | "checked" | "settled" | "rejected";
export type FuelDecision = "check" | "reject" | "settle" | "reopen";
export type FuelItemKind = "diesel" | "petrol" | "adBlue" | "carWash" | "other";
export type FuelItemUse = "vehicle" | "canister";

/** Position eines Belegs: Tank des Fahrzeugs, Kanister bzw. Maschine, AdBlue oder Wäsche. */
export interface FuelReceiptItem {
	position: number;
	kind: FuelItemKind;
	kindText: string;
	use: FuelItemUse;
	useText: string;
	liters: number | null;
	amount: number;
	pricePerLiter: number | null;
	statedPricePerLiter: number | null;
	note: string | null;
}

export interface FuelWarning {
	code: "odometer_backwards" | "odometer_jump" | "consumption_unusual" | "duplicate" | "exceeds_tank" | "price_mismatch" | "price_unusual"
		| "missing_liters" | "missing_image" | string;
	text: string;
}

export interface FuelReceiptResponse {
	id: string;
	number: string;
	/** Leer, wenn kein Fahrzeug angegeben ist. */
	vehicleId: string | null;
	vehicleName: string;
	vehicleIdentifier: string | null;
	userId: string;
	userName: string;
	date: string;
	odometerKm: number | null;
	liters: number;
	amountGross: number;
	pricePerLiter: number;
	fuelType: FuelType;
	paymentMethod: FuelPaymentMethod;
	station: string | null;
	notes: string | null;
	imageFileId: string | null;
	imageStored: boolean;
	status: FuelReceiptStatus;
	statusText: string;
	rejectionReason: string | null;
	checkedByName: string | null;
	checkedAt: string | null;
	settledByName: string | null;
	settledAt: string | null;
	distanceKm: number | null;
	consumptionPer100Km: number | null;
	warnings: FuelWarning[];
	source: string;
	canEdit: boolean;
	createdAt: string;
	version: number;
	/** Uhrzeit laut Beleg („HH:mm:ss“). */
	time: string | null;
	items: FuelReceiptItem[];
}

export interface FuelMonthStatistics {
	month: string;
	receipts: number;
	liters: number;
	adBlueLiters: number;
	cost: number;
	distanceKm: number;
	averageConsumption: number | null;
}

export interface FuelVehicleStatistics {
	vehicleId: string;
	vehicleName: string;
	identifier: string | null;
	receipts: number;
	liters: number;
	adBlueLiters: number;
	cost: number;
	distanceKm: number;
	averageConsumption: number | null;
	lastOdometerKm: number | null;
	months: FuelMonthStatistics[];
}

export const fuelTypes: Record<FuelType, string> = { diesel: "Diesel", petrol: "Benzin", adBlue: "AdBlue", other: "Sonstiges" };

export const itemKinds: Record<FuelItemKind, string> = { diesel: "Diesel", petrol: "Benzin", adBlue: "AdBlue", carWash: "Wäsche", other: "Sonstiges" };

export const itemUses: Record<FuelItemUse, string> = { vehicle: "Fahrzeug", canister: "Kanister bzw. Maschine" };

/** Summen je Mitarbeiter und Monat (wie „Einzeln berechnet“ der Excel-Tankliste). */
export interface FuelSummaryRow {
	userId: string;
	userName: string;
	months: number[];
	total: number;
	liters: number;
	receipts: number;
}

export interface FuelSummaryResponse {
	from: string;
	to: string;
	months: string[];
	rows: FuelSummaryRow[];
	monthTotals: number[];
	total: number;
	liters: number;
	receipts: number;
}

/** Eingabe einer Position im Formular (Zahlen als Text, wie getippt). */
export interface FuelItemDraft {
	kind: FuelItemKind;
	use: FuelItemUse;
	liters: string;
	amount: string;
	stated: string;
}

/** „61,37“, „61.37“, „1.234,56“, „76,67 €“ → Zahl; leer oder unlesbar → null. */
export function parseNumber(text: string | number | null | undefined): number | null {
	if (typeof text === "number") return Number.isFinite(text) ? text : null;
	let value = (text ?? "").replace(/[€l\s]/gi, "").trim();
	if (!value) return null;
	if (value.includes(",")) value = value.replace(/\./g, "").replace(",", ".");
	const n = Number(value);
	return Number.isFinite(n) ? n : null;
}

/** Berechneter Literpreis einer Position (drei Stellen) oder null. */
export function itemPrice(item: Pick<FuelItemDraft, "liters" | "amount">): number | null {
	const l = parseNumber(item.liters);
	const a = parseNumber(item.amount);
	return l && l > 0 && a !== null ? Math.round((a / l) * 1000) / 1000 : null;
}

/**
 * Prüfung einer Position vor dem Speichern: Fehler blockieren, Hinweise nicht (Literpreis außerhalb 1,00 bis 3,50 €/l,
 * bei AdBlue 0,30 bis 4,00 €/l, Abweichung vom Literpreis laut Beleg über 2 Cent).
 */
export function checkItem(item: FuelItemDraft): { error: string | null; hint: string | null } {
	const amount = parseNumber(item.amount);
	const liters = parseNumber(item.liters);
	const stated = parseNumber(item.stated);
	if (amount === null || amount <= 0) return { error: "Bitte den Betrag angeben.", hint: null };
	if (item.kind === "carWash") return { error: liters !== null ? "Bei einer Wäsche gibt es keine Liter." : null, hint: null };
	if ((item.kind === "diesel" || item.kind === "petrol" || item.kind === "adBlue") && (liters === null || liters <= 0)) {
		return { error: "Bitte die Menge in Litern angeben.", hint: null };
	}
	if (liters !== null && liters > 5000) return { error: "Die Menge ist zu groß.", hint: null };
	const price = itemPrice(item);
	if (price === null) return { error: null, hint: null };
	if (stated !== null && Math.abs(stated - price) > 0.02) {
		return { error: null, hint: `Literpreis laut Beleg ${pricePerLiter(stated)}, aus Menge und Betrag ${pricePerLiter(price)}. Bitte prüfen.` };
	}
	const [min, max] = item.kind === "adBlue" ? [0.3, 4] : item.kind === "other" ? [0, Infinity] : [1, 3.5];
	return { error: null, hint: price < min || price > max ? `Literpreis ${pricePerLiter(price)} ist ungewöhnlich. Bitte Menge und Betrag prüfen.` : null };
}

/** Summe aller Positionen (zwei Stellen). */
export function itemsTotal(items: Pick<FuelItemDraft, "amount">[]): number {
	return Math.round(items.reduce((sum, i) => sum + (parseNumber(i.amount) ?? 0), 0) * 100) / 100;
}

/** Kurztext der Positionen für die Liste: „40 l Diesel, 25 l Diesel (Kanister), Wäsche“. */
export function itemsText(items: Pick<FuelReceiptItem, "kind" | "use" | "liters">[]): string {
	return items.map((i) => {
		if (i.kind === "carWash") return "Wäsche";
		const amount = i.liters !== null ? `${liters(i.liters)} ` : "";
		return `${amount}${itemKinds[i.kind]}${i.use === "canister" ? " (Kanister)" : ""}`;
	}).join(", ");
}

/** „06:40“ aus „06:40:00“. */
export const timeText = (time: string | null | undefined): string => (time ? time.slice(0, 5) : "");

/** Literpreise der Positionen für die Liste (verschiedene Preise mit Schrägstrich). */
export function pricesText(items: Pick<FuelReceiptItem, "pricePerLiter" | "statedPricePerLiter">[]): string {
	const prices = [...new Set(items.map((i) => i.statedPricePerLiter ?? i.pricePerLiter).filter((p): p is number => p !== null))];
	return prices.map(pricePerLiter).join(" / ");
}

/** Tabelle „Summen je Mitarbeiter und Monat“: Spalten je Monat, Zeilen je Person und eine Summenzeile. */
export function summaryTable(summary: FuelSummaryResponse): { columns: string[]; rows: { name: string; values: number[]; total: number; isTotal: boolean }[] } {
	const years = new Set(summary.months.map((m) => m.slice(0, 4)));
	return {
		columns: summary.months.map((m) => (years.size > 1 ? monthText(m) : monthText(m).replace(/ \d{4}$/, ""))),
		rows: [
			...summary.rows.map((r) => ({ name: r.userName, values: r.months, total: r.total, isTotal: false })),
			...(summary.rows.length ? [{ name: "Summe", values: summary.monthTotals, total: summary.total, isTotal: true }] : []),
		],
	};
}

export const paymentMethods: Record<FuelPaymentMethod, string> = {
	fuelCard: "Tankkarte", companyCard: "Firmenkarte", private: "Privat ausgelegt",
};

/** Status mit Ton für ObjectStatus; „Erstattet“ (privat) bzw. „Gebucht“ (Karte). */
export function fuelStatus(status: FuelReceiptStatus, payment: FuelPaymentMethod): { text: string; tone: Tone } {
	switch (status) {
		case "new": return { text: "Neu", tone: "Information" };
		case "checked": return { text: "Geprüft", tone: "Success" };
		case "rejected": return { text: "Abgelehnt", tone: "Error" };
		default: return { text: payment === "private" ? "Erstattet" : "Gebucht", tone: "None" };
	}
}

/** Filter der Seite → Abfrage (leere Werte entfallen). */
export interface FuelFilter {
	from: string | null;
	to: string | null;
	vehicleId: string;
	userId: string;
	status: string;
	paymentMethod: string;
	warningsOnly: boolean;
	/** Tankstelle (Teil des Namens). */
	station?: string;
}

export function fuelQuery(filter: FuelFilter): Record<string, string | boolean | undefined> {
	return {
		from: filter.from || undefined, to: filter.to || undefined, vehicleId: filter.vehicleId || undefined, userId: filter.userId || undefined,
		status: filter.status || undefined, paymentMethod: filter.paymentMethod || undefined, warningsOnly: filter.warningsOnly || undefined,
		station: filter.station?.trim() || undefined,
	};
}

/** Standardzeitraum: laufender und voriger Monat (Belege kommen oft verspätet). */
export function defaultRange(today: string): { from: string; to: string } {
	const [y, m] = today.split("-").map(Number);
	const first = new Date(Date.UTC(y, m - 2, 1));
	return { from: first.toISOString().slice(0, 10), to: today };
}

/** Welche Entscheidungen für die gewählten Belege möglich sind (alle müssen passen). */
export function allowedDecisions(items: Pick<FuelReceiptResponse, "status">[]): FuelDecision[] {
	if (items.length === 0) return [];
	const all = (ok: (s: FuelReceiptStatus) => boolean) => items.every((r) => ok(r.status));
	const result: FuelDecision[] = [];
	if (all((s) => s === "new" || s === "rejected")) result.push("check");
	if (all((s) => s === "new" || s === "checked")) result.push("reject");
	if (all((s) => s === "checked")) result.push("settle");
	if (all((s) => s === "checked" || s === "rejected")) result.push("reopen");
	return result;
}

export const decisionTexts: Record<FuelDecision, string> = {
	check: "Freigeben", reject: "Ablehnen", settle: "Erstattet/Gebucht", reopen: "Zurücknehmen",
};

/** Text zur Erledigung: „Erstattet“ nur bei privat ausgelegten Belegen, sonst „Gebucht“. */
export function settleText(items: Pick<FuelReceiptResponse, "paymentMethod">[]): string {
	if (items.length > 0 && items.every((r) => r.paymentMethod === "private")) return "Als erstattet markieren";
	if (items.length > 0 && items.every((r) => r.paymentMethod !== "private")) return "Als gebucht markieren";
	return "Als erstattet bzw. gebucht markieren";
}

const number = (value: number, digits = 2) => value.toLocaleString("de-DE", { maximumFractionDigits: digits });

export const liters = (value: number | null | undefined): string => value === null || value === undefined ? "keine Angabe" : `${number(value)} l`;
export const km = (value: number | null | undefined): string => value === null || value === undefined ? "keine Angabe" : `${value.toLocaleString("de-DE")} km`;
export const consumption = (value: number | null | undefined): string =>
	value === null || value === undefined ? "keine Angabe" : `${value.toLocaleString("de-DE", { minimumFractionDigits: 1, maximumFractionDigits: 1 })} l/100 km`;
export const pricePerLiter = (value: number): string => `${value.toLocaleString("de-DE", { minimumFractionDigits: 3, maximumFractionDigits: 3 })} €/l`;

const monthNames = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];
export function monthText(month: string): string {
	const [y, m] = month.split("-").map(Number);
	return `${monthNames[m - 1] ?? month} ${y}`;
}

/** Zeilen der Auswertung (Monate je Fahrzeug, gruppiert nach Fahrzeug, neueste zuerst). */
export function statisticRows(stats: FuelVehicleStatistics[]): Array<FuelMonthStatistics & { vehicle: string; monthText: string }> {
	return stats.flatMap((s) => [...s.months].reverse().map((m) => ({
		...m, vehicle: s.identifier ? `${s.vehicleName} (${s.identifier})` : s.vehicleName, monthText: monthText(m.month),
	})));
}

/** Kurztext der Hinweise für die Liste („2 Hinweise“), ohne den reinen Foto-Hinweis zu überbetonen. */
export function warningSummary(warnings: FuelWarning[]): { text: string; tone: Tone } {
	const relevant = warnings.filter((w) => w.code !== "missing_image");
	if (relevant.length === 0) return warnings.length ? { text: "Ohne Foto", tone: "Warning" } : { text: "", tone: "None" };
	return { text: relevant.length === 1 ? "1 Hinweis" : `${relevant.length} Hinweise`, tone: relevant.some((w) => w.code === "duplicate" || w.code === "odometer_backwards") ? "Error" : "Warning" };
}
