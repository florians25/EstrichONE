import Foundation
import Testing
@testable import EstrichCore

/// Wiederholung wie im Web (web/test/calendarEventText.test.ts): gleiche Vorlagen, gleiche Texte.
@Suite("Kalender: Wiederholung")
struct CalendarRepeatTests {
    private let berlin: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.firstWeekday = 2
        return calendar
    }()

    /// Dienstag, 15. Dezember 2026, 9:00 Uhr.
    private var start: Date { LocalDateTime.date("2026-12-15T09:00:00", calendar: berlin)! }

    private func rule(_ frequency: String, interval: Int? = 1, weekdays: [String]? = nil, until: String? = nil, count: Int? = nil) -> CalendarRecurrence {
        CalendarRecurrence(frequency: frequency, interval: interval, weekdays: weekdays, until: until, count: count)
    }

    @Test("Vorlagen passend zum ersten Termin")
    func presets() {
        #expect(CalendarRepeat.options(start: start, calendar: berlin).map(\.text) == [
            "Nie", "Täglich", "Werktags (Mo bis Fr)", "Wöchentlich am Dienstag", "Monatlich am 15.", "Jährlich am 15. Dezember", "Benutzerdefiniert",
        ])
        #expect(CalendarRepeat.rule(of: .workdays, start: start, calendar: berlin)?.weekdays == ["monday", "tuesday", "wednesday", "thursday", "friday"])
        #expect(CalendarRepeat.rule(of: .weekly, start: start, calendar: berlin)?.weekdays == ["tuesday"])
        #expect(CalendarRepeat.rule(of: .none, start: start, calendar: berlin) == nil)
        #expect(CalendarRepeat.rule(of: .custom, start: start, calendar: berlin) == nil)
    }

    @Test("Vorlage einer gespeicherten Regel, sonst benutzerdefiniert")
    func presetOfRule() {
        #expect(CalendarRepeat.preset(of: nil, start: start, calendar: berlin) == .none)
        #expect(CalendarRepeat.preset(of: .none, start: start, calendar: berlin) == .none)
        #expect(CalendarRepeat.preset(of: rule("weekly", weekdays: ["tuesday"]), start: start, calendar: berlin) == .weekly)
        #expect(CalendarRepeat.preset(of: rule("weekly", interval: nil), start: start, calendar: berlin) == .weekly)
        #expect(CalendarRepeat.preset(of: rule("weekly", weekdays: ["friday", "monday", "tuesday", "wednesday", "thursday"]), start: start, calendar: berlin) == .workdays)
        #expect(CalendarRepeat.preset(of: rule("weekly", weekdays: ["monday"]), start: start, calendar: berlin) == .custom)
        #expect(CalendarRepeat.preset(of: rule("daily", interval: 2), start: start, calendar: berlin) == .custom)
        #expect(CalendarRepeat.preset(of: rule("monthly", count: 5), start: start, calendar: berlin) == .custom)
        #expect(CalendarRepeat.preset(of: rule("yearly"), start: start, calendar: berlin) == .yearly)
    }

    @Test("Regel als lesbarer Satz und Zusammenfassung")
    func texts() {
        #expect(CalendarRepeat.text(rule("none"), start: start, calendar: berlin) == "")
        #expect(CalendarRepeat.text(rule("weekly", weekdays: ["tuesday"]), start: start, calendar: berlin) == "Wöchentlich am Dienstag")
        #expect(CalendarRepeat.text(rule("weekly", interval: 2, weekdays: ["wednesday", "monday"], until: "2027-03-31"), start: start, calendar: berlin)
            == "Alle 2 Wochen am Montag und Mittwoch, bis 31.03.2027")
        #expect(CalendarRepeat.text(rule("daily", interval: 3, count: 10), start: start, calendar: berlin) == "Alle 3 Tage, 10 Mal")
        #expect(CalendarRepeat.text(rule("weekly", weekdays: CalendarRepeat.workdays), start: start, calendar: berlin) == "Werktags (Mo bis Fr)")
        #expect(CalendarRepeat.text(rule("monthly", interval: 2), start: start, calendar: berlin) == "Alle 2 Monate am 15.")
        #expect(CalendarRepeat.text(rule("yearly"), start: start, calendar: berlin) == "Jährlich am 15. Dezember")
        #expect(CalendarRepeat.text(rule("weekly", weekdays: ["monday", "wednesday", "friday"]), start: start, calendar: berlin)
            == "Wöchentlich am Montag, Mittwoch und Freitag")
        #expect(CalendarRepeat.summary(rule("weekly", weekdays: ["wednesday"], until: "2027-04-28"), start: start, calendar: berlin)
            == "Wöchentlich am Mittwoch, bis 28.04.2027.")
        #expect(CalendarRepeat.summary(nil, start: start, calendar: berlin) == "")
    }

    @Test("Benutzerdefiniert: Vorschläge aus dem Beginn, Regel bauen und lesen")
    func custom() {
        var custom = CalendarRepeatCustom(rule: nil, start: start, calendar: berlin)
        #expect(custom.frequency == "weekly")
        #expect(custom.interval == 1)
        #expect(custom.weekdays == ["tuesday"])
        #expect(custom.end == .never)
        #expect(CalendarDay.string(custom.until, calendar: berlin) == "2027-03-15")
        #expect(custom.count == 10)
        #expect(custom.rule(calendar: berlin) == rule("weekly", weekdays: ["tuesday"]))

        custom.interval = 2
        custom.toggle("monday")
        custom.toggle("friday")
        custom.toggle("tuesday")
        #expect(custom.orderedWeekdays == ["monday", "friday"])
        custom.end = .until
        custom.until = LocalDateTime.date("2027-04-28T00:00:00", calendar: berlin)!
        let built = custom.rule(calendar: berlin)
        #expect(built == rule("weekly", interval: 2, weekdays: ["monday", "friday"], until: "2027-04-28"))
        #expect(CalendarRepeat.summary(built, start: start, calendar: berlin) == "Alle 2 Wochen am Montag und Freitag, bis 28.04.2027.")

        // Der letzte Wochentag bleibt gewählt.
        var single = CalendarRepeatCustom(rule: nil, start: start, calendar: berlin)
        single.toggle("tuesday")
        #expect(single.weekdays == ["tuesday"])
        // Ein einzelner Wochentag folgt dem Beginn.
        single.follow(start: LocalDateTime.date("2026-12-17T09:00:00", calendar: berlin)!, calendar: berlin)
        #expect(single.weekdays == ["thursday"])

        // Gespeicherte Regel lesen: Abstand, Ende nach Anzahl, Einheit passend zur Zahl.
        let read = CalendarRepeatCustom(rule: rule("daily", interval: 3, count: 12), start: start, calendar: berlin)
        #expect(read.frequency == "daily")
        #expect(read.interval == 3)
        #expect(read.end == .count)
        #expect(read.count == 12)
        #expect(read.rule(calendar: berlin) == rule("daily", interval: 3, count: 12))
        let until = CalendarRepeatCustom(rule: rule("monthly", until: "2027-06-30"), start: start, calendar: berlin)
        #expect(until.end == .until)
        #expect(CalendarDay.string(until.until, calendar: berlin) == "2027-06-30")
        #expect(CalendarRepeatCustom.unit("weekly", interval: 1) == "Woche")
        #expect(CalendarRepeatCustom.unit("weekly", interval: 2) == "Wochen")
        #expect(CalendarRepeatCustom.unit("daily", interval: 5) == "Tage")
        #expect(CalendarRepeatCustom.End.allCases.map(\.title) == ["Nie", "Am", "Nach"])
    }

    @Test("Auswahl im Formular: Vorlage oder benutzerdefiniert, Regel für den Termin")
    func choice() {
        var choice = CalendarRepeatChoice(rule: nil, start: start, calendar: berlin)
        #expect(choice.preset == .none)
        #expect(choice.rule(start: start, calendar: berlin) == nil)
        choice.preset = .workdays
        #expect(choice.rule(start: start, calendar: berlin)?.weekdays == CalendarRepeat.workdays)
        choice.preset = .custom
        choice.custom.end = .count
        choice.custom.count = 6
        #expect(choice.summary(start: start, calendar: berlin) == "Wöchentlich am Dienstag, 6 Mal.")
        let stored = CalendarRepeatChoice(rule: rule("weekly", interval: 2, weekdays: ["tuesday"]), start: start, calendar: berlin)
        #expect(stored.preset == .custom)
        #expect(stored.custom.interval == 2)
    }

    @Test("Serie bearbeiten: aus einem späteren Termin bleibt der erste Tag, dieser und folgende behält die Regel")
    func seriesScopes() {
        let series = UUID(uuidString: "0193a1b2-ca00-7000-8000-000000000009")!
        let calendarId = UUID(uuidString: "0193a1b2-ca00-7000-8000-000000000001")!
        let detail = CalendarEventDetail(id: series, calendarId: calendarId, title: "Frühbesprechung", allDay: false, start: "2026-11-02T07:00:00",
                                         end: "2026-11-02T07:30:00", recurrence: rule("weekly", weekdays: CalendarRepeat.workdays), canEdit: true, version: 2)
        let occurrence = CalendarOccurrence(eventId: series, occurrenceDate: "2026-11-05", start: "2026-11-05T07:00:00", end: "2026-11-05T07:30:00",
                                            allDay: false, title: "Frühbesprechung", calendarId: calendarId, calendarName: "Kolonne",
                                            calendarColor: "#0A6ED1", canEdit: true, isRecurring: true)
        // Ganze Serie: Uhrzeit von 7:00 auf 7:30 geändert, gespeichert ab dem ersten Termin.
        var whole = CalendarEventDraft(editing: detail, occurrence: occurrence, scope: .series, calendar: berlin)
        #expect(LocalDateTime.string(whole.start, calendar: berlin) == "2026-11-05T07:00:00")
        whole.start = LocalDateTime.date("2026-11-05T07:30:00", calendar: berlin)!
        whole.end = LocalDateTime.date("2026-11-05T08:15:00", calendar: berlin)!
        #expect(whole.payload()["start"]?.string == "2026-11-02T07:30:00")
        #expect(whole.payload()["end"]?.string == "2026-11-02T08:15:00")
        #expect(whole.payload()["recurrence"]?["weekdays"]?.array?.count == 5)
        #expect(whole.payload()["seriesId"] == nil)

        // Dieser und alle folgenden: eigener Termin ab diesem Tag, Regel änderbar und mitgesendet.
        var following = CalendarEventDraft(editing: detail, occurrence: occurrence, scope: .following, calendar: berlin)
        following.recurrence = rule("weekly", weekdays: ["thursday"])
        let payload = following.payload()
        #expect(payload["scope"]?.string == "following")
        #expect(payload["seriesId"]?.string == series.key)
        #expect(payload["start"]?.string == "2026-11-05T07:00:00")
        #expect(payload["recurrence"]?["weekdays"]?.array == [.string("thursday")])

        // Nur dieser Termin: ohne Wiederholung.
        let single = CalendarEventDraft(editing: detail, occurrence: occurrence, scope: .occurrence, calendar: berlin)
        #expect(single.recurrence == nil)
        #expect(single.payload()["recurrence"] == nil)

        // „Nie“ wird bei der ganzen Serie ausdrücklich gesendet.
        var stop = CalendarEventDraft(editing: detail, calendar: berlin)
        stop.recurrence = nil
        #expect(stop.payload()["recurrence"]?["frequency"]?.string == "none")
    }
}
