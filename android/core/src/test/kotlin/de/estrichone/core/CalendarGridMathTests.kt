package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime

/** Randfälle des Zeitrasters wie in EstrichCore (CalendarGridMathTests.swift): kein NaN, kein Index außerhalb, keine doppelten Schlüssel. */
@DisplayName("Kalender: Rechenwerk des Zeitrasters")
class CalendarGridMathTests {
    private fun entry(id: String, start: String, end: String, allDay: Boolean = false) =
        CalendarEntry(id, id, null, LocalDateTime.parse(start), LocalDateTime.parse(end), allDay, "#0A6ED1")

    private fun occurrence(id: String, start: String, end: String, title: String = "Termin", occurrenceDate: String? = null, masked: Boolean = false) =
        CalendarOccurrence(eventId = id, occurrenceDate = occurrenceDate, start = start, end = end, title = title, calendarId = "c1", masked = masked)

    private fun checkPlacements(placements: List<CalendarDayLayout.Placement>) {
        assertEquals(placements.size, placements.map { it.id }.toSet().size)
        placements.forEach {
            assertTrue(it.startMinute in 0..it.endMinute && it.endMinute <= 24 * 60)
            assertTrue(it.leadingFraction >= 0f && it.widthFraction > 0f && it.leadingFraction + it.widthFraction <= 1.0001f)
        }
    }

    @Test
    fun `Stundenhöhe und Zoom bleiben im Bereich, auch bei 0, NaN und unendlich`() {
        assertEquals(56f, CalendarGridMath.clampedHourHeight(56f))
        assertEquals(32f, CalendarGridMath.clampedHourHeight(0f))
        assertEquals(32f, CalendarGridMath.clampedHourHeight(-4f))
        assertEquals(120f, CalendarGridMath.clampedHourHeight(900f))
        assertEquals(56f, CalendarGridMath.clampedHourHeight(Float.NaN))
        assertEquals(56f, CalendarGridMath.clampedHourHeight(Float.POSITIVE_INFINITY))
        assertEquals(120f, CalendarGridMath.zoomed(56f, 10f))
        assertEquals(32f, CalendarGridMath.zoomed(56f, 0.01f))
        assertEquals(56f, CalendarGridMath.zoomed(56f, Float.NaN))
        assertEquals(56f, CalendarGridMath.zoomed(56f, 0f))
    }

    @Test
    fun `Raster und Tage beim Ziehen werfen nie (roundToInt auf NaN)`() {
        assertEquals(30, CalendarGridMath.snapped(28f, 56f))
        assertEquals(0, CalendarGridMath.snapped(0f, 0f))
        assertEquals(0, CalendarGridMath.snapped(10f, Float.NaN))
        assertEquals(0, CalendarGridMath.snapped(Float.NaN, 56f))
        assertEquals(2 * 24 * 60, CalendarGridMath.snapped(1e30f, 1f))
        assertEquals(-15, CalendarGridMath.snapped(-8f))
        assertEquals(0, CalendarGridMath.dayShift(0f, 0f, 2, 7))
        assertEquals(0, CalendarGridMath.dayShift(Float.NaN, 50f, 2, 7))
        assertEquals(2, CalendarGridMath.dayShift(120f, 50f, 2, 7))
        assertEquals(1, CalendarGridMath.dayShift(1000f, 50f, 5, 7))
        assertEquals(-2, CalendarGridMath.dayShift(-1000f, 50f, 2, 7))
        assertEquals(0, CalendarGridMath.dayShift(100f, 50f, 9, 7))
        assertEquals(0, CalendarGridMath.minuteAt(10f, 0f))
        assertEquals(24 * 60 - 1, CalendarGridMath.minuteAt(1e9f, 56f))
        assertEquals(0, CalendarGridMath.minuteAt(-30f, 56f))
    }

    @Test
    fun `Verschieben, Dauer und erste Stunde`() {
        val start = LocalDateTime.parse("2026-03-27T10:00")
        val end = LocalDateTime.parse("2026-03-27T11:00")
        assertEquals(LocalDateTime.parse("2026-03-29T10:30") to LocalDateTime.parse("2026-03-29T11:30"), CalendarGridMath.shifted(start, end, 2, 30))
        assertNull(CalendarGridMath.shifted(start, end, 0, 0))
        assertEquals(end.plusMinutes(15) to end.plusMinutes(15), CalendarGridMath.shifted(end, start, 0, 15))
        assertEquals(start.plusMinutes(15), CalendarGridMath.resizedEnd(start, end, -300))
        assertEquals(end.plusMinutes(30), CalendarGridMath.resizedEnd(start, end, 30))
        assertNull(CalendarGridMath.resizedEnd(start, end, 0))
        assertNull(CalendarGridMath.resizedEnd(start, start.plusMinutes(15), -15))
        val week = CalendarDayLayout.week(LocalDate.of(2026, 12, 16))
        assertEquals(7, CalendarGridMath.startHour(week, LocalDateTime.parse("2026-12-16T13:30")))
        assertEquals(5, CalendarGridMath.startHour(week, LocalDateTime.parse("2026-12-16T06:30")))
        assertEquals(11, CalendarGridMath.startHour(week, LocalDateTime.parse("2026-12-16T19:00"), visibleHours = 10))
        assertEquals(0, CalendarGridMath.startHour(week, LocalDateTime.parse("2026-12-16T22:00"), visibleHours = 30))
        assertEquals(0, CalendarGridMath.startHour(week, LocalDateTime.parse("2026-12-16T00:20")))
        assertEquals(16, CalendarGridMath.startHour(week, LocalDateTime.parse("2026-12-16T23:30")))
        assertEquals(7, CalendarGridMath.startHour(week, LocalDateTime.parse("2026-12-22T09:00")))
        assertTrue(CalendarGridMath.isCompact(50f))
        assertFalse(CalendarGridMath.isCompact(110f))
    }

    @Test
    fun `Raster mit 0 Minuten, Ende vor Beginn, kurz vor Mitternacht, doppelten und vielen parallelen Terminen`() {
        val day = LocalDate.of(2026, 11, 4)
        val zero = entry("null", "2026-11-04T09:00", "2026-11-04T09:00")
        val late = entry("spät", "2026-11-04T23:50", "2026-11-04T23:50")
        val reversed = CalendarEntry.of(occurrence("r", "2026-11-04T12:00", "2026-11-04T11:00"))!!
        assertEquals(reversed.start, reversed.end)
        val simple = CalendarDayLayout.layout(listOf(zero, zero, late, reversed), day, 2)
        checkPlacements(simple)
        assertEquals(1, simple.count { it.id == "null" })
        assertEquals(1440, simple.first { it.id == "spät" }.endMinute)

        val many = (0 until 12).map { entry("p$it", "2026-11-04T08:00", "2026-11-04T10:00") } +
            (0 until 6).map { entry("k$it", "2026-11-04T09:00", "2026-11-04T09:45") }
        listOf(1, 2, 3, 4, Int.MAX_VALUE).forEach { columns ->
            val placements = CalendarDayLayout.layout(many, day, columns)
            checkPlacements(placements)
            assertEquals(many.size, (placements.filter { !it.isMore }.map { it.id } + placements.flatMap { it.more }).toSet().size)
        }
        assertEquals(2, CalendarDayLayout.maxColumns(Float.NaN))
        assertEquals(2, CalendarDayLayout.maxColumns(0f))
        assertEquals(CalendarDayLayout.MAXIMUM_COLUMNS, CalendarDayLayout.maxColumns(1e9f))
    }

    @Test
    fun `Ganztägig über mehrere Tage mit „+n“, ungültige Balken ohne Absturz`() {
        val days = CalendarDayLayout.week(LocalDate.of(2026, 11, 4))
        val entries = listOf(
            entry("Urlaub", "2026-11-02T00:00", "2026-11-07T00:00", allDay = true),
            entry("Messe", "2026-11-03T00:00", "2026-11-05T00:00", allDay = true),
            entry("Feier", "2026-11-04T00:00", "2026-11-05T00:00", allDay = true),
            entry("Nacht", "2026-11-04T22:00", "2026-11-05T02:00"),
        )
        val bars = CalendarDayLayout.bars(entries, days)
        val (visible, hidden) = CalendarDayLayout.visibleBars(bars, days.size, 2)
        assertEquals(days.size, hidden.size)
        days.indices.forEach { index ->
            assertEquals(bars.count { it.first <= index && it.last >= index }, visible.count { it.first <= index && it.last >= index } + hidden[index])
        }
        val broken = listOf(CalendarDayLayout.Bar("a", 5, 2, 0), CalendarDayLayout.Bar("b", -3, 30, 4), CalendarDayLayout.Bar("c", 9, 12, 0))
        val (safe, _) = CalendarDayLayout.visibleBars(broken, 7, 0)
        assertTrue(safe.all { it.first in 0..it.last && it.last <= 6 })
        assertTrue(safe.none { it.id == "c" })
        assertTrue(CalendarDayLayout.visibleBars(broken, 0, 3).second.isEmpty())
    }

    @Test
    fun `Auswahl und doppelte Kennungen nach dem Verschieben`() {
        val id = "0b0e3c7a-0000-4000-8000-000000000001"
        val older = CalendarSnapshot(emptyList(), emptyList(), listOf(occurrence(id, "2026-12-16T09:00", "2026-12-16T10:00", "vorher")), null,
            "2026-11-30", "2027-01-10", Instant.ofEpochSecond(100), true)
        val newer = older.copy(events = listOf(occurrence(id, "2026-12-17T11:00", "2026-12-17T12:00", "nachher")), from = "2026-12-28",
            to = "2027-02-07", loadedAt = Instant.ofEpochSecond(200))
        val merged = CalendarPaging.merge(listOf(older, newer))!!
        assertEquals(listOf("nachher"), merged.events.map { it.title })
        val doubled = older.copy(events = listOf(occurrence(id, "2026-12-16T09:00", "2026-12-16T10:00"), occurrence(id, "2026-12-17T09:00", "2026-12-17T10:00")))
        assertEquals(1, doubled.entries().size)

        val series = "0b0e3c7a-0000-4000-8000-000000000002"
        val tuesday = CalendarEntry.of(occurrence(series, "2026-11-03T09:00", "2026-11-03T10:00", "alt", "2026-11-03"))!!
        val reloaded = listOf(CalendarEntry.of(occurrence(series, "2026-11-03T09:00", "2026-11-03T10:00", "neu", "2026-11-03"))!!)
        assertEquals("neu", CalendarSelection.current(tuesday, reloaded).title)
        assertEquals("alt", CalendarSelection.current(tuesday, emptyList()).title)
        val busy = CalendarEntry.of(occurrence(id, "2026-11-04T09:00", "2026-11-04T10:00", " ", masked = true))!!
        assertEquals("Beschäftigt", CalendarSelection.title(busy))
        assertEquals(listOf("a", "b"), listOf(entry("a", "2026-12-16T09:00", "2026-12-16T10:00"), entry("a", "2026-12-17T09:00", "2026-12-17T10:00"),
            entry("b", "2026-12-16T09:00", "2026-12-16T10:00")).uniqueEntries().map { it.id })
    }

    @Test
    fun `Kurztitel für schmale Spalten ohne Bauakten-Nummer`() {
        fun planning(title: String, number: String? = null, site: String? = null) = CalendarEntry.of(
            CalendarOverlayItem(layer = "planning", id = "p1", title = title, day = "2026-12-16", start = "2026-12-16T00:00", end = "2026-12-17T00:00",
                allDay = true, bauakteNumber = number, bauakteTitle = site))!!
        assertEquals("Halle Gewerbering", CalendarSelection.shortTitle(planning("2026-090 Halle Gewerbering", "2026-090")))
        assertEquals("Halle Gewerbering", CalendarSelection.shortTitle(planning("2026-090: Halle Gewerbering", "2026-090")))
        assertEquals("Wohnanlage Am Bach", CalendarSelection.shortTitle(planning("2026-094 Wohnanlage Am Bach")))
        assertEquals("Halle Gewerbering", CalendarSelection.shortTitle(planning("2026-090", "2026-090", "Halle Gewerbering")))
        assertEquals("2026-090", CalendarSelection.shortTitle(planning("2026-090", "2026-090")))
        assertEquals("Halle Gewerbering", CalendarSelection.shortTitle(planning("Halle Gewerbering", "2026-090")))
        assertEquals("Termin", CalendarSelection.shortTitle(planning("  ", "2026-090")))
        assertEquals("2026-12 Jahresabschluss", CalendarSelection.shortTitle(entry("2026-12 Jahresabschluss", "2026-12-16T09:00", "2026-12-16T10:00")))
        val visit = CalendarEntry.of(occurrence("e1", "2026-12-16T09:00", "2026-12-16T10:00", "2026-041 Abnahme Estrich EG").copy(bauakteNumber = "2026-041"))!!
        assertEquals("Abnahme Estrich EG", CalendarSelection.shortTitle(visit))
    }

    @Test
    fun `Uhrzeit in den Blöcken nicht in der Woche auf dem Handy`() {
        assertFalse(CalendarGridMath.showsTime(7, phone = true))
        assertFalse(CalendarGridMath.showsTime(5, phone = true))
        assertTrue(CalendarGridMath.showsTime(3, phone = true))
        assertTrue(CalendarGridMath.showsTime(1, phone = true))
        assertTrue(CalendarGridMath.showsTime(7, phone = false))
    }

    @Test
    fun `Gemeinsamer Schriftfaktor bis 80 Prozent, ungültige Werte ergeben 1`() {
        assertEquals(1f, CalendarGridMath.fittedScale(40f, 60f))
        assertEquals(0.9f, CalendarGridMath.fittedScale(50f, 45f))
        assertEquals(0.8f, CalendarGridMath.fittedScale(100f, 40f))
        assertEquals(1f, CalendarGridMath.fittedScale(0f, 40f))
        assertEquals(1f, CalendarGridMath.fittedScale(Float.NaN, 40f))
        assertEquals(1f, CalendarGridMath.fittedScale(50f, 0f))
    }
}
