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
    public let articleNumber: String?
    public let description: String
    public let quantity: Double
    public let unit: String
    public let notes: String?
    public let status: MaterialRequestStatus
    public let orderNumber: String?
    public let deliveryDate: String?
    public let decisionNote: String?

    public init(id: UUID, position: Int, articleNumber: String? = nil, description: String, quantity: Double, unit: String, notes: String? = nil,
                status: MaterialRequestStatus = .requested, orderNumber: String? = nil, deliveryDate: String? = nil, decisionNote: String? = nil) {
        self.id = id
        self.position = position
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

public enum MaterialRequestError: Error, Equatable, Sendable {
    case linesRequired
    case invalidQuantity(position: Int)
    case storage

    public var message: String {
        switch self {
        case .linesRequired: "Bitte mindestens einen Artikel mit Menge erfassen."
        case let .invalidQuantity(position): "Position \(position): Bitte eine Menge größer als 0 angeben."
        case .storage: "Die Anforderung konnte auf diesem Gerät nicht gespeichert werden."
        }
    }
}

/// Position einer Anforderung (Menge als Text, wie getippt).
public struct RequestLineDraft: Equatable, Identifiable, Sendable {
    public let id: UUID
    public var article: OrderArticle?
    public var description: String
    public var quantity: String
    public var unit: String
    public var notes: String

    public init(id: UUID = UUID.v7(), article: OrderArticle?, description: String? = nil, quantity: String = "", unit: String? = nil, notes: String = "") {
        self.id = id
        self.article = article
        self.description = description ?? article?.name ?? ""
        self.quantity = quantity
        self.unit = unit ?? article?.unit ?? "Stk"
        self.notes = notes
    }

    public var quantityValue: Double? { FuelReceiptDraft.number(quantity) }
}

/// Eingaben „Material anfordern“: Positionen, benötigt bis, Bemerkung. Lieferant und Lager wählt das Büro.
public struct MaterialRequestDraft: Equatable, Sendable {
    public var lines: [RequestLineDraft]
    public var neededBy: Date?
    public var notes: String

    public init(lines: [RequestLineDraft] = [], neededBy: Date? = nil, notes: String = "") {
        self.lines = lines
        self.neededBy = neededBy
        self.notes = notes
    }

    /// Artikel übernehmen (jeder nur einmal).
    public mutating func add(_ article: OrderArticle) {
        guard !lines.contains(where: { $0.article?.id == article.id }) else { return }
        lines.append(RequestLineDraft(article: article))
    }

    /// Erster Fehler oder `nil`.
    public func validate() -> MaterialRequestError? {
        if lines.isEmpty { return .linesRequired }
        for (index, line) in lines.enumerated() {
            guard let value = line.quantityValue, value > 0, value <= 1_000_000 else { return .invalidQuantity(position: index + 1) }
            if line.description.trimmingCharacters(in: .whitespaces).isEmpty { return .linesRequired }
        }
        return nil
    }

    /// Nutzdaten für `materialRequest.create` (wie `PUT material-requests/{id}`, ohne `id`).
    public func payload(bauakteId: UUID, source: String, calendar: Calendar = .current) -> [String: JSONValue] {
        [
            "bauakteId": JSONValue(bauakteId), "neededBy": JSONValue(neededBy.map { CalendarDay.string($0, calendar: calendar) }),
            "notes": JSONValue(Self.clean(notes)), "source": .string(source),
            "lines": .array(lines.map { line in
                .object([
                    "id": JSONValue(line.id),
                    "materialId": JSONValue(line.article?.isLexware == false ? line.article?.id : nil),
                    "catalogItemId": JSONValue(line.article?.isLexware == true ? line.article?.id : nil),
                    "articleNumber": JSONValue(line.article?.articleNumber),
                    "description": .string(line.description.trimmingCharacters(in: .whitespacesAndNewlines)),
                    "quantity": JSONValue(line.quantityValue.map { ($0 * 1000).rounded() / 1000 }),
                    "unit": .string(line.unit),
                    "notes": JSONValue(Self.clean(line.notes)),
                ])
            }),
        ]
    }

    /// Deutsche Schreibweise ohne unnötige Nachkommastellen („60“, „2,5“).
    public static func text(_ value: Double) -> String {
        var text = String(format: "%.3f", value)
        while text.hasSuffix("0") { text.removeLast() }
        if text.hasSuffix(".") { text.removeLast() }
        return text.replacingOccurrences(of: ".", with: ",")
    }

    private static func clean(_ text: String) -> String? {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }
}

/// Material anfordern: lokal zuerst über die Outbox (`materialRequest.create`), auch offline. Disponiert wird im Büro.
public struct MaterialRequestService: Sendable {
    public let store: LocalStore
    private let now: @Sendable () -> Date

    public init(store: LocalStore, now: @escaping @Sendable () -> Date = Date.init) {
        self.store = store
        self.now = now
    }

    @discardableResult
    public func record(_ draft: MaterialRequestDraft, bauakteId: UUID, source: String = "ios") async throws(MaterialRequestError) -> UUID {
        if let error = draft.validate() { throw error }
        let id = UUID.v7(now: now())
        let payload = draft.payload(bauakteId: bauakteId, source: source)
        let local = JSONValue.object(payload).merging(["id": JSONValue(id), "createdAt": .string(APIDate.format(now()))])
        do {
            try await store.create(.materialRequest, id: id, data: local, payload: payload)
        } catch {
            throw .storage
        }
        return id
    }

    /// Noch nicht übertragene Anforderungen dieser Bauakte.
    public func pending(bauakteId: UUID) async -> [PendingMaterialRequest] {
        ((try? await store.entities(.materialRequest, parent: bauakteId)) ?? []).filter { $0.syncState != .synced }.map { entity in
            let lines = entity.data["lines"]?.array ?? []
            return PendingMaterialRequest(id: entity.id, summary: lines.compactMap { line -> String? in
                guard let text = line["description"]?.string else { return nil }
                return "\(MaterialRequestDraft.text(line["quantity"]?.number ?? 0)) \(line["unit"]?.string ?? "") \(text)"
            }.joined(separator: ", "), state: entity.syncState)
        }
    }
}

/// Anforderung auf dem Gerät, die noch übertragen wird.
public struct PendingMaterialRequest: Equatable, Identifiable, Sendable {
    public let id: UUID
    public let summary: String
    public let state: SyncState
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
