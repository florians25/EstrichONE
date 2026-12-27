/**
 * Anordnung im Zeitraster wie im Google Kalender (gleiche Regeln wie `CalendarDayLayout` in den Apps):
 * - Fast gleichzeitig beginnende Termine (weniger als 45 Minuten Abstand) stehen in Spalten nebeneinander.
 * - Ein deutlich später beginnender, überlappender Termin wird leicht eingerückt darübergelegt (Kaskade): Der Titel des
 *   unteren Termins bleibt oben sichtbar, der spätere bleibt breit und lesbar.
 * - Mehr Spalten, als lesbar breit bleiben, werden zu „+N“ zusammengefasst.
 * - Optional (Web, breite Spalten): gleichzeitige Termine überlappen sich wie bei Google. Jede Kachel ist etwa 1,6-mal so
 *   breit wie ihr Spaltenanteil (höchstens bis zum rechten Rand), weiter rechts liegende Kacheln liegen oben. Sichtbar bleibt
 *   mindestens der Spaltenanteil (`visible`), so passen deutlich mehr gleichzeitige Termine hin, bevor „+N“ erscheint.
 */

export interface LayoutInput { key: string; start: Date; end: Date }

export interface Placement {
	key: string;
	startMinute: number;
	endMinute: number;
	column: number;
	columns: number;
	span: number;
	/** Lage in der Tagesspalte als Anteil der Breite. */
	left: number;
	width: number;
	/** Sichtbarer linker Teil (Spaltenanteil); ohne Überlappung gleich `width`. */
	visible: number;
	/** Kaskadenebene: höhere Ebenen liegen darüber. */
	depth: number;
	/** Nicht leer: Sammelkachel „+N“. */
	more: string[];
}

export const MINIMUM_MINUTES = 30;
export const MINIMUM_TILE_WIDTH = 48;
export const COLOR_ONLY_WIDTH = 24;
export const MAXIMUM_COLUMNS = 4;
export const CASCADE_MINUTES = 45;
export const CASCADE_INDENT = 0.12;
/** Überlappung im Web: Kachelbreite als Vielfaches des Spaltenanteils. */
export const OVERLAP_FACTOR = 1.6;
/** Überlappung: kleinste sichtbare Breite einer Kachel (px), darunter „+N“. */
export const OVERLAP_TILE_WIDTH = 28;
export const OVERLAP_MAX_COLUMNS = 8;
const MAXIMUM_INDENT = 0.5;

/** Spalten, die in eine Tagesspalte der Breite `width` (px) lesbar passen (mindestens 2: eine Kachel und „+N“). */
export function maxColumns(width: number, minimum = MINIMUM_TILE_WIDTH, maximum = MAXIMUM_COLUMNS): number {
	return Math.min(maximum, Math.max(2, Math.floor(width / minimum)));
}

/** Textzeilen nach Dauer: unter 45 Minuten eine Zeile („Titel, 9:00“), bis 90 Minuten Titel und Zeit, sonst auch der Ort. */
export function textLines(minutes: number): number {
	return minutes < 45 ? 1 : minutes < 90 ? 2 : 3;
}

interface Item { key: string; start: number; end: number; visualEnd: number }

class Group {
	readonly members: [Item, number][] = [];
	readonly columnEnds: number[] = [];
	constructor(readonly left: number, readonly depth: number) {}

	add(item: Item): void {
		const index = this.columnEnds.findIndex((end) => end <= item.start);
		if (index >= 0) {
			this.columnEnds[index] = item.visualEnd;
			this.members.push([item, index]);
		} else {
			this.columnEnds.push(item.visualEnd);
			this.members.push([item, this.columnEnds.length - 1]);
		}
	}
}

/**
 * Termine eines Tages (`day` = Tagesbeginn) anordnen; Ergebnis in Zeichenreihenfolge (Kaskaden zuletzt, also oben; innerhalb
 * einer Ebene weiter rechts liegende Spalten später). `overlap` > 1 lässt gleichzeitige Termine überlappen (siehe oben).
 */
export function layoutDay(entries: LayoutInput[], day: Date, limit = Number.POSITIVE_INFINITY, indent = CASCADE_INDENT, overlap = 1): Placement[] {
	const dayStart = new Date(day.getFullYear(), day.getMonth(), day.getDate()).getTime();
	const dayEnd = new Date(day.getFullYear(), day.getMonth(), day.getDate() + 1).getTime();
	const items: Item[] = entries
		.filter((e) => e.start.getTime() < dayEnd && (e.end.getTime() > dayStart || (e.end.getTime() <= e.start.getTime() && e.start.getTime() >= dayStart)))
		.map((e) => {
			// Minuten nach der Uhr, damit Kachel und Uhrzeit auch am Tag der Zeitumstellung übereinstimmen.
			const start = e.start.getTime() <= dayStart ? 0 : e.start.getHours() * 60 + e.start.getMinutes();
			const end = e.end.getTime() >= dayEnd ? 24 * 60 : Math.max(start, e.end.getTime() <= dayStart ? 0 : e.end.getHours() * 60 + e.end.getMinutes());
			return { key: e.key, start, end, visualEnd: Math.min(24 * 60, Math.max(end, start + MINIMUM_MINUTES)) };
		})
		.sort((a, b) => a.start - b.start || b.visualEnd - a.visualEnd || (a.key < b.key ? -1 : a.key > b.key ? 1 : 0));

	const groups: Group[] = [];
	const placed: [Item, Group][] = [];
	for (const item of items) {
		const active = placed.filter(([other]) => other.visualEnd > item.start);
		const recent = active.filter(([other]) => item.start - other.start < CASCADE_MINUTES);
		let group: Group;
		if (!active.length) {
			group = new Group(0, 0);
			groups.push(group);
		} else if (recent.length) {
			group = recent.reduce((best, next) => (next[0].start > best[0].start || (next[0].start === best[0].start && next[1].depth > best[1].depth) ? next : best))[1];
		} else {
			group = new Group(Math.min(MAXIMUM_INDENT, Math.max(...active.map(([, g]) => g.left)) + indent), Math.max(...active.map(([, g]) => g.depth)) + 1);
			groups.push(group);
		}
		group.add(item);
		placed.push([item, group]);
	}

	const result: Placement[] = [];
	for (const group of groups) {
		const groupWidth = 1 - group.left;
		const needed = group.columnEnds.length;
		const cap = Number.isFinite(limit) ? Math.max(2, Math.floor(limit * groupWidth + 0.01)) : Number.POSITIVE_INFINITY;
		const visibleColumns = needed > cap ? cap - 1 : needed;
		const columns = needed > cap ? cap : needed;
		const shown = group.members.filter(([, column]) => column < visibleColumns);
		const hidden = group.members.filter(([, column]) => column >= visibleColumns).map(([item]) => item).sort((a, b) => a.start - b.start);
		const moreGroups: Item[][] = [];
		for (const item of hidden) {
			const last = moreGroups[moreGroups.length - 1];
			if (last && item.start < Math.max(...last.map((x) => x.visualEnd))) last.push(item);
			else moreGroups.push([item]);
		}
		const ranges = moreGroups.map((list) => [Math.min(...list.map((x) => x.start)), Math.max(...list.map((x) => x.visualEnd))] as const);
		const unit = groupWidth / columns;
		for (const [item, column] of shown) {
			let span = 1;
			while (column + span < columns) {
				const next = column + span;
				const blocked = next >= visibleColumns
					? ranges.some(([from, to]) => from < item.visualEnd && to > item.start)
					: shown.some(([other, otherColumn]) => otherColumn === next && other.start < item.visualEnd && other.visualEnd > item.start);
				if (blocked) break;
				span++;
			}
			const left = group.left + column * unit;
			const visible = span * unit;
			const width = overlap > 1 ? Math.max(visible, Math.min(visible * overlap, 1 - left)) : visible;
			result.push({ key: item.key, startMinute: item.start, endMinute: item.visualEnd, column, columns, span,
				left, width, visible, depth: group.depth, more: [] });
		}
		moreGroups.forEach((list, index) => {
			const [from, to] = ranges[index];
			result.push({ key: `more:${dayStart}:${from}`, startMinute: from, endMinute: to, column: visibleColumns, columns, span: 1,
				left: group.left + visibleColumns * unit, width: unit, visible: unit, depth: group.depth, more: list.map((x) => x.key) });
		});
	}
	return result.sort((a, b) => a.depth - b.depth || (overlap > 1 ? a.column - b.column : 0) || a.startMinute - b.startMinute);
}

export interface Bar { key: string; first: number; last: number; lane: number }

/**
 * Ganztägige Leiste: höchstens `limit` Zeilen. Passt an einem Tag nicht alles hinein, bleibt dort die letzte Zeile frei für „+N“.
 * `hidden` = verborgene Einträge je Tag.
 */
export function visibleBars(laid: Bar[], days: number, limit: number): { visible: Bar[]; hidden: string[][] } {
	const at = (b: Bar, day: number) => b.first <= day && b.last >= day;
	const range = Array.from({ length: days }, (_, i) => i);
	const overflowing = range.map((i) => laid.some((b) => at(b, i) && b.lane >= limit));
	const visible = laid.filter((b) => b.lane < limit - 1 || (b.lane === limit - 1 && !overflowing.slice(b.first, b.last + 1).some(Boolean)));
	return { visible, hidden: range.map((i) => laid.filter((b) => at(b, i) && !visible.includes(b)).map((b) => b.key)) };
}

/** Letzter Tag eines ganztägigen Termins; das Ende ist der Beginn des Folgetags (auch bei Zeitumstellung). */
export function lastDayOf(end: Date): Date {
	return new Date(end.getFullYear(), end.getMonth(), end.getDate() - 1, end.getHours(), end.getMinutes());
}

/** Balken in einer Reihe von Tagen: mehrtägige laufen durch, Einzeltage darunter. `days` = Tagesanfänge. */
export function bars(entries: (LayoutInput & { title: string; allDay: boolean })[], days: Date[]): Bar[] {
	const spans = entries.map((e) => {
		const touched = days.map((d, i) => {
			const s = d.getTime();
			const n = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1).getTime();
			return e.start.getTime() < n && (e.end.getTime() > s || (e.end.getTime() <= e.start.getTime() && e.start.getTime() >= s)) ? i : -1;
		}).filter((i) => i >= 0);
		return touched.length ? { e, first: touched[0], last: touched[touched.length - 1] } : null;
	}).filter((x): x is { e: LayoutInput & { title: string; allDay: boolean }; first: number; last: number } => !!x)
		.sort((a, b) => (b.last - b.first) - (a.last - a.first) || Number(b.e.allDay) - Number(a.e.allDay) || a.first - b.first
			|| a.e.start.getTime() - b.e.start.getTime() || a.e.title.localeCompare(b.e.title, "de"));
	const lanes: [number, number][][] = [];
	return spans.map(({ e, first, last }) => {
		let lane = lanes.findIndex((taken) => !taken.some(([f, l]) => f <= last && first <= l));
		if (lane < 0) {
			lanes.push([]);
			lane = lanes.length - 1;
		}
		lanes[lane].push([first, last]);
		return { key: e.key, first, last, lane };
	});
}

function luminance(hex: string): number | null {
	const m = /^#?([0-9a-f]{6})$/i.exec(hex.trim());
	if (!m) return null;
	const value = parseInt(m[1], 16);
	const channel = (shift: number) => {
		const c = ((value >> shift) & 0xff) / 255;
		return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
	};
	return 0.2126 * channel(16) + 0.7152 * channel(8) + 0.0722 * channel(0);
}

/** Kontrastverhältnis nach WCAG. */
export function contrastRatio(first: string, second: string): number {
	const a = luminance(first);
	const b = luminance(second);
	if (a === null || b === null) return 1;
	return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
}

/** Schrift auf einer Kalenderfarbe: dunkel oder weiß, was nach WCAG besser lesbar ist. */
export function textColorOn(hex: string): string {
	return contrastRatio(hex, "#1D1D1F") > contrastRatio(hex, "#FFFFFF") ? "#1D1D1F" : "#FFFFFF";
}
