package de.estrichone.core

import java.time.LocalDate
import java.time.temporal.ChronoUnit
import kotlin.math.ceil

/**
 * Gleichzeitige Termine im Zeitraster überlappend wie in gängigen Kalendern (wie `CalendarOverlap` in EstrichCore): Ein
 * später beginnender Termin liegt leicht eingerückt über dem früheren (mit Rand und Schatten), statt beide in schmale
 * Spalten zu teilen. Der frühere behält oben seine volle Titelzeile, denn ein darübergelegter Termin beginnt mindestens
 * `titleMinutes` später. Termine, die fast gleichzeitig beginnen, würden sich die Titel verdecken und stehen deshalb
 * nebeneinander in einer Reihe.
 *
 * Jede Kachel trägt Text: keine ist schmaler als `minimumWidth` (Einzug höchstens ein Viertel der Breite), keine kürzer als eine Textzeile
 * ([CalendarDayLayout.MINIMUM_MINUTES]). Passen in einer Reihe nicht alle Termine in Mindestbreite nebeneinander, fasst die
 * letzte Kachel der Reihe die übrigen mit Text zusammen („+3“). [Tile.z] ist die Zeichenreihenfolge (größer liegt oben).
 */
object CalendarOverlap {
    private const val MINUTES_PER_DAY = 24 * 60

    data class Tile(
        /** Kennung des Termins; bei einer Sammelkachel `more:` und die Kennung des ersten zusammengefassten Termins. */
        val id: String,
        val startMinute: Int,
        val endMinute: Int,
        /** Lage und Breite in derselben Einheit wie die übergebene Breite (dp). */
        val leading: Float,
        val width: Float,
        /** Einrückungsebene: 0 liegt unten, jede darübergelegte Reihe eine Ebene höher. */
        val depth: Int,
        /** Zeichenreihenfolge: spätere Kacheln liegen über früheren. */
        val z: Int,
        /** Bei einer Sammelkachel die zusammengefassten Termine, sonst leer. */
        val hidden: List<String> = emptyList(),
    ) {
        val isMore: Boolean get() = hidden.isNotEmpty()
        /** Liegt über einer anderen Kachel: mit Rand und Schatten zeichnen. */
        val isStacked: Boolean get() = depth > 0
    }

    /** Höhe der Titelzeile einer Kachel samt Innenabstand (dp). */
    const val TITLE_HEIGHT = 20f

    /** Minuten, die die Titelzeile bei dieser Stundenhöhe einnimmt (10 bis 60). */
    fun titleMinutes(hourHeight: Float): Int {
        if (hourHeight.isNaN() || hourHeight.isInfinite() || hourHeight <= 0f) return 30
        return ceil(TITLE_HEIGHT / hourHeight * 60f).toInt().coerceIn(10, 60)
    }

    /** Einzug je Ebene: ein Achtel der Spaltenbreite, mindestens 8 und höchstens 24. */
    fun indent(width: Float): Float {
        if (width.isNaN() || width.isInfinite() || width <= 0f) return 0f
        return (width * 0.125f).coerceIn(8f, 24f)
    }

    /**
     * Größter Einzug: ein Viertel der Breite, damit auch tief gestapelte Kacheln in schmalen Spalten (Woche) breit genug für
     * ihren Titel bleiben; nie mehr, als die Mindestbreite zulässt.
     */
    fun maximumIndent(total: Float, minimum: Float): Float {
        if (total.isNaN() || total.isInfinite() || total <= 0f) return 0f
        return maxOf(0f, minOf(total * 0.25f, total - maxOf(0f, minimum)))
    }

    data class Span(val id: String, val start: Int, val end: Int)

    private data class Item(val id: String, val start: Int, val end: Int)

    private class Row(val base: Float, val depth: Int, var latestStart: Int) {
        val members = mutableListOf<Pair<Item, Int>>()
        val columnEnds = mutableListOf<Int>()

        fun add(item: Item) {
            latestStart = maxOf(latestStart, item.start)
            val index = columnEnds.indexOfFirst { it <= item.start }
            if (index >= 0) {
                columnEnds[index] = item.end
                members += item to index
            } else {
                columnEnds += item.end
                members += item to columnEnds.size - 1
            }
        }

        fun active(minute: Int): Boolean = members.any { it.first.end > minute }
    }

    /** Kacheln eines Tages in Zeichenreihenfolge ([Tile.z] aufsteigend). */
    fun layout(entries: List<CalendarEntry>, day: LocalDate, width: Float, minimumWidth: Float, titleMinutes: Int): List<Tile> {
        val dayStart = day.atStartOfDay()
        val spans = entries.uniqueEntries().filter { it.touches(day) && !it.inHeader }.map { entry ->
            val start = ChronoUnit.MINUTES.between(dayStart, entry.start).coerceIn(0L, MINUTES_PER_DAY.toLong()).toInt()
            val end = ChronoUnit.MINUTES.between(dayStart, entry.end).coerceIn(start.toLong(), MINUTES_PER_DAY.toLong()).toInt()
            Span(entry.id, start, end)
        }
        return layoutSpans(spans, width, minimumWidth, titleMinutes)
    }

    /** Kern der Anordnung ohne Kalender (für Tests): Beginn und Ende in Minuten ab Tagesbeginn. */
    fun layoutSpans(spans: List<Span>, width: Float, minimumWidth: Float, titleMinutes: Int): List<Tile> {
        val total = if (width.isNaN() || width.isInfinite()) 0f else maxOf(0f, width)
        val minimum = if (minimumWidth.isNaN() || minimumWidth.isInfinite()) minOf(total, CalendarColumns.TEXT_MINIMUM_WIDTH)
            else minimumWidth.coerceIn(0f, total)
        val title = maxOf(1, titleMinutes)
        val step = indent(total)
        val seen = HashSet<String>()
        val items = spans.filter { seen.add(it.id) }.map { span ->
            val start = span.start.coerceIn(0, MINUTES_PER_DAY - CalendarDayLayout.MINIMUM_MINUTES)
            Item(span.id, start, minOf(MINUTES_PER_DAY, maxOf(span.end, start + CalendarDayLayout.MINIMUM_MINUTES)))
        }.sortedWith(compareBy<Item>({ it.start }, { -it.end }, { it.id }))

        val rows = mutableListOf<Row>()
        for (item in items) {
            val active = rows.filter { it.active(item.start) }
            // Beginnt fast gleichzeitig mit einer laufenden Reihe: daneben (sonst verdeckte er deren Titel).
            val joined = active.lastOrNull { item.start - it.latestStart < title }
            if (joined != null) {
                joined.add(item)
                continue
            }
            val parent = active.lastOrNull()
            // Darüberlegen: eine Ebene eingerückt, höchstens bis zu einem Viertel der Breite und nie schmaler als die
            // Mindestbreite (die Titelzeile der unteren bleibt ohnehin frei, weil die obere später beginnt).
            val row = if (parent != null) Row(minOf(parent.base + step, maximumIndent(total, minimum)), parent.depth + 1, item.start)
                else Row(0f, 0, item.start)
            row.add(item)
            rows += row
        }

        val result = mutableListOf<Tile>()
        for (row in rows) {
            val available = maxOf(0f, total - row.base)
            val count = maxOf(1, row.columnEnds.size)
            val capacity = if (minimum > 0f) maxOf(1, (available / minimum + 0.0001f).toInt()) else count
            val visible = if (count <= capacity) count else capacity - 1
            val slots = if (count <= capacity) count else capacity
            val unit = available / slots
            val shown = row.members.filter { it.second < visible }
            val hidden = row.members.filter { it.second >= visible }.map { it.first }.sortedWith(compareBy({ it.start }, { it.id }))
            // Zusammengefasste Termine: je zusammenhängendem Zeitabschnitt eine Kachel.
            val clusters = mutableListOf<MutableList<Item>>()
            var clusterEnd = Int.MIN_VALUE
            for (item in hidden) {
                if (clusters.isEmpty() || item.start >= clusterEnd) {
                    clusters += mutableListOf(item)
                    clusterEnd = item.end
                } else {
                    clusters.last() += item
                    clusterEnd = maxOf(clusterEnd, item.end)
                }
            }
            val ranges = clusters.map { list -> list.minOf { it.start } to list.maxOf { it.end } }
            for ((item, column) in shown.sortedWith(compareBy({ it.first.start }, { it.second }))) {
                // Nach rechts verbreitern, solange dort zur selben Zeit nichts steht.
                var span = 1
                while (column + span < slots) {
                    val next = column + span
                    val blocked = if (next >= visible) ranges.any { (from, to) -> from < item.end && to > item.start }
                        else shown.any { (other, otherColumn) -> otherColumn == next && other.start < item.end && other.end > item.start }
                    if (blocked) break
                    span++
                }
                result += Tile(item.id, item.start, item.end, row.base + column * unit, span * unit, row.depth, result.size)
            }
            for ((index, cluster) in clusters.withIndex()) {
                val (from, to) = ranges[index]
                result += Tile("more:" + cluster.first().id, from, to, row.base + visible * unit, available - visible * unit, row.depth,
                    result.size, cluster.map { it.id })
            }
        }
        return result
    }
}
