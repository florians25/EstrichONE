package de.estrichone.core

import java.time.temporal.IsoFields
import kotlin.math.abs

// Akkordpflege in der App: Stand je Tag, Vorschläge, Wochen und die Sicht je Baustelle (gleiche Regeln wie EstrichCore PieceworkCare
// auf iOS). Gerechnet wird wie im Stundenzettel, gespeichert werden nur die Akkordangaben eines Tages.

/** Stand eines Tages in der Akkordpflege. */
enum class PieceworkState(val title: String) {
    /** Betrag ist eingetragen. */
    Done("Gepflegt"),
    /** Betrag ergibt sich aus Fläche, Satz und Arbeitern und wartet auf die Übernahme. */
    Suggestion("Vorschlag"),
    /** Baustelle mit Bauakte, aber ohne Fläche. */
    MissingArea("Ohne Fläche"),
    /** Lager, Büro, Urlaub und andere Tage ohne Akkord. */
    None("Kein Akkord"),
}

/** Akkordangaben eines Tages zum Sichern. */
data class PieceworkEntry(val area: Double?, val workers: Int?, val amount: Double?)

/** Summen eines Stundenzettels in der Akkordpflege; [open]: Tage mit Vorschlag, der noch nicht übernommen ist. */
data class PieceworkSummary(val done: Double, val suggested: Double, val area: Double, val doneArea: Double, val minutes: Int, val open: Int) {
    val total: Double get() = done + suggested
    val hoursText: String get() = PieceworkCare.hoursText(minutes)
}

/** Woche der Tagesliste. */
data class PieceworkWeek(val number: Int, val rows: List<TimesheetRow>) {
    val title: String get() = "Woche $number"

    /** „14. bis 18. Dezember“, bei einem einzelnen Tag „14. Dezember“. */
    val rangeText: String get() {
        val end = PieceworkCare.dayAndMonth(rows.last().date)
        return if (rows.size == 1) end else "${rows.first().date.takeLast(2).toInt()}. bis $end"
    }
}

/** Eine Baustelle an einem Tag mit allen, die dort laut Stundenzettel gearbeitet haben. */
data class PieceworkSiteDay(val key: String, val site: String, val date: String, val members: List<Member>) {
    data class Member(val sheetId: String, val name: String, val row: TimesheetRow, val pieceRate: Double?)

    val id: String get() = "$key|$date"

    /** Fläche der Kolonne: Jeder Stundenzettel nennt die ganze Fläche, deshalb zählt die größte Angabe. */
    val area: Double? get() = members.mapNotNull { it.row.area }.maxOrNull()
    val pieceRate: Double? get() = members.firstNotNullOfOrNull { it.pieceRate }
    val amount: Double get() = members.sumOf { it.row.piece ?: 0.0 }

    val state: PieceworkState get() {
        val states = members.map { PieceworkCare.state(it.row, it.pieceRate) }
        return listOf(PieceworkState.Suggestion, PieceworkState.MissingArea, PieceworkState.Done).firstOrNull { it in states } ?: PieceworkState.None
    }
}

object PieceworkCare {
    fun state(row: TimesheetRow, rate: Double?): PieceworkState = when {
        row.piece != null -> PieceworkState.Done
        row.suggestion(rate) != null -> PieceworkState.Suggestion
        row.bauakteId != null && row.minutes > 0 && (row.area ?: 0.0) <= 0 -> PieceworkState.MissingArea
        else -> PieceworkState.None
    }

    /** Betrag eines Tages: eingetragen oder vorgeschlagen. */
    fun amount(row: TimesheetRow, rate: Double?): Double? = row.piece ?: row.suggestion(rate)

    fun summary(rows: List<TimesheetRow>, rate: Double?): PieceworkSummary {
        val done = rows.filter { state(it, rate) == PieceworkState.Done }
        val open = rows.filter { state(it, rate) == PieceworkState.Suggestion }
        return PieceworkSummary(done.sumOf { it.piece ?: 0.0 }, open.sumOf { it.suggestion(rate) ?: 0.0 }, rows.sumOf { it.area ?: 0.0 },
            done.sumOf { it.area ?: 0.0 }, rows.sumOf { it.minutes }, open.size)
    }

    /** Alle offenen Vorschläge als Einträge je Tag. */
    fun suggestions(rows: List<TimesheetRow>, rate: Double?): Map<String, PieceworkEntry> =
        rows.filter { state(it, rate) == PieceworkState.Suggestion }.associate { it.date to PieceworkEntry(it.area, it.workers ?: 1, it.suggestion(rate)) }

    /** Nächster Tag mit offenem Vorschlag, zuerst nach [after], dann von vorn. */
    fun nextOpen(rows: List<TimesheetRow>, after: String, rate: Double?): String? {
        val open = rows.filter { it.date != after && state(it, rate) == PieceworkState.Suggestion }.map { it.date }
        return open.firstOrNull { it > after } ?: open.firstOrNull()
    }

    /** Eingaben in die Zeilen übernehmen; alles andere bleibt unverändert. */
    fun apply(entries: Map<String, PieceworkEntry>, rows: List<TimesheetRow>): List<TimesheetRow> = rows.map { row ->
        val entry = entries[row.date] ?: return@map row
        row.copy(areaText = entry.area?.let { TimesheetMath.number(it) }.orEmpty(), workersText = entry.workers?.takeIf { it > 0 }?.toString().orEmpty(),
            pieceText = entry.amount?.let { TimesheetMath.number(it) }.orEmpty())
    }

    /** Fläche oder Arbeiter geändert: Ein Betrag, der dem bisherigen Vorschlag entsprach, rechnet mit; ein von Hand eingetragener bleibt. */
    fun recalculated(row: TimesheetRow, area: Double?, workers: Int?, rate: Double?): PieceworkEntry {
        val old = row.piece
        return PieceworkEntry(area, workers, if (old != null && old == row.suggestion(rate)) TimesheetMath.pieceSuggestion(area, workers, rate) else old)
    }

    /** Tage mit Arbeitszeit oder Akkord, nach Kalenderwochen. */
    fun weeks(rows: List<TimesheetRow>): List<PieceworkWeek> {
        val result = mutableListOf<PieceworkWeek>()
        for (row in rows.filter { it.minutes > 0 || state(it, null) == PieceworkState.Done }) {
            val number = ApiDate.day(row.date)?.get(IsoFields.WEEK_OF_WEEK_BASED_YEAR) ?: continue
            val last = result.lastOrNull()
            if (last?.number == number) result[result.lastIndex] = last.copy(rows = last.rows + row) else result += PieceworkWeek(number, listOf(row))
        }
        return result
    }

    /** Gleiche Baustelle: gleiche Bauakte, ohne Bauakte der gleiche Text. */
    fun siteKey(row: TimesheetRow): String? = (row.bauakteId ?: row.site.trim()).lowercase().ifEmpty { null }

    /** Baustellentage mit Akkord aus mehreren Stundenzetteln, neueste zuerst. */
    fun siteDays(sheets: List<Timesheet>): List<PieceworkSiteDay> {
        val collator = java.text.Collator.getInstance(java.util.Locale.GERMANY)
        return sheets.flatMap { sheet -> TimesheetEditing.rows(sheet).filter { it.minutes > 0 }.map { sheet to it } }
            .groupBy { (_, row) -> siteKey(row)?.let { "$it|${row.date}" } }.filterKeys { it != null }.values
            .map { group ->
                val row = group.first().second
                PieceworkSiteDay(siteKey(row)!!, row.site, row.date, group.map { (sheet, own) -> PieceworkSiteDay.Member(sheet.id, sheet.employeeName, own, sheet.pieceRate) }
                    .sortedWith { a, b -> collator.compare(a.name, b.name) })
            }
            .filter { it.state != PieceworkState.None }
            .sortedWith(compareByDescending<PieceworkSiteDay> { it.date }.thenBy { it.site })
    }

    /** Betrag gleich verteilen; übrige Cent gehen an die Ersten, damit die Summe stimmt. */
    fun split(total: Double, count: Int): List<Double> {
        if (count <= 0) return emptyList()
        val cents = Math.round(total * 100)
        return (0 until count).map { (cents / count + if (it < cents % count) 1 else 0) / 100.0 }
    }

    /** Betrag der ganzen Kolonne auf Cent. */
    fun crewAmount(area: Double?, rate: Double?): Double? = TimesheetMath.pieceSuggestion(area, 1, rate)

    /** „60,0“ bzw. „118,25“: eine Nachkommastelle, zwei nur bei Bedarf. */
    fun areaText(value: Double): String = TimesheetMath.number(value, if (abs(value * 10 - Math.round(value * 10)) < 0.0001) 1 else 2)

    /** Stunden mit einer Nachkommastelle („8,5“, „7,75“). */
    fun hoursText(minutes: Int): String = areaText(minutes / 60.0)

    fun workersText(count: Int): String = "$count Arbeiter"

    /** „18. Dezember“. */
    fun dayAndMonth(date: String): String = TimesheetEditing.longDayTitle(date).substringAfterLast(',').trim()

    /** Tag der letzten Übergabe aus dem Verlauf („18. Dezember“). */
    fun handedOverText(sheet: Timesheet): String? = sheet.history.orEmpty().filter { "übergeben" in it.text }.maxByOrNull { it.at }
        ?.let { ApiDate.parse(it.at) }?.let { dayAndMonth(it.atZone(Dates.zone).toLocalDate().toString()) }
}
