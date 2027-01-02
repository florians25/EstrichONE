package de.estrichone.android.ui

import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.material3.ScaffoldDefaults
import androidx.compose.foundation.layout.add
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.Box
import androidx.compose.ui.Alignment
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.outlined.Forum
import androidx.compose.material.icons.outlined.Notifications
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.material3.rememberTopAppBarState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.material.icons.filled.Build
import androidx.compose.material3.HorizontalDivider
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/**
 * Seitengerüst. Telefon: blaue Kopfzeile bis unter die Statusleiste mit Titel und runden dunklen Knöpfen, unten Platz für die
 * schwebende Navigation. Tablet: Zurück und Knöpfe stehen in der Kopfzeile mit den Bereichen, der Titel über dem Inhalt (neben einer Liste
 * ohne Titel, dort nennt der Inhalt sich selbst).
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ScreenScaffold(
    title: String,
    root: Boolean = false,
    showBack: Boolean = !root,
    subtitle: String? = null,
    /** Vor dem Titel, z. B. das Bild einer Unterhaltung im Chat. */
    titleLeading: (@Composable () -> Unit)? = null,
    /** Tippen auf den Titel (Chat: Info zur Unterhaltung). */
    onTitleClick: (() -> Unit)? = null,
    /** Hinter dem Titel, z. B. ein Pfeil für eine aufklappbare Auswahl (Kalender: Monatsübersicht). */
    titleTrailing: (@Composable () -> Unit)? = null,
    /** Statt einer Seite zurück, z. B. Rückfrage bei nicht gespeicherten Änderungen. */
    onBack: (() -> Unit)? = null,
    actions: @Composable RowScope.() -> Unit = {},
    floating: @Composable () -> Unit = {},
    bottomBar: @Composable () -> Unit = {},
    content: @Composable (PaddingValues) -> Unit,
) {
    val nav = LocalNav.current
    val bar = LocalAppBar.current
    val tablet = bar?.takeIf { it.tablet }
    val titleRow: @Composable () -> Unit = {
        Row(if (onTitleClick != null) Modifier.clickable(onClick = onTitleClick) else Modifier, verticalAlignment = Alignment.CenterVertically) {
            if (titleLeading != null) {
                titleLeading()
                Spacer(Modifier.width(12.dp))
            }
            BarFontScale {
                Column(Modifier.weight(1f, fill = false)) {
                    Text(title, maxLines = 1, overflow = TextOverflow.Ellipsis, style = MaterialTheme.typography.titleLarge.copy(fontSize = if (tablet != null) 20.sp else 18.sp))
                    if (subtitle != null) Text(subtitle, maxLines = 1, overflow = TextOverflow.Ellipsis, style = MaterialTheme.typography.bodySmall,
                        color = if (tablet != null) tones.textSecondary else HeaderSecondary)
                }
            }
            titleTrailing?.invoke()
        }
    }
    if (tablet != null) PublishPageBar(tablet, if (showBack) (onBack ?: { nav.back(); Unit }) else null) {
        Row(verticalAlignment = Alignment.CenterVertically) { actions() }
    }
    val behavior = TopAppBarDefaults.pinnedScrollBehavior(rememberTopAppBarState())
    Scaffold(
        modifier = Modifier.nestedScroll(behavior.nestedScrollConnection),
        containerColor = tones.canvas,
        topBar = {
            if (tablet != null) {
                // Neben einer Liste nur, wenn der Titel etwas öffnet (Unterhaltung im Chat).
                if (!LocalTwoPane.current || onTitleClick != null) Box(Modifier.fillMaxWidth().padding(start = 20.dp, end = 20.dp, top = 14.dp, bottom = 6.dp)) { titleRow() }
            } else {
                HeaderStatusBar()
                TopAppBar(
                    title = titleRow,
                    // Bereiche ohne eigenen Platz in der Navigation (Kunden, Einstellungen) führen zurück zur Startseite.
                    navigationIcon = {
                        if (showBack || (root && !nav.tab.inBar && nav.stack().isEmpty())) IconButton(onClick = { onBack?.invoke() ?: nav.back() }) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Zurück") }
                    },
                    actions = {
                        if (root) DemoMark()
                        actions()
                    },
                    modifier = Modifier.background(headerBrush()), colors = headerColors(), scrollBehavior = behavior,
                )
            }
        },
        // Das Pluszeichen der Navigation übernimmt die Aktion der Seite; ohne Navigation steht hier der eigene Knopf.
        floatingActionButton = floating,
        bottomBar = bottomBar,
        contentWindowInsets = ScaffoldDefaults.contentWindowInsets.add(WindowInsets(bottom = LocalAppBarHeight.current)),
        content = content,
    )
}

/** Schrift in Kopfzeile und Navigation: begrenzt ([max]), weil die Leisten eine feste Höhe haben (wie iOS); der Inhalt wächst voll mit. */
@Composable
fun BarFontScale(max: Float = 1.3f, content: @Composable () -> Unit) {
    val density = androidx.compose.ui.platform.LocalDensity.current
    androidx.compose.runtime.CompositionLocalProvider(
        androidx.compose.ui.platform.LocalDensity provides androidx.compose.ui.unit.Density(density.density, minOf(density.fontScale, max)), content = content)
}

/** „Demo“ oben links mit Menü (Demo beenden, Störungen vorführen). */
@Composable
fun DemoMark() {
    val session = LocalSession.current
    val model = LocalModel.current
    val demo = session.demo ?: return
    var open by remember { mutableStateOf(false) }
    var tick by remember { mutableStateOf(0) }
    Box {
        Text("Demo", color = Color.White, style = MaterialTheme.typography.labelMedium,
            modifier = Modifier.padding(end = 4.dp).clip(RoundedCornerShape(16.dp)).background(HeaderButton).clickable { open = true }
                .padding(horizontal = 10.dp, vertical = 6.dp))
        DropdownMenu(expanded = open, onDismissRequest = { open = false }) {
            Text("Demomodus mit Beispieldaten. Es werden keine Daten gesendet.", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary,
                modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp))
            HorizontalDivider()
            fun refresh() { tick++; session.synchronizeNow() }
            DropdownMenuItem(text = { Text((if (demo.backupDown) "✓ " else "") + "Backup-Server ausgefallen") }, onClick = { demo.backupDown = !demo.backupDown; refresh() })
            DropdownMenuItem(text = { Text((if (demo.archiveDown) "✓ " else "") + "Archiv-Server ausgefallen") }, onClick = { demo.archiveDown = !demo.archiveDown; refresh() })
            DropdownMenuItem(text = { Text(if (demo.maintenance) "Wartung beenden" else "Wartung starten") }, leadingIcon = { Icon(Icons.Filled.Build, null) },
                onClick = { demo.maintenanceLocksApps = true; demo.maintenance = !demo.maintenance; refresh() })
            DropdownMenuItem(text = { Text((if (demo.itAgent) "✓ " else "") + "Als IT-Bearbeiter") }, onClick = { demo.itAgent = !demo.itAgent; refresh() })
            HorizontalDivider()
            DropdownMenuItem(text = { Text("Demo beenden", color = tones.danger) }, onClick = { open = false; model.endDemo() })
        }
    }
}

/** Chat- und Postfach-Symbol mit Zahl (wie oben rechts auf iOS). */
@Composable
fun InboxActions() {
    val session = LocalSession.current
    val nav = LocalNav.current
    val chat by session.chat.collectAsState()
    val unread by session.unreadNotifications.collectAsState()
    if (chat?.isAvailable == true) {
        IconButton(onClick = { nav.openChat() }) {
            BadgedBox(badge = { CountBadge(chat?.unreadCount ?: 0) }) { Icon(Icons.Outlined.Forum, "Chat") }
        }
    }
    IconButton(onClick = { nav.push(Route.Inbox) }) {
        BadgedBox(badge = { CountBadge(unread) }) { Icon(Icons.Outlined.Notifications, "Benachrichtigungen") }
    }
}

/** Nur die Glocke mit Zahl (Heute: Chat und Abgleich stehen im Menü „⋮“). */
@Composable
fun NotificationAction() {
    val nav = LocalNav.current
    val unread by LocalSession.current.unreadNotifications.collectAsState()
    IconButton(onClick = { nav.push(Route.Inbox) }) {
        BadgedBox(badge = { CountBadge(unread) }) { Icon(Icons.Outlined.Notifications, "Benachrichtigungen") }
    }
}

/** Bestätigung vor Aktionen mit Datenverlust. */
@Composable
fun ConfirmDialog(title: String, text: String, confirm: String, onConfirm: () -> Unit, onDismiss: () -> Unit, destructive: Boolean = true) {
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(title) },
        text = { Text(text) },
        confirmButton = { TextButton(onClick = { onDismiss(); onConfirm() }) { Text(confirm, color = if (destructive) tones.danger else MaterialTheme.colorScheme.primary) } },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } },
    )
}

/** Inhalt der Seite mit Standardabständen. */
fun PaddingValues.content(extraBottom: Int = 24): PaddingValues = PaddingValues(
    start = 16.dp, end = 16.dp, top = calculateTopPadding() + 8.dp, bottom = calculateBottomPadding() + extraBottom.dp,
)

@Composable
fun Fill(modifier: Modifier = Modifier, content: @Composable () -> Unit) = Box(modifier.fillMaxSize()) { content() }
