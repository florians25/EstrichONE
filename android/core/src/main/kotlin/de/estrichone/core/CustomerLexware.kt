package de.estrichone.core

import kotlinx.serialization.Serializable
import java.net.URLEncoder
import java.time.Instant

/**
 * Lexware Office am Kunden (wie die Kundenseite im Web): Verknüpfung mit dem Lexware-Kontakt, Stand des Abgleichs,
 * Abweichungen, Anlage in Lexware Office und die Belege des Kontakts. Nur mit Modul, Recht „Belege und Beträge sehen“
 * (`invoices.read`) und eingerichteter Anbindung. Ohne Verbindung zeigt die App den zuletzt geladenen Stand mit Hinweis.
 */
@Serializable
data class LexwareContactLink(
    val lexwareContactId: String, val name: String? = null, val number: String? = null, val url: String = "", val origin: String = "linked",
    val linkedAt: String? = null,
)

@Serializable
data class LexwareCreationState(val state: String = "", val error: String? = null, val at: String? = null)

/** Antwort von `GET lexware/customers/{id}`; [canEdit] = Anbindung eingerichtet und Recht „Belege zuordnen“. */
@Serializable
data class CustomerLexware(
    val contactId: String = "", val link: LexwareContactLink? = null, val canEdit: Boolean = false, val syncEnabled: Boolean = false,
    val sync: LexwareSyncState? = null, val creation: LexwareCreationState? = null,
)

/** Beleg des verknüpften Lexware-Kontakts (`GET lexware/customers/{id}/vouchers`). */
@Serializable
data class LexwareCustomerVoucher(
    val lexwareId: String, val type: String = "invoice", val number: String? = null, val voucherDate: String? = null, val dueDate: String? = null,
    val grossAmount: Double? = null, val currency: String = "EUR", val status: String = "draft", val contactName: String? = null, val url: String = "",
    val assignedBauakteId: String? = null, val assignedBauakte: String? = null,
) {
    /** Als Belegzeile (Titel, Datum und Betrag, Status). */
    val asVoucher: LexwareVoucher get() = LexwareVoucher(id = lexwareId, lexwareId = lexwareId, type = type, number = number,
        voucherDate = voucherDate, dueDate = dueDate, grossAmount = grossAmount, currency = currency, status = status, url = url)
}

@Serializable
data class CustomerLexwareVouchers(val linked: Boolean = false, val vouchers: List<LexwareCustomerVoucher> = emptyList(), val loadedAt: String? = null)

/** Antwort von `GET lexware/status` (gekürzt): Modul an, Anbindung eingerichtet. */
@Serializable
data class LexwareStatusInfo(val enabled: Boolean = false, val configured: Boolean = false, val canRead: Boolean = false, val canAssign: Boolean = false,
    val canOpen: Boolean = false)

/** Zuletzt geladener Stand für den Offline-Betrieb. */
@Serializable
data class CustomerLexwareSnapshot(val state: CustomerLexware, val vouchers: CustomerLexwareVouchers? = null, val savedAt: String)

/** Text, Farbton und erklärender Hinweis einer Statuszeile. */
data class LexwareStateText(val text: String, val tone: LexwareTone = LexwareTone.Neutral, val hint: String = "", val retry: Boolean = false)

/** Texte und Regeln der Lexware-Angaben am Kunden, gleich auf iOS und Android (Logik wie `web/webapp/util/lexware.ts`). */
object CustomerLexwarePresentation {
    const val TITLE = "Lexware Office"
    const val DEVIATIONS_HINT = "Beide Seiten haben unterschiedliche Angaben. Entscheiden Sie in der Weboberfläche unter Kunden, welche Angaben gelten."
    const val LINK_HINT = "Verknüpfen Sie den Kunden in der Weboberfläche unter Kunden mit seinem Kontakt in Lexware Office."
    const val UNLINK_QUESTION = "Der Kontakt und alle Rechnungen bleiben in Lexware Office erhalten. Neue Rechnungen lassen sich für diesen Kunden erst nach erneuter Verknüpfung erstellen."
    const val NO_VOUCHERS = "Zu diesem Kunden gibt es in Lexware Office noch keine Rechnungen oder Angebote."
    const val OFFLINE_ACTION = "Nur mit Verbindung zum Server möglich."
    const val UNAVAILABLE = "Die Angaben aus Lexware Office sind nur mit Verbindung zum Server verfügbar."

    /** Abschnitt nur mit Modul und Leserecht; ist bekannt, dass die Anbindung nicht eingerichtet ist, bleibt er ganz weg. */
    fun visible(modules: AppModules, permissions: Set<String>, configured: Boolean?): Boolean =
        Lexware.visible(modules, permissions) && configured != false

    /** Beleg-PDF nur mit dem Recht „Beleg-PDF öffnen“ (`lexware.open`). */
    fun canOpenPdf(permissions: Set<String>): Boolean = "lexware.open" in permissions

    fun cacheKey(contactId: String): String = "lexware_customer_${contactId.lowercase()}"

    const val CONFIGURED_KEY = "lexware_configured"

    fun linkText(link: LexwareContactLink?): LexwareStateText =
        if (link == null) LexwareStateText("Nicht verknüpft") else LexwareStateText("Verknüpft", LexwareTone.Success)

    fun originText(origin: String): String = when (origin) {
        "createdInLexware" -> "Aus EstrichONE in Lexware Office angelegt"
        "importedFromLexware" -> "Aus Lexware Office übernommen"
        else -> "Mit vorhandenem Kontakt verknüpft"
    }

    /** Schalter „Mit Lexware Office abgleichen“ als Stand; umgeschaltet wird unter Bearbeiten. */
    fun syncSwitch(syncEnabled: Boolean, linked: Boolean): LexwareStateText = when {
        syncEnabled -> LexwareStateText("Abgleich eingeschaltet", if (linked) LexwareTone.Success else LexwareTone.Info)
        linked -> LexwareStateText("Abgleich ausgeschaltet", LexwareTone.Warning,
            "Der Abgleich ist ausgeschaltet, die Verknüpfung besteht aber noch. Der Kontakt und seine Rechnungen liegen weiter in Lexware Office. " +
                "Lösen Sie die Verknüpfung, wenn der Kunde ganz in EstrichONE bleiben soll.")
        else -> LexwareStateText("Nur in EstrichONE", LexwareTone.Neutral,
            "Dieser Kunde bleibt nur in EstrichONE. Schalten Sie den Abgleich unter Bearbeiten ein, um ihn mit Lexware Office zu verknüpfen.")
    }

    /** Stand des Änderungsabgleichs mit Hinweis (leer ohne Verknüpfung bzw. bei ausgeschaltetem Abgleich). */
    fun change(sync: LexwareSyncState?): LexwareStateText {
        if (sync == null || sync.state == "disabled") return LexwareStateText("")
        val (text, tone) = Lexware.syncState(sync)
        val day = Lexware.date(sync.syncedAt)
        val last = if (day.isEmpty()) "Noch nicht abgeglichen" else "Letzter Abgleich: $day"
        val hint = when (sync.state) {
            "synced" -> last
            "deviations" -> "$last. Beide Seiten haben unterschiedliche Angaben. Es wurde nichts überschrieben."
            "pending" -> "$last. Der Abgleich läuft in Kürze im Hintergrund."
            "error" -> "$last. ${sync.error.orEmpty()}".trim()
            "missing" -> "Der verknüpfte Kontakt wurde in Lexware Office gelöscht. Lösen Sie die Verknüpfung und verknüpfen Sie den Kunden bei Bedarf neu."
            "archived" -> "Der verknüpfte Kontakt ist in Lexware Office archiviert. Solange er archiviert ist, wird nichts abgeglichen."
            "paused" -> "Archivierte Kunden werden nicht abgeglichen. Der Kontakt in Lexware Office bleibt unverändert."
            "off" -> "Der Änderungsabgleich ist in den Einstellungen von Lexware Office ausgeschaltet."
            else -> ""
        }
        return LexwareStateText(text, tone, hint)
    }

    /** Stand der automatischen Anlage in Lexware Office (nur ohne Verknüpfung). */
    fun creation(data: CustomerLexware): LexwareStateText {
        if (data.link != null) return LexwareStateText("")
        val creation = data.creation ?: return LexwareStateText("")
        return when (creation.state) {
            "pending" -> LexwareStateText("Anlage in Lexware Office ausstehend", LexwareTone.Info,
                "Der Kunde wird in Kürze im Hintergrund in Lexware Office angelegt, wenn es dort keinen ähnlichen Kontakt gibt.")
            "duplicates" -> LexwareStateText("Nicht automatisch angelegt: ähnlicher Kontakt in Lexware Office", LexwareTone.Warning,
                "In Lexware Office gibt es einen ähnlichen Kontakt. Prüfen Sie die Treffer in der Weboberfläche und verknüpfen Sie den Kunden oder legen Sie ihn bewusst neu an.")
            "failed" -> LexwareStateText("Anlage in Lexware Office fehlgeschlagen", LexwareTone.Danger,
                "${creation.error.orEmpty()} EstrichONE versucht es später erneut.".trim(), retry = data.canEdit)
            else -> LexwareStateText("")
        }
    }

    /** „Jetzt abgleichen“ wie im Web: verknüpft, Recht zum Zuordnen und ein Abgleich ist sinnvoll. */
    fun canRunSync(data: CustomerLexware): Boolean =
        data.canEdit && data.link != null && data.sync?.state in setOf("synced", "deviations", "pending", "error")

    /** „Verknüpfung lösen“ nur mit dem Recht zum Zuordnen. */
    fun canUnlink(data: CustomerLexware): Boolean = data.canEdit && data.link != null

    /** Hinweis „im Web verknüpfen“: nicht verknüpft, Abgleich an, keine laufende Anlage. */
    fun showsLinkHint(data: CustomerLexware): Boolean =
        data.link == null && data.syncEnabled && data.creation?.state.let { it == null || it == "manual" }

    /** Zweites Datum: bei offenen Rechnungen „fällig“, bei Angeboten „gültig bis“. */
    fun dueText(voucher: LexwareCustomerVoucher): String {
        val day = Lexware.date(voucher.dueDate)
        if (day.isEmpty() || voucher.status == "paid" || voucher.status == "paidoff" || voucher.status == "voided") return ""
        return if (voucher.type == "quotation") "gültig bis $day" else if (Lexware.isPayable(voucher.type)) "fällig $day" else ""
    }

    /** Zweite Zeile eines Belegs: Datum, Betrag, Fälligkeit und zugeordnete Bauakte. */
    fun detail(voucher: LexwareCustomerVoucher): String =
        listOf(Lexware.detail(voucher.asVoucher), dueText(voucher), voucher.assignedBauakte?.let { "Bauakte $it" } ?: "")
            .filter { it.isNotEmpty() }.joinToString(", ")

    /** Summen einer Belegliste (wie im Web): Rechnungen offen, davon überfällig, bezahlt; Angebote nach Stand. */
    fun summary(vouchers: List<LexwareCustomerVoucher>): String {
        fun of(type: String, vararg statuses: String) = vouchers.filter { it.type == type && it.status in statuses }
        fun sum(list: List<LexwareCustomerVoucher>) = list.sumOf { it.grossAmount ?: 0.0 }
        val parts = mutableListOf<String>()
        val invoices = vouchers.filter { it.type == "invoice" }
        if (invoices.isNotEmpty()) {
            val open = of("invoice", "open", "overdue")
            val overdue = of("invoice", "overdue")
            val paid = of("invoice", "paid", "paidoff")
            val drafts = of("invoice", "draft")
            val details = listOf(
                if (open.isNotEmpty()) "offen ${Lexware.euro(sum(open))}" else "",
                if (overdue.isNotEmpty()) "davon überfällig ${Lexware.euro(sum(overdue))}" else "",
                if (paid.isNotEmpty()) "bezahlt ${Lexware.euro(sum(paid))}" else "",
                if (drafts.isNotEmpty()) "${drafts.size} im Entwurf" else "",
            ).filter { it.isNotEmpty() }
            parts += "${invoices.size} ${if (invoices.size == 1) "Rechnung" else "Rechnungen"}" + if (details.isEmpty()) "" else ": ${details.joinToString(", ")}"
        }
        val quotations = vouchers.filter { it.type == "quotation" }
        if (quotations.isNotEmpty()) {
            val open = of("quotation", "open")
            val accepted = of("quotation", "accepted")
            val rejected = of("quotation", "rejected")
            val details = listOf(
                if (open.isNotEmpty()) "${open.size} offen" else "",
                if (accepted.isNotEmpty()) "angenommen ${Lexware.euro(sum(accepted))}" else "",
                if (rejected.isNotEmpty()) "${rejected.size} abgelehnt" else "",
            ).filter { it.isNotEmpty() }
            parts += "${quotations.size} ${if (quotations.size == 1) "Angebot" else "Angebote"}" + if (details.isEmpty()) "" else ": ${details.joinToString(", ")}"
        }
        val others = vouchers.size - invoices.size - quotations.size
        if (others > 0) parts += "$others ${if (others == 1) "weiterer Beleg" else "weitere Belege"}"
        return parts.joinToString(". ")
    }

    /** Hinweis ohne Verbindung mit dem Stand des Zwischenspeichers. */
    fun offlineText(savedAt: String?): String {
        val at = savedAt?.let { runCatching { Dates.dateTime(Instant.parse(it)) }.getOrNull() }
        return if (at == null) "Ohne Verbindung zum Server. Angezeigt wird der zuletzt geladene Stand."
        else "Ohne Verbindung zum Server. Angezeigt wird der Stand vom $at."
    }

    /** Pfad des Beleg-PDFs am Kunden (die Lexware-ID wird für die Adresse kodiert). */
    fun pdfPath(contactId: String, lexwareId: String): String =
        "lexware/customers/${contactId.lowercase()}/vouchers/${URLEncoder.encode(lexwareId, Charsets.UTF_8).replace("+", "%20")}/document"
}

suspend fun EstrichOneApi.lexwareStatus(): LexwareStatusInfo = send("GET", "lexware/status", null)

suspend fun EstrichOneApi.customerLexware(contactId: String): CustomerLexware = send("GET", "lexware/customers/${contactId.lowercase()}", null)

/** Belege des verknüpften Kontakts (kurzer Cache auf dem Server; [refresh] lädt neu aus Lexware Office). */
suspend fun EstrichOneApi.customerLexwareVouchers(contactId: String, refresh: Boolean = false): CustomerLexwareVouchers =
    send("GET", "lexware/customers/${contactId.lowercase()}/vouchers", null, query = if (refresh) mapOf("refresh" to "true") else emptyMap())

/** Änderungsabgleich für diesen Kunden jetzt ausführen (Recht „Belege zuordnen“). */
suspend fun EstrichOneApi.runCustomerLexwareSync(contactId: String): CustomerLexware =
    send("POST", "lexware/customers/${contactId.lowercase()}/sync/run", kotlinx.serialization.json.JsonObject(emptyMap()))

/** Automatische Anlage in Lexware Office erneut versuchen (der Server prüft vorher erneut auf Dubletten). */
suspend fun EstrichOneApi.retryCustomerLexwareCreation(contactId: String): CustomerLexware =
    send("POST", "lexware/customers/${contactId.lowercase()}/create/retry", kotlinx.serialization.json.JsonObject(emptyMap()))

/** Verknüpfung lösen; in Lexware Office wird nichts gelöscht. */
suspend fun EstrichOneApi.unlinkCustomerLexware(contactId: String) {
    send<Unit>("DELETE", "lexware/customers/${contactId.lowercase()}/link", null)
}

/** Beleg-PDF des verknüpften Kontakts (Recht „Beleg-PDF öffnen“); für Entwürfe gibt es keines. */
suspend fun EstrichOneApi.customerVoucherPdf(contactId: String, lexwareId: String): ByteArray? =
    bytes(CustomerLexwarePresentation.pdfPath(contactId, lexwareId))
