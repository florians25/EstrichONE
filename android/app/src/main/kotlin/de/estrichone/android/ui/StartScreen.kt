package de.estrichone.android.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.outlined.Add
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.BeachAccess
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material.icons.outlined.ChatBubbleOutline
import androidx.compose.material.icons.outlined.CheckBox
import androidx.compose.material.icons.outlined.CloudDone
import androidx.compose.material.icons.outlined.CloudOff
import androidx.compose.material.icons.outlined.CloudUpload
import androidx.compose.material.icons.outlined.ContactPage
import androidx.compose.material.icons.outlined.Drafts
import androidx.compose.material.icons.outlined.EditNote
import androidx.compose.material.icons.outlined.ErrorOutline
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.LocalGasStation
import androidx.compose.material.icons.outlined.LocalShipping
import androidx.compose.material.icons.outlined.PhotoCamera
import androidx.compose.material.icons.outlined.Search
import androidx.compose.material.icons.outlined.Schedule
import androidx.compose.material.icons.outlined.Settings
import androidx.compose.material.icons.outlined.SupportAgent
import androidx.compose.material.icons.outlined.Sync
import androidx.compose.material.icons.outlined.WbSunny
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.coerceIn
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.estrichone.core.Dates
import de.estrichone.core.DispatchDesk
import de.estrichone.core.Inquiry
import de.estrichone.core.MaterialOverview
import de.estrichone.core.PersonName
import de.estrichone.core.StartTile
import de.estrichone.core.inquiries
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext
import java.time.LocalDate

/**
 * Startseite: Begrüßung mit Datum und Stand der Übertragung, darunter nur Kacheln, eine je Bereich der App. Welche Kacheln erscheinen,
 * bestimmt `StartTile.available` (Module und Rechte). Zähler zeigen, wo etwas wartet. Passen alle auf den Bildschirm, füllen sie ihn.
 */
@Composable
fun StartScreen() {
    val session = LocalSession.current
    val nav = LocalNav.current
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val chat by session.chat.collectAsState()
    val unreadTickets by session.unreadTickets.collectAsState()
    val status by session.status.collectAsState()
    val today = remember { LocalDate.now(Dates.zone) }
    val cached = remember { session.cachedWeekPlan() }
    val plan by produceState(cached, status.outcome) { value = session.weekPlan(today) ?: value }
    val tasks by session.local { session.service.myTasks().count { it.isOpen } }
    val seesInquiries = Inquiry.visible(modules, permissions)
    val inquiries by produceState(0, seesInquiries, status.outcome) {
        if (seesInquiries) value = runCatching { withContext(Dispatchers.IO) { session.api.inquiries(openOnly = true).size } }.getOrDefault(value)
    }
    val tiles = StartTile.available(modules, permissions, chatAvailable = chat?.isAvailable == true)
    val tablet = LocalAppBar.current?.tablet == true
    fun badge(tile: StartTile): Int = when (tile) {
        StartTile.Jobs -> plan?.assignments.orEmpty().count { it.day == today.toString() }
        StartTile.Chat -> chat?.unreadCount ?: 0
        StartTile.Tasks -> tasks
        StartTile.Inquiries -> inquiries
        StartTile.Helpdesk -> unreadTickets
        else -> 0
    }
    fun open(tile: StartTile) {
        when (tile) {
            StartTile.Bauakten -> nav.select(Tab.Bauakten)
            StartTile.Jobs -> nav.select(Tab.Today)
            StartTile.Chat -> nav.openChat()
            StartTile.Customers -> nav.select(Tab.Customers)
            StartTile.Settings -> nav.select(Tab.More)
            StartTile.Calendar -> nav.push(Route.Calendar())
            StartTile.Dispatch -> nav.push(Route.Dispatch())
            StartTile.Inquiries -> nav.push(Route.Inquiries)
            StartTile.Week -> nav.push(Route.Week)
            StartTile.Tasks -> nav.push(Route.Tasks)
            StartTile.Timesheets -> nav.push(Route.Timesheets)
            StartTile.Absences -> nav.push(Route.Absences)
            StartTile.Fuel -> nav.push(Route.FuelReceipts)
            StartTile.Helpdesk -> nav.push(Route.Helpdesk)
            // Foto, Tagesbericht und Material fragen zuerst nach der Baustelle (heutige Einsätze stehen oben). Wer das Material aller
            // Baustellen sehen darf, kommt zur Liste.
            StartTile.Photo -> nav.create(CreateItem.Photo)
            StartTile.Diary -> nav.create(CreateItem.Diary)
            StartTile.Material -> if (MaterialOverview.visible(modules, permissions)) nav.push(Route.MaterialOverview) else nav.create(CreateItem.Material)
            StartTile.NewSite -> nav.create(CreateItem.NewSite)
        }
    }
    val planner = DispatchDesk.PERMISSION_MANAGE in permissions
    Column(Modifier.fillMaxSize().background(tones.canvas)) {
        StartHeader(today, tablet)
        BoxWithConstraints(Modifier.weight(1f).fillMaxWidth()) {
            val large = LocalDensity.current.fontScale >= 1.5f
            val columns = (if (tablet && maxWidth >= 900.dp) 6 else 3).let { if (large) it / 3 * 2 else it }
            val spacing = if (tablet) Space.l else 10.dp
            val edge = if (tablet) Space.xl else Space.l
            val top = if (tablet) Space.xl else Space.m
            val bottom = LocalAppBarHeight.current + top
            val rows = (tiles.size + columns - 1) / columns
            val insets = with(LocalDensity.current) { WindowInsets.navigationBars.getBottom(this).toDp() }
            // Alle Kacheln auf einen Blick, wenn der Platz reicht; sonst wird geblättert.
            val fitting = (maxHeight - insets - top - bottom - spacing * (rows - 1)) / rows
            val height = fitting.coerceIn(if (tablet) 130.dp else 84.dp, if (tablet) 230.dp else 122.dp)
            Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).windowInsetsPadding(WindowInsets.navigationBars)
                .padding(start = edge, end = edge, top = top, bottom = bottom).testTag("startTiles"), verticalArrangement = Arrangement.spacedBy(spacing)) {
                tiles.chunked(columns).forEach { line ->
                    Row(horizontalArrangement = Arrangement.spacedBy(spacing)) {
                        line.forEach { tile ->
                            StartTileCard(tile, if (tile == StartTile.Dispatch && !planner) "Wer fährt wohin" else tile.title, badge(tile),
                                if (tablet) 64.dp else 40.dp, height, Modifier.weight(1f)) { open(tile) }
                        }
                        repeat(columns - line.size) { Spacer(Modifier.weight(1f)) }
                    }
                }
            }
        }
    }
}

/** Blaue Kopfzeile: auf dem Telefon Bildmarke, Suche und Glocke, darunter Begrüßung, Datum und Übertragung. */
@Composable
private fun StartHeader(today: LocalDate, tablet: Boolean) {
    val session = LocalSession.current
    val nav = LocalNav.current
    var clock by remember { mutableStateOf(Live.clock()) }
    LaunchedEffect(Unit) { while (Live.polling) { delay(300_000); clock = Live.clock() } }
    if (!tablet) HeaderStatusBar()
    CompositionLocalProvider(LocalInHeader provides true, LocalContentColor provides Color.White) {
        Column(Modifier.fillMaxWidth().then(if (tablet) Modifier.background(tones.headerEnd) else Modifier.background(headerBrush()).statusBarsPadding())
            .padding(start = Space.l, end = Space.l, top = if (tablet) 12.dp else 6.dp, bottom = 14.dp)) {
            if (!tablet) Row(Modifier.fillMaxWidth().padding(bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                AppIconTile(34.dp)
                BarFontScale { Text("EstrichONE", fontSize = 17.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(start = 10.dp).weight(1f)) }
                DemoMark()
                IconButton(onClick = { nav.searchSites() }, modifier = Modifier.testTag("homeSearch")) { Icon(Icons.Outlined.Search, "Baustelle, Kunde oder Ort suchen") }
                NotificationAction()
            }
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    BarFontScale(1.6f) {
                        Text("${Dates.greeting(clock)}, ${PersonName.short(session.user.displayName)}", fontSize = 20.sp, lineHeight = 25.sp,
                            fontWeight = FontWeight.Bold, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.testTag("startGreeting"))
                        Text(Dates.long(today), style = MaterialTheme.typography.bodyMedium, color = Color.White.copy(alpha = 0.85f))
                    }
                }
                Spacer(Modifier.width(Space.s))
                TransferPill()
            }
        }
    }
}

/** Stand der Übertragung in der Kopfzeile der Startseite; öffnet die Synchronisation. */
@Composable
private fun TransferPill() {
    val session = LocalSession.current
    val nav = LocalNav.current
    val status by session.status.collectAsState()
    val (icon, text) = when {
        status.summary.hasProblems -> Icons.Outlined.ErrorOutline to "Prüfen"
        status.running -> Icons.Outlined.Sync to "Abgleich"
        status.offline -> Icons.Outlined.CloudOff to "Offline"
        status.summary.isSettled -> Icons.Outlined.CloudDone to "Übertragen"
        else -> Icons.Outlined.CloudUpload to "Wartet"
    }
    Row(
        Modifier.heightIn(min = 36.dp).clip(RoundedCornerShape(10.dp)).background(Color.White.copy(alpha = 0.16f)).clickable { nav.push(Route.Sync) }
            .semantics(mergeDescendants = true) { role = Role.Button }.padding(horizontal = 12.dp, vertical = 6.dp).testTag("startSync"),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(icon, null, modifier = Modifier.size(18.dp))
        Spacer(Modifier.width(6.dp))
        BarFontScale { Text(text, style = MaterialTheme.typography.labelLarge, fontWeight = FontWeight.SemiBold, maxLines = 1) }
    }
}

@Composable
private fun StartTileCard(tile: StartTile, title: String, badge: Int, iconSize: Dp, height: Dp, modifier: Modifier, onClick: () -> Unit) {
    Surface(onClick = onClick, modifier = modifier.testTag("startTile-${tile.name}").clearAndSetSemantics {
        contentDescription = listOfNotNull("$title, ${tile.detail}", "$badge offen".takeIf { badge > 0 }).joinToString(", ")
        role = Role.Button
        onClick { onClick(); true }
    }, shape = RoundedCornerShape(CardRadius), color = tones.card, border = BorderStroke(1.dp, tones.separator)) {
        Box(Modifier.heightIn(min = height), contentAlignment = Alignment.Center) {
            Column(Modifier.fillMaxWidth().padding(horizontal = 4.dp, vertical = 8.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                Box(Modifier.size(iconSize).clip(RoundedCornerShape(iconSize * 0.28f)).background(tile.tone.soft), contentAlignment = Alignment.Center) {
                    Icon(tile.icon, null, tint = tile.tone.ink, modifier = Modifier.size(iconSize * 0.56f))
                }
                Text(title, fontSize = if (iconSize > 50.dp) 15.sp else 13.5.sp, lineHeight = 18.sp, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center, maxLines = 1,
                    softWrap = false, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(top = 8.dp))
            }
            CountBadge(badge, Modifier.align(Alignment.TopEnd).padding(8.dp))
        }
    }
}

private val StartTile.icon: ImageVector
    get() = when (this) {
        StartTile.Bauakten -> Icons.Outlined.Apartment
        StartTile.Jobs -> Icons.Outlined.WbSunny
        StartTile.Calendar -> Icons.Outlined.CalendarMonth
        StartTile.Photo -> Icons.Outlined.PhotoCamera
        StartTile.Diary -> Icons.Outlined.EditNote
        StartTile.Material -> Icons.Outlined.Inventory2
        StartTile.Chat -> Icons.Outlined.ChatBubbleOutline
        StartTile.Customers -> Icons.Outlined.ContactPage
        StartTile.Dispatch -> Icons.Outlined.LocalShipping
        StartTile.Week -> Icons.AutoMirrored.Outlined.Assignment
        StartTile.Inquiries -> Icons.Outlined.Drafts
        StartTile.Tasks -> Icons.Outlined.CheckBox
        StartTile.Timesheets -> Icons.Outlined.Schedule
        StartTile.Absences -> Icons.Outlined.BeachAccess
        StartTile.Fuel -> Icons.Outlined.LocalGasStation
        StartTile.NewSite -> Icons.Outlined.Add
        StartTile.Helpdesk -> Icons.Outlined.SupportAgent
        StartTile.Settings -> Icons.Outlined.Settings
    }

/** Farbton nach der Bedeutung (docs/corporate-design.md). */
private val StartTile.tone: Tone
    get() = when (this) {
        StartTile.Bauakten, StartTile.Chat, StartTile.Customers, StartTile.Inquiries, StartTile.NewSite -> Tone.Blue
        StartTile.Jobs, StartTile.Calendar, StartTile.Dispatch, StartTile.Week -> Tone.Turquoise
        StartTile.Photo, StartTile.Diary, StartTile.Material -> Tone.Amber
        StartTile.Timesheets, StartTile.Absences, StartTile.Fuel -> Tone.Green
        StartTile.Tasks -> Tone.Coral
        StartTile.Helpdesk, StartTile.Settings -> Tone.Grey
    }
