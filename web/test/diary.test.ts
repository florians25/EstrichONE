import { describe, expect, it } from "vitest";
import {
	customValueText, DIARY_SECTIONS, diaryFacts, diaryLayout, hasHindrance, missingRequired, prefillFromPlanning, reportPath, REPORT_PARTS, REPORT_PRESETS,
	visibleSections, workFromRoom, workHours,
} from "../webapp/util/diary";
import type { FormSchema } from "../webapp/util/formSchema";

const schema = {
	key: "bautagebuch", label: "Bautagebuch", lists: { wetter: [{ key: "sonnig", label: "sonnig" }] },
	groups: [
		{ key: "tag", label: "Tag und Wetter", fields: [
			{ key: "weather", label: "Wetter", type: "section", path: "", builtin: true, required: true },
			{ key: "worktime", label: "Arbeitszeit", type: "section", path: "", builtin: true, inactive: true },
		] },
		{ key: "werte", label: "Baustellenwerte", fields: [
			{ key: "estrichTemperatur", label: "Estrichtemperatur bei Einbau", type: "number", unit: "°C", path: "", required: true },
			{ key: "fensterEingebaut", label: "Fenster eingebaut", type: "boolean", path: "", objectTypes: ["neubau"] },
		] },
		{ key: "leer", label: "Leer", fields: [{ key: "visitors", label: "Besucher", type: "section", path: "", builtin: true, inactive: true }] },
	],
} as unknown as FormSchema;

describe("Bautagebuch", () => {
	it("zeigt nur aktive Felder der passenden Objektart, leere Gruppen entfallen", () => {
		const altbau = diaryLayout(schema, "altbau");
		expect(altbau.map((g) => g.key)).toEqual(["tag", "werte"]);
		expect(altbau[1].fields.map((f) => f.key)).toEqual(["estrichTemperatur"]);
		expect(diaryLayout(schema, "neubau")[1].fields.map((f) => f.key)).toEqual(["estrichTemperatur", "fensterEingebaut"]);
		expect([...visibleSections(altbau)]).toEqual(["weather"]);
		expect(visibleSections(diaryLayout(null, null)).size).toBe(13);
	});

	it("rechnet Stunden mit Pause nach ArbZG auf Viertelstunden", () => {
		expect(workHours("07:00", "12:00")).toBe(5);
		expect(workHours("07:00:00", "16:00:00")).toBe(8.5);
		expect(workHours("06:00", "16:30")).toBe(9.75);
		expect(workHours("16:00", "07:00")).toBeNull();
		expect(workHours(null, "07:00")).toBeNull();
	});

	it("belegt Personal und Geräte aus der Tagesbesetzung vor", () => {
		const prefill = prefillFromPlanning([
			{ day: "2026-12-11", bauakteId: "a", startTime: "07:00", endTime: "16:00", crewName: "Kolonne 1",
				people: [{ id: "p1", name: "Max Demo" }, { id: "p2", name: "Erika Beispiel" }], resources: [{ id: "r1", name: "Mischpumpe" }] },
			{ day: "2026-12-11", bauakteId: "a", startTime: "06:30", crewName: null, people: [{ id: "p1", name: "Max Demo" }], resources: [{ id: "r1", name: "Mischpumpe" }] },
			{ day: "2026-12-11", bauakteId: "b", startTime: "07:00", crewName: null, people: [{ id: "p3", name: "Andere Baustelle" }], resources: [] },
		], "2026-12-11", "a");
		expect(prefill.staff.map((s) => s.name)).toEqual(["Max Demo", "Erika Beispiel"]);
		expect(prefill.staff[0].hours).toBe(8.75);
		expect(prefill.equipment).toEqual(["Mischpumpe"]);
		expect(prefill.crew).toBe("Kolonne 1");
		expect(prefill.startTime).toBe("06:30");
	});

	it("übernimmt Räume als Leistung und fasst den Tag zusammen", () => {
		const work = workFromRoom({ id: "r", name: "Wohnen", floor: "EG", areaSquareMeters: 32.5, screedTypeName: "CT-C25-F4", thicknessMillimeters: 65 });
		expect(work).toMatchObject({ room: "Wohnen EG", areaSquareMeters: 32.5, thicknessMm: 65 });
		expect(diaryFacts({ text: "", staff: [{ name: "A", hours: 8 }, { name: "B", hours: 7.5 }], work: [work], equipment: ["Pumpe"] }))
			.toEqual(["2 Personen, 15,5 Std.", "32,5 m² ausgeführt", "1 Gerät"]);
		expect(hasHindrance({ text: "", hindranceNotice: true })).toBe(true);
		expect(hasHindrance({ text: "x" })).toBe(false);
	});

	it("meldet fehlende Pflichtangaben", () => {
		const layout = diaryLayout(schema, null);
		expect(missingRequired(layout, { text: "", values: {} })).toEqual(["Wetter", "Estrichtemperatur bei Einbau"]);
		expect(missingRequired(layout, { text: "", weather: "sonnig", values: { estrichTemperatur: 12 } })).toEqual([]);
	});

	it("baut die Berichtsadresse mit Elementen und Ablage", () => {
		expect(reportPath("a", { kind: "tagebuch", parts: REPORT_PRESETS.all.parts })).toBe("bauakten/a/diary/report.pdf");
		expect(reportPath("a", { kind: "tagebuch", from: "2026-12-01", to: "2026-12-11", parts: REPORT_PRESETS.staffWork.parts, store: true }))
			.toBe("bauakten/a/diary/report.pdf?from=2026-12-01&to=2026-12-11&parts=worktime%2Cstaff%2Cwork%2Csummary&store=true");
		expect(reportPath("a", { kind: "behinderungen", parts: [] })).toBe("bauakten/a/diary/report.pdf?kind=behinderungen");
		expect(REPORT_PRESETS.noPhotos.parts).toHaveLength(REPORT_PARTS.length - 1);
	});

	it("führt Materialeingang und Wetter mit geringer Priorität: zuletzt, nicht in Kurzinfo und nicht bei Personal und Leistungen", () => {
		expect(REPORT_PARTS.slice(-2).map((p) => p.key)).toEqual(["deliveries", "weather"]);
		expect(REPORT_PRESETS.all.parts.slice(-2)).toEqual(["deliveries", "weather"]);
		expect(REPORT_PRESETS.staffWork.parts).not.toContain("weather");
		expect(REPORT_PRESETS.staffWork.parts).not.toContain("deliveries");
		expect(DIARY_SECTIONS.slice(-2).map((s) => s.key)).toEqual(["deliveries", "weather"]);
		expect(diaryLayout(null, null)[0].fields.at(-1)?.key).toBe("weather");
		expect(diaryFacts({ text: "", weather: "rain", temperatureCelsius: 9, workersPresent: 3,
			deliveries: [{ material: "Zement", quantity: 2, unit: "t" }] } as never)).toEqual(["3 Personen vor Ort"]);
	});

	it("zeigt eigene Werte lesbar", () => {
		const f = schema.groups[1].fields[0];
		expect(customValueText(f, 12.5, schema.lists)).toBe("12,5 °C");
		expect(customValueText(schema.groups[1].fields[1], false, schema.lists)).toBe("nein");
		expect(customValueText(f, "", schema.lists)).toBeNull();
	});
});
