package de.estrichone.android.ui

import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.EditNote
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.PhotoCamera
import androidx.compose.material.icons.outlined.Search
import androidx.compose.material.icons.outlined.Videocam
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import de.estrichone.android.R

// Navigation wie auf iOS: auf dem Telefon eine schwebende Leiste mit Pluszeichen, auf dem Tablet die Bereiche in der blauen Kopfzeile.

/** Hinzufügen einer Seite, übernommen vom Pluszeichen der Navigation. */
class PageAdd(val onClick: () -> Unit, val modifier: Modifier, val icon: @Composable () -> Unit, val text: @Composable () -> Unit)

/** Tablet: Knöpfe einer Seite in der Kopfzeile. */
class PageBar(val back: (() -> Unit)?, val actions: @Composable () -> Unit)

/** Was die gezeigten Seiten der Navigation mitteilen. [tablet]: Kopfzeile mit den Bereichen statt der schwebenden Leiste. */
class AppBarState(val tablet: Boolean) {
    val adds = mutableStateListOf<State<PageAdd>>()
    val pages = mutableStateListOf<State<PageBar>>()
}

/** Navigation um die Seite herum; `null` in eigenen Fenstern und auf Seiten ohne Navigation. */
val LocalAppBar = compositionLocalOf<AppBarState?> { null }

/** Platz, den die schwebende Navigation unten braucht. */
val LocalAppBarHeight = compositionLocalOf { 0.dp }

/** Höhe der schwebenden Leiste und der Platz samt Abstand zum Inhalt. */
private val BarSize = 62.dp
val AppBarSpace = 74.dp

/** Meldet das Hinzufügen der Seite bei der Navigation an; `false`, wenn die Seite ihren Knopf selbst zeigt. */
@Composable
internal fun publishesAdd(onClick: () -> Unit, modifier: Modifier, icon: @Composable () -> Unit, text: @Composable () -> Unit): Boolean {
    val bar = LocalAppBar.current ?: return false
    val current = rememberUpdatedState(PageAdd(onClick, modifier, icon, text))
    DisposableEffect(bar) {
        bar.adds.add(current)
        onDispose { bar.adds.remove(current) }
    }
    return true
}

/** Meldet die Knöpfe der Seite in der Kopfzeile des Tablets an. */
@Composable
internal fun PublishPageBar(bar: AppBarState, back: (() -> Unit)?, actions: @Composable () -> Unit) {
    val current = rememberUpdatedState(PageBar(back, actions))
    DisposableEffect(bar) {
        bar.pages.add(current)
        onDispose { bar.pages.remove(current) }
    }
}

/** Bildmarke wie das App-Symbol. */
@Composable
fun AppIconTile(size: Dp, modifier: Modifier = Modifier) {
    val shape = RoundedCornerShape(size * 0.24f)
    Box(modifier.size(size).clip(shape).background(Brush.verticalGradient(listOf(Color(0xFF0B2E66), Color(0xFF061536))))
        .border(1.dp, Color.White.copy(alpha = 0.16f), shape), contentAlignment = Alignment.Center) {
        Image(painterResource(R.drawable.ic_launcher_foreground), null, modifier = Modifier.size(size * 1.35f))
    }
}

/** Telefon: schwebende Leiste mit den Hauptbereichen, daneben das Pluszeichen zum Erfassen. */
@Composable
fun FloatingAppBar(tabs: List<Tab>, nav: Nav, state: AppBarState, badge: (Tab) -> Int, modifier: Modifier = Modifier) {
    val active = nav.tab.takeIf { it in tabs } ?: Tab.Start
    Row(
        modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Bottom + WindowInsetsSides.Horizontal))
            .padding(start = Space.l, end = Space.l, bottom = Space.s).testTag("bottomBar"),
        horizontalArrangement = Arrangement.spacedBy(Space.m, Alignment.CenterHorizontally), verticalAlignment = Alignment.CenterVertically,
    ) {
        Row(
            Modifier.weight(1f, fill = false).widthIn(max = 420.dp).height(BarSize).shadow(10.dp, CircleShape).clip(CircleShape).background(tones.card)
                .border(1.dp, tones.separator, CircleShape).padding(4.dp).selectableGroup(),
        ) {
            tabs.forEach { tab -> BarItem(tab, tab == active, badge(tab), Modifier.weight(1f)) { nav.select(tab) } }
        }
        PlusButton(nav, state, BarSize, Modifier.shadow(10.dp, CircleShape))
    }
}

@Composable
private fun BarItem(tab: Tab, selected: Boolean, badge: Int, modifier: Modifier, onClick: () -> Unit) {
    val color = if (selected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface
    Column(
        modifier.fillMaxHeight().clip(CircleShape).background(if (selected) MaterialTheme.colorScheme.primary.copy(alpha = 0.14f) else Color.Transparent)
            .selectable(selected, role = Role.Tab, onClick = onClick).testTag("tab-${tab.label}"),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
    ) {
        BarFontScale(1.1f) {
            Box {
                Icon(if (selected) tab.selected else tab.icon, if (badge > 0) "$badge neu" else null, tint = color, modifier = Modifier.size(24.dp))
                CountBadge(badge, Modifier.align(Alignment.TopEnd).offset(x = 12.dp, y = (-5).dp))
            }
            Text(tab.label, color = color, fontSize = 11.5.sp, lineHeight = 14.sp, fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium, maxLines = 1, softWrap = false)
        }
    }
}

/** Tablet: blaue Kopfzeile mit Bildmarke und Zurück links, den Bereichen in der Mitte und den Knöpfen der Seite rechts. */
@Composable
fun TabletTopBar(tabs: List<Tab>, nav: Nav, state: AppBarState, badge: (Tab) -> Int) {
    val active = nav.tab.takeIf { it in tabs } ?: Tab.Start
    HeaderStatusBar()
    CompositionLocalProvider(LocalInHeader provides true, LocalContentColor provides Color.White) {
        BoxWithConstraints(Modifier.fillMaxWidth().background(headerBrush())
            .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Top + WindowInsetsSides.Horizontal)).testTag("sideBar")) {
            // Schmal: Nur der gewählte Bereich ist beschriftet, damit links und rechts Platz bleibt.
            val compact = maxWidth < 960.dp
            Box(Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = 6.dp).height(52.dp)) {
                Row(Modifier.align(Alignment.CenterStart), verticalAlignment = Alignment.CenterVertically) {
                    AppIconTile(42.dp, Modifier.clickable(onClickLabel = "Startseite", role = Role.Button) { nav.tab = Tab.Start; nav.root() }
                        .semantics { contentDescription = "Startseite" })
                    state.pages.lastOrNull { it.value.back != null }?.value?.back?.let { back ->
                        IconButton(onClick = back) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Zurück") }
                    }
                    DemoMark()
                    SyncPill()
                }
                Row(Modifier.align(Alignment.Center).clip(CircleShape).background(HeaderButton).border(1.dp, Color.White.copy(alpha = 0.14f), CircleShape)
                    .padding(4.dp).selectableGroup(), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    tabs.forEach { tab -> TopItem(tab, tab == active, badge(tab), compact) { nav.select(tab) } }
                }
                Row(Modifier.align(Alignment.CenterEnd), verticalAlignment = Alignment.CenterVertically) {
                    val pages = state.pages.map { it.value }
                    // Unterseiten zeigen nur ihre eigenen Knöpfe, damit die Bereiche in der Mitte frei bleiben.
                    if (pages.none { it.back != null }) {
                        IconButton(onClick = { nav.searchSites() }, modifier = Modifier.testTag("homeSearch")) { Icon(Icons.Outlined.Search, "Baustelle, Kunde oder Ort suchen") }
                        NotificationAction()
                    }
                    pages.forEach { page -> page.actions() }
                    Spacer(Modifier.width(2.dp))
                    PlusButton(nav, state, 42.dp)
                }
            }
        }
    }
}

@Composable
private fun TopItem(tab: Tab, selected: Boolean, badge: Int, compact: Boolean, onClick: () -> Unit) {
    val color = if (selected) NavyLight else Color.White
    Row(
        Modifier.height(42.dp).clip(CircleShape).background(if (selected) Color.White else Color.Transparent).selectable(selected, role = Role.Tab, onClick = onClick)
            .then(if (compact && !selected) Modifier.semantics { contentDescription = tab.label } else Modifier)
            .padding(horizontal = if (compact) 12.dp else 16.dp).testTag("tab-${tab.label}"),
        horizontalArrangement = Arrangement.spacedBy(Space.s), verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(if (selected) tab.selected else tab.icon, null, tint = color, modifier = Modifier.size(20.dp))
        BarFontScale(1.1f) {
            if (!compact || selected) Text(tab.label, color = color, style = MaterialTheme.typography.labelLarge, fontWeight = FontWeight.SemiBold, maxLines = 1, softWrap = false)
            CountBadge(badge)
        }
    }
}

/** Pluszeichen: das Hinzufügen der Seite, sonst ein Menü mit allem, was sich erfassen lässt. */
@Composable
private fun PlusButton(nav: Nav, state: AppBarState, size: Dp, modifier: Modifier = Modifier) {
    val session = LocalSession.current
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val adds = state.adds.map { it.value }
    val items = CreateItem.entries.filter { it.isAvailable(modules, permissions) }
    if (adds.isEmpty() && items.isEmpty()) return
    var open by remember { mutableStateOf(false) }
    Box {
        val single = adds.singleOrNull()
        Box(
            modifier.size(size).clip(CircleShape).background(Sky).then(single?.modifier ?: Modifier.testTag("appBarPlus"))
                .clickable(role = Role.Button) { if (single != null) single.onClick() else open = true },
            contentAlignment = Alignment.Center,
        ) {
            Icon(Icons.Filled.Add, if (single == null) "Hinzufügen" else null, tint = OnSky, modifier = Modifier.size(if (size > 50.dp) 30.dp else 24.dp))
            // Nur für TalkBack und Tests: die Beschriftung der Aktion dieser Seite.
            if (single != null) Box(Modifier.size(1.dp).alpha(0f)) { single.icon(); single.text() }
        }
        DropdownMenu(expanded = open, onDismissRequest = { open = false }, containerColor = tones.card, shape = RoundedCornerShape(CardRadius)) {
            CompositionLocalProvider(LocalInHeader provides false, LocalContentColor provides MaterialTheme.colorScheme.onSurface) {
                if (adds.isNotEmpty()) adds.forEach { add ->
                    DropdownMenuItem(text = add.text, leadingIcon = add.icon, modifier = add.modifier, onClick = { open = false; add.onClick() })
                } else items.forEach { item ->
                    DropdownMenuItem(text = { Text(item.title) }, leadingIcon = { Icon(item.icon, null, tint = MaterialTheme.colorScheme.primary) },
                        onClick = { open = false; nav.create(item) })
                }
            }
        }
    }
}

/** Eintrag im Menü am Pluszeichen. */
enum class CreateItem(val title: String, val icon: ImageVector) {
    Photo("Foto aufnehmen", Icons.Outlined.PhotoCamera),
    Video("Video aufnehmen", Icons.Outlined.Videocam),
    Diary("Tagesbericht", Icons.Outlined.EditNote),
    Material("Material erfassen", Icons.Outlined.Inventory2),
    NewSite("Neue Baustelle", Icons.Outlined.Apartment);

    /** Nur, was Module und Rechte erlauben. */
    fun isAvailable(modules: de.estrichone.core.AppModules, permissions: Set<String>): Boolean = when (this) {
        Photo -> SiteTask.Photo.isAvailable(modules, permissions)
        Video -> SiteTask.Video.isAvailable(modules, permissions)
        Diary -> SiteTask.Diary.isAvailable(modules, permissions)
        Material -> SiteTask.Material.isAvailable(modules, permissions)
        NewSite -> de.estrichone.core.BauakteRights.orUnknown(permissions).createsBauakten
    }
}
