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
        assertTrue(tiles.none { it.isMore })
    }

    @Test
    fun `Fünf gleichzeitige in schmaler Spalte, Spalten mit Text und Sammelkachel statt Streifen`() {
        val entries = (0 until 5).map { entry("t$it", "2026-12-18T09:00", "2026-12-18T10:00") }
        // Woche am Telefon: Spalte 50 breit, Platz für eine Kachel mit Text; alle fünf in einer Sammelkachel „+5“.
        val narrow = CalendarColumns.layout(entries, day, 50f, CalendarColumns.minimumWidth(50f))
        check(narrow, 50f)
        assertEquals(1, narrow.size)
        assertEquals(listOf("t0", "t1", "t2", "t3", "t4"), narrow.single().hidden)
        assertEquals(50f, narrow.single().width)
        // Drei Tage: Spalte 115, zwei Plätze: ein Termin und „+4“.
        val three = CalendarColumns.layout(entries, day, 115f, CalendarColumns.minimumWidth(115f))
        check(three, 115f)
        assertEquals(listOf("t0", "more:t1"), three.map { it.id })
        assertEquals(listOf("t1", "t2", "t3", "t4"), three.last().hidden)
        assertTrue(three.all { kotlin.math.abs(it.width - 57.5f) < 0.001f })
        // Tag: Spalte 345, alle fünf nebeneinander.
        val wide = CalendarColumns.layout(entries, day, 345f, CalendarColumns.minimumWidth(345f))
        assertTrue(wide.all { !it.isMore && kotlin.math.abs(it.width - 69f) < 0.001f })
        assertEquals(56f, CalendarColumns.minimumWidth(345f))
        assertEquals(40f, CalendarColumns.minimumWidth(115f))
        assertEquals(20f, CalendarColumns.minimumWidth(20f))
        assertEquals(0f, CalendarColumns.minimumWidth(Float.NaN))
        assertEquals("+3 Termine", CalendarColumns.moreText(3, long = true))
        assertEquals("+1 Termin", CalendarColumns.moreText(1, long = true))
        assertEquals("+3", CalendarColumns.moreText(3, long = false))
    }

    @Test
    fun `Sammelkachel nur über die verdeckten Termine, getrennt nach Zeit`() {
        val spans = listOf(
            CalendarColumns.Span("lang", 8 * 60, 17 * 60),
            CalendarColumns.Span("früh", 9 * 60, 10 * 60),
            CalendarColumns.Span("spät", 15 * 60, 16 * 60),
        )
        val tiles = CalendarColumns.layoutSpans(spans, 51f, CalendarColumns.minimumWidth(51f))
        check(tiles, 51f)
        // Kein Platz für zwei Spalten: alles in einer Sammelkachel über die ganze Gruppe.
        assertEquals(1, tiles.size)
        assertEquals(listOf("früh", "lang", "spät"), tiles.single().hidden.sorted())
        val two = CalendarColumns.layoutSpans(spans + CalendarColumns.Span("dazu", 9 * 60, 10 * 60), 100f, 40f)
        check(two, 100f)
        val more = two.filter { it.isMore }
        assertEquals(2, more.size)
        assertEquals(listOf(9 * 60 to 10 * 60, 15 * 60 to 16 * 60), more.map { it.startMinute to it.endMinute })
    }

    @Test
    fun `Regel, keine Kachel schmaler oder kürzer als das Textminimum`() {
        var width = 40f
        while (width <= 400f) {
            for (parallel in 1..8) {
                val spans = (0 until parallel).map { CalendarColumns.Span("p$it", 9 * 60 + it * 5, 9 * 60 + it * 5 + if (it % 2 == 0) 10 else 90) } +
                    CalendarColumns.Span("kurz", 13 * 60, 13 * 60) + CalendarColumns.Span("nacht", 23 * 60 + 55, 24 * 60)
                val tiles = CalendarColumns.layoutSpans(spans, width, CalendarColumns.minimumWidth(width))
                check(tiles, width)
                val ids = tiles.flatMap { if (it.isMore) it.hidden else listOf(it.id) }
                assertEquals(spans.map { it.id }.toSet(), ids.toSet(), "jeder Termin steht als Kachel oder in einer Sammelkachel")
                assertEquals(ids.size, ids.toSet().size)
                tiles.forEach { tile ->
                    assertTrue(tile.width >= CalendarColumns.TEXT_MINIMUM_WIDTH - 0.001f, "Breite ${tile.width} bei $width/$parallel")
                    val height = (tile.endMinute - tile.startMinute) / 60f * CalendarGridMath.MINIMUM_HOUR_HEIGHT
                    assertTrue(height >= CalendarColumns.TEXT_MINIMUM_HEIGHT - 0.001f, "Höhe $height")
                }
                // Keine Kachel überdeckt eine andere.
                for (a in tiles) for (b in tiles) if (a !== b && a.startMinute < b.endMinute && b.startMinute < a.endMinute) {
                    assertTrue(a.leading + a.width <= b.leading + 0.001f || b.leading + b.width <= a.leading + 0.001f, "$a überdeckt $b")
                }
            }
            width += 3f
        }
    }

    @Test
    fun `Woche am Telefon, zwei Titel nebeneinander, erst danach eine schmale Sammelkachel`() {
        val five = (0 until 5).map { entry("t$it", "2026-12-18T09:00", "2026-12-18T10:00") }
        assertEquals(17f, CalendarColumns.minimumWidth(49f, phoneWeek = true))
        assertEquals(10f, CalendarColumns.minimumWidth(10f, phoneWeek = true))
        assertEquals(12f, CalendarColumns.moreWidth(phoneWeek = true))
        assertEquals(null, CalendarColumns.moreWidth(phoneWeek = false))
        val tiles = CalendarColumns.layout(five, day, 49f, CalendarColumns.minimumWidth(49f, phoneWeek = true), CalendarColumns.moreWidth(phoneWeek = true))
        check(tiles, 49f)
        assertEquals(listOf("t0", "t1", "more:t2"), tiles.map { it.id })
        assertTrue(kotlin.math.abs(tiles[0].width - 18.5f) < 0.001f && kotlin.math.abs(tiles[1].leading - 18.5f) < 0.001f)
        assertTrue(kotlin.math.abs(tiles[2].leading - 37f) < 0.001f && kotlin.math.abs(tiles[2].width - 12f) < 0.001f)
        assertEquals(listOf("t2", "t3", "t4"), tiles[2].hidden)
        // Zwei gleichzeitige: je halbe Spalte, keine Sammelkachel.
        val two = CalendarColumns.layout(five.take(2), day, 49f, 17f, 12f)
        assertTrue(two.all { !it.isMore && kotlin.math.abs(it.width - 24.5f) < 0.001f })
        // Etwas breitere Spalte (Telefon quer): drei nebeneinander.
        val three = CalendarColumns.layout(five.take(3), day, 60f, 17f, 12f)
        assertTrue(three.all { !it.isMore && kotlin.math.abs(it.width - 20f) < 0.001f })
        // Ohne eigene Breite der Sammelkachel bleibt alles wie bisher (gleich breite Plätze).
        val classic = CalendarColumns.layout(five, day, 115f, 40f, null)
        assertEquals(listOf("t0", "more:t1"), classic.map { it.id })
        assertTrue(classic.all { kotlin.math.abs(it.width - 57.5f) < 0.001f })
        // Sammelkachel: „+3“ bzw. „+“ über „3“, immer Text.
        val measure: (String) -> Float = { it.length * 6.5f }
        assertEquals(listOf("+3 Termine"), CalendarColumns.moreLines(3, 100f, 2, measure))
        assertEquals(listOf("+3"), CalendarColumns.moreLines(3, 14f, 2, measure))
        assertEquals(listOf("+", "3"), CalendarColumns.moreLines(3, 10f, 2, measure))
        assertEquals(listOf("+3"), CalendarColumns.moreLines(3, 10f, 1, measure))
    }

    @Test
    fun `Regel Woche am Telefon, jede Kachel mit mindestens zwei Zeichen Text`() {
        // Rasterschrift 9 sp, breite Zeichen; in der Kachel 1 dp Abstand zum Nachbarn und je 1,5 dp Innenabstand.
        val measure: (String) -> Float = { it.length * 6.5f }
        val title = "Rückruf Lieferant"
        var width = 34f
        while (width <= 80f) {
            val minimum = CalendarColumns.minimumWidth(width, phoneWeek = true)
            for (parallel in 1..8) {
                val spans = (0 until parallel).map { CalendarColumns.Span("p$it", 9 * 60 + it * 5, 9 * 60 + it * 5 + if (it % 2 == 0) 10 else 90) } +
                    CalendarColumns.Span("kurz", 13 * 60, 13 * 60)
                val tiles = CalendarColumns.layoutSpans(spans, width, minimum, CalendarColumns.moreWidth(phoneWeek = true))
                check(tiles, width)
                val ids = tiles.flatMap { if (it.isMore) it.hidden else listOf(it.id) }
                assertEquals(spans.map { it.id }.toSet(), ids.toSet(), "jeder Termin steht als Kachel oder in einer Sammelkachel")
                assertEquals(ids.size, ids.toSet().size)
                tiles.forEach { tile ->
                    val height = (tile.endMinute - tile.startMinute) / 60f * CalendarGridMath.MINIMUM_HOUR_HEIGHT
                    assertTrue(height >= CalendarColumns.TEXT_MINIMUM_HEIGHT - 0.001f, "Höhe $height")
                    if (tile.isMore) {
                        assertTrue(tile.width >= CalendarColumns.NARROW_MORE_WIDTH - 0.001f, "Sammelkachel ${tile.width} bei $width/$parallel")
                        assertTrue(CalendarColumns.moreLines(tile.hidden.size, tile.width - 2f, 2, measure).joinToString("").length >= 2)
                    } else {
                        assertTrue(tile.width >= CalendarColumns.NARROW_MINIMUM_WIDTH - 0.001f, "Breite ${tile.width} bei $width/$parallel")
                        val fit = CalendarTextFit.narrowTitle(title, title, tile.width - 5f, 1, measure)
                        assertTrue((fit.lines.firstOrNull()?.length ?: 0) >= 2, "Text ${fit.lines} bei ${tile.width}")
                    }
                }
                for (a in tiles) for (b in tiles) if (a !== b && a.startMinute < b.endMinute && b.startMinute < a.endMinute) {
                    assertTrue(a.leading + a.width <= b.leading + 0.001f || b.leading + b.width <= a.leading + 0.001f, "$a überdeckt $b")
                }
            }
            width += 1f
        }
    }

    @Test
    fun `Text in Wortstücken, ganze Wörter wenn sie passen, sonst zeichenweise`() {
        val measure: (String) -> Float = { it.length * 6f }
        assertEquals(listOf("Rü", "ck", "ru", "f"), CalendarTextFit.pieces("Rückruf Lieferant", 14f, 4, measure).lines)
        assertEquals(listOf("Rüc", "kr", "uf"), CalendarTextFit.pieces("Rückruf Lieferant", 20f, 3, measure).lines)
        assertEquals(listOf("Abn", "ah", "me", "EG"), CalendarTextFit.pieces("Abnahme EG", 20f, 4, measure).lines)
        // Gleich lange Stücke statt eines einzelnen Buchstabens am Ende.
        assertEquals(listOf("Nor", "dri", "ng"), CalendarTextFit.pieces("Nordring", 20f, 4, measure).lines)
        val small = CalendarTextFit.pieces("Wartung", 11f, 2, measure) as CalendarTextFit.Result.Lines
        assertEquals(listOf("Wa", "rt"), small.lines)
        assertTrue(small.scale < 1f)
        assertEquals(listOf("Zahnarzt"), CalendarTextFit.narrowTitle("Zahnarzt", "Zahnarzt", 50f, 2, measure).lines)
        assertEquals(listOf("Kita"), CalendarTextFit.narrowTitle("Baubesprechung Kita", "Kita", 30f, 2, measure).lines)
        assertEquals(listOf("Rü", "ck"), CalendarTextFit.narrowTitle("Rückruf Statiker", "Rückruf", 14f, 2, measure).lines)
        assertEquals(listOf("W"), CalendarTextFit.pieces("Wartung", 2f, 1, measure).lines)
        assertEquals(CalendarTextFit.Result.ColorOnly, CalendarTextFit.pieces("", 20f, 2, measure))
        assertEquals(CalendarTextFit.Result.ColorOnly, CalendarTextFit.pieces("Text", Float.NaN, 2, measure))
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
    fun `Text aus ganzen Wörtern, im Notfall gekürzt, nie nur Farbe`() {
        val measure: (String) -> Float = { it.length * 6f }
        assertEquals(listOf("Baubespr…"), CalendarTextFit.fit("Baubesprechung Neubau Kita", 50f, 4, measure).lines)
        assertEquals(CalendarTextFit.Result.ColorOnly, CalendarTextFit.fit("Baubesprechung Neubau Kita", 50f, 4, measure, shorten = false))
        assertEquals(listOf("B"), CalendarTextFit.fit("Baubesprechung", 3f, 1, measure).lines)
        // Titel: voll, sonst Kurztitel, sonst passende Wörter, zuletzt gekürzt.
        assertEquals(listOf("Abnahme EG"), CalendarTextFit.title("Abnahme EG", "Abnahme", 70f, 1, measure).lines)
        assertEquals(listOf("Abnahme"), CalendarTextFit.title("Abnahme Halle Nord", "Abnahme", 50f, 1, measure).lines)
        assertEquals(listOf("Kita"), CalendarTextFit.title("Kita Sonnenschein", "Baubesprechung", 40f, 1, measure).lines)
        assertEquals(listOf("Baub…"), CalendarTextFit.title("Baubesprechung Kita", "Baubesprechung", 26f, 1, measure).lines)
        assertTrue(CalendarTextFit.title("Text", "", 1f, 1, measure).lines.isNotEmpty())
        // Bauakten-Nummer vorn: lieber der Kurztitel ohne Nummer als nur die Nummer.
        assertEquals(listOf("Halle"), CalendarTextFit.title("2026-090 Halle Gewerbering", "Halle Gewerbering", 50f, 1, measure).lines)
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
            val lines = CalendarTextFit.fit(title, width, 3, measure).lines
            assertTrue(lines.isNotEmpty(), "Text bei Breite $width")
            lines.filterNot { it.endsWith("…") || it.length == 1 }.forEach { line ->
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
