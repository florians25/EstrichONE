package de.estrichone.android.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.automirrored.outlined.StickyNote2
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Error
import androidx.compose.material.icons.filled.Flag
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.RadioButtonUnchecked
import androidx.compose.material.icons.filled.UploadFile
import androidx.compose.material.icons.filled.Videocam
import androidx.compose.material.icons.outlined.AddCircleOutline
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Gesture
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.Layers
import androidx.compose.material.icons.outlined.Map
import androidx.compose.material.icons.outlined.PersonPin
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material.icons.outlined.PushPin
import androidx.compose.material.icons.outlined.WbSunny
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.ApiDate
import de.estrichone.core.AppModules
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteStatus
import de.estrichone.core.Dates
import de.estrichone.core.DiaryJournal
import de.estrichone.core.InitialInspectionOverview
import de.estrichone.core.MaterialAccess
import de.estrichone.core.OnSiteBoard
import de.estrichone.core.PlannedJob
import de.estrichone.core.WorkItemKind
import de.estrichone.core.WorkItemStatus
import de.estrichone.core.chatBauakteGroup
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

/** Tablet: „Bauakte vor Ort“ gemerkt (Gerät); ohne Wahl gilt [Live.onSiteDefault]. */
private const val ON_SITE_KEY = "ui:bauakteVorOrt"

/** „Bauakte vor Ort“ zeigen? Nur auf Tablets in breiten Fenstern (Querformat); Telefone behalten die bisherige Bauakte. */
@Composable
fun onSiteAvailable(): Boolean {
    val configuration = androidx.compose.ui.platform.LocalConfiguration.current
    return configuration.smallestScreenWidthDp >= 600 && configuration.screenWidthDp >= 840
}

/** Gemerkte Wahl „Vor Ort“ bzw. „Alle Details“ und das Setzen (auf dem Gerät, gilt für alle Bauakten). */
@Composable
fun rememberOnSitePreference(session: Session): Pair<Boolean, (Boolean) -> Unit> {
    val backend = session.store.backend
    var value by remember(session) { mutableStateOf(backend.meta(ON_SITE_KEY)?.let { it == "1" } ?: Live.onSiteDefault) }
    return value to { next: Boolean ->
        value = next
        backend.transaction { backend.setMeta(ON_SITE_KEY, if (next) "1" else "0") }
    }
}

/**
 * Tablet-Ansicht „Bauakte vor Ort“ (Querformat, breite Fenster): oben große runde Knöpfe für Status (öffnet den
 * Statuswechsel), Tagesbericht und Einsatz abschließen (keine Zeiterfassung), darunter drei Spalten „Zur Information“ (nur lesen), „Zur Bearbeitung“
 * (offene Punkte, Tippen öffnet den Editor) und „Dokumentieren“ (große Kacheln), unter den ersten beiden „Zusätzlich
 * erfasst“. Große Trefferflächen für die Bedienung mit Handschuhen. Alles aus der lokalen Ablage (offline), Erfasstes über
 * die bestehende Übertragung. Zusammenstellung und Reihenfolge: [OnSiteBoard] (Kern, getestet). Alle übrigen Bereiche
 * stehen unter „Bereiche der Bauakte“, die vollständige Bauakte über „Alle Details“.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun BauakteOnSite(b: Bauakte, session: Session, viewOnly: Boolean, padding: PaddingValues, onAllDetails: () -> Unit) {
    val nav = LocalNav.current
    val model = LocalModel.current
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val chat by session.chat.collectAsState()
    val today = remember { LocalDate.now(Dates.zone) }
    val day = today.toString()
    val diary by session.local(b.id) { session.service.diary(b.id) }
    val tasks by session.local(b.id) { session.service.tasks(b.id) }
    val inspections by session.local(b.id) { session.service.inspections(b.id) }
    val acceptances by session.local(b.id) { session.service.acceptances(b.id) }
    val files by session.local(b.id) { session.service.files(b.id) }
    val notes by session.local(b.id) { session.service.notes(b.id) }
    val customer by session.local(b.id) { session.service.contact(b.customerId) }
    val jobs by produceState<List<PlannedJob>>(emptyList(), b.id, nav.planChanged) {
        value = session.weekPlan()?.assignments.orEmpty()
            .filter { it.day == day && it.bauakteId.equals(b.id, ignoreCase = true) }
            .sortedBy { it.startTime ?: "99" }
    }
    // Abschluss je Bauakte und Tag gemerkt, ohne Uhrzeit (keine Zeiterfassung).
    var finished by remember(b.id, day) { mutableStateOf(OnSiteBoard.isFinished(session.store.backend, b.id, day)) }
    var statusMenu by remember { mutableStateOf(false) }
    val inspection = remember(b, inspections, jobs) { InitialInspectionOverview(b, inspections, jobs, day).status }
    val input = OnSiteBoard.Input(
        today = day,
        statusTitle = b.phase.label,
        finished = finished,
        todayDiaryTexts = diary.filter { it.day == today }.map { it.text.ifBlank { "Tagesbericht" } },
        stage = OnSiteBoard.Stage.of(b.status),
        diaryOn = modules.isOn(AppModules.DIARY),
        inspectionsOn = modules.isOn(AppModules.INSPECTIONS),
        acceptanceOn = modules.isOn(AppModules.ACCEPTANCE),
        tasksOn = modules.anyOn(AppModules.TASKS, AppModules.DEFECTS),
        initialInspection = inspection,
        acceptances = acceptances.size,
        measurements = inspections.count { it.isCmMeasurement },
        openWork = tasks.filter { it.status != WorkItemStatus.Done }
            .map { OnSiteBoard.WorkPoint(it.id, it.title, it.kind == WorkItemKind.Defect, it.dueDate?.toString()) },
        viewOnly = viewOnly,
    )
    val material = MaterialAccess.of(modules, permissions, cancelled = b.status == BauakteStatus.Cancelled)
    val chatOn = chat?.isAvailable == true && chat?.readOnly != true
    val scope = rememberCoroutineScope()
    val openChat: () -> Unit = {
        scope.launch {
            val group = runCatching { withContext(Dispatchers.IO) { session.api.chatBauakteGroup(b.id) } }.getOrNull()
            nav.openChat(group?.conversationId?.takeIf { group.member })
        }
    }
    val capture: (SiteTask) -> Unit = { task -> nav.captureTask = task.with(b.id) }
    val area: (AreaKind) -> Unit = { kind -> nav.push(Route.Area(b.id, kind)) }

    // Knöpfe oben: Status öffnet den bestehenden Statuswechsel, Tagesbericht den Editor; Abschluss merkt nur „heute
    // abgeschlossen“ (keine Uhrzeit) und öffnet den Tagesbericht, wenn heute noch keiner erfasst ist.
    val runStep: (OnSiteBoard.StepKind) -> Unit = { kind ->
        when (kind) {
            OnSiteBoard.StepKind.Status -> if (!viewOnly) statusMenu = true
            OnSiteBoard.StepKind.Report -> nav.captureTask = CaptureRequest(SiteTask.Diary, b.id)
            OnSiteBoard.StepKind.Finish -> {
                OnSiteBoard.markFinished(session.store.backend, b.id, day)
                finished = true
                if (modules.isOn(AppModules.DIARY) && !OnSiteBoard.hasReport(input)) {
                    nav.captureTask = CaptureRequest(SiteTask.Diary, b.id)
                } else {
                    model.message("Einsatz abgeschlossen.")
                }
            }
        }
        Unit
    }
    val openTodo: (OnSiteBoard.Todo) -> Unit = { todo ->
        val done = todo.state == OnSiteBoard.State.Done
        when (todo.kind) {
            OnSiteBoard.TodoKind.Report -> if (done) area(AreaKind.Diary) else runStep(OnSiteBoard.StepKind.Report)
            OnSiteBoard.TodoKind.InitialInspection -> capture(SiteTask.Inspection)
            OnSiteBoard.TodoKind.Measurement -> if (done) area(AreaKind.Protocols) else capture(SiteTask.Measurement)
            OnSiteBoard.TodoKind.Acceptance -> if (done) area(AreaKind.Protocols) else capture(SiteTask.Acceptance)
            is OnSiteBoard.TodoKind.Work -> area(AreaKind.Tasks)
        }
    }

    val stacked = LocalDensity.current.fontScale >= 1.5f
    Column(Modifier.verticalScroll(rememberScrollState()).padding(padding.content(extraBottom = 24)).testTag("bauakteOnSite"),
        verticalArrangement = Arrangement.spacedBy(Space.l)) {
        OnSiteHeader(b, onAllDetails)
        OnSiteSteps(OnSiteBoard.steps(input), b, stacked, canChangeStatus = !viewOnly, runStep) {
            PhaseMenu(statusMenu, { statusMenu = false }, b, session)
        }
        val info: @Composable () -> Unit = {
            InfoColumn(b, session, customer?.name, customer?.phone, notes.filter { it.isPinned }.mapNotNull { it.text.ifBlank { null } }, jobs, diary, split = !stacked)
        }
        val work: @Composable () -> Unit = {
            WorkColumn(OnSiteBoard.todos(input), material.canSee, openTodo, onAllDetails) { nav.push(Route.Material(b.id, focus = false)) }
        }
        val document: @Composable () -> Unit = {
            DocumentColumn(OnSiteBoard.tiles(modules.isOn(AppModules.ACCEPTANCE), chatOn, viewOnly), viewOnly, onTile = { tile ->
                when (tile) {
                    OnSiteBoard.Tile.Photo -> capture(SiteTask.Photo)
                    OnSiteBoard.Tile.Video -> capture(SiteTask.Video)
                    OnSiteBoard.Tile.Note -> capture(SiteTask.Note)
                    OnSiteBoard.Tile.Signature -> capture(SiteTask.Acceptance)
                    OnSiteBoard.Tile.Document -> capture(SiteTask.Upload)
                    OnSiteBoard.Tile.Chat -> openChat()
                }
            }, onMore = { nav.captureOpenFor = b.id })
        }
        val captured: @Composable () -> Unit = {
            val items = buildList {
                files.forEach { file ->
                    val at = file.time ?: return@forEach
                    val kind = when {
                        file.isVideo -> OnSiteBoard.CapturedKind.Video
                        file.isPhoto -> OnSiteBoard.CapturedKind.Photo
                        else -> OnSiteBoard.CapturedKind.Document
                    }
                    add(OnSiteBoard.Captured("file:${file.id}", kind, file.displayName, at))
                }
                notes.forEach { note -> note.createdAt?.let { add(OnSiteBoard.Captured("note:${note.id}", OnSiteBoard.CapturedKind.Note, note.text.trim(), it)) } }
                diary.forEach { entry ->
                    ApiDate.parse(entry.createdAt)?.let {
                        add(OnSiteBoard.Captured("diary:${entry.id}", OnSiteBoard.CapturedKind.Diary, entry.text.lineSequence().firstOrNull()?.ifBlank { null } ?: "Bautagebuch", it))
                    }
                }
            }
            CapturedSection(OnSiteBoard.capturedToday(items, today, Dates.zone), files.associateBy { it.id }, session) { item ->
                when (item.kind) {
                    OnSiteBoard.CapturedKind.Photo, OnSiteBoard.CapturedKind.Video -> nav.push(Route.Photo(item.id.removePrefix("file:")))
                    OnSiteBoard.CapturedKind.Document -> area(AreaKind.Documents)
                    OnSiteBoard.CapturedKind.Note -> area(AreaKind.Notes)
                    OnSiteBoard.CapturedKind.Diary -> area(AreaKind.Diary)
                }
            }
        }
        if (stacked) {
            info()
            work()
            document()
            captured()
        } else {
            // Links „Zur Information“ über zwei Spalten (alles Wichtige ohne Blättern), rechts Bearbeiten und Dokumentieren.
            Row(horizontalArrangement = Arrangement.spacedBy(Space.l), verticalAlignment = Alignment.Top) {
                Column(Modifier.weight(2f), verticalArrangement = Arrangement.spacedBy(Space.l)) {
                    info()
                    captured()
                }
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(Space.l)) {
                    work()
                    document()
                }
            }
        }
    }
}

@Composable
private fun OnSiteHeader(b: Bauakte, onAllDetails: () -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(b.numberText, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
                Spacer(Modifier.width(Space.s))
                PhaseChip(b.phase, Modifier.testTag("onSiteStatusBadge"))
            }
            Text(b.title, style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
        }
        OutlinedButton(onClick = onAllDetails, modifier = Modifier.heightIn(min = 48.dp).testTag("onSiteAllDetails")) { Text("Alle Details") }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun OnSiteSteps(steps: List<OnSiteBoard.Step>, b: Bauakte, stacked: Boolean, canChangeStatus: Boolean, onStep: (OnSiteBoard.StepKind) -> Unit,
                        statusMenu: @Composable () -> Unit) {
    SectionCard(padding = PaddingValues(Space.l)) {
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.xl), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            steps.forEach { step ->
                if (step.kind == OnSiteBoard.StepKind.Status) {
                    // Status farbig mit Bezeichnung; Antippen öffnet den Statuswechsel (nur mit Berechtigung).
                    val color = phaseColor(b.phase)
                    Box {
                        Row(
                            Modifier.clip(RoundedCornerShape(16.dp))
                                .then(if (canChangeStatus) Modifier.clickable(role = Role.Button, onClickLabel = "Status ändern") { onStep(step.kind) } else Modifier)
                                .padding(Space.s)
                                .then(if (stacked) Modifier.fillMaxWidth() else Modifier)
                                .clearAndSetSemantics {
                                    contentDescription = if (canChangeStatus) "Status: ${step.detail}. Ändern" else "Status: ${step.detail}"
                                    if (canChangeStatus) role = Role.Button
                                }
                                .testTag("onSiteStep-Status"),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Box(Modifier.size(64.dp).background(phaseSoft(b.phase), CircleShape).border(2.dp, color, CircleShape),
                                contentAlignment = Alignment.Center) {
                                Box(Modifier.size(22.dp).background(color, CircleShape))
                            }
                            Spacer(Modifier.width(Space.m))
                            Column {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Text(step.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                                    if (canChangeStatus) Icon(Icons.Filled.ArrowDropDown, null, tint = tones.textSecondary)
                                }
                                Text(step.detail, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold, color = color)
                            }
                        }
                        statusMenu()
                    }
                    return@forEach
                }
                val done = step.state == OnSiteBoard.State.Done
                val state = if (done) "erledigt" else "offen"
                Row(
                    Modifier.clip(RoundedCornerShape(16.dp)).clickable(role = Role.Button) { onStep(step.kind) }.padding(Space.s)
                        .then(if (stacked) Modifier.fillMaxWidth() else Modifier)
                        .clearAndSetSemantics { contentDescription = "${step.title}, $state, ${step.detail}"; role = Role.Button }
                        .testTag("onSiteStep-${step.kind.name}"),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Box(Modifier.size(64.dp).background(if (done) tones.success else MaterialTheme.colorScheme.primary, CircleShape),
                        contentAlignment = Alignment.Center) {
                        Icon(if (done) Icons.Filled.Check else stepIcon(step.kind), null, tint = Color.White, modifier = Modifier.size(30.dp))
                    }
                    Spacer(Modifier.width(Space.m))
                    Column {
                        Text(step.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                        Text(step.detail, style = MaterialTheme.typography.bodyMedium, color = if (done) tones.success else tones.textSecondary)
                    }
                }
            }
        }
    }
}

private fun stepIcon(kind: OnSiteBoard.StepKind): ImageVector = when (kind) {
    OnSiteBoard.StepKind.Status -> Icons.Filled.Flag
    OnSiteBoard.StepKind.Report -> Icons.AutoMirrored.Outlined.MenuBook
    OnSiteBoard.StepKind.Finish -> Icons.Filled.Flag
}

@Composable
private fun ColumnTitle(text: String) {
    Text(text, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.SemiBold,
        modifier = Modifier.padding(start = 4.dp, bottom = Space.s).semantics { heading() })
}

@Composable
private fun BlockTitle(text: String, icon: ImageVector) {
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.semantics { heading() }) {
        Icon(icon, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(18.dp))
        Spacer(Modifier.width(Space.s))
        Text(text, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, color = tones.textSecondary)
    }
}

@Composable
private fun InfoCard(content: @Composable ColumnScope.() -> Unit) {
    SectionCard(Modifier.padding(bottom = Space.m), padding = PaddingValues(Space.l)) {
        Column(verticalArrangement = Arrangement.spacedBy(Space.s), content = content)
    }
}

/** Spalte „Zur Information“ (nur lesen): Adresse mit Karte, Ansprechpartner mit Anrufen, Hinweise, Kennwerte, Einsatz, Noch zu tun. */
@Composable
private fun InfoColumn(b: Bauakte, session: Session, customerName: String?, customerPhone: String?, pinned: List<String>, jobs: List<PlannedJob>,
                       diary: List<de.estrichone.core.DiaryEntry>, split: Boolean) {
    val context = LocalContext.current
    val facts = remember(b) { session.keyFacts(b) }
    val largeText = LocalDensity.current.fontScale >= 1.5f
    val dispo = jobs.mapNotNull { it.notes?.trim()?.ifBlank { null } }.distinct()
    val openTasks = remember(diary) { DiaryJournal.latestOpenTasks(diary) }
    val blocks = OnSiteBoard.infoBlocks(
        hasSiteContact = b.siteContactName != null || b.siteContactPhone != null || customerName != null,
        hasHints = b.siteNotesAndAccess != null || pinned.isNotEmpty() || dispo.isNotEmpty(),
        hasKeyFacts = facts.isNotEmpty(),
        hasToday = jobs.isNotEmpty(),
        hasOpenTasks = openTasks != null,
    )
    val render: @Composable (OnSiteBoard.InfoBlock) -> Unit = { block ->
            when (block) {
                OnSiteBoard.InfoBlock.Address -> InfoCard {
                    BlockTitle("Adresse", Icons.Outlined.Place)
                    Text(b.addressLine ?: "Adresse fehlt", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold,
                        color = if (b.addressLine == null) tones.warning else Color.Unspecified)
                    if (b.addressLine != null || b.hasLocation) {
                        OutlinedButton(onClick = { Links.route(context, b.addressLine, b.latitude, b.longitude) },
                            modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).testTag("onSiteMap")) {
                            Icon(Icons.Outlined.Map, null, Modifier.size(18.dp))
                            Text("Route und Karte", Modifier.padding(start = Space.s))
                        }
                    }
                }
                OnSiteBoard.InfoBlock.SiteContact -> InfoCard {
                    BlockTitle("Ansprechpartner vor Ort", Icons.Outlined.PersonPin)
                    if (b.siteContactName != null || b.siteContactPhone != null) {
                        ContactLine(b.siteContactName ?: b.siteContactPhone.orEmpty(), "Vor Ort", b.siteContactPhone)
                    }
                    if (customerName != null) ContactLine(customerName, "Kunde", customerPhone)
                }
                OnSiteBoard.InfoBlock.Hints -> Column(Modifier.padding(bottom = Space.m), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                    HintPoints("Hinweise und Zugang", b.siteNotesAndAccess, Icons.Filled.Error)
                    pinned.forEach { HintPoints("Angeheftete Notiz", it, Icons.Outlined.PushPin) }
                    dispo.forEach { HintPoints("Hinweis der Disposition für heute", it, Icons.Outlined.ChatBubbleOutline) }
                }
                // Kenndaten kompakt zweispaltig (Bezeichnung, Wert), direkt nach der Adresse; bei großer Schrift untereinander.
                OnSiteBoard.InfoBlock.KeyFacts -> Box(Modifier.testTag("onSiteKeyFacts")) {
                    InfoCard {
                        BlockTitle("Kenndaten", Icons.Outlined.Layers)
                        facts.forEach { (label, value) ->
                            if (largeText) {
                                Column(Modifier.semantics(mergeDescendants = true) {}) {
                                    Text(label, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
                                    Text(value, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                                }
                            } else {
                                Row(Modifier.fillMaxWidth().semantics(mergeDescendants = true) {}, verticalAlignment = Alignment.Top) {
                                    Text(label, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.weight(0.38f))
                                    Spacer(Modifier.width(Space.m))
                                    Text(value, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(0.62f))
                                }
                            }
                        }
                    }
                }
                OnSiteBoard.InfoBlock.Today -> InfoCard {
                    BlockTitle("Heutiger Einsatz", Icons.Outlined.WbSunny)
                    jobs.forEach { job ->
                        Column(Modifier.semantics(mergeDescendants = true) {}) {
                            Text(listOfNotNull(job.startTime?.take(5)?.let { "ab $it Uhr" }, job.activity).joinToString(", "),
                                style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                            val team = job.people.map { it.name }
                            if (job.crewName != null || team.isNotEmpty()) {
                                Secondary(listOfNotNull(job.crewName, team.takeIf { it.isNotEmpty() }?.joinToString(", ")).joinToString(": "))
                            }
                            if (job.resources.isNotEmpty()) Secondary(job.resources.joinToString(", ") { it.name })
                        }
                    }
                }
                OnSiteBoard.InfoBlock.OpenTasks -> openTasks?.let { entry ->
                    val date = entry.day?.let { Dates.date(it) }
                    HintPoints(if (date != null) "Noch zu tun laut Tagesbericht vom $date" else "Noch zu tun laut letztem Tagesbericht",
                        entry.journal.openTasks, Icons.Outlined.Description, Modifier.padding(bottom = Space.m))
                }
            }
    }
    Column(Modifier.testTag("onSiteInfo")) {
        ColumnTitle("Zur Information")
        if (split) {
            // Breit: links der Ort (Adresse, Ansprechpartner, heutiger Einsatz), rechts die Baustelle (Kenndaten, Hinweise, Noch zu tun).
            val (place, site) = OnSiteBoard.infoColumns(blocks)
            Row(horizontalArrangement = Arrangement.spacedBy(Space.l), verticalAlignment = Alignment.Top) {
                Column(Modifier.weight(1f)) { place.forEach { render(it) } }
                Column(Modifier.weight(1f)) { site.forEach { render(it) } }
            }
        } else {
            blocks.forEach { render(it) }
        }
    }
}

@Composable
private fun ContactLine(name: String, role: String, phone: String?) {
    val context = LocalContext.current
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(name, style = MaterialTheme.typography.bodyLarge)
            Text(role, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
        }
        if (!phone.isNullOrBlank()) {
            Surface(onClick = { Links.call(context, phone) }, shape = CircleShape, color = MaterialTheme.colorScheme.primary,
                modifier = Modifier.size(56.dp).semantics { contentDescription = "$name anrufen" }) {
                Box(contentAlignment = Alignment.Center) { Icon(Icons.Filled.Phone, null, tint = MaterialTheme.colorScheme.onPrimary) }
            }
        }
    }
}

/** Spalte „Zur Bearbeitung“: offene Punkte mit Stand, darunter Materialbedarf und „Alle Bereiche der Bauakte“ (Alle Details). */
@Composable
private fun WorkColumn(todos: List<OnSiteBoard.Todo>, showsMaterial: Boolean, onTodo: (OnSiteBoard.Todo) -> Unit, onAllAreas: () -> Unit,
                       onMaterial: () -> Unit) {
    val open = OnSiteBoard.openCount(todos)
    Column {
        ColumnTitle(if (open == 0) "Zur Bearbeitung" else "Zur Bearbeitung ($open)")
        SectionCard(Modifier.testTag("onSiteTodos")) {
            if (todos.isEmpty()) Secondary("Nichts offen.", Modifier.padding(Space.l))
            todos.forEachIndexed { index, todo ->
                if (index > 0) RowDivider(56.dp)
                val (icon, tint) = when (todo.state) {
                    OnSiteBoard.State.Done -> Icons.Filled.CheckCircle to tones.success
                    OnSiteBoard.State.Open -> Icons.Filled.RadioButtonUnchecked to MaterialTheme.colorScheme.primary
                    OnSiteBoard.State.Attention -> Icons.Filled.Error to tones.warning
                }
                Row(
                    Modifier.fillMaxWidth().heightIn(min = 64.dp).clickable(role = Role.Button) { onTodo(todo) }
                        .padding(horizontal = Space.l, vertical = Space.s)
                        .semantics(mergeDescendants = true) {}.testTag("onSiteTodo-${todo.id}"),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Icon(icon, null, tint = tint, modifier = Modifier.size(26.dp))
                    Spacer(Modifier.width(Space.m))
                    Column(Modifier.weight(1f)) {
                        Text(todo.title, style = MaterialTheme.typography.bodyLarge)
                        Text(todo.status, style = MaterialTheme.typography.bodyMedium,
                            color = if (todo.state == OnSiteBoard.State.Attention) tones.warning else tones.textSecondary)
                    }
                    Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = tones.textTertiary)
                }
            }
        }
        // Weniger ist mehr: Materialbedarf direkt, alle übrigen Bereiche gesammelt unter „Alle Details“.
        SectionCard(Modifier.padding(top = Space.m)) {
            if (showsMaterial) {
                RowItem("Materialbedarf", icon = Icons.Outlined.Inventory2, showChevron = true, onClick = onMaterial, modifier = Modifier.testTag("onSiteMaterial"))
                RowDivider(64.dp)
            }
            RowItem("Alle Bereiche der Bauakte", icon = Icons.Outlined.Description, showChevron = true, onClick = onAllAreas,
                modifier = Modifier.testTag("onSiteAllAreas"))
        }
    }
}

/** Spalte „Dokumentieren“: Kachelraster mit zwei Spalten, große Symbole; „Weitere Erfassungen“ öffnet „Erfassen“. */
@Composable
private fun DocumentColumn(tiles: List<OnSiteBoard.Tile>, viewOnly: Boolean, onTile: (OnSiteBoard.Tile) -> Unit, onMore: () -> Unit) {
    Column {
        ColumnTitle("Dokumentieren")
        tiles.chunked(2).forEach { pair ->
            Row(Modifier.padding(bottom = Space.m), horizontalArrangement = Arrangement.spacedBy(Space.m)) {
                pair.forEach { tile ->
                    Surface(onClick = { onTile(tile) }, shape = RoundedCornerShape(16.dp), color = tones.card,
                        modifier = Modifier.weight(1f).heightIn(min = 112.dp).semantics { contentDescription = tileDescription(tile) }
                            .testTag("onSiteTile-${tile.name}")) {
                        Column(Modifier.padding(Space.s), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
                            Icon(tileIcon(tile), null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(34.dp))
                            Spacer(Modifier.heightIn(min = Space.s))
                            Text(tile.title, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center)
                        }
                    }
                }
                if (pair.size == 1) Spacer(Modifier.weight(1f))
            }
        }
        if (!viewOnly) {
            OutlinedButton(onClick = onMore, modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).testTag("onSiteMoreCapture")) {
                Icon(Icons.Outlined.AddCircleOutline, null, Modifier.size(18.dp))
                Text("Weitere Erfassungen", Modifier.padding(start = Space.s))
            }
        }
    }
}

private fun tileIcon(tile: OnSiteBoard.Tile): ImageVector = when (tile) {
    OnSiteBoard.Tile.Photo -> Icons.Filled.PhotoCamera
    OnSiteBoard.Tile.Video -> Icons.Filled.Videocam
    OnSiteBoard.Tile.Note -> Icons.AutoMirrored.Outlined.StickyNote2
    OnSiteBoard.Tile.Signature -> Icons.Outlined.Gesture
    OnSiteBoard.Tile.Document -> Icons.Filled.UploadFile
    OnSiteBoard.Tile.Chat -> Icons.Outlined.ChatBubbleOutline
}

private fun tileDescription(tile: OnSiteBoard.Tile): String = when (tile) {
    OnSiteBoard.Tile.Photo -> "Foto aufnehmen"
    OnSiteBoard.Tile.Video -> "Video aufnehmen"
    OnSiteBoard.Tile.Note -> "Notiz schreiben"
    OnSiteBoard.Tile.Signature -> "Abnahme mit Unterschrift"
    OnSiteBoard.Tile.Document -> "Dokument hochladen"
    OnSiteBoard.Tile.Chat -> "Nachricht im Chat der Baustelle"
}

/** „Zusätzlich erfasst“: heute Erfasstes, neueste zuerst; Fotos mit Vorschaubild. */
@Composable
private fun CapturedSection(items: List<OnSiteBoard.Captured>, files: Map<String, de.estrichone.core.FileItem>, session: Session,
                            onOpen: (OnSiteBoard.Captured) -> Unit) {
    Column(Modifier.testTag("onSiteCaptured")) {
        ColumnTitle("Zusätzlich erfasst")
        SectionCard {
            if (items.isEmpty()) Secondary("Heute noch nichts erfasst.", Modifier.padding(Space.l))
            items.forEachIndexed { index, item ->
                if (index > 0) RowDivider(80.dp)
                Row(
                    Modifier.fillMaxWidth().heightIn(min = 64.dp).clickable(role = Role.Button) { onOpen(item) }
                        .padding(horizontal = Space.l, vertical = Space.s).semantics(mergeDescendants = true) {},
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    val file = files[item.id.removePrefix("file:")]
                    if (file != null && (item.kind == OnSiteBoard.CapturedKind.Photo || item.kind == OnSiteBoard.CapturedKind.Video)) {
                        Thumbnail(file, session, 48.dp) { onOpen(item) }
                    } else {
                        Box(Modifier.size(48.dp).background(tones.infoSoft, RoundedCornerShape(12.dp)), contentAlignment = Alignment.Center) {
                            Icon(capturedIcon(item.kind), null, tint = MaterialTheme.colorScheme.primary)
                        }
                    }
                    Spacer(Modifier.width(Space.m))
                    Column(Modifier.weight(1f).widthIn(min = 0.dp)) {
                        Text(item.title, style = MaterialTheme.typography.bodyLarge, maxLines = 2, overflow = androidx.compose.ui.text.style.TextOverflow.Ellipsis)
                        Secondary("${capturedLabel(item.kind)}, ${Dates.time(item.at)} Uhr")
                    }
                    Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = tones.textTertiary)
                }
            }
        }
    }
}

private fun capturedIcon(kind: OnSiteBoard.CapturedKind): ImageVector = when (kind) {
    OnSiteBoard.CapturedKind.Photo -> Icons.Filled.PhotoCamera
    OnSiteBoard.CapturedKind.Video -> Icons.Filled.Videocam
    OnSiteBoard.CapturedKind.Document -> Icons.Outlined.Description
    OnSiteBoard.CapturedKind.Note -> Icons.AutoMirrored.Outlined.StickyNote2
    OnSiteBoard.CapturedKind.Diary -> Icons.AutoMirrored.Outlined.MenuBook
}

private fun capturedLabel(kind: OnSiteBoard.CapturedKind): String = when (kind) {
    OnSiteBoard.CapturedKind.Photo -> "Foto"
    OnSiteBoard.CapturedKind.Video -> "Video"
    OnSiteBoard.CapturedKind.Document -> "Dokument"
    OnSiteBoard.CapturedKind.Note -> "Notiz"
    OnSiteBoard.CapturedKind.Diary -> "Bautagebuch"
}
