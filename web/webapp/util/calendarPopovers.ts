/**
 * Kalender im Raster: Detail eines Termins als Popover neben dem Termin, Schnellerfassung neben dem gewählten Zeitraum
 * und Kontextmenü (Rechtsklick) mit Löschen und Farbe. Der große Editor bleibt in `calendarDialog`.
 */
import { routeTarget, routeTo } from "./route";
import ResponsivePopover from "sap/m/ResponsivePopover";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Input from "sap/m/Input";
import TextArea from "sap/m/TextArea";
import DatePicker from "sap/m/DatePicker";
import TimePicker from "sap/m/TimePicker";
import CheckBox from "sap/m/CheckBox";
import Select from "sap/m/Select";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import Text from "sap/m/Text";
import Title from "sap/m/Title";
import Link from "sap/m/Link";
import Label from "sap/m/Label";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import FormattedText from "sap/m/FormattedText";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import Menu from "sap/m/Menu";
import MenuItem from "sap/m/MenuItem";
import Icon from "sap/ui/core/Icon";
import Toolbar from "sap/m/Toolbar";
import HTML from "sap/ui/core/HTML";
import ListItem from "sap/ui/core/ListItem";
import type Control from "sap/ui/core/Control";
import ColorDots from "../control/ColorDots";
import { del, get, post, problemMessage, put } from "./api";
import { showToast } from "./toast";
import { uuidv7 } from "./ids";
import { navTo } from "./navigation";
import { session } from "./session";
import { bauakteInput } from "./forms";
import { assignmentProblem, assignmentRequest, palette } from "./calendarColors";
import { attachmentLink, attachmentIcon } from "./calendarAttachments";
import { textAsHtml } from "./calendarRichText";
import { displayHtml, eventTimeText, recurrenceText, reminderText, sizeText } from "./calendarEventText";
import { lastDayOf } from "./calendarLayout";
import { askScope, calendarChanged, calendarKindText, calendars, openEventDialog, printEvent, requestOf } from "./calendarDialog";
import { attendeeResponses, localIso, parseLocal, type AttendeeResponse, type CalendarEventDetail } from "./planningModels";
import { assignmentKinds } from "./labels";

type Anchor = Control | HTMLElement;

const pad = (n: number) => String(n).padStart(2, "0");
const dayOf = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const clockOf = (d: Date) => `${pad(d.getHours())}:${pad(d.getMinutes())}:00`;

let current: ResponsivePopover | Dialog | null = null;

/** Telefonbreite: Einzelheiten als Vollbild statt als schmales Popover neben der Kachel. */
const narrow = (): boolean => typeof window !== "undefined" && window.innerWidth < 600;

function show(popover: ResponsivePopover | Dialog, anchor: Anchor): void {
	current?.close();
	current = popover;
	const done = () => {
		if (current === popover) current = null;
		popover.destroy();
	};
	if (popover instanceof Dialog) popover.attachAfterClose(done);
	else popover.attachAfterClose(done);
	if (popover instanceof Dialog) popover.open();
	else popover.openBy(anchor as Control);
}

/** Termin löschen (bei Serien mit Rückfrage, sonst mit Bestätigung). Liefert true, wenn gelöscht. */
export async function deleteEvent(detail: CalendarEventDetail, occurrenceDate: string | null): Promise<boolean> {
	let query = "";
	if (detail.recurrence.frequency !== "none" && occurrenceDate) {
		const chosen = await askScope("Löschen");
		if (!chosen) return false;
		query = chosen === "series" ? "" : `?occurrence=${occurrenceDate}&scope=${chosen}`;
	} else {
		const ok = await new Promise<boolean>((done) => MessageBox.confirm(`Termin „${detail.title}“ löschen?`, {
			actions: ["Löschen", MessageBox.Action.CANCEL], emphasizedAction: "Löschen", onClose: (a: string) => done(a === "Löschen"),
		}));
		if (!ok) return false;
	}
	try {
		await del(`calendar/events/${detail.id}${query}`);
		calendarChanged();
		showToast("Termin gelöscht");
		return true;
	} catch (e) {
		MessageBox.error(problemMessage(e));
		return false;
	}
}

const line = (icon: string, content: Control | string, tooltip: string): HBox =>
	new HBox({
		renderType: "Bare",
		items: [new Icon({ src: icon, tooltip, alt: tooltip, decorative: false }), typeof content === "string" ? new Text({ text: content }).addStyleClass("eoEventText") : content],
	}).addStyleClass("eoEventLine");

/** Farbpunkt; Farbe per CSSOM (CSP ohne Inline-Styles). */
function dot(color: string, className = "eoEventDot"): HTML {
	const control: HTML = new HTML({
		content: `<span class="${className}" aria-hidden="true"></span>`,
		afterRendering: () => {
			const dom = control.getDomRef() as HTMLElement | null;
			if (dom) dom.style.background = /^#[0-9a-fA-F]{6}$/.test(color) ? color : "#0064D9";
		},
	});
	return control;
}

/** Route zur Adresse (am Handy Karten-App, sonst Kartendienst im neuen Tab). */
const routeLink = (address: string): Link => new Link({
	text: "Route", href: routeTo({ address }) ?? "", target: routeTarget(routeTo({ address })),
	tooltip: `Route nach ${address}`,
}).addStyleClass("eoEventRoute");

/**
 * Detail eines Termins neben der Kachel: oben Farbe, Titel, Zeit und Wiederholung, darunter Ort mit Route, Kalender,
 * Kategorie, Bauakte, Teilnehmer, Bemerkung, Anhänge und Erinnerungen. Unten Bearbeiten, Löschen, weitere Aktionen und
 * Schließen (immer sichtbar). Die eigene Antwort auf eine Einladung erscheint nur mit eingeschalteten Einladungen, klein am Ende.
 */
export async function openEventDetails(options: { eventId: string; occurrenceDate: string | null; occurrenceStart?: string; anchor: Anchor }): Promise<void> {
	let detail: CalendarEventDetail;
	try {
		detail = await get<CalendarEventDetail>(`calendar/events/${options.eventId}`);
	} catch (error) {
		MessageBox.error(problemMessage(error));
		return;
	}
	const invitations = session.calendarInvitations;
	const duration = parseLocal(detail.end).getTime() - parseLocal(detail.start).getTime();
	const start = options.occurrenceStart ? parseLocal(options.occurrenceStart) : parseLocal(detail.start);
	const end = new Date(start.getTime() + duration);
	const color = detail.color ?? detail.categoryColor ?? detail.calendarColor ?? "#0064D9";
	const editable = detail.canEdit && !detail.masked;
	const edit = () => {
		popover.close();
		void openEventDialog({ eventId: detail.id, occurrenceDate: options.occurrenceDate, occurrenceStart: options.occurrenceStart });
	};
	const moreMenu = new Menu({
		items: [
			new MenuItem({ text: "Öffnen", icon: "sap-icon://inspect", press: edit }),
			new MenuItem({
				text: "Drucken", icon: "sap-icon://print",
				press: () => printEvent({
					title: detail.title, time: eventTimeText(start, end, detail.allDay), repeat: recurrenceText(detail.recurrence, parseLocal(detail.start)),
					location: detail.location ?? "", calendar: detail.calendarName ?? "", html: detail.descriptionHtml ?? textAsHtml(detail.description),
					people: (detail.attendees ?? []).map((a) => a.name), attachments: (detail.attachments ?? []).map((a) => a.fileName),
				}),
			}),
		],
	});
	const more: Button = new Button({ icon: "sap-icon://overflow", type: "Transparent", tooltip: "Weitere Aktionen", press: () => moreMenu.openBy(more, false) });
	const close = new Button({ text: "Schließen", type: "Transparent", press: () => popover.close() });
	const footer = new HBox({
		renderType: "Bare",
		items: [
			...(editable ? [
				new Button({ text: "Bearbeiten", icon: "sap-icon://edit", type: "Emphasized", press: edit }),
				new Button({
					text: "Löschen", icon: "sap-icon://delete", type: "Transparent",
					press: async () => { if (await deleteEvent(detail, options.occurrenceDate)) popover.close(); },
				}),
			] : []),
			new HBox({ renderType: "Bare" }).addStyleClass("eoEventFooterSpacer"),
			...(detail.masked ? [] : [more]),
			close,
		],
	}).addStyleClass("eoEventPopoverFooter");

	const body = new VBox({ renderType: "Bare" }).addStyleClass("eoEventPopoverBody");
	body.addItem(new HBox({
		renderType: "Bare",
		items: [
			dot(color),
			new VBox({ renderType: "Bare", items: [
				new Title({ text: detail.title, level: "H2", wrapping: true }),
				new Text({ text: eventTimeText(start, end, detail.allDay) }),
				...(detail.recurrence.frequency !== "none" ? [new Text({ text: recurrenceText(detail.recurrence, parseLocal(detail.start)) }).addStyleClass("eoMuted")] : []),
			] }).addStyleClass("eoEventPopoverHeading"),
		],
	}).addStyleClass("eoEventPopoverTitle"));
	if (detail.location) {
		body.addItem(line("sap-icon://map", new HBox({ renderType: "Bare", wrap: "Wrap", alignItems: "Baseline",
			items: [new Text({ text: detail.location }).addStyleClass("eoEventText"), routeLink(detail.location)] }).addStyleClass("eoEventPlace"), "Ort"));
	}
	if (detail.calendarName) {
		body.addItem(line("sap-icon://calendar", new HBox({ renderType: "Bare", alignItems: "Center",
			items: [dot(detail.calendarColor ?? color, "eoEvSwatch"), new Text({ text: detail.calendarName }).addStyleClass("eoEventText")] }).addStyleClass("eoEventCalendarName"), "Kalender"));
	}
	if (detail.categoryName) body.addItem(line("sap-icon://tag", detail.categoryName, "Kategorie"));
	if (detail.bauakteId) {
		body.addItem(line("sap-icon://building", new Link({
			text: [detail.bauakteNumber, detail.bauakteTitle].filter(Boolean).join(" ") || "Bauakte öffnen",
			press: () => { popover.close(); navTo(`/bauakten/${detail.bauakteId}`); },
		}), "Bauakte"));
	}
	const people = [
		...(detail.attendees ?? []).map((a) => invitations ? `${a.name} (${attendeeResponses[a.response]?.text ?? a.response})` : a.name),
		...(invitations ? detail.externalAttendees ?? [] : []),
	];
	if (people.length) body.addItem(line("sap-icon://group", people.join(", "), "Teilnehmer"));
	const html = detail.descriptionHtml ?? (detail.description ? textAsHtml(detail.description) : null);
	if (html) body.addItem(line("sap-icon://notes", new FormattedText({ htmlText: displayHtml(html), width: "100%" }).addStyleClass("eoEventText"), "Bemerkung"));
	for (const a of detail.attachments ?? []) {
		body.addItem(line(attachmentIcon(a.contentType), new VBox({ renderType: "Bare", items: [attachmentLink(a), new Text({ text: sizeText(a.sizeBytes) }).addStyleClass("eoMuted")] }),
			"Anhang"));
	}
	if (detail.reminderMinutes?.length) body.addItem(line("sap-icon://bell", detail.reminderMinutes.map(reminderText).join(", "), "Erinnerungen"));
	const flags = [detail.showAs === "free" ? "Frei" : null, detail.visibility === "private" ? "Privat" : null].filter(Boolean).join(", ");
	if (flags) body.addItem(line("sap-icon://hide", flags, "Anzeigen als und Sichtbarkeit"));
	if (invitations && detail.myResponse) {
		const answer = new SegmentedButton({
			selectedKey: detail.myResponse === "needsAction" ? "" : detail.myResponse,
			items: (["accepted", "tentative", "declined"] as AttendeeResponse[]).map((k) => new SegmentedButtonItem({ key: k, text: attendeeResponses[k].text })),
			selectionChange: async () => {
				const response = answer.getSelectedKey() as AttendeeResponse;
				try {
					await post(`calendar/events/${detail.id}/response`, { response });
					calendarChanged();
					showToast(`Antwort gespeichert: ${attendeeResponses[response].text}`);
				} catch (e) {
					MessageBox.error(problemMessage(e));
				}
			},
		}).addStyleClass("eoEvAnswer");
		body.addItem(new HBox({ renderType: "Bare", alignItems: "Center", items: [new Label({ text: "Ihre Antwort", labelFor: answer }), answer] }).addStyleClass("eoEvAnswerRow"));
	}
	const popover: ResponsivePopover | Dialog = narrow()
		? new Dialog({ showHeader: false, stretch: true, title: detail.title, content: [body], footer: new Toolbar({ content: [footer] }),
			initialFocus: close, afterClose: () => moreMenu.destroy() }).addStyleClass("eoEventPopover eoEventSheet")
		: new ResponsivePopover({
			showHeader: false, contentWidth: "28rem", placement: "Auto", title: detail.title,
			content: [body], footer: new Toolbar({ content: [footer] }), initialFocus: close,
			afterClose: () => moreMenu.destroy(),
		}).addStyleClass("eoEventPopover");
	show(popover, options.anchor);
}

/**
 * Schnellerfassung neben dem gewählten Zeitraum: Titel, Termin oder Einsatz, Zeit, Ort, Beschreibung, Kalender und Farbe.
 * „Weitere Optionen“ öffnet den großen Editor mit allen Eingaben.
 */
export async function openQuickCreate(options: { start: Date; end: Date; allDay: boolean; anchor: Anchor; onClose?: () => void }): Promise<void> {
	const all = await calendars();
	const writable = all.filter((c) => c.canEdit && c.isActive);
	const canPlan = session.has("planning.manage") && session.moduleOn("planning");
	if (!writable.length && !canPlan) {
		MessageBox.information("Sie haben keinen Kalender, in den Sie Termine eintragen dürfen.");
		options.onClose?.();
		return;
	}
	const id = `quick${Date.now()}`;
	const title = new Input(`${id}-title`, { width: "100%", placeholder: "Titel hinzufügen", maxLength: 200 }).addStyleClass("eoQuickTitle");
	const type = new SegmentedButton(`${id}-type`, {
		selectedKey: "event",
		items: [new SegmentedButtonItem({ key: "event", text: "Termin" }), ...(canPlan ? [new SegmentedButtonItem({ key: "assignment", text: "Einsatz" })] : [])],
	});
	const allDay = new CheckBox(`${id}-allday`, { text: "Ganztägig", selected: options.allDay });
	const lastDay = options.allDay ? lastDayOf(options.end) : options.end;
	const day = new DatePicker(`${id}-day`, { value: dayOf(options.start), valueFormat: "yyyy-MM-dd", displayFormat: "EEE, dd.MM.yyyy", width: "10rem" });
	const from = new TimePicker(`${id}-from`, { value: clockOf(options.start), valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 15, width: "6rem", support2400: false });
	const to = new TimePicker(`${id}-to`, { value: clockOf(lastDay), valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 15, width: "6rem", support2400: false });
	const until = new Text({ text: "bis" });
	const location = new Input(`${id}-location`, { width: "100%", placeholder: "Ort hinzufügen", maxLength: 300 });
	const description = new TextArea(`${id}-description`, { width: "100%", rows: 2, placeholder: "Bemerkung hinzufügen", maxLength: 4000, growing: true, growingMaxLines: 6 });
	const calendar = new Select(`${id}-calendar`, { width: "100%" });
	for (const c of writable) calendar.addItem(new ListItem({ key: c.id, text: c.name, additionalText: calendarKindText(c) }));
	calendar.setSelectedKey(writable.find((c) => c.kind === "personal" && c.access === "manage")?.id ?? writable[0]?.id ?? "");
	const calendarColor = () => { const c = all.find((x) => x.id === calendar.getSelectedKey()); return c?.displayColor ?? c?.color ?? ""; };
	const color = new ColorDots(`${id}-color`, { selectedKey: "", noneText: "Farbe des Kalenders", noneColor: calendarColor(), label: "Farbe des Termins" });
	calendar.attachChange(() => color.setProperty("noneColor", calendarColor()));
	const bauakte = bauakteInput(`${id}-bauakte`, null, undefined);
	const activity = new Input(`${id}-activity`, { width: "100%", value: assignmentKinds.screed.activity, placeholder: "Tätigkeit, z. B. Estrich einbringen EG", maxLength: 200 });
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const eventBox = new VBox({ renderType: "Bare", items: [location, description, calendar, color] }).addStyleClass("eoQuickCreateBody");
	const assignmentBox = new VBox({ renderType: "Bare", visible: false, items: [new Label({ text: "Bauakte", labelFor: bauakte.control, required: true }), bauakte.control, activity] })
		.addStyleClass("eoQuickCreateBody");
	const refresh = () => {
		const assignment = type.getSelectedKey() === "assignment";
		eventBox.setVisible(!assignment);
		assignmentBox.setVisible(assignment);
		from.setVisible(!allDay.getSelected());
		to.setVisible(!allDay.getSelected());
		until.setVisible(!allDay.getSelected());
		title.setPlaceholder(assignment ? "Titel (optional, sonst die Bauakte)" : "Titel hinzufügen");
	};
	type.attachSelectionChange(refresh);
	allDay.attachSelect(refresh);

	const times = () => {
		const d = day.getValue();
		if (!d) throw new Error("Bitte den Tag angeben.");
		if (allDay.getSelected()) {
			const s = parseLocal(`${d}T00:00:00`);
			return { start: s, end: new Date(s.getFullYear(), s.getMonth(), s.getDate() + 1) };
		}
		const s = parseLocal(`${d}T${from.getValue() || "09:00:00"}`);
		let e = parseLocal(`${d}T${to.getValue() || "10:00:00"}`);
		if (e <= s) e = new Date(s.getTime() + 3600_000);
		return { start: s, end: e };
	};
	const fail = (e: unknown) => {
		error.setText(e instanceof Error && !(e as { status?: number }).status ? e.message : problemMessage(e));
		error.setVisible(true);
	};
	const moreOptions = () => {
		let range: { start: Date; end: Date };
		try {
			range = times();
		} catch (e) {
			fail(e);
			return;
		}
		popover.close();
		const assignment = type.getSelectedKey() === "assignment";
		void openEventDialog({ defaults: {
			start: range.start, end: range.end, allDay: allDay.getSelected(), title: title.getValue().trim() || undefined, assignment,
			calendarId: calendar.getSelectedKey() || undefined, location: location.getValue().trim() || null,
			description: description.getValue().trim() || null, color: color.getSelected() || null,
			bauakte: bauakte.read() ? { id: bauakte.read()!, label: bauakte.control.getValue() } : undefined,
		} });
	};
	const save = async () => {
		error.setVisible(false);
		let range: { start: Date; end: Date };
		try {
			range = times();
		} catch (e) {
			fail(e);
			return;
		}
		popover.setBusy(true);
		try {
			if (type.getSelectedKey() === "assignment") {
				const input = {
					bauakteId: bauakte.read(), kind: "screed", day: day.getValue(), allDay: allDay.getSelected(), startTime: from.getValue() || null,
					endTime: to.getValue() || null, activity: activity.getValue() || title.getValue(), crewId: null, userIds: [], resourceIds: [], notes: "",
				};
				const problem = assignmentProblem(input);
				if (problem) throw new Error(problem);
				await put(`planning/assignments/${uuidv7()}`, assignmentRequest(input));
				calendarChanged();
				showToast("Einsatz gespeichert");
			} else {
				const eventId = uuidv7();
				await put(`calendar/events/${eventId}`, {
					calendarId: calendar.getSelectedKey(), title: title.getValue().trim() || "(Kein Titel)", location: location.getValue().trim() || null,
					description: description.getValue().trim() || null, kind: "appointment", color: color.getSelected() || null, allDay: allDay.getSelected(),
					start: localIso(range.start), end: localIso(range.end), reminderMinutes: allDay.getSelected() ? [] : [15],
				});
				calendarChanged();
				showToast("Termin gespeichert", {
					action: {
						text: "Rückgängig",
						press: () => void del(`calendar/events/${eventId}`).then(() => { calendarChanged(); showToast("Termin entfernt"); })
							.catch((e) => MessageBox.error(problemMessage(e))),
					},
				});
			}
			popover.close();
		} catch (e) {
			fail(e);
		} finally {
			popover.setBusy(false);
		}
	};
	title.attachSubmit(() => void save());
	const popover: ResponsivePopover = new ResponsivePopover({
		showHeader: false, contentWidth: "28rem", placement: "Auto", title: "Neuer Termin",
		content: [
			new HBox({ renderType: "Bare", items: [new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: "Schließen", press: () => popover.close() })] })
				.addStyleClass("eoEventPopoverHead"),
			new VBox({
				renderType: "Bare",
				items: [title, type, new HBox({ alignItems: "Center", renderType: "Bare", items: [day, from, until, to] }).addStyleClass("eoQuickTime"), allDay, error],
			}).addStyleClass("eoQuickCreateBody"),
			eventBox, assignmentBox,
			new HBox({
				renderType: "Bare",
				items: [
					new Button({ text: "Weitere Optionen", type: "Transparent", press: moreOptions }),
					new Button({ text: "Speichern", type: "Emphasized", press: () => void save() }),
				],
			}).addStyleClass("eoQuickCreateFooter"),
		],
		initialFocus: title,
		afterClose: () => options.onClose?.(),
	}).addStyleClass("eoQuickCreate");
	refresh();
	show(popover, options.anchor);
}

/** Rechtsklick auf einen Termin: Löschen und Farbe (zwölf Farben und „Standard“ = Farbe der Kategorie bzw. des Kalenders). */
export async function openEventContextMenu(options: { eventId: string; occurrenceDate: string | null; anchor: Anchor }): Promise<void> {
	let detail: CalendarEventDetail;
	try {
		detail = await get<CalendarEventDetail>(`calendar/events/${options.eventId}`);
	} catch (error) {
		MessageBox.error(problemMessage(error));
		return;
	}
	if (!detail.canEdit || detail.masked) {
		showToast("Diesen Termin dürfen Sie nicht ändern.", { type: "info" });
		return;
	}
	const dots = new ColorDots({
		selectedKey: detail.color ?? "", noneText: "Standard", noneColor: detail.categoryColor ?? detail.calendarColor ?? "", label: "Farbe des Termins", colors: palette,
		change: async () => {
			const chosen = dots.getSelected() || null;
			popover.close();
			try {
				await put(`calendar/events/${detail.id}`, { ...requestOf(detail), color: chosen, expectedVersion: detail.version });
				calendarChanged();
				showToast(detail.recurrence.frequency !== "none" ? "Farbe für die ganze Serie geändert" : "Farbe geändert");
			} catch (e) {
				MessageBox.error(problemMessage(e));
			}
		},
	});
	const popover: ResponsivePopover = new ResponsivePopover({
		showHeader: false, contentWidth: "20rem", placement: "Auto", title: detail.title,
		content: [new VBox({
			renderType: "Bare",
			items: [
				new Button({
					text: "Löschen", icon: "sap-icon://delete", type: "Transparent",
					press: async () => { popover.close(); await deleteEvent(detail, options.occurrenceDate); },
				}),
				new Label({ text: "Farbe" }),
				dots,
			],
		}).addStyleClass("eoColorMenu")],
	});
	show(popover, options.anchor);
}
