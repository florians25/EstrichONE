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

    /// Noch offen auf der Baustelle (angefordert, bestellt).
    public var isOpen: Bool { self == .requested || self == .ordered }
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

    public init(id: UUID, position: Int, catalogItemId: UUID? = nil, materialId: UUID? = nil, articleNumber: String? = nil, description: String,
                quantity: Double, unit: String, notes: String? = nil, status: MaterialRequestStatus = .requested, orderId: UUID? = nil, orderNumber: String? = nil,
                deliveryDate: String? = nil, decisionNote: String? = nil, neededBy: String? = nil) {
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
        return decisionNote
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
public struct ShoppingLine: Equatable, Identifiable, Sendable {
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

    public init(id: UUID = UUID.v7(), catalogItemId: UUID? = nil, materialId: UUID? = nil, articleNumber: String? = nil, description: String,
                quantity: Double = 1, unit: String = "Stk", notes: String = "", neededBy: String? = nil, status: MaterialRequestStatus = .requested,
                orderNumber: String? = nil, deliveryDate: String? = nil, decisionNote: String? = nil, locked: Bool = false, pending: Bool = false) {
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
                  orderNumber: line.orderNumber, deliveryDate: line.deliveryDate, decisionNote: line.decisionNote, locked: line.orderId != nil)
    }

    /// Kurze Bezeichnung des Stands wie auf einer Einkaufsliste.
    public var statusText: String {
        switch status {
        case .requested: "Angefordert"
        case .fromStock: "Auf Lager"
        case .ordered: "Bestellt"
        case .delivered: "Erhalten"
        case .done: "Erledigt"
        case .rejected: "Abgelehnt"
        }
    }

    /// Abgehakt (auf Lager, erhalten, erledigt).
    public var isChecked: Bool { status == .fromStock || status == .delivered || status == .done }

    /// Gruppe in der Liste (Abschnitte nach Stand).
    public var group: ShoppingGroup {
        switch status {
        case .requested: .open
        case .ordered: .ordered
        case .fromStock, .delivered, .done: .done
        case .rejected: .rejected
        }
    }

    /// Menge mit Einheit („4 Stk“, „2,5 m²“).
    public var quantityText: String { "\(ShoppingQuantity.text(quantity)) \(unit)" }

    /// Dezente Zusatzzeile: Artikelnummer, Bestellung, Bemerkung, noch nicht übertragen; `nil`, wenn nichts davon vorliegt.
    public var metaText: String? {
        let note = notes.trimmingCharacters(in: .whitespacesAndNewlines)
        let parts = [articleNumber.map { "Art.-Nr. \($0)" }, orderNumber.map { "Bestellung \($0)" }, note.isEmpty ? nil : note,
                     pending ? "wird übertragen" : nil].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// Kreis antippen bzw. wischen: offene Zeile abhaken (erhalten), abgehakte wieder öffnen (bestellt, wenn sie in einer Bestellung steht,
    /// sonst angefordert). Eine abgelehnte Zeile wird erneut angefordert.
    public func toggled() -> ShoppingLine {
        var line = self
        if isChecked {
            line.status = orderNumber != nil ? .ordered : .requested
        } else if status == .rejected {
            line.status = .requested
        } else {
            line.status = .delivered
        }
        return line
    }

    /// Menge mit Plus und Minus: ganze Schritte, nie unter 1 (Bruchteile bleiben erhalten, bis sie unter 1 fallen würden).
    public mutating func step(_ delta: Double) {
        quantity = max(1, ((quantity + delta) * 1000).rounded() / 1000)
    }

    /// Reihenfolge nach Stand: offene oben, abgehakte unten.
    public var sortRank: Int {
        switch status {
        case .requested: 0
        case .ordered: 1
        case .fromStock: 2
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
        ]
    }

    init?(local entity: LocalEntity) {
        let data = entity.data
        guard let description = data["description"]?.string else { return nil }
        self.init(id: entity.id, catalogItemId: data["catalogItemId"]?.string.flatMap(UUID.init(uuidString:)),
                  materialId: data["materialId"]?.string.flatMap(UUID.init(uuidString:)), articleNumber: data["articleNumber"]?.string,
                  description: description, quantity: data["quantity"]?.number ?? 1, unit: data["unit"]?.string ?? "Stk", notes: data["notes"]?.string ?? "",
                  neededBy: data["neededBy"]?.string, status: data["status"]?.string.flatMap(MaterialRequestStatus.init(rawValue:)) ?? .requested,
                  pending: entity.syncState != .synced)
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
                result[index] = merged
            } else {
                result.append(line)
            }
        }
        let deleted = Set(((try? await store.operations()) ?? []).filter { $0.type == "materialRequestLine.delete" }.map(\.entityId))
        return result.filter { !deleted.contains($0.id) }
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

/// Eingabezeile „Material anfordern“: Material (frei oder aus der Artikelsuche), Menge mit Plus und Minus, Einheit.
/// `line` ergibt die neue Zeile, danach beginnt die Eingabe mit `cleared()` von vorn.
public struct ShoppingDraft: Equatable, Sendable {
    public static let defaultUnit = "Stk"
    /// Übliche Einheiten auf der Baustelle zur Auswahl (frei änderbar).
    public static let units = ["Stk", "Sack", "Eimer", "Rolle", "Palette", "kg", "t", "l", "m", "m²", "m³"]

    public private(set) var text: String
    public private(set) var quantity: Double
    public var unit: String
    public private(set) var article: OrderArticle?

    public init(text: String = "", quantity: Double = 1, unit: String = ShoppingDraft.defaultUnit, article: OrderArticle? = nil) {
        self.text = text
        self.quantity = quantity
        self.unit = unit
        self.article = article
    }

    public var canAdd: Bool { !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && quantity > 0 }

    /// Freitext ändern; weicht er vom gewählten Artikel ab, gilt die Zeile wieder als frei.
    public mutating func setText(_ value: String) {
        text = String(value.prefix(300))
        if article?.name != text { article = nil }
    }

    /// Artikel aus der Suche übernehmen: Bezeichnung und Einheit des Artikels.
    public mutating func pick(_ value: OrderArticle) {
        text = value.name
        unit = value.unit.isEmpty ? Self.defaultUnit : value.unit
        article = value
    }

    /// Menge mit Plus und Minus: ganze Schritte, nie unter 1.
    public mutating func step(_ delta: Double) {
        quantity = max(1, ((quantity + delta) * 1000).rounded() / 1000)
    }

    /// Menge als Text („2,5“); ungültige Eingaben ändern nichts.
    public mutating func setQuantity(_ value: String) {
        if let number = ShoppingQuantity.parse(value), number > 0 { quantity = number }
    }

    /// Neue Zeile oder `nil`, solange kein Material eingetragen ist.
    public var line: ShoppingLine? {
        guard canAdd else { return nil }
        var line = ShoppingLine(article: article, text: text, quantity: quantity)
        let trimmed = unit.trimmingCharacters(in: .whitespaces)
        line.unit = trimmed.isEmpty ? (article?.unit ?? Self.defaultUnit) : trimmed
        return line
    }

    /// Nach dem Hinzufügen: leeres Feld, Menge 1; die Einheit bleibt für die nächste freie Zeile stehen.
    public func cleared() -> ShoppingDraft {
        ShoppingDraft(unit: article == nil ? unit : Self.defaultUnit)
    }
}

/// Abschnitte der Einkaufsliste nach Stand, in dieser Reihenfolge.
public enum ShoppingGroup: String, CaseIterable, Sendable {
    case open, ordered, done, rejected

    public var title: String {
        switch self {
        case .open: "Offen"
        case .ordered: "Bestellt"
        case .done: "Erledigt"
        case .rejected: "Abgelehnt"
        }
    }
}

/// Abschnitt der Einkaufsliste: Gruppe und ihre Zeilen (alphabetisch).
public struct ShoppingSection: Equatable, Identifiable, Sendable {
    public let group: ShoppingGroup
    public let lines: [ShoppingLine]

    public var id: ShoppingGroup { group }

    /// Abschnittskopf mit Anzahl („Offen (3)“).
    public var title: String { "\(group.title) (\(lines.count))" }
}

/// Kurzfassung für die Bauakte: offene Zeilen (angefordert, bestellt) und eine Zeile zum Stand.
public enum ShoppingOverview {
    public static func open(_ lines: [ShoppingLine]) -> [ShoppingLine] {
        lines.filter { $0.status == .requested || $0.status == .ordered }.sorted { ($0.sortRank, $0.description) < ($1.sortRank, $1.description) }
    }

    /// „2 offen, 1 erledigt“ bzw. „Noch nichts angefordert“.
    public static func summary(_ lines: [ShoppingLine]) -> String {
        guard !lines.isEmpty else { return "Noch nichts angefordert" }
        let done = lines.filter(\.isChecked).count
        return ["\(open(lines).count) offen", done > 0 ? "\(done) erledigt" : nil].compactMap { $0 }.joined(separator: ", ")
    }

    /// Zeilen nach Stand gruppiert (offen, bestellt, erledigt, abgelehnt); leere Gruppen entfallen.
    public static func sections(_ lines: [ShoppingLine]) -> [ShoppingSection] {
        ShoppingGroup.allCases.compactMap { group in
            let members = lines.filter { $0.group == group }
                .sorted { $0.description.localizedCaseInsensitiveCompare($1.description) == .orderedAscending }
            return members.isEmpty ? nil : ShoppingSection(group: group, lines: members)
        }
    }
}
