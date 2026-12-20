package de.estrichone.core

import java.time.DayOfWeek
import java.time.LocalDate
import java.time.temporal.ChronoUnit
import java.time.temporal.TemporalAdjusters
import kotlin.math.ceil

/**
 * Gleichzeitige Termine im Zeitraster nach dem Prinzip „Spalten mit Mindestbreite“ (wie `CalendarColumns` in EstrichCore):
 * Termine, die sich (auch über andere) überschneiden, bilden eine Gruppe; jeder bekommt die erste freie Spalte und wird
 * nach rechts verbreitert, solange dort zur selben Zeit nichts steht. Jede Kachel trägt Text: keine ist schmaler als die
 * Mindestbreite der Ansicht ([minimumWidth], in der Woche am Telefon [NARROW_MINIMUM_WIDTH] mit Titel in Wortstücken) und
 * keine kürzer als eine Textzeile. Passen nicht alle Spalten in Mindestbreite nebeneinander, zeigt die Gruppe so viele
 * Spalten wie neben der Sammelkachel passen und rechts daneben die Sammelkachel mit Text („+3“), die nur die übrigen
 * Termine zusammenfasst; Tippen darauf öffnet die Liste des Tages.
 */
object CalendarColumns {
    data class Tile(
        /** Kennung des Termins; bei einer Sammelkachel `more:` und die Kennung des ersten zusammengefassten Termins. */
        val id: String,
        val startMinute: Int,
        val endMinute: Int,
        /** Spalte und gezeigte Spaltenzahl der Gruppe (Sammelkachel eingerechnet). */
        val column: Int,
        val columns: Int,
        /** Lage und Breite in derselben Einheit wie die übergebene Breite (dp). */
        val leading: Float,
        val width: Float,
        /** Bei einer Sammelkachel die zusammengefassten Termine, sonst leer. */
        val hidden: List<String> = emptyList(),
    ) {
        val isMore: Boolean get() = hidden.isNotEmpty()
    }

    /** Kleinste Kachelbreite mit lesbarem Kurztitel in ganzen Wörtern bzw. „+3“ (Tag, 3 Tage, Tablet). */
    const val TEXT_MINIMUM_WIDTH = 40f
    /**
     * Woche am Telefon (Tagesspalte etwa 50): kleinste Kachelbreite mit Titel in Wortstücken, mindestens zwei Buchstaben je
     * Zeile in 9 sp ([CalendarTextFit.pieces]). So stehen zwei Termine nebeneinander und daneben noch „+n“.
     */
    const val NARROW_MINIMUM_WIDTH = 17f
    /** Woche am Telefon: schmale Sammelkachel, „+“ und Zahl untereinander ([moreLines]). */
    const val NARROW_MORE_WIDTH = 12f
    /** Kleinste Kachelhöhe: eine Textzeile in der Rasterschrift. */
    const val TEXT_MINIMUM_HEIGHT = 16f

    /**
     * Mindestbreite je Spalte: Woche am Telefon [NARROW_MINIMUM_WIDTH], sonst in breiten Spalten (Tag) 56 und
     * [TEXT_MINIMUM_WIDTH]; nie breiter als die Spalte.
     */
    fun minimumWidth(columnWidth: Float, phoneWeek: Boolean = false): Float {
        if (columnWidth.isNaN() || columnWidth.isInfinite() || columnWidth <= 0f) return 0f
        if (phoneWeek) return minOf(columnWidth, NARROW_MINIMUM_WIDTH)
        return minOf(columnWidth, if (columnWidth >= 200f) 56f else TEXT_MINIMUM_WIDTH)
    }

    /** Breite der Sammelkachel: Woche am Telefon [NARROW_MORE_WIDTH], sonst wie eine Spalte (null). */
    fun moreWidth(phoneWeek: Boolean): Float? = if (phoneWeek) NARROW_MORE_WIDTH else null

    /** Text der Sammelkachel: „+3 Termine“, wenn es passt, sonst „+3“. */
    fun moreText(count: Int, long: Boolean): String = if (long) "+$count " + (if (count == 1) "Termin" else "Termine") else "+$count"

    /**
     * Zeilen der Sammelkachel: „+3 Termine“, sonst „+3“, in schmaler Kachel „+“ über „3“ (wenn zwei Zeilen Platz haben).
     * Immer mit Text.
     */
    fun moreLines(count: Int, available: Float, maxLines: Int, measure: (String) -> Float): List<String> {
        val finite = !available.isNaN() && !available.isInfinite()
        val long = moreText(count, long = true)
        if (finite && measure(long) <= available) return listOf(long)
        val short = moreText(count, long = false)
        if (!finite || measure(short) <= available || maxLines < 2) return listOf(short)
        return listOf("+", "$count")
    }

    data class Span(val id: String, val start: Int, val end: Int)

    private data class Item(val id: String, val start: Int, val end: Int)

    /** Kacheln eines Tages, nach Spalte und Beginn sortiert; keine überdeckt eine andere. */
    fun layout(entries: List<CalendarEntry>, day: LocalDate, width: Float, minimumWidth: Float, moreWidth: Float? = null): List<Tile> {
        val dayStart = day.atStartOfDay()
        val spans = entries.uniqueEntries().filter { it.touches(day) && !it.inHeader }.map { entry ->
            val start = ChronoUnit.MINUTES.between(dayStart, entry.start).coerceIn(0L, MINUTES_PER_DAY.toLong()).toInt()
            val end = ChronoUnit.MINUTES.between(dayStart, entry.end).coerceIn(start.toLong(), MINUTES_PER_DAY.toLong()).toInt()
            Span(entry.id, start, end)
        }
        return layoutSpans(spans, width, minimumWidth, moreWidth)
    }

    /**
     * Kern der Anordnung ohne Kalender (für Tests): Beginn und Ende in Minuten ab Tagesbeginn. [moreWidth]: Breite der
     * Sammelkachel (null: wie eine Spalte).
     */
    fun layoutSpans(spans: List<Span>, width: Float, minimumWidth: Float, moreWidth: Float? = null): List<Tile> {
        val total = if (width.isNaN() || width.isInfinite()) 0f else maxOf(0f, width)
        val minimum = if (minimumWidth.isNaN() || minimumWidth.isInfinite()) minOf(TEXT_MINIMUM_WIDTH, total)
            else maxOf(minOf(NARROW_MINIMUM_WIDTH, total), minOf(total, minimumWidth))
        val moreMinimum = when {
            moreWidth == null -> minimum
            moreWidth.isNaN() || moreWidth.isInfinite() -> minimum
            else -> maxOf(minOf(NARROW_MORE_WIDTH, total), minOf(minimum, moreWidth))
        }
        val capacity = if (minimum > 0f) maxOf(1, (total / minimum).toInt()) else 1
        val seen = HashSet<String>()
        val items = spans.filter { seen.add(it.id) }.map { span ->
            val start = span.start.coerceIn(0, MINUTES_PER_DAY - CalendarDayLayout.MINIMUM_MINUTES)
            Item(span.id, start, minOf(MINUTES_PER_DAY, maxOf(span.end, start + CalendarDayLayout.MINIMUM_MINUTES)))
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
            // Passen alle Spalten, stehen sie nebeneinander; sonst so viele Spalten, wie neben der Sammelkachel
            // (moreMinimum) in Mindestbreite passen, und die Sammelkachel. Reicht der Platz, sind alle gleich breit.
            val visible: Int
            val unit: Float
            if (count <= capacity) {
                visible = count
                unit = total / count
            } else {
                visible = if (minimum > 0f) ((total - moreMinimum) / minimum).let { if (it <= 0f) 0 else it.toInt() }.coerceIn(0, count - 1) else 0
                val equal = total / (visible + 1)
                unit = if (visible == 0 || (equal >= minimum && equal >= moreMinimum)) equal else (total - moreMinimum) / visible
            }
            val shown = if (count <= capacity) count else visible + 1
            val hidden = mutableListOf<Item>()
            for ((item, column) in assigned) {
                if (column >= visible) {
                    hidden += item
                    continue
                }
                var span = 1
                while (column + span < visible) {
                    val next = column + span
                    val blocked = assigned.any { (other, otherColumn) -> otherColumn == next && other.start < item.end && other.end > item.start }
                    if (blocked) break
                    span++
                }
                result += Tile(item.id, item.start, item.end, column, shown, column * unit, span * unit)
            }
            val clusters = mutableListOf<MutableList<Item>>()
            var clusterEnd = Int.MIN_VALUE
            for (item in hidden.sortedWith(compareBy<Item>({ it.start }, { it.id }))) {
                if (clusters.isEmpty() || item.start >= clusterEnd) {
                    clusters += mutableListOf(item)
                    clusterEnd = item.end
                } else {
                    clusters.last() += item
                    clusterEnd = maxOf(clusterEnd, item.end)
                }
            }
            for (cluster in clusters) {
                result += Tile("more:" + cluster.first().id, cluster.minOf { it.start }, cluster.maxOf { it.end }, visible, shown,
                    visible * unit, total - visible * unit, cluster.map { it.id })
            }
        }
        return result.sortedWith(compareBy<Tile>({ it.column }, { it.startMinute }, { it.id }))
    }

    private const val MINUTES_PER_DAY = 24 * 60
}

/**
 * Text in Terminkacheln wie `CalendarTextFit` in EstrichCore: ganze Wörter, zeilenweise umbrochen, die Schrift darf leicht
 * kleiner werden (bis 85 %). Passt ein späteres Wort nicht mehr, endet der Text davor. Passt nicht einmal das erste Wort,
 * wird es als Kurzform mit „…“ gezeigt: Jede Kachel trägt Text, nie nur ihre Farbe.
 */
object CalendarTextFit {
    sealed interface Result {
        val lines: List<String>

        data class Lines(override val lines: List<String>, val scale: Float) : Result
        /** Kein Text vorhanden oder keine gültige Fläche. */
        data object ColorOnly : Result {
            override val lines: List<String> get() = emptyList()
        }
    }

    val SCALES = listOf(1f, 0.92f, 0.85f)

    /**
     * [measure] misst einen Text in der Grundgröße (Breite in dp). Mit [shorten] = false bleibt es bei ganzen Wörtern
     * (ColorOnly, wenn keines passt), damit der Aufrufer zuerst einen kürzeren Titel versuchen kann.
     */
    fun fit(text: String, available: Float, maxLines: Int, measure: (String) -> Float, shorten: Boolean = true): Result {
        val words = text.split(' ', '\n', '\t').filter { it.isNotEmpty() }
        if (words.isEmpty() || available.isNaN() || available.isInfinite() || available <= 0f || maxLines <= 0) return Result.ColorOnly
        var best: Triple<List<String>, Float, Int>? = null
        for (scale in SCALES) {
            val (lines, used) = wrap(words, available / scale, maxLines, measure)
            if (lines.isEmpty()) continue
            if (used == words.size) return Result.Lines(lines, scale)
            if (best == null || used > best.third) best = Triple(lines, scale, used)
        }
        if (best != null) return Result.Lines(best.first, best.second)
        if (!shorten) return Result.ColorOnly
        val scale = SCALES.last()
        return Result.Lines(listOf(shortened(words.first(), available / scale, measure)), scale)
    }

    /**
     * Titel für eine Kachel wie `CalendarTextFit.title` in EstrichCore: der volle Titel, wenn er ganz passt; sonst der
     * Kurztitel (ganz oder seine ersten Wörter); sonst die passenden Wörter des vollen Titels; zuletzt der gekürzte Kurztitel.
     */
    fun title(full: String, short: String, available: Float, maxLines: Int, measure: (String) -> Float): Result {
        fun words(text: String) = text.split(' ', '\n', '\t').count { it.isNotEmpty() }
        fun complete(result: Result, text: String) = result.lines.isNotEmpty() && words(result.lines.joinToString(" ")) == words(text)
        val whole = fit(full, available, maxLines, measure, shorten = false)
        if (complete(whole, full)) return whole
        val brief = fit(short, available, maxLines, measure, shorten = false)
        if (complete(brief, short)) return brief
        if (brief.lines.isNotEmpty()) return brief
        if (whole.lines.isNotEmpty()) return whole
        return fit(if (words(short) == 0) full else short, available, maxLines, measure)
    }

    /** Schrift in schmalen Kacheln (Woche am Telefon): Grundgröße, notfalls etwas kleiner für zwei Buchstaben je Zeile. */
    val PIECE_SCALES = listOf(1f, 0.9f)

    /**
     * Titel für eine schmale Kachel (Woche am Telefon) wie `CalendarTextFit.narrowTitle` in EstrichCore: der volle Titel
     * oder der Kurztitel, wenn er in ganzen Wörtern ganz passt; sonst der Kurztitel in Wortstücken ([pieces]).
     */
    fun narrowTitle(full: String, short: String, available: Float, maxLines: Int, measure: (String) -> Float): Result {
        fun words(text: String) = text.split(' ', '\n', '\t').count { it.isNotEmpty() }
        for (text in listOf(full, short)) {
            if (words(text) == 0) continue
            val whole = fit(text, available, maxLines, measure, shorten = false)
            if (words(whole.lines.joinToString(" ")) == words(text)) return whole
        }
        return pieces(if (words(short) > 0) short else full, available, maxLines, measure)
    }

    /**
     * Text in Wortstücken wie `CalendarTextFit.pieces` in EstrichCore: Wörter, die in eine Zeile passen, bleiben ganz;
     * längere werden zeichenweise auf mehrere Zeilen verteilt, höchstens [maxLines]. Die Schrift wird nur kleiner
     * ([PIECE_SCALES]), wenn sonst weniger als zwei Buchstaben in die erste Zeile passten. Immer Text, wenn es einen gibt.
     */
    fun pieces(text: String, available: Float, maxLines: Int, measure: (String) -> Float): Result {
        val words = text.split(' ', '\n', '\t').filter { it.isNotEmpty() }
        if (words.isEmpty() || available.isNaN() || available.isInfinite() || available <= 0f || maxLines <= 0) return Result.ColorOnly
        val wanted = minOf(2, words.first().length)
        var first: List<String> = emptyList()
        for (scale in PIECE_SCALES) {
            val lines = chunked(words, available / scale, maxLines, measure)
            if (first.isEmpty()) first = lines
            if ((lines.firstOrNull()?.length ?: 0) >= wanted) return Result.Lines(lines, scale)
        }
        return Result.Lines(first, 1f)
    }

    internal fun chunked(words: List<String>, limit: Float, maxLines: Int, measure: (String) -> Float): List<String> {
        fun fits(value: String): Boolean = measure(value).let { !it.isNaN() && !it.isInfinite() && it <= limit }
        val lines = mutableListOf<String>()
        var current = ""
        for (word in words) {
            if (lines.size >= maxLines) break
            val joined = if (current.isEmpty()) word else "$current $word"
            if (fits(joined)) {
                current = joined
                continue
            }
            if (current.isNotEmpty()) {
                lines += current
                current = ""
                if (lines.size >= maxLines) break
            }
            if (fits(word)) {
                current = word
                continue
            }
            // Zu langes Wort: in gleich lange Stücke, jede Zeile mit mindestens einem Zeichen.
            val parts = split(word, ::fits)
            for ((index, part) in parts.withIndex()) {
                if (index == parts.size - 1) {
                    current = part
                } else {
                    lines += part
                    if (lines.size >= maxLines) break
                }
            }
            if (lines.size >= maxLines) {
                current = ""
                break
            }
        }
        if (current.isNotEmpty() && lines.size < maxLines) lines += current
        return lines
    }

    /**
     * Wort in Stücke, die je in eine Zeile passen: so wenige wie zeichenweise nötig, möglichst gleich lang („Nor“, „dri“,
     * „ng“ statt „Nor“, „drin“, „g“).
     */
    internal fun split(word: String, fits: (String) -> Boolean): List<String> {
        val greedy = mutableListOf<String>()
        var current = ""
        for (character in word) {
            val next = current + character
            if (current.isEmpty() || fits(next)) {
                current = next
            } else {
                greedy += current
                current = character.toString()
            }
        }
        if (current.isNotEmpty()) greedy += current
        val count = greedy.size
        if (count <= 1) return greedy
        val even = mutableListOf<String>()
        var index = 0
        for (part in 0 until count) {
            val size = word.length / count + if (part < word.length % count) 1 else 0
            even += word.substring(index, index + size)
            index += size
        }
        return if (even.all(fits)) even else greedy
    }

    /** Längster Anfang des Wortes mit „…“, der in [limit] passt; mindestens der erste Buchstabe. */
    internal fun shortened(word: String, limit: Float, measure: (String) -> Float): String {
        var count = word.length - 1
        while (count > 1) {
            val candidate = word.take(count) + "…"
            val size = measure(candidate)
            if (!size.isNaN() && size <= limit) return candidate
            count--
        }
        return word.take(1)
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
