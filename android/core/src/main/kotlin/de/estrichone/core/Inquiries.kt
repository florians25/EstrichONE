package de.estrichone.core

import kotlinx.serialization.Serializable

/** Anfrage aus Webformular, Telefon oder E-Mail (`GET calls?kind=inquiry`). */
@Serializable
data class Inquiry(
    val id: String,
    val number: String? = null,
    val source: String = "other",
    val callerName: String? = null,
    val callerPhone: String? = null,
    val callerEmail: String? = null,
    val company: String? = null,
    val subject: String? = null,
    val notes: String? = null,
    val inquiryStatus: String = "open",
    val areaSquareMeters: Double? = null,
    val screedType: String? = null,
    val desiredStart: String? = null,
    val siteStreet: String? = null,
    val sitePostalCode: String? = null,
    val siteCity: String? = null,
    val convertedBauakteId: String? = null,
    val convertedBauakteNumber: String? = null,
    val handledByName: String? = null,
    val calledAt: String,
    val formName: String? = null,
    /** Kunde hat zuletzt geschrieben und wartet auf Antwort. */
    val awaitingReply: Boolean = false,
    /** Schon zugeordneter Kunde. */
    val customerId: String? = null,
) {
    val title: String get() = company?.takeIf { it.isNotBlank() } ?: callerName?.takeIf { it.isNotBlank() } ?: "Ohne Namen"
    val isOpen: Boolean get() = inquiryStatus == "open" || inquiryStatus == "inProgress"

    /** Straße in der ersten, Postleitzahl und Ort in der zweiten Zeile. */
    val address: String? get() = listOfNotNull(siteStreet?.trim()?.ifEmpty { null },
        listOfNotNull(sitePostalCode, siteCity).joinToString(" ").trim().ifEmpty { null }).joinToString("\n").ifEmpty { null }

    /** Zweite Zeile der Liste: Betreff, Ort und Fläche. */
    val summary: String get() = listOfNotNull(subject?.trim()?.ifEmpty { null }, siteCity?.trim()?.ifEmpty { null }, area).joinToString(", ")

    /** Was der Kunde möchte: „Estrich Garage, 38,5 m², 84028 Landshut“. */
    val wish: String get() = listOfNotNull(subject?.trim()?.ifEmpty { null } ?: screedType?.trim()?.ifEmpty { null }, area,
        listOfNotNull(sitePostalCode, siteCity).joinToString(" ").trim().ifEmpty { null }).joinToString(", ")

    val area: String? get() = areaSquareMeters?.let {
        java.text.DecimalFormat("#,##0.##", java.text.DecimalFormatSymbols(java.util.Locale.GERMANY)).format(it) + " m²"
    }

    companion object {
        const val PERMISSION_READ = "contacts.read"
        const val PERMISSION_EDIT = "contacts.edit"
        const val PERMISSION_CONVERT = "bauakten.create"

        fun visible(modules: AppModules, permissions: Set<String>): Boolean = modules.isOn(AppModules.CALLS) && PERMISSION_READ in permissions

        fun statusLabel(status: String): String = when (status) {
            "open" -> "Offen"
            "inProgress" -> "In Bearbeitung"
            "converted" -> "Bauakte erstellt"
            "cancelled" -> "Abgebrochen"
            else -> status
        }

        fun sourceLabel(source: String, formName: String? = null): String = when (source) {
            "website" -> formName?.let { "Webformular $it" } ?: "Webformular"
            "phone" -> "Telefon"
            "email" -> "E-Mail"
            "personal" -> "Persönlich"
            else -> "Sonstiges"
        }

        /** Wartende Kunden zuerst, dann die neuesten; Suche in Name, Betreff, Ort und Nummer. */
        fun sorted(items: List<Inquiry>, search: String = ""): List<Inquiry> {
            val text = search.trim().lowercase()
            return items.filter { i -> text.isEmpty() || listOfNotNull(i.number, i.callerName, i.company, i.subject, i.siteCity).any { text in it.lowercase() } }
                .sortedWith(compareBy<Inquiry> { !it.awaitingReply }.thenByDescending { ApiDate.parse(it.calledAt) })
        }
    }
}

@Serializable
data class InquiryAnswer(val label: String, val value: String)

@Serializable
data class InquiryFile(val id: String, val name: String, val contentType: String = "application/octet-stream", val sizeBytes: Long = 0)

/** Verlauf: Eingang, Status, Notiz, Nachricht an den Kunden, Antwort des Kunden, E-Mail. */
@Serializable
data class InquiryEntry(val id: String, val kind: String, val text: String? = null, val status: String? = null, val userName: String? = null, val at: String) {
    val isFromCustomer: Boolean get() = kind == "customerMessage"
    val isNote: Boolean get() = kind == "note"
    val isMessage: Boolean get() = isFromCustomer || isNote || kind == "messageToCustomer"

    /** Zeile für Ereignisse ohne Sprechblase. */
    val eventText: String get() = when (kind) {
        "received" -> "Anfrage eingegangen"
        "statusChanged" -> "Status: ${Inquiry.statusLabel(status ?: "")}"
        "assigned" -> text?.let { "Zuständig: $it" } ?: "Zuständigkeit geändert"
        "converted" -> "Bauakte erstellt" + (text?.let { ", $it" } ?: "")
        else -> text ?: ""
    }
}

@Serializable
data class InquiryDetail(
    val inquiry: Inquiry,
    val answers: List<InquiryAnswer> = emptyList(),
    val entries: List<InquiryEntry> = emptyList(),
    val files: List<InquiryFile> = emptyList(),
    val statusUrl: String? = null,
    val canMail: Boolean = false,
    /** `on`: Bei einem neuen Stand bekommt der Kunde eine E-Mail. */
    val updateMails: String = "none",
) {
    /** Verlauf vom ältesten zum neuesten Eintrag. */
    val history: List<InquiryEntry> get() = entries.sortedBy { ApiDate.parse(it.at) }
    /** Eine Nachricht erreicht den Kunden per E-Mail oder im Kundenportal; sonst sind nur Notizen möglich. */
    val canReply: Boolean get() = canMail || statusUrl != null
    val notifiesCustomer: Boolean get() = updateMails == "on"

    /** Wohin eine Antwort geht, für die Zeile unter dem Eingabefeld. */
    val replyHint: String get() = when {
        canMail && statusUrl != null -> "Der Kunde bekommt eine E-Mail und sieht die Nachricht im Kundenportal."
        canMail -> "Der Kunde bekommt eine E-Mail."
        statusUrl != null -> "Der Kunde sieht die Nachricht nur im Kundenportal, eine E-Mail ist nicht möglich."
        else -> "Antworten ist nicht möglich: Es fehlt die E-Mail-Adresse des Kunden oder das E-Mail-Konto des Betriebs."
    }
}

/** Anfrage zur Bauakte machen (`POST calls/{id}/convert`); ohne [customerId] legt der Server den Anfragenden als neuen Kunden an. */
@Serializable
data class InquiryConversion(
    val title: String, val customerId: String? = null, val createCustomer: Boolean = true,
    val siteStreet: String = "", val sitePostalCode: String = "", val siteCity: String = "",
    val callerName: String = "", val phone: String = "", val email: String = "",
    /** `planned` (beauftragt) oder `inquiry` (noch kein Auftrag). */
    val status: String = "planned", val copyFiles: Boolean = true, val notifyCustomer: Boolean = false,
) {
    companion object {
        fun of(detail: InquiryDetail): InquiryConversion {
            val item = detail.inquiry
            val company = item.company?.trim().orEmpty()
            val suggested = SiteTitle.suggest(company.ifEmpty { item.callerName?.trim().orEmpty() }, company.isNotEmpty(), item.siteStreet, item.siteCity)
            return InquiryConversion(suggested.ifEmpty { item.subject?.trim().orEmpty() }, item.customerId, item.customerId == null,
                item.siteStreet?.trim().orEmpty(), item.sitePostalCode?.trim().orEmpty(), item.siteCity?.trim().orEmpty(),
                item.callerName?.trim().orEmpty(), item.callerPhone?.trim().orEmpty(), item.callerEmail?.trim().orEmpty(), notifyCustomer = detail.notifiesCustomer)
        }
    }
}

@Serializable
data class InquiryConversionResult(val bauakteId: String, val bauakteNumber: String? = null, val filesFailed: Int? = null)

@Serializable
private data class InquiryMessageBody(val text: String, val byMail: Boolean)

@Serializable
private data class InquiryNoteBody(val text: String)

@Serializable
private data class InquiryStatusBody(val status: String, val notifyCustomer: Boolean)

suspend fun EstrichOneApi.inquiries(openOnly: Boolean): List<Inquiry> =
    send("GET", "calls", null, query = mapOf("kind" to "inquiry", "open" to if (openOnly) "true" else null, "limit" to "500"))

suspend fun EstrichOneApi.inquiry(id: String): InquiryDetail = send("GET", "inquiries/$id", null)

/** Nachricht an den Kunden: Kundenportal und, wenn möglich, E-Mail. */
suspend fun EstrichOneApi.answerInquiry(id: String, text: String, byMail: Boolean): InquiryDetail =
    send("POST", "inquiries/$id/messages", InquiryMessageBody(text.trim(), byMail))

suspend fun EstrichOneApi.addInquiryNote(id: String, text: String): InquiryDetail = send("POST", "inquiries/$id/notes", InquiryNoteBody(text.trim()))

suspend fun EstrichOneApi.setInquiryStatus(id: String, status: String, notifyCustomer: Boolean): Inquiry =
    send("POST", "calls/$id/status", InquiryStatusBody(status, notifyCustomer))

suspend fun EstrichOneApi.convertInquiry(id: String, input: InquiryConversion): InquiryConversionResult = send("POST", "calls/$id/convert", input)
