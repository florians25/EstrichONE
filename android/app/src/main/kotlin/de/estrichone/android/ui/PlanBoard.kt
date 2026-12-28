package de.estrichone.android.ui

import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGesturesAfterLongPress
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowForward
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.CloudUpload
import androidx.compose.material.icons.filled.DateRange
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.Event
import androidx.compose.material.icons.filled.EventAvailable
import androidx.compose.material.icons.filled.EventBusy
import androidx.compose.material.icons.filled.History
import androidx.compose.material.icons.filled.LocalShipping
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Person
import androidx.compose.material.icons.filled.PersonAdd
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.Schedule
import androidx.compose.material.icons.filled.Verified
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.outlined.Delete
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.LayoutCoordinates
import androidx.compose.ui.layout.boundsInRoot
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInRoot
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.zIndex
import de.estrichone.android.support.Links
import de.estrichone.core.ApiDate
import de.estrichone.core.ApiException
import de.estrichone.core.DailyStaffing
import de.estrichone.core.Dates
import de.estrichone.core.DayPlan
import de.estrichone.core.DayPlanStop
import de.estrichone.core.DispatchDesk
import de.estrichone.core.DispatchText
import de.estrichone.core.FeedbackKind
import de.estrichone.core.InternalSlot
import de.estrichone.core.PersonName
import de.estrichone.core.PlanChange
import de.estrichone.core.PlanChoice
import de.estrichone.core.PlanOutcome
import de.estrichone.core.PlanningOutbox
import de.estrichone.core.QuickPlan
import de.estrichone.core.StaffingCopy
import de.estrichone.core.StaffingDay
import de.estrichone.core.StaffingDesk
import de.estrichone.core.StaffingState
import de.estrichone.core.removeFromInternal
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate
import kotlin.math.roundToInt

/**
 * Einstieg in die Planung eines Tages (wie DispatchView auf iOS): mit dem Recht `planning.manage` die Disposition zum
 * Bearbeiten ([PlanBoardScreen]), für alle anderen „Wer fährt wohin“ nach Kolonnen, nur zum Lesen ([CrewPlanScreen]).
 */
@Composable
fun DispatchScreen(initialDay: String? = null, scene: String? = null) {
    val permissions by LocalSession.current.permissions.collectAsState()
    if (DispatchDesk.PERMISSION_MANAGE in permissions) PlanBoardScreen(initialDay, scene) else CrewPlanScreen(initialDay, scene)
}

/** Offene Blätter der Seite. */
private sealed interface BoardSheet {
    data class People(val jobId: String) : BoardSheet
    data class Person(val person: StaffingDay.Person) : BoardSheet
    /** Baustelle für einen neuen Einsatz suchen; [person] ist danach schon gewählt. */
    data class PickSite(val person: StaffingDay.Person?) : BoardSheet
    data class Create(val site: PlanChoice, val person: StaffingDay.Person?) : BoardSheet
    data class Internal(val person: StaffingDay.Person?) : BoardSheet
    data class Move(val stopId: String, val crewId: String?, val timeOnly: Boolean) : BoardSheet
    data object Release : BoardSheet
    data object Pending : BoardSheet
}

private enum class JobAction { People, Move, Time, NextFreeDay, Route, Call, Remove }

/**
 * Disposition eines Tages auf einer Seite (wie PlanBoardView auf iOS): oben der Tag, darunter die Personen ohne Einsatz und
 * die Einsätze als Karten mit den eingeteilten Personen.
 *
 * Zwei Wege zur Tagesbesetzung, beide mit großen Tippflächen: am Einsatz „Personen“ (Mehrfachauswahl) oder an der Person
 * (Einsatz wählen, umsetzen, herausnehmen). Auf dem Tablet lassen sich Personen zusätzlich auf eine Karte ziehen. Die
 * Einteilung gilt immer nur für den gezeigten Tag. Verschieben, Uhrzeit und Entfernen stehen im Menü der Karte; Freigabe,
 * Besetzung übernehmen und die Ansicht nach Kolonnen (Reihenfolge, Fahrzeuge, Tausch) im Menü der Seite.
 *
 * Dieselben Endpunkte wie das Web: `GET /planning/today`, `GET /planning/day/{day}`, `POST /planning/batch`. Ohne Verbindung
 * bleibt der zuletzt geladene Stand sichtbar, Änderungen werden vorgemerkt und beim nächsten Laden gesendet.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun PlanBoardScreen(initialDay: String?, scene: String?) {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val desk = remember(session) { StaffingDesk(session.api, session.store.backend) }
    val today = remember { LocalDate.now(Dates.zone) }
    var date by remember { mutableStateOf(initialDay?.let { ApiDate.day(it) } ?: today) }
    // Einsätze und Personen des Tages; vorgemerkte Änderungen sind eingerechnet.
    var state by remember { mutableStateOf<StaffingState?>(null) }
    // Freigabe, Kolonnen, Ansprechpartner und Route zu den Einsätzen desselben Tages.
    var planState by remember { mutableStateOf<DayPlan?>(null) }
    var loading by remember { mutableStateOf(true) }
    var refreshing by remember { mutableStateOf(false) }
    var pending by remember { mutableStateOf(emptyList<PlanningOutbox.Entry>()) }
    var notice by remember { mutableStateOf(emptyList<String>()) }
    var sheet by remember { mutableStateOf<BoardSheet?>(null) }
    var removing by remember { mutableStateOf<StaffingDay.Job?>(null) }
    var copyScope by remember { mutableStateOf<StaffingCopy.Scope?>(null) }
    var pageMenu by remember { mutableStateOf(false) }
    var showsAllFree by remember { mutableStateOf(false) }
    var choosingDate by remember { mutableStateOf(false) }
    var reload by remember { mutableIntStateOf(0) }
    var sceneShown by remember { mutableStateOf(false) }
    val drag = remember { StaffingDragState() }
    val day = state?.day?.takeIf { it.day == date.toString() }
    val plan = planState?.takeIf { it.day == date.toString() }

    suspend fun load() {
        loading = true
        val requested = date.toString()
        if (state?.day?.day != requested) state = withContext(Dispatchers.IO) { desk.cached(requested) }
        val flushed = withContext(Dispatchers.IO) { desk.flush() }
        if (flushed.sent > 0) model.message(DispatchText.sent(flushed.sent))
        notice = flushed.warnings
        pending = withContext(Dispatchers.IO) { desk.outbox.entries() }
        coroutineScope {
            val planning = async(Dispatchers.IO) { desk.dispatch.load(requested).plan }
            val fresh = withContext(Dispatchers.IO) { desk.load(requested) }
            val loadedPlan = planning.await()
            if (requested == date.toString()) {
                state = fresh
                planState = loadedPlan
                loading = false
            }
        }
    }

    LaunchedEffect(date, reload) { load() }

    /** Tagesbesetzung: sofort im Stand zeigen, dann senden; ohne Verbindung vormerken, bei Ablehnung den alten Stand zurück. */
    fun staff(changes: List<PlanChange.StaffAssignment>, text: String, done: String) {
        val current = day ?: return
        if (changes.isEmpty()) return
        val before = state
        state = before?.copy(day = DailyStaffing.applying(changes, current))
        scope.launch {
            when (val outcome = withContext(Dispatchers.IO) { desk.perform(current.day, changes, text) }) {
                is PlanOutcome.Applied -> {
                    model.message(done)
                    load()
                    notice = outcome.warnings
                }
                PlanOutcome.Queued -> {
                    pending = withContext(Dispatchers.IO) { desk.outbox.entries() }
                    state = state?.copy(isCurrent = false)
                    model.message(DispatchDesk.QUEUED, FeedbackKind.Info)
                }
                is PlanOutcome.Failed -> {
                    if (before?.day?.day == date.toString()) state = before
                    model.error(outcome.message)
                }
            }
        }
    }

    /** Einsatz verschieben, Uhrzeit ändern, entfernen: online sofort, ohne Verbindung vormerken. */
    fun perform(change: PlanChange) {
        sheet = null
        removing = null
        scope.launch {
            when (val outcome = withContext(Dispatchers.IO) { desk.dispatch.perform(change) }) {
                is PlanOutcome.Applied -> {
                    model.message(outcome.message)
                    load()
                    notice = outcome.warnings
                }
                PlanOutcome.Queued -> {
                    pending = withContext(Dispatchers.IO) { desk.outbox.entries() }
                    state = state?.copy(isCurrent = false)
                    model.message(DispatchDesk.QUEUED, FeedbackKind.Info)
                }
                is PlanOutcome.Failed -> model.error(outcome.message)
            }
        }
    }

    /** Freigeben, zurücknehmen und Besetzung übernehmen gehen nur mit Verbindung. */
    fun online(action: suspend () -> PlanOutcome) {
        scope.launch {
            when (val outcome = withContext(Dispatchers.IO) { action() }) {
                is PlanOutcome.Applied -> {
                    model.message(outcome.message)
                    load()
                }
                is PlanOutcome.Failed -> model.error(outcome.message)
                PlanOutcome.Queued -> Unit
            }
        }
    }

    fun assign(person: StaffingDay.Person, source: String?, job: StaffingDay.Job, additional: Boolean) {
        val current = day ?: return
        val name = PersonName.short(person.name)
        val changes = if (additional) DailyStaffing.adding(person.id, job.assignmentId, current)
        else DailyStaffing.moving(person.id, source, job.assignmentId, current)
        staff(changes, "$name bei ${job.title} einteilen", "$name bei ${job.title} eingeteilt")
    }

    /** Person aus einem internen Bereich nehmen (nur mit Verbindung), danach den Tag neu laden. */
    fun removeInternal(person: StaffingDay.Person, slot: InternalSlot) {
        scope.launch {
            runCatching { withContext(Dispatchers.IO) { session.api.removeFromInternal(slot, person.id) } }
                .onSuccess {
                    model.message("${PersonName.short(person.name)} aus ${slot.areaCode} herausgenommen")
                    load()
                }
                .onFailure { error ->
                    if (error is ApiException && error.isOffline) model.message("Keine Verbindung. Interne Bereiche lassen sich nur mit Verbindung ändern.", FeedbackKind.Warning)
                    else model.error(error.message ?: "Herausnehmen nicht möglich.")
                }
        }
    }

    /** Andere Seite öffnen; Zurück zeigt wieder den gewählten Tag. */
    fun goTo(route: Route) {
        nav.replace(Route.Dispatch(date.toString()))
        nav.push(route)
    }

    val stops = remember(plan) { plan?.let { p -> (p.crews.flatMap { it.stops } + p.withoutCrew).associateBy { it.assignmentId } }.orEmpty() }

    fun act(job: StaffingDay.Job, action: JobAction) {
        val stop = stops[job.assignmentId]
        when (action) {
            JobAction.People -> sheet = BoardSheet.People(job.assignmentId)
            JobAction.Move -> sheet = BoardSheet.Move(job.assignmentId, job.crewId, timeOnly = false)
            JobAction.Time -> sheet = BoardSheet.Move(job.assignmentId, job.crewId, timeOnly = true)
            JobAction.NextFreeDay -> perform(PlanChange.NextFreeDay(job.assignmentId, job.title))
            JobAction.Route -> stop?.let { Links.route(context, it.address, it.latitude, it.longitude) }
            JobAction.Call -> stop?.siteContactPhone?.let { Links.call(context, it) }
            JobAction.Remove -> removing = job
        }
    }

    // Screenshots: Blatt, Rückfrage oder Ziehen zeigen, sobald der Tag da ist.
    LaunchedEffect(day != null, plan != null) {
        val current = day ?: return@LaunchedEffect
        val currentPlan = plan ?: return@LaunchedEffect
        if (scene == null || sceneShown) return@LaunchedEffect
        sceneShown = true
        delay(300)
        val jobs = DailyStaffing.groups(current).flatMap { it.jobs }
        when (scene) {
            "auswahl" -> sheet = (jobs.firstOrNull { it.isUnstaffed } ?: jobs.firstOrNull())?.let { BoardSheet.People(it.assignmentId) }
            "person" -> sheet = jobs.firstOrNull { !it.isUnstaffed }?.people?.lastOrNull()?.let { BoardSheet.Person(it) }
            "uebernehmen" -> copyScope = StaffingCopy.Scope.PreviousWorkday
            "einplanen" -> sheet = BoardSheet.PickSite(null)
            "verschieben" -> sheet = currentPlan.sortedCrews.firstOrNull { it.stops.isNotEmpty() }?.let { BoardSheet.Move(it.stops.first().assignmentId, it.id, timeOnly = false) }
            "freigabe" -> sheet = BoardSheet.Release
            "ziehen" -> {
                delay(600)
                val bounds = jobs.firstOrNull()?.let { drag.targets[it.assignmentId] }
                val person = current.free.firstOrNull()
                if (person != null && bounds != null) drag.start(person, Offset(bounds.center.x, bounds.top + 40f))
            }
        }
    }

    ScreenScaffold("Disposition", subtitle = Dates.long(date, today), actions = {
        Box {
            IconButton(onClick = { pageMenu = true }, enabled = day != null, modifier = Modifier.testTag("planBoardMenu")) { Icon(Icons.Filled.MoreVert, "Weitere Aktionen") }
            DropdownMenu(expanded = pageMenu, onDismissRequest = { pageMenu = false }) {
                if (plan != null && (plan.stopCount > 0 || plan.release != null)) {
                    DropdownMenuItem(text = { Text(if (plan.release == null) "Plan freigeben" else "Freigabe ansehen") }, leadingIcon = { Icon(Icons.Filled.Verified, null) },
                        onClick = { pageMenu = false; sheet = BoardSheet.Release })
                }
                DropdownMenuItem(text = { Text("Kolonnen und Fahrzeuge") }, leadingIcon = { Icon(Icons.Filled.LocalShipping, null) },
                    onClick = { pageMenu = false; goTo(Route.CrewPlan(date.toString())) }, modifier = Modifier.testTag("planBoardCrews"))
                HorizontalDivider()
                Text("Besetzung übernehmen", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary, modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp))
                StaffingCopy.Scope.entries.forEach { option ->
                    DropdownMenuItem(text = { Text(StaffingCopy.title(option)) },
                        leadingIcon = { Icon(if (option == StaffingCopy.Scope.PreviousWeek) Icons.Filled.DateRange else Icons.Filled.History, null) },
                        onClick = { pageMenu = false; copyScope = option })
                }
            }
        }
    }, floating = {
        if (day != null) ExtendedFloatingActionButton(onClick = { sheet = BoardSheet.PickSite(null) }, icon = { Icon(Icons.Filled.Add, null) },
            text = { Text("Einsatz anlegen") }, modifier = Modifier.testTag("planBoardCreate"))
    }) { padding ->
        BoxWithConstraints(Modifier.fillMaxSize().onGloballyPositioned { drag.origin = it.positionInRoot() }) {
            // Tablet: Karten in Spalten und ab 900 dp alle Personen rechts daneben; sehr große Schrift bleibt einspaltig.
            val largeText = LocalDensity.current.fontScale > 1.3f
            val tablet = maxWidth >= 600.dp && !largeText
            val peopleColumn = maxWidth >= 900.dp && !largeText
            val boardWidth: Dp = if (peopleColumn) maxWidth - PeopleColumnWidth else maxWidth
            val columns = if (tablet) ((boardWidth - 32.dp) / 300.dp).toInt().coerceIn(1, 3) else 1
            val chips = BoardChips(drag, tablet, names = remember(day) { day?.let { DailyStaffing.shortNames(it) }.orEmpty() },
                onPerson = { sheet = BoardSheet.Person(it) },
                onDrop = { person, source, target -> day?.job(target)?.takeIf { source != target && !it.contains(person.id) }?.let { assign(person, source, it, additional = false) } })
            PullToRefreshBox(isRefreshing = refreshing, onRefresh = {
                scope.launch {
                    refreshing = true
                    load()
                    refreshing = false
                }
            }, modifier = Modifier.fillMaxSize()) {
                Row(Modifier.fillMaxSize()) {
                    LazyColumn(Modifier.weight(1f).fillMaxHeight().testTag("planBoard"), contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                        item(key = "days") { DayStrip(date, today, onSelect = { date = it }, onCalendar = { choosingDate = true }) }
                        val current = state
                        if (current != null && !current.isCurrent && current.loadedAt != null && day != null) {
                            item(key = "offline") {
                                Banner("Keine Verbindung. Stand ${DispatchText.stamp(current.loadedAt, today)}, Änderungen werden vorgemerkt.",
                                    Icons.Filled.CloudOff, tones.textSecondary, tones.fill)
                            }
                        }
                        if (pending.isNotEmpty()) {
                            item(key = "pending") {
                                val failed = pending.any { it.error != null }
                                Banner(if (failed) "Vorgemerkte Änderung abgelehnt" else DispatchText.pending(pending.size), Icons.Filled.CloudUpload,
                                    if (failed) tones.danger else tones.warning, if (failed) tones.dangerSoft else tones.warningSoft,
                                    action = "Anzeigen", onAction = { sheet = BoardSheet.Pending })
                            }
                        }
                        day?.holiday?.let { holiday -> item(key = "holiday") { Banner("Feiertag: $holiday", Icons.Filled.Event, tones.info, tones.infoSoft) } }
                        if (plan != null && (plan.stopCount > 0 || plan.release != null)) {
                            item(key = "release") { ReleaseBar(plan, today, onRelease = { sheet = BoardSheet.Release }) }
                        }
                        notice.forEachIndexed { index, text -> item(key = "notice-$index") { Banner(text, Icons.Filled.Warning, tones.warning, tones.warningSoft) } }
                        when {
                            day != null -> {
                                if (!peopleColumn) item(key = "free") { FreeCard(day, chips, showsAllFree) { showsAllFree = true } }
                                jobItems(day, stops, columns, chips, onOpen = { goTo(Route.Bauakte(it.bauakteId)) }, onAction = ::act)
                                if (day.internalSlots.isNotEmpty()) item(key = "internal") { InternalCard(day, chips) }
                                if (!peopleColumn && day.absent.isNotEmpty()) item(key = "absent") { AbsentCard(day, chips) }
                            }
                            loading -> item(key = "loading") { SkeletonRows(4) }
                            else -> item(key = "empty") {
                                EmptyState(Icons.Filled.EventBusy, "Keine Planung", current?.message ?: "Für diesen Tag liegt keine Planung vor.")
                            }
                        }
                    }
                    if (peopleColumn && day != null) {
                        LazyColumn(Modifier.width(PeopleColumnWidth).fillMaxHeight().testTag("planPeopleColumn"),
                            contentPadding = PaddingValues(end = 16.dp, top = padding.calculateTopPadding() + 8.dp, bottom = padding.calculateBottomPadding() + 96.dp),
                            verticalArrangement = Arrangement.spacedBy(Space.m)) {
                            item(key = "free") { FreeCard(day, chips, showsAllFree) { showsAllFree = true } }
                            item(key = "assigned") { AssignedCard(day, chips) }
                            if (day.absent.isNotEmpty()) item(key = "absent") { AbsentCard(day, chips) }
                        }
                    }
                }
            }
            DraggedPerson(drag)
        }
    }

    if (choosingDate) PlanDatePicker(date, null, onPick = { date = it }, onDismiss = { choosingDate = false })
    removing?.let { job ->
        ConfirmDialog("Aus dem Plan nehmen?",
            "${job.activity.ifBlank { "Der Einsatz" }} bei ${job.title} am ${Dates.long(date)} wird aus dem Plan genommen. Die Bauakte bleibt unverändert.",
            "Entfernen", { perform(PlanChange.Remove(job.assignmentId, job.title)) }, { removing = null })
    }
    copyScope?.let { selected ->
        fun copy(overwrite: Boolean) {
            copyScope = null
            online { desk.copy(StaffingCopy.request(selected, date, overwrite)) }
        }
        AlertDialog(
            onDismissRequest = { copyScope = null },
            title = { Text("Besetzung übernehmen") },
            text = { Text("${StaffingCopy.question(StaffingCopy.request(selected, date, overwrite = false))}\n\n${StaffingCopy.EXPLANATION}") },
            confirmButton = {
                TextButton(onClick = { copy(overwrite = false) }) { Text("Nur leere", fontWeight = FontWeight.SemiBold) }
                TextButton(onClick = { copy(overwrite = true) }) { Text("Alle ersetzen", color = tones.danger) }
            },
            dismissButton = { TextButton(onClick = { copyScope = null }) { Text("Abbrechen") } },
        )
    }

    val close = { sheet = null }
    val dayTitle = Dates.long(date)
    val changed: () -> Unit = {
        sheet = null
        reload++
    }
    when (val open = sheet) {
        null -> Unit
        is BoardSheet.People -> {
            val job = day?.job(open.jobId)
            if (day != null && job != null) PlanPeopleSheet(job, day, dayTitle, onDismiss = close) { changes ->
                close()
                val count = changes.lastOrNull()?.userIds?.size ?: 0
                val who = if (count == 1) "1 Person" else "$count Personen"
                staff(changes, "${job.title}: $who einteilen", if (count == 0) "Besetzung geleert" else "$who bei ${job.title}")
            }
        }
        is BoardSheet.Person -> if (day != null) PlanPersonSheet(open.person, day, dayTitle, onDismiss = close) { action ->
            close()
            val name = PersonName.short(open.person.name)
            when (action) {
                is PersonAction.Assign -> assign(open.person, null, action.job, action.additional)
                is PersonAction.Remove -> staff(DailyStaffing.removing(open.person.id, action.job.assignmentId, day), "$name aus ${action.job.title} nehmen", "$name herausgenommen")
                is PersonAction.RemoveInternal -> removeInternal(open.person, action.slot)
                PersonAction.OtherSite -> sheet = BoardSheet.PickSite(open.person)
            }
        }
        is BoardSheet.PickSite -> PlanSiteSheet(desk.dispatch, dayTitle, onDismiss = close, onInternal = { sheet = BoardSheet.Internal(open.person) }) { site ->
            sheet = BoardSheet.Create(site, open.person)
        }
        is BoardSheet.Create -> StaffingQuickSheet(open.site.id, open.site.title, QuickPlan.defaultActivity(null), date.toString(), heading = "Einsatz anlegen",
            chooseActivity = true, planning = true, initialPeople = setOfNotNull(open.person?.id), onDismiss = close, onDone = changed)
        is BoardSheet.Internal -> if (day != null) InternalPlanSheet(day, initialPeople = setOfNotNull(open.person?.id), onDismiss = close, onDone = changed)
        is BoardSheet.Move -> {
            val stop = stops[open.stopId]
            if (plan != null && stop != null) MoveSheet(desk.dispatch, plan, stop, open.crewId, date, open.timeOnly) { change -> if (change == null) close() else perform(change) }
        }
        BoardSheet.Release -> if (plan != null) ReleaseSheet(plan, date, today) { action ->
            close()
            when (action) {
                null -> Unit
                is ReleaseAction.Release -> online { desk.dispatch.release(date, action.until, action.note) }
                ReleaseAction.Withdraw -> online { desk.dispatch.withdraw(date) }
            }
        }
        BoardSheet.Pending -> PendingSheet(pending, today, onDiscard = { id ->
            scope.launch {
                pending = withContext(Dispatchers.IO) { desk.outbox.discard(id); desk.outbox.entries() }
                reload++
            }
        }, onDismiss = close)
    }
}

private val PeopleColumnWidth = 316.dp

// Einsätze

/** Einsätze als Karten, je nach Breite in einer bis drei Spalten. */
private fun LazyListScope.jobItems(day: StaffingDay, stops: Map<String, DayPlanStop>, columns: Int, chips: BoardChips, onOpen: (StaffingDay.Job) -> Unit,
                                   onAction: (StaffingDay.Job, JobAction) -> Unit) {
    val jobs = DailyStaffing.groups(day).flatMap { it.jobs }
    if (jobs.isEmpty()) {
        item(key = "nothing") {
            SectionCard { EmptyState(Icons.Filled.EventBusy, "Noch keine Einsätze", "Mit „Einsatz anlegen“ planen Sie eine Baustelle und die Personen für diesen Tag.") }
        }
        return
    }
    item(key = "jobs-header") { SectionHeader(if (jobs.size == 1) "1 Einsatz" else "${jobs.size} Einsätze", Modifier.padding(top = 0.dp)) }
    jobs.chunked(columns).forEach { row ->
        item(key = "jobs-${row.first().assignmentId}") {
            Row(horizontalArrangement = Arrangement.spacedBy(Space.m), verticalAlignment = Alignment.Top) {
                row.forEach { job ->
                    Box(Modifier.weight(1f)) { JobCard(job, stops[job.assignmentId], chips, onOpen = { onOpen(job) }) { onAction(job, it) } }
                }
                repeat(columns - row.size) { Spacer(Modifier.weight(1f)) }
            }
        }
    }
}

/** Karte eines Einsatzes: Uhrzeit und Kolonne, Baustelle mit Adresse (Tippen öffnet die Bauakte), darunter die Personen. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun JobCard(job: StaffingDay.Job, stop: DayPlanStop?, chips: BoardChips, onOpen: () -> Unit, onAction: (JobAction) -> Unit) {
    SectionCard(Modifier.dropTarget(chips.drag, chips.draggable, job.assignmentId), padding = PaddingValues(start = 16.dp, top = 12.dp, end = 8.dp, bottom = 16.dp)) {
        Row(verticalAlignment = Alignment.Top) {
            Column(Modifier.weight(1f).clip(RoundedCornerShape(12.dp)).clickable(onClickLabel = "Bauakte öffnen", onClick = onOpen).padding(top = 4.dp).testTag("planJob-${job.title}"),
                verticalArrangement = Arrangement.spacedBy(2.dp)) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Text(job.timeText, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, color = MaterialTheme.colorScheme.primary)
                    job.crewName?.let { DotLabel(it, job.crewColor) }
                }
                Text(job.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                if (job.activity.isNotBlank()) Text(job.activity, style = MaterialTheme.typography.bodyMedium)
                job.address?.let { Secondary(it) }
            }
            JobMenu(job, stop, onAction)
        }
        Column(Modifier.padding(top = Space.m, end = 8.dp), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            if (job.isUnstaffed) {
                Text("Noch niemand eingeteilt", style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold, color = tones.warning)
            }
            FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                job.people.forEach { person -> PersonChip(person, chips, source = job.assignmentId, conflict = job.conflictsOf(person.id).isNotEmpty()) }
                Surface(onClick = { onAction(JobAction.People) }, shape = CircleShape, color = tones.infoSoft, contentColor = MaterialTheme.colorScheme.primary,
                    modifier = Modifier.testTag("planPeople-${job.title}").semantics { contentDescription = "Personen für ${job.title} wählen" }) {
                    Row(Modifier.heightIn(min = 48.dp).padding(horizontal = 14.dp), verticalAlignment = Alignment.CenterVertically) {
                        Icon(Icons.Filled.PersonAdd, null, Modifier.size(20.dp))
                        Spacer(Modifier.width(8.dp))
                        Text(if (job.isUnstaffed) "Personen einteilen" else "Personen", style = MaterialTheme.typography.labelLarge, maxLines = 1)
                    }
                }
            }
            (job.conflicts.map { it.text } + job.notes).distinct().forEach { WarningLine(it) }
        }
    }
}

@Composable
private fun JobMenu(job: StaffingDay.Job, stop: DayPlanStop?, onAction: (JobAction) -> Unit) {
    var open by remember { mutableStateOf(false) }
    fun pick(action: JobAction) {
        open = false
        onAction(action)
    }
    Box {
        IconButton(onClick = { open = true }, modifier = Modifier.testTag("planJobMenu-${job.title}")) { Icon(Icons.Filled.MoreVert, "Aktionen für ${job.title}") }
        DropdownMenu(expanded = open, onDismissRequest = { open = false }) {
            DropdownMenuItem(text = { Text("Personen wählen") }, leadingIcon = { Icon(Icons.Filled.PersonAdd, null) }, onClick = { pick(JobAction.People) })
            if (stop != null) {
                HorizontalDivider()
                DropdownMenuItem(text = { Text("Verschieben") }, leadingIcon = { Icon(Icons.AutoMirrored.Filled.ArrowForward, null) }, onClick = { pick(JobAction.Move) })
                DropdownMenuItem(text = { Text("Uhrzeit ändern") }, leadingIcon = { Icon(Icons.Filled.Schedule, null) }, onClick = { pick(JobAction.Time) })
                if (job.crewId != null) {
                    DropdownMenuItem(text = { Text("Auf nächsten freien Tag") }, leadingIcon = { Icon(Icons.Filled.EventAvailable, null) }, onClick = { pick(JobAction.NextFreeDay) })
                }
                if (stop.address != null || stop.siteContactPhone != null) HorizontalDivider()
                if (stop.address != null) DropdownMenuItem(text = { Text("Route starten") }, leadingIcon = { Icon(Icons.Filled.Directions, null) }, onClick = { pick(JobAction.Route) })
                if (stop.siteContactPhone != null) {
                    DropdownMenuItem(text = { Text("${stop.siteContactName ?: "Ansprechpartner"} anrufen") }, leadingIcon = { Icon(Icons.Filled.Phone, null) },
                        onClick = { pick(JobAction.Call) })
                }
            }
            HorizontalDivider()
            DropdownMenuItem(text = { Text("Aus dem Plan nehmen", color = tones.danger) }, leadingIcon = { Icon(Icons.Outlined.Delete, null, tint = tones.danger) },
                onClick = { pick(JobAction.Remove) })
        }
    }
}

@Composable
internal fun DotLabel(text: String, color: String?) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Surface(Modifier.size(9.dp), shape = CircleShape, color = parseColor(color) ?: MaterialTheme.colorScheme.primary) {}
        Spacer(Modifier.width(6.dp))
        Text(text, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
    }
}

@Composable
internal fun WarningLine(text: String) {
    Row(verticalAlignment = Alignment.Top) {
        Icon(Icons.Filled.Warning, null, tint = tones.warning, modifier = Modifier.padding(top = 2.dp).size(16.dp))
        Spacer(Modifier.width(6.dp))
        Text(text, style = MaterialTheme.typography.bodySmall, color = tones.warning)
    }
}

// Personen

/** Was die Kapseln der Personen brauchen: kurze Namen, Antippen und auf dem Tablet das Ziehen. */
private class BoardChips(
    val drag: StaffingDragState,
    val draggable: Boolean,
    val names: Map<String, String>,
    val onPerson: (StaffingDay.Person) -> Unit,
    val onDrop: (StaffingDay.Person, String?, String) -> Unit,
)

/** Person als große Kapsel: Tippen öffnet die Auswahl des Einsatzes, auf dem Tablet auch zum Ziehen (lange drücken). */
@Composable
private fun PersonChip(person: StaffingDay.Person, chips: BoardChips, source: String?, conflict: Boolean = false) {
    Surface(onClick = { chips.onPerson(person) }, shape = CircleShape, color = if (conflict) tones.warningSoft else tones.fill,
        contentColor = if (conflict) tones.warning else MaterialTheme.colorScheme.onSurface,
        modifier = Modifier.draggablePerson(chips.drag, chips.draggable, person, source, chips.onDrop).testTag("planPerson-${person.name}")
            .semantics { contentDescription = person.name }) {
        Row(Modifier.heightIn(min = 48.dp).padding(horizontal = 14.dp), verticalAlignment = Alignment.CenterVertically) {
            if (conflict) {
                Icon(Icons.Filled.Warning, null, Modifier.size(16.dp))
                Spacer(Modifier.width(6.dp))
            }
            Text(chips.names[person.id] ?: person.name, style = MaterialTheme.typography.labelLarge, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun PeopleCard(title: String, count: Int?, tag: String, content: @Composable ColumnScope.() -> Unit) {
    SectionCard(Modifier.testTag(tag), padding = PaddingValues(16.dp)) {
        Row(Modifier.fillMaxWidth().padding(bottom = Space.m).semantics { heading() }, verticalAlignment = Alignment.CenterVertically) {
            Text(title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
            if (count != null) Text("$count", style = MaterialTheme.typography.titleMedium, color = tones.textSecondary)
        }
        content()
    }
}

/** Personen ohne Einsatz. Bei vielen zunächst die ersten zehn, damit die Einsätze im Blick bleiben. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun FreeCard(day: StaffingDay, chips: BoardChips, showsAll: Boolean, onShowAll: () -> Unit) {
    val limit = 10
    val shown = if (showsAll || day.free.size <= limit + 1) day.free else day.free.take(limit)
    PeopleCard("Ohne Einsatz", day.free.size, "planFree") {
        if (day.free.isEmpty()) Secondary("Alle verfügbaren Personen sind eingeteilt.")
        else FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            shown.forEach { PersonChip(it, chips, source = null) }
            if (shown.size < day.free.size) TextButton(onClick = onShowAll) { Text("Alle ${day.free.size} anzeigen") }
        }
    }
}

/** Tablet: wer schon eingeteilt ist und wo, zum Umsetzen per Tippen oder Ziehen. */
@Composable
private fun AssignedCard(day: StaffingDay, chips: BoardChips) {
    val assigned = DailyStaffing.people(day).filter { DailyStaffing.status(it.id, day).kind == DailyStaffing.Kind.Assigned }
    if (assigned.isEmpty()) return
    PeopleCard("Eingeteilt", assigned.size, "planAssigned") {
        assigned.forEach { person ->
            val status = DailyStaffing.status(person.id, day)
            PersonLine(person, (status.jobs.map { it.title } + status.areas).joinToString(", "), chips)
        }
    }
}

@Composable
private fun AbsentCard(day: StaffingDay, chips: BoardChips) {
    PeopleCard("Abwesend", day.absent.size, "planAbsent") {
        day.absent.forEach { absent -> PersonLine(StaffingDay.Person(absent.id, absent.name), DailyStaffing.status(absent.id, day).text, chips) }
    }
}

@Composable
private fun PersonLine(person: StaffingDay.Person, detail: String, chips: BoardChips) {
    Column(Modifier.fillMaxWidth().draggablePerson(chips.drag, chips.draggable, person, null, chips.onDrop).clip(RoundedCornerShape(12.dp))
        .clickable(onClickLabel = "Einsatz wählen") { chips.onPerson(person) }.heightIn(min = 48.dp).padding(vertical = 4.dp), verticalArrangement = Arrangement.Center) {
        Text(person.name, style = MaterialTheme.typography.bodyLarge)
        Secondary(detail, maxLines = 2)
    }
}

/** Einplanungen ohne Baustelle (z. B. VERW Bürozeit). */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun InternalCard(day: StaffingDay, chips: BoardChips) {
    PeopleCard("Interne Bereiche", null, "planInternal") {
        day.internalSlots.forEachIndexed { index, slot ->
            Column(Modifier.padding(top = if (index > 0) Space.l else 0.dp).testTag("planInternal-${slot.areaCode}"), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Surface(Modifier.size(9.dp), shape = CircleShape, color = parseColor(slot.areaColor) ?: MaterialTheme.colorScheme.primary) {}
                        Spacer(Modifier.width(6.dp))
                        Text(slot.label, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                    }
                    Secondary(if (slot.standardRuleId == null) slot.timeText else "${slot.timeText}, Standard")
                }
                slot.notes?.takeIf { it.isNotBlank() }?.let { Secondary(it, maxLines = 2) }
                FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                    slot.people.forEach { PersonChip(it, chips, source = null) }
                }
            }
        }
    }
}

// Ziehen und Ablegen

/** Gezogene Person folgt dem Finger. */
@Composable
private fun DraggedPerson(drag: StaffingDragState) {
    val person = drag.person ?: return
    val at = drag.position - drag.origin
    Surface(shape = CircleShape, color = MaterialTheme.colorScheme.primaryContainer, contentColor = MaterialTheme.colorScheme.onPrimaryContainer, shadowElevation = 6.dp,
        modifier = Modifier.zIndex(10f).offset { IntOffset((at.x - 24.dp.toPx()).roundToInt(), (at.y - 56.dp.toPx()).roundToInt()) }) {
        Row(Modifier.padding(horizontal = 14.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.Person, null, Modifier.size(18.dp))
            Spacer(Modifier.width(6.dp))
            Text(PersonName.short(person.name), style = MaterialTheme.typography.labelLarge)
        }
    }
}

/**
 * Ziehen und Ablegen auf dem Tablet: gezogene Person, Fingerposition (Fensterkoordinaten) und die sichtbaren Einsätze als
 * Ablageflächen. Bewusst ohne System-Drag-and-drop, damit es auch mit Bedienungshilfen und in Tests verlässlich ist.
 */
private class StaffingDragState {
    var person by mutableStateOf<StaffingDay.Person?>(null)
        private set
    var position by mutableStateOf(Offset.Zero)
    var origin by mutableStateOf(Offset.Zero)
    val targets = mutableStateMapOf<String, Rect>()

    /** Einsatz unter dem Finger. */
    val hovered: String? get() = if (person == null) null else targets.entries.firstOrNull { it.value.contains(position) }?.key

    fun start(person: StaffingDay.Person, at: Offset) {
        this.person = person
        position = at
    }

    /** Ablegen: Ziel oder `null` (daneben). */
    fun finish(): String? {
        val target = hovered
        person = null
        return target
    }

    fun cancel() {
        person = null
    }
}

/** Lange drücken und ziehen (nur Tablet); beim Loslassen auf einem Einsatz [onDrop] mit Person, Herkunft und Ziel. */
@Composable
private fun Modifier.draggablePerson(drag: StaffingDragState, enabled: Boolean, person: StaffingDay.Person, source: String?,
                                     onDrop: (StaffingDay.Person, String?, String) -> Unit): Modifier {
    if (!enabled) return this
    var coordinates by remember { mutableStateOf<LayoutCoordinates?>(null) }
    val drop by rememberUpdatedState(onDrop)
    return this.onGloballyPositioned { coordinates = it }.pointerInput(person.id, source) {
        detectDragGesturesAfterLongPress(
            onDragStart = { offset -> coordinates?.takeIf { it.isAttached }?.let { drag.start(person, it.localToRoot(offset)) } },
            onDrag = { change, amount ->
                change.consume()
                drag.position += amount
            },
            onDragEnd = { drag.finish()?.let { target -> drop(person, source, target) } },
            onDragCancel = { drag.cancel() },
        )
    }
}

/** Ablagefläche eines Einsatzes (Tablet): Lage merken, beim Darüberziehen hervorheben. */
@Composable
private fun Modifier.dropTarget(drag: StaffingDragState, enabled: Boolean, id: String): Modifier {
    if (!enabled) return this
    DisposableEffect(id) { onDispose { drag.targets.remove(id) } }
    val active = drag.hovered == id
    return this.onGloballyPositioned { drag.targets[id] = it.boundsInRoot() }
        .then(if (active) Modifier.border(2.dp, MaterialTheme.colorScheme.primary, RoundedCornerShape(CardRadius)) else Modifier)
}
