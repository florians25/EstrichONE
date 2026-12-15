import { describe, expect, it } from "vitest";
import { attachmentRoom, displayHtml, eventTimeText, plainText, presetOf, recurrencePresets, recurrenceText, reminderText, sizeText } from "../webapp/util/calendarEventText";

// Dienstag, 15. Dezember 2026, 9:00 Uhr (Ortszeit, ohne Zeitzone gerechnet)
const start = new Date(2026, 11, 15, 9, 0);
const rule = (patch: object = {}) => ({ frequency: "none" as const, interval: 1, weekdays: null, until: null, count: null, ...patch });

describe("Kalender: Wiederholung als Vorlage", () => {
	it("bietet die üblichen Vorlagen passend zum ersten Termin", () => {
		expect(recurrencePresets(start).map((p) => p.text)).toEqual([
			"Einmalig", "Täglich", "Wöchentlich am Dienstag", "Monatlich am 15.", "Jährlich am 15. Dezember", "Jeden Werktag (Mo bis Fr)", "Benutzerdefiniert",
		]);
		expect(recurrencePresets(start).find((p) => p.key === "workdays")?.rule?.weekdays).toEqual(["monday", "tuesday", "wednesday", "thursday", "friday"]);
	});

	it("erkennt die Vorlage einer gespeicherten Regel, sonst benutzerdefiniert", () => {
		expect(presetOf(null, start)).toBe("none");
		expect(presetOf(rule({ frequency: "weekly", weekdays: ["tuesday"] }), start)).toBe("weekly");
		expect(presetOf(rule({ frequency: "weekly", weekdays: ["friday", "monday", "tuesday", "wednesday", "thursday"] }), start)).toBe("workdays");
		expect(presetOf(rule({ frequency: "weekly", weekdays: ["monday"] }), start)).toBe("custom");
		expect(presetOf(rule({ frequency: "daily", interval: 2 }), start)).toBe("custom");
		expect(presetOf(rule({ frequency: "monthly", count: 5 }), start)).toBe("custom");
		expect(presetOf(rule({ frequency: "yearly" }), start)).toBe("yearly");
	});

	it("beschreibt die Wiederholung lesbar", () => {
		expect(recurrenceText(rule(), start)).toBe("");
		expect(recurrenceText(rule({ frequency: "weekly", weekdays: ["tuesday"] }), start)).toBe("Wöchentlich am Dienstag");
		expect(recurrenceText(rule({ frequency: "weekly", interval: 2, weekdays: ["wednesday", "monday"], until: "2027-03-31" }), start))
			.toBe("Alle 2 Wochen am Montag und Mittwoch, bis 31.03.2027");
		expect(recurrenceText(rule({ frequency: "daily", interval: 3, count: 10 }), start)).toBe("Alle 3 Tage, 10 Mal");
		expect(recurrenceText(rule({ frequency: "weekly", weekdays: ["monday", "tuesday", "wednesday", "thursday", "friday"] }), start)).toBe("Jeden Werktag (Mo bis Fr)");
	});
});

describe("Kalender: Texte im Detail", () => {
	it("zeigt Zeitraum, ganztägig und über mehrere Tage", () => {
		expect(eventTimeText(start, new Date(2026, 11, 15, 10, 30), false)).toBe("Dienstag, 15. Dezember, 09:00 bis 10:30 Uhr");
		expect(eventTimeText(new Date(2026, 11, 15), new Date(2026, 11, 16), true)).toBe("Dienstag, 15. Dezember, ganztägig");
		expect(eventTimeText(new Date(2026, 11, 15), new Date(2026, 11, 18), true)).toBe("Dienstag, 15. Dezember bis Donnerstag, 17. Dezember, ganztägig");
	});

	it("nennt Erinnerungen und Dateigrößen", () => {
		expect([0, 10, 60, 120, 1440, 2880, 10080].map(reminderText)).toEqual(
			["Zu Beginn", "10 Minuten vorher", "1 Stunde vorher", "2 Stunden vorher", "1 Tag vorher", "2 Tage vorher", "1 Woche vorher"]);
		expect(sizeText(840 * 1024)).toBe("840 KB");
		expect(sizeText(2.4 * 1024 * 1024)).toBe("2,4 MB");
	});

	it("macht aus einfacher Formatierung reinen Text", () => {
		expect(plainText("<p>Bitte <b>Schlüssel</b> mitbringen</p><ul><li>Tor 2</li><li>Halle &amp; Hof</li></ul>")).toBe("Bitte Schlüssel mitbringen\nTor 2\nHalle & Hof");
	});
});

describe("Kalender: höchstens drei Anhänge", () => {
	it("nimmt nur so viele Dateien an, wie noch Platz ist", () => {
		expect(attachmentRoom(0, 2)).toEqual({ accepted: 2, rejected: 0 });
		expect(attachmentRoom(1, 4)).toEqual({ accepted: 2, rejected: 2 });
		expect(attachmentRoom(3, 1)).toEqual({ accepted: 0, rejected: 1 });
	});
});

describe("displayHtml", () => {
	it("ersetzt b, i und div durch Tags, die FormattedText zulässt", () => {
		expect(displayHtml("<div>Bitte <b>Schlüssel</b> und <i>Plan</i></div><br><a href=\"https://x.de\">Link</a>"))
			.toBe("<p>Bitte <strong>Schlüssel</strong> und <em>Plan</em></p><br><a href=\"https://x.de\">Link</a>");
		expect(displayHtml("<blockquote>x</blockquote>")).toBe("<blockquote>x</blockquote>");
	});
});
