package de.estrichone.core

import java.time.Instant

/** Art eines Zustands, in dem der Server die gewünschten Daten gerade nicht liefert. */
enum class ServerProblemKind {
    /** Gerät ohne Netz. */
    Offline,

    /** Server nicht erreichbar (502/504, Neustart, falsche Adresse). */
    Unreachable,

    /** Keine Antwort in der Zeitgrenze. */
    Timeout,

    /** Wartung (503 `MAINTENANCE`), auch geplante Wartung des Servers. */
    Maintenance,

    /** Update wird eingespielt (Update-Ablauf). */
    Update,

    /** Fehler auf dem Server (5xx) mit Fehlernummer. */
    ServerError,

    /** Anmeldung abgelaufen (401). */
    SessionExpired,

    /** Keine Berechtigung (403). */
    Forbidden,

    /** Inhalt nicht (mehr) vorhanden (404/410), z. B. gelöschte Bauakte. */
    NotFound,
}

/** Mögliche Aktion des Zustands (Schaltflächen der Ansicht). */
enum class ServerProblemAction { Retry, SignIn, Back, CopyDetails }

/**
 * Ein ruhiger, einheitlicher Zustand für „der Server liefert gerade nicht“ (Vollbild oder Leiste), gleich in Web, iOS und
 * Android: was passiert ist, was man tun kann, dass es automatisch weitergeht, ob Daten auf dem Gerät nutzbar bleiben.
 * Keine technischen Einzelheiten; bei Serverfehlern nur die Fehlernummer zum Kopieren (gleich dem Eintrag im Server-Log).
 */
data class ServerProblem(
    val kind: ServerProblemKind,
    val title: String,
    val text: String,
    val hint: String,
    val actions: List<ServerProblemAction>,
    val requestId: String? = null,
    val status: Int? = null,
) {
    /** Erneut versuchen sinnvoll (automatisch und per Schaltfläche). */
    val retryable: Boolean get() = ServerProblemAction.Retry in actions

    /** Vorübergehend: Gespeichertes auf dem Gerät bleibt nutzbar, Eingaben warten in der Outbox. */
    val keepsLocalDataUsable: Boolean
        get() = kind in setOf(ServerProblemKind.Offline, ServerProblemKind.Unreachable, ServerProblemKind.Timeout,
            ServerProblemKind.Maintenance, ServerProblemKind.Update, ServerProblemKind.ServerError)

    /** Kurze Fehlernummer: bei W3C-Kennungen (00-<trace>-<span>-01) der Trace-Teil, sonst die Kennung. */
    val shortRequestId: String? get() = shortId(requestId)

    /** Text für „Details kopieren“: Zeitpunkt, Status, Fehlernummer, Bildschirm; keine Inhalte. */
    fun details(screen: String, now: Instant = Instant.now()): String = listOf(
        "EstrichONE Fehlerbericht (Android)",
        "Zeitpunkt: $now",
        "Status: ${status ?: "keine Antwort"}",
        "Fehlernummer: ${shortRequestId ?: "nicht vorhanden"}",
        "Bildschirm: $screen",
        "Meldung: $title",
    ).joinToString("\n")

    companion object {
        private const val AUTO = "Die App versucht es automatisch erneut."
        private const val LOCAL = "Was auf dem Gerät gespeichert ist, bleibt nutzbar; Eingaben werden später übertragen."

        fun shortId(id: String?): String? {
            if (id.isNullOrBlank()) return null
            val w3c = Regex("^[0-9a-f]{2}-([0-9a-f]{32})-[0-9a-f]{16}-[0-9a-f]{2}$", RegexOption.IGNORE_CASE).find(id)
            return w3c?.groupValues?.get(1) ?: id
        }

        fun offline() = ServerProblem(ServerProblemKind.Offline, "Keine Internetverbindung",
            "Dieses Gerät ist gerade offline.", "$LOCAL $AUTO", listOf(ServerProblemAction.Retry))

        fun unreachable() = ServerProblem(ServerProblemKind.Unreachable, "Server nicht erreichbar",
            "EstrichONE antwortet im Moment nicht, zum Beispiel wegen eines Neustarts.", "$LOCAL $AUTO", listOf(ServerProblemAction.Retry))

        fun timeout() = ServerProblem(ServerProblemKind.Timeout, "Zeitüberschreitung",
            "Der Server hat nicht rechtzeitig geantwortet. Das liegt meist an einer langsamen Verbindung.", "$LOCAL $AUTO",
            listOf(ServerProblemAction.Retry))

        fun maintenance(message: String?) = ServerProblem(ServerProblemKind.Maintenance, "Wartungsarbeiten",
            message?.takeIf { it.isNotBlank() } ?: "EstrichONE wird gerade gewartet.", "$LOCAL Danach geht es automatisch weiter.",
            listOf(ServerProblemAction.Retry), status = 503)

        fun update(targetVersion: String?) = ServerProblem(ServerProblemKind.Update, "Update wird eingespielt",
            "EstrichONE wird ${targetVersion?.let { "auf Version $it " } ?: ""}aktualisiert. Bitte einen Moment Geduld.",
            "$LOCAL Danach ist eine neue Anmeldung nötig.", listOf(ServerProblemAction.Retry), status = 503)

        fun serverError(status: Int, requestId: String?) = ServerProblem(ServerProblemKind.ServerError, "Fehler auf dem Server",
            "Der Server konnte die Anfrage gerade nicht bearbeiten. Bitte gleich noch einmal versuchen.",
            "Bleibt der Fehler, bitte die Fehlernummer an die Administration geben.",
            listOfNotNull(ServerProblemAction.Retry, if (requestId != null) ServerProblemAction.CopyDetails else null), requestId, status)

        /** Der Abgleich scheitert am Server selbst (nicht nur eine einzelne Funktion): Störungsseite der App. */
        fun systemFailure(error: ApiException): ServerProblem? = when {
            error.isOffline || error.status < 500 || error.code == "MAINTENANCE" -> null
            error.status == 502 || error.status == 503 || error.status == 504 -> unreachable()
            else -> ServerProblem(ServerProblemKind.ServerError, "Technische Störung",
                "EstrichONE kann im Moment nicht auf die Daten zugreifen.",
                "$LOCAL $AUTO Bleibt die Störung länger bestehen, informieren Sie bitte die Administration.",
                listOfNotNull(ServerProblemAction.Retry, if (error.requestId != null) ServerProblemAction.CopyDetails else null),
                error.requestId, error.status)
        }

        /** Die Störungsseite öffnet sich einmal von selbst, sobald zwei Abgleiche hintereinander am Server scheitern (wie iOS). */
        fun opensPage(failures: Int): Boolean = failures == 2

        fun sessionExpired() = ServerProblem(ServerProblemKind.SessionExpired, "Anmeldung abgelaufen",
            "Bitte erneut anmelden. Danach geht es an dieser Stelle weiter.", "Gespeichertes bleibt auf dem Gerät.",
            listOf(ServerProblemAction.SignIn), status = 401)

        fun forbidden() = ServerProblem(ServerProblemKind.Forbidden, "Keine Berechtigung",
            "Für diesen Inhalt fehlt Ihnen die Berechtigung.", "Wenn Sie ihn brauchen, wenden Sie sich bitte an die Verwaltung.",
            listOf(ServerProblemAction.Back), status = 403)

        fun notFound() = ServerProblem(ServerProblemKind.NotFound, "Nicht gefunden",
            "Dieser Inhalt ist nicht mehr vorhanden. Vielleicht wurde er gelöscht oder verschoben.", "Über „Zurück“ geht es zur Übersicht.",
            listOf(ServerProblemAction.Back), status = 404)

        /**
         * Zustand zu einem Fehler; `null` für Fehler, die zum Formular gehören (Eingaben ungültig, Konflikt) und als Meldung
         * an Ort und Stelle erscheinen. [deviceOnline] = false: ohne Netz statt „Server nicht erreichbar“.
         */
        fun of(error: ApiException, deviceOnline: Boolean = true): ServerProblem? = when {
            error.isTimeout -> timeout()
            error.isOffline && error.code == Feedback.CERTIFICATE_CODE -> null
            error.isOffline -> if (deviceOnline) unreachable() else offline()
            error.status == 503 && error.code == "MAINTENANCE" -> maintenance(error.message)
            error.status == 502 || error.status == 504 || error.status == 503 -> unreachable()
            error.status >= 500 -> serverError(error.status, error.requestId)
            error.status == 401 -> sessionExpired()
            error.status == 403 && error.code != "PASSWORD_CHANGE_REQUIRED" -> forbidden()
            error.status == 404 || error.status == 410 -> notFound()
            else -> null
        }

        fun of(error: Throwable, deviceOnline: Boolean = true): ServerProblem? =
            (error as? ApiException)?.let { of(it, deviceOnline) }
    }
}
