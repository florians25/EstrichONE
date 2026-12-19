package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.LocalDate
import java.time.LocalDateTime

/** Wiederholung wie im Web (web/test/calendarEventText.test.ts) und auf iOS: gleiche Vorlagen, gleiche Texte. */
@DisplayName("Kalender: Wiederholung")
class CalendarRepeatTests {
    /** Dienstag, 15. Dezember 2026. */
    private val start = LocalDate.of(2026, 12, 15)

    private fun rule(frequency: String, interval: Int = 1, weekdays: List<String>? = null, until: String? = null, count: Int? = null) =
        CalendarRecurrence(frequency, interval, weekdays, until, count)

    @Test
    fun `Vorlagen passend zum ersten Termin`() {
        assertEquals(listOf("Nie", "Täglich", "Werktags (Mo bis Fr)", "Wöchentlich am Dienstag", "Monatlich am 15.", "Jährlich am 15. Dezember", "Benutzerdefiniert"),
            CalendarRepeat.options(start).map { it.text })
        assertEquals(listOf("monday", "tuesday", "wednesday", "thursday", "friday"), CalendarRepeat.rule(CalendarRepeat.Preset.Workdays, start)?.weekdays)
        assertEquals(listOf("tuesday"), CalendarRepeat.rule(CalendarRepeat.Preset.Weekly, start)?.weekdays)
        assertNull(CalendarRepeat.rule(CalendarRepeat.Preset.None, start))
        assertNull(CalendarRepeat.rule(CalendarRepeat.Preset.Custom, start))
    }

    @Test
    fun `Vorlage einer gespeicherten Regel, sonst benutzerdefiniert`() {
        assertEquals(CalendarRepeat.Preset.None, CalendarRepeat.preset(null, start))
        assertEquals(CalendarRepeat.Preset.None, CalendarRepeat.preset(rule("none"), start))
        assertEquals(CalendarRepeat.Preset.Weekly, CalendarRepeat.preset(rule("weekly", weekdays = listOf("tuesday")), start))
        assertEquals(CalendarRepeat.Preset.Weekly, CalendarRepeat.preset(rule("weekly"), start))
        assertEquals(CalendarRepeat.Preset.Workdays, CalendarRepeat.preset(rule("weekly", weekdays = listOf("friday", "monday", "tuesday", "wednesday", "thursday")), start))
        assertEquals(CalendarRepeat.Preset.Custom, CalendarRepeat.preset(rule("weekly", weekdays = listOf("monday")), start))
        assertEquals(CalendarRepeat.Preset.Custom, CalendarRepeat.preset(rule("daily", interval = 2), start))
        assertEquals(CalendarRepeat.Preset.Custom, CalendarRepeat.preset(rule("monthly", count = 5), start))
        assertEquals(CalendarRepeat.Preset.Yearly, CalendarRepeat.preset(rule("yearly"), start))
    }

    @Test
    fun `Regel als lesbarer Satz und Zusammenfassung`() {
        assertEquals("", CalendarRepeat.text(rule("none"), start))
        assertEquals("Wöchentlich am Dienstag", CalendarRepeat.text(rule("weekly", weekdays = listOf("tuesday")), start))
        assertEquals("Alle 2 Wochen am Montag und Mittwoch, bis 31.03.2027",
            CalendarRepeat.text(rule("weekly", 2, listOf("wednesday", "monday"), until = "2027-03-31"), start))
        assertEquals("Alle 3 Tage, 10 Mal", CalendarRepeat.text(rule("daily", 3, count = 10), start))
        assertEquals("Werktags (Mo bis Fr)", CalendarRepeat.text(rule("weekly", weekdays = CalendarRepeat.workdays), start))
        assertEquals("Alle 2 Monate am 15.", CalendarRepeat.text(rule("monthly", 2), start))
        assertEquals("Jährlich am 15. Dezember", CalendarRepeat.text(rule("yearly"), start))
        assertEquals("Wöchentlich am Montag, Mittwoch und Freitag", CalendarRepeat.text(rule("weekly", weekdays = listOf("monday", "wednesday", "friday")), start))
        assertEquals("Wöchentlich am Mittwoch, bis 28.04.2027.", CalendarRepeat.summary(rule("weekly", weekdays = listOf("wednesday"), until = "2027-04-28"), start))
        assertEquals("", CalendarRepeat.summary(null, start))
    }

    @Test
    fun `Benutzerdefiniert mit Vorschlägen aus dem Beginn, Regel bauen und lesen`() {
        val suggested = CalendarRepeatCustom.of(null, start)
        assertEquals("weekly", suggested.frequency)
        assertEquals(1, suggested.interval)
        assertEquals(setOf("tuesday"), suggested.weekdays)
        assertEquals(CalendarRepeatCustom.End.Never, suggested.end)
        assertEquals(LocalDate.of(2027, 3, 15), suggested.until)
        assertEquals(10, suggested.count)
        assertEquals(rule("weekly", weekdays = listOf("tuesday")), suggested.rule())

        val custom = suggested.copy(interval = 2).toggle("monday").toggle("friday").toggle("tuesday")
            .copy(end = CalendarRepeatCustom.End.Until, until = LocalDate.of(2027, 4, 28))
        assertEquals(listOf("monday", "friday"), custom.orderedWeekdays)
        assertEquals(rule("weekly", 2, listOf("monday", "friday"), until = "2027-04-28"), custom.rule())
        assertEquals("Alle 2 Wochen am Montag und Freitag, bis 28.04.2027.", CalendarRepeat.summary(custom.rule(), start))

        // Der letzte Wochentag bleibt gewählt; ein einzelner folgt dem Beginn.
        assertEquals(setOf("tuesday"), suggested.toggle("tuesday").weekdays)
        assertEquals(setOf("thursday"), suggested.follow(LocalDate.of(2026, 12, 17)).weekdays)

        val read = CalendarRepeatCustom.of(rule("daily", 3, count = 12), start)
        assertEquals("daily", read.frequency)
        assertEquals(3, read.interval)
        assertEquals(CalendarRepeatCustom.End.Count, read.end)
        assertEquals(12, read.count)
        assertEquals(rule("daily", 3, count = 12), read.rule())
        val until = CalendarRepeatCustom.of(rule("monthly", until = "2027-06-30"), start)
        assertEquals(CalendarRepeatCustom.End.Until, until.end)
        assertEquals(LocalDate.of(2027, 6, 30), until.until)
        assertEquals("Woche", CalendarRepeatCustom.unit("weekly", 1))
        assertEquals("Wochen", CalendarRepeatCustom.unit("weekly", 2))
        assertEquals("Tage", CalendarRepeatCustom.unit("daily", 5))
        assertEquals(listOf("Nie", "Am", "Nach"), CalendarRepeatCustom.End.entries.map { it.title })
    }

    @Test
    fun `Auswahl im Formular als Vorlage oder benutzerdefiniert`() {
        val none = CalendarRepeatChoice.of(null, start)
        assertEquals(CalendarRepeat.Preset.None, none.preset)
        assertNull(none.rule(start))
        assertEquals(CalendarRepeat.workdays, none.copy(preset = CalendarRepeat.Preset.Workdays).rule(start)?.weekdays)
        val custom = none.copy(preset = CalendarRepeat.Preset.Custom, custom = none.custom.copy(end = CalendarRepeatCustom.End.Count, count = 6))
        assertEquals("Wöchentlich am Dienstag, 6 Mal.", custom.summary(start))
        val stored = CalendarRepeatChoice.of(rule("weekly", 2, listOf("tuesday")), start)
        assertEquals(CalendarRepeat.Preset.Custom, stored.preset)
        assertEquals(2, stored.custom.interval)
    }

    @Test
    fun `Serie bearbeiten, aus einem späteren Termin bleibt der erste Tag, dieser und folgende behält die Regel`() {
        val detail = CalendarEventDetail(id = "s1", calendarId = "k1", title = "Frühbesprechung", start = "2026-11-02T07:00:00", end = "2026-11-02T07:30:00",
            recurrence = rule("weekly", weekdays = CalendarRepeat.workdays), canEdit = true, version = 2)
        val occurrence = CalendarOccurrence(eventId = "s1", occurrenceDate = "2026-11-05", start = "2026-11-05T07:00:00", end = "2026-11-05T07:30:00",
            title = "Frühbesprechung", calendarId = "k1", calendarName = "Kolonne", calendarColor = "#0A6ED1", canEdit = true, isRecurring = true)
        // Ganze Serie: Uhrzeit von 7:00 auf 7:30 geändert, gespeichert ab dem ersten Termin.
        val whole = CalendarEventDraft.editing(detail, occurrence, CalendarEditScope.Series)
        assertEquals(LocalDateTime.of(2026, 11, 5, 7, 0), whole.start)
        val moved = whole.copy(start = LocalDateTime.of(2026, 11, 5, 7, 30), end = LocalDateTime.of(2026, 11, 5, 8, 15)).payload()
        assertEquals("2026-11-02T07:30:00", moved.str("start"))
        assertEquals("2026-11-02T08:15:00", moved.str("end"))
        assertNull(moved["seriesId"])
        assertEquals(5, moved.obj("recurrence")?.arr("weekdays")?.size)

        // Dieser und alle folgenden: eigener Termin ab diesem Tag (neue Kennung), Regel änderbar und mitgesendet.
        val following = CalendarEventDraft.editing(detail, occurrence, CalendarEditScope.Following).copy(recurrence = rule("weekly", weekdays = listOf("thursday")))
        val payload = following.payload()
        assertEquals("following", payload.str("scope"))
        assertEquals("s1", payload.str("seriesId"))
        assertEquals("2026-11-05T07:00:00", payload.str("start"))
        assertEquals(listOf("thursday"), payload.obj("recurrence")?.strings("weekdays"))
        val agenda = CalendarAgenda(LocalStore(MemoryStorage()), null)
        val id = agenda.save(following)
        org.junit.jupiter.api.Assertions.assertNotEquals("s1", id)

        // Nur dieser Termin: ohne Wiederholung.
        val single = CalendarEventDraft.editing(detail, occurrence, CalendarEditScope.Occurrence)
        assertNull(single.recurrence)
        assertNull(single.payload()["recurrence"])

        // „Nie“ wird bei der ganzen Serie ausdrücklich gesendet.
        assertEquals("none", CalendarEventDraft.editing(detail).copy(recurrence = null).payload().obj("recurrence")?.str("frequency"))
    }
}
