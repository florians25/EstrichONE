package de.estrichone.core

import kotlinx.serialization.json.JsonObject
import java.time.DayOfWeek
import java.time.LocalDate
import java.time.LocalDateTime

/**
 * Kalender im Demomodus (wie DemoCalendar.swift): persönlicher Kalender, Firmenkalender, Kundentermine, Kolonne und Ressource
 * mit Beispielterminen rund um heute (heute fünf gleichzeitige Termine), dazu die Baustellenplanung und Abwesenheiten als
 * Ebenen. Änderungen aus der App (`calendarEvent.save`, `.delete`, `.respond`) erscheinen beim nächsten Laden.
 */
internal class DemoCalendar(private val userId: String, private val today: () -> LocalDate = { LocalDate.now(Dates.zone) }) {
    private data class Info(val id: String, val name: String, val color: String, val kind: String, val canEdit: Boolean, var hidden: Boolean = false)

    private fun id(number: Int) = "0193a1b2-ca00-7000-8000-%012d".format(number)

    private val calendars = listOf(
        Info(id(1), "Mein Kalender", "#0A6ED1", "personal", true),
        Info(id(2), "Firmenkalender", "#188918", "shared", true),
        Info(id(3), "Kundentermine", "#C0399F", "shared", true),
        Info(id(4), "Kolonne Huber", "#6C32A9", "crew", true),
        Info(id(5), "Estrichpumpe 1", "#7A5B45", "resource", false),
    )
    private data class Category(val id: String, val name: String, val color: String, var hidden: Boolean = false)

    /** Kategorien wie ab Werk auf dem Server (Name, Farbe). */
    private val categories = listOf(
        Category(id(901), "Baustelle", "#188918"), Category(id(902), "Besprechung", "#0064D9"), Category(id(903), "Büro", "#5D6D7E"),
        Category(id(904), "Kundentermin", "#E76500"), Category(id(905), "Urlaub", "#00838F"), Category(id(906), "Privat", "#7800A4"),
    )
    private val layerHidden = mutableMapOf("planning" to false, "absences" to true)
    private var planningFilter = "mine"
    private val events = mutableListOf<MutableMap<String, Any?>>()
    private var counter = 100

    init {
        val base = today()
        fun at(offset: Long, hour: Int, minute: Int = 0): LocalDateTime = base.plusDays(offset).atTime(hour, minute)
        // Heute: fünf Termine zur selben Zeit, dazu die Messe ganztägig über zwei Tage.
        add(1, "Baubesprechung Neubau Kindertagesstätte Sonnenhof mit Architekturbüro und Bauleitung", at(0, 8), at(0, 10), 2, location = "Baustelle Kita Sonnenhof")
        add(2, "Aufmaß Hallenboden Gewerbering einschließlich Feuchtemessung", at(0, 8, 30), at(0, 10), 1, location = "Gewerbering 3, Ergolding",
            bauakte = Triple(DemoData.HALLE, "2026-090", "Halle Gewerbering"))
        add(3, "Kundentermin Musterhaus Familie Beispiel, Bemusterung Bodenaufbau", at(0, 9), at(0, 10), 3, location = "Musterstraße 12, Landshut",
            response = "needsAction", participants = listOf("Max Huber", "Anna Berger"),
            notes = "Muster für Fließestrich und Trittschalldämmung mitbringen. Bauherr wünscht Angebot bis Ende der Woche.")
        add(4, "Lieferung Fließestrich CA-F5 per Silozug für Bauabschnitt Nord", at(0, 9), at(0, 11), 5)
        add(5, "Telefonat Architekturbüro wegen Dehnungsfugen im Erdgeschoss", at(0, 9, 30), at(0, 10, 30), 1)
        add(10, "Rückruf Statiker zur Lastannahme im Dachgeschoss", at(0, 11, 30), at(0, 11, 45), 1)
        // Überlappung wie im Google Kalender: langer Termin, darin ein kurzer (daneben), dann ein späterer (eingerückt darüber).
        add(11, "Estrichabnahme Bürogebäude Nordring mit Bauherr und Sachverständigem", at(0, 12), at(0, 15), 2, location = "Nordring 8, Landshut")
        add(6, "Werkstatt Sprinter", at(0, 12, 30), at(0, 13, 30), 4)
        add(12, "Weihnachtsfeier Vorbereitung Kolonne Nord", at(0, 14, 5), at(0, 15, 5), 3)
        add(13, "Heizestrichverlegung Einfamilienhaus Hofmark", at(1, 8), at(1, 16), 5, location = "Hofmark 4, Altdorf")
        add(7, "Fachmesse Bodenbau", at(0, 0), at(2, 0), 2, allDay = true)
        add(8, "Angebot Wohnanlage besprechen", at(0, 15, 30), at(0, 16, 15), 2, response = "accepted")
        for (offset in -40L..70L) {
            val day = base.plusDays(offset)
            if (day.dayOfWeek == DayOfWeek.SATURDAY || day.dayOfWeek == DayOfWeek.SUNDAY) continue
            add(9, "Frühbesprechung", at(offset, 7, 15), at(offset, 7, 45), 4, recurring = day.toString())
        }
        listOf(
            Triple(1L, 10 to 11, "Bemusterung Bodenbelag" to 3), Triple(1L, 14 to 15, "Abnahme Estrich EG" to 2), Triple(2L, 9 to 10, "Zahnarzt" to 1),
            Triple(3L, 8 to 12, "Schulung Fließestrich" to 2), Triple(3L, 13 to 14, "Kundentermin Familie Berger" to 3),
            Triple(-1L, 9 to 10, "Baustellenbegehung Halle" to 2), Triple(-1L, 14 to 16, "Wartung Estrichpumpe" to 5),
            Triple(6L, 9 to 11, "Bauherrengespräch Neubau" to 3), Triple(7L, 8 to 9, "Feuchtemessung Wohnanlage" to 2),
            Triple(8L, 13 to 15, "Teambesprechung" to 2), Triple(10L, 10 to 11, "Kundentermin Schreinerei" to 3), Triple(15L, 8 to 16, "Fortbildung Heizestrich" to 2),
        ).forEachIndexed { index, (offset, hours, what) -> add(20 + index, what.first, at(offset, hours.first), at(offset, hours.second), what.second) }
        add(60, "Betriebsurlaub", at(24, 0), at(29, 0), 2, allDay = true)
    }

    private fun add(number: Int, title: String, start: LocalDateTime, end: LocalDateTime, calendar: Int, location: String? = null, allDay: Boolean = false,
                    response: String? = null, recurring: String? = null, participants: List<String> = emptyList(), notes: String? = null,
                    bauakte: Triple<String, String, String>? = null) {
        val info = calendars[calendar - 1]
        // Kategorie nach dem Titel, wie man sie im Büro vergeben würde.
        val category = when {
            title.startsWith("Kundentermin") -> categories[3]
            title.startsWith("Baubesprechung") || title.startsWith("Teambesprechung") -> categories[1]
            title.startsWith("Zahnarzt") -> categories[5]
            else -> null
        }
        events += categoryFields(category?.id).apply {
            putAll(mapOf(
            "eventId" to id(1000 + number), "occurrenceDate" to recurring, "start" to LocalTimes.format(start), "end" to LocalTimes.format(end),
            "allDay" to allDay, "title" to title, "location" to location, "description" to notes, "kind" to "appointment", "color" to null,
            "calendarId" to info.id, "calendarName" to info.name, "calendarColor" to info.color, "isRecurring" to (recurring != null),
            "canEdit" to info.canEdit, "participants" to participants.mapIndexed { index, name -> mapOf("id" to id(700 + index), "name" to name) },
            "crews" to emptyList<Any>(), "people" to emptyList<Any>(), "bauakteId" to bauakte?.first, "bauakteNumber" to bauakte?.second,
            "bauakteTitle" to bauakte?.third,
            "version" to 1, "myResponse" to response, "externalAttendeeCount" to 0, "reminderMinutes" to listOf(15),
        )) }
    }

    /** Kategorie eines Termins (`categoryId`, Name und Farbe) oder leer. */
    private fun categoryFields(id: String?): MutableMap<String, Any?> {
        val category = categories.firstOrNull { it.id == id?.lowercase() }
        return mutableMapOf("categoryId" to category?.id, "categoryName" to category?.name, "categoryColor" to category?.color)
    }

    /** `GET calendar/search?q=`: Titel oder Ort enthält den Begriff, ohne Serientermine, nach Beginn. */
    fun search(query: String): List<Map<String, Any?>> {
        val needle = query.trim().lowercase()
        if (needle.length < 2) return emptyList()
        return events.filter { event ->
            event["isRecurring"] != true && listOf(event["title"], event["location"]).any { (it as? String)?.lowercase()?.contains(needle) == true }
        }.sortedBy { it["start"] as? String }
    }

    fun handle(method: String, path: String, body: JsonObject): Pair<Int, Any?>? = when {
        path == "calendar/calendars" -> 200 to calendars.mapIndexed { index, info ->
            mapOf("id" to info.id, "name" to info.name, "description" to null, "color" to info.color, "kind" to info.kind,
                "ownerUserId" to if (info.kind == "personal") userId else null, "sortOrder" to index, "isActive" to true, "canEdit" to info.canEdit,
                "version" to 1, "access" to if (info.canEdit) "edit" else "read", "hidden" to info.hidden)
        }
        path == "calendar/categories" -> 200 to categories.mapIndexed { index, category ->
            mapOf("id" to category.id, "name" to category.name, "color" to category.color, "sortOrder" to (index + 1) * 10, "isActive" to true,
                "version" to 1, "hidden" to category.hidden, "usageCount" to 0)
        }
        path == "calendar/layers" -> 200 to listOf(
            mapOf("key" to "planning", "name" to "Baustellenplanung", "color" to "#E9730C", "hidden" to layerHidden["planning"], "filter" to planningFilter,
                "available" to true, "canSeeAll" to true, "colorBy" to "bauakte", "canPlan" to true),
            mapOf("key" to "absences", "name" to "Abwesenheiten", "color" to "#8396A8", "hidden" to layerHidden["absences"], "filter" to null,
                "available" to true, "canSeeAll" to true),
        )
        path == "calendar/events" && method == "GET" -> 200 to events
        path.startsWith("calendar/events/") && method == "GET" -> detail(path.substringAfterLast('/'))?.let { 200 to it }
            ?: (404 to json("status" to 404, "title" to "Fehler", "detail" to "Termin nicht gefunden", "code" to "NOT_FOUND"))
        path == "calendar/overlay" -> 200 to overlay()
        path == "calendar/feeds" && method == "GET" -> 200 to feeds.map { it + mapOf("url" to null, "webcalUrl" to null) }
        path == "calendar/feeds" && method == "POST" -> 200 to createFeed(body)
        path.startsWith("calendar/feeds/") && method == "DELETE" -> {
            val id = path.removePrefix("calendar/feeds/")
            if (feeds.removeAll { it["id"] == id }) 204 to null
            else 404 to json("status" to 404, "title" to "Fehler", "detail" to "Adresse nicht gefunden", "code" to "NOT_FOUND")
        }
        path.startsWith("calendar/feeds/") && path.endsWith("/rotate") && method == "POST" -> {
            val id = path.removePrefix("calendar/feeds/").removeSuffix("/rotate")
            val index = feeds.indexOfFirst { it["id"] == id }
            if (index < 0) {
                404 to json("status" to 404, "title" to "Fehler", "detail" to "Adresse nicht gefunden", "code" to "NOT_FOUND")
            } else {
                feeds[index] = feeds[index] + address() + mapOf("lastAccessAt" to null)
                200 to feeds[index]
            }
        }
        path.startsWith("calendar/preferences/") -> {
            val key = path.substringAfter("calendar/preferences/")
            if (key.startsWith("category:")) {
                body.bool("hidden")?.let { hidden -> categories.firstOrNull { it.id == key.removePrefix("category:").lowercase() }?.hidden = hidden }
            } else if (key.startsWith("layer:")) {
                val layer = key.removePrefix("layer:")
                body.bool("hidden")?.let { layerHidden[layer] = it }
                if (layer == "planning") body.str("filter")?.let { planningFilter = it }
            } else {
                body.bool("hidden")?.let { hidden -> calendars.firstOrNull { it.id == key.lowercase() }?.hidden = hidden }
            }
            204 to null
        }
        else -> null
    }

    // Abo-Adressen wie der Server: die Adresse nur in der Antwort auf Erzeugen und Neuerzeugen, in der Liste nie.
    private val feeds = mutableListOf<Map<String, Any?>>()

    private fun address(): Map<String, Any?> {
        val token = (Ids.v7() + Ids.v7()).replace("-", "").take(43)
        val path = "estrichone.example/api/v1/public/calendar-feeds/$token.ics"
        return mapOf("url" to "https://$path", "webcalUrl" to "webcal://$path")
    }

    private fun createFeed(body: JsonObject): Map<String, Any?> {
        val ids = body.strings("calendarIds").map { it.lowercase() }
        val planning = body.bool("includePlanning") == true
        val names = calendars.filter { it.id in ids }.map { it.name }
        val label = body.str("name")?.ifBlank { null }
        val feed = mapOf(
            "id" to Ids.v7(), "calendarId" to ids.firstOrNull(), "layer" to null,
            "name" to (label ?: (names + if (planning) listOf("Meine Einsätze") else emptyList()).joinToString(", ")),
            "createdAt" to ApiDate.format(java.time.Instant.now()), "lastAccessAt" to null, "calendarIds" to ids, "includePlanning" to planning,
            "label" to label, "calendarNames" to names,
        ) + address()
        feeds += feed
        return feed
    }

    private fun detail(id: String): Map<String, Any?>? {
        val event = events.firstOrNull { it["eventId"] == id.lowercase() } ?: return null
        return event + mapOf("id" to id.lowercase(), "participantUserIds" to emptyList<String>(), "crewIds" to emptyList<String>(),
            // Frühbesprechung als Serie an Werktagen (Montag bis Freitag).
            "recurrence" to if (event["isRecurring"] == true) mapOf("frequency" to "weekly", "interval" to 1, "weekdays" to CalendarRepeat.workdays)
            else mapOf("frequency" to "none", "interval" to 1),
            "exceptionDates" to emptyList<String>(), "seriesId" to null, "externalAttendees" to emptyList<String>())
    }

    private fun overlay(): Map<String, Any?> {
        val base = today()
        val items = mutableListOf<Map<String, Any?>>()
        for (offset in -40L..70L) {
            val day = base.plusDays(offset)
            if (day.dayOfWeek == DayOfWeek.SATURDAY || day.dayOfWeek == DayOfWeek.SUNDAY) continue
            fun time(hour: Int) = LocalTimes.format(day.atTime(hour, 0))
            items += mapOf("layer" to "planning", "id" to id(3100 + offset.toInt()), "title" to "2026-090 Halle Gewerbering",
                "subtitle" to "Kolonne Huber, Fließestrich einbringen", "day" to day.toString(), "start" to time(7), "end" to time(15), "allDay" to false,
                "color" to "#0064D9", "bauakteId" to DemoData.HALLE, "bauakteNumber" to "2026-090", "bauakteTitle" to "Halle Gewerbering",
                "address" to "Gewerbering 3, 84030 Ergolding", "crewName" to "Kolonne Huber",
                "people" to listOf(mapOf("id" to userId, "name" to "Max Huber"), mapOf("id" to "0193a1b2-de00-7000-8000-000000004002", "name" to "Lukas Brandl")),
                "resources" to listOf("Sprinter", "Estrichpumpe 1"), "activity" to "Fließestrich einbringen", "kind" to "screed", "mine" to true,
                "editable" to true, "startTime" to "07:00:00", "endTime" to "15:00:00")
            if (offset % 2 == 0L) {
                items += mapOf("layer" to "planning", "id" to id(4100 + offset.toInt()), "title" to "2026-094 Wohnanlage Am Bach",
                    "subtitle" to "Kolonne Maier, Dämmung verlegen", "day" to day.toString(), "start" to time(7), "end" to time(12), "allDay" to false,
                    "color" to "#188918", "mine" to false, "editable" to true, "startTime" to "07:00:00", "endTime" to "12:00:00")
            }
            if (offset in 0L..4L) {
                items += mapOf("layer" to "absences", "id" to id(5100 + offset.toInt()), "title" to "Urlaub Lukas Brandl", "day" to day.toString(),
                    "start" to time(0), "end" to LocalTimes.format(day.plusDays(1).atStartOfDay()), "allDay" to true, "color" to "#8396A8", "mine" to false)
            }
        }
        return mapOf("from" to base.minusDays(40).toString(), "to" to base.plusDays(70).toString(), "planningFilter" to "all", "planningAvailable" to true,
            "absencesAvailable" to true, "items" to items, "holidays" to emptyList<Any>())
    }

    /** Operationen der Synchronisation; Rückgabe: Stand des Termins (oder `null`). */
    fun apply(type: String, id: String, payload: JsonObject): Map<String, Any?>? {
        when (type) {
            "calendarEvent.save" -> {
                events.removeAll { it["eventId"] == id && it["isRecurring"] != true }
                val series = payload.str("seriesId")?.lowercase()
                val occurrence = payload.str("occurrenceDate")
                if (series != null && occurrence != null) events.removeAll { it["eventId"] == series && it["occurrenceDate"] == occurrence }
                val info = calendars.firstOrNull { it.id == payload.str("calendarId")?.lowercase() } ?: calendars[0]
                counter++
                events += categoryFields(payload.str("categoryId")).apply {
                    putAll(mapOf(
                    "eventId" to id, "occurrenceDate" to null, "start" to payload.str("start"), "end" to payload.str("end"),
                    "allDay" to (payload.bool("allDay") ?: false), "title" to (payload.str("title") ?: "Termin"), "location" to payload.str("location"),
                    "description" to payload.str("description"), "kind" to (payload.str("kind") ?: "appointment"), "color" to null, "calendarId" to info.id,
                    "calendarName" to info.name, "calendarColor" to info.color, "isRecurring" to false, "canEdit" to true, "participants" to emptyList<Any>(),
                    "crews" to emptyList<Any>(), "people" to emptyList<Any>(), "bauakteId" to null, "version" to counter, "myResponse" to null,
                    "externalAttendeeCount" to 0, "reminderMinutes" to payload["reminderMinutes"],
                )) }
                return detail(id)
            }
            "calendarEvent.delete" -> {
                val occurrence = payload.str("occurrence")
                when (payload.str("scope")) {
                    "occurrence" -> events.removeAll { it["eventId"] == id && it["occurrenceDate"] == occurrence }
                    "following" -> events.removeAll { it["eventId"] == id && ((it["occurrenceDate"] as? String) ?: "") >= (occurrence ?: "") }
                    else -> events.removeAll { it["eventId"] == id }
                }
                return null
            }
            "calendarEvent.respond" -> {
                events.filter { it["eventId"] == id }.forEach { it["myResponse"] = payload.str("response") }
                return detail(id)
            }
        }
        return null
    }
}
