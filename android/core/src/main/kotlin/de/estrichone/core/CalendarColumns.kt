package de.estrichone.core

import java.time.DayOfWeek
import java.time.LocalDate
import java.time.temporal.ChronoUnit
import java.time.temporal.TemporalAdjusters
import kotlin.math.ceil

/**
 * Gleichzeitige Termine im Zeitraster nach dem Prinzip „Spalten mit Mindestbreite“ (wie `CalendarColumns` in EstrichCore):
 * Termine, die sich (auch über andere) überschneiden, bilden eine Gruppe; jeder bekommt die erste freie Spalte und wird
 * nach rechts verbreitert, solange dort zur selben Zeit nichts steht. Reicht die Breite nicht für alle Spalten in
 * Mindestbreite, behalten die Kacheln die Mindestbreite und liegen gestaffelt übereinander (die spätere Spalte oben),
 * statt zu dünnen Streifen zu werden. Jeder Termin bleibt sichtbar und antippbar; es gibt keine Sammelkachel.
 */
object CalendarColumns {
    data class Tile(
        val id: String,
        val startMinute: Int,
        val endMinute: Int,
        val column: Int,
        val columns: Int,
        /** Lage und Breite in derselben Einheit wie die übergebene Breite (dp). */
        val leading: Float,
        val width: Float,
        /** Liegt teilweise über einer anderen Kachel (gestaffelt): mit Rand in Hintergrundfarbe zeichnen. */
        val stacked: Boolean,
        /** Sichtbare Breite für den Text: gestaffelt bis zur nächsten darüberliegenden Kachel, sonst die volle Breite. */
        val textWidth: Float,
    )

    /** Mindestbreite: 64 (Platz für ein Wort), in schmalen Spalten 60 % der Spalte, mindestens 28, nie breiter als die Spalte. */
    fun minimumWidth(columnWidth: Float): Float {
        if (columnWidth.isNaN() || columnWidth.isInfinite() || columnWidth <= 0f) return 0f
        return minOf(columnWidth, minOf(64f, maxOf(columnWidth * 3f / 5f, 28f)))
    }

    private data class Item(val id: String, val start: Int, val end: Int)

    /** Kacheln eines Tages in Zeichenreihenfolge (Spalte für Spalte, darin nach Beginn): spätere liegen oben. */
    fun layout(entries: List<CalendarEntry>, day: LocalDate, width: Float, minimumWidth: Float): List<Tile> {
        val total = if (width.isNaN() || width.isInfinite()) 0f else maxOf(0f, width)
        val minimum = if (minimumWidth.isNaN() || minimumWidth.isInfinite()) 0f else minimumWidth.coerceIn(0f, total)
        val dayStart = day.atStartOfDay()
        val items = entries.uniqueEntries().filter { it.touches(day) && !it.inHeader }.map { entry ->
            val start = ChronoUnit.MINUTES.between(dayStart, entry.start).coerceIn(0L, MINUTES_PER_DAY.toLong()).toInt()
            val end = ChronoUnit.MINUTES.between(dayStart, entry.end).coerceIn(start.toLong(), MINUTES_PER_DAY.toLong()).toInt()
            val visual = minOf(MINUTES_PER_DAY, maxOf(end, start + CalendarDayLayout.MINIMUM_MINUTES))
            Item(entry.id, start, maxOf(visual, start + 1))
        }.sortedWith(compareBy<Item>({ it.start }, { -it.end }, { it.id }))

        val groups = mutableListOf<MutableList<Item>>()
        var groupEnd = Int.MIN_VALUE
        for (item in items) {
            if (groups.isEmpty() || item.start >= groupEnd) {
                groups += mutableListOf(item)
                groupEnd = item.end
            } else {
                groups.last() += item
                groupEnd = maxOf(groupEnd, item.end)
            }
        }

        val result = mutableListOf<Tile>()
        for (group in groups) {
            val columnEnds = mutableListOf<Int>()
            val assigned = mutableListOf<Pair<Item, Int>>()
            for (item in group) {
                val index = columnEnds.indexOfFirst { it <= item.start }
                if (index >= 0) {
                    columnEnds[index] = item.end
                    assigned += item to index
                } else {
                    columnEnds += item.end
                    assigned += item to columnEnds.size - 1
                }
            }
            val count = maxOf(1, columnEnds.size)
            val unit = total / count
            val fits = count == 1 || unit >= minimum
            val tileWidth = if (fits) unit else minimum
            val step = if (fits || count < 2) unit else (total - tileWidth) / (count - 1)
            for ((item, column) in assigned) {
                var span = 1
                while (column + span < count) {
                    val next = column + span
                    val blocked = assigned.any { (other, otherColumn) -> otherColumn == next && other.start < item.end && other.end > item.start }
                    if (blocked) break
                    span++
                }
                val leading = column * step
                val tile = if (fits) span * unit else minOf(total - leading, tileWidth + (span - 1) * step)
                val covered = !fits && column + span < count
                val visible = if (covered) minOf(tile, span * step) else tile
                result += Tile(item.id, item.start, item.end, column, count, maxOf(0f, leading), maxOf(0f, tile), !fits && column > 0, maxOf(0f, visible))
            }
        }
        return result.sortedWith(compareBy<Tile>({ it.column }, { it.startMinute }, { it.id }))
    }

    private const val MINUTES_PER_DAY = 24 * 60
}

/**
 * Text in Terminkacheln wie `CalendarTextFit` in EstrichCore: nur ganze Wörter, nie mitten im Wort getrennt oder
 * abgeschnitten. Die Wörter werden zeilenweise umbrochen, die Schrift darf leicht kleiner werden (bis 85 %). Passt schon
 * das erste Wort nicht, zeigt die Kachel nur ihre Farbe; passt ein späteres Wort nicht mehr, endet der Text davor.
 */
object CalendarTextFit {
    sealed interface Result {
        val lines: List<String>

        data class Lines(override val lines: List<String>, val scale: Float) : Result
        data object ColorOnly : Result {
            override val lines: List<String> get() = emptyList()
        }
    }

    val SCALES = listOf(1f, 0.92f, 0.85f)

    /** [measure] misst einen Text in der Grundgröße (Breite in dp). */
    fun fit(text: String, available: Float, maxLines: Int, measure: (String) -> Float): Result {
        val words = text.split(' ', '\n', '\t').filter { it.isNotEmpty() }
        if (words.isEmpty() || available.isNaN() || available.isInfinite() || available <= 0f || maxLines <= 0) return Result.ColorOnly
        var best: Triple<List<String>, Float, Int>? = null
        for (scale in SCALES) {
            val (lines, used) = wrap(words, available / scale, maxLines, measure)
            if (lines.isEmpty()) continue
            if (used == words.size) return Result.Lines(lines, scale)
            if (best == null || used > best.third) best = Triple(lines, scale, used)
        }
        return best?.let { Result.Lines(it.first, it.second) } ?: Result.ColorOnly
    }

    internal fun wrap(words: List<String>, limit: Float, maxLines: Int, measure: (String) -> Float): Pair<List<String>, Int> {
        val lines = mutableListOf<String>()
        var current = ""
        var used = 0
        for (word in words) {
            val width = measure(word)
            if (width.isNaN() || width > limit) break
            if (current.isEmpty()) {
                current = word
            } else {
                val joined = "$current $word"
                val size = measure(joined)
                if (!size.isNaN() && size <= limit) {
                    current = joined
                } else {
                    lines += current
                    current = ""
                    if (lines.size == maxLines) return lines to used
                    current = word
                }
            }
            used++
        }
        if (current.isNotEmpty()) lines += current
        return lines to used
    }
}

/**
 * Monatsraster wie `CalendarMonthLayout` in EstrichCore: so viele Wochenzeilen wie der Monat braucht (4 bis 6) und je Tag
 * so viele Terminzeilen, wie in die Zelle passen; der Rest steht als „+n“ in der letzten Zeile.
 */
object CalendarMonthLayout {
    fun weekCount(month: LocalDate): Int {
        val first = month.withDayOfMonth(1)
        val offset = first.dayOfWeek.value - 1
        return ceil((offset + first.lengthOfMonth()) / 7.0).toInt().coerceIn(4, 6)
    }

    fun days(month: LocalDate): List<LocalDate> {
        val start = month.withDayOfMonth(1).with(TemporalAdjusters.previousOrSame(DayOfWeek.MONDAY))
        return (0 until weekCount(month) * 7).map { start.plusDays(it.toLong()) }
    }

    fun lanes(cellHeight: Float, numberHeight: Float, laneHeight: Float): Int {
        if (cellHeight.isNaN() || numberHeight.isNaN() || laneHeight.isNaN() || cellHeight.isInfinite() || laneHeight <= 0f) return 1
        return (maxOf(0f, cellHeight - numberHeight) / laneHeight).toInt().coerceIn(1, 8)
    }
}

/**
 * Einträge je Tag, einmal berechnet (wie `CalendarDayIndex` in EstrichCore): Monat und Raster bleiben auch mit Hunderten
 * Terminen flüssig. Mehrtägige Einträge stehen an jedem berührten Tag; jede Kennung je Tag einmal.
 */
class CalendarDayIndex(entries: List<CalendarEntry>) {
    private val byDay: Map<LocalDate, List<CalendarEntry>>

    init {
        val map = HashMap<LocalDate, MutableList<CalendarEntry>>()
        for (entry in entries.uniqueEntries()) {
            var day = entry.start.toLocalDate()
            var guard = 0
            while (entry.touches(day) && guard < 400) {
                map.getOrPut(day) { mutableListOf() } += entry
                day = day.plusDays(1)
                guard++
            }
        }
        byDay = map.mapValues { CalendarDayLayout.sortedForDay(it.value) }
    }

    fun on(day: LocalDate): List<CalendarEntry> = byDay[day].orEmpty()

    fun touching(days: List<LocalDate>): List<CalendarEntry> = days.flatMap { on(it) }.distinctBy { it.id }
}

/** Wischen beim Blättern: 1 (weiter), -1 (zurück), 0 (zurückfedern). */
fun CalendarGridMath.pageDirection(translation: Float, predicted: Float, width: Float): Int {
    if (width.isNaN() || width.isInfinite() || width <= 0f || translation.isNaN() || translation.isInfinite()) return 0
    val fling = if (predicted.isNaN() || predicted.isInfinite()) translation else predicted
    return when {
        translation < -width * 0.2f || fling < -width * 0.45f -> 1
        translation > width * 0.2f || fling > width * 0.45f -> -1
        else -> 0
    }
}

/** Antippen bzw. langes Drücken in freie Zeit: Beginn auf die Viertelstunde abgerundet (0 bis 23:45). */
fun CalendarGridMath.tapStart(minute: Float, step: Int = CalendarGridMath.SNAP_MINUTES): Int {
    if (minute.isNaN() || minute.isInfinite() || step <= 0) return 0
    val value = minute.coerceIn(0f, 24f * 60f - 1f).toInt()
    return value / step * step
}

/** Ganztägige Leiste: sichtbare Zeilen und ob der Knopf zum Auf- und Zuklappen erscheint. */
fun CalendarGridMath.bannerRows(lanes: Int, expanded: Boolean, collapsed: Int = 2, expandedLimit: Int = 6): Pair<Int, Boolean> {
    val count = maxOf(0, lanes)
    val limit = maxOf(1, collapsed)
    if (count <= limit) return count to false
    return (if (expanded) minOf(count, maxOf(limit, expandedLimit)) else limit) to true
}

/** Stundenbeschriftung: in schmaler Zeitspalte nur die Stunde („07“), sonst „07:00“. */
fun CalendarGridMath.hourLabel(hour: Int, compact: Boolean): String {
    val value = hour.coerceIn(0, 23)
    return if (compact) "%02d".format(value) else "%02d:00".format(value)
}
