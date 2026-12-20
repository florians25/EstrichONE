package de.estrichone.core

import java.time.LocalDate
import java.time.LocalDateTime
import java.time.format.DateTimeFormatter

/**
 * Ansichten des Kalenders wie `CalendarViewKind` in EstrichCore. Vorgabe ist überall die Liste; die zuletzt gewählte Ansicht
 * bleibt gespeichert (gleiche Schlüssel auf iOS und Android). Die Woche gibt es nur auf dem Tablet (breite Ansicht): Am
 * Telefon wären sieben Spalten zu schmal für lesbare Termine, eine gespeicherte Woche öffnet dort als Liste.
 */
enum class CalendarViewKind(val stored: String) {
    Agenda("agenda"), Day("day"), ThreeDays("threeDays"), Week("week"), Month("month");

    /** Ansicht, die tatsächlich gezeigt wird: am Telefon wird die Woche zur Liste. */
    fun shown(regular: Boolean): CalendarViewKind = if (this in available(regular)) this else Agenda

    companion object {
        /** Ansichten, die das Gerät anbietet: am Telefon ohne Woche. */
        fun available(regular: Boolean): List<CalendarViewKind> = if (regular) entries.toList() else entries.filter { it != Week }

        /** Gespeicherte Ansicht oder die Liste; ältere Werte („Agenda“, „ThreeDays“) gelten weiter. Am Telefon nie die Woche. */
        fun restore(stored: String?, regular: Boolean): CalendarViewKind {
            val text = stored.orEmpty().trim().lowercase()
            return (entries.firstOrNull { it.stored.lowercase() == text } ?: Agenda).shown(regular)
        }
    }
}

/** Bausteine der Telefonansichten wie `CalendarPhone` in EstrichCore: Tagesliste, Markierungen im Monat und Zeitspalte der Liste. */
object CalendarPhone {
    private val CLOCK = DateTimeFormatter.ofPattern("HH:mm")

    /** Termine eines Tages als Liste (Monat, „+n“): jeder Eintrag einmal, ganztägige zuerst, dann nach Beginn. */
    fun dayList(entries: List<CalendarEntry>, day: LocalDate): List<CalendarEntry> =
        CalendarDayLayout.sortedForDay(entries.uniqueEntries().filter { it.touches(day) })

    /** Markierungen eines Tages im Monatsraster: höchstens [limit] farbige Balken, der Rest als Zahl („+n“). */
    fun dayMarks(entries: List<CalendarEntry>, day: LocalDate, limit: Int = 2): Pair<List<CalendarEntry>, Int> {
        val list = dayList(entries, day)
        val capacity = limit.coerceAtLeast(0)
        if (list.size <= capacity) return list to 0
        return list.take(capacity) to list.size - capacity
    }

    /** Zeitspalte links in der Liste: Beginn und Ende; „ganztägig“; mehrtägig am ersten Tag „ab 18:00“, am letzten „bis 10:00“. */
    fun timeColumn(entry: CalendarEntry, day: LocalDate): Pair<String, String?> {
        if (entry.allDay) return "ganztägig" to null
        if (entry.isBanner) {
            if (entry.start.toLocalDate() == day) return "ab ${clock(entry.start)}" to null
            if (entry.end.toLocalDate() == day) return "bis ${clock(entry.end)}" to null
            return "ganztägig" to null
        }
        return clock(entry.start) to clock(entry.end)
    }

    fun clock(time: LocalDateTime): String = time.format(CLOCK)
}
