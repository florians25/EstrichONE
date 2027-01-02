package de.estrichone.core

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import java.time.DayOfWeek
import java.time.LocalDate
import java.time.temporal.TemporalAdjusters
import kotlin.math.abs
import kotlin.math.pow

// Stundenzettel in der App (Modul „Stundenzettel“, Endpunkte `timesheets…`): Typen der API, Eingabe wie in Excel und die
// Rechenregeln der Vorlage für die Sofortanzeige beim Tippen. Gleiche Regeln wie auf iOS (EstrichCore Timesheets) und im Web
// (web/webapp/util/timesheets.ts, docs/stundenzettel-rechenregeln.md); maßgeblich bleibt die Berechnung des Servers nach dem Speichern.

/** Ablauf je Mitarbeiter und Monat. Unbekannte Werte neuerer Server gelten als „In Bearbeitung“. */
@Serializable
enum class TimesheetStatus(val title: String) {
    @SerialName("draft") Draft("In Bearbeitung"),
    @SerialName("piecework") Piecework("Zur Akkordpflege übergeben"),
    @SerialName("pieceworkDone") PieceworkDone("Akkord gepflegt"),
    @SerialName("closed") Closed("Abgeschlossen"),
}

/** Besondere Art eines Tages (Werte wie auf dem Server). */
@Serializable
enum class TimesheetDayKind {
    @SerialName("none") None,
    @SerialName("vacation") Vacation,
    @SerialName("sick") Sick,
    @SerialName("sickCertified") SickCertified,
    @SerialName("holiday") Holiday,
    @SerialName("unpaid") Unpaid,
    @SerialName("badWeather") BadWeather,
    @SerialName("otherPaid") OtherPaid,
}

/** Auswahl „Art“ eines Tages: der halbe Urlaubstag ist eine eigene Wahl. */
enum class TimesheetKindChoice(val title: String, val kind: TimesheetDayKind, val fraction: Double = 1.0) {
    None("", TimesheetDayKind.None),
    Vacation("Urlaub", TimesheetDayKind.Vacation),
    VacationHalf("Urlaub (halber Tag)", TimesheetDayKind.Vacation, 0.5),
    Sick("Krank", TimesheetDayKind.Sick),
    SickCertified("Krank mit AU", TimesheetDayKind.SickCertified),
    Holiday("Feiertag", TimesheetDayKind.Holiday),
    Unpaid("Unbezahlt", TimesheetDayKind.Unpaid),
    BadWeather("Schlechtwetter", TimesheetDayKind.BadWeather),
    OtherPaid("Bezahlt abwesend", TimesheetDayKind.OtherPaid);

    /** Titel in Auswahllisten („Keine“ statt leer). */
    val pickerTitle: String get() = title.ifEmpty { "Keine" }
    val isSick: Boolean get() = this == Sick || this == SickCertified

    companion object {
        fun of(kind: TimesheetDayKind, fraction: Double): TimesheetKindChoice =
            if (kind == TimesheetDayKind.Vacation && fraction < 1) VacationHalf else entries.first { it.kind == kind }
    }
}

/** Kopfwerte und Lohnarten (leer = berechnen). Die App ändert nur den Akkordsatz und gibt den Rest unverändert zurück. */
@Serializable
data class TimesheetHeader(
    val hourlyRate: Double? = null, val supplement: Double? = null, val pieceRate: Double? = null, val dailyHours: Double? = null,
    val vacationEntitlement: Double? = null, val vacationCarryOver: Double? = null, val vacationHours: Double? = null, val unpaidDays: Double? = null,
    val holidayHours: Double? = null, val sickPayHours: Double? = null, val otherPaidHours: Double? = null, val badWeatherHours: Double? = null,
    val badWeatherFactor: Double? = null, val christmasBonus: Double? = null, val advancePayment: Double? = null, val notes: String? = null,
)

/** Ein Tag, wie ihn der Server liefert (mit Rechenergebnis). */
@Serializable
data class TimesheetDay(
    val date: String, val weekday: String = "", val weekend: Boolean = false, val holidayName: String? = null,
    val start: String? = null, val end: String? = null, val breakMinutes: Int? = null,
    val kind: TimesheetDayKind = TimesheetDayKind.None, val kindFraction: Double = 1.0,
    val pieceAmount: Double? = null, val workers: Int? = null, val area: Double? = null,
    val bauakteId: String? = null, val site: String? = null, val away: Boolean = false, val note: String? = null,
    val minutes: Int = 0, val pieceSuggestion: Double? = null, val absenceHint: String? = null,
    /** Tagesart aus „Urlaub und Abwesenheit“ übernommen; ältere Server liefern den Wert nicht. */
    val fromAbsence: Boolean? = null,
)

/** Summen der Tage, wie sie der Server berechnet. */
@Serializable
data class TimesheetServerTotals(val minutes: Int = 0, val hours: Double = 0.0, val wage: Double = 0.0, val total: Double = 0.0,
                                 val piece: Double = 0.0, val area: Double = 0.0, val awayDays: Int = 0)

/** Was der angemeldete Benutzer mit dem Stundenzettel tun darf (Rechte und Status, vom Server). */
@Serializable
data class TimesheetAbilities(
    val editAll: Boolean = false, val editPiecework: Boolean = false, val handOver: Boolean = false,
    @SerialName("return") val giveBack: Boolean = false, val recall: Boolean = false, val close: Boolean = false,
    val reopen: Boolean = false, val export: Boolean = false,
)

/** Verlaufseintrag (Übergaben, Rückgaben, Abschluss). */
@Serializable
data class TimesheetEvent(val at: String, val userName: String = "", val text: String = "", val comment: String? = null)

/** Stundenzettel (`GET timesheets/{id}`), nur die Teile, die die App braucht. */
@Serializable
data class Timesheet(
    val id: String, val employeeId: String = "", val employeeName: String = "", val personnelNumber: String? = null,
    val year: Int = 0, val month: Int = 0, val monthTitle: String = "",
    val status: TimesheetStatus = TimesheetStatus.Draft, val statusText: String = "",
    val hourlyRateEffective: Double = 0.0, val supplementEffective: Double = 0.0, val rateSource: String = "",
    val header: TimesheetHeader = TimesheetHeader(), val days: List<TimesheetDay> = emptyList(), val totals: TimesheetServerTotals = TimesheetServerTotals(),
    val pieceworkUserName: String? = null, val history: List<TimesheetEvent>? = null, val can: TimesheetAbilities = TimesheetAbilities(),
    val version: Long = 1,
) {
    /** Akkordsatz für den Vorschlag (Kopfwert). */
    val pieceRate: Double? get() = header.pieceRate
}

/** Zeile der Monatsübersicht (`GET timesheets?year=&month=`): ein Mitarbeiter, mit oder ohne Stundenzettel. */
@Serializable
data class TimesheetListItem(
    val employeeId: String, val employeeName: String = "", val personnelNumber: String? = null, val timesheetId: String? = null,
    val status: TimesheetStatus? = null, val statusText: String = "", val hours: Double = 0.0, val piece: Double = 0.0, val pieceworkUserName: String? = null,
)

/** Person mit dem Recht „Akkord pflegen“ (Auswahl bei der Übergabe). */
@Serializable
data class TimesheetPieceworkUser(val id: String, val name: String)

// Monat

/** Monat der Übersicht mit deutschem Titel („November 2026“). */
data class TimesheetMonth(val year: Int, val month: Int) {
    val title: String get() = "${NAMES[(month - 1).coerceIn(0, 11)]} $year"
    val next: TimesheetMonth get() = if (month == 12) TimesheetMonth(year + 1, 1) else TimesheetMonth(year, month + 1)
    val previous: TimesheetMonth get() = if (month == 1) TimesheetMonth(year - 1, 12) else TimesheetMonth(year, month - 1)

    companion object {
        internal val NAMES = listOf("Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember")

        /** Vormonat: Stundenzettel entstehen meist zu Beginn des Folgemonats (wie im Web). */
        fun standard(today: LocalDate): TimesheetMonth = TimesheetMonth(today.year, today.monthValue).previous

        /** Die letzten Monate bis einschließlich des aktuellen (Auswahl), neueste zuerst. */
        fun recent(today: LocalDate, count: Int = 13): List<TimesheetMonth> = generateSequence(TimesheetMonth(today.year, today.monthValue)) { it.previous }.take(count).toList()
    }
}

// Rechte

/** Ob die Stundenzettel in der App erscheinen: Modul eingeschaltet und ein Recht für die Monatsübersicht. */
class TimesheetAccess(modules: AppModules, private val permissions: Set<String>) {
    val isVisible: Boolean = modules.isOn(MODULE) && permissions.any { it in LIST_PERMISSIONS }

    /** Akkordpflege ohne Büro-Recht: die Übersicht zeigt zuerst, was in der Akkordpflege liegt. */
    val isPieceworkOnly: Boolean get() = "timesheets.piecework" in permissions && "timesheets.edit" !in permissions && "timesheets.release" !in permissions

    companion object {
        const val MODULE = "timesheets"
        val LIST_PERMISSIONS = setOf("timesheets.edit", "timesheets.release", "timesheets.piecework")
    }
}

/** Felder eines Tages mit dem Namen in Meldungen. */
enum class TimesheetField(val title: String) {
    Start("Anfang"), End("Ende"), Pause("Pause"), Kind("Art"), Piece("Akkord"), Workers("Anzahl Arbeiter"), Area("m²"), Site("Baustelle"), Away("Ausw."), Note("Notiz");

    /** Diese Felder darf die Akkordpflege ändern. */
    val isPiecework: Boolean get() = this == Piece || this == Workers || this == Area
}

/** Was bearbeitet werden darf: alles (Büro), nur Akkord (Akkordpflege) oder nichts. */
enum class TimesheetEditMode {
    ReadOnly, All, Piecework;

    fun allows(field: TimesheetField): Boolean = this == All || (this == Piecework && field.isPiecework)
    val isEditable: Boolean get() = this != ReadOnly

    /** Akkordsatz je m² (Kopfwert): Büro und Akkordpflege. */
    val allowsPieceRate: Boolean get() = isEditable

    companion object {
        fun of(can: TimesheetAbilities) = if (can.editAll) All else if (can.editPiecework) Piecework else ReadOnly
    }
}

/** Ablaufschritte (`POST timesheets/{id}/workflow`, Texte wie im Web). */
enum class TimesheetAction(val raw: String, val title: String, val doneText: String) {
    HandOver("handOver", "Zur Akkordpflege übergeben", "Zur Akkordpflege übergeben"),
    Return("return", "Akkord gepflegt, zurück an das Büro", "Zurück an das Büro gegeben"),
    Recall("recall", "Zurückholen", "Aus der Akkordpflege zurückgeholt"),
    Close("close", "Abschließen", "Stundenzettel abgeschlossen"),
    Reopen("reopen", "Wieder öffnen", "Stundenzettel wieder geöffnet");

    companion object {
        /** Schritte, die der Server gerade erlaubt (Reihenfolge wie im Web). */
        fun available(can: TimesheetAbilities): List<TimesheetAction> = listOfNotNull(HandOver.takeIf { can.handOver }, Return.takeIf { can.giveBack },
            Recall.takeIf { can.recall }, Close.takeIf { can.close }, Reopen.takeIf { can.reopen })
    }
}

// Eingabe und Rechenregeln

/** Ergebnis einer getippten Eingabe: leer, gültig oder ungültig. */
sealed interface Parsed<out T> {
    data object Empty : Parsed<Nothing>
    data class Value<T>(val content: T) : Parsed<T>
    data object Invalid : Parsed<Nothing>

    val value: T? get() = (this as? Value<T>)?.content
    val isInvalid: Boolean get() = this === Invalid
}

/** Eingabe wie in Excel und die Rechenregeln der Vorlage. */
object TimesheetMath {
    private val twoDigits = Regex("[0-9]{1,2}")
    private val decimal = Regex("[0-9]+([.,][0-9]+)?")

    /** Uhrzeit tippen: „7“, „730“, „0730“, „7:30“, „7.30“, „7,30“. Ergebnis „HH:mm:00“. */
    fun parseTime(text: String): Parsed<String> {
        val value = text.trim()
        if (value.isEmpty()) return Parsed.Empty
        val parts = value.split(':', '.', ',')
        var hours: Int
        val minutes: Int
        if (parts.size == 2) {
            if (!parts.all { twoDigits.matches(it) }) return Parsed.Invalid
            hours = parts[0].toInt()
            minutes = (if (parts[1].length == 1) "${parts[1]}0" else parts[1]).toInt()
        } else if (parts.size == 1 && Regex("[0-9]{1,4}").matches(value)) {
            hours = if (value.length <= 2) value.toInt() else value.dropLast(2).toInt()
            minutes = if (value.length <= 2) 0 else value.takeLast(2).toInt()
        } else return Parsed.Invalid
        if (hours == 24 && minutes == 0) hours = 0
        if (hours > 23 || minutes > 59) return Parsed.Invalid
        return Parsed.Value("%02d:%02d:00".format(hours, minutes))
    }

    /** Pause tippen: „0:30“ (Stunden:Minuten), „0,5“ (Stunden), ganze Zahlen bis 9 als Stunden, darüber als Minuten. */
    fun parsePause(text: String): Parsed<Int> {
        val value = text.trim()
        if (value.isEmpty()) return Parsed.Empty
        val colon = value.split(':')
        val result = when {
            colon.size == 2 -> {
                if (!twoDigits.matches(colon[0]) || !Regex("[0-9]{2}").matches(colon[1]) || colon[1].toInt() > 59) return Parsed.Invalid
                colon[0].toInt() * 60 + colon[1].toInt()
            }
            decimal.matches(value) -> {
                val number = value.replace(',', '.').toDouble()
                if (value.any { it == '.' || it == ',' } || number <= 9) Math.round(number * 60).toInt() else number.toInt()
            }
            else -> return Parsed.Invalid
        }
        return if (result in 0..1440) Parsed.Value(result) else Parsed.Invalid
    }

    /** Zahl wie in Excel tippen: „1.234,5“, „1234,50“, „12.5“; „€“ und „m²“ werden ignoriert. */
    fun parseAmount(text: String): Parsed<Double> {
        val value = text.replace("€", "").replace("m²", "").filterNot { it.isWhitespace() }
        if (value.isEmpty()) return Parsed.Empty
        val normalized = if (',' in value) value.replace(".", "").replace(',', '.') else value
        return if (Regex("-?[0-9]+(\\.[0-9]+)?").matches(normalized)) Parsed.Value(normalized.toDouble()) else Parsed.Invalid
    }

    /** Anzahl Arbeiter: ganze Zahl von 1 bis 99. */
    fun parseWorkers(text: String): Parsed<Int> {
        val value = text.trim()
        if (value.isEmpty()) return Parsed.Empty
        return value.takeIf { twoDigits.matches(it) }?.toInt()?.takeIf { it in 1..99 }?.let { Parsed.Value(it) } ?: Parsed.Invalid
    }

    /** „07:00:00“ wird zu „07:00“. */
    fun shortTime(value: String?): String = value?.take(5).orEmpty()

    /** Dauer wie das Excel-Format [h]:mm. */
    fun duration(minutes: Int): String = "${minutes / 60}:${"%02d".format(minutes % 60)}"

    /** Arbeitsdauer wie in der Vorlage: =REST(Ende-Anfang-Pause;1), ohne Anfang oder Ende 0. */
    fun workMinutes(start: String?, end: String?, pause: Int?): Int {
        val from = minutesOfDay(start) ?: return 0
        val to = minutesOfDay(end) ?: return 0
        return Math.floorMod(to - from - (pause ?: 0), 1440)
    }

    data class Amounts(val wage: Double, val supplement: Double, val total: Double)

    /** Tageszeile: Lohn = Dauer × Stundenlohn, Zuschlag = Dauer × Zuschlag, Lohn gesamt = beides. */
    fun amounts(minutes: Int, rate: Double, supplement: Double): Amounts {
        val wage = minutes * rate / 60
        val extra = minutes * supplement / 60
        return Amounts(wage, extra, wage + extra)
    }

    /** Akkordvorschlag: m² × Akkordsatz ÷ Anzahl Arbeiter (auf Cent). */
    fun pieceSuggestion(area: Double?, workers: Int?, rate: Double?): Double? {
        if (area == null || area <= 0 || rate == null || rate <= 0) return null
        return Math.round(area * rate * 100 / maxOf(workers ?: 1, 1)) / 100.0
    }

    /** Deutsche Schreibweise mit festen Nachkommastellen und Tausenderpunkten („1.234,50“). */
    fun number(value: Double, digits: Int = 2): String {
        val scaled = Math.round(abs(value) * 10.0.pow(digits))
        val factor = 10.0.pow(digits).toLong()
        val whole = (scaled / factor).toString().reversed().chunked(3).joinToString(".").reversed()
        return (if (value < 0 && scaled > 0) "-" else "") + whole + if (digits > 0) "," + (scaled % factor).toString().padStart(digits, '0') else ""
    }

    fun money(value: Double): String = "${number(value)} €"
    fun hours(value: Double): String = "${number(value)} Std."

    private fun minutesOfDay(time: String?): Int? {
        val parts = time?.split(':') ?: return null
        return (parts.getOrNull(0)?.toIntOrNull() ?: return null) * 60 + (parts.getOrNull(1)?.toIntOrNull() ?: return null)
    }
}

// Bearbeitbare Zeile

/** Markierung eines Tages: Feiertag rot, Krank orange, Wochenende grau (wie im Web). */
enum class TimesheetDayTone { Normal, Weekend, Holiday, Sick }

/** Lage eines Tages zum Blättern: vorheriger und nächster Tag, dazu „Tag 8 von 31“. */
data class TimesheetDayPosition(val number: Int, val count: Int, val previous: String?, val next: String?) {
    val text: String get() = "Tag $number von $count"

    companion object {
        fun of(dates: List<String>, date: String): TimesheetDayPosition? = dates.indexOf(date).takeIf { it >= 0 }
            ?.let { TimesheetDayPosition(it + 1, dates.size, dates.getOrNull(it - 1), dates.getOrNull(it + 1)) }
    }
}

/** Bearbeitbare Zeile der Tagestabelle (Texte wie getippt, Rechenwerte sofort). */
data class TimesheetRow(
    val date: String, val weekday: String, val dayType: DayType, val holidayName: String?,
    val startText: String, val endText: String, val pauseText: String, val kind: TimesheetKindChoice,
    val pieceText: String, val workersText: String, val areaText: String, val bauakteId: String?, val site: String,
    val away: Boolean, val note: String, val absenceHint: String?, val fromAbsenceKind: TimesheetKindChoice?,
) {
    enum class DayType { Workday, Weekend, Holiday }

    /** „Mo 03.11.“ */
    val dayText: String get() = date.split('-').takeIf { it.size == 3 }?.let { "$weekday ${it[2]}.${it[1]}." } ?: weekday

    /** Hinweis unter der Art: Abweichung zu „Urlaub und Abwesenheit“ bzw. „Aus Abwesenheiten“, solange unverändert. */
    val kindHint: String? get() = absenceHint?.ifEmpty { null } ?: FROM_ABSENCE.takeIf { fromAbsenceKind != null && fromAbsenceKind == kind }

    val tone: TimesheetDayTone get() = when {
        dayType == DayType.Holiday || kind == TimesheetKindChoice.Holiday -> TimesheetDayTone.Holiday
        kind.isSick -> TimesheetDayTone.Sick
        dayType == DayType.Weekend -> TimesheetDayTone.Weekend
        else -> TimesheetDayTone.Normal
    }

    /** Ungültige Eingaben (rot markiert, Speichern nennt den Tag). */
    val invalid: List<TimesheetField> get() = listOfNotNull(
        TimesheetField.Start.takeIf { TimesheetMath.parseTime(startText).isInvalid }, TimesheetField.End.takeIf { TimesheetMath.parseTime(endText).isInvalid },
        TimesheetField.Pause.takeIf { TimesheetMath.parsePause(pauseText).isInvalid }, TimesheetField.Piece.takeIf { TimesheetMath.parseAmount(pieceText).isInvalid },
        TimesheetField.Workers.takeIf { TimesheetMath.parseWorkers(workersText).isInvalid }, TimesheetField.Area.takeIf { TimesheetMath.parseAmount(areaText).isInvalid })

    val piece: Double? get() = TimesheetMath.parseAmount(pieceText).value
    val area: Double? get() = TimesheetMath.parseAmount(areaText).value
    val workers: Int? get() = TimesheetMath.parseWorkers(workersText).value

    /** Arbeitsdauer in Minuten aus den getippten Zeiten (ungültige Eingaben zählen als leer). */
    val minutes: Int get() = TimesheetMath.workMinutes(TimesheetMath.parseTime(startText).value, TimesheetMath.parseTime(endText).value, TimesheetMath.parsePause(pauseText).value)

    /** „8:30“ bzw. leer. */
    val durationText: String get() = minutes.takeIf { it > 0 }?.let(TimesheetMath::duration).orEmpty()

    /** Akkordvorschlag aus m², Arbeitern und Akkordsatz. */
    fun suggestion(pieceRate: Double?): Double? = TimesheetMath.pieceSuggestion(area, workers, pieceRate)

    /** Gültige Eingaben einheitlich schreiben (wie Excel nach Enter): „7“ wird 07:00, „30“ wird 0:30, „120“ wird 120,00. */
    fun normalized(): TimesheetRow = copy(
        startText = TimesheetMath.parseTime(startText).value?.let(TimesheetMath::shortTime) ?: startText,
        endText = TimesheetMath.parseTime(endText).value?.let(TimesheetMath::shortTime) ?: endText,
        pauseText = TimesheetMath.parsePause(pauseText).value?.let { if (it > 0) TimesheetMath.duration(it) else "" } ?: pauseText,
        pieceText = piece?.let { TimesheetMath.number(it) } ?: pieceText, areaText = area?.let { TimesheetMath.number(it) } ?: areaText,
        workersText = workers?.toString() ?: workersText)

    /** Zeiten in einer Zeile („07:00 bis 16:30, Pause 0:30“); ohne Zeiten leer. */
    val timesSummary: String get() {
        val start = startText.trim()
        val end = endText.trim()
        if (start.isEmpty() && end.isEmpty()) return ""
        val range = if (start.isEmpty()) "bis $end" else if (end.isEmpty()) "ab $start" else "$start bis $end"
        return if (pauseText.isBlank()) range else "$range, Pause ${pauseText.trim()}"
    }

    /** Akkordangaben in einer Zeile („Akkord 120,00 €, 85,00 m², 2 Arbeiter“); ohne Angaben `null`. */
    val pieceSummary: String? get() = listOfNotNull(piece?.let { "Akkord ${TimesheetMath.money(it)}" }, area?.let { "${TimesheetMath.number(it)} m²" },
        workers?.let { "$it Arbeiter" }).joinToString(", ").ifEmpty { null }

    /** Tag mit eigenen Einträgen (Zeiten, Baustelle, Akkord, Arbeiter, m² oder Ausw.). */
    val hasEntry: Boolean get() = away || listOf(startText, endText, pauseText, pieceText, workersText, areaText, site).any { it.isNotBlank() }

    /** Arbeitstag zum Übernehmen: kein Wochenende, kein Feiertag und keine Tagesart. */
    val isCopyWorkday: Boolean get() = dayType == DayType.Workday && kind == TimesheetKindChoice.None

    /** Eingaben des Tages für `PUT timesheets/{id}`; wirft [TimesheetInputException] bei ungültigen Werten. */
    fun input(): TimesheetDayInput {
        if (invalid.isNotEmpty()) throw TimesheetInputException(dayText, invalid)
        return TimesheetDayInput(date, TimesheetMath.parseTime(startText).value, TimesheetMath.parseTime(endText).value, TimesheetMath.parsePause(pauseText).value,
            kind.kind, kind.fraction, piece, workers, area, bauakteId, site.trim().takeIf { bauakteId == null && it.isNotEmpty() }, away, note.trim().ifEmpty { null })
    }

    companion object {
        const val FROM_ABSENCE = "Aus Abwesenheiten"

        fun of(day: TimesheetDay): TimesheetRow {
            val kind = TimesheetKindChoice.of(day.kind, day.kindFraction)
            return TimesheetRow(day.date, day.weekday, if (day.holidayName != null) DayType.Holiday else if (day.weekend) DayType.Weekend else DayType.Workday, day.holidayName,
                TimesheetMath.shortTime(day.start), TimesheetMath.shortTime(day.end), day.breakMinutes?.takeIf { it > 0 }?.let(TimesheetMath::duration).orEmpty(), kind,
                day.pieceAmount?.let { TimesheetMath.number(it) }.orEmpty(), day.workers?.takeIf { it > 0 }?.toString().orEmpty(), day.area?.let { TimesheetMath.number(it) }.orEmpty(),
                day.bauakteId, day.site.orEmpty(), day.away, day.note.orEmpty(), day.absenceHint, kind.takeIf { day.fromAbsence == true })
        }
    }
}

/** Ungültige Eingabe an einem Tag bzw. beim Akkordsatz ([dayText] leer). */
class TimesheetInputException(val dayText: String, val fields: List<TimesheetField>) : Exception(
    if (dayText.isEmpty()) "Bitte prüfen Sie den Akkordsatz je m²." else "Bitte prüfen Sie die Eingaben am $dayText (${fields.joinToString(", ") { it.title }}).")

/** Ein Tag zum Speichern (`TimesheetDayInputDto` des Servers). */
@Serializable
data class TimesheetDayInput(
    val date: String, val start: String?, val end: String?, val breakMinutes: Int?, val kind: TimesheetDayKind, val kindFraction: Double,
    val pieceAmount: Double?, val workers: Int?, val area: Double?, val bauakteId: String?, val site: String?, val away: Boolean, val note: String?,
)

/** `PUT timesheets/{id}`: Kopfwerte, alle Tage und der bekannte Stand (Versionsprüfung). */
@Serializable
data class TimesheetSaveRequest(val header: TimesheetHeader, val days: List<TimesheetDayInput>, val version: Long?)

/** Summen der Zeilen (Summenzeile unter der Tabelle). */
data class TimesheetRowTotals(val minutes: Int, val piece: Double, val area: Double, val wage: Double, val total: Double, val away: Int) {
    val durationText: String get() = TimesheetMath.duration(minutes)
}

/** Zeiten auf folgende Tage übernehmen: welche Felder und ob vorhandene Einträge überschrieben werden. */
data class TimesheetCopyOptions(val times: Boolean = true, val site: Boolean = true, val piece: Boolean = false, val away: Boolean = true, val overwrite: Boolean = false) {
    val copiesAnything: Boolean get() = times || site || piece || away
}

/** Bearbeitung eines Stundenzettels in der App: Zeilen, Summen, Kopieren, Speichern. */
object TimesheetEditing {
    fun rows(sheet: Timesheet): List<TimesheetRow> = sheet.days.map(TimesheetRow::of)

    fun totals(rows: List<TimesheetRow>, rate: Double, supplement: Double): TimesheetRowTotals {
        val minutes = rows.sumOf { it.minutes }
        val amounts = TimesheetMath.amounts(minutes, rate, supplement)
        return TimesheetRowTotals(minutes, rows.sumOf { it.piece ?: 0.0 }, rows.sumOf { it.area ?: 0.0 }, amounts.wage, amounts.total, rows.count { it.away })
    }

    /** Anfrage zum Speichern; wirft [TimesheetInputException] bei ungültigen Eingaben (mit Tag und Feldern). */
    fun saveRequest(sheet: Timesheet, rows: List<TimesheetRow>, pieceRateText: String?): TimesheetSaveRequest {
        val rate = pieceRateText?.let(TimesheetMath::parseAmount)
        if (rate?.isInvalid == true) throw TimesheetInputException("", listOf(TimesheetField.Piece))
        return TimesheetSaveRequest(if (rate == null) sheet.header else sheet.header.copy(pieceRate = rate.value), rows.map { it.input() }, sheet.version)
    }

    /** Geänderte Zeilen gegenüber dem Stand des Servers (nach dem Vereinheitlichen der Texte). */
    fun hasChanges(sheet: Timesheet, rows: List<TimesheetRow>, pieceRateText: String?): Boolean =
        rows.map { it.normalized() } != rows(sheet) || (pieceRateText != null && TimesheetMath.parseAmount(pieceRateText).value != sheet.header.pieceRate)

    /** „06.11.“ aus „2026-11-06“. */
    fun shortDate(date: String): String = date.split('-').takeIf { it.size == 3 }?.let { "${it[2]}.${it[1]}." } ?: date

    /** „Dienstag, 8. Dezember“ aus „2026-12-08“. */
    fun longDayTitle(date: String): String {
        val day = ApiDate.day(date) ?: return date
        val weekdays = listOf("Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag")
        return "${weekdays[day.dayOfWeek.value - 1]}, ${day.dayOfMonth}. ${TimesheetMonth.NAMES[day.monthValue - 1]}"
    }

    /** Nächster Freitag nach dem Tag (am Freitag und am Wochenende der Freitag der Folgewoche), höchstens bis [last]. */
    fun copyUntilWeek(date: String, last: String): String =
        ApiDate.day(date)?.with(TemporalAdjusters.next(DayOfWeek.FRIDAY))?.toString()?.let { minOf(it, last) } ?: last

    data class Copied(val rows: List<TimesheetRow>, val dates: List<String>)

    /**
     * Zeiten eines Tages auf die folgenden Tage bis einschließlich [until] übernehmen. Übersprungen werden Wochenenden, Feiertage, Tage
     * mit Tagesart und ohne `overwrite` Tage mit eigenen Einträgen.
     */
    fun copy(rows: List<TimesheetRow>, from: String, until: String, options: TimesheetCopyOptions): Copied {
        val source = rows.firstOrNull { it.date == from }?.takeIf { options.copiesAnything } ?: return Copied(rows, emptyList())
        val dates = mutableListOf<String>()
        return Copied(rows.map { row ->
            if (row.date <= from || row.date > until || !row.isCopyWorkday || (!options.overwrite && row.hasEntry)) return@map row
            dates += row.date
            var next = row
            if (options.times) next = next.copy(startText = source.startText, endText = source.endText, pauseText = source.pauseText)
            if (options.site) next = next.copy(site = source.site, bauakteId = source.bauakteId)
            if (options.piece) next = next.copy(pieceText = source.pieceText, workersText = source.workersText, areaText = source.areaText)
            if (options.away) next = next.copy(away = source.away)
            next
        }, dates)
    }

    /** Letzter Arbeitstag mit Zeiten vor dem Tag (für „Wie Vortag“). */
    fun previousWorkEntry(rows: List<TimesheetRow>, before: String): TimesheetRow? =
        rows.lastOrNull { it.date < before && it.dayType == TimesheetRow.DayType.Workday && (it.startText.isNotBlank() || it.endText.isNotBlank()) }

    /** „Wie Vortag“: Zeiten und Baustelle des letzten erfassten Arbeitstags in einen leeren Tag; `null`, wenn nicht möglich. */
    fun sameAsPrevious(rows: List<TimesheetRow>, date: String): TimesheetRow? {
        val target = rows.firstOrNull { it.date == date }?.takeIf { !it.hasEntry } ?: return null
        val previous = previousWorkEntry(rows, date) ?: return null
        return target.copy(startText = previous.startText, endText = previous.endText, pauseText = previous.pauseText, site = previous.site, bauakteId = previous.bauakteId)
    }

    /** Suche in der Monatsübersicht (Name und Personalnummer, ohne Groß-/Kleinschreibung und Akzente). */
    fun filter(items: List<TimesheetListItem>, search: String): List<TimesheetListItem> {
        val needle = folded(search.trim()).ifEmpty { return items }
        return items.filter { needle in folded(it.employeeName) || needle in folded(it.personnelNumber.orEmpty()) }
    }

    private fun folded(text: String) = java.text.Normalizer.normalize(text.lowercase(), java.text.Normalizer.Form.NFD).replace(Regex("\\p{M}+"), "")

    /** Abschnitt der Monatsübersicht: Stundenzettel eines Status bzw. Mitarbeiter ohne Stundenzettel (`status == null`). */
    data class Section(val status: TimesheetStatus?, val items: List<TimesheetListItem>) {
        val title: String get() = status?.title ?: "Ohne Stundenzettel"
    }

    /** Monatsübersicht nach Status: was auf die Person wartet zuerst, Abgeschlossenes und Mitarbeiter ohne Stundenzettel zuletzt. */
    fun sections(items: List<TimesheetListItem>, pieceworkFirst: Boolean): List<Section> {
        val first = if (pieceworkFirst) listOf(TimesheetStatus.Piecework, TimesheetStatus.PieceworkDone, TimesheetStatus.Draft)
            else listOf(TimesheetStatus.PieceworkDone, TimesheetStatus.Draft, TimesheetStatus.Piecework)
        return (first + listOf(TimesheetStatus.Closed, null)).map { status ->
            Section(status, items.filter { if (it.timesheetId == null) status == null else (it.status ?: TimesheetStatus.Draft) == status })
        }.filter { it.items.isNotEmpty() }
    }
}

// API

@Serializable
private data class TimesheetCreateRequest(val employeeId: String, val year: Int, val month: Int)

@Serializable
private data class TimesheetWorkflowRequest(val action: String, val userId: String?, val comment: String?)

/** Monatsübersicht: alle Mitarbeiter mit oder ohne Stundenzettel. */
suspend fun EstrichOneApi.timesheets(month: TimesheetMonth): List<TimesheetListItem> = send("GET", "timesheets", null, query = mapOf("year" to "${month.year}", "month" to "${month.month}"))

suspend fun EstrichOneApi.timesheet(id: String): Timesheet = send("GET", "timesheets/$id", null)

suspend fun EstrichOneApi.saveTimesheet(id: String, request: TimesheetSaveRequest): Timesheet = send("PUT", "timesheets/$id", request)

/** Ablaufschritt (Übergeben, Zurückgeben, Zurückholen, Abschließen, Wieder öffnen). */
suspend fun EstrichOneApi.timesheetWorkflow(id: String, action: TimesheetAction, userId: String? = null, comment: String? = null): Timesheet =
    send("POST", "timesheets/$id/workflow", TimesheetWorkflowRequest(action.raw, userId, comment))

/** Stundenzettel für einen Mitarbeiter und Monat anlegen (vorbelegt mit Feiertagen, Abwesenheiten und Planung). */
suspend fun EstrichOneApi.createTimesheet(employeeId: String, month: TimesheetMonth): Timesheet =
    send("POST", "timesheets", TimesheetCreateRequest(employeeId, month.year, month.month))

suspend fun EstrichOneApi.timesheetPieceworkUsers(): List<TimesheetPieceworkUser> = send("GET", "timesheets/piecework-users", null)

/** Stundenzettel als PDF (Aufbau wie die Excel-Vorlage). */
suspend fun EstrichOneApi.timesheetPdf(id: String): ByteArray? = bytes("timesheets/$id/pdf")
