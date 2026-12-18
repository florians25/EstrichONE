package de.estrichone.android.ui

import androidx.compose.foundation.background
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
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.Error
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.RadioButtonUnchecked
import androidx.compose.material.icons.filled.Videocam
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.Layers
import androidx.compose.material.icons.outlined.Map
import androidx.compose.material.icons.outlined.PersonPin
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material.icons.outlined.PushPin
import androidx.compose.material.icons.outlined.WbSunny
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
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
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.ApiDate
import de.estrichone.core.AppModules
import de.estrichone.core.Bauakte
import de.estrichone.core.BauakteStatus
import de.estrichone.core.Dates
import de.estrichone.core.DiaryJournal
import de.estrichone.core.MaterialAccess
import de.estrichone.core.OnSiteBoard
import de.estrichone.core.PlannedJob
import de.estrichone.core.WorkItemKind
import de.estrichone.core.WorkItemStatus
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
 * Tablet-Ansicht „Bauakte vor Ort“ (Querformat, breite Fenster): im Kopf oben rechts der Status als farbiges Kennzeichen vor
 * „Alle Details“ (Antippen öffnet den Statuswechsel, falls berechtigt), darunter große Schnellaktionen „Route starten“,
 * „Ansprechpartner anrufen“ (bei mehreren mit Auswahl) und „Tagesbericht“ (dasselbe einfache Formular wie auf dem Telefon);
 * Erfassen über den Knopf „Erfassen“ unten. Darunter „Zur Information“ (nur lesen; links Kenndaten, Hinweise und Zugang sowie
 * Baustellenbedingungen, rechts Standort, Bemerkungen, Ansprechpartner und weitere Hinweise), rechts daneben oben „Fotos und Videos“ als Vorschauleiste und „Zur Bearbeitung“
 * (nur Aufgaben und Mängel), unter der Information „Zusätzlich erfasst“ (nur wenn heute etwas dazukam). Große Trefferflächen für die Bedienung mit Handschuhen. Alles aus der lokalen Ablage (offline),
 * Erfasstes über die bestehende Übertragung. Zusammenstellung und Reihenfolge: [OnSiteBoard] (Kern, getestet). Die
 * vollständige Bauakte über „Alle Details“.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun BauakteOnSite(b: Bauakte, session: Session, viewOnly: Boolean, padding: PaddingValues, onAllDetails: () -> Unit) {
    val nav = LocalNav.current
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val today = remember { LocalDate.now(Dates.zone) }
    val day = today.toString()
    val diary by session.local(b.id) { session.service.diary(b.id) }
    val tasks by session.local(b.id) { session.service.tasks(b.id) }
    val files by session.local(b.id) { session.service.files(b.id) }
    val notes by session.local(b.id) { session.service.notes(b.id) }
    val customer by session.local(b.id) { session.service.contact(b.customerId) }
    val jobs by produceState<List<PlannedJob>>(emptyList(), b.id, nav.planChanged) {
        value = session.weekPlan()?.assignments.orEmpty()
            .filter { it.day == day && it.bauakteId.equals(b.id, ignoreCase = true) }
            .sortedBy { it.startTime ?: "99" }
    }
    val context = LocalContext.current
    // Anrufen: Ansprechpartner vor Ort und Kunde (jede Nummer nur einmal).
    val callTargets = buildList {
        b.siteContactPhone?.takeIf { it.isNotBlank() }?.let { add(Triple(b.siteContactName ?: it, "Vor Ort", it)) }
        customer?.phone?.takeIf { it.isNotBlank() && none { t -> t.third == it } }?.let { add(Triple(customer?.name ?: it, "Kunde", it)) }
    }
    var choosingCall by remember { mutableStateOf(false) }
    val input = OnSiteBoard.Input(
        today = day,
        hasRoute = b.addressLine != null || b.hasLocation,
        callNames = callTargets.map { it.first },
        todayDiaryTexts = diary.filter { it.day == today }.map { it.text.ifBlank { "Tagesbericht" } },
        diaryOn = modules.isOn(AppModules.DIARY),
        tasksOn = modules.anyOn(AppModules.TASKS, AppModules.DEFECTS),
        openWork = tasks.filter { it.status != WorkItemStatus.Done }
            .map { OnSiteBoard.WorkPoint(it.id, it.title, it.kind == WorkItemKind.Defect, it.dueDate?.toString()) },
        viewOnly = viewOnly,
    )
    val material = MaterialAccess.of(modules, permissions, cancelled = b.status == BauakteStatus.Cancelled)
    val area: (AreaKind) -> Unit = { kind -> nav.push(Route.Area(b.id, kind)) }

    // Schnellaktionen oben: Route in der Karten-App, Anrufen (bei mehreren mit Auswahl), Tagesbericht mit demselben
    // einfachen Formular wie auf dem Telefon. Keine Zeiterfassung, kein Abschluss des Einsatzes.
    val runStep: (OnSiteBoard.StepKind) -> Unit = { kind ->
        when (kind) {
            OnSiteBoard.StepKind.Route -> Links.route(context, b.addressLine, b.latitude, b.longitude)
            OnSiteBoard.StepKind.Call -> if (callTargets.size == 1) Links.call(context, callTargets.first().third) else choosingCall = true
            OnSiteBoard.StepKind.Report -> nav.captureTask = CaptureRequest(SiteTask.Diary, b.id)
        }
        Unit
    }
    // Aufgabe oder Mangel: im bestehenden Bereich „Aufgaben und Mängel“ öffnen.
    val openTodo: (OnSiteBoard.Todo) -> Unit = { area(AreaKind.Tasks) }

    val stacked = LocalDensity.current.fontScale >= 1.5f
    Column(Modifier.verticalScroll(rememberScrollState()).padding(padding.content()).testTag("bauakteOnSite"),
        verticalArrangement = Arrangement.spacedBy(Space.l)) {
        OnSiteHeader(b, session, canChangeStatus = !viewOnly, onAllDetails)
        OnSiteSteps(OnSiteBoard.steps(input), stacked, runStep) {
            DropdownMenu(choosingCall, { choosingCall = false }) {
                callTargets.forEach { (name, role, phone) ->
                    DropdownMenuItem(text = {
                        Column {
                            Text(name)
                            Text("$role, $phone", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
                        }
                    }, leadingIcon = { Icon(Icons.Filled.Phone, null) }, onClick = { choosingCall = false; Links.call(context, phone) })
                }
            }
        }
        val info: @Composable () -> Unit = {
            InfoColumn(b, session, customer?.name, customer?.phone, notes.filter { it.isPinned }.mapNotNull { it.text.ifBlank { null } }, jobs, diary, split = !stacked)
        }
        // Fotos und Videos weit oben: neueste Aufnahmen aller Tage als Vorschauleiste.
        val media: @Composable () -> Unit = {
            val strip = OnSiteBoard.mediaStrip(files.filter { it.isPhoto || it.isVideo }.map { file ->
                OnSiteBoard.Captured(file.id, if (file.isVideo) OnSiteBoard.CapturedKind.Video else OnSiteBoard.CapturedKind.Photo, file.displayName,
                    file.time ?: java.time.Instant.EPOCH)
            })
            val byId = files.associateBy { it.id }
            MediaSection(strip.mapNotNull { byId[it.id] }, session, canCapture = !viewOnly, onOpen = { nav.push(Route.Photo(it.id)) },
                onAll = { area(AreaKind.Photos) }, onCapture = { nav.push(Route.Camera(b.id)) })
        }
        val work: @Composable () -> Unit = {
            WorkColumn(OnSiteBoard.todos(input), material.canSee, openTodo, onAllDetails) { nav.push(Route.Material(b.id, focus = false)) }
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
            media()
            info()
            work()
            captured()
        } else {
            // Links „Zur Information“ über zwei Spalten (alles Wichtige ohne Blättern), rechts Aufgaben und Mängel.
            Row(horizontalArrangement = Arrangement.spacedBy(Space.l), verticalAlignment = Alignment.Top) {
                Column(Modifier.weight(2f), verticalArrangement = Arrangement.spacedBy(Space.l)) {
                    info()
                    captured()
                }
                // Rechts oben die Fotos und Videos, darunter Aufgaben und Mängel.
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(Space.l)) {
                    media()
                    work()
                }
            }
        }
    }
}

@Composable
private fun OnSiteHeader(b: Bauakte, session: Session, canChangeStatus: Boolean, onAllDetails: () -> Unit) {
    var statusMenu by remember { mutableStateOf(false) }
    // Links Nummer und Bauvorhaben, oben rechts der Status vor „Alle Details“.
    Row(verticalAlignment = Alignment.Top) {
        Column(Modifier.weight(1f)) {
            Text(b.numberText, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            Text(b.title, style = MaterialTheme.typography.headlineSmall, modifier = Modifier.semantics { heading() })
        }
        Spacer(Modifier.width(Space.m))
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
            // Status als farbiges Kennzeichen; Antippen öffnet den Statuswechsel (nur mit Berechtigung).
            Box {
                PhaseChip(b.phase, Modifier.clip(RoundedCornerShape(8.dp))
                    .clickable(enabled = canChangeStatus, onClickLabel = "Status ändern") { statusMenu = true }
                    .heightIn(min = 48.dp)
                    .testTag("onSiteStatusBadge"),
                    dropDown = canChangeStatus)
                PhaseMenu(statusMenu, { statusMenu = false }, b, session)
            }
            OutlinedButton(onClick = onAllDetails, modifier = Modifier.heightIn(min = 48.dp).testTag("onSiteAllDetails")) { Text("Alle Details") }
        }
    }
}

/** Schnellaktionen als große Knöpfe mit Text; was fehlt (Route, Telefon), steht gar nicht erst da. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun OnSiteSteps(steps: List<OnSiteBoard.Step>, stacked: Boolean, onStep: (OnSiteBoard.StepKind) -> Unit,
                        callChoice: @Composable () -> Unit) {
    if (steps.isEmpty()) return
    SectionCard(padding = PaddingValues(Space.l)) {
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.xl), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            steps.forEach { step ->
                val done = step.state == OnSiteBoard.State.Done
                val description = if (step.kind == OnSiteBoard.StepKind.Report) "${step.title}, ${if (done) "erledigt" else "offen"}, ${step.detail}"
                    else "${step.title}, ${step.detail}"
                Box {
                    Row(
                        Modifier.clip(RoundedCornerShape(16.dp)).clickable(role = Role.Button) { onStep(step.kind) }.padding(Space.s)
                            .then(if (stacked) Modifier.fillMaxWidth() else Modifier)
                            .clearAndSetSemantics { contentDescription = description; role = Role.Button }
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
                            Text(step.detail, style = MaterialTheme.typography.bodyMedium, color = if (done) tones.success else tones.textSecondary,
                                maxLines = 2)
                        }
                    }
                    if (step.kind == OnSiteBoard.StepKind.Call) callChoice()
                }
            }
        }
    }
}

private fun stepIcon(kind: OnSiteBoard.StepKind): ImageVector = when (kind) {
    OnSiteBoard.StepKind.Route -> Icons.Filled.Directions
    OnSiteBoard.StepKind.Call -> Icons.Filled.Phone
    OnSiteBoard.StepKind.Report -> Icons.AutoMirrored.Outlined.MenuBook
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

/**
 * Spalte „Zur Information“ (nur lesen): Kenndaten, Standort, Hinweise und Zugang als Hinweisblock, Baustellenbedingungen als
 * ruhige Karte (Bezeichnung links, Wert rechts), Bemerkungen, Ansprechpartner
 * mit Anrufen, weitere Hinweise, Einsatz, Noch zu tun.
 */
@Composable
private fun InfoColumn(b: Bauakte, session: Session, customerName: String?, customerPhone: String?, pinned: List<String>, jobs: List<PlannedJob>,
                       diary: List<de.estrichone.core.DiaryEntry>, split: Boolean) {
    val context = LocalContext.current
    val facts = remember(b) { session.keyFacts(b) }
    val largeText = LocalDensity.current.fontScale >= 1.5f
    val dispo = jobs.mapNotNull { it.notes?.trim()?.ifBlank { null } }.distinct()
    val openTasks = remember(diary) { DiaryJournal.latestOpenTasks(diary) }
    val lists = remember(b.id) { session.service.valueLists() }
    val siteNotes = remember(b.siteNotesAndAccess) { OnSiteBoard.siteNotePoints(b.siteNotesAndAccess) }
    val conditions = OnSiteBoard.conditionPoints(de.estrichone.core.SiteConditionLines.lines(b.project, lists), b.siteNotesAndAccess)
    val remarks = b.description?.trim()?.ifBlank { null }
    val blocks = OnSiteBoard.infoBlocks(
        hasSiteContact = b.siteContactName != null || b.siteContactPhone != null || customerName != null,
        hasHints = pinned.isNotEmpty() || dispo.isNotEmpty(),
        hasKeyFacts = facts.isNotEmpty(),
        hasToday = jobs.isNotEmpty(),
        hasOpenTasks = openTasks != null,
        hasSiteNotes = siteNotes.isNotEmpty(),
        hasConditions = conditions.isNotEmpty(),
        hasRemarks = remarks != null,
    )
    val render: @Composable (OnSiteBoard.InfoBlock) -> Unit = { block ->
            when (block) {
                // Standort: Adresse, mit Koordinaten „Auf der Karte zeigen“ („Route starten“ steht oben als Schnellaktion).
                OnSiteBoard.InfoBlock.Address -> InfoCard {
                    BlockTitle("Standort", Icons.Outlined.Place)
                    Text(b.addressLine ?: "Adresse fehlt", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold,
                        color = if (b.addressLine == null) tones.warning else Color.Unspecified)
                    val lat = b.latitude
                    val lon = b.longitude
                    if (lat != null && lon != null) {
                        OutlinedButton(onClick = { Links.showOnMap(context, lat, lon, b.title) },
                            modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).testTag("onSiteMap")) {
                            Icon(Icons.Outlined.Map, null, Modifier.size(18.dp))
                            Text("Auf der Karte zeigen", Modifier.padding(start = Space.s))
                        }
                    }
                }
                OnSiteBoard.InfoBlock.SiteNotes -> ConditionPointsBlock(siteNotes, Modifier.padding(bottom = Space.m).testTag("onSiteSiteNotes"),
                    title = de.estrichone.core.FreeText.SITE_NOTES_LABEL)
                // Ruhige Karte wie die Kenndaten: Bezeichnung links, Wert rechts; bei großer Schrift untereinander.
                OnSiteBoard.InfoBlock.Conditions -> Box(Modifier.testTag("onSiteConditions")) {
                    InfoCard {
                        BlockTitle("Baustellenbedingungen", Icons.Outlined.Info)
                        conditions.forEach { point ->
                            val color = if (point.missing) tones.textTertiary else Color.Unspecified
                            val weight = if (point.missing) FontWeight.Normal else FontWeight.SemiBold
                            if (largeText) {
                                Column(Modifier.semantics(mergeDescendants = true) {}) {
                                    Text(point.label ?: "Hinweis", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
                                    Text(point.text, style = MaterialTheme.typography.bodyLarge, fontWeight = weight, color = color)
                                }
                            } else {
                                Row(Modifier.fillMaxWidth().semantics(mergeDescendants = true) {}, verticalAlignment = Alignment.Top) {
                                    Text(point.label ?: "Hinweis", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary,
                                        modifier = Modifier.weight(0.38f))
                                    Spacer(Modifier.width(Space.m))
                                    Text(point.text, style = MaterialTheme.typography.bodyLarge, fontWeight = weight, color = color,
                                        modifier = Modifier.weight(0.62f))
                                }
                            }
                        }
                    }
                }
                OnSiteBoard.InfoBlock.Remarks -> remarks?.let { text ->
                    Box(Modifier.testTag("onSiteRemarks")) {
                        InfoCard {
                            BlockTitle(de.estrichone.core.FreeText.REMARKS_LABEL, Icons.AutoMirrored.Outlined.StickyNote2)
                            Text(text, style = MaterialTheme.typography.bodyLarge)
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
                    pinned.forEach { HintPoints("Angeheftete Notiz", it, Icons.Outlined.PushPin) }
                    dispo.forEach { HintPoints("Hinweis der Disposition für heute", it, Icons.Outlined.ChatBubbleOutline) }
                }
                // Kenndaten kompakt zweispaltig (Bezeichnung, Wert); bei großer Schrift untereinander.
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
            // Breit: links Kenndaten, Hinweise und Zugang sowie Baustellenbedingungen, rechts Standort, Bemerkungen und der Rest.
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

/** Spalte „Zur Bearbeitung“: nur offene Aufgaben und Mängel mit Stand, darunter Materialbedarf und „Alle Bereiche der Bauakte“ (Alle Details). */
@Composable
private fun WorkColumn(todos: List<OnSiteBoard.Todo>, showsMaterial: Boolean, onTodo: (OnSiteBoard.Todo) -> Unit, onAllAreas: () -> Unit,
                       onMaterial: () -> Unit) {
    Column {
        ColumnTitle(if (todos.isEmpty()) "Zur Bearbeitung" else "Zur Bearbeitung (${todos.size})")
        SectionCard(Modifier.testTag("onSiteTodos")) {
            if (todos.isEmpty()) Secondary("Keine offenen Aufgaben oder Mängel.", Modifier.padding(Space.l))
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

/**
 * „Fotos und Videos“: Vorschauleiste der neuesten Aufnahmen (Tippen öffnet die Vorschau), „Alle anzeigen“ öffnet den Bereich,
 * „Foto aufnehmen“ die Kamera. Ohne Fotos und Videos entfällt der Abschnitt (Foto über „Erfassen“).
 */
@Composable
private fun MediaSection(files: List<de.estrichone.core.FileItem>, session: Session, canCapture: Boolean, onOpen: (de.estrichone.core.FileItem) -> Unit,
                         onAll: () -> Unit, onCapture: () -> Unit) {
    if (files.isEmpty()) return
    Column(Modifier.testTag("onSiteMedia")) {
        ColumnTitle("Fotos und Videos")
        SectionCard {
            androidx.compose.foundation.lazy.LazyRow(contentPadding = PaddingValues(Space.l), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                items(files.size, key = { files[it].id }) { index -> Thumbnail(files[index], session, 88.dp) { onOpen(files[index]) } }
            }
            // Unter der Leiste: Foto aufnehmen und Alle anzeigen (Bereich mit allen Fotos, Videos und Dokumenten).
            if (canCapture) {
                RowDivider(16.dp)
                RowItem("Foto aufnehmen", icon = Icons.Filled.PhotoCamera, titleColor = MaterialTheme.colorScheme.primary, onClick = onCapture,
                    modifier = Modifier.testTag("onSiteTakePhoto"))
            }
            RowDivider(16.dp)
            RowItem("Alle anzeigen", icon = Icons.Outlined.Description, titleColor = MaterialTheme.colorScheme.primary, showChevron = true, onClick = onAll,
                modifier = Modifier.testTag("onSiteMediaAll"))
        }
    }
}

/** „Zusätzlich erfasst“: heute Erfasstes ohne Fotos und Videos (die stehen in der Vorschauleiste); ohne Einträge entfällt der Abschnitt. */
@Composable
private fun CapturedSection(items: List<OnSiteBoard.Captured>, files: Map<String, de.estrichone.core.FileItem>, session: Session,
                            onOpen: (OnSiteBoard.Captured) -> Unit) {
    if (items.isEmpty()) return
    Column(Modifier.testTag("onSiteCaptured")) {
        ColumnTitle("Zusätzlich erfasst")
        SectionCard {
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
