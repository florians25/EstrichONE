package de.estrichone.core

import kotlinx.serialization.Serializable
import java.time.LocalDate

// Subunternehmerportal (docs/subunternehmerportal.md): Typen von `GET /portal/*` und die Texte für Zeitraum und Termine.
// Ein Portalkonto (UserSummary.isPortal) sieht in der App nur das Portal; Rechte, Freigabe und Zeitraum prüft der Server.

@Serializable
data class PortalMap(val tileUrl: String, val attribution: String, val maxZoom: Int)

@Serializable
data class PortalProfile(
    val companyName: String, val subcontractorName: String, val trade: String? = null, val displayName: String, val map: PortalMap,
    /** Firmenlogo des Betriebs vorhanden (`GET /company/logo`). */
    val hasLogo: Boolean = false,
)

@Serializable
data class PortalAreas(
    val plans: Boolean = false, val documents: Boolean = false, val info: Boolean = false, val appointments: Boolean = false,
    val photos: Boolean = false, val upload: Boolean = false, val messages: Boolean = false,
)

/** Termin des Subunternehmers; Datum `JJJJ-MM-TT`, Uhrzeit `HH:MM:SS`. */
@Serializable
data class PortalAppointment(
    val id: String, val date: String, val endDate: String? = null, val startTime: String? = null, val endTime: String? = null,
    val title: String, val note: String? = null,
) {
    val text: String get() = Portal.appointmentText(this)

    fun isUpcoming(today: String): Boolean = (endDate ?: date) >= today
}

@Serializable
data class PortalSite(
    val id: String, val number: String? = null, val title: String, val street: String? = null, val postalCode: String? = null,
    val city: String? = null, val latitude: Double? = null, val longitude: Double? = null, val validFrom: String? = null,
    val validUntil: String? = null, val areas: PortalAreas = PortalAreas(), val nextAppointment: PortalAppointment? = null,
    /** Seit dem letzten Besuch neue Pläne, Dokumente und Fotos. */
    val newFiles: Int = 0,
    /** Ungelesene Antworten des Büros. */
    val unreadMessages: Int = 0,
    /** Freigabe endet in höchstens 7 Tagen: Tage bis zum letzten Tag (0 = heute). */
    val endsInDays: Int? = null,
) {
    val heading: String get() = listOfNotNull(number, title).filter { it.isNotBlank() }.joinToString(" ")
    val address: String get() = Portal.address(street, postalCode, city)
    val period: String get() = Portal.periodText(validFrom, validUntil)
    val badges: List<PortalBadge> get() = Portal.badges(newFiles, unreadMessages, endsInDays)
}

/** Dezentes Kennzeichen einer Baustelle (keine Kennzahl). */
data class PortalBadge(val kind: Kind, val text: String) {
    enum class Kind { Files, Messages, Expiry }
}

/** Gruppe von Dateien (Ordner bzw. Dokumentart). */
data class PortalFileGroup(val name: String, val files: List<PortalFile>)

@Serializable
data class PortalContact(val role: String, val name: String, val phone: String? = null, val email: String? = null)

@Serializable
data class PortalFile(
    val id: String, val kind: String, val name: String, val contentType: String, val sizeBytes: Long, val caption: String? = null,
    val folder: String? = null, val createdAt: String, val hasPreview: Boolean = false, val own: Boolean = false,
    /** Dokumentart (z. B. `plan`). */
    val category: String? = null,
    /** Gruppe in der Liste: Ordner, sonst Dokumentart (z. B. „Pläne“). */
    val group: String? = null,
    /** Seit dem letzten Besuch dazugekommen. */
    val isNew: Boolean = false,
) {
    val isPhoto: Boolean get() = kind == "photo"
    val isPdf: Boolean get() = contentType == "application/pdf" || name.lowercase().endsWith(".pdf")
}

@Serializable
data class PortalMessage(
    val id: String, val fromOffice: Boolean, val authorName: String, val text: String, val createdAt: String,
    /** Vom Empfänger gelesen. */
    val readAt: String? = null,
) {
    /** Lesestatus einer eigenen Nachricht. */
    val status: String get() = if (readAt == null) "gesendet" else "gelesen"
}

/** Baustelle im Portal; nicht freigegebene Bereiche sind leer bzw. `null`. */
@Serializable
data class PortalSiteDetail(
    val site: PortalSite,
    val contacts: List<PortalContact> = emptyList(),
    val siteNotes: String? = null,
    val info: String? = null,
    val appointments: List<PortalAppointment> = emptyList(),
    val plans: List<PortalFile> = emptyList(),
    val documents: List<PortalFile> = emptyList(),
    val photos: List<PortalFile> = emptyList(),
    val uploads: List<PortalFile> = emptyList(),
    val messages: List<PortalMessage> = emptyList(),
    /** Vorheriger Besuch (Grundlage für „Neu seit letztem Besuch“). */
    val lastVisitAt: String? = null,
) {
    /** Pläne, Dokumente und eigene Uploads ohne Fotos. */
    val allDocuments: List<PortalFile> get() = plans + documents + uploads.filterNot { it.isPhoto }

    /** Fotos der Bauakte und eigene Fotos, neueste zuerst. */
    val allPhotos: List<PortalFile> get() = (photos + uploads.filter { it.isPhoto }).sortedByDescending { it.createdAt }
}

@Serializable
private data class PortalMessageRequest(val text: String)

/** Texte des Portals (gleich wie im Web und in der iOS-App). */
object Portal {
    fun day(iso: String?): String {
        if (iso == null || iso.length < 10) return iso ?: ""
        val parts = iso.take(10).split("-")
        return if (parts.size == 3) "${parts[2]}.${parts[1]}.${parts[0]}" else iso
    }

    fun periodText(from: String?, until: String?): String = when {
        from != null && until != null -> "${day(from)} bis ${day(until)}"
        from != null -> "ab ${day(from)}"
        until != null -> "bis ${day(until)}"
        else -> "unbefristet"
    }

    fun address(street: String?, postalCode: String?, city: String?): String {
        val place = listOfNotNull(postalCode, city).filter { it.isNotBlank() }.joinToString(" ")
        return listOf(street ?: "", place).filter { it.isNotBlank() }.joinToString(", ")
    }

    private val weekdays = listOf("Mo.", "Di.", "Mi.", "Do.", "Fr.", "Sa.", "So.")

    private fun weekday(iso: String): String = runCatching { weekdays[LocalDate.parse(iso.take(10)).dayOfWeek.value - 1] }.getOrDefault("")

    fun appointmentText(a: PortalAppointment): String {
        val first = if (a.endDate != null && a.endDate != a.date) "${day(a.date)} bis ${day(a.endDate)}" else "${weekday(a.date)} ${day(a.date)}".trim()
        val times = when {
            a.startTime != null && a.endTime != null -> "${a.startTime.take(5)} bis ${a.endTime.take(5)} Uhr"
            a.startTime != null -> "ab ${a.startTime.take(5)} Uhr"
            else -> ""
        }
        return if (times.isEmpty()) first else "$first, $times"
    }

    /** Heutiger Tag als `JJJJ-MM-TT` (deutsche Zeit, wie der Server). */
    fun today(): String = LocalDate.now(Dates.zone).toString()

    fun filePath(site: String, file: String): String = "portal/sites/$site/files/$file/content"

    /** Kalenderdatei (ICS) einer Baustelle bzw. aller Termine. */
    fun calendarPath(site: String? = null): String = if (site != null) "portal/sites/$site/appointments.ics" else "portal/appointments.ics"

    fun badges(newFiles: Int, unreadMessages: Int, endsInDays: Int?): List<PortalBadge> = buildList {
        if (newFiles > 0) add(PortalBadge(PortalBadge.Kind.Files, if (newFiles == 1) "1 neue Datei" else "$newFiles neue Dateien"))
        if (unreadMessages > 0) add(PortalBadge(PortalBadge.Kind.Messages, if (unreadMessages == 1) "1 neue Antwort" else "$unreadMessages neue Antworten"))
        if (endsInDays != null) {
            add(PortalBadge(PortalBadge.Kind.Expiry, when (endsInDays) {
                0 -> "Freigabe endet heute"
                1 -> "Freigabe endet morgen"
                else -> "Freigabe endet in $endsInDays Tagen"
            }))
        }
    }

    /** Begrüßung nach Tageszeit (Stunde 0 bis 23). */
    fun greeting(name: String, hour: Int): String = "${if (hour < 11) "Guten Morgen" else if (hour < 18) "Guten Tag" else "Guten Abend"}, $name"

    /** Dateien nach Gruppe: „Pläne“ zuerst, „Meine Uploads“ zuletzt, sonst alphabetisch; in der Gruppe nach Name. */
    fun groupFiles(files: List<PortalFile>): List<PortalFileGroup> {
        val grouped = files.groupBy { if (it.own) "Meine Uploads" else it.group?.takeIf { g -> g.isNotBlank() } ?: "Sonstige Dokumente" }
        val order = compareBy<String>({ if (it == "Pläne") 0 else if (it == "Meine Uploads") 2 else 1 }, { it.lowercase() })
        return grouped.keys.sortedWith(order).map { key -> PortalFileGroup(key, grouped.getValue(key).sortedBy { it.name.lowercase() }) }
    }

    /** Suche in Name, Gruppe und Beschriftung. */
    fun matches(file: PortalFile, query: String): Boolean {
        val q = query.trim()
        return q.isEmpty() || listOf(file.name, file.group, file.caption).any { (it ?: "").contains(q, ignoreCase = true) }
    }

    /** Tagesüberschrift der Agenda: „Heute, …“, „Morgen, …“, sonst „Mo. 07.12.2026“. */
    fun agendaDay(iso: String, today: String): String {
        if (iso == today) return "Heute, ${day(iso)}"
        val tomorrow = runCatching { LocalDate.parse(today).plusDays(1).toString() }.getOrNull()
        if (iso == tomorrow) return "Morgen, ${day(iso)}"
        return "${weekday(iso)} ${day(iso)}"
    }

    /** Uhrzeit eines Termins: „07:30 bis 16:00 Uhr“, „ab 07:30 Uhr“ oder „ganztägig“. */
    fun appointmentTime(a: PortalAppointment): String {
        val span = if (a.endDate != null && a.endDate != a.date) " (bis ${day(a.endDate)})" else ""
        return when {
            a.startTime != null && a.endTime != null -> "${a.startTime.take(5)} bis ${a.endTime.take(5)} Uhr$span"
            a.startTime != null -> "ab ${a.startTime.take(5)} Uhr$span"
            else -> "ganztägig$span"
        }
    }
}

suspend fun EstrichOneApi.portalProfile(): PortalProfile = send("GET", "portal/me", null)

suspend fun EstrichOneApi.portalSites(): List<PortalSite> = send("GET", "portal/sites", null)

suspend fun EstrichOneApi.portalSite(id: String): PortalSiteDetail = send("GET", "portal/sites/$id", null)

/** Inhalt einer Datei aus einem freigegebenen Bereich (`thumb` für Vorschauen); `null` bei 404. */
suspend fun EstrichOneApi.portalFile(site: String, file: String, variant: String? = null): ByteArray? =
    bytes(Portal.filePath(site, file), if (variant != null) mapOf("variant" to variant) else emptyMap())

/** Foto (JPEG) oder Dokument hochladen; der Server prüft Typ und Größe. */
suspend fun EstrichOneApi.portalUpload(site: String, content: ByteArray, name: String, contentType: String, kind: String, caption: String? = null): PortalFile {
    val text = upload("POST", "portal/sites/$site/files", content, contentType, query = mapOf("kind" to kind, "name" to name, "caption" to caption))
    return EstrichOneApi.json.decodeFromString(PortalFile.serializer(), text)
}

/** Termine als Kalenderdatei (ICS); `null` bei 404. */
suspend fun EstrichOneApi.portalCalendar(site: String? = null): ByteArray? = bytes(Portal.calendarPath(site), emptyMap())

/** Firmenlogo des Betriebs (PNG); `null` ohne Logo. */
suspend fun EstrichOneApi.companyLogo(): ByteArray? = bytes("company/logo", emptyMap())

suspend fun EstrichOneApi.portalMessage(site: String, text: String): PortalMessage =
    send("POST", "portal/sites/$site/messages", PortalMessageRequest(text))
