/**
 * Termin anlegen oder bearbeiten (Terminkalender, Kolonnenplan „Termin ohne Bauvorhaben“): Titel und Art,
 * Beginn und Ende mit Ganztägig und Wiederholung (Vorlagen oder benutzerdefiniert: Abstand, Wochentage, Ende), Ort,
 * Kalender, Kategorie, Farbe, Bauakte, Teilnehmer, Bemerkung, Anhänge und einklappbar weitere Optionen. Bei Serien: nur
 * dieser Termin, dieser und alle folgenden oder die ganze Serie. Einladungen und Zusagen nur, wenn in den Einstellungen
 * eingeschaltet; sonst sind Teilnehmer einfach zugeordnet.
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
import ToggleButton from "sap/m/ToggleButton";
import Panel from "sap/m/Panel";
import HTML from "sap/ui/core/HTML";
import CheckBox from "sap/m/CheckBox";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import Text from "sap/m/Text";
import StepInput from "sap/m/StepInput";
import FlexItemData from "sap/m/FlexItemData";
import HBox from "sap/m/HBox";
import Link from "sap/m/Link";
import VBox from "sap/m/VBox";
import Menu from "sap/m/Menu";
import MenuItem from "sap/m/MenuItem";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import { showToast } from "./toast";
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
import { richTextField } from "./calendarRichText";
import { attachmentsField } from "./calendarAttachments";
import { eventTimeText, plainText, presetOf, recurrencePresets, recurrenceText, reminderText, type RecurrencePreset } from "./calendarEventText";
import { lastDayOf } from "./calendarLayout";
import type { AssignmentKind, AssignmentView, CrewResponse, PlanningRange, ResourceResponse } from "./models";
import {
	attendeeResponses, calendarEventKinds, localIso, parseLocal, reminderOptions, weekdayOf, weekdays,
	type AttendeeResponse, type CalendarCategory, type CalendarEditScope, type CalendarEventDetail, type CalendarEventKind, type CalendarResponse,
	type RecurrenceFrequency, type Weekday, type CalendarAttachment, type CalendarShowAs, type CalendarVisibility, type RecurrenceRule,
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
			title: "Wiederkehrender Termin", icon: MessageBox.Icon.QUESTION, contentWidth: "36rem",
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
	/** Aus der Schnellerfassung bzw. beim Duplizieren übernommen. */
	location?: string | null;
	description?: string | null;
	descriptionHtml?: string | null;
	color?: string | null;
	reminderMinutes?: number[];
	attachments?: CalendarAttachment[];
	showAs?: CalendarShowAs;
	visibility?: CalendarVisibility;
	recurrence?: RecurrenceRule;
	externalAttendees?: string[];
}

/** Status je Person am Tag: schon eingeteilt (wo) oder abwesend; sonst frei. */
function dayStatus(day: string, range: PlanningRange | null): Map<string, string> {
	const status = new Map<string, string>();
	for (const a of range?.assignments ?? []) {
		if (a.day === day) for (const p of a.people) status.set(p.id, `eingeteilt: ${a.crewName ?? a.bauakteTitle}`);
	}
	for (const a of range?.absences ?? []) {
		if (a.from <= day && day <= a.to) status.set(a.userId, a.kind === "sick" || a.masked ? "abwesend" : absenceKinds[a.kind] ?? "abwesend");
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

const noRepeat: RecurrenceRule = { frequency: "none", interval: 1, weekdays: null, until: null, count: null };

/** Telefonbreite: Editor im Vollbild. */
const narrowScreen = (): boolean => typeof window !== "undefined" && window.innerWidth < 600;

/** Feld mit Beschriftung darüber (einheitlich im ganzen Editor). */
function field(text: string, control: Control, options: { required?: boolean; labelFor?: Control | null; grow?: boolean; label?: Label } = {}): VBox {
	// labelFor null: Gruppe mit eigener Beschriftung (Farbpunkte, Bemerkung, Anhänge), die Beschriftung steht nur sichtbar darüber.
	const label = options.label ?? new Label({ text, required: options.required ?? false, wrapping: true,
		...(options.labelFor === null ? {} : { labelFor: options.labelFor ?? control }) });
	return new VBox({ renderType: "Bare", items: [label, control] }).addStyleClass(options.grow === false ? "eoEvField eoEvFieldFixed" : "eoEvField");
}
const fieldRow = (...items: Control[]): HBox => new HBox({ renderType: "Bare", items }).addStyleClass("eoEvRow");

/** Farbpunkt (Farbe per CSSOM, CSP ohne Inline-Styles). */
function colorSwatch(color: () => string): HTML {
	const swatch: HTML = new HTML({
		content: "<span class=\"eoEvSwatch\" aria-hidden=\"true\"></span>",
		afterRendering: () => {
			const dom = swatch.getDomRef() as HTMLElement | null;
			const value = color();
			if (dom) dom.style.background = /^#[0-9a-fA-F]{6}$/.test(value) ? value : "transparent";
		},
	});
	return swatch;
}

/**
 * Termin bearbeiten. `eventId` + `occurrenceDate` öffnen ein Vorkommen; ohne `eventId` wird angelegt.
 * Aufbau: Titel und Art, Beginn und Ende mit Ganztägig und Wiederholung (Benutzerdefiniert klappt direkt darunter auf),
 * Ort, Kalender mit Farbpunkt, Kategorie, Farbe, Bauakte, Teilnehmer, Bemerkung in voller Breite, Anhänge und einklappbar
 * „Weitere Optionen“ (Erinnerungen, Anzeigen als, Sichtbarkeit, Kolonnen; mit Einladungen auch externe Teilnehmer).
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
	// Einladungen und Zusagen (Einstellungen › Kalender); Standard aus: Teilnehmer sind nur zugeordnet.
	const invitations = session.calendarInvitations;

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
	if (allDayInitial) end = lastDayOf(end); // Anzeige: letzter Tag einschließlich

	const id = `evt${Date.now()}`;
	const title = new Input(`${id}-title`, { value: detail?.title ?? d?.title ?? "", width: "100%", maxLength: 200, placeholder: "Titel hinzufügen" })
		.addStyleClass("eoEvTitle");
	const calendar = new Select(`${id}-calendar`, { width: "100%" });
	for (const c of (readOnly ? all : writable)) calendar.addItem(new ListItem({ key: c.id, text: c.name, additionalText: calendarKindText(c) }));
	calendar.setSelectedKey(detail?.calendarId ?? d?.calendarId ?? writable.find((c) => c.kind === "shared")?.id ?? writable[0]?.id ?? "");
	const kind = new Select(`${id}-kind`, { width: "100%" });
	// Neuer Eintrag mit Planungsrecht: zuerst die Art „Einsatz (Baustelle)“.
	const canPlan = !detail && session.has("planning.manage") && session.moduleOn("planning");
	if (canPlan) kind.addItem(new ListItem({ key: ASSIGNMENT_KIND, text: "Einsatz (Baustelle)", icon: "sap-icon://building" }));
	for (const [key, k] of Object.entries(calendarEventKinds)) kind.addItem(new ListItem({ key, text: k.text, icon: k.icon }));
	kind.setSelectedKey(canPlan && d?.assignment ? ASSIGNMENT_KIND : detail?.kind ?? d?.kind ?? "appointment");
	const allDay = new CheckBox(`${id}-allday`, { text: "Ganztägig", selected: allDayInitial });
	const startDay = new DatePicker(`${id}-startday`, { value: day(start), valueFormat: "yyyy-MM-dd", displayFormat: "EEE, dd.MM.yyyy", width: "100%" });
	const startTime = new TimePicker(`${id}-starttime`, { value: clock(start), valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 5, width: "100%", support2400: false });
	const endDay = new DatePicker(`${id}-endday`, { value: day(end), valueFormat: "yyyy-MM-dd", displayFormat: "EEE, dd.MM.yyyy", width: "100%" });
	const endTime = new TimePicker(`${id}-endtime`, { value: clock(end), valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 5, width: "100%", support2400: false });

	// ---- Wiederholung direkt bei der Zeit: Vorlagen und „Benutzerdefiniert“ (klappt darunter auf) ----------------------------
	const rule = detail?.recurrence ?? d?.recurrence ?? { frequency: "none" as RecurrenceFrequency, interval: 1, weekdays: null, until: null, count: null };
	const startDate = () => startDay.getValue() ? parseLocal(`${startDay.getValue()}T00:00:00`) : start;
	const preset = new Select(`${id}-repeat`, { width: "100%" });
	const fillPresets = () => {
		const chosen = preset.getSelectedKey();
		preset.destroyItems();
		for (const p of recurrencePresets(startDate())) preset.addItem(new Item({ key: p.key, text: p.text }));
		preset.setSelectedKey(chosen || presetOf(rule, start));
	};
	const unitTexts: Record<string, [string, string]> = { daily: ["Tag", "Tage"], weekly: ["Woche", "Wochen"], monthly: ["Monat", "Monate"], yearly: ["Jahr", "Jahre"] };
	const frequency = new Select(`${id}-freq`, { width: "100%" });
	const interval = new StepInput(`${id}-interval`, { value: rule.interval || 1, min: 1, max: 99, width: "100%" });
	const fillUnits = () => {
		const chosen = frequency.getSelectedKey() || (rule.frequency !== "none" ? rule.frequency : "weekly");
		const plural = Math.round(interval.getValue()) !== 1;
		frequency.destroyItems();
		for (const [key, [one, many]] of Object.entries(unitTexts)) frequency.addItem(new Item({ key, text: plural ? many : one }));
		frequency.setSelectedKey(chosen);
	};
	fillUnits();
	// Wochentage als Umschaltknöpfe (Mo bis So).
	const chosenDays = new Set<Weekday>(rule.weekdays?.length ? rule.weekdays : [weekdayOf(start)]);
	const dayButtons = weekdays.map((w) => new ToggleButton(`${id}-wd-${w.key}`, {
		text: w.short, tooltip: w.text, pressed: chosenDays.has(w.key),
		press: () => {
			if (chosenDays.has(w.key) && chosenDays.size > 1) chosenDays.delete(w.key);
			else chosenDays.add(w.key);
			syncDays();
			refresh();
		},
	}).addStyleClass("eoEvDay"));
	const syncDays = () => dayButtons.forEach((b, i) => b.setPressed(chosenDays.has(weekdays[i].key)));
	const selectedDays = () => weekdays.map((w) => w.key).filter((k) => chosenDays.has(k));
	const daysBox = new HBox(`${id}-weekdays`, { renderType: "Bare", items: dayButtons }).addStyleClass("eoEvDays");
	const endMode = new Select(`${id}-endmode`, { width: "100%" });
	endMode.addItem(new Item({ key: "never", text: "Nie" }));
	endMode.addItem(new Item({ key: "until", text: "Am" }));
	endMode.addItem(new Item({ key: "count", text: "Nach" }));
	endMode.setSelectedKey(rule.until ? "until" : rule.count ? "count" : "never");
	const until = new DatePicker(`${id}-until`, { value: rule.until ?? "", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", width: "100%" });
	const count = new StepInput(`${id}-count`, { value: rule.count ?? 10, min: 1, max: 999, width: "100%", description: "Terminen", fieldWidth: "60%" });
	const repeatSummary = new Text(`${id}-repeatsummary`).addStyleClass("eoEvRepeatSummary");
	const daysField = field("An Wochentagen", daysBox, { labelFor: null });
	const untilField = new VBox({ renderType: "Bare", items: [new Label({ text: "Letzter Tag", labelFor: until }), until] }).addStyleClass("eoEvField");
	const countField = new VBox({ renderType: "Bare", items: [new Label({ text: "Anzahl", labelFor: count }), count] }).addStyleClass("eoEvField");
	const customBox = new VBox(`${id}-custom`, {
		renderType: "Bare",
		items: [
			fieldRow(field("Wiederholen alle", interval), field("Einheit", frequency)),
			daysField,
			fieldRow(field("Endet", endMode), untilField, countField),
			repeatSummary,
		],
	}).addStyleClass("eoEvCustom");
	/** Regel aus den Eingaben (Vorlage oder benutzerdefiniert). */
	const currentRule = (s: Date): RecurrenceRule => {
		const chosen = preset.getSelectedKey() as RecurrencePreset;
		if (chosen !== "custom") return recurrencePresets(s).find((p) => p.key === chosen)?.rule ?? noRepeat;
		const f = frequency.getSelectedKey() as RecurrenceFrequency;
		const mode = endMode.getSelectedKey();
		return {
			frequency: f, interval: Math.round(interval.getValue()) || 1, weekdays: f === "weekly" ? selectedDays() : null,
			until: mode === "until" ? until.getValue() || null : null, count: mode === "count" ? Math.round(count.getValue()) : null,
		};
	};

	const participants = new MultiComboBox(`${id}-people`, { width: "100%", placeholder: invitations ? "Mitarbeiter einladen" : "Mitarbeiter zuordnen" });
	for (const p of people.filter((x) => x.isActive)) participants.addItem(new Item({ key: p.id, text: p.displayName }));
	participants.setSelectedKeys(detail?.participantUserIds ?? d?.participantUserIds ?? []);
	const crews = new MultiComboBox(`${id}-crews`, { width: "100%", placeholder: invitations ? "Kolonnen einladen" : "Kolonnen zuordnen" });
	for (const c of crewList.filter((x) => x.isActive)) crews.addItem(new Item({ key: c.id, text: c.name }));
	crews.setSelectedKeys(detail?.crewIds ?? d?.crewIds ?? []);
	const bauakte = bauakteInput(`${id}-bauakte`, detail?.bauakteId ?? d?.bauakte?.id ?? null, d?.bauakte?.label ?? (detail?.bauakteId ? "verknüpfte Bauakte" : undefined));
	const location = new Input(`${id}-location`, { value: detail?.location ?? d?.location ?? "", width: "100%", maxLength: 300, placeholder: "Ort oder Adresse" });
	// Kategorie mit Farbe: Farbe der Kachel ist die eigene Terminfarbe, sonst die Kategoriefarbe, sonst die Kalenderfarbe.
	const category = new Select(`${id}-category`, { width: "100%", forceSelection: false, showSecondaryValues: true });
	category.addItem(new ListItem({ key: "", text: "Keine Kategorie" }));
	const categoryOptions = [...categoryList];
	if (detail?.categoryId && !categoryOptions.some((c) => c.id === detail?.categoryId)) {
		categoryOptions.push({ id: detail.categoryId, name: detail.categoryName ?? "Kategorie", color: detail.categoryColor ?? "#5D6D7E", sortOrder: 9999, isActive: false, version: 0 });
	}
	for (const c of categoryOptions) category.addItem(new ListItem({ key: c.id, text: c.name, additionalText: colorName(c.color) }));
	category.setSelectedKey(detail?.categoryId ?? d?.categoryId ?? "");
	if (!category.getSelectedItem()) category.setSelectedItem(category.getItems()[0]);
	const calendarColor = () => all.find((c) => c.id === calendar.getSelectedKey())?.displayColor ?? all.find((c) => c.id === calendar.getSelectedKey())?.color ?? "";
	const categoryColor = () => categoryOptions.find((c) => c.id === category.getSelectedKey())?.color ?? null;
	const noneText = () => categoryColor() ? "Farbe der Kategorie" : "Farbe des Kalenders";
	const color = new ColorDots(`${id}-color`, { selectedKey: detail?.color ?? d?.color ?? "", noneText: noneText(), noneColor: categoryColor() ?? calendarColor(), label: "Farbe des Termins" })
		.addStyleClass("eoColorDotsSmall");
	const calendarSwatch = colorSwatch(calendarColor);
	const syncNone = () => { color.setProperty("noneColor", categoryColor() ?? calendarColor()); color.setProperty("noneText", noneText()); calendarSwatch.invalidate(); };
	calendar.attachChange(syncNone);
	category.attachChange(syncNone);
	// Mehrere Erinnerungen: je Zeile eine Auswahl, hinzufügen und entfernen (höchstens fünf).
	const reminderBox = new VBox(`${id}-reminders`, { width: "100%", renderType: "Bare" });
	const reminderSelects: Select[] = [];
	const addReminder = (minutes: number) => {
		const select = new Select({ width: "100%", layoutData: new FlexItemData({ growFactor: 1, minWidth: "0px" }) });
		for (const r of reminderOptions) select.addItem(new Item({ key: r.key, text: r.text }));
		if (!reminderOptions.some((r) => r.key === String(minutes))) select.addItem(new Item({ key: String(minutes), text: reminderText(minutes) }));
		select.setSelectedKey(String(minutes));
		reminderSelects.push(select);
		const row: HBox = new HBox({
			alignItems: "Center", width: "100%",
			items: [select, new Button({
				icon: "sap-icon://decline", type: "Transparent", tooltip: "Erinnerung entfernen", visible: !readOnly,
				press: () => { reminderSelects.splice(reminderSelects.indexOf(select), 1); row.destroy(); addReminderButton.setVisible(!readOnly); },
			})],
		}).addStyleClass("eoReminderRow");
		reminderBox.insertItem(row, reminderBox.getItems().length - 1);
		addReminderButton.setVisible(!readOnly && reminderSelects.length < 5);
	};
	const addReminderButton = new Button({
		text: "Erinnerung hinzufügen", icon: "sap-icon://add", type: "Transparent", visible: !readOnly,
		press: () => addReminder(reminderSelects.length ? 60 : 15),
	}).addStyleClass("eoEvAddReminder");
	reminderBox.addItem(addReminderButton);
	for (const m of detail?.reminderMinutes ?? d?.reminderMinutes ?? (detail ? [] : allDayInitial ? [] : [15])) addReminder(m);
	const showAs = new Select(`${id}-showas`, { width: "100%", items: [new Item({ key: "busy", text: "Beschäftigt" }), new Item({ key: "free", text: "Frei" })] });
	showAs.setSelectedKey(detail?.showAs ?? d?.showAs ?? "busy");
	const visibility = new Select(`${id}-visibility`, {
		width: "100%", items: [new Item({ key: "default", text: "Standard" }), new Item({ key: "private", text: "Privat (andere sehen nur „Beschäftigt“)" })],
	});
	visibility.setSelectedKey(detail?.visibility ?? d?.visibility ?? "default");
	const initialExternals = detail?.externalAttendees ?? d?.externalAttendees ?? [];
	const externals = new TextArea(`${id}-externals`, {
		value: initialExternals.join(", "), rows: 1, growing: true, growingMaxLines: 4, width: "100%",
		placeholder: "E-Mail-Adressen, durch Komma getrennt",
	});
	const sendInvitations = new CheckBox(`${id}-invite`, { text: "Einladung per E-Mail senden (mit Kalenderdatei)", selected: false, visible: invitations && !readOnly });
	const answers = invitations ? (detail?.attendees ?? []) : [];
	const attendeeText = new Text({ text: answers.map((a) => `${a.name}: ${attendeeResponses[a.response]?.text ?? a.response}`).join("\n") }).addStyleClass("eoMuted");
	const description = richTextField(`${id}-description`, detail ? detail.descriptionHtml : d?.descriptionHtml, detail ? detail.description : d?.description,
		"Bemerkung hinzufügen", "Bemerkung");
	let closeDialog = () => undefined as void;
	const attachments = attachmentsField({
		initial: detail?.attachments ?? d?.attachments ?? [], editable: !readOnly, bauakteId: () => bauakte.read() ?? detail?.bauakteId ?? null,
		beforeNavigate: () => closeDialog(),
	});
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
	const assignNotes = new TextArea(`${id}-anotes`, { rows: 3, width: "100%", maxLength: 2000, growing: true, growingMaxLines: 8, placeholder: "Hinweise für die Baustelle" });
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

	// ---- Aufbau ----------------------------------------------------------------------------------------------
	const titleLabel = new Label({ text: "Titel", labelFor: title, required: true });
	const titleField = field("Titel", title, { label: titleLabel });
	const kindField = field("Art", kind, { grow: false });
	const bauakteLabel = new Label({ text: "Bauakte (optional)", labelFor: bauakte.control, wrapping: true });
	const bauakteLink = detail?.bauakteId
		? new Link({ text: `Bauakte öffnen${detail.bauakteNumber ? ` (${detail.bauakteNumber})` : ""}`, press: () => { closeDialog(); navTo(`/bauakten/${detail?.bauakteId}`); } })
		: null;
	const bauakteField = new VBox({ renderType: "Bare", items: [bauakteLabel, bauakte.control, ...(bauakteLink ? [bauakteLink] : [])] }).addStyleClass("eoEvField");
	const startLabel = new Label({ text: "Beginn", labelFor: startDay, required: true });
	const endLabel = new Label({ text: "Ende", labelFor: endDay, required: true });
	const pair = (a: DatePicker, b: TimePicker) => new HBox({ items: [a, b], renderType: "Bare", width: "100%" }).addStyleClass("eoDateTimePair");
	const endPair = pair(endDay, endTime);
	const startField = new VBox({ renderType: "Bare", items: [startLabel, pair(startDay, startTime)] }).addStyleClass("eoEvField");
	const endField = new VBox({ renderType: "Bare", items: [endLabel, endPair] }).addStyleClass("eoEvField");
	const repeatField = field("Wiederholen", preset);
	const timeBox = new VBox({
		renderType: "Bare",
		items: [fieldRow(startField, endField), fieldRow(new VBox({ renderType: "Bare", items: [allDay] }).addStyleClass("eoEvField eoEvAllDay"), repeatField), customBox],
	}).addStyleClass("eoEvTime");
	const calendarField = new VBox({
		renderType: "Bare",
		items: [new Label({ text: "Kalender", labelFor: calendar, required: true }), new HBox({ renderType: "Bare", alignItems: "Center", items: [calendarSwatch, calendar] }).addStyleClass("eoEvCalendar")],
	}).addStyleClass("eoEvField");
	const participantsField = field("Teilnehmer", participants);
	participants.setTooltip(invitations ? "Eingeladene Mitarbeiter antworten mit Zusage, Vielleicht oder Absage." : "Zugeordnete Mitarbeiter sehen den Termin in ihrem Kalender.");
	const showExternals = invitations || initialExternals.length > 0;
	const moreOptions = new Panel(`${id}-more`, {
		expandable: true, expanded: false, headerText: "Weitere Optionen", width: "100%",
		content: [new VBox({
			renderType: "Bare",
			items: [
				field("Erinnerungen (Push)", reminderBox, { labelFor: addReminderButton }),
				fieldRow(field("Anzeigen als", showAs), field("Sichtbarkeit", visibility)),
				field("Kolonnen", crews),
				...(showExternals ? [field("Externe Teilnehmer (E-Mail)", externals), sendInvitations] : []),
				...(answers.length ? [field("Antworten", attendeeText, { labelFor: attendeeText })] : []),
			],
		}).addStyleClass("eoEvMoreBody")],
	}).addStyleClass("eoEvMore");
	const eventBox = new VBox({
		renderType: "Bare",
		items: [
			field("Ort", location),
			fieldRow(calendarField, field("Kategorie", category)),
			field("Farbe", color, { labelFor: null }),
			bauakteField,
			participantsField,
			field("Bemerkung", description.control, { labelFor: null }),
			field("Anhänge", attachments.control, { labelFor: null }),
			moreOptions,
		],
	}).addStyleClass("eoEvSection");
	const assignmentBox = new VBox({
		renderType: "Bare",
		items: [
			fieldRow(field("Einsatzart", assignKind, { required: true }), field("Tätigkeit", activity, { required: true })),
			fieldRow(field("Mitarbeiter (wer)", staff), field("Kolonne", crew)),
			field("Fahrzeuge und Geräte", vehicles),
			field("Hinweise", assignNotes),
			assignInfo,
		],
	}).addStyleClass("eoEvSection");
	// Bauakte steht beim Einsatz oben (Pflicht), beim Termin unter Kalender und Kategorie.
	const assignmentAkte = new VBox({ renderType: "Bare" }).addStyleClass("eoEvSection");
	const editor = new VBox({
		renderType: "Bare",
		items: [error, assignWarnings, fieldRow(titleField, kindField), assignmentAkte, timeBox, eventBox, assignmentBox],
	}).addStyleClass("eoEvEditor");

	const refresh = () => {
		const timed = !allDay.getSelected();
		startTime.setVisible(timed);
		endTime.setVisible(timed);
		const planning = isAssignment();
		eventBox.setVisible(!planning);
		assignmentBox.setVisible(planning);
		titleField.setVisible(!planning);
		// Bauakte: beim Einsatz oben als Pflichtfeld.
		if (planning && bauakteField.getParent() !== assignmentAkte) {
			eventBox.removeItem(bauakteField);
			assignmentAkte.addItem(bauakteField);
		} else if (!planning && bauakteField.getParent() !== eventBox) {
			assignmentAkte.removeItem(bauakteField);
			eventBox.insertItem(bauakteField, 3);
		}
		assignmentAkte.setVisible(planning);
		bauakteLabel.setText(planning ? "Bauakte (BV)" : "Bauakte (optional)");
		bauakteLabel.setRequired(planning);
		// Ein Einsatz gilt für einen Tag: Ende nur als Uhrzeit.
		endDay.setVisible(!planning);
		endField.setVisible(!planning || timed);
		endLabel.setRequired(!planning);
		repeatField.setVisible(!planning);
		dialogTitle();
		if (planning) void loadStaff();
		const custom = !planning && preset.getSelectedKey() === "custom";
		customBox.setVisible(custom);
		const f = frequency.getSelectedKey();
		daysField.setVisible(custom && f === "weekly");
		const mode = endMode.getSelectedKey();
		untilField.setVisible(mode === "until");
		countField.setVisible(mode === "count");
		if (custom) {
			const text = recurrenceText(currentRule(startDate()), startDate());
			repeatSummary.setText(text ? `${text}.` : "");
		}
	};
	allDay.attachSelect(refresh);
	kind.attachChange(refresh);
	frequency.attachChange(refresh);
	interval.attachChange(() => { fillUnits(); refresh(); });
	until.attachChange(refresh);
	count.attachChange(refresh);
	preset.attachChange(() => {
		// Benutzerdefiniert: Vorschläge aus dem gewählten Tag (wöchentlich am Wochentag des Beginns).
		if (preset.getSelectedKey() === "custom" && rule.frequency === "none" && !detail) {
			frequency.setSelectedKey("weekly");
			chosenDays.clear();
			chosenDays.add(weekdayOf(startDate()));
			syncDays();
		}
		refresh();
	});
	endMode.attachChange(() => {
		// Ende am Datum: drei Monate nach Beginn vorschlagen.
		if (endMode.getSelectedKey() === "until" && !until.getValue()) {
			const s = startDate();
			until.setValue(day(new Date(s.getFullYear(), s.getMonth() + 3, s.getDate())));
		}
		refresh();
	});
	startDay.attachChange(() => {
		// Ende mitziehen, wenn es vor dem Beginn läge.
		if (endDay.getValue() < startDay.getValue()) endDay.setValue(startDay.getValue());
		// Wochentag folgt dem Beginn, solange nur ein Tag gewählt ist.
		if (chosenDays.size === 1) {
			chosenDays.clear();
			chosenDays.add(weekdayOf(startDate()));
			syncDays();
		}
		fillPresets();
		refresh();
		if (isAssignment()) void loadStaff();
	});

	fillPresets();
	if (readOnly) {
		color.setProperty("enabled", false);
		description.setEnabled(false);
		for (const c of [title, calendar, kind, allDay, startDay, startTime, endDay, endTime, preset, frequency, interval, endMode, until, count, participants, crews,
			bauakte.control, location, externals, category, showAs, visibility, ...dayButtons, ...reminderSelects]) {
			(c as unknown as { setEditable?: (v: boolean) => void }).setEditable?.(false);
			if (c instanceof Select || c instanceof CheckBox || c instanceof ToggleButton) c.setEnabled(false);
		}
	}
	let dialogTitle = () => undefined as void;

	return new Promise<boolean>((resolve) => {
		let changed = false;
		const values = () => {
			const isAllDay = allDay.getSelected();
			let s = combine(startDay.getValue(), isAllDay ? null : startTime.getValue());
			let e = combine(endDay.getValue(), isAllDay ? null : endTime.getValue());
			if (isAllDay) e = new Date(e.getFullYear(), e.getMonth(), e.getDate() + 1);
			if (!startDay.getValue() || !endDay.getValue()) throw new Error("Bitte Beginn und Ende angeben.");
			if (!isAllDay && e <= s) throw new Error("Das Ende muss nach dem Beginn liegen.");
			if (!title.getValue().trim()) throw new Error("Bitte einen Titel angeben.");
			const recurrence = currentRule(s);
			if (recurrence.frequency !== "none" && preset.getSelectedKey() === "custom" && endMode.getSelectedKey() === "until" && !until.getValue()) {
				throw new Error("Bitte den letzten Tag der Wiederholung angeben.");
			}
			if (attachments.busy()) throw new Error("Bitte warten, bis die Anhänge hochgeladen sind.");
			s = new Date(s);
			const html = description.html();
			const mails = parseEmails(externals.getValue());
			const invalid = mails.find((m) => !emailPattern.test(m));
			if (invalid) throw new Error(`„${invalid}“ ist keine gültige E-Mail-Adresse.`);
			return {
				externalAttendees: mails, reminderMinutes: [...new Set(reminderSelects.map((r) => Number(r.getSelectedKey())))].sort((a, b) => a - b).slice(0, 5),
				expectedVersion: detail?.version ?? null, sendInvitations: invitations && sendInvitations.getSelected() && mails.length > 0,
				calendarId: calendar.getSelectedKey(), title: title.getValue().trim(), location: location.getValue().trim() || null,
				description: plainText(html).slice(0, 4000) || null, descriptionHtml: html ?? "", kind: kind.getSelectedKey(), color: color.getSelected() || null, allDay: isAllDay,
				attachmentFileIds: attachments.ids(), showAs: showAs.getSelectedKey() as CalendarShowAs, visibility: visibility.getSelectedKey() as CalendarVisibility,
				categoryId: category.getSelectedKey() || null,
				start: localIso(s), end: localIso(e), participantUserIds: participants.getSelectedKeys(), crewIds: crews.getSelectedKeys(),
				bauakteId: bauakte.read(), recurrence,
			};
		};
		const saveAssignment = async () => {
			const input = {
				bauakteId: bauakte.read(), kind: assignKind.getSelectedKey(), day: startDay.getValue(), allDay: allDay.getSelected(),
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
					// Rückgängig: neuer Termin wird wieder gelöscht, ein geänderter erhält den vorherigen Stand.
					const before = detail;
					const undo = saved && !before ? async () => { await del(`calendar/events/${saved?.id}`); }
						: saved && before && !recurringOccurrence ? async () => { await put(`calendar/events/${before.id}`, { ...requestOf(before), expectedVersion: saved?.version }); }
						: null;
					showToast(saved?.notice ? `Termin gespeichert. ${saved.notice}` : "Termin gespeichert", undo ? {
						action: {
							text: "Rückgängig",
							press: () => void undo().then(() => { calendarChanged(); showToast("Änderung rückgängig gemacht"); })
								.catch((e) => MessageBox.error(problemMessage(e))),
						},
					} : {});
					dialog.close();
				} catch (e) {
					error.setText(problemMessage(e));
					error.setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			},
		});
		const remove = {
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
		};
		// Weitere Aktionen: Drucken, Duplizieren (als neuer Termin mit allen Angaben), Löschen.
		const moreMenu: Menu = new Menu({
				items: [
					new MenuItem({ text: "Drucken", icon: "sap-icon://print", press: () => printEvent(currentText()) }),
					...(writable.length ? [new MenuItem({
						text: "Duplizieren", icon: "sap-icon://copy",
						press: () => {
							let body: ReturnType<typeof values>;
							try {
								body = values();
							} catch (e) {
								error.setText((e as Error).message);
								error.setVisible(true);
								return;
							}
							dialog.close();
							void openEventDialog({ defaults: {
								start: parseLocal(body.start), end: parseLocal(body.end), allDay: body.allDay, title: body.title, calendarId: body.calendarId,
								kind: body.kind as CalendarEventKind, categoryId: body.categoryId ?? undefined, participantUserIds: body.participantUserIds,
								crewIds: body.crewIds, location: body.location, description: body.description, descriptionHtml: body.descriptionHtml || null,
								color: body.color, reminderMinutes: body.reminderMinutes, showAs: body.showAs, visibility: body.visibility,
								recurrence: body.recurrence as RecurrenceRule, externalAttendees: body.externalAttendees,
								bauakte: body.bauakteId ? { id: body.bauakteId, label: detail?.bauakteNumber ?? "verknüpfte Bauakte" } : undefined,
								attachments: (detail?.attachments ?? []).filter((a) => body.attachmentFileIds.includes(a.id)),
							} });
						},
					})] : []),
					...(detail && !readOnly ? [new MenuItem({ text: "Löschen", icon: "sap-icon://delete", press: () => void remove.press() })] : []),
				],
		});
		const more: Button = new Button({ icon: "sap-icon://overflow", type: "Transparent", tooltip: "Weitere Aktionen", press: () => moreMenu.openBy(more, false) });
		/** Angaben für den Ausdruck (aktueller Stand im Editor). */
		const currentText = (): PrintableEvent => {
			const isAllDay = allDay.getSelected();
			const s = combine(startDay.getValue(), isAllDay ? null : startTime.getValue());
			let e = combine(endDay.getValue(), isAllDay ? null : endTime.getValue());
			if (isAllDay) e = new Date(e.getFullYear(), e.getMonth(), e.getDate() + 1);
			return {
				title: title.getValue().trim() || "(Kein Titel)", time: eventTimeText(s, e, isAllDay), repeat: recurrenceText(currentRule(s), s), location: location.getValue().trim(),
				calendar: all.find((c) => c.id === calendar.getSelectedKey())?.name ?? "", html: description.html() ?? "",
				people: participants.getSelectedItems().map((i) => i.getText()), attachments: (detail?.attachments ?? []).map((a) => a.fileName),
			};
		};
		const extra: Control[] = [];
		if (invitations && detail?.myResponse) {
			// Eingeladen: zusagen, vielleicht oder absagen (auch ohne Recht, den Termin zu ändern), klein am Ende.
			const answer = new SegmentedButton({
				selectedKey: detail.myResponse === "needsAction" ? "" : detail.myResponse,
				items: (["accepted", "tentative", "declined"] as AttendeeResponse[]).map((k) => new SegmentedButtonItem({ key: k, text: attendeeResponses[k].text })),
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
			}).addStyleClass("eoEvAnswer");
			extra.push(new HBox({ renderType: "Bare", alignItems: "Center", items: [new Label({ text: "Ihre Antwort", labelFor: answer }), answer] }).addStyleClass("eoEvAnswerRow"));
		}
		if (detail?.updatedBy || detail?.createdBy) {
			const who = detail.updatedBy ?? detail.createdBy;
			const when = detail.updatedAt ? new Date(detail.updatedAt).toLocaleString("de-DE", { dateStyle: "medium", timeStyle: "short" }) : "";
			extra.push(new Text({ text: `Zuletzt geändert von ${who?.name ?? "unbekannt"}${when ? ` am ${when}` : ""}` }).addStyleClass("eoMuted eoEvMeta"));
		}
		for (const c of extra) editor.addItem(c);
		const cancel = new Button({ text: readOnly ? "Schließen" : "Abbrechen", press: () => dialog.close() });
		const dialog: Dialog = new Dialog({
			title: detail ? (readOnly ? "Termin" : "Termin bearbeiten") : "Neuer Termin",
			contentWidth: "44rem", resizable: !narrowScreen(), draggable: !narrowScreen(), stretch: narrowScreen(), horizontalScrolling: false,
			content: [editor],
			buttons: [more, save, cancel],
			initialFocus: isAssignment() ? bauakte.control : title,
			afterClose: () => { moreMenu.destroy(); dialog.destroy(); resolve(changed || assignmentSaved); },
			afterOpen: () => { closeDialog = () => dialog.close(); },
		}).addStyleClass(narrowScreen() ? "eoEvDialog eoEvSheet" : "eoEvDialog");
		dialogTitle = () => {
			if (!detail) dialog.setTitle(isAssignment() ? "Einsatz planen" : "Neuer Termin");
		};
		refresh();
		dialog.open();
	});
}

/** Anfrage aus einem gespeicherten Termin (für „Rückgängig“). */
export function requestOf(d: CalendarEventDetail): Record<string, unknown> {
	return {
		calendarId: d.calendarId, title: d.title, location: d.location, description: d.description, descriptionHtml: d.descriptionHtml ?? null, kind: d.kind,
		color: d.color, allDay: d.allDay, start: d.start, end: d.end, participantUserIds: d.participantUserIds, crewIds: d.crewIds, bauakteId: d.bauakteId,
		recurrence: d.recurrence, externalAttendees: d.externalAttendees ?? [], reminderMinutes: d.reminderMinutes ?? [], categoryId: d.categoryId ?? null,
		attachmentFileIds: (d.attachments ?? []).map((a) => a.id), showAs: d.showAs ?? "busy", visibility: d.visibility ?? "default",
	};
}

export interface PrintableEvent { title: string; time: string; repeat: string; location: string; calendar: string; html: string; people: string[]; attachments: string[] }

const escapeHtml = (text: string) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

/** Termin drucken: schlichte Seite in einem eigenen Fenster (Beschreibung nur als Text). */
export function printEvent(e: PrintableEvent): void {
	const rows = ([["Zeit", e.time], ["Wiederholung", e.repeat], ["Ort", e.location], ["Kalender", e.calendar], ["Teilnehmer", e.people.join(", ")],
		["Anhänge", e.attachments.join(", ")]] as [string, string][]).filter(([, v]) => v);
	const text = plainText(e.html);
	const page = `<!doctype html><html lang="de"><head><meta charset="utf-8"><title>${escapeHtml(e.title)}</title>
<style>body{font-family:system-ui,sans-serif;margin:2rem;color:#1d2d3e}h1{font-size:1.4rem}td{padding:.25rem 1rem .25rem 0;vertical-align:top}
td:first-child{color:#556b82;white-space:nowrap}p{white-space:pre-wrap}</style></head><body><h1>${escapeHtml(e.title)}</h1><table>
${rows.map(([k, v]) => `<tr><td>${escapeHtml(k)}</td><td>${escapeHtml(v)}</td></tr>`).join("")}</table>${text ? `<p>${escapeHtml(text)}</p>` : ""}</body></html>`;
	const win = window.open("", "_blank", "noopener=no,width=720,height=640");
	if (!win) return;
	win.document.write(page);
	win.document.close();
	win.focus();
	win.print();
}
