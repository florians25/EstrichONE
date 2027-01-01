package de.estrichone.core

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull
import java.time.Instant
import java.time.LocalDate

// Ansichten auf die lokalen Datensätze (Format des Änderungsfeeds), wie EstrichCore/Domain auf iOS.

/** Art der Bauakte bei der Schnellanlage (`templateKey`). */
enum class BauakteTemplate(val key: String, val title: String) {
    Standard("standard", "Standard"), NewBuild("neubau", "Neubau"), Renovation("sanierung", "Sanierung"), Commercial("gewerbe", "Gewerbe")
}

fun bauakteStatus(raw: String?): BauakteStatus = BauakteStatus.entries.firstOrNull { it.raw == raw } ?: BauakteStatus.Planned

val BauakteStatus.raw: String
    get() = when (this) {
        BauakteStatus.Inquiry -> "inquiry"
        BauakteStatus.Planned -> "planned"
        BauakteStatus.InProgress -> "inProgress"
        BauakteStatus.Drying -> "drying"
        BauakteStatus.Completed -> "completed"
        BauakteStatus.Cancelled -> "cancelled"
    }

/** Kurzform für Listen („Trocknung“ statt „Belegreif / Trocknung“). */
val BauakteStatus.shortLabel: String get() = if (this == BauakteStatus.Drying) "Trocknung" else label

/** Laufende Baustellen zuerst. */
val BauakteStatus.order: Int
    get() = when (this) {
        BauakteStatus.InProgress -> 0
        BauakteStatus.Drying -> 1
        BauakteStatus.Planned -> 2
        BauakteStatus.Inquiry -> 3
        BauakteStatus.Completed -> 4
        BauakteStatus.Cancelled -> 5
    }

private fun addressLine(street: String?, postalCode: String?, city: String?): String? {
    val place = listOfNotNull(postalCode?.takeIf { it.isNotBlank() }, city?.takeIf { it.isNotBlank() }).joinToString(" ")
    return listOfNotNull(street?.takeIf { it.isNotBlank() }, place.takeIf { it.isNotBlank() }).joinToString(", ").ifEmpty { null }
}

data class Bauakte(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val number: String? = d.str("number")
    val title: String = d.str("title") ?: ""
    val status: BauakteStatus = bauakteStatus(d.str("status"))

    /** Phase (führend); ältere Server ohne „phase“: aus dem Status abgeleitet. */
    val phase: BauaktePhase = BauaktePhase.of(d.str("phase")) ?: BauaktePhase.fromStatus(status)
    val street: String? = d.str("street")
    val postalCode: String? = d.str("postalCode")
    val city: String? = d.str("city")
    val latitude: Double? = d.num("latitude")
    val longitude: Double? = d.num("longitude")
    /** Herkunft des Standorts („manual“, „address“); ältere Server liefern das Feld nicht. */
    val locationSource: String? = d.str("locationSource")
    /** Stand der automatischen Standortermittlung aus der Baustellenadresse („pending“, „failed“, „notFound“, „disabled“). */
    val geocodeState: String = d.str("geocodeState") ?: "none"
    val description: String? = d.str("description")
    /** Fester Hinweis zur Herkunft (aus Anfrage übernommen), über den Bemerkungen, nicht änderbar; ältere Server ohne Feld. */
    val originNote: String? = d.str("originNote")?.trim()?.takeIf { it.isNotEmpty() }
    val customerId: String? = d.str("customerId")?.lowercase()
    /** Zuständige Person im Betrieb. */
    val responsibleUserId: String? = d.str("responsibleUserId")?.lowercase()
    val templateKey: String? = d.str("templateKey")
    val siteContactName: String? = d.str("siteContactName")
    val siteContactPhone: String? = d.str("siteContactPhone")
    /** „Hinweise und Zugang“ (Zufahrt, Schlüssel, Strom, Wasser, Pumpenstandort, Behinderungen), in allen Ansichten hervorgehoben. */
    val siteNotes: String? = d.str("siteNotes")
    val cancellationReason: String? = d.str("cancellationReason")
    val project: JsonObject = d.obj("project") ?: JsonObject(emptyMap())

    /** Früheres Feld „Zugang / Besonderheiten“ (`project.siteAccess`); neue Server liefern es leer. */
    val legacySiteAccess: String? get() = (project["siteAccess"] as? kotlinx.serialization.json.JsonPrimitive)?.takeIf { it.isString }?.content?.trim()?.takeIf { it.isNotEmpty() }

    /** Text des einen Blocks „Hinweise und Zugang“: bei älteren Servern Hinweise und Zugang zusammen, ohne Doppelung. */
    val siteNotesAndAccess: String? get() = FreeText.merged(siteNotes, legacySiteAccess)
    val plannedStart: LocalDate? = ApiDate.day(d.str("plannedStart"))
    val plannedEnd: LocalDate? = ApiDate.day(d.str("plannedEnd"))
    val updatedAt: Instant? = ApiDate.parse(d.str("updatedAt"))

    /** Angelegt am (Server) und von wem (Anzeigename zum Zeitpunkt der Anlage; ältere Server und Bauakten ohne Namen). */
    val createdAt: Instant? = ApiDate.parse(d.str("createdAt"))
    val createdByName: String? = d.str("createdByName")?.trim()?.takeIf { it.isNotEmpty() }

    /** Zuletzt geändert von (nur Änderungen durch Benutzer; Zeitpunkt ist [updatedAt]). */
    val updatedByName: String? = d.str("updatedByName")?.trim()?.takeIf { it.isNotEmpty() }

    /** „Angelegt am 18.12.2026 um 09:41 von A. Admin“; ohne bekannten Anlegenden ohne „von“, ohne Zeitpunkt `null`. */
    val createdText: String? get() = createdAt?.let { stampText("Angelegt", it, createdByName) }

    /** „Zuletzt geändert am 19.12.2026 um 08:12 von M. Huber“; `null`, solange seit der Anlage nichts geändert wurde. */
    val updatedText: String?
        get() {
            val at = updatedAt ?: return null
            if (createdAt != null && kotlin.math.abs(java.time.Duration.between(createdAt, at).seconds) < 60) return null
            return stampText("Zuletzt geändert", at, updatedByName)
        }

    /** „Erstbegehung nicht erforderlich“ (Sync-Felder; wer und wann setzt der Server). */
    val initialInspectionWaived: Boolean = d.bool("initialInspectionWaived") ?: false
    val initialInspectionWaivedReason: String? = d.str("initialInspectionWaivedReason")
    val initialInspectionWaivedByName: String? = d.str("initialInspectionWaivedByName")
    val initialInspectionWaivedAt: Instant? = ApiDate.parse(d.str("initialInspectionWaivedAt"))

    /**
     * Kennzeichen „Zur Abschlussprüfung“ (z. B. alle Rechnungen in Lexware Office bezahlt). Kein eigener Status; ältere
     * Server liefern die Felder nicht. Abgeschlossen wird im Büro.
     */
    val reviewRequestedAt: Instant? = ApiDate.parse(d.str("reviewRequestedAt"))
    val reviewReason: String? = d.str("reviewReason")

    /** „Keine Erstbegehung erforderlich (Max Huber, 10.11.2026, Bestandsgebäude)“; leere Angaben entfallen, `null` ohne Vermerk. */
    val initialInspectionWaiverText: String?
        get() {
            if (!initialInspectionWaived) return null
            val parts = listOfNotNull(
                initialInspectionWaivedByName, initialInspectionWaivedAt?.let { Dates.date(it.atZone(Dates.zone).toLocalDate()) },
                initialInspectionWaivedReason,
            ).map { it.trim() }.filter { it.isNotEmpty() }
            return if (parts.isEmpty()) InitialInspection.WAIVED_TITLE else "${InitialInspection.WAIVED_TITLE} (${parts.joinToString(", ")})"
        }
    val syncState: SyncState get() = entity.syncState
    val addressLine: String? get() = addressLine(street, postalCode, city)
    val hasLocation: Boolean get() = latitude != null && longitude != null

    /** „2026-041“ bzw. „Neu“, solange der Server noch keine Nummer vergeben hat. */
    val numberText: String get() = number ?: "Neu"

    /**
     * Suche über Nummer, Bauvorhaben, Adresse, Beschreibung und – falls bekannt – Kunde mit Kundennummer. Jedes Wort muss
     * vorkommen („schneider landshut“, „K-1088“), ohne Groß-/Kleinschreibung und Akzente.
     */
    fun matches(search: String, customer: Contact? = null): Boolean = SearchText.matches(search,
        listOfNotNull(number, title, street, postalCode, city, description, customer?.name, customer?.customerNumber, siteContactName))
}

/** Gemeinsame Suche der Listen: jedes Suchwort muss in einem der Felder vorkommen. */
object SearchText {
    fun matches(search: String, fields: List<String>): Boolean {
        val words = NotificationFilter.fold(search).split(Regex("\\s+")).filter { it.isNotEmpty() }
        if (words.isEmpty()) return true
        val haystack = NotificationFilter.fold(fields.joinToString(" "))
        return words.all { it in haystack }
    }
}

enum class ContactPhoneKind(val raw: String, val label: String) {
    Mobile("mobile", "Mobil"), Landline("landline", "Telefon"), Office("office", "Büro"), Fax("fax", "Fax"), Other("other", "Sonstige")
}

data class ContactPhone(val kind: ContactPhoneKind, val number: String, val label: String?)
data class ContactEmail(val address: String, val label: String?)

data class Contact(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val name: String = d.str("name") ?: ""
    val isCompany: Boolean = d.str("kind") == "company"
    val customerNumber: String? = d.str("customerNumber")
    val street: String? = d.str("street")
    val postalCode: String? = d.str("postalCode")
    val city: String? = d.str("city")
    val phones: List<ContactPhone> = (d.arr("phones")?.mapNotNull { it as? JsonObject }?.mapNotNull { p ->
        val number = p.str("number") ?: return@mapNotNull null
        ContactPhone(ContactPhoneKind.entries.firstOrNull { it.raw == p.str("kind") } ?: ContactPhoneKind.Other, number, p.str("label"))
    } ?: emptyList()).ifEmpty { d.str("phone")?.let { listOf(ContactPhone(ContactPhoneKind.Landline, it, null)) } ?: emptyList() }
    val emails: List<ContactEmail> = (d.arr("emails")?.mapNotNull { it as? JsonObject }?.mapNotNull { e ->
        e.str("address")?.let { ContactEmail(it, e.str("label")) }
    } ?: emptyList()).ifEmpty { d.str("email")?.let { listOf(ContactEmail(it, null)) } ?: emptyList() }
    val phone: String? get() = phones.firstOrNull()?.number
    val email: String? get() = emails.firstOrNull()?.address
    val notes: String? = d.str("notes")
    val salutation: String? = d.str("salutation")
    val website: String? = d.str("website")
    val preferredChannel: String? = d.str("preferredChannel")

    /** „Mit Lexware Office abgleichen“; aus = der Kunde bleibt nur in EstrichONE (wirksam bei eingeschaltetem Modul). */
    val lexwareSync: Boolean = d.bool("lexwareSync") == true

    /** Archiviert (inaktiv): bleibt für Bauakten erhalten, erscheint aber nicht in Auswahllisten und standardmäßig nicht in der Kundenliste. */
    val archivedAt: Instant? = ApiDate.parse(d.str("archivedAt"))
    val anonymizedAt: Instant? = ApiDate.parse(d.str("anonymizedAt"))
    val isArchived: Boolean get() = archivedAt != null
    val syncState: SyncState get() = entity.syncState
    val addressLine: String? get() = addressLine(street, postalCode, city)
    val subtitle: String get() = listOfNotNull(customerNumber?.takeIf { it.isNotBlank() }, city?.takeIf { it.isNotBlank() }).joinToString(", ")
    val initials: String get() = initials(name)

    fun matches(search: String): Boolean {
        if (SearchText.matches(search, listOfNotNull(name, customerNumber, street, postalCode, city) + emails.map { it.address })) return true
        // Telefonnummern auch ohne Leerzeichen und Schrägstriche finden („0871430“).
        val digits = search.filter { it.isDigit() }
        return digits.length >= 4 && digits.length == search.count { !it.isWhitespace() && it !in "/-()+" } &&
            phones.any { p -> p.number.filter { it.isDigit() }.contains(digits) }
    }
}

/** „Max Huber“ → „MH“. */
fun initials(name: String): String =
    name.split(' ', '-').filter { it.isNotBlank() && it.first().isLetter() }.take(2).joinToString("") { it.first().uppercase() }.ifEmpty { "?" }

/** Dokumentarten wie im Büro (Server: `DocumentCategories`). */
enum class DocumentCategory(val raw: String, val title: String) {
    Delivery("delivery", "Lieferschein"), Acceptance("acceptance", "Abnahme"), Plan("plan", "Plan"), Order("order", "Auftrag"),
    Offer("offer", "Angebot"), Invoice("invoice", "Rechnung"), Customer("customer", "Kundenunterlagen"), Office("office", "Büro"),
    Other("other", "Sonstiges"),
}

data class FileItem(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    val kind: String = d.str("kind") ?: "photo"
    val originalName: String = d.str("originalName") ?: ""
    val contentType: String = d.str("contentType") ?: "application/octet-stream"
    val sizeBytes: Long = d.long("sizeBytes") ?: 0
    val caption: String? = d.str("caption")
    val category: DocumentCategory? = DocumentCategory.entries.firstOrNull { it.raw == d.str("category") }
    val capturedAt: Instant? = ApiDate.parse(d.str("capturedAt"))
    val createdAt: Instant? = ApiDate.parse(d.str("createdAt"))
    val isStoredOnServer: Boolean = d.str("state") == "stored"
    /**
     * Die Akte ist ausgelagert: Das Original liegt auf dem Archivserver, Vorschaubilder bleiben auf dem Server. Beim Öffnen
     * holt der Server das Original aus dem Archiv (dauert etwas länger, braucht den Archivserver).
     */
    val isArchived: Boolean = d.bool("archived") == true
    /** Länge eines Videos in Sekunden (falls beim Speichern bekannt). */
    val durationSeconds: Int? = d.long("durationSeconds")?.toInt()
    val syncState: SyncState get() = entity.syncState
    val isPhoto: Boolean get() = kind == "photo"
    val isVideo: Boolean get() = kind == "video"
    val isDocument: Boolean get() = kind == "document"
    val isPdf: Boolean get() = contentType == "application/pdf" || originalName.lowercase().endsWith(".pdf")
    val displayName: String get() = caption?.takeIf { it.isNotBlank() } ?: originalName.substringBeforeLast('.').ifEmpty { "Datei" }
    val time: Instant? get() = capturedAt ?: createdAt
    /** Dateiname zum Teilen und Öffnen: Videos immer mit Videoendung, damit WhatsApp & Co. sie als Video annehmen. */
    val shareName: String get() = ShareFile.name(displayName, originalName, contentType, isVideo, isPhoto)
    /** Inhaltstyp zum Teilen (Videos ohne erkennbaren Typ: video/mp4). */
    val shareMime: String get() = ShareFile.mime(contentType, isVideo, isPhoto)
}

/** Name und Typ geteilter Dateien (Teilen-Menü von Android, FileProvider). */
object ShareFile {
    private val videoExtensions = setOf("mp4", "mov", "m4v")

    fun mime(contentType: String, isVideo: Boolean, isPhoto: Boolean): String {
        val type = contentType.substringBefore(';').trim().lowercase()
        return when {
            isVideo && !type.startsWith("video/") -> "video/mp4"
            isPhoto && !type.startsWith("image/") -> "image/jpeg"
            type.isEmpty() -> "application/octet-stream"
            else -> type
        }
    }

    fun name(displayName: String, originalName: String, contentType: String, isVideo: Boolean, isPhoto: Boolean): String {
        val base = displayName.map { if (it in "/\\:*?\"<>|") '_' else it }.joinToString("").trim().take(80).ifEmpty { "Datei" }
        val original = originalName.substringAfterLast('.', "").lowercase()
        val ext = when {
            isVideo -> original.takeIf { it in videoExtensions } ?: if (mime(contentType, true, false) == "video/quicktime") "mov" else "mp4"
            isPhoto -> original.ifEmpty { if (contentType.contains("png")) "png" else if (contentType.contains("heic")) "heic" else "jpg" }
            else -> original.ifEmpty { if (contentType.contains("pdf")) "pdf" else "bin" }
        }
        return "$base.$ext"
    }
}

data class SiteNote(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    val text: String = d.str("text") ?: ""
    val isPinned: Boolean = d.bool("isPinned") ?: d.bool("pinned") ?: false
    val authorUserId: String? = d.str("authorUserId")?.lowercase()
    val createdAt: Instant? = ApiDate.parse(d.str("createdAt"))
    val syncState: SyncState get() = entity.syncState
}

data class Task(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    val kind: WorkItemKind = if (d.str("kind") == "defect") WorkItemKind.Defect else WorkItemKind.Task
    val status: WorkItemStatus = when (d.str("status")) {
        "done" -> WorkItemStatus.Done
        "inProgress" -> WorkItemStatus.InProgress
        else -> WorkItemStatus.Open
    }
    val title: String = d.str("title") ?: ""
    /** Nummer aus dem Nummernkreis (vergibt der Server, z. B. „M-2026-0012“); bis zum Abgleich leer. */
    val number: String? = d.str("number")
    val description: String? = d.str("description")
    val dueDate: LocalDate? = ApiDate.day(d.str("dueDate"))
    val assigneeUserId: String? = d.str("assigneeUserId")?.lowercase()
    val syncState: SyncState get() = entity.syncState
    val isOpen: Boolean get() = status != WorkItemStatus.Done
}

val WorkItemKind.label: String get() = if (this == WorkItemKind.Defect) "Mangel" else "Aufgabe"
val WorkItemKind.raw: String get() = if (this == WorkItemKind.Defect) "defect" else "task"
val WorkItemStatus.label: String
    get() = when (this) {
        WorkItemStatus.Open -> "Offen"
        WorkItemStatus.InProgress -> "In Arbeit"
        WorkItemStatus.Done -> "Erledigt"
    }
val WorkItemStatus.raw: String
    get() = when (this) {
        WorkItemStatus.Open -> "open"
        WorkItemStatus.InProgress -> "inProgress"
        WorkItemStatus.Done -> "done"
    }

/** „heute fällig“, „morgen fällig“, „seit 2 Tagen fällig“, „fällig 12.11.“. */
fun dueText(due: LocalDate, today: LocalDate): String {
    val days = java.time.temporal.ChronoUnit.DAYS.between(today, due)
    return when {
        days == 0L -> "heute fällig"
        days == 1L -> "morgen fällig"
        days < 0 -> if (days == -1L) "seit gestern fällig" else "seit ${-days} Tagen fällig"
        days < 7 -> "fällig ${Dates.weekdayShort(due)}"
        else -> "fällig ${Dates.dayMonth(due)}"
    }
}

enum class DiaryWeather(val raw: String, val label: String) {
    Sunny("sunny", "Sonnig"), Cloudy("cloudy", "Bewölkt"), Rain("rain", "Regen"), Snow("snow", "Schnee"), Frost("frost", "Frost"), Wind("wind", "Wind")
}

data class DiaryEntry(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    /** Wer den Bericht erfasst hat (Spalte „Erfasst von“ auf dem Tablet). */
    val authorUserId: String? = d.str("authorUserId")?.lowercase()
    val day: LocalDate? = ApiDate.day(d.str("day"))
    val text: String = d.str("text") ?: ""
    val weather: DiaryWeather? = DiaryWeather.entries.firstOrNull { it.raw == d.str("weather") || (it == DiaryWeather.Rain && d.str("weather") == "rainy") }
    val temperature: Int? = d.long("temperatureCelsius")?.toInt()
    val workers: Int? = d.long("workersPresent")?.toInt()
    val startTime: String? = d.str("startTime")
    val endTime: String? = d.str("endTime")
    val crew: String? = d.str("crew")
    val photoFileIds: List<String> = d.strings("photoFileIds").map { it.lowercase() }
    /** Videos des Tages (eigene Liste, damit ältere Apps beim Bearbeiten keine Videos verlieren). */
    val videoFileIds: List<String> = d.strings("videoFileIds").map { it.lowercase() }
    /** Erweiterte Angaben (Personal, Leistungen, Behinderungen, Baustellenwerte …). */
    val journal: DiaryJournal = DiaryJournal.from(d)
    val hasSignature: Boolean = d.bool("hasSignature") ?: false
    val signedByName: String? = d.str("signedByName")
    /** Zeitpunkt der Erfassung (Server bzw. lokal), für die Reihenfolge mehrerer Berichte eines Tages. */
    val createdAt: String? = d.str("createdAt")
    val syncState: SyncState get() = entity.syncState

    companion object {
        /** Höchstzahlen je Eintrag (wie der Server). */
        const val MAX_PHOTOS = 50
        const val MAX_VIDEOS = 10
    }
}

enum class CheckResult(val raw: String, val label: String) { Ok("ok", "In Ordnung"), NotOk("notOk", "Mangel"), NotApplicable("notApplicable", "Entfällt") }

enum class ScreedBinder(val raw: String, val label: String) { Cement("cement", "Zementestrich (CT)"), CalciumSulfate("calciumSulfate", "Calciumsulfatestrich (CA)") }

/** Grenzwerte der Belegreife (CM-%), wie der Server sie bestimmt. */
fun cmLimit(binder: ScreedBinder, heated: Boolean): Double = when (binder) {
    ScreedBinder.Cement -> if (heated) 1.8 else 2.0
    ScreedBinder.CalciumSulfate -> if (heated) 0.3 else 0.5
}

data class Inspection(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    val isCmMeasurement: Boolean = d.str("kind") == "cmMeasurement"
    val isInitial: Boolean = d.str("kind") == "initialInspection"
    val performedAt: Instant? = ApiDate.parse(d.str("performedAt"))
    val notRequired: Boolean = d.bool("notRequired") ?: false
    val checks: Map<String, CheckResult> = d.obj("checks")?.mapNotNull { (k, v) ->
        CheckResult.entries.firstOrNull { it.raw == (v as? JsonPrimitive)?.content }?.let { k to it }
    }?.toMap() ?: emptyMap()
    val checkRemarks: Map<String, String> = d.obj("checkRemarks")?.mapNotNull { (k, v) -> (v as? JsonPrimitive)?.content?.let { k to it } }?.toMap() ?: emptyMap()
    val values: JsonObject = d.obj("values") ?: JsonObject(emptyMap())
    val remarks: String? = d.str("remarks")
    val notes: String? = d.str("notes")
    val location: String? = d.str("location")
    val binder: ScreedBinder? = ScreedBinder.entries.firstOrNull { it.raw == d.str("binder") }
    val heated: Boolean = d.bool("heated") ?: false
    val thicknessMm: Int? = d.long("thicknessMm")?.toInt()
    val measured: Double? = d.num("measuredCmPercent")
    val limit: Double? = d.num("limitCmPercent")
    val isReady: Boolean? = d.bool("isReadyForCovering")
    val photoFileIds: List<String> = d.strings("photoFileIds").map { it.lowercase() }
    val syncState: SyncState get() = entity.syncState
    val title: String get() = if (isCmMeasurement) "CM-Messung" else "Erstbegehung"
    val defects: Int get() = checks.values.count { it == CheckResult.NotOk }
}

enum class AcceptanceResult(val raw: String, val label: String) {
    Accepted("accepted", "Abgenommen"), WithReservations("acceptedWithReservations", "Mit Vorbehalt"), Refused("refused", "Verweigert")
}

data class Acceptance(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    val performedAt: Instant? = ApiDate.parse(d.str("performedAt"))
    val result: AcceptanceResult? = AcceptanceResult.entries.firstOrNull { it.raw == d.str("result") }
    val state: String? = d.str("state")
    val clientName: String? = d.str("clientName")
    val contractorName: String? = d.str("contractorName")
    val location: String? = d.str("location")
    val scope: String? = d.str("scope")
    val notes: String? = d.str("notes")
    val hasClientSignature: Boolean = d.bool("hasClientSignature") ?: (d.obj("clientSignature") != null)
    val pdfFileId: String? = d.str("pdfFileId")?.lowercase()
    val syncState: SyncState get() = entity.syncState
    val stateLabel: String
        get() = when (state) {
            "awaitingCustomer" -> "Freigabe durch Kunden ausstehend"
            "completed" -> "Abgeschlossen"
            else -> "Erfasst"
        }
}

enum class RoomStatus(val raw: String, val label: String) { Planned("planned", "Geplant"), Laid("laid", "Eingebracht"), Ready("ready", "Belegreif") }

data class Room(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    val name: String = d.str("name") ?: ""
    val floor: String? = d.str("floor")
    val area: Double? = d.num("areaSquareMeters")
    val thickness: Int? = d.long("thicknessMillimeters")?.toInt()
    val insulation: Int? = d.long("insulationMillimeters")?.toInt()
    val underfloorHeating: Boolean = d.bool("underfloorHeating") ?: false
    val status: RoomStatus = RoomStatus.entries.firstOrNull { it.raw == d.str("status") } ?: RoomStatus.Planned
    val notes: String? = d.str("notes")
    val syncState: SyncState get() = entity.syncState
}

/** Reihenfolge der Geschosse: Tiefgarage, Keller, EG, OG, 1. OG … Dach (siehe [Floors.rank]). */
fun floorRank(floor: String?): Int = Floors.rank(floor)

enum class PartyRole(val raw: String, val label: String) {
    Client("client", "Bauherr/Kunde"), Architect("architect", "Architekt"), Planner("planner", "Planer"), SiteManager("siteManager", "Bauleiter"),
    GeneralContractor("generalContractor", "Generalunternehmer"), Subcontractor("subcontractor", "Nachunternehmer"), Supplier("supplier", "Lieferant"),
    SiteContact("siteContact", "Ansprechpartner vor Ort"), Other("other", "Beteiligter"),
}

data class Party(val entity: LocalEntity) {
    private val d = entity.data
    val id: String get() = entity.id
    val bauakteId: String? = d.str("bauakteId")?.lowercase()
    val role: PartyRole = PartyRole.entries.firstOrNull { it.raw == d.str("role") } ?: PartyRole.Other
    val name: String = d.str("name") ?: ""
    val company: String? = d.str("company")
    val phone: String? = d.str("phone")
    val mobile: String? = d.str("mobile")
    val email: String? = d.str("email")
    val note: String? = d.str("note")
    val isPrimary: Boolean = d.bool("isPrimary") ?: false
    val addressLine: String? = addressLine(d.str("street"), d.str("postalCode"), d.str("city"))
    val bestPhone: String? get() = mobile ?: phone
}

/** Formular-Schema (Basisdaten der Bauakte, Erstbegehung) aus dem Feed. */
/**
 * Feld des Formular-Schemas. [photos]: Erstbegehung Fotos je Punkt; Bauakte (eingebautes Feld, z. B. Mischplatz) Fotos zum Feld,
 * Datei-IDs in `project.<feld>PhotoIds` ([photoKey]). [showIf]: nur zeigen, wenn das Ja/Nein-Feld mit diesem Schlüssel auf „ja“ steht.
 */
data class FormField(
    val key: String, val label: String, val type: String, val list: String?, val unit: String?, val help: String?, val badge: Boolean,
    val path: String, val target: String?, val photos: Boolean, val showIf: String? = null,
    /** Pflichtangabe laut Schema des Büros. */
    val required: Boolean = false,
) {
    /** Schlüssel der Foto-IDs in `project` (z. B. „mixingSitePhotoIds“), nur bei eingebauten Feldern mit Fotos. */
    val photoKey: String?
        get() = if (photos && path.startsWith("project.") && !path.removePrefix("project.").contains('.')) "${path.removePrefix("project.")}PhotoIds" else null

    /** Schlüssel in `project` (eingebaute Felder flach, eigene unter `custom`). */
    val projectKey: String get() = path.removePrefix("project.")
}

/** Felder je Schritt der Anlage: Objekt und Estrich, Baustellenbedingungen, Termine und Freitexte (zuletzt). */
data class CreationParts(val objectGroups: List<FormGroup>, val conditions: List<FormField>, val schedule: List<FormField>, val texts: List<FormField>)

data class FormGroup(val key: String, val label: String, val fields: List<FormField>)

/**
 * [keyFields]: Wichtigste Angaben laut Server (Verwaltung › Stammdaten, geordnet, bis zu zehn); `null` bei älteren Servern,
 * dann gilt [DEFAULT_KEY_FIELDS].
 */
data class FormSchema(val key: String, val version: Long, val groups: List<FormGroup>, val keyFields: List<String>? = null) {
    val fields: List<FormField> get() = groups.flatMap { it.fields }

    /**
     * Wichtigste Angaben in Anzeigereihenfolge: Auswahl des Büros bzw. Vorgabe, nur vorhandene Felder ohne mehrzeilige Texte,
     * höchstens zehn. Bemerkungen sind kein Feld des Schemas, sie stehen in der Bauakte immer separat.
     */
    fun keyFieldList(): List<FormField> {
        val byKey = fields.filter { it.type != "textarea" }.associateBy { it.key }
        return (keyFields ?: DEFAULT_KEY_FIELDS).distinct().mapNotNull { byKey[it] }.take(MAX_KEY_FIELDS)
    }

    /** Wert eines Feldes in `project` (eigene Felder unter `custom`). */
    fun valueOf(field: FormField, project: Map<String, JsonElement>): JsonElement? {
        var current: JsonElement? = JsonObject(project)
        for (part in field.projectKey.split('.')) current = (current as? JsonObject)?.get(part)
        return current
    }

    /** Sichtbar? Felder mit `showIf` nur, wenn das zugehörige Ja/Nein-Feld auf „ja“ steht. */
    fun isShown(field: FormField, project: Map<String, JsonElement>): Boolean {
        val owner = field.showIf?.let { key -> fields.firstOrNull { it.key == key } } ?: return true
        return (valueOf(owner, project) as? JsonPrimitive)?.content == "true"
    }

    /**
     * Erstbegehung (flache Werte je Feldschlüssel): Feld sichtbar? Felder mit `showIf` nur, wenn [isYes] für das zugehörige Ja/Nein-Feld
     * „ja“ meldet (z. B. Art der Fußbodenheizung zu Fußbodenheizung). Fehlt das Ja/Nein-Feld im Formular, gilt die Bedingung nicht.
     */
    fun isShownFlat(field: FormField, isYes: (String) -> Boolean): Boolean {
        val owner = field.showIf?.let { key -> fields.firstOrNull { it.key == key } } ?: return true
        return isYes(owner.path.substringAfterLast('.'))
    }

    /**
     * Freitext „nur bei Ja“ (z. B. Ort Wasseranschluss) leeren, wenn das Ja/Nein-Feld auf „nein“ steht (wie der Server).
     * Auswahlwerte (z. B. Art der Fußbodenheizung) bleiben gespeichert und sind dann nur ausgeblendet.
     */
    fun clearingHidden(project: Map<String, JsonElement>): Map<String, JsonElement> {
        val result = project.toMutableMap()
        for (field in fields.filter { it.showIf != null && it.type != "select" && !it.projectKey.contains('.') }) {
            val owner = fields.firstOrNull { it.key == field.showIf } ?: continue
            if ((valueOf(owner, result) as? JsonPrimitive)?.content == "false" && result[field.projectKey] != null) result[field.projectKey] = JsonNull
        }
        return result
    }

    /**
     * Felder je Schritt der Anlage. Ausführung von/bis wird nicht gefragt (ergibt sich aus der Einsatzplanung); Termine sind
     * Wunschtermin und Priorität; Baustellenbedingungen die Gruppe „Baustelle“ und die eingebauten Bedingungen.
     */
    fun creationParts(): CreationParts {
        val scheduleKeys = listOf("desiredDate", "priority")
        val skipped = setOf("plannedStart", "plannedEnd")
        val schedule = scheduleKeys.mapNotNull { key -> fields.firstOrNull { it.key == key && it.type != "textarea" } }
        val conditions = groups.flatMap { group ->
            val site = group.key == "baustelle" || group.label.trim().equals("Baustelle", ignoreCase = true)
            group.fields.filter { f ->
                f.type != "textarea" && f.key !in scheduleKeys && f.key !in skipped &&
                    (site || (f.path.startsWith("project.") && !f.projectKey.contains('.') && f.key in SITE_CONDITION_KEYS))
            }
        }
        val used = (schedule + conditions).map { it.key }.toSet()
        val objectGroups = groups.map { g -> g.copy(fields = g.fields.filter { it.type != "textarea" && it.key !in used && it.key !in skipped }) }
            .filter { it.fields.isNotEmpty() }
        return CreationParts(objectGroups, conditions, schedule, fields.filter { it.type == "textarea" })
    }

    companion object {
        /** Eingebaute Baustellenbedingungen (Gruppe „Baustelle“), auch wenn sie im Designer verschoben wurden. */
        val SITE_CONDITION_KEYS = setOf("buildingAccess", "mixingSite", "semiTrailerAccess", "semiTrailerNote", "waterOnSite", "waterOnSiteLocation",
            "powerOnSite", "powerOnSiteLocation", "residualSand")
        /** Höchstzahl der Fotos zu einem Feld (wie der Server). */
        const val MAX_FIELD_PHOTOS = 20
        const val MAX_KEY_FIELDS = 10
        val DEFAULT_KEY_FIELDS = listOf("projectType", "screedType", "baseLeveling", "construction", "nominalThicknessMm", "totalArea", "underfloorHeating",
            "heatingType", "strengthClass", "desiredDate")

        fun from(entity: LocalEntity): FormSchema {
            val d = entity.data
            val groups = d.arr("groups")?.mapNotNull { it as? JsonObject }?.map { g ->
                FormGroup(
                    g.str("key") ?: "", g.str("label") ?: "",
                    // Das frühere Feld „Zugang / Besonderheiten“ (ältere Server) ist kein eigenes Formularfeld mehr.
                    g.arr("fields")?.mapNotNull { it as? JsonObject }?.filter { it.str("path") != FreeText.RETIRED_ACCESS_PATH }?.map { f ->
                        val key = f.str("key") ?: ""
                        FormField(
                            key, f.str("label") ?: key, f.str("type") ?: "text", f.str("list"), f.str("unit"), f.str("help"), f.bool("badge") ?: false,
                            f.str("path") ?: "project.custom.$key", f.str("target"), f.bool("photos") ?: false, f.str("showIf"),
                            f.bool("required") ?: false,
                        )
                    } ?: emptyList(),
                )
            } ?: emptyList()
            val keyFields = d.arr("keyFields")?.mapNotNull { (it as? JsonPrimitive)?.contentOrNull }
            return FormSchema(d.str("key") ?: "", d.long("version") ?: 1, groups, keyFields)
        }
    }
}

data class ValueListItem(val list: String, val key: String, val label: String, val shortLabel: String?, val sortOrder: Int, val isActive: Boolean)

/** Wertelisten (Objektart, Estrichart …) für Auswahlfelder und Kurzbezeichnungen. */
class ValueLists(items: List<ValueListItem>) {
    private val byList = items.filter { it.isActive }.groupBy { it.list }.mapValues { (_, v) -> v.sortedBy { it.sortOrder } }

    fun items(list: String): List<ValueListItem> = byList[list] ?: emptyList()

    fun label(list: String?, key: String?): String? = key?.let { k -> list?.let { byList[it]?.firstOrNull { item -> item.key == k }?.label } ?: k }

    fun short(list: String?, key: String?): String? = key?.let { k -> list?.let { byList[it]?.firstOrNull { item -> item.key == k } }?.let { it.shortLabel ?: it.label } ?: k }
}

/** Wert eines Felds aus dem Schema darstellen („142,5 m²“, „Ja“, Listenwert). */
fun FormField.display(value: JsonElement?, lists: ValueLists): String? {
    val text = when (type) {
        "select" -> (value as? JsonPrimitive)?.content?.let { lists.label(list, it) }
        "date" -> (value as? JsonPrimitive)?.contentOrNull?.let { raw ->
            runCatching { LocalDate.parse(raw.take(10)).format(java.time.format.DateTimeFormatter.ofPattern("dd.MM.yyyy")) }.getOrDefault(raw)
        }
        "boolean", "check" -> (value as? JsonPrimitive)?.let { p ->
            when (p.content) {
                "true" -> "Ja"
                "false" -> "Nein"
                else -> CheckResult.entries.firstOrNull { it.raw == p.content }?.label ?: p.content
            }
        }
        else -> value.display()
    } ?: return null
    if (text.isBlank()) return null
    return if (unit != null && type in setOf("number", "integer")) "$text $unit" else text
}

/** Kurzangabe für die Kopfzeile der Bauakte („EFH“, „142,5 m²“, „Fußbodenheizung“). */
fun FormField.badge(value: JsonElement?, lists: ValueLists): String? = when (type) {
    "select" -> (value as? JsonPrimitive)?.content?.let { lists.short(list, it) }
    "boolean" -> if ((value as? JsonPrimitive)?.content == "true") label else null
    else -> display(value, lists)
}

/** Stand der Erstbegehung einer Bauakte: erfasst, als nicht erforderlich vermerkt oder offen (gleiche Texte wie im Büro). */
enum class InitialInspectionState { Done, Waived, Open }

object InitialInspection {
    const val WAIVE_BUTTON = "Erstbegehung nicht erforderlich"
    const val WAIVED_TITLE = "Keine Erstbegehung erforderlich"
    const val UNDO = "Rückgängig"
    const val MISSING = "Erstbegehung noch nicht ausgeführt"
    const val CONFIRM =
        "Für diese Bauakte wird keine Erstbegehung durchgeführt. Sie wird danach nicht mehr als offen angezeigt. Der Vermerk lässt sich jederzeit rückgängig machen."

    /** Eine erfasste Erstbegehung hat Vorrang vor dem Vermerk. */
    fun state(bauakte: Bauakte, inspections: List<Inspection>): InitialInspectionState = when {
        inspections.any { it.isInitial } -> InitialInspectionState.Done
        bauakte.initialInspectionWaived -> InitialInspectionState.Waived
        else -> InitialInspectionState.Open
    }

    /** Hinweis „Erstbegehung fehlt“ wie auf dem Server: nur bei geplanten und laufenden Bauakten und eingeschalteter Einstellung. */
    /** `enabled`: Einstellung „Hinweis Erstbegehung fehlt“ des Büros. */
    fun showsMissingHint(bauakte: Bauakte, inspections: List<Inspection>, enabled: Boolean = true): Boolean =
        enabled && bauakte.status in setOf(BauakteStatus.Planned, BauakteStatus.InProgress) && state(bauakte, inspections) == InitialInspectionState.Open
}

/** Status der Erstbegehung im Bereich „Erstbegehung“ (gleiche Texte wie im Büro). */
enum class InitialInspectionStatus(val title: String) {
    Open("Offen"), Planned("Geplant"), Done("Durchgeführt"), Waived("Nicht erforderlich")
}

/**
 * Bereich „Erstbegehung“ der Bauakte wie der Reiter „Erstbegehung“ der Dokumentation im Büro: Status mit „Geplant“
 * (nächster Einsatz mit Terminart Erstbegehung), Termin, alle Protokolle (neueste zuerst), Fotos der neuesten Begehung.
 */
class InitialInspectionOverview(bauakte: Bauakte, inspections: List<Inspection>, jobs: List<PlannedJob>, today: String) {
    val protocols: List<Inspection> = inspections.filter { it.isInitial }.sortedByDescending { it.performedAt ?: Instant.EPOCH }
    val photoIds: List<String> = protocols.firstOrNull()?.photoFileIds.orEmpty()
    val appointment: PlannedJob? = jobs.filter { it.bauakteId.equals(bauakte.id, ignoreCase = true) && isInitialInspection(it) && it.day >= today }
        .minByOrNull { it.day + (it.startTime ?: "") }
    val status: InitialInspectionStatus = when (InitialInspection.state(bauakte, inspections)) {
        InitialInspectionState.Done -> InitialInspectionStatus.Done
        InitialInspectionState.Waived -> InitialInspectionStatus.Waived
        InitialInspectionState.Open -> if (appointment == null) InitialInspectionStatus.Open else InitialInspectionStatus.Planned
    }

    companion object {
        /** Terminart „initialInspection“; ältere Server ohne Terminart: Tätigkeit „Erstbegehung“. */
        fun isInitialInspection(job: PlannedJob): Boolean =
            job.kind == "initialInspection" || (job.kind == null && job.activity.contains("Erstbegehung", ignoreCase = true))

        /** „Do., 19.11.2026, 08:00 · Kolonne Nord, Max Huber“ */
        fun appointmentText(job: PlannedJob): String {
            val day = runCatching { java.time.LocalDate.parse(job.day) }.getOrNull()
            val date = day?.let { "${Dates.weekdayShort(it)}, ${Dates.date(it)}" } ?: job.day
            val who = (listOfNotNull(job.crewName) + job.people.map { it.name }).distinct()
            val text = date + (Dates.clock(job.startTime)?.let { ", $it" } ?: "")
            return if (who.isEmpty()) text else "$text, ${who.joinToString(", ")}"
        }

        /** Vom Server abgelegte Erstbegehungsprotokolle (PDF im Ordner „Erstbegehung“, Titel „Erstbegehung“). */
        fun isProtocolDocument(file: FileItem): Boolean =
            file.kind == "document" && (file.originalName.startsWith("Erstbegehungsprotokoll") || file.caption?.startsWith("Erstbegehung") == true)
    }
}

/** Videolänge als „m:ss“ bzw. „h:mm:ss“ (Tagebuch, Vorschau); `null` ohne Angabe. */
fun videoLength(seconds: Int?): String? = when {
    seconds == null || seconds <= 0 -> null
    seconds >= 3600 -> "%d:%02d:%02d".format(seconds / 3600, seconds % 3600 / 60, seconds % 60)
    else -> "%d:%02d".format(seconds / 60, seconds % 60)
}

private fun stampText(prefix: String, at: Instant, name: String?): String {
    val zoned = at.atZone(Dates.zone)
    val text = "$prefix am ${Dates.date(zoned.toLocalDate())} um ${Dates.time(at)}"
    return if (name != null) "$text von ${PersonName.short(name)}" else text
}
