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
    /// Firmenlogo des Betriebs vorhanden (`GET /company/logo`); ältere Server senden das Feld nicht.
    public let hasLogo: Bool?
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
    /// Seit dem letzten Besuch neue Pläne, Dokumente und Fotos.
    public let newFiles: Int?
    /// Ungelesene Antworten des Büros.
    public let unreadMessages: Int?
    /// Freigabe endet in höchstens 7 Tagen: Tage bis zum letzten Tag (0 = heute).
    public let endsInDays: Int?

    public static func == (lhs: PortalSite, rhs: PortalSite) -> Bool { lhs.id == rhs.id && lhs.title == rhs.title }
    public func hash(into hasher: inout Hasher) { hasher.combine(id) }

    /// Nummer und Bezeichnung.
    public var heading: String { [number, title].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " ") }

    /// Adresse in einer Zeile.
    public var address: String { Portal.address(street: street, postalCode: postalCode, city: city) }

    /// Zeitraum der Freigabe.
    public var period: String { Portal.periodText(from: validFrom, until: validUntil) }

    /// Dezente Kennzeichen (keine Kennzahlen): neue Dateien, neue Antworten, Ablauf der Freigabe.
    public var badges: [PortalBadge] { Portal.badges(newFiles: newFiles ?? 0, unreadMessages: unreadMessages ?? 0, endsInDays: endsInDays) }
}

/// Kennzeichen einer Baustelle (wie im Web, util/subcontractors.ts `siteBadges`).
public struct PortalBadge: Sendable, Equatable, Hashable {
    public enum Kind: Sendable, Equatable, Hashable { case files, messages, expiry }

    public let kind: Kind
    public let text: String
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
    /// Dokumentart (z. B. `plan`).
    public let category: String?
    /// Gruppe in der Liste: Ordner, sonst Dokumentart (z. B. „Pläne“).
    public let group: String?
    /// Seit dem letzten Besuch dazugekommen.
    public let isNew: Bool?

    public var isPhoto: Bool { kind == "photo" }
    public var isPDF: Bool { contentType == "application/pdf" || name.lowercased().hasSuffix(".pdf") }
    public var isImage: Bool { isPhoto || contentType.hasPrefix("image/") }
    public var isNewSinceVisit: Bool { isNew ?? false }
}

public struct PortalMessage: Codable, Sendable, Equatable, Identifiable {
    public let id: UUID
    public let fromOffice: Bool
    public let authorName: String
    public let text: String
    public let createdAt: Date
    /// Vom Empfänger gelesen (eigene Nachricht vom Büro, Antwort des Büros vom Subunternehmer).
    public let readAt: Date?

    /// Lesestatus einer eigenen Nachricht.
    public var status: String { readAt == nil ? "gesendet" : "gelesen" }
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
    /// Vorheriger Besuch (Grundlage für „Neu seit letztem Besuch“).
    public let lastVisitAt: Date?

    /// Pläne, Dokumente und eigene Uploads (ohne Fotos) für den Reiter „Pläne und Dokumente“.
    public var allDocuments: [PortalFile] {
        plans + documents + uploads.filter { !$0.isPhoto }
    }

    /// Fotos der Bauakte und eigene Fotos, neueste zuerst.
    public var allPhotos: [PortalFile] {
        (photos + uploads.filter(\.isPhoto)).sorted { $0.createdAt > $1.createdAt }
    }
}

/// Gruppe von Dateien (Ordner bzw. Dokumentart).
public struct PortalFileGroup: Sendable, Equatable, Identifiable {
    public let name: String
    public let files: [PortalFile]
    public var id: String { name }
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

    /// Kennzeichen wie im Web.
    public static func badges(newFiles: Int, unreadMessages: Int, endsInDays: Int?) -> [PortalBadge] {
        var result: [PortalBadge] = []
        if newFiles > 0 { result.append(PortalBadge(kind: .files, text: newFiles == 1 ? "1 neue Datei" : "\(newFiles) neue Dateien")) }
        if unreadMessages > 0 {
            result.append(PortalBadge(kind: .messages, text: unreadMessages == 1 ? "1 neue Antwort" : "\(unreadMessages) neue Antworten"))
        }
        if let days = endsInDays {
            let text = days == 0 ? "Freigabe endet heute" : days == 1 ? "Freigabe endet morgen" : "Freigabe endet in \(days) Tagen"
            result.append(PortalBadge(kind: .expiry, text: text))
        }
        return result
    }

    /// Begrüßung nach Tageszeit (Stunde 0 bis 23).
    public static func greeting(_ name: String, hour: Int) -> String {
        let part = hour < 11 ? "Guten Morgen" : hour < 18 ? "Guten Tag" : "Guten Abend"
        return "\(part), \(name)"
    }

    /// Dateien nach Gruppe, „Pläne“ zuerst, sonst alphabetisch; in der Gruppe nach Name.
    public static func groupFiles(_ files: [PortalFile]) -> [PortalFileGroup] {
        let grouped = Dictionary(grouping: files) { file -> String in
            if file.own { return "Meine Uploads" }
            return (file.group?.isEmpty == false ? file.group : nil) ?? "Sonstige Dokumente"
        }
        return grouped.keys.sorted { a, b in
            if a == "Pläne" { return b != "Pläne" }
            if b == "Pläne" { return false }
            if a == "Meine Uploads" { return false }
            if b == "Meine Uploads" { return true }
            return a.localizedStandardCompare(b) == .orderedAscending
        }.map { key in
            PortalFileGroup(name: key, files: (grouped[key] ?? []).sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending })
        }
    }

    /// Suche in Name, Gruppe und Beschriftung.
    public static func matches(_ file: PortalFile, _ query: String) -> Bool {
        let q = query.trimmingCharacters(in: .whitespaces)
        guard !q.isEmpty else { return true }
        return [file.name, file.group, file.caption].contains { ($0 ?? "").localizedCaseInsensitiveContains(q) }
    }

    /// Tagesüberschrift der Agenda: „Heute, 02.12.2026“, „Morgen, …“, sonst „Mo. 07.12.2026“.
    public static func agendaDay(_ iso: String, today: String) -> String {
        if iso == today { return "Heute, \(day(iso))" }
        if let tomorrow = shift(today, days: 1), iso == tomorrow { return "Morgen, \(day(iso))" }
        return "\(weekday(iso)) \(day(iso))"
    }

    /// Uhrzeit eines Termins: „07:30 bis 16:00 Uhr“, „ab 07:30 Uhr“ oder „ganztägig“.
    public static func appointmentTime(_ a: PortalAppointment) -> String {
        let time = { (value: String?) in value.map { String($0.prefix(5)) } ?? "" }
        let span = a.endDate.flatMap { $0 != a.date ? " (bis \(day($0)))" : nil } ?? ""
        if a.startTime != nil, a.endTime != nil { return "\(time(a.startTime)) bis \(time(a.endTime)) Uhr\(span)" }
        if a.startTime != nil { return "ab \(time(a.startTime)) Uhr\(span)" }
        return "ganztägig\(span)"
    }

    static func shift(_ iso: String, days: Int) -> String? {
        let parts = iso.prefix(10).split(separator: "-").compactMap { Int($0) }
        guard parts.count == 3 else { return nil }
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "UTC") ?? .current
        guard let date = calendar.date(from: DateComponents(year: parts[0], month: parts[1], day: parts[2], hour: 12)),
              let shifted = calendar.date(byAdding: .day, value: days, to: date) else { return nil }
        let c = calendar.dateComponents([.year, .month, .day], from: shifted)
        return String(format: "%04d-%02d-%02d", c.year ?? 0, c.month ?? 0, c.day ?? 0)
    }

    /// Pfad der Kalenderdatei (ICS) einer Baustelle bzw. aller Termine (relativ zu `api/v1/`).
    public static func calendarPath(site: UUID? = nil) -> String {
        site.map { "portal/sites/\($0.uuidString.lowercased())/appointments.ics" } ?? "portal/appointments.ics"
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

    /// Termine als Kalenderdatei (ICS) zum Teilen bzw. Import in den Kalender.
    public func portalCalendar(site: UUID? = nil) async throws(APIError) -> Data {
        try await get(Portal.calendarPath(site: site))
    }

    public func portalMessage(site: UUID, text: String) async throws(APIError) -> PortalMessage {
        try await post("portal/sites/\(site.uuidString.lowercased())/messages", body: PortalMessageRequest(text: text))
    }
}
