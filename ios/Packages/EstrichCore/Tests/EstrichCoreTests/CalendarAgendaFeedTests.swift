import Foundation
import Testing
@testable import EstrichCore

@Suite("Kalender: Terminübersicht und Seiten")
struct CalendarAgendaFeedTests {
    private let berlin: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.firstWeekday = 2
        calendar.minimumDaysInFirstWeek = 4
        return calendar
    }()

    private func date(_ text: String) -> Date { LocalDateTime.date(text, calendar: berlin)! }

    private func entry(_ id: String, _ start: String, _ end: String, allDay: Bool = false) -> CalendarEntry {
        CalendarEntry(id: id, title: id, subtitle: nil, start: date(start), end: date(end), allDay: allDay, color: "#0A6ED1",
                      source: .event(CalendarOccurrence(eventId: UUID(), start: start, end: end, allDay: allDay, title: id, calendarId: UUID(),
                                                        calendarName: "Firmenkalender", calendarColor: "#0A6ED1", canEdit: true)))
    }

    private func snapshot(_ events: [CalendarOccurrence], from: String, to: String, loadedAt: Date, current: Bool = true) -> CalendarAgenda.Snapshot {
        CalendarAgenda.Snapshot(calendars: [], layers: [], events: events,
                                overlay: CalendarOverlay(from: from, to: to, items: [], holidays: [CalendarHoliday(date: from, name: "Feiertag \(from)")]),
                                from: from, to: to, loadedAt: loadedAt, isCurrent: current)
    }

    @Test("Übersicht: Tage mit Terminen, heute immer, leere Tage zusammengefasst, Monatsüberschriften")
    func rowsGroupAndCompress() {
        let entries = [
            entry("heute früh", "2026-12-15T08:00:00", "2026-12-15T09:00:00"),
            entry("ganztägig", "2026-12-15T00:00:00", "2026-12-16T00:00:00", allDay: true),
            entry("Freitag", "2026-12-18T10:00:00", "2026-12-18T11:00:00"),
            entry("über Neujahr", "2026-12-31T00:00:00", "2027-01-02T00:00:00", allDay: true),
        ]
        let rows = CalendarAgendaFeed.rows(entries, from: date("2026-12-14T00:00:00"), to: date("2027-01-04T00:00:00"),
                                     today: date("2026-12-15T12:00:00"), calendar: berlin)
        let kinds = rows.map { row -> String in
            switch row {
            case let .month(month): "M\(berlin.component(.month, from: month))"
            case let .day(day, items): "D\(berlin.component(.day, from: day)):\(items.map(\.id).joined(separator: "+"))"
            case let .gap(from, to): "G\(berlin.component(.day, from: from))-\(berlin.component(.day, from: to))"
            case let .week(from, to): "W\(berlin.component(.day, from: from))-\(berlin.component(.day, from: to))"
            }
        }
        #expect(kinds == [
            "M12", "W14-20", "G14-14", "D15:ganztägig+heute früh", "G16-17", "D18:Freitag", "G19-20", "W21-27", "G21-27",
            "W28-31", "G28-30", "D31:über Neujahr", "M1", "W1-3", "D1:über Neujahr", "G2-3", "W4-4", "G4-4",
        ])
        // Heute ohne Termine bleibt sichtbar (leerer Tag), sonst fallen leere Tage in die Lücke.
        let empty = CalendarAgendaFeed.rows([], from: date("2026-12-14T00:00:00"), to: date("2026-12-20T00:00:00"), today: date("2026-12-15T09:00:00"), calendar: berlin)
        #expect(empty.count == 5)
        if case let .day(day, items) = empty[3] {
            #expect(berlin.component(.day, from: day) == 15)
            #expect(items.isEmpty)
        } else {
            Issue.record("Heute fehlt")
        }
        // Eindeutige Kennungen für die Liste.
        #expect(Set(rows.map(\.id)).count == rows.count)
        #expect(CalendarAgendaFeed.gapText(from: date("2026-12-16T00:00:00"), to: date("2026-12-18T00:00:00"), calendar: berlin).hasPrefix("Keine Termine bis 18."))
        #expect(CalendarAgendaFeed.gapText(from: date("2026-12-16T00:00:00"), to: date("2026-12-16T00:00:00"), calendar: berlin).hasPrefix("Keine Termine am 16."))
        #expect(CalendarAgendaFeed.weekText(from: date("2026-12-14T00:00:00"), to: date("2026-12-20T00:00:00"), calendar: berlin) == "14. bis 20. Dezember")
        #expect(CalendarAgendaFeed.weekText(from: date("2026-12-31T00:00:00"), to: date("2026-12-31T00:00:00"), calendar: berlin) == "31. Dezember")
    }

    @Test("Übersicht: Hunderte Termine bleiben schnell und stehen an jedem berührten Tag")
    func rowsManyEntries() {
        var entries: [CalendarEntry] = []
        for day in 1 ... 28 {
            for hour in 6 ..< 18 {
                let text = String(format: "2027-02-%02dT%02d:00:00", day, hour)
                let end = String(format: "2027-02-%02dT%02d:45:00", day, hour)
                entries.append(entry("t\(day)-\(hour)", text, end))
            }
        }
        let rows = CalendarAgendaFeed.rows(entries, from: date("2027-02-01T00:00:00"), to: date("2027-02-28T00:00:00"), today: date("2026-12-15T00:00:00"),
                                     calendar: berlin)
        let days = rows.compactMap { row -> Int? in if case let .day(_, items) = row { items.count } else { nil } }
        #expect(days.count == 28)
        #expect(days.allSatisfy { $0 == 12 })
    }

    @Test("Seiten: monatsweise, sechs Wochen ab Montag; beim Öffnen heute, danach Folge- und Vormonat")
    func paging() {
        let today = date("2026-12-15T10:00:00")
        let page = CalendarPaging.page(containing: today, calendar: berlin)
        #expect(page == date("2026-12-01T00:00:00"))
        let range = CalendarPaging.range(of: page, calendar: berlin)
        #expect(range.from == date("2026-11-30T00:00:00"))
        #expect(range.to == date("2027-01-10T00:00:00"))
        #expect(CalendarPaging.initialPages(today: today, calendar: berlin) == [
            date("2026-12-01T00:00:00"), date("2027-01-01T00:00:00"), date("2026-11-01T00:00:00"),
        ])
        let span = CalendarPaging.span(of: [date("2026-11-01T00:00:00"), date("2027-01-01T00:00:00"), page], calendar: berlin)
        #expect(span?.from == date("2026-11-01T00:00:00"))
        #expect(span?.to == date("2027-01-31T00:00:00"))
        #expect(CalendarPaging.shift(page, by: -12, calendar: berlin) == date("2025-12-01T00:00:00"))
    }

    @Test("Seiten zusammenführen: keine Doppelten, neuester Stand gewinnt, offline sobald eine Seite gespeichert ist")
    func mergePages() {
        let shared = UUID()
        func occurrence(_ id: UUID, _ start: String, title: String) -> CalendarOccurrence {
            CalendarOccurrence(eventId: id, start: start, end: start, allDay: false, title: title, calendarId: UUID(), calendarName: "Kalender",
                               calendarColor: "#0A6ED1", canEdit: true)
        }
        let older = snapshot([occurrence(shared, "2026-12-31T09:00:00", title: "alt"), occurrence(UUID(), "2026-12-02T09:00:00", title: "Dezember")],
                             from: "2026-11-30", to: "2027-01-10", loadedAt: Date(timeIntervalSince1970: 100))
        let newer = snapshot([occurrence(shared, "2026-12-31T09:00:00", title: "neu"), occurrence(UUID(), "2027-01-20T09:00:00", title: "Januar")],
                             from: "2026-12-28", to: "2027-02-07", loadedAt: Date(timeIntervalSince1970: 200), current: false)
        let merged = CalendarPaging.merge([newer, older])
        #expect(merged?.events.count == 3)
        #expect(merged?.events.first { $0.eventId == shared }?.title == "neu")
        #expect(merged?.from == "2026-11-30")
        #expect(merged?.to == "2027-02-07")
        #expect(merged?.isCurrent == false)
        #expect(merged?.overlay?.holidays.map(\.date) == ["2026-11-30", "2026-12-28"])
        #expect(CalendarPaging.merge([]) == nil)
    }

    @Test("Gelöschte Termine verschwinden auch aus überlappenden älteren Seiten")
    func mergeDropsDeletedFromOlderPages() {
        func occurrence(_ id: UUID, _ start: String, title: String) -> CalendarOccurrence {
            CalendarOccurrence(eventId: id, start: start, end: start, allDay: false, title: title, calendarId: UUID(), calendarName: "Kalender",
                               calendarColor: "#0A6ED1", canEdit: true)
        }
        let deleted = UUID()
        let moved = UUID()
        let older = snapshot([occurrence(deleted, "2026-12-30T09:00:00", title: "geloescht"), occurrence(moved, "2027-01-05T09:00:00", title: "alt"),
                              occurrence(UUID(), "2026-12-02T09:00:00", title: "bleibt")],
                             from: "2026-11-30", to: "2027-01-10", loadedAt: Date(timeIntervalSince1970: 100))
        let newer = snapshot([occurrence(moved, "2027-01-12T09:00:00", title: "neu")],
                             from: "2026-12-28", to: "2027-02-07", loadedAt: Date(timeIntervalSince1970: 200))
        for order in [[older, newer], [newer, older]] {
            #expect(CalendarPaging.merge(order)?.events.map(\.title) == ["bleibt", "neu"])
        }
    }

    @Test("Termin aus Benachrichtigung finden")
    func focusEntry() {
        let id = UUID()
        func item(_ start: String) -> CalendarEntry {
            CalendarEntry(id: "\(id.key)|\(start)", title: "Serie", subtitle: nil, start: date(start), end: date(start), allDay: false, color: "#0A6ED1",
                          source: .event(CalendarOccurrence(eventId: id, start: start, end: start, allDay: false, title: "Serie", calendarId: UUID(),
                                                            calendarName: "Firmenkalender", calendarColor: "#0A6ED1", canEdit: true)))
        }
        let entries = [entry("andere", "2026-12-16T08:00:00", "2026-12-16T09:00:00"), item("2026-12-14T09:00:00"), item("2026-12-21T09:00:00")]
        #expect(CalendarFocus.entry(in: entries, eventId: id, day: date("2026-12-21T00:00:00"), calendar: berlin)?.start == date("2026-12-21T09:00:00"))
        #expect(CalendarFocus.entry(in: entries, eventId: id, day: date("2026-12-20T00:00:00"), calendar: berlin)?.start == date("2026-12-21T09:00:00"))
        #expect(CalendarFocus.entry(in: entries, eventId: id, day: nil, calendar: berlin)?.start == date("2026-12-14T09:00:00"))
        #expect(CalendarFocus.entry(in: entries, eventId: UUID(), day: nil, calendar: berlin) == nil)
    }
}
