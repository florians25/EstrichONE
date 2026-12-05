import Foundation

/// Dateien ausgelagerter Akten (Aktenarchiv): Kennzeichen, Ladeanzeige und Meldungen beim Öffnen.
/// Vorschaubilder liegen weiter auf dem Server und erscheinen wie gewohnt; das Original holt der Server beim Öffnen
/// vom Archivserver. Archivierte Dateien werden nicht automatisch für unterwegs geladen (`OfflinePlan.wanted`),
/// die Person kann sie aber einzeln „Offline verfügbar machen“.
public enum ArchivedFiles {
    /// Bedienungshilfe und Kennzeichen an Kacheln und Zeilen.
    public static let badgeLabel = "Im Archiv"
    /// Ladeanzeige beim Öffnen einer archivierten Datei.
    public static let loadingText = "Wird aus dem Archiv geladen …"
    /// Aktion im Kontextmenü.
    public static let makeAvailableOffline = "Offline verfügbar machen"
    public static let removeOffline = "Nicht mehr offline bereithalten"
    /// Rückmeldung, wenn die Datei auf dem Gerät liegt.
    public static let madeAvailableOffline = "Die Datei ist jetzt auch ohne Netz auf diesem Gerät verfügbar."

    /// Ladeanzeige für eine Datei: bei archivierten der Hinweis auf das Archiv, sonst der allgemeine Text.
    public static func loadingMessage(for file: FileItem, fallback: String = "Wird geladen …") -> String {
        file.isArchived ? loadingText : fallback
    }

    /// Kurzer Zusatz für Zeilen und Bedienungshilfe („Im Archiv, wird beim Öffnen geladen“).
    public static func detail(for file: FileItem) -> String? {
        file.isArchived ? "Im Archiv, wird beim Öffnen geladen" : nil
    }

    /// Meldung im Banner, wenn das Öffnen (oder „Offline verfügbar machen“) einer Datei fehlschlägt.
    /// Archivserver nicht erreichbar: Warnung mit „Erneut versuchen“, nichts ist verloren.
    public static func feedback(for error: APIError, file: FileItem) -> Feedback {
        switch error.code {
        case "ARCHIVE_UNAVAILABLE":
            return Feedback.of(error)
        case "ARCHIVE_NOT_FOUND":
            return Feedback(kind: .error, text: error.serverMessage ?? "Die Datei wurde im Archiv nicht gefunden. Bitte wenden Sie sich an die Verwaltung.")
        case "OFFLOAD_UNAVAILABLE":
            return Feedback(kind: .warning, text: error.serverMessage
                ?? "Die Datei liegt auf dem Speicherserver, der gerade nicht erreichbar ist. Bitte versuchen Sie es später erneut.", retryable: true)
        default:
            break
        }
        if case .offline = error, file.isArchived {
            return Feedback(kind: .error, text: "Die Datei liegt im Archiv und ist nicht auf diesem Gerät. "
                + "Zum Öffnen wird eine Verbindung zum Server gebraucht. Bitte Netzverbindung prüfen und erneut versuchen.", retryable: true)
        }
        let base = Feedback.of(error)
        return Feedback(kind: base.kind, text: "Die Datei konnte nicht geladen werden. \(base.text)", retryable: base.retryable)
    }

    static let unreachable =
        "Die Datei liegt im Archiv. Der Archivserver ist gerade nicht erreichbar. Es gehen keine Daten verloren. Bitte versuchen Sie es später erneut."
}
