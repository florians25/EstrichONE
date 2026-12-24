import Foundation

/// Hinweise des Betreibers (`GET /api/v1/system/notices`, ohne Anmeldung): Ankündigungen und Wartung.
public struct SystemNotices: Decodable, Sendable, Equatable {
    public struct Announcement: Decodable, Sendable, Equatable, Identifiable {
        public enum Severity: String, Decodable, Sendable {
            case info
            case warning
            case critical
        }

        public let id: String
        public let title: String
        public let text: String
        public let severity: Severity
        public let startsAt: String?
        public let endsAt: String?
        /// `console` (Betreiber) oder `instance` (Verwaltung der Instanz).
        public let source: String?

        public init(from decoder: any Decoder) throws {
            let container = try decoder.container(keyedBy: CodingKeys.self)
            id = try container.decode(String.self, forKey: .id)
            title = try container.decode(String.self, forKey: .title)
            text = try container.decodeIfPresent(String.self, forKey: .text) ?? ""
            // Unbekannte Stufen als Hinweis anzeigen statt die ganze Antwort zu verwerfen.
            severity = (try? container.decode(Severity.self, forKey: .severity)) ?? .info
            startsAt = try container.decodeIfPresent(String.self, forKey: .startsAt)
            endsAt = try container.decodeIfPresent(String.self, forKey: .endsAt)
            source = try container.decodeIfPresent(String.self, forKey: .source)
        }

        private enum CodingKeys: String, CodingKey {
            case id, title, text, severity, startsAt, endsAt, source
        }

        /// Im Zeitfenster (fehlende Grenzen gelten als offen).
        public func isCurrent(at date: Date) -> Bool {
            if let start = startsAt.flatMap(APIDate.parse), date < start { return false }
            if let end = endsAt.flatMap(APIDate.parse), date >= end { return false }
            return true
        }
    }

    public struct Maintenance: Decodable, Sendable, Equatable {
        public let active: Bool
        public let message: String?
        public let startsAt: String
        public let endsAt: String?
        public let adminsMayWork: Bool
        public let source: String?
        /// Schalter „Apps sperren“ der Wartung; ohne Angabe (älterer Server) wird gesperrt.
        public let lockApps: Bool?

        /// Sind die Apps während dieser Wartung gesperrt?
        public var locksApps: Bool { lockApps ?? true }

        public var start: Date? { APIDate.parse(startsAt) }
        public var end: Date? { endsAt.flatMap(APIDate.parse) }
    }

    public let announcements: [Announcement]
    public let maintenance: Maintenance?
    public let serverTime: String?
    /// Laufendes Update (Ankündigung, Update, Abschluss) – siehe ``UpdatePresentation``.
    public let update: UpdateMaintenance?

    /// Gültiges Update oder `nil` (unbekannte Phase wird ignoriert).
    public var activeUpdate: UpdateMaintenance? { update.flatMap { $0.isKnownPhase ? $0 : nil } }

    /// Ankündigungen, die jetzt gelten.
    public func currentAnnouncements(at date: Date = Date()) -> [Announcement] {
        announcements.filter { $0.isCurrent(at: date) }
    }

    /// Geplante, noch nicht begonnene Wartung (Vorankündigung).
    public func upcomingMaintenance(at date: Date = Date()) -> Maintenance? {
        guard let maintenance, !maintenance.active else { return nil }
        if let end = maintenance.end, end <= date { return nil }
        return maintenance
    }
}

/// Wann die App vollständig gesperrt ist (Wartung bzw. Update des Servers). Die Daten auf dem Gerät bleiben in jedem Fall erhalten.
public enum AppLockRule {
    /// Laufendes Update (alles nach der Ankündigung): immer gesperrt, unabhängig vom Schalter der Wartung.
    public static func updateLocks(_ update: UpdateMaintenance?, now: Date) -> Bool {
        guard let update, update.isKnownPhase else { return false }
        return UpdatePresentation.screen(update, now: now).page
    }

    /// Wartung: gesperrt, wenn der Server die App abweist (503 `MAINTENANCE`; Administratoren mit Freigabe betrifft das nicht),
    /// außer die laufende Wartung lässt die Apps ausdrücklich offen. Ohne Hinweise (z. B. Wartung am Server) wird gesperrt.
    public static func maintenanceLocks(rejected: Bool, notices: SystemNotices?, now: Date) -> Bool {
        guard rejected else { return false }
        if updateLocks(notices?.activeUpdate, now: now) { return true }
        guard let maintenance = notices?.maintenance, maintenance.active else { return true }
        return maintenance.locksApps
    }
}

extension AuthorizedClient {
    /// Hinweise ohne Anmeldung: Während eines Updates lässt sich das Zugriffstoken nicht erneuern.
    public func systemNoticesAnonymously() async throws(APIError) -> SystemNotices {
        try await anonymous("system/notices")
    }

    /// Stand eines laufenden Updates, solange die API selbst getauscht wird (`/update-status.json` neben der API); ohne Update 404.
    public func updateStatus(now: Date = .now) async throws(APIError) -> UpdateMaintenance? {
        let state: UpdateMaintenance = try await anonymous("/update-status.json")
        guard state.isKnownPhase, !state.isExpired(at: now) else { return nil }
        return state
    }

    /// Aktuelle Systemhinweise. Wird beim Start, im Vordergrund und mit jeder Synchronisation abgerufen.
    public func systemNotices() async throws(APIError) -> SystemNotices {
        try await get("system/notices")
    }
}
