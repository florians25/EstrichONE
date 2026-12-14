package de.estrichone.android.ui

import androidx.compose.foundation.BorderStroke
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
import androidx.compose.material.icons.filled.Tune
import androidx.compose.material.icons.outlined.Delete
import androidx.compose.material.icons.outlined.Edit
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FloatingActionButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Switch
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
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.estrichone.core.CalendarAgenda
import de.estrichone.core.CalendarDayLayout
import de.estrichone.core.CalendarDraftException
import de.estrichone.core.CalendarEditScope
import de.estrichone.core.CalendarEntry
import de.estrichone.core.CalendarEventDetail
import de.estrichone.core.CalendarEventDraft
import de.estrichone.core.CalendarRecurrence
import de.estrichone.core.CalendarReminders
import de.estrichone.core.CalendarResponseChoice
import de.estrichone.core.CalendarSnapshot
import de.estrichone.core.Dates
import de.estrichone.core.FeedbackKind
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

/** Ansichten wie im Google Kalender. */
enum class CalendarMode(val title: String) { Agenda("Übersicht"), Day("Tag"), ThreeDays("3 Tage"), Week("Woche"), Month("Monat") }

private sealed interface CalendarSheet {
    data object Filter : CalendarSheet
    data class Detail(val entry: CalendarEntry) : CalendarSheet
    data class DayList(val day: LocalDate) : CalendarSheet
    data class Editor(val draft: CalendarEventDraft, val editing: Boolean) : CalendarSheet
}

/** Frage bei Serienterminen: was ändern bzw. löschen. */
private data class SeriesQuestion(val entry: CalendarEntry, val delete: Boolean)

private val HourHeight = 56.dp
private val Gutter = 46.dp
private val monthTitle = DateTimeFormatter.ofPattern("LLLL yyyy", Dates.german)
private val shortDay = DateTimeFormatter.ofPattern("d. MMM", Dates.german)

/**
 * Kalender (wie CalendarView auf iOS): Termine der eigenen und geteilten Kalender, dazu die Baustellenplanung und Abwesenheiten
 * als einblendbare Ebenen. Telefon startet in der Übersicht, Tablet in der Woche. Überschneidende Termine stehen nebeneinander,
 * im Monat „+n weitere“. Anlegen und Ändern laufen über die Outbox (auch ohne Verbindung). [scene] nur für Screenshots.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CalendarScreen(scene: String? = null) {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val scope = rememberCoroutineScope()
    val agenda = remember(session) { CalendarAgenda(session.store, session.api) }
    val wide = LocalConfiguration.current.screenWidthDp >= 840
    val today = remember { LocalDate.now(Dates.zone) }
    var mode by remember {
        mutableStateOf(
            when (scene) {
                "kalender-woche" -> CalendarMode.Week
                "kalender-monat" -> CalendarMode.Month
                "kalender-tag" -> CalendarMode.Day
                "kalender-3tage" -> CalendarMode.ThreeDays
                "kalender-liste" -> CalendarMode.Agenda
                else -> if (wide) CalendarMode.Week else CalendarMode.Agenda
            },
        )
    }
    var anchor by remember { mutableStateOf(today) }
    var snapshot by remember { mutableStateOf<CalendarSnapshot?>(null) }
    var pending by remember { mutableStateOf(emptySet<String>()) }
    var loading by remember { mutableStateOf(true) }
    var sheet by remember { mutableStateOf<CalendarSheet?>(null) }
    var question by remember { mutableStateOf<SeriesQuestion?>(null) }
    var reload by remember { mutableIntStateOf(0) }
    var sceneShown by remember { mutableStateOf(false) }
    val window = CalendarDayLayout.window(anchor)

    LaunchedEffect(window, reload) {
        loading = true
        val (from, to) = window
        snapshot = withContext(Dispatchers.IO) { agenda.load(from, to) }
        pending = withContext(Dispatchers.IO) { agenda.pendingEventIds() }
        loading = false
    }

    fun refreshLocal() {
        scope.launch {
            val current = snapshot ?: return@launch
            snapshot = withContext(Dispatchers.IO) { agenda.withLocalChanges(current) }
            pending = withContext(Dispatchers.IO) { agenda.pendingEventIds() }
            // Senden und danach den Serverstand holen.
            session.synchronizeNow()
            delay(1500)
            reload++
        }
    }

    fun newEvent(start: LocalDateTime? = null) {
        val calendar = snapshot?.writableCalendars?.firstOrNull()
        if (calendar == null) {
            model.error("Kein Kalender, in den Sie eintragen dürfen.")
            return
        }
        val begin = start ?: CalendarGrid.nextSlot(anchor)
        sheet = CalendarSheet.Editor(CalendarEventDraft(calendarId = calendar.id, start = begin, end = begin.plusHours(1)), editing = false)
    }

    fun edit(entry: CalendarEntry, editScope: CalendarEditScope) {
        val occurrence = entry.occurrence ?: return
        scope.launch {
            val detail = withContext(Dispatchers.IO) { agenda.detail(occurrence.eventId) } ?: CalendarEventDetail.of(occurrence)
            sheet = CalendarSheet.Editor(CalendarEventDraft.editing(detail, occurrence, editScope), editing = true)
        }
    }

    fun delete(entry: CalendarEntry, deleteScope: CalendarEditScope) {
        val occurrence = entry.occurrence ?: return
        sheet = null
        agenda.delete(occurrence.eventId, occurrence.occurrenceDate, deleteScope)
        model.message("Termin gelöscht")
        refreshLocal()
    }

    fun save(draft: CalendarEventDraft) {
        try {
            agenda.save(draft)
        } catch (e: CalendarDraftException) {
            model.error(e.message ?: "Bitte die Eingaben prüfen.")
            return
        }
        sheet = null
        model.message("Termin gespeichert")
        refreshLocal()
    }

    // Screenshots: Blatt öffnen, sobald der Kalender geladen ist.
    LaunchedEffect(snapshot) {
        val current = snapshot ?: return@LaunchedEffect
        if (scene == null || sceneShown) return@LaunchedEffect
        sceneShown = true
        delay(300)
        when (scene) {
            "kalender-filter" -> sheet = CalendarSheet.Filter
            "kalender-termin" -> current.entries().firstOrNull { it.touches(today) && it.occurrence?.myResponse == "needsAction" }
                ?.let { sheet = CalendarSheet.Detail(it) }
            "kalender-neu" -> newEvent(today.atTime(14, 0))
            else -> Unit
        }
    }

    val title = when (mode) {
        CalendarMode.Month, CalendarMode.Agenda -> anchor.format(monthTitle).replaceFirstChar { it.uppercase() }
        CalendarMode.Day -> Dates.long(anchor, today)
        CalendarMode.ThreeDays -> "${anchor.format(shortDay)} bis ${anchor.plusDays(2).format(shortDay)}"
        CalendarMode.Week -> CalendarDayLayout.week(anchor).let { "${it.first().format(shortDay)} bis ${it.last().format(shortDay)}" }
    }

    fun step(forward: Boolean) {
        val sign = if (forward) 1L else -1L
        anchor = when (mode) {
            CalendarMode.Day -> anchor.plusDays(sign)
            CalendarMode.ThreeDays -> anchor.plusDays(3 * sign)
            CalendarMode.Week -> anchor.plusWeeks(sign)
            CalendarMode.Month, CalendarMode.Agenda -> anchor.withDayOfMonth(1).plusMonths(sign)
        }
    }

    ScreenScaffold("Kalender", subtitle = title, actions = {
        IconButton(onClick = { sheet = CalendarSheet.Filter }) { Icon(Icons.Filled.Tune, "Kalender und Ebenen") }
    }, floating = {
        if (snapshot?.writableCalendars?.isNotEmpty() == true) {
            FloatingActionButton(onClick = { newEvent() }) { Icon(Icons.Filled.Add, "Neuer Termin") }
        }
    }) { padding ->
        Column(Modifier.fillMaxSize().padding(top = padding.calculateTopPadding())) {
            Row(Modifier.fillMaxWidth().padding(horizontal = Space.s), verticalAlignment = Alignment.CenterVertically) {
                IconButton(onClick = { step(false) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowLeft, "Zurück") }
                IconButton(onClick = { step(true) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, "Weiter") }
                TextButton(onClick = { anchor = today }) { Text("Heute") }
                Spacer(Modifier.weight(1f))
                Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    CalendarMode.entries.forEach { option ->
                        FilterChip(selected = mode == option, onClick = { mode = option }, label = { Text(option.title) })
                    }
                }
            }
            val current = snapshot
            if (current != null && !current.isCurrent) {
                Banner("Keine Verbindung, gespeicherter Stand", Icons.Filled.CloudOff, tones.textSecondary, tones.fill,
                    modifier = Modifier.padding(horizontal = Space.l, vertical = Space.xs))
            }
            if (pending.isNotEmpty()) {
                Banner(if (pending.size == 1) "1 Termin wird übertragen" else "${pending.size} Termine werden übertragen", Icons.Filled.CloudUpload,
                    tones.warning, tones.warningSoft, modifier = Modifier.padding(horizontal = Space.l, vertical = Space.xs))
            }
            when {
                current == null && loading -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { Secondary("Kalender wird geladen") }
                current == null -> EmptyState(Icons.Filled.Event, "Kalender nicht verfügbar", "Ohne Verbindung liegt noch kein Stand auf dem Gerät.")
                else -> {
                    val entries = current.entries().map { if (it.occurrence?.eventId?.lowercase()?.let { id -> id in pending } == true) it.copy(pending = true) else it }
                    val open: (CalendarEntry) -> Unit = { sheet = CalendarSheet.Detail(it) }
                    when (mode) {
                        CalendarMode.Agenda -> CalendarAgendaList(entries, current, anchor, today, open, bottom = padding.calculateBottomPadding())
                        CalendarMode.Day -> CalendarTimeGrid(listOf(anchor), entries, current, today, open, onCreate = { newEvent(it) })
                        CalendarMode.ThreeDays -> CalendarTimeGrid((0L..2L).map { anchor.plusDays(it) }, entries, current, today, open, onCreate = { newEvent(it) })
                        CalendarMode.Week -> CalendarTimeGrid(CalendarDayLayout.week(anchor), entries, current, today, open, onCreate = { newEvent(it) })
                        CalendarMode.Month -> CalendarMonthGrid(anchor, entries, current, today, open,
                            onDay = { anchor = it; mode = CalendarMode.Day }, onMore = { sheet = CalendarSheet.DayList(it) })
                    }
                }
            }
        }
    }

    val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    val current = snapshot
    when (val open = sheet) {
        null -> Unit
        CalendarSheet.Filter -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            if (current != null) {
                CalendarFilterSheet(current,
                    onHidden = { key, hidden -> scope.launch { withContext(Dispatchers.IO) { agenda.setHidden(hidden, key) }; snapshot = withContext(Dispatchers.IO) { agenda.withLocalChanges(current) } } },
                    onFilter = { filter -> scope.launch { withContext(Dispatchers.IO) { agenda.setPlanningFilter(filter) }; snapshot = withContext(Dispatchers.IO) { agenda.withLocalChanges(current) } } })
            }
        }
        is CalendarSheet.Detail -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            CalendarDetailSheet(open.entry,
                onBauakte = { id -> sheet = null; nav.push(Route.Bauakte(id)) },
                onRespond = { choice ->
                    open.entry.occurrence?.let { agenda.respond(it.eventId, choice) }
                    sheet = null
                    model.message("Antwort gespeichert", FeedbackKind.Success)
                    refreshLocal()
                },
                onEdit = {
                    if (open.entry.occurrence?.isRecurring == true) { sheet = null; question = SeriesQuestion(open.entry, delete = false) }
                    else edit(open.entry, CalendarEditScope.Series)
                },
                onDelete = {
                    if (open.entry.occurrence?.isRecurring == true) { sheet = null; question = SeriesQuestion(open.entry, delete = true) }
                    else delete(open.entry, CalendarEditScope.Series)
                })
        }
        is CalendarSheet.DayList -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            val day = open.day
            val entries = current?.entries()?.filter { it.touches(day) }.orEmpty()
            Column(Modifier.padding(horizontal = Space.l).padding(bottom = 32.dp)) {
                Text(Dates.long(day, today), style = MaterialTheme.typography.titleLarge)
                current?.holiday(day)?.let { Secondary("Feiertag: $it") }
                Spacer(Modifier.height(Space.s))
                CalendarDayLayout.sortedForDay(entries).forEach { entry ->
                    CalendarEntryRow(entry, day) { sheet = CalendarSheet.Detail(entry) }
                }
            }
        }
        is CalendarSheet.Editor -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            CalendarEditorSheet(open.draft, open.editing, current, onCancel = { sheet = null }, onSave = { save(it) })
        }
    }

    question?.let { ask ->
        AlertDialog(
            onDismissRequest = { question = null },
            title = { Text(if (ask.delete) "Serientermin löschen" else "Serientermin ändern") },
            text = {
                Column {
                    listOf(CalendarEditScope.Occurrence to "Nur diesen Termin", CalendarEditScope.Following to "Diesen und alle folgenden",
                        CalendarEditScope.Series to "Alle Termine der Serie").forEach { (choice, label) ->
                        TextButton(onClick = {
                            question = null
                            if (ask.delete) delete(ask.entry, choice) else edit(ask.entry, choice)
                        }, modifier = Modifier.fillMaxWidth()) { Text(label, modifier = Modifier.fillMaxWidth()) }
                    }
                }
            },
            confirmButton = {},
            dismissButton = { TextButton(onClick = { question = null }) { Text("Abbrechen") } },
        )
    }
}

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
private fun CalendarEntry.tint(): Color = parseColor(color) ?: MaterialTheme.colorScheme.primary

// Übersicht

@Composable
private fun CalendarAgendaList(entries: List<CalendarEntry>, snapshot: CalendarSnapshot, anchor: LocalDate, today: LocalDate, onOpen: (CalendarEntry) -> Unit, bottom: Dp) {
    val start = if (anchor.month == today.month && anchor.year == today.year) today else anchor.withDayOfMonth(1)
    val end = LocalDate.parse(snapshot.to)
    val days = generateSequence(start) { it.plusDays(1) }.takeWhile { !it.isAfter(end) }
        .map { day -> day to CalendarDayLayout.sortedForDay(entries.filter { it.touches(day) }) }
        .filter { (day, list) -> list.isNotEmpty() || day == today }
        .toList()
    LazyColumn(Modifier.fillMaxSize(), contentPadding = androidx.compose.foundation.layout.PaddingValues(start = Space.l, end = Space.l, top = Space.s, bottom = bottom + 96.dp)) {
        days.forEach { (day, list) ->
            item(key = "day-$day") {
                Row(Modifier.fillMaxWidth().padding(top = Space.m, bottom = Space.xs), verticalAlignment = Alignment.CenterVertically) {
                    CalendarDayBadge(day, today)
                    Spacer(Modifier.width(Space.m))
                    Column {
                        Text(Dates.relativeDay(day, today).let { if (it.length > 7) Dates.long(day, today) else "$it, ${Dates.long(day, today)}" },
                            style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
                        snapshot.holiday(day)?.let { Secondary("Feiertag: $it") }
                    }
                }
            }
            if (list.isEmpty()) item(key = "empty-$day") { Secondary("Keine Termine", modifier = Modifier.padding(start = 52.dp, bottom = Space.s)) }
            items(list, key = { "$day-${it.id}" }) { entry -> CalendarEntryRow(entry, day, Modifier.padding(start = 40.dp)) { onOpen(entry) } }
        }
    }
}

@Composable
private fun CalendarDayBadge(day: LocalDate, today: LocalDate) {
    val isToday = day == today
    Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = Modifier.width(40.dp)) {
        Text(Dates.weekdayShort(day).removeSuffix("."), style = MaterialTheme.typography.labelSmall, color = if (isToday) MaterialTheme.colorScheme.primary else tones.textSecondary)
        Box(Modifier.size(32.dp).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent), contentAlignment = Alignment.Center) {
            Text(day.dayOfMonth.toString(), color = if (isToday) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface,
                style = MaterialTheme.typography.titleMedium)
        }
    }
}

/** Zeile in Übersicht und Tagesliste: Farbbalken, Titel, Zeit, Ort. */
@Composable
private fun CalendarEntryRow(entry: CalendarEntry, day: LocalDate, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    Row(modifier.fillMaxWidth().padding(vertical = 3.dp).clip(RoundedCornerShape(10.dp))
        .background(if (entry.isOverlay || invited) tones.card else tint.copy(alpha = 0.14f))
        .then(if (entry.isOverlay || invited) Modifier.border(1.dp, tint.copy(alpha = 0.6f), RoundedCornerShape(10.dp)) else Modifier)
        .clickable(onClick = onClick).padding(horizontal = Space.m, vertical = Space.s), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.width(4.dp).height(36.dp).clip(RoundedCornerShape(2.dp)).background(tint))
        Spacer(Modifier.width(Space.m))
        Column(Modifier.weight(1f)) {
            Text(entry.title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            val details = listOfNotNull(entry.timeText(day), entry.subtitle, entry.overlay?.let { if (it.layer == "planning") "Baustellenplanung" else "Abwesenheit" },
                if (invited) "Einladung" else null, if (entry.pending) "wird übertragen" else null)
            Secondary(details.joinToString(", "), maxLines = 2)
        }
        if (entry.occurrence?.isRecurring == true) Icon(Icons.Filled.Repeat, "Serie", tint = tones.textTertiary, modifier = Modifier.size(16.dp))
    }
}

// Tag, 3 Tage, Woche

@Composable
private fun CalendarTimeGrid(days: List<LocalDate>, entries: List<CalendarEntry>, snapshot: CalendarSnapshot, today: LocalDate,
                             onOpen: (CalendarEntry) -> Unit, onCreate: (LocalDateTime) -> Unit) {
    val scroll = rememberScrollState()
    val density = LocalDensity.current
    LaunchedEffect(Unit) { scroll.scrollTo(with(density) { (HourHeight * 7).roundToPx() }) }
    Column(Modifier.fillMaxSize()) {
        // Kopf: Wochentag, Datum, ganztägige und mehrtägige Einträge.
        Row(Modifier.fillMaxWidth().padding(end = Space.s)) {
            Spacer(Modifier.width(Gutter))
            days.forEach { day ->
                Column(Modifier.weight(1f).padding(horizontal = 1.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                    CalendarDayBadge(day, today)
                    snapshot.holiday(day)?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = tones.danger, maxLines = 1, overflow = TextOverflow.Ellipsis) }
                    val banners = CalendarDayLayout.sortedForDay(entries.filter { it.inHeader && it.touches(day) })
                    banners.take(2).forEach { entry -> CalendarChip(entry, Modifier.fillMaxWidth().padding(top = 2.dp)) { onOpen(entry) } }
                    if (banners.size > 2) Text("+${banners.size - 2} weitere", style = MaterialTheme.typography.labelSmall, color = tones.textSecondary)
                }
            }
        }
        HorizontalDivider(color = tones.separator)
        Row(Modifier.fillMaxSize().verticalScroll(scroll).padding(end = Space.s)) {
            Column(Modifier.width(Gutter)) {
                (0 until 24).forEach { hour ->
                    Box(Modifier.height(HourHeight).fillMaxWidth(), contentAlignment = Alignment.TopEnd) {
                        if (hour > 0) Text("%02d:00".format(hour), style = MaterialTheme.typography.labelSmall, color = tones.textTertiary,
                            modifier = Modifier.padding(end = 6.dp).offset(y = (-7).dp))
                    }
                }
            }
            days.forEach { day ->
                BoxWithConstraints(Modifier.weight(1f).height(HourHeight * 24)
                    .pointerInput(day) {
                        detectTapGestures { offset ->
                            val minutes = (offset.y / HourHeight.toPx() * 60).toInt()
                            onCreate(day.atStartOfDay().plusMinutes((minutes / 30 * 30).toLong()))
                        }
                    }) {
                    val width = maxWidth
                    (0 until 24).forEach { hour ->
                        HorizontalDivider(Modifier.offset(y = HourHeight * hour), color = tones.separator)
                    }
                    Box(Modifier.fillMaxHeight().width(1.dp).background(tones.separator))
                    val dayEntries = entries.filter { !it.inHeader && it.touches(day) }
                    val byId = dayEntries.associateBy { it.id }
                    CalendarDayLayout.layout(dayEntries, day).forEach { placement ->
                        val entry = byId[placement.id] ?: return@forEach
                        val top = HourHeight * (placement.startMinute / 60f)
                        val height = HourHeight * ((placement.endMinute - placement.startMinute) / 60f)
                        CalendarBlock(entry, day, Modifier.offset(x = width * placement.leadingFraction, y = top)
                            .width(width * placement.widthFraction).height(height).padding(end = 1.dp, bottom = 1.dp)) { onOpen(entry) }
                    }
                    if (day == today) {
                        val now = Live.clock()
                        val y = HourHeight * ((now.hour * 60 + now.minute) / 60f)
                        Box(Modifier.offset(y = y).fillMaxWidth().height(2.dp).background(tones.danger))
                        Box(Modifier.offset(x = (-5).dp, y = y - 4.dp).size(10.dp).clip(CircleShape).background(tones.danger))
                    }
                }
            }
        }
    }
}

/** Termin im Raster: Termine gefüllt, Einladungen umrandet, Ebenen hell mit Rand. */
@Composable
private fun CalendarBlock(entry: CalendarEntry, day: LocalDate, modifier: Modifier, onClick: () -> Unit) {
    val tint = entry.tint()
    val outlined = entry.isOverlay || entry.occurrence?.myResponse == "needsAction"
    val shape = RoundedCornerShape(6.dp)
    Column(modifier.clip(shape)
        .background(if (outlined) tones.card else tint)
        .then(if (outlined) Modifier.border(BorderStroke(1.dp, tint), shape) else Modifier)
        .clickable(onClick = onClick).padding(horizontal = 4.dp, vertical = 2.dp)
        .semantics { contentDescription = "${entry.title}, ${entry.timeText(day)}" }) {
        val text = if (outlined) tint else Color.White
        Text(entry.title, color = text, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 2, overflow = TextOverflow.Ellipsis, lineHeight = 14.sp)
        Text(entry.timeText(day), color = text.copy(alpha = 0.85f), fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

/** Schmale Zeile (Monat, ganztägig). */
@Composable
private fun CalendarChip(entry: CalendarEntry, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val tint = entry.tint()
    val outlined = entry.isOverlay || entry.occurrence?.myResponse == "needsAction"
    val shape = RoundedCornerShape(4.dp)
    Text(
        (if (!entry.allDay && !entry.isBanner) entry.start.toLocalTime().toString() + " " else "") + entry.title,
        color = if (outlined) tint else Color.White, fontSize = 11.sp, lineHeight = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis,
        modifier = modifier.height(16.dp).clip(shape).background(if (outlined) tones.card else tint)
            .then(if (outlined) Modifier.border(1.dp, tint, shape) else Modifier)
            .clickable(onClick = onClick).padding(horizontal = 4.dp, vertical = 1.dp),
    )
}

// Monat

@Composable
private fun CalendarMonthGrid(anchor: LocalDate, entries: List<CalendarEntry>, snapshot: CalendarSnapshot, today: LocalDate,
                              onOpen: (CalendarEntry) -> Unit, onDay: (LocalDate) -> Unit, onMore: (LocalDate) -> Unit) {
    val days = CalendarGrid.monthDays(anchor)
    Column(Modifier.fillMaxSize().padding(horizontal = Space.s).padding(bottom = Space.s)) {
        Row(Modifier.fillMaxWidth()) {
            listOf("Mo", "Di", "Mi", "Do", "Fr", "Sa", "So").forEach {
                Text(it, Modifier.weight(1f).padding(vertical = 4.dp), style = MaterialTheme.typography.labelMedium, color = tones.textSecondary,
                    textAlign = androidx.compose.ui.text.style.TextAlign.Center)
            }
        }
        BoxWithConstraints(Modifier.fillMaxSize()) {
            val cellHeight = maxHeight / 6
            // Platz für Datum (20 dp und Abstand), je Zeile 18 dp (16 dp Zeile, 2 dp Abstand); die letzte Zeile ist ggf. „+n weitere“.
            val capacity = ((cellHeight - 26.dp) / 18.dp).toInt().coerceAtLeast(1)
            Column {
                days.chunked(7).forEach { week ->
                    Row(Modifier.fillMaxWidth().height(cellHeight)) {
                        week.forEach { day ->
                            val inMonth = day.month == anchor.month
                            val list = entries.filter { it.touches(day) }
                            val (shown, more) = CalendarDayLayout.monthCell(list, capacity)
                            Column(Modifier.weight(1f).fillMaxHeight().border(0.5.dp, tones.separator)
                                .background(if (inMonth) tones.card else tones.fill).clickable { onDay(day) }.padding(2.dp)) {
                                val isToday = day == today
                                Box(Modifier.size(20.dp).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent)
                                    .align(Alignment.CenterHorizontally), contentAlignment = Alignment.Center) {
                                    Text(day.dayOfMonth.toString(), fontSize = 11.sp,
                                        color = when {
                                            isToday -> MaterialTheme.colorScheme.onPrimary
                                            snapshot.holiday(day) != null -> tones.danger
                                            inMonth -> MaterialTheme.colorScheme.onSurface
                                            else -> tones.textTertiary
                                        })
                                }
                                shown.forEach { entry -> CalendarChip(entry, Modifier.fillMaxWidth().padding(top = 2.dp)) { onOpen(entry) } }
                                if (more > 0) {
                                    Text("+$more weitere", fontSize = 11.sp, lineHeight = 14.sp, color = MaterialTheme.colorScheme.primary,
                                        fontWeight = FontWeight.Medium, maxLines = 1,
                                        modifier = Modifier.fillMaxWidth().padding(top = 2.dp).height(16.dp).clickable { onMore(day) }.padding(start = 2.dp))
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

// Blätter

@Composable
private fun CalendarFilterSheet(snapshot: CalendarSnapshot, onHidden: (String, Boolean) -> Unit, onFilter: (String) -> Unit) {
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp)) {
        Text("Kalender und Ebenen", style = MaterialTheme.typography.titleLarge)
        GroupLabel("Kalender", Modifier.padding(start = 0.dp))
        snapshot.calendars.sortedWith(compareBy({ if (it.kind == "personal") 0 else 1 }, { it.sortOrder })).forEach { info ->
            val tint = parseColor(info.shownColor) ?: MaterialTheme.colorScheme.primary
            Row(Modifier.fillMaxWidth().clickable { onHidden(info.id.lowercase(), !info.hidden) }, verticalAlignment = Alignment.CenterVertically) {
                Checkbox(checked = !info.hidden, onCheckedChange = { onHidden(info.id.lowercase(), !it) },
                    colors = CheckboxDefaults.colors(checkedColor = tint, uncheckedColor = tint))
                Column(Modifier.weight(1f)) {
                    Text(info.name, style = MaterialTheme.typography.bodyLarge)
                    Secondary(info.kindText + if (!info.canEdit) ", nur lesen" else "")
                }
            }
        }
        if (snapshot.layers.any { it.available }) GroupLabel("Ebenen", Modifier.padding(start = 0.dp))
        snapshot.layers.filter { it.available }.forEach { layer ->
            val tint = parseColor(layer.color) ?: tones.warning
            Row(Modifier.fillMaxWidth().clickable { onHidden(layer.preferenceKey, !layer.hidden) }, verticalAlignment = Alignment.CenterVertically) {
                Checkbox(checked = !layer.hidden, onCheckedChange = { onHidden(layer.preferenceKey, !it) },
                    colors = CheckboxDefaults.colors(checkedColor = tint, uncheckedColor = tint))
                Column(Modifier.weight(1f)) {
                    Text(layer.name, style = MaterialTheme.typography.bodyLarge)
                    Secondary(if (layer.key == "planning") "Einsätze aus der Planung, nur lesen" else "Urlaub und Abwesenheiten, nur lesen")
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
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun CalendarDetailSheet(entry: CalendarEntry, onBauakte: (String) -> Unit, onRespond: (CalendarResponseChoice) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit) {
    val tint = entry.tint()
    val occurrence = entry.occurrence
    val item = entry.overlay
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
        occurrence?.let { DetailLine(Icons.Filled.Event, it.calendarName) }
        occurrence?.location?.let { DetailLine(Icons.Filled.LocationOn, it) }
        if (occurrence?.isRecurring == true) DetailLine(Icons.Filled.Repeat, "Serientermin")
        occurrence?.reminderMinutes?.takeIf { it.isNotEmpty() }?.let { list ->
            DetailLine(Icons.Filled.Notifications, list.sorted().joinToString(", ") { CalendarReminders.text(it) })
        }
        occurrence?.description?.let { Secondary(it) }
        if (item != null) {
            DetailLine(Icons.Filled.Event, if (item.layer == "planning") "Baustellenplanung (nur lesen)" else "Abwesenheit (nur lesen)")
            item.subtitle?.let { Secondary(it) }
            item.address?.let { DetailLine(Icons.Filled.LocationOn, it) }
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
        Row(horizontalArrangement = Arrangement.spacedBy(Space.s), modifier = Modifier.padding(top = Space.s)) {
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
@Composable
private fun CalendarEditorSheet(initial: CalendarEventDraft, editing: Boolean, snapshot: CalendarSnapshot?, onCancel: () -> Unit, onSave: (CalendarEventDraft) -> Unit) {
    var draft by remember(initial) { mutableStateOf(initial) }
    var choosingCalendar by remember { mutableStateOf(false) }
    var choosingRepeat by remember { mutableStateOf(false) }
    var pickingDate by remember { mutableStateOf<Boolean?>(null) }
    var pickingTime by remember { mutableStateOf<Boolean?>(null) }
    val calendars = snapshot?.writableCalendars.orEmpty()
    val calendar = calendars.firstOrNull { it.id.equals(draft.calendarId, ignoreCase = true) }
    val singleOfSeries = draft.seriesId != null
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp),
        verticalArrangement = Arrangement.spacedBy(Space.m)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            TextButton(onClick = onCancel) { Text("Abbrechen") }
            Text(if (editing) "Termin bearbeiten" else "Neuer Termin", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f),
                textAlign = androidx.compose.ui.text.style.TextAlign.Center)
            Button(onClick = { onSave(draft) }) { Text("Sichern") }
        }
        OutlinedTextField(draft.title, { draft = draft.copy(title = it) }, label = { Text("Titel") }, singleLine = true, modifier = Modifier.fillMaxWidth())
        Box {
            OutlinedButton(onClick = { choosingCalendar = true }, modifier = Modifier.fillMaxWidth()) {
                Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(calendar?.shownColor) ?: MaterialTheme.colorScheme.primary))
                Spacer(Modifier.width(Space.s))
                Text(calendar?.name ?: "Kalender wählen", modifier = Modifier.weight(1f))
            }
            DropdownMenu(choosingCalendar, onDismissRequest = { choosingCalendar = false }) {
                calendars.forEach { info ->
                    DropdownMenuItem(text = { Text(info.name) }, onClick = { draft = draft.copy(calendarId = info.id); choosingCalendar = false },
                        leadingIcon = { Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(info.shownColor) ?: Color.Gray)) })
                }
            }
        }
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Ganztägig", Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
            Switch(draft.allDay, { draft = draft.copy(allDay = it) })
        }
        listOf(true, false).forEach { isStart ->
            val value = if (isStart) draft.start else draft.end
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(if (isStart) "Beginn" else "Ende", Modifier.width(64.dp), style = MaterialTheme.typography.bodyLarge)
                OutlinedButton(onClick = { pickingDate = isStart }) { Text(Dates.relativeDay(value.toLocalDate()).let { if (it.contains(",")) Dates.date(value.toLocalDate()) else it }) }
                if (!draft.allDay) {
                    Spacer(Modifier.width(Space.s))
                    OutlinedButton(onClick = { pickingTime = isStart }) { Text(value.toLocalTime().toString()) }
                }
            }
        }
        OutlinedTextField(draft.location, { draft = draft.copy(location = it) }, label = { Text("Ort") }, singleLine = true, modifier = Modifier.fillMaxWidth())
        if (!singleOfSeries) {
            Box {
                val frequency = draft.recurrence?.frequency ?: "none"
                OutlinedButton(onClick = { choosingRepeat = true }, modifier = Modifier.fillMaxWidth()) {
                    Icon(Icons.Filled.Repeat, null, Modifier.size(18.dp))
                    Spacer(Modifier.width(Space.s))
                    Text(repeatText(frequency), modifier = Modifier.weight(1f))
                }
                DropdownMenu(choosingRepeat, onDismissRequest = { choosingRepeat = false }) {
                    listOf("none", "daily", "weekly", "monthly", "yearly").forEach { option ->
                        DropdownMenuItem(text = { Text(repeatText(option)) }, onClick = {
                            draft = draft.copy(recurrence = if (option == "none") null else CalendarRecurrence(option))
                            choosingRepeat = false
                        })
                    }
                }
            }
        }
        Text("Erinnerung", style = MaterialTheme.typography.titleSmall)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
            CalendarReminders.minutes.forEach { minutes ->
                val selected = minutes in draft.reminderMinutes
                FilterChip(selected = selected, onClick = {
                    draft = draft.copy(reminderMinutes = if (selected) draft.reminderMinutes - minutes else (draft.reminderMinutes + minutes).sorted())
                }, label = { Text(CalendarReminders.text(minutes)) })
            }
        }
        OutlinedTextField(draft.notes, { draft = draft.copy(notes = it) }, label = { Text("Beschreibung") }, minLines = 3, modifier = Modifier.fillMaxWidth())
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

private fun repeatText(frequency: String): String = when (frequency) {
    "daily" -> "Täglich"
    "weekly" -> "Wöchentlich"
    "monthly" -> "Monatlich"
    "yearly" -> "Jährlich"
    else -> "Keine Wiederholung"
}
