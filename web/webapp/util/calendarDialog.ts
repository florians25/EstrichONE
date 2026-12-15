/**
 * Termin anlegen oder bearbeiten (Terminkalender, Teamplaner, Kolonnenplan „Termin ohne Bauvorhaben“): Kalender,
 * Terminart, ganztägig, Beginn/Ende, Wiederholung (täglich, wöchentlich mit Wochentagen, monatlich, jährlich; bis Datum
 * oder Anzahl), Teilnehmer und Kolonnen, Bezug zur Bauakte, Ort, Farbe, Beschreibung. Bei Serien: nur dieser Termin,
 * dieser und alle folgenden oder die ganze Serie.
 *
 * Art „Einsatz (Baustelle)“ (Recht „Einsätze planen“): Bauakte, Tag und Zeit, eingeteilte Mitarbeiter, Kolonne, Geräte
 * und Tätigkeit. Gespeichert wird ein Einsatz der Baustellenplanung (kein Kalendertermin), der sofort in der Bauakte,
 * im Wochenplan, in der Plantafel und im Kalender steht.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Input from "sap/m/Input";
import TextArea from "sap/m/TextArea";
import DatePicker from "sap/m/DatePicker";
import TimePicker from "sap/m/TimePicker";
import Select from "sap/m/Select";
import MultiComboBox from "sap/m/MultiComboBox";
import Switch from "sap/m/Switch";
import CheckBox from "sap/m/CheckBox";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import Text from "sap/m/Text";
import StepInput from "sap/m/StepInput";
import HBox from "sap/m/HBox";
import Link from "sap/m/Link";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import { showToast } from "./toast";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import EventBus from "sap/ui/core/EventBus";
import type Control from "sap/ui/core/Control";
import { del, get, post, problemMessage, put } from "./api";
import { bauakteInput } from "./forms";
import ColorDots from "../control/ColorDots";
import { assignmentProblem, assignmentRequest, colorName, palette } from "./calendarColors";
import { absenceKinds, assignmentKinds, offeredAssignmentKinds } from "./labels";
import { uuidv7 } from "./ids";
import { navTo } from "./navigation";
import { session } from "./session";
import type { AssignmentKind, AssignmentView, CrewResponse, PlanningRange, ResourceResponse } from "./models";
import {
	attendeeResponses, calendarEventKinds, frequencies, localIso, parseLocal, reminderOptions, weekdayOf, weekdays,
	type AttendeeResponse, type CalendarCategory, type CalendarEditScope, type CalendarEventDetail, type CalendarEventKind, type CalendarResponse,
	type RecurrenceFrequency, type Weekday,
} from "./planningModels";

export const calendarChanged = () => {
	EventBus.getInstance().publish("estrichone", "calendarChanged");
	EventBus.getInstance().publish("estrichone", "planningChanged");
};

let calendarCache: Promise<CalendarResponse[]> | null = null;
export function calendars(force = false): Promise<CalendarResponse[]> {
	if (force || !calendarCache) {
		calendarCache = get<CalendarResponse[]>("calendar/calendars");
		calendarCache.catch(() => { calendarCache = null; });
	}
	return calendarCache;
}

let categoryCache: Promise<CalendarCategory[]> | null = null;
/** Kategorien mit Farbe (aktive; mit `all` auch inaktive, für die Pflege). */
export function calendarCategories(force = false): Promise<CalendarCategory[]> {
	if (force || !categoryCache) {
		categoryCache = get<CalendarCategory[]>("calendar/categories").catch(() => [] as CalendarCategory[]);
	}
	return categoryCache;
}

/** Kalenderfarben (zwölf gut unterscheidbare Farben, lesbar nach WCAG), siehe `calendarColors`. */
export { palette };

/** Art „Einsatz (Baustelle)“ im Termindialog: legt einen Einsatz der Baustellenplanung an. */
export const ASSIGNMENT_KIND = "assignment";

/** Bei Serien fragen, was gelten soll. `null` = abgebrochen. */
export function askScope(action: string): Promise<CalendarEditScope | null> {
	const only = "Nur dieser Termin";
	const following = "Dieser und alle folgenden";
	const series = "Ganze Serie";
	return new Promise((resolve) => {
		MessageBox.show(`${action}: Für welche Termine der Serie?`, {
			title: "Wiederkehrender Termin", icon: MessageBox.Icon.QUESTION,
			actions: [only, following, series, MessageBox.Action.CANCEL], emphasizedAction: only,
			onClose: (choice: string | null) => resolve(choice === only ? "occurrence" : choice === following ? "following" : choice === series ? "series" : null),
		});
	});
}

export interface EventDefaults {
	start: Date;
	end: Date;
	allDay?: boolean;
	calendarId?: string;
	title?: string;
	kind?: CalendarEventKind;
	categoryId?: string;
	participantUserIds?: string[];
	crewIds?: string[];
	bauakte?: { id: string; label: string };
	/** Mit Art „Einsatz (Baustelle)“ öffnen (nur mit Recht „Einsätze planen“). */
	assignment?: boolean;
}

/** Status je Person am Tag: schon eingeteilt (wo) oder abwesend; sonst frei. */
function dayStatus(day: string, range: PlanningRange | null): Map<string, string> {
	const status = new Map<string, string>();
	for (const a of range?.assignments ?? []) {
		if (a.day === day) for (const p of a.people) status.set(p.id, `eingeteilt: ${a.crewName ?? a.bauakteTitle}`);
	}
	for (const a of range?.absences ?? []) {
		if (a.from <= day && day <= a.to) status.set(a.userId, a.kind === "sick" ? "abwesend" : absenceKinds[a.kind] ?? "abwesend");
	}
	return status;
}

const pad = (n: number) => String(n).padStart(2, "0");
const day = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const clock = (d: Date) => `${pad(d.getHours())}:${pad(d.getMinutes())}:00`;
/** Art des Kalenders als Zusatztext in Auswahllisten. */
export const calendarKindText = (c: CalendarResponse): string =>
	c.kind === "personal" ? `${c.isPrivate ? "privat" : "persönlich"}${c.ownerName ? `, ${c.ownerName}` : ""}`
		: c.kind === "crew" ? "Kolonne" : c.kind === "resource" ? "Fahrzeug oder Gerät" : "gemeinsam";

/** Externe Teilnehmer: E-Mail-Adressen, getrennt durch Komma, Semikolon oder Zeilenumbruch. */
export function parseEmails(text: string): string[] {
	return [...new Set(text.split(/[\s,;]+/).map((x) => x.trim()).filter(Boolean))];
}
const emailPattern = /^[^@\s]+@[^@\s]+\.[^@\s]+$/;

const combine = (dayValue: string, timeValue: string | null) => parseLocal(`${dayValue}T${timeValue || "00:00:00"}`);

/**
 * Termin bearbeiten. `eventId` + `occurrenceDate` öffnen ein Vorkommen; ohne `eventId` wird angelegt.
 * Liefert true, wenn gespeichert oder gelöscht wurde.
 */
export async function openEventDialog(options: { eventId?: string; occurrenceDate?: string | null; occurrenceStart?: string; defaults?: EventDefaults }): Promise<boolean> {
	const [all, crewList, people, categoryList] = await Promise.all([calendars(), get<CrewResponse[]>("planning/crews").catch(() => [] as CrewResponse[]),
		session.people(), calendarCategories()]);
	const writable = all.filter((c) => c.canEdit && c.isActive);
	let detail: CalendarEventDetail | null = null;
	if (options.eventId) {
		try {
			detail = await get<CalendarEventDetail>(`calendar/events/${options.eventId}`);
		} catch (error) {
			MessageBox.error(problemMessage(error));
			return false;
		}
	}
	if (!detail && writable.length === 0) {
		MessageBox.information("Sie haben keinen Kalender, in den Sie Termine eintragen dürfen.");
		return false;
	}
	const readOnly = !!detail && !detail.canEdit;
	const recurringOccurrence = !!detail && detail.recurrence.frequency !== "none" && !!options.occurrenceDate;

	// Anfangswerte: bei einem Vorkommen dessen Zeit (die Serie beginnt evtl. früher).
	const d = options.defaults;
	let start = detail ? parseLocal(detail.start) : d?.start ?? new Date();
	let end = detail ? parseLocal(detail.end) : d?.end ?? new Date(start.getTime() + 3600_000);
	if (detail && options.occurrenceStart) {
		const duration = end.getTime() - start.getTime();
		start = parseLocal(options.occurrenceStart);
		end = new Date(start.getTime() + duration);
	}
	const allDayInitial = detail?.allDay ?? d?.allDay ?? false;
	if (allDayInitial) end = new Date(end.getTime() - 86400_000); // Anzeige: letzter Tag einschließlich

	const id = `evt${Date.now()}`;
	const title = new Input(`${id}-title`, { value: detail?.title ?? d?.title ?? "", width: "100%", maxLength: 200, placeholder: "z. B. Baubesprechung" });
	const calendar = new Select(`${id}-calendar`, { width: "100%" });
	for (const c of (readOnly ? all : writable)) calendar.addItem(new ListItem({ key: c.id, text: c.name, additionalText: calendarKindText(c) }));
	calendar.setSelectedKey(detail?.calendarId ?? d?.calendarId ?? writable.find((c) => c.kind === "shared")?.id ?? writable[0]?.id ?? "");
	const kind = new Select(`${id}-kind`, { width: "100%" });
	// Neuer Eintrag mit Planungsrecht: zuerst die Art „Einsatz (Baustelle)“.
	const canPlan = !detail && session.has("planning.manage") && session.moduleOn("planning");
	if (canPlan) kind.addItem(new ListItem({ key: ASSIGNMENT_KIND, text: "Einsatz (Baustelle)", icon: "sap-icon://building" }));
	for (const [key, k] of Object.entries(calendarEventKinds)) kind.addItem(new ListItem({ key, text: k.text, icon: k.icon }));
	kind.setSelectedKey(canPlan && d?.assignment ? ASSIGNMENT_KIND : detail?.kind ?? d?.kind ?? "appointment");
	const allDay = new Switch(`${id}-allday`, { state: allDayInitial, customTextOn: " ", customTextOff: " " });
	const startDay = new DatePicker(`${id}-startday`, { value: day(start), valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", width: "100%" });
	const startTime = new TimePicker(`${id}-starttime`, { value: clock(start), valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 5, width: "100%", support2400: false });
	const endDay = new DatePicker(`${id}-endday`, { value: day(end), valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", width: "100%" });
	const endTime = new TimePicker(`${id}-endtime`, { value: clock(end), valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 5, width: "100%", support2400: false });

	const rule = detail?.recurrence ?? { frequency: "none" as RecurrenceFrequency, interval: 1, weekdays: null, until: null, count: null };
	const frequency = new Select(`${id}-freq`, { width: "100%" });
	for (const [key, text] of Object.entries(frequencies)) frequency.addItem(new Item({ key, text }));
	frequency.setSelectedKey(rule.frequency);
	const interval = new StepInput(`${id}-interval`, { value: rule.interval || 1, min: 1, max: 99, width: "8rem", description: "" });
	const days = new MultiComboBox(`${id}-weekdays`, { width: "100%", placeholder: "Wochentage" });
	for (const w of weekdays) days.addItem(new Item({ key: w.key, text: w.text }));
	days.setSelectedKeys(rule.weekdays?.length ? rule.weekdays : [weekdayOf(start)]);
	const endMode = new Select(`${id}-endmode`, { width: "100%" });
	endMode.addItem(new Item({ key: "never", text: "Ohne Ende" }));
	endMode.addItem(new Item({ key: "until", text: "Bis zum Datum" }));
	endMode.addItem(new Item({ key: "count", text: "Nach Anzahl Terminen" }));
	endMode.setSelectedKey(rule.until ? "until" : rule.count ? "count" : "never");
	const until = new DatePicker(`${id}-until`, { value: rule.until ?? "", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", width: "100%" });
	const count = new StepInput(`${id}-count`, { value: rule.count ?? 10, min: 1, max: 999, width: "8rem" });

	const participants = new MultiComboBox(`${id}-people`, { width: "100%", placeholder: "Mitarbeiter einladen" });
	for (const p of people.filter((x) => x.isActive)) participants.addItem(new Item({ key: p.id, text: p.displayName }));
	participants.setSelectedKeys(detail?.participantUserIds ?? d?.participantUserIds ?? []);
	const crews = new MultiComboBox(`${id}-crews`, { width: "100%", placeholder: "Kolonnen einladen" });
	for (const c of crewList.filter((x) => x.isActive)) crews.addItem(new Item({ key: c.id, text: c.name }));
	crews.setSelectedKeys(detail?.crewIds ?? d?.crewIds ?? []);
	const bauakte = bauakteInput(`${id}-bauakte`, detail?.bauakteId ?? d?.bauakte?.id ?? null, d?.bauakte?.label ?? (detail?.bauakteId ? "verknüpfte Bauakte" : undefined));
	const location = new Input(`${id}-location`, { value: detail?.location ?? "", width: "100%", maxLength: 300, placeholder: "Ort oder Adresse" });
	// Kategorie mit Farbe: Farbe der Kachel ist die eigene Terminfarbe, sonst die Kategoriefarbe, sonst die Kalenderfarbe.
	const category = new Select(`${id}-category`, { width: "100%", forceSelection: false, showSecondaryValues: true });
	category.addItem(new ListItem({ key: "", text: "Keine Kategorie" }));
	const categoryOptions = [...categoryList];
	if (detail?.categoryId && !categoryOptions.some((c) => c.id === detail?.categoryId)) {
		categoryOptions.push({ id: detail.categoryId, name: detail.categoryName ?? "Kategorie", color: detail.categoryColor ?? "#5D6D7E", sortOrder: 9999, isActive: false, version: 0 });
	}
	for (const c of categoryOptions) category.addItem(new ListItem({ key: c.id, text: c.name, additionalText: colorName(c.color) }));
	category.setSelectedKey(detail?.categoryId ?? d?.categoryId ?? "");
	const calendarColor = () => all.find((c) => c.id === calendar.getSelectedKey())?.displayColor ?? all.find((c) => c.id === calendar.getSelectedKey())?.color ?? "";
	const categoryColor = () => categoryOptions.find((c) => c.id === category.getSelectedKey())?.color ?? null;
	const noneText = () => categoryColor() ? "Farbe der Kategorie" : "Farbe des Kalenders";
	const color = new ColorDots(`${id}-color`, { selectedKey: detail?.color ?? "", noneText: noneText(), noneColor: categoryColor() ?? calendarColor(), label: "Farbe des Termins" });
	const syncNone = () => { color.setProperty("noneColor", categoryColor() ?? calendarColor()); color.setProperty("noneText", noneText()); };
	calendar.attachChange(syncNone);
	category.attachChange(syncNone);
	const reminders = new MultiComboBox(`${id}-reminders`, { width: "100%", placeholder: "Keine Erinnerung" });
	for (const r of reminderOptions) reminders.addItem(new Item({ key: r.key, text: r.text }));
	const ownReminders = (detail?.reminderMinutes ?? (detail ? [] : allDayInitial ? [] : [15])).map(String);
	for (const extra of ownReminders.filter((k) => !reminderOptions.some((r) => r.key === k))) {
		reminders.addItem(new Item({ key: extra, text: `${extra} Minuten vorher` }));
	}
	reminders.setSelectedKeys(ownReminders);
	const externals = new TextArea(`${id}-externals`, {
		value: (detail?.externalAttendees ?? []).join(", "), rows: 1, growing: true, growingMaxLines: 4, width: "100%",
		placeholder: "E-Mail-Adressen, durch Komma getrennt",
	});
	const sendInvitations = new CheckBox(`${id}-invite`, { text: "Einladung per E-Mail senden (mit Kalenderdatei)", selected: false });
	const attendeeText = new Text({
		text: (detail?.attendees ?? []).map((a) => `${a.name}: ${attendeeResponses[a.response]?.text ?? a.response}`).join("\n"),
		visible: (detail?.attendees ?? []).length > 0,
	});
	const attendeeLabel = new Label({ text: "Antworten", visible: (detail?.attendees ?? []).length > 0 });
	const description = new TextArea(`${id}-description`, { value: detail?.description ?? "", rows: 3, width: "100%", maxLength: 4000, growing: true, growingMaxLines: 10 });
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });

	// ---- Einsatz (Baustelle) -------------------------------------------------------------------------------
	const assignmentId = uuidv7();
	let assignmentSaved = false;
	const resources = canPlan ? await get<ResourceResponse[]>("planning/resources").catch(() => [] as ResourceResponse[]) : [];
	const assignKind = new Select(`${id}-akind`, { width: "100%" });
	for (const [key, k] of offeredAssignmentKinds((m) => session.moduleOn(m))) assignKind.addItem(new ListItem({ key, text: k.text, icon: k.icon }));
	assignKind.setSelectedKey("screed");
	const activity = new Input(`${id}-activity`, { value: assignmentKinds.screed.activity, width: "100%", maxLength: 200, placeholder: "z. B. Estrich einbringen EG",
		showSuggestion: true, suggestionItems: Object.values(assignmentKinds).filter((k) => k.activity).map((k) => new Item({ key: k.activity, text: k.activity })) });
	assignKind.attachChange(() => {
		// Tätigkeit mitführen, solange sie noch der Vorgabe einer Art entspricht.
		const text = activity.getValue().trim();
		if (!text || Object.values(assignmentKinds).some((k) => k.activity === text)) activity.setValue(assignmentKinds[assignKind.getSelectedKey() as AssignmentKind]?.activity ?? "");
	});
	const crew = new Select(`${id}-crew`, { width: "100%", forceSelection: false });
	crew.addItem(new Item({ key: "", text: "Keine Kolonne" }));
	for (const c of crewList.filter((x) => x.isActive)) crew.addItem(new Item({ key: c.id, text: c.name }));
	crew.setSelectedKey("");
	const staff = new MultiComboBox(`${id}-staff`, { width: "100%", placeholder: "Mitarbeiter einteilen", showSecondaryValues: true });
	const vehicles = new MultiComboBox(`${id}-vehicles`, { width: "100%", placeholder: "Fahrzeuge und Geräte" });
	for (const r of resources.filter((x) => x.isActive)) vehicles.addItem(new Item({ key: r.id, text: r.name }));
	const assignNotes = new TextArea(`${id}-anotes`, { rows: 2, width: "100%", maxLength: 2000, growing: true, growingMaxLines: 6, placeholder: "Hinweise für die Baustelle" });
	const assignInfo = new MessageStrip({ type: "Information", showIcon: true,
		text: "Wird als Einsatz der Baustellenplanung gespeichert und steht sofort in der Bauakte, im Wochenplan, in der Plantafel und im Kalender." });
	const assignWarnings = new MessageStrip({ type: "Warning", showIcon: true, visible: false });
	let range: PlanningRange | null = null;
	let staffDay = "";
	/** Mitarbeiter mit Status des Tages (frei, eingeteilt, abwesend); gewählte bleiben gewählt. */
	const loadStaff = async () => {
		const dayValue = startDay.getValue();
		if (!canPlan || !dayValue || dayValue === staffDay) return;
		staffDay = dayValue;
		range = await get<PlanningRange>("planning/range", { from: dayValue, to: dayValue }).catch(() => null);
		const status = dayStatus(dayValue, range);
		const chosen = staff.getSelectedKeys();
		staff.destroyItems();
		for (const p of people.filter((x) => x.isActive)) staff.addItem(new ListItem({ key: p.id, text: p.displayName, additionalText: status.get(p.id) ?? "frei" }));
		staff.setSelectedKeys(chosen);
	};
	crew.attachChange(() => {
		// Noch niemand eingeteilt: Stammbesetzung bzw. Besetzung der Kolonne am Tag vorschlagen.
		const crewId = crew.getSelectedKey();
		if (!crewId || staff.getSelectedKeys().length) return;
		const sameDay = (range?.assignments ?? []).filter((a: AssignmentView) => a.crewId === crewId && a.day === startDay.getValue());
		staff.setSelectedKeys(sameDay.length ? [...new Set(sameDay.flatMap((a) => a.people.map((x) => x.id)))] : crewList.find((c) => c.id === crewId)?.memberUserIds ?? []);
	});
	const isAssignment = () => kind.getSelectedKey() === ASSIGNMENT_KIND;

	const intervalBox = new HBox({ alignItems: "Center", items: [interval] });
	const intervalLabel = new Label({ text: "Alle", labelFor: interval });
	const daysLabel = new Label({ text: "An Wochentagen", labelFor: days });
	const endLabel = new Label({ text: "Ende der Wiederholung", labelFor: endMode });
	const untilLabel = new Label({ text: "Letzter Tag", labelFor: until });
	const countLabel = new Label({ text: "Anzahl", labelFor: count });

	const unitText: Record<string, string> = { daily: "Tage", weekly: "Wochen", monthly: "Monate", yearly: "Jahre" };
	const refresh = () => {
		const timed = !allDay.getState();
		startTime.setVisible(timed);
		endTime.setVisible(timed);
		const planning = isAssignment();
		for (const c of eventRows) c.setVisible(!planning);
		for (const c of assignmentRows) c.setVisible(planning);
		attendeeLabel.setVisible(!planning && (detail?.attendees ?? []).length > 0);
		attendeeText.setVisible(!planning && (detail?.attendees ?? []).length > 0);
		bauakteLabel.setText(planning ? "Bauakte (BV)" : "Bauakte (optional)");
		bauakteLabel.setRequired(planning);
		// Ein Einsatz gilt für einen Tag: Ende nur als Uhrzeit.
		endDay.setVisible(!planning);
		endLabel2.setVisible(!planning || timed);
		endPair.setVisible(!planning || timed);
		endLabel2.setRequired(!planning);
		dialogTitle();
		if (planning) void loadStaff();
		const f = planning ? "none" : frequency.getSelectedKey() as RecurrenceFrequency;
		const repeating = f !== "none";
		for (const c of [intervalBox, intervalLabel, endMode, endLabel]) c.setVisible(repeating);
		interval.setDescription(unitText[f] ?? "");
		days.setVisible(f === "weekly");
		daysLabel.setVisible(f === "weekly");
		const mode = endMode.getSelectedKey();
		until.setVisible(repeating && mode === "until");
		untilLabel.setVisible(repeating && mode === "until");
		count.setVisible(repeating && mode === "count");
		countLabel.setVisible(repeating && mode === "count");
	};
	allDay.attachChange(refresh);
	kind.attachChange(refresh);
	frequency.attachChange(refresh);
	endMode.attachChange(refresh);
	startDay.attachChange(() => {
		// Ende mitziehen, wenn es vor dem Beginn läge.
		if (endDay.getValue() < startDay.getValue()) endDay.setValue(startDay.getValue());
		if (isAssignment()) void loadStaff();
	});

	const pair = (a: DatePicker, b: TimePicker) => new HBox({ items: [a, b], renderType: "Bare", width: "100%" }).addStyleClass("eoDateTimePair");
	/** Zeilen nur für Termine bzw. nur für Einsätze (Label und Feld werden gemeinsam ein- und ausgeblendet). */
	const eventRows: (Label | Control)[] = [];
	const assignmentRows: (Label | Control)[] = [];
	const row = (list: (Label | Control)[], text: string, control: Control, required = false): (Label | Control)[] => {
		const label = new Label({ text, labelFor: control, required });
		list.push(label, control);
		return [label, control];
	};
	const bauakteLabel = new Label({ text: "Bauakte (optional)", labelFor: bauakte.control });
	const startPair = pair(startDay, startTime);
	const endLabel2 = new Label({ text: "Ende", labelFor: endDay, required: true });
	const endPair = pair(endDay, endTime);
	const form = new SimpleForm({
		editable: !readOnly, layout: "ResponsiveGridLayout", labelSpanXL: 4, labelSpanL: 4, labelSpanM: 4, labelSpanS: 12, columnsL: 1, columnsM: 1,
		singleContainerFullSize: true,
		content: [
			new Label({ text: "Art", labelFor: kind }), kind,
			...row(eventRows, "Titel", title, true),
			...row(eventRows, "Kalender", calendar, true),
			bauakteLabel, bauakte.control,
			...row(assignmentRows, "Einsatzart", assignKind, true),
			new Label({ text: "Ganztägig", labelFor: allDay }), allDay,
			new Label({ text: "Beginn", labelFor: startDay, required: true }), startPair,
			endLabel2, endPair,
			...row(assignmentRows, "Tätigkeit", activity, true),
			...row(assignmentRows, "Mitarbeiter (wer)", staff),
			...row(assignmentRows, "Kolonne", crew),
			...row(assignmentRows, "Fahrzeuge und Geräte", vehicles),
			...row(assignmentRows, "Hinweise", assignNotes),
			...row(eventRows, "Wiederholung", frequency),
			intervalLabel, intervalBox,
			daysLabel, days,
			endLabel, endMode,
			untilLabel, until,
			countLabel, count,
			...row(eventRows, "Teilnehmer", participants),
			...row(eventRows, "Kolonnen", crews),
			attendeeLabel, attendeeText,
			...row(eventRows, "Externe Teilnehmer", externals),
			new Label({ text: "", visible: !readOnly }), sendInvitations,
			...row(eventRows, "Erinnerung (Push)", reminders),
			...row(eventRows, "Ort", location),
			...row(eventRows, "Kategorie", category),
			...row(eventRows, "Farbe", color),
			...row(eventRows, "Beschreibung", description),
		],
	});
	eventRows.push(sendInvitations);
	if (readOnly) {
		sendInvitations.setVisible(false);
		color.setProperty("enabled", false);
		for (const c of [title, calendar, kind, allDay, startDay, startTime, endDay, endTime, frequency, interval, days, endMode, until, count, participants, crews,
			bauakte.control, location, description, externals, reminders, category]) {
			(c as unknown as { setEnabled?: (v: boolean) => void; setEditable?: (v: boolean) => void }).setEditable?.(false);
			if (c instanceof Select || c instanceof Switch) c.setEnabled(false);
		}
	}
	let dialogTitle = () => undefined as void;

	return new Promise<boolean>((resolve) => {
		let changed = false;
		const values = () => {
			const isAllDay = allDay.getState();
			let s = combine(startDay.getValue(), isAllDay ? null : startTime.getValue());
			let e = combine(endDay.getValue(), isAllDay ? null : endTime.getValue());
			if (isAllDay) e = new Date(e.getFullYear(), e.getMonth(), e.getDate() + 1);
			if (!startDay.getValue() || !endDay.getValue()) throw new Error("Bitte Beginn und Ende angeben.");
			if (!isAllDay && e <= s) throw new Error("Das Ende muss nach dem Beginn liegen.");
			if (!title.getValue().trim()) throw new Error("Bitte einen Titel angeben.");
			const f = frequency.getSelectedKey() as RecurrenceFrequency;
			const mode = endMode.getSelectedKey();
			if (f !== "none" && mode === "until" && !until.getValue()) throw new Error("Bitte den letzten Tag der Wiederholung angeben.");
			s = new Date(s);
			const mails = parseEmails(externals.getValue());
			const invalid = mails.find((m) => !emailPattern.test(m));
			if (invalid) throw new Error(`„${invalid}“ ist keine gültige E-Mail-Adresse.`);
			return {
				externalAttendees: mails, reminderMinutes: reminders.getSelectedKeys().map(Number).sort((a, b) => a - b).slice(0, 5),
				expectedVersion: detail?.version ?? null, sendInvitations: sendInvitations.getSelected() && mails.length > 0,
				calendarId: calendar.getSelectedKey(), title: title.getValue().trim(), location: location.getValue().trim() || null,
				description: description.getValue().trim() || null, kind: kind.getSelectedKey(), color: color.getSelected() || null, allDay: isAllDay,
				categoryId: category.getSelectedKey() || null,
				start: localIso(s), end: localIso(e), participantUserIds: participants.getSelectedKeys(), crewIds: crews.getSelectedKeys(),
				bauakteId: bauakte.read(),
				recurrence: {
					frequency: f, interval: Math.round(interval.getValue()) || 1, weekdays: f === "weekly" ? (days.getSelectedKeys() as Weekday[]) : null,
					until: f !== "none" && mode === "until" ? until.getValue() : null, count: f !== "none" && mode === "count" ? Math.round(count.getValue()) : null,
				},
			};
		};
		const saveAssignment = async () => {
			const input = {
				bauakteId: bauakte.read(), kind: assignKind.getSelectedKey(), day: startDay.getValue(), allDay: allDay.getState(),
				startTime: startTime.getValue() || null, endTime: endTime.getValue() || null, activity: activity.getValue(),
				crewId: crew.getSelectedKey() || null, userIds: staff.getSelectedKeys(), resourceIds: vehicles.getSelectedKeys(), notes: assignNotes.getValue(),
			};
			const problem = assignmentProblem(input);
			if (problem) {
				error.setText(problem);
				error.setVisible(true);
				return;
			}
			error.setVisible(false);
			dialog.setBusy(true);
			try {
				// Gleiche ID bei erneutem Speichern: derselbe Einsatz wird geändert, nicht ein zweiter angelegt.
				const saved = await put<AssignmentView>(`planning/assignments/${assignmentId}`, assignmentRequest(input));
				assignmentSaved = true;
				changed = true;
				calendarChanged();
				if (saved.warnings.length) {
					// Hinweise sichtbar lassen (Urlaub, Doppelbelegung); die Planung entscheidet, ob es so bleibt.
					assignWarnings.setText(`Gespeichert. Hinweise: ${saved.warnings.join(" ")}`);
					assignWarnings.setVisible(true);
					cancel.setText("Schließen");
					showToast("Einsatz gespeichert. Bitte die Hinweise prüfen.");
				} else {
					showToast("Einsatz gespeichert");
					dialog.close();
				}
			} catch (e) {
				error.setText(problemMessage(e));
				error.setVisible(true);
			} finally {
				dialog.setBusy(false);
			}
		};
		const save = new Button({
			text: "Speichern", type: "Emphasized", visible: !readOnly,
			press: async () => {
				if (isAssignment()) {
					await saveAssignment();
					return;
				}
				let body: ReturnType<typeof values>;
				try {
					body = values();
				} catch (e) {
					error.setText((e as Error).message);
					error.setVisible(true);
					return;
				}
				let scope: CalendarEditScope = "series";
				if (recurringOccurrence) {
					const chosen = await askScope("Änderung speichern");
					if (!chosen) return;
					scope = chosen;
				}
				dialog.setBusy(true);
				let saved: CalendarEventDetail | null = null;
				try {
					if (detail && recurringOccurrence && scope !== "series") {
						const next = scope === "occurrence" ? { ...body, recurrence: { frequency: "none", interval: 1, weekdays: null, until: null, count: null } } : body;
						await put(`calendar/events/${uuidv7()}`, { ...next, seriesId: detail.id, occurrenceDate: options.occurrenceDate, scope });
					} else if (detail && recurringOccurrence && scope === "series") {
						// Ganze Serie: die Uhrzeit ändern, den ersten Tag der Serie behalten (Verschiebung um die Differenz).
						const shift = parseLocal(body.start).getTime() - parseLocal(options.occurrenceStart ?? detail.start).getTime();
						const first = new Date(parseLocal(detail.start).getTime() + shift);
						const duration = parseLocal(body.end).getTime() - parseLocal(body.start).getTime();
						await put(`calendar/events/${detail.id}`, { ...body, start: localIso(first), end: localIso(new Date(first.getTime() + duration)) });
					} else {
						saved = await put<CalendarEventDetail>(`calendar/events/${detail?.id ?? uuidv7()}`, body);
					}
					changed = true;
					calendarChanged();
					showToast(saved?.notice ? `Termin gespeichert. ${saved.notice}` : "Termin gespeichert");
					dialog.close();
				} catch (e) {
					error.setText(problemMessage(e));
					error.setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			},
		});
		const remove = new Button({
			text: "Löschen", type: "Reject", icon: "sap-icon://delete", visible: !!detail && !readOnly,
			press: async () => {
				if (!detail) return;
				let query = "";
				if (recurringOccurrence) {
					const chosen = await askScope("Löschen");
					if (!chosen) return;
					query = chosen === "series" ? "" : `?occurrence=${options.occurrenceDate}&scope=${chosen}`;
				} else {
					const ok = await new Promise<boolean>((done) => MessageBox.confirm(`Termin „${detail?.title}“ löschen?`, {
						actions: ["Löschen", MessageBox.Action.CANCEL], emphasizedAction: "Löschen", onClose: (a: string) => done(a === "Löschen"),
					}));
					if (!ok) return;
				}
				try {
					await del(`calendar/events/${detail.id}${query}`);
					changed = true;
					calendarChanged();
					showToast("Termin gelöscht");
					dialog.close();
				} catch (e) {
					error.setText(problemMessage(e));
					error.setVisible(true);
				}
			},
		});
		const extra: (Link | HBox | Text)[] = detail?.bauakteId
			? [new Link({ text: `Bauakte öffnen${detail.bauakteNumber ? ` (${detail.bauakteNumber})` : ""}`, press: () => { dialog.close(); navTo(`/bauakten/${detail?.bauakteId}`); } })]
			: [];
		if (detail?.myResponse) {
			// Eingeladen: zusagen, vielleicht oder absagen (auch ohne Recht, den Termin zu ändern).
			const answer = new SegmentedButton({
				selectedKey: detail.myResponse === "needsAction" ? "" : detail.myResponse,
				items: (["accepted", "tentative", "declined"] as AttendeeResponse[]).map((k) => new SegmentedButtonItem({ key: k, text: attendeeResponses[k].text, icon: attendeeResponses[k].icon })),
				selectionChange: async () => {
					const response = answer.getSelectedKey() as AttendeeResponse;
					try {
						await post(`calendar/events/${detail?.id}/response`, { response });
						changed = true;
						calendarChanged();
						showToast(`Antwort gespeichert: ${attendeeResponses[response].text}`);
					} catch (e) {
						error.setText(problemMessage(e));
						error.setVisible(true);
					}
				},
			});
			extra.unshift(new HBox({ alignItems: "Center", items: [new Label({ text: "Ihre Antwort:", labelFor: answer }).addStyleClass("sapUiSmallMarginEnd"), answer] }));
		}
		if (detail?.updatedBy || detail?.createdBy) {
			const who = detail.updatedBy ?? detail.createdBy;
			const when = detail.updatedAt ? new Date(detail.updatedAt).toLocaleString("de-DE", { dateStyle: "medium", timeStyle: "short" }) : "";
			extra.push(new Text({ text: `Zuletzt geändert von ${who?.name ?? "unbekannt"}${when ? ` am ${when}` : ""}` }).addStyleClass("eoMuted"));
		}
		const cancel = new Button({ text: readOnly ? "Schließen" : "Abbrechen", press: () => dialog.close() });
		const dialog: Dialog = new Dialog({
			title: detail ? (readOnly ? "Termin" : "Termin bearbeiten") : "Neuer Termin",
			contentWidth: "40rem", resizable: true, draggable: true,
			content: [error, assignWarnings, form, assignInfo, ...extra.map((l) => l.addStyleClass("sapUiSmallMarginBegin sapUiSmallMarginBottom"))],
			buttons: [...(detail && !readOnly ? [remove] : []), save, cancel],
			initialFocus: isAssignment() ? bauakte.control : title,
			afterClose: () => { dialog.destroy(); resolve(changed || assignmentSaved); },
		});
		dialog.addStyleClass("sapUiContentPadding");
		assignInfo.addStyleClass("sapUiSmallMarginBeginEnd sapUiSmallMarginBottom");
		dialogTitle = () => {
			if (!detail) dialog.setTitle(isAssignment() ? "Einsatz planen" : "Neuer Termin");
			assignInfo.setVisible(isAssignment());
		};
		refresh();
		dialog.open();
	});
}
