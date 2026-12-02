package de.estrichone.core

import java.time.Instant
import java.time.LocalDate

/**
 * Subunternehmerportal im Demomodus (Bildschirmfotos „portal“ und „portal-baustelle“): eine Firma, zwei freigegebene Baustellen,
 * Pläne, Termine und Rückmeldungen. Erfundene Beispieldaten, wie in der iOS-App (Support/DemoPortal.swift).
 */
object DemoPortal {
    const val SITE = "0193a1b2-fe00-7000-8000-000000000001"
    const val SECOND_SITE = "0193a1b2-fe00-7000-8000-000000000002"

    private fun day(offset: Long): String = LocalDate.now(Dates.zone).plusDays(offset).toString()

    private fun appointment(id: String, offset: Long, title: String, note: String? = null) = json(
        "id" to id, "date" to day(offset), "endDate" to null, "startTime" to "07:30:00", "endTime" to "16:00:00", "title" to title, "note" to note,
    )

    private fun site(id: String, number: String, title: String, street: String, lat: Double, lon: Double, next: Any?,
                     newFiles: Int = 0, unread: Int = 0, endsInDays: Int? = null) = json(
        "id" to id, "number" to number, "title" to title, "street" to street, "postalCode" to "84028", "city" to "Landshut",
        "latitude" to lat, "longitude" to lon, "validFrom" to day(-3), "validUntil" to day(30),
        "areas" to json("plans" to true, "documents" to true, "info" to true, "appointments" to true, "photos" to false, "upload" to true, "messages" to true),
        "nextAppointment" to next, "newFiles" to newFiles, "unreadMessages" to unread, "endsInDays" to endsInDays,
    )

    private fun file(id: String, name: String, folder: String?, own: Boolean, group: String?, isNew: Boolean) = json(
        "id" to id, "kind" to "document", "name" to name, "contentType" to "application/pdf", "sizeBytes" to 182_000, "caption" to null,
        "folder" to folder, "createdAt" to ApiDate.format(Instant.now().minusSeconds(3_600)), "hasPreview" to false, "own" to own,
        "group" to group, "isNew" to isNew,
    )

    val profile get() = json(
        "companyName" to "Estrichbau Muster GmbH", "subcontractorName" to "Fliesen Beispiel GmbH", "trade" to "Fliesen", "displayName" to "Paul Kachel",
        "map" to json("tileUrl" to "https://tile.openstreetmap.org/{z}/{x}/{y}.png", "attribution" to "OpenStreetMap", "maxZoom" to 19),
        "hasLogo" to false,
    )

    val sites get() = listOf(
        site(SITE, "2026-014", "EFH Sonnenweg", "Sonnenweg 4", 48.537, 12.152, appointment("0193a1b2-fe00-7000-8000-0000000000a1", 2, "Fliesen Bad EG"), newFiles = 2, unread = 1),
        site(SECOND_SITE, "2026-019", "MFH Isarpark", "Am Isarpark 12", 48.545, 12.139, appointment("0193a1b2-fe00-7000-8000-0000000000a2", 9, "Fliesen Treppenhaus"), endsInDays = 5),
    )

    fun detail(id: String): Any {
        val next = appointment("0193a1b2-fe00-7000-8000-0000000000a1", 2, "Fliesen Bad EG", "Material liegt in der Garage.")
        val now = ApiDate.format(Instant.now().minusSeconds(3_600))
        val earlier = ApiDate.format(Instant.now().minusSeconds(26 * 3_600))
        return json(
            "site" to (sites.firstOrNull { it["id"].toString().trim('"') == id } ?: sites.first()),
            "contacts" to listOf(
                json("role" to "Bauleitung", "name" to "Anna Admin", "phone" to "0871 5550", "email" to "bauleitung@example.org"),
                json("role" to "Ansprechpartner vor Ort", "name" to "Bauleiter GU", "phone" to "0871 5551", "email" to null),
            ),
            "siteNotes" to "Zufahrt über die Gartenstraße. Schlüssel beim Nachbarn Hausnummer 6. Strom im Keller.",
            "info" to "Fliesen Bad und WC im EG. Bitte vor Beginn die Belegreife abwarten.",
            "appointments" to listOf(next, appointment("0193a1b2-fe00-7000-8000-0000000000a3", 3, "Fugen und Silikon")),
            "plans" to listOf(file("0193a1b2-fe00-7000-8000-0000000000f1", "Grundriss EG.pdf", "Pläne", false, "Pläne", true)),
            "documents" to listOf(file("0193a1b2-fe00-7000-8000-0000000000f2", "Fliesenspiegel Bad.pdf", null, false, "Fliesen", true)),
            "photos" to emptyList<Any>(),
            "uploads" to listOf(file("0193a1b2-fe00-7000-8000-0000000000f3", "Aufmaß Bad.pdf", "Subunternehmer/Fliesen Beispiel GmbH", true, "Meine Uploads", false)),
            "messages" to listOf(
                json("id" to "0193a1b2-fe00-7000-8000-0000000000e1", "fromOffice" to false, "authorName" to "Paul Kachel",
                    "text" to "Estrich ist belegreif, wir beginnen wie geplant.", "createdAt" to earlier, "readAt" to now),
                json("id" to "0193a1b2-fe00-7000-8000-0000000000e2", "fromOffice" to true, "authorName" to "Anna Admin",
                    "text" to "Danke, Schlüssel liegt bereit.", "createdAt" to now, "readAt" to null),
            ),
            "lastVisitAt" to earlier,
        )
    }

    fun message(text: String) = json(
        "id" to EstrichOneApi.newId(), "fromOffice" to false, "authorName" to "Paul Kachel", "text" to text, "createdAt" to ApiDate.format(Instant.now()),
    )

    fun uploaded(name: String) = json(
        "id" to EstrichOneApi.newId(), "kind" to "photo", "name" to name, "contentType" to "image/jpeg", "sizeBytes" to 1000, "caption" to null,
        "folder" to null, "createdAt" to ApiDate.format(Instant.now()), "hasPreview" to false, "own" to true,
    )
}
