import { describe, expect, it } from "vitest";
import {
	agendaDay, appointmentTime, expiryInfo, visitText, greeting, groupFiles, matchesFile, messageTime, shareState, siteBadges,
} from "../webapp/util/subcontractors";
import { calendarUrl, loginMessage, mapsUrl, uploadKind } from "../webapp/util/portal";

describe("Subunternehmerportal, Darstellung", () => {
	it("zeigt dezente Kennzeichen statt Kennzahlen", () => {
		expect(siteBadges({ newFiles: 0, unreadMessages: 0, endsInDays: null })).toEqual([]);
		expect(siteBadges({ newFiles: 1, unreadMessages: 2, endsInDays: 0 }).map((b) => b.text))
			.toEqual(["1 neue Datei", "2 neue Antworten", "Freigabe endet heute"]);
		expect(siteBadges({ newFiles: 3, unreadMessages: 1, endsInDays: 5 }).map((b) => b.text))
			.toEqual(["3 neue Dateien", "1 neue Antwort", "Freigabe endet in 5 Tagen"]);
		expect(siteBadges({ newFiles: 0, unreadMessages: 0, endsInDays: 1 })[0]?.state).toBe("Warning");
	});

	it("begrüßt nach Tageszeit", () => {
		expect(greeting("Frau Muster", new Date(2026, 11, 2, 8))).toBe("Guten Morgen, Frau Muster");
		expect(greeting("Frau Muster", new Date(2026, 11, 2, 14))).toBe("Guten Tag, Frau Muster");
		expect(greeting("Frau Muster", new Date(2026, 11, 2, 20))).toBe("Guten Abend, Frau Muster");
	});

	it("gruppiert Dateien nach Ordner bzw. Art, Pläne zuerst", () => {
		const groups = groupFiles([
			{ name: "b.pdf", group: "Statik" }, { name: "Grundriss.pdf", group: "Pläne" }, { name: "a.pdf", group: "Statik" }, { name: "x.pdf", group: null },
		]);
		expect(groups.map((g) => g.group)).toEqual(["Pläne", "Sonstige Dokumente", "Statik"]);
		expect(groups[2]?.files.map((f) => f.name)).toEqual(["a.pdf", "b.pdf"]);
	});

	it("sucht in Name, Ordner und Beschriftung", () => {
		const f = { name: "Grundriss EG.pdf", group: "Pläne", caption: "Heizkreise" };
		expect(matchesFile(f, "")).toBe(true);
		expect(matchesFile(f, "grundriss")).toBe(true);
		expect(matchesFile(f, "PLÄNE")).toBe(true);
		expect(matchesFile(f, "heiz")).toBe(true);
		expect(matchesFile(f, "dach")).toBe(false);
	});

	it("beschriftet die Agenda und Uhrzeiten", () => {
		const today = new Date(2026, 11, 2, 9);
		expect(agendaDay("2026-12-02", today)).toBe("Heute, 02.12.2026");
		expect(agendaDay("2026-12-03", today)).toBe("Morgen, 03.12.2026");
		expect(agendaDay("2026-12-07", today)).toBe("Mo. 07.12.2026");
		expect(appointmentTime({ date: "2026-12-07", endDate: null, startTime: "07:30:00", endTime: "16:00:00" })).toBe("07:30 bis 16:00 Uhr");
		expect(appointmentTime({ date: "2026-12-07", endDate: null, startTime: "07:30", endTime: null })).toBe("ab 07:30 Uhr");
		expect(appointmentTime({ date: "2026-12-07", endDate: "2026-12-09", startTime: null, endTime: null })).toBe("ganztägig (bis 09.12.2026)");
	});

	it("zeigt Zeitstempel im Chat: heute nur Uhrzeit", () => {
		const now = new Date(2026, 11, 2, 15);
		expect(messageTime(new Date(2026, 11, 2, 9, 5).toISOString(), now)).toBe("09:05");
		expect(messageTime(new Date(2026, 10, 30, 9, 5).toISOString(), now)).toBe("30.11.2026, 09:05");
		expect(visitText(new Date(2026, 11, 2, 9, 5).toISOString(), now)).toBe("heute, 09:05");
		expect(visitText(new Date(2026, 10, 30, 9, 5).toISOString(), now)).toBe("30.11.2026, 09:05");
	});

	it("erklärt Anmeldefehler verständlich", () => {
		expect(loginMessage("INVALID_CREDENTIALS", "x")).toContain("nicht korrekt");
		expect(loginMessage("LOGIN_LOCKED", "x")).toContain("Passwort vergessen");
		expect(loginMessage("USER_DISABLED", "x")).toContain("gesperrt");
		expect(loginMessage("UNBEKANNT", "Fehler")).toBe("Fehler");
	});

	it("baut Kalender- und Routenadressen", () => {
		expect(calendarUrl()).toBe("/api/v1/portal/appointments.ics");
		expect(calendarUrl("a b")).toBe("/api/v1/portal/sites/a%20b/appointments.ics");
		const site = { latitude: 48.1, longitude: 11.5, street: "Hauptstr. 1", postalCode: "80331", city: "München" };
		expect(mapsUrl(site, { userAgent: "Mozilla/5.0 (iPhone)" })).toBe("maps://?daddr=48.1%2C11.5");
		expect(mapsUrl(site, { userAgent: "Mozilla/5.0 (Linux; Android 14)" })).toBe("geo:0,0?q=48.1%2C11.5");
		expect(mapsUrl({ ...site, latitude: null, longitude: null }, { userAgent: "" })).toContain(encodeURIComponent("Hauptstr. 1 80331 München"));
		expect(mapsUrl({ latitude: null, longitude: null, street: null, postalCode: null, city: null }, { userAgent: "" })).toBeNull();
	});

	it("legt Bilder als Foto und alles andere als Dokument ab", () => {
		expect(uploadKind({ type: "image/jpeg", name: "a.jpg" })).toBe("photo");
		expect(uploadKind({ type: "", name: "IMG_1.HEIC" })).toBe("photo");
		expect(uploadKind({ type: "application/pdf", name: "plan.pdf" })).toBe("document");
	});
});

describe("Subunternehmerportal, Verwaltung", () => {
	it("weist auf bald ablaufende Freigaben hin", () => {
		expect(expiryInfo({ validFrom: null, validUntil: null, endsInDays: null, planned: false }).expiryText).toBe("unbefristet");
		expect(expiryInfo({ validFrom: null, validUntil: "2027-01-31", endsInDays: null, planned: false }).expiryText).toBe("bis 31.01.2027");
		expect(expiryInfo({ validFrom: null, validUntil: "2026-12-05", endsInDays: 3, planned: false })).toMatchObject({ expiryText: "endet in 3 Tagen", expiryState: "Warning" });
		expect(expiryInfo({ validFrom: "2026-12-10", validUntil: null, endsInDays: null, planned: true }).expiryText).toBe("beginnt am 10.12.2026");
		expect(shareState({ validFrom: null, validUntil: "2026-12-03", active: true, endsInDays: 1 }, new Date(2026, 11, 2)))
			.toEqual({ text: "Endet morgen", state: "Warning" });
	});
});
