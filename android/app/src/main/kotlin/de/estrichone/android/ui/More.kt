package de.estrichone.android.ui

import androidx.compose.material.icons.filled.ManageAccounts
import androidx.compose.material.icons.filled.CloudUpload
import de.estrichone.core.TransferStatus
import de.estrichone.core.retryUpload
import android.os.Build
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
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
import androidx.compose.material.icons.filled.Groups
import androidx.compose.material.icons.automirrored.filled.Logout
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Apartment
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.DeleteForever
import androidx.compose.material.icons.filled.DirectionsCar
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.Fingerprint
import androidx.compose.material.icons.filled.Inbox
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.Notifications
import androidx.compose.material.icons.filled.Palette
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PlayCircle
import androidx.compose.material.icons.filled.Sync
import androidx.compose.material.icons.filled.SwitchAccount
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material.icons.outlined.EventAvailable
import androidx.compose.material.icons.outlined.LocalGasStation
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.Devices
import androidx.compose.material.icons.outlined.Forum
import androidx.compose.material.icons.outlined.Inbox
import androidx.compose.material.icons.outlined.MarkEmailRead
import androidx.compose.material.icons.outlined.ReportProblem
import androidx.compose.material.icons.outlined.SupportAgent
import androidx.compose.material.icons.outlined.TouchApp
import androidx.compose.ui.platform.testTag
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Switch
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
import androidx.compose.foundation.layout.heightIn
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.android.BuildConfig
import de.estrichone.android.support.Links
import de.estrichone.core.AppModules
import de.estrichone.core.ApiDate
import de.estrichone.core.Dates
import de.estrichone.core.DispatchDesk
import de.estrichone.core.InboxNotification
import de.estrichone.core.LockDelay
import de.estrichone.core.NotificationInbox
import de.estrichone.core.SyncOutcome
import de.estrichone.core.WorkItemKind
import de.estrichone.core.deleteNotification
import de.estrichone.core.markAllNotificationsRead
import de.estrichone.core.markNotificationRead
import de.estrichone.core.notificationPreferences
import de.estrichone.core.notifications
import de.estrichone.core.saveNotificationPreference
import de.estrichone.core.myTeamsCrewChats
import de.estrichone.core.sessions
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

@Composable
fun MoreScreen() {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val status by session.status.collectAsState()
    val chat by session.chat.collectAsState()
    val teams by session.teams.collectAsState()
    val context = androidx.compose.ui.platform.LocalContext.current
    // Teams-Chats der eigenen Kolonnen (nur mit Teams-Anbindung).
    val crewChats by produceState(emptyList<de.estrichone.core.TeamsCrewChat>(), teams?.available) {
        value = if (teams?.available == true) runCatching { withContext(Dispatchers.IO) { session.api.myTeamsCrewChats() } }.getOrDefault(emptyList()) else emptyList()
    }
    val unread by session.unreadNotifications.collectAsState()
    val unreadTickets by session.unreadTickets.collectAsState()
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    var confirmReset by remember { mutableStateOf(false) }
    var confirmSignOut by remember { mutableStateOf(false) }
    ScreenScaffold("Mehr", root = true) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            item {
                SectionCard {
                    Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically) {
                        Avatar(de.estrichone.core.initials(session.user.displayName), 60.dp)
                        Spacer(Modifier.width(14.dp))
                        Column {
                            Text(session.user.displayName, style = MaterialTheme.typography.titleLarge)
                            Secondary("${session.user.userName}, ${if (session.isDemo) "Telefon von Max" else session.deviceName}${if (session.isPool) ", Poolgerät" else ""}")
                        }
                    }
                    RowDivider(16.dp)
                    RowItem("Synchronisation", icon = Icons.Filled.Sync, value = status.shortText, showChevron = true, onClick = { nav.push(Route.Sync) })
                }
            }
            item { GroupLabel("Kommunikation") }
            item {
                SectionCard {
                    if (chat?.isAvailable == true) {
                        RowItem(if (chat?.readOnly == true) "Chat-Archiv" else "Chat", icon = Icons.Outlined.Forum, showChevron = true,
                            onClick = { nav.openChat() }, trailing = { CountBadge(chat?.unreadCount ?: 0) })
                        RowDivider()
                    }
                    // Microsoft Teams (Modus „Teams“ oder „beides“): öffnet die Teams-App; dazu die Teams-Chats der eigenen Kolonnen.
                    teams?.takeIf { it.available }?.let { teamsStatus ->
                        RowItem("Microsoft Teams", icon = Icons.Filled.Groups, value = teamsStatus.siteTeamName, showChevron = true,
                            onClick = { if (!Links.teams(context, teamsStatus.homeTargets)) model.error("Microsoft Teams lässt sich auf diesem Gerät nicht öffnen.") })
                        RowDivider()
                        crewChats.forEach { crewChat ->
                            RowItem(crewChat.title, icon = Icons.Filled.Groups, value = "Teams-Chat", showChevron = true,
                                onClick = { if (!Links.teams(context, crewChat.targets)) model.error("Microsoft Teams lässt sich auf diesem Gerät nicht öffnen.") })
                            RowDivider()
                        }
                    }
                    RowItem("Benachrichtigungen", icon = Icons.Outlined.Inbox, showChevron = true, onClick = { nav.push(Route.Inbox) }, trailing = { CountBadge(unread) })
                }
            }
            // Planung: Planer (Recht zur Planung) öffnen hier die Disposition, alle anderen „Wer fährt wohin“; dazu Meine Woche.
            val calendar = modules.isOn(AppModules.CALENDAR) && ("calendar.read" in permissions || "planning.read" in permissions)
            if (modules.isOn(AppModules.PLANNING) || calendar) {
                val planner = DispatchDesk.PERMISSION_MANAGE in permissions
                val planning = modules.isOn(AppModules.PLANNING)
                item { GroupLabel("Planung") }
                item {
                    SectionCard {
                        if (calendar) {
                            RowItem("Kalender", icon = Icons.Outlined.CalendarMonth, subtitle = "Termine, Baustellenplanung einblendbar", showChevron = true,
                                onClick = { nav.push(Route.Calendar()) })
                            if (planning) RowDivider()
                        }
                        if (planning) {
                        RowItem(if (planner) "Disposition" else "Wer fährt wohin", icon = Icons.Filled.DirectionsCar,
                            subtitle = if (planner) "Wer fährt wohin, zuweisen, tauschen, freigeben" else null, showChevron = true,
                            onClick = { nav.push(Route.Dispatch()) })
                        if (planner) {
                            RowDivider()
                            RowItem("Tagesbesetzung", icon = Icons.Filled.ManageAccounts, subtitle = "Personen je Tag den Einsätzen zuteilen", showChevron = true,
                                onClick = { nav.push(Route.Staffing()) })
                        }
                        RowDivider()
                        RowItem("Meine Woche", icon = Icons.Outlined.CalendarMonth, showChevron = true, onClick = { nav.push(Route.Week) })
                        }
                    }
                }
            }
            // Systemeinstellungen › Module: Einträge abgeschalteter Module erscheinen nicht. Meine Aufgaben steht auf „Heute“.
            val fuel = modules.isOn(AppModules.FUEL) && "fuel.record" in permissions
            if (modules.isOn(AppModules.ABSENCE) || modules.isOn(AppModules.HELPDESK) || fuel) {
                item { GroupLabel("Service") }
                item {
                    SectionCard {
                        if (modules.isOn(AppModules.ABSENCE)) {
                            RowItem("Urlaub und Abwesenheit", icon = Icons.Outlined.EventAvailable, showChevron = true, onClick = { nav.push(Route.Absences) })
                        }
                        if (fuel) {
                            if (modules.isOn(AppModules.ABSENCE)) RowDivider()
                            RowItem("Tankbelege", icon = Icons.Outlined.LocalGasStation, showChevron = true, onClick = { nav.push(Route.FuelReceipts) })
                        }
                        if (modules.isOn(AppModules.HELPDESK)) {
                            if (modules.isOn(AppModules.ABSENCE) || fuel) RowDivider()
                            RowItem(if ("helpdesk.agent" in permissions) "IT-Service/Helpdesk (Tickets bearbeiten)" else "IT-Service/Helpdesk",
                                icon = Icons.Outlined.SupportAgent, showChevron = true, onClick = { nav.push(Route.Helpdesk) },
                                trailing = { CountBadge(unreadTickets) })
                            RowDivider()
                            RowItem("Problem melden", icon = Icons.Outlined.ReportProblem, onClick = { nav.push(Route.ReportProblem) })
                        }
                    }
                }
            }
            item { GroupLabel("Einstellungen") }
            item {
                SectionCard {
                    val simple = session.user.id in model.simpleView.collectAsState().value
                    RowItem("Einfache Ansicht", icon = Icons.Outlined.TouchApp, subtitle = "Größere Schrift und auf Heute nur das Wichtigste mit großen Knöpfen",
                        onClick = { model.setSimpleView(session.user.id, !simple) },
                        trailing = { Switch(simple, { model.setSimpleView(session.user.id, it) }, Modifier.testTag("simpleViewSwitch")) })
                    RowDivider()
                    RowItem("Sicherheit und Sperre", icon = Icons.Filled.Lock, showChevron = true, onClick = { nav.push(Route.Security) })
                    RowDivider()
                    RowItem("Mitteilungen", icon = Icons.Filled.Notifications, showChevron = true, onClick = { nav.push(Route.NotificationSettings) })
                    RowDivider()
                    RowItem("Darstellung", icon = Icons.Filled.Palette, showChevron = true, onClick = { nav.push(Route.Appearance) })
                    RowDivider()
                    RowItem("Info", icon = Icons.Filled.Info, value = BuildConfig.VERSION_NAME, showChevron = true, onClick = { nav.push(Route.About) })
                }
            }
            // Demo beenden: oben links unter „Demo“ (nicht noch einmal hier).
            if (!session.isDemo) {
                item { Spacer(Modifier.height(16.dp)) }
                item {
                    SectionCard {
                        if (session.isPool) {
                            RowItem("Benutzer wechseln", icon = Icons.Filled.SwitchAccount, onClick = model::switchUser)
                            RowDivider()
                        }
                        RowItem("Abmelden", icon = Icons.AutoMirrored.Filled.Logout, iconTint = tones.danger, titleColor = tones.danger,
                            onClick = { confirmSignOut = true })
                        RowDivider()
                        RowItem("Gerät zurücksetzen", icon = Icons.Filled.DeleteForever, iconTint = tones.danger, titleColor = tones.danger,
                            subtitle = "Alle Daten und Anmeldungen von diesem Gerät löschen", onClick = { confirmReset = true })
                    }
                }
            }
        }
    }
    if (confirmSignOut) {
        val pending = !status.summary.isSettled
        ConfirmDialog("Abmelden?", if (pending) "Es sind noch ${status.summary.pendingOperations + status.summary.pendingUploads} Änderungen nicht übertragen. Sie bleiben auf dem Gerät und werden nach der nächsten Anmeldung gesendet."
            else "Die Daten bleiben verschlüsselt auf dem Gerät.", "Abmelden", model::signOut, { confirmSignOut = false })
    }
    if (confirmReset) {
        ConfirmDialog("Gerät zurücksetzen?", "Alle EstrichONE-Daten, Fotos und Anmeldungen werden von diesem Gerät gelöscht. Nicht übertragene Änderungen gehen verloren.",
            "Zurücksetzen", model::resetDevice, { confirmReset = false })
    }
}

// Synchronisation

@Composable
fun SyncScreen() {
    val session = LocalSession.current
    val scope = rememberCoroutineScope()
    val status by session.status.collectAsState()
    val rejected by session.local { session.store.rejected() }
    val transfer by session.local { TransferStatus.of(session.store) }
    ScreenScaffold("Synchronisation") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            item {
                SectionCard(padding = PaddingValues(16.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        IconTile(if (status.summary.hasProblems) Icons.Filled.ErrorOutline else Icons.Filled.CheckCircle,
                            if (status.summary.hasProblems) tones.danger else tones.success, if (status.summary.hasProblems) tones.dangerSoft else tones.successSoft, 44.dp)
                        Spacer(Modifier.width(12.dp))
                        Column(Modifier.weight(1f)) {
                            Text(when {
                                status.running -> "Wird abgeglichen …"
                                status.offline -> "Offline"
                                status.maintenanceMessage != null -> "Wartung des Servers"
                                status.summary.isSettled -> "Alles übertragen"
                                else -> "Änderungen ausstehend"
                            }, style = MaterialTheme.typography.titleMedium)
                            (transfer.failedText ?: transfer.waitingText)?.let { Text("$it.", style = MaterialTheme.typography.bodyMedium) }
                            Secondary(status.summary.lastSuccessfulSync?.let { "Letzter Abgleich ${Dates.ago(java.time.Instant.ofEpochMilli(it))}" } ?: "Noch kein Abgleich")
                        }
                    }
                    Button(onClick = { scope.launch { session.synchronize() } }, enabled = !status.running, modifier = Modifier.fillMaxWidth().padding(top = 12.dp)) {
                        Text("Jetzt abgleichen")
                    }
                }
            }
            item { GroupLabel("Warteschlange") }
            item {
                SectionCard {
                    RowItem("Änderungen", value = status.summary.pendingOperations.toString(), icon = Icons.Filled.Sync)
                    RowDivider()
                    RowItem("Fotos und Dateien", value = status.summary.pendingUploads.toString(), icon = Icons.Outlined.Devices)
                    if (status.summary.failedUploads > 0) {
                        RowDivider()
                        RowItem("Fehlgeschlagene Uploads", value = status.summary.failedUploads.toString(), icon = Icons.Filled.ErrorOutline, iconTint = tones.danger,
                            iconBackground = tones.dangerSoft, subtitle = "Werden erst nach erneutem Versuch übertragen.", trailing = {
                                TextButton(onClick = {
                                    if (session.store.retryFailedUploads() > 0) scope.launch { session.synchronize() }
                                }, enabled = !status.running) { Text("Alle erneut senden") }
                            })
                    }
                }
            }
            // Was wartet und was gescheitert ist, Datei für Datei: mit verständlichem Grund und „Erneut senden“.
            if (transfer.failed.isNotEmpty()) {
                item { GroupLabel("Nicht übertragen") }
                item {
                    SectionCard {
                        transfer.failed.forEachIndexed { index, file ->
                            if (index > 0) RowDivider()
                            RowItem("${file.kindLabel}: ${file.name}", icon = Icons.Filled.ErrorOutline, iconTint = tones.danger, iconBackground = tones.dangerSoft,
                                subtitle = listOfNotNull(file.bauakteId?.let { session.service.bauakte(it)?.title }, TransferStatus.failureText(file.errorCode)).joinToString(". "),
                                trailing = {
                                    if (file.canRetry) TextButton(onClick = { if (session.store.retryUpload(file.fileId)) scope.launch { session.synchronize() } },
                                        enabled = !status.running, modifier = Modifier.heightIn(min = 48.dp)) { Text("Erneut senden") }
                                })
                        }
                    }
                }
            }
            if (transfer.waiting.isNotEmpty()) {
                item { GroupLabel("Wartet auf Übertragung") }
                item {
                    SectionCard {
                        transfer.waiting.take(20).forEachIndexed { index, file ->
                            if (index > 0) RowDivider()
                            RowItem("${file.kindLabel}: ${file.name}", icon = Icons.Filled.CloudUpload, iconTint = tones.textSecondary, iconBackground = tones.fill,
                                subtitle = listOfNotNull(file.bauakteId?.let { session.service.bauakte(it)?.title },
                                    if (file.uploadedBytes in 1 until file.size) "${file.uploadedBytes * 100 / file.size} % gesendet" else null).joinToString(", ").ifEmpty { null })
                        }
                        if (transfer.waiting.size > 20) { RowDivider(); RowItem("und ${transfer.waiting.size - 20} weitere") }
                    }
                }
            }
            if (rejected.isNotEmpty()) {
                item { GroupLabel("Vom Server abgelehnt") }
                item {
                    SectionCard {
                        rejected.forEachIndexed { index, op ->
                            if (index > 0) RowDivider()
                            RowItem(operationLabel(op.type), icon = Icons.Filled.ErrorOutline, iconTint = tones.danger, iconBackground = tones.dangerSoft,
                                subtitle = op.errorMessage ?: op.errorCode, trailing = { TextButton(onClick = { session.store.discard(op) }) { Text("Verwerfen") } })
                        }
                    }
                }
            }
            item {
                Secondary("Erfasste Daten werden verschlüsselt auf dem Gerät gespeichert und automatisch übertragen: nach jeder Änderung, alle 2 Minuten und im Hintergrund, auch wenn die App geschlossen ist. Bauakten der Einsätze der nächsten 7 Tage werden mit ihren Dokumenten vorab geladen.",
                    Modifier.padding(16.dp))
            }
            (status.outcome as? SyncOutcome.Failed)?.let { failed -> item { Banner(failed.error.message ?: "Fehler", Icons.Filled.ErrorOutline, tones.danger, tones.dangerSoft) } }
        }
    }
}

private fun operationLabel(type: String) = when (type.substringBefore('.')) {
    "bauakte" -> "Bauakte"
    "note" -> "Notiz"
    "file" -> "Foto/Dokument"
    "workitem" -> "Aufgabe/Mangel"
    "diary" -> "Bautagebuch"
    "inspection" -> "Prüfung"
    "acceptance" -> "Abnahme"
    "room" -> "Raum"
    "contact" -> "Kunde"
    "calendarEvent" -> "Termin"
    else -> type
} + when (type.substringAfter('.')) {
    "create", "announce" -> " anlegen"
    "update", "setStatus" -> " ändern"
    "save" -> " speichern"
    "respond" -> ", Antwort auf Einladung"
    "delete" -> " löschen"
    else -> ""
}

// Sicherheit

@Composable
fun SecurityScreen() {
    val session = LocalSession.current
    val model = LocalModel.current
    val prefs = model.prefs
    var enabled by remember { mutableStateOf(prefs.lockEnabled) }
    var biometric by remember { mutableStateOf(prefs.biometricUnlock) }
    var delay by remember { mutableStateOf(LockDelay.entries.firstOrNull { it.seconds == prefs.lockDelaySeconds } ?: LockDelay.FifteenMinutes) }
    val sessionsState = rememberLoad(Unit) { session.api.sessions() }
    val sessions by sessionsState
    var changing by remember { mutableStateOf(false) }
    fun save() = model.setLock(enabled, delay, biometric)
    ScreenScaffold("Sicherheit und Sperre") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            if (session.isPool) {
                item {
                    Banner("Poolgerät: Die App sperrt beim Verlassen sofort und nach 5 Minuten ohne Bedienung. Entsperrt wird mit der persönlichen PIN.",
                        Icons.Filled.Lock, MaterialTheme.colorScheme.primary, tones.infoSoft)
                }
            } else {
                item {
                    SectionCard {
                        RowItem("App-Sperre", icon = Icons.Filled.Lock, subtitle = "Beim Öffnen mit Fingerabdruck, Gesicht oder Gerätecode entsperren",
                            trailing = { Switch(enabled, { enabled = it; save() }) })
                        if (enabled) {
                            RowDivider()
                            RowItem("Biometrie verwenden", icon = Icons.Filled.Fingerprint, subtitle = "Aus: nur Gerätecode",
                                trailing = { Switch(biometric, { biometric = it; save() }) })
                        }
                    }
                }
                if (enabled) {
                    item { GroupLabel("Sperren nach") }
                    item {
                        SectionCard {
                            LockDelay.entries.forEachIndexed { index, d ->
                                if (index > 0) RowDivider(16.dp)
                                Row(Modifier.fillMaxWidth().clickable { delay = d; save() }.padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                                    RadioButton(delay == d, { delay = d; save() })
                                    Text(d.title)
                                }
                            }
                        }
                    }
                }
            }
            if (!session.isDemo) {
                item { GroupLabel("Konto") }
                item { SectionCard { RowItem("Passwort ändern", icon = Icons.Filled.Lock, showChevron = true, onClick = { changing = true }) } }
            }
            item { GroupLabel("Angemeldete Geräte und Browser") }
            item {
                LoadView(sessions, onRetry = { sessionsState.value = Load.Loading }, screen = "Sicherheit") {
                    SectionCard {
                        (sessions as Load.Done).value.forEachIndexed { index, s ->
                            if (index > 0) RowDivider()
                            RowItem(s.clientName ?: s.client, icon = Icons.Outlined.Devices,
                                subtitle = listOfNotNull(if (s.current) "Dieses Gerät" else null, if (s.deviceBound) "an Gerät gebunden" else null,
                                    ApiDate.parse(s.lastSeenAt)?.let { "zuletzt ${Dates.ago(it)}" }).joinToString(", "))
                        }
                    }
                }
            }
            item {
                Secondary("Die Anmeldung ist an dieses Gerät gebunden (Schlüssel im Android Keystore). Daten und Fotos liegen verschlüsselt auf dem Gerät. " +
                    "Die Zwei-Faktor-Anmeldung richten Sie in der Weboberfläche unter „Mein Konto“ ein.", Modifier.padding(16.dp))
            }
        }
    }
    if (changing) ChangePasswordSheet { changing = false }
}

/** Eigenes Passwort ändern (wie ChangePasswordView auf iOS). */
@Composable
private fun ChangePasswordSheet(onDismiss: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    var current by remember { mutableStateOf("") }
    var new by remember { mutableStateOf("") }
    var repeated by remember { mutableStateOf("") }
    FormSheet("Passwort ändern", null, onDismiss, save = "Ändern", canSave = current.isNotBlank() && new.length >= 8 && new == repeated, onSave = {
        scope.launch {
            val result = attempt { session.api.changePassword(current, new) }
            if (result is Load.Done) model.message("Passwort geändert.") else model.error((result as? Load.Failed)?.message ?: "Nicht geändert.")
        }
    }) {
        val hidden = androidx.compose.ui.text.input.PasswordVisualTransformation()
        OutlinedTextField(current, { current = it }, label = { Text("Aktuelles Passwort") }, singleLine = true, visualTransformation = hidden, modifier = Modifier.fillMaxWidth())
        OutlinedTextField(new, { new = it }, label = { Text("Neues Passwort") }, singleLine = true, visualTransformation = hidden, modifier = Modifier.fillMaxWidth())
        OutlinedTextField(repeated, { repeated = it }, label = { Text("Neues Passwort wiederholen") }, singleLine = true, visualTransformation = hidden,
            modifier = Modifier.fillMaxWidth(), isError = repeated.isNotEmpty() && repeated != new)
        Secondary("Mindestens 12 Zeichen. Andere Geräte bleiben angemeldet.")
    }
}

@Composable
fun NotificationSettingsScreen() {
    val session = LocalSession.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var prefs by remember { mutableStateOf<Load<de.estrichone.core.NotificationPreferences>>(Load.Loading) }
    LaunchedEffect(Unit) { prefs = attempt { session.api.notificationPreferences() } }
    ScreenScaffold("Mitteilungen") { padding ->
        LoadView(prefs, onRetry = { scope.launch { prefs = attempt { session.api.notificationPreferences() } } }, screen = "Mitteilungen") {
            val items = (prefs as Load.Done).value.items
            LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
                item {
                    Banner("Ohne Google-Push fragt die App das Postfach regelmäßig ab und zeigt neue Benachrichtigungen als Mitteilung.",
                        Icons.Filled.Info, MaterialTheme.colorScheme.primary, tones.infoSoft, action = "System", onAction = {
                            context.startActivity(android.content.Intent(android.provider.Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                                .putExtra(android.provider.Settings.EXTRA_APP_PACKAGE, context.packageName))
                        })
                }
                items.groupBy { it.group }.forEach { (group, list) ->
                    item { GroupLabel(group) }
                    item {
                        SectionCard {
                            list.forEachIndexed { index, p ->
                                if (index > 0) RowDivider(16.dp)
                                RowItem(p.label, subtitle = p.description.ifBlank { null }, trailing = {
                                    Switch(p.delivery != "off", enabled = !p.mandatory, onCheckedChange = { on ->
                                        scope.launch { prefs = attempt { session.api.saveNotificationPreference(p.event, if (on) "push" else "off") } }
                                    })
                                })
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
fun AppearanceScreen() {
    val model = LocalModel.current
    val look by model.look.collectAsState()
    ScreenScaffold("Darstellung") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            item { GroupLabel("Erscheinungsbild") }
            item {
                SectionCard {
                    Appearance.entries.forEachIndexed { index, a ->
                        if (index > 0) RowDivider(16.dp)
                        Row(Modifier.fillMaxWidth().clickable { model.setLook(a.name, look.second) }.padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                            RadioButton(look.first == a.name, { model.setLook(a.name, look.second) })
                            Text(a.title)
                        }
                    }
                }
            }
            if (Build.VERSION.SDK_INT >= 31) {
                item { GroupLabel("Farben") }
                item {
                    SectionCard {
                        RowItem("Systemfarben (Material You)", subtitle = "Flächen nach dem Hintergrundbild; Markenfarbe und Statusfarben bleiben.",
                            trailing = { Switch(look.second, { model.setLook(look.first, it) }) })
                    }
                }
            }
            item { Secondary("Die Schriftgröße folgt der Einstellung des Geräts.", Modifier.padding(16.dp)) }
        }
    }
}

@Composable
fun AboutScreen() {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = LocalContext.current
    ScreenScaffold("Info") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            item {
                SectionCard {
                    RowItem("App-Version", value = "${BuildConfig.VERSION_NAME} (${BuildConfig.VERSION_CODE})")
                    RowDivider(16.dp)
                    RowItem("Android", value = "${Build.VERSION.RELEASE}, ${Build.MODEL}")
                    RowDivider(16.dp)
                    RowItem("Server", value = if (session.isDemo) "Demo" else session.api.baseUrl.host)
                    RowDivider(16.dp)
                    RowItem("Gerät", value = if (session.isPool) "Poolgerät" else "Persönliches Gerät")
                }
            }
            item { UpdateSection(model) }
            item {
                SectionCard(Modifier.padding(top = 16.dp)) {
                    RowItem("Impressum und Datenschutz", showChevron = true, onClick = { Links.web(context, if (session.isDemo) "https://estrichone.de" else "${session.api.baseUrl}impressum") })
                }
            }
        }
    }
}

// Planung und Aufgaben

@Composable
fun MyTasksScreen() {
    val session = LocalSession.current
    var adding by remember { mutableStateOf(false) }
    var showDone by rememberSaveable { mutableStateOf(false) }
    var search by rememberSaveable { mutableStateOf("") }
    val tasks by session.local { session.service.myTasks() }
    val bauakten by session.local { session.service.bauakten().associateBy { it.id } }
    // Suche über Titel, Nummer (z. B. A-2026-0012) und Bauakte (Nummer, Bauvorhaben).
    val visible = remember(tasks, bauakten, showDone, search) {
        tasks.filter { t ->
            (showDone || search.isNotBlank() || t.isOpen) && de.estrichone.core.SearchText.matches(search,
                listOfNotNull(t.title, t.number, t.description, bauakten[t.bauakteId]?.number, bauakten[t.bauakteId]?.title))
        }
    }
    ScreenScaffold("Meine Aufgaben", floating = {
        androidx.compose.material3.ExtendedFloatingActionButton(onClick = { adding = true }, icon = { Icon(Icons.Filled.Add, null) }, text = { Text("Aufgabe") })
    }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            item(key = "filter") {
                SearchField(search, { search = it }, "Titel, Nummer oder Bauakte")
                Row(Modifier.padding(vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(!showDone, { showDone = false }, label = { Text("Offen (${tasks.count { it.isOpen }})") }, modifier = Modifier.heightIn(min = 40.dp))
                    FilterChip(showDone, { showDone = true }, label = { Text("Alle (${tasks.size})") }, modifier = Modifier.heightIn(min = 40.dp))
                }
            }
            if (visible.isEmpty()) item(key = "empty") {
                if (search.isBlank()) EmptyState(Icons.AutoMirrored.Outlined.Assignment, "Keine offenen Aufgaben", "Offene Aufgaben und Mängel erscheinen hier.")
                else EmptyState(Icons.AutoMirrored.Outlined.Assignment, "Keine Treffer", "Keine Aufgabe passt zu „${search.trim()}“.")
            }
            visible.groupBy { it.bauakteId }.forEach { (bauakteId, list) ->
                val b = bauakteId?.let { bauakten[it] }
                item(key = "label-$bauakteId") { GroupLabel(b?.let { "${it.numberText}, ${it.title}" } ?: "Ohne Bauakte") }
                itemsIndexed(list, key = { _, t -> t.id }, contentType = { _, _ -> "task" }) { i, t -> CardSlot(i, list.size, 56.dp) { TaskRow(t, session) } }
            }
        }
    }
    if (adding) TaskSheet(null, WorkItemKind.Task) { adding = false }
}

@Composable
fun WeekScreen() {
    val session = LocalSession.current
    val nav = LocalNav.current
    val today = remember { LocalDate.now(Dates.zone) }
    val plan by produceState<de.estrichone.core.MyPlanning?>(null) { value = session.weekPlan(today) }
    ScreenScaffold("Meine Woche") { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            if (plan == null) item { LoadView(Load.Loading) {} }
            (0L..6L).map { today.plusDays(it) }.forEach { day ->
                val jobs = plan?.assignments?.filter { it.day == day.toString() }.orEmpty()
                val internal = plan?.internalOn(day.toString()).orEmpty()
                val absent = plan?.absences?.filter { it.userId == session.user.id && it.from <= day.toString() && it.to >= day.toString() }.orEmpty()
                item { GroupLabel("${Dates.weekdayName(day)}, ${Dates.dayMonth(day)}${if (day == today) ", Heute" else ""}") }
                item {
                    SectionCard {
                        when {
                            absent.isNotEmpty() -> RowItem("Abwesend", icon = Icons.Outlined.CalendarMonth, subtitle = absent.first().note ?: absent.first().kind)
                            jobs.isEmpty() && internal.isEmpty() ->
                                RowItem("Nichts eingeplant", icon = Icons.Outlined.CalendarMonth, iconTint = tones.textTertiary, iconBackground = tones.fill)
                            else -> {
                                jobs.forEachIndexed { i, job ->
                                    if (i > 0) RowDivider()
                                    RowItem(job.bauakteTitle, icon = Icons.Filled.Apartment, subtitle = "${job.time}, ${job.activity}${job.crewName?.let { ", $it" } ?: ""}",
                                        showChevron = true, onClick = { nav.push(Route.Bauakte(job.bauakteId)) })
                                }
                                // Interne Bereiche (z. B. VERW): ohne Bauakte, daher ohne Pfeil und ohne Route.
                                internal.forEachIndexed { i, slot ->
                                    if (i > 0 || jobs.isNotEmpty()) RowDivider()
                                    RowItem(slot.label, icon = Icons.Outlined.CalendarMonth, subtitle = "Interner Bereich, ${slot.timeText}")
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
