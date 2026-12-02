import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
import Testing
@testable import EstrichCore

@Suite("Materialanforderungen", .serialized)
struct MaterialRequestTests {
    static let requestJSON = """
    {"id":"0193a1b2-0000-7000-8000-0000000d0101","bauakteId":"0193a1b2-0000-7000-8000-0000000b0001","bauakteNumber":"2026-014","bauakteTitle":"EFH",
     "requestedByUserId":"0193a1b2-0000-7000-8000-00000000aaaa","requestedByName":"Max Huber","requestedAt":"2026-12-02T08:00:00+00:00",
     "neededBy":"2026-12-07","notes":"1. Bauabschnitt","source":"ios","canEdit":false,"version":2,
     "lines":[{"id":"0193a1b2-0000-7000-8000-0000000d0201","position":1,"catalogItemId":"0193a1b2-0000-7000-8000-0000000d0301","materialId":null,
       "articleNumber":"ZE-2540","description":"Zementestrich","quantity":60,"unit":"Sack","notes":null,"status":"ordered","statusText":"Bestellt",
       "source":"lexware","orderId":"0193a1b2-0000-7000-8000-0000000d0401","orderNumber":"B-2026-0012","orderStatus":"ordered","deliveryDate":"2026-12-07",
       "decisionNote":null,"supplierName":"Baustoffhandel Isartal KG"},
      {"id":"0193a1b2-0000-7000-8000-0000000d0202","position":2,"catalogItemId":null,"materialId":null,"articleNumber":null,"description":"PE-Folie",
       "quantity":2,"unit":"Rolle","notes":"4 m breit","status":"fromStock","statusText":"Aus Lager bereitgestellt","source":"free","orderId":null,
       "orderNumber":null,"orderStatus":null,"deliveryDate":null,"decisionNote":"Regal 4","supplierName":null}]}
    """

    static let catalogJSON = """
    {"source":"lexware","allowFreeLines":false,"lexwareOnlyRequested":false,"canManage":false,"mailConfigured":true,"shippingMethods":["Abholung"],
     "suppliers":[{"id":"0193a1b2-0000-7000-8000-0000000d0001","name":"Baustoffhandel Isartal KG","number":null,"customerNumber":null,"contactName":null,
       "email":null,"phone":null,"orderNotes":null}],
     "articles":[{"id":"0193a1b2-0000-7000-8000-0000000d0301","source":"lexware","name":"Zementestrich CT-C25-F4","articleNumber":"ZE-2540",
       "description":null,"unit":"Sack","price":null,"supplierId":"0193a1b2-0000-7000-8000-0000000d0001","supplierName":"Baustoffhandel Isartal KG"},
      {"id":"0193a1b2-0000-7000-8000-0000000d0302","source":"lexware","name":"EPS 035 DEO 40 mm","articleNumber":"EPS-40","description":null,"unit":"m²",
       "price":null,"supplierId":null,"supplierName":"Dämmstoffe Süd GmbH"}],
     "warehouse":{"name":"Lager","street":"Industriestraße 4","postalCode":"84030","city":"Ergolding"}}
    """

    private let bauakteId = UUID(uuidString: "0193a1b2-0000-7000-8000-0000000b0001")!

    private func catalog() throws -> OrderCatalog {
        try JSONCoding.decoder.decode(OrderCatalog.self, from: Data(Self.catalogJSON.utf8))
    }

    @Test("Antwort des Servers: Stand je Position, Quelle Lager oder Bestellung")
    func decode() throws {
        let request = try JSONCoding.decoder.decode(MaterialRequest.self, from: Data(Self.requestJSON.utf8))
        #expect(request.lines[0].status == .ordered)
        #expect(request.lines[0].sourceText?.hasPrefix("Bestellung B-2026-0012") == true)
        #expect(request.lines[1].status.title == "Aus Lager bereitgestellt")
        #expect(request.lines[1].sourceText == "Lager, Regal 4")
        #expect(request.neededText.hasPrefix("benötigt bis"))
        for status in MaterialRequestStatus.allCases {
            #expect(status.title.range(of: "[–—·]", options: .regularExpression) == nil)
        }
    }

    @Test("Artikelsuche nach Bezeichnung, Artikelnummer und Lieferant")
    func search() throws {
        let catalog = try catalog()
        #expect(catalog.search("ze-25").map(\.articleNumber) == ["ZE-2540"])
        #expect(catalog.search("dämmstoffe").map(\.name) == ["EPS 035 DEO 40 mm"])
        #expect(catalog.search("").count == 2)
        #expect(catalog.sourceHint.contains("ausschließlich aus Lexware Office"))
    }

    @Test("Prüfung und Nutzdaten: Menge mit Komma, Lexware-Artikel als catalogItemId, kein Lieferant")
    func draft() throws {
        let catalog = try catalog()
        var draft = MaterialRequestDraft()
        #expect(draft.validate() == .linesRequired)
        draft.add(catalog.articles[0])
        draft.add(catalog.articles[0])
        #expect(draft.lines.count == 1, "Derselbe Artikel nur einmal")
        #expect(draft.validate() == .invalidQuantity(position: 1))
        draft.lines[0].quantity = "2,5"
        draft.lines[0].notes = " auf Palette "
        #expect(draft.validate() == nil)
        let payload = draft.payload(bauakteId: bauakteId, source: "ios")
        #expect(!payload.keys.contains("supplierId"))
        #expect(payload["bauakteId"]?.string == bauakteId.uuidString.lowercased())
        let line = try #require(payload["lines"]?.array?.first)
        #expect(line["catalogItemId"]?.string == catalog.articles[0].id.uuidString.lowercased())
        #expect(line["materialId"] == .null)
        #expect(line["quantity"]?.number == 2.5)
        #expect(line["notes"]?.string == "auf Palette")
        #expect(MaterialRequestDraft.text(60) == "60")
    }

    @Test("Offline angefordert: in der Warteschlange, genau einmal als materialRequest.create gesendet")
    func offline() async throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "requests-\(UUID().uuidString)")
        let key = SymmetricKey(size: .bits256)
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: key, migrations: LocalStore.schema))
        let files = FileVault(directory: directory.appending(path: "files"), key: key)
        let server = SimulatedSyncServer()
        let engine = SyncEngine(store: store, transport: server, files: files)
        let service = MaterialRequestService(store: store)
        await #expect(throws: MaterialRequestError.linesRequired) {
            try await service.record(MaterialRequestDraft(), bauakteId: bauakteId)
        }
        var draft = MaterialRequestDraft()
        draft.add(try catalog().articles[1])
        draft.lines[0].quantity = "120"
        let id = try await service.record(draft, bauakteId: bauakteId)
        let pending = await service.pending(bauakteId: bauakteId)
        #expect(pending.map(\.id) == [id])
        #expect(pending[0].summary == "120 m² EPS 035 DEO 40 mm")

        _ = await engine.synchronize()
        let sent = try #require(server.entity(id))
        #expect(sent["bauakteId"]?.string == bauakteId.uuidString.lowercased())
        #expect(sent["source"]?.string == "ios")
        #expect(server.receivedOpIds.count == 1)
        #expect(EntityType(operationType: "materialRequest.create") == .materialRequest)
        #expect(try await store.operations().isEmpty)
    }

    @Test("Artikel für unterwegs: zuletzt geladener Stand ohne Verbindung")
    func catalogCache() async throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "catalog-\(UUID().uuidString)")
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: SymmetricKey(size: .bits256),
                                                               migrations: LocalStore.schema))
        let cache = OrderCatalogStore(store: store)
        #expect(await cache.load(using: nil) == nil)
        let text = String(decoding: try JSONCoding.encoder.encode(try catalog()), as: UTF8.self)
        try await store.setMeta(OrderCatalogStore.metaKey, text)
        #expect(await cache.load(using: nil)?.articles.count == 2)
    }
}
