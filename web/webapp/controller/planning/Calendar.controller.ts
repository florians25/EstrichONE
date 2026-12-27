import BaseController from "../BaseController";
import Element from "sap/ui/core/Element";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import EventBus from "sap/ui/core/EventBus";
import Device from "sap/ui/Device";
import type SinglePlanningCalendar from "sap/m/SinglePlanningCalendar";
import SinglePlanningCalendarDayView from "sap/m/SinglePlanningCalendarDayView";
import SinglePlanningCalendarWeekView from "sap/m/SinglePlanningCalendarWeekView";
import SinglePlanningCalendarWorkWeekView from "sap/m/SinglePlanningCalendarWorkWeekView";
import SinglePlanningCalendarMonthView from "sap/m/SinglePlanningCalendarMonthView";
import type SinglePlanningCalendarView from "sap/m/SinglePlanningCalendarView";
import type CalendarAppointment from "sap/ui/unified/CalendarAppointment";
import UnifiedCalendar from "sap/ui/unified/Calendar";
import DateRange from "sap/ui/unified/DateRange";
import ResponsivePopover from "sap/m/ResponsivePopover";
import Dialog from "sap/m/Dialog";
import ResizeHandler from "sap/ui/core/ResizeHandler";
import DateTypeRange from "sap/ui/unified/DateTypeRange";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import VBox from "sap/m/VBox";
import Text from "sap/m/Text";
import Button from "sap/m/Button";
import Menu from "sap/m/Menu";
import MenuItem from "sap/m/MenuItem";
import type Context from "sap/ui/model/Context";
import ThreeDayView from "../../control/ThreeDayView";
import type { GridItem } from "../../control/TimeGrid";
import { showToast } from "../../util/toast";
import type { RouteMatch } from "../../util/router";
import { apiUrl, del, get, post, put } from "../../util/api";
import { addDays, isoDay, mondayOf, parseDay } from "../../util/days";
import { openForm } from "../../util/forms";
import { uuidv7 } from "../../util/ids";
import { session } from "../../util/session";
import { navTo } from "../../util/navigation";
import { draftOf, openAssignment, planningLookups } from "../../util/assignmentDialog";
import { askScope, calendarCategories, calendarChanged, calendarKindText, calendars, openEventDialog } from "../../util/calendarDialog";
import { assignmentMove, categoryVisible, eventColor, palette, planningColorModes, planningLegend, type PlanningColorBy } from "../../util/calendarColors";
import { openCategoriesDialog } from "../../util/calendarCategoriesDialog";
import ColorDots from "../../control/ColorDots";
import { openFeedsDialog, openImportDialog, openSharesDialog } from "../../util/calendarTools";
import { openEventContextMenu, openEventDetails, openQuickCreate } from "../../util/calendarPopovers";
import type TimeGrid from "../../control/TimeGrid";
import {
	attendeeResponses, calendarEventKinds, localIso, parseLocal,
	type CalendarCategory, type CalendarLayer, type CalendarOccurrence, type CalendarOverlay, type CalendarOverlayItem, type CalendarResponse,
} from "../../util/planningModels";
import { navQuery } from "../../util/planningModels";
import type { CrewResponse, PlanningRange, ResourceResponse } from "../../util/models";
import { shortPeople } from "../../util/personName";

type Mode = "tag" | "dreitage" | "woche" | "arbeitswoche" | "monat" | "agenda";
const modes: Mode[] = ["tag", "dreitage", "woche", "arbeitswoche", "monat", "agenda"];
const PREFS_KEY = "eo.calendar.prefs";
const SIDEBAR_KEY = "eo.calendar.sidebar";
/** Breite des Kalenderbereichs: darunter Telefon (Kopf in zwei Zeilen, Knopf „+“), Seitenleiste als Overlay, Ansicht als Auswahl. */
const PHONE_WIDTH = 600;
const DRAWER_WIDTH = 900;
const SEGMENTED_WIDTH = 1100;
/** Telefonbreite des Fensters (vor dem ersten Rendern, z. B. für die Startansicht). */
const phoneWindow = (): boolean => Device.system.phone || (typeof window !== "undefined" && window.innerWidth < PHONE_WIDTH);

function readJson<T>(key: string, fallback: T): T {
	try {
		const raw = window.localStorage.getItem(key);
		return raw ? (JSON.parse(raw) as T) : fallback;
	} catch {
		return fallback;
	}
}
function writeJson(key: string, value: unknown): void {
	try {
		window.localStorage.setItem(key, JSON.stringify(value));
	} catch {
		// Kein Speicher (privates Fenster): Einstellung gilt dann nur für diese Sitzung.
	}
}
const hm = (d: Date) => d.toLocaleTimeString("de-DE", { hour: "2-digit", minute: "2-digit" });
const dayText = (d: Date) => d.toLocaleDateString("de-DE", { weekday: "long", day: "2-digit", month: "long" });

interface Appointment { key: string; title: string; text: string; start: Date; end: Date; color: string; icon: string; tooltip: string; tentative: boolean }

/**
 * Kalender (wie Google Kalender): Tag, 3 Tage, Woche, Mo bis Fr, Monat und Terminübersicht; mehrere Kalender ein- und
 * ausblenden (gilt auf allen Geräten), Baustellenplanung und Abwesenheiten als Ebenen, Suche, Freigaben, Import,
 * Abonnements (iCal). Überschneidende Termine stehen nebeneinander, im Monat „+n weitere“ mit Liste.
 * Änderungen anderer Benutzer erscheinen ohne Neuladen (Ereignisstrom).
 * @namespace estrichone.controller.planning
 */
export default class Calendar extends BaseController {
	private views: Record<Exclude<Mode, "agenda">, SinglePlanningCalendarView> | null = null;
	private occurrences: CalendarOccurrence[] = [];
	private overlay: CalendarOverlayItem[] = [];
	private crews: CrewResponse[] = [];
	private resources: ResourceResponse[] = [];
	private loadSeq = 0;
	/** Umgeschaltete Kategorien, deren Einstellung noch nicht gespeichert ist (gilt über ein zwischenzeitliches Laden). */
	private pendingCategories = new Map<string, boolean>();
	private stream: EventSource | null = null;
	private streamRetry: ReturnType<typeof setTimeout> | undefined;
	private reloadTimer: ReturnType<typeof setTimeout> | undefined;
	/** Prüft, ob die Seite noch angezeigt wird; sonst wird der Strom geschlossen (er belegt eine Verbindung des Browsers). */
	private streamWatch: ReturnType<typeof setInterval> | undefined;
	private readonly onVisibility = (): void => {
		if (document.hidden) this.disconnect();
		else if (this.shown() && !this.stream) {
			this.connect();
			void this.load();
		}
	};
	private popover: ResponsivePopover | Dialog | null = null;
	private menu: Menu | null = null;
	private resizeId: string | null = null;
	/** Termine des Monats im kleinen Kalender (Punkte an Tagen mit Terminen). */
	private miniOccurrences: CalendarOccurrence[] = [];
	private miniMonth = "";
	private miniSeq = 0;

	onInit(): void {
		const prefs = readJson<{ colorMode?: string }>(PREFS_KEY, {});
		const phone = phoneWindow();
		const drawer = phone || window.innerWidth < DRAWER_WIDTH;
		this.local({
			mode: "woche", startDate: new Date(), title: "", headTitle: "", gridDays: [], gridItems: [], busy: false, error: "", notice: "", appointments: [], agenda: [],
			calendars: [], ownCalendars: [], otherCalendars: [],
			colorMode: prefs.colorMode === "kind" ? "kind" : "calendar",
			// Seitenleiste: am Desktop wie zuletzt gewählt (Vorgabe offen), auf schmalen Bildschirmen eingeklappt (Overlay).
			sidebar: !drawer && readJson<boolean>(SIDEBAR_KEY, true) !== false, phone, drawer, compactHead: phone || window.innerWidth < SEGMENTED_WIDTH,
			searchOpen: false, query: "", searching: false, agendaEmpty: "",
			colorModes: planningColorModes, categories: [], canManageCategories: session.has("calendar.admin"),
			legend: Object.values(calendarEventKinds).map((k) => ({ color: k.color, text: k.text })),
			layers: {
				planning: { available: false, visible: false, filter: "all", color: "#0B2D5B", filters: [], colorBy: "bauakte", canPlan: false, legend: [] },
				absences: { available: false, visible: false, color: "#7A5BA8" },
			},
		});
		const spc = this.byId("spc") as SinglePlanningCalendar;
		const id = this.createId("");
		this.views = {
			tag: new SinglePlanningCalendarDayView(`${id}vDay`, { key: "tag", title: "Tag" }),
			dreitage: new ThreeDayView(`${id}vThree`, { key: "dreitage", title: "3 Tage" }),
			woche: new SinglePlanningCalendarWeekView(`${id}vWeek`, { key: "woche", title: "Woche" }),
			arbeitswoche: new SinglePlanningCalendarWorkWeekView(`${id}vWorkWeek`, { key: "arbeitswoche", title: "Mo bis Fr" }),
			monat: new SinglePlanningCalendarMonthView(`${id}vMonth`, { key: "monat", title: "Monat" }),
		};
		spc.addView(this.views.woche);
		this.getView()?.addEventDelegate({ onAfterRendering: () => this.watchSize() });
		EventBus.getInstance().subscribe("estrichone", "calendarChanged", this.changed, this);
		EventBus.getInstance().subscribe("estrichone", "planningChanged", this.changed, this);
		document.addEventListener("visibilitychange", this.onVisibility);
	}

	onExit(): void {
		EventBus.getInstance().unsubscribe("estrichone", "calendarChanged", this.changed, this);
		EventBus.getInstance().unsubscribe("estrichone", "planningChanged", this.changed, this);
		document.removeEventListener("visibilitychange", this.onVisibility);
		if (this.resizeId) ResizeHandler.deregister(this.resizeId);
		this.disconnect();
		this.popover?.destroy();
		this.menu?.destroy();
		for (const view of Object.values(this.views ?? {})) view.destroy();
	}

	private changed(): void { void this.load(); }

	// ---- Aufteilung nach Breite: Seitenleiste, Kopf, Telefon --------------------------------------------------

	private watchSize(): void {
		const root = this.byId("calendarRoot") as Control | undefined;
		if (!root || this.resizeId) return;
		this.resizeId = ResizeHandler.register(root, () => this.applyWidth());
		this.applyWidth();
	}

	/** Breite des Kalenderbereichs (ohne Navigation der App): Telefon, Overlay der Seitenleiste, Ansicht als Auswahl. */
	private applyWidth(): void {
		const root = this.byId("calendarRoot") as Control | undefined;
		const width = (root?.getDomRef() as HTMLElement | null)?.clientWidth ?? 0;
		if (!width) return;
		const m = this.model();
		const phone = width < PHONE_WIDTH;
		const drawer = width < DRAWER_WIDTH;
		const wasDrawer = m.getProperty("/drawer") === true;
		const wasPhone = m.getProperty("/phone") === true;
		m.setProperty("/phone", phone);
		m.setProperty("/compactHead", width < SEGMENTED_WIDTH);
		if (phone !== wasPhone) this.render();
		if (drawer !== wasDrawer) {
			m.setProperty("/drawer", drawer);
			// Wechsel zwischen Overlay und fester Seitenleiste: Overlay startet eingeklappt, am Desktop gilt die gemerkte Einstellung.
			m.setProperty("/sidebar", drawer ? false : readJson<boolean>(SIDEBAR_KEY, true) !== false);
		}
		root?.toggleStyleClass("eoCalPhone", phone);
		root?.toggleStyleClass("eoCalDrawer", drawer);
	}

	onSidebarToggle(): void {
		const m = this.model();
		m.setProperty("/sidebar", m.getProperty("/sidebar") !== true);
		if (!m.getProperty("/drawer")) writeJson(SIDEBAR_KEY, m.getProperty("/sidebar") === true);
	}

	/** Overlay der Seitenleiste nach einer Auswahl schließen (Telefon, Tablet hochkant). */
	private closeDrawer(): void {
		if (this.model().getProperty("/drawer")) this.model().setProperty("/sidebar", false);
	}

	onScrimRendered(e: Event): void {
		const html = e.getSource() as Control;
		const el = html.getDomRef() as HTMLElement | null;
		if (el && !el.dataset["bound"]) {
			el.dataset["bound"] = "1";
			el.addEventListener("click", () => this.closeDrawer());
		}
	}

	onSearchOpen(): void {
		this.model().setProperty("/searchOpen", true);
		setTimeout(() => (this.byId("search") as Control | undefined)?.focus(), 0);
	}

	onRouteMatched(match: RouteMatch): void {
		const m = this.model();
		const mode = match.query.get("ansicht") as Mode | null;
		const date = match.query.get("datum") ?? "";
		// Telefon: Terminübersicht (Woche mit sieben Spalten nur, wenn ausdrücklich gewählt).
		const next: Mode = mode && modes.includes(mode) ? mode : phoneWindow() ? "agenda" : "woche";
		m.setProperty("/mode", next);
		m.setProperty("/startDate", parseDay(/^\d{4}-\d{2}-\d{2}$/.test(date) ? date : isoDay(new Date())));
		this.applyView(next);
		this.connect();
		void this.load().then(() => {
			const open = match.query.get("termin");
			if (open && /^[0-9a-f-]{36}$/i.test(open)) void openEventDialog({ eventId: open });
		});
	}

	// ---- Live: Änderungen anderer Benutzer ------------------------------------------------------------------

	private connect(): void {
		if (this.stream || typeof EventSource === "undefined" || document.hidden) return;
		const source = new EventSource(apiUrl("calendar/stream"), { withCredentials: true });
		this.stream = source;
		// Seite verlassen oder Tab im Hintergrund: Strom schließen. Offene Ströme aller Tabs belegen sonst die wenigen
		// Verbindungen, die ein Browser je Server über HTTP/1.1 öffnet (6), und alle übrigen Anfragen warten.
		clearInterval(this.streamWatch);
		this.streamWatch = setInterval(() => { if (!this.shown()) this.disconnect(); }, 5_000);
		const reload = () => {
			clearTimeout(this.reloadTimer);
			// Seite verlassen (Ansichten bleiben erhalten): Strom schließen, beim nächsten Aufruf neu verbinden.
			if (!this.shown()) {
				this.disconnect();
				return;
			}
			this.reloadTimer = setTimeout(() => void this.load(), 400);
		};
		for (const type of ["event", "calendar", "response", "planning"]) source.addEventListener(type, reload);
		// Nach einem Abbruch wieder verbunden: verpasste Änderungen nachladen.
		let opened = false;
		source.onopen = () => {
			if (opened) reload();
			opened = true;
		};
		source.onerror = () => {
			if (source.readyState === EventSource.CLOSED) {
				this.stream = null;
				clearTimeout(this.streamRetry);
				this.streamRetry = setTimeout(() => {
					if (!this.shown()) return;
					this.connect();
					void this.load();
				}, 15_000);
			}
		};
	}

	private shown(): boolean {
		const dom = this.getView()?.getDomRef() as HTMLElement | null | undefined;
		return !!dom && dom.isConnected && dom.offsetParent !== null;
	}

	private disconnect(): void {
		clearInterval(this.streamWatch);
		this.streamWatch = undefined;
		clearTimeout(this.streamRetry);
		clearTimeout(this.reloadTimer);
		this.stream?.close();
		this.stream = null;
	}

	// ---- Ansicht und Zeitraum -------------------------------------------------------------------------------

	/** Genau eine Ansicht im SinglePlanningCalendar; die Umschaltung (inkl. Terminübersicht) liegt in eigener Hand. */
	private applyView(mode: Mode): void {
		const spc = this.byId("spc") as SinglePlanningCalendar;
		// Tag, 3 Tage und Woche zeigt das eigene Zeitraster (TimeGrid), der SinglePlanningCalendar nur noch den Monat.
		if (!this.views || mode !== "monat") return;
		const wanted = this.views[mode];
		const current = spc.getViews()[0];
		if (current !== wanted) {
			spc.removeAllViews();
			// removeAllViews() entfernt die Umschalt-Einträge („<Ansicht>--item“) nur, ohne sie zu zerstören: beim erneuten
			// Hinzufügen derselben Ansicht gäbe es sonst eine doppelte ID („duplicate id …vWeek--item“).
			for (const view of Object.values(this.views)) Element.getElementById(`${view.getId()}--item`)?.destroy();
			spc.addView(wanted);
			spc.setSelectedView(wanted);
		}
	}

	private anchor(): string { return isoDay(this.model().getProperty("/startDate") as Date); }

	/** Geladener Zeitraum: sichtbare Tage der Ansicht (Monat inkl. angrenzender Wochen, Terminübersicht 30 Tage). */
	private range(): { from: string; to: string } {
		const mode = this.model().getProperty("/mode") as Mode;
		const a = this.anchor();
		if (mode === "tag") return { from: a, to: a };
		if (mode === "dreitage") return { from: a, to: addDays(a, 2) };
		if (mode === "woche" || mode === "arbeitswoche") return { from: mondayOf(a), to: addDays(mondayOf(a), 6) };
		if (mode === "agenda") return { from: a, to: addDays(a, 29) };
		const first = `${a.slice(0, 7)}-01`;
		const f = parseDay(first);
		const last = isoDay(new Date(f.getFullYear(), f.getMonth() + 1, 0));
		return { from: mondayOf(first), to: addDays(mondayOf(last), 6) };
	}

	private go(values: { ansicht?: Mode; datum?: string }): void {
		this.model().setProperty("/searching", false);
		navQuery({ ansicht: values.ansicht ?? String(this.model().getProperty("/mode")), datum: values.datum ?? this.anchor(), termin: null });
	}

	onMode(e: Event): void {
		const key = String((e.getSource() as Control & { getSelectedKey(): string }).getSelectedKey()) as Mode;
		this.go({ ansicht: key });
	}

	onStartDateChange(e: Event): void {
		const spc = e.getSource() as SinglePlanningCalendar;
		const start = spc.getStartDate() as Date;
		if (isoDay(start) !== this.anchor()) this.go({ datum: isoDay(start) });
	}

	onHeaderDate(e: Event): void {
		this.go({ ansicht: "tag", datum: isoDay(e.getParameter("date" as never) as Date) });
	}

	/** Monat: „+n weitere“ öffnet die Liste aller Einträge des Tages (wie Google Kalender). */
	onMore(e: Event): void {
		this.showDayList(e.getParameter("date" as never) as Date, e.getParameter("sourceLink" as never) as Control | undefined);
	}

	private showDayList(date: Date, link?: Control | HTMLElement): void {
		const day = isoDay(date);
		const start = parseDay(day).getTime();
		const end = start + 86400_000;
		const items = (this.model().getProperty("/appointments") as Appointment[])
			.filter((a) => a.start.getTime() < end && a.end.getTime() > start)
			.sort((x, y) => x.start.getTime() - y.start.getTime());
		const list = new List({
			items: items.map((a) => {
				const allDay = a.start.getHours() === 0 && a.start.getMinutes() === 0 && a.end.getHours() === 0 && a.end.getMinutes() === 0;
				return new StandardListItem({
					title: a.title, description: [allDay ? "ganztags" : `${hm(a.start)} bis ${hm(a.end)}`, a.text].filter(Boolean).join(", "),
					icon: a.icon || "sap-icon://appointment", type: "Active", wrapping: true,
					press: () => { this.popover?.close(); this.open(a.key, link); },
				}).addStyleClass("eoMoreItem").data("color", a.color);
			}),
		});
		this.showPopover(dayText(date), [list, new Button({ text: "Tagesansicht öffnen", type: "Transparent", press: () => { this.popover?.close(); this.go({ ansicht: "tag", datum: day }); } })], link);
	}

	onMiniSelect(e: Event): void {
		const cal = e.getSource() as UnifiedCalendar;
		const date = cal.getSelectedDates()[0]?.getStartDate();
		this.closeDrawer();
		if (date) this.go({ datum: isoDay(date as Date) });
	}

	/** Kleiner Kalender auf einen anderen Monat geblättert: Punkte für diesen Monat laden. */
	onMiniMonth(e: Event): void {
		const start = (e.getSource() as UnifiedCalendar).getStartDate() as Date | undefined;
		if (start) void this.loadMini(isoDay(start).slice(0, 7));
	}

	onToday(): void { this.go({ datum: isoDay(new Date()) }); }

	/** Ein Zeitraum zurück bzw. weiter: Tag, 3 Tage, Woche, Monat; die Terminübersicht um 30 Tage. */
	private step(direction: 1 | -1): void {
		const mode = this.model().getProperty("/mode") as Mode;
		const a = this.anchor();
		if (mode === "monat") {
			const d = parseDay(a);
			this.go({ datum: isoDay(new Date(d.getFullYear(), d.getMonth() + direction, 1)) });
			return;
		}
		const days = mode === "tag" ? 1 : mode === "dreitage" ? 3 : mode === "agenda" ? 30 : 7;
		this.go({ datum: addDays(a, direction * days) });
	}

	onPrev(): void { this.step(-1); }
	onNext(): void { this.step(1); }

	/** Monat und Jahr mit Pfeil: kleiner Kalender zur Auswahl des Datums (wie im Google Kalender). */
	onPickDate(e: Event): void {
		const button = e.getSource() as Control;
		const picker = new UnifiedCalendar({
			calendarWeekNumbering: "ISO_8601",
			select: () => {
				const date = picker.getSelectedDates()[0]?.getStartDate() as Date | undefined;
				this.popover?.close();
				if (date) this.go({ datum: isoDay(date) });
			},
		});
		picker.addSelectedDate(new DateRange({ startDate: parseDay(this.anchor()) }));
		picker.focusDate(parseDay(this.anchor()) as never);
		this.showPopover("Datum wählen", [picker], button);
	}

	onGridSelect(e: Event): void {
		this.open(String(e.getParameter("key" as never)), e.getParameter("domRef" as never) as HTMLElement);
	}

	onGridCreate(e: Event): void {
		// Schnellerfassung neben dem Platzhalter „(Kein Titel)“; beim Schließen verschwindet der Platzhalter.
		const grid = e.getSource() as TimeGrid;
		const anchor = (e.getParameter("domRef" as never) as HTMLElement | null) ?? grid;
		void openQuickCreate({ start: e.getParameter("start" as never) as Date, end: e.getParameter("end" as never) as Date,
			allDay: e.getParameter("allDay" as never) as boolean, anchor, onClose: () => grid.clearDraft() });
	}

	/** Rechtsklick auf einen Termin im Raster: Löschen und Farbe. */
	onGridContextMenu(e: Event): void {
		const k = this.parseKey(String(e.getParameter("key" as never)));
		if (k.type === "o") return;
		void openEventContextMenu({ eventId: k.id, occurrenceDate: k.occurrence, anchor: e.getParameter("domRef" as never) as HTMLElement });
	}

	onGridMove(e: Event): void {
		void this.move(String(e.getParameter("key" as never)), e.getParameter("start" as never) as Date, e.getParameter("end" as never) as Date,
			e.getParameter("resize" as never) === true);
	}

	/** „+N“ im Raster: alle Termine dieses Zeitabschnitts bzw. Tages als Liste. */
	onGridMore(e: Event): void {
		this.showDayList(e.getParameter("day" as never) as Date, e.getParameter("domRef" as never) as HTMLElement);
	}

	onGridDay(e: Event): void {
		this.go({ ansicht: "tag", datum: isoDay(e.getParameter("day" as never) as Date) });
	}

	agendaGroup(context: Context): { key: string; text: string } {
		const key = String(context.getProperty("dayKey"));
		return { key, text: dayText(parseDay(key)) };
	}

	/** Einstellungen der Reihe nach an den Server. */
	private prefQueue: Promise<void> = Promise.resolve();

	private savePrefs(): void {
		const m = this.model();
		writeJson(PREFS_KEY, { colorMode: m.getProperty("/colorMode") });
	}

	/** Darstellung: Farben der Termine nach Kalender oder nach Terminart. */
	onViewSettings(e: Event): void {
		const button = e.getSource() as Control;
		const current = this.model().getProperty("/colorMode") as string;
		const choose = (mode: string) => {
			this.model().setProperty("/colorMode", mode);
			this.savePrefs();
			this.render();
		};
		this.openMenu("Darstellung", [
			new MenuItem({ text: "Farben nach Kalender", icon: current === "calendar" ? "sap-icon://accept" : "", press: () => choose("calendar") }),
			new MenuItem({ text: "Farben nach Terminart", icon: current === "kind" ? "sap-icon://accept" : "", press: () => choose("kind") }),
		], button);
	}

	/** „+“ bei den Kalendern: neuen Kalender anlegen, Termine importieren oder Kalender abonnieren. */
	onAddMenu(e: Event): void {
		this.openMenu("Kalender hinzufügen", [
			new MenuItem({ text: "Neuer Kalender", icon: "sap-icon://add", press: () => void this.editCalendar(null) }),
			new MenuItem({ text: "Termine importieren", icon: "sap-icon://upload", press: () => this.onImport() }),
			new MenuItem({ text: "Kalender abonnieren", icon: "sap-icon://chain-link", press: () => this.onFeeds() }),
		], e.getSource() as Control);
	}

	private openMenu(title: string, items: MenuItem[], anchor: Control): void {
		this.menu?.destroy();
		this.menu = new Menu({ title, items });
		this.getView()?.addDependent(this.menu);
		this.menu.openBy(anchor, false);
	}

	/** Kalender ein- oder ausblenden: gilt für den Benutzer auf allen Geräten. */
	onToggleCalendar(e: Event): void {
		const c = (e.getSource() as Control).getBindingContext("view")?.getObject() as CalendarResponse & { visible: boolean };
		this.render();
		// Nacheinander senden: schnelles Aus- und Einblenden darf sich auf dem Server nicht überholen.
		const hidden = !c.visible;
		this.prefQueue = this.prefQueue.then(() => put(`calendar/preferences/${c.id}`, { hidden }))
			.then(() => undefined, () => { showToast("Die Einstellung konnte nicht gespeichert werden."); });
	}

	/** Kategorie ein- oder ausblenden (Filter): gilt für den Benutzer auf allen Geräten. */
	onToggleCategory(e: Event): void {
		const c = (e.getSource() as Control).getBindingContext("view")?.getObject() as CalendarCategory & { visible: boolean };
		// Laufendes Laden (z. B. nach einer Live-Aktualisierung) verwerfen: es kennt den neuen Filter noch nicht.
		this.loadSeq++;
		this.render();
		const hidden = !c.visible;
		this.pendingCategories.set(c.id, hidden);
		this.prefQueue = this.prefQueue.then(() => put(`calendar/preferences/category:${c.id}`, { hidden }))
			.then(() => undefined, () => { showToast("Die Einstellung konnte nicht gespeichert werden."); })
			.then(() => {
				if (this.pendingCategories.get(c.id) === hidden) this.pendingCategories.delete(c.id);
				return this.load();
			});
	}

	/** Kategorien pflegen (Name, Farbe, Reihenfolge, aktiv): mit „Kalender verwalten“. */
	async onManageCategories(): Promise<void> {
		if (await openCategoriesDialog()) await this.load();
	}

	onToggleLayer(e: Event): void {
		const planning = (e.getSource() as Control).getId().endsWith("layerPlanning");
		const visible = this.model().getProperty(planning ? "/layers/planning/visible" : "/layers/absences/visible") as boolean;
		this.prefQueue = this.prefQueue.then(() => put(`calendar/preferences/${planning ? "layer:planning" : "layer:absences"}`, { hidden: !visible }))
			.then(() => this.load(), () => { showToast("Die Einstellung konnte nicht gespeichert werden."); });
	}

	/** Farbe der Einsätze: je Bauakte (Vorgabe), je Kolonne oder eine Farbe für die ganze Ebene. */
	onPlanningColorBy(): void {
		const colorBy = this.model().getProperty("/layers/planning/colorBy") as PlanningColorBy;
		this.prefQueue = this.prefQueue.then(() => put("calendar/preferences/layer:planning", { colorBy }))
			.then(() => this.load(), () => { showToast("Die Einstellung konnte nicht gespeichert werden."); });
	}

	/** Eine Farbe für die Ebene Baustellenplanung wählen (bei „Eine Farbe“). */
	onPlanningColor(e: Event): void {
		const color = String(e.getParameter("key" as never) ?? "");
		if (!color) return;
		this.model().setProperty("/layers/planning/color", color);
		this.prefQueue = this.prefQueue.then(() => put("calendar/preferences/layer:planning", { color, colorBy: "layer" }))
			.then(() => this.load(), () => { showToast("Die Einstellung konnte nicht gespeichert werden."); });
	}

	/** Einsatz direkt im Kalender planen: der Termin-Dialog mit Art „Einsatz (Baustelle)“. */
	onNewAssignment(): void {
		const start = parseDay(this.anchor());
		if (isoDay(start) === isoDay(new Date())) start.setHours(Math.min(Math.max(new Date().getHours() + 1, 7), 16), 0, 0, 0);
		else start.setHours(7, 0, 0, 0);
		void openEventDialog({ defaults: { start, end: new Date(start.getTime() + 8 * 3600_000), assignment: true } });
	}

	onPlanningFilter(): void {
		const filter = this.model().getProperty("/layers/planning/filter") as string;
		void put("calendar/preferences/layer:planning", { filter }).then(() => this.load())
			.catch(() => showToast("Die Einstellung konnte nicht gespeichert werden."));
	}

	// ---- Laden und Darstellen ----------------------------------------------------------------------------

	private async load(): Promise<void> {
		const m = this.model();
		const seq = ++this.loadSeq;
		const { from, to } = this.range();
		m.setProperty("/busy", true);
		m.setProperty("/error", "");
		try {
			const [all, occurrences, layers, lookups, categoryList] = await Promise.all([
				calendars(true), get<CalendarOccurrence[]>("calendar/events", { from, to }),
				get<CalendarLayer[]>("calendar/layers").catch(() => [] as CalendarLayer[]),
				planningLookups().catch(() => ({ crews: [] as CrewResponse[], resources: [] as ResourceResponse[] })),
				calendarCategories(true),
			]);
			const planning = layers.find((l) => l.key === "planning" || l.key === "layer:planning");
			const absences = layers.find((l) => l.key === "absences" || l.key === "layer:absences");
			const wantOverlay = (planning?.available && !planning.hidden) || (absences?.available && !absences.hidden);
			const overlay = wantOverlay ? await get<CalendarOverlay>("calendar/overlay", { from, to }).catch(() => null) : null;
			if (seq !== this.loadSeq) return;
			this.occurrences = occurrences;
			this.overlay = overlay?.items ?? [];
			this.crews = lookups.crews;
			this.resources = lookups.resources;
			const list = all.filter((c) => c.isActive).map((c) => ({
				...c, visible: !c.hidden, displayColor: c.displayColor ?? c.color, kindText: calendarKindText(c),
				tooltip: `${c.name} (${calendarKindText(c)})${c.isPrivate ? ", nur für Sie sichtbar" : ""}`,
			}));
			// „Meine Kalender“: eigene Kalender; „Weitere Kalender“: Firma, Team, Kolonnen, Fahrzeuge und Kalender anderer.
			const me = session.userId;
			const own = (c: CalendarResponse) => !!me && c.ownerUserId === me;
			m.setProperty("/calendars", list);
			m.setProperty("/ownCalendars", list.filter(own));
			m.setProperty("/otherCalendars", list.filter((c) => !own(c)));
			m.setProperty("/categories", categoryList.map((c) => ({ ...c, visible: !(this.pendingCategories.get(c.id) ?? c.hidden) })));
			const filters = [
				...(planning?.canSeeAll ? [{ key: "all", text: "Alle Einsätze" }] : []),
				{ key: "mine", text: "Meine Einsätze" },
				...(planning?.canSeeAll ? this.crews.filter((c) => c.isActive).map((c) => ({ key: `crew:${c.id}`, text: `Kolonne ${c.name}` })) : []),
			];
			m.setProperty("/layers", {
				planning: {
					available: !!planning?.available, visible: !!planning && !planning.hidden, filter: overlay?.planningFilter ?? planning?.filter ?? "mine",
					color: planning?.color ?? "#0B2D5B", filters, colorBy: planning?.colorBy ?? "bauakte", canPlan: !!planning?.canPlan,
					legend: planningLegend(this.overlay, (planning?.colorBy ?? "bauakte") as PlanningColorBy),
				},
				absences: { available: !!absences?.available, visible: !!absences && !absences.hidden, color: absences?.color ?? "#7A5BA8" },
			});
		} catch (error) {
			// Überholte Anfrage (inzwischen weitergeblättert): weder Meldung noch Neuzeichnen mit altem Stand.
			if (seq !== this.loadSeq) return;
			m.setProperty("/error", (error as Error).message);
		}
		m.setProperty("/busy", false);
		this.render();
		const mini = this.byId("mini") as UnifiedCalendar | undefined;
		if (mini) {
			mini.removeAllSelectedDates();
			mini.addSelectedDate(new DateRange({ startDate: parseDay(this.anchor()) }));
			mini.displayDate(parseDay(this.anchor()));
		}
		await this.loadMini(this.anchor().slice(0, 7), true);
	}

	/** Termine eines Monats für die Punkte im kleinen Kalender (Monat inkl. angrenzender Wochen). */
	private async loadMini(month: string, force = false): Promise<void> {
		if (!force && month === this.miniMonth) return;
		const seq = ++this.miniSeq;
		const first = parseDay(`${month}-01`);
		const last = isoDay(new Date(first.getFullYear(), first.getMonth() + 1, 0));
		const from = mondayOf(`${month}-01`);
		const to = addDays(mondayOf(last), 6);
		const loaded = this.range();
		const inLoaded = loaded.from <= from && loaded.to >= to;
		const list = inLoaded ? this.occurrences : await get<CalendarOccurrence[]>("calendar/events", { from, to }).catch(() => null);
		if (seq !== this.miniSeq || !list) return;
		this.miniMonth = month;
		this.miniOccurrences = list;
		this.renderMiniDots();
	}

	private renderMiniDots(): void {
		const mini = this.byId("mini") as UnifiedCalendar | undefined;
		if (!mini) return;
		const shown = this.shownFilter();
		const days = new Set<string>();
		for (const o of this.miniOccurrences.filter(shown)) {
			const start = parseLocal(o.start);
			const end = parseLocal(o.end);
			// Ganztägige und mehrtägige Termine: jeder Tag bis vor dem Ende; höchstens sechs Wochen.
			for (let d = isoDay(start), i = 0; i < 42; d = addDays(d, 1), i++) {
				days.add(d);
				if (parseDay(addDays(d, 1)).getTime() >= end.getTime()) break;
			}
		}
		mini.destroySpecialDates();
		for (const d of days) mini.addSpecialDate(new DateTypeRange({ startDate: parseDay(d), type: "Type10", tooltip: "Termine an diesem Tag" }));
	}

	/** Sichtbare Termine: Kalender eingeblendet und Kategorie nicht ausgeblendet. */
	private shownFilter(): (o: CalendarOccurrence) => boolean {
		const m = this.model();
		const list = (m.getProperty("/calendars") ?? []) as (CalendarResponse & { visible: boolean })[];
		const visible = new Set(list.filter((c) => c.visible).map((c) => c.id));
		const hiddenCategories = new Set(((m.getProperty("/categories") ?? []) as (CalendarCategory & { visible: boolean })[])
			.filter((c) => !c.visible).map((c) => c.id));
		return (o: CalendarOccurrence) => visible.has(o.calendarId) && categoryVisible(o, hiddenCategories);
	}

	private colorOf(o: CalendarOccurrence, calendarColor: string): string {
		return this.model().getProperty("/colorMode") === "kind"
			? eventColor(o, calendarColor, calendarEventKinds[o.kind]?.color ?? null)
			: eventColor(o, calendarColor);
	}

	private appointmentOf(o: CalendarOccurrence, colors: Map<string, string>): Appointment {
		const kind = calendarEventKinds[o.kind];
		// Einladungen und Zusagen nur, wenn eingeschaltet (Einstellungen › Kalender): sonst keine gestrichelten Kacheln.
		const invited = session.calendarInvitations ? o.myResponse : null;
		const response = invited && invited !== "accepted" ? attendeeResponses[invited]?.text : null;
		return {
			key: `e:${o.eventId}:${o.occurrenceDate ?? ""}:${o.start}`, title: o.title,
			text: [o.location, o.people.length ? shortPeople(o.people) : null, o.bauakteTitle].filter(Boolean).join(", "),
			start: parseLocal(o.start), end: parseLocal(o.end), color: this.colorOf(o, colors.get(o.calendarId) ?? o.calendarColor),
			icon: o.isRecurring ? "sap-icon://repost" : kind?.icon ?? "",
			tooltip: [o.title, o.calendarName, o.categoryName ? `Kategorie: ${o.categoryName}` : null, kind?.text, o.location,
				response ? `Ihre Antwort: ${response}` : null, o.description].filter(Boolean).join("\n"),
			tentative: invited === "needsAction" || invited === "tentative",
		};
	}

	private overlayAppointment(i: CalendarOverlayItem): Appointment {
		const planning = i.layer === "planning";
		return {
			key: `o:${i.layer}:${i.id}:${i.day}`, title: i.title, text: i.subtitle ?? "",
			start: parseLocal(i.start), end: parseLocal(i.end), color: i.color,
			icon: planning ? "sap-icon://building" : "sap-icon://general-leave-request",
			tooltip: [planning ? "Baustellenplanung" : "Abwesenheit", i.title, i.subtitle, i.address, ...i.warnings].filter(Boolean).join("\n"),
			tentative: false,
		};
	}

	private render(): void {
		const m = this.model();
		const list = m.getProperty("/calendars") as (CalendarResponse & { visible: boolean; displayColor: string })[];
		const colors = new Map(list.map((c) => [c.id, c.displayColor]));
		const shown = this.shownFilter();
		this.renderMiniDots();
		const appointments = [
			...this.occurrences.filter(shown).map((o) => this.appointmentOf(o, colors)),
			...this.overlay.map((i) => this.overlayAppointment(i)),
		];
		m.setProperty("/appointments", appointments);
		if (m.getProperty("/searching")) return;
		const mode = m.getProperty("/mode") as Mode;
		const a = parseDay(this.anchor());
		if (mode !== "monat" && mode !== "agenda") {
			const { from } = this.range();
			const count = mode === "tag" ? 1 : mode === "dreitage" ? 3 : mode === "arbeitswoche" ? 5 : 7;
			const days = Array.from({ length: count }, (_, i) => parseDay(addDays(from, i)));
			const items: GridItem[] = [
				...this.occurrences.filter(shown).map((o) => {
					const x = this.appointmentOf(o, colors);
					return { key: x.key, title: x.title, text: x.text, start: x.start, end: x.end, color: x.color, allDay: o.allDay, tentative: x.tentative,
						tooltip: x.tooltip, editable: o.canEdit };
				}),
				...this.overlay.map((i) => {
					const x = this.overlayAppointment(i);
					return { key: x.key, title: x.title, text: x.text, start: x.start, end: x.end, color: x.color, allDay: i.allDay, tentative: false,
						tooltip: x.tooltip, editable: i.layer === "planning" && i.editable === true };
				}),
			];
			m.setProperty("/gridDays", days);
			m.setProperty("/gridItems", items);
		}
		m.setProperty("/title", mode === "monat" ? a.toLocaleDateString("de-DE", { month: "long", year: "numeric" })
			: mode === "agenda" ? `Termine ab ${a.toLocaleDateString("de-DE", { day: "2-digit", month: "long", year: "numeric" })}` : "Kalender");
		m.setProperty("/headTitle", this.headTitle(mode, a, m.getProperty("/phone") === true));
		m.setProperty("/agendaEmpty", "Keine Termine in den nächsten 30 Tagen.");
		m.setProperty("/agenda", this.agendaRows(appointments));
	}

	/** Überschrift im Kopf: Monat und Jahr des sichtbaren Zeitraums (über zwei Monate „Dezember bis Januar 2027“). */
	private headTitle(mode: Mode, anchor: Date, phone: boolean): string {
		const month = (d: Date, year: boolean) => d.toLocaleDateString("de-DE", year ? { month: phone ? "short" : "long", year: "numeric" } : { month: phone ? "short" : "long" });
		if (mode === "monat" || mode === "agenda") return month(anchor, true);
		const days = this.model().getProperty("/gridDays") as Date[];
		const first = days[0] ?? anchor;
		const last = days[days.length - 1] ?? anchor;
		return first.getMonth() === last.getMonth() ? month(first, true)
			: `${month(first, first.getFullYear() !== last.getFullYear())} bis ${month(last, true)}`;
	}

	private agendaRows(appointments: Appointment[]): object[] {
		return appointments.slice().sort((x, y) => x.start.getTime() - y.start.getTime()).map((x) => {
			const allDay = x.start.getHours() === 0 && x.start.getMinutes() === 0 && x.end.getHours() === 0 && x.end.getMinutes() === 0;
			return {
				key: x.key, title: x.title, meta: x.text, color: x.color, icon: x.icon || "sap-icon://appointment", kindText: x.tooltip.split("\n")[1] ?? "",
				dayKey: isoDay(x.start), timeFrom: allDay ? "ganztags" : hm(x.start), timeTo: allDay ? "" : hm(x.end),
			};
		});
	}

	// ---- Suche ------------------------------------------------------------------------------------------

	async onSearch(): Promise<void> {
		const m = this.model();
		const q = String(m.getProperty("/query") ?? "").trim();
		if (q.length < 2) {
			this.onEndSearch();
			return;
		}
		m.setProperty("/searching", true);
		m.setProperty("/busy", true);
		try {
			const found = await get<CalendarOccurrence[]>("calendar/search", { q });
			const list = m.getProperty("/calendars") as (CalendarResponse & { displayColor: string })[];
			const colors = new Map(list.map((c) => [c.id, c.displayColor]));
			m.setProperty("/title", `Suchergebnisse für „${q}“`);
			m.setProperty("/agendaEmpty", "Keine passenden Termine gefunden.");
			m.setProperty("/agenda", this.agendaRows(found.map((o) => this.appointmentOf(o, colors))));
		} catch (error) {
			m.setProperty("/error", (error as Error).message);
		}
		m.setProperty("/busy", false);
	}

	onEndSearch(): void {
		const m = this.model();
		m.setProperty("/searching", false);
		m.setProperty("/searchOpen", false);
		m.setProperty("/query", "");
		this.render();
	}

	// ---- Termine öffnen, anlegen, verschieben -------------------------------------------------------------

	private parseKey(key: string): { type: string; id: string; occurrence: string | null; start: string | null; layer: string | null } {
		const [type, ...rest] = key.split(":");
		if (type === "o") return { type, layer: rest[0], id: rest[1], occurrence: rest[2] ?? null, start: null };
		const [id, occurrence, ...time] = rest;
		return { type, id, occurrence: occurrence || null, start: time.length ? time.join(":") : null, layer: null };
	}

	private open(key: string, anchor?: Control | HTMLElement): void {
		const k = this.parseKey(key);
		if (k.type === "o") {
			const item = this.overlay.find((x) => x.id === k.id && x.day === k.occurrence && x.layer === k.layer);
			if (item) this.openOverlay(item, anchor);
			return;
		}
		if (anchor) void openEventDetails({ eventId: k.id, occurrenceDate: k.occurrence, occurrenceStart: k.start ?? undefined, anchor });
		else void openEventDialog({ eventId: k.id, occurrenceDate: k.occurrence, occurrenceStart: k.start ?? undefined });
	}

	/** Eintrag der Baustellenplanung bzw. Abwesenheit: Kurzinfo mit Sprung in Einsatz oder Bauakte. */
	private openOverlay(item: CalendarOverlayItem, anchor?: Control | HTMLElement): void {
		const planning = item.layer === "planning";
		const start = parseLocal(item.start);
		const end = parseLocal(item.end);
		const lines = [
			item.allDay ? `${dayText(start)}, ganztags` : `${dayText(start)}, ${hm(start)} bis ${hm(end)}`,
			item.activity, item.crewName ? `Kolonne ${item.crewName}` : null,
			item.people.length ? `Personen: ${item.people.map((p) => p.name).join(", ")}` : null,
			item.resources.length ? `Geräte und Fahrzeuge: ${item.resources.join(", ")}` : null,
			item.address, item.notes, ...item.warnings,
		].filter(Boolean) as string[];
		const buttons: Button[] = [];
		if (planning && item.bauakteId) {
			buttons.push(new Button({ text: "Bauakte öffnen", icon: "sap-icon://folder-full", press: () => { this.popover?.close(); navTo(`/bauakten/${item.bauakteId}`); } }));
		}
		if (planning && session.has("planning.read")) {
			buttons.push(new Button({
				text: session.has("planning.manage") ? "Einsatz bearbeiten" : "Einsatz ansehen", icon: "sap-icon://edit",
				press: async () => {
					this.popover?.close();
					const range = await get<PlanningRange>("planning/range", { from: item.day, to: item.day }).catch(() => null);
					const a = range?.assignments.find((x) => x.id === item.id);
					if (a) await openAssignment(draftOf(a, this.crews));
					else navTo(`/planung?ansicht=tag&datum=${item.day}`);
				},
			}));
		}
		this.showPopover(planning ? "Baustellenplanung" : "Abwesenheit", [
			new Text({ text: item.title }).addStyleClass("eoStrong"),
			...lines.map((l) => new Text({ text: l })),
			...(buttons.length ? [new VBox({ items: buttons }).addStyleClass("sapUiSmallMarginTop")] : []),
		], anchor);
	}

	private showPopover(title: string, content: Control[], anchor?: Control | HTMLElement): void {
		this.popover?.destroy();
		if (this.model().getProperty("/phone")) {
			// Telefon: Vollbild mit Titel und Schließen, gut lesbar statt eines schmalen Popovers.
			const dialog: Dialog = new Dialog({
				title, stretch: true, content: [new VBox({ items: content }).addStyleClass("sapUiSmallMargin")],
				endButton: new Button({ text: "Schließen", press: () => dialog.close() }),
			}).addStyleClass("eoCalPhoneDialog");
			this.popover = dialog;
			this.getView()?.addDependent(dialog);
			dialog.open();
			return;
		}
		this.popover = new ResponsivePopover({
			title, contentWidth: "22rem", placement: "Auto", showHeader: true,
			content: [new VBox({ items: content }).addStyleClass("sapUiSmallMargin")],
			afterClose: () => { /* bleibt bis zum nächsten Öffnen bestehen */ },
		});
		this.getView()?.addDependent(this.popover);
		const target = anchor ?? (this.byId("spc") as Control);
		(this.popover as ResponsivePopover).openBy(target);
	}

	onSelect(e: Event): void {
		const appointment = e.getParameter("appointment" as never) as CalendarAppointment | null;
		if (!appointment) return;
		appointment.setSelected(false);
		this.open(appointment.getKey(), (appointment.getDomRef() as HTMLElement | null) ?? undefined);
	}

	onAgendaPress(e: Event): void {
		const source = e.getSource() as Control;
		const item = source.getBindingContext("view")?.getObject() as { key: string };
		this.open(item.key, source);
	}

	onNew(): void {
		const start = new Date();
		start.setMinutes(0, 0, 0);
		// Nächste volle Stunde, aber im sichtbaren Bereich (6 bis 21 Uhr) und am selben Tag.
		start.setHours(Math.min(Math.max(start.getHours() + 1, 8), 17));
		const day = parseDay(this.anchor());
		if (isoDay(day) !== isoDay(new Date())) start.setFullYear(day.getFullYear(), day.getMonth(), day.getDate());
		void openEventDialog({ defaults: { start, end: new Date(start.getTime() + 3600_000) } });
	}

	onCreate(e: Event): void {
		const start = e.getParameter("startDate" as never) as Date;
		const end = e.getParameter("endDate" as never) as Date;
		const mode = this.model().getProperty("/mode") as Mode;
		const allDay = mode === "monat" || (start.getHours() === 0 && start.getMinutes() === 0 && end.getHours() === 0 && end.getMinutes() === 0 && end > start);
		void openQuickCreate({ start, end, allDay, anchor: this.byId("spc") as Control });
	}

	onCell(e: Event): void {
		// Monatsansicht: Klick in einen leeren Tag legt einen ganztägigen Termin an.
		if (this.model().getProperty("/mode") !== "monat") return;
		const start = e.getParameter("startDate" as never) as Date;
		if (start) void openQuickCreate({ start, end: new Date(start.getFullYear(), start.getMonth(), start.getDate() + 1), allDay: true, anchor: this.byId("spc") as Control });
	}

	onDrop(e: Event): void {
		const appointment = e.getParameter("appointment" as never) as CalendarAppointment;
		void this.move(appointment.getKey(), e.getParameter("startDate" as never) as Date, e.getParameter("endDate" as never) as Date);
	}

	onResize(e: Event): void {
		const appointment = e.getParameter("appointment" as never) as CalendarAppointment;
		void this.move(appointment.getKey(), e.getParameter("startDate" as never) as Date, e.getParameter("endDate" as never) as Date, true);
	}

	/** Verschieben abgelehnt oder abgebrochen: Kachel zurück an ihren Platz, auch wenn sich an den Daten nichts geändert hat. */
	private resetGrid(): void {
		this.render();
		(this.byId("grid") as TimeGrid | undefined)?.resetDrag();
		(this.byId("spc") as Control | undefined)?.invalidate();
	}

	private async move(key: string, start: Date, end: Date, resized = false): Promise<void> {
		const k = this.parseKey(key);
		const allDay = start.getHours() === 0 && start.getMinutes() === 0 && end.getHours() === 0 && end.getMinutes() === 0 && end > start;
		if (k.type === "o") {
			await this.moveAssignment(k.layer, k.id, k.occurrence, start, end, resized);
			return;
		}
		const o = this.occurrences.find((x) => x.eventId === k.id && x.start === k.start);
		if (!o?.canEdit) {
			showToast("Diesen Termin dürfen Sie nicht ändern.");
			this.resetGrid();
			return;
		}
		let scope = "series";
		if (o.isRecurring) {
			const chosen = await askScope("Verschieben");
			if (!chosen) {
				this.resetGrid();
				return;
			}
			scope = chosen;
		}
		const ok = await this.run(() => post(`calendar/events/${o.eventId}/move`, {
			start: localIso(start), end: localIso(end), allDay: allDay || (o.allDay && this.model().getProperty("/mode") === "monat"),
			occurrenceDate: o.occurrenceDate, scope, expectedVersion: o.version,
		}));
		if (ok) {
			showToast(`„${o.title}“ verschoben`);
			calendarChanged();
		} else {
			this.resetGrid();
			void this.load();
		}
	}

	/** Einsatz im Kalender verschoben: ändert den Einsatz selbst (Bauakte, Wochenplan und Kalender zeigen ihn neu). */
	private async moveAssignment(layer: string | null, id: string, day: string | null, start: Date, end: Date, resized: boolean): Promise<void> {
		const item = this.overlay.find((x) => x.id === id && x.day === day && x.layer === layer);
		if (layer !== "planning" || !item?.editable) {
			showToast(layer === "planning" ? "Einsätze ändern dürfen nur Personen mit Planungsrecht." : "Abwesenheiten werden in der Planung geändert.");
			this.resetGrid();
			return;
		}
		const body = assignmentMove({ allDay: item.allDay, startTime: item.startTime, endTime: item.endTime }, start, end, resized);
		const ok = await this.run(() => post(`planning/assignments/${item.id}/move`, body));
		if (ok) {
			showToast(`Einsatz „${item.title}“ verschoben`);
			EventBus.getInstance().publish("estrichone", "planningChanged", {});
		} else {
			this.resetGrid();
			void this.load();
		}
	}

	// ---- Kalender verwalten ---------------------------------------------------------------------------------

	onAddCalendar(): void { void this.editCalendar(null); }

	/** Menü eines Kalenders: nur diesen anzeigen, eigene Farbe, Einstellungen und Freigabe (mit Verwaltungsrecht). */
	onCalendarMenu(e: Event): void {
		const button = e.getSource() as Control;
		const c = button.getBindingContext("view")?.getObject() as CalendarResponse;
		const manage = c.access === "manage" || (c.access === undefined && c.canEdit);
		this.openMenu(c.name, [
			new MenuItem({ text: "Nur diesen anzeigen", icon: "sap-icon://show", press: () => void this.onlyThis(c) }),
			new MenuItem({ text: "Farbe", icon: "sap-icon://palette", press: () => this.ownColor(c, button) }),
			...(manage ? [
				new MenuItem({ text: "Einstellungen", icon: "sap-icon://action-settings", press: () => void this.editCalendar(c) }),
				...(c.isPrivate ? [] : [new MenuItem({ text: "Freigeben", icon: "sap-icon://share-2", press: () => void openSharesDialog(c) })]),
			] : []),
		], button);
	}

	private allCalendars(): CalendarResponse[] { return this.model().getProperty("/calendars") as CalendarResponse[]; }

	private async onlyThis(c: CalendarResponse): Promise<void> {
		const list = this.model().getProperty("/calendars") as (CalendarResponse & { visible: boolean })[];
		for (const x of list) x.visible = x.id === c.id;
		this.model().refresh(true);
		this.render();
		await Promise.all(list.map((x) => put(`calendar/preferences/${x.id}`, { hidden: x.id !== c.id }).catch(() => undefined)));
	}

	/** Eigene Farbe eines Kalenders: Farbpunkte direkt im Popover, gilt nur für den Benutzer, auf allen Geräten. */
	private ownColor(c: CalendarResponse, anchor?: Control | HTMLElement): void {
		const own = (c.displayColor ?? c.color).toUpperCase() !== c.color.toUpperCase() ? (c.displayColor ?? "") : "";
		const dots = new ColorDots({
			label: `Farbe für ${c.name}`, selectedKey: own, noneText: "Farbe des Kalenders", noneColor: c.color,
			change: (e: Event) => {
				const key = String(e.getParameter("key" as never) ?? "");
				this.popover?.close();
				this.prefQueue = this.prefQueue.then(() => put(`calendar/preferences/${c.id}`, key ? { color: key } : { resetColor: true }))
					.then(() => this.load(), () => { showToast("Die Farbe konnte nicht gespeichert werden."); });
			},
		});
		this.showPopover(`Farbe für ${c.name}`, [new Text({ text: "Gilt nur für Sie, auf allen Geräten." }).addStyleClass("eoMuted sapUiTinyMarginBottom"), dots], anchor);
	}

	private async editCalendar(c: CalendarResponse | null): Promise<void> {
		const admin = session.has("calendar.admin") || session.has("planning.manage");
		const kinds = [
			{ key: "personal", text: "Persönlich" },
			...(admin ? [{ key: "shared", text: "Firma oder Team" }, { key: "crew", text: "Kolonne" }, { key: "resource", text: "Fahrzeug oder Gerät" }] : []),
		];
		const result = await openForm<CalendarResponse>({
			title: c ? "Kalender bearbeiten" : "Kalender hinzufügen", width: "32rem",
			initial: c ? { ...c, crewId: c.crewId ?? "", resourceId: c.resourceId ?? "", restricted: !!c.restricted, isPrivate: !!c.isPrivate }
				: { kind: "personal", color: palette[Math.floor(Math.random() * palette.length)].key, sortOrder: 0, crewId: "", resourceId: "", restricted: false,
					isPrivate: false },
			fields: [
				{ key: "name", label: "Name", required: true, maxLength: 100, placeholder: "z. B. Büro, Fahrzeuge, Termine Kunden" },
				...(c ? [] : [{ key: "kind", label: "Art", type: "select" as const, required: true, options: kinds }]),
				{ key: "crewId", label: "Kolonne", type: "select", options: [{ key: "", text: "Bitte wählen" }, ...this.crews.filter((x) => x.isActive).map((x) => ({ key: x.id, text: x.name }))],
					help: "Nur bei Art Kolonne: Mitglieder sehen den Kalender immer.",
					validate: (v, all) => (all.kind ?? c?.kind) === "crew" && !v ? "Bitte eine Kolonne wählen." : null },
				{ key: "resourceId", label: "Fahrzeug oder Gerät", type: "select", options: [{ key: "", text: "Bitte wählen" }, ...this.resources.filter((x) => x.isActive).map((x) => ({ key: x.id, text: x.name }))],
					help: "Nur bei Art Fahrzeug oder Gerät.",
					validate: (v, all) => (all.kind ?? c?.kind) === "resource" && !v ? "Bitte ein Fahrzeug oder Gerät wählen." : null },
				{ key: "color", label: "Farbe", type: "color", required: true, options: palette },
				{ key: "isPrivate", label: "Privat", type: "switch",
					help: "Nur bei persönlichen Kalendern: Privat sehen nur Sie. Sonst ist der Kalender für alle sichtbar (lesen); bearbeiten nur Sie und Freigegebene." },
				{ key: "restricted", label: "Nur für Freigegebene sichtbar", type: "switch", help: "Nur bei gemeinsamen Kalendern, Kolonnen und Fahrzeugen." },
				{ key: "description", label: "Beschreibung", type: "textarea", rows: 2, maxLength: 500 },
				{ key: "sortOrder", label: "Reihenfolge", type: "integer", min: 0, max: 999 },
			],
			leftButton: c && (c.access === "manage" || c.canEdit) ? (dialog) => new Button({
				text: "Löschen", type: "Reject", icon: "sap-icon://delete",
				press: async () => {
					if (!(await this.confirm(`Kalender „${c.name}“ mit allen Terminen löschen?`, { action: "Löschen", danger: true }))) return;
					const ok = await this.run(async () => { await del(`calendar/calendars/${c.id}`); return true; });
					if (ok) {
						dialog.close();
						calendarChanged();
					}
				},
			}) : undefined,
			submit: (v) => {
				const kind = String(c?.kind ?? v.kind ?? "personal");
				return put<CalendarResponse>(`calendar/calendars/${c?.id ?? uuidv7()}`, {
					name: v.name, description: v.description || null, color: v.color, kind, sortOrder: v.sortOrder ?? 0, isActive: true,
					crewId: kind === "crew" ? v.crewId || null : null, resourceId: kind === "resource" ? v.resourceId || null : null,
					restricted: kind !== "personal" && v.restricted === true, isPrivate: kind === "personal" && v.isPrivate === true,
				});
			},
		});
		if (result) {
			this.toast("Kalender gespeichert");
			calendarChanged();
		}
	}

	onImport(): void { void openImportDialog(this.allCalendars()); }
	onFeeds(): void { void openFeedsDialog(this.allCalendars()); }
}
