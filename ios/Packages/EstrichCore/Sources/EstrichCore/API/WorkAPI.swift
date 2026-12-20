import Foundation

extension AuthorizedClient {
    /// Verlauf einer Bauakte, neueste zuerst. Nur online verfügbar.
    public func history(of bauakteId: UUID) async throws(APIError) -> [BauakteHistoryEntry] {
        try await get("bauakten/\(bauakteId.key)/history")
    }

    public func directoryUsers() async throws(APIError) -> [DirectoryUser] {
        try await get("directory/users")
    }

    /// Kundensuche auf dem Server (Name, Kundennummer, Ort) – online ergänzend zur lokalen Suche, z. B. für die
    /// Dublettenprüfung bei der Kundenanlage. Höchstens `limit` Treffer.
    public func searchContacts(_ search: String, limit: Int = 10) async throws(APIError) -> [Contact] {
        let rows: [JSONValue] = try await get("contacts", query: [URLQueryItem(name: "search", value: search),
                                                                  URLQueryItem(name: "limit", value: String(limit))])
        return rows.compactMap(Contact.init(remote:))
    }

    /// „Mir zuweisen“: sich selbst als Mitarbeiter der Bauakte eintragen. Danach mit `SyncEngine.load(bauakte:)` laden.
    public func assignToMe(_ bauakteId: UUID) async throws(APIError) {
        let _: JSONValue = try await post("bauakten/\(bauakteId.key)/members/me")
    }

    /// Mögliche Dubletten vor dem Anlegen eines Kunden (Server-Prüfung über Name, Telefon, E-Mail und Adresse).
    public func contactDuplicates(of customer: NewCustomer) async throws(APIError) -> [Contact] {
        var query: [URLQueryItem] = [URLQueryItem(name: "name", value: customer.name.trimmingCharacters(in: .whitespaces))]
        for (name, value) in [("phone", customer.phone), ("email", customer.email), ("street", customer.street),
                              ("postalCode", customer.postalCode), ("city", customer.city)] {
            if let value, !value.trimmingCharacters(in: .whitespaces).isEmpty { query.append(URLQueryItem(name: name, value: value)) }
        }
        let rows: [JSONValue] = try await get("contacts/duplicates", query: query)
        return rows.compactMap { row in row["contact"].flatMap(Contact.init(remote:)) }
    }

    /// Alle Einsätze eines Zeitraums („Wer fährt wohin“), Tage im Format `yyyy-MM-dd`.
    public func planning(from: String, to: String) async throws(APIError) -> PlanningRange {
        try await get("planning/range", query: [URLQueryItem(name: "from", value: from), URLQueryItem(name: "to", value: to)])
    }
}

extension AuthorizedClient {
    /// Rechte des angemeldeten Benutzers (steuert nur die Oberfläche; der Server prüft immer selbst).
    public func myPermissions() async throws(APIError) -> [String] {
        try await get("access/me/permissions")
    }
}

/// Rechte mit Zwischenspeicher für den Offline-Betrieb.
public struct MyPermissions: Sendable {
    public let store: LocalStore

    public init(store: LocalStore) { self.store = store }

    /// Zuletzt geladener Stand ohne Serverabfrage (leer, solange noch nie geladen).
    public func cached() async -> Set<String> {
        let cached = (try? await store.meta("my_permissions")) ?? nil
        return Set((cached ?? "").split(separator: ",").map(String.init))
    }

    public func load(using client: AuthorizedClient?) async -> Set<String> {
        if let client, let fresh = try? await client.myPermissions() {
            try? await store.setMeta("my_permissions", fresh.joined(separator: ","))
            return Set(fresh)
        }
        let cached = (try? await store.meta("my_permissions")) ?? nil
        return Set((cached ?? "").split(separator: ",").map(String.init))
    }
}

/// Einstellung „Hinweis Erstbegehung fehlt“ des Büros (`GET settings`, für alle Angemeldeten lesbar), zwischengespeichert
/// für den Offline-Betrieb. Ohne Angabe eingeschaltet (wie auf dem Server).
public struct InspectionHintSetting: Sendable {
    public let store: LocalStore

    public init(store: LocalStore) { self.store = store }

    struct Response: Decodable, Sendable {
        struct Settings: Decodable, Sendable {
            struct BauakteSettings: Decodable, Sendable { let warnMissingInspection: Bool?; let enabledPhases: [String]? }
            struct PlanningSettings: Decodable, Sendable { let dayStart: String?; let dayEnd: String? }
            let bauakte: BauakteSettings?
            let planning: PlanningSettings?
        }
        let settings: Settings?
    }

    public func cached() async -> Bool {
        let value = (try? await store.meta("warn_missing_inspection")) ?? nil
        return value != "false"
    }

    public func load(using client: AuthorizedClient?) async -> Bool {
        if let client, let response: Response = try? await client.get("settings") {
            let enabled = response.settings?.bauakte?.warnMissingInspection ?? true
            try? await store.setMeta("warn_missing_inspection", enabled ? "true" : "false")
            // Statuskonfiguration gleich mit zwischenspeichern (ältere Server liefern sie nicht: alle aktiviert).
            try? await store.setMeta(PhaseConfiguration.key, response.settings?.bauakte?.enabledPhases?.joined(separator: ",") ?? "")
            // Tagesarbeitszeit der Firma als Vorgabe beim Planen (ältere Server: 06:30 bis 15:00 Uhr).
            PlanningWorkday.remember(start: response.settings?.planning?.dayStart, end: response.settings?.planning?.dayEnd)
            return enabled
        }
        return await cached()
    }
}

/// Aktivierte Status der Bauakte (Einstellungen › Status und Statuswechsel, `settings.bauakte.enabledPhases`), mit den
/// Einstellungen zwischengespeichert (`InspectionHintSetting.load`). `nil`: alle aktiviert (älterer Server).
public struct PhaseConfiguration: Sendable {
    static let key = "enabled_phases"
    public let store: LocalStore

    public init(store: LocalStore) { self.store = store }

    public func cached() async -> Set<String>? {
        // Leer: Server ohne Statuskonfiguration (Pflichtstatus sind immer enthalten, eine echte Liste ist nie leer).
        guard let value = (try? await store.meta(Self.key)) ?? nil, !value.isEmpty else { return nil }
        return Set(value.split(separator: ",").map(String.init))
    }
}

public extension BauaktePhase {
    /// Nicht abschaltbar (wie auf dem Server): Beauftragt, In Ausführung, Abgeschlossen, Storniert.
    static let required: Set<BauaktePhase> = [.ordered, .inProgress, .completed, .cancelled]

    /// Aktiviert laut Statuskonfiguration? `nil`: alle.
    func isEnabled(in enabled: Set<String>?) -> Bool {
        guard let enabled else { return true }
        return enabled.contains(rawValue) || Self.required.contains(self)
    }
}
