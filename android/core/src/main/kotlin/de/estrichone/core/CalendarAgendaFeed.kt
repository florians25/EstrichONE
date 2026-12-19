package de.estrichone.core

import java.time.LocalDate
import java.time.LocalDateTime
import java.time.format.DateTimeFormatter

/**
 * Fortlaufende Terminübersicht (Terminplan, wie EstrichCore CalendarAgendaFeed): Zeilen nach Tagen gruppiert,
 * Monatsüberschriften, Wochentrenner („14. bis 20. Dezember“), leere Tage zusammengefasst („Keine Termine bis 18. Dez.“).
 * Heute steht immer als eigener Tag da, auch ohne Termine. Lücken enden am Wochen- bzw. Monatsende.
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

        /** Aufeinanderfolgende leere Tage [day] bis [to] (je einschließlich, in derselben Woche und im selben Monat). */
        data class Gap(override val day: LocalDate, val to: LocalDate) : Row {
            override val key: String get() = "g:$day"
        }

        /** Trenner einer Woche (innerhalb des Monats): erster und letzter Tag. */
        data class Week(override val day: LocalDate, val to: LocalDate) : Row {
            override val key: String get() = "w:$day"
        }
    }

    private val dayMonth = DateTimeFormatter.ofPattern("d. MMMM", Dates.german)
    private val dayOnly = DateTimeFormatter.ofPattern("d.", Dates.german)

    /** „14. bis 20. Dezember“, „1. bis 3. Januar“, ein einzelner Tag „31. Dezember“. */
    fun weekText(from: LocalDate, to: LocalDate): String = when {
        from == to -> to.format(dayMonth)
        from.month == to.month && from.year == to.year -> "${from.format(dayOnly)} bis ${to.format(dayMonth)}"
        else -> "${from.format(dayMonth)} bis ${to.format(dayMonth)}"
    }

    private fun weekEnd(day: LocalDate, last: LocalDate): LocalDate {
        var end = day
        while (true) {
            val next = end.plusDays(1)
            if (next.isAfter(last) || next.dayOfWeek.value == 1 || next.month != day.month) return end
            end = next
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
            val newMonth = first != month
            if (newMonth) {
                closeGap()
                result += Row.Month(first)
                month = first
            }
            if (newMonth || day.dayOfWeek.value == 1) {
                closeGap()
                result += Row.Week(day, weekEnd(day, to))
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
     *
     * Der neuere Stand gewinnt: ein Termin aus einem älteren Stand bleibt nur, wenn kein neuerer Stand seinen Zeitraum abdeckt.
     * Sonst stünden gelöschte oder verschobene Termine (Überlappung benachbarter Monate) weiter im Kalender.
     */
    fun merge(snapshots: List<CalendarSnapshot>): CalendarSnapshot? {
        val newest = snapshots.maxByOrNull { it.loadedAt } ?: return null
        if (snapshots.size == 1) return newest
        val events = LinkedHashMap<String, CalendarOccurrence>()
        val items = LinkedHashMap<String, CalendarOverlayItem>()
        val holidays = sortedMapOf<String, CalendarHoliday>()
        val covered = mutableListOf<Pair<LocalDate, LocalDate>>()
        for (snapshot in snapshots.sortedByDescending { it.loadedAt }) {
            for (event in snapshot.events) {
                val key = "${event.eventId.lowercase()}|${event.occurrenceDate.orEmpty()}"
                if (key !in events && covered.none { touches(event.start, event.end, it) }) events[key] = event
            }
            snapshot.overlay?.items?.forEach { item ->
                val key = "${item.layer}|${item.id.lowercase()}|${item.day}"
                val day = runCatching { LocalDate.parse(item.day.take(10)) }.getOrNull()
                if (key !in items && covered.none { day != null && !day.isBefore(it.first) && !day.isAfter(it.second) }) items[key] = item
            }
            snapshot.overlay?.holidays?.forEach { holidays.putIfAbsent(it.date, it) }
            range(snapshot)?.let { covered.add(it) }
        }
        val ordered = events.values.sortedBy { it.start }
        val overlay = (newest.overlay ?: snapshots.firstNotNullOfOrNull { it.overlay })
            ?.copy(items = items.values.toList(), holidays = holidays.values.toList())
        return newest.copy(events = ordered, overlay = overlay, from = snapshots.minOf { it.from }, to = snapshots.maxOf { it.to },
            isCurrent = snapshots.all { it.isCurrent })
    }

    private fun range(snapshot: CalendarSnapshot): Pair<LocalDate, LocalDate>? {
        val from = runCatching { LocalDate.parse(snapshot.from.take(10)) }.getOrNull() ?: return null
        val to = runCatching { LocalDate.parse(snapshot.to.take(10)) }.getOrNull() ?: return null
        return from to to
    }

    /** Termin [start, end) berührt die Tage [range] (einschließlich); unlesbare Zeiten gelten als nicht abgedeckt. */
    private fun touches(start: String, end: String, range: Pair<LocalDate, LocalDate>): Boolean {
        val begin = runCatching { LocalDateTime.parse(start) }.getOrNull() ?: return false
        val finish = runCatching { LocalDateTime.parse(end) }.getOrNull() ?: return false
        return begin.isBefore(range.second.plusDays(1).atStartOfDay()) && (finish.isAfter(range.first.atStartOfDay()) || finish == begin && !begin.isBefore(range.first.atStartOfDay()))
    }
}
