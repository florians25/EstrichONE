package de.estrichone.core

import kotlinx.serialization.json.JsonObject
import java.time.DayOfWeek
import java.time.Instant
import java.time.LocalDate
import java.time.LocalTime
import java.time.YearMonth

/**
 * Stundenzettel im Demomodus (wie DemoTimesheets.swift): ein Monat mit mehreren Mitarbeitern in allen Ständen. Speichern rechnet wie der
 * Server; Übergeben, Zurückgeben, Abschließen und Wieder öffnen ändern den Stand. Namen und Baustellen sind frei erfunden.
 */
class DemoTimesheets {
    private class Person(val id: String, val name: String, val number: String, val rate: Double)

    private val people = listOf("Jonas Bauer" to ("104" to 19.80), "Stefan Koch" to ("107" to 21.20), "Daniel Seidl" to ("112" to 18.40), "Tobias Lang" to ("118" to 20.10),
        "Ali Demir" to ("121" to 18.90), "Peter Wolf" to ("125" to 22.00), "Milan Novak" to ("129" to 19.20), "Karl Winter" to ("131" to 20.60))
        .mapIndexed { index, (name, data) -> Person("0193a1b2-de10-7000-8000-00000000%04d".format(index + 1), name, data.first, data.second) }
    private val carers = listOf(TimesheetPieceworkUser("0193a1b2-de10-7000-8000-000000000901", "Sabine Kraus"), TimesheetPieceworkUser("0193a1b2-de10-7000-8000-000000000902", "Martin Eder"))
    private val sites = listOf("EFH Schneider, Neubau", "MFH Gartenstraße", "Halle Ergolding", "Praxis Altdorf")
    private val states = listOf(TimesheetStatus.PieceworkDone, TimesheetStatus.Piecework, TimesheetStatus.Piecework, TimesheetStatus.Closed, null, TimesheetStatus.Piecework,
        TimesheetStatus.Draft, TimesheetStatus.PieceworkDone)
    private val sheets = HashMap<String, Timesheet>()

    /** Anfrage an `timesheets…`; [parts] beginnt mit „timesheets“. */
    fun handle(method: String, parts: List<String>, query: Map<String, String?>, body: JsonObject): Pair<Int, Any?> {
        if (parts.size == 1) return if (method == "POST") create(body) else 200 to list(TimesheetMonth(query["year"]?.toIntOrNull() ?: 2026, query["month"]?.toIntOrNull() ?: 11))
        if (parts[1] == "piecework-users") return 200 to carers.map { mapOf("id" to it.id, "name" to it.name) }
        val sheet = sheets[parts[1]] ?: return problem(404, "Stundenzettel nicht gefunden.")
        val json = EstrichOneApi.json
        val changed = when {
            method == "PUT" -> {
                val request = json.decodeFromJsonElement(TimesheetSaveRequest.serializer(), body)
                if (request.version != null && request.version != sheet.version) return problem(409, "Der Stundenzettel wurde inzwischen geändert. Bitte laden Sie ihn neu.")
                save(sheet, request)
            }
            parts.getOrNull(2) == "workflow" -> {
                val action = TimesheetAction.entries.firstOrNull { it.raw == body.str("action") } ?: return problem(400, "Angaben unvollständig.")
                if (action == TimesheetAction.Reopen && body.str("comment").isNullOrBlank()) return problem(400, "Bitte geben Sie einen Grund an.")
                workflow(sheet, action, carers.firstOrNull { it.id == body.str("userId") }?.name, body.str("comment"))
            }
            parts.size == 2 -> sheet
            else -> return problem(404, "Nicht gefunden.")
        }
        sheets[changed.id] = changed
        return 200 to json.encodeToJsonElement(Timesheet.serializer(), changed)
    }

    private fun problem(status: Int, detail: String) = status to json("status" to status, "title" to "Fehler", "detail" to detail, "code" to "TIMESHEET")

    private fun sheetId(person: Person, month: TimesheetMonth) = "0193a1b2-de11-7000-8000-0000%04d%02d%02d".format(month.year, month.month, people.indexOf(person))

    private fun create(body: JsonObject): Pair<Int, Any?> {
        val person = people.firstOrNull { it.id == body.str("employeeId") } ?: return problem(400, "Angaben unvollständig.")
        val month = TimesheetMonth(body.long("year")?.toInt() ?: 2026, body.long("month")?.toInt() ?: 11)
        val sheet = make(person, month, TimesheetStatus.Draft, filled = false)
        sheets[sheet.id] = sheet
        return 200 to EstrichOneApi.json.encodeToJsonElement(Timesheet.serializer(), sheet)
    }

    /** Stand je Mitarbeiter im Monat; beim ersten Abruf eines Monats angelegt. */
    private fun list(month: TimesheetMonth): Any = people.mapIndexed { index, person ->
        val id = sheetId(person, month)
        states[index]?.let { status -> sheets.getOrPut(id) { make(person, month, status, filled = true) } }
        val sheet = sheets[id]
        EstrichOneApi.json.encodeToJsonElement(TimesheetListItem.serializer(), TimesheetListItem(person.id, person.name, person.number, sheet?.id, sheet?.status,
            sheet?.statusText ?: "Kein Stundenzettel", sheet?.totals?.hours ?: 0.0, sheet?.totals?.piece ?: 0.0, sheet?.pieceworkUserName))
    }

    private fun make(person: Person, month: TimesheetMonth, status: TimesheetStatus, filled: Boolean): Timesheet {
        val seed = people.indexOf(person)
        val span = YearMonth.of(month.year, month.month)
        var workday = 0
        val days = (1..span.lengthOfMonth()).map { number ->
            val date = span.atDay(number)
            val weekend = date.dayOfWeek == DayOfWeek.SATURDAY || date.dayOfWeek == DayOfWeek.SUNDAY
            val holiday = holiday(date)
            val day = TimesheetDay(date.toString(), listOf("Mo", "Di", "Mi", "Do", "Fr", "Sa", "So")[date.dayOfWeek.value - 1], weekend, holiday,
                kind = if (holiday == null) TimesheetDayKind.None else TimesheetDayKind.Holiday)
            if (!filled || weekend || holiday != null) return@map day
            workday += 1
            // Krank in der zweiten Woche, ein Urlaubstag in der dritten; sonst Baustellentage mit Akkord an jedem zweiten Tag.
            when (workday) {
                7 + seed % 3 -> return@map day.copy(kind = TimesheetDayKind.Sick)
                8 + seed % 3 -> return@map day.copy(kind = TimesheetDayKind.SickCertified)
                13 -> return@map day.copy(kind = TimesheetDayKind.Vacation, fromAbsence = true)
            }
            val worked = day.copy(start = if (workday % 4 == 0) "06:30:00" else "07:00:00", end = if (workday % 5 == 0) "15:00:00" else "16:30:00", breakMinutes = 30, away = workday % 6 == 0)
            if (status == TimesheetStatus.Piecework) {
                // In der Akkordpflege arbeiten alle in einer Kolonne: gleiche Baustelle und Fläche, zwei Tage sind noch offen.
                if (workday % 5 == 0) return@map worked.copy(site = "Lager")
                val area = (160 + (workday * 37) % 130) / 2.0
                return@map worked.copy(area = area, workers = 3, site = sites[workday / 3 % sites.size],
                    pieceAmount = if (workday == 3 || workday == 4) null else TimesheetMath.pieceSuggestion(area, 3, 4.2))
            }
            val area = (80 + (workday * 7 + seed * 11) % 90).toDouble().takeIf { workday % 2 == 1 }
            worked.copy(area = area, workers = area?.let { 2 }, pieceAmount = area?.takeIf { status != TimesheetStatus.Draft }?.let { it * 4.5 / 2 }, site = sites[(workday / 3 + seed) % sites.size])
        }
        val stamp = ApiDate.format(LocalDate.of(month.next.year, month.next.month, 3).atTime(LocalTime.of(9, 0)).atZone(Dates.zone).toInstant())
        val history = listOfNotNull(
            TimesheetEvent(stamp, "Büro", "Abgeschlossen").takeIf { status == TimesheetStatus.Closed },
            TimesheetEvent(stamp, carers[0].name, "Akkord gepflegt, zurück an das Büro").takeIf { status == TimesheetStatus.PieceworkDone || status == TimesheetStatus.Closed },
            TimesheetEvent(stamp, "Büro", "Zur Akkordpflege übergeben").takeIf { status != TimesheetStatus.Draft })
        return recompute(Timesheet(sheetId(person, month), person.id, person.name, person.number, month.year, month.month, month.title, status,
            hourlyRateEffective = person.rate, rateSource = "aus den Personaldaten",
            header = TimesheetHeader(hourlyRate = person.rate, supplement = 0.0, pieceRate = if (status == TimesheetStatus.Piecework) 4.2 else 4.5, dailyHours = 8.0), days = days,
            pieceworkUserName = carers[0].name, history = history))
    }

    /** Speichern wie der Server: Tage übernehmen, Dauer und Summen neu rechnen, Version erhöhen. */
    private fun save(sheet: Timesheet, request: TimesheetSaveRequest): Timesheet {
        val inputs = request.days.associateBy { it.date }
        return recompute(sheet.copy(header = request.header, version = sheet.version + 1, days = sheet.days.map { day ->
            val input = inputs[day.date] ?: return@map day
            day.copy(start = input.start, end = input.end, breakMinutes = input.breakMinutes, kind = input.kind, kindFraction = input.kindFraction, pieceAmount = input.pieceAmount,
                workers = input.workers, area = input.area, bauakteId = input.bauakteId, site = input.site, away = input.away, note = input.note, absenceHint = null, fromAbsence = null)
        }))
    }

    private fun workflow(sheet: Timesheet, action: TimesheetAction, userName: String?, comment: String?): Timesheet {
        val status = when (action) {
            TimesheetAction.HandOver -> TimesheetStatus.Piecework
            TimesheetAction.Return -> TimesheetStatus.PieceworkDone
            TimesheetAction.Recall, TimesheetAction.Reopen -> TimesheetStatus.Draft
            TimesheetAction.Close -> TimesheetStatus.Closed
        }
        val event = TimesheetEvent(ApiDate.format(Instant.now()), DemoData.USER_NAME, action.doneText, comment?.trim()?.ifEmpty { null })
        return recompute(sheet.copy(status = status, history = listOf(event) + sheet.history.orEmpty(), version = sheet.version + 1,
            pieceworkUserName = if (action == TimesheetAction.HandOver) userName ?: "Alle mit dem Recht „Akkord pflegen“" else sheet.pieceworkUserName))
    }

    private fun recompute(sheet: Timesheet): Timesheet {
        val days = sheet.days.map { it.copy(minutes = TimesheetMath.workMinutes(it.start, it.end, it.breakMinutes), pieceSuggestion = TimesheetMath.pieceSuggestion(it.area, it.workers, sheet.pieceRate)) }
        val minutes = days.sumOf { it.minutes }
        val amounts = TimesheetMath.amounts(minutes, sheet.hourlyRateEffective, sheet.supplementEffective)
        return sheet.copy(statusText = sheet.status.title, days = days, pieceworkUserName = sheet.pieceworkUserName.takeIf { sheet.status != TimesheetStatus.Draft },
            totals = TimesheetServerTotals(minutes, minutes / 60.0, amounts.wage, amounts.total, days.sumOf { it.pieceAmount ?: 0.0 }, days.sumOf { it.area ?: 0.0 }, days.count { it.away }),
            // Demo als Büro mit „Bearbeiten“, „Freigeben“ und „Akkord pflegen“.
            can = when (sheet.status) {
                TimesheetStatus.Draft, TimesheetStatus.PieceworkDone -> TimesheetAbilities(editAll = true, handOver = true, close = true, export = true)
                TimesheetStatus.Piecework -> TimesheetAbilities(editPiecework = true, giveBack = true, recall = true, export = true)
                TimesheetStatus.Closed -> TimesheetAbilities(reopen = true, export = true)
            })
    }

    /** Feiertage mit festem Datum (für die Demo genügt das). */
    private fun holiday(date: LocalDate): String? = when (date.monthValue to date.dayOfMonth) {
        1 to 1 -> "Neujahr"
        1 to 6 -> "Heilige Drei Könige"
        5 to 1 -> "Tag der Arbeit"
        8 to 15 -> "Mariä Himmelfahrt"
        10 to 3 -> "Tag der Deutschen Einheit"
        11 to 1 -> "Allerheiligen"
        12 to 25 -> "1. Weihnachtsfeiertag"
        12 to 26 -> "2. Weihnachtsfeiertag"
        else -> null
    }
}
