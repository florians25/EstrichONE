import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
import Testing
@testable import EstrichCore

@Suite("Bautagebuch in der App: Vorschau, Detail, Filter, Rechte, Nachtrag, Vorlage", .serialized)
struct DiaryDetailTests {
    private let userId = UUID.v7()
    private let other = UUID.v7()

    private func entry(_ id: UUID = UUID(), day: String, author: UUID?, text: String = "", data extra: [String: JSONValue] = [:]) -> DiaryEntry {
        var data: [String: JSONValue] = ["day": .string(day), "text": .string(text), "authorUserId": JSONValue(author)]
        data.merge(extra) { _, new in new }
        return DiaryEntry(LocalEntity(type: .diaryEntry, id: id, data: .object(data), syncState: .synced))
    }

    private func makeService(server: SimulatedSyncServer) throws -> (BauakteService, SyncEngine) {
        let directory = FileManager.default.temporaryDirectory.appending(path: "diary-\(UUID().uuidString)")
        let key = SymmetricKey(size: .bits256)
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: key, migrations: LocalStore.schema))
        let files = FileVault(directory: directory.appending(path: "files"), key: key)
        return (BauakteService(store: store, files: files, userId: userId), SyncEngine(store: store, transport: server, files: files))
    }

    @Test("Vorschau: Tätigkeit aus dem ersten Absatz, Personen mit Stunden und Medien")
    func preview() {
        let photo = UUID().uuidString.lowercased(), video = UUID().uuidString.lowercased()
        let item = entry(day: "2026-12-21", author: userId, text: "Estrich im EG eingebracht\nZweite Zeile", data: [
            "staff": .array([.object(["name": "Max Demo", "hours": 8]), .object(["name": "Erika Demo", "hours": 7.5])]),
            "photoFileIds": .array([.string(photo)]), "videoFileIds": .array([.string(video)]),
        ])
        #expect(DiaryDetail.activity(item) == "Estrich im EG eingebracht")
        #expect(DiaryDetail.previewFacts(item)?.hasPrefix("2 Personen, 15,5 Std.") == true)
        #expect(DiaryDetail.previewFacts(item)?.contains("1 Foto") == true)
        let rooms = entry(day: "2026-12-21", author: userId, data: ["work": .array([.object(["room": "Wohnen EG", "areaSquareMeters": 32.5])])])
        #expect(DiaryDetail.activity(rooms) == "Leistung: Wohnen EG")
        #expect(DiaryDetail.previewFacts(entry(day: "2026-12-21", author: nil)) == nil)
        let long = entry(day: "2026-12-21", author: nil, text: String(repeating: "a", count: 300))
        #expect(DiaryDetail.activity(long, limit: 20)?.count == 20)
    }

    @Test("Detail: alle Angaben als Fließtext ohne Aufzählungspunkte, Wetter und Lieferungen dezent")
    func blocks() {
        let item = entry(day: "2026-12-21", author: userId, text: "• Estrich eingebracht\n- Randstreifen gestellt", data: [
            "startTime": "07:00:00", "endTime": "15:30:00", "crew": "Kolonne 1",
            "staff": .array([.object(["name": "Max Demo", "hours": 8, "role": "Vorarbeiter"])]),
            "work": .array([.object(["room": "Wohnen EG", "areaSquareMeters": 32.5, "screedType": "CT-C25-F4", "thicknessMm": 65])]),
            "equipment": .array(["Estrichpumpe"]), "hindrances": "Fenster offen", "hindranceNotice": true, "openTasks": "Fugen schneiden",
            "remarks": "Abnahme morgen", "weather": "rain", "temperatureCelsius": 9, "precipitation": "light",
            "deliveries": .array([.object(["material": "Zement", "quantity": 60, "unit": "Sack", "deliveryNote": "LS-4711"])]),
        ])
        let blocks = DiaryDetail.blocks(item)
        #expect(blocks.map(\.key) == ["text", "time", "staff", "work", "equipment", "hindrances", "openTasks", "remarks"])
        #expect(blocks[0].text == "Estrich eingebracht\nRandstreifen gestellt")
        #expect(blocks[1].text == "07:00 bis 15:30 Uhr, Kolonne 1")
        #expect(blocks[2].text == "Max Demo, Vorarbeiter, 8 Std.")
        #expect(blocks[3].text == "Wohnen EG, 32,5 m², CT-C25-F4, 65 mm")
        #expect(blocks[5].title == "Behinderung (Behinderungsanzeige)" && blocks[5].isWarning)
        #expect(DiaryDetail.weatherText(item) == "Regen, 9 °C, Niederschlag leicht")
        #expect(DiaryDetail.deliveriesText(item) == "Zement, 60 Sack, Lieferschein LS-4711")
        for block in blocks {
            #expect(block.title.range(of: "[–—·]", options: .regularExpression) == nil)
        }
    }

    @Test("Rechte: eigener Eintrag am selben Tag bearbeiten, später nur ergänzen, Büro immer")
    func abilities() {
        let today = "2026-12-21"
        let own = entry(day: today, author: userId), old = entry(day: "2026-12-20", author: userId), foreign = entry(day: today, author: other)
        #expect(DiaryDetail.abilities(own, userId: userId, canWriteDiary: true, canEditAll: false, today: today) == .init(edit: true, amend: true))
        #expect(DiaryDetail.abilities(old, userId: userId, canWriteDiary: true, canEditAll: false, today: today) == .init(edit: false, amend: true))
        #expect(DiaryDetail.abilities(foreign, userId: userId, canWriteDiary: true, canEditAll: false, today: today) == .init(edit: false, amend: false))
        #expect(DiaryDetail.abilities(foreign, userId: userId, canWriteDiary: false, canEditAll: true, today: today) == .init(edit: true, amend: true))
        #expect(DiaryDetail.abilities(own, userId: userId, canWriteDiary: false, canEditAll: false, today: today) == .init(edit: false, amend: false))
    }

    @Test("Filter nach Verfasser und Zeitraum, Verfasserliste nach Name")
    func filter() throws {
        let now = try #require(CalendarDay.date("2026-12-21"))
        let entries = [entry(day: "2026-12-21", author: userId), entry(day: "2026-12-10", author: other), entry(day: "2026-10-01", author: userId)]
        #expect(DiaryDetail.Filter().apply(entries, today: now).count == 3)
        #expect(!DiaryDetail.Filter().isActive)
        #expect(DiaryDetail.Filter(author: userId).apply(entries, today: now).map(\.day) == ["2026-12-21", "2026-10-01"])
        #expect(DiaryDetail.Filter(period: .week).apply(entries, today: now).map(\.day) == ["2026-12-21"])
        #expect(DiaryDetail.Filter(period: .month).apply(entries, today: now).count == 2)
        #expect(DiaryDetail.Filter(author: other, period: .week).apply(entries, today: now).isEmpty)
        let names = DiaryDetail.authors(entries, names: [userId: "Max Demo", other: "Erika Demo"])
        #expect(names.map(\.name) == ["Erika Demo", "Max Demo"])
    }

    @Test("Vorlage: Arbeitszeit, Kolonne, Personal und Geräte des letzten Berichts, ohne Text und Behinderung")
    func template() {
        let previous = entry(day: "2026-12-18", author: userId, text: "Estrich eingebracht", data: [
            "startTime": "07:00:00", "endTime": "15:30:00", "crew": "Kolonne 1", "hindrances": "Fenster offen",
            "staff": .array([.object(["name": "Max Demo", "hours": 8]), .object(["name": "Erika Demo", "hours": 8])]),
            "equipment": .array(["Estrichpumpe", "Transporter"]),
        ])
        var current = DiaryJournal()
        current.staff = [DiaryStaff(name: "Max Demo", hours: 6)]
        let filled = DiaryDetail.template(from: previous, into: current)
        #expect(filled.startTime == "07:00:00" && filled.crew == "Kolonne 1")
        #expect(filled.staff.map(\.name) == ["Max Demo", "Erika Demo"])
        #expect(filled.staff.first?.hours == 6, "Vorhandene Angaben bleiben")
        #expect(filled.equipment == ["Estrichpumpe", "Transporter"])
        #expect(filled.hindrances == nil)
        let entries = [previous, entry(day: "2026-12-21", author: userId), entry(day: "2026-12-01", author: userId)]
        #expect(DiaryDetail.previous(entries, before: "2026-12-21")?.day == "2026-12-18")
        #expect(DiaryDetail.previous(entries, before: "2026-12-01") == nil)
    }

    @Test("Nachtrag: Notiz an die Anmerkungen, Fotos verknüpft, Operation diary.update")
    func amend() async throws {
        let server = SimulatedSyncServer()
        let (service, engine) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "EFH"))
        var input = NewDiaryEntry(day: "2026-12-21", text: "Estrich eingebracht")
        input.journal.remarks = "Abnahme morgen"
        let id = try await service.addDiaryEntry(input, to: bauakte)
        _ = await engine.synchronize()
        let saved = try #require(try await service.diary(of: bauakte).first { $0.id == id })
        let photo = UUID()
        let at = try #require(CalendarDay.date("2026-12-21")).addingTimeInterval(16 * 3600)
        try await service.amendDiaryEntry(saved, note: " Fugen geschnitten ", photoFileIds: [photo], at: at)
        let operation = try #require(try await service.store.operations().last { $0.entityId == id })
        #expect(operation.type == "diary.update")
        let remarks = operation.payload["changes"]?["remarks"]?.string ?? ""
        #expect(remarks.hasPrefix("Abnahme morgen\nNachtrag "))
        #expect(remarks.hasSuffix(": Fugen geschnitten"))
        #expect(operation.payload["changes"]?["photoFileIds"]?.array?.count == 1)
        let local = try #require(try await service.diary(of: bauakte).first { $0.id == id })
        #expect(local.photoFileIds == [photo])
        await #expect(throws: SiteRecordError.textRequired) { try await service.amendDiaryEntry(local, note: "  ") }
        #expect(DiaryDetail.appendingNote("x", to: nil, at: at)?.hasPrefix("Nachtrag ") == true)
    }
}
