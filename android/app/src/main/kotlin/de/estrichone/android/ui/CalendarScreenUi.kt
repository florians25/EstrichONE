package de.estrichone.android.ui

import android.content.Context
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.calculateZoom
import androidx.compose.foundation.gestures.detectDragGesturesAfterLongPress
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.pager.HorizontalPager
import androidx.compose.foundation.pager.PagerState
import androidx.compose.foundation.pager.rememberPagerState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.automirrored.filled.ViewList
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.CalendarViewMonth
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.FilterList
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.ViewColumn
import androidx.compose.material.icons.filled.ViewDay
import androidx.compose.material.icons.filled.ViewWeek
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FloatingActionButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.VerticalDivider
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.CustomAccessibilityAction
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.customActions
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.zIndex
import de.estrichone.core.CalendarAgenda
import de.estrichone.core.CalendarDayLayout
import de.estrichone.core.CalendarGridMath
import de.estrichone.core.uniqueEntries
import de.estrichone.core.visibleBars
import de.estrichone.core.CalendarDraftException
import de.estrichone.core.CalendarEditScope
import de.estrichone.core.CalendarEntry
import de.estrichone.core.CalendarEventDetail
import de.estrichone.core.CalendarEventDraft
import de.estrichone.core.CalendarAgendaFeed
import de.estrichone.core.CalendarOverlayItem
import de.estrichone.core.CalendarPaging
import de.estrichone.core.CalendarPhone
import androidx.compose.material.icons.filled.Folder
import de.estrichone.core.CalendarSnapshot
import de.estrichone.core.Dates
import de.estrichone.core.DispatchDesk
import de.estrichone.core.FeedbackKind
import de.estrichone.core.PlanChange
import de.estrichone.core.PlanOutcome
import de.estrichone.core.PlanningOutbox
import de.estrichone.core.QuickPlan
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit
import kotlin.math.abs

private val monthYear = DateTimeFormatter.ofPattern("LLLL yyyy", Dates.german)
private val monthName = DateTimeFormatter.ofPattern("LLLL", Dates.german)
private val shortDate = DateTimeFormatter.ofPattern("d. MMM", Dates.german)
private val dayMonthLong = DateTimeFormatter.ofPattern("d. MMMM", Dates.german)
private val weekdayDayMonth = DateTimeFormatter.ofPattern("EEEE, d. MMMM", Dates.german)
private val weekdayName = DateTimeFormatter.ofPattern("EEEE", Dates.german)
private val clock = DateTimeFormatter.ofPattern("HH:mm")
private val GridGutter = 46.dp
private const val BannerLaneLimit = 3
private val BannerLane = 22.dp

/** Mitte der Blätterseiten: davor und danach je 5000 Zeiträume (praktisch unbegrenzt). */
private const val PagerCenter = 5000
private const val PagerCount = 10001

/** Raster beim Ziehen: 15 Minuten. */
private const val SnapMinutes = 15

private fun String.capitalized() = replaceFirstChar { it.uppercase() }

/** Ergebnis der Berechnung abseits des Hauptthreads. */
private data class CalendarBuilt(
    val snapshot: CalendarSnapshot? = null,
    val entries: List<CalendarEntry> = emptyList(),
    val rows: List<CalendarAgendaFeed.Row> = emptyList(),
    val marked: Set<LocalDate> = emptySet(),
)

/** „Rückgängig“ nach dem Verschieben. */
private class CalendarUndo(val text: String, val action: () -> Unit)

/**
 * Kalender (wie CalendarView auf iOS): eine kompakte Kopfzeile (Monat mit aufklappbarer Monatsübersicht, Suche, Heute,
 * Ansicht), darunter Liste, Tag, 3 Tage, Woche oder Monat. Beim Öffnen immer heute, sofort mit dem gespeicherten
 * Stand; der aktuelle kommt still im Hintergrund nach (dünner Balken). Die zuletzt gewählte Ansicht bleibt erhalten.
 *
 * Wischen folgt dem Finger und rastet auf den nächsten Zeitraum ein (Nachbarzeiträume sind schon gezeichnet). Antippen eines
 * freien Felds zeigt sofort einen Platzhalter und darunter das kurze Anlegen; langes Drücken auf einen Termin hebt ihn an
 * und verschiebt ihn (15-Minuten-Schritte, in der Woche auch auf andere Tage), der Griff unten ändert die Dauer. Alles
 * erscheint sofort und geht über die Outbox; schlägt es fehl, springt der Termin zurück. [scene] nur für Screenshots.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CalendarScreen(scene: String? = null) {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    val prefs = remember { context.getSharedPreferences("calendar", Context.MODE_PRIVATE) }
    val agenda = remember(session) { CalendarAgenda(session.store, session.api) }
    val desk = remember(session) { DispatchDesk(session.api, session.store.backend) }
    val wide = LocalConfiguration.current.screenWidthDp >= 840
    val today = remember { LocalDate.now(Dates.zone) }

    var mode by remember {
        mutableStateOf(
            when (scene) {
                "kalender-woche", "kalender-verschieben" -> CalendarMode.Week
                "kalender-monat", "kalender-monat-leer" -> CalendarMode.Month
                "kalender-tag", "kalender-platzhalter" -> CalendarMode.Day
                "kalender-3tage" -> CalendarMode.ThreeDays
                "kalender-liste", "kalender-monate" -> CalendarMode.Agenda
                null -> CalendarMode.restore(prefs.getString("mode", null), wide)
                else -> if (wide) CalendarMode.Week else CalendarMode.Agenda
            },
        )
    }
    fun chooseMode(value: CalendarMode) {
        mode = value
        if (scene == null) prefs.edit().putString("mode", value.kind.stored).apply()
    }
    var hourHeight by remember { mutableFloatStateOf(CalendarGridMath.clampedHourHeight(prefs.getFloat("hourHeight", CalendarGridMath.DEFAULT_HOUR_HEIGHT))) }

    var anchor by remember { mutableStateOf(today) }
    var selectedDay by remember { mutableStateOf(today) }
    val pages = remember { mutableStateMapOf<LocalDate, CalendarSnapshot>() }
    val loadingPages = remember { HashSet<LocalDate>() }
    var pagesVersion by remember { mutableIntStateOf(0) }
    var refreshing by remember { mutableIntStateOf(0) }
    var loaded by remember { mutableStateOf(false) }
    var pending by remember { mutableStateOf(emptySet<String>()) }
    var plannedOffline by remember { mutableStateOf(emptyList<PlanningOutbox.Entry>()) }
    var agendaFirst by remember { mutableStateOf(CalendarPaging.page(today).minusMonths(1)) }
    var agendaLast by remember { mutableStateOf(CalendarPaging.page(today).plusMonths(1)) }
    var agendaJump by remember { mutableStateOf<Pair<LocalDate, Long>?>(today to 0L) }
    var built by remember { mutableStateOf(CalendarBuilt()) }
    /** Optimistisch verschobene Termine (bis der gespeicherte Stand nachzieht). */
    val moved = remember { mutableStateMapOf<String, Pair<LocalDateTime, LocalDateTime>>() }

    var sheet by remember { mutableStateOf<CalendarSheet?>(null) }
    var question by remember { mutableStateOf<SeriesQuestion?>(null) }
    var quickDraft by remember { mutableStateOf<CalendarEventDraft?>(null) }
    var undo by remember { mutableStateOf<CalendarUndo?>(null) }
    var reload by remember { mutableIntStateOf(0) }
    var sceneShown by remember { mutableStateOf(false) }
    var showsMonths by remember { mutableStateOf(scene == "kalender-monate") }
    var showsMenu by remember { mutableStateOf(false) }
    var sidebar by remember { mutableStateOf(prefs.getBoolean("sidebar", true)) }
    val agendaList = rememberLazyListState()

    // Laden: monatsweise, sofort aus dem Speicher, dann still vom Server.
    suspend fun refresh(list: List<LocalDate>) {
        refreshing++
        try {
            plannedOffline = withContext(Dispatchers.IO) { runCatching { desk.flush() }; desk.outbox.entries() }
            for (page in list) {
                val (from, to) = CalendarPaging.range(page)
                withContext(Dispatchers.IO) { agenda.load(from, to) }?.let { pages[page] = it }
            }
            pending = withContext(Dispatchers.IO) { agenda.pendingEventIds() }
            pagesVersion++
        } finally {
            refreshing--
            loaded = true
        }
    }

    suspend fun loadInstant(list: List<LocalDate>) {
        for (page in list) {
            if (pages.containsKey(page)) continue
            val (from, to) = CalendarPaging.range(page)
            withContext(Dispatchers.IO) { agenda.instant(from, to) }?.let { pages[page] = it }
        }
        pagesVersion++
    }

    fun ensure(list: List<LocalDate>) {
        val missing = list.filter { !pages.containsKey(it) && loadingPages.add(it) }
        if (missing.isEmpty()) return
        scope.launch {
            try {
                loadInstant(missing)
                refresh(missing)
            } finally {
                loadingPages.removeAll(missing.toSet())
            }
        }
    }

    fun agendaPages(): List<LocalDate> = generateSequence(agendaFirst) { it.plusMonths(1) }.takeWhile { !it.isAfter(agendaLast) }.toList()

    val step = when (mode) {
        CalendarMode.Day -> 1L
        CalendarMode.ThreeDays -> 3L
        else -> 7L
    }
    val firstDay = if (mode == CalendarMode.Week) anchor.minusDays((anchor.dayOfWeek.value - 1).toLong()) else anchor
    val visibleDays = when (mode) {
        CalendarMode.Day -> listOf(anchor)
        CalendarMode.ThreeDays -> (0L..2L).map { anchor.plusDays(it) }
        CalendarMode.Week -> CalendarDayLayout.week(anchor)
        else -> emptyList()
    }
    val needed = when (mode) {
        CalendarMode.Agenda -> emptyList()
        // Nachbarmonate gleich mit: beim Wischen steht nichts leer da.
        CalendarMode.Month -> listOf(0L, 1L, -1L).map { CalendarPaging.page(anchor).plusMonths(it) }
        else -> listOf(firstDay.minusDays(step), firstDay, firstDay.plusDays(step * 2 - 1)).map { CalendarPaging.page(it) }.distinct()
    }

    fun relevantPages() = if (mode == CalendarMode.Agenda) agendaPages() else needed

    LaunchedEffect(Unit) { ensure(CalendarPaging.initialPages(today)) }
    LaunchedEffect(needed) { ensure(needed) }
    LaunchedEffect(reload) { if (reload > 0) refresh(relevantPages()) }

    // Einträge, Zeilen der Übersicht und markierte Tage abseits des Hauptthreads.
    LaunchedEffect(pagesVersion, pending, plannedOffline, agendaFirst, agendaLast, moved.toMap()) {
        val all = pages.values.toList()
        val pendingIds = pending
        val planned = plannedOffline
        val span = CalendarPaging.span(setOf(agendaFirst, agendaLast))
        val overrides = moved.toMap()
        built = withContext(Dispatchers.Default) {
            val merged = CalendarPaging.merge(all) ?: return@withContext CalendarBuilt()
            val known = merged.entries().mapNotNull { it.overlay?.id?.lowercase() }.toSet()
            val offline = planned.filter { it.error == null }.mapNotNull { (it.change as? PlanChange.StaffNew)?.takeIf { c -> c.id.lowercase() !in known } }
                .mapNotNull { CalendarPlanned.entry(it) }
            // Jede Kennung nur einmal: doppelte Schlüssel lassen die Listen abstürzen.
            val entries = (merged.entries() + offline).uniqueEntries().map { entry ->
                val withPending = if (entry.occurrence?.eventId?.lowercase()?.let { id -> id in pendingIds } == true) entry.copy(pending = true) else entry
                overrides[entry.id]?.let { (start, end) -> withPending.copy(start = start, end = end) } ?: withPending
            }
            val rows = span?.let { (from, to) -> CalendarAgendaFeed.rows(entries, from, to, today) }.orEmpty()
            CalendarBuilt(merged, entries, rows, entries.map { it.start.toLocalDate() }.toSet())
        }
    }

    fun extendAgenda(direction: Int) {
        val page = if (direction < 0) agendaFirst.minusMonths(1) else agendaLast.plusMonths(1)
        if (page in loadingPages || abs(ChronoUnit.MONTHS.between(CalendarPaging.page(today), page)) > 24) return
        loadingPages.add(page)
        scope.launch {
            try {
                loadInstant(listOf(page))
                if (direction < 0) agendaFirst = page else agendaLast = page
                refresh(listOf(page))
            } finally {
                loadingPages.remove(page)
            }
        }
    }

    /** Übersicht zu einem Tag: Monat davor bis danach laden, dann animiert dorthin. */
    fun showInAgenda(day: LocalDate) {
        val page = CalendarPaging.page(day)
        if (page.isBefore(agendaFirst) || page.isAfter(agendaLast)) {
            agendaFirst = page.minusMonths(1)
            agendaLast = page.plusMonths(1)
            ensure(listOf(page, page.plusMonths(1), page.minusMonths(1)))
        }
        agendaJump = day to System.nanoTime()
    }

    fun pick(day: LocalDate) {
        anchor = day
        selectedDay = day
        if (!wide) showsMonths = false
        if (mode == CalendarMode.Agenda) showInAgenda(day)
    }

    val current = built.snapshot
    val canPlan = current?.layer("planning")?.canPlan == true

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

    /** Ungesendete Änderungen sofort zeigen, dann senden und den Serverstand holen. */
    fun refreshLocal() {
        scope.launch {
            for (page in pages.keys.toList()) {
                val snapshot = pages[page] ?: continue
                pages[page] = withContext(Dispatchers.IO) { agenda.withLocalChanges(snapshot) }
            }
            pending = withContext(Dispatchers.IO) { agenda.pendingEventIds() }
            pagesVersion++
            session.synchronizeNow()
            delay(1500)
            reload++
        }
    }

    fun newEvent(start: LocalDateTime? = null) {
        val calendar = current?.writableCalendars?.firstOrNull()
        if (calendar == null) {
            model.error("Kein Kalender, in den Sie eintragen dürfen.")
            return
        }
        val begin = start ?: CalendarGrid.nextSlot(if (mode == CalendarMode.Month) selectedDay else anchor)
        // Blatt schon offen: anderes Feld angetippt, der Platzhalter springt dorthin (Eingaben bleiben).
        quickDraft = quickDraft?.let { draft ->
            val minutes = ChronoUnit.MINUTES.between(draft.start, draft.end).coerceAtLeast(30)
            draft.copy(start = begin, end = begin.plusMinutes(minutes))
        } ?: CalendarEventDraft(calendarId = calendar.id, start = begin, end = begin.plusHours(1), reminderMinutes = listOf(30))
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
        quickDraft = null
        model.message("Termin gespeichert")
        refreshLocal()
    }

    /** Termin im Raster verschoben: sofort an der neuen Stelle, gespeichert über die Outbox; Fehler setzen ihn zurück. */
    fun moveEntry(entry: CalendarEntry, start: LocalDateTime, end: LocalDateTime, isUndo: Boolean = false) {
        val occurrence = entry.occurrence ?: return
        val original = entry.start to entry.end
        moved[entry.id] = start to end
        scope.launch {
            val detail = withContext(Dispatchers.IO) { agenda.detail(occurrence.eventId) }
                ?: if (occurrence.eventId.lowercase() in pending) CalendarEventDetail.of(occurrence) else null
            if (detail == null) {
                moved.remove(entry.id)
                model.message("Ohne Verbindung lässt sich dieser Termin nicht verschieben. Öffnen Sie ihn einmal mit Verbindung.", FeedbackKind.Warning)
                return@launch
            }
            val editScope = if (occurrence.isRecurring) CalendarEditScope.Occurrence else CalendarEditScope.Series
            try {
                agenda.save(CalendarEventDraft.editing(detail, occurrence, editScope).copy(start = start, end = end))
            } catch (e: CalendarDraftException) {
                moved.remove(entry.id)
                model.error(e.message ?: "Der Termin konnte nicht verschoben werden.")
                return@launch
            }
            if (!isUndo && !occurrence.isRecurring) {
                undo = CalendarUndo("Verschoben auf ${Dates.weekdayShort(start.toLocalDate())} ${start.format(clock)}") {
                    moveEntry(entry.copy(start = start, end = end), original.first, original.second, isUndo = true)
                }
            }
            for (page in pages.keys.toList()) {
                val snapshot = pages[page] ?: continue
                pages[page] = withContext(Dispatchers.IO) { agenda.withLocalChanges(snapshot) }
            }
            pending = withContext(Dispatchers.IO) { agenda.pendingEventIds() }
            moved.remove(entry.id)
            pagesVersion++
            session.synchronizeNow()
            delay(1500)
            reload++
        }
    }

    LaunchedEffect(undo) {
        if (undo != null) {
            delay(6000)
            undo = null
        }
    }

    // Screenshots: Zustand herstellen, sobald der Kalender geladen ist.
    LaunchedEffect(current) {
        val snapshot = current ?: return@LaunchedEffect
        if (scene == null || sceneShown) return@LaunchedEffect
        sceneShown = true
        delay(300)
        when (scene) {
            "kalender-filter", "kalender-menue" -> sheet = CalendarSheet.Filter
            "kalender-suche" -> sheet = CalendarSheet.Search
            "kalender-termin", "kalender-detail" -> snapshot.entries().firstOrNull { it.touches(today) && it.occurrence?.myResponse == "needsAction" }
                ?.let { sheet = CalendarSheet.Detail(it) }
            "kalender-neu" -> {
                newEvent(CalendarGrid.nextSlot(today))
                quickDraft = quickDraft?.copy(title = "Aufmaß Wohnanlage")
            }
            "kalender-monat-leer" -> (2L until 40L).map { today.plusDays(it) }
                .firstOrNull { day -> day.month == today.month && snapshot.entries().none { it.touches(day) } }?.let { selectedDay = it }
            "kalender-platzhalter" -> {
                newEvent(today.atTime(16, 30))
                quickDraft = quickDraft?.copy(title = "Aufmaß Wohnanlage")
            }
            "kalender-einsatz" -> withContext(Dispatchers.IO) { session.service.bauakten() }.firstOrNull { it.number == "2026-090" }
                ?.let { sheet = CalendarSheet.PlanStaff(it, today.atTime(7, 0)) } ?: planAssignment(today.atTime(7, 0))
            else -> Unit
        }
    }

    val titleDay = when (mode) {
        CalendarMode.Day, CalendarMode.ThreeDays, CalendarMode.Week -> firstDay
        else -> anchor
    }
    val title = if (wide && mode == CalendarMode.Day) Dates.long(anchor, today)
    else if (wide && (mode == CalendarMode.Week || mode == CalendarMode.ThreeDays)) "${visibleDays.first().format(shortDate)} bis ${visibleDays.last().format(shortDate)}"
    else (if (titleDay.year == today.year) titleDay.format(monthName) else titleDay.format(monthYear)).capitalized()
    val showsSidebar = wide && sidebar

    ScreenScaffold(title, onTitleClick = { if (!showsSidebar) showsMonths = !showsMonths }, titleTrailing = {
        if (!showsSidebar) Icon(Icons.Filled.ArrowDropDown, if (showsMonths) "Monatsübersicht schließen" else "Monatsübersicht öffnen",
            Modifier.graphicsLayer { rotationZ = if (showsMonths) 180f else 0f })
    }, actions = {
        if (wide) {
            IconButton(onClick = { sidebar = !sidebar; prefs.edit().putBoolean("sidebar", sidebar).apply() }) {
                Icon(Icons.Filled.FilterList, if (sidebar) "Seitenleiste ausblenden" else "Seitenleiste einblenden")
            }
        }
        IconButton(onClick = { sheet = CalendarSheet.Search }) { Icon(Icons.Filled.Search, "Termine suchen") }
        // Heute: Symbol mit der heutigen Tageszahl.
        IconButton(onClick = {
            pick(today)
            if (mode == CalendarMode.Agenda) showInAgenda(today)
        }, modifier = Modifier.testTag("calendarToday")) {
            Box(Modifier.size(24.dp).border(2.dp, LocalContentColor.current, RoundedCornerShape(5.dp)), contentAlignment = Alignment.Center) {
                Text(today.dayOfMonth.toString(), fontSize = 11.sp, lineHeight = 12.sp, fontWeight = FontWeight.Bold, maxLines = 1)
            }
        }
        Box {
            IconButton(onClick = { showsMenu = true }, modifier = Modifier.testTag("calendarModeMenu")) {
                Icon(modeIcon(mode), "Ansicht, ${modeTitle(mode)}")
            }
            DropdownMenu(expanded = showsMenu, onDismissRequest = { showsMenu = false }) {
                CalendarMode.entries.forEach { option ->
                    DropdownMenuItem(text = { Text(modeTitle(option), fontWeight = if (option == mode) FontWeight.SemiBold else FontWeight.Normal) },
                        leadingIcon = { Icon(modeIcon(option), null) },
                        onClick = {
                            showsMenu = false
                            chooseMode(option)
                            if (option == CalendarMode.Agenda) showInAgenda(anchor)
                        },
                        modifier = Modifier.semantics { selected = option == mode })
                }
                if (!showsSidebar) {
                    HorizontalDivider(color = tones.separator)
                    DropdownMenuItem(text = { Text("Kalender auswählen") }, leadingIcon = { Icon(Icons.Filled.FilterList, null) },
                        onClick = { showsMenu = false; sheet = CalendarSheet.Filter })
                }
            }
        }
    }, floating = {
        if (quickDraft == null && undo == null) {
            if (current?.writableCalendars?.isNotEmpty() == true) {
                FloatingActionButton(onClick = { newEvent() }, modifier = Modifier.testTag("calendarNewButton")) { Icon(Icons.Filled.Add, "Neuer Termin") }
            } else if (canPlan) {
                FloatingActionButton(onClick = { planAssignment() }) { Icon(Icons.Filled.Add, "Einsatz planen") }
            }
        }
    }) { padding ->
        Row(Modifier.fillMaxSize().padding(top = padding.calculateTopPadding())) {
            if (showsSidebar && current != null) {
                Column(Modifier.width(300.dp).fillMaxHeight().background(tones.card)) {
                    CalendarMiniMonth(anchor, built.marked, today, Modifier.padding(Space.m)) { pick(it) }
                    HorizontalDivider(color = tones.separator)
                    Box(Modifier.weight(1f)) {
                        CalendarFilterSheet(current, mode, onMode = { chooseMode(it) },
                            onHidden = { key, hidden -> scope.launch { withContext(Dispatchers.IO) { agenda.setHidden(hidden, key) }; refreshLocal() } },
                            onFilter = { filter -> scope.launch { withContext(Dispatchers.IO) { agenda.setPlanningFilter(filter) }; refreshLocal() } },
                            onFeeds = { sheet = CalendarSheet.Feeds }, showModes = false)
                    }
                }
                VerticalDivider(color = tones.separator)
            }
            Box(Modifier.weight(1f).fillMaxHeight()) {
                Column(Modifier.fillMaxSize()) {
                    AnimatedVisibility(visible = showsMonths && !showsSidebar, enter = expandVertically() + fadeIn(), exit = shrinkVertically() + fadeOut()) {
                        Column(Modifier.fillMaxWidth().background(tones.card)) {
                            CalendarMiniMonth(anchor, built.marked, today, Modifier.padding(horizontal = Space.m, vertical = Space.xs)) { pick(it) }
                            HorizontalDivider(color = tones.separator)
                        }
                    }
                    if (current != null && !current.isCurrent) {
                        Banner("Keine Verbindung, gespeicherter Stand", Icons.Filled.CloudOff, tones.textSecondary, tones.fill,
                            modifier = Modifier.padding(horizontal = Space.l, vertical = Space.xs))
                    }
                    Box(Modifier.fillMaxSize()) {
                        when {
                            current == null && !loaded -> Column(Modifier.fillMaxSize().padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                                repeat(6) { Box(Modifier.fillMaxWidth().height(56.dp).clip(RoundedCornerShape(10.dp)).background(tones.fill)) }
                            }
                            current == null -> EmptyState(Icons.Filled.CloudOff, "Kalender nicht verfügbar", "Ohne Verbindung liegt noch kein Stand auf dem Gerät.")
                            else -> PullToRefreshBox(isRefreshing = false, onRefresh = { reload++ }, modifier = Modifier.fillMaxSize()) {
                                val open: (CalendarEntry) -> Unit = { sheet = CalendarSheet.Detail(it) }
                                when (mode) {
                                    CalendarMode.Agenda -> CalendarAgendaList(built.rows, current, today, agendaList, agendaJump, open,
                                        onReachStart = { extendAgenda(-1) }, onReachEnd = { extendAgenda(1) },
                                        onTopDay = { day -> if (day.month != anchor.month || day.year != anchor.year) anchor = day },
                                        bottom = padding.calculateBottomPadding())
                                    CalendarMode.Month -> CalendarMonthPager(anchor, selectedDay, built.entries, current, today, open,
                                        onMonth = { month -> anchor = month; selectedDay = if (CalendarPaging.page(today) == month) today else month },
                                        onDay = { selectedDay = it },
                                        onOpenDay = { anchor = it; chooseMode(CalendarMode.Day) },
                                        bottom = padding.calculateBottomPadding(), wide = wide)
                                    else -> androidx.compose.runtime.key(mode) {
                                        CalendarTimePager(mode, anchor, step, built.entries, current, today, hourHeight,
                                            placeholder = quickDraft?.takeIf { !it.allDay }?.let { it.start to it.end },
                                            onHourHeight = { hourHeight = it; prefs.edit().putFloat("hourHeight", it).apply() },
                                            onAnchor = { anchor = it },
                                            onOpen = open,
                                            onCreate = { newEvent(it) },
                                            onOpenDay = { anchor = it; chooseMode(CalendarMode.Day) },
                                            onMore = { sheet = CalendarSheet.DayList(it) },
                                            onMove = { entry, start, end -> moveEntry(entry, start, end) },
                                            onMovePlaceholder = { start ->
                                                quickDraft = quickDraft?.let { draft ->
                                                    draft.copy(start = start, end = start.plusMinutes(ChronoUnit.MINUTES.between(draft.start, draft.end)))
                                                }
                                            })
                                    }
                                }
                            }
                        }
                        // Still im Hintergrund aktualisieren: dünner Balken statt Ladekreis über dem Inhalt.
                        if (refreshing > 0 && current != null) {
                            LinearProgressIndicator(Modifier.fillMaxWidth().height(2.dp).align(Alignment.TopCenter).testTag("calendarLoadingBar"))
                        }
                    }
                }
                // Kurzes Anlegen: nicht modal, damit der Platzhalter im Raster verschiebbar bleibt.
                CalendarSlideIn(visible = quickDraft != null, modifier = Modifier.align(Alignment.BottomCenter)) {
                    quickDraft?.let { draft ->
                        CalendarQuickCreatePanel(draft, current, onChange = { quickDraft = it }, onCancel = { quickDraft = null }, onSave = { save(it) },
                            onMore = { value ->
                                quickDraft = null
                                sheet = CalendarSheet.Editor(value, editing = false)
                            }, bottom = padding.calculateBottomPadding())
                    }
                }
                undo?.let { action ->
                    CalendarUndoBar(action.text, Modifier.align(Alignment.BottomCenter).padding(bottom = padding.calculateBottomPadding() + Space.l)) {
                        undo = null
                        action.action()
                    }
                }
            }
        }
    }

    val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    when (val open = sheet) {
        null -> Unit
        CalendarSheet.Filter -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            if (current != null) {
                CalendarFilterSheet(current, mode, onMode = { chooseMode(it); sheet = null; if (it == CalendarMode.Agenda) showInAgenda(anchor) },
                    onHidden = { key, hidden -> scope.launch { withContext(Dispatchers.IO) { agenda.setHidden(hidden, key) }; refreshLocal() } },
                    onFilter = { filter -> scope.launch { withContext(Dispatchers.IO) { agenda.setPlanningFilter(filter) }; refreshLocal() } },
                    onFeeds = { sheet = CalendarSheet.Feeds })
            }
        }
        CalendarSheet.Feeds -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = sheetState) {
            CalendarFeedsSheet(current?.calendars.orEmpty(), current?.layer("planning")?.available == true)
        }
        CalendarSheet.Search -> CalendarSearchDialog(scene == "kalender-suche", onClose = { sheet = null },
            search = { query -> withContext(Dispatchers.IO) { agenda.search(query, current) } }) { entry ->
            pick(entry.start.toLocalDate())
            sheet = CalendarSheet.Detail(entry)
        }
        is CalendarSheet.Detail -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = rememberModalBottomSheetState()) {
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
            val entries = built.entries.filter { it.touches(day) }
            Column(Modifier.padding(horizontal = Space.l).padding(bottom = 32.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(Dates.long(day, today), style = MaterialTheme.typography.titleLarge, modifier = Modifier.weight(1f))
                    TextButton(onClick = { anchor = day; chooseMode(CalendarMode.Day); sheet = null }) { Text("Tag öffnen") }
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

private fun modeTitle(mode: CalendarMode) = mode.title

private fun modeIcon(mode: CalendarMode) = when (mode) {
    CalendarMode.Agenda -> Icons.AutoMirrored.Filled.ViewList
    CalendarMode.Day -> Icons.Filled.ViewDay
    CalendarMode.ThreeDays -> Icons.Filled.ViewColumn
    CalendarMode.Week -> Icons.Filled.ViewWeek
    CalendarMode.Month -> Icons.Filled.CalendarViewMonth
}

// Terminübersicht

/**
 * Fortlaufende Übersicht: Tagesüberschriften bleiben oben stehen, heute hervorgehoben (mit Linie für die Uhrzeit), leere
 * Tage zusammengefasst. An den Rändern lädt sie den angrenzenden Monat nach; vorn angefügte Zeilen verschieben nichts.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun CalendarAgendaList(rows: List<CalendarAgendaFeed.Row>, snapshot: CalendarSnapshot, today: LocalDate, state: LazyListState,
                               jump: Pair<LocalDate, Long>?, onOpen: (CalendarEntry) -> Unit, onReachStart: () -> Unit, onReachEnd: () -> Unit,
                               onTopDay: (LocalDate) -> Unit, bottom: Dp) {
    // Je Zeile die Listeneinträge (ein Tag hat Überschrift und Termine), für Sprünge und den Monat in der Kopfzeile.
    val itemDays = remember(rows) {
        rows.flatMap { row -> if (row is CalendarAgendaFeed.Row.Day) listOf(row.day, row.day) else listOf(row.day) }
    }
    val privateCalendars = remember(snapshot) { snapshot.calendars.filter { it.isPrivate }.map { it.id.lowercase() }.toSet() }
    var handled by remember { mutableStateOf<Long?>(null) }
    var ready by remember { mutableStateOf(false) }

    fun indexFor(day: LocalDate): Int? {
        var index = 0
        for (row in rows) {
            val hit = when (row) {
                is CalendarAgendaFeed.Row.Day -> row.day == day
                is CalendarAgendaFeed.Row.Gap -> !day.isBefore(row.day) && !day.isAfter(row.to)
                is CalendarAgendaFeed.Row.Month -> false
            }
            if (hit) return index
            index += if (row is CalendarAgendaFeed.Row.Day) 2 else 1
        }
        return null
    }

    LaunchedEffect(jump, rows) {
        val (day, token) = jump ?: return@LaunchedEffect
        if (handled == token) return@LaunchedEffect
        val index = indexFor(day) ?: return@LaunchedEffect
        if (ready) state.animateScrollToItem(index) else state.scrollToItem(index)
        handled = token
        delay(400)
        ready = true
    }
    LaunchedEffect(state, itemDays) {
        snapshotFlow { state.firstVisibleItemIndex to (state.layoutInfo.visibleItemsInfo.lastOrNull()?.index ?: 0) }.collect { (first, last) ->
            itemDays.getOrNull(first)?.let(onTopDay)
            if (!ready) return@collect
            if (first <= 1) onReachStart()
            if (last >= state.layoutInfo.totalItemsCount - 3) onReachEnd()
        }
    }

    LazyColumn(state = state, modifier = Modifier.fillMaxSize().testTag("calendarAgendaList"), contentPadding = PaddingValues(bottom = bottom + 96.dp)) {
        rows.forEach { row ->
            when (row) {
                is CalendarAgendaFeed.Row.Month -> item(key = row.key, contentType = "month") {
                    Text(row.day.format(monthYear).capitalized(), style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold,
                        modifier = Modifier.fillMaxWidth().padding(start = Space.l, end = Space.l, top = Space.xl, bottom = Space.s).semantics { heading() })
                }
                is CalendarAgendaFeed.Row.Gap -> item(key = row.key, contentType = "gap") {
                    Text(CalendarAgendaFeed.gapText(row.day, row.to), style = MaterialTheme.typography.bodyMedium, color = tones.textTertiary,
                        modifier = Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = Space.s))
                }
                is CalendarAgendaFeed.Row.Day -> {
                    stickyHeader(key = row.key, contentType = "header") { CalendarAgendaDayHeader(row.day, today, snapshot.holiday(row.day)) }
                    item(key = row.key + ":e", contentType = "entries") {
                        Box(Modifier.fillMaxWidth().padding(start = Space.l, end = Space.l, bottom = Space.m)) {
                            CalendarAgendaDayCard(row.day, row.entries, today, privateCalendars, onOpen = onOpen)
                        }
                    }
                }
            }
        }
    }
}

/** Tagesüberschrift der Übersicht: Tageszahl (heute im gefüllten Kreis), Wochentag und Datum, Feiertag rechts. */
@Composable
private fun CalendarAgendaDayHeader(day: LocalDate, today: LocalDate, holiday: String?) {
    val isToday = day == today
    val tomorrow = day == today.plusDays(1)
    Row(Modifier.fillMaxWidth().background(tones.canvas).padding(horizontal = Space.l, vertical = Space.xs)
        .semantics(mergeDescendants = true) { heading() }.testTag(if (isToday) "calendarTodayRow" else "calendarDayHeader"),
        verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(40.dp).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent), contentAlignment = Alignment.Center) {
            Text(day.dayOfMonth.toString(), style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1,
                color = if (isToday) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface)
        }
        Spacer(Modifier.width(Space.m))
        Column(Modifier.weight(1f)) {
            Text(if (isToday) "Heute" else if (tomorrow) "Morgen" else day.format(weekdayName).capitalized(), style = MaterialTheme.typography.titleSmall,
                color = if (isToday) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface)
            Text(if (isToday || tomorrow) day.format(weekdayDayMonth).capitalized() else day.format(dayMonthLong), style = MaterialTheme.typography.bodySmall,
                color = tones.textSecondary)
        }
        holiday?.let { Text(it, style = MaterialTheme.typography.labelMedium, color = tones.danger, textAlign = TextAlign.End, modifier = Modifier.widthIn(max = 160.dp)) }
    }
}

// Monatsübersicht

/** Kleine Monatsübersicht: heute gefüllt, gewählter Tag hinterlegt, Punkte für Tage mit Terminen; Pfeile blättern. */
@Composable
private fun CalendarMiniMonth(selected: LocalDate, marked: Set<LocalDate>, today: LocalDate, modifier: Modifier = Modifier, onPick: (LocalDate) -> Unit) {
    var month by remember(selected) { mutableStateOf(selected.withDayOfMonth(1)) }
    Column(modifier.fillMaxWidth().testTag("calendarMiniMonth")) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(month.format(monthYear).capitalized(), style = MaterialTheme.typography.titleSmall, modifier = Modifier.weight(1f).padding(start = Space.xs))
            IconButton(onClick = { month = month.minusMonths(1) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowLeft, "Vorheriger Monat") }
            IconButton(onClick = { month = month.plusMonths(1) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, "Nächster Monat") }
        }
        Row(Modifier.fillMaxWidth()) {
            listOf("M", "D", "M", "D", "F", "S", "S").forEach {
                Text(it, Modifier.weight(1f).clearAndSetSemantics {}, style = MaterialTheme.typography.labelSmall, color = tones.textTertiary, textAlign = TextAlign.Center)
            }
        }
        CalendarGrid.monthDays(month).chunked(7).forEach { week ->
            Row(Modifier.fillMaxWidth()) {
                week.forEach { day ->
                    val inMonth = day.month == month.month
                    val isToday = day == today
                    val chosen = day == selected
                    Column(Modifier.weight(1f).heightIn(min = 40.dp).clip(RoundedCornerShape(8.dp)).clickable { onPick(day) }
                        .semantics { contentDescription = Dates.long(day, today) + if (day in marked) ", mit Terminen" else ""; this.selected = chosen },
                        horizontalAlignment = Alignment.CenterHorizontally) {
                        Box(Modifier.size(32.dp).clip(CircleShape).background(when {
                            isToday -> MaterialTheme.colorScheme.primary
                            chosen -> MaterialTheme.colorScheme.secondaryContainer
                            else -> Color.Transparent
                        }), contentAlignment = Alignment.Center) {
                            Text(day.dayOfMonth.toString(), style = MaterialTheme.typography.bodyMedium, maxLines = 1,
                                fontWeight = if (isToday || chosen) FontWeight.SemiBold else FontWeight.Normal,
                                color = when {
                                    isToday -> MaterialTheme.colorScheme.onPrimary
                                    inMonth -> MaterialTheme.colorScheme.onSurface
                                    else -> tones.textTertiary
                                })
                        }
                        Box(Modifier.size(4.dp).clip(CircleShape).background(if (day in marked && !isToday) tones.textSecondary else Color.Transparent))
                    }
                }
            }
        }
    }
}

// Monat

/** Monat zum Wischen (folgt dem Finger, Nachbarmonate schon gezeichnet), darunter die Termine des gewählten Tages. */
@Composable
private fun CalendarMonthPager(anchor: LocalDate, selectedDay: LocalDate, entries: List<CalendarEntry>, snapshot: CalendarSnapshot, today: LocalDate,
                               onOpen: (CalendarEntry) -> Unit, onMonth: (LocalDate) -> Unit, onDay: (LocalDate) -> Unit, onOpenDay: (LocalDate) -> Unit,
                               bottom: Dp, wide: Boolean) {
    val base = remember { CalendarPaging.page(anchor) }
    val state = rememberPagerState(initialPage = PagerCenter) { PagerCount }
    fun monthOf(page: Int): LocalDate = base.plusMonths((page - PagerCenter).toLong())
    LaunchedEffect(state) { snapshotFlow { state.settledPage }.collect { page -> if (monthOf(page) != CalendarPaging.page(anchor)) onMonth(monthOf(page)) } }
    LaunchedEffect(anchor) {
        val target = PagerCenter + ChronoUnit.MONTHS.between(base, CalendarPaging.page(anchor)).toInt()
        if (target != state.currentPage) state.animateScrollToPage(target)
    }
    val privateCalendars = remember(snapshot) { snapshot.calendars.filter { it.isPrivate }.map { it.id.lowercase() }.toSet() }
    BoxWithConstraints(Modifier.fillMaxSize()) {
        // Telefon: Raster mit Markierungen in fester Höhe (sechs Wochen), darunter die Tagesliste; Tablet: Termine im Raster.
        val gridHeight = if (wide) maxOf(300.dp, maxHeight * 0.6f) else minOf(MonthMarksHeight, maxOf(240.dp, maxHeight * 0.62f))
        Column(Modifier.fillMaxSize()) {
            HorizontalPager(state = state, beyondViewportPageCount = 1, modifier = Modifier.fillMaxWidth().height(gridHeight).testTag("calendarMonthPager")) { page ->
                val chosen = if (monthOf(page) == CalendarPaging.page(selectedDay)) selectedDay else null
                if (wide) CalendarMonthGrid(monthOf(page), chosen, entries, snapshot, today, onOpen, onDay)
                else CalendarMonthMarks(monthOf(page), chosen, entries, today, onDay)
            }
            HorizontalDivider(color = tones.separator)
            Column(Modifier.fillMaxWidth().weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = Space.l)
                .padding(top = Space.m, bottom = bottom + 96.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text(Dates.long(selectedDay, today), style = MaterialTheme.typography.titleSmall,
                            color = if (selectedDay == today) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface)
                        snapshot.holiday(selectedDay)?.let { Text(it, style = MaterialTheme.typography.labelMedium, color = tones.danger) }
                    }
                    TextButton(onClick = { onOpenDay(selectedDay) }) { Text("Tag öffnen") }
                }
                CalendarAgendaDayCard(selectedDay, CalendarPhone.dayList(entries, selectedDay), today, privateCalendars, emptyText = "Keine Termine", onOpen = onOpen)
            }
        }
    }
}

private val MonthMarksRow = 52.dp
private val MonthMarksHeader = 26.dp
private val MonthMarksHeight = MonthMarksHeader + MonthMarksRow * 6

/**
 * Monatsraster am Telefon wie `CalendarMonthMarks` auf iOS: je Tag die Tageszahl, darunter höchstens zwei farbige Balken und
 * „+n“ (`CalendarPhone.dayMarks`). Ohne Text in den Zellen bleibt das Raster ruhig; die Termine stehen darunter als Liste.
 */
@Composable
private fun CalendarMonthMarks(month: LocalDate, selected: LocalDate?, entries: List<CalendarEntry>, today: LocalDate, onDay: (LocalDate) -> Unit) =
    LimitedFontScale {
        Column(Modifier.fillMaxWidth().background(tones.card).testTag("calendarMonthMarks")) {
            Row(Modifier.fillMaxWidth().height(MonthMarksHeader), verticalAlignment = Alignment.CenterVertically) {
                listOf("Mo", "Di", "Mi", "Do", "Fr", "Sa", "So").forEachIndexed { index, name ->
                    Text(name, Modifier.weight(1f).clearAndSetSemantics {}, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold,
                        color = if (index >= 5) tones.textTertiary else tones.textSecondary, textAlign = TextAlign.Center)
                }
            }
            CalendarGrid.monthDays(month).chunked(7).forEach { week ->
                HorizontalDivider(thickness = 0.5.dp, color = tones.separator)
                Row(Modifier.fillMaxWidth().height(MonthMarksRow)) {
                    week.forEach { day ->
                        val inMonth = day.month == month.month
                        val isToday = day == today
                        val chosen = day == selected
                        val (shown, more) = CalendarPhone.dayMarks(entries, day)
                        val count = shown.size + more
                        Column(Modifier.weight(1f).fillMaxHeight().clickable { onDay(day) }.padding(top = 3.dp)
                            .semantics(mergeDescendants = true) {
                                contentDescription = Dates.long(day, today) + when (count) { 0 -> ", keine Termine"; 1 -> ", 1 Termin"; else -> ", $count Termine" }
                                this.selected = chosen
                            }.testTag("calendarMonthDay"),
                            horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(3.dp)) {
                            Box(Modifier.size(28.dp).clip(CircleShape).background(when {
                                isToday -> MaterialTheme.colorScheme.primary
                                chosen -> MaterialTheme.colorScheme.primaryContainer
                                else -> Color.Transparent
                            }), contentAlignment = Alignment.Center) {
                                Text(day.dayOfMonth.toString(), fontSize = 15.sp, maxLines = 1,
                                    fontWeight = if (isToday || chosen) FontWeight.Bold else FontWeight.Normal,
                                    color = when {
                                        isToday -> MaterialTheme.colorScheme.onPrimary
                                        chosen -> MaterialTheme.colorScheme.onPrimaryContainer
                                        inMonth -> MaterialTheme.colorScheme.onSurface
                                        else -> tones.textTertiary
                                    })
                            }
                            Row(Modifier.fillMaxWidth().height(4.dp).padding(horizontal = 7.dp), horizontalArrangement = Arrangement.spacedBy(2.dp)) {
                                shown.forEach { entry ->
                                    Box(Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(2.dp))
                                        .background(entry.tint().copy(alpha = if (inMonth) 1f else 0.45f)))
                                }
                            }
                            Text(if (more > 0) "+$more" else "", fontSize = 10.sp, lineHeight = 11.sp, fontWeight = FontWeight.SemiBold,
                                color = tones.textSecondary, maxLines = 1)
                        }
                    }
                }
            }
        }
    }

/** Monatsraster: mehrtägige Einträge als durchgehende Balken je Woche, Einzeltermine als farbige Einträge, bei Überlauf „+N“. */
@Composable
private fun CalendarMonthGrid(month: LocalDate, selected: LocalDate?, entries: List<CalendarEntry>, snapshot: CalendarSnapshot, today: LocalDate,
                              onOpen: (CalendarEntry) -> Unit, onDay: (LocalDate) -> Unit) = LimitedFontScale {
    val days = CalendarGrid.monthDays(month)
    Column(Modifier.fillMaxSize()) {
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
                    val (visible, hiddenCounts) = CalendarDayLayout.visibleBars(bars, week.size, capacity)
                    Box(Modifier.fillMaxWidth().height(cellHeight)) {
                        Row(Modifier.fillMaxSize()) {
                            week.forEach { day ->
                                val inMonth = day.month == month.month
                                val isToday = day == today
                                val chosen = day == selected
                                Box(Modifier.weight(1f).fillMaxHeight().border(0.5.dp, tones.separator)
                                    .background(if (chosen) MaterialTheme.colorScheme.secondaryContainer else if (inMonth) tones.card else tones.fill)
                                    .clickable { onDay(day) }.semantics { contentDescription = Dates.long(day, today); this.selected = chosen },
                                    contentAlignment = Alignment.TopCenter) {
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
                            val hidden = hiddenCounts.getOrElse(index) { 0 }
                            if (hidden > 0) {
                                Text("+$hidden", fontSize = 11.sp, lineHeight = 14.sp, color = tones.textSecondary, fontWeight = FontWeight.SemiBold,
                                    textAlign = TextAlign.Center, maxLines = 1,
                                    modifier = Modifier.offset(x = column * index, y = dayHeader + lane * (capacity - 1)).width(column).height(lane - 2.dp)
                                        .clickable { onDay(day) }.semantics { contentDescription = "$hidden weitere Termine" })
                            }
                        }
                    }
                }
            }
        }
    }
}

// Tag, 3 Tage, Woche

/**
 * Zeitraster zum Wischen: Kopf (Tage und ganztägige Einträge) und Raster folgen gemeinsam dem Finger, die Zeitspalte bleibt
 * stehen. Senkrecht startet es bei der aktuellen Uhrzeit bzw. 7 Uhr; zwei Finger ändern die Stundenhöhe.
 */
@Composable
private fun CalendarTimePager(mode: CalendarMode, anchor: LocalDate, step: Long, entries: List<CalendarEntry>, snapshot: CalendarSnapshot, today: LocalDate,
                              hourHeight: Float, placeholder: Pair<LocalDateTime, LocalDateTime>?, onHourHeight: (Float) -> Unit, onAnchor: (LocalDate) -> Unit,
                              onOpen: (CalendarEntry) -> Unit, onCreate: (LocalDateTime) -> Unit, onOpenDay: (LocalDate) -> Unit, onMore: (LocalDate) -> Unit,
                              onMove: (CalendarEntry, LocalDateTime, LocalDateTime) -> Unit, onMovePlaceholder: (LocalDateTime) -> Unit) = LimitedFontScale {
    fun startOf(day: LocalDate) = if (mode == CalendarMode.Week) day.minusDays((day.dayOfWeek.value - 1).toLong()) else day
    val base = remember { startOf(anchor) }
    val grid = rememberPagerState(initialPage = PagerCenter) { PagerCount }
    val header = rememberPagerState(initialPage = PagerCenter) { PagerCount }
    fun daysOf(page: Int): List<LocalDate> {
        val first = base.plusDays((page - PagerCenter) * step)
        return (0 until step).map { first.plusDays(it) }
    }
    // Kopf folgt dem Raster ohne Verzögerung.
    LaunchedEffect(grid) { snapshotFlow { grid.currentPage to grid.currentPageOffsetFraction }.collect { (page, fraction) -> header.scrollToPage(page, fraction) } }
    LaunchedEffect(grid) { snapshotFlow { grid.settledPage }.collect { page -> val first = daysOf(page).first(); if (first != startOf(anchor)) onAnchor(first) } }
    LaunchedEffect(anchor) {
        val target = PagerCenter + Math.floorDiv(ChronoUnit.DAYS.between(base, startOf(anchor)), step).toInt()
        if (target != grid.currentPage) grid.animateScrollToPage(target)
    }
    val hour = hourHeight.dp
    val currentHeight by rememberUpdatedState(hourHeight)
    val scroll = rememberScrollState()
    val density = LocalDensity.current
    LaunchedEffect(Unit) {
        val startHour = CalendarGridMath.startHour(daysOf(grid.currentPage), today.atTime(Live.clock()))
        // Etwas Luft über der ersten Stunde: die Beschriftung steht halb über der Linie und wäre sonst angeschnitten.
        scroll.scrollTo(with(density) { (hour * startHour - 12.dp).roundToPx() }.coerceAtLeast(0))
    }
    var lifted by remember { mutableStateOf<String?>(null) }
    val headerLanes = (-1..1).maxOf { offset -> bannerLanes(daysOf(grid.currentPage + offset), entries) }
    Column(Modifier.fillMaxSize()) {
        Row(Modifier.fillMaxWidth()) {
            Spacer(Modifier.width(GridGutter))
            HorizontalPager(state = header, userScrollEnabled = false, beyondViewportPageCount = 1,
                modifier = Modifier.weight(1f).height(66.dp + BannerLane * headerLanes)) { page ->
                val days = daysOf(page)
                Column(Modifier.fillMaxSize().padding(end = Space.s)) {
                    Row(Modifier.fillMaxWidth().padding(top = Space.xs)) {
                        days.forEach { day ->
                            Column(Modifier.weight(1f).clickable { onOpenDay(day) }, horizontalAlignment = Alignment.CenterHorizontally) {
                                CalendarDayBadge(day, today, narrow = days.size > 3)
                                snapshot.holiday(day)?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = tones.danger, maxLines = 1, overflow = TextOverflow.Ellipsis) }
                            }
                        }
                    }
                    CalendarBannerRow(days, entries.filter { entry -> entry.inHeader && days.any { entry.touches(it) } }, onOpen, onMore)
                }
            }
        }
        HorizontalDivider(color = tones.separator)
        Row(Modifier.fillMaxSize().verticalScroll(scroll, enabled = lifted == null)
            .pointerInput(Unit) {
                // Zwei Finger: Stundenhöhe ändern (32 bis 120 dp); ein Finger bleibt beim Scrollen.
                awaitEachGesture {
                    awaitFirstDown(requireUnconsumed = false)
                    var zoom = currentHeight
                    do {
                        val event = awaitPointerEvent()
                        if (event.changes.size >= 2) {
                            val factor = event.calculateZoom()
                            if (factor != 1f) {
                                zoom = CalendarGridMath.zoomed(zoom, factor)
                                onHourHeight(zoom)
                                event.changes.forEach { it.consume() }
                            }
                        }
                    } while (event.changes.any { it.pressed })
                }
            }) {
            Column(Modifier.width(GridGutter)) {
                (0 until 24).forEach { h ->
                    Box(Modifier.height(hour).fillMaxWidth(), contentAlignment = Alignment.TopEnd) {
                        if (h > 0) Text("%02d:00".format(h), style = MaterialTheme.typography.labelSmall, color = tones.textTertiary,
                            modifier = Modifier.padding(end = 6.dp).offset(y = (-7).dp))
                    }
                }
            }
            HorizontalPager(state = grid, beyondViewportPageCount = 1, userScrollEnabled = lifted == null,
                modifier = Modifier.weight(1f).height(hour * 24).testTag("calendarGridPager")) { page ->
                CalendarGridPage(daysOf(page), entries, today, hour, placeholder, interactive = page == grid.currentPage,
                    onLift = { lifted = it }, onOpen = onOpen, onCreate = onCreate, onMore = onMore, onMove = onMove, onMovePlaceholder = onMovePlaceholder)
            }
        }
    }
}

private fun bannerLanes(days: List<LocalDate>, entries: List<CalendarEntry>): Int {
    val header = entries.filter { entry -> entry.inHeader && days.any { entry.touches(it) } }
    if (header.isEmpty()) return 0
    return minOf(BannerLaneLimit, (CalendarDayLayout.bars(header, days).maxOfOrNull { it.lane } ?: 0) + 1)
}

/** Kopfzeile des Rasters: ganztägige und mehrtägige Einträge als durchgehende Balken (höchstens drei Zeilen, sonst „+N“). */
@Composable
private fun CalendarBannerRow(days: List<LocalDate>, header: List<CalendarEntry>, onOpen: (CalendarEntry) -> Unit, onMore: (LocalDate) -> Unit) {
    if (header.isEmpty()) return
    val bars = CalendarDayLayout.bars(header, days)
    val byId = header.associateBy { it.id }
    val (visible, hiddenCounts) = CalendarDayLayout.visibleBars(bars, days.size, BannerLaneLimit)
    val lanes = minOf(BannerLaneLimit, (bars.maxOfOrNull { it.lane } ?: 0) + 1)
    BoxWithConstraints(Modifier.fillMaxWidth().height(BannerLane * lanes + 4.dp)) {
        val column = maxWidth / days.size
        visible.forEach { bar ->
            val entry = byId[bar.id] ?: return@forEach
            CalendarChip(entry, Modifier.offset(x = column * bar.first + 1.dp, y = BannerLane * bar.lane).width(column * (bar.last - bar.first + 1) - 2.dp)
                .height(BannerLane - 3.dp)) { onOpen(entry) }
        }
        days.forEachIndexed { index, day ->
            val hidden = hiddenCounts.getOrElse(index) { 0 }
            if (hidden > 0) {
                Text("+$hidden", style = MaterialTheme.typography.labelMedium, color = tones.textSecondary, textAlign = TextAlign.Center,
                    modifier = Modifier.offset(x = column * index, y = BannerLane * (BannerLaneLimit - 1)).width(column).height(BannerLane - 3.dp)
                        .clickable { onMore(day) }.semantics { contentDescription = "$hidden weitere ganztägige Einträge" })
            }
        }
    }
}

/** Tage eines Zeitraums im Raster: Felder zum Anlegen, Termine (anheben, ziehen, Dauer), Platzhalter und Linie für jetzt. */
@Composable
private fun CalendarGridPage(days: List<LocalDate>, entries: List<CalendarEntry>, today: LocalDate, hour: Dp,
                             placeholder: Pair<LocalDateTime, LocalDateTime>?, interactive: Boolean, onLift: (String?) -> Unit,
                             onOpen: (CalendarEntry) -> Unit, onCreate: (LocalDateTime) -> Unit, onMore: (LocalDate) -> Unit,
                             onMove: (CalendarEntry, LocalDateTime, LocalDateTime) -> Unit, onMovePlaceholder: (LocalDateTime) -> Unit) {
    val haptics = LocalHapticFeedback.current
    val density = LocalDensity.current
    val hourPx = with(density) { hour.toPx() }
    var lifted by remember { mutableStateOf<String?>(null) }
    var delta by remember { mutableStateOf(Offset.Zero) }
    var active by remember { mutableStateOf<String?>(null) }
    var resize by remember { mutableFloatStateOf(0f) }
    var placeholderDelta by remember { mutableFloatStateOf(0f) }
    fun snapped(px: Float): Int = CalendarGridMath.snapped(px, hourPx, SnapMinutes)

    BoxWithConstraints(Modifier.fillMaxSize().padding(end = Space.s)) {
        val columnWidth = maxWidth / days.size
        val columnPx = with(density) { columnWidth.toPx() }
        (0 until 24).forEach { h -> HorizontalDivider(Modifier.offset(y = hour * h), color = tones.separator) }
        Row(Modifier.fillMaxSize()) {
            days.forEachIndexed { index, day ->
                val dayEntries = entries.filter { !it.inHeader && it.touches(day) }
                val holdsLifted = dayEntries.any { it.id == lifted || it.id == active }
                BoxWithConstraints(Modifier.weight(1f).fillMaxHeight().zIndex(if (holdsLifted) 10f else 0f)
                    .pointerInput(day, interactive) {
                        if (!interactive) return@pointerInput
                        detectTapGestures(
                            onTap = { offset ->
                                if (active != null) {
                                    active = null
                                } else {
                                    val minutes = CalendarGridMath.minuteAt(offset.y, hourPx)
                                    onCreate(day.atStartOfDay().plusMinutes((minutes / 30 * 30).toLong()))
                                }
                            },
                            onLongPress = { offset ->
                                haptics.performHapticFeedback(HapticFeedbackType.LongPress)
                                val minutes = CalendarGridMath.minuteAt(offset.y, hourPx)
                                onCreate(day.atStartOfDay().plusMinutes((minutes / 30 * 30).toLong()))
                            },
                        )
                    }) {
                    val width = maxWidth
                    Box(Modifier.fillMaxHeight().width(1.dp).background(tones.separator))
                    val byId = dayEntries.associateBy { it.id }
                    CalendarDayLayout.layout(dayEntries, day, CalendarDayLayout.maxColumns(width.value), (14f / width.value).coerceAtMost(0.2f)).forEach { placement ->
                        val top = hour * (placement.startMinute / 60f)
                        val baseHeight = hour * ((placement.endMinute - placement.startMinute) / 60f) - 1.dp
                        if (placement.isMore) {
                            val hidden = placement.more.mapNotNull { byId[it] }
                            CalendarMoreBlock(hidden, Modifier.offset(x = width * placement.leadingFraction, y = top).width(width * placement.widthFraction - 1.dp)
                                .height(baseHeight).zIndex(100f)) { onMore(day) }
                            return@forEach
                        }
                        val entry = byId[placement.id] ?: return@forEach
                        val movable = interactive && entry.occurrence?.canEdit == true && !entry.isBanner && !entry.pending
                        val isLifted = lifted == entry.id
                        val isActive = active == entry.id
                        val minuteShift = if (isLifted) snapped(delta.y) else 0
                        val dayShift = if (isLifted) CalendarGridMath.dayShift(delta.x, columnPx, index, days.size) else 0
                        val extra = if (isActive) hour * (snapped(resize) / 60f) else 0.dp
                        val height = maxOf(18.dp, baseHeight + extra)
                        Box(Modifier.offset(x = width * placement.leadingFraction + columnWidth * dayShift, y = top + hour * (minuteShift / 60f))
                            .width(width * placement.widthFraction - 1.dp).height(height)
                            .zIndex(if (isLifted || isActive) 200f else placement.depth.toFloat())
                            .graphicsLayer {
                                if (isLifted) { scaleX = 1.04f; scaleY = 1.04f }
                            }
                            .shadow(if (isLifted || isActive) 8.dp else 0.dp, RoundedCornerShape(6.dp))
                            .then(if (movable) Modifier.pointerInput(entry.id, entry.start) {
                                detectDragGesturesAfterLongPress(
                                    onDragStart = {
                                        haptics.performHapticFeedback(HapticFeedbackType.LongPress)
                                        lifted = entry.id
                                        delta = Offset.Zero
                                        onLift(entry.id)
                                    },
                                    onDrag = { change, amount ->
                                        change.consume()
                                        delta += amount
                                    },
                                    onDragEnd = {
                                        val minutes = snapped(delta.y)
                                        val dayChange = CalendarGridMath.dayShift(delta.x, columnPx, index, days.size)
                                        lifted = null
                                        delta = Offset.Zero
                                        active = entry.id
                                        onLift(null)
                                        CalendarGridMath.shifted(entry.start, entry.end, dayChange, minutes)?.let { (start, end) -> onMove(entry, start, end) }
                                    },
                                    onDragCancel = {
                                        lifted = null
                                        delta = Offset.Zero
                                        onLift(null)
                                    },
                                )
                            } else Modifier)
                            .semantics {
                                if (movable) customActions = listOf(
                                    CustomAccessibilityAction("Eine Viertelstunde später") { onMove(entry, entry.start.plusMinutes(15), entry.end.plusMinutes(15)); true },
                                    CustomAccessibilityAction("Eine Viertelstunde früher") { onMove(entry, entry.start.minusMinutes(15), entry.end.minusMinutes(15)); true },
                                )
                            }
                            .testTag("calendarEventBlock")) {
                            CalendarBlock(entry, day, placement.endMinute - placement.startMinute, cascaded = placement.depth > 0, modifier = Modifier.fillMaxSize(),
                                showsTime = CalendarGridMath.showsTime(days.size, phone = !isTabletLayout())) {
                                if (active != null && active != entry.id) active = null
                                onOpen(entry)
                            }
                            if (isLifted) {
                                Text(entry.start.plusMinutes(minuteShift.toLong()).format(clock), fontSize = 11.sp, fontWeight = FontWeight.Bold,
                                    color = entry.textOnTint(), modifier = Modifier.offset(y = (-20).dp).clip(CircleShape).background(entry.tint())
                                        .padding(horizontal = 6.dp, vertical = 1.dp))
                            }
                            if (isActive && movable) {
                                // Griff unten: Dauer in 15-Minuten-Schritten (mindestens 15 Minuten).
                                Box(Modifier.align(Alignment.BottomCenter).offset(y = 10.dp).size(44.dp, 24.dp)
                                    .pointerInput(entry.id, entry.end) {
                                        detectVerticalDragGestures(
                                            onDragEnd = {
                                                val change = snapped(resize)
                                                resize = 0f
                                                CalendarGridMath.resizedEnd(entry.start, entry.end, change, SnapMinutes)?.let { end -> onMove(entry, entry.start, end) }
                                            },
                                            onDragCancel = { resize = 0f },
                                        ) { change, amount ->
                                            change.consume()
                                            resize += amount
                                        }
                                    }
                                    .semantics { contentDescription = "Dauer ändern" }.testTag("calendarResizeHandle"),
                                    contentAlignment = Alignment.Center) {
                                    Box(Modifier.size(26.dp, 10.dp).clip(CircleShape).background(tones.card).border(2.dp, entry.tint(), CircleShape))
                                }
                            }
                        }
                    }
                    placeholder?.takeIf { it.first.toLocalDate() == day }?.let { (start, end) ->
                        val minutes = ChronoUnit.MINUTES.between(day.atStartOfDay(), start)
                        val length = ChronoUnit.MINUTES.between(start, end).coerceAtLeast(30)
                        val shift = snapped(placeholderDelta)
                        Column(Modifier.offset(y = hour * ((minutes + shift) / 60f)).width(width - 2.dp).height(hour * (length / 60f) - 1.dp)
                            .zIndex(300f).shadow(6.dp, RoundedCornerShape(6.dp)).clip(RoundedCornerShape(6.dp))
                            .background(MaterialTheme.colorScheme.primary)
                            .pointerInput(start) {
                                detectVerticalDragGestures(
                                    onDragEnd = {
                                        val change = snapped(placeholderDelta)
                                        placeholderDelta = 0f
                                        val moved = start.plusMinutes(change.toLong())
                                        if (change != 0 && moved.toLocalDate() == day) onMovePlaceholder(moved)
                                    },
                                    onDragCancel = { placeholderDelta = 0f },
                                ) { change, amount ->
                                    change.consume()
                                    placeholderDelta += amount
                                }
                            }
                            .padding(horizontal = 5.dp, vertical = 3.dp).testTag("calendarPlaceholder")) {
                            Text("Neuer Termin", color = MaterialTheme.colorScheme.onPrimary, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
                            Text(start.plusMinutes(shift.toLong()).format(clock), color = MaterialTheme.colorScheme.onPrimary, fontSize = 11.sp, maxLines = 1)
                        }
                    }
                    if (day == today) {
                        val now = Live.clock()
                        val y = hour * ((now.hour * 60 + now.minute) / 60f)
                        Box(Modifier.offset(y = y).fillMaxWidth().height(2.dp).background(tones.danger))
                        Box(Modifier.offset(x = (-5).dp, y = y - 4.dp).size(10.dp).clip(CircleShape).background(tones.danger))
                    }
                }
            }
        }
    }
}

// Schnell anlegen

/**
 * Neuer Termin unten am Bildschirm (nicht modal, das Raster bleibt bedienbar): Titel mit Fokus, Zeit (Platzhalter im Raster
 * ziehen oder anderes Feld antippen), ganztägig, Kalender; „Weitere Optionen“ öffnet das volle Formular.
 */
@Composable
private fun CalendarQuickCreatePanel(draft: CalendarEventDraft, snapshot: CalendarSnapshot?, onChange: (CalendarEventDraft) -> Unit, onCancel: () -> Unit,
                                     onSave: (CalendarEventDraft) -> Unit, onMore: (CalendarEventDraft) -> Unit, bottom: Dp) {
    val focus = remember { FocusRequester() }
    var choosing by remember { mutableStateOf(false) }
    var pickingBauakte by remember { mutableStateOf(false) }
    var bauakteText by remember { mutableStateOf<String?>(null) }
    if (pickingBauakte) {
        BauakteQuickPicker("Bauakte verknüpfen") { picked ->
            pickingBauakte = false
            if (picked != null) {
                bauakteText = listOfNotNull(picked.number, picked.title).joinToString(" ")
                val address = listOfNotNull(picked.street, picked.city).filter { it.isNotBlank() }.joinToString(", ")
                onChange(draft.copy(bauakteId = picked.id, location = draft.location.ifBlank { address }))
            }
        }
    }
    val calendars = snapshot?.writableCalendars.orEmpty()
    val chosen = calendars.firstOrNull { it.id == draft.calendarId }
    LaunchedEffect(Unit) { runCatching { focus.requestFocus() } }
    Surface(Modifier.fillMaxWidth().widthIn(max = 640.dp).padding(bottom = bottom).testTag("calendarQuickCreate"),
        shape = RoundedCornerShape(topStart = 24.dp, topEnd = 24.dp), color = tones.card, shadowElevation = 12.dp, tonalElevation = 2.dp) {
        Column(Modifier.padding(horizontal = Space.l, vertical = Space.m).navigationBarsPadding(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("Neuer Termin", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                IconButton(onClick = onCancel) { Icon(Icons.Filled.Close, "Abbrechen") }
            }
            OutlinedTextField(draft.title, { onChange(draft.copy(title = it)) }, Modifier.fillMaxWidth().focusRequester(focus).testTag("calendarQuickTitle"),
                label = { Text("Titel") }, singleLine = true)
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(if (draft.allDay) "${Dates.long(draft.start.toLocalDate())}, ganztägig"
                else "${Dates.long(draft.start.toLocalDate())}, ${draft.start.format(clock)} bis ${draft.end.format(clock)}",
                    style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
                Text("Ganztägig", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                Spacer(Modifier.width(Space.xs))
                Switch(draft.allDay, { onChange(draft.copy(allDay = it)) })
            }
            if (!draft.allDay) Secondary("Zeit ändern: Platzhalter im Raster ziehen oder ein anderes Feld antippen.")
            OutlinedTextField(draft.location, { onChange(draft.copy(location = it)) }, Modifier.fillMaxWidth().testTag("calendarQuickLocation"),
                label = { Text("Ort") }, singleLine = true)
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                TextButton(onClick = { pickingBauakte = true }, modifier = Modifier.weight(1f).testTag("calendarQuickBauakte")) {
                    Icon(Icons.Filled.Folder, null, Modifier.size(18.dp))
                    Spacer(Modifier.width(Space.s))
                    Text(bauakteText ?: "Bauakte verknüpfen (optional)", maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                }
                if (bauakteText != null) IconButton(onClick = { bauakteText = null; onChange(draft.copy(bauakteId = null)) }) {
                    Icon(Icons.Filled.Close, "Bauakte entfernen")
                }
            }
            if (calendars.size > 1) {
                Box {
                    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable { choosing = true }.padding(vertical = Space.s),
                        verticalAlignment = Alignment.CenterVertically) {
                        Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(chosen?.shownColor ?: "") ?: MaterialTheme.colorScheme.primary))
                        Spacer(Modifier.width(Space.m))
                        Text(chosen?.name ?: "Kalender wählen", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                        Icon(Icons.Filled.ArrowDropDown, null)
                    }
                    DropdownMenu(expanded = choosing, onDismissRequest = { choosing = false }) {
                        calendars.forEach { info ->
                            DropdownMenuItem(text = { Text(info.name) }, leadingIcon = {
                                Box(Modifier.size(12.dp).clip(CircleShape).background(parseColor(info.shownColor) ?: MaterialTheme.colorScheme.primary))
                            }, onClick = { choosing = false; onChange(draft.copy(calendarId = info.id)) })
                        }
                    }
                }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                TextButton(onClick = { onMore(draft) }) { Text("Weitere Optionen") }
                Spacer(Modifier.weight(1f))
                Button(onClick = { onSave(draft) }, enabled = draft.title.isNotBlank(), modifier = Modifier.testTag("calendarQuickSave")) { Text("Sichern") }
            }
        }
    }
}

/** Leiste unten mit „Rückgängig“ (blendet nach einigen Sekunden aus). */
@Composable
private fun CalendarUndoBar(text: String, modifier: Modifier, onUndo: () -> Unit) {
    Surface(modifier.padding(horizontal = Space.l).widthIn(max = 560.dp).testTag("calendarUndoBar"), shape = RoundedCornerShape(percent = 50),
        color = MaterialTheme.colorScheme.inverseSurface, shadowElevation = 6.dp) {
        Row(Modifier.padding(start = Space.l, end = Space.xs), verticalAlignment = Alignment.CenterVertically) {
            Text(text, color = MaterialTheme.colorScheme.inverseOnSurface, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f, fill = false))
            TextButton(onClick = onUndo) { Text("Rückgängig", color = MaterialTheme.colorScheme.inversePrimary) }
        }
    }
}

/** Von unten einblenden (eigene Funktion, damit kein umgebender Row- oder Column-Bereich die Überladung wählt). */
@Composable
private fun CalendarSlideIn(visible: Boolean, modifier: Modifier, content: @Composable () -> Unit) {
    AnimatedVisibility(visible = visible, enter = slideInVertically { it } + fadeIn(), exit = slideOutVertically { it } + fadeOut(), modifier = modifier) {
        content()
    }
}
