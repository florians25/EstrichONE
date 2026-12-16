package de.estrichone.core

import java.time.LocalDate
import java.time.LocalDateTime
import java.time.temporal.ChronoUnit
import kotlin.math.roundToInt

/**
 * Rechenwerk des Zeitrasters (Tag, 3 Tage, Woche), wie `CalendarGridMath` in EstrichCore: Stundenhöhe, Raster beim Ziehen,
 * Verschieben über Tage, Dauer und erste Stunde. Alle Werte sind begrenzt: kein `roundToInt()` auf NaN (wirft in Kotlin),
 * keine Division durch null, keine negativen Größen.
 */
object CalendarGridMath {
    const val DEFAULT_HOUR_HEIGHT = 56f
    const val MINIMUM_HOUR_HEIGHT = 32f
    const val MAXIMUM_HOUR_HEIGHT = 120f
    const val SNAP_MINUTES = 15
    private const val MINUTES_PER_DAY = 24 * 60

    /** Stundenhöhe aus dem Speicher oder der Geste, immer im erlaubten Bereich (auch bei 0, negativ oder NaN). */
    fun clampedHourHeight(value: Float): Float = if (value.isNaN() || value.isInfinite()) DEFAULT_HOUR_HEIGHT
    else value.coerceIn(MINIMUM_HOUR_HEIGHT, MAXIMUM_HOUR_HEIGHT)

    /** Zwei Finger: neue Stundenhöhe aus der bisherigen und dem Faktor. */
    fun zoomed(base: Float, factor: Float): Float {
        val start = clampedHourHeight(base)
        if (factor.isNaN() || factor.isInfinite() || factor <= 0f) return start
        return clampedHourHeight(start * factor)
    }

    /** Auf das Raster runden (höchstens zwei Tage in jede Richtung). */
    fun snapped(minutes: Float, step: Int = SNAP_MINUTES): Int {
        if (minutes.isNaN() || minutes.isInfinite() || step <= 0) return 0
        val limit = 2f * MINUTES_PER_DAY
        return (minutes.coerceIn(-limit, limit) / step).roundToInt() * step
    }

    /** Verschiebung in Rasterschritten aus Pixeln bei `hourPx` Pixeln je Stunde. */
    fun snapped(px: Float, hourPx: Float, step: Int = SNAP_MINUTES): Int {
        if (px.isNaN() || px.isInfinite() || hourPx.isNaN() || hourPx.isInfinite() || hourPx <= 0f) return 0
        return snapped(px / hourPx * 60f, step)
    }

    /** Minuten im Tag an einer Stelle des Rasters (zum Anlegen), auf 0 bis 23:59 begrenzt. */
    fun minuteAt(px: Float, hourPx: Float): Int {
        if (px.isNaN() || px.isInfinite() || hourPx.isNaN() || hourPx.isInfinite() || hourPx <= 0f) return 0
        return (px / hourPx * 60f).coerceIn(0f, MINUTES_PER_DAY - 1f).toInt()
    }

    /** Tage beim waagrechten Ziehen: nur innerhalb des Zeitraums (Index 0 bis `count - 1`). */
    fun dayShift(translation: Float, column: Float, index: Int, count: Int): Int {
        if (count <= 0 || index !in 0 until count || translation.isNaN() || translation.isInfinite() || column.isNaN() || column.isInfinite() || column <= 0f) return 0
        val raw = (translation / column).coerceIn(-count.toFloat(), count.toFloat()).roundToInt()
        return raw.coerceIn(-index, count - 1 - index)
    }

    /** Termin verschieben: erst um Kalendertage, dann um Minuten; die Dauer bleibt (Ende vor Beginn gilt als 0 Minuten). */
    fun shifted(start: LocalDateTime, end: LocalDateTime, days: Int, minutes: Int): Pair<LocalDateTime, LocalDateTime>? {
        if (days == 0 && minutes == 0) return null
        val duration = ChronoUnit.MINUTES.between(start, end).coerceAtLeast(0)
        val moved = start.plusDays(days.toLong()).plusMinutes(minutes.toLong())
        return moved to moved.plusMinutes(duration)
    }

    /** Neue Dauer über den Griff, mindestens `minimum` Minuten; ohne Änderung `null`. */
    fun resizedEnd(start: LocalDateTime, end: LocalDateTime, minutes: Int, minimum: Int = SNAP_MINUTES): LocalDateTime? {
        if (minutes == 0) return null
        val base = maxOf(start, end)
        val result = maxOf(base.plusMinutes(minutes.toLong()), start.plusMinutes(minimum.coerceAtLeast(0).toLong()))
        return if (result == base) null else result
    }

    /**
     * Erste sichtbare Stunde: ohne heute im Zeitraum 7 Uhr. Mit heute ab 7 Uhr (früh am Morgen eine Stunde vor jetzt), aber spät
     * genug, dass die Jetzt-Linie mit zwei Stunden Abstand zum unteren Rand sichtbar bleibt ([visibleHours] Stunden passen).
     */
    fun startHour(days: List<LocalDate>, now: LocalDateTime, visibleHours: Int = 8): Int {
        if (now.toLocalDate() !in days) return 7
        val visible = visibleHours.coerceIn(1, 24)
        val preferred = maxOf(minOf(7, now.hour - 1), now.hour - visible + 2)
        return preferred.coerceIn(0, 24 - visible)
    }

    /** Kompakte Darstellung (Telefon hochkant, Woche): schmale Tagesspalten (dp). */
    /** Gemeinsamer Schriftfaktor eines Blocks: bis höchstens [minimum] verkleinern, damit das breiteste Wort passt; ungültig ergibt 1. */
    fun fittedScale(widestWord: Float, available: Float, minimum: Float = 0.8f): Float {
        if (!widestWord.isFinite() || !available.isFinite() || widestWord <= 0f || available <= 0f) return 1f
        return (available / widestWord).coerceIn(minimum, 1f)
    }

    /** Uhrzeit in den Terminblöcken: in der Woche auf dem Handy nur der Titel (Uhrzeit im Detail, in Tag und 3 Tagen, auf dem Tablet). */
    fun showsTime(dayCount: Int, phone: Boolean): Boolean = !(phone && dayCount > 3)

    fun isCompact(columnWidth: Float): Boolean = columnWidth < 72f
}

/** Balken einer Kopfzeile mit höchstens [capacity] Zeilen: sichtbare Balken und je Tag die Zahl der ausgeblendeten („+n“). */
fun CalendarDayLayout.visibleBars(bars: List<CalendarDayLayout.Bar>, dayCount: Int, capacity: Int): Pair<List<CalendarDayLayout.Bar>, List<Int>> {
    if (dayCount <= 0) return emptyList<CalendarDayLayout.Bar>() to emptyList()
    val limit = capacity.coerceAtLeast(1)
    val valid = bars.mapNotNull { bar ->
        val low = minOf(bar.first, bar.last)
        val high = maxOf(bar.first, bar.last)
        if (high < 0 || low >= dayCount) null else bar.copy(first = low.coerceAtLeast(0), last = high.coerceAtMost(dayCount - 1), lane = bar.lane.coerceAtLeast(0))
    }
    val overflowing = (0 until dayCount).map { index -> valid.any { it.first <= index && it.last >= index && it.lane >= limit } }
    val visible = valid.filter { bar -> bar.lane < limit - 1 || (bar.lane == limit - 1 && (bar.first..bar.last).none { overflowing[it] }) }
    val hidden = (0 until dayCount).map { index ->
        valid.count { it.first <= index && it.last >= index } - visible.count { it.first <= index && it.last >= index }
    }
    return visible to hidden
}

/** Jede Kennung nur einmal (die erste gewinnt): doppelte Schlüssel lassen Compose-Listen abstürzen. */
fun List<CalendarEntry>.uniqueEntries(): List<CalendarEntry> = distinctBy { it.id }

/** Auswahl eines Termins: aktuelle Fassung nach dem Neuladen (gleiche Kennung, sonst Serie und Datum des Vorkommens). */
object CalendarSelection {
    fun current(selected: CalendarEntry, entries: List<CalendarEntry>): CalendarEntry {
        entries.firstOrNull { it.id == selected.id }?.let { return it }
        selected.occurrence?.let { occurrence ->
            entries.firstOrNull { it.occurrence?.eventId.equals(occurrence.eventId, ignoreCase = true) && it.occurrence?.occurrenceDate == occurrence.occurrenceDate }
                ?.let { return it }
        }
        selected.overlay?.let { item ->
            entries.firstOrNull { it.overlay?.id.equals(item.id, ignoreCase = true) && it.overlay?.layer == item.layer && it.overlay?.day == item.day }
                ?.let { return it }
        }
        return selected
    }

    /** Titel zum Anzeigen: leer wird „Beschäftigt“ (privater Termin) bzw. „Termin“. */
    fun title(entry: CalendarEntry): String = entry.title.trim().ifEmpty { if (entry.occurrence?.masked == true) "Beschäftigt" else "Termin" }

    private val leadingNumber = Regex("""^\d{2,4}-\d{1,5}(?=[\s:,|/-])""")

    /**
     * Kurztitel für schmale Spalten: Einsätze heißen „2026-090 Halle Gewerbering“, schmal bliebe nur die Nummer. Ohne führende
     * Bauakten-Nummer bleibt die Bezeichnung des Bauvorhabens; die Nummer steht im Detail und bei genügend Breite im vollen Titel.
     */
    fun shortTitle(entry: CalendarEntry): String {
        val full = title(entry)
        val number = (entry.overlay?.bauakteNumber ?: entry.occurrence?.bauakteNumber)?.trim()
        val rest = when {
            !number.isNullOrEmpty() && full.startsWith(number) -> full.substring(number.length)
            entry.overlay?.layer == "planning" -> leadingNumber.find(full)?.let { full.substring(it.range.last + 1) }
            else -> null
        } ?: return full
        val trimmed = rest.trim { it.isWhitespace() || it in ":,|/-" }
        if (trimmed.isNotEmpty()) return trimmed
        return (entry.overlay?.bauakteTitle ?: entry.occurrence?.bauakteTitle)?.trim().orEmpty().ifEmpty { full }
    }
}
