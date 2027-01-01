import Foundation

/// Stand einer angeforderten Position (Werte wie auf dem Server).
public enum MaterialRequestStatus: String, Codable, CaseIterable, Sendable {
    case requested, fromStock, ordered, delivered, done, rejected

    public var title: String {
        switch self {
        case .requested: "Angefordert"
        case .fromStock: "Aus Lager bereitgestellt"
        case .ordered: "Bestellt"
        case .delivered: "Geliefert"
        case .done: "Erledigt"
        case .rejected: "Abgelehnt"
        }
    }

    /// Noch offen: angefordert, vom Büro weder bestellt noch aus dem Lager bereitgestellt.
    public var isOpen: Bool { self == .requested }

    /// Stand in der Sprache der Baustelle: offen, bestellt (damit erledigt) oder aus dem Lager.
    public var siteTitle: String {
        switch self {
        case .requested: "Offen"
        case .fromStock: "Aus Lager"
        case .ordered: "Bestellt"
        case .delivered: "Geliefert"
        case .done: "Erledigt"
        case .rejected: "Abgelehnt"
        }
    }
}

/// Wie das Material auf die Baustelle kommt (Server: `site`, `pickup`).
public enum MaterialDeliveryMode: String, Codable, CaseIterable, Sendable, Identifiable {
    case site, pickup

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .site: "Lieferung auf die Baustelle"
        case .pickup: "Abholung im Lager"
        }
    }

    /// Kurz für Knöpfe.
    public var shortTitle: String { self == .site ? "Lieferung" : "Abholung" }

    public var symbol: String { self == .site ? "truck.box" : "building.2" }
}

/// Eintrag im Verlauf einer Position (`MaterialLineEventResponse`).
public struct MaterialLineEvent: Codable, Equatable, Sendable {
    public let status: String
    public let statusText: String?
    public let at: String
    public let byName: String?
    public let note: String?

    public init(status: String, statusText: String? = nil, at: String, byName: String? = nil, note: String? = nil) {
        self.status = status
        self.statusText = statusText
        self.at = at
        self.byName = byName
        self.note = note
    }

    /// Stand in der Sprache der Baustelle („In Bearbeitung“ statt „Aus Lager bereitgestellt“).
    public var title: String {
        MaterialRequestStatus(rawValue: status)?.siteTitle ?? statusText ?? status
    }
}

/// Ein Schritt im Verlauf, wie die App ihn zeigt.
public struct MaterialTimelineStep: Equatable, Identifiable, Sendable {
    public let id: Int
    public let title: String
    public let date: Date?
    public let detail: String?
}

/// Angeforderte Position (`MaterialRequestLineResponse`).
public struct MaterialRequestLine: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let position: Int
    public let catalogItemId: UUID?
    public let materialId: UUID?
    public let articleNumber: String?
    public let description: String
    public let quantity: Double
    public let unit: String
    public let notes: String?
    public let status: MaterialRequestStatus
    public let orderId: UUID?
    public let orderNumber: String?
    public let deliveryDate: String?
    public let decisionNote: String?
    public let neededBy: String?
    /// `site` oder `pickup` (ältere Server: fehlt).
    public let deliveryMode: String?
    public let photoFileId: UUID?
    public let history: [MaterialLineEvent]?
    public let createdByName: String?
    /// Bestellt bei: Händler als freier Text.
    public let orderedFrom: String?

    public init(id: UUID, position: Int, catalogItemId: UUID? = nil, materialId: UUID? = nil, articleNumber: String? = nil, description: String,
                quantity: Double, unit: String, notes: String? = nil, status: MaterialRequestStatus = .requested, orderId: UUID? = nil, orderNumber: String? = nil,
                deliveryDate: String? = nil, decisionNote: String? = nil, neededBy: String? = nil, deliveryMode: String? = nil, photoFileId: UUID? = nil,
                history: [MaterialLineEvent]? = nil, createdByName: String? = nil, orderedFrom: String? = nil) {
        self.orderedFrom = orderedFrom
        self.deliveryMode = deliveryMode
        self.photoFileId = photoFileId
        self.history = history
        self.createdByName = createdByName
        self.id = id
        self.position = position
        self.catalogItemId = catalogItemId
        self.materialId = materialId
        self.orderId = orderId
        self.neededBy = neededBy
        self.articleNumber = articleNumber
        self.description = description
        self.quantity = quantity
        self.unit = unit
        self.notes = notes
        self.status = status
        self.orderNumber = orderNumber
        self.deliveryDate = deliveryDate
        self.decisionNote = decisionNote
    }

    /// „Bestellung B-2026-0012, Lieferung 07.12.2026“ bzw. „Lager“.
    public var sourceText: String? {
        if let orderNumber {
            let day = deliveryDate.flatMap { CalendarDay.date($0) }.map { $0.formatted(.dateTime.day(.twoDigits).month(.twoDigits).year()) }
            return "Bestellung \(orderNumber)" + (day.map { ", Lieferung \($0)" } ?? "")
        }
        if status == .fromStock { return ["Lager", decisionNote].compactMap { $0 }.joined(separator: ", ") }
        let parts = [orderedFrom.flatMap { $0.isEmpty ? nil : "bestellt bei \($0)" }, decisionNote].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }
}

extension MaterialRequestLine {
    /// Gleiche Position mit anderem Stand und Händler (Anzeige nach einer eigenen Änderung, bis neu geladen wird).
    public func deciding(_ status: MaterialRequestStatus, orderedFrom: String?) -> MaterialRequestLine {
        MaterialRequestLine(id: id, position: position, catalogItemId: catalogItemId, materialId: materialId, articleNumber: articleNumber,
                            description: description, quantity: quantity, unit: unit, notes: notes, status: status, orderId: orderId,
                            orderNumber: orderNumber, deliveryDate: deliveryDate, decisionNote: status == self.status ? decisionNote : nil,
                            neededBy: neededBy, deliveryMode: deliveryMode, photoFileId: photoFileId, history: history, createdByName: createdByName,
                            orderedFrom: status == .ordered ? orderedFrom : nil)
    }
}

/// Materialanforderung einer Bauakte (`MaterialRequestResponse`).
public struct MaterialRequest: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let bauakteId: UUID
    public let requestedByName: String?
    public let requestedAt: String
    public let neededBy: String?
    public let notes: String?
    public let lines: [MaterialRequestLine]
    public let canEdit: Bool

    public init(id: UUID, bauakteId: UUID, requestedByName: String?, requestedAt: String, neededBy: String?, notes: String?, lines: [MaterialRequestLine],
                canEdit: Bool) {
        self.id = id
        self.bauakteId = bauakteId
        self.requestedByName = requestedByName
        self.requestedAt = requestedAt
        self.neededBy = neededBy
        self.notes = notes
        self.lines = lines
        self.canEdit = canEdit
    }

    /// „benötigt bis Mo., 07.12.2026“ bzw. „ohne Termin“.
    public var neededText: String {
        neededBy.flatMap { CalendarDay.date($0) }.map { "benötigt bis \($0.formatted(.dateTime.weekday(.abbreviated).day(.twoDigits).month(.twoDigits).year()))" }
            ?? "ohne Termin"
    }
}

/// Lieferant zur Auswahl (`OrderSupplierOption`); in der App nur für die Anzeige der Artikel.
public struct OrderSupplier: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let name: String

    public init(id: UUID, name: String) {
        self.id = id
        self.name = name
    }
}

/// Artikel zur Auswahl (`OrderArticle`): aus Lexware Office (`lexware`) oder dem Materialstamm (`material`).
public struct OrderArticle: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let source: String
    public let name: String
    public let articleNumber: String?
    public let unit: String
    public let supplierName: String?

    public init(id: UUID, source: String, name: String, articleNumber: String?, unit: String, supplierName: String? = nil) {
        self.id = id
        self.source = source
        self.name = name
        self.articleNumber = articleNumber
        self.unit = unit
        self.supplierName = supplierName
    }

    public var isLexware: Bool { source == "lexware" }

    public var sourceTitle: String { isLexware ? "Lexware Office" : "Materialstamm" }
}

/// `GET material-orders/catalog`: Artikel je nach Einstellung (Lexware Office, Materialstamm oder beides).
public struct OrderCatalog: Codable, Equatable, Sendable {
    /// `lexware` (Material ausschließlich aus Lexware Office), `materials` oder `both`.
    public let source: String
    public let allowFreeLines: Bool
    public let articles: [OrderArticle]

    public init(source: String, allowFreeLines: Bool, articles: [OrderArticle]) {
        self.source = source
        self.allowFreeLines = allowFreeLines
        self.articles = articles
    }

    /// Suche in Bezeichnung, Artikelnummer und Lieferant.
    public func search(_ text: String) -> [OrderArticle] {
        let words = text.lowercased().split(separator: " ").map(String.init)
        return articles.filter { article in
            let haystack = [article.name, article.articleNumber ?? "", article.supplierName ?? ""].joined(separator: " ").lowercased()
            return words.allSatisfy { haystack.contains($0) }
        }
    }

    public var sourceHint: String {
        switch source {
        case "lexware": "Material kommt ausschließlich aus Lexware Office."
        case "both": "Artikel aus dem Materialstamm und aus Lexware Office."
        default: "Artikel aus dem Materialstamm."
        }
    }
}

/// Zeile der Einkaufsliste einer Bauakte, wie die App sie zeigt: vom Server oder noch nicht übertragen.
public struct ShoppingLine: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public var catalogItemId: UUID?
    public var materialId: UUID?
    public var articleNumber: String?
    public var description: String
    public var quantity: Double
    public var unit: String
    public var notes: String
    public var neededBy: String?
    public var status: MaterialRequestStatus
    /// In einer Bestellung (ändern nur noch durch das Büro).
    public var orderNumber: String?
    public var deliveryDate: String?
    public var decisionNote: String?
    public var locked: Bool
    /// Noch nicht übertragen.
    public var pending: Bool
    /// Noch nicht angefordert (Gruppe „Noch nicht angefordert“): liegt nur auf diesem Gerät, bis „Anfordern“ sie in die Outbox legt.
    public var draft: Bool
    /// Lieferung auf die Baustelle (Standard, `nil`) oder Abholung im Lager. Optional, damit gespeicherte Listen lesbar bleiben.
    public var deliveryMode: MaterialDeliveryMode?
    /// Foto zur Position (Datei der Bauakte), z. B. vom fehlenden Material.
    public var photoFileId: UUID?
    /// Verlauf vom Server (älteste zuerst).
    public var history: [MaterialLineEvent]?
    /// Wer die Position angefordert hat.
    public var createdByName: String?
    /// Bestellt bei: Händler als freier Text, nur bei „Bestellt“.
    public var orderedFrom: String?

    public init(id: UUID = UUID.v7(), catalogItemId: UUID? = nil, materialId: UUID? = nil, articleNumber: String? = nil, description: String,
                quantity: Double = 1, unit: String = "Stk", notes: String = "", neededBy: String? = nil, status: MaterialRequestStatus = .requested,
                orderNumber: String? = nil, deliveryDate: String? = nil, decisionNote: String? = nil, locked: Bool = false, pending: Bool = false,
                draft: Bool = false, deliveryMode: MaterialDeliveryMode? = nil, photoFileId: UUID? = nil, history: [MaterialLineEvent]? = nil,
                createdByName: String? = nil, orderedFrom: String? = nil) {
        self.orderedFrom = orderedFrom
        self.deliveryMode = deliveryMode
        self.photoFileId = photoFileId
        self.history = history
        self.createdByName = createdByName
        self.id = id
        self.catalogItemId = catalogItemId
        self.materialId = materialId
        self.articleNumber = articleNumber
        self.description = description
        self.quantity = quantity
        self.unit = unit
        self.notes = notes
        self.neededBy = neededBy
        self.status = status
        self.orderNumber = orderNumber
        self.deliveryDate = deliveryDate
        self.decisionNote = decisionNote
        self.locked = locked
        self.pending = pending
        self.draft = draft
    }

    /// Neue Zeile aus einem Artikel bzw. Freitext.
    public init(article: OrderArticle?, text: String, quantity: Double = 1) {
        self.init(catalogItemId: article?.isLexware == true ? article?.id : nil, materialId: article?.isLexware == false ? article?.id : nil,
                  articleNumber: article?.articleNumber, description: article?.name ?? text.trimmingCharacters(in: .whitespacesAndNewlines), quantity: quantity,
                  unit: article?.unit ?? "Stk")
    }

    init(server line: MaterialRequestLine) {
        self.init(id: line.id, catalogItemId: line.catalogItemId, materialId: line.materialId, articleNumber: line.articleNumber, description: line.description,
                  quantity: line.quantity, unit: line.unit, notes: line.notes ?? "", neededBy: line.neededBy, status: line.status,
                  orderNumber: line.orderNumber, deliveryDate: line.deliveryDate, decisionNote: line.decisionNote, locked: line.orderId != nil,
                  deliveryMode: line.deliveryMode.flatMap(MaterialDeliveryMode.init(rawValue:)), photoFileId: line.photoFileId, history: line.history,
                  createdByName: line.createdByName, orderedFrom: line.orderedFrom)
    }

    /// Kurze Bezeichnung des Stands: offen, bestellt, aus Lager.
    public var statusText: String { status.siteTitle }

    /// Lieferart mit Standard (Lieferung auf die Baustelle).
    public var delivery: MaterialDeliveryMode { deliveryMode ?? .site }

    /// Erledigt: bestellt (bei früheren Anforderungen auch geliefert).
    public var isChecked: Bool { !draft && [.ordered, .delivered, .done].contains(status) }

    /// Zurückziehen, solange das Büro noch nichts entschieden hat.
    public var canWithdraw: Bool { !draft && status == .requested && !locked }

    /// Ändern: Was das Büro bestellt oder bereitgestellt hat, ändert nur noch das Büro.
    public func canChange(manages: Bool) -> Bool { draft || manages || (!locked && status == .requested) }

    /// Entfernen bzw. zurückziehen; in einer Bestellung beim Lieferanten nie.
    public func canRemove(manages: Bool) -> Bool { draft || (!locked && (manages || status == .requested)) }

    /// „Erneut anfordern“: gleiche Position als neue, noch nicht angeforderte Zeile (ohne Foto und Verlauf).
    public func copyForRequest() -> ShoppingLine {
        ShoppingLine(catalogItemId: catalogItemId, materialId: materialId, articleNumber: articleNumber, description: description, quantity: quantity,
                     unit: unit, notes: notes, draft: true, deliveryMode: deliveryMode)
    }

    /// Verlauf zum Anzeigen: vom Server, sonst (ältere Server, noch nicht übertragen) der aktuelle Stand.
    public var timeline: [MaterialTimelineStep] {
        let events = history ?? []
        if events.isEmpty {
            if draft { return [MaterialTimelineStep(id: 0, title: "Noch nicht angefordert", date: nil, detail: nil)] }
            var steps = [MaterialTimelineStep(id: 0, title: MaterialRequestStatus.requested.siteTitle, date: nil,
                                              detail: pending ? "wird übertragen" : createdByName)]
            if status != .requested { steps.append(MaterialTimelineStep(id: 1, title: statusText, date: nil, detail: sourceText)) }
            return steps
        }
        return events.enumerated().map { index, event in
            let detail = [event.byName, event.note].compactMap { $0 }.joined(separator: ", ")
            return MaterialTimelineStep(id: index, title: event.title, date: APIDate.parse(event.at), detail: detail.isEmpty ? nil : detail)
        }
    }

    /// Bestellung, Lager oder Vermerk des Büros.
    public var sourceText: String? {
        if let orderNumber {
            let day = deliveryDate.flatMap { CalendarDay.date($0) }.map { $0.formatted(.dateTime.day(.twoDigits).month(.twoDigits).year()) }
            return "Bestellung \(orderNumber)" + (day.map { ", Lieferung \($0)" } ?? "")
        }
        let parts = [merchantText, decisionNote].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// „bestellt bei Baustoffhandel Muster“; `nil` ohne Händler.
    public var merchantText: String? {
        let name = orderedFrom?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        return status == .ordered && !name.isEmpty ? "bestellt bei \(name)" : nil
    }

    /// Kästchen „Bestellt“ angehakt.
    public var isOrdered: Bool { status == .ordered }

    /// Kästchen „Bestellt“ setzen oder entfernen; ohne Haken ist die Position wieder offen und der Händler leer.
    public func ordered(_ on: Bool) -> ShoppingLine { deciding(on ? .ordered : .requested) }

    /// Anderer Stand; der Händler gehört nur zu „Bestellt“.
    public func deciding(_ status: MaterialRequestStatus) -> ShoppingLine {
        var line = self
        line.status = status
        if status != .ordered { line.orderedFrom = nil }
        return line
    }

    /// Händler eintragen („Bestellt bei“).
    public func ordered(from merchant: String) -> ShoppingLine {
        var line = self
        let name = merchant.trimmingCharacters(in: .whitespacesAndNewlines)
        line.orderedFrom = name.isEmpty ? nil : String(name.prefix(200))
        return line
    }

    /// Gruppe in der Liste (Abschnitte nach Stand).
    public var group: ShoppingGroup {
        if draft { return .open }
        switch status {
        case .requested: return .requested
        case .fromStock: return .inProgress
        case .ordered: return .ordered
        case .delivered, .done: return .delivered
        case .rejected: return .rejected
        }
    }

    /// Menge mit Einheit („4 Stk“, „2,5 m²“).
    public var quantityText: String { "\(ShoppingQuantity.text(quantity)) \(unit)" }

    /// Geschoss aus der Bemerkung („OG: Breite 4 m“ → OG).
    public var floor: String? { ShoppingNote.split(notes).floor }

    /// Bemerkung ohne Geschoss.
    public var noteText: String { ShoppingNote.split(notes).note }

    /// Geschoss und Bemerkung setzen (beides landet in der Bemerkung der Position und damit auch in der Materialliste).
    public mutating func setNote(floor: String?, note: String) {
        notes = ShoppingNote.compose(floor: floor, note: note)
    }

    /// Dezente Zusatzzeile: Geschoss, Artikelnummer, Bestellung, Bemerkung, noch nicht übertragen; `nil`, wenn nichts davon vorliegt.
    public var metaText: String? { metaText(merchant: true) }

    /// Ohne Händler, wenn er darunter im Feld „Bestellt bei“ steht.
    public func metaText(merchant: Bool) -> String? {
        let parts = ShoppingNote.split(notes)
        let items = [parts.floor, deliveryMode == .pickup ? "Abholung im Lager" : nil, neededBy.flatMap { CalendarDay.date($0) }.map {
                         "bis \($0.formatted(.dateTime.weekday(.abbreviated).day(.twoDigits).month(.twoDigits)))" },
                     articleNumber.map { "Art.-Nr. \($0)" }, orderNumber.map { "Bestellung \($0)" }, merchant ? merchantText : nil, parts.note.isEmpty ? nil : parts.note,
                     photoFileId != nil ? "mit Foto" : nil, pending && !draft ? "wird übertragen" : nil].compactMap { $0 }
        return items.isEmpty ? nil : items.joined(separator: ", ")
    }

    /// „Bestellt“ (Knopf bzw. Wischen, nur im Büro): offene Zeile ist damit erledigt, eine erledigte wird wieder geöffnet, eine abgelehnte
    /// erneut angefordert. Noch nicht angeforderte Zeilen und solche in einer Bestellung beim Lieferanten bleiben, wie sie sind.
    public func toggled() -> ShoppingLine {
        if draft || locked { return self }
        return deciding(isChecked || status == .rejected ? .requested : .ordered)
    }

    /// Menge mit Plus und Minus: ganze Schritte, nie unter 1 (Bruchteile bleiben erhalten, bis sie unter 1 fallen würden).
    public mutating func step(_ delta: Double) {
        quantity = max(1, ((quantity + delta) * 1000).rounded() / 1000)
    }

    /// Reihenfolge nach Stand: offene oben, abgehakte unten.
    public var sortRank: Int {
        if draft { return -1 }
        return switch status {
        case .requested: 0
        case .fromStock: 1
        case .ordered: 2
        case .delivered: 3
        case .done: 4
        case .rejected: 5
        }
    }

    /// Nutzdaten für `materialRequestLine.save` bzw. `PUT material-requests/lines/{id}`.
    public func payload(bauakteId: UUID, source: String = "ios") -> [String: JSONValue] {
        let notes = notes.trimmingCharacters(in: .whitespacesAndNewlines)
        return [
            "bauakteId": JSONValue(bauakteId), "catalogItemId": JSONValue(catalogItemId), "materialId": JSONValue(materialId),
            "articleNumber": JSONValue(articleNumber), "description": .string(description.trimmingCharacters(in: .whitespacesAndNewlines)),
            "quantity": .number((quantity * 1000).rounded() / 1000), "unit": .string(unit), "notes": JSONValue(notes.isEmpty ? nil : notes),
            "neededBy": JSONValue(neededBy), "status": .string(status.rawValue), "source": .string(source),
            "deliveryMode": .string(delivery.rawValue), "orderedFrom": .string(status == .ordered ? orderedFrom ?? "" : ""),
            // Ohne Foto die leere ID: der Server entfernt ein vorher verknüpftes Foto (fehlendes Feld ließe es stehen).
            "photoFileId": JSONValue(photoFileId ?? ShoppingLine.noPhoto),
        ]
    }

    /// Leere ID: „kein Foto“ für den Server.
    public static let noPhoto = UUID(uuidString: "00000000-0000-0000-0000-000000000000")!

    init?(local entity: LocalEntity) {
        let data = entity.data
        guard let description = data["description"]?.string else { return nil }
        self.init(id: entity.id, catalogItemId: data["catalogItemId"]?.string.flatMap(UUID.init(uuidString:)),
                  materialId: data["materialId"]?.string.flatMap(UUID.init(uuidString:)), articleNumber: data["articleNumber"]?.string,
                  description: description, quantity: data["quantity"]?.number ?? 1, unit: data["unit"]?.string ?? "Stk", notes: data["notes"]?.string ?? "",
                  neededBy: data["neededBy"]?.string, status: data["status"]?.string.flatMap(MaterialRequestStatus.init(rawValue:)) ?? .requested,
                  pending: entity.syncState != .synced, deliveryMode: data["deliveryMode"]?.string.flatMap(MaterialDeliveryMode.init(rawValue:)),
                  photoFileId: data["photoFileId"]?.string.flatMap(UUID.init(uuidString:)).flatMap { $0 == ShoppingLine.noPhoto ? nil : $0 },
                  orderedFrom: data["orderedFrom"]?.string.flatMap { $0.isEmpty ? nil : $0 })
    }
}

/// Einkaufsliste der Bauakte: lokal zuerst über die Outbox (`materialRequestLine.save`, `materialRequestLine.delete`), auch offline.
/// Der zuletzt geladene Stand des Servers liegt verschlüsselt auf dem Gerät; noch nicht übertragene Änderungen liegen darüber.
public struct ShoppingListService: Sendable {
    public let store: LocalStore

    public init(store: LocalStore) { self.store = store }

    private func cacheKey(_ bauakteId: UUID) -> String { "shopping_list_\(bauakteId.uuidString.lowercased())" }

    /// Zeile anlegen oder ändern (ersetzt eine noch nicht gesendete Speicherung derselben Zeile).
    public func save(_ line: ShoppingLine, bauakteId: UUID, source: String = "ios") async throws {
        guard !line.description.trimmingCharacters(in: .whitespaces).isEmpty, line.quantity > 0 else { throw MaterialRequestError.invalidLine }
        try await store.save(.materialRequestLine, id: line.id, payload: line.payload(bauakteId: bauakteId, source: source))
    }

    public func delete(_ id: UUID) async throws {
        try await store.delete(.materialRequestLine, id: id)
    }

    /// Stand vom Server merken (für unterwegs).
    public func remember(_ requests: [MaterialRequest], bauakteId: UUID) async {
        if let data = try? JSONCoding.encoder.encode(requests), let text = String(data: data, encoding: .utf8) {
            try? await store.setMeta(cacheKey(bauakteId), text)
        }
    }

    /// Liste zum Anzeigen: Serverstand (frisch oder zwischengespeichert) mit den noch nicht übertragenen Änderungen darüber.
    public func lines(bauakteId: UUID, server: [MaterialRequest]? = nil) async -> [ShoppingLine] {
        var base = server
        if base == nil, let text = (try? await store.meta(cacheKey(bauakteId))) ?? nil, let data = text.data(using: .utf8) {
            base = try? JSONCoding.decoder.decode([MaterialRequest].self, from: data)
        }
        var result = (base ?? []).flatMap(\.lines).map(ShoppingLine.init(server:))
        let local = ((try? await store.entities(.materialRequestLine, parent: bauakteId)) ?? []).filter { $0.syncState != .synced }
        for entity in local {
            guard let line = ShoppingLine(local: entity) else { continue }
            if let index = result.firstIndex(where: { $0.id == line.id }) {
                var merged = line
                merged.orderNumber = result[index].orderNumber
                merged.locked = result[index].locked
                merged.history = result[index].history
                merged.createdByName = result[index].createdByName
                result[index] = merged
            } else {
                result.append(line)
            }
        }
        let deleted = Set(((try? await store.operations()) ?? []).filter { $0.type == "materialRequestLine.delete" }.map(\.entityId))
        return result.filter { !deleted.contains($0.id) } + (await basket(bauakteId: bauakteId)).lines
    }

    // MARK: Offene Positionen (noch nicht angefordert)

    private func basketKey(_ bauakteId: UUID) -> String { "shopping_basket_\(bauakteId.uuidString.lowercased())" }

    /// Noch nicht angeforderte Positionen dieser Bauakte (nur auf diesem Gerät, verschlüsselt).
    public func basket(bauakteId: UUID) async -> ShoppingBasket {
        guard let text = (try? await store.meta(basketKey(bauakteId))) ?? nil, let data = text.data(using: .utf8),
              let basket = try? JSONCoding.decoder.decode(ShoppingBasket.self, from: data) else { return ShoppingBasket() }
        return basket
    }

    public func setBasket(_ basket: ShoppingBasket, bauakteId: UUID) async throws {
        let data = try JSONCoding.encoder.encode(basket)
        try await store.setMeta(basketKey(bauakteId), String(decoding: data, as: UTF8.self))
    }

    /// „Anfordern“: alle offenen Positionen in die Outbox (auch ohne Verbindung), danach aus dem Korb. Ergebnis: Anzahl der Positionen.
    /// Schlägt eine Position fehl, bleiben sie und die folgenden offen.
    @discardableResult
    public func request(bauakteId: UUID, source: String = "ios") async throws -> Int {
        var basket = await basket(bauakteId: bauakteId)
        var sent = 0
        for line in basket.lines {
            try await save(line.requested(), bauakteId: bauakteId, source: source)
            basket.remove(line.id)
            try await setBasket(basket, bauakteId: bauakteId)
            sent += 1
        }
        return sent
    }

    // MARK: Händler („Bestellt bei“)

    static let merchantKey = "shopping_merchants"

    /// Zuletzt eingetragene Händler und Lieferanten (auf dem Gerät gemerkt, auch ohne Verbindung).
    public func merchants() async -> [String] {
        guard let text = (try? await store.meta(Self.merchantKey)) ?? nil, let data = text.data(using: .utf8),
              let list = try? JSONCoding.decoder.decode([String].self, from: data) else { return [] }
        return list
    }

    public func setMerchants(_ list: [String]) async {
        if let data = try? JSONCoding.encoder.encode(list) { try? await store.setMeta(Self.merchantKey, String(decoding: data, as: UTF8.self)) }
    }

    /// Eben eingetragenen Händler vorn einreihen.
    @discardableResult
    public func rememberMerchant(_ name: String) async -> [String] {
        let list = MaterialMerchants.remember(name, in: await merchants())
        await setMerchants(list)
        return list
    }

    // MARK: Zuletzt verwendet

    static let recentKey = "shopping_recent"

    /// Zuletzt verwendetes Material (über alle Bauakten), neueste zuerst.
    public func recents() async -> [ShoppingSuggestion] {
        guard let text = (try? await store.meta(Self.recentKey)) ?? nil, let data = text.data(using: .utf8),
              let list = try? JSONCoding.decoder.decode([ShoppingSuggestion].self, from: data) else { return [] }
        return list
    }

    public func rememberRecent(_ suggestion: ShoppingSuggestion) async {
        let list = ShoppingSuggestions.remember(suggestion, in: await recents())
        if let data = try? JSONCoding.encoder.encode(list) { try? await store.setMeta(Self.recentKey, String(decoding: data, as: UTF8.self)) }
    }
}

/// Vorschläge für „Bestellt bei“.
public enum MaterialMerchants {
    public static func remember(_ name: String, in list: [String]) -> [String] {
        let text = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return list }
        return [text] + list.filter { $0.caseInsensitiveCompare(text) != .orderedSame }
    }

    /// Höchstens drei passende Händler; steht der Name schon vollständig da, keiner.
    public static func matches(_ list: [String], text: String, limit: Int = 3) -> [String] {
        let wanted = text.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if list.contains(where: { $0.lowercased() == wanted }) { return [] }
        return Array(list.filter { wanted.isEmpty || $0.lowercased().contains(wanted) }.prefix(limit))
    }
}

public enum MaterialRequestError: Error, Equatable, Sendable {
    case invalidLine

    public var message: String { "Bitte Material und eine Menge größer als 0 angeben." }
}

/// Text in eine Menge (Komma oder Punkt).
public enum ShoppingQuantity {
    public static func text(_ value: Double) -> String {
        var text = String(format: "%.3f", value)
        while text.hasSuffix("0") { text.removeLast() }
        if text.hasSuffix(".") { text.removeLast() }
        return text.replacingOccurrences(of: ".", with: ",")
    }

    public static func parse(_ text: String) -> Double? { FuelReceiptDraft.number(text) }
}

/// Artikel für unterwegs: zuletzt geladener Katalog im verschlüsselten Speicher.
public struct OrderCatalogStore: Sendable {
    static let metaKey = "order_catalog"
    public let store: LocalStore

    public init(store: LocalStore) { self.store = store }

    public func cached() async -> OrderCatalog? {
        guard let text = (try? await store.meta(Self.metaKey)) ?? nil, let data = text.data(using: .utf8) else { return nil }
        return try? JSONCoding.decoder.decode(OrderCatalog.self, from: data)
    }

    /// Vom Server laden und merken; ohne Verbindung der letzte Stand.
    public func load(using client: AuthorizedClient?) async -> OrderCatalog? {
        if let client, let catalog = try? await client.orderCatalog() {
            if let data = try? JSONCoding.encoder.encode(catalog), let text = String(data: data, encoding: .utf8) {
                try? await store.setMeta(Self.metaKey, text)
            }
            return catalog
        }
        return await cached()
    }
}

extension AuthorizedClient {
    public func orderCatalog() async throws(APIError) -> OrderCatalog {
        try await get("material-orders/catalog")
    }

    public func materialRequests(bauakteId: UUID) async throws(APIError) -> [MaterialRequest] {
        try await get("material-requests", query: [URLQueryItem(name: "bauakteId", value: bauakteId.uuidString.lowercased())])
    }

    /// Vorschläge für „Bestellt bei“: zuletzt eingetragene Händler, dann die Lieferanten (Recht „Material verwalten“).
    public func materialMerchants() async throws(APIError) -> [String] {
        try await get("material-requests/merchants")
    }

    /// Materialliste der Bauakte als PDF (zum Ansehen, Drucken und Teilen).
    public func materialListPDF(bauakteId: UUID) async throws(APIError) -> Data {
        try await get("material-requests/list.pdf", query: [URLQueryItem(name: "bauakteId", value: bauakteId.uuidString.lowercased())])
    }
}

/// Wer den Materialbedarf sieht und anfordert: Modul „Bestellungen“ und die Rechte `materials.read`, `materials.request` bzw.
/// `materials.manage`. Ohne Modul oder Recht erscheint „Material anfordern“ nirgends; nur mit Leserecht gibt es die Ansicht ohne
/// Eingabe. In einer stornierten Bauakte wird nichts mehr angefordert.
public struct MaterialAccess: Equatable, Sendable {
    public static let read = "materials.read"
    public static let request = "materials.request"
    public static let manage = "materials.manage"

    public let canSee: Bool
    public let canRequest: Bool
    public let canManage: Bool

    public init(modules: AppModules, permissions: Set<String>, cancelled: Bool = false) {
        guard modules.isOn(AppModules.orders) else {
            canSee = false
            canRequest = false
            canManage = false
            return
        }
        let manage = permissions.contains(Self.manage)
        let request = manage || permissions.contains(Self.request)
        canSee = request || permissions.contains(Self.read)
        canRequest = request && !cancelled
        canManage = manage && !cancelled
    }

    /// Eintrag „Material anfordern“ (Erfassen, Heute, Schnellaktion der Bauakte).
    public var offersRequest: Bool { canRequest }
}

/// Übliche Einheiten auf der Baustelle zur Auswahl (Einheit eines Artikels bleibt wählbar, auch wenn sie fehlt).
public enum ShoppingUnits {
    public static let defaultUnit = "Stk"
    public static let all = ["Stk", "Sack", "Eimer", "Rolle", "Palette", "kg", "t", "l", "m", "m²", "m³"]

    /// Auswahl mit der aktuellen Einheit (vorne, wenn sie nicht zur üblichen Liste gehört).
    public static func choices(including current: String) -> [String] {
        let unit = current.trimmingCharacters(in: .whitespaces)
        return unit.isEmpty || all.contains(unit) ? all : [unit] + all
    }
}

/// Geschoss und Bemerkung einer Position. Der Server kennt kein eigenes Feld: Das Geschoss steht vorn in der Bemerkung („OG: Breite 4 m“,
/// nur „OG“), damit es auch ältere Apps, das Büro und die Materialliste sehen.
public enum ShoppingNote {
    public static func compose(floor: String?, note: String) -> String {
        let text = note.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let floor = FloorChoice.normalize(floor) else { return text }
        return text.isEmpty ? floor : "\(floor): \(text)"
    }

    /// Bemerkung zerlegen; als Geschoss gilt nur ein bekanntes (übliche Liste, „UG“, „n. OG“ oder eines aus `choices`).
    public static func split(_ notes: String, choices: [String] = []) -> (floor: String?, note: String) {
        let text = notes.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return (nil, "") }
        let head: String
        let rest: String
        if let colon = text.firstIndex(of: ":") {
            head = String(text[..<colon])
            rest = String(text[text.index(after: colon)...]).trimmingCharacters(in: .whitespaces)
        } else {
            head = text
            rest = ""
        }
        guard isFloor(head, choices: choices), let floor = FloorChoice.normalize(head) else { return (nil, text) }
        return (floor, rest)
    }

    static func isFloor(_ text: String, choices: [String]) -> Bool {
        let value = text.trimmingCharacters(in: .whitespaces)
        guard !value.isEmpty, value.count <= 20 else { return false }
        if (FloorChoice.standard + ["UG"] + choices).contains(where: { FloorChoice.same($0, value) }) { return true }
        return FloorChoice.normalize(value)?.range(of: #"^\d{1,2}\. OG$"#, options: .regularExpression) != nil
    }
}

/// Vorschlag bei der Suche nach Material: Artikel aus dem Materialstamm bzw. Lexware Office, zuletzt verwendet oder frei getippt.
public struct ShoppingSuggestion: Codable, Equatable, Identifiable, Sendable {
    public var name: String
    public var unit: String
    public var articleNumber: String?
    public var catalogItemId: UUID?
    public var materialId: UUID?
    public var supplierName: String?
    /// Zuletzt verwendet (oben in den Vorschlägen).
    public var recent: Bool
    /// So oft auf dieser Baustelle angefordert (ganz oben); `nil` bei anderen Vorschlägen.
    public var frequentCount: Int?

    public var isFrequent: Bool { (frequentCount ?? 0) > 0 }

    /// Bezeichnung für Kacheln: Zahl und Einheit („10 mm“) bleiben beim Umbruch zusammen.
    public var tileName: String {
        name.replacingOccurrences(of: #"(\d) (?=(mm|cm|m|kg|g|l|t)(?![\p{L}\d]))"#, with: "$1\u{00A0}", options: .regularExpression)
    }

    public init(name: String, unit: String = ShoppingUnits.defaultUnit, articleNumber: String? = nil, catalogItemId: UUID? = nil, materialId: UUID? = nil,
                supplierName: String? = nil, recent: Bool = false, frequentCount: Int? = nil) {
        self.frequentCount = frequentCount
        self.name = name.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmed = unit.trimmingCharacters(in: .whitespaces)
        self.unit = trimmed.isEmpty ? ShoppingUnits.defaultUnit : trimmed
        self.articleNumber = articleNumber
        self.catalogItemId = catalogItemId
        self.materialId = materialId
        self.supplierName = supplierName
        self.recent = recent
    }

    public init(article: OrderArticle) {
        self.init(name: article.name, unit: article.unit, articleNumber: article.articleNumber, catalogItemId: article.isLexware ? article.id : nil,
                  materialId: article.isLexware ? nil : article.id, supplierName: article.supplierName)
    }

    /// Ohne Artikel (frei getippt).
    public var isFree: Bool { catalogItemId == nil && materialId == nil }

    public var id: String {
        if let id = catalogItemId ?? materialId { return id.uuidString.lowercased() }
        return "frei:\(name.lowercased())"
    }

    /// Zweite Zeile im Vorschlag: „Art.-Nr. ZE-2540, je Sack, Baustoffhandel“ bzw. „Freie Position“.
    public var detail: String {
        if isFree { return "Freie Position, je \(unit)" }
        return [articleNumber.map { "Art.-Nr. \($0)" }, "je \(unit)", supplierName].compactMap { $0 }.joined(separator: ", ")
    }

    /// Gleiches Material (Artikel bzw. Bezeichnung) wie die Zeile.
    public func matches(_ line: ShoppingLine) -> Bool {
        if let id = catalogItemId ?? materialId { return line.catalogItemId == id || line.materialId == id }
        return line.catalogItemId == nil && line.materialId == nil && line.description.caseInsensitiveCompare(name) == .orderedSame
    }

    /// Vorschlag aus einer Zeile dieser Baustelle.
    public init(line: ShoppingLine) {
        self.init(name: line.description, unit: line.unit, articleNumber: line.articleNumber, catalogItemId: line.catalogItemId, materialId: line.materialId)
    }

    /// Neue offene Position (Menge 1, Einheit des Artikels).
    public func line(floor: String?) -> ShoppingLine {
        ShoppingLine(catalogItemId: catalogItemId, materialId: materialId, articleNumber: articleNumber, description: name, quantity: 1, unit: unit,
                     notes: ShoppingNote.compose(floor: floor, note: ""), draft: true)
    }

    fileprivate func found(by words: [String]) -> Bool {
        let haystack = [name, articleNumber ?? "", supplierName ?? ""].joined(separator: " ").lowercased()
        return words.allSatisfy { haystack.contains($0) }
    }
}

/// Vorschläge für die Suche „Material hinzufügen“.
public enum ShoppingSuggestions {
    public static let recentLimit = 8

    /// Ohne Suchtext: zuletzt verwendet, danach Artikel alphabetisch. Mit Suchtext: passende zuletzt verwendete, dann Artikel (Anfang der
    /// Bezeichnung zuerst) und der Suchtext als freie Position (vorn, wenn keine Bezeichnung so beginnt, sonst hinten; entfällt bei
    /// gleichnamigem Artikel).
    public static func list(query: String, catalog: OrderCatalog?, recents: [ShoppingSuggestion], frequent: [ShoppingSuggestion] = [],
                            limit: Int = 30) -> [ShoppingSuggestion] {
        let text = query.trimmingCharacters(in: .whitespacesAndNewlines)
        let words = text.lowercased().split(separator: " ").map(String.init)
        var seen = Set<String>()
        var result: [ShoppingSuggestion] = []
        func add(_ suggestion: ShoppingSuggestion) {
            // Ohne Suchtext (Kacheln) auch gleiche Bezeichnung und Einheit nur einmal, z. B. frei angefordert und im Materialstamm.
            if words.isEmpty, result.contains(where: { $0.unit == suggestion.unit && $0.name.caseInsensitiveCompare(suggestion.name) == .orderedSame }) { return }
            if result.count < limit, seen.insert(suggestion.id).inserted { result.append(suggestion) }
        }
        // Häufig auf dieser Baustelle angefordert: ganz oben.
        for item in frequent where words.isEmpty || item.found(by: words) {
            add(item)
        }
        for recent in recents where words.isEmpty || recent.found(by: words) {
            var item = recent
            item.recent = true
            add(item)
        }
        let articles = (catalog?.articles ?? []).map(ShoppingSuggestion.init(article:)).filter { words.isEmpty || $0.found(by: words) }
        let lower = text.lowercased()
        let ranked = articles.sorted { left, right in
            let l = left.name.lowercased().hasPrefix(lower) ? 0 : 1
            let r = right.name.lowercased().hasPrefix(lower) ? 0 : 1
            if l != r { return l < r }
            return left.name.localizedCaseInsensitiveCompare(right.name) == .orderedAscending
        }
        ranked.forEach(add)
        guard !text.isEmpty, !result.contains(where: { $0.name.caseInsensitiveCompare(text) == .orderedSame }) else { return result }
        let free = ShoppingSuggestion(name: String(text.prefix(300)))
        if result.contains(where: { $0.name.lowercased().hasPrefix(lower) }) {
            if result.count >= limit { result.removeLast() }
            result.append(free)
        } else {
            result.insert(free, at: 0)
            if result.count > limit { result.removeLast() }
        }
        return result
    }

    /// Bekanntes Material zum Verknüpfen einer frei eingegebenen Bezeichnung: Artikel und zuletzt Verwendetes.
    public static func known(catalog: OrderCatalog?, recents: [ShoppingSuggestion]) -> [ShoppingSuggestion] {
        (catalog?.articles ?? []).map(ShoppingSuggestion.init(article:)) + recents
    }

    /// Eingabetaste: gleichnamiger Vorschlag, sonst der einzige passende Artikel, sonst der Suchtext als freie Position.
    public static func best(query: String, catalog: OrderCatalog?, recents: [ShoppingSuggestion]) -> ShoppingSuggestion? {
        let text = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return nil }
        let found = list(query: text, catalog: catalog, recents: recents)
        if let exact = found.first(where: { !$0.isFree && $0.name.caseInsensitiveCompare(text) == .orderedSame }) { return exact }
        let known = found.filter { !$0.isFree }
        if known.count == 1 { return known[0] }
        return found.first(where: \.isFree) ?? found.first
    }

    public static let frequentLimit = 6

    /// Häufig auf dieser Baustelle: angeforderte Positionen (ohne Entwürfe) nach Anzahl, bei Gleichstand die zuletzt angeforderte zuerst.
    public static func frequent(_ lines: [ShoppingLine], limit: Int = frequentLimit) -> [ShoppingSuggestion] {
        var counts: [String: (suggestion: ShoppingSuggestion, count: Int, last: Int)] = [:]
        for (index, line) in lines.enumerated() where !line.draft && !line.description.trimmingCharacters(in: .whitespaces).isEmpty {
            let suggestion = ShoppingSuggestion(line: line)
            let known = counts[suggestion.id]
            counts[suggestion.id] = (known?.suggestion ?? suggestion, (known?.count ?? 0) + 1, index)
        }
        return counts.values.sorted { ($0.count, $0.last) > ($1.count, $1.last) }.prefix(limit).map { entry in
            var item = entry.suggestion
            item.frequentCount = entry.count
            return item
        }
    }

    /// Zuletzt verwendet: vorn einfügen, ohne Doppelte, höchstens `recentLimit`.
    public static func remember(_ suggestion: ShoppingSuggestion, in list: [ShoppingSuggestion]) -> [ShoppingSuggestion] {
        var item = suggestion
        item.recent = false
        item.frequentCount = nil
        return Array(([item] + list.filter { $0.id != item.id }).prefix(recentLimit))
    }
}

/// Offene Positionen einer Bauakte, die noch nicht angefordert sind (Gruppe „Offen“). Schnelles Erfassen: Derselbe Vorschlag im selben
/// Geschoss erhöht die Menge, statt eine zweite Zeile anzulegen.
public struct ShoppingBasket: Codable, Equatable, Sendable {
    public private(set) var lines: [ShoppingLine]

    public init(lines: [ShoppingLine] = []) {
        self.lines = lines.map { var line = $0; line.draft = true; return line }
    }

    public var isEmpty: Bool { lines.isEmpty }
    public var count: Int { lines.count }

    /// Vorschlag übernehmen; Ergebnis ist die neue bzw. erhöhte Zeile.
    @discardableResult
    public mutating func add(_ suggestion: ShoppingSuggestion, floor: String?) -> ShoppingLine {
        let wanted = FloorChoice.normalize(floor)
        if let index = lines.firstIndex(where: { suggestion.matches($0) && $0.unit == suggestion.unit && $0.floor == wanted }) {
            lines[index].step(1)
            return lines[index]
        }
        let line = suggestion.line(floor: floor)
        lines.append(line)
        return line
    }

    /// Zeile ändern (Menge, Einheit, Geschoss, Bemerkung); unbekannte Zeilen ändern nichts.
    public mutating func update(_ line: ShoppingLine) {
        guard let index = lines.firstIndex(where: { $0.id == line.id }) else { return }
        var changed = line
        changed.draft = true
        lines[index] = changed
    }

    public mutating func remove(_ id: UUID) {
        lines.removeAll { $0.id == id }
    }

    /// Lieferart für alle Positionen der Liste.
    public mutating func setDelivery(_ mode: MaterialDeliveryMode) {
        for index in lines.indices { lines[index].deliveryMode = mode }
    }

    /// Wunschtermin (`JJJJ-MM-TT`) für alle Positionen der Liste; `nil` entfernt ihn.
    public mutating func setNeededBy(_ day: String?) {
        for index in lines.indices { lines[index].neededBy = day }
    }

    /// Fertige Zeile anhängen (z. B. „Erneut anfordern“); sie bleibt offen, bis angefordert wird.
    public mutating func append(_ line: ShoppingLine) {
        var added = line
        added.draft = true
        lines.append(added)
    }
}

extension ShoppingLine {
    /// Für „Anfordern“: nicht mehr nur auf dem Gerät; vom Büro schon angehakte Positionen bleiben bestellt.
    public func requested() -> ShoppingLine {
        var line = deciding(status == .ordered ? .ordered : .requested)
        line.draft = false
        line.pending = true
        return line
    }
}

/// Abschnitte der Liste nach Stand, in dieser Reihenfolge.
public enum ShoppingGroup: String, CaseIterable, Sendable {
    case open, requested, inProgress, ordered, delivered, rejected

    public var title: String {
        switch self {
        case .open: "Noch nicht angefordert"
        case .requested: "Offen"
        case .inProgress: "Aus Lager"
        case .ordered: "Bestellt"
        case .delivered: "Geliefert"
        case .rejected: "Abgelehnt"
        }
    }

    /// Kurzer Hinweis unter dem Abschnitt.
    public var hint: String? {
        switch self {
        case .open: "Mit „Anfordern“ geht die Liste ans Büro, auch ohne Verbindung."
        case .requested: "Das Büro bestellt das Material. Solange offen, können Sie zurückziehen."
        case .inProgress: "Das Büro stellt das Material im Lager bereit."
        default: nil
        }
    }
}

/// Abschnitt der Liste: Gruppe und ihre Zeilen (offene in der Reihenfolge der Erfassung, sonst alphabetisch).
public struct ShoppingSection: Equatable, Identifiable, Sendable {
    public let group: ShoppingGroup
    public let lines: [ShoppingLine]

    public var id: ShoppingGroup { group }

    /// Abschnittskopf mit Anzahl („Offen (3)“).
    public var title: String { "\(group.title) (\(lines.count))" }
}

/// Kurzfassung für die Bauakte und Abschnitte der Liste.
public enum ShoppingOverview {
    /// „2 noch nicht angefordert, 3 offen, 1 bestellt“ bzw. „Noch nichts angefordert“.
    public static func summary(_ lines: [ShoppingLine]) -> String {
        guard !lines.isEmpty else { return "Noch nichts angefordert" }
        return sections(lines).map { "\($0.lines.count) \($0.group.title.prefix(1).lowercased())\($0.group.title.dropFirst())" }.joined(separator: ", ")
    }

    /// Letzte Anforderung dieser Baustelle: alle Positionen vom jüngsten Tag, an dem etwas angefordert wurde (laut Verlauf). Ältere
    /// Server ohne Verlauf: leer.
    public static func lastRequest(_ lines: [ShoppingLine]) -> [ShoppingLine] {
        let dated = lines.compactMap { line -> (line: ShoppingLine, day: String)? in
            guard !line.draft, let at = line.history?.first.flatMap({ APIDate.parse($0.at) }) else { return nil }
            return (line, CalendarDay.string(at))
        }
        guard let newest = dated.map(\.day).max() else { return [] }
        return dated.filter { $0.day == newest }.map(\.line)
    }

    /// Anzahl der noch nicht angeforderten Positionen.
    public static func draftCount(_ lines: [ShoppingLine]) -> Int { lines.filter(\.draft).count }

    /// Zeilen nach Stand gruppiert (noch nicht angefordert, offen, aus Lager, bestellt, geliefert, abgelehnt); leere Gruppen entfallen.
    /// `pinned`: eben angehakte Zeilen bleiben in ihrem bisherigen Abschnitt stehen, damit sich der Händler in Ruhe eintragen lässt.
    public static func sections(_ lines: [ShoppingLine], pinned: [UUID: ShoppingGroup] = [:]) -> [ShoppingSection] {
        ShoppingGroup.allCases.compactMap { group in
            var members = lines.filter { ($0.draft ? nil : pinned[$0.id]) ?? $0.group == group }
            if group != .open {
                members.sort { $0.description.localizedCaseInsensitiveCompare($1.description) == .orderedAscending }
            }
            return members.isEmpty ? nil : ShoppingSection(group: group, lines: members)
        }
    }
}
