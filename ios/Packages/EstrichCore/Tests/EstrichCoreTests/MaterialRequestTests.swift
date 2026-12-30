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

    @Test("Lieferart und Termin für alle Positionen; Zeilen ohne Verlauf zählen nicht zur letzten Anforderung")
    func basketOptions() throws {
        var basket = ShoppingBasket()
        basket.append(ShoppingLine(description: "Zementestrich", quantity: 2, unit: "Sack"))
        basket.append(ShoppingLine(description: "PE-Folie", quantity: 1, unit: "Rolle"))
        basket.setDelivery(.pickup)
        basket.setNeededBy("2026-12-07")
        #expect(basket.lines.allSatisfy { $0.deliveryMode == .pickup && $0.neededBy == "2026-12-07" })
        basket.setNeededBy(nil)
        #expect(basket.lines.allSatisfy { $0.neededBy == nil })
        #expect(ShoppingOverview.lastRequest(basket.lines).isEmpty)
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
        #expect(!line.isChecked, "Im Lager bereitgestellt ist noch nicht auf der Baustelle")
        #expect(line.statusText == "Aus Lager")
        #expect(line.group == .inProgress)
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
        let shop = try catalog()
        let recent = ShoppingSuggestion(name: "Kantenschutz", unit: "Stk")
        let empty = ShoppingSuggestions.list(query: "", catalog: shop, recents: [recent])
        #expect(empty.map(\.name) == ["Kantenschutz", "EPS 035 DEO 40 mm", "Zementestrich CT-C25-F4"])
        #expect(empty[0].recent && !empty[1].recent)
        #expect(empty[1].detail == "Art.-Nr. EPS-40, je m², Dämmstoffe Süd GmbH")
        #expect(empty[0].detail == "Freie Position, je Stk")

        let zement = ShoppingSuggestions.list(query: "zem", catalog: shop, recents: [recent])
        #expect(zement.map(\.name) == ["Zementestrich CT-C25-F4", "zem"], "Bezeichnung beginnt so: freie Position hinten")
        #expect(zement[1].isFree)
        let folie = ShoppingSuggestions.list(query: "PE-Folie", catalog: shop, recents: [recent])
        #expect(folie.map(\.name) == ["PE-Folie"], "Nichts passt: nur die freie Position")
        let byNumber = ShoppingSuggestions.list(query: "eps-40", catalog: shop, recents: [])
        #expect(byNumber.first?.name == "eps-40", "Keine Bezeichnung beginnt so: freie Position vorn")
        #expect(byNumber.contains { $0.articleNumber == "EPS-40" })
        #expect(!ShoppingSuggestions.list(query: "zementestrich ct-c25-f4", catalog: shop, recents: []).contains { $0.isFree })

        #expect(ShoppingSuggestions.best(query: "zementestrich ct-c25-f4", catalog: shop, recents: [])?.catalogItemId == shop.articles[0].id)
        #expect(ShoppingSuggestions.best(query: "Isartal", catalog: shop, recents: [])?.articleNumber == "ZE-2540")
        #expect(ShoppingSuggestions.best(query: "Kies", catalog: shop, recents: [])?.isFree == true)
        #expect(ShoppingSuggestions.best(query: "  ", catalog: shop, recents: []) == nil)

        var list: [ShoppingSuggestion] = []
        for index in 0..<10 { list = ShoppingSuggestions.remember(ShoppingSuggestion(name: "Material \(index)"), in: list) }
        list = ShoppingSuggestions.remember(ShoppingSuggestion(name: "material 5"), in: list)
        #expect(list.count == ShoppingSuggestions.recentLimit)
        #expect(list.first?.name == "material 5")
        #expect(list.filter { $0.id == "frei:material 5" }.count == 1)
    }

    @Test("Offene Positionen: gleicher Vorschlag erhöht die Menge, Geschoss steht in der Bemerkung")
    func basket() throws {
        let shop = try catalog()
        let zement = ShoppingSuggestion(article: shop.articles[0])
        var basket = ShoppingBasket()
        basket.add(zement, floor: "og")
        let again = basket.add(zement, floor: "OG")
        #expect(basket.count == 1)
        #expect(again.quantity == 2)
        #expect(again.unit == "Sack")
        #expect(again.catalogItemId == shop.articles[0].id)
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
        #expect(ShoppingOverview.summary(lines) == "1 offen, 1 bestellt, 1 geliefert, 1 abgelehnt")
        #expect(ShoppingOverview.summary(Array(lines.prefix(1))) == "1 bestellt")
        #expect(ShoppingOverview.summary([ShoppingLine(description: "Folie", status: .fromStock)]) == "1 aus Lager")
        let draft = ShoppingLine(description: "Folie", draft: true)
        #expect(ShoppingOverview.summary([draft] + lines.prefix(2)) == "1 noch nicht angefordert, 1 offen, 1 bestellt")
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
        #expect(sections.map(\.group) == [.requested, .inProgress, .ordered, .delivered, .rejected])
        #expect(sections[0].lines.map(\.description) == ["Estrichzusatz", "kantenschutz"])
        #expect(sections[1].lines.map(\.description) == ["PE-Folie"])
        #expect(sections[3].lines.map(\.description) == ["Dübel"])
        #expect(sections[0].title == "Offen (2)")
        #expect(ShoppingOverview.sections(Array(lines.prefix(2))).map(\.group) == [.requested])
        let drafts = [ShoppingLine(description: "Zement", draft: true), ShoppingLine(description: "Abdeckband", draft: true)]
        let withDrafts = ShoppingOverview.sections(drafts + lines)
        #expect(withDrafts.first?.title == "Noch nicht angefordert (2)")
        #expect(withDrafts.first?.lines.map(\.description) == ["Zement", "Abdeckband"], "Offene in der Reihenfolge der Erfassung")
        #expect(ShoppingGroup.allCases.map(\.title) == ["Noch nicht angefordert", "Offen", "Aus Lager", "Bestellt", "Geliefert", "Abgelehnt"])
        #expect(ShoppingOverview.sections([]).isEmpty)

        #expect(lines[1].quantityText == "2,5 Eimer")
        #expect(lines[0].metaText == nil)
        #expect(lines[2].metaText == "Art.-Nr. ZE-2540, Bestellung B-2026-0012")
        #expect(lines[4].metaText == "8 mm, wird übertragen")

        #expect(lines[0].toggled().status == .ordered, "Bestellt ist erledigt")
        #expect(lines[0].toggled().isChecked)
        #expect(lines[0].toggled().toggled().status == .requested)
        #expect(lines[2].toggled() == lines[2], "In einer Bestellung beim Lieferanten")
        #expect(lines[3].toggled().status == .ordered)
        #expect(lines[4].toggled().status == .requested)
        #expect(lines[5].toggled().status == .requested)
        // Nach der Entscheidung ändert nur noch das Büro.
        #expect(lines.map { $0.canChange(manages: false) } == [true, true, false, false, false, false])
        #expect(lines.map { $0.canRemove(manages: false) } == [true, true, false, false, false, false])
        #expect(lines.map { $0.canRemove(manages: true) } == [true, true, false, true, true, true])
    }

    @Test("Lieferart, Foto, Verlauf, Zurückziehen und erneut anfordern")
    func deliveryPhotoHistory() throws {
        let json = """
        {"id":"0193a1b2-0000-7000-8000-0000000d0203","position":3,"catalogItemId":null,"materialId":null,"articleNumber":null,"description":"Randstreifen",
         "quantity":5,"unit":"Rolle","notes":null,"status":"ordered","statusText":"Bestellt","source":"free","orderId":null,"orderNumber":"B-2026-0013",
         "orderStatus":"ordered","deliveryDate":null,"decisionNote":null,"supplierName":null,"deliveryMode":"pickup",
         "photoFileId":"0193a1b2-0000-7000-8000-0000000f0001",
         "history":[{"status":"requested","statusText":"Angefordert","at":"2026-12-02T08:00:00+00:00","byName":"Max Huber","note":null},
                    {"status":"fromStock","statusText":"Aus Lager bereitgestellt","at":"2026-12-02T09:00:00+00:00","byName":"Büro","note":"Regal 4"},
                    {"status":"ordered","statusText":"Bestellt","at":"2026-12-02T10:00:00+00:00","byName":null,"note":"Bestellung B-2026-0013"}]}
        """
        let server = try JSONCoding.decoder.decode(MaterialRequestLine.self, from: Data(json.utf8))
        let line = ShoppingLine(server: server)
        #expect(line.delivery == .pickup)
        #expect(line.photoFileId != nil)
        #expect(line.metaText?.contains("Abholung im Lager") == true)
        #expect(line.metaText?.contains("mit Foto") == true)
        let steps = line.timeline
        #expect(steps.map(\.title) == ["Offen", "Aus Lager", "Bestellt"])
        #expect(steps[1].detail == "Büro, Regal 4")
        #expect(steps[2].detail == "Bestellung B-2026-0013")
        #expect(steps.allSatisfy { $0.date != nil })
        #expect(!line.canWithdraw, "Bestellt: nicht mehr zurückziehen")

        let payload = line.payload(bauakteId: bauakteId)
        #expect(payload["deliveryMode"]?.string == "pickup")
        #expect(payload["photoFileId"]?.string == "0193a1b2-0000-7000-8000-0000000f0001")
        let site = ShoppingLine(description: "Folie")
        #expect(site.delivery == .site)
        #expect(site.payload(bauakteId: bauakteId)["deliveryMode"]?.string == "site")
        #expect(site.payload(bauakteId: bauakteId)["photoFileId"]?.string == "00000000-0000-0000-0000-000000000000")
        #expect(site.canWithdraw)
        #expect(!ShoppingLine(description: "Folie", draft: true).canWithdraw)
        #expect(!ShoppingLine(description: "Folie", locked: true).canWithdraw)
        #expect(site.timeline.map(\.title) == ["Offen"])
        #expect(ShoppingLine(description: "Folie", draft: true).timeline.map(\.title) == ["Noch nicht angefordert"])

        let copy = line.copyForRequest()
        #expect(copy.draft)
        #expect(copy.id != line.id)
        #expect(copy.description == "Randstreifen")
        #expect(copy.quantity == 5)
        #expect(copy.delivery == .pickup)
        #expect(copy.photoFileId == nil)
        #expect(copy.history == nil)
        #expect(copy.status == .requested)
        #expect(copy.orderNumber == nil)
        var basket = ShoppingBasket()
        basket.append(copy)
        #expect(basket.lines.map(\.description) == ["Randstreifen"])
        #expect(basket.lines.allSatisfy { $0.draft })

        for status in MaterialRequestStatus.allCases {
            #expect(status.siteTitle.range(of: "[–—·]", options: .regularExpression) == nil)
        }
        #expect(MaterialDeliveryMode.allCases.map(\.title).allSatisfy { !$0.isEmpty })
    }

    @Test("Häufig angeforderte Artikel stehen ganz oben in den Vorschlägen")
    func frequentSuggestions() throws {
        let catalog = try catalog()
        let lines = [
            ShoppingLine(description: "Randstreifen", unit: "Rolle"),
            ShoppingLine(catalogItemId: catalog.articles[0].id, description: "Zementestrich CT-C25-F4", unit: "Sack", status: .delivered),
            ShoppingLine(catalogItemId: catalog.articles[0].id, description: "Zementestrich CT-C25-F4", unit: "Sack", status: .ordered),
            ShoppingLine(description: "Entwurf", draft: true),
        ]
        let frequent = ShoppingSuggestions.frequent(lines)
        #expect(frequent.map(\.name) == ["Zementestrich CT-C25-F4", "Randstreifen"])
        #expect(frequent.first?.frequentCount == 2)
        #expect(frequent.allSatisfy { $0.isFrequent })
        let list = ShoppingSuggestions.list(query: "", catalog: catalog, recents: [], frequent: frequent)
        #expect(Array(list.prefix(2).map(\.name)) == ["Zementestrich CT-C25-F4", "Randstreifen"])
        #expect(list.filter { $0.name == "Zementestrich CT-C25-F4" }.count == 1, "Keine Doppelten")
        let found = ShoppingSuggestions.list(query: "rand", catalog: catalog, recents: [], frequent: frequent)
        #expect(found.first?.name == "Randstreifen")
        #expect(ShoppingSuggestions.remember(frequent[0], in: []).first?.isFrequent == false)
    }

    @Test("Kacheln: gleiche Bezeichnung und Einheit nur einmal, in der Suche beide")
    func quickTilesOnce() {
        let used = ShoppingSuggestion(name: "PE-Folie 0,2 mm", unit: "Rolle")
        let again = ShoppingSuggestion(name: "pe-folie 0,2 mm", unit: "Rolle", catalogItemId: UUID())
        #expect(ShoppingSuggestions.list(query: "", catalog: nil, recents: [again], frequent: [used]).count == 1)
        #expect(ShoppingSuggestions.list(query: "folie", catalog: nil, recents: [again], frequent: [used]).filter { $0.name.lowercased() != "folie" }.count == 2)
    }

    @Test("Kacheln: Zahl und Einheit bleiben beim Umbruch zusammen")
    func tileName() {
        #expect(ShoppingSuggestion(name: "Randdämmstreifen 10 mm").tileName == "Randdämmstreifen 10\u{00A0}mm")
        #expect(ShoppingSuggestion(name: "PE-Folie 0,2 mm, 50 m²").tileName == "PE-Folie 0,2\u{00A0}mm, 50\u{00A0}m²")
        #expect(ShoppingSuggestion(name: "Profil 3 mal").tileName == "Profil 3 mal")
    }
}
