package de.estrichone.core

import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.builtins.MapSerializer
import kotlinx.serialization.builtins.serializer
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit

// Kalender in den Apps (wie EstrichCore Calendar/*.swift): Kalender, Termine und Ebenen (Baustellenplanung, Abwesenheiten)
// vom Server, offline der zuletzt geladene Stand je Zeitraum. Anlegen, Ändern, Löschen und Zu- oder Absagen über die Outbox
// (`calendarEvent.save`, `.delete`, `.respond`). Ein- und Ausblenden gilt auf allen Geräten des Benutzers.

/** Kalender (`CalendarResponse`): persönlich, Firma, Kolonne, Ressource oder frei angelegt. */
@Serializable
data class CalendarInfo(
    val id: String,
    val name: String,
    val description: String? = null,
    val color: String = "#0A6ED1",
    /** `shared`, `personal`, `crew` oder `resource`. */
    val kind: String = "shared",
    val ownerUserId: String? = null,
    val sortOrder: Int = 0,
    val isActive: Boolean = true,
    val canEdit: Boolean = false,
    val version: Long = 0,
    val access: String? = null,
    val hidden: Boolean = false,
    val displayColor: String? = null,
    val ownerName: String? = null,
    /** Nur persönliche Kalender: privat sieht ihn allein der Besitzer, sonst ist er für alle lesbar. */
    val isPrivate: Boolean = false,
) {
    val shownColor: String get() = displayColor ?: color

    val kindText: String
        get() = when (kind) {
            "personal" -> if (isPrivate) "Privat" else "Persönlich"
            "crew" -> "Kolonne"
            "resource" -> "Ressource"
            else -> "Firma"
        }
}

@Serializable
data class CalendarPerson(val id: String, val name: String = "")

/** Vorkommen eines Termins (`CalendarOccurrence`); Zeiten in Ortszeit ohne Zone, Ende exklusiv. */
@Serializable
data class CalendarOccurrence(
    val eventId: String,
    val occurrenceDate: String? = null,
    val start: String,
    val end: String,
    val allDay: Boolean = false,
    val title: String = "",
    val location: String? = null,
    val description: String? = null,
    val kind: String = "appointment",
    val color: String? = null,
    val calendarId: String,
    val calendarName: String = "",
    val calendarColor: String = "#0A6ED1",
    val isRecurring: Boolean = false,
    val canEdit: Boolean = false,
    val participants: List<CalendarPerson> = emptyList(),
    val people: List<CalendarPerson> = emptyList(),
    val bauakteId: String? = null,
    val bauakteNumber: String? = null,
    val bauakteTitle: String? = null,
    val version: Long = 0,
    /** `needsAction`, `accepted`, `tentative`, `declined` (nur wenn eingeladen). */
    val myResponse: String? = null,
    val externalAttendeeCount: Int = 0,
    val reminderMinutes: List<Int>? = null,
    val categoryId: String? = null,
    val categoryName: String? = null,
    val categoryColor: String? = null,
    /** `Busy` oder `Free` (fehlt bei älteren Servern). */
    val showAs: String? = null,
    /** `Default` oder `Private`. */
    val visibility: String? = null,
    /** Anzahl der Anhänge; die Anhänge selbst stehen im Termin ([CalendarEventDetail.attachments]). */
    val attachmentCount: Int = 0,
    /** Privater Termin eines anderen: nur „Beschäftigt“, ohne Inhalt. */
    val masked: Boolean = false,
)

/**
 * Anhang eines Termins (höchstens [MAXIMUM]); weitere Dokumente gehören in die Bauakte. Inhalt über [contentPath].
 */
@Serializable
data class CalendarAttachment(
    val id: String,
    val fileName: String = "",
    val contentType: String = "application/octet-stream",
    val sizeBytes: Long = 0,
) {
    /** Pfad zum Laden des Inhalts (Datei-API, Rechte prüft der Server). */
    val contentPath: String get() = "files/${id.lowercase()}/content"

    /** Größe für die Anzeige, z. B. „1,2 MB“. */
    val sizeText: String get() = when {
        sizeBytes < 1024 -> "$sizeBytes Byte"
        sizeBytes < 1024 * 1024 -> "${(sizeBytes + 1023) / 1024} KB"
        else -> String.format(java.util.Locale.GERMANY, "%.1f MB", sizeBytes / 1024.0 / 1024.0)
    }

    companion object {
        const val MAXIMUM = 3
    }
}

/**
 * Kategorie eines Termins (`CalendarCategoryResponse`): gilt für alle, gepflegt mit „Kalender verwalten“. Die Farbe der
 * Kachel ist die eigene Terminfarbe, sonst die der Kategorie, sonst die des Kalenders.
 */
@Serializable
data class CalendarCategory(
    val id: String,
    val name: String,
    val color: String = "#5D6D7E",
    val sortOrder: Int = 0,
    val isActive: Boolean = true,
    /** Vom Benutzer ausgeblendet (Filter, gilt auf allen Geräten). */
    val hidden: Boolean = false,
) {
    /** Schlüssel der Einstellung (`category:{id}`). */
    val preferenceKey: String get() = "category:${id.lowercase()}"
}

/** Ebene „Baustellenplanung“ bzw. „Abwesenheiten“ (`CalendarLayerResponse`). */
@Serializable
data class CalendarLayer(
    /** `planning` oder `absences`. */
    val key: String,
    val name: String = "",
    val color: String = "#E9730C",
    val hidden: Boolean = false,
    /** Nur Baustellenplanung: `mine`, `all` oder `crew:{id}`. */
    val filter: String? = null,
    val available: Boolean = false,
    val canSeeAll: Boolean = false,
    val hint: String? = null,
    /** Nur Baustellenplanung: Farbe der Einsätze nach `bauakte` (Vorgabe), `crew` oder `layer` (eine Farbe). */
    val colorBy: String? = null,
    /** Einsätze im Kalender anlegen und verschieben (Recht `planning.manage`). */
    val canPlan: Boolean = false,
) {
    val preferenceKey: String get() = "layer:$key"
}

/** Eintrag einer Ebene (`CalendarOverlayItem`); Einsätze mit [editable] lassen sich mit Planungsrecht im Kalender verschieben. */
@Serializable
data class CalendarOverlayItem(
    val layer: String,
    val id: String,
    val title: String = "",
    val subtitle: String? = null,
    val day: String,
    val start: String,
    val end: String,
    val allDay: Boolean = false,
    val color: String = "#E9730C",
    val bauakteId: String? = null,
    val bauakteNumber: String? = null,
    val bauakteTitle: String? = null,
    val address: String? = null,
    val crewId: String? = null,
    val crewName: String? = null,
    val people: List<CalendarPerson> = emptyList(),
    val resources: List<String> = emptyList(),
    val activity: String? = null,
    val kind: String? = null,
    val mine: Boolean = false,
    val warnings: List<String> = emptyList(),
    val notes: String? = null,
    /** Einsatz: mit Planungsrecht im Kalender verschieben und bearbeiten. */
    val editable: Boolean = false,
    /** Einsatz: Beginn und Ende wie geplant (`HH:mm:ss`, leer = ganztägig bzw. ohne Ende). */
    val startTime: String? = null,
    val endTime: String? = null,
)

@Serializable
data class CalendarHoliday(val date: String, val name: String)

@Serializable
data class CalendarOverlay(
    val from: String,
    val to: String,
    val planningFilter: String = "mine",
    val planningAvailable: Boolean = false,
    val absencesAvailable: Boolean = false,
    val items: List<CalendarOverlayItem> = emptyList(),
    val holidays: List<CalendarHoliday> = emptyList(),
)

@Serializable
data class CalendarRecurrence(
    /** `none`, `daily`, `weekly`, `monthly`, `yearly`. */
    val frequency: String = "none",
    val interval: Int = 1,
    val weekdays: List<String>? = null,
    val until: String? = null,
    val count: Int? = null,
)

/** Termin mit allen Angaben (`CalendarEventDetail`), Grundlage zum Bearbeiten. */
@Serializable
data class CalendarEventDetail(
    val id: String,
    val calendarId: String,
    val title: String = "",
    val location: String? = null,
    val description: String? = null,
    val kind: String = "appointment",
    val color: String? = null,
    val allDay: Boolean = false,
    val start: String,
    val end: String,
    val participantUserIds: List<String> = emptyList(),
    val crewIds: List<String> = emptyList(),
    val bauakteId: String? = null,
    val recurrence: CalendarRecurrence? = null,
    val seriesId: String? = null,
    val canEdit: Boolean = false,
    val version: Long = 0,
    val externalAttendees: List<String>? = null,
    val reminderMinutes: List<Int>? = null,
    val myResponse: String? = null,
    val categoryId: String? = null,
    val categoryName: String? = null,
    val categoryColor: String? = null,
    /** Beschreibung mit einfacher Formatierung (vom Server bereinigt); [description] ist derselbe Text ohne Formatierung. */
    val descriptionHtml: String? = null,
    /** Bis zu drei Anhänge. */
    val attachments: List<CalendarAttachment> = emptyList(),
    val showAs: String? = null,
    val visibility: String? = null,
    val masked: Boolean = false,
) {
    companion object {
        /** Ersatz für einen noch nicht übertragenen Termin (nur auf dem Gerät). */
        fun of(occurrence: CalendarOccurrence) = CalendarEventDetail(
            occurrence.eventId, occurrence.calendarId, occurrence.title, occurrence.location, occurrence.description, occurrence.kind, occurrence.color,
            occurrence.allDay, occurrence.start, occurrence.end, bauakteId = occurrence.bauakteId, canEdit = occurrence.canEdit,
            version = occurrence.version, reminderMinutes = occurrence.reminderMinutes, categoryId = occurrence.categoryId,
            categoryName = occurrence.categoryName, categoryColor = occurrence.categoryColor,
        )
    }
}

/** Ergebnis von [CalendarAgenda.lookup]. */
sealed interface CalendarLookup {
    data class Found(val detail: CalendarEventDetail) : CalendarLookup
    data object Gone : CalendarLookup
    data object Unavailable : CalendarLookup
}

/** Termin aus einer Benachrichtigung im geladenen Stand finden: bevorzugt das Vorkommen am genannten Tag, sonst das nächste. */
object CalendarFocus {
    fun entry(entries: List<CalendarEntry>, eventId: String, day: LocalDate?): CalendarEntry? {
        val id = eventId.lowercase()
        val matching = entries.filter { it.occurrence?.eventId?.lowercase() == id }
        return day?.let { d -> matching.firstOrNull { it.touches(d) } } ?: matching.minByOrNull { entry ->
            day?.let { kotlin.math.abs(java.time.temporal.ChronoUnit.DAYS.between(it, entry.start.toLocalDate())) } ?: 0L
        }
    }
}

/** Antwort auf eine Einladung. */
enum class CalendarResponseChoice(val raw: String, val title: String) {
    Accepted("accepted", "Zusagen"), Tentative("tentative", "Vielleicht"), Declined("declined", "Absagen");

    companion object {
        fun text(value: String?): String? = when (value) {
            "accepted" -> "Zugesagt"
            "tentative" -> "Vielleicht"
            "declined" -> "Abgesagt"
            "needsAction" -> "Noch keine Antwort"
            else -> null
        }
    }
}

/** Bearbeitungsumfang bei Serienterminen. */
enum class CalendarEditScope(val raw: String) { Series("series"), Occurrence("occurrence"), Following("following") }

object CalendarReminders {
    val minutes = listOf(0, 5, 10, 15, 30, 60, 120, 1440)

    fun text(minutes: Int): String = when {
        minutes == 0 -> "Zu Beginn"
        minutes == 1440 -> "1 Tag vorher"
        minutes == 60 -> "1 Stunde vorher"
        minutes >= 60 && minutes % 60 == 0 -> "${minutes / 60} Stunden vorher"
        else -> "$minutes Minuten vorher"
    }
}

/** Ortszeit ohne Zone wie in der API (`2026-11-04T08:00:00`). */
object LocalTimes {
    private val format = DateTimeFormatter.ofPattern("yyyy-MM-dd'T'HH:mm:ss")

    fun parse(value: String?): LocalDateTime? = value?.let { text ->
        runCatching { LocalDateTime.parse(text.take(19)) }.getOrNull() ?: runCatching { LocalDate.parse(text.take(10)).atStartOfDay() }.getOrNull()
    }

    fun format(value: LocalDateTime): String = value.truncatedTo(ChronoUnit.MINUTES).format(format)
}

/** Eintrag im Kalender: Termin oder Eintrag einer Ebene. */
data class CalendarEntry(
    val id: String,
    val title: String,
    val subtitle: String?,
    val start: LocalDateTime,
    /** Exklusiv. */
    val end: LocalDateTime,
    val allDay: Boolean,
    val color: String,
    val occurrence: CalendarOccurrence? = null,
    val overlay: CalendarOverlayItem? = null,
    val pending: Boolean = false,
) {
    val isOverlay: Boolean get() = overlay != null

    /** Liegt (teilweise) am Tag. */
    fun touches(day: LocalDate): Boolean {
        val dayStart = day.atStartOfDay()
        val dayEnd = day.plusDays(1).atStartOfDay()
        if (!end.isAfter(start)) return !start.isBefore(dayStart) && start.isBefore(dayEnd)
        return start.isBefore(dayEnd) && end.isAfter(dayStart)
    }

    /** Ganztägig oder über Mitternacht: oben in der Tagesleiste statt im Raster. */
    val isBanner: Boolean get() = allDay || end.isAfter(start.toLocalDate().plusDays(1).atStartOfDay())

    /** In der Kopfzeile statt im Zeitraster: ganztägig, mehrtägig oder Eintrag einer Ebene (Baustellenplanung, Abwesenheit). */
    val inHeader: Boolean get() = isBanner || isOverlay

    /** „08:00 bis 09:30“, „Ganztägig“, „ab 18:00“, „bis 10:00“. */
    fun timeText(day: LocalDate? = null): String {
        if (allDay) return "Ganztägig"
        val from = start.format(CLOCK)
        val to = end.format(CLOCK)
        if (day != null && isBanner) {
            return when {
                start.toLocalDate() == day -> "ab $from"
                end.toLocalDate() == day -> "bis $to"
                else -> "Ganztägig"
            }
        }
        return "$from bis $to"
    }

    companion object {
        private val CLOCK = DateTimeFormatter.ofPattern("HH:mm")

        fun of(occurrence: CalendarOccurrence, colors: Map<String, String> = emptyMap()): CalendarEntry? {
            val start = LocalTimes.parse(occurrence.start) ?: return null
            val end = LocalTimes.parse(occurrence.end) ?: return null
            val subtitle = listOfNotNull(occurrence.location, occurrence.bauakteNumber).filter { it.isNotBlank() }.joinToString(", ")
            return CalendarEntry("e:${occurrence.eventId}:${occurrence.occurrenceDate.orEmpty()}", occurrence.title, subtitle.ifBlank { null }, start,
                maxOf(start, end), occurrence.allDay,
                occurrence.color ?: occurrence.categoryColor ?: colors[occurrence.calendarId.lowercase()] ?: occurrence.calendarColor, occurrence = occurrence)
        }

        fun of(item: CalendarOverlayItem): CalendarEntry? {
            val start = LocalTimes.parse(item.start) ?: return null
            val end = LocalTimes.parse(item.end) ?: return null
            return CalendarEntry("o:${item.layer}:${item.id}:${item.day}", item.title, item.subtitle, start, maxOf(start, end), item.allDay, item.color, overlay = item)
        }
    }
}

/** Anordnung: überschneidende Termine nebeneinander, jeder so breit wie möglich. */
object CalendarDayLayout {
    /**
     * Platz eines Termins im Zeitraster. [leadingFraction] und [widthFraction] beziehen sich auf die Tagesspalte, [depth]
     * ist die Kaskadenebene (höhere Ebenen liegen darüber). [more] nicht leer: Sammelkachel „+N“ für Termine, die nicht mehr
     * lesbar nebeneinander passen (Tippen zeigt sie alle).
     */
    data class Placement(
        val id: String, val startMinute: Int, val endMinute: Int, val column: Int, val columns: Int, val span: Int,
        val leadingFraction: Float, val widthFraction: Float, val depth: Int = 0,
        val more: List<String> = emptyList(),
    ) {
        val isMore: Boolean get() = more.isNotEmpty()
    }

    /** Mindesthöhe in Minuten, damit immer eine Textzeile lesbar ist. */
    const val MINIMUM_MINUTES = 30

    /** Mindestbreite einer Kachel (dp bzw. pt); schmaler wird nicht geteilt, sondern zu „+N“ zusammengefasst. */
    const val MINIMUM_TILE_WIDTH = 48

    /** Höchstens so viele Spalten nebeneinander (auch auf breiten Bildschirmen), danach „+N“. */
    const val MAXIMUM_COLUMNS = 4

    /**
     * Beginnt ein Termin mindestens so viele Minuten nach den Terminen, mit denen er sich überschneidet, wird er nicht
     * daneben gestellt, sondern leicht eingerückt darübergelegt (Kaskade): Der Titel des unteren
     * Termins bleibt oben sichtbar, der spätere Termin bleibt breit und lesbar.
     */
    const val CASCADE_MINUTES = 45

    /** Einzug je Kaskadenebene als Anteil der Spaltenbreite; höchstens bis zur halben Breite. */
    const val CASCADE_INDENT = 0.12f
    private const val MAXIMUM_INDENT = 0.5f

    /** Spalten, die in eine Tagesspalte der Breite [width] lesbar passen (mindestens 2: eine Kachel und „+N“). */
    fun maxColumns(width: Float): Int = if (width.isNaN() || width <= 0f) 2 else (width / MINIMUM_TILE_WIDTH).toInt().coerceIn(2, MAXIMUM_COLUMNS)

    /** Textzeilen einer Kachel nach Dauer: unter 45 Minuten eine Zeile („Titel, 9:00“), bis 90 Minuten Titel und Zeit, sonst auch der Ort. */
    fun textLines(minutes: Int): Int = when {
        minutes < 45 -> 1
        minutes < 90 -> 2
        else -> 3
    }

    private data class Item(val id: String, val start: Int, val end: Int, val visualEnd: Int)

    private class Group(val left: Float, val depth: Int) {
        val members = mutableListOf<Pair<Item, Int>>()
        val columnEnds = mutableListOf<Int>()

        fun add(item: Item) {
            val index = columnEnds.indexOfFirst { it <= item.start }
            if (index >= 0) {
                columnEnds[index] = item.visualEnd
                members += item to index
            } else {
                columnEnds += item.visualEnd
                members += item to columnEnds.size - 1
            }
        }
    }

    /**
     * Ordnet die Termine eines Tages an: Termine, die fast gleichzeitig beginnen, stehen in Spalten
     * nebeneinander; ein deutlich später beginnender, überlappender Termin wird eingerückt über den früheren gelegt.
     * Mehr als [maxColumns] Spalten werden zu „+N“ zusammengefasst. Reihenfolge des Ergebnisses = Zeichenreihenfolge.
     */
    fun layout(entries: List<CalendarEntry>, day: LocalDate, maxColumns: Int = Int.MAX_VALUE, indent: Float = CASCADE_INDENT): List<Placement> {
        val dayStart = day.atStartOfDay()
        val items = entries.uniqueEntries().filter { it.touches(day) && !it.inHeader }.map { entry ->
            val start = ChronoUnit.MINUTES.between(dayStart, entry.start).coerceIn(0L, 24L * 60L).toInt()
            val end = ChronoUnit.MINUTES.between(dayStart, entry.end).coerceIn(start.toLong(), 24L * 60L).toInt()
            Item(entry.id, start, end, minOf(24 * 60, maxOf(end, start + MINIMUM_MINUTES)))
        }.sortedWith(compareBy<Item>({ it.start }, { -it.visualEnd }, { it.id }))

        val groups = mutableListOf<Group>()
        val placed = mutableListOf<Pair<Item, Group>>()
        for (item in items) {
            val active = placed.filter { it.first.visualEnd > item.start }
            val recent = active.filter { item.start - it.first.start < CASCADE_MINUTES }
            val group = when {
                active.isEmpty() -> Group(0f, 0).also { groups += it }
                recent.isNotEmpty() -> recent.maxWith(compareBy({ it.first.start }, { it.second.depth })).second
                else -> Group(minOf(MAXIMUM_INDENT, active.maxOf { it.second.left } + indent), active.maxOf { it.second.depth } + 1)
                    .also { groups += it }
            }
            group.add(item)
            placed += item to group
        }

        val result = mutableListOf<Placement>()
        for ((groupIndex, group) in groups.withIndex()) {
            val groupWidth = 1f - group.left
            val needed = group.columnEnds.size
            val limit = if (maxColumns == Int.MAX_VALUE) Int.MAX_VALUE else maxOf(2, (maxColumns * groupWidth + 0.01f).toInt())
            // Zu viele nebeneinander: die ersten Spalten bleiben lesbar, der Rest wird je Zeitabschnitt zu „+N“.
            val visibleColumns = if (needed > limit) limit - 1 else needed
            val columns = (if (needed > limit) limit else needed).coerceAtLeast(1)
            val shown = group.members.filter { it.second < visibleColumns }
            val hidden = group.members.filter { it.second >= visibleColumns }.map { it.first }.sortedBy { it.start }
            val moreGroups = mutableListOf<MutableList<Item>>()
            for (item in hidden) {
                val last = moreGroups.lastOrNull()
                if (last != null && item.start < last.maxOf { it.visualEnd }) last += item else moreGroups += mutableListOf(item)
            }
            val moreRanges = moreGroups.map { list -> list.minOf { it.start } to list.maxOf { it.visualEnd } }
            val unit = groupWidth / columns
            for ((item, column) in shown) {
                var span = 1
                while (column + span < columns) {
                    val next = column + span
                    val blocked = if (next >= visibleColumns) moreRanges.any { (from, to) -> from < item.visualEnd && to > item.start }
                    else shown.any { (other, otherColumn) -> otherColumn == next && other.start < item.visualEnd && other.visualEnd > item.start }
                    if (blocked) break
                    span++
                }
                result += Placement(item.id, item.start, item.visualEnd, column, columns, span, group.left + column * unit, span * unit, group.depth)
            }
            for ((index, list) in moreGroups.withIndex()) {
                val (from, to) = moreRanges[index]
                // Eindeutig je Gruppe und Abschnitt: zwei Kaskaden können zur selben Minute „+N“ zeigen.
                result += Placement("more:$day:$groupIndex:$index:$from", from, to, visibleColumns, columns, 1, group.left + visibleColumns * unit, unit,
                    group.depth, list.map { it.id })
            }
        }
        return result.sortedWith(compareBy({ it.depth }, { it.startMinute }))
    }

    /**
     * Balken in einer Reihe von Tagen (Woche im Monat, Kopfzeile von Tag, 3 Tage und Woche): [first] bis [last] sind Indizes
     * in den Tagen, [lane] die Zeile. Mehrtägige Einträge laufen als ein Balken durch, Einzeltage stehen darunter.
     */
    data class Bar(val id: String, val first: Int, val last: Int, val lane: Int)

    fun bars(entries: List<CalendarEntry>, days: List<LocalDate>): List<Bar> {
        val spans = entries.mapNotNull { entry ->
            val touched = days.indices.filter { entry.touches(days[it]) }
            if (touched.isEmpty()) null else Triple(entry, touched.first(), touched.last())
        }.sortedWith(compareBy<Triple<CalendarEntry, Int, Int>>({ -(it.third - it.second) }, { if (it.first.allDay || it.first.isBanner) 0 else 1 },
            { it.second }, { it.first.start }, { it.first.title.lowercase() }))
        val lanes = mutableListOf<MutableList<IntRange>>()
        return spans.map { (entry, first, last) ->
            val range = first..last
            var lane = lanes.indexOfFirst { taken -> taken.none { it.first <= range.last && range.first <= it.last } }
            if (lane < 0) { lanes += mutableListOf<IntRange>(); lane = lanes.size - 1 }
            lanes[lane] += range
            Bar(entry.id, first, last, lane)
        }
    }

    /** Monatsansicht: höchstens [capacity] Zeilen je Tag, der Rest als „+n weitere“. */
    fun monthCell(entries: List<CalendarEntry>, capacity: Int): Pair<List<CalendarEntry>, Int> {
        val sorted = sortedForDay(entries)
        if (sorted.size <= capacity) return sorted to 0
        val shown = (capacity - 1).coerceAtLeast(0)
        return sorted.take(shown) to sorted.size - shown
    }

    /** Ganztägige zuerst, dann nach Beginn, längere vor kürzeren. */
    fun sortedForDay(entries: List<CalendarEntry>): List<CalendarEntry> =
        entries.sortedWith(compareBy<CalendarEntry>({ !it.allDay }, { it.start }, { -ChronoUnit.MINUTES.between(it.start, it.end) }, { it.title.lowercase() }))

    /** Sechs Wochen ab dem Montag vor dem Monatsersten (Monatsraster); geladen wird immer dieser Zeitraum. */
    fun window(around: LocalDate): Pair<LocalDate, LocalDate> {
        val first = around.withDayOfMonth(1)
        val start = first.minusDays((first.dayOfWeek.value - 1).toLong())
        return start to start.plusDays(41)
    }

    fun week(of: LocalDate): List<LocalDate> {
        val start = of.minusDays((of.dayOfWeek.value - 1).toLong())
        return (0L until 7L).map { start.plusDays(it) }
    }
}

/** Stand eines Zeitraums. */
data class CalendarSnapshot(
    val calendars: List<CalendarInfo>,
    val layers: List<CalendarLayer>,
    val events: List<CalendarOccurrence>,
    val overlay: CalendarOverlay?,
    val from: String,
    val to: String,
    val loadedAt: Instant,
    val isCurrent: Boolean,
    /** Kategorien der Termine (aktive, mit dem Filter des Benutzers). */
    val categories: List<CalendarCategory> = emptyList(),
    /**
     * Einladungen und Zusagen eingeschaltet (`settings.calendar.invitationsEnabled`, Standard aus). Aus: keine eigene Antwort
     * (`myResponse` ist leer), Teilnehmer sind zugeordnete Personen.
     */
    val invitationsEnabled: Boolean = false,
) {
    fun layer(key: String): CalendarLayer? = layers.firstOrNull { it.key == key }

    /** Sichtbare Einträge (ausgeblendete Kalender und Ebenen weggelassen), sortiert. */
    fun entries(): List<CalendarEntry> {
        val hidden = calendars.filter { it.hidden }.map { it.id.lowercase() }.toSet()
        val hiddenCategories = categories.filter { it.hidden }.map { it.id.lowercase() }.toSet()
        val colors = calendars.associate { it.id.lowercase() to it.shownColor }
        val result = events.filter { it.calendarId.lowercase() !in hidden && it.categoryId?.lowercase()?.let { id -> id in hiddenCategories } != true }
            .mapNotNull { CalendarEntry.of(it, colors) }.toMutableList()
        val shown = layers.filter { it.available && !it.hidden }.map { it.key }.toSet()
        val filter = layer("planning")?.filter ?: "mine"
        for (item in overlay?.items.orEmpty()) {
            if (item.layer !in shown) continue
            if (item.layer == "planning" && filter == "mine" && !item.mine) continue
            if (item.layer == "planning" && filter.startsWith("crew:") && item.crewId?.lowercase() != filter.drop(5).lowercase()) continue
            CalendarEntry.of(item)?.let { result += it }
        }
        return CalendarDayLayout.sortedForDay(result.uniqueEntries())
    }

    fun holiday(day: LocalDate): String? = overlay?.holidays?.firstOrNull { it.date == day.toString() }?.name

    /** Kalender, in die der Benutzer eintragen darf (eigener persönlicher zuerst). */
    val writableCalendars: List<CalendarInfo>
        get() = calendars.filter { it.canEdit && it.isActive }.sortedWith(compareBy<CalendarInfo>({ if (it.kind == "personal") 0 else 1 }, { it.sortOrder }))
}

class CalendarDraftException(message: String) : Exception(message)

/** Eingaben zum Anlegen oder Ändern (`calendarEvent.save`, wie `PUT calendar/events/{id}`). */
data class CalendarEventDraft(
    val id: String = Ids.v7(),
    val calendarId: String?,
    val title: String = "",
    val location: String = "",
    val notes: String = "",
    val allDay: Boolean = false,
    val start: LocalDateTime,
    val end: LocalDateTime,
    val kind: String = "appointment",
    val color: String? = null,
    /** Kategorie (Farbe der Kachel ohne eigene Farbe). */
    val categoryId: String? = null,
    val reminderMinutes: List<Int> = listOf(15),
    val bauakteId: String? = null,
    val participantUserIds: List<String> = emptyList(),
    val crewIds: List<String> = emptyList(),
    val externalAttendees: List<String> = emptyList(),
    val recurrence: CalendarRecurrence? = null,
    val expectedVersion: Long? = null,
    val seriesId: String? = null,
    val occurrenceDate: String? = null,
    val scope: CalendarEditScope = CalendarEditScope.Series,
    /**
     * Ganze Serie aus einem späteren Vorkommen bearbeitet: Beginn dieses Vorkommens und erster Termin der Serie. Gespeichert
     * wird der erste Termin, um dieselbe Änderung verschoben (wie im Web), damit frühere Termine der Serie erhalten bleiben.
     */
    val occurrenceStart: LocalDateTime? = null,
    val seriesStart: LocalDateTime? = null,
) {
    /** Beginn und Ende zum Speichern: bei der ganzen Serie aus einem späteren Vorkommen der erste Termin, um die Änderung verschoben. */
    internal fun seriesShifted(): Pair<LocalDateTime, LocalDateTime> {
        val occurrence = occurrenceStart
        val first = seriesStart
        if (scope != CalendarEditScope.Series || occurrence == null || first == null) return start to end
        val days = ChronoUnit.DAYS.between(occurrence.toLocalDate(), start.toLocalDate())
        val shifted = first.toLocalDate().plusDays(days).atTime(start.toLocalTime())
        return shifted to shifted.plusMinutes(ChronoUnit.MINUTES.between(start, end))
    }

    fun validate(): String? = when {
        title.isBlank() -> "Bitte einen Titel eingeben."
        calendarId == null -> "Bitte einen Kalender wählen."
        if (allDay) end.toLocalDate().isBefore(start.toLocalDate()) else end.isBefore(start) -> "Das Ende liegt vor dem Beginn."
        else -> null
    }

    /** Nutzdaten der Operation. Ganztägig: Ende exklusiv am Folgetag 00:00. */
    fun payload(): JsonObject {
        val (first, last) = seriesShifted()
        val (from, to) = if (allDay) first.toLocalDate().atStartOfDay() to last.toLocalDate().plusDays(1).atStartOfDay() else first to last
        val values = mutableMapOf<String, JsonElement>(
            "calendarId" to toJson(calendarId), "title" to JsonPrimitive(title.trim()), "location" to toJson(location.trim().ifBlank { null }),
            "description" to toJson(notes.trim().ifBlank { null }), "kind" to JsonPrimitive(kind), "color" to toJson(color),
            "categoryId" to toJson(categoryId), "allDay" to JsonPrimitive(allDay),
            "start" to JsonPrimitive(LocalTimes.format(from)), "end" to JsonPrimitive(LocalTimes.format(to)),
            "participantUserIds" to JsonArray(participantUserIds.map { JsonPrimitive(it) }), "crewIds" to JsonArray(crewIds.map { JsonPrimitive(it) }),
            "bauakteId" to toJson(bauakteId), "externalAttendees" to JsonArray(externalAttendees.map { JsonPrimitive(it) }),
            "reminderMinutes" to JsonArray(reminderMinutes.sorted().map { JsonPrimitive(it) }), "scope" to JsonPrimitive(scope.raw),
        )
        // Immer mitsenden (auch „Nie“), außer bei nur diesem Termin: sonst behielte „dieser und alle folgenden“ die alte Regel.
        if (scope != CalendarEditScope.Occurrence) {
            val rule = recurrence?.takeIf { it.frequency != "none" }
            values["recurrence"] = if (rule == null) json("frequency" to "none", "interval" to 1)
            else json("frequency" to rule.frequency, "interval" to rule.interval, "weekdays" to rule.weekdays, "until" to rule.until, "count" to rule.count)
        }
        if (expectedVersion != null && scope == CalendarEditScope.Series) values["expectedVersion"] = JsonPrimitive(expectedVersion)
        if (seriesId != null) values["seriesId"] = JsonPrimitive(seriesId)
        if (occurrenceDate != null) values["occurrenceDate"] = JsonPrimitive(occurrenceDate)
        return JsonObject(values)
    }

    companion object {
        /** Bestehenden Termin bearbeiten (alle Angaben aus dem Detail, damit nichts verloren geht). */
        fun editing(detail: CalendarEventDetail, occurrence: CalendarOccurrence? = null, scope: CalendarEditScope = CalendarEditScope.Series): CalendarEventDraft {
            val start = LocalTimes.parse(occurrence?.start ?: detail.start) ?: LocalDateTime.now()
            val end = LocalTimes.parse(occurrence?.end ?: detail.end) ?: start
            val single = occurrence != null && occurrence.isRecurring && scope != CalendarEditScope.Series
            // Ganze Serie aus einem späteren Termin: Verschiebung beim Speichern auf den ersten Termin übertragen.
            val first = LocalTimes.parse(detail.start)
            val shift = occurrence != null && occurrence.isRecurring && !single && first != null && first != start
            return CalendarEventDraft(
                id = detail.id, calendarId = detail.calendarId, title = detail.title, location = detail.location.orEmpty(), notes = detail.description.orEmpty(),
                allDay = detail.allDay, start = start, end = if (detail.allDay) end.minusDays(1) else end, kind = detail.kind, color = detail.color,
                categoryId = detail.categoryId, reminderMinutes = detail.reminderMinutes.orEmpty(), bauakteId = detail.bauakteId, participantUserIds = detail.participantUserIds,
                crewIds = detail.crewIds, externalAttendees = detail.externalAttendees.orEmpty(),
                // Nur dieser Termin wiederholt sich nicht; „dieser und alle folgenden“ behält die Regel (änderbar).
                recurrence = if (single && scope == CalendarEditScope.Occurrence) null else detail.recurrence,
                expectedVersion = detail.version, seriesId = if (single) detail.id else null, occurrenceDate = if (single) occurrence?.occurrenceDate else null,
                scope = if (single) scope else CalendarEditScope.Series,
                occurrenceStart = if (shift) start else null, seriesStart = if (shift) first else null,
            )
        }
    }
}

suspend fun EstrichOneApi.calendars(): List<CalendarInfo> = send("GET", "calendar/calendars", null)

/** Terminsuche (Titel, Ort, Beschreibung) über ein halbes Jahr zurück und ein Jahr voraus. */
suspend fun EstrichOneApi.calendarSearch(query: String): List<CalendarOccurrence> =
    send("GET", "calendar/search", null, query = mapOf("q" to query))

suspend fun EstrichOneApi.calendarEvents(from: String, to: String): List<CalendarOccurrence> =
    send("GET", "calendar/events", null, query = mapOf("from" to from, "to" to to))

/** Aktive Kategorien mit dem Filter des Benutzers. */
suspend fun EstrichOneApi.calendarCategories(): List<CalendarCategory> = send("GET", "calendar/categories", null)

suspend fun EstrichOneApi.calendarLayers(): List<CalendarLayer> = send("GET", "calendar/layers", null)

/** Ebenen unabhängig vom Ausblenden laden (die App blendet selbst aus, auch ohne Verbindung). */
suspend fun EstrichOneApi.calendarOverlay(from: String, to: String, planningFilter: String): CalendarOverlay =
    send("GET", "calendar/overlay", null, query = mapOf("from" to from, "to" to to, "planning" to planningFilter, "absences" to "true"))

suspend fun EstrichOneApi.calendarEvent(id: String): CalendarEventDetail = send("GET", "calendar/events/$id", null)

/** Einladungen und Zusagen eingeschaltet (`settings.calendar.invitationsEnabled`, für alle Angemeldeten lesbar); ohne Angabe aus. */
suspend fun EstrichOneApi.calendarInvitationsEnabled(): Boolean =
    (send<JsonElement>("GET", "settings", null) as? JsonObject)?.obj("settings")?.obj("calendar")?.bool("invitationsEnabled") ?: false

suspend fun EstrichOneApi.saveCalendarPreference(key: String, hidden: Boolean? = null, filter: String? = null) =
    send<Unit>("PUT", "calendar/preferences/$key", json("hidden" to hidden, "filter" to filter))

/**
 * Kalender laden (online, offline der gespeicherte Stand), ein- und ausblenden und Termine über die Outbox bearbeiten.
 * Ungesendete Änderungen liegen über dem Serverstand und erscheinen sofort.
 */
class CalendarAgenda(private val store: LocalStore, private val api: EstrichOneApi?, private val now: () -> Instant = Instant::now) {
    private val backend get() = store.backend

    @Serializable
    private data class Stored(
        val from: String, val to: String, val calendars: List<CalendarInfo>, val layers: List<CalendarLayer>, val events: List<CalendarOccurrence>,
        val overlay: CalendarOverlay? = null, val loadedAt: String, val categories: List<CalendarCategory> = emptyList(),
    )

    @Serializable
    internal data class Preference(val hidden: Boolean? = null, val filter: String? = null)

    /** Zeitraum laden (höchstens 62 Tage); ohne Verbindung der gespeicherte Stand. */
    /** Suche: mit Verbindung über den Server, sonst im gespeicherten Zeitraum [current]. */
    suspend fun search(query: String, current: CalendarSnapshot?): List<CalendarEntry> {
        val text = query.trim()
        if (text.length < 2) return emptyList()
        val colors = current?.calendars?.associate { it.id.lowercase() to it.shownColor }.orEmpty()
        val api = api
        if (api != null) {
            runCatching { api.calendarSearch(text) }.getOrNull()?.let { found -> return found.mapNotNull { CalendarEntry.of(it, colors) } }
        }
        val needle = text.lowercase()
        return current?.entries().orEmpty().filter { it.title.lowercase().contains(needle) || it.subtitle?.lowercase()?.contains(needle) == true }
    }

    suspend fun load(from: LocalDate, to: LocalDate): CalendarSnapshot? {
        val fromText = from.toString()
        val toText = to.toString()
        val api = api
        if (api != null) {
            try {
                sendPendingPreferences()
                refreshInvitationSetting()
                val calendars = api.calendars()
                val layers = runCatching { api.calendarLayers() }.getOrDefault(emptyList())
                val events = api.calendarEvents(fromText, toText)
                val categories = runCatching { api.calendarCategories() }.getOrDefault(emptyList())
                val planning = layers.firstOrNull { it.key == "planning" }
                // Mit „Alle“ laden, wenn erlaubt: Umschalten auf „Meine“ geht dann auch ohne Verbindung.
                val filter = if (planning?.canSeeAll == true && planning?.filter?.startsWith("crew:") != true) "all" else planning?.filter ?: "mine"
                val overlay = if (layers.any { it.available }) runCatching { api.calendarOverlay(fromText, toText, filter) }.getOrNull() else null
                val snapshot = CalendarSnapshot(calendars, layers, events, overlay, fromText, toText, now(), isCurrent = true, categories = categories)
                save(snapshot)
                return withLocalChanges(snapshot)
            } catch (e: kotlinx.coroutines.CancellationException) {
                throw e
            } catch (e: Exception) {
                // Offline, Recht fehlt oder unerwartete Antwort: gespeicherten Stand zeigen statt abzustürzen.
            }
        }
        return cached(fromText, toText)?.let { withLocalChanges(it) }
    }

    /**
     * Sofort anzeigbarer Stand ohne Netz: gespeicherter Zeitraum mit ungesendeten Änderungen. Der Kalender zeigt ihn beim
     * Öffnen, bevor [load] im Hintergrund den aktuellen Stand holt (kein Ladebildschirm, wenn Daten vorhanden sind).
     */
    fun instant(from: LocalDate, to: LocalDate): CalendarSnapshot? = cached(from.toString(), to.toString())?.let { withLocalChanges(it) }

    fun cached(from: String, to: String): CalendarSnapshot? {
        val stored = storedRanges().ifEmpty { return null }
        val matching = stored.filter { it.from <= to && it.to >= from }
        val base = matching.firstOrNull() ?: stored.first()
        // Neuester gespeicherter Stand gewinnt (gelöschte oder verschobene Termine aus älteren, überlappenden Zeiträumen fallen weg).
        val parts = matching.map {
            CalendarSnapshot(base.calendars, base.layers, it.events, it.overlay, it.from, it.to, ApiDate.parse(it.loadedAt) ?: Instant.EPOCH,
                isCurrent = false, categories = base.categories)
        }
        val merged = CalendarPaging.merge(parts)
        return CalendarSnapshot(base.calendars, base.layers, merged?.events.orEmpty(),
            if (merged == null) base.overlay?.copy(items = emptyList(), holidays = emptyList()) else merged.overlay ?: base.overlay?.copy(items = emptyList(), holidays = emptyList()), from, to,
            ApiDate.parse(base.loadedAt) ?: now(), isCurrent = false, categories = base.categories)
    }

    // Ein- und Ausblenden

    /** Kalender (`id`), Ebene (`layer:planning`) oder Kategorie (`category:{id}`) ein- bzw. ausblenden; ohne Verbindung später übertragen. */
    suspend fun setHidden(hidden: Boolean, key: String) {
        val preferences = preferences().toMutableMap()
        preferences[key] = (preferences[key] ?: Preference()).copy(hidden = hidden)
        storePreferences(preferences)
        sendPendingPreferences()
    }

    suspend fun setPlanningFilter(filter: String) {
        val preferences = preferences().toMutableMap()
        preferences["layer:planning"] = (preferences["layer:planning"] ?: Preference()).copy(filter = filter)
        storePreferences(preferences)
        sendPendingPreferences()
    }

    private suspend fun sendPendingPreferences() {
        val api = api ?: return
        val preferences = preferences().toMutableMap()
        if (preferences.isEmpty()) return
        for ((key, preference) in preferences.toMap()) {
            try {
                api.saveCalendarPreference(key, preference.hidden, preference.filter)
                preferences.remove(key)
            } catch (e: ApiException) {
                if (e.status in 400..499) preferences.remove(key)
            }
        }
        storePreferences(preferences)
    }

    internal fun preferences(): Map<String, Preference> = backend.meta(PREFERENCES)
        ?.let { runCatching { EstrichOneApi.json.decodeFromString(MapSerializer(String.serializer(), Preference.serializer()), it) }.getOrNull() }
        ?: emptyMap()

    private fun storePreferences(preferences: Map<String, Preference>) {
        backend.transaction {
            backend.setMeta(PREFERENCES, if (preferences.isEmpty()) null else EstrichOneApi.json.encodeToString(MapSerializer(String.serializer(), Preference.serializer()), preferences))
        }
    }

    // Termine bearbeiten (Outbox)

    // Einstellung Einladungen

    /** Einladungen und Zusagen eingeschaltet? Zuletzt geladener Stand, ohne Angabe aus (wie auf dem Server). */
    fun invitationsEnabled(): Boolean = backend.meta(INVITATIONS) == "true"

    /** Einstellung vom Server holen (`GET settings`) und zwischenspeichern; ohne Verbindung bleibt der gespeicherte Stand. */
    suspend fun refreshInvitationSetting(): Boolean {
        val api = api ?: return invitationsEnabled()
        val enabled = runCatching { api.calendarInvitationsEnabled() }.getOrElse { e ->
            if (e is kotlinx.coroutines.CancellationException) throw e
            return invitationsEnabled()
        }
        backend.transaction { backend.setMeta(INVITATIONS, if (enabled) "true" else "false") }
        return enabled
    }

    /**
     * Anlegen oder ändern; bei Serien mit `occurrence` bzw. „dieser und alle folgenden“ als eigener Termin mit Bezug zur Serie
     * (neue Kennung). Liefert die ID.
     */
    fun save(draft: CalendarEventDraft): String {
        draft.validate()?.let { throw CalendarDraftException(it) }
        val id = if (draft.scope != CalendarEditScope.Series && draft.seriesId != null) Ids.v7() else draft.id
        store.operation(EntityTypes.CALENDAR_EVENT, id, "calendarEvent.save", draft.payload())
        return id
    }

    /** Löschen; bei Serien nur dieses Vorkommen (`Occurrence`) oder ab hier (`Following`). */
    fun delete(eventId: String, occurrence: String? = null, scope: CalendarEditScope = CalendarEditScope.Series) {
        val payload = if (occurrence != null && scope != CalendarEditScope.Series) json("occurrence" to occurrence, "scope" to scope.raw) else JsonObject(emptyMap())
        store.operation(EntityTypes.CALENDAR_EVENT, eventId, "calendarEvent.delete", payload)
    }

    fun respond(eventId: String, choice: CalendarResponseChoice, comment: String? = null) {
        store.operation(EntityTypes.CALENDAR_EVENT, eventId, "calendarEvent.respond", json("response" to choice.raw, "comment" to comment?.ifBlank { null }))
    }

    /** Termin mit allen Angaben (zum Bearbeiten); offline der zuletzt geladene. */
    suspend fun detail(id: String): CalendarEventDetail? {
        val key = "calendar_event_${id.lowercase()}"
        if (api != null) {
            try {
                val detail = api.calendarEvent(id)
                backend.transaction { backend.setMeta(key, EstrichOneApi.json.encodeToString(CalendarEventDetail.serializer(), detail)) }
                return detail
            } catch (_: ApiException) {
                // Offline: gespeicherter Stand.
            }
        }
        return backend.meta(key)?.let { runCatching { EstrichOneApi.json.decodeFromString(CalendarEventDetail.serializer(), it) }.getOrNull() }
    }

    /**
     * Termin aus einer Benachrichtigung nachschlagen: [CalendarLookup.Found] mit Details, [CalendarLookup.Gone] wenn er gelöscht
     * oder nicht mehr sichtbar ist (404, 403; der gespeicherte Stand wird verworfen), sonst [CalendarLookup.Unavailable] (offline).
     */
    suspend fun lookup(id: String): CalendarLookup {
        val api = api ?: return CalendarLookup.Unavailable
        val key = "calendar_event_${id.lowercase()}"
        return try {
            CalendarLookup.Found(api.calendarEvent(id))
        } catch (e: ApiException) {
            if (e.status == 404 || e.status == 403) {
                backend.transaction { backend.setMeta(key, null) }
                CalendarLookup.Gone
            } else {
                CalendarLookup.Unavailable
            }
        }
    }

    /** Noch nicht übertragene Termine. */
    fun pendingEventIds(): Set<String> =
        backend.outbox().filter { it.entityType == EntityTypes.CALENDAR_EVENT && it.state != OutboxState.Rejected }.map { it.entityId.lowercase() }.toSet()

    /** Ungesendete Änderungen und Einstellungen über den Serverstand legen. */
    fun withLocalChanges(snapshot: CalendarSnapshot): CalendarSnapshot {
        val preferences = preferences()
        val calendars = snapshot.calendars.map { info -> preferences[info.id.lowercase()]?.hidden?.let { info.copy(hidden = it) } ?: info }
        val layers = snapshot.layers.map { layer ->
            val preference = preferences[layer.preferenceKey] ?: return@map layer
            layer.copy(hidden = preference.hidden ?: layer.hidden, filter = preference.filter ?: layer.filter)
        }
        val categories = snapshot.categories.map { category -> preferences[category.preferenceKey]?.hidden?.let { category.copy(hidden = it) } ?: category }
        val categoryById = categories.associateBy { it.id.lowercase() }
        val events = snapshot.events.toMutableList()
        val byId = calendars.associateBy { it.id.lowercase() }
        val operations = backend.outbox().filter { it.entityType == EntityTypes.CALENDAR_EVENT && it.state != OutboxState.Rejected }
        for (operation in operations) {
            val id = operation.entityId.lowercase()
            val payload = operation.payload
            when (operation.type) {
                "calendarEvent.save" -> {
                    events.removeAll { it.eventId.lowercase() == id }
                    val series = payload.str("seriesId")?.lowercase()
                    val occurrenceDate = payload.str("occurrenceDate")
                    // „Dieser und alle folgenden“: die alte Serie endet davor.
                    val following = payload.str("scope") == CalendarEditScope.Following.raw
                    if (series != null && occurrenceDate != null) events.removeAll {
                        it.eventId.lowercase() == series && if (following) (it.occurrenceDate ?: "") >= occurrenceDate else it.occurrenceDate == occurrenceDate
                    }
                    val calendarId = payload.str("calendarId") ?: continue
                    val start = payload.str("start") ?: continue
                    val end = payload.str("end") ?: continue
                    val info = byId[calendarId.lowercase()]
                    events += CalendarOccurrence(
                        eventId = id, start = start, end = end, allDay = payload.bool("allDay") ?: false, title = payload.str("title") ?: "Termin",
                        location = payload.str("location"), description = payload.str("description"), color = payload.str("color"), calendarId = calendarId,
                        calendarName = info?.name ?: "Kalender", calendarColor = info?.shownColor ?: "#0A6ED1", canEdit = true,
                        version = payload.long("expectedVersion") ?: 0, bauakteId = payload.str("bauakteId"),
                        reminderMinutes = payload.arr("reminderMinutes")?.mapNotNull { (it as? JsonPrimitive)?.content?.toDoubleOrNull()?.toInt() },
                        categoryId = payload.str("categoryId"), categoryName = payload.str("categoryId")?.let { categoryById[it.lowercase()]?.name },
                        categoryColor = payload.str("categoryId")?.let { categoryById[it.lowercase()]?.color },
                    )
                }
                "calendarEvent.delete" -> {
                    val occurrence = payload.str("occurrence")
                    when (payload.str("scope")) {
                        "occurrence" -> events.removeAll { it.eventId.lowercase() == id && it.occurrenceDate == occurrence }
                        "following" -> events.removeAll { it.eventId.lowercase() == id && (it.occurrenceDate ?: "") >= (occurrence ?: "") }
                        else -> events.removeAll { it.eventId.lowercase() == id }
                    }
                }
                "calendarEvent.respond" -> {
                    val response = payload.str("response")
                    for (index in events.indices) if (events[index].eventId.lowercase() == id) events[index] = events[index].copy(myResponse = response)
                }
            }
        }
        // Ohne Einladungen keine eigene Antwort (auch nicht aus älteren gespeicherten Ständen).
        val invitations = invitationsEnabled()
        val shown = if (invitations) events else events.map { if (it.myResponse == null) it else it.copy(myResponse = null) }
        return snapshot.copy(calendars = calendars, layers = layers, events = shown, categories = categories, invitationsEnabled = invitations)
    }

    private fun storedRanges(): List<Stored> = backend.meta(SNAPSHOTS)
        ?.let { runCatching { EstrichOneApi.json.decodeFromString(ListSerializer(Stored.serializer()), it) }.getOrNull() }
        ?: emptyList()

    private fun save(snapshot: CalendarSnapshot) {
        val stored = storedRanges().filterNot { it.from == snapshot.from && it.to == snapshot.to }.toMutableList()
        stored.add(0, Stored(snapshot.from, snapshot.to, snapshot.calendars, snapshot.layers, snapshot.events, snapshot.overlay, ApiDate.format(snapshot.loadedAt), snapshot.categories))
        // Kalender und Ebenen gelten überall: in allen Zeiträumen der neueste Stand.
        val kept = stored.take(KEPT_RANGES).map { it.copy(calendars = snapshot.calendars, layers = snapshot.layers, categories = snapshot.categories) }
        backend.transaction { backend.setMeta(SNAPSHOTS, EstrichOneApi.json.encodeToString(ListSerializer(Stored.serializer()), kept)) }
    }

    companion object {
        const val SNAPSHOTS = "calendar_snapshots"
        const val PREFERENCES = "calendar_preferences"
        const val INVITATIONS = "calendar_invitations_enabled"
        const val KEPT_RANGES = 12
    }
}

/** Schriftfarbe auf Kalenderfarben: die mit dem höheren Kontrast nach WCAG (dunkel oder weiß). */
object CalendarContrast {
    private fun luminance(hex: String): Double? {
        val text = hex.trim().removePrefix("#")
        val value = text.takeIf { it.length == 6 }?.toIntOrNull(16) ?: return null
        fun channel(shift: Int): Double {
            val c = ((value shr shift) and 0xFF) / 255.0
            return if (c <= 0.03928) c / 12.92 else Math.pow((c + 0.055) / 1.055, 2.4)
        }
        return 0.2126 * channel(16) + 0.7152 * channel(8) + 0.0722 * channel(0)
    }

    fun ratio(first: String, second: String): Double {
        val a = luminance(first) ?: return 1.0
        val b = luminance(second) ?: return 1.0
        return (maxOf(a, b) + 0.05) / (minOf(a, b) + 0.05)
    }

    /** Dunkle Schrift (`#1D1D1F`) statt Weiß, wenn sie auf [hex] besser lesbar ist. */
    fun prefersDarkText(hex: String): Boolean = ratio(hex, "#1D1D1F") > ratio(hex, "#FFFFFF")
}
