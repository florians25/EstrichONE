import Foundation

/// Rückmeldung an die Person (Banner oben in der App): Art, Text und ob „Erneut versuchen“ sinnvoll ist.
public struct Feedback: Equatable, Sendable {
    public enum Kind: Equatable, Sendable {
        case error
        case warning
        case success
        case info
    }

    public let kind: Kind
    public let text: String
    /// Die gleiche Aktion kann gleich noch einmal gelingen (keine Verbindung, Server gestört).
    public let retryable: Bool

    public init(kind: Kind, text: String, retryable: Bool = false) {
        self.kind = kind
        self.text = text
        self.retryable = retryable
    }

    /// Fehler und Warnungen bleiben stehen, bis sie geschlossen oder durch die nächste Aktion ersetzt werden;
    /// Erfolg und Hinweise blenden nach wenigen Sekunden aus.
    public static func autoDismissSeconds(for kind: Kind) -> Int? {
        switch kind {
        case .success, .info: 4
        case .error, .warning: nil
        }
    }

    /// Fehler einer Anfrage, z. B. beim Speichern oder Abgleichen.
    public static func of(_ error: APIError) -> Feedback {
        switch error {
        case .offline:
            Feedback(kind: .error, text: "Server nicht erreichbar. Bitte Netzverbindung prüfen und erneut versuchen.", retryable: true)
        case .certificateInvalid:
            Feedback(kind: .error, text: error.message)
        case .invalidResponse:
            Feedback(kind: .error, text: error.message, retryable: true)
        case let .server(_, code, _) where code == "ARCHIVE_UNAVAILABLE":
            // Archivserver vorübergehend weg: nichts ist verloren, später erneut versuchen.
            Feedback(kind: .warning, text: error.serverMessage ?? ArchivedFiles.unreachable, retryable: true)
        case let .server(status, _, _):
            Feedback(kind: .error, text: error.message, retryable: status >= 500)
        }
    }

    /// Anmeldung: falsches Passwort, gesperrtes Konto, Server nicht erreichbar, Zertifikat.
    public static func signIn(_ error: APIError) -> Feedback {
        switch error.code {
        case "LOGIN_LOCKED":
            Feedback(kind: .error, text: "Zu viele Fehlversuche. Die Anmeldung ist vorübergehend gesperrt. Bitte später erneut versuchen "
                + "oder die Administration bitten, das Konto zu entsperren.")
        case "INVALID_CREDENTIALS":
            Feedback(kind: .error, text: error.serverMessage ?? "Anmeldename oder Passwort ist nicht korrekt.")
        default:
            of(error)
        }
    }
}
