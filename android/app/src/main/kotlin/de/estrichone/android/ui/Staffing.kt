package de.estrichone.android.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGesturesAfterLongPress
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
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
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.Business
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.CloudUpload
import androidx.compose.material.icons.filled.ContentCopy
import androidx.compose.material.icons.filled.DateRange
import androidx.compose.material.icons.filled.Event
import androidx.compose.material.icons.filled.EventBusy
import androidx.compose.material.icons.filled.History
import androidx.compose.material.icons.filled.HowToReg
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Person
import androidx.compose.material.icons.filled.PersonAdd
import androidx.compose.material.icons.filled.PersonOff
import androidx.compose.material.icons.filled.PersonRemove
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.SwapHoriz
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.outlined.AddCircleOutline
import androidx.compose.material.icons.outlined.PersonOutline
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.VerticalDivider
import androidx.compose.material3.adaptive.ExperimentalMaterial3AdaptiveApi
import androidx.compose.material3.adaptive.currentWindowAdaptiveInfo
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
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
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.LayoutCoordinates
import androidx.compose.ui.layout.boundsInRoot
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInRoot
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.zIndex
import androidx.window.core.layout.WindowWidthSizeClass
import de.estrichone.core.ApiDate
import de.estrichone.core.ApiException
import de.estrichone.core.InternalSlot
import de.estrichone.core.removeFromInternal
import de.estrichone.core.DailyStaffing
import de.estrichone.core.Dates
import de.estrichone.core.DispatchDesk
import de.estrichone.core.DispatchText
import de.estrichone.core.FeedbackKind
import de.estrichone.core.PlanChange
import de.estrichone.core.PlanOutcome
import de.estrichone.core.PlanningOutbox
import de.estrichone.core.StaffingCopy
import de.estrichone.core.StaffingDay
import de.estrichone.core.StaffingDesk
import de.estrichone.core.StaffingState
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate
import kotlin.math.roundToInt

/**
 * Tagesbesetzung planen (Recht `planning.manage`, wie StaffingPlanView auf iOS): Personen sind nicht fest einer Kolonne
 * zugeordnet, sondern werden je Tag den Einsätzen zugeteilt. Oben der Tag (Vortag, Folgetag, Kalender), darunter die Einsätze
 * des Tages nach Kolonne mit ihrer Besetzung. Einteilen über ein Auswahlblatt mit Suche und Status (frei, bei anderem Einsatz,
 * abwesend) samt Konflikthinweisen, Herausnehmen und Umsetzen über das Menü der Person, „Besetzung übernehmen“ vom Vortag bzw.
 * aus der Vorwoche wie im Web-Cockpit, darunter „Ohne Einsatz“. Auf dem Tablet (Fensterbreite „expanded“) zweispaltig:
 * links die Einsätze, rechts die Personen; lange drücken und auf einen Einsatz ziehen teilt ein bzw. setzt um.
 *
 * Dieselben Endpunkte wie das Web: `GET /planning/today?day=`, `POST /planning/batch` (`staffUserIds`),
 * `POST /planning/staffing/copy`. Ohne Verbindung bleibt der zuletzt geladene Stand des Tages sichtbar; Änderungen der
 * Besetzung werden vorgemerkt (Warteschlange der Schnelldisposition) und beim nächsten Laden gesendet. Übernehmen geht nur online.
 */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalMaterial3AdaptiveApi::class)
@Composable
fun StaffingScreen(initialDay: String? = null, scene: String? = null) {
    val session = LocalSession.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val desk = remember(session) { StaffingDesk(session.api, session.store.backend) }
    val today = remember { LocalDate.now(Dates.zone) }
    var date by remember { mutableStateOf(initialDay?.let { ApiDate.day(it) } ?: today) }
    var state by remember { mutableStateOf<StaffingState?>(null) }
    var loading by remember { mutableStateOf(true) }
    var refreshing by remember { mutableStateOf(false) }
    var pending by remember { mutableStateOf(emptyList<PlanningOutbox.Entry>()) }
    var notice by remember { mutableStateOf(emptyList<String>()) }
    var picking by remember { mutableStateOf<String?>(null) }
    var proposal by remember { mutableStateOf<StaffingProposal?>(null) }
    var copyScope by remember { mutableStateOf<StaffingCopy.Scope?>(null) }
    var copyMenu by remember { mutableStateOf(false) }
    var choosingDate by remember { mutableStateOf(false) }
    var showsPending by remember { mutableStateOf(false) }
    var reload by remember { mutableIntStateOf(0) }
    var sceneShown by remember { mutableStateOf(false) }
    var planningInternal by remember { mutableStateOf(false) }
    val drag = remember { StaffingDragState() }
    val day = state?.day?.takeIf { it.day == date.toString() }
    // Tablet: Fensterbreite „expanded“ (ab 840 dp) zweispaltig mit Ziehen und Ablegen.
    @Suppress("DEPRECATION")
    val split = currentWindowAdaptiveInfo().windowSizeClass.windowWidthSizeClass == WindowWidthSizeClass.EXPANDED

    suspend fun load() {
        loading = true
        val requested = date.toString()
        if (state?.day?.day != requested) state = withContext(Dispatchers.IO) { desk.cached(requested) }
        val flushed = withContext(Dispatchers.IO) { desk.flush() }
        if (flushed.sent > 0) model.message(DispatchText.sent(flushed.sent))
        notice = flushed.warnings
        pending = withContext(Dispatchers.IO) { desk.outbox.entries() }
        val fresh = withContext(Dispatchers.IO) { desk.load(requested) }
        if (requested == date.toString()) state = fresh
        loading = false
    }

    LaunchedEffect(date, reload) { load() }

    /** Sofort im Stand zeigen, dann senden; ohne Verbindung vormerken, bei Ablehnung den alten Stand zurück. */
    fun perform(changes: List<PlanChange.StaffAssignment>, text: String, done: String) {
        val current = day ?: return
        if (changes.isEmpty()) return
        proposal = null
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
                    state = before
                    model.error(outcome.message)
                }
            }
        }
    }

    fun add(person: StaffingDay.Person, job: StaffingDay.Job) {
        val current = day ?: return
        perform(DailyStaffing.adding(person.id, job.assignmentId, current), "${person.name} bei ${job.title} einteilen", "${person.name} eingeteilt")
    }

    fun remove(person: StaffingDay.Person, job: StaffingDay.Job) {
        val current = day ?: return
        perform(DailyStaffing.removing(person.id, job.assignmentId, current), "${person.name} aus ${job.title} nehmen", "${person.name} herausgenommen")
    }

    fun move(person: StaffingDay.Person, source: String?, job: StaffingDay.Job) {
        val current = day ?: return
        perform(DailyStaffing.moving(person.id, source, job.assignmentId, current), "${person.name} zu ${job.title} umsetzen", "${person.name} umgesetzt")
    }

    /** Person für einen Einsatz gewählt: bei einem anderen Einsatz (nicht Tour derselben Kolonne) nachfragen, sonst einteilen. */
    fun choose(person: StaffingDay.Person, job: StaffingDay.Job) {
        val current = day ?: return
        val others = DailyStaffing.otherJobs(person, job.assignmentId, current)
        if (others.isEmpty()) add(person, job) else proposal = StaffingProposal(person, job, others)
    }

    /** Abgelegte Person: aus einem Einsatz gezogen wird umgesetzt, aus der Personenspalte eingeteilt. */
    fun drop(person: StaffingDay.Person, source: String?, target: String) {
        val job = day?.job(target) ?: return
        if (source == target) return
        if (source != null) move(person, source, job) else choose(person, job)
    }

    /** Person aus einem internen Bereich nehmen (nur mit Verbindung), danach den Tag neu laden. */
    fun removeInternal(person: StaffingDay.Person, slot: InternalSlot) {
        scope.launch {
            runCatching { withContext(Dispatchers.IO) { session.api.removeFromInternal(slot, person.id) } }
                .onSuccess {
                    model.message("${person.name} aus ${slot.areaCode} herausgenommen")
                    load()
                }
                .onFailure { error ->
                    if (error is ApiException && error.isOffline) model.message("Keine Verbindung. Interne Bereiche lassen sich nur mit Verbindung ändern.", FeedbackKind.Warning)
                    else model.error(error.message ?: "Herausnehmen nicht möglich.")
                }
        }
    }

    fun copy(selected: StaffingCopy.Scope, overwrite: Boolean) {
        copyScope = null
        scope.launch {
            when (val outcome = withContext(Dispatchers.IO) { desk.copy(StaffingCopy.request(selected, date, overwrite)) }) {
                is PlanOutcome.Applied -> {
                    model.message(outcome.message)
                    load()
                }
                is PlanOutcome.Failed -> model.error(outcome.message)
                PlanOutcome.Queued -> Unit
            }
        }
    }

    // Screenshots: Auswahl, Übernehmen bzw. Ziehen zeigen, sobald der Tag da ist.
    LaunchedEffect(day != null) {
        val current = day ?: return@LaunchedEffect
        if (scene == null || sceneShown) return@LaunchedEffect
        sceneShown = true
        delay(300)
        when (scene) {
            "auswahl" -> picking = (current.jobs.firstOrNull { it.isUnstaffed } ?: current.jobs.firstOrNull())?.assignmentId
            "uebernehmen" -> copyScope = StaffingCopy.Scope.PreviousWorkday
            "intern" -> planningInternal = true
            "ziehen" -> {
                delay(600)
                val target = DailyStaffing.groups(current).firstOrNull()?.jobs?.firstOrNull()?.assignmentId
                val person = current.free.firstOrNull()
                val bounds = target?.let { drag.targets[it] }
                if (person != null && bounds != null) drag.start(person, null, Offset(bounds.center.x, bounds.top + 40f))
            }
        }
    }

    val actions = StaffingActions(
        onPick = { job -> picking = job.assignmentId },
        onRemove = ::remove,
        onMove = { person, source, job -> move(person, source, job) },
        onChoose = ::choose,
        onDrop = ::drop,
        onRemoveInternal = ::removeInternal,
    )

    ScreenScaffold("Tagesbesetzung", actions = {
        IconButton(onClick = { planningInternal = true }, enabled = day != null, modifier = Modifier.testTag("staffingPlanInternal")) {
            Icon(Icons.Filled.Business, "Intern einplanen (z. B. VERW)")
        }
        Box {
            IconButton(onClick = { copyMenu = true }, enabled = day != null) { Icon(Icons.Filled.ContentCopy, "Besetzung übernehmen") }
            DropdownMenu(expanded = copyMenu, onDismissRequest = { copyMenu = false }) {
                Text("Besetzung übernehmen", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary,
                    modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp))
                StaffingCopy.Scope.entries.forEach { option ->
                    DropdownMenuItem(text = { Text(StaffingCopy.title(option)) },
                        leadingIcon = { Icon(if (option == StaffingCopy.Scope.PreviousWeek) Icons.Filled.DateRange else Icons.Filled.History, null) },
                        onClick = { copyMenu = false; copyScope = option })
                }
            }
        }
    }) { padding ->
        Box(Modifier.fillMaxSize().onGloballyPositioned { drag.origin = it.positionInRoot() }) {
            PullToRefreshBox(isRefreshing = refreshing, onRefresh = {
                scope.launch {
                    refreshing = true
                    load()
                    refreshing = false
                }
            }, modifier = Modifier.fillMaxSize()) {
                val top: LazyListScope.() -> Unit = {
                    item(key = "day") { StaffingDayBar(date, today, onShift = { date = date.plusDays(it) }, onCalendar = { choosingDate = true }) }
                    val current = state
                    if (current != null && !current.isCurrent && current.loadedAt != null && day != null) {
                        item(key = "offline") {
                            Banner("Keine Verbindung, Stand ${DispatchText.stamp(current.loadedAt, today)}. Änderungen der Besetzung werden vorgemerkt.",
                                Icons.Filled.CloudOff, tones.textSecondary, tones.fill)
                        }
                    }
                    if (pending.isNotEmpty()) {
                        item(key = "pending") {
                            val failed = pending.any { it.error != null }
                            Banner(if (failed) "Vorgemerkte Änderung abgelehnt" else DispatchText.pending(pending.size), Icons.Filled.CloudUpload,
                                if (failed) tones.danger else tones.warning, if (failed) tones.dangerSoft else tones.warningSoft,
                                action = "Anzeigen", onAction = { showsPending = true })
                        }
                    }
                    day?.holiday?.let { holiday -> item(key = "holiday") { Banner("Feiertag: $holiday", Icons.Filled.Event, tones.info, tones.infoSoft) } }
                    notice.forEachIndexed { index, text -> item(key = "notice-$index") { Banner(text, Icons.Filled.Warning, tones.warning, tones.warningSoft) } }
                }
                if (split) {
                    Row(Modifier.fillMaxSize()) {
                        LazyColumn(Modifier.weight(1f).fillMaxHeight(), contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                            top()
                            jobsContent(day, loading, state?.message, drag, split = true, actions)
                        }
                        VerticalDivider(Modifier.padding(top = padding.calculateTopPadding()), color = tones.separator)
                        LazyColumn(Modifier.width(380.dp).fillMaxHeight(), contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                            if (day != null) peopleContent(day, drag, split = true, actions)
                        }
                    }
                } else {
                    LazyColumn(contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(Space.m), modifier = Modifier.readable()) {
                        top()
                        jobsContent(day, loading, state?.message, drag, split = false, actions)
                        if (day != null) peopleContent(day, drag, split = false, actions)
                    }
                }
            }
            // Gezogene Person folgt dem Finger.
            drag.person?.let { person ->
                val at = drag.position - drag.origin
                Surface(shape = RoundedCornerShape(20.dp), color = MaterialTheme.colorScheme.primaryContainer, shadowElevation = 6.dp,
                    modifier = Modifier.zIndex(10f).offset { IntOffset((at.x - 24.dp.toPx()).roundToInt(), (at.y - 56.dp.toPx()).roundToInt()) }) {
                    Row(Modifier.padding(horizontal = 14.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                        Icon(Icons.Filled.Person, null, tint = MaterialTheme.colorScheme.onPrimaryContainer, modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(6.dp))
                        Text(person.name, style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.onPrimaryContainer)
                    }
                }
            }
        }
    }

    if (planningInternal && day != null) {
        InternalPlanSheet(day, onDismiss = { planningInternal = false }) {
            planningInternal = false
            scope.launch { load() }
        }
    }
    if (choosingDate) PlanDatePicker(date, null, onPick = { date = it }, onDismiss = { choosingDate = false })
    if (showsPending) {
        PendingSheet(pending, today, onDiscard = { id ->
            scope.launch {
                pending = withContext(Dispatchers.IO) { desk.outbox.discard(id); desk.outbox.entries() }
                reload++
            }
        }, onDismiss = { showsPending = false })
    }
    val pickedJob = day?.job(picking)
    if (day != null && pickedJob != null) {
        StaffingPickerSheet(day, pickedJob, onDismiss = { picking = null }) { person ->
            picking = null
            choose(person, pickedJob)
        }
    }
    proposal?.let { open ->
        AlertDialog(
            onDismissRequest = { proposal = null },
            title = { Text("${open.person.name} ist schon eingeteilt") },
            text = {
                Text("Bereits bei ${open.others.joinToString(", ") { it.title }}. Beim Umsetzen wird ${open.person.name} dort herausgenommen.")
            },
            confirmButton = {
                TextButton(onClick = { add(open.person, open.job) }) { Text("Zusätzlich einteilen") }
                TextButton(onClick = { move(open.person, null, open.job) }) { Text("Hierher umsetzen") }
            },
            dismissButton = { TextButton(onClick = { proposal = null }) { Text("Abbrechen") } },
        )
    }
    copyScope?.let { selected ->
        val request = StaffingCopy.request(selected, date, overwrite = false)
        AlertDialog(
            onDismissRequest = { copyScope = null },
            title = { Text("Besetzung übernehmen") },
            text = { Text("${StaffingCopy.question(request)}\n\n${StaffingCopy.EXPLANATION}") },
            confirmButton = {
                TextButton(onClick = { copy(selected, overwrite = false) }) { Text("Nur leere", fontWeight = FontWeight.SemiBold) }
                TextButton(onClick = { copy(selected, overwrite = true) }) { Text("Alle ersetzen", color = tones.danger) }
            },
            dismissButton = { TextButton(onClick = { copyScope = null }) { Text("Abbrechen") } },
        )
    }
}

/** Person ist schon bei einem anderen Einsatz: zusätzlich einteilen oder hierher umsetzen. */
private data class StaffingProposal(val person: StaffingDay.Person, val job: StaffingDay.Job, val others: List<StaffingDay.Job>)

/** Aktionen der Zeilen (Telefon und Tablet gleich). */
private class StaffingActions(
    val onPick: (StaffingDay.Job) -> Unit,
    val onRemove: (StaffingDay.Person, StaffingDay.Job) -> Unit,
    val onMove: (StaffingDay.Person, String?, StaffingDay.Job) -> Unit,
    val onChoose: (StaffingDay.Person, StaffingDay.Job) -> Unit,
    val onDrop: (StaffingDay.Person, String?, String) -> Unit,
    val onRemoveInternal: (StaffingDay.Person, InternalSlot) -> Unit,
)

/**
 * Ziehen und Ablegen auf dem Tablet: gezogene Person, Fingerposition (Fensterkoordinaten) und die sichtbaren Einsätze als
 * Ablageflächen. Bewusst ohne System-Drag-and-drop, damit es auch mit Bedienungshilfen und in Tests verlässlich ist.
 */
internal class StaffingDragState {
    var person by mutableStateOf<StaffingDay.Person?>(null)
        private set
    var source: String? = null
        private set
    var position by mutableStateOf(Offset.Zero)
    var origin by mutableStateOf(Offset.Zero)
    val targets = mutableStateMapOf<String, Rect>()

    /** Einsatz unter dem Finger. */
    val hovered: String? get() = if (person == null) null else targets.entries.firstOrNull { it.value.contains(position) }?.key

    fun start(person: StaffingDay.Person, source: String?, at: Offset) {
        this.person = person
        this.source = source
        position = at
    }

    /** Ablegen: Ziel oder `null` (daneben). */
    fun finish(): String? {
        val target = hovered
        person = null
        source = null
        return target
    }

    fun cancel() {
        person = null
        source = null
    }
}

/** Lange drücken und ziehen (nur Tablet); beim Loslassen auf einem Einsatz [onDrop]. */
@Composable
private fun Modifier.draggablePerson(drag: StaffingDragState, enabled: Boolean, person: StaffingDay.Person, source: String?,
                                     onDrop: (StaffingDay.Person, String?, String) -> Unit): Modifier {
    if (!enabled) return this
    var coordinates by remember { mutableStateOf<LayoutCoordinates?>(null) }
    val drop by rememberUpdatedState(onDrop)
    return this.onGloballyPositioned { coordinates = it }.pointerInput(person.id, source) {
        detectDragGesturesAfterLongPress(
            onDragStart = { offset -> coordinates?.takeIf { it.isAttached }?.let { drag.start(person, source, it.localToRoot(offset)) } },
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

/** Tag mit Vortag und Folgetag; Tippen auf das Datum öffnet den Kalender. */
@Composable
private fun StaffingDayBar(date: LocalDate, today: LocalDate, onShift: (Long) -> Unit, onCalendar: () -> Unit) {
    SectionCard(padding = PaddingValues(horizontal = 4.dp, vertical = 4.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = { onShift(-1) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowLeft, "Vortag") }
            Column(Modifier.weight(1f).heightIn(min = 48.dp).clip(RoundedCornerShape(12.dp)).clickable(onClickLabel = "Kalender öffnen", onClick = onCalendar)
                .padding(vertical = 6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                Text(Dates.long(date, today), style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1,
                    overflow = TextOverflow.Ellipsis)
                Text(DailyStaffing.dayCaption(date, today), style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
            }
            IconButton(onClick = { onShift(1) }) { Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, "Folgetag") }
        }
    }
}

/** Einsätze nach Kolonne mit Besetzung (bzw. Laden, Hinweis ohne Stand, leerer Tag). */
private fun LazyListScope.jobsContent(day: StaffingDay?, loading: Boolean, message: String?, drag: StaffingDragState, split: Boolean, actions: StaffingActions) {
    when {
        day == null && loading -> item(key = "loading") { SkeletonRows(4) }
        day == null -> item(key = "empty") {
            EmptyState(Icons.Filled.PersonOff, "Keine Tagesbesetzung", message ?: "Für diesen Tag liegt keine Planung vor.")
        }
        day.jobs.isEmpty() && day.internalSlots.isEmpty() -> item(key = "nothing") {
            EmptyState(Icons.Filled.EventBusy, "Nichts eingeplant", "Für diesen Tag ist noch kein Einsatz geplant. Einsätze legen Sie in der Disposition an.")
        }
        else -> {
            item(key = "summary") {
                Text(DailyStaffing.summary(day), style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.padding(start = 4.dp))
            }
            DailyStaffing.groups(day).forEach { group ->
                item(key = "group-${group.id}") { GroupHeader(group) }
                items(group.jobs, key = { "job-${it.assignmentId}" }) { job ->
                    SectionCard(Modifier.dropTarget(drag, split, job.assignmentId)) {
                        JobBlock(job, day, drag, split, actions)
                    }
                }
            }
            if (day.internalSlots.isNotEmpty()) {
                item(key = "internal-header") { SectionHeader("Interne Bereiche", Modifier.padding(top = Space.s)) }
                items(day.internalSlots, key = { "internal-${it.id}" }) { slot ->
                    SectionCard { InternalBlock(slot) { person -> actions.onRemoveInternal(person, slot) } }
                }
            }
        }
    }
}

@Composable
private fun GroupHeader(group: DailyStaffing.Group) {
    Row(Modifier.fillMaxWidth().padding(start = 4.dp, end = 4.dp, top = Space.s).semantics { heading() }, verticalAlignment = Alignment.CenterVertically) {
        if (group.crewId != null) {
            Box(Modifier.size(10.dp).clip(CircleShape).background(parseColor(group.color) ?: MaterialTheme.colorScheme.primary))
            Spacer(Modifier.width(8.dp))
        }
        Text(group.name, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
        Text(group.peopleText, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
    }
}

/** Einsatz als Kopf, darunter je eingeteilte Person eine Zeile und „Person einteilen“. */
@Composable
private fun JobBlock(job: StaffingDay.Job, day: StaffingDay, drag: StaffingDragState, split: Boolean, actions: StaffingActions) {
    Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 8.dp), verticalAlignment = Alignment.Top) {
        Text(job.timeText, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.width(96.dp))
        Column(Modifier.weight(1f)) {
            Text(job.title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Secondary(listOfNotNull(job.activity.takeIf { it.isNotBlank() }, job.number).joinToString(", "), maxLines = 1)
            if (job.isUnstaffed) Text("Niemand eingeteilt", style = MaterialTheme.typography.bodyMedium, color = tones.danger)
            job.notes.forEach { note -> WarningLine(note) }
        }
    }
    job.people.forEach { person ->
        HorizontalDivider(Modifier.padding(start = 56.dp), color = tones.separator)
        JobPersonRow(person, job, day, drag, split, actions)
    }
    HorizontalDivider(Modifier.padding(start = 56.dp), color = tones.separator)
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp).clickable(role = Role.Button, onClickLabel = "Person für ${job.title} wählen") { actions.onPick(job) }
        .padding(start = 20.dp, end = 16.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Filled.PersonAdd, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(22.dp))
        Spacer(Modifier.width(14.dp))
        Text("Person einteilen", style = MaterialTheme.typography.bodyLarge, color = MaterialTheme.colorScheme.primary)
    }
}

@Composable
private fun WarningLine(text: String) {
    Row(Modifier.padding(top = 2.dp), verticalAlignment = Alignment.Top) {
        Icon(Icons.Filled.Warning, null, tint = tones.warning, modifier = Modifier.size(16.dp).padding(top = 2.dp))
        Spacer(Modifier.width(6.dp))
        Text(text, style = MaterialTheme.typography.bodySmall, color = tones.warning)
    }
}

/** Eingeteilte Person mit Konflikten; Menü: umsetzen nach, herausnehmen. Tablet: lange drücken und auf einen anderen Einsatz ziehen. */
@Composable
private fun JobPersonRow(person: StaffingDay.Person, job: StaffingDay.Job, day: StaffingDay, drag: StaffingDragState, split: Boolean, actions: StaffingActions) {
    val conflicts = job.conflictsOf(person.id)
    var menu by remember { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth().heightIn(min = 52.dp).draggablePerson(drag, split, person, job.assignmentId, actions.onDrop)
        .padding(start = 20.dp, end = 4.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(if (conflicts.isEmpty()) Icons.Filled.Person else Icons.Filled.Warning, null,
            tint = if (conflicts.isEmpty()) tones.textSecondary else tones.warning, modifier = Modifier.size(22.dp))
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            Text(person.name, style = MaterialTheme.typography.bodyLarge)
            conflicts.forEach { Text(it.text, style = MaterialTheme.typography.bodySmall, color = tones.warning) }
        }
        Box {
            IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, "${person.name}: Aktionen") }
            DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                val targets = day.jobs.filter { it.assignmentId != job.assignmentId }
                if (targets.isNotEmpty()) {
                    Text("Umsetzen nach", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary,
                        modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp))
                    targets.forEach { target ->
                        DropdownMenuItem(text = { Text(target.label) }, leadingIcon = { Icon(Icons.Filled.SwapHoriz, null) },
                            onClick = { menu = false; actions.onMove(person, job.assignmentId, target) })
                    }
                    HorizontalDivider()
                }
                DropdownMenuItem(text = { Text("Herausnehmen", color = tones.danger) }, leadingIcon = { Icon(Icons.Filled.PersonRemove, null, tint = tones.danger) },
                    onClick = { menu = false; actions.onRemove(person, job) })
            }
        }
    }
}

/** „Ohne Einsatz“ und „Abwesend“; auf dem Tablet zusätzlich „Eingeteilt“ (zum Umsetzen per Ziehen). */
private fun LazyListScope.peopleContent(day: StaffingDay, drag: StaffingDragState, split: Boolean, actions: StaffingActions) {
    item(key = "free-header") {
        SectionHeader("Ohne Einsatz", Modifier.padding(top = if (split) 0.dp else Space.s))
    }
    item(key = "free") { Column {
        SectionCard {
            if (day.free.isEmpty()) RowItem("Alle verfügbaren Personen sind eingeteilt.", icon = Icons.Filled.HowToReg, iconTint = tones.textSecondary)
            day.free.forEachIndexed { index, person ->
                if (index > 0) RowDivider(56.dp)
                PoolRow(person, day, drag, split, actions)
            }
        }
        if (day.free.isNotEmpty()) {
            Secondary(if (split) "Zum Einteilen lange drücken und auf einen Einsatz ziehen oder auf das Plus tippen."
            else "Zum Einteilen auf das Plus tippen und einen Einsatz wählen.", Modifier.padding(start = 4.dp, top = Space.s))
        }
    } }
    if (split) {
        val assigned = DailyStaffing.people(day).filter { DailyStaffing.status(it.id, day).kind == DailyStaffing.Kind.Assigned }
        if (assigned.isNotEmpty()) {
            item(key = "assigned-header") { SectionHeader("Eingeteilt") }
            item(key = "assigned") {
                SectionCard {
                    assigned.forEachIndexed { index, person ->
                        if (index > 0) RowDivider(56.dp)
                        PoolRow(person, day, drag, split, actions)
                    }
                }
            }
        }
    }
    if (day.absent.isNotEmpty()) {
        item(key = "absent-header") { SectionHeader("Abwesend") }
        item(key = "absent") {
            SectionCard {
                day.absent.forEachIndexed { index, absent ->
                    if (index > 0) RowDivider(56.dp)
                    PoolRow(StaffingDay.Person(absent.id, absent.name), day, drag, split, actions)
                }
            }
        }
    }
}

/** Person mit Status; Plus teilt sie einem Einsatz zu (Auswahl), auf dem Tablet auch per Ziehen. */
@Composable
private fun PoolRow(person: StaffingDay.Person, day: StaffingDay, drag: StaffingDragState, split: Boolean, actions: StaffingActions) {
    val status = DailyStaffing.status(person.id, day)
    var menu by remember { mutableStateOf(false) }
    val icon = statusIcon(status.kind)
    val tint = when (status.kind) {
        DailyStaffing.Kind.Free -> MaterialTheme.colorScheme.primary
        DailyStaffing.Kind.Assigned -> tones.textSecondary
        DailyStaffing.Kind.Absent -> tones.warning
    }
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).draggablePerson(drag, split, person, null, actions.onDrop)
        .padding(start = 16.dp, end = 4.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, tint = tint, modifier = Modifier.size(24.dp))
        Spacer(Modifier.width(16.dp))
        Column(Modifier.weight(1f)) {
            Text(person.name, style = MaterialTheme.typography.bodyLarge)
            Text(status.text, style = MaterialTheme.typography.bodyMedium, color = if (status.kind == DailyStaffing.Kind.Absent) tones.warning else tones.textSecondary,
                maxLines = 2, overflow = TextOverflow.Ellipsis)
        }
        val choices = day.jobs.filter { !it.contains(person.id) }
        Box {
            IconButton(onClick = { menu = true }, enabled = choices.isNotEmpty()) {
                Icon(Icons.Outlined.AddCircleOutline, "${person.name} einteilen", tint = if (choices.isEmpty()) tones.textTertiary else MaterialTheme.colorScheme.primary)
            }
            DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                Text("Einteilen bei", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary,
                    modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp))
                choices.forEach { job ->
                    DropdownMenuItem(text = { Text(job.label) }, onClick = { menu = false; actions.onChoose(person, job) })
                }
            }
        }
    }
}

private fun statusIcon(kind: DailyStaffing.Kind): ImageVector = when (kind) {
    DailyStaffing.Kind.Free -> Icons.Outlined.PersonOutline
    DailyStaffing.Kind.Assigned -> Icons.Filled.HowToReg
    DailyStaffing.Kind.Absent -> Icons.Filled.PersonOff
}

/** Auswahl einer Person für einen Einsatz: Suche, frei zuerst, dann bei anderem Einsatz, dann abwesend, je mit Hinweisen. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun StaffingPickerSheet(day: StaffingDay, job: StaffingDay.Job, onDismiss: () -> Unit, onPick: (StaffingDay.Person) -> Unit) {
    var search by remember { mutableStateOf("") }
    val candidates = DailyStaffing.candidates(job.assignmentId, day, search)
    val sections = listOf(
        "Frei" to DailyStaffing.Kind.Free, "Bei anderem Einsatz" to DailyStaffing.Kind.Assigned, "Abwesend" to DailyStaffing.Kind.Absent,
    ).map { (title, kind) -> title to candidates.filter { DailyStaffing.status(it.id, day).kind == kind } }.filter { it.second.isNotEmpty() }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            TextButton(onClick = onDismiss, modifier = Modifier.width(112.dp)) { Text("Abbrechen", maxLines = 1) }
            Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
                Text("Person einteilen", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1)
                Text(job.label, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            Spacer(Modifier.width(112.dp))
        }
        OutlinedTextField(search, { search = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp), singleLine = true,
            placeholder = { Text("Name") }, leadingIcon = { Icon(Icons.Filled.Search, null) }, label = { Text("Suchen") })
        LazyColumn(contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 32.dp), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            if (sections.isEmpty()) {
                item(key = "none") {
                    EmptyState(Icons.Filled.Search, "Niemand gefunden", if (search.isBlank()) "Alle Personen sind bereits bei diesem Einsatz." else "Kein Name passt zur Suche.")
                }
            }
            sections.forEach { (title, people) ->
                item(key = "header-$title") { SectionHeader(title, Modifier.padding(top = 0.dp)) }
                item(key = "card-$title") {
                    SectionCard {
                        people.forEachIndexed { index, person ->
                            if (index > 0) RowDivider(56.dp)
                            CandidateRow(person, job, day) { onPick(person) }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun CandidateRow(person: StaffingDay.Person, job: StaffingDay.Job, day: StaffingDay, onClick: () -> Unit) {
    val status = DailyStaffing.status(person.id, day)
    val hints = DailyStaffing.hints(person, job.assignmentId, day)
    val icon = statusIcon(status.kind)
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clickable(role = Role.Button, onClickLabel = "${person.name} einteilen", onClick = onClick)
        .padding(horizontal = 16.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, tint = if (status.kind == DailyStaffing.Kind.Free) MaterialTheme.colorScheme.primary
            else if (hints.isEmpty()) tones.textSecondary else tones.warning, modifier = Modifier.size(24.dp))
        Spacer(Modifier.width(16.dp))
        Column(Modifier.weight(1f)) {
            Text(person.name, style = MaterialTheme.typography.bodyLarge)
            Secondary(status.text, maxLines = 2)
            hints.forEach { WarningLine(it.text) }
        }
    }
}
