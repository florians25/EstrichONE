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
        #expect(request.lines[0].orderId != nil)
        #expect(ShoppingLine(server: request.lines[0]).locked)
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

    @Test("Einkaufsliste: Menge mit Plus und Minus, Abhaken, Reihenfolge nach Stand, Nutzdaten")
    func shoppingLine() throws {
        let catalog = try catalog()
        var line = ShoppingLine(article: catalog.articles[0], text: "")
        #expect(line.description == "Zementestrich CT-C25-F4")
        #expect(line.unit == "Sack")
        line.step(1)
        line.step(1)
        #expect(line.quantity == 3)
        line.step(-5)
        #expect(line.quantity == 1, "Nie unter 1")
        #expect(!line.isChecked)
        line.status = .fromStock
        #expect(line.isChecked)
        #expect(line.statusText == "Auf Lager")
        let free = ShoppingLine(article: nil, text: "  Kantenschutz ")
        #expect(free.description == "Kantenschutz")
        #expect([line, free].sorted { $0.sortRank < $1.sortRank }.first?.description == "Kantenschutz")
        let payload = line.payload(bauakteId: bauakteId)
        #expect(payload["catalogItemId"]?.string == catalog.articles[0].id.uuidString.lowercased())
        #expect(payload["status"]?.string == "fromStock")
        #expect(payload["bauakteId"]?.string == bauakteId.uuidString.lowercased())
        #expect(!payload.keys.contains("supplierId"))
        #expect(ShoppingQuantity.text(2.5) == "2,5")
    }

    @Test("Offline: Zeile anlegen, ändern, entfernen über die Outbox; Liste mit Serverstand zusammengeführt")
    func offline() async throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "shopping-\(UUID().uuidString)")
        let key = SymmetricKey(size: .bits256)
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: key, migrations: LocalStore.schema))
        let files = FileVault(directory: directory.appending(path: "files"), key: key)
        let server = SimulatedSyncServer()
        let engine = SyncEngine(store: store, transport: server, files: files)
        let service = ShoppingListService(store: store)
        let requests = try JSONCoding.decoder.decode(MaterialRequest.self, from: Data(Self.requestJSON.utf8))
        await service.remember([requests], bauakteId: bauakteId)

        await #expect(throws: MaterialRequestError.invalidLine) {
            try await service.save(ShoppingLine(description: " "), bauakteId: bauakteId)
        }
        var line = ShoppingLine(article: nil, text: "Kantenschutz")
        try await service.save(line, bauakteId: bauakteId)
        line.step(1)
        try await service.save(line, bauakteId: bauakteId)
        #expect(try await store.operations().count == 1, "Eine noch nicht gesendete Speicherung wird ersetzt")
        var foil = ShoppingLine(server: requests.lines[1])
        foil.status = .delivered
        try await service.save(foil, bauakteId: bauakteId)
        try await service.delete(requests.lines[0].id)

        let shown = await service.lines(bauakteId: bauakteId)
        #expect(shown.map(\.description).sorted() == ["Kantenschutz", "PE-Folie"])
        #expect(shown.first { $0.description == "Kantenschutz" }?.quantity == 2)
        #expect(shown.first { $0.description == "Kantenschutz" }?.pending == true)
        #expect(shown.first { $0.description == "PE-Folie" }?.status == .delivered)

        _ = await engine.synchronize()
        let sent = try #require(server.entity(line.id))
        #expect(sent["quantity"]?.number == 2)
        #expect(sent["source"]?.string == "ios")
        #expect(EntityType(operationType: "materialRequestLine.save") == .materialRequestLine)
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

    @Test("Material anfordern nur mit Modul Bestellungen und Recht, mit Leserecht nur Ansicht")
    func materialAccess() {
        let on = AppModules.allOn
        let off = AppModules(states: [AppModules.orders: false])
        let request = MaterialAccess(modules: on, permissions: ["materials.request"])
        #expect(request.canSee && request.canRequest && request.offersRequest)
        #expect(!request.canManage)
        let manage = MaterialAccess(modules: on, permissions: ["materials.manage"])
        #expect(manage.offersRequest && manage.canManage)
        let read = MaterialAccess(modules: on, permissions: ["materials.read"])
        #expect(read.canSee)
        #expect(!read.offersRequest)
        let none = MaterialAccess(modules: on, permissions: ["bauakten.read"])
        #expect(!none.canSee && !none.offersRequest)
        let moduleOff = MaterialAccess(modules: off, permissions: ["materials.manage", "materials.read"])
        #expect(!moduleOff.canSee && !moduleOff.offersRequest && !moduleOff.canManage)
        let cancelled = MaterialAccess(modules: on, permissions: ["materials.request"], cancelled: true)
        #expect(cancelled.canSee)
        #expect(!cancelled.offersRequest)
    }

    @Test("Eingabezeile mit Menge, Einheit und Artikelsuche")
    func shoppingDraft() throws {
        var draft = ShoppingDraft()
        #expect(!draft.canAdd)
        #expect(draft.line == nil)
        draft.setText("Randdämmstreifen")
        draft.step(1)
        draft.step(1)
        draft.unit = "Rolle"
        #expect(draft.quantity == 3)
        var lower = draft
        lower.step(-9)
        #expect(lower.quantity == 1)
        let line = try #require(draft.line)
        #expect(line.description == "Randdämmstreifen")
        #expect(line.quantity == 3)
        #expect(line.unit == "Rolle")
        #expect(line.catalogItemId == nil)
        #expect(draft.cleared().unit == "Rolle")
        #expect(draft.cleared().text.isEmpty)
        #expect(draft.cleared().quantity == 1)
        var typed = draft
        typed.setQuantity("2,5")
        #expect(typed.quantity == 2.5)
        typed.setQuantity("0")
        #expect(typed.quantity == 2.5)

        let article = try catalog().articles[0]
        var picked = ShoppingDraft()
        picked.pick(article)
        picked.step(1)
        #expect(picked.unit == "Sack")
        let fromArticle = try #require(picked.line)
        #expect(fromArticle.catalogItemId == article.id)
        #expect(fromArticle.articleNumber == "ZE-2540")
        #expect(fromArticle.quantity == 2)
        #expect(picked.cleared().unit == "Stk")
        // Freitext weicht ab: wieder freie Zeile ohne Artikel.
        picked.setText("Zementestrich lose")
        #expect(picked.line?.catalogItemId == nil)
    }

    @Test("Kurzfassung in der Bauakte zeigt offene Zeilen und den Stand")
    func shoppingOverview() {
        #expect(ShoppingOverview.summary([]) == "Noch nichts angefordert")
        let lines = [
            ShoppingLine(description: "Kantenschutz", status: .ordered),
            ShoppingLine(description: "Estrichzusatz"),
            ShoppingLine(description: "Folie", status: .done),
            ShoppingLine(description: "Abgelehnt", status: .rejected),
        ]
        #expect(ShoppingOverview.open(lines).map(\.description) == ["Estrichzusatz", "Kantenschutz"])
        #expect(ShoppingOverview.summary(lines) == "2 offen, 1 erledigt")
        #expect(ShoppingOverview.summary(Array(lines.prefix(1))) == "1 offen")
    }

    @Test("Liste nach Stand gruppiert, Abhaken per Kreis, kurze Zusatzzeile")
    func shoppingSections() {
        let lines = [
            ShoppingLine(description: "kantenschutz", quantity: 4),
            ShoppingLine(description: "Estrichzusatz", quantity: 2.5, unit: "Eimer"),
            ShoppingLine(articleNumber: "ZE-2540", description: "Zementestrich", quantity: 60, unit: "Sack", status: .ordered, orderNumber: "B-2026-0012",
                         locked: true),
            ShoppingLine(description: "PE-Folie", unit: "Rolle", status: .fromStock),
            ShoppingLine(description: "Dübel", notes: " 8 mm ", status: .delivered, pending: true),
            ShoppingLine(description: "Gold", status: .rejected),
        ]
        let sections = ShoppingOverview.sections(lines)
        #expect(sections.map(\.group) == [.open, .ordered, .done, .rejected])
        #expect(sections[0].lines.map(\.description) == ["Estrichzusatz", "kantenschutz"])
        #expect(sections[2].lines.map(\.description) == ["Dübel", "PE-Folie"])
        #expect(sections[0].title == "Offen (2)")
        #expect(ShoppingOverview.sections(Array(lines.prefix(2))).map(\.group) == [.open])
        #expect(ShoppingOverview.sections([]).isEmpty)

        #expect(lines[1].quantityText == "2,5 Eimer")
        #expect(lines[0].metaText == nil)
        #expect(lines[2].metaText == "Art.-Nr. ZE-2540, Bestellung B-2026-0012")
        #expect(lines[4].metaText == "8 mm, wird übertragen")

        #expect(lines[0].toggled().status == .delivered)
        #expect(lines[0].toggled().toggled().status == .requested)
        #expect(lines[2].toggled().status == .delivered)
        #expect(lines[2].toggled().toggled().status == .ordered)
        #expect(lines[3].toggled().status == .requested)
        #expect(lines[5].toggled().status == .requested)
    }
}
