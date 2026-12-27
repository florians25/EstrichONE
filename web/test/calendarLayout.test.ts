import { describe, expect, it } from "vitest";
import { bars, CASCADE_INDENT, contrastRatio, lastDayOf, layoutDay, maxColumns, OVERLAP_FACTOR, OVERLAP_MAX_COLUMNS, OVERLAP_TILE_WIDTH, textColorOn, textLines, visibleBars } from "../webapp/util/calendarLayout";

const day = new Date(2026, 11, 14);
const at = (h: number, m = 0, d = 14) => new Date(2026, 11, d, h, m);
const e = (key: string, from: Date, to: Date) => ({ key, start: from, end: to });

describe("Kalender: Anordnung im Zeitraster wie im Google Kalender", () => {
	it("legt spätere Termine eingerückt über den langen, kurze stehen daneben", () => {
		const placements = layoutDay([e("lang", at(12), at(15)), e("kurz", at(12, 30), at(13, 30)), e("spaet", at(14, 5), at(15, 5))], day);
		const by = Object.fromEntries(placements.map((p) => [p.key, p]));
		expect(by.lang.left).toBe(0);
		expect(by.lang.width).toBe(0.5);
		expect(by.kurz.left).toBe(0.5);
		expect(by.spaet.depth).toBe(1);
		expect(by.spaet.left).toBe(CASCADE_INDENT);
		expect(by.spaet.width).toBeCloseTo(1 - CASCADE_INDENT);
		expect(placements[placements.length - 1].key).toBe("spaet");
	});

	it("stapelt mehrere kürzere Termine in einem langen mit gleichem Einzug", () => {
		const placements = layoutDay([e("fahrt", at(8, 9), at(13, 46)), e("a", at(9), at(9, 50)), e("b", at(10, 30), at(10, 45)), e("c", at(11), at(12, 30))], day, 4, 0.1);
		const by = Object.fromEntries(placements.map((p) => [p.key, p]));
		expect(by.fahrt.width).toBe(1);
		for (const key of ["a", "b", "c"]) {
			expect(by[key].depth).toBe(1);
			expect(by[key].left).toBe(0.1);
		}
		expect(by.b.endMinute - by.b.startMinute).toBe(30);
	});

	it("fasst zu viele parallele Termine zu „+N“ zusammen", () => {
		const five = [1, 2, 3, 4, 5].map((i) => e(`t${i}`, at(9), at(10)));
		const placements = layoutDay(five, day, 3);
		expect(placements.filter((p) => !p.more.length)).toHaveLength(2);
		expect(placements.find((p) => p.more.length)?.more).toHaveLength(3);
		expect(layoutDay(five, day).every((p) => p.columns === 5)).toBe(true);
		expect(maxColumns(150)).toBe(3);
		expect(maxColumns(30)).toBe(2);
		expect(textLines(30)).toBe(1);
		expect(textLines(120)).toBe(3);
	});

	it("legt gleichzeitige Termine überlappend wie bei Google: breiter als der Anteil, rechte oben, mehr Platz vor „+N“", () => {
		const five = [1, 2, 3, 4, 5].map((i) => e(`t${i}`, at(9, i * 5), at(11)));
		// Wochenspalte von 150 px: bisher drei Spalten (eine davon „+N“), überlappend fünf sichtbare Kacheln.
		expect(maxColumns(150)).toBe(3);
		const limit = maxColumns(150, OVERLAP_TILE_WIDTH, OVERLAP_MAX_COLUMNS);
		expect(limit).toBe(5);
		const placements = layoutDay(five, day, limit, CASCADE_INDENT, OVERLAP_FACTOR);
		expect(placements.filter((p) => p.more.length)).toHaveLength(0);
		const byKey = new Map(placements.map((p) => [p.key, p]));
		const unit = 1 / 5;
		for (const [index, key] of ["t1", "t2", "t3", "t4", "t5"].entries()) {
			const p = byKey.get(key)!;
			expect(p.column).toBe(index);
			expect(p.left).toBeCloseTo(index * unit);
			// Sichtbarer Teil ist der Spaltenanteil, die Kachel selbst etwa 1,6-mal so breit, höchstens bis zum rechten Rand.
			expect(p.visible).toBeCloseTo(unit);
			expect(p.width).toBeCloseTo(Math.min(unit * OVERLAP_FACTOR, 1 - index * unit));
			expect(p.left + p.width).toBeLessThanOrEqual(1 + 1e-9);
		}
		// Zeichenreihenfolge: weiter rechts liegende Kacheln zuletzt, also oben.
		expect(placements.map((p) => p.key)).toEqual(["t1", "t2", "t3", "t4", "t5"]);
		// Ohne Überlappung (Apps, Telefon) bleibt alles wie bisher: Breite gleich Spaltenanteil.
		expect(layoutDay(five, day).every((p) => p.width === p.visible)).toBe(true);
		// Sehr viele gleichzeitige Termine: erst unter rund 28 px sichtbarer Breite wird zu „+N“ zusammengefasst.
		const twelve = Array.from({ length: 12 }, (_, i) => e(`m${i}`, at(9), at(10)));
		const crowded = layoutDay(twelve, day, maxColumns(150, OVERLAP_TILE_WIDTH, OVERLAP_MAX_COLUMNS), CASCADE_INDENT, OVERLAP_FACTOR);
		expect(crowded.filter((p) => !p.more.length)).toHaveLength(4);
		expect(crowded.find((p) => p.more.length)?.more).toHaveLength(8);
	});

	it("lässt mehrtägige Balken durchlaufen und wählt Schrift mit Kontrast", () => {
		const week = [0, 1, 2, 3, 4, 5, 6].map((i) => new Date(2026, 11, 14 + i));
		const result = bars([
			{ key: "urlaub", title: "Urlaub", allDay: true, start: at(0), end: at(0, 0, 15) },
			{ key: "messe", title: "Messe", allDay: true, start: at(0), end: at(0, 0, 17) },
			{ key: "spaeter", title: "Später", allDay: true, start: at(0, 0, 18), end: at(0, 0, 19) },
		], week);
		const by = Object.fromEntries(result.map((b) => [b.key, b]));
		expect(by.messe).toEqual({ key: "messe", first: 0, last: 2, lane: 0 });
		expect(by.urlaub.lane).toBe(1);
		expect(by.spaeter.lane).toBe(0);
		expect(textColorOn("#F5C518")).toBe("#1D1D1F");
		expect(textColorOn("#0A6ED1")).toBe("#FFFFFF");
		expect(contrastRatio("#0A6ED1", "#FFFFFF")).toBeGreaterThan(4.5);
	});
});

describe("Kalender: ganztägige Leiste und Zeitumstellung", () => {
	const week = Array.from({ length: 7 }, (_, i) => new Date(2026, 11, 14 + i));
	const full = (key: string, from: number, to: number) => ({ key, title: key, allDay: true, start: new Date(2026, 11, from), end: new Date(2026, 11, to + 1) });

	it("lässt mehrtägige Balken durchlaufen und fasst nur volle Tage zu „+N“ zusammen", () => {
		const laid = bars([full("messe", 14, 18), full("a", 15, 15), full("b", 15, 15), full("c", 15, 15), full("d", 17, 17)], week);
		expect(laid.find((b) => b.key === "messe")).toEqual({ key: "messe", first: 0, last: 4, lane: 0 });
		const three = visibleBars(laid, 7, 3);
		expect(three.visible.map((b) => b.key).sort()).toEqual(["a", "d", "messe"]);
		expect(three.hidden.map((keys) => keys.length)).toEqual([0, 2, 0, 0, 0, 0, 0]);
		const all = visibleBars(laid, 7, 4);
		expect(all.visible).toHaveLength(5);
		expect(all.hidden.flat()).toHaveLength(0);
	});

	it("zeigt Termine an den Tagen der Zeitumstellung zur richtigen Uhrzeit", () => {
		for (const [month, date] of [[2, 29], [9, 25]]) {
			const [p] = layoutDay([e("t", new Date(2026, month, date, 8), new Date(2026, month, date, 10, 30))], new Date(2026, month, date));
			expect([p.startMinute, p.endMinute]).toEqual([480, 630]);
			expect(lastDayOf(new Date(2026, month, date + 1)).getDate()).toBe(date);
		}
	});
});
