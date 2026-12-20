package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.LocalDate
import java.time.LocalDateTime

/** Telefonansichten des Kalenders wie in EstrichCore (CalendarPhoneTests.swift). */
@DisplayName("Kalender: Telefonansichten")
class CalendarPhoneTests {
    private fun entry(id: String, start: String, end: String, allDay: Boolean = false) =
        CalendarEntry(id, id, null, LocalDateTime.parse(start), LocalDateTime.parse(end), allDay, "#0A6ED1")

    private val day = LocalDate.parse("2026-12-18")

    @Test
    fun `Zuletzt gewählte Ansicht, sonst überall die Liste, am Telefon nie die Woche`() {
        assertEquals(CalendarViewKind.Month, CalendarViewKind.restore("month", regular = false))
        assertEquals(CalendarViewKind.ThreeDays, CalendarViewKind.restore("threeDays", regular = true))
        assertEquals(CalendarViewKind.ThreeDays, CalendarViewKind.restore("ThreeDays", regular = false))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.restore("Agenda", regular = true))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.restore(null, regular = false))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.restore(null, regular = true))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.restore("", regular = true))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.restore("unbekannt", regular = false))
        // Gespeicherte Woche: auf dem Tablet weiter die Woche, am Telefon die Liste.
        assertEquals(CalendarViewKind.Week, CalendarViewKind.restore("week", regular = true))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.restore("week", regular = false))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.restore("Week", regular = false))
        CalendarViewKind.entries.filter { it != CalendarViewKind.Week }.forEach { assertEquals(it, CalendarViewKind.restore(it.stored, regular = false)) }
        CalendarViewKind.entries.forEach { assertEquals(it, CalendarViewKind.restore(it.stored, regular = true)) }
    }

    @Test
    fun `Ansichten je Gerät, Telefon ohne Woche`() {
        assertEquals(listOf(CalendarViewKind.Agenda, CalendarViewKind.Day, CalendarViewKind.ThreeDays, CalendarViewKind.Month),
            CalendarViewKind.available(regular = false))
        assertEquals(CalendarViewKind.entries.toList(), CalendarViewKind.available(regular = true))
        assertEquals(CalendarViewKind.Agenda, CalendarViewKind.Week.shown(regular = false))
        assertEquals(CalendarViewKind.Week, CalendarViewKind.Week.shown(regular = true))
    }

    @Test
    fun `Tagesliste nur mit Einträgen des Tages, jeder einmal, ganztägige zuerst`() {
        val list = listOf(
            entry("spaet", "2026-12-18T15:00", "2026-12-18T16:00"),
            entry("frueh", "2026-12-18T08:00", "2026-12-18T09:00"),
            entry("messe", "2026-12-17T00:00", "2026-12-19T00:00", allDay = true),
            entry("morgen", "2026-12-19T08:00", "2026-12-19T09:00"),
            entry("frueh", "2026-12-18T08:00", "2026-12-18T09:00"),
        )
        assertEquals(listOf("messe", "frueh", "spaet"), CalendarPhone.dayList(list, day).map { it.id })
        assertTrue(CalendarPhone.dayList(emptyList(), day).isEmpty())
    }

    @Test
    fun `Monat zeigt höchstens zwei Markierungen je Tag, der Rest als +n`() {
        val five = (0 until 5).map { entry("t$it", "2026-12-18T0${it + 1}:00", "2026-12-18T0${it + 2}:00") }
        val (shown, more) = CalendarPhone.dayMarks(five, day)
        assertEquals(listOf("t0", "t1"), shown.map { it.id })
        assertEquals(3, more)
        assertEquals(2 to 0, CalendarPhone.dayMarks(five.take(2), day).let { it.first.size to it.second })
        assertEquals(2 to 1, CalendarPhone.dayMarks(five.take(3), day).let { it.first.size to it.second })
        assertEquals(0 to 0, CalendarPhone.dayMarks(emptyList(), day).let { it.first.size to it.second })
        assertEquals(0 to 5, CalendarPhone.dayMarks(five, day, limit = -1).let { it.first.size to it.second })
    }

    @Test
    fun `Zeitspalte der Liste mit Beginn und Ende, ganztägig, ab und bis`() {
        assertEquals("07:05" to "09:30", CalendarPhone.timeColumn(entry("a", "2026-12-18T07:05", "2026-12-18T09:30"), day))
        val allDay = entry("b", "2026-12-18T00:00", "2026-12-20T00:00", allDay = true)
        assertEquals("ganztägig" to null, CalendarPhone.timeColumn(allDay, LocalDate.parse("2026-12-19")))
        val night = entry("c", "2026-12-18T18:00", "2026-12-20T10:00")
        assertEquals("ab 18:00" to null, CalendarPhone.timeColumn(night, day))
        assertEquals("ganztägig" to null, CalendarPhone.timeColumn(night, LocalDate.parse("2026-12-19")))
        assertEquals("bis 10:00" to null, CalendarPhone.timeColumn(night, LocalDate.parse("2026-12-20")))
    }
}
