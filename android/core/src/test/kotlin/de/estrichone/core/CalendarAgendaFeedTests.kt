package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime

@DisplayName("Kalender: Terminübersicht und Seiten")
class CalendarAgendaFeedTests {
    private fun entry(id: String, start: String, end: String, allDay: Boolean = false) =
        CalendarEntry(id, id, null, LocalDateTime.parse(start), LocalDateTime.parse(end), allDay, "#0A6ED1")

    private fun describe(rows: List<CalendarAgendaFeed.Row>) = rows.map { row ->
        when (row) {
            is CalendarAgendaFeed.Row.Month -> "M${row.day.monthValue}"
            is CalendarAgendaFeed.Row.Day -> "D${row.day.dayOfMonth}:${row.entries.joinToString("+") { it.id }}"
            is CalendarAgendaFeed.Row.Gap -> "G${row.day.dayOfMonth}-${row.to.dayOfMonth}"
            is CalendarAgendaFeed.Row.Week -> "W${row.day.dayOfMonth}-${row.to.dayOfMonth}"
        }
    }

    @Test
    fun `Übersicht gruppiert nach Tagen, heute immer, leere Tage zusammengefasst`() {
        val entries = listOf(
            entry("heute früh", "2026-12-15T08:00", "2026-12-15T09:00"),
            entry("ganztägig", "2026-12-15T00:00", "2026-12-16T00:00", allDay = true),
            entry("Freitag", "2026-12-18T10:00", "2026-12-18T11:00"),
            entry("über Neujahr", "2026-12-31T00:00", "2027-01-02T00:00", allDay = true),
        )
        val rows = CalendarAgendaFeed.rows(entries, LocalDate.of(2026, 12, 14), LocalDate.of(2027, 1, 4), LocalDate.of(2026, 12, 15))
        assertEquals(listOf("M12", "W14-20", "G14-14", "D15:ganztägig+heute früh", "G16-17", "D18:Freitag", "G19-20", "W21-27", "G21-27",
            "W28-31", "G28-30", "D31:über Neujahr", "M1", "W1-3", "D1:über Neujahr", "G2-3", "W4-4", "G4-4"), describe(rows))
        assertEquals(rows.size, rows.map { it.key }.toSet().size)
        val empty = CalendarAgendaFeed.rows(emptyList(), LocalDate.of(2026, 12, 14), LocalDate.of(2026, 12, 20), LocalDate.of(2026, 12, 15))
        assertEquals(listOf("M12", "W14-20", "G14-14", "D15:", "G16-20"), describe(empty))
        assertEquals("14. bis 20. Dezember", CalendarAgendaFeed.weekText(LocalDate.of(2026, 12, 14), LocalDate.of(2026, 12, 20)))
        assertEquals("31. Dezember", CalendarAgendaFeed.weekText(LocalDate.of(2026, 12, 31), LocalDate.of(2026, 12, 31)))
        assertTrue(CalendarAgendaFeed.gapText(LocalDate.of(2026, 12, 16), LocalDate.of(2026, 12, 18)).startsWith("Keine Termine bis 18. Dez"))
        assertTrue(CalendarAgendaFeed.gapText(LocalDate.of(2026, 12, 16), LocalDate.of(2026, 12, 16)).startsWith("Keine Termine am 16. Dez"))
    }

    @Test
    fun `Hunderte Termine stehen je Tag richtig`() {
        val entries = (1..28).flatMap { day -> (6 until 18).map { hour -> entry("t$day-$hour", "2027-02-%02dT%02d:00".format(day, hour), "2027-02-%02dT%02d:45".format(day, hour)) } }
        val rows = CalendarAgendaFeed.rows(entries, LocalDate.of(2027, 2, 1), LocalDate.of(2027, 2, 28), LocalDate.of(2026, 12, 15))
        val days = rows.filterIsInstance<CalendarAgendaFeed.Row.Day>()
        assertEquals(28, days.size)
        assertTrue(days.all { it.entries.size == 12 })
    }

    @Test
    fun `Seiten monatsweise, beim Öffnen heute, danach Folge- und Vormonat`() {
        val today = LocalDate.of(2026, 12, 15)
        assertEquals(LocalDate.of(2026, 12, 1), CalendarPaging.page(today))
        assertEquals(LocalDate.of(2026, 11, 30) to LocalDate.of(2027, 1, 10), CalendarPaging.range(LocalDate.of(2026, 12, 1)))
        assertEquals(listOf(LocalDate.of(2026, 12, 1), LocalDate.of(2027, 1, 1), LocalDate.of(2026, 11, 1)), CalendarPaging.initialPages(today))
        assertEquals(LocalDate.of(2026, 11, 1) to LocalDate.of(2027, 1, 31),
            CalendarPaging.span(setOf(LocalDate.of(2027, 1, 1), LocalDate.of(2026, 11, 1), LocalDate.of(2026, 12, 1))))
        assertNull(CalendarPaging.span(emptySet()))
    }

    @Test
    fun `Seiten zusammenführen ohne Doppelte, neuester Stand gewinnt`() {
        fun occurrence(id: String, start: String, title: String) = CalendarOccurrence(eventId = id, start = start, end = start, title = title, calendarId = "k1")
        fun snapshot(events: List<CalendarOccurrence>, from: String, to: String, at: Long, current: Boolean = true) = CalendarSnapshot(
            emptyList(), emptyList(), events, CalendarOverlay(from, to, holidays = listOf(CalendarHoliday(from, "Feiertag"))), from, to,
            Instant.ofEpochSecond(at), current,
        )
        val older = snapshot(listOf(occurrence("a", "2026-12-31T09:00:00", "alt"), occurrence("b", "2026-12-02T09:00:00", "Dezember")), "2026-11-30", "2027-01-10", 100)
        val newer = snapshot(listOf(occurrence("a", "2026-12-31T09:00:00", "neu"), occurrence("c", "2027-01-20T09:00:00", "Januar")), "2026-12-28", "2027-02-07", 200,
            current = false)
        val merged = CalendarPaging.merge(listOf(newer, older))!!
        assertEquals(3, merged.events.size)
        assertEquals("neu", merged.events.first { it.eventId == "a" }.title)
        assertEquals("2026-11-30", merged.from)
        assertEquals("2027-02-07", merged.to)
        assertFalse(merged.isCurrent)
        assertEquals(listOf("2026-11-30", "2026-12-28"), merged.overlay?.holidays?.map { it.date })
        assertNull(CalendarPaging.merge(emptyList()))
    }
}
