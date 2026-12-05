package de.estrichone.core

/**
 * Dateien ausgelagerter Akten (Aktenarchiv): Kennzeichen, Ladeanzeige und Meldungen beim Öffnen. Vorschaubilder liegen
 * weiter auf dem Server und erscheinen wie gewohnt; das Original holt der Server beim Öffnen vom Archivserver.
 * Archivierte Dateien werden nicht automatisch für unterwegs geladen ([OfflinePack.wanted]), die Person kann sie aber
 * einzeln „Offline verfügbar machen“.
 */
object ArchivedFiles {
    const val UNAVAILABLE_CODE = "ARCHIVE_UNAVAILABLE"
    const val NOT_FOUND_CODE = "ARCHIVE_NOT_FOUND"

    /** Bedienungshilfe und Kennzeichen an Kacheln und Zeilen. */
    const val BADGE_LABEL = "Im Archiv"

    /** Ladeanzeige beim Öffnen einer archivierten Datei. */
    const val LOADING_TEXT = "Wird aus dem Archiv geladen …"
    const val MAKE_AVAILABLE_OFFLINE = "Offline verfügbar machen"
    const val REMOVE_OFFLINE = "Nicht mehr offline bereithalten"
    const val MADE_AVAILABLE_OFFLINE = "Die Datei ist jetzt auch ohne Netz auf diesem Gerät verfügbar."
    const val UNREACHABLE =
        "Die Datei liegt im Archiv. Der Archivserver ist gerade nicht erreichbar. Es gehen keine Daten verloren. Bitte versuchen Sie es später erneut."

    /** Ladeanzeige für eine Datei: bei archivierten der Hinweis auf das Archiv, sonst [fallback]. */
    fun loadingText(file: FileItem, fallback: String = "Wird geladen …"): String = if (file.isArchived) LOADING_TEXT else fallback

    /** Zusatz für Zeilen und Bedienungshilfe. */
    fun detail(file: FileItem, keptOffline: Boolean = false): String? = when {
        !file.isArchived -> null
        keptOffline -> "Im Archiv, offline verfügbar"
        else -> "Im Archiv, wird beim Öffnen geladen"
    }

    /** Meldung im Banner, wenn das Öffnen (oder „Offline verfügbar machen“) einer Datei fehlschlägt. */
    fun feedback(e: ApiException, file: FileItem): Feedback = when {
        e.code == UNAVAILABLE_CODE -> Feedback.of(e)
        e.code == NOT_FOUND_CODE -> Feedback.error(e.message ?: "Die Datei wurde im Archiv nicht gefunden. Bitte wenden Sie sich an die Verwaltung.")
        e.code == "OFFLOAD_UNAVAILABLE" -> Feedback(FeedbackKind.Warning,
            e.message ?: "Die Datei liegt auf dem Speicherserver, der gerade nicht erreichbar ist. Bitte versuchen Sie es später erneut.", retryable = true)
        e.isOffline && file.isArchived -> Feedback.error("Die Datei liegt im Archiv und ist nicht auf diesem Gerät. " +
            "Zum Öffnen wird eine Verbindung zum Server gebraucht. Bitte Netzverbindung prüfen und erneut versuchen.", retryable = true)
        else -> Feedback.of(e).let { it.copy(text = "Die Datei konnte nicht geladen werden. ${it.text}") }
    }
}
