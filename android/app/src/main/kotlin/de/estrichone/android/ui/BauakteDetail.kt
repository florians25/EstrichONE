package de.estrichone.android.ui

import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Inventory2
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.EditCalendar
import androidx.compose.material.icons.filled.EventAvailable
import androidx.compose.material.icons.filled.Event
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
import androidx.compose.material3.HorizontalDivider

import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.ui.graphics.Color
import androidx.compose.material.icons.outlined.Email
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.PhotoCamera
import androidx.compose.material.icons.filled.Place
import androidx.compose.material.icons.automirrored.filled.FactCheck
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.PlayCircle
import androidx.compose.material.icons.filled.RadioButtonUnchecked
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.outlined.AccountCircle
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.Contacts
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.EditNote
import androidx.compose.material.icons.outlined.Engineering
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.outlined.GridView
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.outlined.PersonPin
import androidx.compose.material.icons.outlined.PhotoLibrary
import androidx.compose.material.icons.outlined.Place
import androidx.compose.material.icons.automirrored.outlined.StickyNote2
import androidx.compose.material.icons.outlined.Tune
import androidx.compose.material.icons.outlined.VerifiedUser
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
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

    /** Farbton der Kachel nach der Bedeutung (wie iOS). */
    val tone: Tone
        get() = when (this) {
            Photos, Documents, Diary, InitialInspection, Protocols -> Tone.Amber
            Tasks -> Tone.Coral
            else -> Tone.Blue
        }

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
 * Bauakte, gleich aufgebaut wie auf iOS: Kopf mit Adresse, Status und sechs Schnellzugriffen, Besonderheiten, Hinweise und Zugang,
 * Wichtigste Angaben mit „Alle Basisdaten“, Bemerkungen, heutiger Einsatz, Baustellenbedingungen, Kontakte, Fotos und Videos, offene
 * Aufgaben und Mängel, nächster Termin, darunter „Mehr zur Baustelle“ mit allen Bereichen als Kacheln. Leere Abschnitte entfallen.
 * Ab [BoardWidth] stehen zwei Spalten nebeneinander. Erfasst wird über das Pluszeichen der Navigation.
 */
@Composable
fun BauakteScreen(id: String, showBack: Boolean = true) {
    val session = LocalSession.current
    val modules by session.modules.collectAsState()
    val nav = LocalNav.current
    val context = LocalContext.current
    val model = LocalModel.current
    val bauakte by session.local(id) { session.service.bauakte(id) }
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
    // Eigener nächster Einsatz aus der Planung der Woche; Planer sehen zusätzlich den nächsten Einsatz jeder Kolonne.
    val ownJob by produceState<PlannedJob?>(null, id, planChanged) {
        value = session.weekPlan()?.assignments?.let { SiteList.nextJobs(it, LocalDate.now(Dates.zone).toString())[id.lowercase()] }
    }
    val plan: () -> Unit = { nav.planRequest = b.planRequest() }
    val move: (SiteAppointment) -> Unit = { nav.planRequest = QuickPlanRequest.Move(it) }

    // Lexware Office einmal laden: für den Abschnitt am Ende.
    var lexware by remember(id) { mutableStateOf<BauakteLexware?>(null) }
    var lexwareReloads by remember(id) { mutableStateOf(0) }
    LaunchedEffect(id, modules.lexwareOn, permissions, lexwareReloads) {
        lexware = if (Lexware.visible(modules, permissions)) runCatching { withContext(Dispatchers.IO) { session.api.bauakteLexware(id) } }.getOrNull() else null
    }
    val listState = androidx.compose.foundation.lazy.rememberLazyListState()
    // Titel oben erst nach dem Kopf; „Erfassen“ klappt beim Scrollen nach unten auf das Symbol ein.
    val scrolled by remember { androidx.compose.runtime.derivedStateOf { listState.firstVisibleItemIndex > 0 } }
    val fabExpanded by remember { androidx.compose.runtime.derivedStateOf { listState.firstVisibleItemIndex == 0 } }
    val edit: (String) -> Unit = { nav.push(Route.Basics(id, it, all = true)) }
    val photo: () -> Unit = { nav.push(Route.Camera(id)) }
    // Oben steht „Bauakte“, nach dem Scrollen das Bauvorhaben.
    ScreenScaffold(if (scrolled) b.title else "Bauakte", showBack = showBack, floating = {
        if (!viewOnly) {
            ExtendedFloatingActionButton(onClick = { nav.captureOpenFor = id }, expanded = fabExpanded,
                icon = { Icon(Icons.Filled.Add, null) }, text = { Text("Erfassen") }, modifier = Modifier.testTag("bauakteCapture"))
        }
    }, actions = {
        // Offline: Die Bauakte liegt auf dem Gerät; das Symbol zeigt den Stand der Dokumente, Antippen die Einzelheiten.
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
                DropdownMenuItem(text = { Text("Bauakte bearbeiten") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                    onClick = { menu = false; edit("object") }, modifier = Modifier.testTag("bauakteEdit"))
                if (b.description.isNullOrBlank()) {
                    DropdownMenuItem(text = { Text("Bemerkungen hinzufügen") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                        onClick = { menu = false; editingSection = BauakteSection.Remarks }, modifier = Modifier.testTag("addRemarksMenuItem"))
                }
                if (de.estrichone.core.OnSiteBoard.siteNotePoints(b.siteNotesAndAccess).isEmpty()) {
                    DropdownMenuItem(text = { Text("Hinweise und Zugang erfassen") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                        onClick = { menu = false; editingSection = BauakteSection.SiteNotes }, modifier = Modifier.testTag("addSiteNotesMenuItem"))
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
        androidx.compose.runtime.CompositionLocalProvider(LocalViewOnly provides viewOnly, LocalMasterLocked provides masterLocked) {
            val today = appointment?.day == LocalDate.now(Dates.zone).toString() || ownJob?.day == LocalDate.now(Dates.zone).toString()
            val showsPlan = modules.isOn(AppModules.PLANNING)
            val next: @Composable () -> Unit = {
                NextAppointment(appointment, ownJob, onPlan = if (planner) plan else null, onStaff = { staffingQuick = true }, onMove = move)
            }
            val head: @Composable () -> Unit = {
                if (viewOnly) Banner(BauakteNotAssignedException.MESSAGE, Icons.Outlined.Visibility, MaterialTheme.colorScheme.primary, tones.infoSoft,
                    Modifier.padding(bottom = Space.s), action = BauakteNotAssignedException.JOIN, onAction = join)
                HeadCard(b, session, masterLocked, onPhoto = if (viewOnly) null else photo, onEditAddress = if (canEditAddress) ({ editingAddress = true }) else null)
            }
            val work: @Composable () -> Unit = { if (modules.anyOn(AppModules.TASKS, AppModules.DEFECTS)) OpenPoints(session, id) }
            val more: @Composable (Int) -> Unit = { columns ->
                MoreTiles(session, b, columns, lexware, onLexwareChanged = { lexwareReloads++ }, onPlan = if (planner) plan else null,
                    onStaff = { staffingQuick = true }, onMail = if (CustomerMailDraft.PERMISSION in permissions && !viewOnly) ({ mailing = true }) else null)
                PurchaseUploadSection(session, b)
            }
            androidx.compose.foundation.layout.BoxWithConstraints {
                if (maxWidth >= BoardWidth) {
                    LazyColumn(state = listState, contentPadding = padding.content(), modifier = Modifier.testTag("bauakteDetailList")) {
                        item(key = "head") { head() }
                        item(key = "board") {
                            Row(horizontalArrangement = Arrangement.spacedBy(Space.l), modifier = Modifier.testTag("bauakteBoard")) {
                                Column(Modifier.weight(1f)) {
                                    HintsSection(session, b, masterLocked, onEditNotes = { editingSection = BauakteSection.SiteNotes }) { edit("texts") }
                                    SiteConditionsCard(session, b, onEditAll = { editingSection = BauakteSection.Conditions }) { edit("conditions") }
                                    SiteLocationNotice(b, session, masterLocked)
                                    Remarks(b, masterLocked, onEditText = { editingSection = BauakteSection.Remarks }) { edit("texts") }
                                    MediaStrip(session, b, viewOnly)
                                }
                                Column(Modifier.weight(1f)) {
                                    KeyData(session, b) { edit("object") }
                                    if (showsPlan) next()
                                    ContactSection(b, session)
                                    work()
                                }
                            }
                        }
                        item(key = "more") { more(6) }
                    }
                } else {
                    LazyColumn(state = listState, contentPadding = padding.content(), modifier = Modifier.testTag("bauakteDetailList")) {
                        item(key = "head") { head() }
                        item(key = "hints") { HintsSection(session, b, masterLocked, onEditNotes = { editingSection = BauakteSection.SiteNotes }) { edit("texts") } }
                        item(key = "keyData") { KeyData(session, b) { edit("object") } }
                        item(key = "conditions") {
                            Column {
                                SiteConditionsCard(session, b, onEditAll = { editingSection = BauakteSection.Conditions }) { edit("conditions") }
                                SiteLocationNotice(b, session, masterLocked)
                            }
                        }
                        item(key = "remarks") { Remarks(b, masterLocked, onEditText = { editingSection = BauakteSection.Remarks }) { edit("texts") } }
                        if (showsPlan && today) item(key = "next") { next() }
                        item(key = "contacts") { ContactSection(b, session) }
                        item(key = "media") { MediaStrip(session, b, viewOnly) }
                        item(key = "tasks") { work() }
                        if (showsPlan && !today) item(key = "next") { next() }
                        item(key = "more") { more(3) }
                    }
                }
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

/** Ab dieser Breite stehen die Abschnitte der Bauakte in zwei Spalten. */
private val BoardWidth = 720.dp

/**
 * Kopf als Karte: Nummer, Bauvorhaben, Adresse und Status, rechts der Weg zur Karten-App; darunter Route, Anrufen, Chat, Foto,
 * Tagesbericht und Material. Was nicht geht (Modul aus, kein Recht), entfällt.
 */
@Composable
private fun HeadCard(b: Bauakte, session: Session, locked: Boolean, onPhoto: (() -> Unit)?, onEditAddress: (() -> Unit)?) {
    val context = LocalContext.current
    val nav = LocalNav.current
    var statusMenu by remember { mutableStateOf(false) }
    val hasPlace = b.addressLine != null || b.hasLocation
    val showMap: () -> Unit = {
        val lat = b.latitude
        val lon = b.longitude
        if (lat != null && lon != null) Links.showOnMap(context, lat, lon, b.title) else Links.route(context, b.addressLine)
    }
    SectionCard(Modifier.testTag("siteCard")) {
        Row(Modifier.fillMaxWidth().height(IntrinsicSize.Min)) {
            Column(Modifier.weight(1f).padding(start = 15.dp, end = 12.dp, top = 12.dp, bottom = 10.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(b.number ?: "Neu, noch ohne Nummer", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
                Text(b.title, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold, modifier = Modifier.testTag("bauakteTitle"))
                // Antippen ändert die Adresse (mit Recht); ohne Adresse „Adresse fehlt“ in Warnfarbe.
                Text(b.addressLine ?: "Adresse fehlt", style = MaterialTheme.typography.bodyMedium,
                    color = if (b.addressLine == null) tones.warning else tones.textSecondary,
                    modifier = Modifier.then(if (onEditAddress != null) Modifier.clickable(onClickLabel = "Baustellenadresse bearbeiten", onClick = onEditAddress) else Modifier)
                        .testTag("bauakteAddress"))
                Row(Modifier.padding(top = 6.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Box {
                        PhaseChip(b.phase, modifier = Modifier.clip(RoundedCornerShape(BadgeRadius))
                            .clickable(enabled = !locked, onClickLabel = "Status ändern") { statusMenu = true }.testTag("phaseChip"), dropDown = !locked)
                        PhaseMenu(statusMenu, { statusMenu = false }, b, session)
                    }
                    SyncMark(b.syncState)
                }
                // Wunsch des Kunden, sofern er nicht schon bei den Wichtigsten Angaben steht.
                val desiredInKeyFacts = remember(b.id) { session.service.schema("bauakte")?.keyFieldList().orEmpty().any { it.key == "desiredDate" } }
                if (!desiredInKeyFacts) de.estrichone.core.SiteConditionLines.desiredDateText(b.project)?.let {
                    Secondary("Wunschtermin $it", Modifier.padding(top = 4.dp).testTag("desiredDate"))
                }
                if (b.status == BauakteStatus.Cancelled && b.cancellationReason != null) Secondary("Storniert: ${b.cancellationReason}", Modifier.padding(top = 4.dp))
                if (b.phase == BauaktePhase.Review) Secondary(b.reviewReason ?: "Bitte prüfen und abschließen.", Modifier.padding(top = 4.dp))
            }
            if (hasPlace) Column(Modifier.width(96.dp).fillMaxHeight().background(tones.infoSoft).clickable(onClickLabel = "Karten-App öffnen", onClick = showMap)
                .semantics(mergeDescendants = true) {}.testTag("siteMap"), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
                Icon(Icons.Filled.Place, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(34.dp))
                BarFontScale { Text("Karte öffnen", style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, color = MaterialTheme.colorScheme.primary,
                    textAlign = androidx.compose.ui.text.style.TextAlign.Center, modifier = Modifier.padding(top = 4.dp, start = 4.dp, end = 4.dp)) }
            }
        }
        RowDivider()
        HeadActions(b, session, onPhoto)
        // Dokumente der Bauakte (Pläne, Lieferscheine, Protokolle) mit einem Tipp.
        val documents by session.local(b.id) { session.service.documents(b.id).size }
        RowDivider()
        Row(Modifier.fillMaxWidth().heightIn(min = 48.dp).clickable(role = androidx.compose.ui.semantics.Role.Button) { nav.push(Route.Area(b.id, AreaKind.Documents)) }
            .padding(horizontal = 15.dp).testTag("bauakteDocuments"), verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Outlined.Folder, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(24.dp))
            Text("Dokumente", style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f).padding(start = 12.dp))
            Secondary(if (documents == 0) "Keine" else "$documents")
            Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = tones.textTertiary, modifier = Modifier.size(20.dp))
        }
    }
    TransferLine(b.id, Modifier.padding(top = Space.s))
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
 * Standort der Baustelle unter den Baustellenbedingungen: Herkunft (von Hand oder aus der Baustellenadresse ermittelt), Hinweise zur automatischen Ermittlung
 * und „Standort aus Adresse übernehmen“ (online, danach Abgleich). Tippen zeigt den Standort in der Karten-App.
 */
@Composable
private fun SiteLocationNotice(b: Bauakte, session: Session, viewOnly: Boolean) {
    val scope = rememberCoroutineScope()
    val status = de.estrichone.core.SiteLocationStatus.of(b, canEdit = !viewOnly)
    var working by remember { mutableStateOf(false) }
    var message by remember(b.id) { mutableStateOf<String?>(null) }
    // Die Karte steht im Kopf; eine eigene Karte erscheint nur, wenn etwas fehlt oder zu tun ist.
    if (status.hint == null && status.action == null && message == null) return
    SectionCard(Modifier.padding(top = Space.s).testTag("siteLocation")) {
        RowItem("Standort", icon = Icons.Outlined.Place, subtitle = status.text)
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

/** Schnellzugriffe im Kopf: Route, Anrufen (bei mehreren Kontakten mit Auswahl), Chat der Baustelle, Foto, Tagesbericht, Material. */
@Composable
private fun HeadActions(b: Bauakte, session: Session, onPhoto: (() -> Unit)?) {
    val context = LocalContext.current
    val nav = LocalNav.current
    val scope = rememberCoroutineScope()
    val chat by session.chat.collectAsState()
    val callable = siteContacts(b, session).filter { it.phone != null }
    var calling by remember { mutableStateOf(false) }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val material = MaterialAccess.of(modules, permissions, cancelled = b.status == BauakteStatus.Cancelled)
    val viewOnly = LocalViewOnly.current
    val writesDiary = !viewOnly && modules.isOn(AppModules.DIARY) && de.estrichone.core.BauakteRights.orUnknown(permissions).writesDiary
    Box(Modifier.padding(horizontal = 6.dp, vertical = 8.dp)) {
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
            if (onPhoto != null) QuickAction(Icons.Outlined.PhotoCamera, "Foto", Modifier.weight(1f).testTag("bauaktePhoto"), onClick = onPhoto)
            if (writesDiary) QuickAction(Icons.Outlined.EditNote, "Bericht", Modifier.weight(1f).testTag("bauakteDiary"), clickLabel = "Tagesbericht schreiben") {
                nav.captureTask = CaptureRequest(SiteTask.Diary, b.id)
            }
            // Materialbedarf der Baustelle im Vollbild (Modul „Bestellungen“): mit Recht zum Anfordern die Eingabe, sonst der Stand.
            if (material.canSee) QuickAction(Icons.Outlined.Inventory2, "Material", Modifier.weight(1f).testTag("bauakteMaterial")) {
                nav.push(Route.Material(b.id, focus = material.offersRequest && !viewOnly))
            }
        }
    }
}

/**
 * Heute bzw. nächster Termin auf dieser Baustelle: Uhrzeit links in Blau, daneben Tätigkeit, Kolonne mit Besetzung und Geräte. Aus der
 * eigenen Planung der Woche ([own]); Planer sehen mit [planned] den nächsten Einsatz jeder Kolonne und darunter die Aktionen zur Planung.
 */
@Composable
private fun NextAppointment(planned: SiteAppointment?, own: PlannedJob?, onPlan: (() -> Unit)?, onStaff: () -> Unit, onMove: (SiteAppointment) -> Unit) {
    val today = remember { LocalDate.now(Dates.zone) }
    // Der frühere von beiden: der Einsatz aus dem Tagesplan (alle Kolonnen) bzw. der eigene.
    val fromPlan = planned?.takeIf { own == null || it.day + (it.stop.startTime ?: "99") <= own.day + (own.startTime ?: "99") }
    val day = fromPlan?.day ?: own?.day
    SectionHeader(if (day == today.toString()) "Heute auf der Baustelle" else "Nächster Termin")
    SectionCard {
        if (fromPlan == null && own == null) {
            RowItem(if (onPlan != null) "Noch nicht eingeplant" else "Kein Einsatz in den nächsten 7 Tagen geplant", icon = Icons.Filled.CalendarMonth)
        } else {
            val stop = fromPlan?.stop
            val start = Dates.clock(stop?.startTime ?: own?.startTime)
            val end = stop?.endText ?: Dates.clock(own?.endTime)
            val crew = if (fromPlan != null && stop != null) {
                fromPlan.crewLine ?: de.estrichone.core.PersonName.list(stop.people.map { it.name })
            } else {
                listOfNotNull(own?.crewName, own?.people?.let { people -> de.estrichone.core.PersonName.list(people.map { it.name }) }?.ifEmpty { null }).joinToString(": ")
            }
            val resources = if (stop != null) stop.resources.joinToString(", ") { it.name } else own?.resources?.joinToString(", ") { it.name }.orEmpty()
            val notes = if (stop != null) stop.notes else own?.notes
            Column(Modifier.fillMaxWidth().padding(horizontal = 15.dp, vertical = 12.dp).semantics(mergeDescendants = true) {}.testTag("nextAppointment")) {
                if (day != today.toString() && day != null) Text(SiteList.appointmentText(day, null, today), style = MaterialTheme.typography.titleSmall,
                    color = MaterialTheme.colorScheme.primary, modifier = Modifier.padding(bottom = 4.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                    if (start != null) Text(start, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary)
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(stop?.activity ?: own?.activity.orEmpty(), style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                        listOf(end?.let { "bis $it" }.orEmpty(), crew, resources, notes.orEmpty()).filter { it.isNotBlank() }.forEach { Secondary(it) }
                    }
                }
            }
        }
        if (onPlan != null) {
            RowDivider()
            // Gleich breite Aktionen mit Symbol über einzeiliger Beschriftung (ActionButtonRow, wie die Schnellaktionen im Kopf).
            ActionButtonRow(
                listOfNotNull(
                    RowAction(Icons.Filled.EventAvailable, "Einplanen", "bauakteNextPlan",
                        if (planned == null && own == null) "Einsatz einplanen" else "Weiteren Einsatz einplanen", onPlan),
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

/** Bemerkungen (description der Bauakte); ohne Text entfällt der Abschnitt (Menü „Bemerkungen hinzufügen“). */
@Composable
private fun Remarks(b: Bauakte, locked: Boolean, onEditText: () -> Unit, onEdit: () -> Unit) {
    val text = b.description?.trim()?.takeIf { it.isNotEmpty() }
    if (text == null && b.originNote == null) return
    SectionHeader(de.estrichone.core.FreeText.REMARKS_LABEL, action = if (locked) null else "Bearbeiten", onAction = onEdit)
    SectionCard(Modifier.testTag("remarks")) {
        // Fester Hinweis (aus Anfrage übernommen): immer sichtbar, nicht änderbar.
        b.originNote?.let { OriginNoteRow(it, Modifier.padding(horizontal = 15.dp, vertical = 12.dp)) }
        if (text != null && b.originNote != null) RowDivider()
        if (text != null) Row(Modifier.fillMaxWidth().padding(end = if (locked) 0.dp else 8.dp), verticalAlignment = Alignment.CenterVertically) {
            LongText(text, Modifier.weight(1f).padding(horizontal = 15.dp, vertical = 12.dp))
            if (!locked) EditPencil(de.estrichone.core.FreeText.REMARKS_LABEL, onEditText)
        }
    }
}

/** Ein Hinweis mit Überschrift; [onOpen] führt zur Quelle (Bautagebuch, Notizen). */
private data class Hint(val id: String, val title: String, val text: String, val onOpen: (() -> Unit)? = null)

/** „Schlüssel: beim Nachbarn“ als Überschrift mit Text, sonst „Hinweis“. */
private fun titledHint(text: String): Pair<String, String> {
    val colon = text.indexOf(':')
    if (colon <= 0) return "Hinweis" to text
    val title = text.take(colon).trim()
    val rest = text.drop(colon + 1)
    val fits = rest.startsWith(" ") && title.split(" ").size in 1..3 && title.length <= 24 && title.all { it.isLetter() || it == ' ' || it == '-' }
    return if (fits) title to rest.trim() else "Hinweis" to text
}

/**
 * Alle Hinweise in einer hinterlegten Karte: „Hinweise und Zugang“ Punkt für Punkt, weitere Freitexte des
 * Büros, „Noch zu tun“ aus dem letzten Tagesbericht und angeheftete Notizen. Ohne Text entfällt der Abschnitt.
 */
@Composable
private fun HintsSection(session: Session, b: Bauakte, locked: Boolean, onEditNotes: () -> Unit, onEdit: () -> Unit) {
    val nav = LocalNav.current
    val schema = remember(b.id) { session.service.schema("bauakte") }
    val pinned by session.local(b.id) { session.service.notes(b.id).filter { it.isPinned } }
    val diary by session.local(b.id) { de.estrichone.core.DiaryJournal.latestOpenTasks(session.service.diary(b.id)) }
    val hints = buildList {
        de.estrichone.core.OnSiteBoard.siteNotePoints(b.siteNotesAndAccess).forEach { point ->
            val (title, text) = point.label?.let { it to point.text } ?: titledHint(point.text)
            add(Hint("note-${point.id}", title, text))
        }
        de.estrichone.core.FreeText.blocks(b, schema).filter { it.key != "siteNotes" && it.key != "description" }
            .forEach { add(Hint("text-${it.key}", it.label, de.estrichone.core.FreeText.withoutBullets(it.text))) }
        diary?.let { entry ->
            entry.journal.openTasks?.trim()?.takeIf { it.isNotEmpty() }?.let { text ->
                add(Hint("openTasks", entry.day?.let { "Noch zu tun laut Tagesbericht vom ${Dates.date(it)}" } ?: "Noch zu tun", text) { nav.push(Route.Area(b.id, AreaKind.Diary)) })
            }
        }
        pinned.forEach { note -> add(Hint("pinned-${note.id}", "Angeheftete Notiz", note.text) { nav.push(Route.Area(b.id, AreaKind.Notes)) }) }
    }
    if (hints.isNotEmpty()) {
        SectionHeader(de.estrichone.core.FreeText.SITE_NOTES_LABEL, action = if (locked) null else "Bearbeiten", onAction = onEdit)
        val shape = RoundedCornerShape(CardRadius)
        Column(Modifier.fillMaxWidth().clip(shape).background(tones.hint).border(1.dp, tones.hintBorder, shape).testTag("siteNotesAccess")) {
            hints.forEachIndexed { index, hint ->
                if (index > 0) HorizontalDivider(color = tones.hintBorder)
                // Der Stift ändert nur „Hinweise und Zugang“; andere Hinweise werden an ihrer Quelle gepflegt.
                val editable = !locked && hint.id.startsWith("note-")
                Row(Modifier.fillMaxWidth().then(if (hint.onOpen != null) Modifier.clickable(onClick = hint.onOpen) else Modifier)
                    .padding(start = 15.dp, end = if (editable) 8.dp else 15.dp).testTag("hint-${hint.id}"), verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f).padding(vertical = 9.dp)) {
                        Text(hint.title, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
                        LongText(hint.text, color = tones.textSecondary)
                    }
                    if (editable) EditPencil(hint.title, onEditNotes)
                }
            }
        }
    }
    InitialInspectionHint(session, b)
}

/** Freitext mit antippbaren Telefonnummern, Adressen und Links; lange Texte sind zunächst gekürzt. */
@Composable
private fun LongText(text: String, modifier: Modifier = Modifier, color: Color = Color.Unspecified) {
    var expanded by remember(text) { mutableStateOf(false) }
    val isLong = text.length > 420 || text.lines().size > de.estrichone.core.FreeText.COLLAPSED_LINES
    val linkStyle = androidx.compose.ui.text.TextLinkStyles(androidx.compose.ui.text.SpanStyle(color = MaterialTheme.colorScheme.primary))
    val linked = remember(text, linkStyle) {
        androidx.compose.ui.text.buildAnnotatedString {
            de.estrichone.core.FreeText.segments(de.estrichone.core.FreeText.withoutBullets(text)).forEach { part ->
                val target = part.target
                if (target == null) append(part.text)
                else withLink(androidx.compose.ui.text.LinkAnnotation.Url(target, linkStyle)) { append(part.text) }
            }
        }
    }
    Column(modifier) {
        Text(linked, style = MaterialTheme.typography.bodyMedium, color = color,
            maxLines = if (expanded || !isLong) Int.MAX_VALUE else de.estrichone.core.FreeText.COLLAPSED_LINES, overflow = TextOverflow.Ellipsis)
        if (isLong) TextButton(onClick = { expanded = !expanded }, contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 0.dp),
            modifier = Modifier.heightIn(min = 48.dp)) { Text(if (expanded) "Weniger anzeigen" else "Mehr anzeigen") }
    }
}

/**
 * Wichtigste Angaben: die vom Büro gewählten Felder (bis zu zehn, feste Reihenfolge, auch ohne Wert), kurze Werte zu zweit nebeneinander;
 * darunter die Räume und „Alle Basisdaten“. „Bearbeiten“ öffnet die Seite mit allen Angaben, Antippen ändert nur diese Angabe.
 */
@Composable
private fun KeyData(session: Session, b: Bauakte, onEdit: () -> Unit) {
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
    SectionHeader("Wichtigste Angaben", action = if (viewOnlyFacts) null else "Bearbeiten", onAction = onEdit)
    val single = androidx.compose.ui.platform.LocalDensity.current.fontScale >= 1.3f
    SectionCard(Modifier.testTag("keyFacts")) {
        if (facts.isEmpty() && rest.isEmpty() && roomsText == null) {
            RowItem("Basisdaten erfassen", titleColor = MaterialTheme.colorScheme.primary, onClick = { nav.push(Route.Basics(b.id)) })
        }
        factRows(facts.map { it.second.orEmpty() }, single).forEachIndexed { index, row ->
            if (index > 0) RowDivider()
            Row(Modifier.fillMaxWidth().height(IntrinsicSize.Min)) {
                row.forEachIndexed { column, item ->
                    if (column > 0) Box(Modifier.width(1.dp).fillMaxHeight().background(tones.separator))
                    val (field, value) = facts[item]
                    FactCell(field.label, value, Modifier.weight(1f).fillMaxHeight(), onClick = if (viewOnlyFacts) null else ({ quickField = field }))
                }
            }
        }
        roomsText?.let {
            if (facts.isNotEmpty()) RowDivider()
            RowItem("Räume und Flächen", icon = AreaKind.Rooms.icon, subtitle = it, showChevron = true, onClick = { nav.push(Route.Area(b.id, AreaKind.Rooms)) })
        }
        if (schema != null && all.isNotEmpty()) {
            if (facts.isNotEmpty() || roomsText != null) RowDivider()
            RowItem("Alle Basisdaten", icon = Icons.AutoMirrored.Outlined.ListAlt, subtitle = if (all.size == 1) "1 Angabe" else "${all.size} Angaben", modifier = Modifier.testTag("allBasics"),
                onClick = { expanded = !expanded }, trailing = {
                    Icon(if (expanded) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, if (expanded) "Zuklappen" else "Aufklappen", tint = tones.textTertiary)
                })
            if (expanded) all.forEach { (_, label, value) ->
                RowDivider()
                FactCell(label, value, Modifier.fillMaxWidth(), onClick = null)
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

/** Zeilen der Wichtigsten Angaben: kurze Werte zu zweit, lange allein; die Reihenfolge bleibt, soweit es aufgeht. */
private fun factRows(values: List<String>, single: Boolean): List<List<Int>> {
    if (single) return values.indices.map { listOf(it) }
    val rows = mutableListOf<List<Int>>()
    var open: Int? = null
    values.forEachIndexed { index, value ->
        val waiting = open
        when {
            value.length > 22 -> rows += listOf(index)
            waiting != null -> { rows += listOf(waiting, index); open = null }
            else -> open = index
        }
    }
    open?.let { rows += listOf(it) }
    return rows
}

/** Eine Angabe: Bezeichnung klein, darunter der Wert. */
@Composable
private fun FactCell(label: String, value: String?, modifier: Modifier, onClick: (() -> Unit)?) {
    val shown = value?.takeIf { it.isNotBlank() }
    Box(modifier.then(if (onClick != null) Modifier.clickable(onClickLabel = "$label ändern", onClick = onClick) else Modifier)
        .heightIn(min = 55.dp).semantics(mergeDescendants = true) {}) {
        Column(Modifier.padding(horizontal = 15.dp, vertical = 9.dp), verticalArrangement = Arrangement.spacedBy(1.dp)) {
            Text(label, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, modifier = Modifier.padding(end = if (onClick == null) 0.dp else 18.dp))
            Text(shown ?: "Keine Angabe", style = MaterialTheme.typography.bodyMedium, fontWeight = if (shown == null) FontWeight.Normal else FontWeight.SemiBold,
                color = if (shown == null) tones.textTertiary else MaterialTheme.colorScheme.onSurface)
        }
        if (onClick != null) Box(Modifier.align(Alignment.TopEnd).padding(7.dp)) { EditMark(22.dp) }
    }
}

/**
 * Baustellenbedingungen ([de.estrichone.core.OnSiteBoard.conditionPoints]): Zugang zum Gebäude, Anlieferung, Mischplatz mit Fotos, Wasser, Strom
 * und Restsand, immer vollständig; was fehlt, steht als „Nicht erfasst“ da. Der Stift ändert eine Angabe, „Bearbeiten“ öffnet alle.
 */
@Composable
private fun SiteConditionsCard(session: Session, b: Bauakte, onEditAll: () -> Unit, onEdit: () -> Unit) {
    val schema = remember(b.id) { session.service.schema("bauakte") }
    val lists = remember(b.id) { session.service.valueLists() }
    val locked = LocalMasterLocked.current
    var quickField by remember(b.id) { mutableStateOf<de.estrichone.core.FormField?>(null) }
    quickField?.let { field -> QuickFieldDialog(b.id, field) { quickField = null } }
    val points = de.estrichone.core.OnSiteBoard.conditionPoints(de.estrichone.core.SiteConditionLines.allLines(b.project, lists))
    val mixing = schema?.fields.orEmpty().firstOrNull { it.key == "mixingSite" && it.photoKey != null }
    val ids = mixing?.photoKey?.let { key -> (b.project[key] as? kotlinx.serialization.json.JsonArray)?.mapNotNull { (it as? kotlinx.serialization.json.JsonPrimitive)?.content } }.orEmpty()
    SectionHeader("Baustellenbedingungen", action = if (locked) null else "Bearbeiten", onAction = onEdit)
    SiteConditionRows(points, Modifier.testTag("siteConditions"), showsFooter = mixing != null && ids.isNotEmpty(), onEdit = if (locked) null else ({ point ->
        // Führt das Büro kein eigenes Feld dafür, öffnen sich alle Baustellenbedingungen.
        val field = schema?.fields.orEmpty().firstOrNull { it.key == de.estrichone.core.SiteConditionLines.fieldKey(point.id) }
        if (field != null) quickField = field else onEditAll()
    })) {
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
/** „Mehr zur Baustelle“: alle Bereiche, Lexware Office, Planung und E-Mail als Kacheln. */
@Composable
private fun MoreTiles(session: Session, b: Bauakte, columns: Int, lexware: BauakteLexware?, onLexwareChanged: () -> Unit, onPlan: (() -> Unit)?, onStaff: () -> Unit,
                      onMail: (() -> Unit)?) {
    val nav = LocalNav.current
    val openTasks by session.local(b.id) { session.service.tasks(b.id).count { it.isOpen } }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    var showsLexware by remember(b.id) { mutableStateOf(false) }
    val tiles = buildList<@Composable (Modifier) -> Unit> {
        listOf(AreaKind.Photos to "Fotos", AreaKind.Documents to "Dokumente", AreaKind.Tasks to "Aufgaben", AreaKind.Diary to "Bautagebuch", AreaKind.Rooms to "Räume",
            AreaKind.InitialInspection to "Erstbegehung", AreaKind.Protocols to "Abnahme", AreaKind.Contacts to "Kontakte", AreaKind.Notes to "Notizen")
            .filter { it.first.isAvailable(modules) }.forEach { (area, title) ->
                add { modifier ->
                    SmallTile(title, area.icon, area.tone, modifier.testTag("area-${area.name}"), badge = if (area == AreaKind.Tasks) openTasks else 0) { nav.push(Route.Area(b.id, area)) }
                }
            }
        if (Lexware.visible(modules, permissions) && lexware != null && (lexware.contact != null || lexware.canAssign)) {
            add { modifier -> SmallTile("Lexware", Icons.Outlined.Description, Tone.Green, modifier.testTag("lexwareEntry")) { showsLexware = true } }
        }
        if (onPlan != null) {
            add { modifier -> SmallTile("Einplanen", Icons.Filled.EventAvailable, Tone.Turquoise, modifier.testTag("planBauakteTile"), onClick = onPlan) }
            add { modifier -> SmallTile("Mitarbeiter", Icons.Filled.PersonAdd, Tone.Turquoise, modifier.testTag("staffBauakteTile"), onClick = onStaff) }
        }
        if (onMail != null) add { modifier -> SmallTile("E-Mail", Icons.Outlined.Email, Tone.Blue, modifier.testTag("customerMailTile"), onClick = onMail) }
    }
    SectionHeader("Mehr zur Baustelle")
    TileGrid(tiles, columns)
    if (showsLexware && lexware != null) LexwareSheet(session, b, lexware, onLexwareChanged) { showsLexware = false }
}

/** Kontakte: die ersten drei direkt mit Rolle und Anruf (Ansprechpartner vor Ort, Kunde, dann Beteiligte), der Rest unter „Alle anzeigen“. */
@Composable
private fun ContactSection(b: Bauakte, session: Session) {
    val context = LocalContext.current
    val nav = LocalNav.current
    val contacts = siteContacts(b, session)
    SectionHeader("Kontakte", action = "Alle anzeigen", onAction = { nav.push(Route.Area(b.id, AreaKind.Contacts)) })
    SectionCard(Modifier.testTag("contacts")) {
        if (contacts.isEmpty()) RowItem("Keine Kontakte hinterlegt", icon = Icons.Outlined.Contacts, iconTint = tones.textSecondary)
        contacts.take(3).forEachIndexed { index, contact ->
            if (index > 0) RowDivider()
            RowItem(contact.name, icon = contact.icon, subtitle = contact.role, onClick = contact.open, trailing = {
                contact.phone?.let { phone -> CircleAction(Icons.Filled.Phone, "${contact.name} anrufen", { Links.call(context, phone) }) }
            })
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
                EmptyState(Icons.Outlined.Folder, if (tried) "Bauakte nicht verfügbar" else "Bauakte wird geladen",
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
