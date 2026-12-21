package de.estrichone.core

import kotlinx.serialization.Serializable

/**
 * „Per E-Mail senden“ in den Apps: Protokoll oder Dokument der Bauakte an Kunde und Beteiligte senden. Empfänger, Vorlagen
 * und Anhänge liefert der Server (gleicher Endpunkt wie die Weboberfläche); gesendet wird über das eingerichtete Firmenkonto
 * mit Signatur, die E-Mail erscheint im Verlauf der Bauakte. Nur online.
 */
@Serializable
data class CustomerMailRecipientOption(val name: String = "", val address: String, val source: String = "", val preselected: Boolean = false) {
    val id: String get() = address.lowercase()
}

/** Anhang aus der Bauakte: gespeichertes Dokument (`file:{id}`) oder Bericht, der beim Senden erzeugt wird (`report:…`). */
@Serializable
data class CustomerMailAttachmentOption(val key: String, val name: String, val group: String = "", val sizeBytes: Long? = null)

/** Vorlage mit eingesetzten Angaben der Bauakte; `{{dokumente}}` ersetzt der Server beim Senden durch die Anhänge. */
@Serializable
data class CustomerMailTemplate(val key: String, val name: String, val subject: String = "", val body: String = "")

/**
 * Auswahl „Senden als“. [name] ist der Anzeigename im Absender (immer der Betrieb), [replyTo] die Adresse für Antworten.
 * [kind]: `account` (Postfach des Kontos), `list` (Firmenadresse) oder `own` (eigene Adresse).
 */
@Serializable
data class MailSenderOption(
    val address: String,
    val name: String = "",
    val kind: String = "account",
    val sendAs: Boolean = false,
    val replyTo: String = "",
    val isDefault: Boolean = false,
) {
    val label: String get() = if (name.isBlank()) address else "$name <$address>"
}

@Serializable
data class CustomerMailCompose(
    val configured: Boolean = false,
    val transport: String? = null,
    val senderAddress: String? = null,
    /** Erklärt, was fehlt, wenn nicht eingerichtet. */
    val hint: String? = null,
    val recipients: List<CustomerMailRecipientOption> = emptyList(),
    val attachments: List<CustomerMailAttachmentOption> = emptyList(),
    val templates: List<CustomerMailTemplate> = emptyList(),
    val defaultTemplateKey: String = "customer.message",
    /** Adresse des angemeldeten Benutzers für „Kopie an mich“. */
    val userEmail: String? = null,
    /** Erlaubte Absender („Senden als“); nur diese nimmt der Server an. */
    val senders: List<MailSenderOption> = emptyList(),
    val defaultSender: String? = null,
)

@Serializable
data class CustomerMailAddress(val address: String, val name: String? = null)

@Serializable
data class CustomerMailSendRequest(
    val to: List<CustomerMailAddress>,
    val subject: String,
    val body: String,
    val attachments: List<String>,
    val templateKey: String?,
    val copyToMe: Boolean,
    val replyToMe: Boolean = false,
    /** „Senden als“; leer = Standard-Absender. */
    val senderAddress: String? = null,
)

@Serializable
data class CustomerMailSendResponse(val outcome: String = "", val mailId: String? = null, val message: String? = null)

/** Entwurf im Blatt „Per E-Mail senden“: Vorauswahl, Vorlage und Prüfung, ohne Oberfläche (wie `CustomerMailDraft` auf iOS). */
data class CustomerMailDraft(
    val selected: Set<String>,
    val extra: String = "",
    val templateKey: String,
    val subject: String,
    val body: String,
    val attachments: Set<String>,
    val copyToMe: Boolean = false,
    /** Gewählter Absender („Senden als“); leer = Standard-Absender. */
    val senderAddress: String? = null,
) {
    /** Gewählter Absender aus der Liste des Servers (für die Anzeige „Antworten an“). */
    fun sender(compose: CustomerMailCompose): MailSenderOption? =
        compose.senders.firstOrNull { it.address == senderAddress } ?: compose.senders.firstOrNull { it.isDefault } ?: compose.senders.firstOrNull()

    fun apply(template: CustomerMailTemplate) = copy(templateKey = template.key, subject = template.subject, body = template.body)

    /** Gewählte Vorschläge und weitere Adressen, ohne Doppelte. */
    fun recipients(options: List<CustomerMailRecipientOption>): List<CustomerMailAddress> {
        val seen = mutableSetOf<String>()
        val result = mutableListOf<CustomerMailAddress>()
        options.filter { it.id in selected && seen.add(it.id) }.forEach { result += CustomerMailAddress(it.address, it.name.ifBlank { null }) }
        parse(extra).filter { seen.add(it.lowercase()) }.forEach { result += CustomerMailAddress(it) }
        return result
    }

    /** Grund, warum noch nicht gesendet werden kann; `null` = bereit. */
    fun problem(options: List<CustomerMailRecipientOption>): String? {
        parse(extra).firstOrNull { !isValidAddress(it) }?.let { return "„$it“ ist keine gültige E-Mail-Adresse." }
        val count = recipients(options).size
        return when {
            count == 0 -> "Bitte mindestens einen Empfänger wählen."
            count > MAX_RECIPIENTS -> "Höchstens $MAX_RECIPIENTS Empfänger je E-Mail."
            subject.isBlank() -> "Bitte einen Betreff eingeben."
            body.isBlank() -> "Bitte einen Text eingeben."
            else -> null
        }
    }

    fun request(options: List<CustomerMailRecipientOption>, order: List<CustomerMailAttachmentOption>) = CustomerMailSendRequest(
        to = recipients(options),
        subject = subject.replace('\r', ' ').replace('\n', ' ').trim(),
        body = body,
        attachments = order.map { it.key }.filter { it in attachments },
        templateKey = templateKey.ifBlank { null },
        copyToMe = copyToMe,
        senderAddress = senderAddress?.ifBlank { null },
    )

    companion object {
        /** Recht für den Versand an Kunden (Web und Apps). */
        const val PERMISSION = "mail.send.customer"
        const val MAX_RECIPIENTS = 20
        const val OFFLINE = "Der Versand per E-Mail ist nur mit Verbindung zum Server möglich. Bitte Netzverbindung prüfen und erneut versuchen."

        fun start(compose: CustomerMailCompose, attachment: String? = null): CustomerMailDraft {
            val initial = attachment?.let { key -> compose.attachments.firstOrNull { it.key == key } }
            // Mit gewähltem Dokument passt die Vorlage „Unterlagen“ besser als die allgemeine Nachricht.
            val preferred = if (initial == null) compose.defaultTemplateKey else "customer.documents"
            val template = compose.templates.firstOrNull { it.key == preferred } ?: compose.templates.firstOrNull { it.key == compose.defaultTemplateKey }
                ?: compose.templates.firstOrNull()
            return CustomerMailDraft(
                selected = compose.recipients.filter { it.preselected }.map { it.id }.toSet(),
                templateKey = template?.key ?: "",
                subject = template?.subject ?: "",
                body = template?.body ?: "",
                attachments = setOfNotNull(initial?.key),
                senderAddress = compose.defaultSender ?: compose.senders.firstOrNull { it.isDefault }?.address,
            )
        }

        fun parse(text: String): List<String> = text.split(',', ';', ' ', '\n', '\t').map { it.trim() }.filter { it.isNotEmpty() }

        /** Einfache Prüfung; der Server prüft streng (u. a. keine Steuerzeichen, genau eine Adresse). */
        fun isValidAddress(address: String): Boolean {
            if (address.length > 254 || address.any { it.isWhitespace() || it.isISOControl() || it in "<>\",;()[]\\" }) return false
            val parts = address.split('@')
            return parts.size == 2 && parts[0].isNotEmpty() && parts[1].contains('.') && !parts[1].startsWith('.') && !parts[1].endsWith('.')
        }
    }
}

/** Empfänger, Vorlagen und Anhänge für „Per E-Mail senden“ (nur online). */
suspend fun EstrichOneApi.customerMailCompose(bauakteId: String): CustomerMailCompose = send("GET", "bauakten/$bauakteId/mail/compose", null)

/** E-Mail an Kunde bzw. Beteiligte in die Warteschlange des Servers stellen (Verlauf in der Bauakte). */
suspend fun EstrichOneApi.sendCustomerMail(bauakteId: String, request: CustomerMailSendRequest): CustomerMailSendResponse =
    send("POST", "bauakten/$bauakteId/mail", request)
