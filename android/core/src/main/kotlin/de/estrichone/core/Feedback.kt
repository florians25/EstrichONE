package de.estrichone.core

/** Art einer Rückmeldung im Banner oben. */
enum class FeedbackKind { Error, Warning, Success, Info }

/**
 * Rückmeldung an die Person (Banner oben unter der Navigationsleiste): Art, Text und ob „Erneut versuchen“ sinnvoll ist.
 * Fehler und Warnungen bleiben stehen, bis sie geschlossen oder durch die nächste Aktion ersetzt werden; Erfolg und
 * Hinweise blenden nach wenigen Sekunden aus.
 */
data class Feedback(val kind: FeedbackKind, val text: String, val retryable: Boolean = false) {
    /** Ansage für TalkBack: Art der Meldung vorweg. */
    val announcement: String
        get() = when (kind) {
            FeedbackKind.Error -> "Fehler: $text"
            FeedbackKind.Warning -> "Warnung: $text"
            else -> text
        }

    companion object {
        const val CERTIFICATE_CODE = "CERTIFICATE"

        fun autoDismissMillis(kind: FeedbackKind): Long? = when (kind) {
            FeedbackKind.Success, FeedbackKind.Info -> 4_000L
            FeedbackKind.Error, FeedbackKind.Warning -> null
        }

        fun error(text: String, retryable: Boolean = false) = Feedback(FeedbackKind.Error, text, retryable)

        /** Fehler einer Anfrage (Anmeldung, Speichern, Abgleich): falsches Passwort, gesperrt, offline, Zertifikat. */
        fun of(e: ApiException): Feedback = when {
            e.code == "LOGIN_LOCKED" -> error("Zu viele Fehlversuche. Die Anmeldung ist vorübergehend gesperrt. Bitte später erneut versuchen " +
                "oder die Administration bitten, das Konto zu entsperren.")
            e.code == "INVALID_CREDENTIALS" -> error(e.message ?: "Anmeldename oder Passwort ist nicht korrekt.")
            e.code == CERTIFICATE_CODE -> error(e.message ?: "Das Sicherheitszertifikat des Servers ist ungültig.")
            e.isOffline -> error("Server nicht erreichbar. Bitte Netzverbindung prüfen und erneut versuchen.", retryable = true)
            // Archivserver vorübergehend weg: nichts ist verloren, später erneut versuchen.
            e.code == ArchivedFiles.UNAVAILABLE_CODE -> Feedback(FeedbackKind.Warning, e.message ?: ArchivedFiles.UNREACHABLE, retryable = true)
            e.status >= 500 && !e.isMaintenance -> error(e.message ?: "Der Server ist gestört.", retryable = true)
            else -> error(e.message ?: "Die Anfrage wurde abgelehnt.")
        }
    }
}
