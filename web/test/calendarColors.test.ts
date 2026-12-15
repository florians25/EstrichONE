import { describe, expect, it } from "vitest";
import { assignmentMove, assignmentProblem, assignmentRequest, colorName, palette, planningLegend, readableContrast,
	type CalendarAssignmentInput } from "../webapp/util/calendarColors";

const input = (patch: Partial<CalendarAssignmentInput> = {}): CalendarAssignmentInput => ({
	bauakteId: "akte-1", kind: "Estrich", day: "2026-12-21", allDay: false, startTime: "07:00:00", endTime: "15:30:00",
	activity: " Estrich einbringen EG ", crewId: null, userIds: ["u1", "u2", "u1"], resourceIds: [], notes: "  ",
	...patch,
});

describe("Kalender: Farbpalette", () => {
	it("hat zwölf verschiedene Farben mit Namen", () => {
		expect(palette).toHaveLength(12);
		expect(new Set(palette.map((p) => p.key.toUpperCase())).size).toBe(12);
		expect(colorName("#0064d9")).toBe("Blau");
		expect(colorName("#123456")).toBe("#123456");
	});

	it("ist mit heller oder dunkler Schrift nach WCAG AA lesbar", () => {
		for (const p of palette) expect(readableContrast(p.key), p.text).toBeGreaterThanOrEqual(4.5);
	});
});

describe("Kalender: Einsatz verschieben", () => {
	const start = new Date(2026, 11, 22, 8, 0);
	const end = new Date(2026, 11, 22, 12, 30);

	it("übernimmt Tag, Beginn und Ende", () => {
		expect(assignmentMove({ allDay: false, startTime: "07:00:00", endTime: "11:30:00" }, start, end))
			.toEqual({ day: "2026-12-22", startTime: "08:00:00", endTime: "12:30:00" });
	});

	it("lässt ganztägige Einsätze ohne Uhrzeit", () => {
		expect(assignmentMove({ allDay: true }, new Date(2026, 11, 23), new Date(2026, 11, 24)))
			.toEqual({ day: "2026-12-23", startTime: null, endTime: null });
	});

	it("behält ein offenes Ende beim Verschieben, setzt es beim Ändern der Dauer", () => {
		expect(assignmentMove({ allDay: false, startTime: "07:00:00", endTime: null }, start, end).endTime).toBeNull();
		expect(assignmentMove({ allDay: false, startTime: "07:00:00", endTime: null }, start, end, true).endTime).toBe("12:30:00");
	});
});

describe("Kalender: Einsatz anlegen", () => {
	it("verlangt Bauakte, Tätigkeit und Besetzung", () => {
		expect(assignmentProblem(input())).toBeNull();
		expect(assignmentProblem(input({ bauakteId: null }))).toContain("Bauakte");
		expect(assignmentProblem(input({ activity: " " }))).toContain("Tätigkeit");
		expect(assignmentProblem(input({ userIds: [] }))).toContain("Mitarbeiter");
		expect(assignmentProblem(input({ userIds: [], crewId: "crew-1" }))).toBeNull();
		expect(assignmentProblem(input({ endTime: "06:00:00" }))).toContain("Ende");
	});

	it("baut denselben Einsatz wie die Plantafel mit Tagesbesetzung", () => {
		const body = assignmentRequest(input());
		expect(body).toMatchObject({ bauakteId: "akte-1", day: "2026-12-21", startTime: "07:00:00", endTime: "15:30:00", activity: "Estrich einbringen EG",
			staffUserIds: ["u1", "u2"], userIds: [], notes: null, crewId: null });
		expect(assignmentRequest(input({ allDay: true }))).toMatchObject({ startTime: null, endTime: null });
	});
});

describe("Kalender: Legende der Einsatzfarben", () => {
	const item = (bauakteId: string, crewId: string | null, color: string, title: string) => ({
		layer: "planning", color, bauakteId, bauakteNumber: `BV ${title}`, bauakteTitle: title, crewId, crewName: crewId ? `Kolonne ${crewId}` : null,
	});
	const items = [item("a", "k1", "#AA0808", "Schule"), item("b", "k1", "#0064D9", "Arztpraxis"), item("a", null, "#AA0808", "Schule"),
		{ ...item("x", null, "#7A5BA8", "Urlaub"), layer: "absences" }];

	it("zeigt jede Bauakte einmal, sortiert", () => {
		expect(planningLegend(items, "bauakte").map((l) => l.text)).toEqual(["BV Arztpraxis Arztpraxis", "BV Schule Schule"]);
	});

	it("zeigt je Kolonne und ohne Kolonne", () => {
		expect(planningLegend(items, "crew").map((l) => l.text)).toEqual(["Kolonne k1", "Ohne Kolonne"]);
		expect(planningLegend(items, "layer")).toEqual([]);
	});
});
