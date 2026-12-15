import Foundation

/// Abo-Adresse (iCal) für andere Kalender-Apps (`CalendarFeedResponse` des Servers). Die Adresse selbst (`url`) liefert
/// der Server nur direkt nach dem Erzeugen oder Neuerzeugen; gespeichert ist dort nur ein Hash des geheimen Schlüssels.
public struct CalendarFeed: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let name: String
    public let createdAt: Date
    public var lastAccessAt: Date? = nil
    public var url: String? = nil
    public var webcalUrl: String? = nil
    public var calendarIds: [UUID]? = nil
    public var includePlanning: Bool? = nil
    public var label: String? = nil
    public var calendarNames: [String]? = nil

    public init(id: UUID, name: String, createdAt: Date, url: String? = nil, webcalUrl: String? = nil, calendarIds: [UUID] = [],
                includePlanning: Bool = false, calendarNames: [String] = []) {
        self.id = id
        self.name = name
        self.createdAt = createdAt
        self.url = url
        self.webcalUrl = webcalUrl
        self.calendarIds = calendarIds
        self.includePlanning = includePlanning
        self.calendarNames = calendarNames
    }

    /// Kurzbeschreibung für Listen: Kalender und Einsätze, sonst der Name.
    public var contents: String {
        let parts = (calendarNames ?? []) + ((includePlanning ?? false) ? ["Meine Einsätze"] : [])
        return parts.isEmpty ? name : parts.joined(separator: ", ")
    }

    /// Adresse zum Teilen: https (funktioniert überall); webcal öffnet auf dem Gerät direkt das Abonnieren.
    public var shareURL: URL? { url.flatMap(URL.init(string:)) }
    public var subscribeURL: URL? { (webcalUrl ?? url).flatMap(URL.init(string:)) }
}

/// Neue Abo-Adresse (`POST calendar/feeds`).
public struct CalendarFeedRequest: Encodable, Equatable, Sendable {
    public let calendarIds: [UUID]
    public let includePlanning: Bool
    public let name: String?

    public init(calendarIds: [UUID], includePlanning: Bool, name: String?) {
        self.calendarIds = calendarIds
        self.includePlanning = includePlanning
        let trimmed = name?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        self.name = trimmed.isEmpty ? nil : trimmed
    }

    public var isValid: Bool { !calendarIds.isEmpty || includePlanning }
}

extension AuthorizedClient {
    /// Eigene Abo-Adressen (ohne die geheime Adresse).
    public func calendarFeeds() async throws(APIError) -> [CalendarFeed] {
        try await get("calendar/feeds")
    }

    /// Abo-Adresse erzeugen; die Antwort enthält die Adresse (nur dieses eine Mal).
    public func createCalendarFeed(_ request: CalendarFeedRequest) async throws(APIError) -> CalendarFeed {
        try await post("calendar/feeds", body: request)
    }

    /// Neue Adresse: die bisherige gilt sofort nicht mehr.
    public func rotateCalendarFeed(_ id: UUID) async throws(APIError) -> CalendarFeed {
        try await post("calendar/feeds/\(id.key)/rotate")
    }

    /// Adresse widerrufen: Abonnements erhalten nichts mehr.
    public func revokeCalendarFeed(_ id: UUID) async throws(APIError) {
        let _: NoContent = try await send(APIRequest(method: "DELETE", path: "calendar/feeds/\(id.key)"))
    }
}
