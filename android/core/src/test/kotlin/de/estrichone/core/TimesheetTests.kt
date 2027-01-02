package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.LocalDate

@DisplayName("Stundenzettel: gleiche Regeln wie auf iOS, im Web und auf dem Server")
class TimesheetTests {
    /** Erste Novemberwoche 2026: Mo 2. bis So 8., dazu Feiertag am Mi 4. (synthetisch). */
    private val week = listOf(
        TimesheetDay("2026-11-02", "Mo", start = "07:00:00", end = "16:00:00", breakMinutes = 30, site = "Neubau Musterstraße", away = true),
        TimesheetDay("2026-11-03", "Di"),
        TimesheetDay("2026-11-04", "Mi", holidayName = "Beispielfeiertag", kind = TimesheetDayKind.Holiday),
        TimesheetDay("2026-11-05", "Do", start = "06:30:00", end = "15:00:00"),
        TimesheetDay("2026-11-06", "Fr", kind = TimesheetDayKind.SickCertified),
        TimesheetDay("2026-11-07", "Sa", weekend = true), TimesheetDay("2026-11-08", "So", weekend = true),
        TimesheetDay("2026-11-09", "Mo"),
        TimesheetDay("2026-11-10", "Di", kind = TimesheetDayKind.Vacation, kindFraction = 0.5, fromAbsence = true),
    )

    private fun sheet(can: TimesheetAbilities = TimesheetAbilities(editAll = true)) = Timesheet("s1", "e1", "Beispiel, Anton", year = 2026, month = 11, monthTitle = "November 2026",
        hourlyRateEffective = 20.0, supplementEffective = 1.5, header = TimesheetHeader(hourlyRate = 20.0, pieceRate = 4.5), days = week, can = can, version = 7)

    private fun <T> check(parse: (String) -> Parsed<T>, vararg cases: Pair<String, T?>) =
        cases.forEach { (text, expected) -> assertEquals(expected?.let { Parsed.Value(it) } ?: if (text.isBlank()) Parsed.Empty else Parsed.Invalid, parse(text), "„$text“") }

    @Test
    fun `Uhrzeit und Pause wie in Excel tippen`() {
        check(TimesheetMath::parseTime, "7" to "07:00:00", "730" to "07:30:00", "0730" to "07:30:00", "7:30" to "07:30:00", "7.30" to "07:30:00", "7,3" to "07:30:00",
            "1630" to "16:30:00", "24" to "00:00:00", " " to null, "25" to null, "7:60" to null, "7:30:00" to null, "abc" to null, "12345" to null)
        check(TimesheetMath::parsePause, "0:30" to 30, "1:15" to 75, "0,5" to 30, "0.75" to 45, "1" to 60, "9" to 540, "30" to 30, "45" to 45, "" to null, "0:75" to null,
            "1:5" to null, "2000" to null, "x" to null)
    }

    @Test
    fun `Zahlen deutsch tippen und anzeigen`() {
        check(TimesheetMath::parseAmount, "1.234,5" to 1234.5, "1234,50 €" to 1234.5, "12.5" to 12.5, "85 m²" to 85.0, "-20" to -20.0, "" to null, "12,5,3" to null, "zwölf" to null)
        check(TimesheetMath::parseWorkers, "3" to 3, "0" to null, "100" to null, "1,5" to null)
        assertEquals("1.234,50", TimesheetMath.number(1234.5))
        assertEquals("0,01", TimesheetMath.number(0.005))
        assertEquals("1.234.567,89", TimesheetMath.number(1_234_567.891))
        assertEquals("-12,30", TimesheetMath.number(-12.3))
        assertEquals("185,00 €", TimesheetMath.money(185.0))
        assertEquals("8:30", TimesheetMath.duration(510))
        assertEquals("0:05", TimesheetMath.duration(5))
    }

    @Test
    fun `Arbeitsdauer, Lohn und Akkordvorschlag`() {
        assertEquals(510, TimesheetMath.workMinutes("07:00:00", "16:00:00", 30))
        assertEquals(480, TimesheetMath.workMinutes("22:00:00", "06:00:00", null))
        assertEquals(0, TimesheetMath.workMinutes("07:00:00", null, 30))
        assertEquals(1410, TimesheetMath.workMinutes("08:00:00", "08:00:00", 30))
        assertEquals(TimesheetMath.Amounts(170.0, 12.75, 182.75), TimesheetMath.amounts(510, 20.0, 1.5))
        assertEquals(191.25, TimesheetMath.pieceSuggestion(85.0, 2, 4.5))
        assertEquals(3.33, TimesheetMath.pieceSuggestion(10.0, 3, 1.0))
        assertEquals(382.5, TimesheetMath.pieceSuggestion(85.0, null, 4.5))
        assertNull(TimesheetMath.pieceSuggestion(85.0, 2, null))
        assertNull(TimesheetMath.pieceSuggestion(0.0, 2, 4.5))
    }

    @Test
    fun `Zeilen, Markierung, Hinweis aus Abwesenheiten und Summen`() {
        val rows = TimesheetEditing.rows(sheet())
        assertEquals(listOf("Mo 02.11.", "07:00", "0:30", "8:30"), rows[0].run { listOf(dayText, startText, pauseText, durationText) })
        assertEquals(listOf(TimesheetDayTone.Normal, TimesheetDayTone.Holiday, TimesheetDayTone.Sick, TimesheetDayTone.Weekend), listOf(0, 2, 4, 5).map { rows[it].tone })
        assertEquals("Krank mit AU", rows[4].kind.title)
        assertEquals(TimesheetKindChoice.VacationHalf, rows[8].kind)
        assertEquals(TimesheetRow.FROM_ABSENCE, rows[8].kindHint)
        assertNull(rows[8].copy(kind = TimesheetKindChoice.Vacation).kindHint)
        assertEquals(listOf("07:00 bis 16:00, Pause 0:30", "", "06:30 bis 15:00"), listOf(0, 1, 3).map { rows[it].timesSummary })
        assertNull(rows[0].pieceSummary)
        assertEquals("Akkord 120,00 €, 85,00 m², 2 Arbeiter", rows[1].copy(pieceText = "120", areaText = "85", workersText = "2").pieceSummary)
        assertEquals("06.11.", TimesheetEditing.shortDate("2026-11-06"))
        val totals = TimesheetEditing.totals(rows, 20.0, 1.5)
        assertEquals(TimesheetRowTotals(1020, 0.0, 0.0, 340.0, 365.5, 1), totals)
        assertEquals("17:00", totals.durationText)
    }

    @Test
    fun `Eingaben vereinheitlichen und Speichern mit Prüfung`() {
        val original = sheet()
        val rows = TimesheetEditing.rows(original).toMutableList()
        assertFalse(TimesheetEditing.hasChanges(original, rows, "4,50"))
        rows[1] = rows[1].copy(startText = "7", endText = "1530", pauseText = "30", areaText = "85", workersText = "2")
        assertEquals("8:00", rows[1].durationText)
        assertEquals(191.25, rows[1].suggestion(4.5))
        rows[1] = rows[1].normalized()
        assertEquals(listOf("07:00", "15:30", "0:30", "85,00"), rows[1].run { listOf(startText, endText, pauseText, areaText) })
        assertTrue(TimesheetEditing.hasChanges(original, rows, "4,50"))

        val request = TimesheetEditing.saveRequest(original, rows, "5")
        assertEquals(listOf<Any?>(7L, 5.0, 20.0, 9), listOf(request.version, request.header.pieceRate, request.header.hourlyRate, request.days.size))
        assertEquals(TimesheetDayInput("2026-11-03", "07:00:00", "15:30:00", 30, TimesheetDayKind.None, 1.0, null, 2, 85.0, null, null, false, null), request.days[1])
        assertEquals("Neubau Musterstraße", request.days[0].site)
        assertEquals(TimesheetDayKind.Vacation to 0.5, request.days[8].run { kind to kindFraction })

        rows[3] = rows[3].copy(endText = "25:00", pieceText = "zwölf")
        val error = assertThrows(TimesheetInputException::class.java) { TimesheetEditing.saveRequest(original, rows, null) }
        assertEquals("Bitte prüfen Sie die Eingaben am Do 05.11. (Ende, Akkord).", error.message)
        assertEquals("Bitte prüfen Sie den Akkordsatz je m².",
            assertThrows(TimesheetInputException::class.java) { TimesheetEditing.saveRequest(original, TimesheetEditing.rows(original), "vier") }.message)

        // JSON wie der Server es erwartet (Art als Text, leere Werte weggelassen).
        val json = EstrichOneApi.json.encodeToString(TimesheetDayInput.serializer(), request.days[1])
        assertTrue("\"kind\":\"none\"" in json && "\"start\":\"07:00:00\"" in json && "pieceAmount" !in json, json)
    }

    @Test
    fun `Auf folgende Tage übernehmen, nur leere Arbeitstage ohne Art`() {
        val rows = TimesheetEditing.rows(sheet())
        assertEquals(listOf("2026-11-06", "2026-11-13", "2026-11-13", "2026-11-30"),
            listOf("2026-11-02", "2026-11-06", "2026-11-07", "2026-11-27").map { TimesheetEditing.copyUntilWeek(it, "2026-11-30") })
        val copied = TimesheetEditing.copy(rows, "2026-11-02", "2026-11-30", TimesheetCopyOptions())
        assertEquals(listOf("2026-11-03", "2026-11-09"), copied.dates)
        assertEquals(listOf("07:00", "0:30", "Neubau Musterstraße"), copied.rows[1].run { listOf(startText, pauseText, site) })
        assertTrue(copied.rows[1].away)
        assertEquals("06:30", copied.rows[3].startText)
        val overwrite = TimesheetEditing.copy(rows, "2026-11-02", "2026-11-06", TimesheetCopyOptions(site = false, away = false, overwrite = true))
        assertEquals(listOf("2026-11-03", "2026-11-05"), overwrite.dates)
        assertEquals("07:00" to "", overwrite.rows[3].run { startText to site })
        assertTrue(TimesheetEditing.copy(rows, "2026-11-02", "2026-11-30", TimesheetCopyOptions(false, false, false, false)).dates.isEmpty())
        assertEquals("06:30 bis 15:00", TimesheetEditing.sameAsPrevious(rows, "2026-11-09")?.timesSummary)
        assertNull(TimesheetEditing.sameAsPrevious(rows, "2026-11-05"))
        assertNull(TimesheetEditing.sameAsPrevious(rows, "2026-11-02"))
    }

    @Test
    fun `Blättern von Tag zu Tag`() {
        val dates = week.map { it.date }
        assertEquals(TimesheetDayPosition(1, 9, null, "2026-11-03"), TimesheetDayPosition.of(dates, "2026-11-02"))
        assertEquals("Tag 9 von 9" to null, TimesheetDayPosition.of(dates, "2026-11-10")?.run { text to next })
        assertNull(TimesheetDayPosition.of(dates, "2026-12-01"))
        assertEquals(listOf("Dienstag, 8. Dezember", "Sonntag, 1. November", "kein Datum"),
            listOf("2026-12-08", "2026-11-01", "kein Datum").map(TimesheetEditing::longDayTitle))
    }

    @Test
    fun `Rechte und Ablaufschritte`() {
        val on = AppModules(mapOf("timesheets" to true))
        assertTrue(TimesheetAccess(on, setOf("timesheets.edit")).isVisible)
        assertTrue(TimesheetAccess(on, setOf("timesheets.piecework")).run { isVisible && isPieceworkOnly })
        assertFalse(TimesheetAccess(on, setOf("timesheets.own")).isVisible)
        assertFalse(TimesheetAccess(AppModules(mapOf("timesheets" to false)), setOf("timesheets.edit")).isVisible)
        assertEquals(TimesheetEditMode.All, TimesheetEditMode.of(TimesheetAbilities(editAll = true)))
        val piecework = TimesheetEditMode.of(TimesheetAbilities(editPiecework = true))
        assertEquals(listOf(TimesheetField.Piece, TimesheetField.Workers, TimesheetField.Area), TimesheetField.entries.filter(piecework::allows))
        assertFalse(TimesheetEditMode.of(TimesheetAbilities()).isEditable)
        assertEquals(listOf(TimesheetAction.HandOver, TimesheetAction.Close), TimesheetAction.available(TimesheetAbilities(editAll = true, handOver = true, close = true)))
        assertEquals(listOf(TimesheetAction.Return), TimesheetAction.available(TimesheetAbilities(editPiecework = true, giveBack = true)))
    }

    @Test
    fun `Monat, Suche und Antwort des Servers lesen`() {
        val december = LocalDate.of(2026, 12, 7)
        assertEquals(TimesheetMonth(2026, 11), TimesheetMonth.standard(december))
        assertEquals("Dezember 2025", TimesheetMonth(2026, 1).previous.title)
        assertEquals(TimesheetMonth(2027, 1), TimesheetMonth(2026, 12).next)
        assertEquals(TimesheetMonth(2026, 12), TimesheetMonth.recent(december).first())
        val items = listOf(TimesheetListItem("1", "Müller, Jörg", "104", "s1", TimesheetStatus.Draft), TimesheetListItem("2", "Beispiel, Anton"))
        assertEquals(listOf(1, 1, 2), listOf("muller", "104", " ").map { TimesheetEditing.filter(items, it).size })
        assertEquals(listOf("In Bearbeitung", "Ohne Stundenzettel"), TimesheetEditing.sections(items, false).map { it.title })

        val decoded = EstrichOneApi.json.decodeFromString(Timesheet.serializer(), """
            {"id":"a","employeeId":"b","employeeName":"Beispiel, Anton","personnelNumber":null,"year":2026,"month":11,"monthTitle":"November 2026","status":"pieceworkDone",
             "statusText":"Akkord gepflegt","hourlyRateEffective":20.5,"supplementEffective":0,"rateSource":"","dailyHoursEffective":8,
             "header":{"hourlyRate":null,"pieceRate":4.5,"notes":"Hinweis"},
             "days":[{"date":"2026-11-02","weekday":"Mo","weekend":false,"start":"07:00:00","end":"16:00:00","breakMinutes":30,"kind":"futureKind","kindFraction":1,"away":false,"minutes":510}],
             "totals":{"minutes":510,"hours":8.5,"wage":174.25,"total":174.25,"piece":0,"area":0,"awayDays":0},"wages":{"lines":[]},
             "history":[{"at":"2026-12-01T08:00:00+00:00","userName":"Büro","action":"saved","text":"Gespeichert","comment":null}],
             "can":{"editAll":true,"editPiecework":false,"handOver":true,"return":false,"recall":false,"close":true,"reopen":false,"export":true},"version":12}""")
        assertEquals(listOf<Any?>(TimesheetStatus.PieceworkDone, TimesheetDayKind.None, 4.5, "Hinweis", 12L),
            listOf(decoded.status, decoded.days[0].kind, decoded.header.pieceRate, decoded.header.notes, decoded.version))
        assertTrue(decoded.can.close && !decoded.can.giveBack)
    }
}

@DisplayName("Akkordpflege")
class PieceworkCareTests {
    private fun row(date: String, area: Double? = null, workers: Int? = null, piece: Double? = null, site: String = "EFH Schneider", bauakteId: String? = null) =
        TimesheetRow.of(TimesheetDay(date, "Mo", start = "07:00:00", end = "16:00:00", breakMinutes = 30, pieceAmount = piece, workers = workers, area = area, bauakteId = bauakteId, site = site))

    private fun sheet(id: String, name: String, area: Double?) = Timesheet(id, employeeName = name, status = TimesheetStatus.Piecework, header = TimesheetHeader(pieceRate = 4.2),
        days = listOf(TimesheetDay("2026-12-14", "Mo", start = "07:00:00", end = "16:00:00", breakMinutes = 30, workers = 3, area = area, site = "EFH Schneider")),
        history = listOf(TimesheetEvent("2026-12-18T10:00:00Z", "Büro", "Zur Akkordpflege übergeben")))

    @Test
    fun `Stand, Summen und Übernahme der Vorschläge`() {
        val rows = listOf(row("2026-12-14", 142.5, 3, 199.5), row("2026-12-15", 96.0, 3, 134.4), row("2026-12-16", 60.0, 2), row("2026-12-17", 118.0, 2), row("2026-12-18", site = "Lager"))
        assertEquals(listOf(PieceworkState.Done, PieceworkState.Done, PieceworkState.Suggestion, PieceworkState.Suggestion, PieceworkState.None), rows.map { PieceworkCare.state(it, 4.2) })
        assertEquals(PieceworkState.MissingArea, PieceworkCare.state(row("2026-12-16", bauakteId = "b1"), 4.2))
        val sums = PieceworkCare.summary(rows, 4.2)
        assertEquals(listOf("333,90 €", "373,80 €"), listOf(sums.done, sums.suggested).map(TimesheetMath::money))
        assertEquals(listOf(238.5, 416.5), listOf(sums.doneArea, sums.area))
        assertEquals(2, sums.open)
        val entries = PieceworkCare.suggestions(rows, 4.2)
        assertEquals(PieceworkEntry(60.0, 2, 126.0), entries["2026-12-16"])
        val adopted = PieceworkCare.apply(entries, rows)
        assertEquals(0, PieceworkCare.summary(adopted, 4.2).open)
        assertEquals("2026-12-17", PieceworkCare.nextOpen(rows, "2026-12-16", 4.2))
        assertEquals("2026-12-16", PieceworkCare.nextOpen(rows, "2026-12-17", 4.2))
        assertNull(PieceworkCare.nextOpen(adopted, "2026-12-16", 4.2))
    }

    @Test
    fun `Geänderte Fläche rechnet mit, ein Betrag von Hand bleibt`() {
        assertEquals(168.0, PieceworkCare.recalculated(row("2026-12-16", 60.0, 2, 126.0), 80.0, 2, 4.2).amount)
        assertEquals(150.0, PieceworkCare.recalculated(row("2026-12-16", 60.0, 2, 150.0), 80.0, 2, 4.2).amount)
    }

    @Test
    fun `Wochen und Baustellen mit Aufteilung auf den Cent`() {
        val weeks = PieceworkCare.weeks(listOf(row("2026-12-11"), row("2026-12-14"), row("2026-12-18")))
        assertEquals(listOf("Woche 50" to "11. Dezember", "Woche 51" to "14. bis 18. Dezember"), weeks.map { it.title to it.rangeText })
        val sheets = listOf(sheet("1", "Timo Kaya", null), sheet("2", "Lukas Brandl", 142.5), sheet("3", "Markus Huber", 142.5))
        val day = PieceworkCare.siteDays(sheets).single()
        assertEquals(listOf("Lukas Brandl", "Markus Huber", "Timo Kaya"), day.members.map { it.name })
        assertEquals(142.5 to PieceworkState.Suggestion, day.area to day.state)
        assertEquals(598.5, PieceworkCare.crewAmount(142.5, 4.2))
        assertEquals(listOf(199.5, 199.5, 199.5), PieceworkCare.split(598.5, 3))
        assertEquals(listOf(33.34, 33.33, 33.33), PieceworkCare.split(100.0, 3))
        assertEquals("18. Dezember", PieceworkCare.handedOverText(sheets[0]))
        assertEquals(listOf("60,0", "118,25", "8,5"), listOf(PieceworkCare.areaText(60.0), PieceworkCare.areaText(118.25), PieceworkCare.hoursText(510)))
    }
}

@DisplayName("Stundenzettel im Demomodus")
class DemoTimesheetTests {
    @Test
    fun `Übergeben, pflegen, zurückgeben, abschließen und wieder öffnen`() {
        val demo = DemoTimesheets()
        val json = EstrichOneApi.json
        fun call(method: String, path: String, body: kotlinx.serialization.json.JsonObject = json(), query: Map<String, String?> = emptyMap()) = demo.handle(method, path.split('/'), query, body)
        fun sheet(answer: Pair<Int, Any?>) = json.decodeFromJsonElement(Timesheet.serializer(), answer.second as kotlinx.serialization.json.JsonObject)
        val items = (call("GET", "timesheets", query = mapOf("year" to "2026", "month" to "12")).second as List<*>)
            .map { json.decodeFromJsonElement(TimesheetListItem.serializer(), it as kotlinx.serialization.json.JsonElement) }
        assertEquals(8, items.size)
        assertEquals(1, items.count { it.timesheetId == null })
        val id = items.first { it.status == TimesheetStatus.Piecework }.timesheetId!!
        val open = sheet(call("GET", "timesheets/$id"))
        val rows = TimesheetEditing.rows(open)
        assertEquals(2, PieceworkCare.summary(rows, open.pieceRate).open)
        val request = TimesheetEditing.saveRequest(open, PieceworkCare.apply(PieceworkCare.suggestions(rows, open.pieceRate), rows), null)
        val body = json.encodeToJsonElement(TimesheetSaveRequest.serializer(), request) as kotlinx.serialization.json.JsonObject
        val saved = sheet(call("PUT", "timesheets/$id", body))
        assertEquals(0, PieceworkCare.summary(TimesheetEditing.rows(saved), saved.pieceRate).open)
        assertEquals(409, call("PUT", "timesheets/$id", body).first)
        assertEquals(TimesheetStatus.PieceworkDone, sheet(call("POST", "timesheets/$id/workflow", json("action" to "return"))).status)
        assertEquals(TimesheetStatus.Closed, sheet(call("POST", "timesheets/$id/workflow", json("action" to "close"))).status)
        assertEquals(400, call("POST", "timesheets/$id/workflow", json("action" to "reopen")).first)
        assertTrue(sheet(call("POST", "timesheets/$id/workflow", json("action" to "reopen", "comment" to "Korrektur"))).can.editAll)
    }
}
