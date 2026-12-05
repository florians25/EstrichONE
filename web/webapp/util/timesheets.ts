/**
 * Stundenzettel: Typen der API, Eingabe wie in Excel (Uhrzeiten, Pause, Zahlen) und die Rechenregeln der Vorlage für die
 * Sofortanzeige beim Tippen. Maßgeblich bleibt die Berechnung des Servers nach dem Speichern. Ohne UI5 (Vitest).
 */

export type TimesheetStatus = "draft" | "piecework" | "pieceworkDone" | "closed";
export type DayKind = "none" | "vacation" | "sick" | "sickCertified" | "holiday" | "unpaid" | "badWeather" | "otherPaid";

export interface TimesheetHeader {
	hourlyRate: number | null; supplement: number | null; pieceRate: number | null; dailyHours: number | null;
	vacationEntitlement: number | null; vacationCarryOver: number | null; vacationHours: number | null; unpaidDays: number | null;
	holidayHours: number | null; sickPayHours: number | null; otherPaidHours: number | null; badWeatherHours: number | null;
	badWeatherFactor: number | null; christmasBonus: number | null; advancePayment: number | null; notes: string | null;
}

export interface TimesheetDay {
	date: string; weekday: string; weekend: boolean; holidayName: string | null; start: string | null; end: string | null; breakMinutes: number | null;
	kind: DayKind; kindFraction: number; pieceAmount: number | null; workers: number | null; area: number | null; bauakteId: string | null;
	site: string | null; away: boolean; note: string | null; minutes: number; hours: number; wage: number; supplement: number; total: number;
	pieceSuggestion: number | null; absenceHint: string | null;
	/** Tagesart aus „Urlaub und Abwesenheit“ übernommen (Aktualisieren gleicht sie mit den Abwesenheiten ab). Ältere Server: fehlt. */
	fromAbsence?: boolean;
}

export interface WageLine { key: string; name: string; unit: string; quantity: number | null; factor: number; amount: number; quantityIsMoney: boolean; hours: number; computed: boolean }
export interface Period { from: string; to: string; days: number; running: number; text: string; certifiedDays?: number }

export interface TimesheetResponse {
	id: string; employeeId: string; employeeName: string; personnelNumber: string | null; year: number; month: number; monthTitle: string;
	status: TimesheetStatus; statusText: string; hourlyRateEffective: number; supplementEffective: number; rateSource: string; dailyHoursEffective: number;
	header: TimesheetHeader; days: TimesheetDay[];
	totals: { minutes: number; hours: number; wage: number; supplement: number; total: number; piece: number; area: number; awayDays: number;
		vacationDays: number; sickDays: number; holidayDays: number; unpaidDays: number; badWeatherDays: number; otherPaidDays: number;
		sickCertifiedDays?: number };
	wages: { lines: WageLine[]; gross: number; advance: number; timeWageHours: number; paidHours: number };
	yearSummary: { year: number; entitlement: number; carryOver: number; totalEntitlement: number; vacation: Period[]; vacationTaken: number;
		vacationRemaining: number; sick: Period[]; sickTotal: number; mealDays: number[]; mealTotal: number; sickCertifiedTotal?: number };
	yearSource: string; pieceworkUserId: string | null; pieceworkUserName: string | null; handedOverAt: string | null; closedAt: string | null;
	closedByName: string | null; sentToAdvisorAt: string | null;
	history: { at: string; userName: string; action: string; text: string; comment: string | null }[];
	can: { editAll: boolean; editPiecework: boolean; handOver: boolean; return: boolean; recall: boolean; close: boolean; reopen: boolean; export: boolean };
	version: number;
}

export interface TimesheetListItem {
	employeeId: string; employeeName: string; personnelNumber: string | null; timesheetId: string | null; status: TimesheetStatus | null; statusText: string;
	hours: number; piece: number; gross: number; vacationDays: number; sickDays: number; pieceworkUserName: string | null; updatedAt: string | null;
	sentToAdvisorAt: string | null;
}

export interface MyTimesheetItem {
	id: string; year: number; month: number; monthTitle: string; status: TimesheetStatus; statusText: string; hours: number; piece: number;
	vacationDays: number; sickDays: number; vacationRemaining: number;
}

/** Statusfarbe (Fiori ObjectStatus): In Bearbeitung Information, Akkordpflege Warnung, Akkord gepflegt Hinweis, Abschluss Erfolg. */
export function statusState(status: TimesheetStatus | null): "None" | "Information" | "Warning" | "Success" | "Indication05" {
	switch (status) {
		case "draft": return "Information";
		case "piecework": return "Warning";
		case "pieceworkDone": return "Indication05";
		case "closed": return "Success";
		default: return "None";
	}
}

/** Symbol zum Status (Liste und Objektseite einheitlich). */
export function statusIcon(status: TimesheetStatus | null): string {
	switch (status) {
		case "draft": return "sap-icon://edit";
		case "piecework": return "sap-icon://forward";
		case "pieceworkDone": return "sap-icon://response";
		case "closed": return "sap-icon://locked";
		default: return "sap-icon://status-inactive";
	}
}

/** Art des Tages für die Auswahl (halber Urlaubstag als eigene Wahl). */
export const kindOptions: { key: string; text: string }[] = [
	{ key: "none", text: "" },
	{ key: "vacation", text: "Urlaub" },
	{ key: "vacation-half", text: "Urlaub (halber Tag)" },
	{ key: "sick", text: "Krank" },
	{ key: "sickCertified", text: "Krank mit AU" },
	{ key: "holiday", text: "Feiertag" },
	{ key: "unpaid", text: "Unbezahlt" },
	{ key: "badWeather", text: "Schlechtwetter" },
	{ key: "otherPaid", text: "Bezahlt abwesend" },
];

export function kindKey(kind: DayKind, fraction: number): string {
	return kind === "vacation" && fraction < 1 ? "vacation-half" : kind;
}

export function parseKind(key: string): { kind: DayKind; fraction: number } {
	return key === "vacation-half" ? { kind: "vacation", fraction: 0.5 } : { kind: (key || "none") as DayKind, fraction: 1 };
}

/**
 * Uhrzeit wie in Excel tippen: „7“ → 07:00, „730“ bzw. „0730“ → 07:30, „7:30“, „7.30“, „7,30“ → 07:30, „16“ → 16:00.
 * Leer → null, ungültig → undefined. Ergebnis im API-Format „HH:mm:00“.
 */
export function parseTime(text: string | null | undefined): string | null | undefined {
	const value = (text ?? "").trim();
	if (!value) return null;
	let hours: number;
	let minutes: number;
	const parts = value.split(/[:.,]/);
	if (parts.length === 2) {
		if (!/^\d{1,2}$/.test(parts[0]) || !/^\d{1,2}$/.test(parts[1])) return undefined;
		hours = Number(parts[0]);
		minutes = Number(parts[1].length === 1 ? `${parts[1]}0` : parts[1]);
	} else if (/^\d{1,4}$/.test(value)) {
		if (value.length <= 2) {
			hours = Number(value);
			minutes = 0;
		} else {
			hours = Number(value.slice(0, value.length - 2));
			minutes = Number(value.slice(-2));
		}
	} else {
		return undefined;
	}
	if (hours === 24 && minutes === 0) hours = 0;
	if (hours > 23 || minutes > 59) return undefined;
	return `${String(hours).padStart(2, "0")}:${String(minutes).padStart(2, "0")}:00`;
}

/**
 * Pause tippen: „0:30“ bzw. „1:15“ (Stunden:Minuten), „0,5“ (Stunden), ganze Zahlen bis 9 als Stunden, darüber als Minuten („30“, „45“).
 * Leer → null, ungültig → undefined. Ergebnis in Minuten.
 */
export function parsePause(text: string | null | undefined): number | null | undefined {
	const value = (text ?? "").trim();
	if (!value) return null;
	let result: number;
	if (/^\d{1,2}:\d{2}$/.test(value)) {
		const [h, m] = value.split(":").map(Number);
		if (m > 59) return undefined;
		result = h * 60 + m;
	} else if (/^\d+([.,]\d+)?$/.test(value)) {
		const number = Number(value.replace(",", "."));
		result = /[.,]/.test(value) || number <= 9 ? Math.round(number * 60) : number;
	} else {
		return undefined;
	}
	return result >= 0 && result <= 1440 ? result : undefined;
}

/** „07:00:00“ → „07:00“. */
export function shortTime(value: string | null | undefined): string {
	return value ? value.slice(0, 5) : "";
}

/** Dauer wie das Excel-Format [h]:mm. */
export function duration(minutes: number | null | undefined): string {
	if (minutes === null || minutes === undefined) return "";
	return `${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, "0")}`;
}

const toMinutes = (time: string) => Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5));

/** Arbeitsdauer wie in der Vorlage: =MOD(Ende-Anfang-Pause;1), ohne Anfang oder Ende 0. */
export function workMinutes(start: string | null, end: string | null, pause: number | null): number {
	if (!start || !end) return 0;
	const raw = toMinutes(end) - toMinutes(start) - (pause ?? 0);
	return ((raw % 1440) + 1440) % 1440;
}

/** Tageszeile: Lohn = Dauer × Stundenlohn, Zuschlag = Dauer × Zuschlag, Lohn gesamt = beides. */
export function dayAmounts(minutes: number, rate: number, supplement: number): { wage: number; supplement: number; total: number } {
	const wage = (minutes * rate) / 60;
	const extra = (minutes * supplement) / 60;
	return { wage, supplement: extra, total: wage + extra };
}

/** Akkordvorschlag: m² × Akkordsatz ÷ Anzahl Arbeiter (auf Cent). */
export function pieceSuggestion(area: number | null, workers: number | null, rate: number | null): number | null {
	if (!area || area <= 0 || !rate || rate <= 0) return null;
	return Math.round((area * rate * 100) / Math.max(workers ?? 1, 1)) / 100;
}

/** Bearbeitbare Zeile der Erfassungstabelle. */
export interface EditRow {
	date: string; dayText: string; dayType: "weekend" | "holiday" | "workday"; holidayName: string | null;
	startText: string; endText: string; pauseText: string; kindKey: string;
	pieceText: string; workersText: string; areaText: string; bauakteId: string | null; site: string; away: boolean; note: string;
	minutes: number; durationText: string; wageText: string; totalText: string; suggestionText: string; hint: string; invalid: string[];
	/** Hinweis unter der Tagesart: Abweichung zu „Urlaub und Abwesenheit“ bzw. „Aus Abwesenheiten“, solange die übernommene Tagesart unverändert ist. */
	kindHint: string; absenceHint: string; fromAbsenceKey: string | null;
}

/** Kennzeichnung übernommener Tage. */
export const FROM_ABSENCE_HINT = "Aus Abwesenheiten";
function kindHintOf(row: Pick<EditRow, "absenceHint" | "fromAbsenceKey" | "kindKey">): string {
	if (row.absenceHint) return row.absenceHint;
	return row.fromAbsenceKey !== null && row.fromAbsenceKey === row.kindKey ? FROM_ABSENCE_HINT : "";
}

const number = (value: number | null | undefined, digits = 2) =>
	value === null || value === undefined ? "" : value.toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: digits });

export const money = (value: number | null | undefined) => (value === null || value === undefined ? "" : `${number(value)} €`);

/** Zahl wie in Excel tippen: „1.234,5“, „1234,50“, „12.5“. Leer → null, ungültig → undefined. */
export function parseAmount(text: string | null | undefined): number | null | undefined {
	const value = (text ?? "").trim().replace(/\s|€|m²/g, "");
	if (!value) return null;
	const normalized = /,/.test(value) ? value.replace(/\./g, "").replace(",", ".") : value;
	if (!/^-?\d+(\.\d+)?$/.test(normalized)) return undefined;
	return Number(normalized);
}

export function toRow(d: TimesheetDay): EditRow {
	const row: EditRow = {
		date: d.date, dayText: `${d.weekday} ${d.date.slice(8, 10)}.${d.date.slice(5, 7)}.`,
		dayType: d.holidayName ? "holiday" : d.weekend ? "weekend" : "workday", holidayName: d.holidayName,
		startText: shortTime(d.start), endText: shortTime(d.end), pauseText: d.breakMinutes ? duration(d.breakMinutes) : "",
		kindKey: kindKey(d.kind, d.kindFraction), pieceText: number(d.pieceAmount), workersText: d.workers ? String(d.workers) : "",
		areaText: number(d.area), bauakteId: d.bauakteId, site: d.site ?? "", away: d.away, note: d.note ?? "",
		minutes: 0, durationText: "", wageText: "", totalText: "", suggestionText: "", hint: d.holidayName ?? "", invalid: [],
		kindHint: "", absenceHint: d.absenceHint ?? "", fromAbsenceKey: d.fromAbsence ? kindKey(d.kind, d.kindFraction) : null,
	};
	row.kindHint = kindHintOf(row);
	return row;
}

/** Zeile neu rechnen (nach jeder Eingabe); ungültige Eingaben stehen in `invalid`. */
export function recalc(row: EditRow, rate: number, supplement: number, pieceRate: number | null): EditRow {
	const invalid: string[] = [];
	const start = parseTime(row.startText);
	const end = parseTime(row.endText);
	const pause = parsePause(row.pauseText);
	const piece = parseAmount(row.pieceText);
	const area = parseAmount(row.areaText);
	const workers = row.workersText.trim() ? Number(row.workersText.trim()) : null;
	if (start === undefined) invalid.push("start");
	if (end === undefined) invalid.push("end");
	if (pause === undefined) invalid.push("pause");
	if (piece === undefined) invalid.push("piece");
	if (area === undefined) invalid.push("area");
	if (workers !== null && (!Number.isInteger(workers) || workers < 1 || workers > 99)) invalid.push("workers");
	const minutes = workMinutes(start ?? null, end ?? null, pause ?? null);
	const amounts = dayAmounts(minutes, rate, supplement);
	const suggestion = pieceSuggestion(area ?? null, invalid.includes("workers") ? null : workers, pieceRate);
	return {
		...row, invalid, minutes, kindHint: kindHintOf(row),
		// Gültige Eingaben einheitlich anzeigen (wie Excel nach Enter): „7“ → 07:00, „30“ → 0:30.
		startText: typeof start === "string" ? shortTime(start) : row.startText, endText: typeof end === "string" ? shortTime(end) : row.endText,
		pauseText: typeof pause === "number" ? (pause ? duration(pause) : "") : row.pauseText, durationText: minutes ? duration(minutes) : "", wageText: minutes ? money(amounts.wage) : "",
		totalText: minutes ? money(amounts.total) : "", suggestionText: suggestion !== null ? money(suggestion) : "",
	};
}

export interface RowTotals { minutes: number; durationText: string; piece: number; area: number; wage: number; total: number; away: number }

export function totals(rows: EditRow[], rate: number, supplement: number): RowTotals {
	let minutes = 0;
	let piece = 0;
	let area = 0;
	let away = 0;
	for (const r of rows) {
		minutes += r.minutes;
		piece += parseAmount(r.pieceText) ?? 0;
		area += parseAmount(r.areaText) ?? 0;
		away += r.away ? 1 : 0;
	}
	const amounts = dayAmounts(minutes, rate, supplement);
	return { minutes, durationText: duration(minutes), piece, area, wage: amounts.wage, total: amounts.total, away };
}

/** Tage für PUT /timesheets/{id}. Wirft bei ungültigen Eingaben (mit Datum). */
export function dayPayload(rows: EditRow[]) {
	const bad = rows.find((r) => r.invalid.length > 0);
	if (bad) throw new Error(`Bitte prüfen Sie die Eingaben am ${bad.dayText} (${bad.invalid.map(fieldName).join(", ")}).`);
	return rows.map((r) => {
		const { kind, fraction } = parseKind(r.kindKey);
		return {
			date: r.date, start: parseTime(r.startText) ?? null, end: parseTime(r.endText) ?? null, breakMinutes: parsePause(r.pauseText) ?? null,
			kind, kindFraction: fraction, pieceAmount: parseAmount(r.pieceText) ?? null,
			workers: r.workersText.trim() ? Number(r.workersText.trim()) : null, area: parseAmount(r.areaText) ?? null,
			bauakteId: r.bauakteId, site: r.bauakteId ? null : (r.site.trim() || null), away: r.away, note: r.note.trim() || null,
		};
	});
}

/** Was „Auf folgende Tage übernehmen“ kopiert und ob vorhandene Einträge überschrieben werden. */
export interface CopyOptions { times: boolean; site: boolean; piece: boolean; away: boolean; overwrite: boolean }
export const defaultCopyOptions: CopyOptions = { times: true, site: true, piece: false, away: true, overwrite: false };

/** Arbeitstag zum Übernehmen: kein Wochenende, kein Feiertag und keine Tagesart (Urlaub, Krank, Schlechtwetter usw.). */
export function isCopyWorkday(row: Pick<EditRow, "dayType" | "kindKey">): boolean {
	return row.dayType === "workday" && (row.kindKey || "none") === "none";
}

/** Tag mit eigenen Einträgen (Zeiten, Baustelle, Akkord, Arbeiter, m² oder Ausw.). */
export function hasEntry(row: EditRow): boolean {
	return [row.startText, row.endText, row.pauseText, row.pieceText, row.workersText, row.areaText, row.site].some((v) => !!v.trim()) || row.away;
}

const isoDate = (date: Date) => date.toISOString().slice(0, 10);
const utc = (iso: string) => new Date(`${iso}T00:00:00Z`);

/** Nächster Freitag nach dem Tag (am Freitag und am Wochenende der Freitag der Folgewoche), höchstens bis `last`. */
export function copyUntilWeek(date: string, last: string): string {
	const d = utc(date);
	const ahead = ((5 - d.getUTCDay() + 7) % 7) || 7;
	d.setUTCDate(d.getUTCDate() + ahead);
	const friday = isoDate(d);
	return friday > last ? last : friday;
}

/**
 * Zeiten eines Tages auf die folgenden Tage bis einschließlich `until` übernehmen. Übersprungen werden Wochenenden,
 * Feiertage, Tage mit Tagesart und ohne `overwrite` Tage mit eigenen Einträgen. Übernommen werden nur die gewählten Felder.
 * Ergebnis: neue Zeilen (geänderte Zeilen sind neue Objekte, noch nicht neu gerechnet) und die geänderten Daten.
 */
export function copyToFollowingDays(rows: EditRow[], sourceDate: string, until: string, options: CopyOptions): { rows: EditRow[]; dates: string[] } {
	const source = rows.find((r) => r.date === sourceDate);
	const dates: string[] = [];
	if (!source || !(options.times || options.site || options.piece || options.away)) return { rows, dates };
	const result = rows.map((row) => {
		if (row.date <= sourceDate || row.date > until || !isCopyWorkday(row)) return row;
		if (!options.overwrite && hasEntry(row)) return row;
		const next: EditRow = { ...row };
		if (options.times) Object.assign(next, { startText: source.startText, endText: source.endText, pauseText: source.pauseText });
		if (options.site) Object.assign(next, { site: source.site, bauakteId: source.bauakteId });
		if (options.piece) Object.assign(next, { pieceText: source.pieceText, workersText: source.workersText, areaText: source.areaText });
		if (options.away) next.away = source.away;
		dates.push(row.date);
		return next;
	});
	return { rows: result, dates };
}

/** Letzter Arbeitstag mit Zeiten vor dem Tag (für „Wie Vortag“), sonst null. */
export function previousWorkEntry(rows: EditRow[], date: string): EditRow | null {
	for (let i = rows.length - 1; i >= 0; i--) {
		const row = rows[i];
		if (row.date < date && row.dayType === "workday" && (row.startText.trim() || row.endText.trim())) return row;
	}
	return null;
}

/** „Wie Vortag“: Zeiten und Baustelle des letzten erfassten Arbeitstags in einen leeren Tag. Null, wenn nicht möglich. */
export function sameAsPrevious(rows: EditRow[], date: string): EditRow | null {
	const target = rows.find((r) => r.date === date);
	if (!target || hasEntry(target)) return null;
	const previous = previousWorkEntry(rows, date);
	if (!previous) return null;
	return { ...target, startText: previous.startText, endText: previous.endText, pauseText: previous.pauseText, site: previous.site, bauakteId: previous.bauakteId };
}

export function fieldName(key: string): string {
	return ({ start: "Anfang", end: "Ende", pause: "Pause", piece: "Akkord", area: "m²", workers: "Anzahl Arbeiter" } as Record<string, string>)[key] ?? key;
}

/** Monat „2027-05“ aus Jahr und Monat bzw. umgekehrt. */
export const monthKey = (year: number, month: number) => `${year}-${String(month).padStart(2, "0")}`;
export function parseMonthKey(key: string | null | undefined): { year: number; month: number } | null {
	const match = /^(\d{4})-(\d{2})$/.exec(key ?? "");
	if (!match) return null;
	const month = Number(match[2]);
	return month >= 1 && month <= 12 ? { year: Number(match[1]), month } : null;
}

/** Vormonat: Stundenzettel entstehen meist zu Beginn des Folgemonats. */
export function defaultMonth(today: Date): { year: number; month: number } {
	const month = today.getMonth();
	return month === 0 ? { year: today.getFullYear() - 1, month: 12 } : { year: today.getFullYear(), month };
}

/** Rechte, mit denen die Stundenzettel sichtbar sind. */
export const timesheetsAny = ["timesheets.own", "timesheets.edit", "timesheets.piecework", "timesheets.release"];
export const timesheetsOffice = ["timesheets.edit", "timesheets.release"];
