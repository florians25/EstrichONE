import Foundation

/// Ein ruhiger, einheitlicher Zustand für „der Server liefert gerade nicht“ (Vollbild oder Leiste), gleich in Web, iOS und
/// Android: was passiert ist, was man tun kann, dass es automatisch weitergeht, ob Daten auf dem Gerät nutzbar bleiben.
/// Keine technischen Einzelheiten; bei Serverfehlern nur die Fehlernummer zum Kopieren (gleich dem Eintrag im Server-Log).
public struct ServerProblem: Equatable, Sendable {
    public enum Kind: Equatable, Sendable {
        /// Gerät ohne Netz.
        case offline
        /// Server nicht erreichbar (502/504, Neustart, falsche Adresse).
        case unreachable
        /// Keine Antwort in der Zeitgrenze.
        case timeout
        /// Wartung (503 `MAINTENANCE`), auch geplante Wartung des Servers.
        case maintenance
        /// Update wird eingespielt (Update-Ablauf).
        case update
        /// Fehler auf dem Server (5xx) mit Fehlernummer.
        case serverError
        /// Anmeldung abgelaufen (401).
        case sessionExpired
        /// Keine Berechtigung (403).
        case forbidden
        /// Inhalt nicht (mehr) vorhanden (404/410), z. B. gelöschte Bauakte.
        case notFound
    }

    /// Mögliche Aktion des Zustands (Schaltflächen der Ansicht).
    public enum Action: Equatable, Sendable {
        case retry
        case signIn
        case back
        case copyDetails
    }

    public let kind: Kind
    public let title: String
    public let text: String
    public let hint: String
    public let actions: [Action]
    public let requestId: String?
    public let status: Int?

    public init(kind: Kind, title: String, text: String, hint: String, actions: [Action], requestId: String? = nil, status: Int? = nil) {
        self.kind = kind
        self.title = title
        self.text = text
        self.hint = hint
        self.actions = actions
        self.requestId = requestId
        self.status = status
    }

    /// Erneut versuchen sinnvoll (automatisch und per Schaltfläche).
    public var retryable: Bool { actions.contains(.retry) }

    /// Vorübergehend: Gespeichertes auf dem Gerät bleibt nutzbar, Eingaben warten in der Outbox.
    public var keepsLocalDataUsable: Bool {
        switch kind {
        case .offline, .unreachable, .timeout, .maintenance, .update, .serverError: true
        case .sessionExpired, .forbidden, .notFound: false
        }
    }

    /// Kurze Fehlernummer: bei W3C-Kennungen (00-<trace>-<span>-01) der Trace-Teil, sonst die Kennung.
    public var shortRequestId: String? { Self.shortId(requestId) }

    /// Text für „Fehlernummer kopieren“: Zeitpunkt, Status, Fehlernummer, Bildschirm; keine Inhalte.
    public func details(screen: String, now: Date = Date()) -> String {
        [
            "EstrichONE Fehlerbericht (iOS)",
            "Zeitpunkt: \(APIDate.format(now))",
            "Status: \(status.map(String.init) ?? "keine Antwort")",
            "Fehlernummer: \(shortRequestId ?? "nicht vorhanden")",
            "Bildschirm: \(screen)",
            "Meldung: \(title)",
        ].joined(separator: "\n")
    }

    /// Sekunden bis zum automatischen Neuversuch: erst 15, danach 30.
    public static func autoRetrySeconds(attempt: Int) -> Int { attempt == 0 ? 15 : 30 }

    public static func shortId(_ id: String?) -> String? {
        guard let id = id?.trimmingCharacters(in: .whitespaces), !id.isEmpty else { return nil }
        let parts = id.split(separator: "-", omittingEmptySubsequences: false)
        let hex = CharacterSet(charactersIn: "0123456789abcdefABCDEF")
        if parts.count == 4, parts[0].count == 2, parts[1].count == 32, parts[2].count == 16, parts[3].count == 2,
           parts.allSatisfy({ $0.unicodeScalars.allSatisfy(hex.contains) }) {
            return String(parts[1])
        }
        return id
    }

    private static let auto = "Die App versucht es automatisch erneut."
    private static let local = "Was auf dem Gerät gespeichert ist, bleibt nutzbar; Eingaben werden später übertragen."

    public static func offline() -> ServerProblem {
        ServerProblem(kind: .offline, title: "Keine Internetverbindung", text: "Dieses Gerät ist gerade offline.",
                      hint: "\(local) \(auto)", actions: [.retry])
    }

    public static func unreachable() -> ServerProblem {
        ServerProblem(kind: .unreachable, title: "Server nicht erreichbar",
                      text: "EstrichONE antwortet im Moment nicht, zum Beispiel wegen eines Neustarts.",
                      hint: "\(local) \(auto)", actions: [.retry])
    }

    public static func timeout() -> ServerProblem {
        ServerProblem(kind: .timeout, title: "Zeitüberschreitung",
                      text: "Der Server hat nicht rechtzeitig geantwortet. Das liegt meist an einer langsamen Verbindung.",
                      hint: "\(local) \(auto)", actions: [.retry])
    }

    public static func maintenance(_ message: String?) -> ServerProblem {
        let text = message.flatMap { $0.trimmingCharacters(in: .whitespaces).isEmpty ? nil : $0 } ?? "EstrichONE wird gerade gewartet."
        return ServerProblem(kind: .maintenance, title: "Wartungsarbeiten", text: text,
                             hint: "\(local) Danach geht es automatisch weiter.", actions: [.retry], status: 503)
    }

    public static func update(targetVersion: String?) -> ServerProblem {
        let version = targetVersion.map { "auf Version \($0) " } ?? ""
        return ServerProblem(kind: .update, title: "Update wird eingespielt",
                             text: "EstrichONE wird \(version)aktualisiert. Bitte einen Moment Geduld.",
                             hint: "\(local) Danach ist eine neue Anmeldung nötig.", actions: [.retry], status: 503)
    }

    public static func serverError(status: Int, requestId: String?) -> ServerProblem {
        ServerProblem(kind: .serverError, title: "Fehler auf dem Server",
                      text: "Der Server konnte die Anfrage gerade nicht bearbeiten. Bitte gleich noch einmal versuchen.",
                      hint: "Bleibt der Fehler, bitte die Fehlernummer an die Administration geben.",
                      actions: requestId == nil ? [.retry] : [.retry, .copyDetails], requestId: requestId, status: status)
    }

    /// Der Abgleich scheitert am Server selbst (nicht nur eine einzelne Funktion): Störungsseite der App.
    public static func systemFailure(_ error: APIError, requestId: String?) -> ServerProblem? {
        guard case let .server(status, code, _) = error, status >= 500, code != "MAINTENANCE" else { return nil }
        if [502, 503, 504].contains(status) { return unreachable() }
        return ServerProblem(kind: .serverError, title: "Technische Störung",
                             text: "EstrichONE kann im Moment nicht auf die Daten zugreifen.",
                             hint: "\(local) \(auto) Bleibt die Störung länger bestehen, informieren Sie bitte die Administration.",
                             actions: requestId == nil ? [.retry] : [.retry, .copyDetails], requestId: requestId, status: status)
    }

    /// Die Störungsseite öffnet sich einmal von selbst, sobald zwei Abgleiche hintereinander am Server scheitern; ein einzelner
    /// Aussetzer zeigt nur die Leiste.
    public static func opensPage(failures: Int) -> Bool { failures == 2 }

    public static func sessionExpired() -> ServerProblem {
        ServerProblem(kind: .sessionExpired, title: "Anmeldung abgelaufen",
                      text: "Bitte erneut anmelden. Danach geht es an dieser Stelle weiter.",
                      hint: "Gespeichertes bleibt auf dem Gerät.", actions: [.signIn], status: 401)
    }

    public static func forbidden() -> ServerProblem {
        ServerProblem(kind: .forbidden, title: "Keine Berechtigung", text: "Für diesen Inhalt fehlt Ihnen die Berechtigung.",
                      hint: "Wenn Sie ihn brauchen, wenden Sie sich bitte an die Verwaltung.", actions: [.back], status: 403)
    }

    public static func notFound() -> ServerProblem {
        ServerProblem(kind: .notFound, title: "Nicht gefunden",
                      text: "Dieser Inhalt ist nicht mehr vorhanden. Vielleicht wurde er gelöscht oder verschoben.",
                      hint: "Über „Zurück“ geht es zur Übersicht.", actions: [.back], status: 404)
    }

    /// Zustand zu einem Fehler; `nil` für Fehler, die zum Formular gehören (Eingaben ungültig, Konflikt, Zertifikat) und als
    /// Meldung an Ort und Stelle erscheinen. `requestId` und `timedOut` liefert ``RecentServerFailure`` (der Client merkt sie
    /// sich beim Fehler), `deviceOnline` = false: ohne Netz statt „Server nicht erreichbar“.
    public static func of(_ error: APIError, requestId: String? = nil, timedOut: Bool = false, deviceOnline: Bool = true) -> ServerProblem? {
        switch error {
        case .certificateInvalid:
            return nil
        case .offline:
            if timedOut { return timeout() }
            return deviceOnline ? unreachable() : offline()
        case .invalidResponse:
            return serverError(status: 0, requestId: requestId)
        case let .server(status, code, message):
            switch status {
            case 503 where code == "MAINTENANCE": return maintenance(message)
            case 502, 503, 504: return unreachable()
            case 500...: return serverError(status: status, requestId: requestId)
            case 401: return sessionExpired()
            case 403 where code != "PASSWORD_CHANGE_REQUIRED": return forbidden()
            case 404, 410: return notFound()
            default: return nil
            }
        }
    }

    /// Wie ``of(_:requestId:timedOut:deviceOnline:)`` mit Fehlernummer und Zeitüberschreitung des letzten Fehlers.
    public static func of(_ error: APIError, recent: RecentServerFailure, deviceOnline: Bool = true) -> ServerProblem? {
        let last = recent.last
        return of(error, requestId: last?.requestId, timedOut: last?.timedOut ?? false, deviceOnline: deviceOnline)
    }
}

/// Merkt sich Fehlernummer (`traceId` bzw. Kopfzeile `X-Request-Id`) und Zeitüberschreitung des letzten fehlgeschlagenen
/// API-Aufrufs, ohne ``APIError`` zu erweitern (der Fehler bleibt vergleichbar und überall gleich behandelt).
public final class RecentServerFailure: @unchecked Sendable {
    public struct Entry: Equatable, Sendable {
        public let requestId: String?
        public let timedOut: Bool
        public let at: Date
    }

    public static let shared = RecentServerFailure()

    private let lock = NSLock()
    private var entry: Entry?

    public init() {}

    /// Letzter Fehler der vergangenen Minute (ältere gehören nicht mehr zur angezeigten Störung).
    public var last: Entry? {
        lock.lock()
        defer { lock.unlock() }
        guard let entry, Date().timeIntervalSince(entry.at) < 60 else { return nil }
        return entry
    }

    public func record(requestId: String?, timedOut: Bool) {
        lock.lock()
        entry = Entry(requestId: requestId, timedOut: timedOut, at: Date())
        lock.unlock()
    }
}
