package de.estrichone.android.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.automirrored.filled.Notes
import androidx.compose.material.icons.automirrored.filled.Label
import androidx.compose.material.icons.automirrored.filled.ViewList
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.ArrowDropUp
import androidx.compose.material.icons.filled.CalendarViewMonth
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.Construction
import androidx.compose.material.icons.filled.PersonOff
import androidx.compose.material.icons.filled.Link
import androidx.compose.material.icons.filled.Menu
import androidx.compose.material.icons.filled.Palette
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.ViewColumn
import androidx.compose.material.icons.filled.ViewDay
import androidx.compose.material.icons.filled.ViewWeek
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.Surface
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.Density
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import de.estrichone.core.CalendarContrast
import de.estrichone.core.CalendarPhone
import de.estrichone.android.support.Links
import androidx.compose.ui.platform.LocalContext
import androidx.compose.material.icons.filled.Directions
import de.estrichone.core.CalendarViewKind
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.CloudUpload
import androidx.compose.material.icons.filled.Event
import androidx.compose.material.icons.filled.Groups
import androidx.compose.material.icons.filled.LocationOn
import androidx.compose.material.icons.filled.Notifications
import androidx.compose.material.icons.filled.Repeat
import androidx.compose.material.icons.filled.Schedule
import androidx.compose.material.icons.outlined.Delete
import androidx.compose.material.icons.outlined.Edit
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TimeInput
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.material3.rememberTimePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.zIndex
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.estrichone.core.Bauakte
import de.estrichone.core.CalendarAgenda
import de.estrichone.core.CalendarColumns
import de.estrichone.core.CalendarDayLayout
import de.estrichone.core.CalendarGridMath
import de.estrichone.core.CalendarSelection
import de.estrichone.core.CalendarTextFit
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.rememberTextMeasurer
import de.estrichone.core.uniqueEntries
import de.estrichone.core.CalendarDraftException
import de.estrichone.core.CalendarEditScope
import de.estrichone.core.CalendarEntry
import de.estrichone.core.CalendarEventDetail
import de.estrichone.core.CalendarEventDraft
import de.estrichone.core.CalendarOverlayItem
import de.estrichone.core.CalendarReminders
import de.estrichone.core.CalendarResponseChoice
import de.estrichone.core.CalendarSnapshot
import de.estrichone.core.Dates
import de.estrichone.core.DispatchDesk
import de.estrichone.core.FeedbackKind
import de.estrichone.core.LocalTimes
import de.estrichone.core.PlanChange
import de.estrichone.core.PlanOutcome
import de.estrichone.core.PlanningOutbox
import de.estrichone.core.QuickPlan
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit

/** Ansichten des Kalenders. */
enum class CalendarMode(val title: String, val kind: CalendarViewKind) {
    Agenda("Liste", CalendarViewKind.Agenda), Day("Tag", CalendarViewKind.Day), ThreeDays("3 Tage", CalendarViewKind.ThreeDays),
    Week("Woche", CalendarViewKind.Week), Month("Monat", CalendarViewKind.Month);

    companion object {
        /** Zuletzt gewählte Ansicht, sonst die Liste; am Telefon nie die Woche (`CalendarViewKind` im Kern). */
        fun restore(stored: String?, tablet: Boolean): CalendarMode = of(CalendarViewKind.restore(stored, tablet))

        fun of(kind: CalendarViewKind): CalendarMode = entries.first { it.kind == kind }

        /** Ansichten im Menü: am Telefon ohne Woche. */
        fun available(tablet: Boolean): List<CalendarMode> = CalendarViewKind.available(tablet).map { of(it) }
    }
}

internal sealed interface CalendarSheet {
    data object Filter : CalendarSheet
    data object Search : CalendarSheet
    /** Kalender abonnieren (iCal): Abo-Adresse erzeugen, teilen, neu erzeugen, widerrufen. */
    data object Feeds : CalendarSheet
    data class Detail(val entry: CalendarEntry) : CalendarSheet
    data class DayList(val day: LocalDate) : CalendarSheet
    data class Editor(val draft: CalendarEventDraft, val editing: Boolean) : CalendarSheet
    /** „Einsatz (Baustelle)“: zuerst die Baustelle wählen, dann Mitarbeiter, Tätigkeit und Tag. */
    data class PickSite(val start: LocalDateTime) : CalendarSheet
    data class PlanStaff(val bauakte: Bauakte, val start: LocalDateTime) : CalendarSheet
    data class Move(val item: CalendarOverlayItem) : CalendarSheet
}

/** Zwölf Kalenderfarben wie im Web und auf dem iPhone (alle mit heller oder dunkler Schrift nach WCAG AA lesbar). */
internal val CalendarPalette = listOf(
    "#AA0808" to "Rot", "#E57373" to "Koralle", "#E76500" to "Orange", "#F2C230" to "Gelb", "#8D6E00" to "Ocker", "#188918" to "Grün",
    "#00838F" to "Petrol", "#0064D9" to "Blau", "#1B3B6F" to "Dunkelblau", "#7800A4" to "Violett", "#C0399F" to "Magenta", "#5D6D7E" to "Graphit",
)

/** Frage bei Serienterminen: was ändern bzw. löschen. */
internal data class SeriesQuestion(val entry: CalendarEntry, val delete: Boolean)


/** Hilfen für Raster und Vorbelegung. */
object CalendarGrid {
    /** Nächste halbe Stunde am gewählten Tag (heute ab jetzt, sonst 9:00). */
    fun nextSlot(day: LocalDate, now: LocalDateTime = LocalDateTime.of(LocalDate.now(Dates.zone), Live.clock())): LocalDateTime {
        if (day != now.toLocalDate()) return day.atTime(9, 0)
        val minutes = now.hour * 60 + now.minute
        val next = ((minutes / 30) + 1) * 30
        return if (next >= 23 * 60) day.atTime(23, 0) else day.atStartOfDay().plusMinutes(next.toLong())
    }

    /** Ganzer Monat in sechs Wochen ab Montag. */
    fun monthDays(anchor: LocalDate): List<LocalDate> {
        val (from, _) = CalendarDayLayout.window(anchor)
        return (0L until 42L).map { from.plusDays(it) }
    }
}

@Composable
internal fun CalendarEntry.tint(): Color = parseColor(color) ?: MaterialTheme.colorScheme.primary

// Übersicht

/** Ruhige Fläche in der Kalenderfarbe, hell und dunkel wie auf iOS (`CalendarTone.soft`). */
@Composable
internal fun CalendarEntry.softTint(): Color =
    if (tones.card.luminance() < 0.5f) mixed(tint(), Color(0xFF16213A), 0.66f) else mixed(tint(), Color.White, 0.82f)

/** Kräftige Schrift in der Kalenderfarbe auf der ruhigen Fläche (`CalendarTone.ink`). */
@Composable
internal fun CalendarEntry.textOnTint(): Color =
    if (tones.card.luminance() < 0.5f) mixed(tint(), Color.White, 0.72f) else mixed(tint(), Color(0xFF06173A), 0.62f)

private fun mixed(base: Color, other: Color, share: Float) = Color(
    red = base.red + (other.red - base.red) * share,
    green = base.green + (other.green - base.green) * share,
    blue = base.blue + (other.blue - base.blue) * share,
)

/** Linie mit Punkt für die aktuelle Uhrzeit. */
@Composable
internal fun CalendarNowLine() {
    Box(Modifier.fillMaxWidth().height(10.dp).clearAndSetSemantics { contentDescription = "Jetzt" }, contentAlignment = Alignment.CenterStart) {
        Box(Modifier.fillMaxWidth().height(2.dp).background(tones.danger))
        Box(Modifier.offset(x = (-4).dp).size(10.dp).clip(CircleShape).background(tones.danger))
    }
}

/**
 * Karten eines Tages (Terminplan und Tagesliste unter dem Monat), wie `CalendarScheduleCards` auf iOS: je Termin eine Karte
 * in ruhiger Kalenderfarbe. Heute steht die Linie für die aktuelle Uhrzeit zwischen den Karten; ohne Termine ein ruhiger Hinweis.
 */
@Composable
internal fun CalendarScheduleCards(day: LocalDate, entries: List<CalendarEntry>, today: LocalDate, privateCalendars: Set<String>,
                                   emptyText: String = "Keine Termine", onOpen: (CalendarEntry) -> Unit) {
    // Doppelte Kennungen würden die Liste durcheinanderbringen.
    val list = entries.uniqueEntries()
    val now = day.atTime(Live.clock())
    val nowIndex = if (day == today) list.indexOfFirst { !it.inHeader && it.start.isAfter(now) }.let { if (it < 0) list.size else it } else -1
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        if (list.isEmpty()) {
            Text(emptyText, style = MaterialTheme.typography.bodyMedium, color = tones.textTertiary,
                modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(tones.card).padding(horizontal = Space.m, vertical = 12.dp))
        }
        list.forEachIndexed { index, entry ->
            if (index == nowIndex) CalendarNowLine()
            CalendarScheduleCard(entry, day, isPrivate = entry.occurrence?.calendarId?.lowercase() in privateCalendars) { onOpen(entry) }
        }
        if (nowIndex == list.size && list.isNotEmpty()) CalendarNowLine()
    }
}

/**
 * Karte eines Termins im Terminplan: volle Kalenderfarbe, Titel (bis zwei Zeilen), darunter Zeit und Ort. Offene
 * Einladungen und abgesagte Termine als Umriss in Kalenderfarbe (abgesagt durchgestrichen), noch nicht übertragene blasser
 * mit Hinweis. Einsätze und Abwesenheiten mit Symbol.
 */
@Composable
internal fun CalendarScheduleCard(entry: CalendarEntry, day: LocalDate, isPrivate: Boolean = false, onClick: () -> Unit) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    val declined = entry.occurrence?.myResponse == "declined"
    val outlined = invited || declined
    val primary = if (outlined) (if (declined) tones.textTertiary else MaterialTheme.colorScheme.onSurface) else entry.textOnTint()
    val secondary = if (outlined) tones.textSecondary else entry.textOnTint().copy(alpha = 0.88f)
    val large = LocalDensity.current.fontScale >= 1.5f
    val shape = RoundedCornerShape(10.dp)
    val (first, second) = CalendarPhone.timeColumn(entry, day)
    val detail = (second?.let { "$first bis $it" } ?: first).replaceFirstChar { it.uppercase() } +
        (entry.subtitle?.takeIf { it.isNotBlank() }?.let { ", $it" } ?: "")
    Row(Modifier.fillMaxWidth().heightIn(min = 44.dp).clip(shape)
        .background(if (outlined) tones.card else entry.softTint().copy(alpha = if (entry.pending) 0.7f else 1f))
        .then(if (outlined) Modifier.border(1.5.dp, tint, shape) else Modifier)
        .clickable(onClick = onClick).padding(horizontal = 12.dp, vertical = 9.dp)
        .semantics(mergeDescendants = true) {}.testTag("calendarAgendaRow"), verticalAlignment = Alignment.Top) {
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (entry.isOverlay) {
                    Icon(if (entry.overlay?.layer == "planning") Icons.Filled.Construction else Icons.Filled.PersonOff,
                        if (entry.overlay?.layer == "planning") "Einsatz" else "Abwesenheit", tint = primary, modifier = Modifier.size(14.dp))
                    Spacer(Modifier.width(5.dp))
                }
                Text(CalendarSelection.title(entry), style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold, color = primary,
                    maxLines = if (large) 4 else 2, overflow = TextOverflow.Ellipsis, textDecoration = if (declined) TextDecoration.LineThrough else null)
            }
            Text(detail, style = MaterialTheme.typography.bodySmall, color = secondary, maxLines = if (large) 3 else 1, overflow = TextOverflow.Ellipsis)
            if (invited) Text("Einladung offen", style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, color = tones.warning)
            else if (declined) Text("Abgesagt", style = MaterialTheme.typography.labelMedium, color = tones.textTertiary)
            if (entry.pending) Text("wird übertragen", style = MaterialTheme.typography.labelMedium, color = secondary)
        }
        if (isPrivate) {
            Spacer(Modifier.width(Space.xs))
            Icon(Icons.Filled.Lock, "Privat", tint = secondary, modifier = Modifier.size(14.dp))
        }
    }
}

@Composable
internal fun CalendarDayBadge(day: LocalDate, today: LocalDate, modifier: Modifier = Modifier, narrow: Boolean = false) {
    val isToday = day == today
    Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = modifier) {
        Text((if (narrow) Dates.weekdayShort(day).take(1) else Dates.weekdayShort(day).removeSuffix(".")).uppercase(), style = MaterialTheme.typography.labelSmall,
            color = if (isToday) MaterialTheme.colorScheme.primary else tones.textSecondary, maxLines = 1)
        Box(Modifier.size(36.dp).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent), contentAlignment = Alignment.Center) {
            Text(day.dayOfMonth.toString(), color = if (isToday) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface,
                style = MaterialTheme.typography.titleLarge, maxLines = 1)
        }
    }
}

/** Zeile in Tagesliste und Suche: Farbbalken, Titel, Zeit, Ort. */
@Composable
internal fun CalendarEntryRow(entry: CalendarEntry, day: LocalDate, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    Row(modifier.fillMaxWidth().padding(vertical = 3.dp).clip(RoundedCornerShape(10.dp))
        .background(if (entry.isOverlay || invited) tones.card else entry.softTint())
        .then(if (entry.isOverlay || invited) Modifier.border(1.dp, tint.copy(alpha = 0.6f), RoundedCornerShape(10.dp)) else Modifier)
        .clickable(onClick = onClick).padding(horizontal = Space.m, vertical = Space.s), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.width(4.dp).height(36.dp).clip(RoundedCornerShape(2.dp)).background(tint))
        Spacer(Modifier.width(Space.m))
        Column(Modifier.weight(1f)) {
            Text(entry.title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Medium, maxLines = 2, overflow = TextOverflow.Ellipsis)
            val details = listOfNotNull(entry.timeText(day), entry.subtitle, entry.overlay?.let { if (it.layer == "planning") "Baustellenplanung" else "Abwesenheit" },
                if (invited) "Einladung" else null, if (entry.pending) "wird übertragen" else null)
            Secondary(details.joinToString(", "), maxLines = 2)
        }
        if (entry.occurrence?.isRecurring == true) Icon(Icons.Filled.Repeat, "Serie", tint = tones.textTertiary, modifier = Modifier.size(16.dp))
    }
}

// Tag, 3 Tage, Woche

/** Misst Text in dp für `CalendarTextFit`, in derselben Schrift wie in den Kacheln. */
@Composable
internal fun rememberCalendarMeasure(fontSize: TextUnit, weight: FontWeight = FontWeight.SemiBold): (String) -> Float {
    val measurer = rememberTextMeasurer(cacheSize = 64)
    val density = LocalDensity.current
    // Wie `Text`: aktuelle Textvorgabe (Schriftart, Laufweite) mit Größe und Stärke der Kachel.
    val base = LocalTextStyle.current
    return remember(measurer, density, fontSize, weight, base) {
        val style = base.merge(TextStyle(fontSize = fontSize, fontWeight = weight))
        val measure: (String) -> Float = { text ->
            measurer.measure(text, style, maxLines = 1, softWrap = false, density = density).size.width / density.density
        }
        measure
    }
}

/** Zeilen aus ganzen Wörtern (Ergebnis von `CalendarTextFit`), jede einzeilig; nie mitten im Wort getrennt. */
@Composable
internal fun CalendarFittedLines(lines: List<String>, fontSize: TextUnit, color: Color, decoration: TextDecoration? = null,
                                 weight: FontWeight = FontWeight.SemiBold) {
    Column {
        lines.forEach { line ->
            Text(line, color = color, fontSize = fontSize, lineHeight = fontSize * 1.24f, fontWeight = weight, maxLines = 1, softWrap = false,
                overflow = TextOverflow.Clip, textDecoration = decoration)
        }
    }
}

/**
 * Termin im Raster (wie `CalendarEventBlock` auf iOS): volle Kalenderfarbe, Titel fett oben links in Kontrastschrift, ganze
 * Wörter in Zeilen (`CalendarTextFit.title`, Schrift bis 85 %, sonst Kurztitel); jede Kachel trägt Text, nie nur Farbe.
 * Darunter, wenn Platz ist, „9:00 bis 10:30“ (nicht in der Woche am Telefon) und der Ort. Offene Einladungen und Absagen
 * als Umriss. Der vollständige Text steht im Detail und für TalkBack.
 */
@Composable
internal fun CalendarBlock(entry: CalendarEntry, day: LocalDate, modifier: Modifier, compact: Boolean = false,
                           showsTime: Boolean = true, onClick: () -> Unit) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    val declined = entry.occurrence?.myResponse == "declined"
    val outlined = invited || declined
    val shape = RoundedCornerShape(if (compact) 4.dp else 6.dp)
    val color = if (outlined) tint else entry.textOnTint()
    val decoration = if (declined) TextDecoration.LineThrough else null
    val density = LocalDensity.current
    BoxWithConstraints(modifier.clip(shape)
        .background(if (outlined) tones.card else entry.softTint().copy(alpha = if (entry.pending) 0.7f else 1f))
        .then(if (outlined) Modifier.border(BorderStroke(1.5.dp, tint), shape) else Modifier)
        .clickable(onClick = onClick)
        .clearAndSetSemantics { contentDescription = listOfNotNull(CalendarSelection.title(entry), entry.timeText(day), entry.subtitle).joinToString(", ") }) {
        if (maxWidth.value < CalendarColumns.TEXT_MINIMUM_WIDTH - 2f) {
            CalendarNarrowText(entry, maxWidth.value, maxHeight.value, color, decoration)
        } else {
            // Kurze Termine: Schrift so weit kleiner, dass eine Zeile in die Mindesthöhe passt (nie nur Farbe).
            val base = if (compact) 11.sp else 12.sp
            val fitting = with(density) { ((maxHeight - 2.dp) / 1.24f).toSp() }
            val size = if (fitting.value < base.value) maxOf(9f, fitting.value).sp else base
            val measure = rememberCalendarMeasure(size)
            val timeMeasure = rememberCalendarMeasure(size * 0.92f, FontWeight.Normal)
            val line = with(density) { (size * 1.24f).toDp() }
            val width = maxWidth.value
            val horizontal = if (width < 50f) 3f else 5f
            val vertical = minOf(if (compact) 2f else 3f, maxOf(0f, (maxHeight.value - line.value) / 2f))
            val rows = ((maxHeight.value - 2 * vertical) / line.value).toInt().coerceAtLeast(1)
            val available = maxOf(1f, width - 2 * horizontal - 1f)
            val start = CalendarPhone.clock(entry.start)
            val title = if (compact) CalendarSelection.shortTitle(entry) else CalendarSelection.title(entry)
            val short = CalendarSelection.shortTitle(entry)
            // Kurz (eine Zeile): Titel, im breiten Raster mit Beginn dahinter.
            val inlineTime = rows < 2 && showsTime && !compact && width >= 110f
            val timeRows = if (showsTime && rows >= 2 && width >= 44f) 1 else 0
            val subtitleRows = if (!compact && !entry.subtitle.isNullOrBlank() && rows >= timeRows + 3) 1 else 0
            val titleRows = maxOf(1, rows - timeRows - subtitleRows)
            val fit = remember(title, short, available, titleRows, inlineTime, measure) {
                CalendarTextFit.title(title, short, maxOf(1f, available - (if (inlineTime) measure(" $start") + 4f else 0f)), titleRows, measure)
            }
            if (fit is CalendarTextFit.Result.Lines) {
                Column(Modifier.padding(horizontal = horizontal.dp, vertical = vertical.dp)) {
                    if (inlineTime) {
                        Row(verticalAlignment = Alignment.Bottom) {
                            CalendarFittedLines(fit.lines, size * fit.scale, color, decoration)
                            Spacer(Modifier.width(4.dp))
                            Text(start, color = color.copy(alpha = 0.9f), fontSize = size * 0.92f, lineHeight = size * 1.24f, maxLines = 1, softWrap = false)
                        }
                    } else {
                        CalendarFittedLines(fit.lines, size * fit.scale, color, decoration)
                    }
                    if (timeRows > 0) {
                        val full = entry.timeText(day)
                        val label = when {
                            timeMeasure(full) <= available -> full
                            timeMeasure(start) <= available -> start
                            else -> null
                        }
                        label?.let {
                            Text(it, color = color.copy(alpha = 0.9f), fontSize = size * 0.92f, lineHeight = size * 1.24f, maxLines = 1, softWrap = false,
                                overflow = TextOverflow.Clip)
                        }
                    }
                    if (subtitleRows > 0) {
                        val subtitle = CalendarTextFit.fit(entry.subtitle.orEmpty(), available, 1, timeMeasure, shorten = false)
                        if (subtitle is CalendarTextFit.Result.Lines) {
                            Text(subtitle.lines.joinToString(" "), color = color.copy(alpha = 0.9f), fontSize = size * 0.92f * subtitle.scale,
                                lineHeight = size * 1.24f, maxLines = 1, softWrap = false, overflow = TextOverflow.Clip)
                        }
                    }
                }
            }
        }
    }
}

/**
 * Schmale Kachel (Woche am Telefon, zwei oder mehr Termine nebeneinander, wie `narrowContent` auf iOS): Titel in
 * Wortstücken über mehrere Zeilen, kleine Schrift (große Systemschrift bis 10 dp), mindestens zwei Buchstaben je Zeile
 * (`CalendarTextFit.narrowTitle`).
 */
@Composable
private fun CalendarNarrowText(entry: CalendarEntry, width: Float, height: Float, color: Color, decoration: TextDecoration?) {
    val density = LocalDensity.current
    val size = (minOf(10f, 9f * density.fontScale) / density.fontScale).sp
    val measure = rememberCalendarMeasure(size)
    val line = with(density) { (size * 1.24f).toDp() }.value
    val horizontal = 1.5f
    val vertical = minOf(2f, maxOf(0f, (height - line) / 2f))
    val rows = ((height - 2 * vertical) / line).toInt().coerceAtLeast(1)
    val available = width - 2 * horizontal - 1f
    val full = CalendarSelection.title(entry)
    val short = CalendarSelection.shortTitle(entry)
    val fit = remember(full, short, available, rows, measure) { CalendarTextFit.narrowTitle(full, short, available, rows, measure) }
    if (fit is CalendarTextFit.Result.Lines) {
        Column(Modifier.padding(horizontal = horizontal.dp, vertical = vertical.dp)) {
            CalendarFittedLines(fit.lines, size * fit.scale, color, decoration)
        }
    }
}

/**
 * Sammelkachel im Raster (wie `CalendarMoreTile` auf iOS): steht für gleichzeitige Termine, die nicht mehr in
 * Mindestbreite nebeneinander passen. Trägt immer Text („+3 Termine“ bzw. „+3“); Antippen öffnet die Liste des Tages.
 */
@Composable
internal fun CalendarMoreTile(count: Int, compact: Boolean, modifier: Modifier, onClick: () -> Unit) {
    val shape = RoundedCornerShape(if (compact) 4.dp else 6.dp)
    val density = LocalDensity.current
    BoxWithConstraints(modifier.clip(shape).background(tones.fillStrong).border(1.dp, tones.separator, shape).clickable(onClick = onClick)
        .clearAndSetSemantics { contentDescription = if (count == 1) "1 weiterer Termin" else "$count weitere Termine" }
        .testTag("calendarMoreTile")) {
        // Schmal (Woche am Telefon): „+“ über der Zahl, mittig.
        val narrow = maxWidth.value < 30f
        val base = if (compact) 11.sp else 12.sp
        val fitting = with(density) { ((maxHeight - 2.dp) / 1.24f).toSp() }
        val size = if (narrow) (minOf(10f, 9f * density.fontScale) / density.fontScale).sp
            else if (fitting.value < base.value) maxOf(9f, fitting.value).sp else base
        val measure = rememberCalendarMeasure(size)
        val line = with(density) { (size * 1.24f).toDp() }
        val horizontal = if (narrow) 0.5f else 4f
        val rows = ((maxHeight.value - 2f) / line.value).toInt().coerceAtLeast(1)
        val lines = CalendarColumns.moreLines(count, maxWidth.value - 2 * horizontal - 1f, rows, measure)
        Column(Modifier.fillMaxWidth().padding(horizontal = horizontal.dp, vertical = minOf(3.dp, maxOf(0.dp, (maxHeight - line) / 2))),
            horizontalAlignment = if (narrow) Alignment.CenterHorizontally else Alignment.Start) {
            lines.forEach { text ->
                Text(text, color = MaterialTheme.colorScheme.onSurface, fontSize = size, lineHeight = size * 1.24f, fontWeight = FontWeight.SemiBold,
                    maxLines = 1, softWrap = false, overflow = TextOverflow.Clip)
            }
        }
    }
}

/** Große Systemschrift: Raster und Monat bleiben lesbar (höchstens 130 %); voller Text im Detail und für TalkBack. */
@Composable
internal fun LimitedFontScale(content: @Composable () -> Unit) {
    val density = LocalDensity.current
    CompositionLocalProvider(LocalDensity provides Density(density.density, density.fontScale.coerceAtMost(1.3f)), content = content)
}

/**
 * Einzeilige Terminzeile bzw. Balken (Monat, ganztägige Leiste): volle Kalenderfarbe, Titel aus ganzen Wörtern
 * (`CalendarTextFit.title`), sonst Kurztitel ohne Bauakten-Nummer; immer mit Text, nie nur Farbe. Offene Einladungen als Umriss.
 * Ohne [onClick] (Monat am Telefon) wählt die Zelle darunter den Tag.
 */
@Composable
internal fun CalendarChip(entry: CalendarEntry, modifier: Modifier = Modifier, compact: Boolean = false, onClick: (() -> Unit)? = null) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    val shape = RoundedCornerShape(4.dp)
    val size = if (compact) 10.sp else 11.sp
    val measure = rememberCalendarMeasure(size)
    val description = if (entry.overlay?.layer == "planning") "Einsatz, ${entry.title}" else entry.title
    BoxWithConstraints(modifier.clip(shape).background(if (invited) tones.card else entry.softTint())
        .then(if (invited) Modifier.border(1.dp, tint, shape) else Modifier)
        .then(if (onClick != null) Modifier.clickable(onClick = onClick).clearAndSetSemantics { contentDescription = description }
        else Modifier.clearAndSetSemantics {})
        .padding(horizontal = if (compact) 3.dp else 4.dp), contentAlignment = Alignment.CenterStart) {
        val icon = entry.isOverlay && !compact && maxWidth > 60.dp
        val available = maxWidth.value - (if (icon) 12f else 0f)
        val full = CalendarSelection.title(entry)
        val short = CalendarSelection.shortTitle(entry)
        val fit = remember(full, short, available, measure) { CalendarTextFit.title(full, short, maxOf(1f, available), 1, measure) }
        Row(verticalAlignment = Alignment.CenterVertically) {
            if (icon) {
                Icon(if (entry.overlay?.layer == "planning") Icons.Filled.Construction else Icons.Filled.PersonOff, null,
                    tint = if (invited) tint else entry.textOnTint(), modifier = Modifier.size(10.dp))
                Spacer(Modifier.width(2.dp))
            }
            if (fit is CalendarTextFit.Result.Lines) {
                Text(fit.lines.first(), color = if (invited) tint else entry.textOnTint(), fontSize = size * fit.scale, lineHeight = 14.sp,
                    fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false, overflow = TextOverflow.Clip)
            }
        }
    }
}

// Blätter

@Composable
internal fun CalendarFilterSheet(snapshot: CalendarSnapshot, mode: CalendarMode, onMode: (CalendarMode) -> Unit, onHidden: (String, Boolean) -> Unit,
                                onFilter: (String) -> Unit, onFeeds: () -> Unit, showModes: Boolean = true) {
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp)) {
        if (showModes) Text("Ansichten und Kalender", style = MaterialTheme.typography.titleLarge)
        // Ansichten (in der Seitenleiste des Tablets stehen sie im Menü der Kopfzeile).
        if (showModes) Column(Modifier.padding(vertical = Space.s)) {
            CalendarMode.available(isTabletLayout()).forEach { option ->
                val selected = option == mode
                Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(24.dp))
                    .background(if (selected) MaterialTheme.colorScheme.primaryContainer else Color.Transparent)
                    .clickable { onMode(option) }.padding(horizontal = Space.m, vertical = Space.m)
                    .semantics { this.selected = selected }, verticalAlignment = Alignment.CenterVertically) {
                    Icon(when (option) {
                        CalendarMode.Agenda -> Icons.AutoMirrored.Filled.ViewList
                        CalendarMode.Day -> Icons.Filled.ViewDay
                        CalendarMode.ThreeDays -> Icons.Filled.ViewColumn
                        CalendarMode.Week -> Icons.Filled.ViewWeek
                        CalendarMode.Month -> Icons.Filled.CalendarViewMonth
                    }, null, tint = if (selected) MaterialTheme.colorScheme.onPrimaryContainer else tones.textSecondary)
                    Spacer(Modifier.width(Space.l))
                    Text(option.title, style = MaterialTheme.typography.bodyLarge,
                        fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Normal,
                        color = if (selected) MaterialTheme.colorScheme.onPrimaryContainer else MaterialTheme.colorScheme.onSurface)
                }
            }
        }
        if (showModes) HorizontalDivider(color = tones.separator)
        GroupLabel("Kalender", Modifier.padding(start = 0.dp))
        snapshot.calendars.sortedWith(compareBy({ if (it.kind == "personal") 0 else 1 }, { it.sortOrder })).forEach { info ->
            val tint = parseColor(info.shownColor) ?: MaterialTheme.colorScheme.primary
            Row(Modifier.fillMaxWidth().clickable { onHidden(info.id.lowercase(), !info.hidden) }, verticalAlignment = Alignment.CenterVertically) {
                Checkbox(checked = !info.hidden, onCheckedChange = { onHidden(info.id.lowercase(), !it) },
                    colors = CheckboxDefaults.colors(checkedColor = tint, uncheckedColor = tint))
                Column(Modifier.weight(1f)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(info.name, style = MaterialTheme.typography.bodyLarge)
                        if (info.isPrivate) {
                            Spacer(Modifier.width(Space.xs))
                            Icon(Icons.Filled.Lock, "Privat, nur für Sie sichtbar", Modifier.size(14.dp), tint = tones.textSecondary)
                        }
                    }
                    Secondary(info.kindText + if (!info.canEdit) ", nur lesen" else "")
                }
            }
        }
        val categories = snapshot.categories.filter { it.isActive }
        if (categories.isNotEmpty()) GroupLabel("Kategorien", Modifier.padding(start = 0.dp))
        categories.forEach { category ->
            val tint = parseColor(category.color) ?: MaterialTheme.colorScheme.primary
            Row(Modifier.fillMaxWidth().clickable { onHidden(category.preferenceKey, !category.hidden) }, verticalAlignment = Alignment.CenterVertically) {
                Checkbox(checked = !category.hidden, onCheckedChange = { onHidden(category.preferenceKey, !it) },
                    colors = CheckboxDefaults.colors(checkedColor = tint, uncheckedColor = tint))
                Text(category.name, Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
            }
        }
        if (categories.isNotEmpty()) Secondary("Termine ohne Kategorie bleiben immer sichtbar. Kategorien pflegen Sie in der Weboberfläche.")
        if (snapshot.layers.any { it.available }) GroupLabel("Ebenen", Modifier.padding(start = 0.dp))
        snapshot.layers.filter { it.available }.forEach { layer ->
            val tint = parseColor(layer.color) ?: tones.warning
            Row(Modifier.fillMaxWidth().clickable { onHidden(layer.preferenceKey, !layer.hidden) }, verticalAlignment = Alignment.CenterVertically) {
                Checkbox(checked = !layer.hidden, onCheckedChange = { onHidden(layer.preferenceKey, !it) },
                    colors = CheckboxDefaults.colors(checkedColor = tint, uncheckedColor = tint))
                Column(Modifier.weight(1f)) {
                    Text(layer.name, style = MaterialTheme.typography.bodyLarge)
                    Secondary(if (layer.key == "planning") "Einsätze aus der Planung, nur lesen" else "Urlaub und Krankheit, nur lesen")
                }
            }
            if (layer.key == "planning" && !layer.hidden && layer.canSeeAll) {
                val filter = layer.filter ?: "mine"
                Row(Modifier.padding(start = 40.dp), verticalAlignment = Alignment.CenterVertically) {
                    RadioButton(selected = filter == "mine", onClick = { onFilter("mine") })
                    Text("Meine Einsätze", Modifier.clickable { onFilter("mine") })
                    Spacer(Modifier.width(Space.l))
                    RadioButton(selected = filter == "all", onClick = { onFilter("all") })
                    Text("Alle Einsätze", Modifier.clickable { onFilter("all") })
                }
            }
        }
        HorizontalDivider(Modifier.padding(top = Space.s), color = tones.separator)
        GroupLabel("In anderen Kalender-Apps", Modifier.padding(start = 0.dp))
        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(24.dp)).clickable(onClick = onFeeds).padding(vertical = Space.m).testTag("calendarFeedsLink"),
            verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.Link, null, tint = tones.textSecondary)
            Spacer(Modifier.width(Space.l))
            Column(Modifier.weight(1f)) {
                Text("Kalender abonnieren", style = MaterialTheme.typography.bodyLarge)
                Secondary("Abo-Adresse (iCal) für Apple Kalender, Outlook oder den Kalender auf dem Handy, nur lesend")
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun CalendarDetailSheet(
    entry: CalendarEntry, onBauakte: (String) -> Unit, onRespond: (CalendarResponseChoice) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit,
    onMove: ((CalendarOverlayItem) -> Unit)? = null, onStaffing: ((String) -> Unit)? = null,
    /** Wiederholung als Satz („Werktags (Mo bis Fr)“), steht unter der Zeit; ohne Angabe bei Serien „Serientermin“. */
    repeatText: String? = null,
) {
    val tint = entry.tint()
    val occurrence = entry.occurrence
    val item = entry.overlay
    val context = LocalContext.current
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp),
        verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(14.dp).clip(RoundedCornerShape(4.dp)).background(tint))
            Spacer(Modifier.width(Space.m))
            Text(entry.title, style = MaterialTheme.typography.titleLarge, modifier = Modifier.weight(1f))
        }
        val day = entry.start.toLocalDate()
        DetailLine(Icons.Filled.Schedule, "${Dates.long(day)}, ${entry.timeText(if (entry.isBanner) null else day)}" +
            if (entry.isBanner && !entry.allDay) " (${Dates.dayMonth(day)} bis ${Dates.dayMonth(entry.end.toLocalDate())})" else "")
        // Wiederholung direkt unter der Zeit (wie im Web).
        if (occurrence?.isRecurring == true) {
            Box(Modifier.testTag("calendarRepeatText")) { DetailLine(Icons.Filled.Repeat, repeatText ?: "Serientermin") }
        }
        // Ort gleich unter der Zeit: das Wichtigste für unterwegs.
        occurrence?.location?.takeIf { it.isNotBlank() }?.let { location ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.weight(1f)) { DetailLine(Icons.Filled.LocationOn, location) }
                TextButton(onClick = { Links.route(context, location) }, modifier = Modifier.testTag("calendarRouteButton")) {
                    Icon(Icons.Filled.Directions, null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)); Text("Route")
                }
            }
        }
        occurrence?.let { DetailLine(Icons.Filled.Event, it.calendarName) }
        occurrence?.categoryName?.let { DetailLine(Icons.AutoMirrored.Filled.Label, "Kategorie: $it") }
        occurrence?.reminderMinutes?.takeIf { it.isNotEmpty() }?.let { list ->
            DetailLine(Icons.Filled.Notifications, list.sorted().joinToString(", ") { CalendarReminders.text(it) })
        }
        occurrence?.description?.let { Secondary(it) }
        if (occurrence?.showAs == "Free") Secondary("Anzeigen als: Frei")
        if (occurrence?.visibility == "Private") Secondary(if (occurrence.masked) "Privater Termin" else "Privat, andere sehen nur „Beschäftigt“")
        occurrence?.takeIf { it.attachmentCount > 0 && !entry.pending }?.let { CalendarAttachmentList(it.eventId) }
        if (item != null) {
            DetailLine(Icons.Filled.Event, when {
                item.layer != "planning" -> "Abwesenheit (nur lesen)"
                item.kind == "internal" -> "Interner Bereich (keine Baustelle)"
                onMove != null -> "Einsatz der Baustellenplanung"
                else -> "Baustellenplanung (nur lesen)"
            })
            item.subtitle?.let { Secondary(it) }
            item.address?.let { address ->
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.weight(1f)) { DetailLine(Icons.Filled.LocationOn, address) }
                    TextButton(onClick = { Links.route(context, address) }) {
                        Icon(Icons.Filled.Directions, null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)); Text("Route")
                    }
                }
            }
            val people = item.people.map { it.name }.filter { it.isNotBlank() }
            if (item.crewName != null || people.isNotEmpty()) DetailLine(Icons.Filled.Groups, listOfNotNull(item.crewName, people.joinToString(", ").ifBlank { null }).joinToString(": "))
            if (item.resources.isNotEmpty()) Secondary("Ressourcen: ${item.resources.joinToString(", ")}")
        }
        val people = occurrence?.participants.orEmpty().map { it.name }.filter { it.isNotBlank() }
        if (people.isNotEmpty()) DetailLine(Icons.Filled.Groups, people.joinToString(", "))
        if ((occurrence?.externalAttendeeCount ?: 0) > 0) Secondary("${occurrence?.externalAttendeeCount} externe Teilnehmer")
        if (entry.pending) Secondary("Wird übertragen, sobald eine Verbindung besteht.")

        if (occurrence?.myResponse != null) {
            Text("Ihre Antwort: ${CalendarResponseChoice.text(occurrence.myResponse)}", style = MaterialTheme.typography.titleSmall, modifier = Modifier.padding(top = Space.s))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                CalendarResponseChoice.entries.forEach { choice ->
                    FilterChip(selected = occurrence.myResponse == choice.raw, onClick = { onRespond(choice) }, label = { Text(choice.title) })
                }
            }
        }
        val bauakte = occurrence?.bauakteId ?: item?.bauakteId
        if (item != null && (onMove != null || onStaffing != null)) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), modifier = Modifier.padding(top = Space.s)) {
                onMove?.let { move -> OutlinedButton(onClick = { move(item) }, modifier = Modifier.testTag("calendarMoveAssignment")) { Text("Verschieben") } }
                onStaffing?.let { open -> OutlinedButton(onClick = { open(item.day) }) { Text("Personen einteilen") } }
            }
        }
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), modifier = Modifier.padding(top = Space.s)) {
            if (bauakte != null) Button(onClick = { onBauakte(bauakte) }) { Text("Bauakte öffnen") }
            if (occurrence?.canEdit == true) {
                OutlinedButton(onClick = onEdit) { Icon(Icons.Outlined.Edit, null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)); Text("Bearbeiten") }
                OutlinedButton(onClick = onDelete) { Icon(Icons.Outlined.Delete, null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)); Text("Löschen") }
            }
        }
    }
}

@Composable
private fun DetailLine(icon: androidx.compose.ui.graphics.vector.ImageVector, text: String) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, tint = tones.textSecondary, modifier = Modifier.size(20.dp))
        Spacer(Modifier.width(Space.m))
        Text(text, style = MaterialTheme.typography.bodyLarge)
    }
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
/**
 * Suche als Vollbild wie im Google Kalender: Zurück und Suchfeld oben, Tastatur sofort offen, Treffer als Terminliste
 * (mit Verbindung über den Server, sonst im gespeicherten Zeitraum).
 */
@Composable
internal fun CalendarSearchDialog(demo: Boolean, onClose: () -> Unit, search: suspend (String) -> List<CalendarEntry>, onOpen: (CalendarEntry) -> Unit) {
    var query by remember { mutableStateOf(if (demo) "Estrich" else "") }
    var results by remember { mutableStateOf<List<CalendarEntry>?>(null) }
    val focus = remember { FocusRequester() }
    LaunchedEffect(Unit) { runCatching { focus.requestFocus() } }
    LaunchedEffect(query) {
        if (query.trim().length < 2) { results = null; return@LaunchedEffect }
        delay(250)
        results = search(query)
    }
    Dialog(onDismissRequest = onClose, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.surface) {
            Column(Modifier.fillMaxSize()) {
                Row(Modifier.fillMaxWidth().padding(horizontal = Space.xs, vertical = Space.xs), verticalAlignment = Alignment.CenterVertically) {
                    IconButton(onClick = onClose) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Zurück") }
                    TextField(query, { query = it }, placeholder = { Text("Suchen") }, singleLine = true, modifier = Modifier.weight(1f).focusRequester(focus),
                        colors = TextFieldDefaults.colors(focusedContainerColor = Color.Transparent, unfocusedContainerColor = Color.Transparent),
                        trailingIcon = { if (query.isNotEmpty()) IconButton(onClick = { query = "" }) { Icon(Icons.Filled.Close, "Suchbegriff löschen") } })
                }
                HorizontalDivider(color = tones.separator)
                val found = results
                LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(horizontal = Space.l, vertical = Space.s)) {
                    if (found != null && found.isEmpty()) item { Secondary("Keine Termine gefunden", modifier = Modifier.padding(Space.m)) }
                    found.orEmpty().uniqueEntries().groupBy { it.start.toLocalDate() }.toSortedMap().forEach { (day, list) ->
                        item(key = "h-$day") {
                            Text(Dates.long(day), style = MaterialTheme.typography.titleSmall, color = tones.textSecondary,
                                modifier = Modifier.padding(top = Space.m, bottom = Space.xs).semantics { heading() })
                        }
                        items(list, key = { "$day-${it.id}" }) { entry -> CalendarEntryRow(entry, day) { onOpen(entry) } }
                    }
                }
            }
        }
    }
}

/**
 * Neuer Termin bzw. Termin bearbeiten wie im Google Kalender: X links, „Speichern“ rechts, großes Titelfeld (sofort
 * fokussiert), Art als Chips, Ganztägig, Beginn und Ende mit Datum links und Uhrzeit rechts, Wiederholung direkt darunter
 * (Vorlagen, Benutzerdefiniert klappt auf), „Weitere Optionen“ (Kalender, Privat), darunter
 * Zeilen mit Symbol für Teilnehmer, Ort, Erinnerungen (Standard 30 Minuten vorher), Farbe und Beschreibung.
 */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
internal fun CalendarEditorSheet(
    initial: CalendarEventDraft, editing: Boolean, snapshot: CalendarSnapshot?, onCancel: () -> Unit, onSave: (CalendarEventDraft) -> Unit,
    onPlanAssignment: ((LocalDateTime) -> Unit)? = null,
) {
    var draft by remember(initial) { mutableStateOf(initial) }
    var choosingCalendar by remember { mutableStateOf(false) }
    var choosingReminder by remember { mutableStateOf(false) }
    var choosingCategory by remember { mutableStateOf(false) }
    var showsMore by remember { mutableStateOf(editing) }
    var pickingDate by remember { mutableStateOf<Boolean?>(null) }
    var pickingTime by remember { mutableStateOf<Boolean?>(null) }
    val calendars = snapshot?.writableCalendars.orEmpty()
    val calendar = calendars.firstOrNull { it.id.equals(draft.calendarId, ignoreCase = true) }
    val singleOfSeries = draft.scope == CalendarEditScope.Occurrence
    val titleFocus = remember { FocusRequester() }
    LaunchedEffect(Unit) { if (!editing) runCatching { titleFocus.requestFocus() } }
    val kinds = listOf("appointment" to "Termin", "siteVisit" to "Baustelle", "vacation" to "Abwesenheit")
    val colors = CalendarPalette
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp),
        verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = onCancel) { Icon(Icons.Filled.Close, "Abbrechen") }
            Spacer(Modifier.weight(1f))
            Button(onClick = { onSave(draft) }) { Text("Speichern") }
        }
        TextField(draft.title, { draft = draft.copy(title = it) }, placeholder = { Text("Titel hinzufügen", style = MaterialTheme.typography.headlineSmall) },
            textStyle = MaterialTheme.typography.headlineSmall, maxLines = 3, modifier = Modifier.fillMaxWidth().focusRequester(titleFocus)
                .semantics { contentDescription = if (editing) "Titel" else "Titel hinzufügen" },
            colors = TextFieldDefaults.colors(focusedContainerColor = Color.Transparent, unfocusedContainerColor = Color.Transparent))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
            kinds.forEach { (value, label) ->
                val selected = draft.kind == value || (value == "appointment" && kinds.none { it.first == draft.kind })
                FilterChip(selected = selected, onClick = { draft = draft.copy(kind = value) }, label = { Text(label) })
            }
            // Echter Einsatz der Baustellenplanung (Baustelle, Mitarbeiter, Tätigkeit) statt eines Termins.
            onPlanAssignment?.let { plan ->
                FilterChip(selected = false, onClick = { plan(if (draft.allDay) draft.start.toLocalDate().atTime(7, 0) else draft.start) },
                    label = { Text("Einsatz (Baustelle)") }, modifier = Modifier.testTag("calendarPlanAssignment"))
            }
        }
        HorizontalDivider(color = tones.separator)
        EditorLine(Icons.Filled.Schedule) {
            Text("Ganztägig", Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
            Switch(draft.allDay, { draft = draft.copy(allDay = it) })
        }
        listOf(true, false).forEach { isStart ->
            val value = if (isStart) draft.start else draft.end
            EditorLine(null) {
                Text(value.toLocalDate().format(editorDay).replaceFirstChar { it.uppercase() }, style = MaterialTheme.typography.bodyLarge,
                    modifier = Modifier.weight(1f).clickable { pickingDate = isStart }.padding(vertical = Space.s)
                        .semantics { contentDescription = (if (isStart) "Beginn, " else "Ende, ") + Dates.long(value.toLocalDate()) })
                if (!draft.allDay) Text(value.toLocalTime().toString(), style = MaterialTheme.typography.bodyLarge,
                    modifier = Modifier.clickable { pickingTime = isStart }.padding(Space.s)
                        .semantics { contentDescription = (if (isStart) "Beginn um " else "Ende um ") + value.toLocalTime() })
            }
        }
        // Wiederholung direkt bei der Zeit (nicht bei einem einzelnen Termin einer Serie).
        if (!singleOfSeries) CalendarRepeatRows(draft, onChange = { draft = it })
        if (draft.scope != CalendarEditScope.Series) {
            Secondary(if (singleOfSeries) "Änderungen gelten nur für diesen Termin der Serie." else "Änderungen gelten für diesen und alle folgenden Termine der Serie.",
                modifier = Modifier.padding(start = 40.dp))
        }
        if (!showsMore) {
            TextButton(onClick = { showsMore = true }, modifier = Modifier.padding(start = 32.dp)) { Text("Weitere Optionen", color = tones.textSecondary) }
        } else {
            EditorLine(Icons.Filled.Event) {
                Box(Modifier.weight(1f)) {
                    Row(Modifier.clickable { choosingCalendar = true }.padding(vertical = Space.s), verticalAlignment = Alignment.CenterVertically) {
                        Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(calendar?.shownColor) ?: MaterialTheme.colorScheme.primary))
                        Spacer(Modifier.width(Space.s))
                        Text(calendar?.name ?: "Kalender wählen", style = MaterialTheme.typography.bodyLarge)
                    }
                    DropdownMenu(choosingCalendar, onDismissRequest = { choosingCalendar = false }) {
                        calendars.forEach { info ->
                            DropdownMenuItem(text = { Text(info.name) }, onClick = { draft = draft.copy(calendarId = info.id); choosingCalendar = false },
                                leadingIcon = { Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(info.shownColor) ?: Color.Gray)) })
                        }
                    }
                }
            }
            EditorLine(Icons.Filled.Lock) {
                Text("Privat", Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
                Switch(draft.kind == "private", { draft = draft.copy(kind = if (it) "private" else "appointment") })
            }
        }
        HorizontalDivider(color = tones.separator)
        EditorLine(Icons.Filled.Groups) {
            // Teilnehmer werden in der Weboberfläche gepflegt; Einladungen per E-Mail nur, wenn eingeschaltet.
            val count = draft.participantUserIds.size + draft.externalAttendees.size
            Secondary(when {
                count > 0 -> "$count Teilnehmer, Pflege in der Weboberfläche"
                snapshot?.invitationsEnabled == true -> "Teilnehmer und Einladungen per E-Mail in der Weboberfläche"
                else -> "Teilnehmer in der Weboberfläche zuordnen"
            })
        }
        EditorLine(Icons.Filled.LocationOn) {
            TextField(draft.location, { draft = draft.copy(location = it) }, placeholder = { Text("Ort hinzufügen") }, singleLine = true,
                modifier = Modifier.weight(1f), colors = TextFieldDefaults.colors(focusedContainerColor = Color.Transparent, unfocusedContainerColor = Color.Transparent))
        }
        HorizontalDivider(color = tones.separator)
        draft.reminderMinutes.forEach { minutes ->
            EditorLine(Icons.Filled.Notifications) {
                Text(CalendarReminders.text(minutes), Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
                IconButton(onClick = { draft = draft.copy(reminderMinutes = draft.reminderMinutes - minutes) }) { Icon(Icons.Filled.Close, "Erinnerung entfernen") }
            }
        }
        if (draft.reminderMinutes.size < 5) EditorLine(if (draft.reminderMinutes.isEmpty()) Icons.Filled.Notifications else null) {
            Box {
                Text("Weitere Erinnerung hinzufügen", style = MaterialTheme.typography.bodyLarge, color = tones.textSecondary,
                    modifier = Modifier.clickable { choosingReminder = true }.padding(vertical = Space.s))
                DropdownMenu(choosingReminder, onDismissRequest = { choosingReminder = false }) {
                    CalendarReminders.minutes.filter { it !in draft.reminderMinutes }.forEach { minutes ->
                        DropdownMenuItem(text = { Text(CalendarReminders.text(minutes)) }, onClick = {
                            draft = draft.copy(reminderMinutes = (draft.reminderMinutes + minutes).sorted())
                            choosingReminder = false
                        })
                    }
                }
            }
        }
        HorizontalDivider(color = tones.separator)
        val categories = snapshot?.categories.orEmpty().filter { it.isActive || it.id.equals(draft.categoryId, ignoreCase = true) }
        val category = categories.firstOrNull { it.id.equals(draft.categoryId, ignoreCase = true) }
        if (categories.isNotEmpty()) EditorLine(Icons.AutoMirrored.Filled.Label) {
            Box(Modifier.weight(1f)) {
                Row(Modifier.clickable { choosingCategory = true }.padding(vertical = Space.s).semantics { contentDescription = "Kategorie" },
                    verticalAlignment = Alignment.CenterVertically) {
                    category?.let { Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(it.color) ?: Color.Gray)) }
                    if (category != null) Spacer(Modifier.width(Space.s))
                    Text(category?.name ?: "Keine Kategorie", style = MaterialTheme.typography.bodyLarge,
                        color = if (category == null) tones.textSecondary else MaterialTheme.colorScheme.onSurface)
                }
                DropdownMenu(choosingCategory, onDismissRequest = { choosingCategory = false }) {
                    DropdownMenuItem(text = { Text("Keine Kategorie") }, onClick = { draft = draft.copy(categoryId = null); choosingCategory = false })
                    categories.forEach { option ->
                        DropdownMenuItem(text = { Text(option.name) }, onClick = { draft = draft.copy(categoryId = option.id); choosingCategory = false },
                            leadingIcon = { Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(option.color) ?: Color.Gray)) })
                    }
                }
            }
        }
        EditorLine(Icons.Filled.Palette) {
            Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(Space.s), verticalAlignment = Alignment.CenterVertically) {
                FilterChip(selected = draft.color == null, onClick = { draft = draft.copy(color = null) }, label = { Text(if (category == null) "Kalenderfarbe" else "Farbe der Kategorie") })
                colors.forEach { (hex, name) ->
                    Box(Modifier.size(28.dp).clip(CircleShape).background(parseColor(hex) ?: Color.Gray).clickable { draft = draft.copy(color = hex) }
                        .semantics { contentDescription = "Farbe $name"; selected = draft.color.equals(hex, ignoreCase = true) },
                        contentAlignment = Alignment.Center) {
                        if (draft.color.equals(hex, ignoreCase = true)) {
                            Icon(Icons.Filled.Check, null, tint = if (CalendarContrast.prefersDarkText(hex)) Color(0xFF1D1D1F) else Color.White, modifier = Modifier.size(16.dp))
                        }
                    }
                }
            }
        }
        EditorLine(Icons.AutoMirrored.Filled.Notes) {
            TextField(draft.notes, { draft = draft.copy(notes = it) }, placeholder = { Text("Beschreibung hinzufügen") }, minLines = 2,
                modifier = Modifier.weight(1f), colors = TextFieldDefaults.colors(focusedContainerColor = Color.Transparent, unfocusedContainerColor = Color.Transparent))
        }
        draft.validate()?.takeIf { draft.title.isNotBlank() }?.let { Text(it, color = tones.danger) }
    }

    pickingDate?.let { isStart ->
        val value = if (isStart) draft.start else draft.end
        val state = rememberDatePickerState(initialSelectedDateMillis = value.toLocalDate().atStartOfDay().toInstant(ZoneOffset.UTC).toEpochMilli())
        DatePickerDialog(onDismissRequest = { pickingDate = null }, confirmButton = {
            TextButton(onClick = {
                state.selectedDateMillis?.let { millis ->
                    val date = Instant.ofEpochMilli(millis).atZone(ZoneOffset.UTC).toLocalDate()
                    draft = if (isStart) {
                        val length = ChronoUnit.MINUTES.between(draft.start, draft.end)
                        val start = date.atTime(draft.start.toLocalTime())
                        draft.copy(start = start, end = start.plusMinutes(length))
                    } else draft.copy(end = date.atTime(draft.end.toLocalTime()))
                }
                pickingDate = null
            }) { Text("Übernehmen") }
        }, dismissButton = { TextButton(onClick = { pickingDate = null }) { Text("Abbrechen") } }) { DatePicker(state) }
    }
    pickingTime?.let { isStart ->
        val value = if (isStart) draft.start else draft.end
        val state = rememberTimePickerState(value.hour, value.minute, is24Hour = true)
        AlertDialog(onDismissRequest = { pickingTime = null }, title = { Text(if (isStart) "Beginn" else "Ende") }, text = { TimeInput(state) },
            confirmButton = {
                TextButton(onClick = {
                    val time = LocalTime.of(state.hour, state.minute)
                    draft = if (isStart) {
                        // Dauer beibehalten, wenn sich der Beginn ändert (wie im Google Kalender).
                        val length = ChronoUnit.MINUTES.between(draft.start, draft.end)
                        val start = draft.start.toLocalDate().atTime(time)
                        draft.copy(start = start, end = start.plusMinutes(length))
                    } else draft.copy(end = draft.end.toLocalDate().atTime(time))
                    pickingTime = null
                }) { Text("Übernehmen") }
            },
            dismissButton = { TextButton(onClick = { pickingTime = null }) { Text("Abbrechen") } })
    }
}

private val editorDay = DateTimeFormatter.ofPattern("EEEE, d. MMM", Dates.german)

/** Zeile im Formular: Symbol links (oder Einzug), Inhalt rechts. */
@Composable
private fun EditorLine(icon: androidx.compose.ui.graphics.vector.ImageVector?, content: @Composable androidx.compose.foundation.layout.RowScope.() -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.width(40.dp)) { if (icon != null) Icon(icon, null, tint = tones.textSecondary) }
        content()
    }
}



/** Ohne Verbindung geplanter Einsatz als Eintrag der Ebene Baustellenplanung (bis der Server ihn bestätigt). */
internal object CalendarPlanned {
    fun entry(change: PlanChange.StaffNew): CalendarEntry? {
        val day = de.estrichone.core.ApiDate.day(change.day) ?: return null
        val start = change.startTime?.let { runCatching { LocalTime.parse(it) }.getOrNull() }
        val begin = start?.let { day.atTime(it) } ?: day.atStartOfDay()
        val end = when {
            start == null -> day.plusDays(1).atStartOfDay()
            else -> change.endTime?.let { runCatching { day.atTime(LocalTime.parse(it)) }.getOrNull() }?.takeIf { it > begin } ?: begin.plusHours(2)
        }
        val item = CalendarOverlayItem(layer = "planning", id = change.id, title = change.title, subtitle = change.activity, day = change.day,
            start = LocalTimes.format(begin), end = LocalTimes.format(end), allDay = start == null, color = "#5D6D7E")
        return CalendarEntry.of(item)?.copy(pending = true)
    }
}

/** Einsatz verschieben: Tag, Beginn und Ende. Ändert den Einsatz selbst (Bauakte, Wochenplan, Disposition). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun CalendarMoveSheet(item: CalendarOverlayItem, onCancel: () -> Unit, onMove: (PlanChange) -> Unit) {
    var day by remember(item) { mutableStateOf(de.estrichone.core.ApiDate.day(item.day) ?: LocalDate.now(Dates.zone)) }
    var hasTime by remember(item) { mutableStateOf(item.startTime != null) }
    var start by remember(item) { mutableStateOf(item.startTime?.let { runCatching { LocalTime.parse(it) }.getOrNull() } ?: de.estrichone.core.PlanningWorkday.start) }
    var end by remember(item) { mutableStateOf(item.endTime?.let { runCatching { LocalTime.parse(it) }.getOrNull() }) }
    var pickingDate by remember { mutableStateOf(false) }
    var pickingTime by remember { mutableStateOf<Boolean?>(null) }
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp),
        verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = onCancel) { Icon(Icons.Filled.Close, "Abbrechen") }
            Text("Einsatz verschieben", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
            Button(onClick = {
                fun text(time: LocalTime) = String.format(java.util.Locale.ROOT, "%02d:%02d:00", time.hour, time.minute)
                onMove(PlanChange.Move(item.id, item.title, day = day.toString(), startTime = if (hasTime) text(start) else null,
                    endTime = if (hasTime) end?.takeIf { it > start }?.let { text(it) } else null, setTime = true))
            }, modifier = Modifier.testTag("calendarMoveConfirm")) { Text("Verschieben") }
        }
        Text(item.title, style = MaterialTheme.typography.titleLarge)
        item.subtitle?.let { Secondary(it) }
        EditorLine(Icons.Filled.Event) {
            Text(day.format(editorDay).replaceFirstChar { it.uppercase() }, style = MaterialTheme.typography.bodyLarge,
                modifier = Modifier.weight(1f).clickable { pickingDate = true }.padding(vertical = Space.s)
                    .semantics { contentDescription = "Tag, " + Dates.long(day) })
        }
        EditorLine(Icons.Filled.Schedule) {
            Text("Uhrzeit festlegen", Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
            Switch(hasTime, { hasTime = it })
        }
        if (hasTime) {
            EditorLine(null) {
                Text("Beginn", Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
                Text(start.toString(), style = MaterialTheme.typography.bodyLarge, modifier = Modifier.clickable { pickingTime = true }.padding(Space.s)
                    .semantics { contentDescription = "Beginn um $start" })
            }
            EditorLine(null) {
                Text("Ende", Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
                Text(end?.toString() ?: "offen", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.clickable { pickingTime = false }.padding(Space.s)
                    .semantics { contentDescription = "Ende um ${end ?: "offen"}" })
            }
        }
        Secondary("Kolonne, Mitarbeiter und Tätigkeit bleiben. Ohne Verbindung wird das Verschieben vorgemerkt.")
    }
    if (pickingDate) {
        val state = rememberDatePickerState(initialSelectedDateMillis = day.atStartOfDay().toInstant(ZoneOffset.UTC).toEpochMilli())
        DatePickerDialog(onDismissRequest = { pickingDate = false }, confirmButton = {
            TextButton(onClick = {
                state.selectedDateMillis?.let { millis -> day = Instant.ofEpochMilli(millis).atZone(ZoneOffset.UTC).toLocalDate() }
                pickingDate = false
            }) { Text("Übernehmen") }
        }, dismissButton = { TextButton(onClick = { pickingDate = false }) { Text("Abbrechen") } }) { DatePicker(state) }
    }
    pickingTime?.let { isStart ->
        val value = if (isStart) start else end ?: start.plusHours(8)
        val state = rememberTimePickerState(value.hour, value.minute, is24Hour = true)
        AlertDialog(onDismissRequest = { pickingTime = null }, title = { Text(if (isStart) "Beginn" else "Ende") }, text = { TimeInput(state) },
            confirmButton = {
                TextButton(onClick = {
                    val time = LocalTime.of(state.hour, state.minute)
                    if (isStart) start = time else end = time
                    pickingTime = null
                }) { Text("Übernehmen") }
            },
            dismissButton = { TextButton(onClick = { pickingTime = null }) { Text("Abbrechen") } })
    }
}
