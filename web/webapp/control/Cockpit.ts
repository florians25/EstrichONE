import { trackDrag } from "../util/pointerDrag";
import Control from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type { MetadataOptions } from "sap/ui/core/Element";
import Element from "sap/ui/core/Element";
import IconPool from "sap/ui/core/IconPool";
import { assignmentKinds } from "../util/labels";
import { parseDay } from "../util/days";
import {
	freeSlot, hhmm, hours, isWeekend, minutes, ofTime, toTime, type Span, type CockpitCell, type CockpitCrew, type CockpitDay, type InternalEntry, type PersonDay, type PlanArea,
	type PlanAssignment,
} from "../util/cockpitModels";
import { shortPersonName } from "../util/personName";

export type CockpitMode = "week" | "twoWeeks" | "month" | "day";

export interface CockpitRender {
	mode: CockpitMode;
	days: CockpitDay[];
	today: string;
	crews: CockpitCrew[];
	/** Zeile „Ohne Kolonne“ (Einsätze einzelner Mitarbeiter). */
	noCrewLane: boolean;
	assignments: PlanAssignment[];
	selected: string[];
	/** Durch Suche/Filter ausgeblendete (abgeschwächte) Einsätze. */
	dimmed: string[];
	canPlan: boolean;
	/** Zeitachse der Tagesansicht (Stunden). */
	hours: [number, number];
	/** Kompakte Karten (eine Zeile) in Woche und 2 Wochen. */
	compact?: boolean;
	/** Wochenende (Sa/So) eingeblendet; sonst erscheinen nur Wochenendtage mit Einsätzen. */
	weekend?: boolean;
	/** Interne Bereiche (z. B. VERW) als Zeilen unter den Kolonnen. */
	areas?: PlanArea[];
	/** Einplanungen auf interne Bereiche. */
	internal?: InternalEntry[];
	/** Tagesansicht: Zeitachse (Standard) oder große Karten. */
	dayStyle?: "board" | "timeline";
	/** Personen des Tages mit Status (nicht eingeteilt, abwesend). */
	people?: PersonDay[];
	/** Tagesarbeitszeit der Firma in Minuten seit Mitternacht. */
	work: Span;
	/** Tagesansicht: Tage der Woche zum Umschalten (und als Ablageziel für Einsätze). */
	week?: string[];
	/** Aufgenommene Baustelle oder Person: der nächste Klick in den Plan legt sie dort ab. */
	picked?: CockpitPayload | null;
}

export interface MenuItem { text: string; icon?: string; action?: () => void; danger?: boolean; disabled?: boolean; children?: MenuItem[] }

/** Nutzlast beim Ziehen: Einsätze (Auswahl), ein Bauvorhaben aus dem Vorrat oder eine Person (Tagesbesetzung). */
export type CockpitPayload =
	| { kind: "assignment"; id: string; grabOffset: number }
	| { kind: "bauakte"; id: string; label: string }
	| { kind: "person"; id: string; label: string; from?: PersonOrigin };

/** Woher eine eingeteilte Person gezogen wird (Kolonne bzw. Einsatz ohne Kolonne oder interner Bereich, Tag). */
export interface PersonOrigin { crewId: string | null; day: string; entryId?: string; assignmentId?: string }

const NO_CREW = "-";
const SNAP = 15;
/** Zeitachse: Höhe eines Balkens samt Abstand zum nächsten (rem). */
const LANE = 5.5;
/** Dasselbe für die flacheren Balken der internen Bereiche. */
const AREA_LANE = 4.125;
/** Ablageziele: Personen auch auf einen einzelnen Einsatz, Einsätze auch auf einen anderen Tag der Woche. */
const targetsOf = (payload: CockpitPayload) => (payload.kind === "person" ? "[data-drop], [data-staff]" : payload.kind === "assignment" ? "[data-drop], [data-daytab]" : "[data-drop]:not([data-area])");
const safeColor = (c: string | null | undefined) => (c && /^#[0-9a-fA-F]{3,8}$/.test(c) ? c : "");
const weekday = (d: string) => parseDay(d).toLocaleDateString("de-DE", { weekday: "short" }).replace(".", "");
const monthShort = (d: string) => parseDay(d).toLocaleDateString("de-DE", { month: "short" }).replace(".", "");
const longDay = (d: string) => parseDay(d).toLocaleDateString("de-DE", { weekday: "long", day: "2-digit", month: "long" });
const shortLabel = (d: string) => parseDay(d).toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit" });

function el<K extends keyof HTMLElementTagNameMap>(tag: K, cls?: string, text?: string): HTMLElementTagNameMap[K] {
	const e = document.createElement(tag);
	if (cls) e.className = cls;
	if (text !== undefined) e.textContent = text;
	return e;
}

export function icon(name: string, cls = "eoCkIcon"): HTMLElement {
	const span = el("span", cls);
	const info = IconPool.getIconInfo(name.startsWith("sap-icon://") ? name : `sap-icon://${name}`);
	if (info && typeof info === "object" && "content" in info) {
		span.textContent = String(info.content);
		span.style.fontFamily = `"${String(info.fontFamily)}"`;
	}
	span.setAttribute("aria-hidden", "true");
	return span;
}

const controlOf = (node: HTMLElement): Cockpit | undefined => {
	const host = node.closest<HTMLElement>(".eoCk");
	return host ? (Element.getElementById(host.id) as Cockpit | undefined) : undefined;
};

/**
 * Ziehen starten (Karten im Raster, Bauvorhaben im Vorrat); abgelegt wird auf Zellen mit data-drop.
 * Der Geist zeigt Ziel und Art (Verschieben, Kopieren mit Strg, Einplanen) sowie die Anzahl bei Mehrfachauswahl;
 * in der Zeitachse markiert ein Schatten die künftige Lage.
 */
export function startCockpitDrag(event: PointerEvent, source: HTMLElement, payload: CockpitPayload, count = 1): void {
	let last: Cockpit | undefined;
	trackDrag(event, source, {
		target: targetsOf(payload), overClass: "eoCkOver", draggingClass: "eoCkDragging",
		onStart: (ghost) => {
			ghost.classList.add("eoCkGhost");
			// Schmale Karten (2 Wochen, Monat) im Geist lesbar breit zeigen.
			ghost.style.width = `${Math.max(parseFloat(ghost.style.width) || 0, 232)}px`;
			ghost.classList.remove("eoCkCompact", "eoCkSelected", "eoCkDim");
			for (const g of ghost.querySelectorAll(".eoCkGrip, .eoCkBlActions, .eoCkTeam")) g.remove();
			if (count > 1) ghost.append(el("span", "eoCkGhostCount", String(count)));
			ghost.append(el("div", "eoCkGhostHint", payload.kind === "person"
				? payload.from ? "Auf einen Einsatz ziehen oder zu den freien Personen, um zu entplanen" : "Auf einen Einsatz oder eine Kolonne ziehen"
				: "In den Plan ziehen"));
			document.body.classList.add("eoCkDragActive");
		},
		onOver: (target, e, ghost) => {
			const copy = payload.kind === "assignment" && (e.ctrlKey || e.metaKey || e.altKey);
			ghost.classList.toggle("eoCkGhostCopy", copy);
			ghost.classList.toggle("eoCkGhostAway", !target);
			const control = target ? controlOf(target) ?? (target.dataset.unplan ? controlOf(source) : undefined) : undefined;
			if (last && last !== control) last.clearPreview();
			last = control;
			const hint = ghost.querySelector<HTMLElement>(".eoCkGhostHint");
			if (!hint) return;
			if (!target || !control) {
				hint.textContent = "Loslassen bricht ab";
				return;
			}
			if (target.dataset.unplan) {
				hint.textContent = "Loslassen: entplanen";
				return;
			}
			const time = payload.kind === "person" ? "" : control.preview(payload, target, e);
			const verb = payload.kind === "bauakte" ? "Einplanen" : payload.kind === "person" ? (payload.from ? "Umsetzen" : "Einteilen") : copy ? "Kopieren" : "Verschieben";
			hint.textContent = `${verb}: ${target.dataset.dropLabel ?? ""}${time ? `, ${time}` : ""}`;
		},
		onEnd: () => {
			last?.clearPreview();
			document.body.classList.remove("eoCkDragActive");
		},
		onDrop: (cell, e) => (controlOf(cell) ?? (cell.dataset.unplan ? controlOf(source) : undefined))?.handleDrop(payload, cell, e),
	});
}

/**
 * Disponenten-Cockpit: Planungsraster Kolonnen × Tage (Woche, 2 Wochen, Monat) bzw. Zeitachse eines Tages.
 * Ziehen (Strg = kopieren), Mehrfachauswahl, Kante ziehen (mehrtägig bzw. Dauer), Kontextmenü, Kapazität und Konflikte je Zelle.
 * Gerendert per DOM-API (CSP-konform); Scrollposition bleibt beim Neuzeichnen erhalten.
 * @namespace estrichone.control
 */
export default class Cockpit extends Control {
	static readonly metadata: MetadataOptions = {
		properties: { data: { type: "object" } },
		events: {
			drop: { parameters: { payload: { type: "object" }, crewId: { type: "string" }, day: { type: "string" }, copy: { type: "boolean" }, start: { type: "string" }, end: { type: "string" },
				areaId: { type: "string" }, assignmentId: { type: "string" } } },
			/** Person aus Kolonne, Einsatz oder internem Bereich an einem Tag herausnehmen (x am Namen, Entf, Kontextmenü, Ziehen auf „Verfügbar“). */
			unplan: { parameters: { userId: { type: "string" }, origin: { type: "object" } } },
			/** Personen auf einen internen Bereich planen (Dialog). */
			areaAdd: { parameters: { areaId: { type: "string" }, day: { type: "string" } } },
			/** Einplanung auf einen internen Bereich bearbeiten. */
			areaOpen: { parameters: { entryId: { type: "string" } } },
			open: { parameters: { id: { type: "string" } } },
			select: { parameters: { id: { type: "string" }, toggle: { type: "boolean" } } },
			menu: { parameters: { assignmentId: { type: "string" }, crewId: { type: "string" }, day: { type: "string" }, x: { type: "int" }, y: { type: "int" } } },
			extend: { parameters: { id: { type: "string" }, day: { type: "string" } } },
			retime: { parameters: { id: { type: "string" }, start: { type: "string" }, end: { type: "string" } } },
			dayPress: { parameters: { day: { type: "string" } } },
			add: { parameters: { crewId: { type: "string" }, day: { type: "string" } } },
			cellInfo: { parameters: { crewId: { type: "string" }, day: { type: "string" } } },
			/**
			 * Schaltflächen der Tafel und der Karten (statt nur Ziehen, Rechtsklick oder Tastatur): personAdd, edit, copyDays, remove, roster,
			 * crewMenu, areaPerson, plan, slot (freier Platz der Zeitachse), copyPrevious, pick und pickCancel.
			 */
			action: { parameters: { action: { type: "string" }, id: { type: "string" }, crewId: { type: "string" }, day: { type: "string" },
				areaId: { type: "string" }, x: { type: "int" }, y: { type: "int" }, start: { type: "string" }, end: { type: "string" } } },
		},
	};

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, control: Cockpit): void {
			rm.openStart("div", control);
			rm.class("eoCk");
			rm.openEnd();
			rm.close("div");
		},
	};

	private scroll: HTMLElement | null = null;
	private scrolledFor = "";

	/** Daten setzen ohne Neurendern durch UI5 (sonst ginge die Scrollposition verloren); gezeichnet wird per DOM. */
	setData(value: CockpitRender | null): this {
		this.setProperty("data", value, true);
		this.draw();
		return this;
	}

	private dataValue(): CockpitRender | null { return this.getProperty("data") as CockpitRender | null; }

	onAfterRendering(): void {
		const host = this.getDomRef() as HTMLElement | null;
		if (!host) return;
		if (!this.scroll || !host.contains(this.scroll)) {
			this.scroll = el("div", "eoCkScroll");
			this.listen(this.scroll);
			host.replaceChildren(this.scroll);
		}
		this.draw();
	}

	/** Neu zeichnen ohne UI5-Rerendering (Scrollposition bleibt). */
	draw(): void {
		const data = this.dataValue();
		if (!this.scroll || !data) return;
		const { scrollLeft, scrollTop } = this.scroll;
		const active = document.activeElement as HTMLElement | null;
		const focused = active?.dataset?.id;
		// Eingeteilte Person: Eine Person steht an mehreren Tagen, daher zählt die Stelle unter ihren Einträgen.
		const person = active?.classList.contains("eoCkChip") && this.scroll.contains(active) ? active.dataset.person : undefined;
		const chips = () => [...this.scroll!.querySelectorAll<HTMLElement>(`.eoCkChip[data-person="${CSS.escape(person ?? "")}"]`)];
		const before = person ? chips() : [];
		this.scroll.classList.toggle("eoCkPicking", !!data.picked);
		this.scroll.classList.toggle("eoCkPickingSite", data.picked?.kind === "bauakte");
		if (data.mode === "day") this.scroll.replaceChildren(this.dayTabs(data), data.dayStyle === "board" ? this.board(data) : this.timeline(data));
		else this.scroll.replaceChildren(this.grid(data));
		const key = `${data.mode}|${data.days[0]?.day}`;
		if (key !== this.scrolledFor) {
			// Neuer Zeitraum: an den Anfang bzw. zu heute (Monat, 2 Wochen) bzw. zur aktuellen Uhrzeit (Tag) scrollen.
			this.scrolledFor = key;
			const box = this.scroll;
			box.scrollLeft = 0;
			box.scrollTop = 0;
			requestAnimationFrame(() => {
				const today = box.querySelector<HTMLElement>(".eoCkDayHead.eoCkToday");
				const lane = box.querySelector<HTMLElement>(".eoCkCorner");
				if (today && lane && today.offsetLeft + today.offsetWidth > box.clientWidth) box.scrollLeft = Math.max(0, today.offsetLeft - lane.offsetWidth - 8);
				// Zeitachse auf schmalen Bildschirmen: ab Arbeitsbeginn bzw. eine Stunde vor jetzt.
				const scale = box.querySelector<HTMLElement>(".eoCkScale");
				if (data.mode === "day" && scale && box.scrollWidth > box.clientWidth) {
					const hoursEls = scale.querySelectorAll<HTMLElement>(".eoCkHour");
					const now = new Date().getHours() - 1;
					const target = data.days[0]?.day === data.today && now > data.work.start / 60 ? now : Math.floor(data.work.start / 60);
					const h = hoursEls[Math.max(0, target - data.hours[0])];
					if (h) box.scrollLeft = Math.max(0, h.offsetLeft - 8);
				}
			});
		} else {
			this.scroll.scrollLeft = scrollLeft;
			this.scroll.scrollTop = scrollTop;
		}
		if (focused) this.scroll.querySelector<HTMLElement>(`[data-id="${CSS.escape(focused)}"]`)?.focus({ preventScroll: true });
		// Nur bei unveränderter Anzahl: Nach dem Entplanen darf der Cursor nicht auf einem anderen Tag landen (erneutes Entf).
		if (person && active && chips().length === before.length) chips()[before.indexOf(active)]?.focus({ preventScroll: true });
	}

	/** Auswahl ohne Neuzeichnen markieren. */
	markSelection(ids: string[]): void {
		const set = new Set(ids);
		for (const card of this.scroll?.querySelectorAll<HTMLElement>(".eoCkCard") ?? []) {
			const on = set.has(card.dataset.id ?? "");
			card.classList.toggle("eoCkSelected", on);
			card.setAttribute("aria-pressed", String(on));
		}
	}

	focusCard(id: string): void { this.scroll?.querySelector<HTMLElement>(`.eoCkCard[data-id="${CSS.escape(id)}"]`)?.focus(); }

	/** DOM der Karte (für die Schnellansicht). */
	cardDom(id: string): HTMLElement | null { return this.scroll?.querySelector<HTMLElement>(`.eoCkCard[data-id="${CSS.escape(id)}"]`) ?? null; }

	// ---- Raster (Woche, 2 Wochen, Monat) ------------------------------------------------------------------------------

	private inCell(data: CockpitRender, crewId: string | null, day: string): PlanAssignment[] {
		return data.assignments.filter((a) => a.day === day && (a.crewId ?? null) === crewId)
			.sort((x, y) => ((x.sequence || 999) - (y.sequence || 999)) || (x.startTime ?? "").localeCompare(y.startTime ?? "") || x.activity.localeCompare(y.activity));
	}

	private inDay(data: CockpitRender, day: string): boolean { return data.assignments.some((a) => a.day === day); }

	private compact(data: CockpitRender): boolean { return data.mode === "month" || data.compact === true; }

	private grid(data: CockpitRender): HTMLElement {
		const grid = el("div", `eoCkGrid eoCk-${data.mode}${data.compact ? " eoCkDense" : ""}`);
		grid.setAttribute("role", "grid");
		grid.setAttribute("aria-label", "Planungsraster Kolonnen und Tage");
		const [work, off] = data.mode === "month" ? ["minmax(2.75rem, 1fr)", "minmax(1.75rem, 0.5fr)"]
			: data.mode === "twoWeeks" ? ["minmax(6rem, 1fr)", "minmax(2.5rem, 0.3fr)"] : ["minmax(6.5rem, 1fr)", "minmax(3rem, 0.3fr)"];
		const lane = data.mode === "week" ? "minmax(var(--eo-ck-lane, 9rem), 13.5rem)" : "minmax(var(--eo-ck-lane, 9rem), 11.5rem)";
		grid.style.gridTemplateColumns = `${lane} ${data.days.map((d) => (d.isWorkday || this.inDay(data, d.day) ? work : off)).join(" ")}`;
		const head = el("div", "eoCkRow eoCkHead");
		head.setAttribute("role", "row");
		const corner = el("div", "eoCkLane eoCkCorner");
		corner.setAttribute("role", "columnheader");
		const count = data.crews.length;
		corner.append(el("span", "eoCkCornerTitle", `${count} ${count === 1 ? "Kolonne" : "Kolonnen"}`), el("span", "eoCkCornerSub", "Auslastung im Zeitraum"));
		head.append(corner);
		for (const d of data.days) head.append(this.dayHead(data, d));
		grid.append(head);
		for (const crew of data.crews) grid.append(this.crewRow(data, crew));
		if (data.noCrewLane) grid.append(this.crewRow(data, null));
		if ((data.areas ?? []).length) {
			const section = el("div", "eoCkSectionRow");
			section.setAttribute("role", "row");
			section.append(el("span", "eoCkSectionTitle", "Interne Bereiche"), el("span", "eoCkSectionSub", "Büro, Lager und andere Einplanungen ohne Baustelle"));
			grid.append(section);
		}
		for (const area of data.areas ?? []) grid.append(this.areaRow(data, area));
		if (!data.crews.length && !data.noCrewLane) grid.append(el("div", "eoCkEmpty", "Keine Kolonnen in dieser Auswahl. Kolonnen werden unter Büro › Kolonnen angelegt."));
		return grid;
	}

	private dayHead(data: CockpitRender, d: CockpitDay): HTMLElement {
		const isToday = d.day === data.today;
		const narrow = data.mode === "month" || (!d.isWorkday && !this.inDay(data, d.day));
		const cell = el("div", `eoCkDayHead${isToday ? " eoCkToday" : ""}${d.isWorkday ? "" : " eoCkOff"}${d.day < data.today ? " eoCkPast" : ""}${narrow ? " eoCkDayNarrow" : ""}${this.weekStart(data, d.day)}`);
		cell.setAttribute("role", "columnheader");
		const link = el("button", "eoCkDayLink");
		link.type = "button";
		link.title = `${longDay(d.day)}${isToday ? " (heute)" : ""}: als Zeitachse öffnen`;
		link.setAttribute("aria-label", `${longDay(d.day)}${isToday ? ", heute" : ""}${d.holiday ? `, ${d.holiday}` : ""}`);
		const date = el("span", "eoCkDateRow");
		date.append(el("span", "eoCkDate", String(parseDay(d.day).getDate())));
		if (!narrow) date.append(el("span", "eoCkMonth", monthShort(d.day)));
		link.append(el("span", "eoCkWd", weekday(d.day)), date);
		link.addEventListener("click", () => this.fireEvent("dayPress", { day: d.day }));
		cell.append(link);
		const status = el("div", "eoCkDayStatus");
		if (!data.weekend && isWeekend(d.day) && data.mode !== "day") {
			// Wochenende ist ausgeblendet, dieser Tag erscheint nur wegen seiner Einsätze.
			const we = narrow ? icon("sap-icon://appointment", "eoCkIcon eoCkWeekendIcon") : el("span", "eoCkWeekendTag", "Wochenende");
			we.title = "Wochenende ausgeblendet. Dieser Tag wird angezeigt, da Einsätze geplant sind (Darstellung › Wochenende anzeigen, Taste W).";
			status.append(we);
		}
		if (d.holiday) {
			const h = narrow ? icon("sap-icon://flag", "eoCkIcon eoCkHolidayIcon") : el("span", "eoCkHoliday", d.holiday);
			h.title = `Feiertag: ${d.holiday}`;
			status.append(h);
		}
		if (d.release) {
			const changed = d.release.changedCount;
			const badge = el("span", `eoCkRelease${changed ? " eoCkReleaseChanged" : ""}`);
			badge.append(icon(changed ? "sap-icon://edit" : "sap-icon://accept"));
			const tight = data.mode === "twoWeeks";
			if (!narrow && (!tight || changed)) badge.append(el("span", "eoCkReleaseText", changed ? (tight ? String(changed) : `${changed} geändert`) : "freigegeben"));
			badge.title = `Freigegeben ${new Date(d.release.releasedAt).toLocaleString("de-DE", { dateStyle: "short", timeStyle: "short" })} von ${d.release.releasedByName}`
				+ (changed ? `, seitdem ${changed} ${changed === 1 ? "Änderung" : "Änderungen"}` : "") + (d.release.note ? `\nHinweis: ${d.release.note}` : "");
			status.append(badge);
		} else if (d.isWorkday && d.day >= data.today && this.inDay(data, d.day) && data.mode === "week") {
			const draft = el("span", "eoCkRelease eoCkReleaseDraft");
			draft.append(el("span", "eoCkReleaseText", "Entwurf"));
			draft.title = "Noch nicht freigegeben (Entwurf)";
			status.append(draft);
		}
		if (status.childElementCount) cell.append(status);
		return cell;
	}

	private crewHead(crew: CockpitCrew | null, data: CockpitRender): HTMLElement {
		const lane = el("div", "eoCkLane");
		lane.setAttribute("role", "rowheader");
		const sw = el("span", "eoCkSwatch");
		if (crew && safeColor(crew.color)) sw.style.background = safeColor(crew.color);
		const text = el("div", "eoCkLaneText");
		const name = el("strong", "eoCkLaneName", crew ? crew.name : "Ohne Kolonne");
		name.title = crew?.name ?? "Einsätze einzelner Mitarbeiter";
		text.append(name);
		if (crew) {
			// Stammbesetzung ist nur ein Vorschlag; eingeteilt wird je Tag (Namen in den Einsätzen).
			name.title = `${crew.name}\n${crew.members.length ? `Stammbesetzung (Vorschlag beim Einplanen): ${crew.members.map((m) => m.name).join(", ")}` : "Ohne feste Besetzung, Personen werden je Tag eingeteilt."}`;
			if (crew.vehicles.length && data.mode !== "month") {
				const v = el("small", "eoCkLaneSub");
				v.append(icon("sap-icon://shipping-status", "eoCkIcon eoCkLaneIcon"), document.createTextNode(crew.vehicles.map((x) => x.name).join(", ")));
				v.title = crew.vehicles.map((x) => x.name).join(", ");
				text.append(v);
			}
			const planned = crew.cells.reduce((s, c) => s + this.planned(data, crew.id, c.day), 0);
			const capacity = crew.cells.reduce((s, c) => s + c.capacityMinutes, 0);
			const percent = capacity ? Math.round((planned / capacity) * 100) : planned ? 100 : 0;
			const load = el("small", `eoCkLaneSub eoCkLaneLoad ${this.loadState(percent)}`, `${hours(planned)} von ${hours(capacity)} h`);
			load.title = `Auslastung im Zeitraum: ${percent} % (${hours(planned)} von ${hours(capacity)} h verplant)`;
			if (data.mode !== "month") text.append(load);
		} else {
			text.append(el("small", "eoCkLaneSub", "Einzelne Mitarbeiter"));
		}
		lane.append(sw, text);
		return lane;
	}

	private planned(data: CockpitRender, crewId: string, day: string): number {
		return data.assignments.filter((a) => a.crewId === crewId && a.day === day).reduce((s, a) => s + minutes(a.startTime, a.endTime), 0);
	}

	private loadState(percent: number): string {
		return percent > 100 ? "eoCkLoadOver" : percent >= 85 ? "eoCkLoadHigh" : "eoCkLoadOk";
	}

	/** Wochenbeginn (Montag bzw. erster Tag nach ausgeblendetem Wochenende) in 2 Wochen und Monat: dezente Trennlinie. */
	private weekStart(data: CockpitRender, day: string): string {
		if (data.mode === "week" || data.mode === "day") return "";
		const i = data.days.findIndex((d) => d.day === day);
		return i > 0 && parseDay(day).getDay() === 1 ? " eoCkWeekStart" : "";
	}

	private crewRow(data: CockpitRender, crew: CockpitCrew | null): HTMLElement {
		const row = el("div", "eoCkRow");
		row.setAttribute("role", "row");
		row.append(this.crewHead(crew, data));
		for (const d of data.days) row.append(this.cell(data, crew, d, crew?.cells.find((c) => c.day === d.day) ?? null));
		return row;
	}

	private conflictButton(warnings: string[], crewId: string, day: string, mini = false): HTMLElement {
		const w = el("button", `eoCkWarnBtn${mini ? " eoCkWarnMini" : ""}`);
		w.type = "button";
		w.append(icon("sap-icon://alert"));
		if (!mini) w.append(el("span", "eoCkWarnCount", String(warnings.length)));
		w.title = `${warnings.length} ${warnings.length === 1 ? "Konflikt" : "Konflikte"}:\n${warnings.join("\n")}`;
		w.setAttribute("aria-label", `${warnings.length} Konflikte: ${warnings.join(" ")}`);
		w.addEventListener("click", (e) => { e.stopPropagation(); this.fireEvent("cellInfo", { crewId, day }); });
		return w;
	}

	private cell(data: CockpitRender, crew: CockpitCrew | null, d: CockpitDay, info: CockpitCell | null): HTMLElement {
		const crewId = crew?.id ?? null;
		const jobs = this.inCell(data, crewId, d.day);
		const month = data.mode === "month";
		const cell = el("div", `eoCkCell${d.day === data.today ? " eoCkToday" : ""}${d.isWorkday ? "" : " eoCkOff"}${d.day < data.today ? " eoCkPast" : ""}${this.weekStart(data, d.day)}`);
		cell.setAttribute("role", "gridcell");
		cell.dataset.drop = "1";
		cell.dataset.crew = crewId ?? NO_CREW;
		cell.dataset.day = d.day;
		cell.dataset.dropLabel = `${crew?.name ?? "Ohne Kolonne"}, ${shortLabel(d.day)}`;
		const label = `${crew?.name ?? "Ohne Kolonne"}, ${longDay(d.day)}`;
		cell.setAttribute("aria-label", `${label}: ${jobs.length ? `${jobs.length} ${jobs.length === 1 ? "Einsatz" : "Einsätze"}` : "frei"}`);
		if (info && crew) {
			const planned = jobs.reduce((s, a) => s + minutes(a.startTime, a.endTime), 0);
			const percent = info.capacityMinutes ? Math.round((planned / info.capacityMinutes) * 100) : planned ? 101 : 0;
			const absent = info.members.filter((m) => m.absenceNote);
			const nobody = info.members.length > 0 && info.availableMembers === 0;
			const tip = info.capacityMinutes
				? `${hours(planned)} von ${hours(info.capacityMinutes)} h verplant (${percent} %), ${info.availableMembers} von ${info.members.length} Mitarbeitern verfügbar`
				: nobody ? `Niemand aus der Tagesbesetzung verfügbar, ${hours(planned)} h verplant` : info.members.length === 0 ? `Noch niemand eingeteilt, ${hours(planned)} h verplant`
					: `Kein Arbeitstag, ${hours(planned)} h verplant`;
			cell.title = tip;
			const facts = el("div", "eoCkFacts");
			if (month && (info.members.length || jobs.length)) {
				const staff = el("span", `eoCkStaff${info.members.length ? "" : " eoCkStaffEmpty"}`);
				staff.append(icon("sap-icon://group"), el("span", "eoCkAbsentText", String(info.members.length)));
				staff.title = info.members.length ? `Eingeteilt: ${info.members.map((m) => m.name).join(", ")}` : "Noch niemand eingeteilt";
				facts.append(staff);
			} else if (!jobs.length && info.members.length) facts.append(this.reserved(data, info.members, { crewId, day: d.day }));
			// Stunden nur, wenn der Tag voller ist als die Tagesarbeitszeit.
			if (!month && planned > Math.max(info.capacityMinutes, data.work.end - data.work.start)) {
				const cap = el("span", "eoCkCapText eoCkLoadOver", `${hours(planned)} h geplant`);
				cap.title = tip;
				facts.append(cap);
			}
			if (info.rosterNote) {
				const r = el("span", "eoCkRoster");
				r.append(icon("sap-icon://notes"));
				r.title = `Notiz zur Tagesbesetzung: ${info.rosterNote}`;
				r.setAttribute("aria-label", r.title);
				facts.append(r);
			}
			if (absent.length && month) {
				const chip = el("span", "eoCkAbsent eoCkAbsentMini");
				chip.append(icon("sap-icon://employee-rejections"));
				chip.title = absent.map((m) => `${m.name}: ${m.absenceNote}`).join("\n");
				chip.setAttribute("aria-label", `Abwesend: ${chip.title}`);
				facts.append(chip);
			}
			if (info.warnings.length && jobs.length) {
				facts.append(this.conflictButton(info.warnings, crewId ?? "", d.day, month));
				cell.classList.add("eoCkConflict");
			}
			if (facts.childElementCount) cell.append(facts);
		}
		for (const a of jobs) cell.append(this.card(data, a));
		if (data.canPlan) {
			const add = el("button", `eoCkAdd${month ? " eoCkAddMini" : ""}`);
			add.type = "button";
			add.append(icon("sap-icon://add"));
			if (!month) add.append(el("span", "eoCkAddText", "Baustelle"));
			add.setAttribute("aria-label", `Baustelle einplanen: ${label}`);
			add.title = "Baustelle einplanen (oder Doppelklick in die Zelle)";
			add.addEventListener("click", () => this.fireEvent("add", { crewId: crewId ?? "", day: d.day }));
			cell.append(add);
		}
		cell.addEventListener("contextmenu", (e) => {
			if ((e.target as HTMLElement).closest(".eoCkCard, .eoCkChip")) return;
			e.preventDefault();
			this.fireEvent("menu", { assignmentId: "", crewId: crewId ?? "", day: d.day, x: e.clientX, y: e.clientY });
		});
		cell.addEventListener("dblclick", (e) => {
			if (!(e.target as HTMLElement).closest(".eoCkCard, button") && data.canPlan) this.fireEvent("add", { crewId: crewId ?? "", day: d.day });
		});
		return cell;
	}

	private card(data: CockpitRender, a: PlanAssignment, timeline?: { left: number; width: number }): HTMLElement {
		const compact = !timeline && this.compact(data);
		const kind = assignmentKinds[a.kind];
		const card = el("div", `eoCkCard${compact ? " eoCkCompact" : ""}${a.warnings.length ? " eoCkWarn" : ""}${a.change ? ` eoCkChanged-${a.change}` : ""}`);
		card.dataset.id = a.id;
		card.dataset.flipKey = `ck:${a.id}`;
		card.tabIndex = 0;
		card.setAttribute("role", "button");
		card.setAttribute("aria-haspopup", "dialog");
		const selected = data.selected.includes(a.id);
		if (selected) card.classList.add("eoCkSelected");
		if (data.dimmed.includes(a.id)) card.classList.add("eoCkDim");
		card.setAttribute("aria-pressed", String(selected));
		const time = a.startTime ? `${hhmm(a.startTime)}${a.endTime ? ` bis ${hhmm(a.endTime)}` : ""}` : "ganztags";
		const title = `${a.bauakteNumber ? `${a.bauakteNumber}, ` : ""}${a.bauakteTitle}`;
		const city = a.bauakteAddress?.split(",").pop()?.trim().replace(/^\d{5}\s*/, "") ?? "";
		card.setAttribute("aria-label", `${a.activity}, ${title}, ${time}${a.warnings.length ? `, ${a.warnings.length === 1 ? "1 Hinweis" : `${a.warnings.length} Hinweise`}` : ""}${a.change ? ", geändert seit Freigabe" : ""}`);
		card.title = [title, `${a.activity}, ${time}`, a.bauakteAddress ?? "", a.people.length ? `Team: ${a.people.map((p) => p.name).join(", ")}` : "",
			a.resources.length ? `Geräte: ${a.resources.map((r) => r.name).join(", ")}` : "", ...a.warnings.map((w) => `Hinweis: ${w}`),
			a.change ? (a.change === "new" ? "Neu seit Freigabe" : "Geändert seit Freigabe") : "", "Klick: Details, Doppelklick: bearbeiten"].filter(Boolean).join("\n");
		if (safeColor(kind?.color)) card.style.setProperty("--eo-kind", safeColor(kind?.color));
		if (timeline) {
			card.style.left = `${timeline.left}%`;
			card.style.width = `${timeline.width}%`;
		}
		const marks = el("span", "eoCkMarks");
		if (a.change) {
			const dot = el("span", `eoCkChange eoCkChange-${a.change}`);
			dot.title = a.change === "new" ? "Neu seit Freigabe" : "Geändert seit Freigabe";
			marks.append(dot);
		}
		if (a.warnings.length) {
			const w = icon("sap-icon://alert", "eoCkIcon eoCkWarnIcon");
			w.title = a.warnings.join("\n");
			marks.append(w);
		}
		if (compact) {
			const line = el("div", "eoCkCardLine");
			if (data.mode !== "month" && a.startTime) line.append(el("span", "eoCkTime", hhmm(a.startTime)));
			line.append(el("span", "eoCkTitle", a.bauakteTitle));
			if (marks.childElementCount) line.append(marks);
			card.append(line);
		} else {
			const top = el("div", "eoCkCardTop");
			if (a.sequence) {
				const seq = el("span", "eoCkSeq", String(a.sequence));
				seq.title = `${a.sequence}. Station der Fahrtreihenfolge`;
				top.append(seq);
			}
			if (kind) {
				const k = icon(kind.icon, "eoCkIcon eoCkKindIcon");
				k.title = kind.text;
				top.append(k);
			}
			const t = el("span", "eoCkTime", data.mode === "twoWeeks" && !timeline && a.startTime ? hhmm(a.startTime) : time);
			t.title = time;
			top.append(t);
			if (marks.childElementCount) top.append(marks);
			const sub = el("span", "eoCkSub", [a.activity, city].filter(Boolean).join(", "));
			if (timeline) {
				top.append(sub);
				if (marks.childElementCount) top.append(marks);
				card.append(el("span", "eoCkTitle", a.bauakteTitle), top);
			} else card.append(top, el("span", "eoCkTitle", a.bauakteTitle), sub);
			card.append(this.team(data, a, !!timeline));
			// Personen lassen sich auf den einzelnen Einsatz ziehen (statt auf alle der Kolonne).
			card.dataset.staff = a.id;
			card.dataset.day = a.day;
			card.dataset.crew = a.crewId ?? NO_CREW;
			card.dataset.dropLabel = a.bauakteTitle;
		}
		if (data.canPlan) {
			card.classList.add("eoCkMovable");
			if (data.mode === "week" || data.mode === "twoWeeks" || timeline) {
				const grip = el("span", "eoCkGrip");
				grip.dataset.nodrag = "1";
				grip.title = timeline ? "Ende ziehen: Dauer ändern" : "Kante ziehen: auf weitere Tage ausdehnen";
				grip.addEventListener("pointerdown", (e) => (timeline ? this.resizeTime(e, card, a, data) : this.extendDays(e, card, a)));
				card.append(grip);
			}
			card.addEventListener("pointerdown", (e) => {
				if ((e.target as HTMLElement).closest(".eoCkGrip") || this.dataValue()?.picked) return;
				const rect = card.getBoundingClientRect();
				const current = this.dataValue();
				const count = current?.selected.includes(a.id) ? current.selected.length : 1;
				startCockpitDrag(e, card, { kind: "assignment", id: a.id, grabOffset: e.clientX - rect.left }, count);
			});
		}
		card.addEventListener("click", (e) => {
			this.fireEvent("select", { id: a.id, toggle: e.ctrlKey || e.metaKey || e.shiftKey });
		});
		card.addEventListener("dblclick", (e) => { e.stopPropagation(); this.fireEvent("open", { id: a.id }); });
		card.addEventListener("keydown", (e) => {
			if (e.target !== card) return;
			if (e.key === "Enter") { e.preventDefault(); this.fireEvent("open", { id: a.id }); }
			if (e.key === " ") { e.preventDefault(); this.fireEvent("select", { id: a.id, toggle: true }); }
			if (e.key === "ContextMenu" || (e.shiftKey && e.key === "F10")) {
				e.preventDefault();
				const r = card.getBoundingClientRect();
				this.fireEvent("menu", { assignmentId: a.id, crewId: a.crewId ?? "", day: a.day, x: Math.round(r.left + 12), y: Math.round(r.bottom) });
			}
		});
		card.addEventListener("contextmenu", (e) => {
			e.preventDefault();
			e.stopPropagation();
			this.fireEvent("menu", { assignmentId: a.id, crewId: a.crewId ?? "", day: a.day, x: e.clientX, y: e.clientY });
		});
		return card;
	}

	/** Personen eines Einsatzes als Namen in der Karte (x zum Entplanen beim Zeigen), in der Zeitachse mit „Person“ zum Hinzufügen. */
	private team(data: CockpitRender, a: PlanAssignment, timeline: boolean): HTMLElement {
		const box = el("div", "eoCkTeam eoCkStaff eoCkStaffChips");
		if (!a.people.length) box.append(el("span", "eoCkStaffEmpty", "Noch niemand eingeteilt"));
		for (const p of a.people) {
			const absent = (a.conflicts ?? []).find((c) => c.userId === p.id && c.kind === "absence")?.text ?? null;
			if (data.canPlan) box.append(this.personChip({ ...p, absenceNote: absent }, { crewId: a.crewId ?? null, day: a.day, assignmentId: a.id }));
			else box.append(el("span", "eoCkChip eoCkChipRead", shortPersonName(p.name)));
		}
		if (!timeline) return box;
		if (data.canPlan) {
			box.append(this.button("Person", "sap-icon://add", () => this.act("personAdd", { id: a.id, day: a.day }), "eoCkTeamAdd", `Person hinzufügen: ${a.bauakteTitle}`));
		}
		// Kurze Einsätze: Anzahl statt Namen (Namen in der Schnellansicht).
		const wrap = el("div", "eoCkTeamWrap");
		const count = el("span", `eoCkTeamCount${a.people.length ? "" : " eoCkStaffEmpty"}`, a.people.length ? `${a.people.length} ${a.people.length === 1 ? "Person" : "Personen"}` : "niemand");
		count.title = a.people.map((p) => p.name).join(", ");
		wrap.append(box, count);
		return wrap;
	}

	/** Vorgemerkte Personen einer Kolonne ohne Einsatz an dem Tag. */
	private reserved(data: CockpitRender, members: { id: string; name: string; absenceNote: string | null }[], origin: PersonOrigin): HTMLElement {
		const staff = el("span", "eoCkStaff eoCkStaffChips");
		staff.title = "Für diesen Tag vorgemerkt";
		for (const m of members) staff.append(data.canPlan ? this.personChip(m, origin) : el("span", "eoCkChip eoCkChipRead", shortPersonName(m.name)));
		return staff;
	}

	/** Kante ziehen: Einsatz auf Folgetage derselben Kolonne ausdehnen (Vorschau über die Zellen). */
	private extendDays(event: PointerEvent, card: HTMLElement, a: PlanAssignment): void {
		if (event.button !== 0) return;
		event.preventDefault();
		event.stopPropagation();
		window.getSelection()?.removeAllRanges();
		document.body.classList.add("is-dragging", "eoCkResizing");
		const row = card.closest<HTMLElement>(".eoCkRow");
		const cells = [...(row?.querySelectorAll<HTMLElement>(".eoCkCell") ?? [])];
		let target = a.day;
		const paint = () => {
			for (const c of cells) c.classList.toggle("eoCkSpan", (c.dataset.day ?? "") > a.day && (c.dataset.day ?? "") <= target);
		};
		const move = (e: PointerEvent) => {
			const hit = cells.find((c) => { const r = c.getBoundingClientRect(); return e.clientX >= r.left && e.clientX < r.right; });
			const day = hit?.dataset.day ?? target;
			target = day < a.day ? a.day : day;
			paint();
		};
		const up = () => {
			window.removeEventListener("pointermove", move, true);
			window.removeEventListener("pointerup", up, true);
			document.body.classList.remove("is-dragging", "eoCkResizing");
			for (const c of cells) c.classList.remove("eoCkSpan");
			if (target > a.day) this.fireEvent("extend", { id: a.id, day: target });
		};
		window.addEventListener("pointermove", move, true);
		window.addEventListener("pointerup", up, true);
	}

	// ---- Zeitachse (Tag) -------------------------------------------------------------------------------------------

	/** Tage der Woche über der Tagesansicht: Klick wechselt den Tag, ein daraufgezogener Einsatz wandert (mit Strg als Kopie) dorthin. */
	private dayTabs(data: CockpitRender): HTMLElement {
		const bar = el("div", "eoCkDayTabs");
		bar.setAttribute("role", "group");
		bar.setAttribute("aria-label", "Tag der Woche wählen");
		const current = data.days[0]?.day;
		for (const d of data.week ?? []) {
			const tab = el("button", `eoCkDayTab${d === current ? " eoCkDayTabOn" : ""}${d === data.today ? " eoCkDayTabToday" : ""}`);
			tab.type = "button";
			tab.append(el("span", "eoCkDayTabWd", weekday(d)), el("span", "eoCkDayTabDate", parseDay(d).toLocaleDateString("de-DE", { day: "2-digit", month: "2-digit" })));
			if (d === current) tab.setAttribute("aria-current", "date");
			else if (data.canPlan) {
				tab.dataset.daytab = d;
				tab.dataset.dropLabel = longDay(d);
			}
			tab.title = `${longDay(d)}${d === data.today ? " (heute)" : ""}${d === current ? "" : "\nEinsatz hierher ziehen: auf diesen Tag verschieben, mit Strg kopieren"}`;
			tab.addEventListener("click", () => { if (d !== current) this.fireEvent("dayPress", { day: d }); });
			bar.append(tab);
		}
		const day = data.days[0];
		if (day?.holiday) bar.append(el("span", "eoCkHoliday", `Feiertag: ${day.holiday}`));
		if (day && data.assignments.length) {
			const changed = day.release?.changedCount ?? 0;
			bar.append(el("span", `eoCkDayTabState${day.release && !changed ? " eoCkDayTabOk" : ""}`, !day.release ? "Noch nicht freigegeben"
				: changed ? `Freigegeben, ${changed} ${changed === 1 ? "Änderung" : "Änderungen"} seitdem` : "Freigegeben"));
		}
		return bar;
	}

	/** Kolonnenkopf der Zeitachse: Name, Fahrzeug, Hinweise nur bei Bedarf, Menü mit allen Aktionen der Kolonne. */
	private timelineHead(crew: CockpitCrew | null, data: CockpitRender, day: CockpitDay, jobs: PlanAssignment[]): HTMLElement {
		const lane = el("div", "eoCkLane");
		lane.setAttribute("role", "rowheader");
		const sw = el("span", "eoCkSwatch");
		if (crew && safeColor(crew.color)) sw.style.background = safeColor(crew.color);
		const text = el("div", "eoCkLaneText");
		const name = el("strong", "eoCkLaneName", crew?.name ?? "Ohne Kolonne");
		text.append(name);
		const info = crew?.cells[0];
		if (crew && info) {
			const planned = jobs.reduce((s, a) => s + minutes(a.startTime, a.endTime), 0);
			name.title = `${crew.name}: ${hours(planned)} von ${hours(info.capacityMinutes)} h verplant${crew.members.length ? `\nStammbesetzung: ${crew.members.map((m) => m.name).join(", ")}` : ""}`;
			const vehicles = info.vehicles.length ? info.vehicles : crew.vehicles;
			if (vehicles.length) {
				const v = el("small", "eoCkLaneSub", vehicles.map((x) => x.name).join(", "));
				v.title = v.textContent ?? "";
				text.append(v);
			}
			const facts = el("div", "eoCkTFacts");
			if (planned > Math.max(info.capacityMinutes, data.work.end - data.work.start)) facts.append(el("span", "eoCkCapText eoCkLoadOver", `${hours(planned)} h geplant`));
			if (info.warnings.length && jobs.length) facts.append(this.conflictButton(info.warnings, crew.id, day.day));
			if (!jobs.length && info.members.length) facts.append(this.reserved(data, info.members, { crewId: crew.id, day: day.day }));
			if (info.rosterNote) facts.append(el("span", "eoCkLaneNote", info.rosterNote));
			if (facts.childElementCount) text.append(facts);
		} else name.title = "Einsätze einzelner Mitarbeiter";
		lane.append(sw, text);
		if (crew && data.canPlan) {
			const more = this.button("", "sap-icon://overflow", (e) => {
				const r = (e.currentTarget as HTMLElement).getBoundingClientRect();
				this.act("crewMenu", { crewId: crew.id, day: day.day, x: Math.round(r.left), y: Math.round(r.bottom + 4) });
			}, "eoCkBtnGhost eoCkLaneMore", "Tagesbesetzung, Kolonne tauschen, Tag auf die Woche kopieren, Karte");
			more.setAttribute("aria-label", `Weitere Aktionen: ${crew.name}`);
			lane.append(more);
		}
		return lane;
	}

	private timeline(data: CockpitRender): HTMLElement {
		const [from, to] = data.hours;
		const span = (to - from) * 60;
		const day = data.days[0];
		const wrap = el("div", "eoCkTimeline");
		wrap.setAttribute("role", "grid");
		wrap.setAttribute("aria-label", `Zeitachse ${longDay(day.day)}`);
		wrap.style.setProperty("--eo-hours", String(to - from));
		// Außerhalb der Tagesarbeitszeit dezent schattiert.
		wrap.style.setProperty("--eo-work-from", `${Math.max(0, ((data.work.start - from * 60) / span) * 100)}%`);
		wrap.style.setProperty("--eo-work-to", `${Math.min(100, ((data.work.end - from * 60) / span) * 100)}%`);
		if (data.canPlan && !data.assignments.length) {
			const empty = el("div", "eoCkDayEmpty");
			empty.append(el("span", "eoCkDayEmptyText", "An diesem Tag ist noch nichts geplant. Klicken Sie bei einer Kolonne in die Zeitachse oder übernehmen Sie den Vortag."),
				this.button("Vortag übernehmen", "sap-icon://duplicate", () => this.act("copyPrevious", { day: day.day })));
			wrap.append(empty);
		}
		const head = el("div", "eoCkTRow eoCkHead");
		const corner = el("div", "eoCkLane eoCkCorner");
		corner.append(el("span", "eoCkCornerSub", "Kolonne"));
		head.append(corner);
		const scale = el("div", "eoCkScale");
		for (let h = from; h < to; h++) scale.append(el("span", `eoCkHour${(h + 1) * 60 <= data.work.start || h * 60 >= data.work.end ? " eoCkHourOff" : ""}`, `${String(h).padStart(2, "0")}:00`));
		head.append(scale);
		wrap.append(head);
		if (day.day === data.today) {
			const now = new Date();
			const m = now.getHours() * 60 + now.getMinutes();
			if (m > from * 60 && m < to * 60) {
				const nowPercent = ((m - from * 60) / span) * 100;
				wrap.style.setProperty("--eo-now", `${nowPercent}%`);
				wrap.classList.add("eoCkHasNow");
				const tag = el("span", "eoCkNowTag", `${String(now.getHours()).padStart(2, "0")}:${String(now.getMinutes()).padStart(2, "0")}`);
				tag.style.left = `${nowPercent}%`;
				scale.append(tag);
			}
		}
		const lanes: (CockpitCrew | null)[] = [...data.crews, ...(data.noCrewLane ? [null] : [])];
		for (const crew of lanes) {
			const row = el("div", "eoCkTRow");
			const jobs = this.inCell(data, crew?.id ?? null, day.day);
			row.append(this.timelineHead(crew, data, day, jobs));
			const track = el("div", "eoCkTrack");
			track.dataset.drop = "1";
			track.dataset.crew = crew?.id ?? NO_CREW;
			track.dataset.day = day.day;
			track.dataset.dropLabel = crew?.name ?? "Ohne Kolonne";
			track.setAttribute("aria-label", `${crew?.name ?? "Ohne Kolonne"}, Zeitachse`);
			if (crew && data.canPlan) {
				// Tastatur: gleichwertig zum Klick in den freien Bereich.
				track.tabIndex = 0;
				track.addEventListener("keydown", (e) => {
					if (e.target !== track || (e.key !== "Enter" && e.key !== " ")) return;
					e.preventDefault();
					const last = Math.max(data.work.start, ...this.spans(data, crew.id, day.day).map((j) => j.end));
					const slot = freeSlot(this.spans(data, crew.id, day.day), last, data.work, to * 60);
					this.act("slot", { crewId: crew.id, day: day.day, start: toTime(slot.start), end: toTime(slot.end) });
				});
				if (!jobs.length) track.append(el("span", "eoCkTrackHint", "Frei. Hier klicken und Baustelle wählen."));
			}
			// Ganztägige Einsätze ohne Uhrzeit: über die ganze Breite, zeitliche in Spuren ohne Überlappung.
			const lanesEnd: number[] = [];
			for (const a of jobs) {
				const start = a.startTime ? ofTime(a.startTime) : from * 60;
				const end = a.startTime ? start + minutes(a.startTime, a.endTime) : to * 60;
				let lane = lanesEnd.findIndex((e) => e <= start);
				if (lane < 0) { lane = lanesEnd.length; lanesEnd.push(end); } else lanesEnd[lane] = end;
				const left = Math.max(0, ((start - from * 60) / span) * 100);
				const width = Math.max(4, Math.min(100 - left, ((end - start) / span) * 100));
				const card = this.card(data, a, { left, width });
				card.style.top = `${0.375 + lane * LANE}rem`;
				if (crew && safeColor(crew.color)) card.style.setProperty("--eo-crew", safeColor(crew.color));
				track.append(card);
			}
			track.style.minHeight = lanesEnd.length ? `${lanesEnd.length * LANE + 0.375}rem` : crew ? "3.75rem" : "2.75rem";
			track.addEventListener("contextmenu", (e) => {
				if ((e.target as HTMLElement).closest(".eoCkCard")) return;
				e.preventDefault();
				this.fireEvent("menu", { assignmentId: "", crewId: crew?.id ?? "", day: day.day, x: e.clientX, y: e.clientY });
			});
			row.append(track);
			wrap.append(row);
		}
		// Freie Personen gleich unter den Kolonnen, damit der Weg in den Einsatz kurz ist.
		const free = this.freePeople(data, day);
		if (free) {
			free.classList.add("eoCkTimelineFree");
			wrap.append(free);
		}
		if ((data.areas ?? []).length) {
			const section = el("div", "eoCkSectionRow");
			section.append(el("span", "eoCkSectionTitle", "Interne Bereiche"));
			wrap.append(section);
		}
		for (const area of data.areas ?? []) wrap.append(this.areaTimelineRow(data, area, day, from, to));
		return wrap;
	}

	// ---- Klicken statt Ziehen: freier Platz, Aufnehmen und Ablegen -----------------------------------------------------

	/** Zeiträume der Einsätze einer Kolonne an einem Tag. */
	private spans(data: CockpitRender, crewId: string | null, day: string): Span[] {
		return this.inCell(data, crewId, day).map((a) => {
			const start = a.startTime ? ofTime(a.startTime) : data.work.start;
			return { start, end: start + minutes(a.startTime, a.endTime) };
		});
	}

	/** Freier Platz an der Zeigerposition (füllt die Lücke der Kolonne). */
	private slotAt(track: HTMLElement, x: number): Span {
		const data = this.dataValue()!;
		const crew = track.dataset.crew ?? NO_CREW;
		return freeSlot(this.spans(data, crew === NO_CREW ? null : crew, track.dataset.day ?? ""), this.timeAt(track, x), data.work, data.hours[1] * 60);
	}

	/** Baustelle: beim Klicken die ganze Lücke, beim Ziehen ab der Zeigerposition (rastet am Anfang der Lücke ein). */
	private siteSlot(track: HTMLElement, x: number): Span {
		const slot = this.slotAt(track, x);
		if (this.dataValue()?.picked) return slot;
		const at = this.timeAt(track, x);
		if (at - slot.start <= 45) return slot;
		return { start: at, end: slot.end - at >= 60 ? slot.end : Math.min(this.dataValue()!.hours[1] * 60, at + 120) };
	}

	private clearSlot(): void { for (const m of this.scroll?.querySelectorAll(".eoCkSlot") ?? []) m.remove(); }

	/** Zeigen: freien Platz als Feld hervorheben. Klicken: Baustelle wählen bzw. Aufgenommenes ablegen. */
	private listen(host: HTMLElement): void {
		const freeTrack = (e: Event): HTMLElement | null => {
			const target = e.target as HTMLElement;
			if (target.closest(".eoCkCard, .eoCkAreaEntry, button")) return null;
			return target.closest<HTMLElement>(".eoCkTrack:not([data-area])");
		};
		host.addEventListener("pointermove", (e) => {
			const data = this.dataValue();
			if (!data?.canPlan || e.pointerType === "touch" || document.body.classList.contains("is-dragging")) return;
			const track = data.picked?.kind === "person" ? null : freeTrack(e);
			if (!track || track.dataset.crew === NO_CREW) { this.clearSlot(); return; }
			const slot = this.slotAt(track, e.clientX);
			const [from, to] = data.hours;
			const span = (to - from) * 60;
			let mark = track.querySelector<HTMLElement>(":scope > .eoCkSlot");
			if (!mark) {
				this.clearSlot();
				mark = el("div", "eoCkSlot");
				track.append(mark);
			}
			mark.style.left = `${((slot.start - from * 60) / span) * 100}%`;
			mark.style.width = `${((slot.end - slot.start) / span) * 100}%`;
			const time = `${hhmm(toTime(slot.start))} bis ${hhmm(toTime(slot.end))}`;
			mark.replaceChildren(icon("sap-icon://add"), el("span", "eoCkSlotText", data.picked ? `${time} einplanen` : `Baustelle einplanen, ${time}`));
			mark.title = mark.textContent ?? "";
		});
		host.addEventListener("pointerleave", () => this.clearSlot());
		host.addEventListener("click", (e) => {
			const data = this.dataValue();
			if (!data?.canPlan) return;
			if (data.picked) {
				if ((e.target as HTMLElement).closest(".eoCkDayTabs, .eoCkBoardFree")) return;
				const target = (e.target as HTMLElement).closest<HTMLElement>(targetsOf(data.picked));
				if (!target || target.dataset.unplan) return;
				if (data.mode === "day" && data.picked.kind === "bauakte" && !freeTrack(e) && !target.classList.contains("eoCkBoardGroup")) return;
				e.preventDefault();
				e.stopPropagation();
				this.handleDrop(data.picked, target, e as PointerEvent);
				return;
			}
			const track = freeTrack(e);
			if (!track || track.dataset.crew === NO_CREW) return;
			const slot = this.slotAt(track, e.clientX);
			this.act("slot", { crewId: track.dataset.crew, day: track.dataset.day, start: toTime(slot.start), end: toTime(slot.end) });
		}, true);
	}

	/** Zeitpunkt (auf 15 min gerundet) an einer x-Position der Zeitachse. */
	private timeAt(track: HTMLElement, x: number): number {
		const data = this.dataValue()!;
		const [from, to] = data.hours;
		const r = track.getBoundingClientRect();
		const ratio = Math.min(1, Math.max(0, (x - r.left) / r.width));
		return Math.round((from * 60 + ratio * (to - from) * 60) / SNAP) * SNAP;
	}

	/** Dauer in der Zeitachse ziehen (rechte Kante). */
	private resizeTime(event: PointerEvent, card: HTMLElement, a: PlanAssignment, data: CockpitRender): void {
		if (event.button !== 0) return;
		event.preventDefault();
		event.stopPropagation();
		const track = card.closest<HTMLElement>(".eoCkTrack");
		if (!track) return;
		document.body.classList.add("is-dragging", "eoCkResizing");
		card.classList.add("eoCkResizingCard");
		const [from, to] = data.hours;
		const span = (to - from) * 60;
		const start = a.startTime ? ofTime(a.startTime) : from * 60;
		let end = start + minutes(a.startTime, a.endTime);
		const label = card.querySelector<HTMLElement>(".eoCkTime");
		const move = (e: PointerEvent) => {
			end = Math.max(start + 30, Math.min(to * 60, this.timeAt(track, e.clientX)));
			card.style.width = `${((end - start) / span) * 100}%`;
			if (label) label.textContent = `${toTime(start).slice(0, 5)} bis ${toTime(end).slice(0, 5)}`;
		};
		const up = () => {
			window.removeEventListener("pointermove", move, true);
			window.removeEventListener("pointerup", up, true);
			document.body.classList.remove("is-dragging", "eoCkResizing");
			card.classList.remove("eoCkResizingCard");
			this.fireEvent("retime", { id: a.id, start: toTime(start), end: toTime(end) });
		};
		window.addEventListener("pointermove", move, true);
		window.addEventListener("pointerup", up, true);
	}

	/** Startzeit beim Ablegen auf einer Zeitachse (Griffpunkt berücksichtigt). */
	private dropStart(payload: CockpitPayload, track: HTMLElement, x: number): number {
		const offset = payload.kind === "assignment" ? payload.grabOffset : 0;
		return this.timeAt(track, x - offset);
	}

	/** Vorschau beim Ziehen: in der Zeitachse ein Schatten an der künftigen Lage; liefert ggf. die Uhrzeit für den Geist. */
	preview(payload: CockpitPayload, target: HTMLElement, event: PointerEvent): string {
		if (!target.classList.contains("eoCkTrack")) {
			this.clearPreview();
			return "";
		}
		const data = this.dataValue();
		if (!data) return "";
		const [from, to] = data.hours;
		const span = (to - from) * 60;
		let start = this.dropStart(payload, target, event.clientX);
		const a = payload.kind === "assignment" ? data.assignments.find((x) => x.id === payload.id) : undefined;
		let end = Math.min(to * 60, start + (a ? minutes(a.startTime, a.endTime) : 0));
		if (!a) ({ start, end } = this.siteSlot(target, event.clientX));
		this.clearSlot();
		let mark = target.querySelector<HTMLElement>(":scope > .eoCkDropMark");
		if (!mark) {
			this.clearPreview();
			mark = el("div", "eoCkDropMark");
			target.append(mark);
		}
		mark.style.left = `${((start - from * 60) / span) * 100}%`;
		mark.style.width = `${Math.max(2, ((end - start) / span) * 100)}%`;
		mark.textContent = `${hhmm(toTime(start))} bis ${hhmm(toTime(end))}`;
		return `${hhmm(toTime(start))} Uhr`;
	}

	clearPreview(): void { for (const m of this.scroll?.querySelectorAll(".eoCkDropMark") ?? []) m.remove(); }

	/** Ablegen auf Zelle bzw. Zeitachse (aufgerufen vom Zieh-Kern). */
	handleDrop(payload: CockpitPayload, target: HTMLElement, event: PointerEvent): void {
		this.clearPreview();
		if (target.dataset.unplan) {
			if (payload.kind === "person" && payload.from) this.fireEvent("unplan", { userId: payload.id, origin: payload.from });
			return;
		}
		const crew = target.dataset.crew ?? NO_CREW;
		const copy = event.ctrlKey || event.metaKey || event.altKey;
		if (target.dataset.daytab) {
			// Auf einen anderen Tag der Woche gezogen: Kolonne und Uhrzeit bleiben.
			const a = payload.kind === "assignment" ? this.dataValue()?.assignments.find((x) => x.id === payload.id) : undefined;
			if (a) this.fireEvent("drop", { payload, crewId: a.crewId ?? "", day: target.dataset.daytab, copy, start: "", end: "", areaId: "", assignmentId: "" });
			return;
		}
		const track = !target.dataset.area && target.classList.contains("eoCkTrack");
		const slot = track && payload.kind === "bauakte" ? this.siteSlot(target, event.clientX) : null;
		const start = slot ? toTime(slot.start) : track && payload.kind === "assignment" ? toTime(this.dropStart(payload, target, event.clientX)) : "";
		this.fireEvent("drop", { payload, crewId: crew === NO_CREW ? "" : crew, day: target.dataset.day ?? "", copy, start, end: slot ? toTime(slot.end) : "",
			areaId: target.dataset.area ?? "", assignmentId: target.dataset.assignment ?? target.dataset.staff ?? "" });
	}

	// ---- Tafel (Tagesansicht, einfach) -------------------------------------------------------------------------------

	/** Beschriftete Schaltfläche (Symbol und Text, große Klickfläche). */
	private button(text: string, iconName: string, run: (e: MouseEvent) => void, cls = "", tip = ""): HTMLButtonElement {
		const b = el("button", `eoCkBtn${cls ? ` ${cls}` : ""}`);
		b.type = "button";
		b.append(icon(iconName), el("span", "eoCkBtnText", text));
		if (tip) b.title = tip;
		b.dataset.nodrag = "1";
		b.addEventListener("pointerdown", (e) => e.stopPropagation());
		b.addEventListener("click", (e) => { e.stopPropagation(); run(e); });
		return b;
	}

	private act(action: string, values: { id?: string; crewId?: string | null; day?: string; areaId?: string; x?: number; y?: number; start?: string; end?: string }): void {
		this.fireEvent("action", { action, id: values.id ?? "", crewId: values.crewId ?? "", day: values.day ?? "", areaId: values.areaId ?? "", x: values.x ?? 0, y: values.y ?? 0,
			start: values.start ?? "", end: values.end ?? "" });
	}

	/**
	 * Tagesansicht mit großen Karten: je Kolonne ihre Baustellen als große Karten mit Uhrzeit, Adresse und Personen; darunter die internen
	 * Bereiche und die noch nicht eingeteilten Personen. Alles ist per Schaltfläche erreichbar („Person hinzufügen“, „Weitere Tage“ …);
	 * Ziehen von Personen und Bauvorhaben funktioniert zusätzlich.
	 */
	private board(data: CockpitRender): HTMLElement {
		const day = data.days[0];
		const wrap = el("div", "eoCkBoard");
		wrap.setAttribute("aria-label", `Tagesplan ${longDay(day.day)}`);
		const lanes: (CockpitCrew | null)[] = [...data.crews, ...(data.noCrewLane ? [null] : [])];
		for (const crew of lanes) wrap.append(this.boardGroup(data, crew, day));
		if ((data.areas ?? []).length) {
			const head = el("div", "eoCkBoardSection", "Interne Bereiche");
			head.setAttribute("role", "heading");
			head.setAttribute("aria-level", "3");
			wrap.append(head);
			for (const area of data.areas ?? []) wrap.append(this.boardArea(data, area, day));
		}
		const free = this.freePeople(data, day);
		if (free) wrap.append(free);
		return wrap;
	}

	/** Noch freie und abwesende Personen des Tages: aufnehmen (Klick) oder auf einen Einsatz ziehen; Ablageziel zum Entplanen. */
	private freePeople(data: CockpitRender, day: CockpitDay): HTMLElement | null {
		const free = (data.people ?? []).filter((p) => p.state !== "busy").sort((a, b) => Number(a.state === "absent") - Number(b.state === "absent"));
		if (free.length || data.canPlan) {
			const box = el("section", "eoCkBoardFree");
			box.dataset.drop = "1";
			box.dataset.unplan = "1";
			box.dataset.day = day.day;
			const title = el("div", "eoCkBoardSection", `Noch frei (${free.filter((p) => p.state === "free").length})`);
			const chips = el("div", "eoCkBoardChips");
			for (const p of free) {
				const chip = el("span", `eoCkChip eoCkChipLg${p.state === "absent" ? " eoCkChipAbsent" : " eoCkChipFree"}`);
				chip.append(el("span", "eoCkChipName", p.name));
				if (p.state === "absent") chip.append(el("span", "eoCkChipNote", p.text));
				chip.title = p.state === "absent" ? `${p.name}: ${p.text}` : `${p.name}: frei. Anklicken und dann den Einsatz wählen, oder auf den Einsatz ziehen.`;
				chip.classList.toggle("eoCkPicked", data.picked?.kind === "person" && data.picked.id === p.id);
				if (data.canPlan && p.state === "free") {
					chip.tabIndex = 0;
					chip.setAttribute("role", "button");
					chip.addEventListener("pointerdown", (e) => startCockpitDrag(e, chip, { kind: "person", id: p.id, label: p.name }));
					chip.addEventListener("click", () => this.act("pick", { id: p.id }));
					chip.addEventListener("keydown", (e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); this.act("pick", { id: p.id }); } });
				}
				chips.append(chip);
			}
			if (!free.length) chips.append(el("span", "eoCkMuted", "Alle Personen sind eingeteilt."));
			box.append(title, chips);
			return box;
		}
		return null;
	}

	private boardGroup(data: CockpitRender, crew: CockpitCrew | null, day: CockpitDay): HTMLElement {
		const crewId = crew?.id ?? null;
		const jobs = this.inCell(data, crewId, day.day);
		const info = crew?.cells.find((c) => c.day === day.day) ?? null;
		const group = el("section", "eoCkBoardGroup");
		group.dataset.drop = "1";
		group.dataset.crew = crewId ?? NO_CREW;
		group.dataset.day = day.day;
		group.dataset.dropLabel = crew?.name ?? "Ohne Kolonne";
		if (crew && safeColor(crew.color)) group.style.setProperty("--eo-crew", safeColor(crew.color));
		const head = el("header", "eoCkBoardHead");
		const name = el("h3", "eoCkBoardName");
		const sw = el("span", "eoCkSwatch");
		if (crew && safeColor(crew.color)) sw.style.background = safeColor(crew.color);
		name.append(sw, document.createTextNode(crew?.name ?? "Ohne Kolonne"));
		head.append(name);
		const facts = el("span", "eoCkBoardFacts");
		if (crew) {
			const planned = jobs.reduce((s, a) => s + minutes(a.startTime, a.endTime), 0);
			facts.textContent = [info?.capacityMinutes ? `${hours(planned)} von ${hours(info.capacityMinutes)} h verplant` : `${hours(planned)} h verplant`,
				crew.vehicles.length ? crew.vehicles.map((v) => v.name).join(", ") : ""].filter(Boolean).join(", ");
		} else facts.textContent = "Einsätze einzelner Mitarbeiter";
		head.append(facts);
		if (info?.warnings.length && jobs.length) head.append(this.conflictButton(info.warnings, crewId ?? "", day.day));
		const tools = el("div", "eoCkBoardTools");
		if (data.canPlan) {
			tools.append(this.button("Einsatz planen", "sap-icon://add", () => this.act("plan", { crewId, day: day.day }), "eoCkBtnGhost"));
			if (crew) {
				tools.append(this.button("Weitere Aktionen", "sap-icon://overflow", (e) => {
					const r = (e.currentTarget as HTMLElement).getBoundingClientRect();
					this.act("crewMenu", { crewId, day: day.day, x: Math.round(r.left), y: Math.round(r.bottom + 4) });
				}, "eoCkBtnGhost", "Tagesbesetzung, Kolonne tauschen, auf die Woche kopieren, Karte"));
			}
		}
		head.append(tools);
		group.append(head);
		const absent = info?.members.filter((m) => m.absenceNote) ?? [];
		if (absent.length) {
			const note = el("div", "eoCkBoardNote");
			note.append(icon("sap-icon://employee-rejections"), document.createTextNode(`Abwesend: ${absent.map((m) => `${m.name} (${m.absenceNote})`).join(", ")}`));
			group.append(note);
		}
		const cards = el("div", "eoCkBoardCards");
		for (const a of jobs) cards.append(this.boardCard(data, a));
		if (!jobs.length) {
			const empty = el("div", "eoCkBoardEmpty");
			const members = info?.members ?? [];
			empty.append(el("span", "", members.length
				? `Kein Einsatz. Vorgesehen: ${members.map((m) => m.name).join(", ")}`
				: crew ? "An diesem Tag ist für diese Kolonne nichts geplant." : "Keine Einsätze ohne Kolonne."));
			cards.append(empty);
		}
		group.append(cards);
		return group;
	}

	private boardCard(data: CockpitRender, a: PlanAssignment): HTMLElement {
		const kind = assignmentKinds[a.kind];
		const card = el("article", `eoCkBCard${a.warnings.length ? " eoCkWarn" : ""}${data.dimmed.includes(a.id) ? " eoCkDim" : ""}`);
		card.dataset.id = a.id;
		card.dataset.drop = "1";
		card.dataset.crew = a.crewId ?? NO_CREW;
		card.dataset.day = a.day;
		card.dataset.assignment = a.id;
		card.dataset.dropLabel = a.bauakteTitle;
		if (safeColor(kind?.color)) card.style.setProperty("--eo-kind", safeColor(kind?.color));
		const time = a.startTime ? `${hhmm(a.startTime)}${a.endTime ? ` bis ${hhmm(a.endTime)}` : ""} Uhr` : "ganztags";
		const main = el("div", "eoCkBCardMain");
		const top = el("div", "eoCkBCardTop");
		top.append(el("span", "eoCkBCardTime", time));
		if (kind) top.append(el("span", "eoCkBCardKind", kind.text));
		if (a.change) top.append(el("span", `eoCkBCardChange eoCkChange-${a.change}`, a.change === "new" ? "neu seit Freigabe" : "geändert seit Freigabe"));
		const title = el("button", "eoCkBCardTitle", `${a.bauakteTitle}`);
		title.type = "button";
		title.title = "Details und Aktionen";
		title.addEventListener("click", (e) => { e.stopPropagation(); this.fireEvent("select", { id: a.id, toggle: false }); });
		main.append(top, title, el("div", "eoCkBCardSub", [a.activity, a.bauakteAddress].filter(Boolean).join(", ")));
		if (a.warnings.length) {
			const w = el("div", "eoCkBCardWarn");
			w.append(icon("sap-icon://alert"), document.createTextNode(a.warnings.join(" ")));
			main.append(w);
		}
		const people = el("div", "eoCkBoardChips");
		for (const p of a.people) {
			const conflict = (a.conflicts ?? []).find((c) => c.userId === p.id && c.kind === "absence")?.text ?? null;
			people.append(data.canPlan ? this.personChip({ ...p, absenceNote: conflict }, { crewId: a.crewId ?? null, day: a.day, assignmentId: a.id }, true)
				: el("span", "eoCkChip eoCkChipLg", p.name));
		}
		if (!a.people.length) people.append(el("span", "eoCkBoardHint", "Noch niemand eingeteilt"));
		if (data.canPlan) people.append(this.button("Person hinzufügen", "sap-icon://add-employee", () => this.act("personAdd", { id: a.id, day: a.day }), "eoCkBtnAdd"));
		const actions = el("div", "eoCkBCardActions");
		actions.append(this.button(data.canPlan ? "Bearbeiten" : "Ansehen", "sap-icon://edit", () => this.fireEvent("open", { id: a.id })));
		if (data.canPlan) {
			actions.append(this.button("Weitere Tage", "sap-icon://copy", () => this.act("copyDays", { id: a.id, day: a.day }), "",
				"Baustelle samt Personen auf weitere Tage kopieren"));
			actions.append(this.button("Entfernen", "sap-icon://delete", () => this.act("remove", { id: a.id, day: a.day }), "eoCkBtnDanger"));
		}
		card.append(main, people, actions);
		card.addEventListener("dblclick", (e) => { if (!(e.target as HTMLElement).closest("button, .eoCkChip")) this.fireEvent("open", { id: a.id }); });
		card.addEventListener("contextmenu", (e) => {
			e.preventDefault();
			this.fireEvent("menu", { assignmentId: a.id, crewId: a.crewId ?? "", day: a.day, x: e.clientX, y: e.clientY });
		});
		return card;
	}

	private boardArea(data: CockpitRender, area: PlanArea, day: CockpitDay): HTMLElement {
		const entries = this.entriesOf(data, area.id, day.day);
		const group = el("section", "eoCkBoardGroup eoCkBoardArea");
		group.dataset.drop = "1";
		group.dataset.area = area.id;
		group.dataset.day = day.day;
		group.dataset.dropLabel = `${area.code} ${area.name}`;
		if (safeColor(area.color)) group.style.setProperty("--eo-crew", safeColor(area.color));
		const head = el("header", "eoCkBoardHead");
		const name = el("h3", "eoCkBoardName");
		name.append(el("span", "eoCkAreaCode", area.code), document.createTextNode(area.name));
		head.append(name, el("span", "eoCkBoardFacts", entries.length ? `${new Set(entries.flatMap((e) => e.people.map((p) => p.id))).size} Personen` : "niemand eingeplant"));
		const tools = el("div", "eoCkBoardTools");
		if (data.canPlan) {
			tools.append(this.button("Person hinzufügen", "sap-icon://add-employee", () => this.act("areaPerson", { areaId: area.id, day: day.day }), "eoCkBtnGhost"));
			tools.append(this.button("Standard-Arbeitsplan", "sap-icon://date-time", () => this.act("standard", { areaId: area.id, day: day.day }), "eoCkBtnGhost",
				"Wiederkehrende Einplanungen auf diesen Bereich pflegen"));
		}
		head.append(tools);
		group.append(head);
		const cards = el("div", "eoCkBoardCards");
		for (const entry of entries) {
			const box = this.areaEntry(data, entry);
			box.classList.add("eoCkBArea");
			cards.append(box);
		}
		if (!entries.length) cards.append(el("div", "eoCkBoardEmpty", "Personen hierher ziehen oder „Person hinzufügen“ wählen."));
		group.append(cards);
		return group;
	}

	// ---- Personen entplanen und interne Bereiche ---------------------------------------------------------------------

	/**
	 * Eingeteilte Person als Name mit x: Klick auf x, Entf bzw. Rücktaste oder Kontextmenü „Entplanen“ nimmt sie an diesem Tag heraus;
	 * Ziehen auf „Verfügbar“ ebenso, Ziehen auf eine andere Kolonne oder einen Bereich setzt sie um.
	 */
	private personChip(person: { id: string; name: string; absenceNote?: string | null }, origin: PersonOrigin, large = false): HTMLElement {
		const chip = el("span", `eoCkChip${large ? " eoCkChipLg" : ""}${person.absenceNote ? " eoCkChipAbsent" : ""}`);
		chip.tabIndex = 0;
		chip.dataset.person = person.id;
		chip.setAttribute("role", "button");
		const label = large ? person.name : shortPersonName(person.name);
		chip.setAttribute("aria-label", `${person.name}${person.absenceNote ? `, ${person.absenceNote}` : ""}. Entf: entplanen, Kontextmenü: weitere Aktionen`);
		chip.title = `${person.name}${person.absenceNote ? `: ${person.absenceNote}` : ""}\nx oder Entf: entplanen, ziehen: umsetzen`;
		const unplan = () => this.fireEvent("unplan", { userId: person.id, origin });
		chip.append(el("span", "eoCkChipName", label));
		if (large && person.absenceNote) chip.append(el("span", "eoCkChipNote", person.absenceNote));
		const x = el("button", "eoCkChipX");
		x.type = "button";
		x.tabIndex = -1;
		x.dataset.nodrag = "1";
		x.append(icon("sap-icon://decline", "eoCkIcon"));
		x.setAttribute("aria-label", `${person.name} entplanen`);
		x.title = `${person.name} entplanen`;
		x.addEventListener("pointerdown", (e) => e.stopPropagation());
		x.addEventListener("click", (e) => { e.stopPropagation(); unplan(); });
		chip.append(x);
		chip.addEventListener("keydown", (e) => {
			if (e.key === "Delete" || e.key === "Backspace") { e.preventDefault(); e.stopPropagation(); unplan(); }
		});
		chip.addEventListener("contextmenu", (e) => {
			e.preventDefault();
			e.stopPropagation();
			this.showMenu(e.clientX, e.clientY, [{ text: "Entplanen", icon: "sap-icon://decline", action: unplan }], person.name);
		});
		chip.addEventListener("dblclick", (e) => e.stopPropagation());
		chip.addEventListener("dragstart", (e) => e.preventDefault());
		chip.addEventListener("pointerdown", (e) => {
			if ((e.target as HTMLElement).closest(".eoCkChipX")) return;
			e.stopPropagation();
			startCockpitDrag(e, chip, { kind: "person", id: person.id, label: person.name, from: origin });
		});
		return chip;
	}

	private areaHead(area: PlanArea): HTMLElement {
		const lane = el("div", "eoCkLane eoCkAreaLane");
		lane.setAttribute("role", "rowheader");
		const sw = el("span", "eoCkSwatch");
		if (safeColor(area.color)) sw.style.background = safeColor(area.color);
		const text = el("div", "eoCkLaneText");
		const name = el("strong", "eoCkLaneName");
		name.append(el("span", "eoCkAreaCode", area.code), document.createTextNode(` ${area.name}`));
		name.title = `${area.code} ${area.name}: interner Bereich ohne Baustelle`;
		text.append(name);
		lane.append(sw, text);
		return lane;
	}

	private entriesOf(data: CockpitRender, areaId: string, day: string): InternalEntry[] {
		return (data.internal ?? []).filter((i) => i.areaId === areaId && i.day === day).sort((a, b) => (a.startTime ?? "").localeCompare(b.startTime ?? ""));
	}

	/** Einplanung auf einen Bereich: Uhrzeit (bzw. ganztags), Personen mit x, Konflikte. */
	private areaEntry(data: CockpitRender, entry: InternalEntry): HTMLElement {
		const box = el("div", `eoCkAreaEntry${entry.warnings.length ? " eoCkWarn" : ""}`);
		box.dataset.entry = entry.id;
		if (safeColor(entry.areaColor)) box.style.setProperty("--eo-kind", safeColor(entry.areaColor));
		const time = entry.startTime ? `${hhmm(entry.startTime)}${entry.endTime ? ` bis ${hhmm(entry.endTime)}` : ""}` : "ganztags";
		const head = el("button", "eoCkAreaHead");
		head.type = "button";
		head.append(el("span", "eoCkAreaCode", entry.areaCode), el("span", "eoCkTime", time));
		if (entry.standardRuleId) {
			const tag = el("span", "eoCkStdTag", "Standard");
			tag.title = "Aus dem Standard-Arbeitsplan (wiederkehrend). Entplanen fragt: nur dieser Tag oder Regel beenden.";
			head.append(tag);
			box.classList.add("eoCkStd");
		}
		if (entry.warnings.length) {
			const w = icon("sap-icon://alert", "eoCkIcon eoCkWarnIcon");
			w.title = entry.warnings.join("\n");
			head.append(w);
		}
		head.title = [`${entry.areaCode} ${entry.areaName}, ${time}`, entry.standardRuleId ? "Standard-Arbeitsplan" : "", entry.notes ?? "", ...entry.warnings.map((w) => `Hinweis: ${w}`),
			data.canPlan ? "Klick: bearbeiten" : ""].filter(Boolean).join("\n");
		head.setAttribute("aria-label", `${entry.areaCode} ${entry.areaName}, ${time}${entry.warnings.length ? `, ${entry.warnings.length} Hinweise` : ""}`);
		head.addEventListener("click", (e) => { e.stopPropagation(); if (data.canPlan) this.fireEvent("areaOpen", { entryId: entry.id }); });
		box.append(head);
		const people = el("div", "eoCkStaff eoCkStaffChips");
		for (const p of entry.people) {
			const absent = entry.conflicts.find((c) => c.userId === p.id && c.kind === "absence")?.text ?? null;
			people.append(data.canPlan ? this.personChip({ ...p, absenceNote: absent }, { crewId: null, day: entry.day, entryId: entry.id })
				: el("span", "eoCkAbsentText", shortPersonName(p.name)));
		}
		box.append(people);
		return box;
	}

	private areaRow(data: CockpitRender, area: PlanArea): HTMLElement {
		const row = el("div", "eoCkRow eoCkAreaRow");
		row.setAttribute("role", "row");
		row.append(this.areaHead(area));
		const month = data.mode === "month";
		for (const d of data.days) {
			const entries = this.entriesOf(data, area.id, d.day);
			const cell = el("div", `eoCkCell eoCkAreaCell${d.day === data.today ? " eoCkToday" : ""}${d.isWorkday ? "" : " eoCkOff"}${d.day < data.today ? " eoCkPast" : ""}${this.weekStart(data, d.day)}`);
			cell.setAttribute("role", "gridcell");
			cell.dataset.drop = "1";
			cell.dataset.area = area.id;
			cell.dataset.day = d.day;
			cell.dataset.dropLabel = `${area.code}, ${shortLabel(d.day)}`;
			const count = new Set(entries.flatMap((e) => e.people.map((p) => p.id))).size;
			cell.setAttribute("aria-label", `${area.code} ${area.name}, ${longDay(d.day)}: ${count ? `${count} ${count === 1 ? "Person" : "Personen"}` : "niemand"}`);
			if (month) {
				if (count) {
					const n = el("span", "eoCkStaff");
					n.append(icon("sap-icon://group"), el("span", "eoCkAbsentText", String(count)));
					n.title = entries.flatMap((e) => e.people.map((p) => p.name)).join(", ");
					cell.append(n);
				}
			} else for (const entry of entries) cell.append(this.areaEntry(data, entry));
			if (data.canPlan) {
				const add = el("button", `eoCkAdd${month ? " eoCkAddMini" : ""}`);
				add.type = "button";
				add.append(icon("sap-icon://add"));
				if (!month) add.append(el("span", "eoCkAddText", "Person"));
				add.setAttribute("aria-label", `Personen auf ${area.code} planen: ${longDay(d.day)}`);
				add.title = `Personen auf ${area.code} planen (oder Person hierher ziehen)`;
				add.addEventListener("click", () => this.fireEvent("areaAdd", { areaId: area.id, day: d.day }));
				cell.append(add);
				cell.addEventListener("dblclick", (e) => {
					if (!(e.target as HTMLElement).closest("button, .eoCkChip")) this.fireEvent("areaAdd", { areaId: area.id, day: d.day });
				});
			}
			row.append(cell);
		}
		return row;
	}

	private areaTimelineRow(data: CockpitRender, area: PlanArea, day: CockpitDay, from: number, to: number): HTMLElement {
		const span = (to - from) * 60;
		const row = el("div", "eoCkTRow eoCkAreaRow");
		row.append(this.areaHead(area));
		const track = el("div", "eoCkTrack");
		track.dataset.drop = "1";
		track.dataset.area = area.id;
		track.dataset.day = day.day;
		track.dataset.dropLabel = `${area.code} ${area.name}`;
		track.setAttribute("aria-label", `${area.code} ${area.name}, Zeitachse`);
		const lanesEnd: number[] = [];
		for (const entry of this.entriesOf(data, area.id, day.day)) {
			const start = entry.startTime ? ofTime(entry.startTime) : from * 60;
			const end = entry.startTime ? start + minutes(entry.startTime, entry.endTime) : to * 60;
			let lane = lanesEnd.findIndex((e) => e <= start);
			if (lane < 0) { lane = lanesEnd.length; lanesEnd.push(end); } else lanesEnd[lane] = end;
			const box = this.areaEntry(data, entry);
			const left = Math.max(0, ((start - from * 60) / span) * 100);
			box.classList.add("eoCkAreaBar");
			box.style.left = `${left}%`;
			box.style.width = `${Math.max(4, Math.min(100 - left, ((end - start) / span) * 100))}%`;
			box.style.top = `${0.375 + lane * AREA_LANE}rem`;
			track.append(box);
		}
		track.style.minHeight = lanesEnd.length ? `${lanesEnd.length * AREA_LANE + 0.375}rem` : "2.75rem";
		if (data.canPlan) {
			if (!lanesEnd.length) track.append(el("span", "eoCkTrackHint", "Hier klicken und Personen wählen."));
			track.addEventListener("click", (e) => {
				if (!(e.target as HTMLElement).closest(".eoCkAreaEntry, button, .eoCkChip")) this.act("areaPerson", { areaId: area.id, day: day.day });
			});
		}
		row.append(track);
		return row;
	}

	// ---- Kontextmenü ---------------------------------------------------------------------------------------------------

	/** Schlichtes Kontextmenü (Tastatur: Pfeile, Enter, Escape; Untermenüs per Pfeil rechts). */
	showMenu(x: number, y: number, items: MenuItem[], title?: string): void {
		this.closeMenu();
		const menu = this.buildMenu(items, title);
		document.body.append(menu);
		const r = menu.getBoundingClientRect();
		menu.style.left = `${Math.max(8, Math.min(x, window.innerWidth - r.width - 8))}px`;
		menu.style.top = `${Math.max(8, Math.min(y, window.innerHeight - r.height - 8))}px`;
		menu.querySelector<HTMLElement>("[role=menuitem]:not([aria-disabled=true])")?.focus();
		const outside = (e: Event) => {
			if (!(e.target as HTMLElement).closest(".eoCkMenu")) this.closeMenu();
		};
		window.setTimeout(() => {
			window.addEventListener("pointerdown", outside, true);
			window.addEventListener("wheel", outside, true);
		});
		(menu as HTMLElement & { cleanup?: () => void }).cleanup = () => {
			window.removeEventListener("pointerdown", outside, true);
			window.removeEventListener("wheel", outside, true);
		};
	}

	closeMenu(): void {
		for (const m of document.querySelectorAll<HTMLElement & { cleanup?: () => void }>(".eoCkMenu")) {
			m.cleanup?.();
			m.remove();
		}
	}

	private buildMenu(items: MenuItem[], title?: string): HTMLElement {
		const menu = el("div", "eoCkMenu");
		menu.setAttribute("role", "menu");
		if (title) {
			const t = el("div", "eoCkMenuTitle", title);
			menu.setAttribute("aria-label", title);
			menu.append(t);
		}
		for (const item of items) {
			if (item.text === "-") {
				menu.append(el("div", "eoCkMenuSep"));
				continue;
			}
			const b = el("div", `eoCkMenuItem${item.danger ? " eoCkMenuDanger" : ""}`);
			b.setAttribute("role", "menuitem");
			b.tabIndex = -1;
			if (item.disabled) b.setAttribute("aria-disabled", "true");
			b.append(item.icon ? icon(item.icon) : el("span", "eoCkIcon"), el("span", "eoCkMenuText", item.text));
			if (item.children) {
				b.setAttribute("aria-haspopup", "menu");
				b.append(icon("sap-icon://navigation-right-arrow", "eoCkIcon eoCkMenuArrow"));
			}
			const activate = () => {
				if (item.disabled) return;
				if (item.children) {
					for (const s of menu.querySelectorAll(".eoCkSub")) s.remove();
					const sub = this.buildMenu(item.children);
					sub.classList.add("eoCkSub");
					document.body.append(sub);
					const r = b.getBoundingClientRect();
					const sr = sub.getBoundingClientRect();
					sub.style.left = `${r.right + sr.width > window.innerWidth ? r.left - sr.width : r.right}px`;
					sub.style.top = `${Math.min(r.top, window.innerHeight - sr.height - 8)}px`;
					sub.querySelector<HTMLElement>("[role=menuitem]")?.focus();
					return;
				}
				this.closeMenu();
				item.action?.();
			};
			b.addEventListener("click", activate);
			b.addEventListener("mouseenter", () => {
				b.focus();
				if (item.children) activate();
				else for (const s of document.querySelectorAll(".eoCkSub")) if (!s.contains(b) && !menu.classList.contains("eoCkSub")) s.remove();
			});
			b.addEventListener("keydown", (e) => {
				const all = [...menu.querySelectorAll<HTMLElement>(":scope > [role=menuitem]")];
				const i = all.indexOf(b);
				if (e.key === "ArrowDown") all[(i + 1) % all.length]?.focus();
				else if (e.key === "ArrowUp") all[(i - 1 + all.length) % all.length]?.focus();
				else if (e.key === "Enter" || e.key === " " || (e.key === "ArrowRight" && item.children)) activate();
				else if (e.key === "Escape" || (e.key === "ArrowLeft" && menu.classList.contains("eoCkSub"))) {
					if (menu.classList.contains("eoCkSub")) menu.remove();
					else this.closeMenu();
				} else return;
				e.preventDefault();
				e.stopPropagation();
			});
			menu.append(b);
		}
		return menu;
	}

	exit(): void { this.closeMenu(); }
}
