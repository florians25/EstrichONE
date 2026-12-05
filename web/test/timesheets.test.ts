import { describe, expect, it } from "vitest";
import {
	dayAmounts, dayPayload, defaultMonth, duration, kindKey, parseAmount, parseKind, parseMonthKey, parsePause, parseTime, pieceSuggestion, recalc, toRow,
	statusIcon, statusState, totals, workMinutes, copyToFollowingDays, copyUntilWeek, defaultCopyOptions, isCopyWorkday, previousWorkEntry, sameAsPrevious,
	type EditRow, type TimesheetDay,
} from "../webapp/util/timesheets";

const day = (date: string, extra: Partial<TimesheetDay> = {}): TimesheetDay => ({
	date, weekday: "Mo", weekend: false, holidayName: null, start: null, end: null, breakMinutes: null, kind: "none", kindFraction: 1, pieceAmount: null,
	workers: null, area: null, bauakteId: null, site: null, away: false, note: null, minutes: 0, hours: 0, wage: 0, supplement: 0, total: 0,
	pieceSuggestion: null, absenceHint: null, ...extra,
});

describe("Stundenzettel: Eingabe wie in Excel", () => {
	it("versteht Uhrzeiten in kurzen Schreibweisen", () => {
		expect(parseTime("7")).toBe("07:00:00");
		expect(parseTime("730")).toBe("07:30:00");
		expect(parseTime("0730")).toBe("07:30:00");
		expect(parseTime("7:30")).toBe("07:30:00");
		expect(parseTime("7,3")).toBe("07:30:00");
		expect(parseTime("16.45")).toBe("16:45:00");
		expect(parseTime("24")).toBe("00:00:00");
		expect(parseTime("")).toBeNull();
		expect(parseTime("25")).toBeUndefined();
		expect(parseTime("7:75")).toBeUndefined();
		expect(parseTime("abc")).toBeUndefined();
	});

	it("versteht Pausen als Stunden:Minuten, Dezimalstunden oder Minuten", () => {
		expect(parsePause("0:30")).toBe(30);
		expect(parsePause("1:15")).toBe(75);
		expect(parsePause("0,5")).toBe(30);
		expect(parsePause("1")).toBe(60);
		expect(parsePause("45")).toBe(45);
		expect(parsePause("")).toBeNull();
		expect(parsePause("0:70")).toBeUndefined();
	});

	it("liest Beträge mit deutschem Komma", () => {
		expect(parseAmount("1.234,50")).toBe(1234.5);
		expect(parseAmount("120,5 €")).toBe(120.5);
		expect(parseAmount("60 m²")).toBe(60);
		expect(parseAmount("12.5")).toBe(12.5);
		expect(parseAmount("")).toBeNull();
		expect(parseAmount("x")).toBeUndefined();
	});

	it("bildet halbe Urlaubstage als eigene Wahl ab", () => {
		expect(kindKey("vacation", 0.5)).toBe("vacation-half");
		expect(parseKind("vacation-half")).toEqual({ kind: "vacation", fraction: 0.5 });
		expect(parseKind("sick")).toEqual({ kind: "sick", fraction: 1 });
		expect(parseKind("")).toEqual({ kind: "none", fraction: 1 });
	});
});

describe("Stundenzettel: Rechenregeln der Vorlage", () => {
	it("Arbeitsdauer = MOD(Ende − Anfang − Pause; 1)", () => {
		expect(workMinutes("07:00:00", "16:00:00", 30)).toBe(510);
		expect(workMinutes("22:00:00", "06:00:00", 30)).toBe(450);
		expect(workMinutes("07:00:00", null, 30)).toBe(0);
		expect(duration(510)).toBe("8:30");
	});

	it("Lohn = Dauer × 24 × Stundenlohn, Lohn gesamt mit Zuschlag", () => {
		expect(dayAmounts(510, 18.75, 1.5)).toEqual({ wage: 159.375, supplement: 12.75, total: 172.125 });
	});

	it("Akkordvorschlag = m² × Akkordsatz ÷ Arbeiter", () => {
		expect(pieceSuggestion(120, 3, 4.5)).toBe(180);
		expect(pieceSuggestion(100, 3, 1)).toBe(33.33);
		expect(pieceSuggestion(100, 2, null)).toBeNull();
	});

	it("rechnet Zeilen und Summen beim Tippen und meldet ungültige Eingaben", () => {
		let row = toRow(day("2027-05-03", { site: "Halle Nord" }));
		row = recalc({ ...row, startText: "7", endText: "16", pauseText: "0:30", areaText: "60", workersText: "2" }, 20, 0.5, 5);
		expect(row.durationText).toBe("8:30");
		expect(row.wageText).toBe("170,00 €");
		expect(row.totalText).toBe("174,25 €");
		expect(row.suggestionText).toBe("150,00 €");
		const second = recalc({ ...toRow(day("2027-05-04")), startText: "7", endText: "1530", pauseText: "30", pieceText: "80", away: true }, 20, 0.5, null);
		const sum = totals([row, second], 20, 0.5);
		expect(sum.durationText).toBe("16:30");
		expect(sum.wage).toBe(330);
		expect(sum.piece).toBe(80);
		expect(sum.away).toBe(1);

		const bad = recalc({ ...row, endText: "99" }, 20, 0, null);
		expect(bad.invalid).toEqual(["end"]);
		expect(() => dayPayload([bad])).toThrow(/Ende/);
		const payload = dayPayload([row, second]);
		expect(payload[0]).toMatchObject({ start: "07:00:00", end: "16:00:00", breakMinutes: 30, area: 60, workers: 2, site: "Halle Nord", kind: "none" });
		expect(payload[1]).toMatchObject({ breakMinutes: 30, pieceAmount: 80, away: true });
	});

	it("Krank mit AU: eigene Tagesart, Kennzeichnung „Aus Abwesenheiten“ bis zur Änderung von Hand", () => {
		expect(parseKind("sickCertified")).toEqual({ kind: "sickCertified", fraction: 1 });
		expect(kindKey("sickCertified", 1)).toBe("sickCertified");
		const adopted = toRow(day("2027-05-24", { kind: "sickCertified", fromAbsence: true }));
		expect(adopted.kindKey).toBe("sickCertified");
		expect(adopted.kindHint).toBe("Aus Abwesenheiten");
		expect(recalc({ ...adopted, kindKey: "sick" }, 20, 0, null).kindHint).toBe("");
		expect(recalc({ ...adopted, kindKey: "sick" }, 20, 0, null).fromAbsenceKey).toBe("sickCertified");
		expect(dayPayload([recalc(adopted, 20, 0, null)])[0]).toMatchObject({ kind: "sickCertified", kindFraction: 1 });
		// Abweichung zu den Abwesenheiten geht vor, ältere Server ohne Kennzeichnung zeigen keinen Hinweis.
		expect(toRow(day("2027-05-28", { kind: "sick", absenceHint: "Laut Abwesenheiten: Krank mit AU" })).kindHint).toBe("Laut Abwesenheiten: Krank mit AU");
		expect(toRow(day("2027-05-28", { kind: "sick" })).kindHint).toBe("");
		expect(toRow(day("2027-05-06", { kind: "holiday", holidayName: "Christi Himmelfahrt" })).hint).toBe("Christi Himmelfahrt");
	});

	it("zeigt den Status einheitlich mit Farbe und Symbol", () => {
		expect([null, "draft", "piecework", "pieceworkDone", "closed"].map((s) => statusState(s as never)))
			.toEqual(["None", "Information", "Warning", "Indication05", "Success"]);
		expect(statusIcon(null)).toBe("sap-icon://status-inactive");
		expect(statusIcon("closed")).toBe("sap-icon://locked");
	});

	it("schlägt den Vormonat vor und liest Monatsschlüssel", () => {
		expect(defaultMonth(new Date(2027, 0, 5))).toEqual({ year: 2026, month: 12 });
		expect(defaultMonth(new Date(2027, 5, 5))).toEqual({ year: 2027, month: 5 });
		expect(parseMonthKey("2027-05")).toEqual({ year: 2027, month: 5 });
		expect(parseMonthKey("2027-13")).toBeNull();
	});
});

describe("Stundenzettel: Zeiten auf folgende Tage übernehmen", () => {
	// Mai 2027: Sa 01., So 02., Mo 03. bis Fr 07. mit Feiertag Do 06. (Christi Himmelfahrt), Sa 08., So 09., ... Mo 31.
	const weekday = (date: string) => ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"][new Date(`${date}T00:00:00Z`).getUTCDay()];
	const month = (): EditRow[] => Array.from({ length: 31 }, (_, i) => {
		const date = `2027-05-${String(i + 1).padStart(2, "0")}`;
		const w = weekday(date);
		return toRow(day(date, { weekday: w, weekend: w === "Sa" || w === "So", holidayName: date === "2027-05-06" ? "Christi Himmelfahrt" : null }));
	});
	const withSource = () => month().map((r) => (r.date === "2027-05-03"
		? { ...r, startText: "07:00", endText: "16:00", pauseText: "0:30", site: "Halle", bauakteId: "b1", away: true, pieceText: "100,00", areaText: "50,00", workersText: "2" }
		: r));
	const at = (rows: EditRow[], date: string) => rows.find((r) => r.date === date)!;

	it("schlägt den Freitag der Woche vor, am Freitag und Wochenende den der Folgewoche, höchstens das Monatsende", () => {
		expect(copyUntilWeek("2027-05-03", "2027-05-31")).toBe("2027-05-07");
		expect(copyUntilWeek("2027-05-07", "2027-05-31")).toBe("2027-05-14");
		expect(copyUntilWeek("2027-05-08", "2027-05-31")).toBe("2027-05-14");
		expect(copyUntilWeek("2027-05-27", "2027-05-31")).toBe("2027-05-28");
		expect(copyUntilWeek("2027-05-31", "2027-05-31")).toBe("2027-05-31");
	});

	it("überspringt Wochenende und Feiertag und übernimmt nur die gewählten Felder", () => {
		const { rows, dates } = copyToFollowingDays(withSource(), "2027-05-03", "2027-05-09", defaultCopyOptions);
		expect(dates).toEqual(["2027-05-04", "2027-05-05", "2027-05-07"]);
		expect(at(rows, "2027-05-04")).toMatchObject({ startText: "07:00", endText: "16:00", pauseText: "0:30", site: "Halle", bauakteId: "b1", away: true, pieceText: "", areaText: "", workersText: "" });
		expect(at(rows, "2027-05-06").startText).toBe("");
		expect(at(rows, "2027-05-08").startText).toBe("");
		expect(at(rows, "2027-05-10").startText).toBe("");
		expect(recalc(at(rows, "2027-05-07"), 20, 0, null).durationText).toBe("8:30");
		const piece = copyToFollowingDays(withSource(), "2027-05-03", "2027-05-04", { times: false, site: false, piece: true, away: false, overwrite: false });
		expect(at(piece.rows, "2027-05-04")).toMatchObject({ startText: "", site: "", pieceText: "100,00", areaText: "50,00", workersText: "2", away: false });
	});

	it("überspringt Urlaub, Krank und Krank mit AU", () => {
		const rows = withSource().map((r) => (r.date === "2027-05-04" ? { ...r, kindKey: "sick" } : r.date === "2027-05-05" ? { ...r, kindKey: "sickCertified" }
			: r.date === "2027-05-07" ? { ...r, kindKey: "vacation-half" } : r));
		expect(copyToFollowingDays(rows, "2027-05-03", "2027-05-07", defaultCopyOptions).dates).toEqual([]);
		expect(isCopyWorkday({ dayType: "workday", kindKey: "none" })).toBe(true);
		expect(isCopyWorkday({ dayType: "workday", kindKey: "badWeather" })).toBe(false);
		expect(isCopyWorkday({ dayType: "holiday", kindKey: "none" })).toBe(false);
	});

	it("lässt eigene Einträge ohne Überschreiben stehen und ersetzt sie mit Überschreiben", () => {
		const rows = withSource().map((r) => (r.date === "2027-05-04" ? { ...r, startText: "06:00", endText: "12:00", site: "Lager" } : r));
		const kept = copyToFollowingDays(rows, "2027-05-03", "2027-05-05", defaultCopyOptions);
		expect(kept.dates).toEqual(["2027-05-05"]);
		expect(at(kept.rows, "2027-05-04")).toMatchObject({ startText: "06:00", site: "Lager" });
		const replaced = copyToFollowingDays(rows, "2027-05-03", "2027-05-05", { ...defaultCopyOptions, overwrite: true, site: false });
		expect(replaced.dates).toEqual(["2027-05-04", "2027-05-05"]);
		expect(at(replaced.rows, "2027-05-04")).toMatchObject({ startText: "07:00", endText: "16:00", site: "Lager" });
	});

	it("übernimmt bis Monatsende: alle Arbeitstage ohne Feiertage", () => {
		const { dates } = copyToFollowingDays(withSource(), "2027-05-03", "2027-05-31", defaultCopyOptions);
		// 20 Werktage nach dem 03.05. (04. bis 31.), ohne Do 06.05.; Pfingstmontag 17.05. und Fronleichnam 27.05. sind hier keine Feiertage.
		expect(dates).toHaveLength(19);
		expect(dates[dates.length - 1]).toBe("2027-05-31");
		expect(dates.some((d) => ["2027-05-06", "2027-05-08", "2027-05-09", "2027-05-29", "2027-05-30"].includes(d))).toBe(false);
		expect(copyToFollowingDays(withSource(), "2027-05-31", "2027-05-31", defaultCopyOptions).dates).toEqual([]);
	});

	it("Wie Vortag: Zeiten und Baustelle des letzten erfassten Arbeitstags in einen leeren Tag", () => {
		const rows = withSource();
		expect(previousWorkEntry(rows, "2027-05-05")?.date).toBe("2027-05-03");
		expect(previousWorkEntry(rows, "2027-05-03")).toBeNull();
		expect(sameAsPrevious(rows, "2027-05-05")).toMatchObject({ date: "2027-05-05", startText: "07:00", endText: "16:00", pauseText: "0:30", site: "Halle", bauakteId: "b1", away: false, pieceText: "" });
		expect(sameAsPrevious(rows, "2027-05-03")).toBeNull();
		expect(sameAsPrevious(rows.map((r) => (r.date === "2027-05-05" ? { ...r, site: "Lager" } : r)), "2027-05-05")).toBeNull();
	});
});
