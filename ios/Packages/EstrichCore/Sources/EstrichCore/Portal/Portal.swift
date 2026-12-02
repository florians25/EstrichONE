import Foundation

// Subunternehmerportal (docs/subunternehmerportal.md): Typen von `GET /portal/*` und die Texte für Zeitraum und Termine.
// Ein Portalkonto (`UserSummary.isPortalUser`) sieht in der App nur das Portal; Rechte, Freigabe und Zeitraum prüft der Server.

public struct PortalMap: Codable, Sendable, Equatable {
    public let tileUrl: String
    public let attribution: String
    public let maxZoom: Int
}

public struct PortalProfile: Codable, Sendable, Equatable {
    /// Betrieb, der das Portal anbietet.
    public let companyName: String
    /// Firma des angemeldeten Subunternehmers.
    public let subcontractorName: String
    public let trade: String?
    public let displayName: String
    public let map: PortalMap
}

/// Freigegebene Bereiche einer Baustelle.
public struct PortalAreas: Codable, Sendable, Equatable {
    public let plans: Bool
    public let documents: Bool
    public let info: Bool
    public let appointments: Bool
    public let photos: Bool
    public let upload: Bool
    public let messages: Bool

    public init(plans: Bool, documents: Bool, info: Bool, appointments: Bool, photos: Bool, upload: Bool, messages: Bool) {
        self.plans = plans
        self.documents = documents
        self.info = info
        self.appointments = appointments
        self.photos = photos
        self.upload = upload
        self.messages = messages
    }
}

/// Termin des Subunternehmers. Datum `JJJJ-MM-TT`, Uhrzeit `HH:MM:SS` (wie im Vertrag).
public struct PortalAppointment: Codable, Sendable, Equatable, Identifiable {
    public let id: UUID
    public let date: String
    public let endDate: String?
    public let startTime: String?
    public let endTime: String?
    public let title: String
    public let note: String?

    public init(id: UUID, date: String, endDate: String?, startTime: String?, endTime: String?, title: String, note: String?) {
        self.id = id
        self.date = date
        self.endDate = endDate
        self.startTime = startTime
        self.endTime = endTime
        self.title = title
        self.note = note
    }

    /// „Mo. 07.12.2026, 07:30 bis 16:00 Uhr“ bzw. mehrtägig „07.12.2026 bis 09.12.2026“.
    public var text: String { Portal.appointmentText(self) }

    /// Noch nicht vorbei (letzter Tag ist heute oder später).
    public func isUpcoming(today: String) -> Bool { (endDate ?? date) >= today }
}

public struct PortalSite: Codable, Sendable, Equatable, Identifiable, Hashable {
    public let id: UUID
    public let number: String?
    public let title: String
    public let street: String?
    public let postalCode: String?
    public let city: String?
    public let latitude: Double?
    public let longitude: Double?
    public let validFrom: String?
    public let validUntil: String?
    public let areas: PortalAreas
    public let nextAppointment: PortalAppointment?

    public static func == (lhs: PortalSite, rhs: PortalSite) -> Bool { lhs.id == rhs.id && lhs.title == rhs.title }
    public func hash(into hasher: inout Hasher) { hasher.combine(id) }

    /// Nummer und Bezeichnung.
    public var heading: String { [number, title].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " ") }

    /// Adresse in einer Zeile.
    public var address: String { Portal.address(street: street, postalCode: postalCode, city: city) }

    /// Zeitraum der Freigabe.
    public var period: String { Portal.periodText(from: validFrom, until: validUntil) }
}

public struct PortalContact: Codable, Sendable, Equatable, Hashable {
    public let role: String
    public let name: String
    public let phone: String?
    public let email: String?
}

public struct PortalFile: Codable, Sendable, Equatable, Identifiable, Hashable {
    public let id: UUID
    /// photo, video oder document.
    public let kind: String
    public let name: String
    public let contentType: String
    public let sizeBytes: Int64
    public let caption: String?
    public let folder: String?
    public let createdAt: Date
    public let hasPreview: Bool
    /// Von der eigenen Firma hochgeladen.
    public let own: Bool

    public var isPhoto: Bool { kind == "photo" }
}

public struct PortalMessage: Codable, Sendable, Equatable, Identifiable {
    public let id: UUID
    public let fromOffice: Bool
    public let authorName: String
    public let text: String
    public let createdAt: Date
}

/// Baustelle im Portal; nicht freigegebene Bereiche sind leer bzw. `nil`.
public struct PortalSiteDetail: Codable, Sendable, Equatable {
    public let site: PortalSite
    public let contacts: [PortalContact]
    /// „Hinweise und Zugang“ der Bauakte.
    public let siteNotes: String?
    /// Hinweis des Büros an den Subunternehmer.
    public let info: String?
    public let appointments: [PortalAppointment]
    public let plans: [PortalFile]
    public let documents: [PortalFile]
    public let photos: [PortalFile]
    public let uploads: [PortalFile]
    public let messages: [PortalMessage]
}

public struct PortalMessageRequest: Encodable, Sendable {
    public let text: String

    public init(text: String) {
        self.text = text
    }
}

/// Texte des Portals (gleich wie in der Weboberfläche, util/subcontractors.ts).
public enum Portal {
    /// `JJJJ-MM-TT` als `TT.MM.JJJJ`.
    public static func day(_ iso: String?) -> String {
        guard let iso, iso.count >= 10 else { return iso ?? "" }
        let parts = iso.prefix(10).split(separator: "-")
        guard parts.count == 3 else { return iso }
        return "\(parts[2]).\(parts[1]).\(parts[0])"
    }

    public static func periodText(from: String?, until: String?) -> String {
        if let from, let until { return "\(day(from)) bis \(day(until))" }
        if let from { return "ab \(day(from))" }
        if let until { return "bis \(day(until))" }
        return "unbefristet"
    }

    public static func address(street: String?, postalCode: String?, city: String?) -> String {
        let place = [postalCode, city].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " ")
        return [street ?? "", place].filter { !$0.trimmingCharacters(in: .whitespaces).isEmpty }.joined(separator: ", ")
    }

    private static let weekdays = ["So.", "Mo.", "Di.", "Mi.", "Do.", "Fr.", "Sa."]

    /// Wochentag eines ISO-Tags (gregorianisch, unabhängig von der Zeitzone des Geräts).
    static func weekday(_ iso: String) -> String {
        let parts = iso.prefix(10).split(separator: "-").compactMap { Int($0) }
        guard parts.count == 3 else { return "" }
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "UTC") ?? .current
        guard let date = calendar.date(from: DateComponents(year: parts[0], month: parts[1], day: parts[2], hour: 12)) else { return "" }
        return weekdays[calendar.component(.weekday, from: date) - 1]
    }

    public static func appointmentText(_ a: PortalAppointment) -> String {
        let time = { (value: String?) in value.map { String($0.prefix(5)) } ?? "" }
        let first: String
        if let end = a.endDate, end != a.date {
            first = "\(day(a.date)) bis \(day(end))"
        } else {
            first = "\(weekday(a.date)) \(day(a.date))".trimmingCharacters(in: .whitespaces)
        }
        let times: String
        if a.startTime != nil, a.endTime != nil {
            times = "\(time(a.startTime)) bis \(time(a.endTime)) Uhr"
        } else if a.startTime != nil {
            times = "ab \(time(a.startTime)) Uhr"
        } else {
            times = ""
        }
        return times.isEmpty ? first : "\(first), \(times)"
    }

    /// Heutiger Tag als `JJJJ-MM-TT` (Europe/Berlin, wie der Server).
    public static func today(_ now: Date = Date()) -> String {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin") ?? .current
        let c = calendar.dateComponents([.year, .month, .day], from: now)
        return String(format: "%04d-%02d-%02d", c.year ?? 0, c.month ?? 0, c.day ?? 0)
    }

    /// Pfad einer Datei (relativ zu `api/v1/`).
    public static func filePath(site: UUID, file: UUID) -> String {
        "portal/sites/\(site.uuidString.lowercased())/files/\(file.uuidString.lowercased())/content"
    }
}

extension AuthorizedClient {
    public func portalProfile() async throws(APIError) -> PortalProfile {
        try await get("portal/me")
    }

    public func portalSites() async throws(APIError) -> [PortalSite] {
        try await get("portal/sites")
    }

    public func portalSite(_ id: UUID) async throws(APIError) -> PortalSiteDetail {
        try await get("portal/sites/\(id.uuidString.lowercased())")
    }

    /// Inhalt einer Datei aus einem freigegebenen Bereich (`thumb` bzw. `display` für Vorschauen von Fotos).
    public func portalFile(site: UUID, file: UUID, variant: String? = nil) async throws(APIError) -> Data {
        try await get(Portal.filePath(site: site, file: file), query: variant.map { [URLQueryItem(name: "variant", value: $0)] } ?? [])
    }

    /// Foto (JPEG) oder Dokument hochladen; der Server prüft Typ und Größe.
    public func portalUpload(site: UUID, data: Data, name: String, contentType: String, kind: String, caption: String? = nil)
        async throws(APIError) -> PortalFile {
        var query = [URLQueryItem(name: "kind", value: kind), URLQueryItem(name: "name", value: name)]
        if let caption, !caption.isEmpty { query.append(URLQueryItem(name: "caption", value: caption)) }
        return try await send(APIRequest(method: "POST", path: "portal/sites/\(site.uuidString.lowercased())/files", query: query, body: data,
                                         contentType: contentType))
    }

    public func portalMessage(site: UUID, text: String) async throws(APIError) -> PortalMessage {
        try await post("portal/sites/\(site.uuidString.lowercased())/messages", body: PortalMessageRequest(text: text))
    }
}
