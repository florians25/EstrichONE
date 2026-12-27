package de.estrichone.android.ui

import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Inventory2
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.EditCalendar
import androidx.compose.material.icons.filled.EventAvailable
import androidx.compose.material.icons.filled.Event
import androidx.compose.material.icons.outlined.Groups
import de.estrichone.core.SiteList
import de.estrichone.core.DispatchDesk
import de.estrichone.core.SiteAppointment
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.ExpandLess
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.semantics
import androidx.compose.material.icons.filled.PersonAdd
import androidx.compose.ui.text.withLink
import de.estrichone.core.chatBauakteGroup
import androidx.compose.material.icons.automirrored.outlined.ListAlt
import androidx.compose.material.icons.filled.ExpandMore
import androidx.compose.material.icons.filled.Videocam
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Surface

import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.ui.graphics.Color
import androidx.compose.material.icons.outlined.Email
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.FactCheck
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.DocumentScanner
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.PlayCircle
import androidx.compose.material.icons.filled.PushPin
import androidx.compose.material.icons.filled.RadioButtonUnchecked
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.outlined.AccountCircle
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.Contacts
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Engineering
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.outlined.Forum
import androidx.compose.material.icons.outlined.GridView
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.outlined.PersonPin
import androidx.compose.material.icons.outlined.PhotoLibrary
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material.icons.outlined.Map
import androidx.compose.material.icons.outlined.ReportProblem
import androidx.compose.material.icons.automirrored.outlined.StickyNote2
import androidx.compose.material.icons.outlined.Tune
import androidx.compose.material.icons.outlined.VerifiedUser
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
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
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.AppModules
import de.estrichone.core.Bauakte
import de.estrichone.core.BauaktePhase
import de.estrichone.core.BauakteStatus
import de.estrichone.core.MaterialAccess
import androidx.compose.material.icons.outlined.Inventory2
import de.estrichone.core.Dates
import de.estrichone.core.FileItem
import de.estrichone.core.PlannedJob
import de.estrichone.core.Task
import de.estrichone.core.WorkItemKind
import de.estrichone.core.WorkItemStatus
import de.estrichone.core.display
import de.estrichone.core.BauakteNotAssignedException
import de.estrichone.core.isMemberOf
import androidx.compose.material.icons.outlined.Visibility
import de.estrichone.core.dueText
import kotlinx.coroutines.launch
import de.estrichone.core.locationFromAddress
import java.time.LocalDate
import de.estrichone.core.bauakteTeams
import de.estrichone.core.bauakteLexware
import de.estrichone.core.BauakteLexware
import de.estrichone.core.CustomerMailDraft
import de.estrichone.core.Lexware
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** Bereiche einer Bauakte (wie BauakteDetailView.Area auf iOS). */
enum class AreaKind(val title: String, val icon: ImageVector) {
    Notes("Notizen", Icons.AutoMirrored.Outlined.StickyNote2),
    Photos("Fotos und Videos", Icons.Outlined.PhotoLibrary),
    Documents("Dokumente", Icons.Outlined.Description),
    Tasks("Aufgaben und Mängel", Icons.AutoMirrored.Outlined.Assignment),
    Diary("Bautagebuch", Icons.AutoMirrored.Outlined.MenuBook),
    InitialInspection("Erstbegehung", Icons.AutoMirrored.Filled.FactCheck),
    Protocols("Abnahme und CM-Messungen", Icons.Outlined.VerifiedUser),
    Rooms("Räume und Flächen", Icons.Outlined.GridView),
    Contacts("Kontakte und Beteiligte", Icons.Outlined.Contacts),
    Project("Estrich und Bauvorhaben", Icons.Outlined.Tune);

    /** Bereich gehört zu einem eingeschalteten Modul (Systemeinstellungen › Module)? */
    fun isAvailable(modules: AppModules): Boolean = when (this) {
        Tasks -> modules.anyOn(AppModules.TASKS, AppModules.DEFECTS)
        Diary -> modules.isOn(AppModules.DIARY)
        InitialInspection -> modules.isOn(AppModules.INSPECTIONS)
        Protocols -> modules.anyOn(AppModules.INSPECTIONS, AppModules.ACCEPTANCE)
        else -> true
    }
}

/**
 * Bauakte (gleiches Konzept wie iOS): 1. Kopf mit Adresse und Aktionsleiste, 2. Wichtigste Angaben kompakt, 3. Standort (Karte),
 * 4. Hinweise und Zugang (Hinweisblock in Warnfarbe), 5. Baustellenbedingungen (Bezeichnung über der Angabe), 6. Bemerkungen,
 * 7. Fotos und Videos (Vorschauleiste), danach weitere Hinweise,
 * Kontakte, heute bzw. nächster Termin, offene Aufgaben und Mängel, Dokumente und Bereiche, Materialbedarf, Verlauf, Lexware Office ganz
 * am Ende (eine Zeile, Details im Blatt). Leere Abschnitte entfallen. Oben rechts das Symbol zur Offline-Verfügbarkeit und
 * das Menü. Planer planen die Baustelle über „Einplanen“ direkt ein. Erfassen als „Erfassen“ unten rechts (klappt beim
 * Scrollen ein und verdeckt keinen Inhalt).
 */
@Composable
fun BauakteScreen(id: String, showBack: Boolean = true) {
    val session = LocalSession.current
    val modules by session.modules.collectAsState()
    val nav = LocalNav.current
    val context = LocalContext.current
    val model = LocalModel.current
    val bauakte by session.local(id) { session.service.bauakte(id) }
    // Microsoft Teams: verknüpfte Unterhaltung (nur online und im Modus „Teams“ bzw. „beides“).
    val teams by session.teams.collectAsState()
    var teamsLink by remember(id) { mutableStateOf<de.estrichone.core.TeamsLink?>(null) }
    var teamChat by remember(id) { mutableStateOf<de.estrichone.core.TeamsChatLink?>(null) }
    LaunchedEffect(id, teams?.available) {
        val loaded = if (teams?.available == true) {
            runCatching { withContext(Dispatchers.IO) { session.api.bauakteTeams(id) } }.getOrNull()
        } else {
            null
        }
        teamsLink = loaded?.link
        teamChat = loaded?.teamChat
    }
    var menu by remember { mutableStateOf(false) }
    var cancelling by remember { mutableStateOf(false) }
    var editingAddress by remember { mutableStateOf(false) }
    // Leere Abschnitte (Bemerkungen, Baustellenbedingungen) sind ausgeblendet und lassen sich über das Menü erfassen.
    var editingSection by remember { mutableStateOf<BauakteSection?>(null) }
    // Blatt „Per E-Mail senden“ (nur online, Recht „E-Mails an Kunden senden“).
    var mailing by remember { mutableStateOf(false) }
    // „Mitarbeiter einplanen“ (Planer): Personen in wenigen Tipps auf diese Baustelle planen.
    var staffingQuick by remember { mutableStateOf(false) }
    // Für „Zuletzt geöffnet“ auf Heute merken.
    LaunchedEffect(id) { model.prefs.markBauakteOpened(session.user.id, id) }
    val scope = rememberCoroutineScope()

    val b = bauakte
    if (b == null) {
        // Nicht auf dem Gerät, meist nicht zugeteilt (offline liegen nur zugeteilte): Kopf online, „Mich als Beteiligten eintragen“.
        OnlineBauakteScreen(id, showBack)
        return
    }
    val revision by session.store.revision.collectAsState()
    val viewOnly = remember(revision, id) { session.store.isViewOnly(id) }
    var isMember by remember(id) { mutableStateOf(false) }
    LaunchedEffect(id) { isMember = runCatching { withContext(Dispatchers.IO) { session.api.isMemberOf(id, session.user.id) } }.getOrDefault(false) }
    val join: () -> Unit = {
        scope.launch {
            runCatching { session.joinBauakte(id) }
                .onSuccess { isMember = true; model.message("Als Beteiligter eingetragen. Bearbeiten ist freigeschaltet.") }
                .onFailure { model.error(it.message ?: "Eintragen nicht möglich. Bitte mit Verbindung erneut versuchen.") }
        }
    }

    // Schnelldisposition: Planer sehen den nächsten Einsatz jeder Kolonne und planen von hier aus ein bzw. verschieben.
    val permissions by session.permissions.collectAsState()
    val planner = modules.isOn(AppModules.PLANNING) && DispatchDesk.PERMISSION_MANAGE in permissions && b.status != BauakteStatus.Cancelled
    // Stammdaten (Basisdaten, Abschnitte, Status, Baustellenadresse): Recht „Bauakten bearbeiten“ wie im Web, nicht bei
    // Bauakten nur zum Ansehen. Der Bauarbeiter erfasst nur Tagesberichte, Fotos und Material.
    val masterLocked = viewOnly || !de.estrichone.core.BauakteRights(permissions).editsMasterData
    val canEditAddress = !masterLocked
    val desk = remember(session) { DispatchDesk(session.api, session.store.backend) }
    val planChanged = nav.planChanged
    val appointment by produceState<SiteAppointment?>(null, id, planner, planChanged) {
        value = if (planner) withContext(Dispatchers.IO) { desk.nextAppointment(id, nav.planDay) } else null
    }
    val plan: () -> Unit = { nav.planRequest = b.planRequest() }
    val move: (SiteAppointment) -> Unit = { nav.planRequest = QuickPlanRequest.Move(it) }

    // Lexware Office einmal laden: für den Abschnitt am Ende.
    var lexware by remember(id) { mutableStateOf<BauakteLexware?>(null) }
    var lexwareReloads by remember(id) { mutableStateOf(0) }
    LaunchedEffect(id, modules.lexwareOn, permissions, lexwareReloads) {
        lexware = if (Lexware.visible(modules, permissions)) runCatching { withContext(Dispatchers.IO) { session.api.bauakteLexware(id) } }.getOrNull() else null
    }
    // Tablet quer: „Bauakte vor Ort“ (Arbeitsschritte, drei Spalten); „Alle Details“ zeigt die vollständige Bauakte. Telefone unverändert.
    val tablet = onSiteAvailable()
    val (onSitePreferred, setOnSite) = rememberOnSitePreference(session)
    val onSite = tablet && onSitePreferred
    val listState = androidx.compose.foundation.lazy.rememberLazyListState()
    // Titel oben erst nach dem Kopf; „Erfassen“ klappt beim Scrollen nach unten auf das Symbol ein.
    val scrolled by remember { androidx.compose.runtime.derivedStateOf { listState.firstVisibleItemIndex > 0 } }
    val fabExpanded by remember { androidx.compose.runtime.derivedStateOf { listState.firstVisibleItemIndex == 0 } }
    // Titelleiste: oben die Nummer mit „Bauakte“ darunter, nach dem Scrollen das Bauvorhaben mit der Nummer darunter.
    ScreenScaffold(if (scrolled) b.title else b.number ?: "Neu, noch ohne Nummer", showBack = showBack, subtitle = if (scrolled) b.numberText else "Bauakte", floating = {
        // Auch in der Ansicht „Vor Ort“: Erfassen über denselben Knopf (die Schnellaktionen oben sind Route, Anrufen, Tagesbericht).
        if (!viewOnly) {
            ExtendedFloatingActionButton(onClick = { nav.captureOpenFor = id }, expanded = fabExpanded,
                icon = { Icon(Icons.Filled.Add, null) }, text = { Text("Erfassen") }, modifier = Modifier.testTag("bauakteCapture"))
        }
    }, actions = {
        // Offline: Die Bauakte liegt auf dem Gerät; das Symbol zeigt den Stand der Dokumente, Antippen die Einzelheiten.
        // Vollständige Bauakte auf dem Tablet: zurück zur Ansicht „Vor Ort“ („Alle Details“ steht in der Ansicht selbst).
        if (tablet && !onSite) {
            HeaderTextButton("Vor Ort", Modifier.heightIn(min = 48.dp).testTag("bauakteOnSiteToggle")) { setOnSite(true) }
        }
        if (!viewOnly) OfflineAvailability(b.id)
        IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, "Weitere Aktionen") }
        DropdownMenu(menu, { menu = false }) {
            if (planner) {
                DropdownMenuItem(text = { Text("Einplanen") }, leadingIcon = { Icon(Icons.Filled.EventAvailable, null) }, onClick = { menu = false; plan() })
                DropdownMenuItem(text = { Text("Mitarbeiter einplanen") }, leadingIcon = { Icon(Icons.Filled.PersonAdd, null) },
                    onClick = { menu = false; staffingQuick = true }, modifier = Modifier.testTag("bauakteStaffQuick"))
                appointment?.let { next ->
                    DropdownMenuItem(text = { Text("Einsatz verschieben") }, leadingIcon = { Icon(Icons.Filled.Event, null) },
                        onClick = { menu = false; move(next) })
                }
            }
            if (viewOnly) {
                DropdownMenuItem(text = { Text(BauakteNotAssignedException.JOIN) }, onClick = { menu = false; join() })
            }
            if (!masterLocked) {
                DropdownMenuItem(text = { Text("Basisdaten erfassen") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                    onClick = { menu = false; nav.push(Route.Basics(id)) })
                if (b.description.isNullOrBlank()) {
                    DropdownMenuItem(text = { Text("Bemerkungen hinzufügen") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                        onClick = { menu = false; editingSection = BauakteSection.Remarks }, modifier = Modifier.testTag("addRemarksMenuItem"))
                }
                if (de.estrichone.core.OnSiteBoard.siteNotePoints(b.siteNotesAndAccess).isEmpty()) {
                    DropdownMenuItem(text = { Text("Hinweise und Zugang erfassen") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                        onClick = { menu = false; editingSection = BauakteSection.SiteNotes }, modifier = Modifier.testTag("addSiteNotesMenuItem"))
                }
                if (de.estrichone.core.SiteConditionLines.lines(b.project).isEmpty()) {
                    DropdownMenuItem(text = { Text("Baustellenbedingungen erfassen") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                        onClick = { menu = false; editingSection = BauakteSection.Conditions }, modifier = Modifier.testTag("addConditionsMenuItem"))
                }
            }
            if (canEditAddress) {
                DropdownMenuItem(text = { Text("Baustellenadresse bearbeiten") }, leadingIcon = { Icon(Icons.Outlined.Place, null) },
                    onClick = { menu = false; editingAddress = true }, modifier = Modifier.testTag("editSiteAddressMenuItem"))
            }
            DropdownMenuItem(text = { Text("Bauakte als PDF") }, leadingIcon = { Icon(Icons.Outlined.Description, null) }, onClick = {
                menu = false
                scope.launch {
                    val pdf = runCatching { session.api.bytes("bauakten/$id/report.pdf") }.getOrNull()
                    if (pdf != null) Links.open(context, pdf, "${b.numberText} ${b.title}.pdf", "application/pdf")
                    else model.error("Das PDF ist nur mit Verbindung zum Server verfügbar.")
                }
            })
            if (CustomerMailDraft.PERMISSION in permissions) CustomerMailMenuItem { menu = false; mailing = true }
            teamChat?.let { chat ->
                DropdownMenuItem(text = { Text("Chat mit dem Team in Teams") }, leadingIcon = { Icon(Icons.Outlined.Groups, null) }, onClick = {
                    menu = false
                    if (!Links.teams(context, chat.targets)) model.error("Microsoft Teams lässt sich auf diesem Gerät nicht öffnen.")
                })
            }
            if (isMember) {
                DropdownMenuItem(text = { Text(BauakteNotAssignedException.LEAVE) }, onClick = {
                    menu = false
                    scope.launch {
                        runCatching { session.leaveBauakte(id) }
                            .onSuccess { isMember = false; model.message("Als Beteiligter ausgetragen.") }
                            .onFailure { model.error(it.message ?: "Austragen nicht möglich. Bitte mit Verbindung erneut versuchen.") }
                    }
                })
            }
            if (!masterLocked) {
                HorizontalDivider()
                DropdownMenuItem(text = { Text("Bauakte stornieren", color = tones.danger) }, enabled = b.status != BauakteStatus.Cancelled,
                    onClick = { menu = false; cancelling = true })
            }
        }
    }) { padding ->
        if (onSite) {
            androidx.compose.runtime.CompositionLocalProvider(LocalViewOnly provides viewOnly, LocalMasterLocked provides masterLocked) {
                BauakteOnSite(b, session, viewOnly, padding) { setOnSite(false) }
            }
        } else androidx.compose.runtime.CompositionLocalProvider(LocalViewOnly provides viewOnly, LocalMasterLocked provides masterLocked) {
        LazyColumn(state = listState, contentPadding = padding.content(), modifier = Modifier.readable().testTag("bauakteDetailList")) {
            if (viewOnly) {
                item(key = "viewOnly") {
                    Banner(BauakteNotAssignedException.MESSAGE, Icons.Outlined.Visibility, MaterialTheme.colorScheme.primary, tones.infoSoft,
                        Modifier.padding(bottom = Space.s), action = BauakteNotAssignedException.JOIN, onAction = join)
                }
            }
            // 1. Kopf mit den beiden Hauptknöpfen, Aktionsleiste, Kunde und Einsatzort
            item(key = "head") {
                Header(b, session, masterLocked)
                MainActions(onPhoto = if (viewOnly) null else ({ nav.push(Route.Camera(id)) }), onEdit = if (masterLocked) null else ({ nav.push(Route.Basics(id)) }))
                ActionBar(b, session, teamsLink, onPlan = if (planner) plan else null)
                SiteCard(b, session, onEditAddress = if (canEditAddress) ({ editingAddress = true }) else null)
            }
            // Heute bzw. nächster Termin
            if (modules.isOn(AppModules.PLANNING)) {
                item(key = "next") {
                    NextAppointment(b, session, appointment, planChanged, onPlan = if (planner) plan else null, onStaff = { staffingQuick = true }, onMove = move)
                }
            }
            // 2. Die Kennwerte: Wichtigste Angaben kompakt (Bezeichnung links, Wert rechts), „Alle Basisdaten“
            item(key = "keyData") { KeyData(session, b) }
            // Danach vor Ort: Standort, was auf der Baustelle gilt, Bemerkungen, Bilder.
            // 3. Standort: Karte und Herkunft des Standorts
            item(key = "location") { SiteLocationCard(b, session, masterLocked) }
            // 4. Hinweise und Zugang als eigener Hinweisblock (Warnfarbe, Punkte)
            item(key = "siteNotes") { SiteNotesCard(b, masterLocked) }
            // 5. Baustellenbedingungen als ruhige Karte (Zugang, Anlieferung, Mischplatz mit Fotos, Wasser, Strom, Restsand)
            item(key = "conditions") { SiteConditionsCard(session, b) }
            // 6. Bemerkungen (nur mit Text)
            item(key = "remarks") { Remarks(b, masterLocked) }
            // 7. Fotos und Videos: Vorschauleiste, „Alle anzeigen“, „Foto aufnehmen“
            item(key = "media") { MediaStrip(session, b, viewOnly) }
            // 8. Weitere Hinweise (Freitexte des Büros, angeheftete Notiz, fehlende Erstbegehung) und „Noch zu tun“ aus dem Tagesbericht
            item(key = "texts") { DescriptionAndHints(session, b, masterLocked) }
            item(key = "openTasks") { OpenTasksFromDiary(session, b) }
            // 9. Kontakte mit Anrufen
            item(key = "contacts") { ContactSection(b, session) }
            // 11. Offene Aufgaben und Mängel
            if (modules.anyOn(AppModules.TASKS, AppModules.DEFECTS)) item(key = "tasks") { OpenPoints(session, id) }
            // 12. Dokumente und weitere Bereiche (Bautagebuch, Notizen, Protokolle, Erstbegehung, Räume)
            item(key = "docs") { Documentation(session, b) }
            // 13. Materialbedarf: offene Zeilen kompakt, „Material anfordern“ öffnet die Vollbild-Ansicht (Modul „Bestellungen“, mit Recht)
            item(key = "material") { ShoppingListSection(session, b) }
            // 14. Verlauf
            item(key = "history") { History(session, b) }
            // 15. Lexware Office ganz am Ende als eine Zeile; Kontakt, Abgleichstand und Belege stehen in einem eigenen Blatt.
            item(key = "lexware") { LexwareEntry(session, b, lexware, onChanged = { lexwareReloads++ }) }
            // 16. Eingangsbeleg hochladen (Modul „Eingangsbelege“, mit Recht)
            item(key = "purchases") { PurchaseUploadSection(session, b) }
        }
        }
    }
    editingSection?.let { section -> SectionEditSheet(id, section) { editingSection = null } }
    if (cancelling) CancelDialog(onDismiss = { cancelling = false }) { reason -> session.service.setStatus(id, BauakteStatus.Cancelled, reason) }
    if (editingAddress) SiteAddressSheet(id) { editingAddress = false }
    if (mailing) CustomerMailSheet(id, attachment = null) { mailing = false }
    if (staffingQuick) {
        StaffingQuickSheet(b.id, listOfNotNull(b.number, b.title).joinToString(", "), de.estrichone.core.QuickPlan.defaultActivity(b.status),
            appointment?.day, onDismiss = { staffingQuick = false }) {
            staffingQuick = false
            nav.planChanged += 1
        }
    }
}

/**
 * Statusauswahl: alle Phasen in Gruppen (Storno mit Grund über das Menü der Bauakte). Viele Wechsel erledigt der Server
 * automatisch. Auch für den Knopf „Status“ der Ansicht „Vor Ort“.
 */
@Composable
internal fun PhaseMenu(expanded: Boolean, onDismiss: () -> Unit, b: Bauakte, session: Session) {
    val enabledPhases by session.enabledPhases.collectAsState()
    DropdownMenu(expanded, onDismiss) {
        Text("Viele Wechsel geschehen automatisch.", style = MaterialTheme.typography.labelSmall, color = tones.textSecondary,
            modifier = Modifier.padding(horizontal = 16.dp, vertical = 6.dp))
        de.estrichone.core.PhaseGroup.entries.forEach { group ->
            Text(group.title, style = MaterialTheme.typography.labelMedium, color = tones.textSecondary,
                modifier = Modifier.padding(start = 16.dp, end = 16.dp, top = 8.dp, bottom = 2.dp))
            // Nur aktivierte Status (Statuskonfiguration); der aktuelle bleibt wählbar sichtbar.
            BauaktePhase.entries.filter { it.group == group && it != BauaktePhase.Cancelled && (it.enabledIn(enabledPhases) || it == b.phase) }
                .forEach { phase ->
                    DropdownMenuItem(text = { PhaseLabel(phase) }, onClick = {
                        onDismiss()
                        if (phase != b.phase) session.service.setPhase(b.id, phase)
                    })
                }
        }
    }
}

/** Kopf als Karte: Bauvorhaben groß, darunter der Status als Pille (antippen ändert ihn); die Nummer steht in der Kopfzeile. */
@Composable
private fun Header(b: Bauakte, session: Session, viewOnly: Boolean = false) {
    var statusMenu by remember { mutableStateOf(false) }
    SectionCard(padding = androidx.compose.foundation.layout.PaddingValues(16.dp)) {
        Text(b.title, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold, modifier = Modifier.testTag("bauakteTitle"))
        Row(Modifier.padding(top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Box {
                PhaseChip(b.phase, modifier = Modifier.heightIn(min = 32.dp).clip(CircleShape)
                    .clickable(enabled = !viewOnly, onClickLabel = "Status ändern") { statusMenu = true }
                    .testTag("phaseChip"),
                    dropDown = !viewOnly)
                PhaseMenu(statusMenu, { statusMenu = false }, b, session)
            }
            Spacer(Modifier.width(8.dp))
            SyncMark(b.syncState)
        }
        // Wunsch des Kunden, nur wenn erfasst (die Ausführung ergibt sich aus der Planung).
        // Steht der Wunschtermin schon bei den Wichtigsten Angaben, nicht noch einmal im Kopf.
        val desiredInKeyFacts = remember(b.id) { session.service.schema("bauakte")?.keyFieldList().orEmpty().any { it.key == "desiredDate" } }
        if (!desiredInKeyFacts) de.estrichone.core.SiteConditionLines.desiredDateText(b.project)?.let {
            Secondary("Wunschtermin $it", Modifier.padding(top = 4.dp).testTag("desiredDate"))
        }
        if (b.status == BauakteStatus.Cancelled && b.cancellationReason != null) Secondary("Storniert: ${b.cancellationReason}", Modifier.padding(top = 4.dp))
        if (b.phase == BauaktePhase.Review) {
            Secondary(b.reviewReason ?: "Bitte prüfen und abschließen.", Modifier.padding(top = 4.dp))
        }
    }
    TransferLine(b.id, Modifier.padding(top = Space.m))
}

/** Die beiden Hauptknöpfe unter dem Kopf: „Foto aufnehmen“ und, mit Recht, „Bearbeiten“; bei großer Schrift untereinander. */
@Composable
private fun MainActions(onPhoto: (() -> Unit)?, onEdit: (() -> Unit)?) {
    if (onPhoto == null && onEdit == null) return
    val padding = androidx.compose.foundation.layout.PaddingValues(horizontal = 10.dp, vertical = 10.dp)
    val photo: @Composable (Modifier) -> Unit = { modifier ->
        if (onPhoto != null) Button(onClick = onPhoto, modifier = modifier.heightIn(min = 56.dp).testTag("bauaktePhoto"), contentPadding = padding) {
            Icon(Icons.Filled.PhotoCamera, null, Modifier.size(20.dp))
            Spacer(Modifier.width(6.dp))
            Text("Foto aufnehmen", maxLines = 2, textAlign = androidx.compose.ui.text.style.TextAlign.Center)
        }
    }
    val edit: @Composable (Modifier) -> Unit = { modifier ->
        if (onEdit != null) OutlinedButton(onClick = onEdit, modifier = modifier.heightIn(min = 56.dp).testTag("bauakteEdit"), contentPadding = padding) {
            Icon(Icons.Filled.Edit, null, Modifier.size(20.dp))
            Spacer(Modifier.width(6.dp))
            Text("Bearbeiten", maxLines = 1)
        }
    }
    val stacked = androidx.compose.ui.platform.LocalDensity.current.fontScale > 1.1f || androidx.compose.ui.platform.LocalConfiguration.current.screenWidthDp < 360
    if (stacked) {
        Column(Modifier.fillMaxWidth().padding(top = Space.m), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            photo(Modifier.fillMaxWidth())
            edit(Modifier.fillMaxWidth())
        }
    } else {
        // Beide gleich breit und gleich hoch, auch wenn eine Beschriftung umbricht.
        Row(Modifier.fillMaxWidth().padding(top = Space.m).height(IntrinsicSize.Min), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            photo(Modifier.weight(1f).fillMaxHeight())
            edit(Modifier.weight(1f).fillMaxHeight())
        }
    }
}

/** Kunde, Ansprechpartner vor Ort und Einsatzort mit runden Knöpfen: E-Mail, Anrufen (grün), Standort (gelb); nur, was hinterlegt ist. */
@Composable
private fun SiteCard(b: Bauakte, session: Session, onEditAddress: (() -> Unit)?) {
    val context = LocalContext.current
    val nav = LocalNav.current
    val customer by session.local(b.id, b.customerId) { session.service.contact(b.customerId) }
    val rows = mutableListOf<@Composable () -> Unit>()
    customer?.let { c ->
        rows += {
            PersonRow("Kunde", c.name, onClick = { nav.push(Route.Customer(c.id)) }) {
                c.email?.takeIf { it.isNotBlank() }?.let { mail -> RoundAction(Icons.Outlined.Email, "E-Mail an ${c.name}", RoundKind.Soft) { Links.mail(context, mail) } }
                c.phone?.takeIf { it.isNotBlank() }?.let { phone -> RoundAction(Icons.Filled.Phone, "${c.name} anrufen", RoundKind.Phone) { Links.call(context, phone) } }
            }
        }
    }
    val sitePhone = b.siteContactPhone?.takeIf { it.isNotBlank() }
    (b.siteContactName?.takeIf { it.isNotBlank() } ?: sitePhone)?.let { name ->
        rows += {
            PersonRow("Ansprechpartner vor Ort", name, onClick = null) {
                sitePhone?.let { phone -> RoundAction(Icons.Filled.Phone, "$name anrufen", RoundKind.Phone) { Links.call(context, phone) } }
            }
        }
    }
    val hasPlace = b.addressLine != null || b.hasLocation
    if (hasPlace || onEditAddress != null) rows += {
        Row(Modifier.fillMaxWidth().heightIn(min = 72.dp).padding(start = 16.dp, end = 12.dp, top = 8.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text("Einsatzort", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                // Ohne Adresse: „Adresse fehlt“ in Warnfarbe.
                Text(b.addressLine ?: "Adresse fehlt", style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold,
                    color = if (b.addressLine == null) tones.warning else MaterialTheme.colorScheme.onSurface, modifier = Modifier.testTag("bauakteAddress"))
            }
            // Stift: öffnet das Blatt „Baustellenadresse“.
            if (onEditAddress != null) IconButton(onClick = onEditAddress, modifier = Modifier.testTag("editSiteAddress")) {
                Icon(Icons.Filled.Edit, if (b.addressLine == null) "Baustellenadresse ergänzen" else "Baustellenadresse bearbeiten",
                    tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(20.dp))
            }
            if (hasPlace) RoundAction(Icons.Outlined.Place, "Einsatzort auf der Karte zeigen", RoundKind.Place) {
                val lat = b.latitude
                val lon = b.longitude
                if (lat != null && lon != null) Links.showOnMap(context, lat, lon, b.title) else Links.route(context, b.addressLine)
            }
        }
    }
    if (rows.isEmpty()) return
    SectionCard(Modifier.padding(top = Space.m).testTag("siteCard")) {
        rows.forEachIndexed { index, row ->
            if (index > 0) RowDivider(16.dp)
            row()
        }
    }
}

@Composable
private fun PersonRow(label: String, name: String, onClick: (() -> Unit)?, actions: @Composable () -> Unit) {
    Row(Modifier.fillMaxWidth().then(if (onClick != null) Modifier.clickable(onClickLabel = "$name öffnen", onClick = onClick) else Modifier)
        .heightIn(min = 72.dp).padding(start = 16.dp, end = 12.dp, top = 8.dp, bottom = 8.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Column(Modifier.weight(1f)) {
            Text(label, style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
            Text(name, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
        }
        actions()
    }
}

/** Ein Kontakt der Bauakte mit Rolle und Telefonnummer (für „Anrufen“ und den Abschnitt Kontakte). */
private data class SiteContact(val name: String, val role: String, val phone: String?, val icon: ImageVector, val open: (() -> Unit)?)

@Composable
private fun siteContacts(b: Bauakte, session: Session): List<SiteContact> {
    val nav = LocalNav.current
    val revision by session.store.revision.collectAsState()
    val customer = remember(b, revision) { session.service.contact(b.customerId) }
    val parties = remember(b, revision) { session.service.parties(b.id) }
    val out = mutableListOf<SiteContact>()
    b.siteContactName?.let { out += SiteContact(it, "Ansprechpartner vor Ort", b.siteContactPhone?.takeIf { p -> p.isNotBlank() }, Icons.Outlined.PersonPin, null) }
    customer?.let { c ->
        out += SiteContact(c.name, listOfNotNull("Kunde", c.customerNumber).joinToString(", "), c.phone, Icons.Outlined.AccountCircle, { nav.push(Route.Customer(c.id)) })
    }
    parties.sortedByDescending { it.isPrimary }.forEach { p ->
        out += SiteContact(p.name, listOfNotNull(p.role.label, p.company).joinToString(", "), p.bestPhone, Icons.Outlined.Engineering,
            { nav.push(Route.Area(b.id, AreaKind.Contacts)) })
    }
    return out
}

/**
 * Standort der Baustelle unter den Wichtigsten Angaben: Herkunft (von Hand oder aus der Baustellenadresse ermittelt), Hinweise zur automatischen Ermittlung
 * und „Standort aus Adresse übernehmen“ (online, danach Abgleich). Tippen zeigt den Standort in der Karten-App.
 */
@Composable
private fun SiteLocationCard(b: Bauakte, session: Session, viewOnly: Boolean) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val status = de.estrichone.core.SiteLocationStatus.of(b, canEdit = !viewOnly)
    var working by remember { mutableStateOf(false) }
    var message by remember(b.id) { mutableStateOf<String?>(null) }
    if (!b.hasLocation && status.text == null && status.hint == null) return
    SectionHeader("Standort")
    SectionCard(Modifier.testTag("siteLocation")) {
        val lat = b.latitude
        val lon = b.longitude
        // Die Überschrift „Standort“ steht schon darüber.
        RowItem(if (lat != null && lon != null) "Auf der Karte zeigen" else "Noch kein Standort", icon = Icons.Outlined.Place,
            subtitle = status.text,
            showChevron = lat != null && lon != null,
            onClick = if (lat != null && lon != null) ({ Links.showOnMap(context, lat, lon, b.title); Unit }) else null)
        status.hint?.let {
            Text(it, style = MaterialTheme.typography.bodyMedium, color = if (status.warning) tones.warning else tones.textSecondary,
                modifier = Modifier.padding(horizontal = Space.l).padding(bottom = Space.s).testTag("siteLocationHint"))
        }
        status.action?.let { label ->
            TextButton(enabled = !working, modifier = Modifier.padding(horizontal = Space.s).testTag("siteLocationFromAddress"), onClick = {
                working = true
                scope.launch {
                    message = try {
                        withContext(Dispatchers.IO) { session.api.locationFromAddress(b.id) }
                        session.synchronize()
                        "Standort aus der Adresse übernommen."
                    } catch (e: de.estrichone.core.ApiException) {
                        de.estrichone.core.SiteLocationStatus.message(e)
                    } finally {
                        working = false
                    }
                }
            }) { Text(label) }
        }
        message?.let {
            Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary,
                modifier = Modifier.padding(horizontal = Space.l).padding(bottom = Space.s))
        }
    }
}

/**
 * Aktionsleiste unter dem Kopf: Route, Anrufen (mit Auswahl der Kontakte), Chat der Baustelle, für Planer Einplanen
 * ([onPlan]), Material anfordern (Modul „Bestellungen“, mit Recht), Teams (wenn verknüpft).
 */
@Composable
private fun ActionBar(b: Bauakte, session: Session, teamsLink: de.estrichone.core.TeamsLink?, onPlan: (() -> Unit)?) {
    val context = LocalContext.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val chat by session.chat.collectAsState()
    val callable = siteContacts(b, session).filter { it.phone != null }
    var calling by remember { mutableStateOf(false) }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val material = !LocalViewOnly.current && MaterialAccess.of(modules, permissions, cancelled = b.status == BauakteStatus.Cancelled).offersRequest
    SectionCard(Modifier.padding(top = Space.s), padding = androidx.compose.foundation.layout.PaddingValues(horizontal = 8.dp, vertical = 4.dp)) {
        QuickActionRow {
            // Route mit Koordinaten (auch aus der Adresse ermittelt), sonst mit der Adresse.
            QuickAction(Icons.Filled.Directions, "Route", Modifier.weight(1f), enabled = b.addressLine != null || b.hasLocation) {
                Links.route(context, b.addressLine, b.latitude, b.longitude)
            }
            Box(Modifier.weight(1f)) {
                QuickAction(Icons.Filled.Phone, "Anrufen", Modifier.fillMaxWidth(), enabled = callable.isNotEmpty()) {
                    if (callable.size == 1) Links.call(context, callable.first().phone!!) else calling = true
                }
                DropdownMenu(calling, { calling = false }) {
                    callable.forEach { contact ->
                        DropdownMenuItem(text = {
                            Column {
                                Text(contact.name)
                                Text(listOfNotNull(contact.role, contact.phone).joinToString(", "), style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
                            }
                        }, leadingIcon = { Icon(Icons.Filled.Phone, null) }, onClick = { calling = false; Links.call(context, contact.phone!!) })
                    }
                }
            }
            // Ohne Recht „Chat nutzen“ (Bauarbeiter) oder abgeschalteten Chat kein Knopf.
            if (chat?.isAvailable == true) QuickAction(Icons.Outlined.ChatBubbleOutline, "Chat", Modifier.weight(1f), enabled = chat?.readOnly != true) {
                // Gruppe der Bauakte direkt öffnen (wenn Mitglied), sonst die Chatliste.
                scope.launch {
                    val group = runCatching { withContext(Dispatchers.IO) { session.api.chatBauakteGroup(b.id) } }.getOrNull()
                    nav.openChat(group?.conversationId?.takeIf { group.member })
                }
            }
            if (onPlan != null) QuickAction(Icons.Filled.EventAvailable, "Einplanen", Modifier.weight(1f).testTag("bauaktePlan"), onClick = onPlan)
            // Material anfordern: Materialbedarf der Baustelle im Vollbild (Modul „Bestellungen“, mit Recht).
            if (material) QuickAction(Icons.Outlined.Inventory2, "Material", Modifier.weight(1f).testTag("bauakteMaterial")) { nav.push(Route.Material(b.id)) }
            if (teamsLink != null) {
                QuickAction(Icons.Outlined.Groups, "Teams", Modifier.weight(1f)) {
                    if (!Links.teams(context, teamsLink.targets)) model.error("Microsoft Teams lässt sich auf diesem Gerät nicht öffnen.")
                }
            }
        }
    }
}

/**
 * Heute bzw. nächster Termin auf dieser Baustelle: Einsatz, Kolonne mit Besetzung, Fahrzeuge. Aus der eigenen Planung der
 * Woche; Planer sehen mit [planned] den nächsten Einsatz jeder Kolonne und darunter „Einplanen“ und „Verschieben“.
 */
@Composable
private fun NextAppointment(b: Bauakte, session: Session, planned: SiteAppointment?, refresh: Int, onPlan: (() -> Unit)?, onStaff: () -> Unit,
                            onMove: (SiteAppointment) -> Unit) {
    val today = remember { LocalDate.now(Dates.zone) }
    val own by produceState<PlannedJob?>(null, b.id, refresh) {
        value = session.weekPlan()?.assignments?.let { SiteList.nextJobs(it, today.toString())[b.id.lowercase()] }
    }
    val job = own
    // Der frühere von beiden: der Einsatz aus dem Tagesplan (alle Kolonnen) bzw. der eigene.
    val fromPlan = planned?.takeIf { job == null || it.day + (it.stop.startTime ?: "99") <= job.day + (job.startTime ?: "99") }
    val day = fromPlan?.day ?: job?.day
    SectionHeader(if (day == today.toString()) "Heute auf der Baustelle" else "Nächster Termin")
    SectionCard {
        if (fromPlan == null && job == null) {
            RowItem(if (onPlan != null) "Noch kein Einsatz geplant" else "Kein Einsatz in den nächsten 7 Tagen geplant", icon = Icons.Filled.CalendarMonth,
                iconTint = tones.textSecondary)
        } else {
            val stop = fromPlan?.stop
            val whenText = if (fromPlan != null && stop != null) {
                listOfNotNull(SiteList.appointmentText(fromPlan.day, stop.startTime, today), stop.endText?.let { "bis $it" }).joinToString(" ")
            } else {
                listOfNotNull(job?.let { SiteList.appointmentText(it, today) }, Dates.clock(job?.endTime)?.let { "bis $it" }).joinToString(" ")
            }
            val activity = stop?.activity ?: job?.activity.orEmpty()
            val crew = if (fromPlan != null && stop != null) {
                fromPlan.crewLine ?: de.estrichone.core.PersonName.list(stop.people.map { it.name })
            } else {
                listOfNotNull(job?.crewName, job?.people?.let { people -> de.estrichone.core.PersonName.list(people.map { it.name }) }?.ifEmpty { null }).joinToString(": ")
            }
            val resources = if (stop != null) stop.resources.joinToString(", ") { it.name } else job?.resources?.joinToString(", ") { it.name }.orEmpty()
            val notes = if (stop != null) stop.notes else job?.notes
            // Dunkelblaue Fläche wie die Kopfzeile, Schrift weiß.
            Row(Modifier.fillMaxWidth().background(headerBrush()).padding(16.dp).testTag("nextAppointment"), verticalAlignment = Alignment.Top) {
                Icon(Icons.Filled.CalendarMonth, null, tint = Color.White, modifier = Modifier.size(24.dp))
                Spacer(Modifier.width(16.dp))
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text(whenText, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, color = Color.White)
                    Text(activity, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold, color = Color.White)
                    listOf(crew, resources, notes.orEmpty()).filter { it.isNotBlank() }.forEach {
                        Text(it, style = MaterialTheme.typography.bodyMedium, color = Color.White.copy(alpha = 0.85f))
                    }
                }
            }
        }
        if (onPlan != null) {
            if (fromPlan == null && job == null) RowDivider(16.dp)
            // Gleich breite Aktionen mit Symbol über einzeiliger Beschriftung (ActionButtonRow, wie die Schnellaktionen im Kopf).
            ActionButtonRow(
                listOfNotNull(
                    RowAction(Icons.Filled.EventAvailable, "Einplanen", "bauakteNextPlan",
                        if (planned == null && job == null) "Einsatz einplanen" else "Weiteren Einsatz einplanen", onPlan),
                    RowAction(Icons.Filled.PersonAdd, "Mitarbeiter", "bauakteNextStaff", "Mitarbeiter einplanen", onStaff),
                    planned?.let { RowAction(Icons.Filled.EditCalendar, "Verschieben", "bauakteNextMove", "Nächsten Einsatz verschieben") { onMove(it) } },
                ),
                Modifier.padding(horizontal = 12.dp, vertical = 12.dp),
            )
        }
    }
}

/** Reihenfolge im Block „Hinweise“: Hinweise und Zugang zuerst, danach weitere Freitexte des Büros. */
private fun textRank(block: de.estrichone.core.FreeText.Block): Int = if (block.important) 0 else 1

/** Fester Hinweis zur Herkunft der Bauakte; mit Schloss, weil er sich nicht ändern lässt. */
@Composable
internal fun OriginNoteRow(text: String, modifier: Modifier = Modifier) {
    Row(modifier.fillMaxWidth().testTag("originNote"), verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Filled.Lock, "Fester Hinweis, nicht änderbar", tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(18.dp))
        Spacer(Modifier.width(8.dp))
        Text(text, style = MaterialTheme.typography.bodyMedium)
    }
}

/** Bemerkungen (description der Bauakte) direkt unter den Baustellenbedingungen; ohne Text entfällt der Abschnitt (Menü „Bemerkungen hinzufügen“). */
@Composable
private fun Remarks(b: Bauakte, viewOnly: Boolean) {
    val text = b.description?.trim()?.takeIf { it.isNotEmpty() }
    if (text == null && b.originNote == null) return
    // Nur die Bemerkungen bearbeiten (Blatt), nicht die gesamten Basisdaten.
    var editing by remember(b.id) { mutableStateOf(false) }
    if (editing) SectionEditSheet(b.id, BauakteSection.Remarks) { editing = false }
    val edit = if (viewOnly) null else ({ editing = true })
    SectionHeader(de.estrichone.core.FreeText.REMARKS_LABEL, action = if (viewOnly) null else "Bearbeiten", onAction = { edit?.invoke() })
    // Fester Hinweis (aus Anfrage übernommen): immer sichtbar, nicht änderbar.
    b.originNote?.let { SectionCard { OriginNoteRow(it, Modifier.padding(horizontal = 16.dp, vertical = 14.dp)) } }
    if (text != null && b.originNote != null) Spacer(Modifier.height(Space.s))
    // Die Überschrift steht schon über der Karte, in der Karte nur der Text („Bearbeiten“ steht an der Überschrift).
    if (text != null) FreeTextCard(de.estrichone.core.FreeText.Block("description", de.estrichone.core.FreeText.REMARKS_LABEL, text), onEdit = null, showsLabel = false)
}

/**
 * Weitere Hinweise nach Fotos und Videos: Freitexte des Büros und angeheftete Notizen; darunter bei Bedarf der Hinweis auf die
 * fehlende Erstbegehung. „Hinweise und Zugang“ steht bei den Baustellenbedingungen.
 */
@Composable
private fun DescriptionAndHints(session: Session, b: Bauakte, viewOnly: Boolean) {
    val nav = LocalNav.current
    val schema = remember(b.id) { session.service.schema("bauakte") }
    val blocks = remember(b) { de.estrichone.core.FreeText.blocks(b, schema).filter { it.key != "siteNotes" }.sortedBy { textRank(it) } }
    val pinned by session.local(b.id) { session.service.notes(b.id).filter { it.isPinned } }
    // Weitere Freitexte des Büros wie ein einzelnes Feld der Wichtigsten Angaben.
    var editingField by remember(b.id) { mutableStateOf<de.estrichone.core.FormField?>(null) }
    editingField?.let { field -> QuickFieldDialog(b.id, field) { editingField = null } }
    if (blocks.isNotEmpty() || pinned.isNotEmpty()) {
        SectionHeader("Hinweise")
        Column(verticalArrangement = Arrangement.spacedBy(Space.s)) {
            blocks.forEach { block ->
                val field = schema?.fields?.firstOrNull { it.key == block.key && block.fromSchema }
                FreeTextCard(block, onEdit = if (viewOnly) null else ({
                    if (field != null) editingField = field else nav.push(Route.Basics(b.id, "texts"))
                }))
            }
            pinned.forEach { note ->
                Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(CardRadius)).background(tones.infoSoft).clickable { nav.push(Route.Area(b.id, AreaKind.Notes)) }
                    .padding(16.dp)) {
                    Icon(Icons.Filled.PushPin, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(20.dp))
                    Spacer(Modifier.width(16.dp))
                    Column {
                        Text("Angeheftete Notiz", color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelLarge)
                        Text(note.text, style = MaterialTheme.typography.bodyLarge)
                    }
                }
            }
        }
    }
    InitialInspectionHint(session, b)
}

@Composable
private fun FreeTextCard(block: de.estrichone.core.FreeText.Block, onEdit: (() -> Unit)?, showsLabel: Boolean = true) {
    var expanded by remember(block.key, block.text) { mutableStateOf(false) }
    val accent = if (block.important) tones.warning else MaterialTheme.colorScheme.primary
    val linkStyle = androidx.compose.ui.text.TextLinkStyles(androidx.compose.ui.text.SpanStyle(color = MaterialTheme.colorScheme.primary,
        textDecoration = androidx.compose.ui.text.style.TextDecoration.Underline))
    val text = remember(block.text, linkStyle) {
        androidx.compose.ui.text.buildAnnotatedString {
            de.estrichone.core.FreeText.segments(de.estrichone.core.FreeText.withoutBullets(block.text)).forEach { part ->
                val target = part.target
                if (target == null) append(part.text)
                else withLink(androidx.compose.ui.text.LinkAnnotation.Url(target, linkStyle)) { append(part.text) }
            }
        }
    }
    SectionCard(Modifier.testTag("freeText-${block.key}")) {
        Row(Modifier.fillMaxWidth().height(IntrinsicSize.Min)) {
            if (block.important) Box(Modifier.width(4.dp).fillMaxHeight().background(accent))
            Column(Modifier.weight(1f).padding(start = 16.dp, end = if (showsLabel) 4.dp else 16.dp, top = if (showsLabel) 4.dp else 14.dp, bottom = 12.dp)) {
                if (showsLabel) Row(verticalAlignment = Alignment.CenterVertically) {
                    if (block.important) {
                        Icon(Icons.Filled.Warning, null, tint = accent, modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(6.dp))
                    }
                    Text(block.label, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
                    if (onEdit != null) {
                        IconButton(onClick = onEdit) { Icon(Icons.Filled.Edit, "${block.label} bearbeiten", tint = tones.textSecondary, modifier = Modifier.size(20.dp)) }
                    } else {
                        Spacer(Modifier.height(48.dp))
                    }
                }
                Text(text, style = MaterialTheme.typography.bodyMedium, maxLines = if (expanded || !block.isLong) Int.MAX_VALUE else de.estrichone.core.FreeText.COLLAPSED_LINES,
                    overflow = TextOverflow.Ellipsis)
                if (block.isLong) {
                    TextButton(onClick = { expanded = !expanded }, contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 0.dp),
                        modifier = Modifier.heightIn(min = 48.dp)) {
                        Text(if (expanded) "Weniger anzeigen" else "Mehr anzeigen")
                    }
                }
            }
        }
    }
}


/**
 * Wichtigste Angaben: die vom Büro gewählten Felder (bis zu zehn, feste Reihenfolge, auch ohne Wert), dazu die Räume;
 * alle übrigen Basisdaten aufklappbar unter „Alle Basisdaten“. Ohne Schema nur die Räume.
 */
@Composable
private fun KeyData(session: Session, b: Bauakte) {
    val nav = LocalNav.current
    val schema = remember(b.id) { session.service.schema("bauakte") }
    val lists = remember(b.id) { session.service.valueLists() }
    val rooms by session.local(b.id) { session.service.rooms(b.id) }
    var expanded by remember(b.id) { mutableStateOf(false) }
    var quickField by remember(b.id) { mutableStateOf<de.estrichone.core.FormField?>(null) }
    val viewOnlyFacts = LocalMasterLocked.current
    quickField?.let { field -> QuickFieldDialog(b.id, field) { quickField = null } }
    fun value(field: de.estrichone.core.FormField): String? =
        field.display(if (field.path.startsWith("project.")) de.estrichone.core.FreeText.projectValue(b, field.path) else b.entity.data[field.path], lists)
    // Wichtigste Angaben „nur bei Ja“ (z. B. Art der Fußbodenheizung) entfallen, solange das Ja/Nein-Feld nicht auf „ja“ steht.
    // Steht das Ja/Nein-Feld selbst in den Wichtigsten Angaben, erscheint der Wert dort mit („Fußbodenheizung: Ja, Warmwasser-…“).
    val chosenKeys = schema?.keyFieldList().orEmpty().map { it.key }.toSet()
    val keyFields = schema?.keyFieldList().orEmpty().filter { schema?.isShown(it, b.project) != false && it.showIf !in chosenKeys }
    val keyKeys = chosenKeys
    // Mehrzeilige Freitexte stehen als eigene Textblöcke (Hinweise); Wichtigste Angaben nur oben.
    // Angaben „nur bei Ja“ (Ort Wasser- und Stromanschluss, Art der Fußbodenheizung) nur bei „ja“.
    val all = schema?.fields.orEmpty().filter { it.type != "textarea" && schema?.isShown(it, b.project) != false }
        .mapNotNull { field -> value(field)?.let { Triple(field.key, field.label, it) } }
    fun withDetails(field: de.estrichone.core.FormField): String? {
        val details = schema?.fields.orEmpty().filter { it.showIf == field.key && schema?.isShown(it, b.project) == true }.mapNotNull { value(it) }
        return (listOfNotNull(value(field)) + details).joinToString(", ").ifEmpty { null }
    }
    // Ohne Schema gibt es keine Felder und damit keine Angaben.
    val facts: List<Pair<de.estrichone.core.FormField, String?>> = keyFields.map { it to withDetails(it) }
    // Wunschtermin steht im Kopf, Baustellenbedingungen im eigenen Abschnitt.
    val rest = all.filter { it.first !in keyKeys && it.first !in de.estrichone.core.FormSchema.SITE_CONDITION_KEYS && it.first != "desiredDate" }
    val roomsText = if (rooms.isEmpty()) null else {
        val area = rooms.mapNotNull { it.area }.sum()
        listOfNotNull(if (rooms.size == 1) "1 Raum" else "${rooms.size} Räume",
            area.takeIf { it > 0 }?.let { String.format(java.util.Locale.GERMANY, "%.1f m²", it) }).joinToString(", ")
    }
    // Nur die Wichtigsten Angaben bearbeiten (Blatt); ohne festgelegte Felder die Basisdaten im Schritt Objekt.
    var editingFacts by remember(b.id) { mutableStateOf(false) }
    if (editingFacts) SectionEditSheet(b.id, BauakteSection.KeyFacts) { editingFacts = false }
    SectionHeader("Wichtigste Angaben", action = if (LocalMasterLocked.current) null else "Bearbeiten",
        onAction = { if (keyFields.isNotEmpty()) editingFacts = true else nav.push(Route.Basics(b.id, "object")) })
    SectionCard(Modifier.testTag("keyFacts")) {
        if (facts.isEmpty() && rest.isEmpty() && roomsText == null) {
            RowItem("Basisdaten erfassen", titleColor = MaterialTheme.colorScheme.primary, onClick = { nav.push(Route.Basics(b.id)) })
        }
        facts.forEachIndexed { index, (field, value) ->
            if (index > 0) RowDivider(FACT_INSET)
            // Antippen ändert genau diese Angabe (wie auf iOS); der Stift in der Überschrift alle zusammen.
            KeyFactRow(field.key, field.label, value, onClick = if (viewOnlyFacts) null else ({ quickField = field }))
        }
        roomsText?.let {
            if (facts.isNotEmpty()) RowDivider(FACT_INSET)
            KeyFactRow("rooms", "Räume", it, onClick = { nav.push(Route.Area(b.id, AreaKind.Rooms)) }, opens = true)
        }
        if (schema != null && rest.isNotEmpty()) {
            RowDivider(FACT_INSET)
            FactLine("Alle Basisdaten", if (rest.size == 1) "1 weitere Angabe" else "${rest.size} weitere Angaben", Icons.AutoMirrored.Outlined.ListAlt,
                Modifier.clickable(onClickLabel = if (expanded) "Zuklappen" else "Aufklappen") { expanded = !expanded }
                    .heightIn(min = 48.dp).padding(horizontal = 16.dp, vertical = 8.dp),
                trailing = { Icon(if (expanded) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, null, tint = tones.textTertiary) })
            if (expanded) rest.forEach { (key, label, value) ->
                RowDivider(FACT_INSET)
                FactLine(label, value, valueIcon(key), Modifier.heightIn(min = 48.dp).padding(horizontal = 16.dp, vertical = 8.dp))
            }
        }
    }
    BauakteStamp(b, Modifier.padding(start = 16.dp, end = 16.dp, top = 6.dp))
    // Fotos zu weiteren Feldern der Basisdaten (die Fotos zum Mischplatz stehen bei den Baustellenbedingungen).
    schema?.fields.orEmpty().filter { it.key != "mixingSite" }.forEach { field ->
        val key = field.photoKey ?: return@forEach
        val ids = (b.project[key] as? kotlinx.serialization.json.JsonArray)?.mapNotNull { (it as? kotlinx.serialization.json.JsonPrimitive)?.content }.orEmpty()
        if (ids.isNotEmpty()) SectionCard(Modifier.padding(top = 8.dp), padding = androidx.compose.foundation.layout.PaddingValues(16.dp)) {
            FieldPhotosRow(session, b.id, field, ids, editable = false) {}
        }
    }
}

/** „Angelegt am … von …“ und „Zuletzt geändert am … von …“ klein und gedämpft (unter „Wichtigste Angaben“ bzw. „Kenndaten“). */
@Composable
internal fun BauakteStamp(b: Bauakte, modifier: Modifier = Modifier) {
    val lines = listOfNotNull(b.createdText, b.updatedText)
    if (lines.isEmpty()) return
    Column(modifier.fillMaxWidth().testTag("bauakteStamp").semantics(mergeDescendants = true) {}) {
        lines.forEach { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
    }
}

/** Wichtigste Angabe als antippbare Zeile ([FactLine]). */
@Composable
private fun KeyFactRow(key: String, label: String, value: String?, onClick: (() -> Unit)?, opens: Boolean = false) {
    val shown = value?.takeIf { it.isNotBlank() }
    FactLine(label, shown ?: "Keine Angabe", valueIcon(key), Modifier
        .then(if (onClick != null) Modifier.clickable(onClickLabel = if (opens) "$label öffnen" else "$label ändern", onClick = onClick) else Modifier)
        .heightIn(min = 48.dp).padding(horizontal = 16.dp, vertical = 8.dp), missing = shown == null,
        trailing = when {
            opens -> ({ Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = tones.textTertiary) })
            onClick != null -> ({ EditMark() })
            else -> null
        })
}

/**
 * „Hinweise und Zugang“ direkt unter dem Standort als eigener Hinweisblock in Warnfarbe mit Punkten
 * ([de.estrichone.core.OnSiteBoard.siteNotePoints]). Ohne Text entfällt der Abschnitt (Menü „Hinweise und Zugang erfassen“).
 */
@Composable
private fun SiteNotesCard(b: Bauakte, viewOnly: Boolean) {
    val points = remember(b.siteNotesAndAccess) { de.estrichone.core.OnSiteBoard.siteNotePoints(b.siteNotesAndAccess) }
    if (points.isEmpty()) return
    var editing by remember(b.id) { mutableStateOf(false) }
    if (editing) SectionEditSheet(b.id, BauakteSection.SiteNotes) { editing = false }
    SectionHeader(de.estrichone.core.FreeText.SITE_NOTES_LABEL, action = if (viewOnly) null else "Bearbeiten", onAction = { editing = true })
    ConditionPointsBlock(points, Modifier.testTag("siteNotesAccess"))
}

/**
 * Baustellenbedingungen unter „Hinweise und Zugang“ als ruhige Karte ([de.estrichone.core.OnSiteBoard.conditionPoints]):
 * Zugang zum Gebäude, Anlieferung, Mischplatz (Fotos als Vorschaubilder), Wasser, Strom, Restsand; Bezeichnung über der
 * Angabe. Ohne Angaben entfällt der Abschnitt (Menü „Baustellenbedingungen erfassen“). „Bearbeiten“ öffnet nur diesen Abschnitt.
 */
@Composable
private fun SiteConditionsCard(session: Session, b: Bauakte) {
    val nav = LocalNav.current
    val schema = remember(b.id) { session.service.schema("bauakte") }
    val lists = remember(b.id) { session.service.valueLists() }
    val points = de.estrichone.core.OnSiteBoard.conditionPoints(de.estrichone.core.SiteConditionLines.lines(b.project, lists), b.siteNotesAndAccess)
    val mixing = schema?.fields.orEmpty().firstOrNull { it.key == "mixingSite" && it.photoKey != null }
    val ids = mixing?.photoKey?.let { key -> (b.project[key] as? kotlinx.serialization.json.JsonArray)?.mapNotNull { (it as? kotlinx.serialization.json.JsonPrimitive)?.content } }.orEmpty()
    val viewOnly = LocalMasterLocked.current
    if (points.isEmpty() && ids.isEmpty()) return
    var editing by remember(b.id) { mutableStateOf(false) }
    if (editing) SectionEditSheet(b.id, BauakteSection.Conditions) { editing = false }
    val edit: () -> Unit = { if (schema != null) editing = true else nav.push(Route.Basics(b.id, "conditions")) }
    SectionHeader("Baustellenbedingungen", action = if (viewOnly) null else "Bearbeiten", onAction = edit)
    SiteConditionRows(points, Modifier.testTag("siteConditions"), showsFooter = mixing != null && ids.isNotEmpty(), onEdit = if (viewOnly) null else edit) {
        if (mixing != null) FieldPhotosRow(session, b.id, mixing, ids, editable = false) {}
    }
}

@Composable
private fun OpenPoints(session: Session, id: String) {
    val nav = LocalNav.current
    val tasks by session.local(id) { session.service.tasks(id) }
    val open = tasks.filter { it.isOpen }.sortedWith(compareBy<Task>({ it.kind != WorkItemKind.Defect }, { it.dueDate ?: LocalDate.MAX }))
    SectionHeader("Offene Aufgaben und Mängel", action = if (open.isEmpty()) null else "Alle (${open.size})", onAction = { nav.push(Route.Area(id, AreaKind.Tasks)) })
    SectionCard {
        if (open.isEmpty()) RowItem("Keine offenen Punkte", icon = Icons.Filled.CheckCircle, iconTint = tones.success)
        open.take(3).forEachIndexed { index, task ->
            if (index > 0) RowDivider(60.dp)
            TaskRow(task, session)
        }
    }
}

/** Aufgabe bzw. Mangel mit Abhaken (wie WorkItemViews auf iOS). */
@Composable
fun TaskRow(task: Task, session: Session, subtitle: String? = null) {
    val today = LocalDate.now(Dates.zone)
    val haptics = androidx.compose.ui.platform.LocalHapticFeedback.current
    Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp), verticalAlignment = Alignment.Top) {
        IconButton(enabled = !LocalViewOnly.current || task.assigneeUserId.equals(session.user.id, ignoreCase = true), onClick = {
            haptics.performHapticFeedback(if (task.isOpen) androidx.compose.ui.hapticfeedback.HapticFeedbackType.Confirm
                else androidx.compose.ui.hapticfeedback.HapticFeedbackType.ToggleOff)
            session.service.setTaskStatus(task, if (task.isOpen) WorkItemStatus.Done else WorkItemStatus.Open)
        }, modifier = Modifier.size(48.dp)) {
            Icon(if (task.isOpen) Icons.Filled.RadioButtonUnchecked else Icons.Filled.CheckCircle,
                if (task.isOpen) "Als erledigt markieren" else "Wieder öffnen",
                tint = when {
                    !task.isOpen -> tones.success
                    task.kind == WorkItemKind.Defect -> tones.warning
                    else -> tones.textTertiary
                }, modifier = Modifier.size(28.dp))
        }
        Column(Modifier.weight(1f).padding(top = 10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(task.title, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f, fill = false),
                    color = if (task.isOpen) MaterialTheme.colorScheme.onSurface else tones.textTertiary)
                Spacer(Modifier.width(6.dp))
                SyncMark(task.syncState)
            }
            Row(Modifier.padding(top = 4.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (task.kind == WorkItemKind.Defect) Pill("Mangel", tones.warning, tones.warningSoft, Icons.Filled.Warning)
                task.number?.let { Text(it, style = MaterialTheme.typography.labelLarge, color = tones.textSecondary) }
                task.dueDate?.let { due ->
                    val overdue = task.isOpen && !due.isAfter(today)
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Icon(Icons.Filled.CalendarMonth, null, tint = if (overdue) tones.danger else tones.textSecondary, modifier = Modifier.size(15.dp))
                        Spacer(Modifier.width(4.dp))
                        Text(dueText(due, today), style = MaterialTheme.typography.labelLarge, color = if (overdue) tones.danger else tones.textSecondary)
                    }
                }
            }
            subtitle?.let { Secondary(it, Modifier.padding(top = 2.dp)) }
        }
    }
}

/** Vorschaubild mit Ladezustand und Übertragungskennzeichen. */
@Composable
@OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
fun Thumbnail(file: FileItem, session: Session, size: Dp, modifier: Modifier = Modifier, onLongClick: (() -> Unit)? = null, onClick: () -> Unit) {
    val bitmap by produceState<android.graphics.Bitmap?>(null, file.id, file.isStoredOnServer) { value = session.thumbnail(file) }
    Box(modifier.size(size).clip(RoundedCornerShape(16.dp)).background(tones.fill)
        .then(if (onLongClick != null) Modifier.combinedClickable(onClick = onClick, onLongClick = onLongClick) else Modifier.clickable(onClick = onClick))) {
        bitmap?.let { Image(it.asImageBitmap(), file.displayName, contentScale = ContentScale.Crop, modifier = Modifier.fillMaxSize()) }
        if (file.isVideo) Icon(Icons.Filled.PlayCircle, "Video", tint = androidx.compose.ui.graphics.Color.White, modifier = Modifier.align(Alignment.Center).size(36.dp))
        // Ausgelagerte Akte: Vorschau wie gewohnt, das Original kommt beim Öffnen vom Archivserver.
        if (file.isArchived) ArchiveBadge(Modifier.align(Alignment.TopStart).padding(6.dp))
        Box(Modifier.align(Alignment.TopEnd).padding(6.dp)) { SyncMark(file.syncState) }
    }
}

/** Kleines Archiv-Symbol für Kacheln archivierter Dateien. */
@Composable
fun ArchiveBadge(modifier: Modifier = Modifier) {
    Icon(Icons.Filled.Inventory2, de.estrichone.core.ArchivedFiles.BADGE_LABEL, tint = tones.textSecondary,
        modifier = modifier.size(24.dp).clip(androidx.compose.foundation.shape.CircleShape).background(tones.card).padding(4.dp)
            .testTag("archiveBadge"))
}

/** Was die Kolonne zuerst braucht: Estrichart, Dicke, Fläche, Termin – danach alles in der Reihenfolge des Formulars. */
internal fun keyDataFirst(fields: List<Pair<String, String>>): List<Pair<String, String>> =
    fields.sortedBy { keyDataRank(it.first) } // stabil: gleiche Stufe behält die Formular-Reihenfolge

/** 0 Estrichart, 1 Dicke, 2 Fläche, 3 Termin, 4 alles andere. */
internal fun keyDataRank(label: String): Int {
    val text = label.lowercase()
    return when {
        "estrichart" in text -> 0
        text == "dicke" || "nenndicke" in text || "estrichdicke" in text -> 1
        text == "fläche" || "gesamtfläche" in text -> 2
        "termin" in text -> 3
        else -> 4
    }
}


/**
 * Fotos und Videos weit oben: Vorschauleiste der neuesten zwölf (Tippen öffnet die Vorschau), „Alle anzeigen“ öffnet den
 * Bereich, „Foto aufnehmen“ die Kamera. Ohne Fotos und Videos entfällt der Abschnitt (Foto über „Erfassen“).
 */
@Composable
private fun MediaStrip(session: Session, b: Bauakte, viewOnly: Boolean) {
    val nav = LocalNav.current
    val photos by session.local(b.id) { session.service.photos(b.id) }
    if (photos.isEmpty()) return
    SectionHeader("Fotos und Videos (${photos.size})", action = "Alle anzeigen", onAction = { nav.push(Route.Area(b.id, AreaKind.Photos)) })
    SectionCard(Modifier.testTag("mediaStrip")) {
        LazyRow(contentPadding = androidx.compose.foundation.layout.PaddingValues(16.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            items(photos.take(12), key = { it.id }) { file -> Thumbnail(file, session, 88.dp) { nav.push(Route.Photo(file.id)) } }
        }
        if (!viewOnly) {
            RowDivider(16.dp)
            RowItem("Foto aufnehmen", icon = Icons.Filled.PhotoCamera, titleColor = MaterialTheme.colorScheme.primary,
                onClick = { nav.push(Route.Camera(b.id)) }, modifier = Modifier.testTag("mediaTakePhoto"))
        }
    }
}

/** Dokumente und weitere Bereiche der Bauakte mit Zähler (die Fotos stehen oben in der Vorschauleiste). */
@Composable
private fun Documentation(session: Session, b: Bauakte) {
    val nav = LocalNav.current
    val counts by session.local(b.id) {
        val s = session.service
        mapOf(
            AreaKind.Notes to s.notes(b.id).size, AreaKind.Documents to s.documents(b.id).size,
            AreaKind.Tasks to s.tasks(b.id).count { it.isOpen }, AreaKind.Diary to s.diary(b.id).size,
            AreaKind.InitialInspection to s.inspections(b.id).count { it.isInitial },
            AreaKind.Protocols to s.inspections(b.id).count { it.isCmMeasurement } + s.acceptances(b.id).size, AreaKind.Rooms to s.rooms(b.id).size,
            AreaKind.Contacts to s.parties(b.id).size + (if (b.customerId != null) 1 else 0),
        )
    }
    val modules by session.modules.collectAsState()
    SectionHeader("Dokumente und Bereiche")
    SectionCard {
        val areas = listOf(AreaKind.Documents, AreaKind.Diary, AreaKind.Notes, AreaKind.Protocols, AreaKind.InitialInspection, AreaKind.Rooms)
            // Erfasste Räume stehen schon bei den Wichtigsten Angaben.
            .filter { it.isAvailable(modules) && (it != AreaKind.Rooms || (counts[it] ?: 0) == 0) }
        areas.forEachIndexed { index, area ->
            if (index > 0) RowDivider()
            RowItem(area.title, icon = area.icon, iconTint = tones.textSecondary, value = counts[area]?.takeIf { it > 0 }?.toString(), showChevron = true,
                onClick = { nav.push(Route.Area(b.id, area)) })
        }
    }
}

/** Kontakte: die ersten drei direkt mit Rolle und Anruf (Ansprechpartner vor Ort, Kunde, dann Beteiligte), der Rest unter „Alle anzeigen“. */
@Composable
private fun ContactSection(b: Bauakte, session: Session) {
    val context = LocalContext.current
    val nav = LocalNav.current
    val contacts = siteContacts(b, session)
    SectionHeader("Kontakte (${contacts.size})", action = "Alle anzeigen", onAction = { nav.push(Route.Area(b.id, AreaKind.Contacts)) })
    SectionCard(Modifier.testTag("contacts")) {
        if (contacts.isEmpty()) RowItem("Keine Kontakte hinterlegt", icon = Icons.Outlined.Contacts, iconTint = tones.textSecondary)
        contacts.take(3).forEachIndexed { index, contact ->
            if (index > 0) RowDivider()
            RowItem(contact.name, icon = contact.icon, iconTint = tones.textSecondary, subtitle = contact.role, onClick = contact.open, trailing = {
                contact.phone?.let { phone -> CircleAction(Icons.Filled.Phone, "${contact.name} anrufen", { Links.call(context, phone) }) }
            })
        }
    }
}

/** „Noch zu tun“ aus dem neuesten Tagesbericht der Baustelle; leer, wenn dort nichts offen ist. */
@Composable
private fun OpenTasksFromDiary(session: Session, b: Bauakte) {
    val nav = LocalNav.current
    val entry by session.local(b.id) { de.estrichone.core.DiaryJournal.latestOpenTasks(session.service.diary(b.id)) }
    val latest = entry ?: return
    SectionHeader("Noch zu tun", action = "Bautagebuch", onAction = { nav.push(Route.Area(b.id, AreaKind.Diary)) })
    SectionCard(Modifier.testTag("diaryOpenTasks")) {
        Row(Modifier.fillMaxWidth().padding(16.dp), verticalAlignment = Alignment.Top) {
            Icon(Icons.AutoMirrored.Outlined.Assignment, null, tint = tones.warning, modifier = Modifier.size(22.dp))
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(latest.journal.openTasks.orEmpty().trim(), style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                Text(latest.day?.let { "Aus dem Tagesbericht vom ${Dates.date(it)}" } ?: "Aus dem letzten Tagesbericht", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, modifier = Modifier.padding(top = 4.dp))
            }
        }
    }
}

/** Verlauf: neueste Einträge im Bautagebuch. */
@Composable
private fun History(session: Session, b: Bauakte) {
    val nav = LocalNav.current
    val diary by session.local(b.id) { session.service.diary(b.id).sortedByDescending { it.day ?: LocalDate.MIN } }
    if (diary.isEmpty()) return
    SectionHeader("Verlauf", action = "Bautagebuch", onAction = { nav.push(Route.Area(b.id, AreaKind.Diary)) })
    SectionCard {
        diary.take(3).forEachIndexed { index, entry ->
            if (index > 0) RowDivider(16.dp)
            Column(Modifier.fillMaxWidth().clickable { nav.push(Route.Area(b.id, AreaKind.Diary)) }.padding(horizontal = 16.dp, vertical = 12.dp)) {
                Text(listOfNotNull(entry.day?.let { "${Dates.weekdayShort(it)}, ${Dates.date(it)}" }, entry.crew, entry.weather?.label).joinToString(", "),
                    style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                Text(entry.text.ifBlank { "Ohne Text" }, style = MaterialTheme.typography.bodyMedium, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

data class KeyFact(val key: String, val label: String, val value: String)

/** Kennwerte für die Einsatzkarte auf Heute: Estrichart, Dicke, Fläche laut Basisdaten. */
fun Session.keyFacts(b: Bauakte): List<KeyFact> {
    val schema = service.schema("bauakte") ?: return emptyList()
    val lists = service.valueLists()
    return schema.groups.flatMap { it.fields }.filter { it.type != "textarea" }.mapNotNull { field ->
        field.display(b.project[field.path.removePrefix("project.")], lists)?.let { KeyFact(field.key, field.label, it) }
    }.sortedBy { keyDataRank(it.label) }.filter { keyDataRank(it.label) <= 2 }
}

@Composable
private fun CancelDialog(onDismiss: () -> Unit, onConfirm: (String) -> Unit) {
    var reason by remember { mutableStateOf("") }
    var error by remember { mutableStateOf<String?>(null) }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Bauakte stornieren?") },
        text = {
            Column {
                Text("Die Bauakte bleibt erhalten und ist als storniert gekennzeichnet. Bitte den Grund angeben.")
                OutlinedTextField(reason, { reason = it }, label = { Text("Grund") }, modifier = Modifier.fillMaxWidth().padding(top = 12.dp))
                error?.let { Text(it, color = tones.danger) }
            }
        },
        confirmButton = {
            TextButton(onClick = {
                try {
                    onConfirm(reason)
                    onDismiss()
                } catch (e: IllegalArgumentException) {
                    error = e.message
                }
            }) { Text("Stornieren", color = tones.danger) }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } },
    )
}

/**
 * Bauakte, die nicht auf dem Gerät liegt: Alle sehen alle Bauakten, offline liegen aber nur zugeteilte. Kopf online mit
 * „Nur ansehen“ und „Mich als Beteiligten eintragen“; danach wird sie vollständig geladen und ist bearbeitbar.
 */
@Composable
private fun OnlineBauakteScreen(id: String, showBack: Boolean) {
    val session = LocalSession.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    var working by remember { mutableStateOf(false) }
    var tried by remember { mutableStateOf(false) }
    var remote by remember { mutableStateOf<de.estrichone.core.BauakteDetail?>(null) }
    // Gelöscht (404), keine Berechtigung, Server nicht erreichbar, Zeitüberschreitung: einheitlicher Zustand (ServerStateView).
    var problem by remember { mutableStateOf<de.estrichone.core.ServerProblem?>(null) }
    var attempt by remember { mutableStateOf(0) }
    LaunchedEffect(id, attempt) {
        // Erst versuchen, sie aufs Gerät zu laden (eingeplant oder gerade zugeteilt), sonst den Kopf online holen.
        tried = false
        session.synchronize()
        if (session.service.bauakte(id) == null) {
            try {
                remote = withContext(Dispatchers.IO) { session.api.bauakte(id) }
                problem = null
            } catch (e: de.estrichone.core.ApiException) {
                problem = de.estrichone.core.ServerProblem.of(e)
            }
        }
        tried = true
    }
    ScreenScaffold(remote?.title ?: "Bauakte", showBack = showBack) { padding ->
        val r = remote
        if (r == null) {
            val p = problem
            if (tried && p != null) {
                ServerStateView(p, Modifier.padding(padding), screen = "Bauakte", onRetry = { attempt += 1 })
            } else {
                EmptyState(Icons.Outlined.Folder, if (tried) "Bauakte nicht verfügbar" else "Bauakte wird geladen …",
                    if (tried) "Ohne Verbindung lässt sie sich nicht laden. Bitte später erneut versuchen." else null, Modifier.padding(padding)) {
                    if (tried) TextButton(onClick = { scope.launch { session.synchronize() } }) { Text("Jetzt abgleichen") }
                }
            }
            return@ScreenScaffold
        }
        Column(Modifier.padding(padding).padding(16.dp).readable(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text(r.number ?: "ohne Nummer", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            Text(r.title, style = MaterialTheme.typography.headlineSmall)
            listOfNotNull(r.street, listOfNotNull(r.postalCode, r.city).joinToString(" ").ifBlank { null }).joinToString(", ").ifBlank { null }?.let {
                Secondary(it)
            }
            Banner(BauakteNotAssignedException.MESSAGE, Icons.Outlined.Visibility, MaterialTheme.colorScheme.primary, tones.infoSoft)
            if (r.status != BauakteStatus.Cancelled) {
                Button(onClick = {
                    working = true
                    scope.launch {
                        runCatching { session.joinBauakte(id) }
                            .onSuccess { model.message("Als Beteiligter eingetragen. Bearbeiten ist freigeschaltet.") }
                            .onFailure { model.error(it.message ?: "Eintragen nicht möglich. Bitte mit Verbindung erneut versuchen.") }
                        working = false
                    }
                }, enabled = !working, modifier = Modifier.fillMaxWidth()) { Text(BauakteNotAssignedException.JOIN) }
            }
            Secondary("Auf dem Gerät liegen nur Bauakten, denen Sie zugeteilt sind. Nach dem Eintragen wird die Bauakte vollständig geladen, auch für unterwegs ohne Verbindung.")
        }
    }
}
