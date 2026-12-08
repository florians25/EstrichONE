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

        // Offene Positionen liegen nur auf dem Gerät, „Anfordern“ legt sie in die Outbox.
        var basket = await service.basket(bauakteId: bauakteId)
        #expect(basket.isEmpty)
        let screed = basket.add(ShoppingSuggestion(name: "Estrichzusatz", unit: "Eimer"), floor: "EG")
        try await service.setBasket(basket, bauakteId: bauakteId)
        #expect(await service.lines(bauakteId: bauakteId).first { $0.id == screed.id }?.draft == true)
        let before = try await store.operations().count
        #expect(try await service.request(bauakteId: bauakteId) == 1)
        #expect(try await store.operations().count == before + 1)
        #expect(await service.basket(bauakteId: bauakteId).isEmpty)
        let requested = try #require(await service.lines(bauakteId: bauakteId).first { $0.id == screed.id })
        #expect(!requested.draft && requested.status == .requested && requested.pending)
        #expect(requested.floor == "EG")

        await service.rememberRecent(ShoppingSuggestion(name: "Estrichzusatz", unit: "Eimer"))
        await service.rememberRecent(ShoppingSuggestion(name: "Kantenschutz"))
        #expect(await service.recents().map(\.name) == ["Kantenschutz", "Estrichzusatz"])

        _ = await engine.synchronize()
        #expect(server.entity(screed.id)?["notes"]?.string == "EG")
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

    @Test("Vorschläge: zuletzt verwendet oben, Artikel nach Anfang der Bezeichnung, Suchtext als freie Position")
    func suggestions() throws {
        let catalog = try catalog()
        let recent = ShoppingSuggestion(name: "Kantenschutz", unit: "Stk")
        let empty = ShoppingSuggestions.list(query: "", catalog: catalog, recents: [recent])
        #expect(empty.map(\.name) == ["Kantenschutz", "EPS 035 DEO 40 mm", "Zementestrich CT-C25-F4"])
        #expect(empty[0].recent && !empty[1].recent)
        #expect(empty[1].detail == "Art.-Nr. EPS-40, je m², Dämmstoffe Süd GmbH")
        #expect(empty[0].detail == "Freie Position, je Stk")

        let zement = ShoppingSuggestions.list(query: "zem", catalog: catalog, recents: [recent])
        #expect(zement.map(\.name) == ["Zementestrich CT-C25-F4", "zem"], "Bezeichnung beginnt so: freie Position hinten")
        #expect(zement[1].isFree)
        let folie = ShoppingSuggestions.list(query: "PE-Folie", catalog: catalog, recents: [recent])
        #expect(folie.map(\.name) == ["PE-Folie"], "Nichts passt: nur die freie Position")
        let byNumber = ShoppingSuggestions.list(query: "eps-40", catalog: catalog, recents: [])
        #expect(byNumber.first?.name == "eps-40", "Keine Bezeichnung beginnt so: freie Position vorn")
        #expect(byNumber.contains { $0.articleNumber == "EPS-40" })
        #expect(!ShoppingSuggestions.list(query: "zementestrich ct-c25-f4", catalog: catalog, recents: []).contains(where: \.isFree))

        #expect(ShoppingSuggestions.best(query: "zementestrich ct-c25-f4", catalog: catalog, recents: [])?.catalogItemId == catalog.articles[0].id)
        #expect(ShoppingSuggestions.best(query: "Isartal", catalog: catalog, recents: [])?.articleNumber == "ZE-2540")
        #expect(ShoppingSuggestions.best(query: "Kies", catalog: catalog, recents: [])?.isFree == true)
        #expect(ShoppingSuggestions.best(query: "  ", catalog: catalog, recents: []) == nil)

        var list: [ShoppingSuggestion] = []
        for index in 0..<10 { list = ShoppingSuggestions.remember(ShoppingSuggestion(name: "Material \(index)"), in: list) }
        list = ShoppingSuggestions.remember(ShoppingSuggestion(name: "material 5"), in: list)
        #expect(list.count == ShoppingSuggestions.recentLimit)
        #expect(list.first?.name == "material 5")
        #expect(list.filter { $0.id == "frei:material 5" }.count == 1)
    }

    @Test("Offene Positionen: gleicher Vorschlag erhöht die Menge, Geschoss steht in der Bemerkung")
    func basket() throws {
        let catalog = try catalog()
        let zement = ShoppingSuggestion(article: catalog.articles[0])
        var basket = ShoppingBasket()
        basket.add(zement, floor: "og")
        let again = basket.add(zement, floor: "OG")
        #expect(basket.count == 1)
        #expect(again.quantity == 2)
        #expect(again.unit == "Sack")
        #expect(again.catalogItemId == catalog.articles[0].id)
        #expect(again.floor == "OG")
        #expect(again.draft && again.group == .open)
        basket.add(zement, floor: "EG")
        basket.add(ShoppingSuggestion(name: "Kantenschutz"), floor: nil)
        #expect(basket.count == 3)

        var line = basket.lines[2]
        line.setNote(floor: "1.og", note: " Breite 4 m ")
        line.quantity = 4
        basket.update(line)
        #expect(basket.lines[2].notes == "1. OG: Breite 4 m")
        #expect(basket.lines[2].metaText == "1. OG, Breite 4 m")
        #expect(basket.lines[2].toggled() == basket.lines[2], "Offene Positionen hakt man nicht ab")
        basket.remove(line.id)
        #expect(basket.count == 2)

        let requested = basket.lines[0].requested()
        #expect(!requested.draft && requested.status == .requested && requested.group == .requested)
        #expect(requested.payload(bauakteId: bauakteId)["notes"]?.string == "OG")

        #expect(ShoppingNote.split("OG: Breite 4 m").floor == "OG")
        #expect(ShoppingNote.split("OG: Breite 4 m").note == "Breite 4 m")
        #expect(ShoppingNote.split("Keller").floor == "KG")
        #expect(ShoppingNote.split("Keller").note == "")
        #expect(ShoppingNote.split("2. OG").floor == "2. OG")
        #expect(ShoppingNote.split("2. OG").note == "")
        #expect(ShoppingNote.split("Achtung: dünn").floor == nil)
        #expect(ShoppingNote.split("Achtung: dünn").note == "Achtung: dünn")
        #expect(ShoppingNote.split("Haus B: Folie", choices: ["Haus B"]).floor == "Haus B")
        #expect(ShoppingNote.split("Haus B: Folie", choices: ["Haus B"]).note == "Folie")
        #expect(ShoppingNote.compose(floor: nil, note: " x ") == "x")
        #expect(ShoppingNote.compose(floor: "dg", note: "") == "DG")
        #expect(ShoppingUnits.choices(including: "Bund").first == "Bund")
        #expect(ShoppingUnits.choices(including: "Sack") == ShoppingUnits.all)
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
        #expect(ShoppingOverview.summary(lines) == "1 angefordert, 1 bestellt, 1 geliefert, 1 abgelehnt")
        #expect(ShoppingOverview.summary(Array(lines.prefix(1))) == "1 bestellt")
        let draft = ShoppingLine(description: "Folie", draft: true)
        #expect(ShoppingOverview.summary([draft] + lines.prefix(2)) == "1 offen, 1 angefordert, 1 bestellt")
        #expect(ShoppingOverview.open([draft] + lines).first?.draft == true)
        #expect(ShoppingOverview.draftCount([draft] + lines) == 1)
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
        #expect(sections.map(\.group) == [.requested, .ordered, .delivered, .rejected])
        #expect(sections[0].lines.map(\.description) == ["Estrichzusatz", "kantenschutz"])
        #expect(sections[2].lines.map(\.description) == ["Dübel", "PE-Folie"])
        #expect(sections[0].title == "Angefordert (2)")
        #expect(ShoppingOverview.sections(Array(lines.prefix(2))).map(\.group) == [.requested])
        let drafts = [ShoppingLine(description: "Zement", draft: true), ShoppingLine(description: "Abdeckband", draft: true)]
        let withDrafts = ShoppingOverview.sections(drafts + lines)
        #expect(withDrafts.first?.title == "Offen (2)")
        #expect(withDrafts.first?.lines.map(\.description) == ["Zement", "Abdeckband"], "Offene in der Reihenfolge der Erfassung")
        #expect(ShoppingGroup.allCases.map(\.title) == ["Offen", "Angefordert", "Bestellt", "Geliefert", "Abgelehnt"])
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
