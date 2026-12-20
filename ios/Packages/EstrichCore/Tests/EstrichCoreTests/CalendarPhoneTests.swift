import Foundation
import Testing
@testable import EstrichCore

/// Telefonansichten des Kalenders: zuletzt gewählte Ansicht, Tagesliste, Markierungen im Monat („+n“) und Zeitspalte der Liste.
@Suite("Kalender: Telefonansichten")
struct CalendarPhoneTests {
    private let berlin: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.locale = Locale(identifier: "de_DE")
        calendar.firstWeekday = 2
        return calendar
    }()

    private func date(_ text: String) -> Date { LocalDateTime.date(text, calendar: berlin)! }

    private func entry(_ id: String, _ start: String, _ end: String, allDay: Bool = false) -> CalendarEntry {
        let occurrence = CalendarOccurrence(eventId: UUID(), start: start, end: end, allDay: allDay, title: id, calendarId: UUID(),
                                            calendarName: "Firmenkalender", calendarColor: "#0A6ED1", canEdit: true)
        return CalendarEntry(id: id, title: id, subtitle: nil, start: date(start), end: date(end), allDay: allDay, color: "#0A6ED1",
                             source: .event(occurrence))
    }

    @Test("Zuletzt gewählte Ansicht: gespeicherter Wert, sonst überall die Liste; am Telefon nie die Woche")
    func restoresLastView() {
        #expect(CalendarViewKind.restore("month", regular: false) == .month)
        #expect(CalendarViewKind.restore("threeDays", regular: true) == .threeDays)
        // Ältere Android-Fassungen speicherten den Namen der Aufzählung.
        #expect(CalendarViewKind.restore("ThreeDays", regular: false) == .threeDays)
        #expect(CalendarViewKind.restore("Agenda", regular: true) == .agenda)
        #expect(CalendarViewKind.restore(nil, regular: false) == .agenda)
        #expect(CalendarViewKind.restore(nil, regular: true) == .agenda)
        #expect(CalendarViewKind.restore("", regular: true) == .agenda)
        #expect(CalendarViewKind.restore("unbekannt", regular: false) == .agenda)
        // Gespeicherte Woche: auf dem iPad weiter die Woche, am Telefon die Liste.
        #expect(CalendarViewKind.restore("week", regular: true) == .week)
        #expect(CalendarViewKind.restore("week", regular: false) == .agenda)
        #expect(CalendarViewKind.restore("Week", regular: false) == .agenda)
        for kind in CalendarViewKind.allCases where kind != .week {
            #expect(CalendarViewKind.restore(kind.stored, regular: false) == kind)
        }
        for kind in CalendarViewKind.allCases {
            #expect(CalendarViewKind.restore(kind.stored, regular: true) == kind)
        }
    }

    @Test("Ansichten je Gerät: Telefon Liste, Tag, 3 Tage und Monat; iPad zusätzlich die Woche")
    func availableViews() {
        #expect(CalendarViewKind.available(regular: false) == [.agenda, .day, .threeDays, .month])
        #expect(CalendarViewKind.available(regular: true) == [.agenda, .day, .threeDays, .week, .month])
        #expect(CalendarViewKind.week.shown(regular: false) == .agenda)
        #expect(CalendarViewKind.week.shown(regular: true) == .week)
        #expect(CalendarViewKind.day.shown(regular: false) == .day)
    }

    @Test("Tagesliste: nur Einträge des Tages, jeder einmal, ganztägige zuerst, dann nach Beginn")
    func dayList() {
        let day = date("2026-12-18T00:00:00")
        let list = [
            entry("spaet", "2026-12-18T15:00:00", "2026-12-18T16:00:00"),
            entry("frueh", "2026-12-18T08:00:00", "2026-12-18T09:00:00"),
            entry("messe", "2026-12-17T00:00:00", "2026-12-19T00:00:00", allDay: true),
            entry("morgen", "2026-12-19T08:00:00", "2026-12-19T09:00:00"),
            entry("frueh", "2026-12-18T08:00:00", "2026-12-18T09:00:00"),
        ]
        #expect(CalendarPhone.dayList(list, day: day, calendar: berlin).map(\.id) == ["messe", "frueh", "spaet"])
        #expect(CalendarPhone.dayList([], day: day, calendar: berlin).isEmpty)
    }

    @Test("Monat: höchstens zwei Markierungen je Tag, der Rest als +n")
    func monthMarks() {
        let day = date("2026-12-18T00:00:00")
        let five = (0 ..< 5).map { entry("t\($0)", "2026-12-18T0\($0 + 1):00:00", "2026-12-18T0\($0 + 2):00:00") }
        let marks = CalendarPhone.dayMarks(five, day: day, calendar: berlin)
        #expect(marks.shown.map(\.id) == ["t0", "t1"])
        #expect(marks.more == 3)
        let two = CalendarPhone.dayMarks(Array(five.prefix(2)), day: day, calendar: berlin)
        #expect(two.shown.count == 2 && two.more == 0)
        let three = CalendarPhone.dayMarks(Array(five.prefix(3)), day: day, calendar: berlin)
        #expect(three.shown.count == 2 && three.more == 1)
        let empty = CalendarPhone.dayMarks([], day: day, calendar: berlin)
        #expect(empty.shown.isEmpty && empty.more == 0)
        // Ungültige Grenze: keine Balken, alles in der Zahl, kein Absturz.
        let none = CalendarPhone.dayMarks(five, day: day, limit: -1, calendar: berlin)
        #expect(none.shown.isEmpty && none.more == 5)
    }

    private func column(_ entry: CalendarEntry, _ day: String) -> String {
        let value = CalendarPhone.timeColumn(entry, day: date(day), calendar: berlin)
        return [value.primary, value.secondary].compactMap { $0 }.joined(separator: "|")
    }

    @Test("Zeitspalte der Liste: Beginn und Ende, ganztägig, mehrtägig ab und bis")
    func timeColumn() {
        let normal = entry("a", "2026-12-18T07:05:00", "2026-12-18T09:30:00")
        #expect(column(normal, "2026-12-18T00:00:00") == "07:05|09:30")
        let allDay = entry("b", "2026-12-18T00:00:00", "2026-12-20T00:00:00", allDay: true)
        #expect(column(allDay, "2026-12-19T00:00:00") == "ganztägig")
        let night = entry("c", "2026-12-18T18:00:00", "2026-12-20T10:00:00")
        #expect(column(night, "2026-12-18T00:00:00") == "ab 18:00")
        #expect(column(night, "2026-12-19T00:00:00") == "ganztägig")
        #expect(column(night, "2026-12-20T00:00:00") == "bis 10:00")
    }
}
