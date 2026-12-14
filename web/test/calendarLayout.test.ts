import { describe, expect, it } from "vitest";
import { bars, CASCADE_INDENT, contrastRatio, layoutDay, maxColumns, textColorOn, textLines } from "../webapp/util/calendarLayout";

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
