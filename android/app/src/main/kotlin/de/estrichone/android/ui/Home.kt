package de.estrichone.android.ui

import androidx.compose.material.icons.outlined.WbSunny
import androidx.compose.material.icons.outlined.WbCloudy
import androidx.compose.material.icons.outlined.WaterDrop
import androidx.compose.material.icons.outlined.AcUnit
import androidx.compose.material.icons.outlined.Thunderstorm
import androidx.compose.material.icons.outlined.Air
import androidx.compose.material.icons.outlined.Cloud
import androidx.compose.material.icons.outlined.Search
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import de.estrichone.core.weatherToday
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import de.estrichone.core.DiaryJournal
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.Build
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.HourglassTop
import androidx.compose.material.icons.filled.WbSunny
import androidx.compose.ui.draw.alpha
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.EventBusy
import androidx.compose.material.icons.filled.Groups
import androidx.compose.material.icons.filled.Handyman
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.LocalShipping
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.PlayCircle
import androidx.compose.material.icons.filled.Report
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.filled.WaterDrop
import androidx.compose.material.icons.filled.MeetingRoom
import androidx.compose.material.icons.filled.ElectricBolt
import androidx.compose.material.icons.filled.Inventory2
import androidx.compose.material.icons.outlined.AccountCircle
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.outlined.ReportProblem
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.widthIn
import de.estrichone.core.ChatConversation
import de.estrichone.core.ChatPresentation
import de.estrichone.core.chatConversations
import de.estrichone.core.markChatRead
import androidx.compose.material.icons.filled.CloudDone
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.outlined.Checklist
import androidx.compose.material.icons.outlined.DirectionsCar
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.estrichone.android.Session
import de.estrichone.core.myVacation
import de.estrichone.core.chatBauakteGroup
import de.estrichone.core.TodayOverview
import androidx.compose.material.icons.filled.ExpandMore
import androidx.compose.material.icons.filled.ExpandLess
import de.estrichone.android.support.Links
import de.estrichone.core.AppModules
import de.estrichone.core.ApiException
import de.estrichone.core.Dates
import de.estrichone.core.EstrichOneApi
import de.estrichone.core.MyPlanning
import de.estrichone.core.NoticeItem
import de.estrichone.core.NoticePresentation
import de.estrichone.core.PlannedJob
import de.estrichone.core.SiteGlance
import de.estrichone.core.TodayGlance
import de.estrichone.core.TodayStaffing
import de.estrichone.core.WorkItemKind
import de.estrichone.core.DispatchDesk
import de.estrichone.core.dueText
import de.estrichone.core.myPlan
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.rememberCoroutineScope
import kotlinx.coroutines.launch
import androidx.compose.foundation.layout.fillMaxSize
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext
import java.time.Instant
import java.time.LocalDate

/** Zuletzt geladener Plan (ohne Netz), damit „Mein Einsatz“ sofort erscheint und nicht erst nach dem Abruf. */
fun Session.cachedWeekPlan(): MyPlanning? = cachedPlan()

/** Planung der nächsten 7 Tage; offline aus dem letzten Abruf (lokal gespeichert). */
suspend fun Session.weekPlan(today: LocalDate = LocalDate.now(Dates.zone)): MyPlanning? = loadPlan(today)

/**
 * Heute (gleiches Konzept wie iOS): Arbeit zuerst. Oben die Mitteilungen der Verwaltung als eine Zeile (aufklappbar,
 * Störungen rot), für Planer darunter „Disposition heute“. Dann „Meine Einsätze heute“ aus der Tagesbesetzung (Personen
 * sind nicht fest einer Kolonne zugeordnet): der laufende bzw. nächste Einsatz als Hauptkarte mit Schnellaktionen und den
 * Mitarbeitenden im Einsatz, weitere Einsätze kompakt. Danach „Nächste Einsätze“, für Planung und Bauleitung alle
 * Einsätze des Tages mit Besetzung, offene Aufgaben und Freigaben.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun HomeScreen() {
    val session = LocalSession.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val today = remember { LocalDate.now(Dates.zone) }
    val status by session.status.collectAsState()
    val noticeState = rememberNoticeState(session)
    val cached = remember { session.cachedWeekPlan() }
    val plan by produceState(cached, status.outcome) { value = session.weekPlan(today) ?: value }
    val scope = rememberCoroutineScope()
    val tasks by session.local { session.service.myTasks().filter { it.isOpen } }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    // Uhr für „Jetzt“/„in 2 Std.“ (minütlich).
    var clock by remember { mutableStateOf(Live.clock()) }
    LaunchedEffect(Unit) { while (Live.polling) { delay(60_000); clock = Live.clock() } }
    // Freigaben (Urlaubsanträge) nur für Genehmiger und nur online; ohne Verbindung entfällt die Zeile.
    val vacation by produceState<de.estrichone.core.MyVacation?>(null, status.outcome) {
        if (modules.isOn(AppModules.ABSENCE)) value = runCatching { withContext(Dispatchers.IO) { session.api.myVacation() } }.getOrNull() ?: value
    }
    val approvals = vacation?.takeIf { it.canApprove }?.pendingApprovals ?: 0

    // Kleines Wetter an der Baustelle von heute, sonst am Lager (nur mit Verbindung).
    val weather by produceState<de.estrichone.core.WeatherToday?>(null, status.outcome, plan != null) {
        val site = TodayOverview.plan(plan?.assignments?.filter { it.day == today.toString() }.orEmpty(), Live.clock()).focus?.bauakteId
        value = withContext(Dispatchers.IO) { session.api.weatherToday(site) } ?: value
    }

    // Kalender direkt in der Kopfzeile (ein Tipp vom Start); die Tab-Leiste ist mit fünf Bereichen voll.
    val showsCalendar = modules.isOn(AppModules.CALENDAR) && ("calendar.read" in permissions || "planning.read" in permissions)
    val tablet = isTabletLayout()
    // Neueste ungelesene Unterhaltung (nicht stummgeschaltet) für die Karte „Neue Nachricht“.
    val chat by session.chat.collectAsState()
    val unreadChat = chat?.takeIf { it.isAvailable }?.unreadCount ?: 0
    val message = remember { mutableStateOf<ChatConversation?>(null) }
    LaunchedEffect(status.outcome, unreadChat) {
        message.value = if (unreadChat == 0) null else runCatching { withContext(Dispatchers.IO) { session.api.chatConversations() } }.getOrNull()
            ?.filter { it.unreadCount > 0 && !it.muted }?.maxByOrNull { it.lastActivity ?: Instant.EPOCH }
    }
    val health by session.health.collectAsState()
    val openNotices = noticeState.open(session)
    // Grüne Karte nur nach einem gelungenen Abgleich, ohne Wartendes, Abgelehntes, Störung oder Warnung.
    val allGood = status.outcome == de.estrichone.core.SyncOutcome.Completed && status.summary.isSettled && !status.summary.hasProblems &&
        status.failure == null && health.isEmpty() && openNotices.all { it.tone == NoticeItem.Tone.Information }
    val greeting = "${Dates.greeting(clock)}, ${de.estrichone.core.PersonName.short(session.user.displayName)}"
    ScreenScaffold(greeting, root = true, subtitle = Dates.long(today), titleLines = 2, headerBelow = {
        // Zweite Zeile der Kopfzeile: links das Wetter, rechts Kalender, Benachrichtigungen und Menü.
        Tinted(Color.White) {
            Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 4.dp, bottom = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.weight(1f)) { weather?.let { WeatherLabel(it) } }
                DemoMark()
                if (showsCalendar) IconButton(onClick = { nav.push(Route.Calendar()) }) { Icon(Icons.Outlined.CalendarMonth, "Kalender") }
                NotificationAction()
                HomeOverflow()
            }
        }
    }) { padding ->
        // Nach unten ziehen: abgleichen und Plan, Hinweise und Zähler neu laden.
        PullToRefreshBox(isRefreshing = status.running, onRefresh = { scope.launch { session.synchronize() } }, modifier = Modifier.fillMaxSize()) {
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            val planning = modules.isOn(AppModules.PLANNING)
            // Planer (Recht zur Planung): Disposition des Tages als kompakte Zeile gleich unter den Mitteilungen.
            val planner = planning && DispatchDesk.PERMISSION_MANAGE in permissions
            val showsTasks = modules.anyOn(AppModules.TASKS, AppModules.DEFECTS)
            val todays = plan?.assignments?.filter { it.day == today.toString() }.orEmpty()
            val day = TodayOverview.plan(todays, clock)
            val internalToday = plan?.internalOn(today.toString()).orEmpty()
            // Wartung, Störung und Warnungen stehen groß ganz oben, vor allem anderen.
            item(key = "noticeCards") { TodayNoticeCards(session, noticeState) }
            if (allGood) item(key = "allGood") { AllGoodCard() }
            message.value?.let { c ->
                item(key = "message") {
                    NewMessageCard(c, canReply = chat?.readOnly != true && c.canPost, onOpen = { nav.openChat(c.id) }, onRead = {
                        scope.launch {
                            runCatching { withContext(Dispatchers.IO) { session.api.markChatRead(c.id) } }
                                .onSuccess { message.value = null; session.refreshCounters() }
                                .onFailure { model.error("Als gelesen markieren geht nur mit Verbindung zum Server.") }
                        }
                    })
                }
            }
            item(key = "search") { HomeSearch { nav.searchSites() } }
            item(key = "start") { StartTiles(wide = !tablet) }
            item(key = "status") {
                OfflineBanner(session)
                // Ruhiger Übertragungsstand: nur sichtbar, wenn etwas wartet oder gescheitert ist.
                TransferLine(modifier = Modifier.padding(bottom = Space.s))
                TeamsRolloutCard()
            }
            item(key = "notices") { NoticeSummary(session, noticeState) }
            if (planning) {
                when {
                    plan == null -> item(key = "loading") { SkeletonRows(3) }
                    day.focus == null && internalToday.isNotEmpty() -> Unit
                    day.focus == null -> item(key = "free") {
                        SectionHeader("Meine Einsätze heute")
                        SectionCard { RowItem("Heute sind Sie für keinen Einsatz eingeteilt.", icon = Icons.Filled.EventBusy, iconTint = tones.textSecondary,
                            subtitle = "Einsätze erscheinen hier, sobald die Planung Sie einteilt.") }
                    }
                    else -> {
                        val focus = day.focus!!
                        item(key = "focus-label") {
                            SectionHeader("Meine Einsätze: ${day.focusTitle}")
                            DayLabel("Heute")
                        }
                        item(key = "focus-${focus.id}") {
                            TodayJobCard(focus, session, day.focusPhase, me = session.user.id)
                        }
                        if (day.others.isNotEmpty()) {
                            item(key = "others-label") { SectionHeader("Weitere Einsätze heute (${day.others.size})") }
                            item(key = "others") {
                                SectionCard {
                                    day.others.forEachIndexed { index, job ->
                                        if (index > 0) RowDivider(16.dp)
                                        CompactJobRow(job, TodayGlance.phase(job.startTime, job.endTime, clock), me = session.user.id)
                                    }
                                }
                            }
                        }
                    }
                }
            }
            // Heute auf einem internen Bereich (z. B. VERW Bürozeit): ohne Bauakte, Route und Anrufen.
            if (planning && plan != null && internalToday.isNotEmpty()) {
                item(key = "internal-label") { SectionHeader("Intern heute") }
                item(key = "internal") {
                    SectionCard(Modifier.testTag("todayInternal")) {
                        internalToday.forEachIndexed { index, slot ->
                            if (index > 0) RowDivider(16.dp)
                            val others = de.estrichone.core.PersonName.list(slot.people.filter { it.id != session.user.id }.map { it.name })
                            Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                                AreaCode(slot.areaCode, slot.areaColor)
                                Spacer(Modifier.width(12.dp))
                                Column(Modifier.weight(1f)) {
                                    Text(slot.areaName, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                                    Secondary(listOfNotNull("${slot.kindText}, ${slot.timeText}", slot.notes?.takeIf { it.isNotBlank() },
                                        others.takeIf { it.isNotEmpty() }?.let { "mit $it" }).joinToString(", "), maxLines = 3)
                                }
                            }
                        }
                    }
                }
            }
            if (approvals > 0 || showsTasks) {
                item(key = "tasks-label") {
                    SectionHeader(if (approvals > 0) "Aufgaben und Freigaben" else "Offene Aufgaben",
                        action = if (tasks.size > 3) "Alle (${tasks.size})" else null, onAction = { nav.push(Route.Tasks) })
                }
                item(key = "tasks") {
                    SectionCard {
                        if (approvals > 0) {
                            RowItem("Anträge genehmigen", icon = Icons.Filled.HourglassTop, iconTint = tones.warning, value = approvals.toString(), showChevron = true,
                                onClick = { nav.open(de.estrichone.core.NotificationRoute.Absences(approvals = true)) })
                            if (tasks.isNotEmpty() || showsTasks) RowDivider(16.dp)
                        }
                        if (showsTasks && tasks.isEmpty()) {
                            RowItem("Keine offenen Aufgaben", icon = Icons.Filled.CheckCircle, iconTint = tones.success)
                        }
                        tasks.sortedWith(compareBy<de.estrichone.core.Task>({ it.dueDate ?: LocalDate.MAX }, { it.kind != WorkItemKind.Defect })).take(3).forEachIndexed { index, task ->
                            if (index > 0) RowDivider(60.dp)
                            val site = task.bauakteId?.let { session.service.bauakte(it) }
                            TaskRow(task, session, subtitle = site?.let { listOfNotNull(it.number, it.title).joinToString(", ") })
                        }
                    }
                }
            }
            if (planning) {
                val next = TodayStaffing.upcoming(plan?.assignments.orEmpty(), today.toString())
                item(key = "next-label") {
                    SectionHeader("Nächste Einsätze", action = "Meine Woche", onAction = { nav.push(Route.Week) })
                }
                item(key = "next") {
                    Column(verticalArrangement = Arrangement.spacedBy(Space.m)) {
                        if (next.isEmpty()) SectionCard {
                            RowItem("In den nächsten Tagen sind Sie für keinen Einsatz eingeteilt.", icon = Icons.Filled.CalendarMonth, iconTint = tones.textSecondary)
                        }
                        // Je Tag eine Karte, darüber der Tag.
                        next.groupBy { it.day }.forEach { (date, jobs) ->
                            Column {
                                DayLabel(de.estrichone.core.ApiDate.day(date)?.let { Dates.relativeDay(it, today) } ?: date)
                                SectionCard {
                                    jobs.forEachIndexed { index, job ->
                                        if (index > 0) RowDivider(16.dp)
                                        WeekRow(job, me = session.user.id) { nav.open(de.estrichone.core.NotificationRoute.Bauakte(job.bauakteId)) }
                                    }
                                }
                            }
                        }
                        // Planer erreichen die Disposition oben; alle anderen sehen hier „Wer fährt wohin“.
                        if (!planner) SectionCard {
                            RowItem("Wer fährt wohin", icon = Icons.Outlined.DirectionsCar, showChevron = true, onClick = { nav.push(Route.Dispatch()) })
                        }
                    }
                }
            }
            // Zuletzt geöffnet (wie iOS), ohne die Baustellen von heute; im Demomodus mit Beispielen.
            val shownToday = todays.map { it.bauakteId }.toSet()
            val recentIds = model.prefs.recentBauakten(session.user.id).ifEmpty {
                if (session.isDemo) listOf(de.estrichone.core.DemoData.HALLE, de.estrichone.core.DemoData.ISARPARK) else emptyList()
            }
            val recent = recentIds.filter { it !in shownToday }.mapNotNull { session.service.bauakte(it) }.take(3)
            if (recent.isNotEmpty()) {
                item(key = "recent-label") { SectionHeader("Zuletzt geöffnet") }
                item(key = "recent") {
                    SectionCard {
                        recent.forEachIndexed { index, b ->
                            if (index > 0) RowDivider(16.dp)
                            RowItem(b.title, subtitle = listOfNotNull(b.numberText, b.addressLine).joinToString(", "), showChevron = true,
                                onClick = { nav.open(de.estrichone.core.NotificationRoute.Bauakte(b.id)) })
                        }
                    }
                }
            }
            // Weiteres zum Tag steht unten: Disposition und, für Planung und Bauleitung, alle Einsätze mit Tagesbesetzung.
            if (planner) {
                item(key = "day-label") { SectionHeader("Weiteres zum Tag") }
                item(key = "dispatch") { Minor { DispatchTodayRow(status.outcome) } }
                item(key = "staffing") { Minor { StaffingToday(status.outcome) } }
            }
        }
        }
    }
}

/** Nebensächliches etwas kleiner; ab 130 % Schriftgröße unverändert. */
@Composable
private fun Minor(content: @Composable () -> Unit) {
    val density = androidx.compose.ui.platform.LocalDensity.current
    val scale = if (density.fontScale >= 1.3f) density.fontScale else density.fontScale * 0.88f
    androidx.compose.runtime.CompositionLocalProvider(
        androidx.compose.ui.platform.LocalDensity provides androidx.compose.ui.unit.Density(density.density, scale)) {
        androidx.compose.foundation.layout.Column { content() }
    }
}

/** Wetter klein in der Kopfzeile: Symbol und Temperatur, darunter Spanne und Regen. */
@Composable
private fun WeatherLabel(weather: de.estrichone.core.WeatherToday) {
    val icon = when (weather.condition) {
        "sunny" -> Icons.Outlined.WbSunny
        "partlyCloudy" -> Icons.Outlined.WbCloudy
        "rain" -> Icons.Outlined.WaterDrop
        "snow" -> Icons.Outlined.AcUnit
        "thunderstorm" -> Icons.Outlined.Thunderstorm
        "wind" -> Icons.Outlined.Air
        else -> Icons.Outlined.Cloud
    }
    Column(Modifier.clearAndSetSemantics {
        contentDescription = listOfNotNull("Wetter", weather.place, weather.text, weather.temperatureText, weather.detailText).joinToString(", ")
    }.testTag("todayWeather")) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(icon, null, Modifier.size(18.dp), tint = Color.White)
            Text(weather.temperatureText, color = Color.White, style = MaterialTheme.typography.titleSmall, modifier = Modifier.padding(start = 4.dp), maxLines = 1)
        }
        weather.detailText?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = HeaderSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis) }
    }
}

/** Suchfeld der Startseite: öffnet die Suche über alle Baustellen und Kunden. */
@Composable
private fun HomeSearch(onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(top = 4.dp).clip(RoundedCornerShape(FieldRadius)).background(tones.card).border(1.dp, tones.separator, RoundedCornerShape(FieldRadius)).clickable(onClick = onClick)
        .heightIn(min = 52.dp).padding(horizontal = 16.dp).testTag("homeSearch"), verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Outlined.Search, null, tint = tones.textSecondary)
        Text("Baustelle, Kunde oder Ort suchen", style = MaterialTheme.typography.bodyLarge, color = tones.textSecondary, maxLines = 1,
            overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(start = 12.dp))
    }
}

/** „⋮“ oben rechts auf Heute: Synchronisation, Meine Woche, „Material anfordern“ (mit Baustellenauswahl) und, wenn verknüpft, Microsoft Teams. */
@Composable
private fun HomeOverflow() {
    val nav = LocalNav.current
    val model = LocalModel.current
    val context = LocalContext.current
    val teams by LocalSession.current.teams.collectAsState()
    val modules by LocalSession.current.modules.collectAsState()
    val permissions by LocalSession.current.permissions.collectAsState()
    var open by remember { mutableStateOf(false) }
    Box {
        IconButton(onClick = { open = true }) { Icon(Icons.Filled.MoreVert, "Weitere Aktionen") }
        DropdownMenu(expanded = open, onDismissRequest = { open = false }) {
            DropdownMenuItem(text = { Text("Synchronisation") }, leadingIcon = { Icon(Icons.Filled.CloudDone, null) },
                onClick = { open = false; nav.push(Route.Sync) })
            DropdownMenuItem(text = { Text("Meine Woche") }, leadingIcon = { Icon(Icons.Filled.CalendarMonth, null) },
                onClick = { open = false; nav.push(Route.Week) })
            // Material anfordern: Baustelle wählen (heutige Einsätze zuerst), dann der Materialbedarf im Vollbild.
            if (SiteTask.Material.isAvailable(modules, permissions)) {
                DropdownMenuItem(text = { Text(SiteTask.Material.title) }, leadingIcon = { Icon(SiteTask.Material.icon, null) },
                    onClick = { open = false; nav.captureTask = SiteTask.Material.with(null) })
            }
            teams?.takeIf { it.available }?.homeTargets?.let { target ->
                DropdownMenuItem(text = { Text("In Teams öffnen") }, leadingIcon = { Icon(Icons.Filled.Groups, null) }, onClick = {
                    open = false
                    if (!Links.teams(context, target)) model.error("Microsoft Teams lässt sich auf diesem Gerät nicht öffnen.")
                })
            }
        }
    }
}

/** Einsatz an einem der nächsten Tage (der Tag steht als Beschriftung darüber): Zeit, Bauvorhaben, Adresse, Tätigkeit, rechts Route. */
@Composable
fun WeekRow(job: PlannedJob, me: String? = null, onClick: () -> Unit) = JobRow(job, TodayGlance.Phase.Unknown, me, onClick)

/** Weiterer Einsatz von heute. */
@Composable
fun CompactJobRow(job: PlannedJob, phase: TodayGlance.Phase, me: String? = null) {
    val nav = LocalNav.current
    JobRow(job, phase, me) { nav.open(de.estrichone.core.NotificationRoute.Bauakte(job.bauakteId)) }
}

/** Einsatz-Zeile: Beginn fett mit Ende darunter, Bauvorhaben, Adresse, Tätigkeit mit Kolonne und wer mitfährt, rechts der gelbe Routenknopf. */
@OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
@Composable
private fun JobRow(job: PlannedJob, phase: TodayGlance.Phase, me: String?, onClick: () -> Unit) {
    val session = LocalSession.current
    val context = LocalContext.current
    val bauakte by session.local(job.bauakteId) { session.service.bauakte(job.bauakteId) }
    var menu by remember { mutableStateOf(false) }
    val accent = MaterialTheme.colorScheme.primary
    Row(Modifier.fillMaxWidth().heightIn(min = 72.dp)
        .combinedClickable(onClickLabel = "Bauakte öffnen", onLongClickLabel = "Aktionen", onLongClick = { menu = true }, onClick = onClick)
        .padding(start = 16.dp, end = 12.dp, top = 12.dp, bottom = 12.dp).testTag("jobRow"), verticalAlignment = Alignment.CenterVertically) {
        // Langes Drücken: Route, Foto, Tagebuch, Mangel ohne Umweg über die Bauakte.
        Box { SiteQuickMenu(menu, { menu = false }, job.bauakteId, job.bauakteAddress, bauakte?.latitude, bauakte?.longitude) }
        Column(Modifier.widthIn(min = 64.dp).padding(end = 12.dp)) {
            val start = Dates.clock(job.startTime)
            Text(start ?: "ganztags", style = if (start != null) MaterialTheme.typography.titleMedium else MaterialTheme.typography.titleSmall,
                fontWeight = FontWeight.Bold, color = if (phase == TodayGlance.Phase.Finished) tones.textSecondary else accent, maxLines = 1)
            Dates.clock(job.endTime)?.let { Text(it, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, maxLines = 1) }
            phase.text?.let { Text(it, style = MaterialTheme.typography.labelSmall, color = if (phase == TodayGlance.Phase.Running) accent else tones.textSecondary) }
        }
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text(job.bauakteTitle, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Bold, maxLines = 2, overflow = TextOverflow.Ellipsis)
            job.bauakteAddress?.let { Secondary(it, maxLines = 2) }
            Secondary(listOfNotNull(job.activity, job.crewName).joinToString(", "), maxLines = 1)
            if (me != null) Secondary(TodayStaffing.colleaguesText(job.people, me), maxLines = 2)
        }
        job.bauakteAddress?.let { address ->
            Spacer(Modifier.width(8.dp))
            RoundAction(Icons.Filled.Directions, "Route zu ${job.bauakteTitle}", RoundKind.Place) { Links.route(context, address, bauakte?.latitude, bauakte?.longitude) }
        }
    }
}

/** Tag über den Einsätzen („HEUTE“, „MORGEN“, „DO, 30.07.“) in der Akzentfarbe. */
@Composable
private fun DayLabel(text: String, modifier: Modifier = Modifier) {
    Text(text.uppercase(java.util.Locale.GERMAN), style = MaterialTheme.typography.labelLarge, fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary,
        modifier = modifier.padding(start = 4.dp, bottom = Space.s).semantics { heading(); contentDescription = text })
}

/** Grüne Karte: alles übertragen, keine Störung. */
@Composable
private fun AllGoodCard() {
    Row(Modifier.fillMaxWidth().padding(bottom = Space.s).clip(RoundedCornerShape(CardRadius)).background(tones.successSoft)
        .padding(horizontal = 16.dp, vertical = 12.dp).testTag("allGood"), verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Filled.CheckCircle, null, tint = tones.success, modifier = Modifier.size(28.dp))
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text("Alles in Ordnung", style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.Bold, color = tones.success)
            Text("Alle Daten sind gesichert.", style = MaterialTheme.typography.bodyMedium)
        }
    }
}

/** Neueste ungelesene Chatnachricht: Absender, Zeit, Text, „Antworten“ öffnet die Unterhaltung, „Gelesen“ hakt sie ab. */
@Composable
private fun NewMessageCard(c: ChatConversation, canReply: Boolean, onOpen: () -> Unit, onRead: () -> Unit) {
    val last = c.lastMessage
    SectionCard(Modifier.padding(bottom = Space.s).testTag("newMessage")) {
        Row(Modifier.fillMaxWidth().height(IntrinsicSize.Min)) {
            Box(Modifier.width(6.dp).fillMaxHeight().background(tones.yellow))
            Column(Modifier.weight(1f).padding(start = 14.dp, end = 16.dp, top = 12.dp, bottom = 14.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(if (c.unreadCount == 1) "Neue Nachricht" else "Neue Nachrichten (${c.unreadCount})", style = MaterialTheme.typography.labelLarge,
                        fontWeight = FontWeight.Bold, color = MaterialTheme.colorScheme.primary, modifier = Modifier.weight(1f))
                    c.lastActivity?.let { Text(ChatPresentation.listTime(it), style = MaterialTheme.typography.labelMedium, color = tones.textSecondary) }
                }
                Text(c.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.padding(top = 4.dp))
                if (last != null) Text(ChatPresentation.previewPrefix(last, c.isDirect) + last.summary, style = MaterialTheme.typography.bodyMedium, maxLines = 3,
                    overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(top = 2.dp))
                Row(Modifier.padding(top = 12.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Button(onClick = onOpen, modifier = Modifier.weight(1f).testTag("messageReply")) { Text(if (canReply) "Antworten" else "Öffnen", maxLines = 1) }
                    OutlinedButton(onClick = onRead, modifier = Modifier.weight(1f).testTag("messageRead")) { Text("Gelesen", maxLines = 1) }
                }
            }
        }
    }
}

/**
 * Hauptkarte des laufenden bzw. nächsten Einsatzes: Uhrzeit mit „Jetzt“/„in 2 Std.“, Bauvorhaben mit Nummer und Status,
 * Adresse, Leistung (Tätigkeit und Kennwerte laut Basisdaten), Kolonne, Fahrzeuge, Zugangshinweise, Kennzahlen und darunter
 * die Schnellaktionen Route, Anrufen, Chat und Bauakte. Foto, Tagebuch, Mangel und „Material anfordern“ stehen im Menü „⋮“ der Karte.
 * Mit [expanded] = false als kompakte Zeile.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun TodayJobCard(
    job: PlannedJob, session: Session, phase: TodayGlance.Phase = TodayGlance.Phase.Unknown, expanded: Boolean = true, onExpand: () -> Unit = {},
    me: String? = null,
) {
    if (!expanded) {
        SectionCard { CompactJobRow(job, phase, me) }
        return
    }
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val bauakte by session.local(job.bauakteId) { session.service.bauakte(job.bauakteId) }
    val glance by session.local(job.bauakteId) {
        val service = session.service
        SiteGlance.of(service.tasks(job.bauakteId), service.rooms(job.bauakteId), service.inspections(job.bauakteId),
            service.diary(job.bauakteId), LocalDate.now(Dates.zone))
    }
    val openTasks by session.local(job.bauakteId) { DiaryJournal.latestOpenTasks(session.service.diary(job.bauakteId)) }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val chat by session.chat.collectAsState()
    val phone = bauakte?.siteContactPhone?.takeIf { it.isNotBlank() }
    val facts = remember(bauakte) { bauakte?.let { session.keyFacts(it) }.orEmpty() }
    // Baustellenbedingungen für die Kolonne: Zugang zum Gebäude, Wasser und Strom mit Ort, Restsand.
    val conditions = remember(bauakte) {
        bauakte?.let { b -> de.estrichone.core.SiteConditionLines.lines(b.project, session.service.valueLists())
            .filter { it.key in de.estrichone.core.SiteConditionLines.CREW_KEYS } }.orEmpty()
    }
    val open: () -> Unit = { nav.open(de.estrichone.core.NotificationRoute.Bauakte(job.bauakteId)) }
    val running = phase == TodayGlance.Phase.Running
    val border = if (running) Modifier.border(1.dp, MaterialTheme.colorScheme.primary.copy(alpha = 0.5f), RoundedCornerShape(CardRadius)) else Modifier
    SectionCard(border, padding = androidx.compose.foundation.layout.PaddingValues(start = 16.dp, end = 8.dp, top = 8.dp, bottom = 8.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(job.time, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
            PhasePill(phase, Modifier.padding(start = 8.dp))
            Spacer(Modifier.weight(1f))
            var menu by remember { mutableStateOf(false) }
            Box {
                IconButton(onClick = { menu = true }) { Icon(Icons.Filled.MoreVert, "Weitere Aktionen") }
                DropdownMenu(expanded = menu, onDismissRequest = { menu = false }) {
                    DropdownMenuItem(text = { Text("Foto aufnehmen") }, leadingIcon = { Icon(Icons.Filled.PhotoCamera, null) },
                        onClick = { menu = false; nav.captureIn(job.bauakteId, SiteTask.Photo) })
                    if (modules.isOn(AppModules.DIARY)) {
                        DropdownMenuItem(text = { Text("Bautagebuch") }, leadingIcon = { Icon(Icons.AutoMirrored.Outlined.MenuBook, null) },
                            onClick = { menu = false; nav.captureIn(job.bauakteId, SiteTask.Diary) })
                    }
                    if (modules.isOn(AppModules.DEFECTS)) {
                        DropdownMenuItem(text = { Text("Mangel melden") }, leadingIcon = { Icon(Icons.Outlined.ReportProblem, null) },
                            onClick = { menu = false; nav.captureIn(job.bauakteId, SiteTask.Defect) })
                    }
                    if (SiteTask.Material.isAvailable(modules, permissions)) {
                        DropdownMenuItem(text = { Text(SiteTask.Material.title) }, leadingIcon = { Icon(SiteTask.Material.icon, null) },
                            onClick = { menu = false; nav.captureIn(job.bauakteId, SiteTask.Material) })
                    }
                }
            }
        }
        Column(Modifier.padding(end = 8.dp).clip(RoundedCornerShape(8.dp)).clickable(onClickLabel = "Bauakte öffnen", onClick = open)) {
            Text(job.bauakteTitle, style = MaterialTheme.typography.titleLarge)
            Row(Modifier.padding(top = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                Text(job.bauakteNumber ?: "Neu", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
                bauakte?.let { PhaseChip(it.phase, Modifier.padding(start = 8.dp)) }
            }
            job.bauakteAddress?.let { Secondary(it, Modifier.padding(top = 4.dp)) }
        }
        HorizontalDivider(Modifier.padding(top = 12.dp, bottom = 4.dp, end = 8.dp), color = tones.separator)
        JobLine(Icons.Filled.Handyman, job.activity, bold = true, detail = facts.joinToString(", ") { it.value }.ifEmpty { null })
        // Tagesbesetzung: wer heute mit im Einsatz ist; Kolonne bzw. Fahrzeugteam als Nebeninfo.
        if (me != null || job.people.isNotEmpty()) {
            JobLine(Icons.Filled.Groups, if (me != null) TodayStaffing.colleaguesText(job.people, me) else de.estrichone.core.PersonName.list(job.people.map { it.name }),
                detailLabel = "Im Einsatz", detail = job.crewName)
        } else {
            job.crewName?.let { crew -> JobLine(Icons.Filled.Groups, crew, dot = parseColor(job.crewColor) ?: tones.warning) }
        }
        if (job.resources.isNotEmpty()) JobLine(Icons.Filled.LocalShipping, job.resources.joinToString(", ") { it.name })
        val contact = bauakte?.siteContactName
        if (contact != null || phone != null) JobLine(Icons.Outlined.AccountCircle, listOfNotNull(contact?.let { "Vor Ort: $it" } ?: "Ansprechpartner vor Ort", phone).joinToString(", "))
        bauakte?.siteNotesAndAccess?.let { JobLine(Icons.Filled.Warning, it, detailLabel = "Hinweise und Zugang", maxLines = 3) }
        // „Noch zu tun“ aus dem neuesten Tagesbericht dieser Baustelle: was die vorige Kolonne für diesen Einsatz hinterlassen hat.
        openTasks?.let { entry ->
            JobLine(Icons.AutoMirrored.Outlined.Assignment, entry.journal.openTasks!!.trim(), bold = true, color = tones.warning, maxLines = 6,
                detailLabel = "Noch zu tun", detail = "Noch zu tun laut Tagesbericht vom ${entry.day?.let { Dates.date(it) } ?: "letzten Einsatz"}")
        }
        conditions.forEach { condition ->
            val icon = when (condition.key) {
                "water" -> Icons.Filled.WaterDrop
                "power" -> Icons.Filled.ElectricBolt
                "residualSand" -> Icons.Filled.Inventory2
                else -> Icons.Filled.MeetingRoom
            }
            JobLine(icon, "${condition.label}: ${condition.value}", detailLabel = condition.label, maxLines = 3)
        }
        job.notes?.let { JobLine(Icons.Filled.Info, it, detailLabel = "Hinweis der Disposition") }
        job.warnings.forEach { JobLine(Icons.Filled.Warning, it, color = tones.warning) }
        if (!glance.isEmpty) GlanceChips(glance, Modifier.padding(top = 8.dp, end = 8.dp))
        HorizontalDivider(Modifier.padding(top = 12.dp, bottom = 4.dp, end = 8.dp), color = tones.separator)
        QuickActionRow(Modifier.padding(end = 8.dp)) {
            QuickAction(Icons.Filled.Directions, "Route", Modifier.weight(1f), enabled = job.bauakteAddress != null) {
                job.bauakteAddress?.let { Links.route(context, it, bauakte?.latitude, bauakte?.longitude) }
            }
            QuickAction(Icons.Filled.Phone, "Anrufen", Modifier.weight(1f), enabled = phone != null) { phone?.let { Links.call(context, it) } }
            QuickAction(Icons.Outlined.ChatBubbleOutline, "Chat", Modifier.weight(1f), enabled = chat?.isAvailable == true && chat?.readOnly != true) {
                scope.launch {
                    val group = runCatching { withContext(Dispatchers.IO) { session.api.chatBauakteGroup(job.bauakteId) } }.getOrNull()
                    nav.openChat(group?.conversationId?.takeIf { group.member })
                }
            }
            QuickAction(Icons.Outlined.Folder, "Bauakte", Modifier.weight(1f), primary = true, onClick = open)
        }
    }
}

/** „Jetzt“ (Markenfarbe), „in 2 Std.“ oder „Vorbei“ (grau) neben der Uhrzeit. */
@Composable
private fun PhasePill(phase: TodayGlance.Phase, modifier: Modifier = Modifier) {
    val text = phase.text ?: return
    val running = phase == TodayGlance.Phase.Running
    Pill(text, if (running) MaterialTheme.colorScheme.primary else tones.textSecondary, if (running) tones.infoSoft else tones.fill, modifier = modifier)
}

/** Kennzahlen der Baustelle als kleine Kapseln: offene Mängel (rot), Aufgaben, Belegreife, Wetter laut Tagebuch. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun GlanceChips(glance: SiteGlance, modifier: Modifier = Modifier) {
    FlowRow(modifier, horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        glance.defectsText?.let { Pill(it, tones.danger, tones.dangerSoft, Icons.Filled.Warning) }
        glance.tasksText?.let { Pill(it, tones.textSecondary, tones.fill, Icons.Outlined.Checklist) }
        glance.readiness?.let { readiness ->
            when {
                readiness.isReady -> Pill(readiness.text, tones.success, tones.successSoft, Icons.Filled.CheckCircle)
                readiness is SiteGlance.Readiness.NotReady -> Pill(readiness.text, tones.warning, tones.warningSoft, Icons.Filled.HourglassTop)
                else -> Pill(readiness.text, tones.textSecondary, tones.fill)
            }
        }
        glance.weatherText?.let { Pill(it, tones.textSecondary, tones.fill, Icons.Filled.WbSunny) }
    }
}

/** Angabe der Einsatzkarte: Symbol, Text, optional Unterzeile bzw. farbiger Punkt (Kolonne). */
@Composable
private fun JobLine(
    icon: androidx.compose.ui.graphics.vector.ImageVector, text: String, bold: Boolean = false, color: Color? = null,
    detail: String? = null, dot: Color? = null, detailLabel: String? = null, maxLines: Int = Int.MAX_VALUE,
) {
    Row(Modifier.fillMaxWidth().padding(top = 8.dp, end = 8.dp), verticalAlignment = Alignment.Top) {
        Icon(icon, detailLabel, tint = color ?: tones.textSecondary, modifier = Modifier.size(20.dp))
        Spacer(Modifier.width(16.dp))
        Column(Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (dot != null) {
                    Box(Modifier.size(8.dp).clip(CircleShape).background(dot))
                    Spacer(Modifier.width(6.dp))
                }
                Text(text, style = MaterialTheme.typography.bodyMedium, fontWeight = if (bold) FontWeight.SemiBold else FontWeight.Normal,
                    color = color ?: MaterialTheme.colorScheme.onSurface, maxLines = maxLines, overflow = TextOverflow.Ellipsis)
            }
            if (detail != null) Text(detail, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
        }
    }
}

fun parseColor(hex: String?): Color? = hex?.removePrefix("#")?.takeIf { it.length == 6 }?.toLongOrNull(16)?.let { Color(0xFF000000 or it) }

// Systemhinweise

/** Ausgeblendete Hinweise des Benutzers und die Uhr für Zeitangaben; gemeinsam für Karten, Zeile und Leiste. */
class NoticeState(private val userId: String, private val prefs: de.estrichone.android.data.DevicePrefs) {
    var dismissed by mutableStateOf(prefs.dismissedNotices(userId))
        private set
    var now: Instant by mutableStateOf(Instant.now())

    fun dismiss(id: String) {
        dismissed = dismissed + id
        prefs.setDismissedNotices(userId, dismissed)
    }

    /** Offene Hinweise ohne die ausgeblendeten. */
    @Composable
    fun open(session: Session): List<NoticeItem> {
        val notices by session.notices.collectAsState()
        return NoticePresentation.selection(NoticePresentation.items(notices, now), dismissed, expanded = true).first
    }
}

@Composable
fun rememberNoticeState(session: Session, key: Any? = null): NoticeState {
    val prefs = LocalModel.current.prefs
    val state = remember(session, key) { NoticeState(session.user.id, prefs) }
    LaunchedEffect(state) { while (Live.polling) { delay(30_000); state.now = Instant.now() } }
    return state
}

/** Wartung, Störungen und Warnungen als große, farbige Karten ganz oben auf „Heute“. */
@Composable
fun TodayNoticeCards(session: Session, state: NoticeState) {
    var details by remember { mutableStateOf<NoticeItem?>(null) }
    val cards = NoticePresentation.today(state.open(session)).first
    if (cards.isEmpty()) return
    Column(Modifier.padding(bottom = Space.s).testTag("noticeCards"), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        cards.forEach { item ->
            val (color, soft) = noticeColors(item)
            Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(CardRadius)).background(soft)
                .clickable(onClickLabel = "Details") { details = item }.padding(start = 16.dp, top = 14.dp, bottom = 14.dp, end = 4.dp)) {
                Icon(noticeIcon(item), null, tint = color, modifier = Modifier.padding(top = 2.dp).size(28.dp))
                Spacer(Modifier.width(14.dp))
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                    Text(item.title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
                    if (item.period.isNotEmpty()) Text(item.period, style = MaterialTheme.typography.titleSmall)
                    val countdown = item.relative.ifEmpty { item.remaining }
                    if (countdown.isNotEmpty()) Text(countdown.replaceFirstChar { it.uppercase() }, style = MaterialTheme.typography.labelLarge, color = color)
                    Text(item.text, style = MaterialTheme.typography.bodyMedium, maxLines = 3, overflow = TextOverflow.Ellipsis)
                    if (item.lockText.isNotEmpty()) Text(item.lockText, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold)
                }
                if (item.isDismissible) {
                    IconButton(onClick = { state.dismiss(item.id) }) { Icon(Icons.Filled.Close, "Ausblenden", tint = tones.textSecondary) }
                } else {
                    Spacer(Modifier.width(12.dp))
                }
            }
        }
    }
    details?.let { NoticeDetails(it) { details = null } }
}

/** Wichtigster Hinweis für die Leiste oben auf allen Seiten außer „Heute“; `null` ohne. */
@Composable
fun noticeStripItem(session: Session, visible: Boolean): NoticeItem? {
    val state = rememberNoticeState(session, visible)
    val item = state.open(session).firstOrNull { NoticePresentation.showsInStrip(it, state.now) }
    return if (visible) item else null
}

@Composable
fun NoticeStrip(item: NoticeItem) {
    var details by remember { mutableStateOf<NoticeItem?>(null) }
    val (color, soft) = noticeColors(item)
    Row(Modifier.fillMaxWidth().background(soft).clickable(onClickLabel = "Details") { details = item }.windowInsetsPadding(WindowInsets.statusBars)
        .heightIn(min = 44.dp).padding(horizontal = 16.dp, vertical = 8.dp).testTag("noticeStrip"), verticalAlignment = Alignment.CenterVertically) {
        Icon(noticeIcon(item), null, tint = color, modifier = Modifier.size(20.dp))
        Spacer(Modifier.width(10.dp))
        Text(listOf(item.title, item.relative).filter { it.isNotEmpty() }.joinToString(", "), style = MaterialTheme.typography.labelLarge,
            modifier = Modifier.weight(1f), maxLines = 2, overflow = TextOverflow.Ellipsis)
        Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = color, modifier = Modifier.size(20.dp))
    }
    details?.let { NoticeDetails(it) { details = null } }
}

/**
 * Übrige Mitteilungen der Verwaltung bzw. des Betreibers (Neuigkeiten, weitere Hinweise) als eine kompakte Zeile: „3 Mitteilungen“
 * bzw. der Titel der einen. Störungen rot hervorgehoben. Antippen klappt die Liste auf; ausblendbare Mitteilungen lassen sich
 * dort schließen, Details öffnen ein Blatt.
 */
@Composable
fun NoticeSummary(session: Session, state: NoticeState) {
    var expanded by remember { mutableStateOf(false) }
    var details by remember { mutableStateOf<NoticeItem?>(null) }
    val shown = NoticePresentation.today(state.open(session)).second
    val summary = TodayOverview.noticeSummary(shown, state.dismissed) ?: return
    val color = when (summary.tone) {
        NoticeItem.Tone.Error -> tones.danger
        NoticeItem.Tone.Warning -> tones.warning
        NoticeItem.Tone.Information -> tones.info
    }
    Column(Modifier.padding(top = Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Row(
            Modifier.fillMaxWidth().clip(RoundedCornerShape(CardRadius)).background(if (summary.critical) tones.dangerSoft else tones.card)
                .clickable(onClickLabel = if (expanded) "Mitteilungen einklappen" else "Mitteilungen anzeigen") {
                    expanded = !expanded
                }
                .heightIn(min = 56.dp).padding(start = 16.dp, end = 8.dp, top = 8.dp, bottom = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Icon(if (summary.critical) Icons.Filled.Report else if (summary.tone == NoticeItem.Tone.Warning) Icons.Filled.Warning else Icons.Filled.Info,
                null, tint = color, modifier = Modifier.size(20.dp))
            Spacer(Modifier.width(16.dp))
            Column(Modifier.weight(1f)) {
                Text(summary.title, style = MaterialTheme.typography.titleSmall, color = if (summary.critical) color else MaterialTheme.colorScheme.onSurface,
                    maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (summary.subtitle.isNotEmpty()) {
                    Text(summary.subtitle, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
            }
            Icon(if (expanded) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, null, tint = tones.textSecondary, modifier = Modifier.padding(8.dp))
        }
        if (expanded) {
            shown.forEach { item ->
                NoticeCard(item, onDetails = { details = item }, onDismiss = if (item.isDismissible) {
                    { state.dismiss(item.id) }
                } else null)
            }
        }
    }
    details?.let { NoticeDetails(it) { details = null } }
}

@Composable
private fun noticeColors(item: NoticeItem): Pair<Color, Color> = when (item.tone) {
    NoticeItem.Tone.Error -> tones.danger to tones.dangerSoft
    NoticeItem.Tone.Warning -> tones.warning to tones.warningSoft
    NoticeItem.Tone.Information -> tones.info to tones.infoSoft
}

private fun noticeIcon(item: NoticeItem) = when (item.kind) {
    NoticeItem.Kind.MaintenanceRunning -> Icons.Filled.Build
    NoticeItem.Kind.Critical -> Icons.Filled.Report
    NoticeItem.Kind.MaintenanceSoon, NoticeItem.Kind.Maintenance -> Icons.Filled.CalendarMonth
    NoticeItem.Kind.Warning -> Icons.Filled.Warning
    NoticeItem.Kind.Info -> Icons.Filled.Info
}

@Composable
fun NoticeCard(item: NoticeItem, onDetails: () -> Unit, onDismiss: (() -> Unit)?) {
    val (color, soft) = noticeColors(item)
    // Ruhig: Karte ohne Farbstreifen und Rahmen; nur Symbol und Countdown tragen die Farbe.
    Row(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(CardRadius))
            .background(if (item.tone == NoticeItem.Tone.Error) soft else tones.card),
    ) {
        Row(Modifier.weight(1f).padding(start = 12.dp, top = 14.dp, bottom = 10.dp, end = 4.dp)) {
            IconTile(noticeIcon(item), color, soft, 38.dp)
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(item.title, style = MaterialTheme.typography.titleMedium)
                val countdown = item.relative.ifEmpty { item.remaining }
                if (countdown.isNotEmpty()) Pill(countdown, color, soft, modifier = Modifier.padding(top = 4.dp))
                if (item.period.isNotEmpty()) {
                    Row(Modifier.padding(top = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                        Icon(Icons.Filled.CalendarMonth, null, tint = tones.textSecondary, modifier = Modifier.size(15.dp))
                        Spacer(Modifier.width(4.dp))
                        Text(item.period, style = MaterialTheme.typography.bodyMedium)
                    }
                }
                Text(item.text, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, maxLines = 3, overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.padding(top = 4.dp))
                Row(Modifier.padding(top = 6.dp).clip(RoundedCornerShape(8.dp)).clickable(onClick = onDetails).padding(vertical = 4.dp),
                    verticalAlignment = Alignment.CenterVertically) {
                    Text("Details", color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelLarge)
                    Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(18.dp))
                }
            }
            if (onDismiss != null) {
                IconButton(onClick = onDismiss) { Icon(Icons.Filled.Close, "Ausblenden", tint = tones.textSecondary) }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun NoticeDetails(item: NoticeItem, onDismiss: () -> Unit) {
    val (color, soft) = noticeColors(item)
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = tones.canvas) {
        Column(Modifier.padding(horizontal = 20.dp).padding(bottom = 32.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                IconTile(noticeIcon(item), color, soft, 44.dp)
                Spacer(Modifier.width(12.dp))
                Column {
                    Text(item.label, color = color, style = MaterialTheme.typography.labelLarge)
                    Text(item.title, style = MaterialTheme.typography.titleLarge)
                }
            }
            SectionCard {
                if (item.period.isNotEmpty()) RowItem("Zeitraum", icon = Icons.Filled.CalendarMonth, subtitle = item.period)
                val countdown = listOf(item.relative, item.remaining).filter { it.isNotEmpty() }.joinToString(", ")
                if (countdown.isNotEmpty()) { RowDivider(); RowItem("Stand", icon = Icons.Filled.Info, subtitle = countdown) }
                if (item.source.isNotEmpty()) { RowDivider(); RowItem("Absender", icon = Icons.Outlined.AccountCircle, subtitle = item.source) }
            }
            Text(item.text, style = MaterialTheme.typography.bodyLarge)
            when (item.locksApp) {
                true -> Secondary("Die App ist während der Wartung gesperrt und gibt sich danach selbst wieder frei. Erfasstes bleibt auf dem Gerät und wird danach übertragen.")
                false -> Secondary("Während der Wartung können Sie in der App weiterarbeiten. Erfasstes bleibt auf dem Gerät und wird danach übertragen.")
                null -> Unit
            }
        }
    }
}

/** Ausfall von Backup- bzw. Archivserver – nur, wenn der Server einen Hinweis liefert (docs/backup.md). */
@Composable
fun HealthStrip(session: Session) {
    val banners by session.health.collectAsState()
    if (banners.isEmpty()) return
    Column(Modifier.fillMaxWidth().background(if (banners.any { it.critical }) tones.danger else tones.warningSoft).windowInsetsPadding(WindowInsets.statusBars)) {
        banners.forEach { banner ->
            Row(Modifier.fillMaxWidth().background(if (banner.critical) tones.danger else tones.warningSoft).padding(horizontal = 16.dp, vertical = 8.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Icon(if (banner.critical) Icons.Filled.ErrorOutline else Icons.Filled.Warning, null,
                    tint = if (banner.critical) Color.White else tones.warning, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(8.dp))
                Text(banner.text, style = MaterialTheme.typography.bodySmall, color = if (banner.critical) Color.White else MaterialTheme.colorScheme.onSurface)
            }
        }
    }
}

