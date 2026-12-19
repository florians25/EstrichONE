/**
 * Texte und Regeln rund um einen Termin, ohne Oberfläche (für Detail, Schnellerfassung und Editor, mit Unit-Tests):
 * Vorlagen der Wiederholung, lesbare Wiederholung, Zeitraum, Erinnerungen und die Grenze von drei Anhängen.
 */
import type { RecurrenceRule, Weekday } from "./planningModels";

const weekdayKeys: Weekday[] = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];
const weekdayNames: Record<Weekday, string> = {
	monday: "Montag", tuesday: "Dienstag", wednesday: "Mittwoch", thursday: "Donnerstag", friday: "Freitag", saturday: "Samstag", sunday: "Sonntag",
};
const workdays: Weekday[] = ["monday", "tuesday", "wednesday", "thursday", "friday"];
const months = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

export type RecurrencePreset = "none" | "daily" | "weekly" | "monthly" | "yearly" | "workdays" | "custom";

const none: RecurrenceRule = { frequency: "none", interval: 1, weekdays: null, until: null, count: null };

/** Vorlagen der Wiederholung passend zum ersten Termin (wie im Kalender üblich); „Nie“ heißt ohne Wiederholung. */
export function recurrencePresets(start: Date): { key: RecurrencePreset; text: string; rule: RecurrenceRule | null }[] {
	const weekday = weekdayKeys[start.getDay()];
	return [
		{ key: "none", text: "Nie", rule: none },
		{ key: "daily", text: "Täglich", rule: { ...none, frequency: "daily" } },
		{ key: "workdays", text: "Werktags (Mo bis Fr)", rule: { ...none, frequency: "weekly", weekdays: [...workdays] } },
		{ key: "weekly", text: `Wöchentlich am ${weekdayNames[weekday]}`, rule: { ...none, frequency: "weekly", weekdays: [weekday] } },
		{ key: "monthly", text: `Monatlich am ${start.getDate()}.`, rule: { ...none, frequency: "monthly" } },
		{ key: "yearly", text: `Jährlich am ${start.getDate()}. ${months[start.getMonth()]}`, rule: { ...none, frequency: "yearly" } },
		{ key: "custom", text: "Benutzerdefiniert", rule: null },
	];
}

const sameDays = (a: Weekday[] | null | undefined, b: Weekday[]) => !!a && a.length === b.length && b.every((d) => a.includes(d));

/** Welche Vorlage passt zur Regel? Sonst „Benutzerdefiniert“ (Abstand, Ende oder mehrere Wochentage). */
export function presetOf(rule: RecurrenceRule | null | undefined, start: Date): RecurrencePreset {
	if (!rule || rule.frequency === "none") return "none";
	if ((rule.interval || 1) !== 1 || rule.until || rule.count) return "custom";
	if (rule.frequency === "weekly") {
		if (sameDays(rule.weekdays, workdays)) return "workdays";
		return !rule.weekdays?.length || sameDays(rule.weekdays, [weekdayKeys[start.getDay()]]) ? "weekly" : "custom";
	}
	return rule.frequency;
}

const date = (iso: string) => {
	const [y, m, d] = iso.split("-").map(Number);
	return `${String(d).padStart(2, "0")}.${String(m).padStart(2, "0")}.${y}`;
};

/** Wiederholung als Satz, z. B. „Alle 2 Wochen am Montag und Mittwoch, bis 31.12.2026“. Ohne Wiederholung leer. */
export function recurrenceText(rule: RecurrenceRule | null | undefined, start: Date): string {
	if (!rule || rule.frequency === "none") return "";
	const n = rule.interval || 1;
	const preset = presetOf({ ...rule, until: null, count: null }, start);
	let text: string;
	if (n === 1 && preset !== "custom") {
		text = recurrencePresets(start).find((p) => p.key === preset)?.text ?? "";
	} else {
		const days = (rule.weekdays?.length ? rule.weekdays : [weekdayKeys[start.getDay()]])
			.slice().sort((a, b) => (weekdayKeys.indexOf(a) + 6) % 7 - (weekdayKeys.indexOf(b) + 6) % 7).map((d) => weekdayNames[d]);
		const list = days.length > 1 ? `${days.slice(0, -1).join(", ")} und ${days[days.length - 1]}` : days[0];
		text = {
			daily: n === 1 ? "Täglich" : `Alle ${n} Tage`,
			weekly: `${n === 1 ? "Wöchentlich" : `Alle ${n} Wochen`} am ${list}`,
			monthly: `${n === 1 ? "Monatlich" : `Alle ${n} Monate`} am ${start.getDate()}.`,
			yearly: `${n === 1 ? "Jährlich" : `Alle ${n} Jahre`} am ${start.getDate()}. ${months[start.getMonth()]}`,
		}[rule.frequency];
	}
	if (rule.until) text += `, bis ${date(rule.until)}`;
	else if (rule.count) text += `, ${rule.count} Mal`;
	return text;
}

/** Erinnerung als Text, z. B. „15 Minuten vorher“, „2 Stunden vorher“, „1 Tag vorher“. */
export function reminderText(minutes: number): string {
	if (minutes <= 0) return "Zu Beginn";
	if (minutes % 10080 === 0) return minutes === 10080 ? "1 Woche vorher" : `${minutes / 10080} Wochen vorher`;
	if (minutes % 1440 === 0) return minutes === 1440 ? "1 Tag vorher" : `${minutes / 1440} Tage vorher`;
	if (minutes % 60 === 0) return minutes === 60 ? "1 Stunde vorher" : `${minutes / 60} Stunden vorher`;
	return `${minutes} Minuten vorher`;
}

const dayNames = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];
const hm = (d: Date) => `${String(d.getHours()).padStart(2, "0")}:${String(d.getMinutes()).padStart(2, "0")}`;
const longDay = (d: Date) => `${dayNames[d.getDay()]}, ${d.getDate()}. ${months[d.getMonth()]}`;

/** Zeitraum eines Termins für die Detailansicht. `end` ist exklusiv (ganztägig: 0:00 Uhr des Folgetags). */
export function eventTimeText(start: Date, end: Date, allDay: boolean): string {
	if (allDay) {
		const last = new Date(end.getFullYear(), end.getMonth(), end.getDate() - 1);
		return last <= start ? `${longDay(start)}, ganztägig` : `${longDay(start)} bis ${longDay(last)}, ganztägig`;
	}
	const sameDay = start.toDateString() === end.toDateString();
	return sameDay ? `${longDay(start)}, ${hm(start)} bis ${hm(end)} Uhr` : `${longDay(start)}, ${hm(start)} Uhr bis ${longDay(end)}, ${hm(end)} Uhr`;
}

/** Dateigröße kurz, z. B. „840 KB“ oder „2,4 MB“. */
export function sizeText(bytes: number): string {
	if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
	return `${(bytes / 1024 / 1024).toLocaleString("de-DE", { maximumFractionDigits: 1 })} MB`;
}

/**
 * Wie viele der gewählten Dateien passen noch dazu (höchstens drei Anhänge je Termin)? `rejected` > 0: Hinweis zeigen.
 */
export function attachmentRoom(current: number, adding: number, max = 3): { accepted: number; rejected: number } {
	const accepted = Math.max(0, Math.min(adding, max - current));
	return { accepted, rejected: adding - accepted };
}

/** Reiner Text aus einfacher Formatierung (für Vorschauen und den Ausdruck ohne HTML). */
export function plainText(html: string | null | undefined): string {
	if (!html) return "";
	return html.replace(/<\s*br\s*\/?>|<\/\s*(p|div|li)\s*>/gi, "\n").replace(/<[^>]*>/g, "")
		.replace(/&nbsp;/g, " ").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, "\"").replace(/&amp;/g, "&")
		.replace(/\n{3,}/g, "\n\n").trim();
}

/**
 * Bereinigtes Beschreibungs-HTML (vom Server) für sap.m.FormattedText aufbereiten: dort sind b, i und div nicht erlaubt und
 * würden samt Inhalt verschwinden, deshalb strong, em und p.
 */
export function displayHtml(html: string): string {
	const map: Record<string, string> = { b: "strong", i: "em", div: "p" };
	return html.replace(/<(\/?)(b|i|div)(?=[\s>])/gi, (_m, slash: string, tag: string) => `<${slash}${map[tag.toLowerCase()]}`);
}
