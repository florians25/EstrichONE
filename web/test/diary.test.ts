import { describe, expect, it } from "vitest";
import {
	customValueText, DIARY_SECTIONS, diaryFacts, diaryLayout, hasHindrance, hasLegacyDetails, latestOpenTasks, missingRequired, prefillFromPlanning,
	quickQuestions, reportPath, REPORT_PARTS, REPORT_PRESETS, visibleSections, workFromRoom, workHours,
	dailyReportOf, diaryStatus, needsReview, reportField, shorten, staffNames, DAILY_REPORT_DEFAULT,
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
	it("fragt höchstens drei Kurzfragen aus den Stammdaten ab, Nachfragen nur bei Ja", () => {
		const quick = {
			key: "bautagebuch", lists: {}, keyFields: ["besenrein", "behinderung", "weather", "notiz", "fensterEingebaut", "menge"],
			groups: [
				{ key: "kurzfragen", label: "Kurzfragen", fields: [
					{ key: "besenrein", label: "Baustelle besenrein hinterlassen?", type: "boolean", path: "" },
					{ key: "behinderung", label: "Behinderungen?", type: "boolean", path: "" },
					{ key: "behinderungText", label: "Welche Behinderung?", type: "text", path: "", showIf: "behinderung" },
					{ key: "notiz", label: "Notiz", type: "textarea", path: "" },
					{ key: "fensterEingebaut", label: "Fenster eingebaut", type: "boolean", path: "", objectTypes: ["neubau"] },
					{ key: "menge", label: "Menge", type: "number", path: "" },
				] },
				{ key: "wetter", label: "Wetter", fields: [{ key: "weather", label: "Wetter", type: "section", path: "", builtin: true }] },
			],
		} as unknown as FormSchema;
		const altbau = quickQuestions(quick, "altbau");
		expect(altbau.map((q) => q.field.key)).toEqual(["besenrein", "behinderung", "menge"]);
		expect(altbau[1].followUps.map((f) => f.key)).toEqual(["behinderungText"]);
		expect(quickQuestions(quick, "neubau").map((q) => q.field.key)).toEqual(["besenrein", "behinderung", "fensterEingebaut"]);
		expect(quickQuestions({ ...quick, keyFields: undefined }, null)).toEqual([]);
		expect(quickQuestions(null, null)).toEqual([]);
	});

	it("zeigt „Noch zu tun“ aus dem neuesten Tagesbericht", () => {
		const a = { day: "2026-12-10", createdAt: "2026-12-10T15:00:00Z", authorUserId: "u1", openTasks: "Bad OG fertig machen" };
		const b = { day: "2026-12-11", createdAt: "2026-12-11T09:00:00Z", authorUserId: "u2", openTasks: "Fenster schließen" };
		const c = { day: "2026-12-12", createdAt: "2026-12-12T16:00:00Z", authorUserId: "u1", openTasks: " " };
		expect(latestOpenTasks([a, b])?.openTasks).toBe("Fenster schließen");
		expect(latestOpenTasks([b, a, c])).toBeNull();
		expect(latestOpenTasks([])).toBeNull();
		expect(hasLegacyDetails({ text: "x", openTasks: "y" })).toBe(false);
		expect(hasLegacyDetails({ text: "x", staff: [{ name: "A" }] })).toBe(true);
	});
});

describe('Web-Bautagebuch: Status und Tagesbericht-Einstellungen', () => {
  const base = { text: 'Estrich eingebracht' };

  it('Status: geprüft vor bitte prüfen vor unterschrieben vor übertragen', () => {
    expect(diaryStatus(base)).toBe('synced');
    expect(diaryStatus({ ...base, hasSignature: true })).toBe('signed');
    expect(diaryStatus({ ...base, hasSignature: true, hindrances: 'Zufahrt gesperrt' })).toBe('review');
    expect(diaryStatus({ ...base, incidents: 'Schaden am Treppenhaus', reviewedAt: '2026-12-16T10:00:00Z' })).toBe('reviewed');
    expect(needsReview({ ...base, values: { behinderung: true } })).toBe(true);
    expect(needsReview({ ...base, values: { behinderung: false, besenrein: true } })).toBe(false);
  });

  it('Personal und gekürzte Texte für die Tabelle', () => {
    expect(staffNames({ ...base, staff: [{ name: 'Max Huber', hours: 8 }, { name: ' Max Huber ' }, { name: 'Aushilfe' }] })).toEqual(['Max Huber', 'Aushilfe']);
    expect(shorten('a'.repeat(200), 20)).toHaveLength(21);
    expect(shorten('  Zeile 1\n\nZeile 2 ')).toBe('Zeile 1 Zeile 2');
  });

  it('Ohne Einstellung gilt die Vorgabe; Was wurde gemacht bleibt sichtbar und Pflicht', () => {
    expect(dailyReportOf(null)).toBe(DAILY_REPORT_DEFAULT);
    const config = dailyReportOf({ fields: [{ key: 'text', visible: false, required: false, label: ' ', placeholder: '' },
      { key: 'staff', visible: true, required: true, label: 'Wer war da?' }, { key: 'remarks', visible: false, required: true, label: 'Notiz' }], phrases: ['Fugen geschnitten'] });
    expect(reportField(config, 'text')).toMatchObject({ visible: true, required: true, label: 'Was wurde gemacht?' });
    expect(reportField(config, 'staff')).toMatchObject({ visible: true, required: true, label: 'Wer war da?' });
    expect(reportField(config, 'remarks').required).toBe(false);
    expect(reportField(config, 'openTasks')).toMatchObject({ visible: true, label: 'Was ist noch zu tun?' });
    expect(config.phrases).toEqual(['Fugen geschnitten']);
    expect(config.webSections).toEqual(DAILY_REPORT_DEFAULT.webSections);
  });
});
