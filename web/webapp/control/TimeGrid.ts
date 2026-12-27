import Control from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type { MetadataOptions } from "sap/ui/core/Element";
import { bars, COLOR_ONLY_WIDTH, layoutDay, maxColumns, OVERLAP_FACTOR, OVERLAP_MAX_COLUMNS, OVERLAP_TILE_WIDTH, textColorOn, textLines, visibleBars } from "../util/calendarLayout";

/** Eintrag im Raster (Termin oder Eintrag einer Ebene). */
export interface GridItem {
	key: string;
	title: string;
	/** Ort bzw. Untertitel. */
	text: string;
	start: Date;
	end: Date;
	color: string;
	allDay: boolean;
	tentative: boolean;
	tooltip: string;
	editable: boolean;
}

const HOUR = 48;
/** Zeilen der ganztägigen Leiste, solange sie zugeklappt ist, und Zeilenhöhe. */
const LANES = 3;
const LANE = 24;
const EXPANDED = "estrichone.kalender.ganztaegig";
const pad = (n: number) => String(n).padStart(2, "0");
const hm = (d: Date) => `${pad(d.getHours())}:${pad(d.getMinutes())}`;
const sameDay = (a: Date, b: Date) => a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate();
const nextDay = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1);
const touches = (item: GridItem, day: Date) => item.start < nextDay(day) && (item.end > day || (item.end <= item.start && item.start >= day));
/** Ganztägig, mehrtägig oder über Mitternacht: oben als Balken. */
const inHeader = (item: GridItem) => item.allDay || item.end > nextDay(new Date(item.start.getFullYear(), item.start.getMonth(), item.start.getDate()));

/** Zeit des Eintrags an einem Tag, z. B. „08:00 bis 09:50“. */
export function timeText(item: GridItem, day?: Date): string {
	if (item.allDay) return "ganztägig";
	if (day && inHeader(item)) {
		if (sameDay(item.start, day)) return `ab ${hm(item.start)}`;
		if (sameDay(item.end, day)) return `bis ${hm(item.end)}`;
		return "ganztägig";
	}
	return `${hm(item.start)} bis ${hm(item.end)}`;
}

const dayMonth = (d: Date) => d.toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit" });

/** Zeitraum eines Balkens: „ganztägig“, „Mo., 21.12. bis Do., 24.12.“ oder mit Uhrzeit bei Terminen über Mitternacht. */
export function barTime(item: GridItem): string {
	if (!item.allDay) return `${dayMonth(item.start)}, ${hm(item.start)} bis ${dayMonth(item.end)}, ${hm(item.end)}`;
	const last = new Date(item.end.getTime() - 1);
	return item.end <= nextDay(item.start) ? "ganztägig" : `${dayMonth(item.start)} bis ${dayMonth(last)}, ganztägig`;
}

function readExpanded(): boolean {
	try { return localStorage.getItem(EXPANDED) === "1"; } catch { return false; }
}

/**
 * Zeitraster für Tag, 3 Tage und Woche wie im Google Kalender, mit eigener Anordnung (siehe `util/calendarLayout`):
 * fast gleichzeitige Termine nebeneinander, spätere eingerückt darüber, zu viele als „+N“. Titel brechen nur an
 * Wortgrenzen um; ein zu langes Wort endet mit „…“. Kurze Termine einzeilig „Titel, 07:30“, längere mit Zeit darunter
 * und, wenn Platz ist, dem Ort. Ganztägige und mehrtägige Einträge als durchgehende Balken oben, Linie für jetzt.
 * Bedienung: Tippen bzw. Eingabe öffnet, Ziehen verschiebt (15 Minuten, auch auf andere Tage), der untere Rand ändert
 * die Dauer, Klick in eine freie Stelle legt an. Die ganztägige Leiste steht immer oben: aufklappbar, Balken lassen sich auf
 * andere Tage ziehen, ein Klick auf eine freie Stelle legt einen ganztägigen Termin an. Positionen und Farben werden nach dem Rendern per CSSOM gesetzt (CSP).
 * @namespace estrichone.control
 */
export default class TimeGrid extends Control {
	static readonly metadata: MetadataOptions = {
		properties: {
			days: { type: "object", defaultValue: [] },
			items: { type: "object", defaultValue: [] },
			/** Erste sichtbare Stunde beim Öffnen. */
			scrollHour: { type: "int", defaultValue: 7 },
		},
		events: {
			select: { parameters: { key: { type: "string" }, domRef: { type: "object" } } },
			create: { parameters: { start: { type: "object" }, end: { type: "object" }, allDay: { type: "boolean" }, domRef: { type: "object" } } },
			/** Rechtsklick auf einen Termin (Kontextmenü: Löschen, Farbe). */
			contextMenu: { parameters: { key: { type: "string" }, domRef: { type: "object" } } },
			move: { parameters: { key: { type: "string" }, start: { type: "object" }, end: { type: "object" }, resize: { type: "boolean" } } },
			more: { parameters: { day: { type: "object" }, keys: { type: "object" }, domRef: { type: "object" } } },
			dayPress: { parameters: { day: { type: "object" } } },
		},
	};

	private scrolled = false;
	private keepScroll: number | null = null;
	private observer: ResizeObserver | null = null;
	private nowTimer: ReturnType<typeof setInterval> | undefined;
	private drag: { key: string; el: HTMLElement; x: number; y: number; resize: boolean; bar: boolean; moved: boolean; dx: number; dy: number; height: number;
		width: number } | null = null;
	/** Während des Ziehens eintreffende Änderungen: erst nach dem Loslassen neu zeichnen, sonst reißt das Ziehen ab. */
	private renderLater = false;
	private expanded = readExpanded();
	/** Tag, für den „heute“ gezeichnet ist (Wechsel um Mitternacht). */
	private drawnOn = "";

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, control: TimeGrid): void {
			const days = control.days();
			const items = control.items();
			const today = new Date();
			rm.openStart("div", control);
			rm.class("eoTg");
			rm.attr("role", "region");
			rm.attr("aria-label", "Kalender, Zeitraster");
			rm.openEnd();

			// Kopf: Wochentag klein, Tageszahl groß, heute farbig.
			rm.openStart("div").class("eoTgHead").openEnd();
			rm.openStart("div").class("eoTgGutter").openEnd().close("div");
			for (const day of days) {
				const isToday = sameDay(day, today);
				rm.openStart("button").class("eoTgDay").attr("type", "button").attr("data-day", String(day.getTime()));
				if (isToday) rm.class("eoTgToday");
				rm.attr("aria-label", day.toLocaleDateString("de-DE", { weekday: "long", day: "numeric", month: "long" }) + (isToday ? ", heute" : ""));
				rm.openEnd();
				rm.openStart("span").class("eoTgDow").openEnd().text(day.toLocaleDateString("de-DE", { weekday: "short" }).replace(".", "").toUpperCase()).close("span");
				rm.openStart("span").class("eoTgNum").openEnd().text(String(day.getDate())).close("span");
				rm.close("button");
			}
			rm.close("div");

			// Ganztägige und mehrtägige Einträge als Balken.
			const header = items.filter((i) => inHeader(i) && days.some((d) => touches(i, d)));
			const laid = bars(header, days);
			const byKey = new Map(items.map((i) => [i.key, i]));
			const needed = laid.reduce((max, b) => Math.max(max, b.lane + 1), 0);
			const limit = control.expanded ? Math.max(LANES, needed) : LANES;
			if (days.length) {
				const { visible, hidden } = visibleBars(laid, days.length, limit);
				rm.openStart("div").class("eoTgAllDay").openEnd();
				rm.openStart("div").class("eoTgGutter").class("eoTgAllDayLabel").openEnd();
				rm.openStart("span").openEnd().text("Ganztägig").close("span");
				if (needed > LANES) {
					rm.openStart("button").class("eoTgExpand").attr("type", "button").attr("aria-expanded", String(control.expanded))
						.attr("aria-label", control.expanded ? "Ganztägige Termine zuklappen" : "Alle ganztägigen Termine zeigen")
						.attr("title", control.expanded ? "Zuklappen" : "Alle zeigen").openEnd().close("button");
				}
				rm.close("div");
				rm.openStart("div").class("eoTgBand").attr("data-lanes", String(Math.max(1, Math.min(limit, needed)))).openEnd();
				days.forEach((day, i) => {
					rm.openStart("div").class("eoTgBandDay").attr("data-day", String(day.getTime())).attr("data-first", String(i))
						.attr("title", "Ganztägigen Termin anlegen").openEnd().close("div");
				});
				for (const b of visible) {
					const item = byKey.get(b.key);
					if (!item) continue;
					rm.openStart("div").class("eoTgBar").attr("role", "button").attr("tabindex", "0").attr("data-key", item.key)
						.attr("data-first", String(b.first)).attr("data-last", String(b.last)).attr("data-lane", String(b.lane))
						.attr("data-color", item.color).attr("title", [item.title, barTime(item), item.text].filter(Boolean).join("\n"))
						.attr("aria-label", [item.title, barTime(item), item.text].filter(Boolean).join(", "));
					if (item.tentative) rm.class("eoTgTentative");
					if (item.editable) rm.class("eoTgEditable");
					// Beginnt vor bzw. endet nach dem gezeigten Zeitraum: Kante mit Pfeil statt Rundung.
					if (item.start < days[b.first]) rm.class("eoTgBefore");
					if (item.end > nextDay(days[b.last])) rm.class("eoTgAfter");
					rm.openEnd();
					if (!item.allDay && item.start >= days[b.first]) rm.openStart("span").class("eoTgBarTime").openEnd().text(`${hm(item.start)} `).close("span");
					rm.openStart("span").class("eoTgBarTitle").openEnd().text(item.title).close("span");
					rm.close("div");
				}
				days.forEach((day, i) => {
					const keys = hidden[i];
					if (!keys.length) return;
					rm.openStart("button").class("eoTgBandMore").attr("type", "button").attr("data-day", String(day.getTime()))
						.attr("data-first", String(i)).attr("data-lane", String(limit - 1)).attr("data-more", keys.join("|"))
						.attr("aria-label", `${keys.length} weitere ganztägige Einträge`).openEnd().text(`+${keys.length}`)
						.openStart("span").openEnd().text(" weitere").close("span").close("button");
				});
				rm.close("div");
				rm.close("div");
			}

			// Stunden und Tagesspalten.
			rm.openStart("div").class("eoTgScroll").openEnd();
			rm.openStart("div").class("eoTgBody").openEnd();
			rm.openStart("div").class("eoTgHours").attr("aria-hidden", "true").openEnd();
			for (let h = 0; h < 24; h++) rm.openStart("div").class("eoTgHour").openEnd().text(h ? `${pad(h)}:00` : "").close("div");
			rm.close("div");
			days.forEach((day) => {
				rm.openStart("div").class("eoTgCol").attr("data-day", String(day.getTime())).openEnd();
				const dayItems = items.filter((i) => !inHeader(i) && touches(i, day));
				for (const item of dayItems) {
					// Platz und Breite setzt onAfterRendering (Breite der Spalte erst dann bekannt).
					rm.openStart("div").class("eoTgTile").attr("role", "button").attr("tabindex", "0").attr("data-key", item.key)
						.attr("data-color", item.color).attr("title", [item.title, timeText(item, day), item.text].filter(Boolean).join("\n"))
						.attr("aria-label", [item.title, timeText(item, day), item.text].filter(Boolean).join(", "));
					if (item.tentative) rm.class("eoTgTentative");
					if (item.editable) rm.class("eoTgEditable");
					rm.openEnd();
					const minutes = Math.max(30, (Math.min(item.end.getTime(), nextDay(day).getTime()) - Math.max(item.start.getTime(), day.getTime())) / 60_000);
					// Einzeilig: „Titel, 07:30“.
					rm.openStart("div").class("eoTgOne").openEnd();
					rm.openStart("strong").openEnd().text(item.title).close("strong");
					rm.openStart("span").class("eoTgOneTime").openEnd().text(`, ${hm(item.start)}`).close("span");
					rm.close("div");
					// Mehrzeilig: Wörter einzeln, Umbruch nur zwischen den Wörtern.
					rm.openStart("div").class("eoTgTitle").openEnd();
					for (const word of item.title.split(/\s+/).filter(Boolean)) {
						rm.openStart("span").class("eoTgWord").openEnd().text(word).close("span");
						rm.text(" ");
					}
					rm.close("div");
					rm.openStart("div").class("eoTgTime").openEnd().text(timeText(item, day)).close("div");
					if (item.text && textLines(minutes) >= 3) rm.openStart("div").class("eoTgText").openEnd().text(item.text).close("div");
					if (item.editable) rm.openStart("div").class("eoTgResize").attr("aria-hidden", "true").openEnd().close("div");
					rm.close("div");
				}
				rm.close("div");
			});
			rm.openStart("div").class("eoTgNow").attr("aria-hidden", "true").openEnd().close("div");
			rm.close("div");
			rm.close("div");
			rm.close("div");
		},
	};

	days(): Date[] { return (this.getProperty("days") as Date[] | null) ?? []; }
	items(): GridItem[] { return (this.getProperty("items") as GridItem[] | null) ?? []; }

	invalidate(origin?: object): void {
		if (this.drag?.moved) {
			this.renderLater = true;
			return;
		}
		super.invalidate(origin as never);
	}

	/** Verschieben abgebrochen oder abgelehnt: gezogene Kachel an ihren Platz zurück (die Daten sind unverändert). */
	resetDrag(): void { this.invalidate(); }

	onBeforeRendering(): void {
		// Neu zeichnen (z. B. nach Laden der Termine) behält die Bildlaufposition.
		const scroll = this.getDomRef()?.querySelector<HTMLElement>(".eoTgScroll");
		if (scroll && this.scrolled) this.keepScroll = scroll.scrollTop;
		clearInterval(this.nowTimer);
		this.observer?.disconnect();
	}

	exit(): void {
		this.endDrag?.();
		clearInterval(this.nowTimer);
		this.observer?.disconnect();
	}

	onAfterRendering(): void {
		const root = this.getDomRef() as HTMLElement | null;
		if (!root) return;
		if (this.draft) {
			const col = root.querySelector<HTMLElement>(`.${this.draft.band ? "eoTgBandDay" : "eoTgCol"}[data-day="${this.draft.day}"]`);
			if (col) col.appendChild(this.draft.el);
			else this.draft = null;
		}
		this.place(root);
		const scroll = root.querySelector<HTMLElement>(".eoTgScroll");
		if (scroll && this.keepScroll !== null) {
			scroll.scrollTop = this.keepScroll;
			this.keepScroll = null;
		} else if (scroll) this.scrollToHour(scroll);
		this.drawnOn = new Date().toDateString();
		this.nowTimer = setInterval(() => {
			if (new Date().toDateString() !== this.drawnOn) this.invalidate();
			else this.placeNow(root);
		}, 60_000);
		root.onclick = (e) => this.onClickGrid(e);
		root.onkeydown = (e) => this.onKey(e);
		root.onpointerdown = (e) => this.onPointerDown(e);
		root.oncontextmenu = (e) => {
			const el = (e.target as HTMLElement | null)?.closest<HTMLElement>(".eoTgTile, .eoTgBar");
			if (!el?.dataset.key) return;
			e.preventDefault();
			this.fireEvent("contextMenu", { key: el.dataset.key, domRef: el });
		};
		if (typeof ResizeObserver !== "undefined" && scroll) {
			let last = scroll.clientWidth;
			this.observer = new ResizeObserver(() => {
				this.scrollToHour(scroll);
				if (Math.abs(scroll.clientWidth - last) > 8) {
					last = scroll.clientWidth;
					this.place(root);
				}
			});
			this.observer.observe(scroll);
		}
	}

	/** Einmalig auf den Morgen rollen, sobald der Bildlaufbereich eine Höhe hat. */
	private scrollToHour(scroll: HTMLElement): void {
		if (this.scrolled || scroll.clientHeight < 48 || scroll.scrollHeight <= scroll.clientHeight) return;
		scroll.scrollTop = (this.getProperty("scrollHour") as number) * HOUR;
		this.scrolled = true;
	}

	/** Lage aller Kacheln und Balken berechnen und setzen. */
	private place(root: HTMLElement): void {
		const days = this.days();
		const items = new Map(this.items().map((i) => [i.key, i]));
		// Kopf und Leiste enden dort, wo die Tagesspalten enden: Der Rollbalken nimmt nur dem Raster Breite.
		const scroll = root.querySelector<HTMLElement>(".eoTgScroll");
		const bar = scroll ? scroll.offsetWidth - scroll.clientWidth : 0;
		root.querySelectorAll<HTMLElement>(".eoTgHead, .eoTgAllDay").forEach((el) => { el.style.paddingRight = `${bar}px`; });
		const band = root.querySelector<HTMLElement>(".eoTgBand");
		if (band) {
			band.style.height = `${Number(band.dataset.lanes) * LANE + 4}px`;
			const width = 100 / days.length;
			band.querySelectorAll<HTMLElement>(".eoTgBar, .eoTgBandMore, .eoTgBandDay").forEach((el) => {
				const first = Number(el.dataset.first);
				const last = el.dataset.last ? Number(el.dataset.last) : first;
				if (el.classList.contains("eoTgBandDay")) {
					el.style.left = `${first * width}%`;
					el.style.width = `${width}%`;
					return;
				}
				el.style.left = `calc(${first * width}% + 2px)`;
				el.style.width = `calc(${(last - first + 1) * width}% - 4px)`;
				el.style.top = `${Number(el.dataset.lane) * LANE + 2}px`;
				const color = el.dataset.color;
				if (color && el.classList.contains("eoTgBar")) this.paint(el, color, items.get(el.dataset.key ?? "")?.tentative);
			});
		}
		root.querySelectorAll<HTMLElement>(".eoTgCol").forEach((col) => {
			const day = new Date(Number(col.dataset.day));
			const width = col.clientWidth || 120;
			col.querySelectorAll(".eoTgMore").forEach((el) => el.remove());
			const tiles = new Map(Array.from(col.querySelectorAll<HTMLElement>(".eoTgTile")).map((el) => [el.dataset.key ?? "", el]));
			const entries = Array.from(tiles.keys()).map((key) => items.get(key)).filter((i): i is GridItem => !!i);
			// Gleichzeitige Termine überlappen wie bei Google: mehr passen nebeneinander, bevor „+N“ erscheint.
			const placements = layoutDay(entries, day, maxColumns(width, OVERLAP_TILE_WIDTH, OVERLAP_MAX_COLUMNS), Math.min(0.2, 14 / width), OVERLAP_FACTOR);
			// Termine im „+N“ bleiben unsichtbar (vollständig in der Liste hinter „+N“).
			const placed = new Set(placements.filter((p) => !p.more.length).map((p) => p.key));
			tiles.forEach((el, key) => { el.style.display = placed.has(key) ? "" : "none"; });
			placements.forEach((p, index) => {
				const top = (p.startMinute / 60) * HOUR;
				const height = Math.max(18, ((p.endMinute - p.startMinute) / 60) * HOUR - 1);
				const tileWidth = p.width * width - 2;
				// Text nur im sichtbaren linken Teil, den die rechts darüberliegende Kachel nicht verdeckt.
				const visibleWidth = Math.min(tileWidth, p.visible * width - 2);
				let el = tiles.get(p.key);
				if (p.more.length) {
					const titles = p.more.map((k) => items.get(k)?.title ?? "").filter(Boolean);
					const button = document.createElement("button");
					button.type = "button";
					el = button;
					el.className = "eoTgMore";
					el.textContent = `+${p.more.length}`;
					el.title = titles.join("\n");
					el.setAttribute("aria-label", `${p.more.length} weitere Termine: ${titles.join(", ")}`);
					el.dataset.more = p.more.join("|");
					el.dataset.day = String(day.getTime());
					col.appendChild(el);
				}
				if (!el) return;
				el.style.top = `${top}px`;
				el.style.height = `${height}px`;
				el.style.left = `${p.left * width + 1}px`;
				el.style.width = `${Math.max(4, tileWidth)}px`;
				// „+N“ bleibt über eingerückten Terminen erreichbar.
				el.style.zIndex = String(p.more.length ? 500 : 1 + index);
				if (p.more.length) return;
				el.classList.toggle("eoTgCascade", p.depth > 0);
				const covered = tileWidth - visibleWidth > 1;
				el.classList.toggle("eoTgOverlap", p.columns > 1);
				el.style.paddingRight = covered ? `${Math.round(tileWidth - visibleWidth + 2)}px` : "";
				const item = items.get(p.key);
				if (item) this.paint(el, item.color, item.tentative);
				// Textform nach Höhe und Breite: nur Farbe, eine Zeile oder Titel mit Zeit (und Ort).
				const rows = Math.floor((height - 4) / 15);
				const single = textLines(p.endMinute - p.startMinute) === 1 || rows < 2;
				el.classList.toggle("eoTgColorOnly", visibleWidth < COLOR_ONLY_WIDTH);
				el.classList.toggle("eoTgSingle", single);
				el.classList.toggle("eoTgNarrow", visibleWidth < 70);
				const title = el.querySelector<HTMLElement>(".eoTgTitle");
				const time = el.querySelector<HTMLElement>(".eoTgTime");
				const text = el.querySelector<HTMLElement>(".eoTgText");
				const showTime = !single && visibleWidth >= 44;
				const showText = showTime && !!text && rows >= 4;
				if (time) time.hidden = !showTime;
				if (text) text.hidden = !showText;
				if (title) title.style.maxHeight = `${Math.max(1, rows - (showTime ? 1 : 0) - (showText ? 1 : 0)) * 15}px`;
			});
		});
		this.placeNow(root);
	}

	private paint(el: HTMLElement, color: string, tentative = false): void {
		const valid = /^#[0-9a-fA-F]{6}$/.test(color) ? color : "#0A6ED1";
		if (tentative) {
			el.style.background = "var(--sapList_Background)";
			el.style.borderColor = valid;
			el.style.color = "var(--sapTextColor)";
		} else {
			el.style.background = valid;
			el.style.color = textColorOn(valid);
		}
	}

	private placeNow(root: HTMLElement): void {
		const line = root.querySelector<HTMLElement>(".eoTgNow");
		if (!line) return;
		const now = new Date();
		const index = this.days().findIndex((d) => sameDay(d, now));
		line.hidden = index < 0;
		if (index < 0) return;
		const col = root.querySelectorAll<HTMLElement>(".eoTgCol")[index];
		if (!col) return;
		line.style.top = `${((now.getHours() * 60 + now.getMinutes()) / 60) * HOUR}px`;
		line.style.left = `${col.offsetLeft}px`;
		line.style.width = `${col.clientWidth}px`;
	}

	private target(e: Event): HTMLElement | null {
		return (e.target as HTMLElement | null)?.closest<HTMLElement>(".eoTgTile, .eoTgBar, .eoTgMore, .eoTgBandMore, .eoTgDay, .eoTgExpand") ?? null;
	}

	private activate(el: HTMLElement): void {
		if (el.classList.contains("eoTgExpand")) {
			this.expanded = !this.expanded;
			try { localStorage.setItem(EXPANDED, this.expanded ? "1" : "0"); } catch { /* privater Modus */ }
			this.invalidate();
			return;
		}
		if (el.classList.contains("eoTgMore") || el.classList.contains("eoTgBandMore")) {
			this.fireEvent("more", { day: new Date(Number(el.dataset.day)), keys: (el.dataset.more ?? "").split("|"), domRef: el });
		} else if (el.classList.contains("eoTgDay")) {
			this.fireEvent("dayPress", { day: new Date(Number(el.dataset.day)) });
		} else if (el.dataset.key) {
			this.fireEvent("select", { key: el.dataset.key, domRef: el });
		}
	}

	private onClickGrid(e: MouseEvent): void {
		if (this.suppressClick) {
			this.suppressClick = false;
			return;
		}
		const el = this.target(e);
		if (el) {
			this.activate(el);
			return;
		}
		// Freie Stelle in der ganztägigen Leiste: ganztägiger Termin an diesem Tag.
		const cell = (e.target as HTMLElement | null)?.closest<HTMLElement>(".eoTgBandDay");
		if (cell) {
			const start = new Date(Number(cell.dataset.day));
			this.clearDraft();
			const draft = document.createElement("div");
			draft.className = "eoTgDraft eoTgBandDraft";
			draft.textContent = "(Kein Titel)";
			cell.appendChild(draft);
			this.draft = { el: draft, day: cell.dataset.day ?? "", band: true };
			this.fireEvent("create", { start, end: nextDay(start), allDay: true, domRef: draft });
			return;
		}
		// Freie Stelle: neuer Termin zur halben Stunde, eine Stunde lang; Platzhalter „(Kein Titel)“ bis gespeichert oder verworfen.
		const col = (e.target as HTMLElement | null)?.closest<HTMLElement>(".eoTgCol");
		if (!col) return;
		const minutes = Math.min(23 * 60 + 30, Math.max(0, Math.floor(((e.clientY - col.getBoundingClientRect().top) / HOUR) * 2) * 30));
		const day = new Date(Number(col.dataset.day));
		const start = new Date(day.getFullYear(), day.getMonth(), day.getDate(), 0, minutes);
		const end = new Date(day.getFullYear(), day.getMonth(), day.getDate(), 0, minutes + 60);
		this.fireEvent("create", { start, end, allDay: false, domRef: this.showDraft(col, start, end) });
	}

	/** Platzhalter für einen neuen Termin in der Spalte (ersetzt einen vorherigen). */
	private showDraft(col: HTMLElement, start: Date, end: Date): HTMLElement {
		this.clearDraft();
		const draft = document.createElement("div");
		draft.className = "eoTgDraft";
		const from = start.getHours() * 60 + start.getMinutes();
		const to = Math.max(from + 15, end.getDate() !== start.getDate() ? 24 * 60 : end.getHours() * 60 + end.getMinutes());
		draft.style.top = `${(from / 60) * HOUR}px`;
		draft.style.height = `${Math.max(18, ((to - from) / 60) * HOUR - 1)}px`;
		const pad = (n: number) => String(n).padStart(2, "0");
		draft.textContent = `(Kein Titel), ${pad(start.getHours())}:${pad(start.getMinutes())} bis ${pad(end.getHours())}:${pad(end.getMinutes())}`;
		col.appendChild(draft);
		this.draft = { el: draft, day: col.dataset.day ?? "", band: false };
		return draft;
	}

	/** Platzhalter entfernen (Schnellerfassung geschlossen). */
	clearDraft(): void {
		this.draft = null;
		this.getDomRef()?.querySelectorAll(".eoTgDraft").forEach((el) => el.remove());
	}

	/**
	 * Offener Platzhalter: dasselbe Element bleibt erhalten, wenn das Raster neu gezeichnet wird (z. B. neue Termine vom
	 * Server), sonst verliert die Schnellerfassung ihren Anker und schließt sich.
	 */
	private draft: { el: HTMLElement; day: string; band: boolean } | null = null;

	private suppressClick = false;

	private onKey(e: KeyboardEvent): void {
		if (e.key !== "Enter" && e.key !== " ") return;
		const el = this.target(e);
		if (!el || el.tagName === "BUTTON") return;
		e.preventDefault();
		this.activate(el);
	}

	private onPointerDown(e: PointerEvent): void {
		if (e.button !== 0) return;
		const el = (e.target as HTMLElement | null)?.closest<HTMLElement>(".eoTgTile.eoTgEditable, .eoTgBar.eoTgEditable");
		if (!el) {
			this.selectRange(e);
			return;
		}
		this.endDrag?.();
		const bar = el.classList.contains("eoTgBar");
		const width = bar ? (el.closest<HTMLElement>(".eoTgBand")?.clientWidth ?? 0) / (this.days().length || 1) : el.closest<HTMLElement>(".eoTgCol")?.clientWidth ?? 0;
		this.drag = { key: el.dataset.key ?? "", el, x: e.clientX, y: e.clientY, resize: !!(e.target as HTMLElement).closest(".eoTgResize"), bar, moved: false,
			dx: 0, dy: 0, height: el.offsetHeight, width: width || 1 };
		const move = (ev: PointerEvent) => this.onPointerMove(ev);
		const up = (ev: PointerEvent) => {
			this.endDrag = null;
			stop();
			this.onPointerUp(ev);
		};
		// Abbruch durch das System (Wischen auf dem Tablet, Fensterwechsel) oder mit Escape: nichts verschieben.
		const cancel = () => {
			this.endDrag = null;
			stop();
			const moved = !!this.drag?.moved;
			this.drag = null;
			this.renderLater = false;
			if (moved) this.invalidate();
		};
		const key = (ev: KeyboardEvent) => {
			if (ev.key !== "Escape" || !this.drag?.moved) return;
			ev.stopPropagation();
			this.suppressNext();
			cancel();
		};
		const stop = () => {
			window.removeEventListener("pointermove", move);
			window.removeEventListener("pointerup", up);
			window.removeEventListener("pointercancel", cancel);
			window.removeEventListener("blur", cancel);
			window.removeEventListener("keydown", key, true);
		};
		this.endDrag = cancel;
		window.addEventListener("pointermove", move);
		window.addEventListener("pointerup", up);
		window.addEventListener("pointercancel", cancel);
		window.addEventListener("blur", cancel);
		window.addEventListener("keydown", key, true);
	}

	/** Bricht ein laufendes Ziehen ab und räumt die Ereignisse am Fenster auf. */
	private endDrag: (() => void) | null = null;

	/** Der Klick, den der Browser nach dem Loslassen auslöst, öffnet nichts; bleibt er aus, gilt der nächste Klick wieder. */
	private suppressNext(): void {
		this.suppressClick = true;
		setTimeout(() => { this.suppressClick = false; }, 0);
	}

	/** Ziehen auf freier Fläche: Zeitraum in Viertelstunden aufziehen, beim Loslassen neuer Termin mit diesem Zeitraum. */
	private selectRange(e: PointerEvent): void {
		const target = e.target as HTMLElement | null;
		const col = target?.closest<HTMLElement>(".eoTgCol");
		if (!col || target?.closest(".eoTgTile, .eoTgMore")) return;
		const top = col.getBoundingClientRect().top;
		const quarter = (y: number) => Math.min(24 * 4, Math.max(0, Math.round(((y - top) / HOUR) * 4)));
		const anchor = Math.min(24 * 4 - 1, Math.floor(((e.clientY - top) / HOUR) * 4));
		const day = new Date(Number(col.dataset.day));
		const at = (q: number) => new Date(day.getFullYear(), day.getMonth(), day.getDate(), 0, q * 15);
		let range: [number, number] | null = null;
		let draft: HTMLElement | null = null;
		const move = (ev: PointerEvent) => {
			if (!range && Math.abs(ev.clientY - e.clientY) < 8) return;
			const current = quarter(ev.clientY);
			range = current > anchor ? [anchor, current] : [current, anchor + 1];
			if (range[1] - range[0] < 1) range = [range[0], range[0] + 1];
			draft = this.showDraft(col, at(range[0]), at(range[1]));
		};
		const stop = () => {
			window.removeEventListener("pointermove", move);
			window.removeEventListener("pointerup", up);
			window.removeEventListener("pointercancel", cancel);
		};
		const cancel = () => {
			stop();
			if (draft) this.clearDraft();
		};
		const up = () => {
			stop();
			if (!range || !draft) return;
			this.suppressNext();
			this.fireEvent("create", { start: at(range[0]), end: at(range[1]), allDay: false, domRef: draft });
		};
		window.addEventListener("pointermove", move);
		window.addEventListener("pointerup", up);
		window.addEventListener("pointercancel", cancel);
	}

	private onPointerMove(e: PointerEvent): void {
		const d = this.drag;
		if (!d) return;
		const dx = e.clientX - d.x;
		const dy = e.clientY - d.y;
		if (!d.moved && Math.hypot(dx, dy) < 5) return;
		d.moved = true;
		d.dy = d.bar ? 0 : Math.round(dy / (HOUR / 4)) * (HOUR / 4);
		d.dx = d.resize ? 0 : Math.round(dx / d.width) * d.width;
		d.el.classList.add("eoTgDragging");
		if (d.resize) d.el.style.height = `${Math.max(HOUR / 4, d.height + d.dy)}px`;
		else d.el.style.transform = `translate(${d.dx}px, ${d.dy}px)`;
	}

	private onPointerUp(e: PointerEvent): void {
		const d = this.drag;
		this.drag = null;
		if (!d?.moved) return;
		this.suppressNext();
		e.preventDefault();
		if (this.renderLater) {
			this.renderLater = false;
			this.invalidate();
		}
		const item = this.items().find((i) => i.key === d.key);
		const minutes = (d.dy / HOUR) * 60;
		const days = Math.round(d.dx / d.width);
		// Losgelassen, wo es angefangen hat: zurück an den Platz, kein Speichern.
		if (!item || (!minutes && !days)) {
			this.invalidate();
			return;
		}
		const shift = (date: Date, m: number, dd: number) => new Date(date.getFullYear(), date.getMonth(), date.getDate() + dd, date.getHours(), date.getMinutes() + m);
		const start = d.resize ? item.start : shift(item.start, minutes, days);
		const end = shift(item.end, minutes, d.resize ? 0 : days);
		if (end <= start) {
			this.invalidate();
			return;
		}
		this.fireEvent("move", { key: item.key, start, end, resize: d.resize });
	}
}
