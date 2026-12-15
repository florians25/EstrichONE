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
import androidx.compose.material.icons.filled.Link
import androidx.compose.material.icons.filled.Menu
import androidx.compose.material.icons.filled.Palette
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.ViewColumn
import androidx.compose.material.icons.filled.ViewDay
import androidx.compose.material.icons.filled.ViewWeek
import androidx.compose.material3.LocalContentColor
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
import androidx.compose.ui.zIndex
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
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
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.estrichone.core.Bauakte
import de.estrichone.core.CalendarAgenda
import de.estrichone.core.CalendarDayLayout
import de.estrichone.core.CalendarDraftException
import de.estrichone.core.CalendarEditScope
import de.estrichone.core.CalendarEntry
import de.estrichone.core.CalendarEventDetail
import de.estrichone.core.CalendarEventDraft
import de.estrichone.core.CalendarOverlayItem
import de.estrichone.core.CalendarRecurrence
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

/** Ansichten wie im Google Kalender. */
enum class CalendarMode(val title: String) { Agenda("Übersicht"), Day("Tag"), ThreeDays("3 Tage"), Week("Woche"), Month("Monat") }

private sealed interface CalendarSheet {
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
private data class SeriesQuestion(val entry: CalendarEntry, val delete: Boolean)

private val HourHeight = 56.dp
private val Gutter = 46.dp
private val monthTitle = DateTimeFormatter.ofPattern("LLLL yyyy", Dates.german)
private val shortDay = DateTimeFormatter.ofPattern("d. MMM", Dates.german)
private val monthOnly = DateTimeFormatter.ofPattern("LLLL", Dates.german)
private val monthShort = DateTimeFormatter.ofPattern("LLL", Dates.german)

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
                "kalender-monate" -> CalendarMode.Month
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
    var showsMonths by remember { mutableStateOf(scene == "kalender-monate") }
    val window = CalendarDayLayout.window(anchor)

    val desk = remember(session) { DispatchDesk(session.api, session.store.backend) }
    var plannedOffline by remember { mutableStateOf(emptyList<PlanningOutbox.Entry>()) }

    LaunchedEffect(window, reload) {
        loading = true
        val (from, to) = window
        // Sofort den gespeicherten Stand zeigen (kein Ladebildschirm), dann im Hintergrund aktualisieren.
        if (snapshot == null || snapshot?.from != from.toString()) {
            withContext(Dispatchers.IO) { agenda.instant(from, to) }?.let { snapshot = it }
        }
        plannedOffline = withContext(Dispatchers.IO) { runCatching { desk.flush() }; desk.outbox.entries() }
        snapshot = withContext(Dispatchers.IO) { agenda.load(from, to) } ?: snapshot
        pending = withContext(Dispatchers.IO) { agenda.pendingEventIds() }
        loading = false
    }

    val canPlan = snapshot?.layer("planning")?.canPlan == true

    fun planAssignment(start: LocalDateTime? = null) {
        sheet = CalendarSheet.PickSite(start ?: anchor.atTime(7, 0))
    }

    fun moveAssignment(change: PlanChange) {
        sheet = null
        scope.launch {
            when (val outcome = withContext(Dispatchers.IO) { desk.perform(change) }) {
                is PlanOutcome.Applied -> model.message("Einsatz verschoben" + outcome.warnings.firstOrNull()?.let { ". Hinweis: $it" }.orEmpty())
                PlanOutcome.Queued -> model.message(DispatchDesk.QUEUED, FeedbackKind.Info)
                is PlanOutcome.Failed -> model.error(outcome.message)
            }
            reload++
        }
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
        // Wie im Google Kalender: Erinnerung standardmäßig 30 Minuten vorher.
        sheet = CalendarSheet.Editor(CalendarEventDraft(calendarId = calendar.id, start = begin, end = begin.plusHours(1), reminderMinutes = listOf(30)), editing = false)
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
            "kalender-filter", "kalender-menue" -> sheet = CalendarSheet.Filter
            "kalender-suche" -> sheet = CalendarSheet.Search
            "kalender-termin" -> current.entries().firstOrNull { it.touches(today) && it.occurrence?.myResponse == "needsAction" }
                ?.let { sheet = CalendarSheet.Detail(it) }
            "kalender-neu" -> newEvent(today.atTime(14, 0))
            "kalender-einsatz" -> withContext(Dispatchers.IO) { session.service.bauakten() }.firstOrNull { it.number == "2026-090" }
                ?.let { sheet = CalendarSheet.PlanStaff(it, today.atTime(7, 0)) } ?: planAssignment(today.atTime(7, 0))
            else -> Unit
        }
    }

    val title = if (wide) when (mode) {
        CalendarMode.Month, CalendarMode.Agenda -> anchor.format(monthTitle).replaceFirstChar { it.uppercase() }
        CalendarMode.Day -> Dates.long(anchor, today)
        CalendarMode.ThreeDays -> "${anchor.format(shortDay)} bis ${anchor.plusDays(2).format(shortDay)}"
        CalendarMode.Week -> CalendarDayLayout.week(anchor).let { "${it.first().format(shortDay)} bis ${it.last().format(shortDay)}" }
    } else (if (anchor.year == today.year) anchor.format(monthOnly) else anchor.format(monthTitle)).replaceFirstChar { it.uppercase() }

    fun step(forward: Boolean) {
        val sign = if (forward) 1L else -1L
        anchor = when (mode) {
            CalendarMode.Day -> anchor.plusDays(sign)
            CalendarMode.ThreeDays -> anchor.plusDays(3 * sign)
            CalendarMode.Week -> anchor.plusWeeks(sign)
            CalendarMode.Month, CalendarMode.Agenda -> anchor.withDayOfMonth(1).plusMonths(sign)
        }
    }

    ScreenScaffold("Kalender", actions = {
        IconButton(onClick = { sheet = CalendarSheet.Search }) { Icon(Icons.Filled.Search, "Termine suchen") }
        // Heute: Symbol mit der heutigen Tageszahl wie im Google Kalender.
        IconButton(onClick = { anchor = today }) {
            Box(Modifier.size(24.dp).border(2.dp, LocalContentColor.current, RoundedCornerShape(5.dp)), contentAlignment = Alignment.Center) {
                Text(today.dayOfMonth.toString(), fontSize = 11.sp, lineHeight = 12.sp, fontWeight = FontWeight.Bold, maxLines = 1)
            }
        }
    }, floating = {
        if (snapshot?.writableCalendars?.isNotEmpty() == true) {
            FloatingActionButton(onClick = { newEvent() }) { Icon(Icons.Filled.Add, "Neuer Termin") }
        } else if (canPlan) {
            FloatingActionButton(onClick = { planAssignment() }) { Icon(Icons.Filled.Add, "Einsatz planen") }
        }
    }) { padding ->
        Column(Modifier.fillMaxSize().padding(top = padding.calculateTopPadding())) {
            // Kopf wie im Google Kalender: Menü (Ansichten und Kalender), Monat mit Aufklapp-Pfeil (Monatsleiste).
            Row(Modifier.fillMaxWidth().padding(horizontal = Space.xs), verticalAlignment = Alignment.CenterVertically) {
                IconButton(onClick = { sheet = CalendarSheet.Filter }) { Icon(Icons.Filled.Menu, "Ansichten und Kalender") }
                Row(Modifier.clip(RoundedCornerShape(8.dp)).clickable { showsMonths = !showsMonths }.padding(horizontal = Space.s, vertical = 6.dp)
                    .semantics { stateDescription = if (showsMonths) "Monatsauswahl offen" else "Monatsauswahl geschlossen" },
                    verticalAlignment = Alignment.CenterVertically) {
                    Text(title, style = MaterialTheme.typography.titleLarge, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Icon(if (showsMonths) Icons.Filled.ArrowDropUp else Icons.Filled.ArrowDropDown, null)
                }
                Spacer(Modifier.weight(1f))
                if (wide) {
                    IconButton(onClick = { step(false) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowLeft, "Zurück") }
                    IconButton(onClick = { step(true) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, "Weiter") }
                    Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        CalendarMode.entries.forEach { option ->
                            FilterChip(selected = mode == option, onClick = { mode = option }, label = { Text(option.title) })
                        }
                    }
                }
            }
            if (showsMonths) {
                // Monatsleiste: Monate als Chips, vor dem Januar die Jahreszahl; der gewählte Monat gefüllt.
                val first = anchor.withDayOfMonth(1)
                val months = (-6L..17L).map { first.plusMonths(it) }
                val listState = rememberLazyListState(initialFirstVisibleItemIndex = 6)
                LazyRow(state = listState, contentPadding = PaddingValues(horizontal = Space.m), horizontalArrangement = Arrangement.spacedBy(Space.s),
                    verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(bottom = Space.s)) {
                    items(months, key = { it.toString() }) { month ->
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            if (month.monthValue == 1) {
                                Text(month.year.toString(), style = MaterialTheme.typography.titleSmall, color = tones.textSecondary)
                                Spacer(Modifier.width(Space.s))
                            }
                            FilterChip(selected = month.year == anchor.year && month.month == anchor.month, onClick = {
                                anchor = if (month.year == today.year && month.month == today.month) today else month
                                showsMonths = false
                            }, label = { Text(month.format(monthShort).replaceFirstChar { it.uppercase() }, maxLines = 1) })
                        }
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
                    val known = current.entries().mapNotNull { it.overlay?.id?.lowercase() }.toSet()
                    // Ohne Verbindung geplante Einsätze: sofort sichtbar, als „wird übertragen“ markiert.
                    val planned = plannedOffline.filter { it.error == null }.mapNotNull { (it.change as? PlanChange.StaffNew)?.takeIf { c -> c.id.lowercase() !in known } }
                        .mapNotNull { CalendarPlanned.entry(it) }
                    val entries = (current.entries() + planned)
                        .map { if (it.occurrence?.eventId?.lowercase()?.let { id -> id in pending } == true) it.copy(pending = true) else it }
                    val open: (CalendarEntry) -> Unit = { sheet = CalendarSheet.Detail(it) }
                    // Wischen nach links oder rechts blättert (wie im Google Kalender), nicht in der Übersicht.
                    Box(Modifier.fillMaxSize().pointerInput(mode, anchor) {
                        if (mode == CalendarMode.Agenda) return@pointerInput
                        var total = 0f
                        detectHorizontalDragGestures(onDragStart = { total = 0f }, onDragEnd = {
                            if (kotlin.math.abs(total) > 120f) step(total < 0)
                        }) { _, delta -> total += delta }
                    }) {
                    when (mode) {
                        CalendarMode.Agenda -> CalendarAgendaList(entries, current, anchor, today, open, onLoadMore = { anchor = anchor.withDayOfMonth(1).plusMonths(1) },
                            bottom = padding.calculateBottomPadding())
                        CalendarMode.Day -> CalendarTimeGrid(listOf(anchor), entries, current, today, open, onCreate = { newEvent(it) }, onMore = { sheet = CalendarSheet.DayList(it) })
                        CalendarMode.ThreeDays -> CalendarTimeGrid((0L..2L).map { anchor.plusDays(it) }, entries, current, today, open, onCreate = { newEvent(it) }, onMore = { sheet = CalendarSheet.DayList(it) })
                        CalendarMode.Week -> CalendarTimeGrid(CalendarDayLayout.week(anchor), entries, current, today, open, onCreate = { newEvent(it) }, onMore = { sheet = CalendarSheet.DayList(it) })
                        CalendarMode.Month -> CalendarMonthGrid(anchor, entries, current, today, open,
                            onDay = { sheet = CalendarSheet.DayList(it) }, onMore = { sheet = CalendarSheet.DayList(it) })
                    }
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
                CalendarFilterSheet(current, mode, onMode = { mode = it; sheet = null },
                    onHidden = { key, hidden -> scope.launch { withContext(Dispatchers.IO) { agenda.setHidden(hidden, key) }; snapshot = withContext(Dispatchers.IO) { agenda.withLocalChanges(current) } } },
                    onFilter = { filter -> scope.launch { withContext(Dispatchers.IO) { agenda.setPlanningFilter(filter) }; snapshot = withContext(Dispatchers.IO) { agenda.withLocalChanges(current) } } },
                    onFeeds = { sheet = CalendarSheet.Feeds })
            }
        }
        CalendarSheet.Feeds -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            CalendarFeedsSheet(current?.calendars.orEmpty(), current?.layer("planning")?.available == true)
        }
        CalendarSheet.Search -> CalendarSearchDialog(scene == "kalender-suche", onClose = { sheet = null },
            search = { query -> withContext(Dispatchers.IO) { agenda.search(query, current) } }) { entry ->
            anchor = entry.start.toLocalDate()
            if (mode == CalendarMode.Month) mode = CalendarMode.Day
            sheet = CalendarSheet.Detail(entry)
        }
        is CalendarSheet.Detail -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            val editable = canPlan && open.entry.overlay?.editable == true && !open.entry.pending
            CalendarDetailSheet(open.entry,
                onMove = if (editable) ({ item: CalendarOverlayItem -> sheet = CalendarSheet.Move(item) }) else null,
                onStaffing = if (editable) ({ day: String -> sheet = null; nav.push(Route.Staffing(day)) }) else null,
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
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(Dates.long(day, today), style = MaterialTheme.typography.titleLarge, modifier = Modifier.weight(1f))
                    TextButton(onClick = { anchor = day; mode = CalendarMode.Day; sheet = null }) { Text("Tag öffnen") }
                }
                current?.holiday(day)?.let { Secondary("Feiertag: $it") }
                Spacer(Modifier.height(Space.s))
                CalendarDayLayout.sortedForDay(entries).forEach { entry ->
                    CalendarEntryRow(entry, day) { sheet = CalendarSheet.Detail(entry) }
                }
            }
        }
        is CalendarSheet.Editor -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            CalendarEditorSheet(open.draft, open.editing, current, onCancel = { sheet = null }, onSave = { save(it) },
                onPlanAssignment = if (canPlan && !open.editing) ({ start: LocalDateTime -> planAssignment(start) }) else null)
        }
        is CalendarSheet.PickSite -> BauakteQuickPicker("Einsatz planen") { picked ->
            sheet = picked?.let { CalendarSheet.PlanStaff(it, open.start) }
        }
        is CalendarSheet.PlanStaff -> StaffingQuickSheet(open.bauakte.id, listOfNotNull(open.bauakte.number, open.bauakte.title).joinToString(", "),
            QuickPlan.defaultActivity(open.bauakte.status), open.start.toLocalDate().toString(), onDismiss = { sheet = null },
            onDone = { sheet = null; reload++ }, startTime = String.format(java.util.Locale.ROOT, "%02d:%02d:00", open.start.hour, open.start.minute),
            heading = "Einsatz planen", chooseActivity = true)
        is CalendarSheet.Move -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            CalendarMoveSheet(open.item, onCancel = { sheet = null }, onMove = { moveAssignment(it) })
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

private val weekTitleDay = DateTimeFormatter.ofPattern("d. MMMM", Dates.german)

/** Wochenüberschrift der Übersicht, z. B. „14. bis 20. Dezember“. */
private fun weekTitle(monday: LocalDate): String {
    val sunday = monday.plusDays(6)
    return if (monday.month == sunday.month) "${monday.dayOfMonth}. bis ${sunday.format(weekTitleDay)}"
    else "${monday.format(weekTitleDay)} bis ${sunday.format(weekTitleDay)}"
}

/** Schrift auf der Kalenderfarbe: dunkel oder weiß, je nachdem, was nach WCAG besser lesbar ist. */
private fun CalendarEntry.textOnTint(): Color = if (CalendarContrast.prefersDarkText(color)) Color(0xFF1D1D1F) else Color.White

/**
 * Terminübersicht wie im Google Kalender: links Wochentag und Tageszahl (heute im Kreis), rechts je Termin eine farbige
 * Karte; ganztägige einzeilig, Zeittermine mit Zeit darunter. Zwischen den Wochen eine dezente Überschrift, heute eine Linie
 * für die aktuelle Uhrzeit. Leere Tage entfallen.
 */
@Composable
private fun CalendarAgendaList(entries: List<CalendarEntry>, snapshot: CalendarSnapshot, anchor: LocalDate, today: LocalDate, onOpen: (CalendarEntry) -> Unit,
                               onLoadMore: () -> Unit, bottom: Dp) {
    val start = if (anchor.month == today.month && anchor.year == today.year) today else anchor.withDayOfMonth(1)
    val end = LocalDate.parse(snapshot.to)
    val days = generateSequence(start) { it.plusDays(1) }.takeWhile { !it.isAfter(end) }
        .map { day -> day to CalendarDayLayout.sortedForDay(entries.filter { it.touches(day) }) }
        .filter { (day, list) -> list.isNotEmpty() || day == today }
        .toList()
    val now = Live.clock()
    LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(start = Space.s, end = Space.l, top = Space.xs, bottom = bottom + 96.dp)) {
        var lastWeek: LocalDate? = null
        days.forEach { (day, list) ->
            val monday = day.minusDays((day.dayOfWeek.value - 1).toLong())
            if (monday != lastWeek) {
                lastWeek = monday
                item(key = "week-$monday") {
                    Text(weekTitle(monday).uppercase(), style = MaterialTheme.typography.labelMedium, color = tones.textSecondary,
                        modifier = Modifier.padding(start = 64.dp, top = Space.l, bottom = Space.xs).semantics { heading() })
                }
            }
            item(key = "day-$day") {
                Row(Modifier.fillMaxWidth().padding(top = Space.s)) {
                    Column(Modifier.width(56.dp)) {
                        CalendarDayBadge(day, today, Modifier.align(Alignment.CenterHorizontally))
                        snapshot.holiday(day)?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = tones.danger, maxLines = 2,
                            textAlign = TextAlign.Center, modifier = Modifier.fillMaxWidth()) }
                    }
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        if (list.isEmpty()) Secondary("Nichts geplant", modifier = Modifier.padding(vertical = Space.s))
                        val nowIndex = if (day == today) list.indexOfFirst { !it.inHeader && it.start.toLocalTime().isAfter(now) }.let { if (it < 0) list.size else it } else -1
                        list.forEachIndexed { index, entry ->
                            if (index == nowIndex) CalendarNowLine()
                            CalendarAgendaCard(entry, day) { onOpen(entry) }
                        }
                        if (nowIndex == list.size && list.isNotEmpty()) CalendarNowLine()
                    }
                }
            }
        }
        item(key = "more") {
            Box(Modifier.fillMaxWidth().padding(vertical = Space.l), contentAlignment = Alignment.Center) {
                OutlinedButton(onClick = onLoadMore) { Text("Weitere Termine anzeigen") }
            }
        }
    }
}

/** Linie mit Punkt für die aktuelle Uhrzeit. */
@Composable
private fun CalendarNowLine() {
    Box(Modifier.fillMaxWidth().height(10.dp).clearAndSetSemantics { contentDescription = "Jetzt" }, contentAlignment = Alignment.CenterStart) {
        Box(Modifier.fillMaxWidth().height(2.dp).background(tones.danger))
        Box(Modifier.offset(x = (-4).dp).size(10.dp).clip(CircleShape).background(tones.danger))
    }
}

/** Karte der Übersicht: volle Kalenderfarbe, Schrift mit Kontrast; ganztägige einzeilig, sonst Titel und Zeit. */
@Composable
private fun CalendarAgendaCard(entry: CalendarEntry, day: LocalDate, onClick: () -> Unit) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    val declined = entry.occurrence?.myResponse == "declined"
    val outlined = invited || declined
    val text = if (outlined) tint else entry.textOnTint()
    val shape = RoundedCornerShape(8.dp)
    Column(Modifier.fillMaxWidth().clip(shape).background(if (outlined) tones.card else tint.copy(alpha = if (entry.isOverlay) 0.88f else 1f))
        .then(if (outlined) Modifier.border(1.5.dp, tint, shape) else Modifier)
        .clickable(onClick = onClick).padding(horizontal = Space.m, vertical = if (entry.inHeader) 6.dp else Space.s)
        .semantics(mergeDescendants = true) {}) {
        Text(entry.title, color = text, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold,
            maxLines = if (entry.inHeader) 1 else 2, overflow = TextOverflow.Ellipsis, textDecoration = if (declined) TextDecoration.LineThrough else null)
        if (!entry.inHeader || !entry.allDay) {
            if (!entry.allDay) Text(entry.timeText(day), color = text.copy(alpha = 0.9f), style = MaterialTheme.typography.bodyMedium, maxLines = 1)
            entry.subtitle?.let { Text(it, color = text.copy(alpha = 0.9f), style = MaterialTheme.typography.bodySmall, maxLines = 1, overflow = TextOverflow.Ellipsis) }
        }
        if (invited || entry.pending) Text(listOfNotNull(if (invited) "Einladung" else null, if (entry.pending) "wird übertragen" else null).joinToString(", "),
            color = text, style = MaterialTheme.typography.labelMedium)
    }
}

@Composable
private fun CalendarDayBadge(day: LocalDate, today: LocalDate, modifier: Modifier = Modifier, narrow: Boolean = false) {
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
            Text(entry.title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Medium, maxLines = 2, overflow = TextOverflow.Ellipsis)
            val details = listOfNotNull(entry.timeText(day), entry.subtitle, entry.overlay?.let { if (it.layer == "planning") "Baustellenplanung" else "Abwesenheit" },
                if (invited) "Einladung" else null, if (entry.pending) "wird übertragen" else null)
            Secondary(details.joinToString(", "), maxLines = 2)
        }
        if (entry.occurrence?.isRecurring == true) Icon(Icons.Filled.Repeat, "Serie", tint = tones.textTertiary, modifier = Modifier.size(16.dp))
    }
}

// Tag, 3 Tage, Woche

private const val BannerLanes = 3
private val LaneHeight = 22.dp

/**
 * Zeitraster wie im Google Kalender: oben Wochentag und Tageszahl, darunter ganztägige und mehrtägige Einträge als
 * durchgehende Balken (höchstens drei Zeilen, sonst „+N“), darunter die Stunden. Überschneidende Termine: fast gleichzeitige
 * nebeneinander, spätere eingerückt darüber, zu viele als „+N“ (siehe CalendarDayLayout).
 */
@Composable
private fun CalendarTimeGrid(days: List<LocalDate>, entries: List<CalendarEntry>, snapshot: CalendarSnapshot, today: LocalDate,
                             onOpen: (CalendarEntry) -> Unit, onCreate: (LocalDateTime) -> Unit, onMore: (LocalDate) -> Unit) = LimitedFontScale {
    val scroll = rememberScrollState()
    val density = LocalDensity.current
    LaunchedEffect(Unit) { scroll.scrollTo(with(density) { (HourHeight * 7).roundToPx() }) }
    Column(Modifier.fillMaxSize()) {
        Row(Modifier.fillMaxWidth().padding(end = Space.s, top = Space.xs)) {
            Spacer(Modifier.width(Gutter))
            days.forEach { day ->
                Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
                    CalendarDayBadge(day, today, narrow = days.size > 3)
                    snapshot.holiday(day)?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = tones.danger, maxLines = 1, overflow = TextOverflow.Ellipsis) }
                }
            }
        }
        CalendarBanners(days, entries.filter { entry -> entry.inHeader && days.any { entry.touches(it) } }, onOpen, onMore)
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
                    // Wie im Google Kalender: lesbare Breite, spätere Termine eingerückt darüber, der Rest als „+N“.
                    CalendarDayLayout.layout(dayEntries, day, CalendarDayLayout.maxColumns(width.value), (14f / width.value).coerceAtMost(0.2f)).forEach { placement ->
                        val top = HourHeight * (placement.startMinute / 60f)
                        val height = HourHeight * ((placement.endMinute - placement.startMinute) / 60f) - 1.dp
                        val place = Modifier.offset(x = width * placement.leadingFraction, y = top)
                            .width(width * placement.widthFraction - 1.dp).height(height)
                        if (placement.isMore) {
                            val hidden = placement.more.mapNotNull { byId[it] }
                            // „+N“ bleibt über eingerückten Terminen erreichbar.
                            CalendarMoreBlock(hidden, place.zIndex(100f)) { onMore(day) }
                        } else {
                            val entry = byId[placement.id] ?: return@forEach
                            CalendarBlock(entry, day, placement.endMinute - placement.startMinute, cascaded = placement.depth > 0, modifier = place) { onOpen(entry) }
                        }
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

/** Kopfzeile des Rasters: ganztägige und mehrtägige Einträge als durchgehende Balken. */
@Composable
private fun CalendarBanners(days: List<LocalDate>, header: List<CalendarEntry>, onOpen: (CalendarEntry) -> Unit, onMore: (LocalDate) -> Unit) {
    if (header.isEmpty()) return
    val bars = CalendarDayLayout.bars(header, days)
    val byId = header.associateBy { it.id }
    val overflowing = days.indices.map { index -> bars.any { it.first <= index && it.last >= index && it.lane >= BannerLanes } }
    val visible = bars.filter { bar -> bar.lane < BannerLanes - 1 || (bar.lane == BannerLanes - 1 && (bar.first..bar.last).none { overflowing[it] }) }
    val lanes = minOf(BannerLanes, (bars.maxOfOrNull { it.lane } ?: 0) + 1)
    BoxWithConstraints(Modifier.fillMaxWidth().height(LaneHeight * lanes + 4.dp).padding(start = Gutter, end = Space.s)) {
        val column = maxWidth / days.size
        visible.forEach { bar ->
            val entry = byId[bar.id] ?: return@forEach
            CalendarChip(entry, Modifier.offset(x = column * bar.first + 1.dp, y = LaneHeight * bar.lane).width(column * (bar.last - bar.first + 1) - 2.dp)
                .height(LaneHeight - 3.dp)) { onOpen(entry) }
        }
        days.forEachIndexed { index, day ->
            val hidden = bars.count { it.first <= index && it.last >= index } - visible.count { it.first <= index && it.last >= index }
            if (hidden > 0) {
                Text("+$hidden", style = MaterialTheme.typography.labelMedium, color = tones.textSecondary, textAlign = TextAlign.Center,
                    modifier = Modifier.offset(x = column * index, y = LaneHeight * (BannerLanes - 1)).width(column).height(LaneHeight - 3.dp)
                        .clickable { onMore(day) }.semantics { contentDescription = "$hidden weitere ganztägige Einträge" })
            }
        }
    }
}

/**
 * Bricht nur an Wortgrenzen um, nie mitten im Wort: jedes Wort ist ein eigener, nicht umbrechender Text. Passt ein Wort
 * allein nicht in die Breite, endet es mit „…“. Zeilen, die nicht in [maxLines] passen, entfallen; das nächste Wort zeigt
 * dann, wenn Platz ist, seinen Anfang mit „…“.
 */
@Composable
private fun CalendarWordWrap(words: List<String>, maxLines: Int, color: Color, decoration: TextDecoration?) {
    Layout(content = {
        words.forEach {
            Text(it, color = color, fontSize = 12.sp, lineHeight = 15.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false,
                overflow = TextOverflow.Ellipsis, textDecoration = decoration)
        }
    }) { measurables, constraints ->
        val maxWidth = constraints.maxWidth
        val space = 3.dp.roundToPx()
        val minRest = 18.dp.roundToPx()
        val rows = mutableListOf<MutableList<Pair<Int, Int>>>()
        var current = mutableListOf<Pair<Int, Int>>()
        var used = 0
        var done = false
        measurables.forEachIndexed { index, measurable ->
            if (done) return@forEachIndexed
            val width = measurable.maxIntrinsicWidth(Constraints.Infinity)
            if (current.isNotEmpty() && used + space + width > maxWidth) {
                if (rows.size + 1 >= maxLines) {
                    val rest = maxWidth - used - space
                    if (rest >= minRest) current.add(index to rest)
                    done = true
                    return@forEachIndexed
                }
                rows += current
                current = mutableListOf()
                used = 0
            }
            val fitted = minOf(width, maxWidth)
            used = if (current.isEmpty()) fitted else used + space + fitted
            current.add(index to fitted)
        }
        if (current.isNotEmpty()) rows += current
        val placed = rows.map { row -> row.map { (index, width) -> measurables[index].measure(Constraints(maxWidth = width.coerceAtLeast(0))) } }
        val lineHeight = placed.firstOrNull()?.firstOrNull()?.height ?: 0
        layout(maxWidth, lineHeight * placed.size) {
            placed.forEachIndexed { row, items ->
                var x = 0
                items.forEach { placeable ->
                    placeable.placeRelative(x, row * lineHeight)
                    x += placeable.width + space
                }
            }
        }
    }
}

/**
 * Termin im Raster: volle Kalenderfarbe, Titel fett oben links in Kontrastschrift. Kurze Termine als eine Zeile
 * „Titel, 9:00“; längere mit Titel (Umbruch nur an Wortgrenzen), darunter „9:00 bis 10:30“ und, wenn Platz ist, der Ort.
 * Unter 24 dp Breite nur die Farbe. Eingerückt darübergelegte Termine haben einen dünnen Rand in Hintergrundfarbe.
 * Der vollständige Text steht im Detail und für TalkBack.
 */
@Composable
private fun CalendarBlock(entry: CalendarEntry, day: LocalDate, minutes: Int, cascaded: Boolean, modifier: Modifier, onClick: () -> Unit) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    val declined = entry.occurrence?.myResponse == "declined"
    val outlined = invited || declined
    val shape = RoundedCornerShape(6.dp)
    val text = if (outlined) tint else entry.textOnTint()
    val decoration = if (declined) TextDecoration.LineThrough else null
    val lineHeight = with(LocalDensity.current) { 15.sp.toDp() }
    BoxWithConstraints(modifier.clip(shape)
        .background(if (outlined) tones.card else tint.copy(alpha = if (entry.isOverlay) 0.88f else 1f))
        .then(when {
            outlined -> Modifier.border(BorderStroke(1.5.dp, tint), shape)
            cascaded -> Modifier.border(BorderStroke(1.dp, tones.card), shape)
            else -> Modifier
        })
        .clickable(onClick = onClick)
        .clearAndSetSemantics { contentDescription = listOfNotNull(entry.title, entry.timeText(day), entry.subtitle).joinToString(", ") }) {
        val width = maxWidth
        val rows = ((maxHeight - 4.dp) / lineHeight).toInt().coerceAtLeast(1)
        val single = CalendarDayLayout.textLines(minutes) == 1 || rows < 2
        val padding = if (width < 50.dp) 3.dp else 5.dp
        when {
            width < CalendarDayLayout.COLOR_ONLY_WIDTH.dp -> Unit
            single -> Text(
                buildAnnotatedString {
                    withStyle(SpanStyle(fontWeight = FontWeight.SemiBold)) { append(entry.title) }
                    if (width >= 70.dp) append(", ${entry.start.toLocalTime()}")
                },
                color = text, fontSize = 12.sp, lineHeight = 15.sp, maxLines = 1, softWrap = false, overflow = TextOverflow.Ellipsis,
                textDecoration = decoration, modifier = Modifier.padding(horizontal = padding, vertical = 1.dp),
            )
            else -> Column(Modifier.padding(horizontal = padding, vertical = 2.dp)) {
                val showTime = width >= 44.dp
                val showSubtitle = showTime && CalendarDayLayout.textLines(minutes) >= 3 && entry.subtitle != null && rows >= 4
                val titleRows = (rows - (if (showTime) 1 else 0) - (if (showSubtitle) 1 else 0)).coerceAtLeast(1)
                CalendarWordWrap(entry.title.split(' ').filter { it.isNotBlank() }, titleRows, text, decoration)
                if (showTime) Text(entry.timeText(day), color = text.copy(alpha = 0.9f), fontSize = 11.sp, lineHeight = 15.sp, maxLines = 1, softWrap = false,
                    overflow = TextOverflow.Ellipsis)
                if (showSubtitle) Text(entry.subtitle.orEmpty(), color = text.copy(alpha = 0.9f), fontSize = 11.sp, lineHeight = 15.sp, maxLines = 1,
                    softWrap = false, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

/** Sammelkachel „+N“ für Termine, die nicht mehr lesbar nebeneinander passen; Tippen zeigt alle Termine des Tages. */
@Composable
private fun CalendarMoreBlock(hidden: List<CalendarEntry>, modifier: Modifier, onClick: () -> Unit) {
    val shape = RoundedCornerShape(6.dp)
    Box(modifier.clip(shape).background(tones.fillStrong).border(1.dp, tones.separator, shape).clickable(onClick = onClick)
        .clearAndSetSemantics { contentDescription = "${hidden.size} weitere Termine: ${hidden.joinToString(", ") { it.title }}" }
        .padding(top = 3.dp), contentAlignment = Alignment.TopCenter) {
        Text("+${hidden.size}", fontSize = 12.sp, lineHeight = 15.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false,
            color = MaterialTheme.colorScheme.onSurface)
    }
}

/** Große Systemschrift: Raster und Monat bleiben lesbar (höchstens 130 %); voller Text im Detail und für TalkBack. */
@Composable
private fun LimitedFontScale(content: @Composable () -> Unit) {
    val density = LocalDensity.current
    CompositionLocalProvider(LocalDensity provides Density(density.density, density.fontScale.coerceAtMost(1.3f)), content = content)
}

/** Einzeiliger Chip bzw. Balken (Monat, Kopfzeile): volle Kalenderfarbe, Text am Rand abgeschnitten statt umbrochen. */
@Composable
private fun CalendarChip(entry: CalendarEntry, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val tint = entry.tint()
    val invited = entry.occurrence?.myResponse == "needsAction"
    val shape = RoundedCornerShape(4.dp)
    Box(modifier.clip(shape).background(if (invited) tones.card else tint.copy(alpha = if (entry.isOverlay) 0.88f else 1f))
        .then(if (invited) Modifier.border(1.dp, tint, shape) else Modifier)
        .clickable(onClick = onClick).clearAndSetSemantics { contentDescription = entry.title }
        .padding(horizontal = 4.dp), contentAlignment = Alignment.CenterStart) {
        Text(entry.title, color = if (invited) tint else entry.textOnTint(), fontSize = 11.sp, lineHeight = 14.sp, fontWeight = FontWeight.SemiBold,
            maxLines = 1, softWrap = false, overflow = TextOverflow.Clip)
    }
}

// Monat

/**
 * Monatsraster wie im Google Kalender: mehrtägige Einträge als durchgehende Balken je Woche, Einzeltermine als einzeilige
 * farbige Chips (am Rand abgeschnitten, nie umbrochen), bei Überlauf „+N“. Heute als gefüllter Kreis.
 */
@Composable
private fun CalendarMonthGrid(anchor: LocalDate, entries: List<CalendarEntry>, snapshot: CalendarSnapshot, today: LocalDate,
                              onOpen: (CalendarEntry) -> Unit, onDay: (LocalDate) -> Unit, onMore: (LocalDate) -> Unit) = LimitedFontScale {
    val days = CalendarGrid.monthDays(anchor)
    Column(Modifier.fillMaxSize().padding(bottom = Space.s)) {
        Row(Modifier.fillMaxWidth()) {
            listOf("M", "D", "M", "D", "F", "S", "S").forEach {
                Text(it, Modifier.weight(1f).padding(vertical = 4.dp).clearAndSetSemantics {}, style = MaterialTheme.typography.labelMedium,
                    color = tones.textSecondary, textAlign = TextAlign.Center)
            }
        }
        BoxWithConstraints(Modifier.fillMaxSize()) {
            val cellHeight = maxHeight / 6
            val column = maxWidth / 7
            val dayHeader = 24.dp
            val lane = 18.dp
            val capacity = ((cellHeight - dayHeader) / lane).toInt().coerceAtLeast(1)
            Column {
                days.chunked(7).forEach { week ->
                    val weekEntries = entries.filter { entry -> week.any { entry.touches(it) } }
                    val bars = CalendarDayLayout.bars(weekEntries, week)
                    val byId = weekEntries.associateBy { it.id }
                    val overflowing = week.indices.map { index -> bars.any { it.first <= index && it.last >= index && it.lane >= capacity } }
                    val visible = bars.filter { bar -> bar.lane < capacity - 1 || (bar.lane == capacity - 1 && (bar.first..bar.last).none { overflowing[it] }) }
                    Box(Modifier.fillMaxWidth().height(cellHeight).clip(RoundedCornerShape(0.dp))) {
                        Row(Modifier.fillMaxSize()) {
                            week.forEach { day ->
                                val inMonth = day.month == anchor.month
                                val isToday = day == today
                                Box(Modifier.weight(1f).fillMaxHeight().border(0.5.dp, tones.separator).background(if (inMonth) tones.card else tones.fill)
                                    .clickable { onDay(day) }.semantics { contentDescription = Dates.long(day, today) }, contentAlignment = Alignment.TopCenter) {
                                    Box(Modifier.padding(top = 2.dp).size(20.dp).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent),
                                        contentAlignment = Alignment.Center) {
                                        Text(day.dayOfMonth.toString(), fontSize = 11.sp, maxLines = 1,
                                            color = when {
                                                isToday -> MaterialTheme.colorScheme.onPrimary
                                                snapshot.holiday(day) != null -> tones.danger
                                                inMonth -> MaterialTheme.colorScheme.onSurface
                                                else -> tones.textTertiary
                                            })
                                    }
                                }
                            }
                        }
                        visible.forEach { bar ->
                            val entry = byId[bar.id] ?: return@forEach
                            CalendarChip(entry, Modifier.offset(x = column * bar.first + 1.dp, y = dayHeader + lane * bar.lane)
                                .width(column * (bar.last - bar.first + 1) - 2.dp).height(lane - 2.dp)) { onOpen(entry) }
                        }
                        week.forEachIndexed { index, day ->
                            val hidden = bars.count { it.first <= index && it.last >= index } - visible.count { it.first <= index && it.last >= index }
                            if (hidden > 0) {
                                Text("+$hidden", fontSize = 11.sp, lineHeight = 14.sp, color = tones.textSecondary, fontWeight = FontWeight.SemiBold,
                                    textAlign = TextAlign.Center, maxLines = 1,
                                    modifier = Modifier.offset(x = column * index, y = dayHeader + lane * (capacity - 1)).width(column).height(lane - 2.dp)
                                        .clickable { onMore(day) }.semantics { contentDescription = "$hidden weitere Termine" })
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
private fun CalendarFilterSheet(snapshot: CalendarSnapshot, mode: CalendarMode, onMode: (CalendarMode) -> Unit, onHidden: (String, Boolean) -> Unit,
                                onFilter: (String) -> Unit, onFeeds: () -> Unit) {
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp)) {
        Text("Ansichten und Kalender", style = MaterialTheme.typography.titleLarge)
        // Ansichten wie im Seitenmenü des Google Kalenders.
        Column(Modifier.padding(vertical = Space.s)) {
            CalendarMode.entries.forEach { option ->
                val selected = option == mode
                Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(24.dp))
                    .background(if (selected) MaterialTheme.colorScheme.secondaryContainer else Color.Transparent)
                    .clickable { onMode(option) }.padding(horizontal = Space.m, vertical = Space.m)
                    .semantics { this.selected = selected }, verticalAlignment = Alignment.CenterVertically) {
                    Icon(when (option) {
                        CalendarMode.Agenda -> Icons.AutoMirrored.Filled.ViewList
                        CalendarMode.Day -> Icons.Filled.ViewDay
                        CalendarMode.ThreeDays -> Icons.Filled.ViewColumn
                        CalendarMode.Week -> Icons.Filled.ViewWeek
                        CalendarMode.Month -> Icons.Filled.CalendarViewMonth
                    }, null, tint = if (selected) MaterialTheme.colorScheme.onSecondaryContainer else tones.textSecondary)
                    Spacer(Modifier.width(Space.l))
                    Text(if (option == CalendarMode.Agenda) "Terminübersicht" else option.title, style = MaterialTheme.typography.bodyLarge,
                        fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Normal,
                        color = if (selected) MaterialTheme.colorScheme.onSecondaryContainer else MaterialTheme.colorScheme.onSurface)
                }
            }
        }
        HorizontalDivider(color = tones.separator)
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
private fun CalendarDetailSheet(
    entry: CalendarEntry, onBauakte: (String) -> Unit, onRespond: (CalendarResponseChoice) -> Unit, onEdit: () -> Unit, onDelete: () -> Unit,
    onMove: ((CalendarOverlayItem) -> Unit)? = null, onStaffing: ((String) -> Unit)? = null,
) {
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
        occurrence?.categoryName?.let { DetailLine(Icons.AutoMirrored.Filled.Label, "Kategorie: $it") }
        occurrence?.location?.let { DetailLine(Icons.Filled.LocationOn, it) }
        if (occurrence?.isRecurring == true) DetailLine(Icons.Filled.Repeat, "Serientermin")
        occurrence?.reminderMinutes?.takeIf { it.isNotEmpty() }?.let { list ->
            DetailLine(Icons.Filled.Notifications, list.sorted().joinToString(", ") { CalendarReminders.text(it) })
        }
        occurrence?.description?.let { Secondary(it) }
        if (item != null) {
            DetailLine(Icons.Filled.Event, when {
                item.layer != "planning" -> "Abwesenheit (nur lesen)"
                onMove != null -> "Einsatz der Baustellenplanung"
                else -> "Baustellenplanung (nur lesen)"
            })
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
        if (item != null && (onMove != null || onStaffing != null)) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), modifier = Modifier.padding(top = Space.s)) {
                onMove?.let { move -> OutlinedButton(onClick = { move(item) }, modifier = Modifier.testTag("calendarMoveAssignment")) { Text("Verschieben") } }
                onStaffing?.let { open -> OutlinedButton(onClick = { open(item.day) }) { Text("Tagesbesetzung bearbeiten") } }
            }
        }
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
/**
 * Suche als Vollbild wie im Google Kalender: Zurück und Suchfeld oben, Tastatur sofort offen, Treffer als Terminliste
 * (mit Verbindung über den Server, sonst im gespeicherten Zeitraum).
 */
@Composable
private fun CalendarSearchDialog(demo: Boolean, onClose: () -> Unit, search: suspend (String) -> List<CalendarEntry>, onOpen: (CalendarEntry) -> Unit) {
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
                    found.orEmpty().groupBy { it.start.toLocalDate() }.toSortedMap().forEach { (day, list) ->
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
 * fokussiert), Art als Chips, Ganztägig, Beginn und Ende mit Datum links und Uhrzeit rechts, „Weitere Optionen“, darunter
 * Zeilen mit Symbol für Teilnehmer, Ort, Erinnerungen (Standard 30 Minuten vorher), Farbe und Beschreibung.
 */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun CalendarEditorSheet(
    initial: CalendarEventDraft, editing: Boolean, snapshot: CalendarSnapshot?, onCancel: () -> Unit, onSave: (CalendarEventDraft) -> Unit,
    onPlanAssignment: ((LocalDateTime) -> Unit)? = null,
) {
    var draft by remember(initial) { mutableStateOf(initial) }
    var choosingCalendar by remember { mutableStateOf(false) }
    var choosingRepeat by remember { mutableStateOf(false) }
    var choosingReminder by remember { mutableStateOf(false) }
    var choosingCategory by remember { mutableStateOf(false) }
    var showsMore by remember { mutableStateOf(editing) }
    var pickingDate by remember { mutableStateOf<Boolean?>(null) }
    var pickingTime by remember { mutableStateOf<Boolean?>(null) }
    val calendars = snapshot?.writableCalendars.orEmpty()
    val calendar = calendars.firstOrNull { it.id.equals(draft.calendarId, ignoreCase = true) }
    val singleOfSeries = draft.seriesId != null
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
            if (!singleOfSeries) EditorLine(Icons.Filled.Repeat) {
                Box(Modifier.weight(1f)) {
                    Text(repeatText(draft.recurrence?.frequency ?: "none"), style = MaterialTheme.typography.bodyLarge,
                        modifier = Modifier.clickable { choosingRepeat = true }.padding(vertical = Space.s))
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
            EditorLine(Icons.Filled.Lock) {
                Text("Privat", Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
                Switch(draft.kind == "private", { draft = draft.copy(kind = if (it) "private" else "appointment") })
            }
        }
        HorizontalDivider(color = tones.separator)
        EditorLine(Icons.Filled.Groups) {
            Secondary(if (draft.participantUserIds.isEmpty() && draft.externalAttendees.isEmpty()) "Teilnehmer und Einladungen per E-Mail in der Weboberfläche"
                else "${draft.participantUserIds.size + draft.externalAttendees.size} Teilnehmer, Pflege in der Weboberfläche")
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

private fun repeatText(frequency: String): String = when (frequency) {
    "daily" -> "Täglich"
    "weekly" -> "Wöchentlich"
    "monthly" -> "Monatlich"
    "yearly" -> "Jährlich"
    else -> "Keine Wiederholung"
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
private fun CalendarMoveSheet(item: CalendarOverlayItem, onCancel: () -> Unit, onMove: (PlanChange) -> Unit) {
    var day by remember(item) { mutableStateOf(de.estrichone.core.ApiDate.day(item.day) ?: LocalDate.now(Dates.zone)) }
    var hasTime by remember(item) { mutableStateOf(item.startTime != null) }
    var start by remember(item) { mutableStateOf(item.startTime?.let { runCatching { LocalTime.parse(it) }.getOrNull() } ?: LocalTime.of(7, 0)) }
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
