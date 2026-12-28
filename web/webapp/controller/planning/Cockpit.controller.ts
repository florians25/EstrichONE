import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import EventBus from "sap/ui/core/EventBus";
import type SegmentedButton from "sap/m/SegmentedButton";
import { showToast } from "../../util/toast";
import MessageBox from "sap/m/MessageBox";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import TextArea from "sap/m/TextArea";
import SearchField from "sap/m/SearchField";
import Select from "sap/m/Select";
import MultiComboBox from "sap/m/MultiComboBox";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import List from "sap/m/List";
import CustomListItem from "sap/m/CustomListItem";
import StandardListItem from "sap/m/StandardListItem";
import ObjectStatus from "sap/m/ObjectStatus";
import Title from "sap/m/Title";
import Popover from "sap/m/Popover";
import Link from "sap/m/Link";
import MessageStrip from "sap/m/MessageStrip";
import OverflowToolbar from "sap/m/OverflowToolbar";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import Switch from "sap/m/Switch";
import MenuButton from "sap/m/MenuButton";
import Menu from "sap/m/Menu";
import MenuItemControl from "sap/m/MenuItem";
import Icon from "sap/ui/core/Icon";
import HTML from "sap/ui/core/HTML";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import type { RouteMatch } from "../../util/router";
import { del, get, post, put } from "../../util/api";
import { loadWarehouse, warehouseMarker } from "../../util/warehouse";
import { addDays, isoDay, isoWeek, mondayOf, parseDay } from "../../util/days";
import { area } from "../../util/format";
import { absenceKinds, assignmentKinds, bauaktePhase, offeredAssignmentKinds, phaseOf, visiblePhases } from "../../util/labels";
import { uuidv7 } from "../../util/ids";
import { draftOf, newDraft, openAssignment, planningLookups, staffStatus } from "../../util/assignmentDialog";
import { session } from "../../util/session";
import { download } from "../../util/planningModels";
import type { AbsenceView, BacklogItem, BauakteDetail, CrewResponse, DirectoryUser, PlanningRange, ResourceResponse } from "../../util/models";
import type Cockpit from "../../control/Cockpit";
import type { CockpitMode, CockpitPayload, CockpitRender, MenuItem, PersonOrigin } from "../../control/Cockpit";
import { openAreaPlan } from "../../util/areaPlanDialog";
import { type NewStandardRules, openStandardPlan, saveStandardRules } from "../../util/standardPlanDialog";
import { daysOf } from "../../util/weekdays";
import { pickPeople } from "../../util/personPicker";
import { pickSite } from "../../util/sitePicker";
import { pickDays } from "../../util/daysDialog";
import type { BacklogCard, Urgency } from "../../control/CockpitBacklog";
import LeafletMap from "../../control/LeafletMap";
import {
	cockpitDays, dayHours, isWeekend, personDay, stepDay, toSaveInternal, visibleDays, hhmm, minutes, ofTime, toSave, toTime, urgencyOf, withPerson, type CockpitBoard,
	type DayPlan, type InternalEntry, type StandardRule, toSaveRule,
	type PersonDay, type PlanAssignment, type PlanBatchResult, type PlanOperation, type PlanReleaseInfo, type SaveAssignment, type Span,
} from "../../util/cockpitModels";
import { routeTarget, routeTo } from "../../util/route";

/** Schritt für Rückgängig/Wiederholen. */
interface Action { label: string; redo: () => Promise<boolean>; undo: () => Promise<boolean> }

const modes: CockpitMode[] = ["day", "week", "twoWeeks", "month"];
const short = (d: string) => parseDay(d).toLocaleDateString("de-DE", { day: "2-digit", month: "2-digit" });
const longDay = (d: string) => parseDay(d).toLocaleDateString("de-DE", { weekday: "long", day: "2-digit", month: "long" });
const dayDiff = (a: string, b: string) => Math.round((parseDay(b).getTime() - parseDay(a).getTime()) / 86_400_000);
const editable = (t: EventTarget | null) => !!(t as HTMLElement | null)?.closest?.("input, textarea, select, [contenteditable=true], .sapMDialog, .sapMPopover");

/**
 * Disponenten-Cockpit (W6): Zeitachse des Tages (Standard) bzw. Wochen- und Monatsraster, links Baustellen und Personen.
 * Optimistische Änderungen über /planning/batch (alles oder nichts), Rückgängig/Wiederholen, Tagesbesetzung, Konflikte, Freigabe.
 * @namespace estrichone.controller.planning
 */
export default class CockpitController extends BaseController {
	private board: CockpitBoard | null = null;
	private backlog: BacklogItem[] = [];
	private crews: CrewResponse[] = [];
	private resources: ResourceResponse[] = [];
	private people: DirectoryUser[] = [];
	private undoStack: Action[] = [];
	private redoStack: Action[] = [];
	private selected: string[] = [];
	private loadSeq = 0;
	private keyHandler = (e: KeyboardEvent) => this.onKey(e);
	private quick: Popover | null = null;
	private legend: Popover | null = null;

	onInit(): void {
		this.local({
			mode: "day", anchor: isoDay(new Date()), period: "", filterCount: 0, compact: false, weekend: false, canPlan: false, busy: false, error: "", render: null,
			filter: { crews: [], region: "", status: "", search: "" }, crewOptions: [], regionOptions: [], statusOptions: [],
			pool: { mode: "free", search: "", sort: "urgency", urgency: [] }, poolItems: [], poolCount: 0, poolAll: 0, poolOpen: true,
			poolTab: "sites", poolSearch: "", poolFilterCount: 0, peopleItems: [], peopleFree: 0, picked: null, pickedText: "",
			kpi: { conflicts: 0, changed: 0 },
			undoText: "", redoText: "", selectedCount: 0, dayStyle: "timeline",
		});
		this.model().setProperty("/statusOptions", [{ key: "", text: "Alle Status" }, ...visiblePhases().map((s) => ({ key: s, text: bauaktePhase[s].text }))]);
		try {
			// Seitenliste eingeklappt, wenn so gewählt, oder ohne eigene Wahl bei schmalem Fenster, damit der Plan ohne Bildlauf passt.
			const pool = window.localStorage.getItem("eo.cockpit.pool");
			if (pool === "0" || (pool === null && window.innerWidth < 1100)) this.model().setProperty("/poolOpen", false);
			if (window.localStorage.getItem("eo.cockpit.poolMode") === "all") this.model().setProperty("/pool/mode", "all");
			if (window.localStorage.getItem("eo.cockpit.compact") === "1") this.model().setProperty("/compact", true);
			if (window.localStorage.getItem("eo.cockpit.bigCards") === "1") this.model().setProperty("/dayStyle", "board");
		} catch { /* Speicher nicht verfügbar */ }
		EventBus.getInstance().subscribe("estrichone", "planningChanged", this.changed, this);
		document.addEventListener("keydown", this.keyHandler);
		this.getView()?.addEventDelegate({ onBeforeHide: () => document.body.classList.remove("eoCkActive") });
	}

	onExit(): void {
		EventBus.getInstance().unsubscribe("estrichone", "planningChanged", this.changed, this);
		document.removeEventListener("keydown", this.keyHandler);
		document.body.classList.remove("eoCkActive");
		this.quick?.destroy();
	}

	private changed(): void { void this.load(true); }

	onRouteMatched(match: RouteMatch): void {
		const m = this.model();
		const mode = match.query.get("ansicht") as CockpitMode | null;
		const date = match.query.get("datum") ?? "";
		m.setProperty("/mode", mode && modes.includes(mode) ? mode : "day");
		// Ohne Datum: heute, am ausgeblendeten Wochenende der nächste Arbeitstag.
		const today = isoDay(new Date());
		m.setProperty("/anchor", /^\d{4}-\d{2}-\d{2}$/.test(date) ? date : isWeekend(today) && !this.readWeekend() ? stepDay(today, 1, false) : today);
		m.setProperty("/canPlan", session.has("planning.manage"));
		m.setProperty("/weekend", this.readWeekend());
		// Kurzmeldungen unten rechts, solange das Cockpit offen ist (verdecken sonst Ansichtsumschalter und Werkzeugleiste).
		document.body.classList.add("eoCkActive");
		void this.load(true, true);
	}

	/** „Wochenende anzeigen“ je Benutzer (Standard: aus). */
	private weekendKey(): string { return `eo.cockpit.weekend.${session.userId ?? "-"}`; }
	private readWeekend(): boolean {
		try { return window.localStorage.getItem(this.weekendKey()) === "1"; } catch { return false; }
	}
	private showWeekend(): boolean { return this.model().getProperty("/weekend") === true; }

	private mode(): CockpitMode { return this.model().getProperty("/mode") as CockpitMode; }
	private anchor(): string { return String(this.model().getProperty("/anchor")); }
	private days(): string[] { return cockpitDays(this.mode(), this.anchor()); }
	private cockpit(): Cockpit { return this.byId("cockpit") as Cockpit; }
	private canPlan(): boolean { return this.model().getProperty("/canPlan") === true; }

	private go(values: { ansicht?: CockpitMode; datum?: string }): void {
		const query = new URLSearchParams(window.location.search);
		for (const [key, value] of Object.entries(values)) {
			if (value) query.set(key, value);
			else query.delete(key);
		}
		this.nav(`${window.location.pathname}?${query.toString()}`);
	}

	onMode(e: Event): void { this.go({ ansicht: (e.getSource() as SegmentedButton).getSelectedKey() as CockpitMode }); }
	onToday(): void { this.go({ datum: isoDay(new Date()) }); }
	onPick(e: Event): void {
		const v = String(e.getParameter("value" as never) ?? "");
		if (/^\d{4}-\d{2}-\d{2}$/.test(v)) this.go({ datum: v });
	}
	onPrev(): void { this.shift(-1); }
	onNext(): void { this.shift(1); }
	onDayPress(e: Event): void { this.go({ ansicht: "day", datum: String(e.getParameter("day" as never)) }); }
	onRefresh(): void { void this.load(true, true); }
	onFilter(): void { this.render(); }

	onPickOpen(e: Event): void {
		const picker = this.byId("ckPicker") as unknown as { openBy?: (dom: HTMLElement) => void };
		const dom = (e.getSource() as Button).getDomRef() as HTMLElement | null;
		if (picker.openBy && dom) picker.openBy(dom);
	}

	/** Suchen und Filtern (Text, Kolonnen, Region, Status) unter „Mehr“; ein aktiver Filter bleibt im Kopf sichtbar. */
	onFilterOpen(): void {
		const m = this.model();
		const search = new SearchField({ width: "100%", placeholder: "Baustelle, Ort, Kolonne oder Person", value: String(m.getProperty("/filter/search") ?? ""),
			liveChange: () => { m.setProperty("/filter/search", search.getValue()); this.render(); } });
		const crews = new MultiComboBox({ width: "100%", placeholder: "Alle Kolonnen", selectedKeys: m.getProperty("/filter/crews") as string[],
			items: (m.getProperty("/crewOptions") as { key: string; text: string }[]).map((o) => new Item({ key: o.key, text: o.text })),
			selectionFinish: () => { m.setProperty("/filter/crews", crews.getSelectedKeys()); this.render(); } });
		const region = new Select({ width: "100%", selectedKey: String(m.getProperty("/filter/region") ?? ""),
			items: (m.getProperty("/regionOptions") as { key: string; text: string }[]).map((o) => new Item({ key: o.key, text: o.text })),
			change: () => { m.setProperty("/filter/region", region.getSelectedKey()); this.render(); this.renderPool(); } });
		const status = new Select({ width: "100%", selectedKey: String(m.getProperty("/filter/status") ?? ""),
			items: (m.getProperty("/statusOptions") as { key: string; text: string }[]).map((o) => new Item({ key: o.key, text: o.text })),
			change: () => { m.setProperty("/filter/status", status.getSelectedKey()); this.render(); } });
		const popover = new Popover({
			title: "Suchen und filtern", placement: "Bottom", contentWidth: "20rem",
			content: [new VBox({ items: [
				new Label({ text: "Im Plan suchen", labelFor: search }), search,
				new Label({ text: "Kolonnen", labelFor: crews }).addStyleClass("sapUiSmallMarginTop"), crews,
				new Label({ text: "Region (PLZ-Bereich, gilt auch für die Baustellenliste)", labelFor: region, wrapping: true }).addStyleClass("sapUiSmallMarginTop"), region,
				new Label({ text: "Status der Bauakte", labelFor: status }).addStyleClass("sapUiSmallMarginTop"), status,
				new Text({ text: "Ausgefilterte Einsätze werden abgeschwächt angezeigt; Kolonnen werden ausgeblendet." }).addStyleClass("eoMuted sapUiSmallMarginTop"),
			] }).addStyleClass("sapUiSmallMargin")],
			footer: new OverflowToolbar({ content: [new ToolbarSpacer(),
				new Button({ text: "Zurücksetzen", press: () => {
					m.setProperty("/filter", { ...(m.getProperty("/filter") as object), crews: [], region: "", status: "", search: "" });
					popover.close();
					this.render();
					this.renderPool();
				} }),
				new Button({ text: "Schließen", type: "Emphasized", press: () => popover.close() })] }),
			afterClose: () => popover.destroy(),
		});
		this.v().addDependent(popover);
		popover.openBy(this.moreButton());
	}

	onFilterReset(): void {
		this.model().setProperty("/filter", { crews: [], region: "", status: "", search: "" });
		this.render();
		this.renderPool();
	}

	/** Anker für Fenster aus dem Menü „Mehr“. */
	private moreButton(): Button { return this.byId("ckMore") as unknown as Button; }

	private shift(direction: number): void {
		const mode = this.mode();
		if (mode === "month") {
			const d = parseDay(this.anchor());
			this.go({ datum: isoDay(new Date(d.getFullYear(), d.getMonth() + direction, 1)) });
		} else {
			this.go({ datum: mode === "day" ? stepDay(this.anchor(), direction, this.showWeekend()) : addDays(this.anchor(), direction * (mode === "week" ? 7 : 14)) });
		}
	}

	// ---- Laden und Darstellen --------------------------------------------------------------------------------------

	/** Lädt Raster und Vorrat; `visible` zeigt die Busy-Anzeige (sonst still im Hintergrund, ohne Ruckeln). */
	private async load(force: boolean, visible = false): Promise<void> {
		const m = this.model();
		const days = this.days();
		const seq = ++this.loadSeq;
		this.header(days);
		if (visible) m.setProperty("/busy", true);
		try {
			const [board, backlog, lookups, people] = await Promise.all([
				get<CockpitBoard>("planning/cockpit", { from: days[0], to: days[days.length - 1] }),
				get<BacklogItem[]>("planning/backlog").catch(() => [] as BacklogItem[]),
				planningLookups(force),
				session.people(),
			]);
			if (seq !== this.loadSeq) return;
			this.board = board;
			this.backlog = backlog;
			this.crews = lookups.crews;
			this.resources = lookups.resources.filter((r) => r.isActive);
			this.people = people.filter((p) => p.isActive);
			m.setProperty("/canPlan", board.canPlan && session.has("planning.manage"));
			m.setProperty("/error", "");
			const known = new Set(board.assignments.map((a) => a.id));
			this.selected = this.selected.filter((id) => known.has(id));
		} catch (error) {
			if (seq === this.loadSeq) m.setProperty("/error", (error as Error).message);
		}
		if (seq !== this.loadSeq) return;
		m.setProperty("/busy", false);
		this.render();
		this.renderPool();
		this.renderPeople();
		this.updatePicked();
	}

	private header(all: string[]): void {
		const mode = this.mode();
		const days = mode === "day" ? all : visibleDays(all.map((day) => ({ day })), this.board?.assignments ?? [], this.showWeekend()).map((d) => d.day);
		if (!days.length) return;
		const first = days[0];
		const last = days[days.length - 1];
		const year = parseDay(last).getFullYear();
		const range = `${short(first)} bis ${short(last)}${year !== new Date().getFullYear() ? ` ${year}` : ""}`;
		this.model().setProperty("/period", mode === "day" ? parseDay(first).toLocaleDateString("de-DE", { weekday: "long", day: "numeric", month: "long", ...(year !== new Date().getFullYear() ? { year: "numeric" } : {}) })
			: mode === "month" ? parseDay(first).toLocaleDateString("de-DE", { month: "long", year: "numeric" })
				: `KW ${isoWeek(first)}${mode === "twoWeeks" ? ` bis ${isoWeek(last)}` : ""}, ${range}`);
	}

	private regionOf(a: { bauakteAddress?: string | null; postalCode?: string | null }): string {
		const plz = a.postalCode ?? /\b(\d{5})\b/.exec(a.bauakteAddress ?? "")?.[1] ?? "";
		return plz ? plz.slice(0, 2) : "";
	}

	private render(): void {
		const m = this.model();
		const board = this.board;
		if (!board) return;
		const f = m.getProperty("/filter") as { crews: string[]; region: string; status: string; search: string };
		const q = (f.search ?? "").trim().toLowerCase();
		const crewFilter = new Set(f.crews ?? []);
		const crews = board.crews.filter((c) => !crewFilter.size || crewFilter.has(c.id));
		m.setProperty("/filterCount", (crewFilter.size ? 1 : 0) + (f.region ? 1 : 0) + (f.status ? 1 : 0) + (q ? 1 : 0));
		const dimmed = board.assignments.filter((a) => (q && ![a.bauakteNumber, a.bauakteTitle, a.bauakteAddress, a.activity, a.crewName, ...a.people.map((p) => p.name)]
			.some((v) => v?.toLowerCase().includes(q)))
			|| (f.status && phaseOf({ phase: a.bauaktePhase, status: a.bauakteStatus }) !== f.status) || (f.region && this.regionOf(a) !== f.region)).map((a) => a.id);
		const mode = this.mode();
		const days = mode === "day" ? board.days : visibleDays(board.days, board.assignments, this.showWeekend());
		this.header(board.days.map((d) => d.day));
		const work = this.workSpan();
		const spans = [...(mode === "day" ? [...board.assignments, ...(board.internal ?? [])] : [])].filter((a) => a.startTime)
			.map((a) => ({ start: ofTime(a.startTime!), end: ofTime(a.startTime!) + minutes(a.startTime, a.endTime) }));
		const monday = mondayOf(this.anchor());
		const week = visibleDays(Array.from({ length: 7 }, (_, i) => ({ day: addDays(monday, i) })), [{ day: this.anchor() }], this.showWeekend()).map((d) => d.day);
		const render: CockpitRender = {
			mode, days, today: isoDay(new Date()), crews,
			noCrewLane: (!crewFilter.size || crewFilter.has("-")) && (board.assignments.some((a) => !a.crewId) || crews.length === 0 || this.mode() === "day"),
			assignments: board.assignments, selected: this.selected, dimmed, canPlan: m.getProperty("/canPlan") === true, hours: dayHours(spans, work),
			work, week, picked: (m.getProperty("/picked") as CockpitPayload | null) ?? null,
			compact: m.getProperty("/compact") === true, weekend: this.showWeekend(),
			areas: board.areas ?? [], internal: board.internal ?? [],
			dayStyle: m.getProperty("/dayStyle") === "board" ? "board" : "timeline", people: mode === "day" ? this.peopleOn(days[0]?.day ?? this.anchor()) : [],
		};
		m.setProperty("/render", render);
		this.cockpit()?.draw();
		m.setProperty("/crewOptions", [...board.crews.map((c) => ({ key: c.id, text: c.name })), { key: "-", text: "Ohne Kolonne" }]);
		const regions = new Set([...board.assignments.map((a) => this.regionOf(a)), ...this.backlog.map((b) => this.regionOf(b))].filter(Boolean));
		m.setProperty("/regionOptions", [{ key: "", text: "Alle Regionen" }, ...[...regions].sort().map((r) => ({ key: r, text: `PLZ ${r}…` }))]);
		this.kpis();
		this.selectionChanged();
	}

	/** Kennzahlen für den Kopf: nur, was eine Handlung braucht (Konflikte, Änderungen seit der Freigabe). */
	private kpis(): void {
		const board = this.board!;
		const changed = board.days.reduce((s, d) => s + (d.release?.changedCount ?? 0), 0);
		const conflicts = board.crews.reduce((s, c) => s + c.cells.reduce((x, cell) => x + (cell.assignmentIds.length ? cell.warnings.length : 0), 0), 0)
			+ board.assignments.filter((a) => !a.crewId).reduce((s, a) => s + a.warnings.length, 0);
		this.model().setProperty("/kpi", { conflicts, changed });
	}

	// ---- Vorrat ------------------------------------------------------------------------------------------------------

	/** Suche über der Liste (Baustellen bzw. Personen). */
	onPoolFilter(): void { this.renderPool(); this.renderPeople(); }

	/** Auswahl und Sortierung der Baustellenliste. */
	onPoolOptions(e: Event): void {
		const m = this.model();
		const pool = m.getProperty("/pool") as { mode: string; sort: string; urgency: Urgency[] };
		const due = new Select({ width: "100%", selectedKey: pool.urgency[0] ?? "",
			items: [["", "Alle"], ["overdue", "Beginn überfällig"], ["soon", "Beginn in den nächsten 7 Tagen"], ["later", "Später"], ["none", "Ohne Termin"]].map(([key, text]) => new Item({ key, text })),
			change: () => { m.setProperty("/pool/urgency", due.getSelectedKey() ? [due.getSelectedKey()] : []); this.renderPool(); } });
		const sort = new Select({ width: "100%", selectedKey: pool.sort,
			items: [["urgency", "Dringlichkeit"], ["date", "Termin"], ["area", "Fläche"], ["city", "Ort"]].map(([key, text]) => new Item({ key, text })),
			change: () => { m.setProperty("/pool/sort", sort.getSelectedKey()); this.renderPool(); } });
		const popover = new Popover({
			title: "Liste anpassen", placement: "Bottom", contentWidth: "18rem",
			content: [new VBox({ items: [new Label({ text: "Termin", labelFor: due }), due,
				new Label({ text: "Sortieren nach", labelFor: sort }).addStyleClass("sapUiSmallMarginTop"), sort] }).addStyleClass("sapUiSmallMargin")],
			afterClose: () => popover.destroy(),
		});
		this.v().addDependent(popover);
		popover.openBy(e.getSource() as Button);
	}

	// ---- Klicken statt Ziehen: aufnehmen, dann in den Plan klicken ----------------------------------------------------

	private picked(): CockpitPayload | null { return this.model().getProperty("/picked") as CockpitPayload | null; }

	/** Baustelle oder Person aufnehmen (erneuter Klick legt sie zurück); der nächste Klick in den Plan legt sie ab. */
	private pick(payload: CockpitPayload | null): void {
		const old = this.picked();
		this.model().setProperty("/picked", payload && old?.kind === payload.kind && old.id === payload.id ? null : payload);
		this.quick?.close();
		this.updatePicked();
		this.render();
	}

	private updatePicked(): void {
		const p = this.picked();
		const day = this.mode() === "day";
		this.model().setProperty("/pickedText", !p || p.kind === "assignment" ? "" : p.kind === "bauakte"
			? `${p.label}: Klicken Sie ${day ? "bei einer Kolonne in die Zeitachse" : "auf Kolonne und Tag"}.`
			: `${p.label}: Klicken Sie auf den Einsatz${day ? " oder die Kolonne" : " oder auf Kolonne und Tag"}.`);
	}

	onPickCancel(): void { this.pick(null); }

	onPoolPick(e: Event): void {
		const b = this.backlog.find((x) => x.bauakteId === String(e.getParameter("id" as never)));
		if (b && this.canPlan()) this.pick({ kind: "bauakte", id: b.bauakteId, label: b.title });
	}

	onPersonPick(e: Event): void { this.pickPerson(String(e.getParameter("id" as never))); }

	private pickPerson(id: string): void {
		const person = this.people.find((p) => p.id === id);
		if (person && this.canPlan()) this.pick({ kind: "person", id, label: person.displayName });
	}

	/** Freier Platz im Plan angeklickt: Baustelle aus der Liste wählen, sie wird sofort eingeplant (rückgängig machbar). */
	private async chooseSite(crewId: string, day: string, start: string | null, end: string | null): Promise<void> {
		const today = isoDay(new Date());
		const w = this.workdayTime();
		const from = start ?? w.start;
		const to = start ? end : w.end;
		const result = await pickSite({
			subtitle: `${this.crewInfo(crewId).crewName ?? ""}, ${longDay(day)}${from ? `, ${hhmm(from)}${to ? ` bis ${hhmm(to)}` : ""} Uhr` : ""}`,
			sites: this.backlog.map((b) => ({
				id: b.bauakteId, title: b.title, meta: [b.number, b.customerName, b.city].filter(Boolean).join(", "), planned: b.upcomingAssignments > 0,
				urgent: urgencyOf(b, today) === "overdue", due: b.upcomingAssignments > 0 ? "schon im Plan" : b.plannedStart ? `Beginn ${short(b.plannedStart)}` : "", start: b.plannedStart ?? "9999",
			})),
		});
		if (!result) return;
		if (result.details) {
			const draft = this.draftFor(day, crewId);
			if (start) { draft.startTime = start; draft.endTime = end; }
			void openAssignment(draft);
		} else if (result.id) await this.planBauakte(result.id, crewId, day, start, end);
	}

	onCompact(): void {
		const on = this.model().getProperty("/compact") === true;
		try { window.localStorage.setItem("eo.cockpit.compact", on ? "1" : "0"); } catch { /* egal */ }
		this.render();
	}

	/** Wochenende (Sa/So) ein- oder ausblenden; je Benutzer gemerkt. */
	onWeekend(): void {
		const on = !this.showWeekend();
		this.model().setProperty("/weekend", on);
		try { window.localStorage.setItem(this.weekendKey(), on ? "1" : "0"); } catch { /* egal */ }
		this.render();
	}

	/** Darstellung: Wochenende, kompakte und große Karten (Schalter, sofort wirksam). */
	onViewOptions(): void {
		const m = this.model();
		const row = (text: string, state: boolean, change: () => void, hint: string) => new VBox({ items: [
			new HBox({ justifyContent: "SpaceBetween", alignItems: "Center", items: [new Label({ text, wrapping: true }), new Switch({ state, customTextOn: " ", customTextOff: " ", change, tooltip: text })] }),
			new Text({ text: hint }).addStyleClass("eoMuted eoCkOptHint"),
		] }).addStyleClass("eoCkOpt");
		const popover = new Popover({
			title: "Darstellung", placement: "Bottom", contentWidth: "21rem",
			content: [new VBox({ items: [
				row("Wochenende anzeigen (Sa/So)", this.showWeekend(), () => this.onWeekend(),
					"Aus: Woche Mo bis Fr. Samstage und Sonntage mit Einsätzen bleiben trotzdem sichtbar."),
				row("Kompakte Karten", m.getProperty("/compact") === true, () => { m.setProperty("/compact", !(m.getProperty("/compact") === true)); this.onCompact(); },
					"Eine Zeile je Einsatz (Woche, 2 Wochen) für bessere Übersicht bei vielen Einsätzen."),
				row("Große Karten in der Tagesansicht", m.getProperty("/dayStyle") === "board", () => this.setDayStyle(m.getProperty("/dayStyle") === "board" ? "timeline" : "board"),
					"Baustellen des Tages als große Karten mit Schaltflächen statt als Zeitachse."),
			] }).addStyleClass("sapUiSmallMargin")],
			afterClose: () => popover.destroy(),
		});
		this.v().addDependent(popover);
		popover.openBy(this.moreButton());
	}

	onPoolTab(): void { this.model().setProperty("/poolSearch", ""); this.onPoolFilter(); }

	/** Tag, für den die Personenliste gilt: in der Tagesansicht der Tag, sonst heute (falls sichtbar) bzw. der erste Tag. */
	private peopleDay(): string {
		const days = this.days();
		const today = isoDay(new Date());
		return this.mode() === "day" ? days[0] : days.includes(today) ? today : days[0];
	}

	private renderPeople(): void {
		const m = this.model();
		const q = String(m.getProperty("/poolSearch") ?? "").trim().toLowerCase();
		const day = this.peopleDay();
		const rank = { free: 0, busy: 1, absent: 2 };
		const all = this.peopleOn(day);
		const items = all.filter((p) => !q || p.name.toLowerCase().includes(q))
			.sort((a, b) => rank[a.state] - rank[b.state] || a.name.localeCompare(b.name, "de"));
		m.setProperty("/peopleItems", items);
		m.setProperty("/peopleFree", all.filter((p) => p.state === "free").length);
		m.setProperty("/peopleHint", this.mode() === "day" ? "" : `Stand ${longDay(day)}`);
	}

	/** Tastatur: Person auswählen und über die Tagesbesetzung einer Kolonne einteilen. */
	onPersonChoose(e: Event): void {
		const id = String(e.getParameter("id" as never));
		const person = this.people.find((p) => p.id === id);
		const board = this.board;
		if (!person || !board) return;
		const day = this.peopleDay();
		const select = new Select({ width: "100%", items: board.crews.map((c) => new Item({ key: c.id, text: c.name })) });
		const dialog = new Dialog({
			title: `${person.displayName} einteilen, ${longDay(day)}`, contentWidth: "24rem",
			content: [new VBox({ items: [new Label({ text: "Kolonne", labelFor: select }), select] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: "Einteilen", type: "Emphasized", press: () => { dialog.close(); void this.staffPerson(id, person.displayName, select.getSelectedKey(), day); } }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}

	onTogglePool(): void {
		const m = this.model();
		const open = !m.getProperty("/poolOpen");
		m.setProperty("/poolOpen", open);
		try { window.localStorage.setItem("eo.cockpit.pool", open ? "1" : "0"); } catch { /* egal */ }
	}

	/** „Ungeplant“ oder „Alle offenen“, die Wahl bleibt gespeichert. */
	onPoolMode(): void {
		try { window.localStorage.setItem("eo.cockpit.poolMode", String(this.model().getProperty("/pool/mode"))); } catch { /* egal */ }
		this.renderPool();
	}

	private renderPool(): void {
		const m = this.model();
		const pool = m.getProperty("/pool") as { mode: string; sort: string; urgency: Urgency[] };
		const wanted = new Set(pool.urgency ?? []);
		const q = String(m.getProperty("/poolSearch") ?? "").trim().toLowerCase();
		m.setProperty("/poolFilterCount", (wanted.size ? 1 : 0) + (pool.sort !== "urgency" ? 1 : 0));
		const region = String(m.getProperty("/filter/region") ?? "");
		const today = isoDay(new Date());
		const rank = { overdue: 0, soon: 1, later: 2, none: 3 };
		const matching = this.backlog
			.filter((b) => (pool.mode === "all" || b.upcomingAssignments === 0)
				&& (!region || this.regionOf(b) === region)
				&& (!q || [b.number, b.title, b.city, b.customerName, b.street, b.postalCode].some((v) => v?.toLowerCase().includes(q))));
		const items = matching.filter((b) => !wanted.size || wanted.has(urgencyOf(b, today)))
			.sort((x, y) => pool.sort === "area" ? y.totalAreaSquareMeters - x.totalAreaSquareMeters
				: pool.sort === "city" ? (x.city ?? "~").localeCompare(y.city ?? "~")
					: pool.sort === "date" ? (x.plannedStart ?? "9999").localeCompare(y.plannedStart ?? "9999")
						: (rank[urgencyOf(x, today)] - rank[urgencyOf(y, today)]) || (x.plannedStart ?? "9999").localeCompare(y.plannedStart ?? "9999")
							|| y.totalAreaSquareMeters - x.totalAreaSquareMeters);
		m.setProperty("/poolItems", items.map((b): BacklogCard => {
			const urgency = urgencyOf(b, today);
			const start = b.plannedStart ? short(b.plannedStart) : "";
			return {
				id: b.bauakteId, title: b.title, number: b.number,
				meta: [b.customerName, b.city].filter(Boolean).join(", "), tip: [b.number ?? "neu", b.title, b.customerName, b.street, [b.postalCode, b.city].filter(Boolean).join(" "), b.screedTypes.join(", ")].filter(Boolean).join("\n"),
				area: b.totalAreaSquareMeters > 0 ? area(b.totalAreaSquareMeters) : "",
				due: urgency === "overdue" ? `überfällig seit ${start}` : urgency === "soon" ? `Beginn ${start}` : urgency === "later" ? `ab ${start}` : "ohne Termin",
				urgency, planned: b.upcomingAssignments > 0 ? `${b.upcomingAssignments} mal geplant` : "",
			};
		}));
		const free = this.backlog.filter((b) => b.upcomingAssignments === 0);
		m.setProperty("/poolCount", free.length);
		m.setProperty("/poolAll", this.backlog.length);
	}

	onPoolPlan(e: Event): void {
		const b = this.backlog.find((x) => x.bauakteId === String(e.getParameter("id" as never)));
		if (!b) return;
		const days = this.days();
		const today = isoDay(new Date());
		void openAssignment(newDraft(days.includes(today) ? today : days[0], null, { id: b.bauakteId, label: `${b.number ?? "neu"}, ${b.title}` }));
	}

	onPoolOpen(e: Event): void { this.nav(`/bauakten/${String(e.getParameter("id" as never))}`); }

	// ---- Änderungen: optimistisch, gebündelt, rückgängig machbar ---------------------------------------------------------

	private find(id: string): PlanAssignment | undefined { return this.board?.assignments.find((a) => a.id === id); }

	/** Abwesenheit als kurzer Text (Krankheit heißt in der Planung „abwesend“). */
	private absenceText(a: AbsenceView): string {
		if (a.masked) return "abwesend";
		const label = a.label;
		return label && a.kind !== "sick" ? label : absenceKinds[a.kind] && a.kind !== "sick" ? absenceKinds[a.kind] : "abwesend";
	}

	/** Personen mit Status am Tag (frei, eingeteilt, abwesend) für Einteilung und Auswahl. */
	private peopleOn(day: string): PersonDay[] {
		const board = this.board;
		return this.people.map((p) => personDay({ id: p.id, name: p.displayName }, day, board?.absences ?? [], board?.assignments ?? [], (a) => this.absenceText(a),
			board?.internal ?? []));
	}

	/**
	 * Person per Ziehen auf Kolonne und Tag einteilen: Sie kommt in die Tagesbesetzung aller Einsätze der Kolonne an dem Tag
	 * (rückgängig machbar), ohne Einsatz in die Vorbesetzung des Tages.
	 */
	private async staffPerson(userId: string, name: string, crewId: string | null, day: string): Promise<void> {
		const jobs = (this.board?.assignments ?? []).filter((a) => a.day === day && (a.crewId ?? null) === crewId);
		if (!crewId) {
			if (jobs.length !== 1) {
				showToast("Bitte auf eine Kolonne ziehen oder den Einsatz öffnen und die Person dort auswählen.");
				return;
			}
		}
		const status = this.peopleOn(day).find((p) => p.id === userId);
		const where = crewId ? this.crewInfo(crewId).crewName ?? "" : jobs[0].bauakteTitle;
		if (jobs.length) {
			const todo = jobs.filter((a) => !a.people.some((p) => p.id === userId));
			if (!todo.length) {
				showToast(`${name} ist bei ${where} am ${short(day)} schon eingeteilt.`);
				return;
			}
			await this.perform(`${name} eingeteilt: ${where}, ${short(day)}`,
				todo.map((a) => ({ op: "move", id: a.id, staffUserIds: withPerson(a.people.map((p) => p.id), userId, true) }) as PlanOperation),
				todo.map((a) => ({ op: "move", id: a.id, staffUserIds: a.people.map((p) => p.id) }) as PlanOperation));
			return;
		}
		try {
			const cell = this.board?.crews.find((c) => c.id === crewId)?.cells.find((c) => c.day === day);
			await put(`planning/crews/${crewId}/days/${day}/roster`, {
				memberUserIds: withPerson((cell?.members ?? []).map((m) => m.id), userId, true), resourceIds: (cell?.vehicles ?? []).map((v) => v.id),
				note: cell?.rosterNote ?? null,
			});
			showToast(`${name} für ${where} am ${short(day)} vorgesehen${status && status.state !== "free" ? `. Hinweis: ${status.text}` : ""}.`);
			void this.load(false);
		} catch (error) {
			this.showError(error);
		}
	}

	// ---- Entplanen (x am Namen, Entf, Kontextmenü, Ziehen auf „Verfügbar“) und interne Bereiche -----------------------

	onUnplan(e: Event): void {
		if (!this.canPlan()) return;
		void this.unplan(String(e.getParameter("userId" as never)), e.getParameter("origin" as never) as unknown as PersonOrigin);
	}

	/** Zusammenhängende Tage (ohne ausgeblendetes Wochenende) mit derselben Baustelle und Kolonne bzw. demselben Bereich, an denen die Person dabei ist. */
	private chain<T extends { day: string }>(items: T[], first: T, same: (x: T) => boolean): T[] {
		const result = [first];
		const weekend = this.showWeekend();
		for (const direction of [-1, 1]) {
			let day = first.day;
			for (;;) {
				day = stepDay(day, direction, weekend);
				const next = items.find((x) => x.day === day && same(x));
				if (!next) break;
				result.push(next);
			}
		}
		return result.sort((a, b) => a.day.localeCompare(b.day));
	}

	/** Bei mehrtägigen Einsätzen fragen: nur dieser Tag (Standard) oder der ganze Einsatz. */
	private async askScope(name: string, days: string[]): Promise<"day" | "all" | null> {
		if (days.length < 2) return "day";
		return new Promise((resolve) => {
			MessageBox.show(`${name} ist an ${days.length} Tagen hintereinander eingeplant (${short(days[0])} bis ${short(days[days.length - 1])}). Was soll entplant werden?`, {
				title: "Entplanen", icon: MessageBox.Icon.QUESTION, actions: ["Nur dieser Tag", "Ganzer Einsatz", MessageBox.Action.CANCEL], emphasizedAction: "Nur dieser Tag",
				onClose: (action: string) => resolve(action === "Nur dieser Tag" ? "day" : action === "Ganzer Einsatz" ? "all" : null),
			});
		});
	}

	/**
	 * Person an einem Tag aus Kolonne, Einsatz oder internem Bereich herausnehmen: ohne Rückfrage, mit „Rückgängig“ in der Meldung.
	 * Bei mehrtägigen Einsätzen (gleiche Baustelle und Kolonne bzw. gleicher Bereich an aufeinanderfolgenden Tagen) wird gefragt.
	 * `then`: danach im selben Schritt woanders einteilen (Umsetzen per Ziehen).
	 */
	async unplan(userId: string, origin: PersonOrigin, options: { then?: () => Promise<void> } = {}): Promise<void> {
		const board = this.board;
		if (!board) return;
		const name = this.people.find((p) => p.id === userId)?.displayName
			?? board.assignments.flatMap((a) => a.people).find((p) => p.id === userId)?.name
			?? (board.internal ?? []).flatMap((i) => i.people).find((p) => p.id === userId)?.name ?? "Person";
		const has = (people: { id: string }[]) => people.some((p) => p.id === userId);

		if (origin.entryId) {
			const all = board.internal ?? [];
			const entry = all.find((i) => i.id === origin.entryId);
			if (!entry) return;
			if (entry.standardRuleId) {
				await this.unplanStandard(entry, name, options.then);
				return;
			}
			const chain = this.chain(all.filter((i) => has(i.people)), entry, (x) => x.areaId === entry.areaId);
			const scope = options.then ? "day" : await this.askScope(name, chain.map((c) => c.day));
			if (!scope) return;
			const entries = scope === "all" ? chain : [entry];
			await this.runUnplan(`${name} entplant: ${entry.areaCode}, ${scope === "all" ? `${entries.length} Tage` : short(entry.day)}`, [], [], entries, userId, options.then);
			return;
		}

		const jobs = origin.assignmentId
			? board.assignments.filter((a) => a.id === origin.assignmentId)
			: board.assignments.filter((a) => a.day === origin.day && (a.crewId ?? null) === origin.crewId && has(a.people));
		if (!jobs.length && origin.crewId) {
			// Nur Vorbesetzung (Kolonne ohne Einsatz an dem Tag).
			const cell = board.crews.find((c) => c.id === origin.crewId)?.cells.find((c) => c.day === origin.day);
			if (!cell) return;
			const body = (members: string[]) => ({ memberUserIds: members, resourceIds: cell.vehicles.map((v) => v.id), note: cell.rosterNote ?? null });
			const before = cell.members.map((m) => m.id);
			const url = `planning/crews/${origin.crewId}/days/${origin.day}/roster`;
			await this.runAction(`${name} entplant: ${this.crewInfo(origin.crewId).crewName ?? ""}, ${short(origin.day)}`,
				async () => { await put(url, body(before.filter((id) => id !== userId))); if (options.then) await options.then(); return true; },
				async () => { await put(url, body(before)); return true; });
			return;
		}
		const chains = jobs.map((j) => this.chain(board.assignments.filter((a) => has(a.people)), j, (x) => x.bauakteId === j.bauakteId && (x.crewId ?? null) === (j.crewId ?? null)));
		const days = [...new Set(chains.flat().map((a) => a.day))].sort();
		const scope = options.then ? "day" : await this.askScope(name, days);
		if (!scope) return;
		const targets = scope === "all" ? [...new Map(chains.flat().map((a) => [a.id, a])).values()] : jobs;
		const blocked = targets.filter((a) => !a.crewId && a.people.length === 1);
		if (blocked.length) {
			showToast(`${name} ist die einzige Person im Einsatz „${blocked[0].bauakteTitle}“ ohne Kolonne. Bitte den Einsatz entfernen oder zuerst eine andere Person einteilen.`,
				{ type: "warning" });
			return;
		}
		const where = jobs[0].crewName ?? jobs[0].bauakteTitle;
		await this.runUnplan(`${name} entplant: ${where}, ${scope === "all" ? `${days.length} Tage` : short(origin.day)}`,
			targets.map((a) => ({ op: "move", id: a.id, staffUserIds: withPerson(a.people.map((p) => p.id), userId, false) }) as PlanOperation),
			targets.map((a) => ({ op: "move", id: a.id, staffUserIds: a.people.map((p) => p.id) }) as PlanOperation), [], userId, options.then);
	}

	private async runUnplan(label: string, forward: PlanOperation[], backward: PlanOperation[], entries: InternalEntry[], userId: string,
		then?: () => Promise<void>): Promise<void> {
		const removeFrom = async () => {
			for (const entry of entries) {
				const rest = entry.people.map((p) => p.id).filter((id) => id !== userId);
				if (rest.length) await put(`planning/internal/${entry.id}`, toSaveInternal(entry, rest));
				else await del(`planning/internal/${entry.id}`);
			}
		};
		const restore = async () => { for (const entry of entries) await put(`planning/internal/${entry.id}`, toSaveInternal(entry)); };
		await this.runAction(label,
			async () => {
				if (forward.length && !(await this.send(forward))) return false;
				await removeFrom();
				if (then) await then();
				return true;
			},
			async () => {
				if (backward.length && !(await this.send(backward))) return false;
				await restore();
				return true;
			});
	}

	/** Schritt ausführen, auf den Rückgängig-Stapel legen und als Meldung mit „Rückgängig“ zeigen. */
	/** Laufende Speicherung; Druckpläne warten darauf, damit die letzte Änderung schon in der PDF steht. */
	private saving: Promise<unknown> = Promise.resolve();

	private tracked<T>(run: Promise<T>): Promise<T> {
		this.saving = Promise.allSettled([this.saving, run]);
		return run;
	}

	private async runAction(label: string, redo: () => Promise<boolean>, undo: () => Promise<boolean>): Promise<void> {
		const guarded = (run: () => Promise<boolean>) => async () => {
			try {
				const ok = await this.tracked(run());
				void this.load(false);
				return ok;
			} catch (error) {
				this.showError(error);
				void this.load(false);
				return false;
			}
		};
		const action: Action = { label, redo: guarded(redo), undo: guarded(undo) };
		if (!(await action.redo())) return;
		this.pushUndo(action);
		showToast(label, {
			type: "success", duration: 8000,
			action: {
				text: "Rückgängig", press: () => {
					if (this.undoStack.at(-1) === action) void this.onUndo();
					else void action.undo().then((ok) => { if (ok) showToast(`Rückgängig: ${label}`); });
				},
			},
		});
	}

	/** Personen auf einen internen Bereich planen (Ziehen: ganztägig an einem Tag). */
	private async planArea(areaId: string, userIds: string[], days: string[], time: { start: string | null; end: string | null } = { start: null, end: null },
		notes: string | null = null): Promise<void> {
		const area = this.board?.areas?.find((a) => a.id === areaId);
		const ids = days.map(() => uuidv7());
		const names = userIds.map((id) => this.people.find((p) => p.id === id)?.displayName ?? "Person");
		// Auch Einträge derselben Personen: Eine neue Uhrzeit ersetzt die bisherige.
		const before = (this.board?.internal ?? []).filter((i) => !i.standardRuleId && i.areaId === areaId && days.includes(i.day)
			&& (((i.startTime ?? null) === time.start && (i.endTime ?? null) === time.end) || i.people.some((p) => userIds.includes(p.id))));
		const label = `${names.length === 1 ? names[0] : `${names.length} Personen`} auf ${area?.code ?? "Bereich"}: ${days.length === 1 ? short(days[0]) : `${days.length} Tage`}`;
		let warnings: string[] = [];
		await this.runAction(label,
			async () => {
				const result = await post<{ items: InternalEntry[]; warnings: string[] }>("planning/internal", {
					areaId, userIds, days, startTime: time.start, endTime: time.end, notes, ids,
				});
				warnings = result.warnings;
				return true;
			},
			async () => {
				// Neue Einträge löschen, ergänzte auf den vorigen Stand setzen.
				for (const id of ids) await del(`planning/internal/${id}`).catch(() => undefined);
				for (const entry of before) await put(`planning/internal/${entry.id}`, toSaveInternal(entry));
				return true;
			});
		if (warnings.length) showToast(`Hinweis: ${warnings.slice(0, 2).join(" ")}${warnings.length > 2 ? " …" : ""}`, { type: "warning", duration: 6000 });
	}

	onAreaAdd(e: Event): void {
		if (!this.canPlan()) return;
		void this.openAreaDialog(String(e.getParameter("areaId" as never)), String(e.getParameter("day" as never)), null);
	}

	onAreaOpen(e: Event): void {
		if (!this.canPlan()) return;
		const entry = (this.board?.internal ?? []).find((i) => i.id === String(e.getParameter("entryId" as never)));
		if (entry) void this.openAreaDialog(entry.areaId, entry.day, entry);
	}

	/** Toolbar „Intern einplanen“: Bürozeit und andere interne Bereiche. */
	onPlanInternal(): void {
		const areas = this.board?.areas ?? [];
		if (!areas.length) {
			showToast("Keine internen Bereiche angelegt (Verwaltung › Stammdaten › Interne Planbereiche).");
			return;
		}
		const today = isoDay(new Date());
		const days = this.days();
		void this.openAreaDialog(areas[0].id, days.includes(today) ? today : days[0], null);
	}

	private async openAreaDialog(areaId: string, day: string, entry: InternalEntry | null): Promise<void> {
		const result = await openAreaPlan({
			areas: this.board?.areas ?? [], people: this.people.map((p) => ({ id: p.id, name: p.displayName })), areaId, day, entry,
			status: (d) => this.peopleOn(d), showWeekend: this.showWeekend(),
		});
		if (!result) return;
		// Eintrag aus dem Standard-Arbeitsplan: Löschen bzw. Ändern gilt nur für diesen Tag (Ausnahme); Rückgängig hebt die Ausnahme auf.
		const rule = entry?.standardRuleId ?? null;
		const unskip = async () => { if (rule && entry) await del(`planning/standard/${rule}/skip/${entry.day}`).catch(() => undefined); };
		if (result.kind === "delete" && entry) {
			await this.runAction(`${entry.areaCode} am ${short(entry.day)} entfernt${rule ? " (nur dieser Tag)" : ""}`,
				async () => { await del(`planning/internal/${entry.id}`); return true; },
				async () => { if (rule) await unskip(); else await put(`planning/internal/${entry.id}`, toSaveInternal(entry)); return true; });
			return;
		}
		if (result.kind === "weekly") {
			await this.planWeekly(result);
			return;
		}
		if (result.kind === "save" && entry) {
			if (rule) {
				const scope = await this.askStandardScope(entry);
				if (!scope) return;
				if (scope === "always") {
					await this.changeStandard(rule, entry, result);
					return;
				}
			}
			const next = { areaId: result.areaId, day: result.days[0], startTime: result.start, endTime: result.end, userIds: result.userIds, notes: result.notes };
			await this.runAction(`${entry.areaCode} am ${short(entry.day)} geändert${rule ? " (nur dieser Tag)" : ""}`,
				async () => { await put(`planning/internal/${entry.id}`, next); return true; },
				async () => {
					if (rule) { await del(`planning/internal/${entry.id}`).catch(() => undefined); await unskip(); }
					else await put(`planning/internal/${entry.id}`, toSaveInternal(entry));
					return true;
				});
			return;
		}
		if (result.kind === "save") await this.planArea(result.areaId, result.userIds, result.days, { start: result.start, end: result.end }, result.notes);
	}

	/** Dauereinsatz: je Person eine Regel, rückgängig machbar. */
	private async planWeekly(value: NewStandardRules): Promise<void> {
		const ids = value.userIds.map(() => uuidv7());
		const names = value.userIds.map((id) => this.people.find((p) => p.id === id)?.displayName ?? "Person");
		const code = this.board?.areas?.find((a) => a.id === value.areaId)?.code ?? "Bereich";
		await this.runAction(`Dauereinsatz ${code} für ${names.length === 1 ? names[0] : `${names.length} Personen`}: ${daysOf(value.weekdays).join(", ")}`,
			async () => { await saveStandardRules(value, ids); return true; },
			async () => { for (const id of ids) await del(`planning/standard/${id}`).catch(() => undefined); return true; });
	}

	/** Zeiten eines Dauereinsatzes geändert: nur an diesem Tag oder ab diesem Tag an allen Wochentagen des Einsatzes. */
	private askStandardScope(entry: InternalEntry): Promise<"day" | "always" | null> {
		return new Promise((resolve) => {
			MessageBox.show(`Dieser Eintrag gehört zu einem Dauereinsatz in ${entry.areaCode}. Soll die Änderung ab ${longDay(entry.day)} immer gelten oder nur an diesem Tag?`, {
				title: "Dauereinsatz ändern", icon: MessageBox.Icon.QUESTION, actions: ["Ab jetzt immer", "Nur dieser Tag", MessageBox.Action.CANCEL], emphasizedAction: "Ab jetzt immer",
				onClose: (action: string) => resolve(action === "Ab jetzt immer" ? "always" : action === "Nur dieser Tag" ? "day" : null),
			});
		});
	}

	/** Dauereinsatz ab einem Tag ändern: Die bisherige Regel endet am Vortag, frühere Tage bleiben wie sie waren. */
	private async changeStandard(rule: string, entry: InternalEntry, value: { areaId: string; userIds: string[]; start: string | null; end: string | null; notes: string | null }): Promise<void> {
		let old: StandardRule | undefined;
		try {
			old = (await get<StandardRule[]>("planning/standard", { userId: entry.people[0]?.id ?? null, all: true })).find((r) => r.id === rule);
		} catch (error) {
			this.showError(error);
			return;
		}
		if (!old) return;
		const saved = old;
		const ids = value.userIds.map(() => uuidv7());
		await this.runAction(`Dauereinsatz ${entry.areaCode} ab ${short(entry.day)} geändert`,
			async () => {
				await saveStandardRules({ ...value, weekdays: saved.weekdays, validFrom: entry.day, validTo: saved.validTo }, ids, rule);
				return true;
			},
			async () => {
				for (const id of ids) await del(`planning/standard/${id}`).catch(() => undefined);
				await put(`planning/standard/${rule}`, toSaveRule(saved));
				return true;
			});
	}

	/** Tagesbesetzung übernehmen: vom vorherigen Arbeitstag auf den gewählten Tag oder aus der Vorwoche auf die Woche. */
	onCopyStaffing(e: Event): void {
		const week = (e.getSource() as unknown as { data(key: string): unknown }).data("scope") === "week";
		const anchor = String(this.model().getProperty("/anchor"));
		let source = addDays(anchor, -1);
		while (!week && isWeekend(source)) source = addDays(source, -1);
		const target = week ? mondayOf(anchor) : anchor;
		const text = week
			? `Tagesbesetzung der Woche ab ${short(addDays(target, -7))} auf die Woche ab ${short(target)} übernehmen?`
			: `Tagesbesetzung vom ${longDay(source)} auf ${longDay(target)} übernehmen?`;
		MessageBox.confirm(`${text} Kolonnen bekommen die Besetzung des Quelltages, Einsätze ohne Kolonne die Besetzung derselben Baustelle. `
			+ "„Nur leere“ lässt bereits besetzte Einsätze unverändert.", {
			title: "Besetzung übernehmen", actions: ["Nur leere", "Alle ersetzen", MessageBox.Action.CANCEL], emphasizedAction: "Nur leere",
			onClose: async (action: string) => {
				if (action !== "Nur leere" && action !== "Alle ersetzen") return;
				try {
					const result = await post<{ assignments: number; rosters: number; skipped: number }>("planning/staffing/copy", {
						sourceFrom: week ? addDays(target, -7) : source, targetFrom: target, days: week ? 7 : 1, overwrite: action === "Alle ersetzen",
					});
					showToast(result.assignments + result.rosters === 0
						? `Nichts übernommen${result.skipped ? `, ${result.skipped} bereits besetzt` : ""}.`
						: `${result.assignments} ${result.assignments === 1 ? "Einsatz" : "Einsätze"} und ${result.rosters} Kolonnentage besetzt${result.skipped ? `, ${result.skipped} unverändert` : ""}.`);
					void this.load(false);
				} catch (error) {
					this.showError(error);
				}
			},
		});
	}

	private crewInfo(crewId: string | null): { crewName: string | null; crewColor: string | null } {
		const crew = crewId ? this.board?.crews.find((c) => c.id === crewId) ?? this.crews.find((c) => c.id === crewId) : null;
		return { crewName: crew?.name ?? null, crewColor: crew?.color ?? null };
	}

	/** Änderung sofort lokal anwenden (vor der Serverantwort). */
	private applyLocal(ops: PlanOperation[], views: PlanAssignment[] = []): void {
		const board = this.board;
		if (!board) return;
		for (const op of ops) {
			const i = board.assignments.findIndex((a) => a.id === op.id);
			if (op.op === "delete") {
				if (i >= 0) board.assignments.splice(i, 1);
			} else if (op.op === "move" && i >= 0) {
				const a = { ...board.assignments[i] };
				if (op.staffUserIds) a.people = op.staffUserIds.map((id) => ({ id, name: this.people.find((p) => p.id === id)?.displayName ?? "…" }));
				if (op.day) a.day = op.day;
				if (op.changeCrew) Object.assign(a, { crewId: op.crewId ?? null, ...this.crewInfo(op.crewId ?? null) });
				if (op.setTime) { a.startTime = op.startTime ?? null; a.endTime = op.endTime ?? null; }
				if (op.sequence !== undefined) a.sequence = op.sequence;
				board.assignments[i] = a;
			} else if (op.op === "upsert") {
				const template = views.find((v) => v.id === op.id) ?? (i >= 0 ? board.assignments[i] : undefined);
				const s = op.assignment;
				const view: PlanAssignment = {
					id: op.id, day: s.day, startTime: s.startTime, endTime: s.endTime, activity: s.activity, bauakteId: s.bauakteId,
					bauakteNumber: template?.bauakteNumber ?? null, bauakteTitle: template?.bauakteTitle ?? "…", bauakteAddress: template?.bauakteAddress ?? null,
					crewId: s.crewId, ...this.crewInfo(s.crewId),
					people: s.staffUserIds ? s.staffUserIds.map((pid) => ({ id: pid, name: this.people.find((p) => p.id === pid)?.displayName ?? "…" })) : template?.people ?? [], resources: template?.resources ?? [], notes: s.notes,
					warnings: [], version: 0, kind: s.kind, bauakteStatus: template?.bauakteStatus ?? null, bauaktePhase: template?.bauaktePhase ?? null, sequence: op.sequence ?? 0, change: null,
				};
				if (i >= 0) board.assignments[i] = view;
				else board.assignments.push(view);
			}
		}
		this.render();
	}

	/** Bündel an den Server; danach still neu laden (Kapazität, Konflikte). Fehler: Meldung und Stand vom Server. */
	private async send(ops: PlanOperation[], views: PlanAssignment[] = []): Promise<PlanBatchResult | null> {
		this.applyLocal(ops, views);
		try {
			const result = await this.tracked(post<PlanBatchResult>("planning/batch", { operations: ops }));
			void this.load(false);
			return result;
		} catch (error) {
			this.showError(error);
			void this.load(false);
			return null;
		}
	}

	/** Ausführen und auf den Rückgängig-Stapel legen. */
	private async perform(label: string, forward: PlanOperation[], backward: PlanOperation[], forwardViews: PlanAssignment[] = [], backwardViews: PlanAssignment[] = []): Promise<void> {
		const action: Action = {
			label,
			redo: async () => !!(await this.send(forward, forwardViews)),
			undo: async () => !!(await this.send(backward, backwardViews)),
		};
		const result = await this.send(forward, forwardViews);
		if (!result) return;
		this.pushUndo(action);
		const warnings = result.warnings;
		const sentence = label.replace(/\.$/, "");
		showToast(warnings.length ? `${sentence}. Hinweis: ${warnings.slice(0, 2).join(" ")}${warnings.length > 2 ? " …" : ""}` : `${sentence}.`, {
			duration: warnings.length ? 8000 : 6000,
			action: {
				text: "Rückgängig", press: () => {
					if (this.undoStack.at(-1) === action) void this.onUndo();
					else void action.undo().then((ok) => { if (ok) { showToast(`Rückgängig: ${label}`); void this.load(false); } });
				},
			},
		});
	}

	private pushUndo(action: Action): void {
		this.undoStack.push(action);
		if (this.undoStack.length > 50) this.undoStack.shift();
		this.redoStack = [];
		this.updateUndo();
	}

	private updateUndo(): void {
		this.model().setProperty("/undoText", this.undoStack.at(-1)?.label ?? "");
		this.model().setProperty("/redoText", this.redoStack.at(-1)?.label ?? "");
	}

	async onUndo(): Promise<void> {
		const action = this.undoStack.pop();
		this.updateUndo();
		if (!action) return;
		if (await action.undo()) {
			this.redoStack.push(action);
			showToast(`Rückgängig: ${action.label}`);
		}
		this.updateUndo();
	}

	async onRedo(): Promise<void> {
		const action = this.redoStack.pop();
		this.updateUndo();
		if (!action) return;
		if (await action.redo()) {
			this.undoStack.push(action);
			showToast(`Wiederholt: ${action.label}`);
		}
		this.updateUndo();
	}

	/** Gegenoperation zum Zurücksetzen eines Einsatzes auf seinen jetzigen Stand. */
	private restoreOp(a: PlanAssignment): PlanOperation {
		return { op: "move", id: a.id, day: a.day, changeCrew: true, crewId: a.crewId, setTime: true, startTime: a.startTime, endTime: a.endTime, sequence: a.sequence ?? 0 };
	}

	private copyOp(a: PlanAssignment, day: string, crewId: string | null, start?: string | null): { op: PlanOperation; view: PlanAssignment } {
		const id = uuidv7();
		// Die Tagesbesetzung wandert mit; auf einem anderen Tag gilt sie als Vorschlag und wird auf Konflikte geprüft.
		const save: SaveAssignment = { ...toSave(a), day, crewId };
		if (start) {
			const length = minutes(a.startTime, a.endTime);
			save.startTime = start;
			save.endTime = a.endTime ? toTime(Math.min(23 * 60 + 45, ofTime(start) + length)) : null;
		}
		if (!save.crewId && !save.staffUserIds?.length) save.staffUserIds = a.people.map((p) => p.id);
		return { op: { op: "upsert", id, assignment: save }, view: { ...a, id } };
	}

	// ---- Ziehen & Ablegen ----------------------------------------------------------------------------------------------

	async onDrop(e: Event): Promise<void> {
		if (!this.canPlan()) return;
		const payload = e.getParameter("payload" as never) as CockpitPayload;
		const crewId = String(e.getParameter("crewId" as never) || "") || null;
		const day = String(e.getParameter("day" as never));
		const copy = e.getParameter("copy" as never) === true;
		const start = String(e.getParameter("start" as never) || "") || null;
		const end = String(e.getParameter("end" as never) || "") || null;
		if (this.picked()) this.pick(null);
		if (payload.kind === "bauakte") {
			if (!e.getParameter("areaId" as never)) await this.planBauakte(payload.id, crewId, day, start, end);
			return;
		}
		const areaId = String(e.getParameter("areaId" as never) || "");
		const onCard = this.find(String(e.getParameter("assignmentId" as never) || ""));
		if (payload.kind === "person" && onCard && !areaId) {
			// Person auf einen Einsatz gezogen oder geklickt: nur in diesen Einsatz.
			if (payload.from?.assignmentId === onCard.id) return;
			if (payload.from) await this.unplan(payload.id, payload.from, { then: async () => { await this.staffAssignment(onCard, [payload.id], false); } });
			else await this.staffAssignment(onCard, [payload.id]);
			return;
		}
		if (payload.kind === "person") {
			if (payload.from && payload.from.day === day && (payload.from.entryId ? false : (payload.from.crewId ?? null) === crewId) && !areaId) return;
			if (payload.from) {
				// Umsetzen: an der alten Stelle heraus, an der neuen ein (ein Schritt, rückgängig machbar).
				await this.unplan(payload.id, payload.from, { then: () => (areaId ? this.planArea(areaId, [payload.id], [day], this.workdayTime()) : this.staffPerson(payload.id, payload.label, crewId, day)) });
				return;
			}
			if (areaId) await this.planArea(areaId, [payload.id], [day], this.workdayTime());
			else await this.staffPerson(payload.id, payload.label, crewId, day);
			return;
		}
		if (areaId) return;
		const dragged = this.find(payload.id);
		if (!dragged) return;
		const ids = this.selected.includes(dragged.id) ? this.selected : [dragged.id];
		const group = ids.map((id) => this.find(id)).filter((a): a is PlanAssignment => !!a);
		const delta = dayDiff(dragged.day, day);
		const changeCrew = (dragged.crewId ?? null) !== crewId;
		if (copy) {
			const copies = group.map((a) => this.copyOp(a, addDays(a.day, delta), changeCrew ? crewId : a.crewId, a.id === dragged.id ? start : null));
			if (copies.some((c) => c.op.op === "upsert" && !c.op.assignment.crewId && !c.op.assignment.staffUserIds?.length)) {
				showToast("Ohne Kolonne braucht ein Einsatz mindestens einen Mitarbeiter.");
				return;
			}
			await this.perform(group.length === 1 ? `„${dragged.bauakteTitle}“ kopiert` : `${group.length} Einsätze kopiert`,
				copies.map((c) => c.op), copies.map((c) => ({ op: "delete", id: c.op.id }) as PlanOperation), copies.map((c) => c.view));
			return;
		}
		if (changeCrew && !crewId && group.some((a) => a.people.length === 0)) {
			showToast("Ohne Kolonne braucht ein Einsatz mindestens einen Mitarbeiter.");
			return;
		}
		const forward: PlanOperation[] = group.map((a) => {
			const op: PlanOperation = { op: "move", id: a.id, day: addDays(a.day, delta) };
			if (changeCrew) Object.assign(op, { changeCrew: true, crewId });
			if (start && a.id === dragged.id) {
				const length = minutes(a.startTime, a.endTime);
				Object.assign(op, { setTime: true, startTime: start, endTime: a.endTime || !a.startTime ? toTime(Math.min(23 * 60 + 45, ofTime(start) + length)) : null });
			}
			return op;
		});
		const unchanged = forward.every((op) => op.op === "move" && op.day === this.find(op.id)?.day && !op.changeCrew && !("setTime" in op));
		if (unchanged) return;
		const target = crewId ? this.crewInfo(crewId).crewName : "ohne Kolonne";
		await this.perform(group.length === 1 ? `„${dragged.bauakteTitle}“ → ${target ?? ""}, ${short(addDays(dragged.day, delta))}${start ? ` ${hhmm(start)}` : ""}`
			: `${group.length} Einsätze verschoben`, forward, group.map((a) => this.restoreOp(a)));
	}

	/** Bauvorhaben aus dem Vorrat einplanen: direkt anlegen (Kolonne) bzw. Dialog (ohne Kolonne). */
	private async planBauakte(bauakteId: string, crewId: string | null, day: string, start: string | null, end: string | null = null): Promise<void> {
		const b = this.backlog.find((x) => x.bauakteId === bauakteId);
		const label = b ? `${b.number ?? "neu"}, ${b.title}` : "Bauvorhaben";
		if (!crewId) {
			const draft = newDraft(day, null, { id: bauakteId, label });
			if (start) { draft.startTime = start; draft.endTime = end; }
			void openAssignment(draft);
			return;
		}
		const id = uuidv7();
		const assignment: SaveAssignment = {
			bauakteId, day, startTime: start ?? session.workday().start, endTime: start ? end : session.workday().end, activity: "Estrich einbringen", crewId, userIds: [], resourceIds: [], notes: null, kind: "screed",
		};
		const view = {
			id, bauakteNumber: b?.number ?? null, bauakteTitle: b?.title ?? "…", bauakteAddress: b ? [b.street, [b.postalCode, b.city].filter(Boolean).join(" ")].filter(Boolean).join(", ") : null,
			people: [], resources: [], bauakteStatus: b?.status ?? null, bauaktePhase: b?.phase ?? null,
		} as unknown as PlanAssignment;
		if (b) b.upcomingAssignments += 1;
		this.renderPool();
		await this.perform(`„${b?.title ?? "Bauvorhaben"}“ eingeplant: ${this.crewInfo(crewId).crewName ?? ""}, ${short(day)}`,
			[{ op: "upsert", id, assignment }], [{ op: "delete", id }], [view]);
	}

	/** Kante gezogen: Einsatz auf die Folgetage bis `day` kopieren (Arbeitstage, ohne vorhandene gleiche Baustelle). */
	async onExtend(e: Event): Promise<void> {
		const a = this.find(String(e.getParameter("id" as never)));
		const until = String(e.getParameter("day" as never));
		if (!a || !this.board) return;
		const days = this.board.days.filter((d) => d.day > a.day && d.day <= until && d.isWorkday
			&& !this.board!.assignments.some((x) => x.day === d.day && x.bauakteId === a.bauakteId && x.crewId === a.crewId)).map((d) => d.day);
		if (!days.length) {
			showToast("Keine weiteren Arbeitstage in diesem Bereich frei.");
			return;
		}
		const copies = days.map((d) => this.copyOp(a, d, a.crewId));
		await this.perform(`„${a.bauakteTitle}“ auf ${days.length + 1} Tage ausgedehnt`, copies.map((c) => c.op),
			copies.map((c) => ({ op: "delete", id: c.op.id }) as PlanOperation), copies.map((c) => c.view));
	}

	async onRetime(e: Event): Promise<void> {
		const a = this.find(String(e.getParameter("id" as never)));
		if (!a) return;
		const start = String(e.getParameter("start" as never));
		const end = String(e.getParameter("end" as never));
		await this.perform(`„${a.bauakteTitle}“ ${hhmm(start)} bis ${hhmm(end)}`, [{ op: "move", id: a.id, setTime: true, startTime: start, endTime: end }], [this.restoreOp(a)]);
	}

	// ---- Auswahl, Öffnen, Anlegen --------------------------------------------------------------------------------------

	onSelect(e: Event): void {
		const id = String(e.getParameter("id" as never));
		const toggle = e.getParameter("toggle" as never) === true;
		if (toggle) {
			this.selected = this.selected.includes(id) ? this.selected.filter((x) => x !== id) : [...this.selected, id];
			this.quick?.close();
		} else {
			this.selected = [id];
		}
		this.selectionChanged();
		if (!toggle) this.openQuick(id);
	}

	private selectionChanged(): void {
		const render = this.model().getProperty("/render") as CockpitRender | null;
		if (render) render.selected = this.selected;
		this.cockpit()?.markSelection(this.selected);
		this.model().setProperty("/selectedCount", this.selected.length);
	}

	onClearSelection(): void {
		this.selected = [];
		this.selectionChanged();
	}

	// ---- Schnellansicht (Popover) ------------------------------------------------------------------------------------

	/** Schnellansicht eines Einsatzes an der Karte: Bauakte, Termin, Adresse mit Navigation, Kontakt, Fläche, Team, Notizen, Aktionen. */
	/** „Weitere“ in der Schnellansicht: alle Aktionen des Kontextmenüs ohne Rechtsklick und ohne Tastatur. */
	private quickMenu(a: PlanAssignment, close: () => void): MenuButton {
		const can = this.canPlan();
		const run = (fn: () => void) => () => { close(); fn(); };
		const otherCrews = (this.board?.crews ?? []).filter((c) => c.id !== a.crewId);
		const item = (text: string, icon: string, fn: () => void, enabled = can) => new MenuItemControl({ text, icon, enabled, press: run(fn) });
		const select = () => { this.selected = [a.id]; this.selectionChanged(); };
		return new MenuButton({
			text: "Weitere", icon: "sap-icon://overflow", type: "Transparent", tooltip: "Verschieben, kopieren, andere Kolonne, Person entplanen, entfernen",
			menu: new Menu({
				items: [
					item("Auf weitere Tage kopieren …", "sap-icon://copy", () => void this.copyToDays(a)),
					item("Auf restliche Woche kopieren", "sap-icon://duplicate", () => void this.copyDayOfAssignment(a)),
					item("Einen Tag früher", "sap-icon://close-command-field", () => { select(); void this.shiftSelected(-1); }),
					item("Einen Tag später", "sap-icon://open-command-field", () => { select(); void this.shiftSelected(1); }),
					item("Auf nächsten freien Tag", "sap-icon://appointment", () => void this.nextFree(a), can && !!a.crewId),
					new MenuItemControl({
						text: "Andere Kolonne", icon: "sap-icon://group", enabled: can && otherCrews.length > 0, startsSection: true,
						items: otherCrews.map((c) => item(c.name, "", () => void this.perform(`„${a.bauakteTitle}“ → ${c.name}`,
							[{ op: "move", id: a.id, changeCrew: true, crewId: c.id }], [this.restoreOp(a)]))),
					}),
					new MenuItemControl({
						text: "Person entplanen", icon: "sap-icon://decline", enabled: can && a.people.length > 0,
						items: a.people.map((p) => item(p.name, "", () => void this.unplan(p.id, { crewId: a.crewId ?? null, day: a.day, assignmentId: a.id }))),
					}),
					item("Zur Mehrfachauswahl hinzufügen", "sap-icon://multi-select", () => {
						if (!this.selected.includes(a.id)) this.selected = [...this.selected, a.id];
						this.selectionChanged();
					}, true),
					item("Entfernen", "sap-icon://delete", () => void this.removeAssignment(a)).setStartsSection(true),
				],
			}),
		});
	}

	private openQuick(id: string): void {
		const a = this.find(id);
		const dom = this.cockpit()?.cardDom(id);
		if (!a || !dom) return;
		this.quick?.destroy();
		const kind = assignmentKinds[a.kind];
		const can = this.canPlan();
		const backlog = this.backlog.find((b) => b.bauakteId === a.bauakteId);
		const time = a.startTime ? `${hhmm(a.startTime)}${a.endTime ? ` bis ${hhmm(a.endTime)}` : ""} Uhr` : "ganztags";
		const body = new VBox({ renderType: "Bare" }).addStyleClass("eoCkQvBody");
		const row = (label: string, ...controls: (Text | Link | HBox | VBox)[]) => {
			body.addItem(new Label({ text: label }));
			body.addItem(controls.length === 1 ? controls[0] : new VBox({ renderType: "Bare", items: controls }));
		};
		row("Termin", new Text({ text: `${longDay(a.day)}, ${time}` }));
		row("Kolonne", new Text({ text: a.crewName ?? "Ohne Kolonne" }));
		row("Tätigkeit", new Text({ text: a.activity || kind?.text || "–" }));
		const address = new VBox({ renderType: "Bare", items: [new Text({ text: a.bauakteAddress ?? "keine Adresse hinterlegt" })] });
		row("Adresse", address);
		const contact = new VBox({ renderType: "Bare", items: [new Text({ text: "…" }).addStyleClass("eoMuted")] });
		row("Kontakt", contact);
		const areaText = new Text({ text: backlog && backlog.totalAreaSquareMeters > 0 ? `${area(backlog.totalAreaSquareMeters)}${backlog.screedTypes.length ? `, ${backlog.screedTypes.join(", ")}` : ""}` : "…" });
		row("Fläche", areaText);
		row("Team", new Text({ text: a.people.length ? a.people.map((p) => p.name).join(", ") : "niemand zugeordnet" }));
		if (a.resources.length) row("Geräte", new Text({ text: a.resources.map((r) => r.name).join(", ") }));
		const notes = new Text({ text: a.notes || "–", wrapping: true, maxLines: 6 });
		row("Notizen", notes);
		const extra: (MessageStrip)[] = [];
		if (a.warnings.length) extra.push(new MessageStrip({ type: "Warning", showIcon: true, text: a.warnings.join(", ") }).addStyleClass("eoCkQvWarn"));
		if (a.change) extra.push(new MessageStrip({ type: "Information", showIcon: true, text: a.change === "new" ? "Neu seit der letzten Freigabe. Für Mitarbeiter verbindlich nach erneuter Freigabe." : "Geändert seit der letzten Freigabe." }).addStyleClass("eoCkQvWarn"));
		for (const x of extra) body.addItem(x);
		const head = new VBox({
			renderType: "Bare",
			items: [
				new HBox({ renderType: "Bare", items: [new Icon({ src: kind?.icon ?? "sap-icon://appointment-2", size: "0.875rem" }), new Text({ text: kind?.text ?? "Einsatz" })] }).addStyleClass("eoCkQvKind"),
				new Title({ text: a.bauakteTitle, level: "H3", wrapping: true }).addStyleClass("eoCkQvTitle"),
				new Text({ text: [a.bauakteNumber, a.bauakteStatus ? bauaktePhase[phaseOf({ phase: a.bauaktePhase, status: a.bauakteStatus })]?.text : ""].filter(Boolean).join(", ") }).addStyleClass("eoCkQvSub"),
			],
		}).addStyleClass("eoCkQvHead");
		const close = () => popover.close();
		const edit = new Button({ text: "Bearbeiten", type: "Emphasized", tooltip: "Einsatz bearbeiten (Doppelklick oder Enter auf der Karte)", press: () => { close(); void openAssignment(draftOf(a, this.crews)); } });
		const footer = new OverflowToolbar({
			content: [
				edit,
				new Button({ text: "Bauakte", icon: "sap-icon://folder-blank", tooltip: "Bauakte öffnen", press: () => { close(); this.nav(`/bauakten/${a.bauakteId}`); } }),
				new ToolbarSpacer(),
				new Button({ text: "Person hinzufügen", icon: "sap-icon://add-employee", enabled: can, press: () => { close(); void this.addPeople(a); } }),
				this.quickMenu(a, close),
			],
		}).addStyleClass("eoCkQvFoot");
		const popover = new Popover({
			showHeader: false, placement: "Auto", contentWidth: "25rem", horizontalScrolling: false, modal: false, initialFocus: edit,
			ariaLabelledBy: [], content: [new VBox({ renderType: "Bare", items: [head, body] }).addStyleClass("eoCkQv")], footer,
			afterClose: () => { if (this.quick === popover) this.quick = null; popover.destroy(); },
		});
		popover.addStyleClass("eoCkQvPopover");
		popover.addEventDelegate({ onAfterRendering: () => {
			const root = popover.getDomRef() as HTMLElement | null;
			if (root && kind) root.style.setProperty("--eo-kind", kind.color);
		} });
		this.quick = popover;
		this.v().addDependent(popover);
		popover.openBy(dom as unknown as Button);
		// Details nachladen: Kontakt, Navigation, Fläche.
		void Promise.all([
			get<BauakteDetail>(`bauakten/${a.bauakteId}`).catch(() => null),
			get<DayPlan>(`planning/day/${a.day}`).catch(() => null),
		]).then(([detail, plan]) => {
			if (popover.isDestroyed()) return;
			const stop = plan ? [...plan.crews.flatMap((c) => c.stops), ...plan.withoutCrew].find((x) => x.assignmentId === a.id) : undefined;
			const name = detail?.siteContactName ?? stop?.siteContactName ?? null;
			const phone = detail?.siteContactPhone ?? stop?.siteContactPhone ?? null;
			contact.destroyItems();
			if (!name && !phone && !detail?.siteContactEmail) contact.addItem(new Text({ text: "kein Ansprechpartner vor Ort hinterlegt" }).addStyleClass("eoMuted"));
			if (name) contact.addItem(new Text({ text: name }));
			if (phone) contact.addItem(new Link({ text: phone, href: `tel:${phone.replace(/[^\d+]/g, "")}` }));
			if (detail?.siteContactEmail) contact.addItem(new Link({ text: detail.siteContactEmail, href: `mailto:${detail.siteContactEmail}` }));
			const route = stop ? routeTo(stop, stop.navigationUrl) : null;
			if (route) address.addItem(new Link({ text: "Route planen", href: route, target: routeTarget(route), rel: "noopener" } as never));
			if (areaText.getText() === "…") {
				const total = Number(detail?.project?.totalArea ?? 0);
				areaText.setText(total > 0 ? area(total) : "nicht erfasst");
			}
			if (!a.notes && detail?.siteNotes) notes.setText(`Baustelle: ${detail.siteNotes}`);
		});
	}

	// ---- Legende und Bedienung -----------------------------------------------------------------------------------------

	onLegend(e?: Event): void {
		if (this.legend?.isOpen()) {
			this.legend.close();
			return;
		}
		const esc = (t: string) => t.replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c] ?? c);
		const sw = (style: string, text: string, cls = "eoCkLegendSw") => `<div class="eoCkLegendItem"><span class="${cls}" style="${style}"></span><span>${esc(text)}</span></div>`;
		const kinds = offeredAssignmentKinds((k) => session.moduleOn(k)).map(([, k]) => sw(`background:${k.color}`, k.text)).join("");
		const html = `<div class="eoCkLegend">
			<div class="eoCkLegendTitle">Terminarten (Farbleiste der Karte)</div><div class="eoCkLegendGrid">${kinds}</div>
			<div class="eoCkLegendTitle">Auslastung</div><div class="eoCkLegendText">Stunden erscheinen rot, sobald eine Kolonne an einem Tag mehr verplant ist als die Tagesarbeitszeit.</div>
			<div class="eoCkLegendTitle">Kennzeichen</div><div class="eoCkLegendGrid">
				${sw("background:var(--sapInformativeElementColor);border-radius:50%;width:.5rem;height:.5rem", "neu seit Freigabe")}
				${sw("background:var(--sapCriticalElementColor);border-radius:50%;width:.5rem;height:.5rem", "geändert seit Freigabe")}
				${sw("background:var(--sapErrorBackground);border-radius:.4375rem;box-shadow:inset 0 0 0 1px var(--sapNegativeElementColor)", "Konflikt in der Zelle (Zahl)")}
				${sw("background:var(--sapCriticalElementColor);border-radius:50%;width:.5rem;height:.5rem", "Abwesenheit")}
				${sw("background:var(--sapSelectedColor);border-radius:50%", "heute")}
				${sw("background:color-mix(in srgb, var(--sapNeutralBackgroundColor, var(--sapList_AlternatingBackground)) 55%, transparent);box-shadow:inset 0 0 0 1px var(--sapList_BorderColor)", "Wochenende / Feiertag")}
				${sw("box-shadow:inset 0 0 0 1px var(--sapContent_ForegroundBorderColor);border:1px dashed var(--sapContent_ForegroundBorderColor)", "Dauereinsatz (wiederkehrend)")}
				${sw("box-shadow:inset 0 0 0 2px var(--sapContent_FocusColor)", "Ablageziel beim Ziehen")}
				${sw("background:var(--sapPositiveElementColor)", "Kopieren (Strg beim Ziehen)")}</div>
			<div class="eoCkLegendTitle">Freigabe (Tageskopf)</div><div class="eoCkLegendGrid">
				<div class="eoCkLegendItem"><span class="eoCkRelease">✓ freigegeben</span></div><div class="eoCkLegendItem"><span class="eoCkRelease eoCkReleaseChanged">✎ n geändert</span></div>
				<div class="eoCkLegendItem"><span class="eoCkRelease eoCkReleaseDraft">Entwurf</span></div></div>
			<div class="eoCkLegendTitle">Wochenende</div><div class="eoCkLegendText">Standardmäßig Mo bis Fr (umschalten unter „Mehr“, „Darstellung“ oder mit Taste W). Samstage und Sonntage mit Einsätzen werden trotzdem angezeigt und als „Wochenende“ markiert.</div></div>`;
		const popover = new Popover({
			title: "Legende", placement: "Bottom", contentWidth: "22rem", content: [new HTML({ content: html, sanitizeContent: false })],
			afterClose: () => { popover.destroy(); if (this.legend === popover) this.legend = null; },
		});
		this.legend = popover;
		this.v().addDependent(popover);
		popover.openBy((e?.getSource() as Button | undefined) ?? this.moreButton());
	}

	/** Legende aus „Weitere Aktionen“: an der Werkzeugleiste öffnen. */
	onLegendMenu(): void { this.onLegend(); }

	onKeys(): void {
		const rows: [string, string][] = [
			["#Planen mit Klicks", ""],
			["Freien Bereich anklicken", "Baustelle aus der Liste wählen, sie steht sofort im Plan"],
			["Baustelle anklicken (links)", "Dann im Plan auf Kolonne und Uhrzeit klicken"],
			["Person anklicken", "Dann auf den Einsatz klicken; auf die Kolonne: alle ihre Einsätze an dem Tag"],
			["„+ Person“ im Einsatz", "Person aus der Liste wählen; x am Namen nimmt sie wieder heraus"],
			["Wochentage oben", "Tag wechseln; Einsatz daraufziehen verschiebt ihn auf diesen Tag"],
			["„Einsatz planen“", "Neuer Einsatz; im Dialog „Auch an diesen Tagen“ für mehrere Tage der Woche"],
			["„Mehr“, „Besetzung übernehmen“", "Besetzung oder ganze Einsätze vom Vortag übernehmen"],
			["Schnellansicht", "Klick auf einen Einsatz; dort „Weitere“ mit allen Aktionen des Kontextmenüs"],
			["#Maus", ""],
			["Klick", "Schnellansicht mit Details und Aktionen"],
			["Doppelklick", "Einsatz bearbeiten; in einer leeren Zelle: neuen Einsatz planen"],
			["Ziehen", "Einsatz verschieben (Tag, Kolonne; in der Zeitachse auch Uhrzeit)"],
			["<kbd>Strg</kbd> + Ziehen", "Einsatz kopieren"],
			["Kante ziehen", "Zeitachse: Dauer ändern, Woche: auf weitere Tage ausdehnen"],
			["<kbd>Strg</kbd> + Klick", "Mehrfachauswahl (gemeinsam ziehen, verschieben, löschen)"],
			["Rechtsklick", "Schnellaktionen für Einsatz bzw. Zelle (Tagesbesetzung, Kolonne tauschen …)"],
			["Baustelle oder Person ziehen", "Gleichwertig zum Anklicken"],
			["#Tastatur", ""],
			["<kbd>Enter</kbd>", "Einsatz bearbeiten"],
			["<kbd>Leertaste</kbd>", "Einsatz zur Auswahl hinzufügen/entfernen"],
			["<kbd>Umschalt</kbd> + <kbd>F10</kbd>", "Kontextmenü"],
			["<kbd>Alt</kbd> + <kbd>←</kbd> / <kbd>→</kbd>", "Auswahl einen Tag früher / später"],
			["<kbd>N</kbd>", "Auswahl auf den nächsten freien Tag"],
			["<kbd>Entf</kbd>", "Auswahl entfernen"],
			["<kbd>Esc</kbd>", "Aufgenommenes zurücklegen, Auswahl aufheben, Ziehen abbrechen"],
			["<kbd>Strg</kbd> + <kbd>Z</kbd> / <kbd>Y</kbd>", "Rückgängig / Wiederholen"],
			["<kbd>T</kbd>", "Zu heute springen"],
			["<kbd>W</kbd>", "Wochenende ein-/ausblenden"],
			["<kbd>Bild ↑</kbd> / <kbd>Bild ↓</kbd>", "Vorheriger / nächster Zeitraum"],
			["<kbd>?</kbd>", "Diese Hilfe"],
		];
		const html = `<table class="eoCkKeys">${rows.map(([k, v]) => (k.startsWith("#") ? `<tr class="eoCkKeysGroup"><td colspan="2">${k.slice(1)}</td></tr>` : `<tr><td>${k}</td><td>${v}</td></tr>`)).join("")}</table>`;
		const dialog = new Dialog({
			title: "Bedienung des Cockpits", contentWidth: "34rem", content: [new HTML({ content: `<div class="sapUiSmallMargin">${html}</div>`, sanitizeContent: false })],
			endButton: new Button({ text: "Schließen", press: () => dialog.close() }), afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}

	onOpen(e: Event): void {
		const a = this.find(String(e.getParameter("id" as never)));
		if (a) void openAssignment(draftOf(a, this.crews));
	}

	onAdd(e: Event): void {
		const crewId = String(e.getParameter("crewId" as never) || "") || null;
		const day = String(e.getParameter("day" as never));
		if (crewId && this.canPlan()) void this.chooseSite(crewId, day, null, null);
		else void openAssignment(this.draftFor(day, crewId));
	}

	/** Neuer Einsatz in einer Zelle: Tagesbesetzung der Kolonne an dem Tag (auch Vorbesetzung ohne Einsatz) vorschlagen. */
	private draftFor(day: string, crewId: string | null) {
		const draft = newDraft(day, crewId);
		const cell = crewId ? this.board?.crews.find((c) => c.id === crewId)?.cells.find((c) => c.day === day) : undefined;
		if (cell?.members.length) draft.userIds = cell.members.map((m) => m.id);
		return draft;
	}

	// ---- Schnellaktionen -------------------------------------------------------------------------------------------------

	private async shiftSelected(delta: number): Promise<void> {
		const group = this.selected.map((id) => this.find(id)).filter((a): a is PlanAssignment => !!a);
		if (!group.length || !this.canPlan()) return;
		await this.perform(`${group.length === 1 ? `„${group[0].bauakteTitle}“` : `${group.length} Einsätze`} ${delta > 0 ? "einen Tag später" : "einen Tag früher"}`,
			group.map((a) => ({ op: "move", id: a.id, day: stepDay(a.day, delta, this.showWeekend()) }) as PlanOperation), group.map((a) => this.restoreOp(a)));
	}

	onShiftBack(): void { void this.shiftSelected(-1); }
	onShiftForward(): void { void this.shiftSelected(1); }

	private async nextFree(a: PlanAssignment): Promise<void> {
		if (!a.crewId) {
			showToast("Der nächste freie Tag wird nur für Kolonnen ermittelt. Dieser Einsatz ist keiner Kolonne zugeordnet.");
			return;
		}
		const before = { ...a };
		try {
			const moved = await post<PlanAssignment>(`planning/assignments/${a.id}/next-free-day`, {});
			this.pushUndo({
				label: `„${a.bauakteTitle}“ auf ${short(moved.day)}`,
				redo: async () => !!(await this.send([{ op: "move", id: a.id, day: moved.day }])),
				undo: async () => !!(await this.send([this.restoreOp(before)])),
			});
			showToast(`„${a.bauakteTitle}“ auf den nächsten freien Tag verschoben: ${longDay(moved.day)}`);
			if (!this.days().includes(moved.day)) this.selected = this.selected.filter((id) => id !== a.id);
			void this.load(false);
		} catch (error) {
			this.showError(error);
		}
	}

	onNextFree(): void {
		const a = this.selected.length === 1 ? this.find(this.selected[0]) : undefined;
		if (a) void this.nextFree(a);
		else showToast("Bitte genau einen Einsatz auswählen.");
	}

	async onDeleteSelected(): Promise<void> {
		const group = this.selected.map((id) => this.find(id)).filter((a): a is PlanAssignment => !!a);
		if (!group.length || !this.canPlan()) return;
		this.selected = [];
		await this.perform(group.length === 1 ? `„${group[0].bauakteTitle}“ entfernt` : `${group.length} Einsätze entfernt`,
			group.map((a) => ({ op: "delete", id: a.id }) as PlanOperation),
			group.map((a) => ({ op: "upsert", id: a.id, assignment: toSave(a), sequence: a.sequence ?? 0 }) as PlanOperation), [], group);
	}

	/** Alle Einsätze einer Kolonne an einem Tag auf die übrigen Arbeitstage der Woche kopieren. */
	private async copyDayToWeek(crewId: string | null, day: string): Promise<void> {
		const jobs = this.board?.assignments.filter((a) => a.day === day && (a.crewId ?? null) === crewId) ?? [];
		const monday = mondayOf(day);
		const targets = Array.from({ length: 5 }, (_, i) => addDays(monday, i)).filter((d) => d > day
			&& this.board?.days.find((x) => x.day === d)?.isWorkday !== false);
		if (!jobs.length || !targets.length) {
			showToast(jobs.length ? "Keine weiteren Arbeitstage in dieser Woche." : "An diesem Tag ist nichts geplant.");
			return;
		}
		const copies = targets.flatMap((d) => jobs.filter((a) => !this.board!.assignments.some((x) => x.day === d && x.bauakteId === a.bauakteId && x.crewId === a.crewId))
			.map((a) => this.copyOp(a, d, a.crewId)));
		if (!copies.length) {
			showToast("Die Woche ist bereits so geplant.");
			return;
		}
		await this.perform(`Tag ${short(day)} auf die Woche kopiert (${copies.length} Einsätze)`, copies.map((c) => c.op),
			copies.map((c) => ({ op: "delete", id: c.op.id }) as PlanOperation), copies.map((c) => c.view));
	}

	private async swapCrews(day: string, crewA: string, crewB: string): Promise<void> {
		const run = async () => {
			try {
				await post<DayPlan>(`planning/days/${day}/swap-crews`, { crewA, crewB });
				void this.load(false);
				return true;
			} catch (error) {
				this.showError(error);
				return false;
			}
		};
		if (!(await run())) return;
		const label = `${this.crewInfo(crewA).crewName} ⇄ ${this.crewInfo(crewB).crewName} am ${short(day)}`;
		this.pushUndo({ label, redo: run, undo: run });
		showToast(`Kolonnen getauscht: ${label}`);
	}

	onMenu(e: Event): void {
		const id = String(e.getParameter("assignmentId" as never) || "");
		const crewId = String(e.getParameter("crewId" as never) || "") || null;
		const day = String(e.getParameter("day" as never));
		const x = Number(e.getParameter("x" as never));
		const y = Number(e.getParameter("y" as never));
		const can = this.canPlan();
		const otherCrews = (this.board?.crews ?? []).filter((c) => c.id !== crewId);
		if (id) {
			const a = this.find(id);
			if (!a) return;
			if (!this.selected.includes(id)) {
				this.selected = [id];
				this.selectionChanged();
			}
			const many = this.selected.length > 1;
			const items: MenuItem[] = [
				{ text: "Öffnen und bearbeiten …", icon: "sap-icon://edit", action: () => void openAssignment(draftOf(a, this.crews)) },
				{ text: "Bauakte öffnen", icon: "sap-icon://folder-blank", action: () => this.nav(`/bauakten/${a.bauakteId}`) },
				{ text: "-" },
				{ text: many ? `${this.selected.length} Einsätze einen Tag später` : "Einen Tag später", icon: "sap-icon://open-command-field", disabled: !can, action: () => void this.shiftSelected(1) },
				{ text: many ? `${this.selected.length} Einsätze einen Tag früher` : "Einen Tag früher", icon: "sap-icon://close-command-field", disabled: !can, action: () => void this.shiftSelected(-1) },
				{ text: "Auf nächsten freien Tag", icon: "sap-icon://appointment", disabled: !can || many || !a.crewId, action: () => void this.nextFree(a) },
				{
					text: "Andere Kolonne", icon: "sap-icon://group", disabled: !can || !otherCrews.length,
					children: otherCrews.map((c) => ({
						text: c.name, action: () => {
							const group = this.selected.map((s) => this.find(s)).filter((g): g is PlanAssignment => !!g);
							void this.perform(`${many ? `${group.length} Einsätze` : `„${a.bauakteTitle}“`} → ${c.name}`,
								group.map((g) => ({ op: "move", id: g.id, changeCrew: true, crewId: c.id }) as PlanOperation), group.map((g) => this.restoreOp(g)));
						},
					})),
				},
				{ text: "Auf restliche Woche kopieren", icon: "sap-icon://copy", disabled: !can || many, action: () => void this.copyDayOfAssignment(a) },
				{
					text: "Person entplanen", icon: "sap-icon://decline", disabled: !can || many || !a.people.length,
					children: a.people.map((p) => ({ text: p.name, action: () => void this.unplan(p.id, { crewId: a.crewId ?? null, day: a.day, assignmentId: a.id }) })),
				},
				{ text: "-" },
				{ text: many ? `${this.selected.length} Einsätze entfernen` : "Entfernen", icon: "sap-icon://delete", danger: true, disabled: !can, action: () => void this.onDeleteSelected() },
			];
			this.cockpit().showMenu(x, y, items, many ? `${this.selected.length} Einsätze` : a.bauakteTitle);
			return;
		}
		this.cellMenu(crewId, day, x, y);
	}

	/** Aktionen für Kolonne und Tag (Rechtsklick auf die Zelle bzw. „Weitere Aktionen“ der Kolonne). */
	private cellMenu(crewId: string | null, day: string, x: number, y: number): void {
		const can = this.canPlan();
		const otherCrews = (this.board?.crews ?? []).filter((c) => c.id !== crewId);
		const crew = this.board?.crews.find((c) => c.id === crewId);
		const timeline = this.mode() === "day" && this.model().getProperty("/dayStyle") !== "board";
		const items: MenuItem[] = [
			{ text: "Einsatz planen …", icon: "sap-icon://add", disabled: !can, action: () => void openAssignment(this.draftFor(day, crewId)) },
			this.mode() === "day"
				? { text: timeline ? "Als große Karten zeigen" : "Als Zeitachse zeigen", icon: timeline ? "sap-icon://grid" : "sap-icon://gantt-bars", action: () => this.setDayStyle(timeline ? "board" : "timeline") }
				: { text: "Zeitachse dieses Tages", icon: "sap-icon://gantt-bars", action: () => { this.setDayStyle("timeline"); this.go({ ansicht: "day", datum: day }); } },
			{ text: "Karte und Fahrtreihenfolge", icon: "sap-icon://map-2", action: () => void this.openMap(day) },
		];
		if (crew) {
			items.push(
				{ text: "-" },
				{ text: "Tagesbesetzung bearbeiten …", icon: "sap-icon://group", disabled: !can, action: () => void this.openRoster(crew.id, day) },
				{ text: "Tag auf restliche Woche kopieren", icon: "sap-icon://copy", disabled: !can, action: () => void this.copyDayToWeek(crew.id, day) },
				{
					text: "Kolonne tauschen mit", icon: "sap-icon://synchronize", disabled: !can || !otherCrews.length,
					children: otherCrews.map((c) => ({ text: c.name, action: () => void this.swapCrews(day, crew.id, c.id) })),
				},
			);
		}
		this.cockpit().showMenu(x, y, items, `${crew?.name ?? "Ohne Kolonne"}, ${longDay(day)}`);
	}

	private copyDayOfAssignment(a: PlanAssignment): Promise<void> {
		const monday = mondayOf(a.day);
		const targets = Array.from({ length: 5 }, (_, i) => addDays(monday, i)).filter((d) => d > a.day
			&& !this.board!.assignments.some((x) => x.day === d && x.bauakteId === a.bauakteId && x.crewId === a.crewId));
		if (!targets.length) {
			showToast("Keine weiteren Arbeitstage in dieser Woche frei.");
			return Promise.resolve();
		}
		const copies = targets.map((d) => this.copyOp(a, d, a.crewId));
		return this.perform(`„${a.bauakteTitle}“ auf ${targets.length} weitere Tage kopiert`, copies.map((c) => c.op),
			copies.map((c) => ({ op: "delete", id: c.op.id }) as PlanOperation), copies.map((c) => c.view));
	}

	// ---- Einfache Planung per Schaltfläche (Zeitachse, große Karten, Schnellansicht, Kopf) ------------------------------------------------

	/** Tagesarbeitszeit der Firma (Verwaltung › Firma › Planung), z. B. 06:30 bis 15:00 Uhr. */
	private workdayTime(): { start: string | null; end: string | null } {
		const w = session.workday();
		return { start: w.start, end: w.end };
	}

	private workSpan(): Span {
		const w = session.workday();
		return { start: w.start ? ofTime(w.start) : 390, end: w.end ? ofTime(w.end) : 900 };
	}

	private setDayStyle(style: "board" | "timeline"): void {
		this.model().setProperty("/dayStyle", style);
		this.onDayStyle();
	}

	onDayStyle(): void {
		try { window.localStorage.setItem("eo.cockpit.bigCards", this.model().getProperty("/dayStyle") === "board" ? "1" : "0"); } catch { /* Speicher nicht verfügbar */ }
		this.render();
	}

	/** Kopf „Einsatz planen“: gewählter Tag (Tagesansicht) bzw. heute oder der erste Tag des Zeitraums. */
	onPlanNew(): void {
		if (!this.canPlan()) return;
		const today = isoDay(new Date());
		const days = this.days();
		void openAssignment(this.draftFor(this.mode() === "day" || !days.includes(today) ? days[0] : today, null));
	}

	onStandardPlan(): void { void this.openStandard(); }

	private async openStandard(areaId?: string): Promise<void> {
		await openStandardPlan({ areas: this.board?.areas ?? [], people: this.people.map((p) => ({ id: p.id, name: p.displayName })), areaId });
	}

	/** Schaltflächen im Plan (Control `action`). */
	onAction(e: Event): void {
		const action = String(e.getParameter("action" as never));
		const id = String(e.getParameter("id" as never) || "");
		const crewId = String(e.getParameter("crewId" as never) || "") || null;
		const day = String(e.getParameter("day" as never) || "");
		const areaId = String(e.getParameter("areaId" as never) || "");
		const a = id ? this.find(id) : undefined;
		if (action === "standard") { void this.openStandard(areaId || undefined); return; }
		if (!this.canPlan()) return;
		switch (action) {
			case "slot": if (crewId) void this.chooseSite(crewId, day, String(e.getParameter("start" as never) || "") || null, String(e.getParameter("end" as never) || "") || null); break;
			case "pick": this.pickPerson(id); break;
			case "copyPrevious": void this.copyPreviousDay(); break;
			case "plan": void openAssignment(this.draftFor(day, crewId)); break;
			case "crewMenu": this.cellMenu(crewId, day, Number(e.getParameter("x" as never)), Number(e.getParameter("y" as never))); break;
			case "personAdd": if (a) void this.addPeople(a); break;
			case "copyDays": if (a) void this.copyToDays(a); break;
			case "remove": if (a) void this.removeAssignment(a); break;
			case "areaPerson": void this.addAreaPeople(areaId, day); break;
			default: break;
		}
	}

	/** Personen in genau einen Einsatz aufnehmen (Tagesbesetzung), rückgängig machbar. */
	private async staffAssignment(a: PlanAssignment, userIds: string[], undoable = true): Promise<void> {
		const ids = a.people.map((p) => p.id);
		const add = userIds.filter((u) => !ids.includes(u));
		const names = add.map((u) => this.people.find((p) => p.id === u)?.displayName ?? "Person");
		if (!add.length) {
			showToast("Schon eingeteilt.");
			return;
		}
		const forward: PlanOperation[] = [{ op: "move", id: a.id, staffUserIds: [...ids, ...add] }];
		const label = `${names.length === 1 ? names[0] : `${names.length} Personen`} eingeteilt: ${a.bauakteTitle}, ${short(a.day)}`;
		if (!undoable) {
			await this.send(forward);
			return;
		}
		await this.perform(label, forward, [{ op: "move", id: a.id, staffUserIds: ids }]);
	}

	/** „Person hinzufügen“ an einer Baustelle: Liste mit Suche, frei bzw. belegt sichtbar, Konflikte vor dem Speichern. */
	private async addPeople(a: PlanAssignment): Promise<void> {
		const picked = await pickPeople({
			title: "Person hinzufügen", subtitle: `${a.bauakteTitle}, ${longDay(a.day)}`, people: this.peopleOn(a.day),
			exclude: a.people.map((p) => p.id), confirmText: "Hinzufügen",
		});
		if (picked?.length) await this.staffAssignment(a, picked);
	}

	/** „Person hinzufügen“ in einem internen Bereich: mit der Tagesarbeitszeit der Firma. */
	private async addAreaPeople(areaId: string, day: string): Promise<void> {
		const area = this.board?.areas?.find((x) => x.id === areaId);
		const present = this.entriesOfArea(areaId, day).flatMap((i) => i.people.map((p) => p.id));
		const w = this.workdayTime();
		const picked = await pickPeople({
			title: "Person hinzufügen", subtitle: `${area ? `${area.code} ${area.name}` : "Bereich"}, ${longDay(day)}, ${hhmm(w.start)} bis ${hhmm(w.end)} Uhr`,
			people: this.peopleOn(day), exclude: present, confirmText: "Einplanen",
		});
		if (picked?.length) await this.planArea(areaId, picked, [day], w);
	}

	private entriesOfArea(areaId: string, day: string): InternalEntry[] {
		return (this.board?.internal ?? []).filter((i) => i.areaId === areaId && i.day === day);
	}

	private async removeAssignment(a: PlanAssignment): Promise<void> {
		this.selected = this.selected.filter((id) => id !== a.id);
		await this.perform(`„${a.bauakteTitle}“ am ${short(a.day)} entfernt`, [{ op: "delete", id: a.id }],
			[{ op: "upsert", id: a.id, assignment: toSave(a), sequence: a.sequence ?? 0 }], [], [a]);
	}

	/** Konflikte der Personen eines Einsatzes an anderen Tagen (abwesend, schon eingeteilt) als Sätze. */
	private conflictsOn(range: PlanningRange | null, people: { id: string; name: string }[], days: string[], same?: (x: { day: string; bauakteId: string; crewId: string | null }) => boolean): string[] {
		const out: string[] = [];
		for (const d of days) {
			if (same && (range?.assignments ?? []).some((x) => x.day === d && same({ day: x.day, bauakteId: x.bauakteId, crewId: x.crewId ?? null }))) {
				out.push(`${short(d)}: Baustelle ist dort schon geplant und wird übersprungen.`);
				continue;
			}
			const status = staffStatus(d, range);
			for (const p of people) {
				const text = status.get(p.id);
				if (text) out.push(`${p.name} am ${short(d)}: ${text}`);
			}
		}
		return out;
	}

	/** „Weitere Tage“: Baustelle samt Personen auf gewählte Tage dieser (und der nächsten) Woche kopieren. */
	private async copyToDays(a: PlanAssignment): Promise<void> {
		const monday = mondayOf(a.day);
		const range = await get<PlanningRange>("planning/range", { from: monday, to: addDays(monday, 13) }).catch(() => null);
		const same = (x: { bauakteId: string; crewId: string | null }) => x.bauakteId === a.bauakteId && x.crewId === (a.crewId ?? null);
		const days = await pickDays({
			title: "Auf weitere Tage kopieren",
			subtitle: `${a.bauakteTitle}, ${a.crewName ?? "ohne Kolonne"}, ${a.people.length ? a.people.map((p) => p.name).join(", ") : "noch ohne Personen"}`,
			day: a.day, check: (list) => this.conflictsOn(range, a.people, list, same), confirmText: "Kopieren",
		});
		if (!days?.length) return;
		const targets = days.filter((d) => !(range?.assignments ?? []).some((x) => x.day === d && same({ bauakteId: x.bauakteId, crewId: x.crewId ?? null })));
		if (!targets.length) {
			showToast("An diesen Tagen ist die Baustelle bereits geplant.");
			return;
		}
		const copies = targets.map((d) => this.copyOp(a, d, a.crewId ?? null));
		await this.perform(`„${a.bauakteTitle}“ auf ${targets.length} ${targets.length === 1 ? "weiteren Tag" : "weitere Tage"} kopiert`, copies.map((c) => c.op),
			copies.map((c) => ({ op: "delete", id: c.op.id }) as PlanOperation), copies.map((c) => c.view));
	}

	/** „Vortag übernehmen“: alle Einsätze des vorherigen Arbeitstages samt Personen auf den gewählten Tag kopieren. */
	onCopyPreviousDay(): void { void this.copyPreviousDay(); }

	private async copyPreviousDay(): Promise<void> {
		if (!this.canPlan()) return;
		const target = this.mode() === "day" ? this.days()[0] : this.anchor();
		let source = addDays(target, -1);
		while (isWeekend(source)) source = addDays(source, -1);
		let board: CockpitBoard;
		try {
			board = await get<CockpitBoard>("planning/cockpit", { from: source, to: target });
		} catch (error) {
			this.showError(error);
			return;
		}
		const jobs = board.assignments.filter((a) => a.day === source
			&& !board.assignments.some((x) => x.day === target && x.bauakteId === a.bauakteId && (x.crewId ?? null) === (a.crewId ?? null)));
		if (!jobs.length) {
			showToast(`Am ${longDay(source)} gibt es nichts, was am ${longDay(target)} noch fehlt.`);
			return;
		}
		const people = [...new Map(jobs.flatMap((a) => a.people).map((p) => [p.id, p])).values()];
		const status = people.map((p) => ({ p, s: personDay(p, target, board.absences ?? [], board.assignments, (x) => this.absenceText(x), board.internal ?? []) }))
			.filter((x) => x.s.state !== "free");
		const text = `${jobs.length} ${jobs.length === 1 ? "Einsatz" : "Einsätze"} vom ${longDay(source)} samt Personen auf ${longDay(target)} übernehmen?`
			+ (status.length ? `\n\nBitte prüfen:\n${status.map((x) => `${x.p.name}: ${x.s.text}`).join("\n")}` : "");
		const ok = await new Promise<boolean>((resolve) => MessageBox.confirm(text, {
			title: "Vortag übernehmen", actions: ["Übernehmen", MessageBox.Action.CANCEL], emphasizedAction: "Übernehmen",
			onClose: (action: string) => resolve(action === "Übernehmen"),
		}));
		if (!ok) return;
		const copies = jobs.map((a) => this.copyOp(a, target, a.crewId ?? null));
		await this.perform(`${copies.length} ${copies.length === 1 ? "Einsatz" : "Einsätze"} vom ${short(source)} auf ${short(target)} übernommen`, copies.map((c) => c.op),
			copies.map((c) => ({ op: "delete", id: c.op.id }) as PlanOperation), copies.map((c) => c.view));
	}

	/** Eintrag aus dem Standard-Arbeitsplan entplanen: nur dieser Tag (Ausnahme) oder Regel ab diesem Tag beenden. */
	private async unplanStandard(entry: InternalEntry, name: string, then?: () => Promise<void>): Promise<void> {
		const rule = entry.standardRuleId;
		if (!rule) return;
		const scope = then ? "day" : await new Promise<"day" | "end" | null>((resolve) => {
			MessageBox.show(`${name} ist laut Dauereinsatz am ${longDay(entry.day)} in ${entry.areaCode} eingeplant. Nur diesen Tag austragen oder den Dauereinsatz ab diesem Tag beenden?`, {
				title: "Dauereinsatz", icon: MessageBox.Icon.QUESTION, actions: ["Nur dieser Tag", "Dauerhaft beenden", MessageBox.Action.CANCEL], emphasizedAction: "Nur dieser Tag",
				onClose: (action: string) => resolve(action === "Nur dieser Tag" ? "day" : action === "Dauerhaft beenden" ? "end" : null),
			});
		});
		if (!scope) return;
		if (scope === "day") {
			await this.runAction(`${name} entplant: ${entry.areaCode}, ${short(entry.day)} (nur dieser Tag)`,
				async () => { await post(`planning/standard/${rule}/skip`, { day: entry.day }); if (then) await then(); return true; },
				async () => { await del(`planning/standard/${rule}/skip/${entry.day}`); return true; });
			return;
		}
		let before: StandardRule | undefined;
		try {
			before = (await get<StandardRule[]>("planning/standard", { userId: entry.people[0]?.id ?? null, all: true })).find((r) => r.id === rule);
		} catch (error) {
			this.showError(error);
			return;
		}
		if (!before) return;
		const saved = before;
		await this.runAction(`Dauereinsatz beendet: ${name}, ${entry.areaCode} ab ${short(entry.day)}`,
			async () => { await post(`planning/standard/${rule}/end`, { day: entry.day }); return true; },
			async () => { await put(`planning/standard/${rule}`, toSaveRule(saved)); return true; });
	}

	// ---- Tastatur ------------------------------------------------------------------------------------------------------

	private onKey(e: KeyboardEvent): void {
		const dom = this.v().getDomRef() as HTMLElement | null;
		if (!dom?.isConnected || !dom.offsetParent || editable(e.target) || [...document.querySelectorAll<HTMLElement>(".sapMDialog")].some((d) => d.offsetParent)) return;
		const ctrl = e.ctrlKey || e.metaKey;
		const key = e.key.toLowerCase();
		if (ctrl && key === "z" && !e.shiftKey) { e.preventDefault(); void this.onUndo(); return; }
		if (ctrl && (key === "y" || (key === "z" && e.shiftKey))) { e.preventDefault(); void this.onRedo(); return; }
		if (!ctrl && !e.altKey) {
			if (e.key === "?") { e.preventDefault(); this.onKeys(); return; }
			if (key === "t") { e.preventDefault(); this.onToday(); return; }
			if (key === "w") { e.preventDefault(); this.onWeekend(); return; }
			if (e.key === "PageUp") { e.preventDefault(); this.onPrev(); return; }
			if (e.key === "PageDown") { e.preventDefault(); this.onNext(); return; }
		}
		if (e.key === "Escape" && this.picked()) { e.preventDefault(); this.pick(null); return; }
		if (!this.selected.length) return;
		if (e.key === "Delete") { e.preventDefault(); void this.onDeleteSelected(); }
		else if (e.key === "Escape") { this.onClearSelection(); }
		else if (e.altKey && e.key === "ArrowRight") { e.preventDefault(); void this.shiftSelected(1); }
		else if (e.altKey && e.key === "ArrowLeft") { e.preventDefault(); void this.shiftSelected(-1); }
		else if (!ctrl && key === "n" && this.selected.length === 1) { e.preventDefault(); this.onNextFree(); }
	}

	// ---- Konflikte ----------------------------------------------------------------------------------------------------

	onCellInfo(e: Event): void {
		const crewId = String(e.getParameter("crewId" as never) || "");
		const day = String(e.getParameter("day" as never));
		const crew = this.board?.crews.find((c) => c.id === crewId);
		const cell = crew?.cells.find((c) => c.day === day);
		MessageBox.warning(cell?.warnings.join("\n") || "Keine Konflikte.", { title: `${crew?.name ?? "Ohne Kolonne"}, ${longDay(day)}` });
	}

	onConflicts(): void {
		const board = this.board;
		if (!board) return;
		const list = new List({ noDataText: "Keine Konflikte im Zeitraum." });
		for (const crew of board.crews) {
			for (const cell of crew.cells) {
				if (!cell.assignmentIds.length || !cell.warnings.length) continue;
				for (const w of cell.warnings) {
					list.addItem(new StandardListItem({
						title: w, description: `${crew.name}, ${longDay(cell.day)}`, icon: "sap-icon://alert", wrapping: true, type: "Active",
						press: () => { dialog.close(); this.go({ ansicht: "day", datum: cell.day }); },
					}));
				}
			}
		}
		for (const a of board.assignments.filter((x) => !x.crewId && x.warnings.length)) {
			for (const w of a.warnings) list.addItem(new StandardListItem({ title: w, description: `Ohne Kolonne, ${a.bauakteTitle}, ${longDay(a.day)}`, icon: "sap-icon://alert", wrapping: true }));
		}
		const dialog = new Dialog({
			title: "Konflikte im Zeitraum", contentWidth: "36rem", contentHeight: "28rem", content: [list],
			endButton: new Button({ text: "Schließen", press: () => dialog.close() }), afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}

	// ---- Tagesbesetzung -------------------------------------------------------------------------------------------------

	private async openRoster(crewId: string, day: string): Promise<void> {
		const crew = this.board?.crews.find((c) => c.id === crewId);
		const cell = crew?.cells.find((c) => c.day === day);
		if (!crew || !cell) return;
		// Status jeder Person an dem Tag: frei, woanders eingeteilt oder abwesend (Urlaub, Schule …).
		const status = new Map(this.peopleOn(day).map((p) => [p.id, p]));
		const members = new MultiComboBox({
			width: "100%", selectedKeys: cell.members.map((m) => m.id), showSecondaryValues: true,
			items: this.people.map((p) => {
				const st = status.get(p.id);
				const own = cell.members.some((m) => m.id === p.id);
				return new ListItem({ key: p.id, text: p.displayName, additionalText: own && st?.state === "busy" ? "eingeteilt" : st?.text ?? "" });
			}),
		});
		const previous = (() => {
			let d = addDays(day, -1);
			while (isWeekend(d)) d = addDays(d, -1);
			return d;
		})();
		const prevMembers = crew.cells.find((c) => c.day === previous)?.members.map((m) => m.id);
		const vehicles = new MultiComboBox({
			width: "100%", selectedKeys: cell.vehicles.map((v) => v.id),
			items: this.resources.map((r) => new Item({ key: r.id, text: `${r.name}${r.identifier ? ` (${r.identifier})` : ""}` })),
		});
		const note = new TextArea({ width: "100%", rows: 2, value: cell.rosterNote ?? "", maxLength: 500, placeholder: "z. B. Max fährt heute Sprinter 2" });
		const save = async (reset: boolean) => {
			try {
				if (reset) await del(`planning/crews/${crewId}/days/${day}/roster`);
				else await put(`planning/crews/${crewId}/days/${day}/roster`, { memberUserIds: members.getSelectedKeys(), resourceIds: vehicles.getSelectedKeys(), note: note.getValue() });
				dialog.close();
				const absent = members.getSelectedKeys().map((k) => status.get(k)).filter((p) => p?.state === "absent");
				showToast(reset ? "Vorbesetzung des Tages verworfen." : `Tagesbesetzung ${crew.name} am ${short(day)} gespeichert${absent.length
					? `. Hinweis: ${absent.map((p) => `${p!.name} ${p!.text}`).join(", ")}` : ""}.`);
				void this.load(false);
			} catch (error) {
				this.showError(error);
			}
		};
		const dialog = new Dialog({
			title: `Tagesbesetzung ${crew.name}, ${longDay(day)}`, contentWidth: "30rem",
			content: [new VBox({
				items: [
					new Text({ text: "Personen sind nicht fest der Kolonne zugeordnet. Die Tagesbesetzung gilt für alle Einsätze der Kolonne an diesem Tag; "
						+ "ohne Einsatz wird sie für spätere Einsätze vorgemerkt. Konflikte und „Wer fährt wohin“ richten sich danach." }).addStyleClass("eoMuted sapUiSmallMarginBottom"),
					new Label({ text: "Eingeteilte Personen", labelFor: members }), members,
					new HBox({ wrap: "Wrap", items: [
						new Button({ text: "Stammbesetzung übernehmen", type: "Transparent", icon: "sap-icon://group", enabled: crew.members.length > 0,
							tooltip: crew.members.length ? crew.members.map((p) => p.name).join(", ") : "Keine Stammbesetzung hinterlegt",
							press: () => members.setSelectedKeys(crew.members.map((p) => p.id)) }),
						new Button({ text: "Vom Vortag übernehmen", type: "Transparent", icon: "sap-icon://past", enabled: !!prevMembers?.length,
							tooltip: prevMembers?.length ? `Besetzung vom ${short(previous)}` : "Vortag nicht im angezeigten Zeitraum oder ohne Besetzung",
							press: () => members.setSelectedKeys(prevMembers ?? []) }),
					] }),
					new Label({ text: "Fahrzeuge und Geräte", labelFor: vehicles }).addStyleClass("sapUiSmallMarginTop"), vehicles,
					new Label({ text: "Notiz", labelFor: note }).addStyleClass("sapUiSmallMarginTop"), note,
				],
			}).addStyleClass("sapUiSmallMargin")],
			buttons: [
				new Button({ text: "Speichern", type: "Emphasized", press: () => void save(false) }),
				...(cell.rosterNote !== null || (cell.assignmentIds.length === 0 && cell.members.length > 0)
					? [new Button({ text: "Vorbesetzung verwerfen", press: () => void save(true) })] : []),
				new Button({ text: "Abbrechen", press: () => dialog.close() }),
			],
			afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}

	// ---- Karte und Fahrtreihenfolge ---------------------------------------------------------------------------------------

	onMap(): void {
		const days = this.days();
		const today = isoDay(new Date());
		void this.openMap(this.mode() === "day" ? days[0] : days.includes(today) ? today : days[0]);
	}

	private async openMap(day: string): Promise<void> {
		let plan: DayPlan;
		// Lager als Ausgangspunkt der Kolonnen (Quadrat), sofern sein Standort bekannt ist.
		const warehouse = warehouseMarker(await loadWarehouse());
		try {
			plan = await get<DayPlan>(`planning/day/${day}`);
		} catch (error) {
			this.showError(error);
			return;
		}
		const map = new LeafletMap({ height: "30rem", width: "100%", zoom: 11, markers: [] } as unknown as ConstructorParameters<typeof LeafletMap>[0]);
		const side = new VBox({ width: "20rem" }).addStyleClass("eoCkMapSide");
		const canPlan = this.canPlan();
		const fill = (p: DayPlan) => {
			const markers = [...p.crews.flatMap((c) => c.stops.map((s) => ({ c, s }))), ...p.withoutCrew.map((s) => ({ c: null, s }))]
				.filter(({ s }) => s.latitude !== null && s.longitude !== null)
				.map(({ c, s }) => ({
					id: s.assignmentId, latitude: s.latitude!, longitude: s.longitude!, color: c?.color ?? "#64748B",
					label: `${c ? `${c.name} ${s.order}` : ""}: ${s.title}`,
					popup: [{ text: s.title, href: `/bauakten/${s.bauakteId}`, strong: true }, { text: `${c?.name ?? "Ohne Kolonne"}, ${s.order}. Station${s.startTime ? `, ${hhmm(s.startTime)}` : ""}` },
						{ text: s.address ?? "" }],
				}));
			map.setProperty("markers", [...warehouse, ...markers]);
			side.destroyItems();
			for (const c of p.crews.filter((x) => x.stops.length)) {
				side.addItem(new Title({ text: `${c.name}${c.vehicles.length ? `, ${c.vehicles.map((v) => v.name).join(", ")}` : ""}`, level: "H3", wrapping: true }).addStyleClass("sapUiSmallMarginTop"));
				const list = new List({ showSeparators: "Inner" });
				c.stops.forEach((s, i) => {
					const move = async (dir: number) => {
						const ids = c.stops.map((x) => x.assignmentId);
						[ids[i], ids[i + dir]] = [ids[i + dir], ids[i]];
						try {
							fill(await put<DayPlan>(`planning/crews/${c.id}/days/${day}/order`, { assignmentIds: ids }));
							void this.load(false);
						} catch (error) { this.showError(error); }
					};
					list.addItem(new CustomListItem({
						content: [new HBox({
							alignItems: "Center", justifyContent: "SpaceBetween",
							items: [
								new VBox({ items: [
									new Text({ text: `${s.order}. ${s.title}`, wrapping: true }).addStyleClass("eoStrong"),
									new Text({ text: [s.startTime ? `${hhmm(s.startTime)} Uhr` : "ganztags", s.address].filter(Boolean).join(", "), wrapping: true }).addStyleClass("eoMuted"),
									...(s.latitude === null ? [new ObjectStatus({ text: "ohne Standort", state: "Warning" })] : []),
								] }),
								new HBox({ visible: canPlan, items: [
									new Button({ icon: "sap-icon://navigation-up-arrow", type: "Transparent", tooltip: "Früher anfahren", enabled: i > 0, press: () => void move(-1) }),
									new Button({ icon: "sap-icon://navigation-down-arrow", type: "Transparent", tooltip: "Später anfahren", enabled: i < c.stops.length - 1, press: () => void move(1) }),
								] }),
							],
						}).addStyleClass("sapUiTinyMargin")],
					}));
				});
				side.addItem(list);
			}
			if (!p.crews.some((c) => c.stops.length) && !p.withoutCrew.length) side.addItem(new Text({ text: "An diesem Tag ist nichts geplant." }).addStyleClass("sapUiSmallMargin"));
		};
		fill(plan);
		const dialog = new Dialog({
			title: `Einsätze ${longDay(day)}, Karte und Fahrtreihenfolge`, contentWidth: "64rem", resizable: true, draggable: true,
			content: [new HBox({ items: [new VBox({ items: [map], width: "100%" }).addStyleClass("eoGrow"), side] }).addStyleClass("eoCkMapLayout")],
			buttons: [
				new Button({ text: "Schließen", press: () => dialog.close() }),
			],
			afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}

	// ---- Freigabe -----------------------------------------------------------------------------------------------------

	onRelease(): void {
		const board = this.board;
		if (!board) return;
		const today = isoDay(new Date());
		const days = board.days.map((d) => d.day);
		const visible = days.filter((d) => d >= today);
		const options = [
			{ key: "visible", text: visible.length ? `Sichtbarer Zeitraum ab heute (${short(visible[0])} bis ${short(visible[visible.length - 1])})` : "Sichtbarer Zeitraum", from: visible[0] ?? days[0], to: days[days.length - 1] },
			{ key: "today", text: `Heute (${short(today)})`, from: today, to: today },
			{ key: "tomorrow", text: `Morgen (${short(addDays(today, 1))})`, from: addDays(today, 1), to: addDays(today, 1) },
			{ key: "week", text: `Nächste Woche (KW ${isoWeek(addDays(mondayOf(today), 7))})`, from: addDays(mondayOf(today), 7), to: addDays(mondayOf(today), 13) },
		];
		const range = new Select({ width: "100%", items: options.map((o) => new Item({ key: o.key, text: o.text })) });
		const note = new TextArea({ width: "100%", rows: 2, maxLength: 500, placeholder: "Hinweis an die Kolonnen (optional), z. B. „Treffpunkt 6:30 Uhr am Lager“" });
		const changes = board.days.filter((d) => d.release?.changedCount).map((d) => `${short(d.day)}: ${d.release!.changedCount} ${d.release!.changedCount === 1 ? "Änderung" : "Änderungen"}`
			+ (d.release!.removed.length ? ` (entfernt: ${d.release!.removed.map((r) => r.title).join(", ")})` : ""));
		const dialog = new Dialog({
			title: "Plan freigeben", contentWidth: "32rem",
			content: [new VBox({
				items: [
					new Text({ text: "Freigegebene Tage sehen die Mitarbeiter in der App unter „Wer fährt wohin“ als verbindlich. Spätere Änderungen werden markiert, bis Sie erneut freigeben." }).addStyleClass("sapUiSmallMarginBottom"),
					new Label({ text: "Zeitraum", labelFor: range }), range,
					new Label({ text: "Hinweis", labelFor: note }).addStyleClass("sapUiSmallMarginTop"), note,
					...(changes.length ? [new Label({ text: "Änderungen seit der letzten Freigabe" }).addStyleClass("sapUiSmallMarginTop"), new Text({ text: changes.join("\n") })] : []),
				],
			}).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({
				text: "Freigeben", type: "Emphasized", press: async () => {
					const o = options.find((x) => x.key === range.getSelectedKey()) ?? options[0];
					try {
						const result = await post<PlanReleaseInfo[]>("planning/releases", { from: o.from, to: o.to, note: note.getValue() || null });
						dialog.close();
						showToast(`Plan freigegeben: ${result.length} ${result.length === 1 ? "Tag" : "Tage"}.`);
						void this.load(false);
					} catch (error) { this.showError(error); }
				},
			}),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}

	// ---- Druck ------------------------------------------------------------------------------------------------------------

	/** PDF erst abrufen, wenn alle Änderungen gespeichert sind. */
	private async print(url: string): Promise<void> {
		try {
			await this.saving;
			await download(url);
		} catch (error) {
			this.showError(error);
		}
	}

	private pdfDay(): string {
		const days = this.days();
		const today = isoDay(new Date());
		return days.includes(today) ? today : days[0];
	}

	/** Plantafel der Woche (Kolonnen bzw. Mitarbeiter als Zeilen, A4 oder A3 quer); Samstag und Sonntag erscheinen, sobald dort etwas geplant ist. */
	private pdfWeek(rows: "crews" | "people", format: "a4" | "a3"): void {
		void this.print(`/api/v1/planning/print.pdf?mode=week&from=${mondayOf(this.days()[0])}&rows=${rows}&format=${format}&weekend=${this.showWeekend()}`);
	}

	onPdfWeek(): void {
		this.pdfWeek("crews", "a4");
	}

	onPdfWeekA3(): void {
		this.pdfWeek("crews", "a3");
	}

	onPdfPeople(): void {
		this.pdfWeek("people", "a4");
	}

	/** Wochenplan als Zeitstrahl: ein Tag oder die Woche ab Montag (Samstag und Sonntag nur mit eingeblendetem Wochenende), nach Namen sortiert. */
	private pdfTimeline(week: boolean, format: "a4" | "a3"): void {
		const from = week ? mondayOf(this.days()[0]) : this.pdfDay();
		const days = week ? (this.showWeekend() ? 7 : 5) : 1;
		void this.print(`/api/v1/planning/timeline.pdf?from=${from}&days=${days}&format=${format}`);
	}

	onPdfTimelineDay(): void {
		this.pdfTimeline(false, "a4");
	}

	onPdfTimelineWeek(): void {
		this.pdfTimeline(true, "a4");
	}

	onPdfTimelineWeekA3(): void {
		this.pdfTimeline(true, "a3");
	}

	onPdfDay(): void {
		void this.print(`/api/v1/planning/print.pdf?mode=day&from=${this.pdfDay()}&rows=crews&weekend=${this.showWeekend()}`);
	}
}
