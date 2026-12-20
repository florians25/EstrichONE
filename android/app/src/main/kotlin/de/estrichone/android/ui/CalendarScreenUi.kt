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
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.ui.input.pointer.PointerInputChange
import androidx.compose.ui.input.pointer.PointerEventTimeoutCancellationException
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.material.icons.filled.KeyboardArrowDown
import androidx.compose.material.icons.filled.KeyboardArrowUp
import de.estrichone.core.CalendarColumns
import de.estrichone.core.CalendarOverlap
import de.estrichone.core.CalendarViewKind
import de.estrichone.core.CalendarDayIndex
import de.estrichone.core.CalendarMonthLayout
import de.estrichone.core.CalendarTextFit
import de.estrichone.core.bannerRows
import de.estrichone.core.hourLabel
import de.estrichone.core.tapStart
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
import de.estrichone.core.CalendarFocus
import de.estrichone.core.CalendarLookup
import de.estrichone.core.LocalTimes
import de.estrichone.core.CalendarRepeat
import androidx.compose.runtime.produceState
import androidx.lifecycle.compose.LifecycleResumeEffect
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
    /** Einträge je Tag (Monat und Raster). */
    val index: CalendarDayIndex = CalendarDayIndex(emptyList()),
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
fun CalendarScreen(scene: String? = null, focusEvent: String? = null, focusDay: String? = null) {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    val prefs = remember { context.getSharedPreferences("calendar", Context.MODE_PRIVATE) }
    val agenda = remember(session) { CalendarAgenda(session.store, session.api) }
    val desk = remember(session) { DispatchDesk(session.api, session.store.backend) }
    val wide = LocalConfiguration.current.screenWidthDp >= 840
    // Woche nur auf dem Tablet (wie auf dem iPad); am Telefon wären sieben Spalten zu schmal für lesbare Termine.
    val tablet = isTabletLayout()
    val today = remember { LocalDate.now(Dates.zone) }

    var chosenMode by remember {
        mutableStateOf(
            when (scene) {
                "kalender-woche", "kalender-verschieben" -> CalendarMode.Week
                "kalender-monat", "kalender-monat-leer" -> CalendarMode.Month
                "kalender-tag", "kalender-tag-gescrollt", "kalender-platzhalter" -> CalendarMode.Day
                "kalender-3tage" -> CalendarMode.ThreeDays
                "kalender-liste", "kalender-monate" -> CalendarMode.Agenda
                // Zuletzt gewählte Ansicht, sonst überall die Liste.
                null -> CalendarMode.restore(prefs.getString("mode", null), tablet)
                else -> CalendarMode.Agenda
            },
        )
    }
    // Ohne Tabletbreite nie die Woche (auch nach dem Drehen bzw. in geteilter Ansicht): dann die Liste.
    val mode = CalendarMode.of(chosenMode.kind.shown(tablet))
    LaunchedEffect(tablet) {
        // Älterer Stand: Am Telefon gibt es keine Woche mehr, gespeichert wird dort die Liste.
        if (scene == null && !tablet && prefs.getString("mode", null)?.lowercase() == CalendarViewKind.Week.stored) {
            prefs.edit().putString("mode", CalendarViewKind.Agenda.stored).apply()
        }
    }
    fun chooseMode(value: CalendarMode) {
        chosenMode = value
        if (scene == null) prefs.edit().putString("mode", value.kind.stored).apply()
    }
    var hourHeight by remember { mutableFloatStateOf(CalendarGridMath.clampedHourHeight(prefs.getFloat("hourHeight", CalendarGridMath.DEFAULT_HOUR_HEIGHT))) }
    var allDayExpanded by remember { mutableStateOf(prefs.getBoolean("allDayExpanded", false)) }

    // Aus einer Benachrichtigung: diesen Tag zeigen (sonst heute).
    val startDay = remember { focusDay?.let { runCatching { LocalDate.parse(it) }.getOrNull() } ?: today }
    var anchor by remember { mutableStateOf(startDay) }
    var selectedDay by remember { mutableStateOf(startDay) }
    val pages = remember { mutableStateMapOf<LocalDate, CalendarSnapshot>() }
    val loadingPages = remember { HashSet<LocalDate>() }
    var pagesVersion by remember { mutableIntStateOf(0) }
    var refreshing by remember { mutableIntStateOf(0) }
    var loaded by remember { mutableStateOf(false) }
    var pending by remember { mutableStateOf(emptySet<String>()) }
    var plannedOffline by remember { mutableStateOf(emptyList<PlanningOutbox.Entry>()) }
    var agendaFirst by remember { mutableStateOf(CalendarPaging.page(startDay).minusMonths(1)) }
    var agendaLast by remember { mutableStateOf(CalendarPaging.page(startDay).plusMonths(1)) }
    var agendaJump by remember { mutableStateOf<Pair<LocalDate, Long>?>(startDay to 0L) }
    /** Letzter Abruf vom Server gescheitert (Banner mit „Erneut versuchen“). */
    var loadFailed by remember { mutableStateOf(false) }
    /** Termin aus einer Benachrichtigung, der noch geöffnet werden soll; [focusTries]: schon nachgeschlagen. */
    var focus by remember { mutableStateOf(focusEvent) }
    var focusTries by remember { mutableIntStateOf(0) }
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
            plannedOffline = withContext(Dispatchers.IO) { runCatching { desk.flush() }; runCatching { desk.outbox.entries() }.getOrDefault(plannedOffline) }
            var failed = false
            for (page in list) {
                val (from, to) = CalendarPaging.range(page)
                val fresh = withContext(Dispatchers.IO) { agenda.load(from, to) }
                // Nur ersetzen, wenn etwas da ist; ein älterer Stand überschreibt keinen aktuellen.
                if (fresh != null && (fresh.isCurrent || pages[page]?.isCurrent != true)) pages[page] = fresh
                if (fresh?.isCurrent != true) failed = true
            }
            loadFailed = failed
            pending = withContext(Dispatchers.IO) { runCatching { agenda.pendingEventIds() }.getOrDefault(pending) }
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

    LaunchedEffect(Unit) { ensure(CalendarPaging.initialPages(startDay)) }
    // Zurück in den Vordergrund: still den aktuellen Stand holen (Änderungen anderer, Pushnachrichten).
    var resumed by remember { mutableStateOf(false) }
    LifecycleResumeEffect(Unit) {
        if (resumed) reload++
        resumed = true
        onPauseOrDispose { }
    }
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
            CalendarBuilt(merged, entries, rows, entries.map { it.start.toLocalDate() }.toSet(), CalendarDayIndex(entries))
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

    fun newEvent(start: LocalDateTime? = null, end: LocalDateTime? = null) {
        val calendar = current?.writableCalendars?.firstOrNull()
        if (calendar == null) {
            model.error("Kein Kalender, in den Sie eintragen dürfen.")
            return
        }
        val begin = start ?: CalendarGrid.nextSlot(if (mode == CalendarMode.Month) selectedDay else anchor)
        // Blatt schon offen: anderes Feld angetippt, der Platzhalter springt dorthin (Eingaben bleiben).
        quickDraft = quickDraft?.let { draft ->
            val minutes = ChronoUnit.MINUTES.between(draft.start, draft.end).coerceAtLeast(30)
            draft.copy(start = begin, end = end ?: begin.plusMinutes(minutes))
        } ?: CalendarEventDraft(calendarId = calendar.id, start = begin, end = end ?: begin.plusHours(1), reminderMinutes = listOf(30))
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

    // Benachrichtigung angetippt: den Termin öffnen, sobald er geladen ist. Liegt er an einem anderen Tag, dorthin springen;
    // gelöscht oder nicht mehr sichtbar: freundlicher Hinweis statt eines leeren Blatts.
    LaunchedEffect(built, loaded, refreshing, focus) {
        val id = focus ?: return@LaunchedEffect
        if (!loaded || refreshing > 0 || loadingPages.isNotEmpty() || built.snapshot == null) return@LaunchedEffect
        val day = if (focusTries == 0) startDay.takeIf { focusDay != null } else anchor
        CalendarFocus.entry(built.entries, id, day)?.let {
            focus = null
            sheet = CalendarSheet.Detail(it)
            return@LaunchedEffect
        }
        if (focusTries > 0) {
            focus = null
            model.message("Der Termin ist im Kalender nicht zu sehen. Vielleicht ist der Kalender ausgeblendet.", FeedbackKind.Info)
            return@LaunchedEffect
        }
        focusTries = 1
        when (val found = withContext(Dispatchers.IO) { agenda.lookup(id) }) {
            is CalendarLookup.Found -> {
                val target = LocalTimes.parse(found.detail.start)?.toLocalDate()
                if (target == null || target == anchor) {
                    focus = null
                    model.message("Der Termin ist im Kalender nicht zu sehen. Vielleicht ist der Kalender ausgeblendet.", FeedbackKind.Info)
                } else {
                    pick(target)
                    ensure(listOf(CalendarPaging.page(target)))
                }
            }
            CalendarLookup.Gone -> {
                focus = null
                model.message("Dieser Termin wurde gelöscht oder ist für Sie nicht mehr sichtbar.", FeedbackKind.Info)
            }
            CalendarLookup.Unavailable -> {
                focus = null
                model.message("Der Termin kann ohne Verbindung nicht geöffnet werden.", FeedbackKind.Info)
            }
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
            // Nächster Serientermin ab heute (Wiederholung unter der Zeit), sonst ein Termin mit Einladung.
            "kalender-termin", "kalender-detail" -> (snapshot.entries().filter { it.occurrence?.isRecurring == true && !it.start.toLocalDate().isBefore(today) }
                .minByOrNull { it.start } ?: snapshot.entries().firstOrNull { it.touches(today) && it.occurrence?.myResponse == "needsAction" })
                ?.let { sheet = CalendarSheet.Detail(it) }
            "kalender-neu" -> {
                newEvent(CalendarGrid.nextSlot(today))
                quickDraft = quickDraft?.let { it.copy(title = "Aufmaß Wohnanlage", recurrence = CalendarRepeat.rule(CalendarRepeat.Preset.Weekly, it.start.toLocalDate())) }
            }
            // Volles Formular: Wiederholung direkt unter Beginn und Ende (Vorlage bzw. benutzerdefiniert mit Zusammenfassung).
            "kalender-neu-wiederholung", "kalender-neu-benutzerdefiniert" -> snapshot.writableCalendars.firstOrNull()?.let { info ->
                val start = CalendarGrid.nextSlot(today)
                val custom = scene == "kalender-neu-benutzerdefiniert"
                sheet = CalendarSheet.Editor(CalendarEventDraft(calendarId = info.id, start = start, end = start.plusHours(1), reminderMinutes = listOf(30),
                    title = if (custom) "Feuchtemessung Wohnanlage" else "Baustellenrunde Kolonne Nord",
                    recurrence = if (custom) de.estrichone.core.CalendarRecurrence("weekly", 2, listOf("monday", "wednesday"), start.toLocalDate().plusMonths(4).toString())
                    else CalendarRepeat.rule(CalendarRepeat.Preset.Workdays, start.toLocalDate())), editing = false)
            }
            "kalender-monat-leer" -> (0L until 31L).map { today.withDayOfMonth(1).plusDays(it) }.filter { it != today }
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
                CalendarMode.available(tablet).forEach { option ->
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
                    if (current != null && !current.isCurrent && refreshing == 0) {
                        Banner("Keine Verbindung, gespeicherter Stand", Icons.Filled.CloudOff, tones.textSecondary, tones.fill,
                            modifier = Modifier.padding(horizontal = Space.l, vertical = Space.xs),
                            action = if (loadFailed) "Erneut versuchen" else null, onAction = { reload++ })
                    }
                    Box(Modifier.fillMaxSize()) {
                        when {
                            current == null && !loaded -> Column(Modifier.fillMaxSize().padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                                repeat(6) { Box(Modifier.fillMaxWidth().height(56.dp).clip(RoundedCornerShape(10.dp)).background(tones.fill)) }
                            }
                            current == null -> EmptyState(Icons.Filled.CloudOff, "Kalender nicht verfügbar", "Ohne Verbindung liegt noch kein Stand auf dem Gerät.") {
                                TextButton(onClick = { reload++ }) { Text("Erneut versuchen") }
                            }
                            else -> PullToRefreshBox(isRefreshing = false, onRefresh = { reload++ }, modifier = Modifier.fillMaxSize()) {
                                val open: (CalendarEntry) -> Unit = { sheet = CalendarSheet.Detail(it) }
                                when (mode) {
                                    CalendarMode.Agenda -> CalendarAgendaList(built.rows, current, today, agendaList, agendaJump, open,
                                        onReachStart = { extendAgenda(-1) }, onReachEnd = { extendAgenda(1) },
                                        onTopDay = { day -> if (day.month != anchor.month || day.year != anchor.year) anchor = day },
                                        bottom = padding.calculateBottomPadding())
                                    CalendarMode.Month -> CalendarMonthPager(anchor, selectedDay, built.index, current, today, open,
                                        onMonth = { month -> anchor = month; selectedDay = if (CalendarPaging.page(today) == month) today else month },
                                        onDay = { day ->
                                            // Tag aus dem Nachbarmonat: dorthin blättern.
                                            selectedDay = day
                                            if (CalendarPaging.page(day) != CalendarPaging.page(anchor)) anchor = day
                                        },
                                        onOpenDay = { anchor = it; chooseMode(CalendarMode.Day) },
                                        bottom = padding.calculateBottomPadding(), wide = wide)
                                    else -> androidx.compose.runtime.key(mode) {
                                        CalendarTimePager(mode, anchor, step, built.index, current, today, hourHeight, allDayExpanded,
                                            placeholder = quickDraft?.takeIf { !it.allDay }?.let { it.start to it.end },
                                            onHourHeight = { hourHeight = it; prefs.edit().putFloat("hourHeight", it).apply() },
                                            onAllDayExpanded = { allDayExpanded = it; prefs.edit().putBoolean("allDayExpanded", it).apply() },
                                            onAnchor = { anchor = it },
                                            onOpen = open,
                                            onCreate = { start, end -> newEvent(start, end) },
                                            onOpenDay = { anchor = it; chooseMode(CalendarMode.Day) },
                                            onMore = { sheet = CalendarSheet.DayList(it) },
                                            onMove = { entry, start, end -> moveEntry(entry, start, end) },
                                            onMovePlaceholder = { start, end ->
                                                quickDraft = quickDraft?.copy(start = start, end = maxOf(end, start.plusMinutes(15)))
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
        // Antippen öffnet das Detail sofort ganz (auch Einsätze und Abwesenheiten), nicht erst halb.
        is CalendarSheet.Detail -> ModalBottomSheet(onDismissRequest = { sheet = null }, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)) {
            val editable = canPlan && open.entry.overlay?.editable == true && !open.entry.pending
            // Wiederholung als Satz aus dem Termin mit allen Angaben (offline der zuletzt geladene).
            val repeatText by produceState<String?>(null, open.entry.id) {
                val occurrence = open.entry.occurrence?.takeIf { it.isRecurring } ?: return@produceState
                val detail = withContext(Dispatchers.IO) { agenda.detail(occurrence.eventId) } ?: return@produceState
                val first = LocalTimes.parse(detail.start)?.toLocalDate() ?: return@produceState
                value = CalendarRepeat.text(detail.recurrence, first).ifBlank { null }
            }
            CalendarDetailSheet(open.entry, repeatText = repeatText,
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

// Terminplan

/**
 * Terminplan (wie `CalendarAgendaList` auf iOS): je Tag links Wochentag und Tageszahl (heute im gefüllten Kreis), rechts
 * die Termine als Karten in Kalenderfarbe; Monats- und Wochentrenner, leere Tage zusammengefasst. An den Rändern lädt er
 * den angrenzenden Monat nach; vorn angefügte Zeilen verschieben nichts.
 */
@Composable
private fun CalendarAgendaList(rows: List<CalendarAgendaFeed.Row>, snapshot: CalendarSnapshot, today: LocalDate, state: LazyListState,
                               jump: Pair<LocalDate, Long>?, onOpen: (CalendarEntry) -> Unit, onReachStart: () -> Unit, onReachEnd: () -> Unit,
                               onTopDay: (LocalDate) -> Unit, bottom: Dp) {
    // Ein Listeneintrag je Zeile: der Tag oben bestimmt den Monat in der Kopfzeile.
    val itemDays = remember(rows) { rows.map { it.day } }
    val privateCalendars = remember(snapshot) { snapshot.calendars.filter { it.isPrivate }.map { it.id.lowercase() }.toSet() }
    var handled by remember { mutableStateOf<Long?>(null) }
    var ready by remember { mutableStateOf(false) }

    fun indexFor(day: LocalDate): Int? {
        rows.forEachIndexed { index, row ->
            val hit = when (row) {
                is CalendarAgendaFeed.Row.Day -> row.day == day
                is CalendarAgendaFeed.Row.Gap -> !day.isBefore(row.day) && !day.isAfter(row.to)
                is CalendarAgendaFeed.Row.Month, is CalendarAgendaFeed.Row.Week -> false
            }
            // Beginnt dort eine Woche, steht ihr Trenner mit oben.
            if (hit) return if (index > 0 && rows[index - 1] is CalendarAgendaFeed.Row.Week) index - 1 else index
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

    val dateWidth = (44f * LocalDensity.current.fontScale.coerceIn(1f, 1.4f)).dp
    LazyColumn(state = state, modifier = Modifier.fillMaxSize().testTag("calendarAgendaList"),
        contentPadding = PaddingValues(top = Space.xs, bottom = bottom + 96.dp)) {
        items(rows, key = { it.key }, contentType = { row ->
            when (row) {
                is CalendarAgendaFeed.Row.Month -> 0
                is CalendarAgendaFeed.Row.Week -> 1
                is CalendarAgendaFeed.Row.Gap -> 2
                is CalendarAgendaFeed.Row.Day -> 3
            }
        }) { row ->
            when (row) {
                is CalendarAgendaFeed.Row.Month -> Text(row.day.format(monthYear).capitalized(), style = MaterialTheme.typography.headlineSmall,
                    fontWeight = FontWeight.Bold, modifier = Modifier.fillMaxWidth().padding(start = Space.l, end = Space.l, top = Space.l, bottom = Space.xs)
                        .semantics { heading() })
                is CalendarAgendaFeed.Row.Week -> Text(CalendarAgendaFeed.weekText(row.day, row.to), style = MaterialTheme.typography.labelMedium,
                    fontWeight = FontWeight.SemiBold, color = tones.textTertiary, maxLines = 1,
                    modifier = Modifier.fillMaxWidth().padding(start = Space.l + dateWidth + Space.s, end = Space.l, top = Space.s, bottom = 2.dp)
                        .testTag("calendarAgendaWeek"))
                is CalendarAgendaFeed.Row.Gap -> Text(CalendarAgendaFeed.gapText(row.day, row.to), style = MaterialTheme.typography.bodySmall,
                    color = tones.textTertiary,
                    modifier = Modifier.fillMaxWidth().padding(start = Space.l + dateWidth + Space.s, end = Space.l, top = 4.dp, bottom = 4.dp)
                        .testTag("calendarAgendaGap"))
                is CalendarAgendaFeed.Row.Day -> CalendarScheduleDay(row.day, row.entries, today, snapshot.holiday(row.day), privateCalendars, dateWidth, onOpen)
            }
        }
    }
}

/** Ein Tag im Terminplan: links Wochentag und Tageszahl (heute im gefüllten Kreis), rechts die Karten. */
@Composable
private fun CalendarScheduleDay(day: LocalDate, entries: List<CalendarEntry>, today: LocalDate, holiday: String?, privateCalendars: Set<String>,
                                dateWidth: Dp, onOpen: (CalendarEntry) -> Unit) {
    val isToday = day == today
    val weekend = day.dayOfWeek.value >= 6
    val circle = (38f * LocalDensity.current.fontScale.coerceIn(1f, 1.4f)).dp
    Row(Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = 6.dp), verticalAlignment = Alignment.Top) {
        Column(Modifier.width(dateWidth).padding(top = 2.dp)
            .clearAndSetSemantics { heading(); contentDescription = Dates.long(day, today) + holiday?.let { ", $it" }.orEmpty() }
            .testTag(if (isToday) "calendarTodayRow" else "calendarDayHeader"),
            horizontalAlignment = Alignment.CenterHorizontally) {
            Text(Dates.weekdayShort(day).removeSuffix("."), style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, maxLines = 1,
                color = when {
                    isToday -> MaterialTheme.colorScheme.primary
                    weekend -> tones.textTertiary
                    else -> tones.textSecondary
                })
            Box(Modifier.size(circle).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent),
                contentAlignment = Alignment.Center) {
                Text(day.dayOfMonth.toString(), style = MaterialTheme.typography.titleLarge, maxLines = 1,
                    fontWeight = if (isToday) FontWeight.Bold else FontWeight.Normal,
                    color = if (isToday) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface)
            }
        }
        Spacer(Modifier.width(Space.s))
        Column(Modifier.weight(1f)) {
            holiday?.let {
                Text(it, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, color = tones.danger,
                    modifier = Modifier.padding(top = 2.dp, bottom = 6.dp))
            }
            CalendarScheduleCards(day, entries, today, privateCalendars, emptyText = if (isToday) "Heute keine Termine" else "Keine Termine", onOpen = onOpen)
        }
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

/**
 * Monat zum Wischen (folgt dem Finger, Nachbarmonate schon gezeichnet), darunter die Termine des gewählten Tages. Ein
 * Tippen wählt den Tag, ein zweites Tippen öffnet ihn; ein Tag aus dem Nachbarmonat blättert dorthin.
 */
@Composable
private fun CalendarMonthPager(anchor: LocalDate, selectedDay: LocalDate, index: CalendarDayIndex, snapshot: CalendarSnapshot, today: LocalDate,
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
    val currentSelected by rememberUpdatedState(selectedDay)
    val pickDay: (LocalDate) -> Unit = { day -> if (day == currentSelected) onOpenDay(day) else onDay(day) }
    BoxWithConstraints(Modifier.fillMaxSize()) {
        // Raster mit Titeln in den Tagen, darunter die Liste des gewählten Tages.
        val gridHeight = minOf(maxHeight - 120.dp, maxOf(300.dp, maxHeight * (if (wide) 0.72f else 0.6f))).coerceAtLeast(200.dp)
        Column(Modifier.fillMaxSize()) {
            HorizontalPager(state = state, beyondViewportPageCount = 1, modifier = Modifier.fillMaxWidth().height(gridHeight).testTag("calendarMonthPager")) { page ->
                val month = monthOf(page)
                val chosen = if (month == CalendarPaging.page(selectedDay)) selectedDay else null
                CalendarMonthGrid(month, chosen, index, snapshot, today, compact = !wide, onOpen = onOpen, onDay = pickDay)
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
                CalendarScheduleCards(selectedDay, index.on(selectedDay), today, privateCalendars, emptyText = "Keine Termine", onOpen = onOpen)
            }
        }
    }
}

/**
 * Monatsraster (wie `CalendarMonthGrid` auf iOS): so viele Wochen wie der Monat braucht, je Tag die Termine als kleine
 * farbige Zeilen mit Titel (nur ganze Wörter), mehrtägige als durchgehende Balken, bei Überlauf „+n“. Heute als gefüllter
 * Kreis, der gewählte Tag hinterlegt. Am Telefon wählt die Zelle den Tag; auf dem Tablet öffnet ein Termin direkt.
 */
@Composable
private fun CalendarMonthGrid(month: LocalDate, selected: LocalDate?, index: CalendarDayIndex, snapshot: CalendarSnapshot, today: LocalDate,
                              compact: Boolean, onOpen: (CalendarEntry) -> Unit, onDay: (LocalDate) -> Unit) = LimitedFontScale {
    val days = remember(month) { CalendarMonthLayout.days(month) }
    val weeks = maxOf(1, days.size / 7)
    val lane = if (compact) 16.dp else 19.dp
    val number = if (compact) 26.dp else 28.dp
    Column(Modifier.fillMaxSize().background(tones.card).testTag("calendarMonthGrid")) {
        Row(Modifier.fillMaxWidth().height(24.dp), verticalAlignment = Alignment.CenterVertically) {
            listOf("Mo", "Di", "Mi", "Do", "Fr", "Sa", "So").forEachIndexed { position, name ->
                Text(name, Modifier.weight(1f).clearAndSetSemantics {}, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold,
                    color = if (position >= 5) tones.textTertiary else tones.textSecondary, textAlign = TextAlign.Center, maxLines = 1)
            }
        }
        BoxWithConstraints(Modifier.fillMaxSize()) {
            val rowHeight = maxHeight / weeks
            val column = maxWidth / 7
            val capacity = CalendarMonthLayout.lanes(rowHeight.value, number.value + 2f, lane.value)
            Column(Modifier.fillMaxSize()) {
                days.chunked(7).forEach { week ->
                    CalendarMonthWeek(week, month, selected, index, snapshot, today, compact, rowHeight, column, capacity, lane, number, onOpen, onDay)
                }
            }
        }
    }
}

@Composable
private fun CalendarMonthWeek(week: List<LocalDate>, month: LocalDate, selected: LocalDate?, index: CalendarDayIndex, snapshot: CalendarSnapshot,
                              today: LocalDate, compact: Boolean, rowHeight: Dp, column: Dp, capacity: Int, lane: Dp, number: Dp,
                              onOpen: (CalendarEntry) -> Unit, onDay: (LocalDate) -> Unit) {
    val weekEntries = remember(index, week) { index.touching(week) }
    val bars = remember(weekEntries, week) { CalendarDayLayout.bars(weekEntries, week) }
    val byId = remember(weekEntries) { weekEntries.associateBy { it.id } }
    val (visible, hiddenCounts) = remember(bars, capacity) { CalendarDayLayout.visibleBars(bars, week.size, capacity) }
    Box(Modifier.fillMaxWidth().height(rowHeight).clipToBounds()) {
        Row(Modifier.fillMaxSize()) {
            week.forEachIndexed { position, day ->
                CalendarMonthCell(day, month, selected, index.on(day).size, snapshot.holiday(day) != null, today, compact, last = position == 6,
                    modifier = Modifier.weight(1f).fillMaxHeight()) { onDay(day) }
            }
        }
        HorizontalDivider(thickness = 0.5.dp, color = tones.separator)
        visible.forEach { bar ->
            val entry = byId[bar.id] ?: return@forEach
            CalendarChip(entry, Modifier.offset(x = column * bar.first + 1.5.dp, y = number + lane * bar.lane)
                .width(column * (bar.last - bar.first + 1) - 3.dp).height(lane - 2.dp), compact = compact,
                onClick = if (compact) null else ({ onOpen(entry) }))
        }
        week.forEachIndexed { position, day ->
            val hidden = hiddenCounts.getOrElse(position) { 0 }
            if (hidden > 0) {
                Text("+$hidden", fontSize = if (compact) 10.sp else 11.sp, lineHeight = 13.sp, fontWeight = FontWeight.SemiBold, color = tones.textSecondary,
                    maxLines = 1, softWrap = false,
                    modifier = Modifier.offset(x = column * position + 1.5.dp, y = number + lane * (capacity - 1)).width(column - 3.dp).height(lane - 2.dp)
                        .then(if (compact) Modifier.clearAndSetSemantics {} else Modifier.clickable { onDay(day) }
                            .semantics { contentDescription = "$hidden weitere Termine" }.testTag("calendarMoreButton"))
                        .padding(start = 4.dp))
            }
        }
    }
}

@Composable
private fun CalendarMonthCell(day: LocalDate, month: LocalDate, selected: LocalDate?, count: Int, holiday: Boolean, today: LocalDate, compact: Boolean,
                              last: Boolean, modifier: Modifier, onClick: () -> Unit) {
    val inMonth = day.month == month.month
    val isToday = day == today
    val chosen = day == selected
    Box(modifier
        .background(when {
            chosen -> MaterialTheme.colorScheme.primaryContainer.copy(alpha = 0.55f)
            !inMonth -> tones.fill.copy(alpha = 0.5f)
            else -> Color.Transparent
        })
        .then(if (chosen) Modifier.border(1.5.dp, MaterialTheme.colorScheme.primary) else Modifier)
        .clickable(onClick = onClick)
        .clearAndSetSemantics {
            contentDescription = Dates.long(day, today) + when (count) { 0 -> ", keine Termine"; 1 -> ", 1 Termin"; else -> ", $count Termine" }
            this.selected = chosen
        }
        .testTag("calendarMonthDay"), contentAlignment = Alignment.TopCenter) {
        if (!last) Box(Modifier.align(Alignment.CenterEnd).fillMaxHeight().width(0.5.dp).background(tones.separator))
        Box(Modifier.padding(top = 2.dp).size(24.dp).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent),
            contentAlignment = Alignment.Center) {
            Text(day.dayOfMonth.toString(), fontSize = if (compact) 13.sp else 14.sp, maxLines = 1,
                fontWeight = if (isToday || chosen) FontWeight.Bold else FontWeight.Medium,
                color = when {
                    isToday -> MaterialTheme.colorScheme.onPrimary
                    holiday -> tones.danger
                    inMonth -> MaterialTheme.colorScheme.onSurface
                    else -> tones.textTertiary
                })
        }
    }
}

// Tag, 3 Tage, Woche

/**
 * Zeitraster zum Wischen (wie `CalendarTimeGrid` auf iOS): Kopf (Tage und ganztägige Leiste) und Raster folgen gemeinsam
 * dem Finger, die Zeitspalte bleibt stehen. Senkrecht startet es bei der aktuellen Uhrzeit bzw. 7 Uhr; zwei Finger ändern
 * die Stundenhöhe (gespeichert). Die ganztägige Leiste zeigt zwei bzw. drei Zeilen und klappt bei mehr auf.
 */
@Composable
private fun CalendarTimePager(mode: CalendarMode, anchor: LocalDate, step: Long, index: CalendarDayIndex, snapshot: CalendarSnapshot, today: LocalDate,
                              hourHeight: Float, allDayExpanded: Boolean, placeholder: Pair<LocalDateTime, LocalDateTime>?,
                              onHourHeight: (Float) -> Unit, onAllDayExpanded: (Boolean) -> Unit, onAnchor: (LocalDate) -> Unit,
                              onOpen: (CalendarEntry) -> Unit, onCreate: (LocalDateTime, LocalDateTime?) -> Unit, onOpenDay: (LocalDate) -> Unit,
                              onMore: (LocalDate) -> Unit, onMove: (CalendarEntry, LocalDateTime, LocalDateTime) -> Unit,
                              onMovePlaceholder: (LocalDateTime, LocalDateTime) -> Unit) = LimitedFontScale {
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
    // Neuer Entwurf: in den oberen Bereich holen, damit er über dem kurzen Anlegen sichtbar bleibt.
    LaunchedEffect(placeholder == null) {
        val start = placeholder?.first ?: return@LaunchedEffect
        // Eine halbe Stunde Luft darüber: das kurze Anlegen deckt die untere Hälfte ab.
        val minutes = maxOf(0, start.hour * 60 + start.minute - 30)
        delay(60)
        scroll.animateScrollTo(with(density) { (hour * (minutes / 60f)).roundToPx() })
    }
    val page = grid.currentPage
    val lanes = remember(index, page, step) { (-1..1).maxOf { offset -> bannerLanes(daysOf(page + offset), index) } }
    val hasHoliday = remember(snapshot, page, step) { (-1..1).any { offset -> daysOf(page + offset).any { snapshot.holiday(it) != null } } }
    BoxWithConstraints(Modifier.fillMaxSize()) {
        // Maße nach Breite: am Telefon hochkant ist die Woche kompakt (schmale Zeitspalte „07“, kleinere Schrift).
        val narrowScreen = maxWidth < 500.dp
        val gutter = if (step > 3 && narrowScreen) 30.dp else if (narrowScreen) 42.dp else 52.dp
        val columnWidth = (maxWidth - gutter - Space.s) / step.toInt()
        val compact = step > 1 && CalendarGridMath.isCompact(columnWidth.value)
        val laneHeight = if (compact) 19.dp else 22.dp
        val dayHeader = if (compact) 54.dp else 66.dp
        val holidayExtra = if (hasHoliday) 14.dp else 0.dp
        val (rows, toggle) = CalendarGridMath.bannerRows(lanes, allDayExpanded, collapsed = if (compact) 2 else 3)
        val bannerHeight = if (rows > 0) laneHeight * rows + Space.xs else 0.dp
        Column(Modifier.fillMaxSize()) {
            Row(Modifier.fillMaxWidth().height(dayHeader + holidayExtra + bannerHeight)) {
                Column(Modifier.width(gutter).fillMaxHeight()) {
                    Spacer(Modifier.height(dayHeader + holidayExtra))
                    if (toggle) {
                        Box(Modifier.fillMaxWidth().height(bannerHeight), contentAlignment = Alignment.Center) {
                            Box(Modifier.size(width = maxOf(28.dp, gutter), height = 28.dp).clip(RoundedCornerShape(6.dp))
                                .clickable { onAllDayExpanded(!allDayExpanded) }
                                .semantics { contentDescription = if (allDayExpanded) "Ganztägige Termine zuklappen" else "Ganztägige Termine aufklappen" }
                                .testTag("calendarAllDayToggle"), contentAlignment = Alignment.Center) {
                                Icon(if (allDayExpanded) Icons.Filled.KeyboardArrowUp else Icons.Filled.KeyboardArrowDown, null,
                                    tint = tones.textSecondary, modifier = Modifier.size(18.dp))
                            }
                        }
                    }
                }
                HorizontalPager(state = header, userScrollEnabled = false, beyondViewportPageCount = 1, modifier = Modifier.weight(1f).fillMaxHeight()) { shown ->
                    val days = daysOf(shown)
                    Column(Modifier.fillMaxSize().padding(end = Space.s)) {
                        Row(Modifier.fillMaxWidth().height(dayHeader + holidayExtra)) {
                            days.forEach { day ->
                                CalendarGridDayHeader(day, today, snapshot.holiday(day), compact, Modifier.weight(1f)) { onOpenDay(day) }
                            }
                        }
                        if (rows > 0) CalendarBannerRow(days, index, rows, laneHeight, compact, onOpen, onMore)
                    }
                }
            }
            HorizontalDivider(color = tones.separator)
            Row(Modifier.fillMaxSize().testTag("calendarTimeGrid").verticalScroll(scroll, enabled = lifted == null)
                .pointerInput(Unit) {
                    // Zwei Finger: Stundenhöhe ändern; ein Finger bleibt beim Scrollen.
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
                }
                // Mit Entwurf Platz unter 24 Uhr: auch ein später Entwurf lässt sich über das kurze Anlegen holen.
                .padding(bottom = if (placeholder != null) 320.dp else 0.dp)) {
                Column(Modifier.width(gutter)) {
                    (0 until 24).forEach { h ->
                        Box(Modifier.height(hour).fillMaxWidth(), contentAlignment = Alignment.TopEnd) {
                            if (h > 0) Text(CalendarGridMath.hourLabel(h, compact = gutter < 36.dp), fontSize = if (compact) 10.sp else 11.sp,
                                color = tones.textTertiary, maxLines = 1, softWrap = false,
                                modifier = Modifier.padding(end = 5.dp).offset(y = (-7).dp))
                        }
                    }
                }
                HorizontalPager(state = grid, beyondViewportPageCount = 1, userScrollEnabled = lifted == null,
                    modifier = Modifier.weight(1f).height(hour * 24).testTag("calendarGridPager")) { shown ->
                    CalendarGridPage(daysOf(shown), index, today, hour, placeholder, interactive = shown == grid.currentPage, compact = compact,
                        showsTime = CalendarGridMath.showsTime(step.toInt(), phone = !isTabletLayout()),
                        onLift = { lifted = it }, onOpen = onOpen, onMore = onMore, onCreate = onCreate, onMove = onMove, onMovePlaceholder = onMovePlaceholder)
                }
            }
        }
    }
}

private fun bannerLanes(days: List<LocalDate>, index: CalendarDayIndex): Int {
    val header = index.touching(days).filter { it.inHeader }
    if (header.isEmpty()) return 0
    return (CalendarDayLayout.bars(header, days).maxOfOrNull { it.lane } ?: -1) + 1
}

/** Wochentag und Tageszahl über einer Spalte; heute als gefüllter Kreis. Antippen öffnet den Tag. */
@Composable
private fun CalendarGridDayHeader(day: LocalDate, today: LocalDate, holiday: String?, compact: Boolean, modifier: Modifier, onClick: () -> Unit) {
    val isToday = day == today
    val weekend = day.dayOfWeek.value >= 6
    Column(modifier.fillMaxHeight().clickable(onClick = onClick)
        .clearAndSetSemantics { contentDescription = Dates.long(day, today) + holiday?.let { ", $it" }.orEmpty(); selected = isToday }
        .padding(vertical = if (compact) 4.dp else Space.xs), horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(if (compact) 1.dp else 2.dp)) {
        Text(Dates.weekdayShort(day).removeSuffix("."), fontSize = if (compact) 11.sp else 12.sp, lineHeight = 14.sp, fontWeight = FontWeight.SemiBold, maxLines = 1,
            color = when {
                isToday -> MaterialTheme.colorScheme.primary
                weekend -> tones.textTertiary
                else -> tones.textSecondary
            })
        Box(Modifier.size(if (compact) 28.dp else 36.dp).clip(CircleShape).background(if (isToday) MaterialTheme.colorScheme.primary else Color.Transparent),
            contentAlignment = Alignment.Center) {
            Text(day.dayOfMonth.toString(), fontSize = if (compact) 16.sp else 20.sp, lineHeight = if (compact) 18.sp else 22.sp, maxLines = 1,
                fontWeight = if (isToday) FontWeight.Bold else FontWeight.Medium,
                color = if (isToday) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface)
        }
        holiday?.let {
            Text(it, fontSize = if (compact) 9.sp else 11.sp, lineHeight = 12.sp, color = tones.danger, maxLines = 1, overflow = TextOverflow.Ellipsis,
                modifier = Modifier.padding(horizontal = 1.dp))
        }
    }
}

/** Ganztägige, mehrtägige und Einträge der Ebenen als durchgehende Balken in [capacity] Zeilen, sonst „+n“ je Tag. */
@Composable
private fun CalendarBannerRow(days: List<LocalDate>, index: CalendarDayIndex, capacity: Int, laneHeight: Dp, compact: Boolean,
                              onOpen: (CalendarEntry) -> Unit, onMore: (LocalDate) -> Unit) {
    val header = remember(index, days) { index.touching(days).filter { it.inHeader } }
    if (header.isEmpty() || capacity <= 0) return
    val bars = remember(header, days) { CalendarDayLayout.bars(header, days) }
    val byId = remember(header) { header.associateBy { it.id } }
    val (visible, hiddenCounts) = remember(bars, capacity) { CalendarDayLayout.visibleBars(bars, days.size, capacity) }
    BoxWithConstraints(Modifier.fillMaxWidth().height(laneHeight * capacity)) {
        val column = maxWidth / days.size
        visible.forEach { bar ->
            val entry = byId[bar.id] ?: return@forEach
            CalendarChip(entry, Modifier.offset(x = column * bar.first + 1.5.dp, y = laneHeight * bar.lane)
                .width(column * (bar.last - bar.first + 1) - 3.dp).height(laneHeight - 3.dp), compact = compact) { onOpen(entry) }
        }
        days.forEachIndexed { position, day ->
            val hidden = hiddenCounts.getOrElse(position) { 0 }
            if (hidden > 0) {
                Box(Modifier.offset(x = column * position + 1.5.dp, y = laneHeight * (capacity - 1)).width(column - 3.dp).height(laneHeight - 3.dp)
                    .clip(RoundedCornerShape(4.dp)).background(tones.fill).clickable { onMore(day) }
                    .clearAndSetSemantics { contentDescription = "$hidden weitere ganztägige Einträge" }.testTag("calendarBannerMore"),
                    contentAlignment = Alignment.Center) {
                    Text("+$hidden", fontSize = if (compact) 10.sp else 11.sp, lineHeight = 13.sp, fontWeight = FontWeight.SemiBold,
                        color = tones.textSecondary, maxLines = 1, softWrap = false)
                }
            }
        }
    }
}

/** Überlappende Kachel: Rand in Flächenfarbe und leichter Schatten, damit sie sich von der darunter abhebt. */
@Composable
private fun Modifier.stackedTile(stacked: Boolean, compact: Boolean): Modifier {
    if (!stacked) return this
    val shape = RoundedCornerShape(if (compact) 4.dp else 6.dp)
    return shadow(3.dp, shape, clip = false).border(1.5.dp, tones.card, shape)
}

/** Fängt das Aufsetzen ab, damit die freie Fläche darunter kein Anlegen startet (Entwurf, Griffe). */
private fun Modifier.consumeDowns(): Modifier = pointerInput(Unit) {
    awaitEachGesture { awaitFirstDown(requireUnconsumed = false).consume() }
}

/**
 * Tage eines Zeitraums im Raster: freie Zeit antippen legt einen Entwurf an (auf die Viertelstunde), langes Drücken und
 * Ziehen zeichnet ihn; Termine in Spalten mit Mindestbreite (`CalendarColumns`), anheben, ziehen, Dauer; der Entwurf ist
 * verschiebbar (auch auf andere Tage) und in der Länge änderbar. Jeder Rasterschritt gibt eine leichte Rückmeldung.
 */
@Composable
private fun CalendarGridPage(days: List<LocalDate>, index: CalendarDayIndex, today: LocalDate, hour: Dp,
                             placeholder: Pair<LocalDateTime, LocalDateTime>?, interactive: Boolean, compact: Boolean, showsTime: Boolean,
                             onLift: (String?) -> Unit, onOpen: (CalendarEntry) -> Unit, onMore: (LocalDate) -> Unit,
                             onCreate: (LocalDateTime, LocalDateTime?) -> Unit,
                             onMove: (CalendarEntry, LocalDateTime, LocalDateTime) -> Unit,
                             onMovePlaceholder: (LocalDateTime, LocalDateTime) -> Unit) {
    val haptics = LocalHapticFeedback.current
    val density = LocalDensity.current
    val hourPx = with(density) { hour.toPx() }
    var lifted by remember { mutableStateOf<String?>(null) }
    var delta by remember { mutableStateOf(Offset.Zero) }
    var active by remember { mutableStateOf<String?>(null) }
    var resize by remember { mutableFloatStateOf(0f) }
    var draftDelta by remember { mutableStateOf(Offset.Zero) }
    var draftResize by remember { mutableFloatStateOf(0f) }
    /** Zuletzt angetippter Termin liegt oben (auch wenn er teils von einem späteren verdeckt war). */
    var front by remember(days.first()) { mutableStateOf<String?>(null) }
    /** Gezeichneter Entwurf: Tag, Druckstelle und aktuelle Fingerhöhe. */
    var sketch by remember { mutableStateOf<Triple<LocalDate, Float, Float>?>(null) }
    fun snapped(px: Float): Int = CalendarGridMath.snapped(px, hourPx, SnapMinutes)
    fun startAt(day: LocalDate, y: Float): LocalDateTime =
        day.atStartOfDay().plusMinutes(CalendarGridMath.tapStart(CalendarGridMath.minuteAt(y, hourPx).toFloat()).toLong())
    fun sketchRange(value: Triple<LocalDate, Float, Float>): Pair<LocalDateTime, LocalDateTime> {
        val top = minOf(value.second, value.third)
        val bottom = maxOf(value.second, value.third)
        val begin = startAt(value.first, top)
        val length = if (bottom - top < 8f * density.density) 60 else maxOf(SnapMinutes, snapped(bottom - top))
        return begin to begin.plusMinutes(length.toLong())
    }

    // Leichte Rückmeldung je Viertelstunde bzw. Tag beim Ziehen.
    val dragging = lifted != null || sketch != null || draftDelta != Offset.Zero || draftResize != 0f || resize != 0f
    val dragStep = when {
        lifted != null -> snapped(delta.y) * 10 + (delta.x / 40f).toInt()
        sketch != null -> sketch?.let { snapped(it.third - it.second) } ?: 0
        else -> snapped(draftDelta.y) * 10 + (draftDelta.x / 40f).toInt() + snapped(draftResize) * 1000 + snapped(resize) * 100000
    }
    LaunchedEffect(dragStep) { if (dragging) haptics.performHapticFeedback(HapticFeedbackType.TextHandleMove) }

    BoxWithConstraints(Modifier.fillMaxSize().padding(end = Space.s)) {
        val columnWidth = maxWidth / days.size
        val columnPx = with(density) { columnWidth.toPx() }
        (0 until 24).forEach { h -> HorizontalDivider(Modifier.offset(y = hour * h), thickness = 0.5.dp, color = tones.separator) }
        Row(Modifier.fillMaxSize()) {
            days.forEachIndexed { position, day ->
                val dayEntries = remember(index, day) { index.on(day).filter { !it.inHeader } }
                val holdsActive = dayEntries.any { it.id == lifted || it.id == active } || placeholder?.first?.toLocalDate() == day
                Box(Modifier.weight(1f).fillMaxHeight().zIndex(if (holdsActive) 10f else 0f)
                    .pointerInput(day, interactive, hourPx) {
                        if (!interactive) return@pointerInput
                        awaitEachGesture {
                            val down = awaitFirstDown()
                            var up: PointerInputChange? = null
                            val longPress = try {
                                withTimeout(viewConfiguration.longPressTimeoutMillis) { up = waitForUpOrCancellation() }
                                false
                            } catch (timeout: PointerEventTimeoutCancellationException) {
                                true
                            }
                            if (!longPress) {
                                // Kurz angetippt: erst einen angehobenen Termin loslassen, sonst Entwurf ab der Viertelstunde.
                                val change = up ?: return@awaitEachGesture
                                change.consume()
                                if (active != null) active = null else onCreate(startAt(day, change.position.y), null)
                                return@awaitEachGesture
                            }
                            haptics.performHapticFeedback(HapticFeedbackType.LongPress)
                            active = null
                            sketch = Triple(day, down.position.y, down.position.y)
                            onLift("sketch")
                            try {
                                while (true) {
                                    val event = awaitPointerEvent()
                                    val change = event.changes.firstOrNull { it.id == down.id } ?: break
                                    change.consume()
                                    if (!change.pressed) break
                                    sketch = sketch?.copy(third = change.position.y)
                                }
                                sketch?.let { value ->
                                    val (start, end) = sketchRange(value)
                                    onCreate(start, end)
                                }
                            } finally {
                                sketch = null
                                onLift(null)
                            }
                        }
                    }) {
                    Box(Modifier.fillMaxHeight().width(0.5.dp).background(tones.separator))
                    val usable = maxOf(0f, columnWidth.value - 3f)
                    // Gleichzeitige Termine überlappend (`CalendarOverlap`): spätere eingerückt darüber, jede Kachel mit Titel.
                    val titleMinutes = CalendarOverlap.titleMinutes(hour.value)
                    val tiles = remember(dayEntries, usable, titleMinutes) {
                        CalendarOverlap.layout(dayEntries, day, usable, CalendarColumns.minimumWidth(usable), titleMinutes)
                    }
                    val byId = remember(dayEntries) { dayEntries.associateBy { it.id } }
                    tiles.forEach { tile ->
                        if (tile.isMore) {
                            androidx.compose.runtime.key(tile.id) {
                                CalendarMoreTile(tile.hidden.size, compact,
                                    Modifier.offset(x = (tile.leading + 1f).dp, y = hour * (tile.startMinute / 60f))
                                        .width(maxOf(4.dp, (tile.width - 1f).dp))
                                        .height(maxOf(CalendarColumns.TEXT_MINIMUM_HEIGHT.dp, hour * ((tile.endMinute - tile.startMinute) / 60f) - 1.dp))
                                        .zIndex(tile.z.toFloat())
                                        .stackedTile(tile.isStacked, compact)) { if (interactive) onMore(day) }
                            }
                            return@forEach
                        }
                        val entry = byId[tile.id] ?: return@forEach
                        androidx.compose.runtime.key(tile.id) {
                            val top = hour * (tile.startMinute / 60f)
                            val baseHeight = maxOf(CalendarColumns.TEXT_MINIMUM_HEIGHT.dp, hour * ((tile.endMinute - tile.startMinute) / 60f) - 1.dp)
                            val width = maxOf(4.dp, (tile.width - 1f).dp)
                            val movable = interactive && entry.occurrence?.canEdit == true && !entry.isBanner && !entry.pending
                            val isLifted = lifted == entry.id
                            val isActive = active == entry.id
                            val minuteShift = if (isLifted) snapped(delta.y) else 0
                            val dayShift = if (isLifted) CalendarGridMath.dayShift(delta.x, columnPx, position, days.size) else 0
                            val extra = if (isActive) hour * (snapped(resize) / 60f) else 0.dp
                            val height = maxOf(CalendarColumns.TEXT_MINIMUM_HEIGHT.dp, baseHeight + extra)
                            Box(Modifier.offset(x = (tile.leading + 1f).dp + columnWidth * dayShift, y = top + hour * (minuteShift / 60f))
                                .width(width).height(height)
                                .zIndex(if (isLifted || isActive) 200f else if (front == entry.id) 150f else tile.z.toFloat())
                                .graphicsLayer { if (isLifted) { scaleX = 1.04f; scaleY = 1.04f } }
                                .shadow(if (isLifted || isActive) 8.dp else 0.dp, RoundedCornerShape(6.dp))
                                .stackedTile(tile.isStacked && !isLifted && !isActive, compact)
                                .then(if (movable) Modifier.pointerInput(entry.id, entry.start, entry.end) {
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
                                            val dayChange = CalendarGridMath.dayShift(delta.x, columnPx, position, days.size)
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
                                CalendarBlock(entry, day, Modifier.fillMaxSize(), compact = compact, showsTime = showsTime) {
                                    if (active != null && active != entry.id) active = null
                                    // Teils verdeckt: nach vorn holen und öffnen.
                                    front = entry.id
                                    onOpen(entry)
                                }
                                if (isLifted) {
                                    Text(entry.start.plusMinutes(minuteShift.toLong()).format(clock), fontSize = 11.sp, fontWeight = FontWeight.Bold,
                                        color = entry.textOnTint(), maxLines = 1, softWrap = false,
                                        modifier = Modifier.offset(y = (-20).dp).clip(CircleShape).background(entry.tint()).padding(horizontal = 6.dp, vertical = 1.dp))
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
                                        .consumeDowns()
                                        .semantics { contentDescription = "Dauer ändern" }.testTag("calendarResizeHandle"),
                                        contentAlignment = Alignment.Center) {
                                        Box(Modifier.size(26.dp, 10.dp).clip(CircleShape).background(tones.card).border(2.dp, entry.tint(), CircleShape))
                                    }
                                }
                            }
                        }
                    }
                    sketch?.takeIf { it.first == day }?.let { value ->
                        val (start, end) = sketchRange(value)
                        val minutes = ChronoUnit.MINUTES.between(day.atStartOfDay(), start)
                        val length = ChronoUnit.MINUTES.between(start, end).coerceAtLeast(15)
                        CalendarDraftShape(start, end, compact, live = true,
                            modifier = Modifier.offset(x = 1.5.dp, y = hour * (minutes / 60f)).zIndex(300f).width(columnWidth - 3.dp)
                                .height(maxOf(CalendarColumns.TEXT_MINIMUM_HEIGHT.dp, hour * (length / 60f) - 1.dp)))
                    }
                    placeholder?.takeIf { it.first.toLocalDate() == day }?.let { (start, end) ->
                        val minuteShift = snapped(draftDelta.y)
                        val dayChange = CalendarGridMath.dayShift(draftDelta.x, columnPx, position, days.size)
                        val shownStart = start.plusMinutes(minuteShift.toLong())
                        val length = (ChronoUnit.MINUTES.between(start, end) + snapped(draftResize)).coerceAtLeast(SnapMinutes.toLong())
                        val minutes = ChronoUnit.MINUTES.between(day.atStartOfDay(), shownStart)
                        val blockHeight = maxOf(CalendarColumns.TEXT_MINIMUM_HEIGHT.dp, hour * (length / 60f) - 1.dp)
                        Box(Modifier.offset(x = 1.5.dp + columnWidth * dayChange, y = hour * (minutes / 60f)).zIndex(300f)
                            .semantics {
                                customActions = listOf(
                                    CustomAccessibilityAction("Eine Viertelstunde später") { onMovePlaceholder(start.plusMinutes(15), end.plusMinutes(15)); true },
                                    CustomAccessibilityAction("Eine Viertelstunde länger") { onMovePlaceholder(start, end.plusMinutes(15)); true },
                                )
                            }) {
                            CalendarDraftShape(shownStart, shownStart.plusMinutes(length), compact, live = false,
                                modifier = Modifier.width(columnWidth - 3.dp).height(blockHeight)
                                    .pointerInput(start, end) {
                                        detectDragGestures(
                                            onDragEnd = {
                                                val change = snapped(draftDelta.y)
                                                val days2 = CalendarGridMath.dayShift(draftDelta.x, columnPx, position, days.size)
                                                draftDelta = Offset.Zero
                                                CalendarGridMath.shifted(start, end, days2, change)?.let { (newStart, newEnd) ->
                                                    if ((change != 0 || days2 != 0) && newStart.toLocalDate() == day.plusDays(days2.toLong())) onMovePlaceholder(newStart, newEnd)
                                                }
                                            },
                                            onDragCancel = { draftDelta = Offset.Zero },
                                        ) { change, amount ->
                                            change.consume()
                                            draftDelta += amount
                                        }
                                    }
                                    .consumeDowns()
                                    .testTag("calendarPlaceholder"))
                            Box(Modifier.offset(x = maxOf(0.dp, columnWidth / 2 - 22.dp), y = blockHeight - 12.dp).size(44.dp, 24.dp)
                                .pointerInput(start, end) {
                                    detectVerticalDragGestures(
                                        onDragEnd = {
                                            val change = snapped(draftResize)
                                            draftResize = 0f
                                            CalendarGridMath.resizedEnd(start, end, change, SnapMinutes)?.let { newEnd -> onMovePlaceholder(start, newEnd) }
                                        },
                                        onDragCancel = { draftResize = 0f },
                                    ) { change, amount ->
                                        change.consume()
                                        draftResize += amount
                                    }
                                }
                                .consumeDowns()
                                .semantics { contentDescription = "Länge des neuen Termins ändern" }.testTag("calendarPlaceholderHandle"),
                                contentAlignment = Alignment.Center) {
                                Box(Modifier.size(26.dp, 10.dp).clip(CircleShape).background(tones.card).border(2.dp, MaterialTheme.colorScheme.primary, CircleShape))
                            }
                        }
                    }
                }
            }
        }
        // Jetzt-Linie: dünn über alle Tage, kräftig mit Punkt am heutigen Tag.
        val todayIndex = days.indexOf(today)
        if (todayIndex >= 0) {
            val now = Live.clock()
            val y = hour * ((now.hour * 60 + now.minute) / 60f)
            if (days.size > 1) Box(Modifier.offset(y = y).fillMaxWidth().height(1.dp).background(tones.danger.copy(alpha = 0.35f)))
            Box(Modifier.offset(x = columnWidth * todayIndex, y = y - 1.dp).width(columnWidth).height(2.dp).background(tones.danger))
            Box(Modifier.offset(x = columnWidth * todayIndex - 5.dp, y = y - 5.dp).size(10.dp).clip(CircleShape).background(tones.danger))
        }
    }
}

/** Aussehen des Entwurfs: Akzentfarbe, „Neuer Termin“ (nur ganze Wörter) und die Zeit. */
@Composable
private fun CalendarDraftShape(start: LocalDateTime, end: LocalDateTime, compact: Boolean, live: Boolean, modifier: Modifier) {
    val shape = RoundedCornerShape(6.dp)
    val size = if (compact) 10.sp else 12.sp
    val measure = rememberCalendarMeasure(size)
    val timeMeasure = rememberCalendarMeasure(if (compact) 9.sp else 11.sp, FontWeight.Normal)
    val onPrimary = MaterialTheme.colorScheme.onPrimary
    BoxWithConstraints(modifier.shadow(6.dp, shape).clip(shape).background(MaterialTheme.colorScheme.primary.copy(alpha = if (live) 0.85f else 1f))
        .border(1.dp, tones.card, shape).padding(horizontal = if (compact) 3.dp else 5.dp, vertical = 1.dp)) {
        val available = maxWidth.value - 1f
        val line = with(LocalDensity.current) { (size * 1.24f).toDp() }
        val rows = ((maxHeight - 2.dp) / line).toInt().coerceAtLeast(1)
        val time = "${start.format(clock)} bis ${end.format(clock)}"
        val showsTime = rows >= 2
        val fit = remember(available, rows, measure) { CalendarTextFit.fit("Neuer Termin", available, if (showsTime && rows <= 2) 1 else (rows - 1).coerceIn(1, 2), measure) }
        Column {
            if (fit is CalendarTextFit.Result.Lines) CalendarFittedLines(fit.lines, size * fit.scale, onPrimary)
            if (showsTime) {
                val label = when {
                    timeMeasure(time) <= available -> time
                    timeMeasure(start.format(clock)) <= available -> start.format(clock)
                    else -> null
                }
                label?.let { Text(it, color = onPrimary, fontSize = if (compact) 9.sp else 11.sp, lineHeight = 13.sp, maxLines = 1, softWrap = false) }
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
        Column(Modifier.verticalScroll(rememberScrollState()).padding(horizontal = Space.l, vertical = Space.m).navigationBarsPadding(),
            verticalArrangement = Arrangement.spacedBy(Space.s)) {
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
                Spacer(Modifier.width(Space.s))
                Text("Ganztägig", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                Spacer(Modifier.width(Space.xs))
                Switch(draft.allDay, { onChange(draft.copy(allDay = it)) })
            }
            if (!draft.allDay) Secondary("Zeit ändern: Entwurf im Raster ziehen, der Griff unten ändert die Länge.")
            // Wiederholung direkt bei der Zeit (wie im vollen Formular).
            CalendarRepeatRows(draft, onChange = onChange, indent = false)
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
