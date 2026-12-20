package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.LocalDate
import java.time.LocalDateTime
import kotlin.random.Random

/** Überlappende Kacheln im Zeitraster wie in EstrichCore (CalendarOverlapTests.swift). */
@DisplayName("Kalender: überlappende Kacheln")
class CalendarOverlapTests {
    private fun span(id: String, start: String, end: String): CalendarOverlap.Span {
        fun minutes(text: String) = text.substringBefore(':').toInt() * 60 + text.substringAfter(':').toInt()
        return CalendarOverlap.Span(id, minutes(start), minutes(end))
    }

    private fun check(tiles: List<CalendarOverlap.Tile>, width: Float, minimum: Float, title: Int) {
        assertEquals(tiles.size, tiles.map { it.id }.toSet().size)
        assertEquals(tiles.indices.toList(), tiles.map { it.z })
        for (tile in tiles) {
            assertTrue(tile.leading >= 0f && tile.width > 0f, "$tile")
            assertTrue(tile.leading + tile.width <= width + 0.01f, "$tile")
            // Keine Kachel ohne Text: nie schmaler als die Mindestbreite.
            assertTrue(tile.width >= minimum - 0.01f, "$tile")
            assertTrue(tile.startMinute in 0 until tile.endMinute && tile.endMinute <= 24 * 60, "$tile")
        }
        // Die Titelzeile jeder Kachel bleibt frei: Was darüber liegt und sich mit ihr überschneidet, beginnt mindestens eine
        // Titelzeile später.
        for (lower in tiles) {
            for (upper in tiles.filter { it.z > lower.z }) {
                val sameTime = upper.startMinute < lower.endMinute && upper.endMinute > lower.startMinute
                val sameSpace = upper.leading < lower.leading + lower.width - 0.01f && upper.leading + upper.width > lower.leading + 0.01f
                if (sameTime && sameSpace) assertTrue(upper.startMinute - lower.startMinute >= title, "$upper verdeckt den Titel von $lower")
            }
        }
    }

    @Test
    fun `Titelzeile und Einzug nach Stundenhöhe bzw Breite`() {
        assertEquals(22, CalendarOverlap.titleMinutes(56f))
        assertEquals(10, CalendarOverlap.titleMinutes(200f))
        assertEquals(60, CalendarOverlap.titleMinutes(10f))
        assertEquals(30, CalendarOverlap.titleMinutes(0f))
        assertEquals(30, CalendarOverlap.titleMinutes(Float.NaN))
        assertEquals(24f, CalendarOverlap.indent(330f))
        assertEquals(12.5f, CalendarOverlap.indent(100f))
        assertEquals(8f, CalendarOverlap.indent(40f))
        assertEquals(0f, CalendarOverlap.indent(0f))
    }

    @Test
    fun `Allein volle Breite, später beginnender eingerückt darüber`() {
        val tiles = CalendarOverlap.layoutSpans(listOf(span("lang", "08:00", "12:00"), span("kurz", "09:00", "10:00"),
            span("allein", "14:00", "15:00")), 300f, 56f, 22)
        check(tiles, 300f, 56f, 22)
        val byId = tiles.associateBy { it.id }
        assertEquals(0f, byId.getValue("lang").leading)
        assertEquals(300f, byId.getValue("lang").width)
        assertEquals(0, byId.getValue("lang").depth)
        assertEquals(24f, byId.getValue("kurz").leading)
        assertEquals(276f, byId.getValue("kurz").width)
        assertEquals(1, byId.getValue("kurz").depth)
        assertTrue(byId.getValue("kurz").isStacked)
        assertTrue(byId.getValue("kurz").z > byId.getValue("lang").z)
        assertEquals(300f, byId.getValue("allein").width)
        assertTrue(tiles.none { it.isMore })
    }

    @Test
    fun `Fast gleichzeitig nebeneinander, danach eingerückt über beide`() {
        val tiles = CalendarOverlap.layoutSpans(listOf(span("a", "09:00", "11:00"), span("b", "09:10", "10:00"),
            span("c", "09:45", "10:30")), 300f, 56f, 22)
        check(tiles, 300f, 56f, 22)
        val byId = tiles.associateBy { it.id }
        assertEquals(0f, byId.getValue("a").leading)
        assertEquals(150f, byId.getValue("a").width)
        assertEquals(150f, byId.getValue("b").leading)
        assertEquals(0, byId.getValue("b").depth)
        assertEquals(24f, byId.getValue("c").leading)
        assertEquals(1, byId.getValue("c").depth)
        assertEquals(listOf("a", "b", "c"), tiles.map { it.id })
    }

    @Test
    fun `Längerer Termin links, deutlich später beginnender darüber`() {
        val tiles = CalendarOverlap.layoutSpans(listOf(span("a", "09:00", "10:00"), span("b", "09:00", "12:00"),
            span("c", "10:00", "10:30")), 300f, 56f, 22)
        check(tiles, 300f, 56f, 22)
        val byId = tiles.associateBy { it.id }
        // b läuft länger und steht links, a daneben; c beginnt eine Stunde später und liegt eingerückt darüber.
        assertEquals(0f, byId.getValue("b").leading)
        assertEquals(150f, byId.getValue("a").leading)
        assertEquals(1, byId.getValue("c").depth)
    }

    @Test
    fun `Zu viele gleichzeitige in schmaler Spalte, Sammelkachel mit Text`() {
        val tiles = CalendarOverlap.layoutSpans((0 until 5).map { span("t$it", "09:00", "10:00") }, 100f, 40f, 22)
        check(tiles, 100f, 40f, 22)
        assertEquals(2, tiles.size)
        assertEquals("t0", tiles[0].id)
        assertEquals(50f, tiles[0].width)
        assertTrue(tiles[1].isMore)
        assertEquals(listOf("t1", "t2", "t3", "t4"), tiles[1].hidden)
        assertEquals(50f, tiles[1].leading)
    }

    @Test
    fun `Viele Ebenen, Einzug endet bei einem Viertel der Breite bzw an der Mindestbreite`() {
        val spans = (0 until 10).map { span("e$it", String.format("%02d:%02d", 8 + it / 2, (it % 2) * 30), "20:00") }
        val tiles = CalendarOverlap.layoutSpans(spans, 100f, 40f, 22)
        check(tiles, 100f, 40f, 22)
        assertEquals(10, tiles.size)
        assertEquals(25f, tiles.maxOf { it.leading })
        assertEquals(75f, tiles.minOf { it.width })
        assertEquals((0 until 10).toList(), tiles.map { it.depth })
        // Schmale Spalte: die Mindestbreite begrenzt stärker als das Viertel.
        assertEquals(10f, CalendarOverlap.maximumIndent(50f, 40f))
        assertEquals(25f, CalendarOverlap.maximumIndent(100f, 40f))
        assertEquals(0f, CalendarOverlap.maximumIndent(Float.NaN, 40f))
    }

    @Test
    fun `Ungültige Werte ergeben gültige Kacheln`() {
        assertTrue(CalendarOverlap.layoutSpans(emptyList(), 300f, 56f, 22).isEmpty())
        val tiles = CalendarOverlap.layoutSpans(listOf(span("a", "23:50", "23:55"), span("a", "09:00", "10:00")), Float.NaN, Float.NaN, 0)
        assertEquals(1, tiles.size)
        assertTrue(tiles[0].endMinute <= 24 * 60)
        assertTrue(tiles[0].endMinute - tiles[0].startMinute >= CalendarDayLayout.MINIMUM_MINUTES)
    }

    @Test
    fun `Zufällige Tage, jede Kachel mit Text und freier Titelzeile`() {
        val random = Random(17)
        repeat(300) {
            val width = listOf(96f, 110f, 240f, 330f, 520f).random(random)
            val minimum = CalendarColumns.minimumWidth(width)
            val title = listOf(10, 22, 30, 45).random(random)
            val spans = (0 until random.nextInt(1, 14)).map { index ->
                val start = random.nextInt(6 * 60, 18 * 60) / 5 * 5
                CalendarOverlap.Span("t$index", start, start + random.nextInt(10, 240))
            }
            check(CalendarOverlap.layoutSpans(spans, width, minimum, title), width, minimum, title)
        }
    }

    @Test
    fun `Termine eines Tages aus Einträgen, ganztägige nicht im Raster`() {
        fun entry(id: String, start: String, end: String, allDay: Boolean = false) =
            CalendarEntry(id, id, null, LocalDateTime.parse(start), LocalDateTime.parse(end), allDay, "#0A6ED1")
        val day = LocalDate.parse("2026-12-18")
        val tiles = CalendarOverlap.layout(listOf(entry("a", "2026-12-18T08:00", "2026-12-18T10:00"),
            entry("b", "2026-12-18T09:00", "2026-12-18T09:30"), entry("ganz", "2026-12-18T00:00", "2026-12-19T00:00", allDay = true),
            entry("morgen", "2026-12-19T08:00", "2026-12-19T09:00")), day, 300f, 56f, 22)
        assertEquals(listOf("a", "b"), tiles.map { it.id })
        assertEquals(1, tiles[1].depth)
    }
}
