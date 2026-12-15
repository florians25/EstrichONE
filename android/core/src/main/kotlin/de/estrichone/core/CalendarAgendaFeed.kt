package de.estrichone.core

import java.time.LocalDate
import java.time.format.DateTimeFormatter

/**
 * Fortlaufende Terminübersicht (wie EstrichCore CalendarAgendaFeed): Zeilen nach Tagen gruppiert, Monatsüberschriften, leere Tage
 * zusammengefasst („Keine Termine bis 18. Dez.“). Heute steht immer als eigener Tag da, auch ohne Termine.
 */
object CalendarAgendaFeed {
    sealed interface Row {
        val key: String
        val day: LocalDate

        /** Überschrift eines Monats (Monatserster). */
        data class Month(override val day: LocalDate) : Row {
            override val key: String get() = "m:$day"
        }

        /** Tag mit seinen Einträgen (sortiert wie in der Tagesliste); leer nur für heute. */
        data class Day(override val day: LocalDate, val entries: List<CalendarEntry>) : Row {
            override val key: String get() = "d:$day"
        }

        /** Aufeinanderfolgende leere Tage [day] bis [to] (je einschließlich, im selben Monat). */
        data class Gap(override val day: LocalDate, val to: LocalDate) : Row {
            override val key: String get() = "g:$day"
        }
    }

    private val shortDate = DateTimeFormatter.ofPattern("d. MMM", Dates.german)

    /** Zeilen von [from] bis [to] (je einschließlich). Mehrtägige Einträge stehen an jedem berührten Tag. */
    fun rows(entries: List<CalendarEntry>, from: LocalDate, to: LocalDate, today: LocalDate): List<Row> {
        if (from.isAfter(to)) return emptyList()
        // Einträge je Tag einmal verteilen statt je Tag alle Einträge zu prüfen (Hunderte Termine bleiben flüssig).
        val byDay = HashMap<LocalDate, MutableList<CalendarEntry>>()
        for (entry in entries) {
            var day = maxOf(from, entry.start.toLocalDate())
            while (!day.isAfter(to) && entry.touches(day)) {
                byDay.getOrPut(day) { mutableListOf() } += entry
                day = day.plusDays(1)
            }
        }
        val result = mutableListOf<Row>()
        var gapStart: LocalDate? = null
        var gapEnd: LocalDate? = null
        var month: LocalDate? = null
        fun closeGap() {
            val start = gapStart
            val end = gapEnd
            if (start != null && end != null) result += Row.Gap(start, end)
            gapStart = null
            gapEnd = null
        }
        var day = from
        while (!day.isAfter(to)) {
            val first = day.withDayOfMonth(1)
            if (first != month) {
                closeGap()
                result += Row.Month(first)
                month = first
            }
            val items = byDay[day].orEmpty()
            if (items.isEmpty() && day != today) {
                if (gapStart == null) gapStart = day
                gapEnd = day
            } else {
                closeGap()
                result += Row.Day(day, CalendarDayLayout.sortedForDay(items))
            }
            day = day.plusDays(1)
        }
        closeGap()
        return result
    }

    /** „Keine Termine am 16. Dez.“ bzw. „Keine Termine bis 18. Dez.“ */
    fun gapText(from: LocalDate, to: LocalDate): String =
        if (from == to) "Keine Termine am ${to.format(shortDate)}" else "Keine Termine bis ${to.format(shortDate)}"
}

/**
 * Seiten des Kalenders: geladen wird monatsweise (sechs Wochen ab dem Montag vor dem Monatsersten, höchstens 62 Tage je Abruf).
 * Die Terminübersicht lädt beim Scrollen die angrenzenden Monate nach und führt sie zu einem Stand zusammen.
 */
object CalendarPaging {
    fun page(containing: LocalDate): LocalDate = containing.withDayOfMonth(1)

    fun range(page: LocalDate): Pair<LocalDate, LocalDate> = CalendarDayLayout.window(page)

    /** Beim Öffnen: der Monat von heute zuerst, dann der folgende und der vorige. */
    fun initialPages(today: LocalDate): List<LocalDate> = page(today).let { listOf(it, it.plusMonths(1), it.minusMonths(1)) }

    /** Sichtbarer Bereich der Übersicht: vom Monatsersten der ersten bis zum Monatsletzten der letzten Seite. */
    fun span(pages: Set<LocalDate>): Pair<LocalDate, LocalDate>? {
        val first = pages.minOrNull() ?: return null
        val last = pages.maxOrNull() ?: return null
        return page(first) to page(last).plusMonths(1).minusDays(1)
    }

    /**
     * Geladene Seiten zu einem Stand zusammenführen: Termine, Einträge der Ebenen und Feiertage ohne Doppelte, Kalender,
     * Ebenen und Kategorien aus dem neuesten Stand. Offline, sobald eine Seite nur gespeichert ist.
     */
    fun merge(snapshots: List<CalendarSnapshot>): CalendarSnapshot? {
        val newest = snapshots.maxByOrNull { it.loadedAt } ?: return null
        if (snapshots.size == 1) return newest
        val events = LinkedHashMap<String, CalendarOccurrence>()
        val items = LinkedHashMap<String, CalendarOverlayItem>()
        val holidays = sortedMapOf<String, CalendarHoliday>()
        for (snapshot in snapshots.sortedBy { it.loadedAt }) {
            snapshot.events.forEach { events["${it.eventId.lowercase()}|${it.occurrenceDate ?: it.start}"] = it }
            snapshot.overlay?.items?.forEach { items["${it.layer}|${it.id.lowercase()}|${it.day}"] = it }
            snapshot.overlay?.holidays?.forEach { holidays[it.date] = it }
        }
        val overlay = (newest.overlay ?: snapshots.firstNotNullOfOrNull { it.overlay })
            ?.copy(items = items.values.toList(), holidays = holidays.values.toList())
        return newest.copy(events = events.values.toList(), overlay = overlay, from = snapshots.minOf { it.from }, to = snapshots.maxOf { it.to },
            isCurrent = snapshots.all { it.isCurrent })
    }
}
