package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.LocalDate
import java.time.LocalDateTime

@DisplayName("Kalender: Spalten, Text, Monat und Gesten")
class CalendarColumnsTests {
    private fun entry(id: String, start: String, end: String, allDay: Boolean = false) =
        CalendarEntry(id, id, null, LocalDateTime.parse(start), LocalDateTime.parse(end), allDay, "#0A6ED1")

    private val day = LocalDate.of(2026, 12, 18)

    private fun check(tiles: List<CalendarColumns.Tile>, width: Float) {
        assertEquals(tiles.size, tiles.map { it.id }.toSet().size)
        tiles.forEach { tile ->
            assertTrue(tile.leading.isFinite() && tile.width.isFinite())
            assertTrue(tile.leading >= 0f && tile.width >= 0f)
            assertTrue(tile.leading + tile.width <= width + 0.001f)
            assertTrue(tile.startMinute >= 0 && tile.endMinute <= 24 * 60 && tile.startMinute < tile.endMinute)
        }
    }

    @Test
    fun `Spalten nebeneinander, später freie Spalte wird mitgenutzt`() {
        val entries = listOf(
            entry("lang", "2026-12-18T08:00", "2026-12-18T12:00"),
            entry("kurz", "2026-12-18T09:00", "2026-12-18T10:00"),
            entry("später", "2026-12-18T10:30", "2026-12-18T11:00"),
            entry("allein", "2026-12-18T14:00", "2026-12-18T15:00"),
        )
        val tiles = CalendarColumns.layout(entries, day, 300f, 64f)
        check(tiles, 300f)
        val byId = tiles.associateBy { it.id }
        assertEquals(300f, byId.getValue("allein").width)
        assertEquals(150f, byId.getValue("lang").width)
        assertEquals(150f, byId.getValue("kurz").leading)
        assertEquals(150f, byId.getValue("später").leading)
        assertTrue(tiles.none { it.stacked })
    }

    @Test
    fun `Fünf gleichzeitige in schmaler Spalte gestaffelt mit Mindestbreite, keine Sammelkachel`() {
        val entries = (0 until 5).map { entry("t$it", "2026-12-18T09:00", "2026-12-18T10:00") }
        val minimum = CalendarColumns.minimumWidth(50f)
        assertEquals(30f, minimum)
        val tiles = CalendarColumns.layout(entries, day, 50f, minimum)
        check(tiles, 50f)
        assertEquals(5, tiles.size)
        assertTrue(tiles.all { it.width == 30f })
        assertEquals(listOf(0f, 5f, 10f, 15f, 20f), tiles.map { it.leading })
        assertEquals(4, tiles.count { it.stacked })
        // Text nur im sichtbaren Teil: unten liegende bis zur nächsten Kachel, die oberste ganz.
        assertEquals(listOf(5f, 5f, 5f, 5f, 30f), tiles.map { it.textWidth })
        val wide = CalendarColumns.layout(entries, day, 345f, CalendarColumns.minimumWidth(345f))
        assertTrue(wide.all { !it.stacked && kotlin.math.abs(it.width - 69f) < 0.001f && it.textWidth == it.width })
        assertEquals(64f, CalendarColumns.minimumWidth(345f))
        assertEquals(20f, CalendarColumns.minimumWidth(20f))
        assertEquals(0f, CalendarColumns.minimumWidth(Float.NaN))
    }

    @Test
    fun `Randfälle ohne Absturz`() {
        val entries = listOf(
            entry("a", "2026-12-18T09:00", "2026-12-18T09:00"),
            entry("a", "2026-12-18T09:00", "2026-12-18T10:00"),
            entry("spät", "2026-12-18T23:50", "2026-12-19T00:00"),
            entry("ganztägig", "2026-12-18T00:00", "2026-12-19T00:00", allDay = true),
        )
        for (width in listOf(0f, -10f, Float.NaN, Float.POSITIVE_INFINITY, 300f)) {
            val tiles = CalendarColumns.layout(entries, day, width, 64f)
            assertEquals(2, tiles.size)
            assertTrue(tiles.all { it.leading.isFinite() && it.width.isFinite() && it.width >= 0f })
        }
        assertEquals(24 * 60, CalendarColumns.layout(entries, day, 300f, 64f).first { it.id == "spät" }.endMinute)
    }

    @Test
    fun `Text aus ganzen Wörtern, sonst nur Farbe`() {
        val measure: (String) -> Float = { it.length * 6f }
        assertEquals(CalendarTextFit.Result.ColorOnly, CalendarTextFit.fit("Baubesprechung Neubau Kita", 50f, 4, measure))
        assertEquals(listOf("Wartung", "Estrichpumpe"), CalendarTextFit.fit("Wartung Estrichpumpe", 72f, 3, measure).lines)
        assertEquals(listOf("Angebot", "Wohnanlage"), CalendarTextFit.fit("Angebot Wohnanlage besprechen", 66f, 2, measure).lines)
        assertEquals(listOf("Halle"), CalendarTextFit.fit("Halle Gewerbering", 40f, 3, measure).lines)
        val scaled = CalendarTextFit.fit("Zahnarzt", 44f, 1, measure) as CalendarTextFit.Result.Lines
        assertEquals(listOf("Zahnarzt"), scaled.lines)
        assertTrue(scaled.scale < 1f && scaled.scale >= 0.85f)
        assertEquals(listOf("Abnahme EG"), CalendarTextFit.fit("Abnahme EG", 200f, 1, measure).lines)
        assertEquals(CalendarTextFit.Result.ColorOnly, CalendarTextFit.fit("", 100f, 2, measure))
        assertEquals(CalendarTextFit.Result.ColorOnly, CalendarTextFit.fit("Text", Float.NaN, 2, measure))
        assertEquals(CalendarTextFit.Result.ColorOnly, CalendarTextFit.fit("Text", 100f, 0, measure))
        val title = "Estrichabnahme Bürogebäude Nordring mit Bauherr"
        val words = title.split(' ').toSet()
        var width = 10f
        while (width <= 200f) {
            CalendarTextFit.fit(title, width, 3, measure).lines.forEach { line ->
                assertTrue(line.split(' ').all { it in words })
                assertTrue(measure(line) * 0.85f <= width + 0.001f)
            }
            width += 7f
        }
    }

    @Test
    fun `Monat mit Wochenzeilen nach Bedarf und Terminzeilen je Zelle`() {
        assertEquals(4, CalendarMonthLayout.weekCount(LocalDate.of(2027, 2, 10)))
        assertEquals(5, CalendarMonthLayout.weekCount(LocalDate.of(2026, 12, 18)))
        assertEquals(6, CalendarMonthLayout.weekCount(LocalDate.of(2027, 8, 1)))
        val days = CalendarMonthLayout.days(LocalDate.of(2026, 12, 18))
        assertEquals(35, days.size)
        assertEquals(LocalDate.of(2026, 11, 30), days.first())
        assertEquals(3, CalendarMonthLayout.lanes(80f, 22f, 16f))
        assertEquals(1, CalendarMonthLayout.lanes(10f, 22f, 16f))
        assertEquals(1, CalendarMonthLayout.lanes(Float.NaN, 22f, 16f))
        assertEquals(8, CalendarMonthLayout.lanes(900f, 22f, 16f))
        val entries = (0 until 5).map { entry("m$it", "2026-12-18T0${it + 1}:00", "2026-12-18T0${it + 2}:00") }
        val week = (0L until 7L).map { LocalDate.of(2026, 12, 14).plusDays(it) }
        val (visible, hidden) = CalendarDayLayout.visibleBars(CalendarDayLayout.bars(entries, week), 7, 3)
        assertEquals(2, visible.size)
        assertEquals(3, hidden[4])
    }

    @Test
    fun `Index je Tag`() {
        val entries = listOf(
            entry("spät", "2026-12-18T15:00", "2026-12-18T16:00"),
            entry("früh", "2026-12-18T08:00", "2026-12-18T09:00"),
            entry("früh", "2026-12-18T08:00", "2026-12-18T09:00"),
            entry("messe", "2026-12-18T00:00", "2026-12-20T00:00", allDay = true),
        )
        val index = CalendarDayIndex(entries)
        assertEquals(listOf("messe", "früh", "spät"), index.on(day).map { it.id })
        assertEquals(listOf("messe"), index.on(day.plusDays(1)).map { it.id })
        assertTrue(index.on(day.plusDays(2)).isEmpty())
        assertEquals(listOf("messe", "früh", "spät"), index.touching(listOf(day, day.plusDays(1))).map { it.id })
    }

    @Test
    fun `Blättern, Antippen, ganztägige Leiste, Stunden und Zoom`() {
        assertEquals(1, CalendarGridMath.pageDirection(-100f, -100f, 300f))
        assertEquals(-1, CalendarGridMath.pageDirection(100f, 100f, 300f))
        assertEquals(1, CalendarGridMath.pageDirection(-20f, -200f, 300f))
        assertEquals(0, CalendarGridMath.pageDirection(-20f, -30f, 300f))
        assertEquals(0, CalendarGridMath.pageDirection(Float.NaN, 0f, 300f))
        assertEquals(1, CalendarGridMath.pageDirection(-100f, Float.NaN, 300f))
        assertEquals(0, CalendarGridMath.pageDirection(-100f, -100f, 0f))

        assertEquals(9 * 60 + 30, CalendarGridMath.tapStart(9f * 60 + 41))
        assertEquals(0, CalendarGridMath.tapStart(-5f))
        assertEquals(23 * 60 + 45, CalendarGridMath.tapStart(2000f))
        assertEquals(0, CalendarGridMath.tapStart(Float.NaN))

        assertEquals(0 to false, CalendarGridMath.bannerRows(0, false))
        assertEquals(2 to false, CalendarGridMath.bannerRows(2, false))
        assertEquals(2 to true, CalendarGridMath.bannerRows(5, false))
        assertEquals(5 to true, CalendarGridMath.bannerRows(5, true))
        assertEquals(6 to true, CalendarGridMath.bannerRows(12, true))
        assertEquals(0 to false, CalendarGridMath.bannerRows(-3, true))

        assertEquals("07", CalendarGridMath.hourLabel(7, compact = true))
        assertEquals("07:00", CalendarGridMath.hourLabel(7, compact = false))
        assertEquals("23:00", CalendarGridMath.hourLabel(99, compact = false))

        assertEquals(CalendarGridMath.MAXIMUM_HOUR_HEIGHT, CalendarGridMath.zoomed(56f, 10f))
        assertEquals(CalendarGridMath.MINIMUM_HOUR_HEIGHT, CalendarGridMath.zoomed(56f, 0.01f))
        assertEquals(CalendarGridMath.DEFAULT_HOUR_HEIGHT, CalendarGridMath.zoomed(Float.NaN, Float.NaN))
    }
}
