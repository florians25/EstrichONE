import Foundation
import Testing
@testable import EstrichCore

@Suite("Tablet: Startkacheln und Tagesberichte als Liste")
struct TabletStartTests {
    @Test("Kacheln nur für eingeschaltete Module und vorhandene Rechte, feste Reihenfolge")
    func tiles() {
        let all = StartTile.available(modules: .allOn, permissions: ["calendar.read", "materials.request", "files.upload", "diary.write", "contacts.read",
                                                                          "bauakten.create"],
                                      chatAvailable: true)
        #expect(all == [.bauakten, .jobs, .calendar, .photo, .diary, .material, .chat, .customers, .dispatch, .week, .inquiries, .tasks, .absences,
                        .newSite, .helpdesk, .settings])
        #expect(all.prefix(7).map(\.title) == ["Baustellen", "Meine Einsätze", "Kalender", "Fotos", "Tagesbericht", "Material", "Chat"])

        // Abgeschaltete Module entfallen, Baustellen und Einstellungen bleiben immer.
        let off = AppModules(states: [AppModules.planning: false, AppModules.diary: false, AppModules.tasks: false, AppModules.defects: false,
                                      AppModules.absence: false, AppModules.helpdesk: false])
        #expect(StartTile.available(modules: off, permissions: [], chatAvailable: false) == [.bauakten, .photo, .customers, .newSite, .settings])

        // Bauarbeiter: Tagesbericht, Fotos und Material, keine Kunden, kein Kalender und keine neue Baustelle.
        let worker: Set<String> = ["bauakten.read", "diary.write", "files.upload", "materials.request", "planning.own"]
        let forWorker = StartTile.available(modules: .allOn, permissions: worker, chatAvailable: false)
        #expect(Set(forWorker).isSuperset(of: [.bauakten, .jobs, .photo, .diary, .material, .settings]))
        #expect(Set(forWorker).isDisjoint(with: [.calendar, .customers, .newSite, .inquiries, .timesheets, .fuel]))

        // Kalender auch mit dem älteren Recht „Planung sehen“, aber nicht bei abgeschaltetem Modul.
        #expect(StartTile.available(modules: .allOn, permissions: ["planning.read"], chatAvailable: false).contains(.calendar))
        #expect(!StartTile.available(modules: AppModules(states: [AppModules.calendar: false]), permissions: ["calendar.read"],
                                     chatAvailable: false).contains(.calendar))
        // Material zum Erfassen oder als Liste aller Baustellen, nur mit Modul „Bestellungen“.
        #expect(StartTile.available(modules: .allOn, permissions: ["materials.read"], chatAvailable: false).contains(.material))
        #expect(!StartTile.available(modules: AppModules(states: [AppModules.orders: false]), permissions: ["materials.manage"],
                                     chatAvailable: false).contains(.material))
        // Keine Zeiterfassung, kein Wetter; Texte ohne Gedankenstriche.
        for tile in StartTile.allCases {
            #expect(!tile.title.contains("Zeit") && !tile.title.contains("Wetter"))
            #expect(!tile.accessibilityLabel.contains("–") && !tile.accessibilityLabel.contains("—"))
        }
    }

    private func entry(_ day: String, text: String = "Estrich eingebracht.", author: UUID? = nil, created: String? = nil,
                       photos: Int = 0, videos: Int = 0, openTasks: String? = nil, remarks: String? = nil,
                       values: [String: JSONValue] = [:], signed: Bool = false, state: SyncState = .synced) -> DiaryEntry {
        var data: [String: JSONValue] = [
            "day": .string(day), "text": .string(text), "hasSignature": .bool(signed),
            "photoFileIds": .array((0..<photos).map { _ in JSONValue(UUID()) }),
            "videoFileIds": .array((0..<videos).map { _ in JSONValue(UUID()) }),
            "values": .object(values),
        ]
        if let author { data["authorUserId"] = JSONValue(author) }
        if let created { data["createdAt"] = .string(created) }
        if let openTasks { data["openTasks"] = .string(openTasks) }
        if let remarks { data["remarks"] = .string(remarks) }
        return DiaryEntry(LocalEntity(type: .diaryEntry, id: UUID(), data: .object(data), syncState: state))
    }

    @Test("Neuester Bericht oben, Spalten Erfasst von, Medien, Noch zu tun und Status")
    func rows() {
        let max = UUID()
        let entries = [
            entry("2026-12-14", author: max, photos: 3, videos: 1, openTasks: "Bad OG: Folie verlegen.", signed: true),
            entry("2026-12-15", text: "Früh", author: max, created: "2026-12-15T07:00:00Z"),
            entry("2026-12-15", text: "Spät", author: UUID(), created: "2026-12-15T15:00:00Z", photos: 1, openTasks: "  ", state: .pending),
            entry("2026-12-10", state: .problem),
        ]
        let rows = DiaryReportList.rows(entries, names: [max: "Max Huber"], questions: [])
        #expect(rows.map(\.day) == ["2026-12-15", "2026-12-15", "2026-12-14", "2026-12-10"])
        #expect(rows[0].done == "Spät")
        #expect(rows[0].author == DiaryReportList.unknownAuthor)
        #expect(rows[0].mediaText == "1 Foto")
        #expect(rows[0].hasOpenTasks == false)
        #expect(rows[0].openTasksText == "Nein")
        #expect(rows[0].status == .waiting)
        #expect(rows[1].author == "Max Huber")
        #expect(rows[1].mediaText == "Keine")
        #expect(rows[1].status == .transferred)
        #expect(rows[2].mediaText == "3 Fotos, 1 Video")
        #expect(rows[2].mediaIds.count == 4)
        #expect(rows[2].openTasksText == "Ja")
        #expect(rows[2].status == .signed)
        #expect(rows[3].status == .problem)
        #expect(rows[3].status.title == "Bitte prüfen")
    }

    @Test("Kurzfragen mit Antworten: Ja und Nein, Zahlen mit Komma und Einheit, Nachfragen nur bei Ja")
    func answers() {
        let tidy = DiaryForm.Field(key: "besenrein", label: "Baustelle besenrein hinterlassen?", type: .boolean)
        let hindrance = DiaryForm.Field(key: "behinderung", label: "Behinderungen?", type: .boolean)
        let which = DiaryForm.Field(key: "behinderungText", label: "Welche Behinderung?", type: .text, showIf: "behinderung")
        let humidity = DiaryForm.Field(key: "feuchte", label: "Raumluftfeuchte", type: .number, unit: "%")
        let questions = [DiaryForm.Question(field: tidy, followUps: []), DiaryForm.Question(field: hindrance, followUps: [which]),
                         DiaryForm.Question(field: humidity, followUps: [])]

        let yes = DiaryReportList.answers(["besenrein": true, "behinderung": true, "behinderungText": "Zufahrt gesperrt", "feuchte": 62.5],
                                          questions: questions)
        #expect(yes.map(\.question) == ["Baustelle besenrein hinterlassen?", "Behinderungen?", "Welche Behinderung?", "Raumluftfeuchte"])
        #expect(yes.map(\.answer) == ["Ja", "Ja", "Zufahrt gesperrt", "62,5 %"])

        let no = DiaryReportList.answers(["besenrein": false, "behinderung": false, "behinderungText": "alt"], questions: questions)
        #expect(no.map(\.answer) == ["Nein", "Nein"])
        #expect(DiaryReportList.answers([:], questions: questions).isEmpty)

        let row = DiaryReportList.rows([entry("2026-12-15", remarks: " Bauherr vor Ort. ", values: ["feuchte": 68])], names: [:],
                                       questions: questions)[0]
        #expect(row.remarks == "Bauherr vor Ort.")
        #expect(row.answers.map(\.answer) == ["68 %"])
        #expect(DiaryReportList.number(14.25) == "14,25")
    }

    @Test("Wetter: Temperatur, Spanne und Regen ab 20 Prozent")
    func weather() {
        let day = WeatherToday(condition: "rain", text: "Regen", temperature: 4, low: 1, high: 6, rainChance: 70)
        #expect(day.temperatureText == "4\u{00A0}°C")
        #expect(day.detailText == "1 bis 6\u{00A0}°C, Regen 70\u{00A0}%")
        #expect(WeatherToday(condition: "sunny", text: "Klar", temperature: 20, rainChance: 10).detailText == nil)
    }

    @Test("Meine Baustellen: zuständig oder als Beteiligter eingetragen")
    func mySites() throws {
        let me = UUID()
        let other = UUID()
        func site(_ user: UUID?) throws -> Bauakte {
            Bauakte(LocalEntity(type: .bauakte, id: UUID(), data: ["title": "EFH", "responsibleUserId": user.map { .string($0.uuidString) } ?? .null], syncState: .synced))
        }
        let responsible = try site(me)
        let member = try site(other)
        #expect(MySites.contains(responsible, userId: me, memberOf: []))
        #expect(!MySites.contains(member, userId: me, memberOf: []))
        #expect(MySites.contains(member, userId: me, memberOf: [member.id]))
        #expect(!MySites.contains(try site(nil), userId: nil, memberOf: []))
    }
}
