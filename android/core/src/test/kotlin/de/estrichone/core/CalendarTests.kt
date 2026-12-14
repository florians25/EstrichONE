package de.estrichone.core

import kotlinx.coroutines.runBlocking
import okhttp3.OkHttpClient
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows
import java.io.IOException
import java.time.LocalDate
import java.time.LocalDateTime

@DisplayName("Kalender: Anordnung, Monatsraster, Eingaben, Ebenen und Outbox")
class CalendarTests {
    private val day = LocalDate.of(2026, 12, 14)

    private fun entry(id: String, from: String, to: String, allDay: Boolean = false, endDay: LocalDate = day) = CalendarEntry(
        id, id, null, day.atTime(java.time.LocalTime.parse(from)), endDay.atTime(java.time.LocalTime.parse(to)), allDay, "#0A6ED1",
    )

    @Test
    fun `Fünf gleichzeitige Termine nebeneinander, kurze mit Mindesthöhe`() {
        val five = (1..5).map { entry("t$it", "09:00", "10:00") }
        val short = entry("kurz", "13:00", "13:10")
        // Einsatz der Baustellenplanung über den ganzen Tag: Kopfzeile, nimmt im Raster keine Spalte weg.
        val site = entry("einsatz", "07:00", "15:00").copy(overlay = CalendarOverlayItem("planning", "p1", day = day.toString(), start = "x", end = "x"))
        assertTrue(site.inHeader)
        val placements = CalendarDayLayout.layout(five + short + site, day).associateBy { it.id }
        assertNull(placements["einsatz"])
        assertEquals((0..4).toSet(), five.map { placements[it.id]!!.column }.toSet())
        assertTrue(five.all { placements[it.id]!!.columns == 5 && placements[it.id]!!.widthFraction == 0.2f })
        val kurz = placements["kurz"]!!
        assertEquals(1, kurz.columns)
        assertEquals(13 * 60, kurz.startMinute)
        assertEquals(13 * 60 + CalendarDayLayout.MINIMUM_MINUTES, kurz.endMinute)
    }

    @Test
    fun `Termine werden nach rechts so breit wie möglich`() {
        val placements = CalendarDayLayout.layout(
            listOf(entry("lang", "08:00", "12:00"), entry("a", "08:00", "09:00"), entry("b", "08:00", "09:00"), entry("d", "09:00", "10:00")), day,
        ).associateBy { it.id }
        assertEquals(0, placements["lang"]!!.column)
        assertEquals(3, placements["d"]!!.columns)
        assertEquals(1, placements["d"]!!.column)
        assertEquals(2, placements["d"]!!.span)
        assertEquals(1, placements["a"]!!.span)
    }

    @Test
    fun `Monatsraster mit plus n weitere und ganztägige zuerst`() {
        val entries = listOf(entry("c", "11:00", "12:00"), entry("a", "08:00", "09:00"), entry("ganz", "00:00", "00:00", allDay = true, endDay = day.plusDays(1)),
            entry("b", "09:00", "10:00"), entry("d", "15:00", "16:00"))
        val (shown, more) = CalendarDayLayout.monthCell(entries, 3)
        assertEquals(listOf("ganz", "a"), shown.map { it.id })
        assertEquals(3, more)
        assertEquals(5 to 0, CalendarDayLayout.monthCell(entries, 5).let { it.first.size to it.second })
    }

    @Test
    fun `Mehrtägige Termine stehen in der Tagesleiste`() {
        val night = CalendarEntry("n", "Nachtschicht", null, day.atTime(20, 0), day.plusDays(1).atTime(6, 0), false, "#0A6ED1")
        assertTrue(night.isBanner)
        assertTrue(night.touches(day) && night.touches(day.plusDays(1)))
        assertFalse(night.touches(day.plusDays(2)))
        assertEquals("ab 20:00", night.timeText(day))
        assertEquals("bis 06:00", night.timeText(day.plusDays(1)))
        assertTrue(CalendarDayLayout.layout(listOf(night), day).isEmpty())
        assertEquals(LocalDate.of(2026, 11, 30) to LocalDate.of(2027, 1, 10), CalendarDayLayout.window(day))
    }

    @Test
    fun `Eingaben prüfen und ganztägig mit exklusivem Ende senden`() {
        val start = LocalDateTime.of(2026, 12, 14, 9, 0)
        val draft = CalendarEventDraft(calendarId = "k1", title = " Messe ", allDay = true, start = start, end = start.plusDays(1),
            recurrence = CalendarRecurrence("weekly"), expectedVersion = 3)
        assertNull(draft.validate())
        val payload = draft.payload()
        assertEquals("Messe", payload.str("title"))
        assertEquals("2026-12-14T00:00:00", payload.str("start"))
        assertEquals("2026-12-16T00:00:00", payload.str("end"))
        assertEquals("weekly", payload.obj("recurrence")?.str("frequency"))
        assertEquals(3L, payload.long("expectedVersion"))
        val single = draft.copy(scope = CalendarEditScope.Occurrence, seriesId = "s1", occurrenceDate = "2026-12-14").payload()
        assertNull(single["recurrence"])
        assertNull(single["expectedVersion"])
        assertEquals("s1", single.str("seriesId"))
        assertEquals("Bitte einen Titel eingeben.", draft.copy(title = " ").validate())
        assertEquals("Bitte einen Kalender wählen.", draft.copy(calendarId = null).validate())
        assertEquals("Das Ende liegt vor dem Beginn.", draft.copy(allDay = false, end = start.minusHours(1)).validate())
        assertEquals("1 Tag vorher", CalendarReminders.text(1440))
    }

    @Test
    fun `Demoserver laden, ein- und ausblenden, offline anlegen und später senden`() = runBlocking {
        val server = DemoServer()
        var offline = false
        val http = OkHttpClient.Builder().addInterceptor { chain -> if (offline) throw IOException("offline") else server.intercept(chain) }.build()
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(), http)
        api.signIn("m.huber", "demo", "Test")
        val store = LocalStore(MemoryStorage())
        val agenda = CalendarAgenda(store, api)
        val today = LocalDate.now(Dates.zone)
        val (from, to) = CalendarDayLayout.window(today)

        val loaded = agenda.load(from, to)!!
        assertTrue(loaded.isCurrent)
        assertEquals("Mein Kalender", loaded.writableCalendars.first().name)
        val todays = loaded.entries().filter { it.touches(today) }
        val titles = todays.map { it.title }
        assertTrue(titles.containsAll(listOf("Baubesprechung Neubau Kita", "Aufmaß Hallenboden", "Kundentermin Musterhaus", "Lieferung Fließestrich",
            "Telefonat Architekturbüro", "Fachmesse Bodenbau")))
        assertTrue(CalendarDayLayout.layout(todays, today).first { it.id.contains("1005") }.columns == 5)
        // Ebenen: Abwesenheiten ausgeblendet, Baustellenplanung nur eigene Einsätze.
        assertFalse(loaded.entries().any { it.overlay?.layer == "absences" })
        assertFalse(loaded.entries().any { it.title == "2026-094 Wohnanlage Am Bach" })

        offline = true
        agenda.setPlanningFilter("all")
        agenda.setHidden(false, "layer:absences")
        agenda.setHidden(true, "0193a1b2-ca00-7000-8000-000000000003")
        val cached = agenda.load(from, to)!!
        assertFalse(cached.isCurrent)
        assertTrue(cached.entries().any { it.title == "2026-094 Wohnanlage Am Bach" })
        assertTrue(cached.entries().any { it.overlay?.layer == "absences" })
        assertFalse(cached.entries().any { it.title == "Kundentermin Musterhaus" })
        assertEquals(3, agenda.preferences().size)

        val start = today.atTime(18, 0)
        assertThrows<CalendarDraftException> { agenda.save(CalendarEventDraft(calendarId = null, title = "x", start = start, end = start)) }
        val id = agenda.save(CalendarEventDraft(calendarId = "0193a1b2-ca00-7000-8000-000000000001", title = "Elternabend", start = start,
            end = start.plusHours(1)))
        agenda.delete("0193a1b2-ca00-7000-8000-000000001006")
        val local = agenda.load(from, to)!!
        assertTrue(local.entries().any { it.title == "Elternabend" })
        assertFalse(local.entries().any { it.title == "Werkstatt Sprinter" })
        assertEquals(setOf(id.lowercase(), "0193a1b2-ca00-7000-8000-000000001006"), agenda.pendingEventIds())
        assertEquals("Elternabend", CalendarEventDetail.of(local.events.first { it.eventId == id.lowercase() }).title)

        offline = false
        assertEquals(SyncOutcome.Completed, SyncEngine(store, ApiSyncTransport(api), MemoryFileVault()).synchronize())
        assertTrue(agenda.pendingEventIds().isEmpty())
        val synced = agenda.load(from, to)!!
        assertTrue(synced.isCurrent)
        assertTrue(agenda.preferences().isEmpty())
        assertTrue(synced.entries().any { it.title == "Elternabend" && it.occurrence?.canEdit == true })
        assertFalse(synced.entries().any { it.title == "Werkstatt Sprinter" })
        assertFalse(synced.entries().any { it.title == "Kundentermin Musterhaus" })
        assertTrue(synced.entries().any { it.overlay?.layer == "absences" })
        assertNotNull(agenda.detail(id))
    }
}
