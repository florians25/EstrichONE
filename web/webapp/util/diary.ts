/**
 * Bautagebuch (Tagesdoku): schneller Tagesbericht mit drei Texten (was wurde gemacht, was ist noch zu tun, sonstige Anmerkungen),
 * Fotos und Videos sowie höchstens drei Kurzfragen aus dem Formular „Bautagebuch“ (Verwaltung › Stammdaten). Frühere ausführliche
 * Angaben (Personal, Leistungen, Wetter …) bleiben lesbar. Texte für Liste und Filter, Auswahl der Elemente für den Bericht.
 * Reine Logik ohne UI5, damit sie getestet werden kann.
 */
import type { FormSchema, SchemaField } from "./formSchema";

export interface DiaryStaff { userId?: string | null; name: string; hours?: number | null; role?: string | null }
export interface DiaryWork { roomId?: string | null; room: string; areaSquareMeters?: number | null; screedType?: string | null; thicknessMm?: number | null; note?: string | null }
export interface DiaryDelivery { material: string; quantity?: number | null; unit?: string | null; supplier?: string | null; deliveryNote?: string | null; fileId?: string | null }

export type DiaryPrecipitation = "none" | "light" | "moderate" | "heavy";
export type DiaryWind = "calm" | "light" | "strong" | "storm";

export const precipitationNames: Record<DiaryPrecipitation, string> = { none: "kein", light: "leicht", moderate: "mäßig", heavy: "stark" };
export const windNames: Record<DiaryWind, string> = { calm: "windstill", light: "schwach", strong: "stark", storm: "Sturm" };

/** Standardabschnitte des Bautagebuchs (Schlüssel wie im Formular, Typ „section“) in der Vorgabe-Reihenfolge; Materialeingang und Wetter mit geringer Priorität am Ende. */
export const DIARY_SECTIONS: { key: string; label: string; help?: string }[] = [
	{ key: "worktime", label: "Arbeitszeit und Kolonne" },
	{ key: "staff", label: "Personal vor Ort", help: "Aus der Tagesbesetzung vorbelegt, Stunden änderbar" },
	{ key: "equipment", label: "Geräte und Fahrzeuge" },
	{ key: "work", label: "Ausgeführte Leistungen", help: "Räume und Flächen mit m², Estrichart und Dicke" },
	{ key: "text", label: "Tagesbericht", help: "Was wurde gemacht? Freier Text, Diktat möglich" },
	{ key: "hindrances", label: "Behinderungen und Bedenken", help: "Mit Kennzeichen für die Behinderungsanzeige nach § 6 VOB/B" },
	{ key: "incidents", label: "Besondere Vorkommnisse" },
	{ key: "instructions", label: "Anordnungen des Auftraggebers" },
	{ key: "visitors", label: "Besucher" },
	{ key: "media", label: "Fotos, Videos und Sprachnotizen" },
	{ key: "signature", label: "Unterschrift Bauleiter" },
	{ key: "deliveries", label: "Materialeingang und Lieferscheine" },
	{ key: "weather", label: "Wetter", help: "Wetterlage, Temperatur morgens und mittags, Niederschlag, Wind" },
];

export interface DiaryFormGroup { key: string; label: string; fields: SchemaField[] }

/**
 * Sichtbare Gruppen und Felder für eine Bauakte: aktive Felder, die für ihre Objektart gelten. Ohne Formular (älterer Server)
 * alle Standardabschnitte in der Vorgabe-Reihenfolge. Gruppen ohne sichtbares Feld entfallen.
 */
export function diaryLayout(schema: FormSchema | null | undefined, objectType: string | null | undefined): DiaryFormGroup[] {
	if (!schema?.groups?.length) {
		return [{ key: "tag", label: "Bautagebuch", fields: DIARY_SECTIONS.map((s) => ({ key: s.key, label: s.label, type: "section", path: "", builtin: true, help: s.help ?? null })) }];
	}
	return schema.groups.map((g) => ({
		key: g.key, label: g.label,
		fields: g.fields.filter((f) => !f.inactive && (!f.objectTypes?.length || (!!objectType && f.objectTypes.includes(objectType)))),
	})).filter((g) => g.fields.length > 0);
}

/** Sichtbare Standardabschnitte (Schlüssel). */
export function visibleSections(layout: DiaryFormGroup[]): Set<string> {
	return new Set(layout.flatMap((g) => g.fields.filter((f) => f.type === "section").map((f) => f.key)));
}

/** „07:00:00“ bzw. „07:00“ in Minuten. */
function minutes(time: string | null | undefined): number | null {
	const m = /^(\d{1,2}):(\d{2})/.exec(time ?? "");
	return m ? Number(m[1]) * 60 + Number(m[2]) : null;
}

/** Arbeitsstunden aus Beginn und Ende, abzüglich Pause nach ArbZG (über 6 Std. 30 Min., über 9 Std. 45 Min.), auf Viertelstunden. */
export function workHours(start: string | null | undefined, end: string | null | undefined): number | null {
	const a = minutes(start);
	const b = minutes(end);
	if (a === null || b === null || b <= a) return null;
	const total = b - a;
	const pause = total > 9 * 60 ? 45 : total > 6 * 60 ? 30 : 0;
	return Math.round(((total - pause) / 60) * 4) / 4;
}

export interface PlannedAssignment {
	day: string; bauakteId: string; startTime: string | null; endTime?: string | null; crewName: string | null;
	people: { id: string; name: string }[]; resources: { id: string; name: string; kind?: string }[];
}

export interface DiaryPrefill { staff: DiaryStaff[]; equipment: string[]; crew: string | null; startTime: string | null; endTime: string | null }

/**
 * Vorbelegung aus der Einsatzplanung für Tag und Bauakte: Personen der Tagesbesetzung (ohne Doppelte) mit Stunden aus Beginn und Ende,
 * eingeteilte Fahrzeuge, Pumpen und Maschinen, Kolonne und früheste bzw. späteste Uhrzeit.
 */
export function prefillFromPlanning(assignments: PlannedAssignment[], day: string, bauakteId: string): DiaryPrefill {
	const today = assignments.filter((a) => a.day === day && a.bauakteId === bauakteId)
		.sort((a, b) => (a.startTime ?? "99").localeCompare(b.startTime ?? "99"));
	const starts = today.map((a) => a.startTime).filter((t): t is string => !!t).sort();
	const ends = today.map((a) => a.endTime).filter((t): t is string => !!t).sort();
	const startTime = starts[0] ?? null;
	const endTime = ends[ends.length - 1] ?? null;
	const hours = workHours(startTime, endTime);
	const staff: DiaryStaff[] = [];
	for (const a of today) {
		for (const p of a.people) {
			if (!staff.some((s) => s.userId === p.id)) staff.push({ userId: p.id, name: p.name, hours, role: null });
		}
	}
	const equipment = [...new Set(today.flatMap((a) => a.resources.map((r) => r.name)))];
	return { staff, equipment, crew: today.find((a) => a.crewName)?.crewName ?? null, startTime, endTime };
}

export interface RoomLike { id: string; name: string; floor: string | null; areaSquareMeters: number | null; screedTypeName: string | null; thicknessMillimeters: number | null }

/** Leistung aus einem Raum der Bauakte: Bezeichnung mit Geschoss, Fläche, Estrichart und Dicke. */
export function workFromRoom(room: RoomLike): DiaryWork {
	return {
		roomId: room.id, room: [room.name, room.floor].filter(Boolean).join(" "), areaSquareMeters: room.areaSquareMeters,
		screedType: room.screedTypeName, thicknessMm: room.thicknessMillimeters, note: null,
	};
}

/** Höchstzahl der Kurzfragen im Tagesbericht. */
export const QUICK_QUESTIONS_MAX = 3;

/** Typen, die als Kurzfrage taugen: ja/nein, Zahl, kurze Auswahl, kurzer Text. */
const QUICK_TYPES = new Set(["boolean", "number", "integer", "select", "text"]);

export interface QuickQuestion {
	field: SchemaField;
	/** Nachfragen bei „ja“ (eigene Felder mit „nur bei Ja“ auf diese Frage). */
	followUps: SchemaField[];
}

/**
 * Kurzfragen des Tagesberichts in der Reihenfolge der Stammdaten (keyFields des Formulars „Bautagebuch“): nur aktive eigene Felder
 * kompakter Typen, die für die Objektart gelten, höchstens drei. Ohne Auswahl (älterer Server) keine Kurzfragen.
 */
export function quickQuestions(schema: FormSchema | null | undefined, objectType: string | null | undefined): QuickQuestion[] {
	if (!schema?.groups?.length) return [];
	const fields = diaryLayout(schema, objectType).flatMap((g) => g.fields).filter((f) => f.type !== "section" && !f.builtin);
	const byKey = new Map(fields.map((f) => [f.key, f]));
	return [...new Set(schema.keyFields ?? [])].map((k) => byKey.get(k)).filter((f): f is SchemaField => !!f && QUICK_TYPES.has(f.type) && !f.showIf)
		.slice(0, QUICK_QUESTIONS_MAX).map((field) => ({ field, followUps: fields.filter((f) => f.showIf === field.key) }));
}

/** Eintrag mit Verfasser und Tag (für „Noch zu tun“). */
export interface OpenTasksSource { day: string; createdAt: string; authorUserId: string; openTasks?: string | null }

/**
 * „Noch zu tun“ für die nächste Kolonne: der Text des neuesten Tagesberichts der Bauakte. Hat der neueste Bericht keinen solchen Text,
 * ist nichts mehr offen (die Kolonne hat es erledigt bzw. nichts vermerkt).
 */
export function latestOpenTasks<T extends OpenTasksSource>(entries: T[]): T | null {
	const latest = [...entries].sort((a, b) => b.day.localeCompare(a.day) || b.createdAt.localeCompare(a.createdAt))[0];
	return latest?.openTasks?.trim() ? latest : null;
}

/** Hat der Eintrag Angaben der früheren ausführlichen Erfassung (bleiben erhalten, im Bericht sichtbar)? */
export function hasLegacyDetails(e: DiaryEntryLike & { weather?: string | null; startTime?: string | null; crew?: string | null; hasSignature?: boolean }): boolean {
	return !!(e.staff?.length || e.work?.length || e.deliveries?.length || e.equipment?.length || e.hindrances || e.hindranceNotice || e.concerns
		|| e.incidents || e.instructions || e.visitors || e.weather || e.temperatureNoonCelsius != null || e.precipitation || e.wind || e.startTime || e.crew
		|| e.hasSignature);
}

export interface DiaryEntryLike {
	text: string; openTasks?: string | null; remarks?: string | null; staff?: DiaryStaff[] | null; work?: DiaryWork[] | null; deliveries?: DiaryDelivery[] | null; equipment?: string[] | null;
	hindrances?: string | null; hindranceNotice?: boolean; concerns?: string | null; incidents?: string | null; instructions?: string | null;
	visitors?: string | null; workersPresent?: number | null; temperatureNoonCelsius?: number | null; precipitation?: DiaryPrecipitation | null;
	wind?: DiaryWind | null; values?: Record<string, unknown> | null; hasSignature?: boolean; signedByName?: string | null;
}

const number = (v: number) => v.toLocaleString("de-DE", { maximumFractionDigits: 2 });

/** Kurzinfo der Zeile: Personal mit Stunden, ausgeführte Fläche, Geräte (bewusst ohne Materialeingang und Wetter, geringe Priorität). */
export function diaryFacts(e: DiaryEntryLike): string[] {
	const facts: string[] = [];
	const staff = e.staff ?? [];
	if (staff.length) {
		const hours = staff.reduce((sum, s) => sum + (s.hours ?? 0), 0);
		facts.push(`${staff.length === 1 ? "1 Person" : `${staff.length} Personen`}${hours > 0 ? `, ${number(hours)} Std.` : ""}`);
	} else if (e.workersPresent) {
		facts.push(`${e.workersPresent === 1 ? "1 Person" : `${e.workersPresent} Personen`} vor Ort`);
	}
	const area = (e.work ?? []).reduce((sum, w) => sum + (w.areaSquareMeters ?? 0), 0);
	if (area > 0) facts.push(`${number(area)} m² ausgeführt`);
	else if (e.work?.length) facts.push(e.work.length === 1 ? "1 Leistung" : `${e.work.length} Leistungen`);
	if (e.equipment?.length) facts.push(e.equipment.length === 1 ? "1 Gerät" : `${e.equipment.length} Geräte`);
	return facts;
}

/** Behinderung oder Bedenken vermerkt? */
export function hasHindrance(e: DiaryEntryLike): boolean {
	return !!e.hindrances || !!e.concerns || !!e.hindranceNotice;
}

/** Suchtext für die Filterzeile (alle Texte und Namen des Tages). */
export function diarySearchText(e: DiaryEntryLike): string {
	return [e.text, e.openTasks, e.remarks, e.hindrances, e.concerns, e.incidents, e.instructions, e.visitors, ...(e.staff ?? []).map((s) => s.name),
		...(e.work ?? []).map((w) => w.room), ...(e.deliveries ?? []).map((d) => `${d.material} ${d.deliveryNote ?? ""} ${d.supplier ?? ""}`), ...(e.equipment ?? [])]
		.filter(Boolean).join(" ").toLowerCase();
}

/** Elemente des Bautagebuch-Berichts (Schlüssel wie beim Server) mit Beschriftung im Druckdialog. */
export const REPORT_PARTS: { key: string; label: string }[] = [
	{ key: "text", label: "Was wurde gemacht, noch zu tun, Anmerkungen" },
	{ key: "values", label: "Kurzfragen und Baustellenwerte" },
	{ key: "photos", label: "Fotos und Videos" },
	{ key: "worktime", label: "Arbeitszeit und Kolonne" },
	{ key: "staff", label: "Personal vor Ort" },
	{ key: "equipment", label: "Geräte und Fahrzeuge" },
	{ key: "work", label: "Ausgeführte Leistungen" },
	{ key: "hindrances", label: "Behinderungen und Bedenken" },
	{ key: "incidents", label: "Besondere Vorkommnisse" },
	{ key: "instructions", label: "Anordnungen des Auftraggebers" },
	{ key: "visitors", label: "Besucher" },
	{ key: "signature", label: "Unterschrift Bauleiter" },
	{ key: "summary", label: "Übersicht mit Summen (bei Zeiträumen)" },
	{ key: "deliveries", label: "Materialeingang (kompakt)" },
	{ key: "weather", label: "Wetter (kompakt in einer Zeile)" },
];

/** Schnellauswahl im Druckdialog. */
export const REPORT_PRESETS: Record<string, { label: string; parts: string[] }> = {
	all: { label: "Alles", parts: REPORT_PARTS.map((p) => p.key) },
	texts: { label: "Nur Texte und Kurzfragen", parts: ["text", "values", "summary"] },
	staffWork: { label: "Nur Personal und Leistungen", parts: ["worktime", "staff", "work", "summary"] },
	noPhotos: { label: "Alles ohne Fotos", parts: REPORT_PARTS.map((p) => p.key).filter((k) => k !== "photos") },
};

export interface ReportRequest { kind: "tagebuch" | "behinderungen"; from?: string | null; to?: string | null; parts: string[]; pagePerDay?: boolean; store?: boolean }

/** Adresse des Berichts (relativ zu /api/v1). Alle Elemente: ohne „parts“ (Server nimmt alle). */
export function reportPath(bauakteId: string, r: ReportRequest): string {
	const q = new URLSearchParams();
	if (r.kind === "behinderungen") q.set("kind", "behinderungen");
	if (r.from) q.set("from", r.from);
	if (r.to) q.set("to", r.to);
	if (r.kind === "tagebuch" && r.parts.length < REPORT_PARTS.length) q.set("parts", r.parts.join(","));
	if (r.pagePerDay) q.set("pagePerDay", "true");
	if (r.store) q.set("store", "true");
	const query = q.toString();
	return `bauakten/${bauakteId}/diary/report.pdf${query ? `?${query}` : ""}`;
}

/** Wert eines eigenen Feldes lesbar (Liste, Bericht in der Web-Anzeige). */
export function customValueText(field: SchemaField, value: unknown, lists: FormSchema["lists"] | undefined): string | null {
	if (value === null || value === undefined || value === "") return null;
	if (typeof value === "boolean") return value ? "ja" : "nein";
	if (Array.isArray(value)) return value.length === 0 ? null : value.length === 1 ? "1 Foto" : `${value.length} Fotos`;
	if (typeof value === "number") return `${number(value)}${field.unit ? ` ${field.unit}` : ""}`;
	const text = String(value);
	if (field.type === "select" && field.list) return lists?.[field.list]?.find((o) => o.key === text)?.label ?? text;
	if (field.type === "date" && /^\d{4}-\d{2}-\d{2}$/.test(text)) return `${text.slice(8, 10)}.${text.slice(5, 7)}.${text.slice(0, 4)}`;
	if (field.type === "time") return `${text.slice(0, 5)} Uhr`;
	return `${text}${field.unit ? ` ${field.unit}` : ""}`;
}

/** Pflichtfelder ohne Wert (eigene Felder und die Standardabschnitte Wetter, Tagesbericht, Personal, Leistungen). */
export function missingRequired(layout: DiaryFormGroup[], entry: DiaryEntryLike & { weather?: string | null }): string[] {
	const missing: string[] = [];
	for (const f of layout.flatMap((g) => g.fields).filter((x) => x.required)) {
		if (f.type === "section") {
			const empty = f.key === "weather" ? !entry.weather : f.key === "text" ? !entry.text?.trim() : f.key === "staff" ? !(entry.staff ?? []).length
				: f.key === "work" ? !(entry.work ?? []).length : f.key === "deliveries" ? !(entry.deliveries ?? []).length
				: f.key === "equipment" ? !(entry.equipment ?? []).length : f.key === "signature" ? !entry.hasSignature : false;
			if (empty) missing.push(f.label);
			continue;
		}
		const v = entry.values?.[f.key];
		if (v === null || v === undefined || v === "" || (Array.isArray(v) && v.length === 0)) missing.push(f.label);
	}
	return missing;
}

/** Eintrag mit Status-Angaben (Unterschrift, Prüfvermerk). */
export interface DiaryStatusSource extends DiaryEntryLike { reviewedAt?: string | null }

export type DiaryStatusKey = "review" | "reviewed" | "signed" | "synced";

/** Status je Tag in der Übersicht: Text und Farbe (UI5 ValueState). */
export const diaryStatusView: Record<DiaryStatusKey, { text: string; state: "Warning" | "Success" | "Information" | "None"; icon: string }> = {
	review: { text: "Bitte prüfen", state: "Warning", icon: "sap-icon://alert" },
	reviewed: { text: "Geprüft", state: "Success", icon: "sap-icon://accept" },
	signed: { text: "Unterschrieben", state: "Information", icon: "sap-icon://signature" },
	synced: { text: "Übertragen", state: "None", icon: "sap-icon://upload-to-cloud" },
};

/**
 * Prüfen lohnt sich, wenn der Tag Behinderungen, Bedenken oder besondere Vorkommnisse nennt oder eine Kurzfrage zur Behinderung mit „ja“
 * beantwortet ist (Schlüssel mit „behinder“, mandantenneutral über den Feldschlüssel).
 */
export function needsReview(e: DiaryStatusSource): boolean {
	const flagged = Object.entries(e.values ?? {}).some(([k, v]) => /behinder/i.test(k) && v === true);
	return hasHindrance(e) || !!e.incidents || flagged;
}

/** Status: geprüft vor „bitte prüfen“ vor unterschrieben vor übertragen (alles am Server ist übertragen). */
export function diaryStatus(e: DiaryStatusSource): DiaryStatusKey {
	if (e.reviewedAt) return "reviewed";
	if (needsReview(e)) return "review";
	return e.hasSignature ? "signed" : "synced";
}

/** Personen des Tages (Personal, sonst leer) für Filter und Spalte. */
export function staffNames(e: DiaryEntryLike): string[] {
	return [...new Set((e.staff ?? []).map((s) => s.name.trim()).filter(Boolean))];
}

/** Gekürzter Text für Tabellenspalten (erste Zeilen, höchstens max Zeichen). */
export function shorten(text: string | null | undefined, max = 120): string {
	const t = (text ?? "").replace(/\s+/g, " ").trim();
	return t.length > max ? `${t.slice(0, max - 1).trimEnd()} …` : t;
}

/** Felder der Tagesbericht-Erfassung (Verwaltung › Stammdaten › Tagesbericht). */
export type DailyReportFieldKey = "text" | "media" | "openTasks" | "remarks" | "staff" | "hindrances" | "weather";

export interface DailyReportField { key: DailyReportFieldKey; visible: boolean; required: boolean; label: string; placeholder?: string | null }

export interface DailyReportConfig { fields: DailyReportField[]; phrases: string[]; webSections: string[]; isDefault?: boolean }

/** Vorgabe wie der Server (bisheriges Verhalten): drei Texte mit Fotos und Videos; Personal, Behinderungen und Wetter aus. */
export const DAILY_REPORT_DEFAULT: DailyReportConfig = {
	fields: [
		{ key: "text", visible: true, required: true, label: "Was wurde gemacht?", placeholder: "Zum Beispiel Estrich im EG eingebracht, 65 mm" },
		{ key: "media", visible: true, required: false, label: "Fotos und Videos", placeholder: null },
		{ key: "openTasks", visible: true, required: false, label: "Was ist noch zu tun?", placeholder: "Für den nächsten Tag oder Einsatz" },
		{ key: "remarks", visible: true, required: false, label: "Sonstige Anmerkungen", placeholder: "Optional" },
		{ key: "staff", visible: false, required: false, label: "Personal und Stunden", placeholder: null },
		{ key: "hindrances", visible: false, required: false, label: "Behinderungen", placeholder: "Zum Beispiel Zufahrt gesperrt, Vorgewerk nicht fertig" },
		{ key: "weather", visible: false, required: false, label: "Wetter", placeholder: null },
	],
	phrases: ["Estrich eingebracht", "Randdämmstreifen gesetzt", "Folie verlegt", "Aufheizen begonnen", "CM-Messung durchgeführt", "Baustelle nicht frei",
		"Wartezeit wegen Vorgewerk", "Material angeliefert"],
	webSections: ["staff", "work", "hindrances", "instructions", "incidents", "remarks", "deliveries", "weather"],
	isDefault: true,
};

/** Zusatzangaben im Web-Bautagebuch mit Beschriftung; Wetter und Materialeingang stehen eingeklappt. */
export const WEB_SECTIONS: { key: string; label: string; collapsed?: boolean }[] = [
	{ key: "staff", label: "Personal und Stunden" },
	{ key: "work", label: "Leistungen und Tätigkeiten" },
	{ key: "hindrances", label: "Behinderungen, Bedenken und Mängel" },
	{ key: "instructions", label: "Anordnungen und Besonderheiten" },
	{ key: "incidents", label: "Besondere Vorkommnisse" },
	{ key: "remarks", label: "Bemerkungen" },
	{ key: "equipment", label: "Geräte und Fahrzeuge" },
	{ key: "visitors", label: "Besucher" },
	{ key: "deliveries", label: "Materialeingang und Lieferscheine", collapsed: true },
	{ key: "weather", label: "Wetter", collapsed: true },
];

/** Wirksame Einstellung (fehlt beim älteren Server oder unvollständig: Vorgabe je Feld). */
export function dailyReportOf(config: Partial<DailyReportConfig> | null | undefined): DailyReportConfig {
	if (!config) return DAILY_REPORT_DEFAULT;
	const fields = DAILY_REPORT_DEFAULT.fields.map((d) => {
		const f = config.fields?.find((x) => x.key === d.key);
		if (!f) return d;
		const visible = d.key === "text" || f.visible;
		return { key: d.key, visible, required: d.key === "text" || (visible && f.required), label: f.label?.trim() || d.label, placeholder: f.placeholder?.trim() || null };
	});
	return { fields, phrases: config.phrases ?? DAILY_REPORT_DEFAULT.phrases, webSections: config.webSections ?? DAILY_REPORT_DEFAULT.webSections,
		isDefault: config.isDefault ?? false };
}

/** Feld der Erfassung (immer vorhanden). */
export function reportField(config: DailyReportConfig, key: DailyReportFieldKey): DailyReportField {
	return config.fields.find((f) => f.key === key) ?? DAILY_REPORT_DEFAULT.fields.find((f) => f.key === key)!;
}
