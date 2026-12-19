import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif
import Testing
@testable import EstrichCore

@Suite("Kalender", .serialized)
struct CalendarTests {
    private let berlin: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.firstWeekday = 2
        return calendar
    }()

    private let company = UUID(uuidString: "0193a1b2-ca00-7000-8000-000000000001")!
    private let personal = UUID(uuidString: "0193a1b2-ca00-7000-8000-000000000002")!

    private func makeStore() throws -> LocalStore {
        let directory = FileManager.default.temporaryDirectory.appending(path: "calendar-\(UUID().uuidString)")
        let key = SymmetricKey(size: .bits256)
        return LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: key, migrations: LocalStore.schema))
    }

    private func makeClient(_ transport: RoutingTransport) -> AuthorizedClient {
        AuthorizedClient(api: APIClient(server: Samples.server, transport: transport), session: StoredSession(Samples.tokens()), keys: nil,
                         persist: { _ in }, ended: { _ in })
    }

    private func entry(_ id: String, _ start: String, _ end: String, allDay: Bool = false) -> CalendarEntry {
        CalendarEntry(id: id, title: id, subtitle: nil, start: LocalDateTime.date(start, calendar: berlin)!, end: LocalDateTime.date(end, calendar: berlin)!,
                      allDay: allDay, color: "#0A6ED1", source: .event(CalendarOccurrence(eventId: UUID(), start: start, end: end, allDay: allDay, title: id,
                                                                                          calendarId: UUID(), calendarName: "Firmenkalender",
                                                                                          calendarColor: "#0A6ED1", canEdit: true)))
    }

    private func planning(_ id: String, _ start: String, _ end: String) -> CalendarEntry {
        CalendarEntry(id: id, title: id, subtitle: nil, start: LocalDateTime.date(start, calendar: berlin)!, end: LocalDateTime.date(end, calendar: berlin)!,
                      allDay: false, color: "#E9730C", source: .overlay(CalendarOverlayItem(layer: "planning", id: UUID(), title: id, day: "2026-11-04",
                                                                                          start: start, end: end, allDay: false, color: "#E9730C")))
    }

    @Test("Fünf gleichzeitige Termine stehen nebeneinander, spätere nutzen frei gewordene Spalten und werden breiter")
    func overlapLayout() {
        let day = LocalDateTime.date("2026-11-04T00:00:00", calendar: berlin)!
        let entries = [
            entry("a", "2026-11-04T08:00:00", "2026-11-04T10:00:00"),
            entry("b", "2026-11-04T08:00:00", "2026-11-04T09:00:00"),
            entry("c", "2026-11-04T08:30:00", "2026-11-04T09:30:00"),
            entry("d", "2026-11-04T08:30:00", "2026-11-04T12:00:00"),
            entry("e", "2026-11-04T08:45:00", "2026-11-04T09:15:00"),
            entry("f", "2026-11-04T09:30:00", "2026-11-04T10:00:00"),
            entry("g", "2026-11-04T14:00:00", "2026-11-04T14:10:00"),
            entry("ganz", "2026-11-04T00:00:00", "2026-11-05T00:00:00", allDay: true),
            // Einsatz der Baustellenplanung über den ganzen Tag: Kopfzeile, nimmt im Raster keine Spalte weg.
            planning("einsatz", "2026-11-04T07:00:00", "2026-11-04T15:00:00"),
        ]
        #expect(planning("x", "2026-11-04T07:00:00", "2026-11-04T15:00:00").inHeader(calendar: berlin))
        let placements = Dictionary(uniqueKeysWithValues: CalendarDayLayout.layout(entries, day: day, calendar: berlin).map { ($0.id, $0) })
        #expect(placements["ganz"] == nil && placements["einsatz"] == nil)
        #expect(placements.count == 7)
        let first = ["a", "b", "c", "d", "e"].compactMap { placements[$0] }
        #expect(Set(first.map(\.column)) == [0, 1, 2, 3, 4])
        #expect(first.allSatisfy { $0.columns == 5 })
        // „f“ beginnt mindestens 45 Minuten nach allen noch laufenden Terminen: eingerückt darübergelegt (Kaskade).
        let f = placements["f"]!
        #expect(f.depth == 1)
        #expect(f.leadingFraction == CalendarDayLayout.cascadeIndent)
        #expect(abs(f.widthFraction - (1 - CalendarDayLayout.cascadeIndent)) < 0.0001)
        #expect(f.startMinute == 9 * 60 + 30)
        // Einzelner kurzer Termin: volle Breite, Mindesthöhe 30 Minuten.
        let g = placements["g"]!
        #expect(g.columns == 1 && g.span == 1 && g.column == 0)
        #expect(g.endMinute - g.startMinute == CalendarDayLayout.minimumMinutes)
        #expect(placements["a"]!.leadingFraction == 0)
        #expect(placements["e"]!.widthFraction == 0.2)
    }

    @Test("Überlappung wie im Google Kalender: kurzer Termin daneben, späterer eingerückt darüber")
    func cascadeLayout() {
        let day = LocalDateTime.date("2026-11-04T00:00:00", calendar: berlin)!
        let entries = [
            entry("lang", "2026-11-04T12:00:00", "2026-11-04T15:00:00"),
            entry("kurz", "2026-11-04T12:30:00", "2026-11-04T13:30:00"),
            entry("spaet", "2026-11-04T14:05:00", "2026-11-04T15:05:00"),
        ]
        let placements = CalendarDayLayout.layout(entries, day: day, calendar: berlin)
        let byId = Dictionary(uniqueKeysWithValues: placements.map { ($0.id, $0) })
        #expect(byId["lang"]!.leadingFraction == 0 && byId["lang"]!.widthFraction == 0.5)
        #expect(byId["kurz"]!.leadingFraction == 0.5)
        #expect(byId["spaet"]!.depth == 1)
        #expect(byId["spaet"]!.leadingFraction == CalendarDayLayout.cascadeIndent)
        #expect(placements.last?.id == "spaet")
    }

    @Test("Zu viele parallele Termine: lesbare Kacheln und „+N“")
    func overflowLayout() {
        let day = LocalDateTime.date("2026-11-04T00:00:00", calendar: berlin)!
        let five = (1 ... 5).map { entry("t\($0)", "2026-11-04T09:00:00", "2026-11-04T10:00:00") }
        let placements = CalendarDayLayout.layout(five, day: day, maxColumns: 3, calendar: berlin)
        #expect(placements.filter { !$0.isMore }.count == 2)
        #expect(placements.filter(\.isMore).count == 1)
        #expect(placements.first(where: \.isMore)?.more.count == 3)
        #expect(CalendarDayLayout.maxColumns(width: 150) == 3)
        #expect(CalendarDayLayout.maxColumns(width: 40) == 2)
        #expect(CalendarDayLayout.textLines(minutes: 30) == 1)
    }

    @Test("Balken: mehrtägige laufen durch, Einzeltage darunter; Schrift mit Kontrast")
    func bars() {
        let days = (0 ..< 7).map { LocalDateTime.date("2026-11-0\($0 + 2)T00:00:00", calendar: berlin)! }
        let entries = [
            entry("urlaub", "2026-11-02T00:00:00", "2026-11-03T00:00:00", allDay: true),
            entry("messe", "2026-11-02T00:00:00", "2026-11-05T00:00:00", allDay: true),
            entry("spaeter", "2026-11-06T00:00:00", "2026-11-07T00:00:00", allDay: true),
        ]
        let bars = Dictionary(uniqueKeysWithValues: CalendarDayLayout.bars(entries, days: days, calendar: berlin).map { ($0.id, $0) })
        #expect(bars["messe"] == CalendarDayLayout.Bar(id: "messe", first: 0, last: 2, lane: 0))
        #expect(bars["urlaub"]?.lane == 1)
        #expect(bars["spaeter"]?.lane == 0)
        #expect(CalendarContrast.prefersDarkText("#F5C518"))
        #expect(!CalendarContrast.prefersDarkText("#0A6ED1"))
    }

    @Test("Monatsansicht: höchstens drei Zeilen, der Rest als „+n weitere“; ganztägige zuerst")
    func monthCell() {
        let entries = (0 ..< 6).map { entry("t\($0)", "2026-11-04T0\($0 + 1):00:00", "2026-11-04T0\($0 + 2):00:00") }
            + [entry("ganz", "2026-11-04T00:00:00", "2026-11-05T00:00:00", allDay: true)]
        let cell = CalendarDayLayout.monthCell(entries, capacity: 3)
        #expect(cell.shown.map(\.id) == ["ganz", "t0"])
        #expect(cell.more == 5)
        #expect(CalendarDayLayout.monthCell(Array(entries.prefix(3)), capacity: 3).more == 0)
    }

    @Test("Mehrtägige Termine: an jedem Tag sichtbar, in der Tagesleiste statt im Raster")
    func multiDay() {
        let trip = entry("messe", "2026-11-04T09:00:00", "2026-11-06T17:00:00")
        let thursday = LocalDateTime.date("2026-11-05T00:00:00", calendar: berlin)!
        let saturday = LocalDateTime.date("2026-11-07T00:00:00", calendar: berlin)!
        #expect(trip.touches(day: thursday, calendar: berlin))
        #expect(!trip.touches(day: saturday, calendar: berlin))
        #expect(trip.isBanner(calendar: berlin))
        #expect(CalendarDayLayout.layout([trip], day: thursday, calendar: berlin).isEmpty)
        #expect(LocalDateTime.string(LocalDateTime.date("2026-11-04T08:15:00", calendar: berlin)!, calendar: berlin) == "2026-11-04T08:15:00")
    }

    @Test("Laden, offline aus dem Speicher, Kalender und Baustellenplanung aus- und einblenden, auch ohne Verbindung")
    func loadAndToggle() async throws {
        let store = try makeStore()
        let transport = RoutingTransport()
        let mine = UUID()
        transport.on("GET", "/api/v1/calendar/calendars", reply: .json("""
            [{"id":"\(company.key)","name":"Firmenkalender","description":null,"color":"#0A6ED1","kind":"shared","ownerUserId":null,"sortOrder":0,
              "isActive":true,"canEdit":true,"version":1,"access":"edit","hidden":false,"displayColor":null},
             {"id":"\(personal.key)","name":"Mein Kalender","color":"#107E3E","kind":"personal","sortOrder":0,"isActive":true,"canEdit":true,
              "version":1,"hidden":false,"displayColor":"#AA0000"}]
            """))
        transport.on("GET", "/api/v1/calendar/layers", reply: .json("""
            [{"key":"planning","name":"Baustellenplanung","color":"#E9730C","hidden":false,"filter":"mine","available":true,"canSeeAll":true,"hint":null},
             {"key":"absences","name":"Abwesenheiten","color":"#6C32A9","hidden":true,"filter":null,"available":true,"canSeeAll":true,"hint":null}]
            """))
        transport.on("GET", "/api/v1/calendar/events") { request in
            #expect(request.url?.query()?.contains("from=2026-11-01") == true)
            return .json("""
                [{"eventId":"\(UUID().key)","occurrenceDate":null,"start":"2026-11-04T08:00:00","end":"2026-11-04T09:00:00","allDay":false,
                  "title":"Baubesprechung","location":"Büro","description":null,"kind":"meeting","color":null,"calendarId":"\(company.key)",
                  "calendarName":"Firmenkalender","calendarColor":"#0A6ED1","isRecurring":false,"canEdit":true,"participants":[],"crews":[],
                  "people":[],"bauakteId":null,"bauakteNumber":null,"bauakteTitle":null,"version":3,"myResponse":"needsAction"},
                 {"eventId":"\(UUID().key)","start":"2026-11-04T12:00:00","end":"2026-11-04T13:00:00","allDay":false,"title":"Arzt",
                  "kind":"appointment","calendarId":"\(personal.key)","calendarName":"Mein Kalender","calendarColor":"#107E3E","isRecurring":false,
                  "canEdit":true,"participants":[],"people":[],"version":1}]
                """)
        }
        transport.on("GET", "/api/v1/calendar/overlay") { request in
            // Mit „Alle“ geladen (erlaubt), damit „Meine“ auch offline umschaltbar ist.
            #expect(request.url?.query()?.contains("planning=all") == true)
            return .json("""
                {"from":"2026-11-01","to":"2026-11-30","planningFilter":"all","planningAvailable":true,"absencesAvailable":true,
                 "items":[{"layer":"planning","id":"\(UUID().key)","title":"2026-090 Halle","subtitle":"Kolonne Huber","day":"2026-11-04",
                   "start":"2026-11-04T07:00:00","end":"2026-11-04T15:00:00","allDay":false,"color":"#E9730C","bauakteId":"\(UUID().key)",
                   "people":[{"id":"\(mine.key)","name":"Max Huber"}],"resources":[],"mine":true,"warnings":[]},
                  {"layer":"planning","id":"\(UUID().key)","title":"2026-091 Wohnhaus","day":"2026-11-04","start":"2026-11-04T07:00:00",
                   "end":"2026-11-04T12:00:00","allDay":false,"color":"#E9730C","people":[],"resources":[],"mine":false,"warnings":[]},
                  {"layer":"absences","id":"\(UUID().key)","title":"Urlaub Lukas","day":"2026-11-04","start":"2026-11-04T00:00:00",
                   "end":"2026-11-05T00:00:00","allDay":true,"color":"#6C32A9","people":[],"resources":[],"mine":false,"warnings":[]}],
                 "holidays":[{"date":"2026-11-01","name":"Allerheiligen"}]}
                """)
        }
        transport.on("PUT", "/api/v1/calendar/preferences/\(personal.key)", reply: .noContent)
        transport.on("PUT", "/api/v1/calendar/preferences/layer:planning", reply: .noContent)
        transport.on("GET", "/api/v1/settings", reply: .json(#"{"settings":{"calendar":{"invitationsEnabled":true}},"version":1}"#))
        let agenda = CalendarAgenda(store: store)
        let from = LocalDateTime.date("2026-11-01T00:00:00", calendar: berlin)!
        let to = LocalDateTime.date("2026-11-30T00:00:00", calendar: berlin)!
        let day = LocalDateTime.date("2026-11-04T00:00:00", calendar: berlin)!

        let online = try #require(await agenda.load(from: from, to: to, using: makeClient(transport), calendar: berlin))
        #expect(online.isCurrent)
        // Einladungen eingeschaltet (Einstellung zwischengespeichert): eigene Antwort bleibt.
        #expect(online.invitationsEnabled)
        #expect(online.events.first { $0.title == "Baubesprechung" }?.myResponse == "needsAction")
        // Eigene Farbe des Kalenders, eigene Einsätze („Meine“), Abwesenheiten ausgeblendet.
        #expect(online.entries(on: day, calendar: berlin).map(\.title) == ["2026-090 Halle", "Baubesprechung", "Arzt"])
        #expect(online.entries(calendar: berlin).first { $0.title == "Arzt" }?.color == "#AA0000")
        #expect(online.holiday(on: from, calendar: berlin) == "Allerheiligen")
        #expect(online.writableCalendars.first?.id == personal)

        // Ohne Verbindung: gespeicherter Stand; Umschalten wirkt sofort und wird später übertragen.
        await agenda.setHidden(true, key: personal.key, using: nil)
        await agenda.setPlanningFilter("all", using: nil)
        await agenda.setHidden(false, key: "layer:absences", using: nil)
        let offline = try #require(await agenda.load(from: from, to: to, using: nil, calendar: berlin))
        #expect(!offline.isCurrent)
        #expect(offline.entries(on: day, calendar: berlin).map(\.title) == ["Urlaub Lukas", "2026-090 Halle", "2026-091 Wohnhaus", "Baubesprechung"])

        // Wieder online: Einstellungen gehen an den Server.
        transport.on("PUT", "/api/v1/calendar/preferences/layer:absences", reply: .noContent)
        _ = await agenda.load(from: from, to: to, using: makeClient(transport), calendar: berlin)
        #expect(transport.count("PUT", "/api/v1/calendar/preferences/\(personal.key)") == 1)
        #expect(transport.count("PUT", "/api/v1/calendar/preferences/layer:planning") == 1)
        #expect(await agenda.localPreferences().isEmpty)
    }

    @Test("Sofort aus dem Speicher öffnen; Einsätze mit Planungsrecht verschiebbar, Farbe je Bauakte")
    func instantAndPlanning() async throws {
        let store = try makeStore()
        let agenda = CalendarAgenda(store: store)
        let from = LocalDateTime.date("2026-11-01T00:00:00", calendar: berlin)!
        let to = LocalDateTime.date("2026-11-30T00:00:00", calendar: berlin)!
        // Noch nie geladen: nichts zum sofort Zeigen (der Kalender zeigt dann kurz den Ladezustand).
        #expect(await agenda.instant(from: from, to: to, calendar: berlin) == nil)

        let transport = RoutingTransport()
        let assignment = UUID()
        transport.on("GET", "/api/v1/calendar/calendars", reply: .json("[]"))
        transport.on("GET", "/api/v1/calendar/layers", reply: .json("""
            [{"key":"planning","name":"Baustellenplanung","color":"#0B2D5B","hidden":false,"filter":"all","available":true,"canSeeAll":true,
              "hint":null,"colorBy":"bauakte","canPlan":true}]
            """))
        transport.on("GET", "/api/v1/calendar/events", reply: .json("[]"))
        transport.on("GET", "/api/v1/calendar/overlay", reply: .json("""
            {"from":"2026-11-01","to":"2026-11-30","planningFilter":"all","planningAvailable":true,"absencesAvailable":false,
             "items":[{"layer":"planning","id":"\(assignment.key)","title":"2026-090 Halle","day":"2026-11-04","start":"2026-11-04T07:30:00",
               "end":"2026-11-04T15:00:00","allDay":false,"color":"#0064D9","people":[],"resources":[],"mine":false,"warnings":[],
               "editable":true,"startTime":"07:30:00","endTime":"15:00:00"}],"holidays":[]}
            """))
        let online = try #require(await agenda.load(from: from, to: to, using: makeClient(transport), calendar: berlin))
        #expect(online.layer("planning")?.canPlan == true)
        #expect(online.layer("planning")?.colorBy == "bauakte")

        // Beim nächsten Öffnen sofort da, ohne Netz, als „nicht aktuell“ markiert, mit allen Angaben zum Verschieben.
        let instant = try #require(await agenda.instant(from: from, to: to, calendar: berlin))
        #expect(!instant.isCurrent)
        let item = try #require(instant.entries(calendar: berlin).first?.overlayItem)
        #expect(item.id == assignment)
        #expect(item.editable == true)
        #expect(item.startTime == "07:30:00")
        #expect(item.endTime == "15:00:00")
        #expect(item.color == "#0064D9")
    }

    @Test("Anlegen, Antworten und Löschen offline über die Outbox, sofort sichtbar; Serienvorkommen einzeln")
    func outbox() async throws {
        let store = try makeStore()
        let agenda = CalendarAgenda(store: store)
        let base = CalendarAgenda.Snapshot(
            calendars: [CalendarInfo(id: company, name: "Firmenkalender", color: "#0A6ED1", kind: "shared", canEdit: true)], layers: [],
            events: [CalendarOccurrence(eventId: personal, occurrenceDate: "2026-11-04", start: "2026-11-04T07:00:00", end: "2026-11-04T07:30:00",
                                        allDay: false, title: "Frühbesprechung", calendarId: company, calendarName: "Firmenkalender",
                                        calendarColor: "#0A6ED1", canEdit: true, isRecurring: true),
                     CalendarOccurrence(eventId: personal, occurrenceDate: "2026-11-05", start: "2026-11-05T07:00:00", end: "2026-11-05T07:30:00",
                                        allDay: false, title: "Frühbesprechung", calendarId: company, calendarName: "Firmenkalender",
                                        calendarColor: "#0A6ED1", canEdit: true, isRecurring: true, myResponse: "needsAction")],
            overlay: nil, from: "2026-11-01", to: "2026-11-30", loadedAt: Date(), isCurrent: false)

        var draft = CalendarEventDraft(calendarId: nil, start: LocalDateTime.date("2026-11-04T10:00:00", calendar: berlin)!,
                                       end: LocalDateTime.date("2026-11-04T09:00:00", calendar: berlin)!, calendar: berlin)
        let untitled = draft
        await #expect(throws: CalendarDraftError.missingTitle) { try await agenda.save(untitled) }
        draft.title = "Aufmaß Musterstraße"
        let withoutCalendar = draft
        await #expect(throws: CalendarDraftError.missingCalendar) { try await agenda.save(withoutCalendar) }
        draft.calendarId = company
        #expect(draft.validate() == .endBeforeStart)
        draft.end = LocalDateTime.date("2026-11-04T11:30:00", calendar: berlin)!
        draft.location = " Musterstraße 1 "
        draft.reminderMinutes = [30, 15]
        let id = try await agenda.save(draft)
        try await agenda.respond(personal, .accepted)
        try await agenda.delete(personal, occurrence: "2026-11-04", scope: .occurrence)

        let operations = try await store.operations()
        #expect(operations.map(\.type) == ["calendarEvent.save", "calendarEvent.respond", "calendarEvent.delete"])
        let payload = operations[0].payload
        #expect(payload["start"]?.string == "2026-11-04T10:00:00")
        #expect(payload["end"]?.string == "2026-11-04T11:30:00")
        #expect(payload["location"]?.string == "Musterstraße 1")
        #expect(payload["reminderMinutes"]?.array == [.number(15), .number(30)])
        #expect(payload["calendarId"]?.string == company.key)
        #expect(operations[2].payload["scope"]?.string == "occurrence")

        // Ohne Einladungen (Standard) keine eigene Antwort, eingeschaltet die vorgemerkte.
        let plain = await agenda.withLocalChanges(base, calendar: berlin)
        #expect(!plain.invitationsEnabled)
        #expect(plain.events.allSatisfy { $0.myResponse == nil })
        try await store.setMeta(CalendarAgenda.invitationsKey, "true")
        let shown = await agenda.withLocalChanges(base, calendar: berlin)
        #expect(shown.invitationsEnabled)
        #expect(shown.events.map(\.title).sorted() == ["Aufmaß Musterstraße", "Frühbesprechung"])
        #expect(shown.events.first { $0.title == "Frühbesprechung" }?.myResponse == "accepted")
        #expect(await agenda.pendingEventIds() == [id, personal])

        // Ganztägig über zwei Tage: Ende exklusiv am Folgetag.
        var vacation = CalendarEventDraft(calendarId: company, start: LocalDateTime.date("2026-11-09T00:00:00", calendar: berlin)!,
                                          end: LocalDateTime.date("2026-11-10T00:00:00", calendar: berlin)!, allDay: true, calendar: berlin)
        vacation.title = "Messe"
        #expect(vacation.payload()["end"]?.string == "2026-11-11T00:00:00")

        // Bearbeiten eines Vorkommens: eigener Termin mit Bezug zur Serie, ohne Wiederholung.
        let detail = CalendarEventDetail(id: personal, calendarId: company, title: "Frühbesprechung", allDay: false, start: "2026-11-02T07:00:00",
                                         end: "2026-11-02T07:30:00", recurrence: CalendarRecurrence(frequency: "daily"), canEdit: true, version: 4)
        let single = CalendarEventDraft(editing: detail, occurrence: base.events[1], scope: .occurrence, calendar: berlin)
        #expect(single.payload()["seriesId"]?.string == personal.key)
        #expect(single.payload()["occurrenceDate"]?.string == "2026-11-05")
        #expect(single.payload()["recurrence"] == nil)
        #expect(single.payload()["start"]?.string == "2026-11-05T07:00:00")
        let series = CalendarEventDraft(editing: detail, calendar: berlin)
        #expect(series.payload()["expectedVersion"]?.number == 4)
        #expect(series.payload()["recurrence"]?["frequency"]?.string == "daily")
        #expect(CalendarReminderOption.text(1440) == "1 Tag vorher")
        #expect(CalendarReminderOption.text(120) == "2 Stunden vorher")
    }

    @Test("Kategorien: Farbe eigene vor Kategorie vor Kalender, Filter auch ohne Verbindung, Kategorie im Entwurf; privater Kalender")
    func categories() async throws {
        let store = try makeStore()
        let agenda = CalendarAgenda(store: store)
        let meeting = UUID(uuidString: "01a20000-0000-7000-8000-000000000002")!
        let customer = UUID(uuidString: "01a20000-0000-7000-8000-000000000004")!
        func occurrence(_ number: Int, _ title: String, category: UUID?, color: String? = nil) -> CalendarOccurrence {
            var value = CalendarOccurrence(eventId: UUID(uuidString: "0193a1b2-ca00-7000-8000-00000000010\(number)")!, start: "2026-11-04T08:00:00",
                                           end: "2026-11-04T09:00:00", allDay: false, title: title, calendarId: company, calendarName: "Firmenkalender",
                                           calendarColor: "#0A6ED1", canEdit: true, color: color)
            value.categoryId = category
            value.categoryName = category == nil ? nil : "Kategorie"
            value.categoryColor = category == meeting ? "#0064D9" : category == customer ? "#E76500" : nil
            return value
        }
        var mine = CalendarInfo(id: personal, name: "Privat Anna", color: "#188918", kind: "personal", canEdit: true)
        mine.isPrivate = true
        #expect(mine.kindText == "Privat")
        let base = CalendarAgenda.Snapshot(
            calendars: [CalendarInfo(id: company, name: "Firmenkalender", color: "#5D6D7E", kind: "shared", canEdit: true, displayColor: "#1B3B6F"), mine],
            layers: [],
            events: [occurrence(1, "Ohne", category: nil), occurrence(2, "Besprechung", category: meeting),
                     occurrence(3, "Kunde eigene Farbe", category: customer, color: "#C0399F")],
            overlay: nil, from: "2026-11-01", to: "2026-11-30", loadedAt: Date(), isCurrent: false,
            categories: [CalendarCategory(id: meeting, name: "Besprechung", color: "#0064D9"),
                         CalendarCategory(id: customer, name: "Kundentermin", color: "#E76500")])
        let colors = Dictionary(uniqueKeysWithValues: base.entries(calendar: berlin).map { ($0.title, $0.color) })
        #expect(colors == ["Ohne": "#1B3B6F", "Besprechung": "#0064D9", "Kunde eigene Farbe": "#C0399F"])

        // Kategorie ausblenden: gilt sofort, auch ohne Verbindung; Termine ohne Kategorie bleiben.
        await agenda.setHidden(true, key: base.categories[1].preferenceKey, using: nil)
        let filtered = await agenda.withLocalChanges(base, calendar: berlin)
        #expect(filtered.categories[1].isHidden)
        #expect(filtered.entries(calendar: berlin).map(\.title).sorted() == ["Besprechung", "Ohne"])
        #expect(base.categories[1].preferenceKey == "category:\(customer.key)")

        // Entwurf trägt die Kategorie; offline angelegt zeigt er die Farbe der Kategorie.
        var draft = CalendarEventDraft(calendarId: company, start: LocalDateTime.date("2026-11-05T10:00:00", calendar: berlin)!,
                                       end: LocalDateTime.date("2026-11-05T11:00:00", calendar: berlin)!, calendar: berlin)
        draft.title = "Jour fixe"
        draft.categoryId = meeting
        #expect(draft.payload()["categoryId"]?.string == meeting.key)
        try await agenda.save(draft)
        let shown = await agenda.withLocalChanges(base, calendar: berlin)
        let added = try #require(shown.events.first { $0.title == "Jour fixe" })
        #expect(added.categoryId == meeting)
        #expect(shown.entries(calendar: berlin).first { $0.title == "Jour fixe" }?.color == "#0064D9")

        var detail = CalendarEventDetail(id: personal, calendarId: company, title: "x", allDay: false, start: "2026-11-02T07:00:00",
                                         end: "2026-11-02T07:30:00", recurrence: nil, canEdit: true, version: 2)
        detail.categoryId = customer
        #expect(CalendarEventDraft(editing: detail, calendar: berlin).categoryId == customer)
        #expect(CalendarEventDraft(editing: detail, calendar: berlin).payload()["categoryId"]?.string == customer.key)
        var none = draft
        none.categoryId = nil
        #expect(none.payload()["categoryId"] == JSONValue.null)
    }

    @Test("Abo-Adresse: erzeugen mit mehreren Kalendern und Einsätzen, Adresse nur einmal, neu erzeugen und widerrufen")
    func feeds() async throws {
        let transport = RoutingTransport()
        let feedId = UUID()
        transport.on("POST", "/api/v1/calendar/feeds") { request in
            let body = request.jsonBody()
            #expect((body["calendarIds"] as? [String])?.map { $0.lowercased() } == [self.company.key, self.personal.key])
            #expect(body["includePlanning"] as? Bool == true)
            #expect(body["name"] as? String == "Handy")
            return .json("""
                {"id":"\(feedId.key)","calendarId":"\(self.company.key)","layer":null,"name":"Handy","createdAt":"2026-12-15T10:00:00+00:00",
                 "lastAccessAt":null,"url":"https://estrichone.example/api/v1/public/calendar-feeds/abc.ics",
                 "calendarIds":["\(self.company.key)","\(self.personal.key)"],"includePlanning":true,
                 "webcalUrl":"webcal://estrichone.example/api/v1/public/calendar-feeds/abc.ics","label":"Handy",
                 "calendarNames":["Firmenkalender","Mein Kalender"]}
                """)
        }
        transport.on("GET", "/api/v1/calendar/feeds", reply: .json("""
            [{"id":"\(feedId.key)","calendarId":"\(company.key)","layer":null,"name":"Handy","createdAt":"2026-12-15T10:00:00+00:00",
              "lastAccessAt":"2026-12-15T11:00:00+00:00","url":null,"calendarIds":["\(company.key)"],"includePlanning":true,"webcalUrl":null,
              "label":"Handy","calendarNames":["Firmenkalender"]}]
            """))
        transport.on("POST", "/api/v1/calendar/feeds/\(feedId.key)/rotate", reply: .json("""
            {"id":"\(feedId.key)","calendarId":null,"layer":"planning","name":"Meine Einsätze","createdAt":"2026-12-15T10:00:00+00:00",
             "url":"https://estrichone.example/api/v1/public/calendar-feeds/neu.ics","webcalUrl":"webcal://estrichone.example/api/v1/public/calendar-feeds/neu.ics"}
            """))
        transport.on("DELETE", "/api/v1/calendar/feeds/\(feedId.key)", reply: .noContent)
        let client = makeClient(transport)

        #expect(!CalendarFeedRequest(calendarIds: [], includePlanning: false, name: " ").isValid)
        let request = CalendarFeedRequest(calendarIds: [company, personal], includePlanning: true, name: " Handy ")
        #expect(request.isValid)
        let created = try await client.createCalendarFeed(request)
        #expect(created.shareURL?.absoluteString == "https://estrichone.example/api/v1/public/calendar-feeds/abc.ics")
        #expect(created.subscribeURL?.scheme == "webcal")
        #expect(created.contents == "Firmenkalender, Mein Kalender, Meine Einsätze")

        let listed = try #require(try await client.calendarFeeds().first)
        #expect(listed.url == nil)
        #expect(listed.shareURL == nil)
        #expect(listed.lastAccessAt != nil)

        let rotated = try await client.rotateCalendarFeed(feedId)
        #expect(rotated.shareURL?.lastPathComponent == "neu.ics")
        #expect(rotated.contents == "Meine Einsätze")
        try await client.revokeCalendarFeed(feedId)
        #expect(transport.requests.contains { $0.httpMethod == "DELETE" })
    }

    @Test("Termin mit Anhängen, Sichtbarkeit und formatierter Beschreibung: Felder kommen an, Pfad zum Inhalt stimmt")
    func eventAttachments() throws {
        let json = """
        {"id":"0193a1b2-ca00-7000-8000-0000000000a1","calendarId":"0193a1b2-ca00-7000-8000-000000000001","title":"Baubesprechung",
         "allDay":false,"start":"2026-11-04T08:00:00","end":"2026-11-04T09:00:00","canEdit":true,"version":2,"kind":"appointment",
         "participantUserIds":[],"crewIds":[],
         "description":"Bitte Schlüssel mitbringen","descriptionHtml":"Bitte <b>Schlüssel</b> mitbringen","showAs":"Free","visibility":"Private",
         "masked":false,"attachments":[{"id":"0193A1B2-CA00-7000-8000-0000000000F1","fileName":"Plan EG.pdf","contentType":"application/pdf","sizeBytes":2048}]}
        """
        let detail = try JSONCoding.decoder.decode(CalendarEventDetail.self, from: Data(json.utf8))
        #expect(detail.attachments?.count == 1 && detail.showAs == "Free" && detail.visibility == "Private" && detail.masked == false)
        #expect(detail.descriptionHtml == "Bitte <b>Schlüssel</b> mitbringen")
        let attachment = try #require(detail.attachments?.first)
        #expect(attachment.contentPath == "files/0193a1b2-ca00-7000-8000-0000000000f1/content")
        #expect(CalendarAttachment.maximum == 3)
        let older = try JSONCoding.decoder.decode(CalendarOccurrence.self, from: Data("""
        {"eventId":"0193a1b2-ca00-7000-8000-0000000000a1","start":"2026-11-04T08:00:00","end":"2026-11-04T09:00:00","allDay":false,"title":"x",
         "calendarId":"0193a1b2-ca00-7000-8000-000000000001","calendarName":"Firma","calendarColor":"#0A6ED1","canEdit":true,"attachmentCount":2,
         "kind":"appointment","isRecurring":false,"participants":[],"people":[],"version":1}
        """.utf8))
        #expect(older.attachmentCount == 2 && older.showAs == nil)
    }
}
