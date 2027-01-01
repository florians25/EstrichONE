import Foundation

/// Angeforderte Position mit Bauakte, Anforderndem und Termin (`MaterialRequestLineView`, Liste aller Baustellen).
public struct MaterialOverviewLine: Codable, Equatable, Identifiable, Sendable {
    public var line: MaterialRequestLine
    public let bauakteId: UUID
    public let bauakteNumber: String?
    public let bauakteTitle: String?
    public let bauakteAddress: String?
    public let requestedByName: String?
    public let requestedAt: String
    public let neededBy: String?
    public let requestNotes: String?

    public var id: UUID { line.id }

    /// Position für die gemeinsame Anzeige (Stand, Menge).
    public var shoppingLine: ShoppingLine { ShoppingLine(server: line) }

    public init(line: MaterialRequestLine, bauakteId: UUID, bauakteNumber: String? = nil, bauakteTitle: String? = nil, bauakteAddress: String? = nil,
                requestedByName: String? = nil, requestedAt: String = "", neededBy: String? = nil, requestNotes: String? = nil) {
        self.line = line
        self.bauakteId = bauakteId
        self.bauakteNumber = bauakteNumber
        self.bauakteTitle = bauakteTitle
        self.bauakteAddress = bauakteAddress
        self.requestedByName = requestedByName
        self.requestedAt = requestedAt
        self.neededBy = neededBy
        self.requestNotes = requestNotes
    }

    /// Noch angefordert, der Termin ist vorbei. `today` als `JJJJ-MM-TT`.
    public func isOverdue(today: String) -> Bool {
        guard line.status == .requested, let neededBy else { return false }
        return neededBy < today
    }

    /// „bis Mo. 07.12.“ bzw. „überfällig seit 07.12.“; `nil` ohne Termin.
    public func neededText(today: String) -> String? {
        guard let neededBy, let date = CalendarDay.date(neededBy) else { return nil }
        let parts = neededBy.split(separator: "-")
        let day = "\(parts[2]).\(parts[1])."
        if isOverdue(today: today) { return "überfällig seit \(day)" }
        let names = ["So.", "Mo.", "Di.", "Mi.", "Do.", "Fr.", "Sa."]
        return "bis \(names[Calendar.current.component(.weekday, from: date) - 1]) \(day)"
    }

    /// Zusatzzeile: Lieferart, Bestellung, Händler bzw. Lager, Bemerkung, Anfordernder.
    public var detail: String { detail(merchant: true) }

    /// Ohne Händler, wenn er darunter im Feld „Bestellt bei“ steht.
    public func detail(merchant: Bool) -> String {
        let notes = line.notes?.trimmingCharacters(in: .whitespacesAndNewlines)
        return [line.deliveryMode == MaterialDeliveryMode.pickup.rawValue ? "Abholung im Lager" : nil, merchant ? line.sourceText : line.deciding(line.status, orderedFrom: nil).sourceText,
                notes?.isEmpty == false ? notes : nil, requestedByName.map { "von \(PersonName.short($0))" }]
            .compactMap { $0 }.joined(separator: ", ")
    }
}

/// Auswahl in der Liste „Materialanforderungen“ (Werte der Schnittstelle wie am Desktop).
public enum MaterialOverviewFilter: String, CaseIterable, Identifiable, Sendable {
    case open, ordered, fromStock, all

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .open: "Offen"
        case .ordered: "Bestellt"
        case .fromStock: "Aus Lager"
        case .all: "Alle"
        }
    }
}

/// Positionen einer Baustelle in der Liste aller Materialanforderungen.
public struct MaterialOverviewGroup: Equatable, Identifiable, Sendable {
    public let id: UUID
    public let title: String
    public let address: String?
    public let lines: [MaterialOverviewLine]
}

public enum MaterialOverview {
    /// Liste aller Baustellen: Modul „Bestellungen“ und das Recht „Material sehen“, wie am Desktop.
    public static func isVisible(modules: AppModules, permissions: Set<String>) -> Bool {
        modules.isOn(AppModules.orders) && permissions.contains(MaterialAccess.read)
    }

    /// Je Baustelle ein Abschnitt; Reihenfolge wie vom Server (nächster Termin zuerst). Die Suche geht über Material, Baustelle, Person und Bestellung.
    public static func groups(_ items: [MaterialOverviewLine], search: String = "") -> [MaterialOverviewGroup] {
        let words = search.lowercased().split(separator: " ")
        var order: [UUID] = []
        var members: [UUID: [MaterialOverviewLine]] = [:]
        for item in items {
            let text = [item.line.description, item.line.articleNumber, item.line.orderNumber, item.line.orderedFrom, item.line.notes, item.bauakteNumber, item.bauakteTitle,
                        item.bauakteAddress, item.requestedByName].compactMap { $0 }.joined(separator: " ").lowercased()
            guard words.allSatisfy({ text.contains($0) }) else { continue }
            if members[item.bauakteId] == nil { order.append(item.bauakteId) }
            members[item.bauakteId, default: []].append(item)
        }
        return order.compactMap { id in
            guard let lines = members[id], let first = lines.first else { return nil }
            let title = [first.bauakteNumber, first.bauakteTitle].compactMap { $0 }.joined(separator: " ")
            return MaterialOverviewGroup(id: id, title: title.isEmpty ? "Baustelle" : title,
                                         address: first.bauakteAddress?.isEmpty == false ? first.bauakteAddress : nil, lines: lines)
        }
    }
}

extension AuthorizedClient {
    /// Angeforderte Positionen aller Baustellen (Recht „Material sehen“).
    public func materialOverview(_ filter: MaterialOverviewFilter) async throws(APIError) -> [MaterialOverviewLine] {
        try await get("material-requests/lines", query: [URLQueryItem(name: "status", value: filter.rawValue)])
    }

    /// Stand einer Position setzen („Bestellt“, „Aus Lager“, wieder offen; Recht „Material verwalten“).
    /// `orderedFrom`: Händler zu „Bestellt“; `nil` lässt ihn, wie er ist, leer entfernt ihn.
    public func decideMaterial(_ lineId: UUID, _ status: MaterialRequestStatus, orderedFrom: String? = nil) async throws(APIError) {
        let _: Int = try await post("material-requests/lines/decide",
                                    body: MaterialDecisionBody(lineIds: [lineId], decision: status.rawValue, orderedFrom: orderedFrom))
    }
}

struct MaterialDecisionBody: Encodable, Sendable {
    let lineIds: [UUID]
    let decision: String
    let orderedFrom: String?
}
