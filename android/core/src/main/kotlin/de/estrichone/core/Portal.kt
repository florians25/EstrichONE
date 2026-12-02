package de.estrichone.core

import kotlinx.serialization.Serializable
import java.time.LocalDate

// Subunternehmerportal (docs/subunternehmerportal.md): Typen von `GET /portal/*` und die Texte für Zeitraum und Termine.
// Ein Portalkonto (UserSummary.isPortal) sieht in der App nur das Portal; Rechte, Freigabe und Zeitraum prüft der Server.

@Serializable
data class PortalMap(val tileUrl: String, val attribution: String, val maxZoom: Int)

@Serializable
data class PortalProfile(val companyName: String, val subcontractorName: String, val trade: String? = null, val displayName: String, val map: PortalMap)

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
) {
    val heading: String get() = listOfNotNull(number, title).filter { it.isNotBlank() }.joinToString(" ")
    val address: String get() = Portal.address(street, postalCode, city)
    val period: String get() = Portal.periodText(validFrom, validUntil)
}

@Serializable
data class PortalContact(val role: String, val name: String, val phone: String? = null, val email: String? = null)

@Serializable
data class PortalFile(
    val id: String, val kind: String, val name: String, val contentType: String, val sizeBytes: Long, val caption: String? = null,
    val folder: String? = null, val createdAt: String, val hasPreview: Boolean = false, val own: Boolean = false,
) {
    val isPhoto: Boolean get() = kind == "photo"
}

@Serializable
data class PortalMessage(val id: String, val fromOffice: Boolean, val authorName: String, val text: String, val createdAt: String)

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
)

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

suspend fun EstrichOneApi.portalMessage(site: String, text: String): PortalMessage =
    send("POST", "portal/sites/$site/messages", PortalMessageRequest(text))
