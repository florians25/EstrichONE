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

@Suite("Tagesbesetzung planen", .serialized)
struct DailyStaffingTests {
    static let huber = "01a00000-0000-7000-8000-0000000000c1"
    static let kaya = "01a00000-0000-7000-8000-0000000000c2"
    static let efh = "01a00000-0000-7000-8000-000000000001"
    static let praxis = "01a00000-0000-7000-8000-000000000002"
    static let halle = "01a00000-0000-7000-8000-000000000003"
    static let single = "01a00000-0000-7000-8000-000000000004"
    static let max = UUID(uuidString: "01a00000-0000-7000-8000-0000000000a1")!
    static let lukas = UUID(uuidString: "01a00000-0000-7000-8000-0000000000a2")!
    static let tobias = UUID(uuidString: "01a00000-0000-7000-8000-0000000000a3")!
    static let jonas = UUID(uuidString: "01a00000-0000-7000-8000-0000000000a4")!
    static let anna = UUID(uuidString: "01a00000-0000-7000-8000-0000000000a5")!
    static let emre = UUID(uuidString: "01a00000-0000-7000-8000-0000000000a6")!

    static func person(_ id: UUID, _ name: String) -> String { #"{"id":"\#(id.uuidString.lowercased())","name":"\#(name)"}"# }

    static func item(_ id: String, order: Int, start: String?, title: String, crew: String?, crewName: String?, people: [String],
                     warnings: [String] = [], conflicts: String = "[]") -> String {
        """
        {"assignmentId":"\(id)","day":"2026-12-09","order":\(order),"startTime":\(start.map { "\"\($0)\"" } ?? "null"),"endTime":null,"kind":"screed",
         "activity":"Estrich einbringen","bauakteId":"\(id)","number":"2026-00\(order)","title":"\(title)","address":"Ahornweg 3, 84028 Landshut",
         "people":[\(people.joined(separator: ","))],"resources":[],"crewId":\(crew.map { "\"\($0)\"" } ?? "null"),
         "crewName":\(crewName.map { "\"\($0)\"" } ?? "null"),"crewColor":null,"warnings":[\(warnings.map { "\"\($0)\"" }.joined(separator: ","))],
         "conflicts":\(conflicts),"change":null,"isMine":false,"version":1}
        """
    }

    /// Heute: Kolonne Huber mit zwei Einsätzen (Tour), Kolonne Kaya mit einem, ein Einsatz ohne Kolonne. Lukas ist bei Huber und
    /// zusätzlich bei Kaya (doppelt), Tobias im Urlaub, Anna hat einen Termin, Jonas und Emre sind frei.
    static var json: String {
        let lukasDouble = #"[{"userId":"\#(lukas.uuidString.lowercased())","kind":"double","text":"Lukas Brandl ist an diesem Tag mehrfach eingeplant.","otherAssignmentId":"\#(halle)"}]"#
        let items = [
            item(efh, order: 1, start: "07:00:00", title: "EFH Schneider", crew: huber, crewName: "Kolonne Huber",
                 people: [person(max, "Max Huber"), person(lukas, "Lukas Brandl")], warnings: ["Lukas Brandl ist an diesem Tag mehrfach eingeplant.", "Pumpe doppelt belegt."],
                 conflicts: lukasDouble),
            item(halle, order: 2, start: "08:30:00", title: "Halle Gewerbering", crew: kaya, crewName: "Kolonne Kaya",
                 people: [person(lukas, "Lukas Brandl")], warnings: ["Lukas Brandl ist an diesem Tag mehrfach eingeplant."],
                 conflicts: #"[{"userId":"\#(lukas.uuidString.lowercased())","kind":"double","text":"Lukas Brandl ist an diesem Tag mehrfach eingeplant.","otherAssignmentId":"\#(efh)"}]"#),
            item(praxis, order: 3, start: "14:00:00", title: "Praxis Dr. Maier", crew: huber, crewName: "Kolonne Huber",
                 people: [person(max, "Max Huber")]),
            item(single, order: 4, start: nil, title: "Anbau Weber", crew: nil, crewName: nil, people: [], warnings: ["Noch niemand eingeteilt."]),
        ]
        return """
            {"day":"2026-12-09","holiday":null,"released":true,"myAbsence":null,"mine":[],"upcoming":[],"canPlan":true,
             "overview":{"assignments":[\(items.joined(separator: ","))],"unstaffed":1,"withConflicts":2,
               "absent":[{"id":"\(tobias.uuidString.lowercased())","name":"Tobias Lang","absenceNote":"Urlaub"},
                         {"id":"\(anna.uuidString.lowercased())","name":"Anna Koller","absenceNote":"Termin: Arbeitsmedizin"}],
               "free":[\(person(jonas, "Jonas Wirth")),\(person(emre, "Emre Kaya"))]}}
            """
    }

    static func day() throws -> StaffingDay {
        try #require(try JSONCoding.decoder.decode(TodayPlanWire.self, from: Data(json.utf8)).staffingDay)
    }

    @Test("Antwort von /planning/today: Einsätze mit Besetzung, Konflikte, Hinweise ohne Personenkonflikte, ohne Recht keine Übersicht")
    func decode() throws {
        let day = try Self.day()
        #expect(day.day == "2026-12-09" && day.jobs.count == 4)
        let efh = try #require(day.job(UUID(uuidString: Self.efh)!))
        #expect(efh.people.map(\.name) == ["Max Huber", "Lukas Brandl"] && efh.timeText == "ab 07:00")
        #expect(efh.notes == ["Pumpe doppelt belegt."])
        #expect(efh.conflicts(of: Self.lukas).first?.kind == .double)
        #expect(day.job(UUID(uuidString: Self.single)!)?.notes.isEmpty == true)
        #expect(day.job(UUID(uuidString: Self.single)!)?.timeText == "ganztägig")
        #expect(day.free.map(\.name) == ["Jonas Wirth", "Emre Kaya"] && day.absent.count == 2)
        let worker = try JSONCoding.decoder.decode(TodayPlanWire.self, from: Data(#"{"day":"2026-12-09","mine":[],"overview":null}"#.utf8))
        #expect(worker.staffingDay == nil)
        // Unbekannte Konfliktart bleibt lesbar.
        let odd = try JSONCoding.decoder.decode(StaffingConflict.self, from: Data(#"{"userId":null,"kind":"vehicle","text":"Gerät belegt."}"#.utf8))
        #expect(odd.kind == .other && odd.text == "Gerät belegt.")
        // Zwischenspeicher: derselbe Stand nach dem Speichern.
        let stored = try JSONCoding.decoder.decode(StaffingDay.self, from: JSONCoding.encoder.encode(day))
        #expect(stored == day)
    }

    @Test("Gruppierung nach Kolonne (Name), Einsätze in Tagesreihenfolge, ohne Kolonne zuletzt; alle Personen des Tages")
    func grouping() throws {
        let day = try Self.day()
        let groups = DailyStaffing.groups(day)
        #expect(groups.map(\.name) == ["Kolonne Huber", "Kolonne Kaya", "Ohne Kolonne"])
        #expect(groups[0].jobs.map(\.title) == ["EFH Schneider", "Praxis Dr. Maier"])
        #expect(groups[0].people.map(\.name) == ["Max Huber", "Lukas Brandl"])
        #expect(groups[2].crewId == nil && groups[2].id == "ohne-kolonne")
        // Disposition: nach Beginn, ohne Uhrzeit zuletzt.
        #expect(DailyStaffing.schedule(day).map(\.title) == ["EFH Schneider", "Halle Gewerbering", "Praxis Dr. Maier", "Anbau Weber"])
        #expect(DailyStaffing.people(day).map(\.name) == ["Anna Koller", "Emre Kaya", "Jonas Wirth", "Lukas Brandl", "Max Huber", "Tobias Lang"])
        #expect(DailyStaffing.summary(day) == "4 Einsätze, 1 ohne Besetzung, 2 mit Konflikten, 2 ohne Einsatz")
        #expect(DailyStaffing.summary(StaffingDay(day: "2026-12-10", jobs: [], absent: [], free: [])) == "Nichts eingeplant")
    }

    @Test("Status: frei, eingeteilt (mit Baustellen), abwesend, Termin")
    func status() throws {
        let day = try Self.day()
        #expect(DailyStaffing.status(of: Self.jonas, in: day).kind == .free)
        #expect(DailyStaffing.status(of: Self.jonas, in: day).text == "Frei")
        let lukas = DailyStaffing.status(of: Self.lukas, in: day)
        #expect(lukas.kind == .assigned && lukas.text == "Eingeteilt: EFH Schneider, Halle Gewerbering")
        #expect(DailyStaffing.status(of: Self.tobias, in: day).kind == .absent)
        #expect(DailyStaffing.status(of: Self.tobias, in: day).text == "Abwesend: Urlaub")
        #expect(DailyStaffing.status(of: Self.anna, in: day).text == "Termin: Arbeitsmedizin")
    }

    @Test("Konflikthinweise vor dem Einteilen: doppelt (nicht in der Tour derselben Kolonne), abwesend, Termin")
    func hints() throws {
        let day = try Self.day()
        let praxis = UUID(uuidString: Self.praxis)!
        let halle = UUID(uuidString: Self.halle)!
        // Lukas zur Praxis (Kolonne Huber): EFH ist dieselbe Kolonne (Tour), Halle ist eine andere Kolonne.
        let lukas = DailyStaffing.hints(adding: StaffingDay.Person(id: Self.lukas, name: "Lukas Brandl"), to: praxis, in: day)
        #expect(lukas.map(\.kind) == [.double])
        #expect(lukas.first?.text == "Lukas Brandl ist bereits eingeteilt: Halle Gewerbering (Kolonne Kaya).")
        #expect(lukas.first?.otherAssignmentId == halle)
        // Max zur Halle: beide Einsätze der Kolonne Huber zählen.
        #expect(DailyStaffing.hints(adding: StaffingDay.Person(id: Self.max, name: "Max Huber"), to: halle, in: day).count == 2)
        let tobias = DailyStaffing.hints(adding: StaffingDay.Person(id: Self.tobias, name: "Tobias Lang"), to: praxis, in: day)
        #expect(tobias.map(\.kind) == [.absence] && tobias.first?.text == "Tobias Lang ist an diesem Tag abwesend (Urlaub).")
        let anna = DailyStaffing.hints(adding: StaffingDay.Person(id: Self.anna, name: "Anna Koller"), to: praxis, in: day)
        #expect(anna.map(\.kind) == [.appointment] && anna.first?.text == "Anna Koller hat an diesem Tag den Termin „Arbeitsmedizin“.")
        #expect(DailyStaffing.hints(adding: StaffingDay.Person(id: Self.jonas, name: "Jonas Wirth"), to: praxis, in: day).isEmpty)
    }

    @Test("Auswahl: ohne Eingeteilte, frei vor eingeteilt vor abwesend, Suche ohne Groß/Klein")
    func candidates() throws {
        let day = try Self.day()
        let praxis = UUID(uuidString: Self.praxis)!
        #expect(DailyStaffing.candidates(for: praxis, in: day).map(\.name)
                == ["Emre Kaya", "Jonas Wirth", "Lukas Brandl", "Anna Koller", "Tobias Lang"])
        #expect(DailyStaffing.candidates(for: praxis, in: day, search: "  wIrTh ").map(\.name) == ["Jonas Wirth"])
        #expect(DailyStaffing.candidates(for: praxis, in: day, search: "Huber").isEmpty)
    }

    @Test("Einteilen, herausnehmen, umsetzen: vollständige Besetzung je Einsatz, sofort sichtbar mit neuem Stand für „Ohne Einsatz“ und Konflikte")
    func changes() throws {
        let day = try Self.day()
        let efh = UUID(uuidString: Self.efh)!
        let praxis = UUID(uuidString: Self.praxis)!
        let halle = UUID(uuidString: Self.halle)!
        let single = UUID(uuidString: Self.single)!

        let add = DailyStaffing.adding(Self.jonas, to: single, in: day)
        #expect(add == [PlanChange.StaffAssignment(id: single, userIds: [Self.jonas])])
        #expect(DailyStaffing.adding(Self.max, to: efh, in: day).isEmpty)
        let added = DailyStaffing.applying(add, to: day)
        #expect(added.job(single)?.people.map(\.name) == ["Jonas Wirth"])
        #expect(added.free.map(\.name) == ["Emre Kaya"])

        // Lukas aus der Halle nehmen: Doppelbelegung verschwindet in beiden Einsätzen.
        let remove = DailyStaffing.removing(Self.lukas, from: halle, in: day)
        #expect(remove == [PlanChange.StaffAssignment(id: halle, userIds: [])])
        let removed = DailyStaffing.applying(remove, to: day)
        #expect(removed.job(efh)?.conflicts.isEmpty == true && removed.job(halle)?.isUnstaffed == true)
        #expect(removed.free.map(\.name) == ["Emre Kaya", "Jonas Wirth"])

        // Max von der Praxis zur Halle umsetzen: Konflikt mit dem EFH (andere Kolonne), Text lokal erzeugt.
        let move = DailyStaffing.moving(Self.max, from: praxis, to: halle, in: day)
        #expect(move == [PlanChange.StaffAssignment(id: praxis, userIds: []), PlanChange.StaffAssignment(id: halle, userIds: [Self.lukas, Self.max])])
        let moved = DailyStaffing.applying(move, to: day)
        #expect(moved.job(praxis)?.isUnstaffed == true)
        let maxConflicts = moved.job(halle)?.conflicts(of: Self.max) ?? []
        #expect(maxConflicts.map(\.text) == ["Max Huber ist bereits eingeteilt: EFH Schneider (Kolonne Huber)."])
        // Server-Text bleibt, solange der Konflikt besteht.
        #expect(moved.job(halle)?.conflicts(of: Self.lukas).first?.text == "Lukas Brandl ist an diesem Tag mehrfach eingeplant.")

        // Ohne Herkunft: aus allen anderen Einsätzen des Tages nehmen.
        let all = DailyStaffing.moving(Self.lukas, from: nil, to: single, in: day)
        #expect(Set(all.map(\.id)) == [efh, halle, single])
        let solo = DailyStaffing.applying(all, to: day)
        #expect(DailyStaffing.status(of: Self.lukas, in: solo).jobs.map(\.title) == ["Anbau Weber"])
        #expect(DailyStaffing.moving(Self.lukas, from: halle, to: halle, in: day).isEmpty)

        // Einsätze einer Person ankreuzen: nur geänderte Einsätze werden gesendet.
        #expect(DailyStaffing.placing(Self.max, on: [efh, praxis], in: day).isEmpty)
        let placed = DailyStaffing.applying(DailyStaffing.placing(Self.max, on: [efh, single], in: day), to: day)
        #expect(Set(DailyStaffing.status(of: Self.max, in: placed).jobs.map(\.assignmentId)) == [efh, single])
        let cleared = DailyStaffing.applying(DailyStaffing.placing(Self.max, on: [], in: day), to: day)
        #expect(DailyStaffing.status(of: Self.max, in: cleared).kind == .free)

        // Abwesend eingeteilt: Konflikt „abwesend“.
        let absent = DailyStaffing.applying(DailyStaffing.adding(Self.tobias, to: praxis, in: day), to: day)
        #expect(absent.job(praxis)?.conflicts(of: Self.tobias).map(\.kind) == [.absence])
        #expect(!absent.free.contains { $0.id == Self.tobias })
    }

    @Test("Mehrfachauswahl: Besetzung in einem Schritt, Eingeteilte behalten den Platz, Neue auf Wunsch aus anderen Kolonnen herausnehmen")
    func setting() throws {
        let day = try Self.day()
        let efh = UUID(uuidString: Self.efh)!
        let praxis = UUID(uuidString: Self.praxis)!
        let halle = UUID(uuidString: Self.halle)!
        let single = UUID(uuidString: Self.single)!
        // Unverändert (auch in anderer Reihenfolge): nichts zu senden.
        #expect(DailyStaffing.setting([Self.lukas, Self.max], on: efh, in: day, movingOthers: true).isEmpty)
        // Max bleibt vorn, Lukas fällt weg, Jonas kommt dazu; Jonas ist frei, also nur dieser Einsatz.
        #expect(DailyStaffing.setting([Self.jonas, Self.max, Self.jonas], on: efh, in: day, movingOthers: true)
                == [PlanChange.StaffAssignment(id: efh, userIds: [Self.max, Self.jonas])])
        // Lukas zum Einsatz ohne Kolonne: aus beiden bisherigen Einsätzen herausnehmen, der gewählte Einsatz steht zuletzt.
        let moved = DailyStaffing.setting([Self.lukas], on: single, in: day, movingOthers: true)
        #expect(moved == [PlanChange.StaffAssignment(id: efh, userIds: [Self.max]), PlanChange.StaffAssignment(id: halle, userIds: []),
                          PlanChange.StaffAssignment(id: single, userIds: [Self.lukas])])
        #expect(DailyStaffing.setting([Self.lukas], on: single, in: day, movingOthers: false).map(\.id) == [single])
        // Tour derselben Kolonne: Lukas zur Praxis nimmt ihn nur aus der Halle, nicht aus dem EFH.
        #expect(DailyStaffing.setting([Self.max, Self.lukas], on: praxis, in: day, movingOthers: true).map(\.id) == [halle, praxis])
        #expect(DailyStaffing.elsewhere([Self.max, Self.lukas], besides: praxis, in: day).map(\.otherAssignmentId) == [halle])
        #expect(DailyStaffing.elsewhere([Self.jonas], besides: praxis, in: day).isEmpty)
        // Alle herausnehmen; unbekannter Einsatz.
        #expect(DailyStaffing.setting([], on: efh, in: day, movingOthers: true) == [PlanChange.StaffAssignment(id: efh, userIds: [])])
        #expect(DailyStaffing.setting([Self.max], on: UUID(), in: day, movingOthers: true).isEmpty)
        // Kurze Namen des Tages; gleiche Kurzformen stehen ausgeschrieben.
        #expect(DailyStaffing.shortNames(day)[Self.jonas] == "J.\u{00A0}Wirth")
        let twins = StaffingDay(day: "2026-12-09", jobs: [], absent: [], free: [StaffingDay.Person(id: Self.max, name: "Max Muster"),
                                                                              StaffingDay.Person(id: Self.lukas, name: "Moritz Muster")])
        #expect(DailyStaffing.shortNames(twins)[Self.max] == "Max Muster")
    }

    @Test("Vorgemerkte Änderungen (ohne Verbindung) erscheinen im Stand des Tages; andere Tage bleiben unberührt")
    func pending() throws {
        let day = try Self.day()
        let single = UUID(uuidString: Self.single)!
        let change = PlanChange.staff(day: "2026-12-09", assignments: DailyStaffing.adding(Self.emre, to: single, in: day), text: "Emre Kaya einteilen")
        let other = PlanChange.staff(day: "2026-12-10", assignments: [PlanChange.StaffAssignment(id: single, userIds: [])], text: "Anderer Tag")
        let shown = DailyStaffing.applyingPending([change, other, .remove(id: single, title: "x")], to: day)
        #expect(shown.job(single)?.people.map(\.name) == ["Emre Kaya"])
        #expect(change.summary == "Emre Kaya einteilen" && change.day == "2026-12-09")
        // Codable für die Warteschlange.
        let decoded = try JSONCoding.decoder.decode(PlanChange.self, from: JSONCoding.encoder.encode(change))
        #expect(decoded == change)
    }

    @Test("Besetzung übernehmen: vorheriger Arbeitstag (über das Wochenende), Vorwoche ab Montag, Texte wie im Web")
    func copy() throws {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        // Montag, 7.12.2026: Quelle ist Freitag, 4.12.
        let monday = try #require(StaffingCopy.request(.previousWorkday, day: "2026-12-07", overwrite: false, calendar: calendar))
        #expect(monday == StaffingCopy.Request(sourceFrom: "2026-12-04", targetFrom: "2026-12-07", days: 1, overwrite: false))
        let wednesday = try #require(StaffingCopy.request(.previousWorkday, day: "2026-12-09", overwrite: true, calendar: calendar))
        #expect(wednesday.sourceFrom == "2026-12-08" && wednesday.overwrite)
        // Woche des Mittwochs 9.12.: Montag 7.12., Quelle Montag 30.11., sieben Tage.
        let week = try #require(StaffingCopy.request(.previousWeek, day: "2026-12-09", overwrite: false, calendar: calendar))
        #expect(week == StaffingCopy.Request(sourceFrom: "2026-11-30", targetFrom: "2026-12-07", days: 7, overwrite: false))
        // Sonntag gehört zur Woche ab Montag davor.
        #expect(StaffingCopy.request(.previousWeek, day: "2026-12-13", overwrite: false, calendar: calendar)?.targetFrom == "2026-12-07")
        #expect(StaffingCopy.request(.previousWeek, day: "kein Tag", overwrite: false, calendar: calendar) == nil)
        #expect(StaffingCopy.question(monday, calendar: calendar) == "Tagesbesetzung vom Freitag, 4.12. auf Montag, 7.12. übernehmen?")
        #expect(StaffingCopy.question(week, calendar: calendar).hasPrefix("Tagesbesetzung der Woche ab Mo"))
        #expect(StaffingCopyResult(assignments: 0, rosters: 0, skipped: 2).message == "Nichts übernommen, 2 bereits besetzt.")
        #expect(StaffingCopyResult(assignments: 0, rosters: 0, skipped: 0).message == "Nichts übernommen.")
        #expect(StaffingCopyResult(assignments: 1, rosters: 2, skipped: 1).message == "1 Einsatz und 2 Kolonnentage besetzt, 1 unverändert.")
        #expect(StaffingCopyResult(assignments: 3, rosters: 1, skipped: 0).message == "3 Einsätze und 1 Kolonnentag besetzt.")
    }

    private func makeClient(_ transport: RoutingTransport) -> AuthorizedClient {
        AuthorizedClient(api: APIClient(server: Samples.server, transport: transport), session: StoredSession(Samples.tokens()), keys: nil,
                         persist: { _ in }, ended: { _ in })
    }

    @Test("Endpunkte wie im Web: Tag laden, Besetzung per Batch (move mit staffUserIds), Übernahme; ohne Verbindung vorgemerkt")
    func endpoints() async throws {
        let transport = RoutingTransport()
        transport.on("GET", "/api/v1/planning/today") { request in
            #expect(request.url?.query()?.contains("day=2026-12-09") == true)
            return .json(Self.json)
        }
        transport.on("POST", "/api/v1/planning/batch") { _ in
            .json(#"{"assignments":[],"deletedIds":[],"warnings":["Lukas Brandl ist an diesem Tag mehrfach eingeplant."],"dryRun":false}"#)
        }
        transport.on("POST", "/api/v1/planning/staffing/copy") { _ in .json(#"{"assignments":2,"rosters":1,"skipped":0}"#) }
        let client = makeClient(transport)
        let day = try #require(try await client.staffingDay("2026-12-09"))
        #expect(day.jobs.count == 4)
        let move = DailyStaffing.moving(Self.max, from: UUID(uuidString: Self.praxis)!, to: UUID(uuidString: Self.halle)!, in: day)
        let result = try await client.apply(.staff(day: day.day, assignments: move, text: "Max Huber umsetzen"))
        #expect(result.warnings == ["Lukas Brandl ist an diesem Tag mehrfach eingeplant."])
        let copy = try #require(StaffingCopy.request(.previousWorkday, day: "2026-12-09", overwrite: true))
        #expect(try await client.copyStaffing(copy).assignments == 2)
        let bodies = transport.requests.map { $0.jsonBody() }
        let operations = bodies[1]["operations"] as? [[String: Any]] ?? []
        #expect(operations.count == 2 && operations.allSatisfy { $0["op"] as? String == "move" })
        #expect(operations[0]["id"] as? String == Self.praxis && (operations[0]["staffUserIds"] as? [String])?.isEmpty == true)
        #expect(operations[1]["staffUserIds"] as? [String] == [Self.lukas, Self.max].map { $0.uuidString.lowercased() })
        #expect(operations[1]["day"] == nil && operations[1]["changeCrew"] == nil)
        #expect(bodies[2]["sourceFrom"] as? String == "2026-12-08" && bodies[2]["overwrite"] as? Bool == true && bodies[2]["days"] as? Int == 1)

        // Ohne Verbindung: in die Warteschlange, beim nächsten Laden gesendet.
        let directory = FileManager.default.temporaryDirectory.appending(path: "staffing-\(UUID().uuidString)")
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: SymmetricKey(size: .bits256),
                                                               migrations: LocalStore.schema))
        let outbox = PlanningOutbox(store: store)
        try await outbox.add(.staff(day: day.day, assignments: move, text: "Max Huber umsetzen"))
        #expect(await outbox.flush(using: makeClient(RoutingTransport())).sent == 0)
        #expect(await outbox.flush(using: client).sent == 1)
        #expect(await outbox.entries().isEmpty)
    }
}
