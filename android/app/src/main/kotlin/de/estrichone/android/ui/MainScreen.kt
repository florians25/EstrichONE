package de.estrichone.android.ui

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.windowInsetsTopHeight
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.statusBars
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Apartment
import androidx.compose.material.icons.filled.Forum
import androidx.compose.material.icons.filled.MoreHoriz
import androidx.compose.material.icons.filled.People
import androidx.compose.material.icons.filled.WbSunny
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.Forum
import androidx.compose.material.icons.outlined.MoreHoriz
import androidx.compose.material.icons.outlined.People
import androidx.compose.material.icons.outlined.WbSunny
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBarDefaults
import androidx.compose.material3.NavigationRailDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.VerticalDivider
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.unit.dp
import de.estrichone.android.AppModel
import de.estrichone.android.Session
import de.estrichone.core.NotificationRoute

/**
 * Reiter: Heute, Baustellen, Chat, Kunden, Mehr. Erfassen gibt es nur noch in der Bauakte (Knopf „Erfassen“), damit immer
 * klar ist, zu welcher Baustelle Fotos, Tagebuch und Mängel gehören. Chat nur mit Chat-Recht und eingeschaltetem Modul.
 */
enum class Tab(val label: String, val selected: ImageVector, val icon: ImageVector) {
    Today("Heute", Icons.Filled.WbSunny, Icons.Outlined.WbSunny),
    Bauakten("Baustellen", Icons.Filled.Apartment, Icons.Outlined.Apartment),
    Chat("Chat", Icons.Filled.Forum, Icons.Outlined.Forum),
    Customers("Kunden", Icons.Filled.People, Icons.Outlined.People),
    More("Mehr", Icons.Filled.MoreHoriz, Icons.Outlined.MoreHoriz),
}

/** Ziele innerhalb der Reiter. */
sealed interface Route {
    data class Bauakte(val id: String) : Route
    data class Area(val bauakteId: String, val area: AreaKind) : Route
    /** Ganzer Tagesbericht (Telefon) mit Ergänzen, Bearbeiten und PDF. */
    data class DiaryEntry(val bauakteId: String, val entryId: String) : Route
    data class Photo(val fileId: String) : Route
    data class Customer(val id: String) : Route
    data class Chat(val id: String) : Route
    data class Ticket(val id: String) : Route
    data class Inspection(val bauakteId: String, val id: String?) : Route
    /** Basisdaten geführt erfassen, ab [step] (BasicsStep.raw) bzw. ab dem ersten Schritt mit Lücken. */
    data class Basics(val bauakteId: String, val step: String? = null) : Route
    data class Acceptance(val bauakteId: String, val id: String?) : Route
    data class Camera(val bauakteId: String, val scan: Boolean = false) : Route
    /** Materialbedarf der Bauakte im Vollbild; [focus]: Eingabe sofort bereit (Material anfordern), sonst nur die Liste (Alle anzeigen). */
    data class Material(val bauakteId: String, val focus: Boolean = true) : Route
    /** Angeforderte Positionen aller Baustellen (Recht „Material sehen“). */
    data object MaterialOverview : Route
    data object ChatList : Route
    data object Inbox : Route
    data class NotificationDetail(val item: de.estrichone.core.InboxNotification) : Route
    data object Tasks : Route
    data object Week : Route
    data object Absences : Route
    /** Antrag stellen; mit [changing] Änderungsantrag zu diesem genehmigten Antrag. */
    data class AbsenceRequest(val changing: de.estrichone.core.AbsenceRequestItem? = null) : Route
    data object AbsenceApprovals : Route
    /** Tankbelege: eigene Belege und neuen Beleg erfassen. */
    data object FuelReceipts : Route
    data object FuelReceiptNew : Route
    /** Disposition (Recht `planning.manage`) bzw. „Wer fährt wohin“; [day] JJJJ-MM-TT (leer = heute), [scene] nur für Screenshots. */
    data class Dispatch(val day: String? = null, val scene: String? = null) : Route
    /** Kolonnen und Fahrzeuge aus der Disposition; [day] JJJJ-MM-TT (leer = heute), [scene] nur für Screenshots. */
    data class CrewPlan(val day: String? = null, val scene: String? = null) : Route
    /**
     * Kalender mit Terminen und den Ebenen Baustellenplanung und Abwesenheiten; [scene] nur für Screenshots. Aus einer
     * Benachrichtigung: [day] (JJJJ-MM-TT) zeigen und den Termin [eventId] öffnen.
     */
    data class Calendar(val scene: String? = null, val eventId: String? = null, val day: String? = null) : Route
    data object Helpdesk : Route
    /** Anfragen der Kunden (Modul Anrufe und Anfragen, Recht „Kunden sehen“). */
    data object Inquiries : Route
    data class Inquiry(val id: String) : Route
    data object ReportProblem : Route
    /** IT: Meldung im Namen eines Melders aufnehmen (Anruf, E-Mail, vor Ort). */
    data object RecordTicket : Route
    /** Anleitung aus der Wissensdatenbank. */
    data class Article(val id: String) : Route
    data object Sync : Route
    data object Security : Route
    data object NotificationSettings : Route
    data object Appearance : Route
    data object About : Route
}

/** Navigation der Hauptansicht: je Reiter ein eigener Stapel. */
class Nav(initialTab: Tab) {
    var tab by mutableStateOf(initialTab)
    private val stacks = mutableStateMapOf<Tab, List<Route>>()
    /** Erfassen-Blatt der Bauakte mit dieser ID (Knopf „Erfassen“ in der Bauakte). */
    var captureOpenFor by mutableStateOf<String?>(null)
    var captureTask by mutableStateOf<CaptureRequest?>(null)
    /** Blatt „Einplanen“ bzw. „Verschieben“ der Schnelldisposition (Bauakte, Baustellenliste). */
    var planRequest by mutableStateOf<QuickPlanRequest?>(null)
    /** Zählt übernommene Änderungen der Planung, damit „Nächster Termin“ neu lädt; [planDay] = zuletzt geplanter Tag. */
    var planChanged by mutableStateOf(0)
    /** „Suchen“ auf „Heute“: Der Reiter „Baustellen“ setzt den Cursor in sein Suchfeld und den Wunsch zurück. */
    var opensSearch by mutableStateOf(false)
    var planDay: String? = null
    /** Kundenansicht (Fotos, Unterschrift) im Vollbild über der ganzen App. */
    var customerView by mutableStateOf<CustomerView?>(null)
    /** Entwurf, der nach einem Abstecher (Kamera) ohne Hinweis weitergeführt wird. */
    var resumedDraft: String? = null

    fun stack(tab: Tab = this.tab): List<Route> = stacks[tab] ?: emptyList()

    fun push(route: Route) {
        stacks[tab] = stack() + route
    }

    /** Neues Ziel statt des obersten (z. B. nach dem Anlegen). */
    fun replace(route: Route) {
        stacks[tab] = stack().dropLast(1) + route
    }

    fun back(): Boolean {
        val current = stack()
        if (current.isEmpty()) return false
        stacks[tab] = current.dropLast(1)
        return true
    }

    fun root() {
        stacks[tab] = emptyList()
    }

    fun select(target: Tab) {
        if (target == tab) root() else tab = target
    }

    /** Suche über alle Baustellen und Kunden öffnen. */
    fun searchSites() {
        stacks[Tab.Bauakten] = emptyList()
        tab = Tab.Bauakten
        opensSearch = true
    }

    /** Reiter „Chat“ öffnen, optional gleich eine Unterhaltung. */
    fun openChat(conversationId: String? = null) {
        tab = Tab.Chat
        stacks[Tab.Chat] = listOfNotNull(conversationId?.let { Route.Chat(it) })
    }

    /**
     * Erfassen aus „Heute“: Bauakte öffnen und dort erfassen (Foto: Kamera der Bauakte, sonst das Formular),
     * damit Zurück in der Bauakte landet.
     */
    fun captureIn(bauakteId: String, task: SiteTask, prefill: Map<String, String> = emptyMap()) {
        tab = Tab.Bauakten
        stacks[Tab.Bauakten] = listOfNotNull(Route.Bauakte(bauakteId), if (task == SiteTask.Photo) Route.Camera(bauakteId) else null)
        if (task != SiteTask.Photo) captureTask = CaptureRequest(task, bauakteId, prefill)
    }

    /** Ziel einer Benachrichtigung bzw. eines Links öffnen. */
    fun open(route: NotificationRoute) {
        when (route) {
            is NotificationRoute.Bauakte -> {
                tab = Tab.Bauakten
                val area = when (route.section) {
                    NotificationRoute.BauakteSection.Tasks -> AreaKind.Tasks
                    NotificationRoute.BauakteSection.Documents -> AreaKind.Documents
                    null -> null
                }
                stacks[tab] = listOfNotNull(Route.Bauakte(route.id), area?.let { Route.Area(route.id, it) })
            }
            is NotificationRoute.Absences -> { tab = Tab.More; stacks[tab] = listOfNotNull(Route.Absences, if (route.approvals) Route.AbsenceApprovals else null) }
            is NotificationRoute.Ticket -> { tab = Tab.More; stacks[tab] = listOf(Route.Helpdesk, Route.Ticket(route.id)) }
            is NotificationRoute.Inquiry -> { tab = Tab.More; stacks[tab] = listOf(Route.Inquiries, Route.Inquiry(route.id)) }
            is NotificationRoute.Planning -> { tab = Tab.More; stacks[tab] = listOf(Route.Dispatch(route.day)) }
            NotificationRoute.Tasks -> { tab = Tab.More; stacks[tab] = listOf(Route.Tasks) }
            is NotificationRoute.Chat -> openChat(route.conversationId)
            is NotificationRoute.Calendar -> { tab = Tab.Today; stacks[tab] = listOf(Route.Calendar(eventId = route.eventId, day = route.day)) }
            NotificationRoute.Inbox -> { tab = Tab.Today; stacks[tab] = listOf(Route.Inbox) }
        }
    }

    /** Startzustand setzen (Screenshots, Tests). */
    fun set(tab: Tab, routes: List<Route>) {
        this.tab = tab
        stacks[tab] = routes
    }
}

val LocalNav = staticCompositionLocalOf<Nav> { error("Keine Navigation") }
val LocalSession = staticCompositionLocalOf<Session> { error("Keine Sitzung") }
val LocalModel = staticCompositionLocalOf<AppModel> { error("Kein Modell") }

/** Höhe der oberen Leiste (Material 3, kompakt): darunter erscheint das Meldungsbanner. */
val TopBarHeight = 64.dp

/** Breite ab der Liste und Detail nebeneinander stehen (Tablet, quer). */
val TwoPaneWidth = 840.dp

@Composable
fun MainScreen(model: AppModel, session: Session, nav: Nav = remember { Nav(Tab.Today) }) {
    val chat by session.chat.collectAsState()
    val unreadTickets by session.unreadTickets.collectAsState()
    val chatAvailable = chat?.isAvailable == true
    val chatBadge = chat?.takeIf { it.isAvailable }?.unreadCount ?: 0
    val moreBadge = unreadTickets
    // Reiter „Kunden“ nur mit Recht „Kontakte sehen“ (Bauarbeiter nicht); ohne geladene Rechte sichtbar.
    val permissions by session.permissions.collectAsState()
    val seesCustomers = de.estrichone.core.BauakteRights.orUnknown(permissions).seesCustomer

    val banner by model.banner.collectAsState()
    // Angetippte Mitteilung: Ziel öffnen (Bauakte mit Bereich, Chat, Urlaub, Postfach …).
    val pending by model.pendingRoute.collectAsState()
    LaunchedEffect(pending) {
        pending?.let {
            nav.captureOpenFor = null
            nav.open(it)
            model.routeOpened()
        }
    }
    // Schnellzugriff des App-Symbols (Foto, Tagebuch, Mangel): in die Bauakte des laufenden bzw. nächsten Einsatzes von heute;
    // ohne Einsatz wird die Baustelle gewählt. „Synchronisation“ kommt aus der Mitteilung „Übertragung prüfen“.
    val action by model.pendingAction.collectAsState()
    LaunchedEffect(action) {
        val current = action ?: return@LaunchedEffect
        model.actionOpened()
        nav.captureOpenFor = null
        nav.customerView = null
        if (current == de.estrichone.android.MainActivity.ACTION_SYNC) {
            nav.set(Tab.Today, listOf(Route.Sync))
            return@LaunchedEffect
        }
        val task = when (current) {
            de.estrichone.core.QuickShortcut.DIARY -> SiteTask.Diary
            de.estrichone.core.QuickShortcut.DEFECT -> SiteTask.Defect
            else -> SiteTask.Photo
        }
        if (!task.isAvailable(session.modules.value, session.permissions.value)) return@LaunchedEffect
        val target = de.estrichone.core.QuickShortcut.target(session.cachedPlan(), java.time.LocalDate.now(de.estrichone.core.Dates.zone), Live.clock())
            ?.takeIf { session.service.bauakte(it) != null && session.service.canEdit(it) }
        if (target != null) nav.captureIn(target, task) else nav.captureTask = task.with(null)
    }
    BackHandler(enabled = nav.stack().isNotEmpty()) { nav.back() }

    CompositionLocalProvider(LocalNav provides nav, LocalSession provides session, LocalModel provides model) {
      Box(Modifier.fillMaxSize()) {
        val tabs = Tab.entries.filter { it != Tab.Chat || chatAvailable || nav.tab == Tab.Chat }
            .filter { it != Tab.Customers || seesCustomers || nav.tab == Tab.Customers }
        TabFrame(tabs, nav, badge = { tab ->
            when (tab) {
                Tab.Chat -> chatBadge
                Tab.More -> moreBadge
                else -> 0
            }
        }) {
            Box(Modifier.fillMaxSize().background(tones.canvas)) {
                Column(Modifier.fillMaxSize()) {
                    val banners by session.health.collectAsState()
                    val updateBanner = model.hasUpdateBanner
                    // Update-Ankündigung (Countdown) ganz oben; sie übernimmt dann die Statusleiste.
                    val serverUpdate by session.update.collectAsState()
                    val announcing = serverUpdate?.phase == "announce"
                    UpdateAnnounceBar(session)
                    Box(if (announcing) Modifier.consumeWindowInsets(WindowInsets.statusBars) else Modifier) { HealthStrip(session) }
                    // Neuere App-Version: Hinweis mit „Aktualisieren“ (unter einem Ausfall-Hinweis ohne eigene Statusleiste).
                    if (banners.isEmpty() && !announcing) UpdateBanner(model) else Box(Modifier.consumeWindowInsets(WindowInsets.statusBars)) { UpdateBanner(model) }
                    // Störung und Wartung auf allen Seiten außer „Heute“ (dort stehen sie als Karte).
                    val strip = noticeStripItem(session, visible = nav.tab != Tab.Today || nav.stack().isNotEmpty())
                    val covered = banners.isNotEmpty() || updateBanner || announcing
                    StripStatusBar(covered || strip != null)
                    if (strip != null) Box(if (covered) Modifier.consumeWindowInsets(WindowInsets.statusBars) else Modifier) { NoticeStrip(strip) }
                    // Unter einem Hinweis gehört die Statusleiste schon dem Hinweis.
                    Box(Modifier.weight(1f).then(if (covered || strip != null) Modifier.consumeWindowInsets(WindowInsets.statusBars) else Modifier)) {
                        TabContent(nav)
                        // Meldungen (Fehler, Warnung, Erfolg) oben unter der Navigationsleiste, nie von Tastatur oder unteren Knöpfen verdeckt.
                        MessageBannerHost(banner, model::dismissBanner,
                            Modifier.align(androidx.compose.ui.Alignment.TopCenter).windowInsetsPadding(WindowInsets.statusBars).padding(top = TopBarHeight))
                    }
                }
            }
        }
        // Kundenansicht: Vollbild über Inhalt und Navigation, damit beim Zeigen des Geräts nichts Internes zu sehen ist.
        nav.customerView?.let { view -> CustomerViewOverlay(view) { nav.customerView = null } }
        // Störung auf dem Server: eigene Seite, schließt sich von selbst, sobald der Abgleich wieder gelingt.
        ServerOutageOverlay(session)
        // Wartung und Update: Sperrbildschirm über allem (auch über Navigation und offenen Fenstern).
        SystemLockOverlay(session)
      }
        nav.captureOpenFor?.let { id -> CaptureHub(bauakteId = id, onDismiss = { nav.captureOpenFor = null }) }
        nav.captureTask?.let { request -> CaptureFlow(request, onDone = { nav.captureTask = null }) }
        QuickPlanHost(nav.planRequest, onClose = { nav.planRequest = null }) { day ->
            nav.planDay = day
            nav.planChanged += 1
        }
    }
}

/** Rahmen mit den Reitern: auf dem Telefon unten, in breiten Fenstern (Tablet) seitlich. */
@Composable
private fun TabFrame(tabs: List<Tab>, nav: Nav, badge: (Tab) -> Int, content: @Composable () -> Unit) {
    val configuration = LocalConfiguration.current
    val side = configuration.screenWidthDp >= 600 && configuration.screenHeightDp >= 480
    if (side) {
        Row(Modifier.fillMaxSize().background(tones.canvas)) {
            SideBar(tabs, nav, badge)
            VerticalDivider(color = tones.separator)
            Box(Modifier.weight(1f).consumeWindowInsets(NavigationRailDefaults.windowInsets.only(WindowInsetsSides.Start))) { content() }
        }
    } else {
        Column(Modifier.fillMaxSize().background(tones.canvas)) {
            Box(Modifier.weight(1f).consumeWindowInsets(NavigationBarDefaults.windowInsets.only(WindowInsetsSides.Bottom))) { content() }
            BottomBar(tabs, nav, badge)
        }
    }
}

/** Untere Leiste: Kartenfläche mit Linie oben, gewählter Reiter in der Akzentfarbe mit kurzem gelbem Strich am oberen Rand. */
@Composable
private fun BottomBar(tabs: List<Tab>, nav: Nav, badge: (Tab) -> Int) {
    Column(Modifier.fillMaxWidth().background(tones.card).testTag("bottomBar")) {
        HorizontalDivider(color = tones.separator)
        Row(Modifier.fillMaxWidth().windowInsetsPadding(NavigationBarDefaults.windowInsets).height(64.dp).selectableGroup()) {
            tabs.forEach { tab ->
                val selected = nav.tab == tab
                Box(Modifier.weight(1f).fillMaxHeight().selectable(selected, role = Role.Tab) { nav.select(tab) }, contentAlignment = Alignment.Center) {
                    if (selected) Box(Modifier.align(Alignment.TopCenter).size(width = 36.dp, height = 4.dp)
                        .clip(RoundedCornerShape(bottomStart = 4.dp, bottomEnd = 4.dp)).background(tones.yellow))
                    TabLabel(tab, selected, badge(tab))
                }
            }
        }
    }
}

/** Seitliche Leiste (Tablet) in denselben Farben; der gelbe Strich steht am linken Rand. */
@Composable
private fun SideBar(tabs: List<Tab>, nav: Nav, badge: (Tab) -> Int) {
    Column(Modifier.fillMaxHeight().background(tones.card).testTag("sideBar")) {
        // Hinter der Statusleiste und neben der Kopfzeile dieselbe blaue Fläche.
        Column(Modifier.width(RailWidth).background(if (BehindStatusBar.isBlue) tones.headerStart else tones.card)) {
            Spacer(Modifier.windowInsetsTopHeight(WindowInsets.statusBars))
            Spacer(Modifier.height(TopBarHeight))
        }
        Column(Modifier.weight(1f).windowInsetsPadding(NavigationRailDefaults.windowInsets.only(WindowInsetsSides.Start + WindowInsetsSides.Bottom))
            .verticalScroll(rememberScrollState()).padding(vertical = 8.dp).selectableGroup()) {
            tabs.forEach { tab ->
                val selected = nav.tab == tab
                Box(Modifier.size(width = RailWidth, height = 72.dp).selectable(selected, role = Role.Tab) { nav.select(tab) }, contentAlignment = Alignment.Center) {
                    if (selected) Box(Modifier.align(Alignment.CenterStart).size(width = 4.dp, height = 36.dp)
                        .clip(RoundedCornerShape(topEnd = 4.dp, bottomEnd = 4.dp)).background(tones.yellow))
                    TabLabel(tab, selected, badge(tab))
                }
            }
        }
    }
}

private val RailWidth = 88.dp

/** Umrisssymbol mit Zähler über der Beschriftung. */
@Composable
private fun TabLabel(tab: Tab, selected: Boolean, badge: Int) {
    val color = if (selected) MaterialTheme.colorScheme.primary else tones.textSecondary
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        if (badge > 0) {
            BadgedBox(badge = { BarFontScale { CountBadge(badge) } }) { Icon(tab.icon, if (tab == Tab.Chat) "$badge ungelesen" else null, tint = color) }
        } else {
            Icon(tab.icon, null, tint = color)
        }
        Spacer(Modifier.height(4.dp))
        // Fünf Reiter nebeneinander: „Baustellen“ bleibt auch bei großer Schrift in einer Zeile.
        BarFontScale(1.1f) {
            Text(tab.label, color = color, style = MaterialTheme.typography.labelMedium, fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
                maxLines = 1, softWrap = false)
        }
    }
}

@Composable
private fun TabContent(nav: Nav) {
    val stack = nav.stack()
    BoxWithConstraints(Modifier.fillMaxSize()) {
        // „Basisdaten erfassen“ nutzt die ganze Breite (eigene Schrittliste links), wie auf dem iPad.
        val twoPane = maxWidth >= TwoPaneWidth && nav.tab in setOf(Tab.Bauakten, Tab.Customers) && stack.lastOrNull() !is Route.Basics
        if (twoPane) {
            // Tablet: Liste links, Auswahl rechts (Liste + Detail wie auf dem iPad).
            Row(Modifier.fillMaxSize()) {
                Box(Modifier.width(400.dp).fillMaxHeight()) { RootScreen(nav.tab, selected = (stack.firstOrNull() as? Route.Bauakte)?.id ?: (stack.firstOrNull() as? Route.Customer)?.id) }
                VerticalDivider(color = tones.separator)
                Box(Modifier.weight(1f).fillMaxHeight()) {
                    val top = stack.lastOrNull()
                    if (top == null) {
                        // Leere rechte Hälfte: blaue Kopfzeile läuft über die ganze Breite durch.
                        Box(Modifier.fillMaxWidth().background(headerBrush()).windowInsetsPadding(WindowInsets.statusBars).height(TopBarHeight))
                        EmptyState(nav.tab.selected, if (nav.tab == Tab.Bauakten) "Baustelle wählen" else "Kunden wählen",
                            "Links auswählen, um die Details hier zu sehen.", Modifier.windowInsetsPadding(WindowInsets.statusBars).padding(top = 120.dp))
                    } else {
                        RouteScreen(top, twoPane = true)
                    }
                }
            }
        } else {
            AnimatedContent(stack.lastOrNull() to nav.tab, transitionSpec = { fadeIn() togetherWith fadeOut() }, label = "route") { (top, tab) ->
                if (top == null) RootScreen(tab, null) else RouteScreen(top, twoPane = false)
            }
        }
    }
}

@Composable
private fun RootScreen(tab: Tab, selected: String?) {
    when (tab) {
        Tab.Today -> HomeScreen()
        Tab.Chat -> ChatListScreen(root = true)
        Tab.Bauakten -> BauaktenScreen(selected)
        Tab.Customers -> CustomersScreen(selected)
        Tab.More -> MoreScreen()
    }
}

@Composable
private fun RouteScreen(route: Route, twoPane: Boolean) {
    when (route) {
        is Route.Bauakte -> BauakteScreen(route.id, showBack = !twoPane || LocalNav.current.stack().size > 1)
        is Route.Area -> AreaScreen(route.bauakteId, route.area)
        is Route.DiaryEntry -> DiaryEntryScreen(route.bauakteId, route.entryId)
        is Route.Photo -> PhotoScreen(route.fileId)
        is Route.Customer -> CustomerScreen(route.id, showBack = !twoPane)
        is Route.Chat -> ConversationScreen(route.id)
        is Route.Ticket -> TicketScreen(route.id)
        is Route.Inspection -> InspectionScreen(route.bauakteId, route.id)
        is Route.Basics -> BasicsScreen(route.bauakteId, route.step)
        is Route.Acceptance -> AcceptanceScreen(route.bauakteId, route.id)
        is Route.Camera -> CameraScreen(route.bauakteId, route.scan)
        is Route.Material -> MaterialScreen(route.bauakteId, route.focus)
        Route.MaterialOverview -> MaterialOverviewScreen()
        Route.ChatList -> ChatListScreen()
        Route.Inbox -> InboxScreen()
        is Route.NotificationDetail -> NotificationDetailScreen(route.item)
        Route.Tasks -> MyTasksScreen()
        Route.Week -> WeekScreen()
        Route.Absences -> AbsencesScreen()
        is Route.AbsenceRequest -> AbsenceRequestScreen(route.changing)
        Route.AbsenceApprovals -> AbsenceApprovalsScreen()
        Route.FuelReceipts -> FuelReceiptsScreen()
        Route.FuelReceiptNew -> FuelReceiptNewScreen()
        is Route.Dispatch -> DispatchScreen(route.day, route.scene)
        is Route.CrewPlan -> CrewPlanScreen(route.day, route.scene)
        is Route.Calendar -> CalendarScreen(route.scene, route.eventId, route.day)
        Route.Helpdesk -> HelpdeskScreen()
        Route.Inquiries -> InquiriesScreen()
        is Route.Inquiry -> InquiryScreen(route.id)
        Route.ReportProblem -> ReportProblemScreen()
        Route.RecordTicket -> RecordTicketScreen()
        is Route.Article -> ArticleScreen(route.id)
        Route.Sync -> SyncScreen()
        Route.Security -> SecurityScreen()
        Route.NotificationSettings -> NotificationSettingsScreen()
        Route.Appearance -> AppearanceScreen()
        Route.About -> AboutScreen()
    }
}
