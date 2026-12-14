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
    private val layerHidden = mutableMapOf("planning" to false, "absences" to true)
    private var planningFilter = "mine"
    private val events = mutableListOf<MutableMap<String, Any?>>()
    private var counter = 100

    init {
        val base = today()
        fun at(offset: Long, hour: Int, minute: Int = 0): LocalDateTime = base.plusDays(offset).atTime(hour, minute)
        // Heute: fünf Termine zur selben Zeit, dazu die Messe ganztägig über zwei Tage.
        add(1, "Baubesprechung Neubau Kita", at(0, 8), at(0, 9, 30), 2, location = "Baustelle Kita Sonnenhof")
        add(2, "Aufmaß Hallenboden", at(0, 8, 30), at(0, 10), 1, location = "Gewerbering 3, Ergolding")
        add(3, "Kundentermin Musterhaus", at(0, 9), at(0, 10), 3, location = "Musterstraße 12, Landshut", response = "needsAction")
        add(4, "Lieferung Fließestrich", at(0, 9), at(0, 11), 5)
        add(5, "Telefonat Architekturbüro", at(0, 9, 30), at(0, 10, 30), 1)
        add(6, "Werkstatt Sprinter", at(0, 13), at(0, 14), 4)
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
                    response: String? = null, recurring: String? = null) {
        val info = calendars[calendar - 1]
        events += mutableMapOf(
            "eventId" to id(1000 + number), "occurrenceDate" to recurring, "start" to LocalTimes.format(start), "end" to LocalTimes.format(end),
            "allDay" to allDay, "title" to title, "location" to location, "description" to null, "kind" to "appointment", "color" to null,
            "calendarId" to info.id, "calendarName" to info.name, "calendarColor" to info.color, "isRecurring" to (recurring != null),
            "canEdit" to info.canEdit, "participants" to emptyList<Any>(), "crews" to emptyList<Any>(), "people" to emptyList<Any>(), "bauakteId" to null,
            "version" to 1, "myResponse" to response, "externalAttendeeCount" to 0, "reminderMinutes" to listOf(15),
        )
    }

    fun handle(method: String, path: String, body: JsonObject): Pair<Int, Any?>? = when {
        path == "calendar/calendars" -> 200 to calendars.mapIndexed { index, info ->
            mapOf("id" to info.id, "name" to info.name, "description" to null, "color" to info.color, "kind" to info.kind,
                "ownerUserId" to if (info.kind == "personal") userId else null, "sortOrder" to index, "isActive" to true, "canEdit" to info.canEdit,
                "version" to 1, "access" to if (info.canEdit) "edit" else "read", "hidden" to info.hidden)
        }
        path == "calendar/layers" -> 200 to listOf(
            mapOf("key" to "planning", "name" to "Baustellenplanung", "color" to "#E9730C", "hidden" to layerHidden["planning"], "filter" to planningFilter,
                "available" to true, "canSeeAll" to true),
            mapOf("key" to "absences", "name" to "Abwesenheiten", "color" to "#8396A8", "hidden" to layerHidden["absences"], "filter" to null,
                "available" to true, "canSeeAll" to true),
        )
        path == "calendar/events" && method == "GET" -> 200 to events
        path.startsWith("calendar/events/") && method == "GET" -> detail(path.substringAfterLast('/'))?.let { 200 to it }
            ?: (404 to json("status" to 404, "title" to "Fehler", "detail" to "Termin nicht gefunden", "code" to "NOT_FOUND"))
        path == "calendar/overlay" -> 200 to overlay()
        path.startsWith("calendar/preferences/") -> {
            val key = path.substringAfter("calendar/preferences/")
            if (key.startsWith("layer:")) {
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

    private fun detail(id: String): Map<String, Any?>? {
        val event = events.firstOrNull { it["eventId"] == id.lowercase() } ?: return null
        return event + mapOf("id" to id.lowercase(), "participantUserIds" to emptyList<String>(), "crewIds" to emptyList<String>(),
            "recurrence" to mapOf("frequency" to if (event["isRecurring"] == true) "weekly" else "none", "interval" to 1),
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
                "color" to "#E9730C", "bauakteId" to DemoData.HALLE, "bauakteNumber" to "2026-090", "bauakteTitle" to "Halle Gewerbering",
                "address" to "Gewerbering 3, 84030 Ergolding", "crewName" to "Kolonne Huber",
                "people" to listOf(mapOf("id" to userId, "name" to "Max Huber"), mapOf("id" to "0193a1b2-de00-7000-8000-000000004002", "name" to "Lukas Brandl")),
                "resources" to listOf("Sprinter", "Estrichpumpe 1"), "activity" to "Fließestrich einbringen", "kind" to "screed", "mine" to true)
            if (offset % 2 == 0L) {
                items += mapOf("layer" to "planning", "id" to id(4100 + offset.toInt()), "title" to "2026-094 Wohnanlage Am Bach",
                    "subtitle" to "Kolonne Maier, Dämmung verlegen", "day" to day.toString(), "start" to time(7), "end" to time(12), "allDay" to false,
                    "color" to "#E9730C", "mine" to false)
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
                events += mutableMapOf(
                    "eventId" to id, "occurrenceDate" to null, "start" to payload.str("start"), "end" to payload.str("end"),
                    "allDay" to (payload.bool("allDay") ?: false), "title" to (payload.str("title") ?: "Termin"), "location" to payload.str("location"),
                    "description" to payload.str("description"), "kind" to (payload.str("kind") ?: "appointment"), "color" to null, "calendarId" to info.id,
                    "calendarName" to info.name, "calendarColor" to info.color, "isRecurring" to false, "canEdit" to true, "participants" to emptyList<Any>(),
                    "crews" to emptyList<Any>(), "people" to emptyList<Any>(), "bauakteId" to null, "version" to counter, "myResponse" to null,
                    "externalAttendeeCount" to 0, "reminderMinutes" to payload["reminderMinutes"],
                )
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
