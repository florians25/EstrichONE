import EstrichCore
import SwiftUI

/// Hauptnavigation: Start, Heute, Baustellen und Chat, dazu das Pluszeichen zum Erfassen. Auf dem iPhone schwebt sie unten
/// (Liquid Glass ab iOS 26), auf dem iPad steht sie oben in der Kopfzeile (`AppShell`). Alle weiteren Bereiche öffnen über die
/// Kacheln der Startseite.
struct MainTabView: View {
    enum Tab: Hashable {
        case start
        case today
        case bauakten
        case chat
        /// Ohne eigenen Platz in der Navigation, geöffnet über die Startseite.
        case customers
        /// Einstellungen.
        case more
        /// Nur auf dem iPad eigene Bereiche; auf dem iPhone Seiten der Startseite.
        case calendar
        case planning
        case inquiries
    }

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var selection: Tab = .start
    /// Seiten, die über die Startseite geöffnet sind.
    @State private var startPath: [HomeRoute] = []
    /// Meldungen mit neuer Antwort der IT (Zähler an der Kachel „Helpdesk“).
    @State private var unreadTickets = 0
    @State private var push = PushCenter.shared
    @State private var chatNavigation = ChatNavigation.shared
    /// Erfassen im Modus „Nur Ansicht“: erst bestätigen lassen.
    @State private var confirmsOverride = false
    /// Schnellaktion vom App-Symbol, aus Kurzbefehlen oder per Siri.
    @State private var quick = QuickActionCenter.shared
    @State private var quickCamera: Bauakte?
    @State private var quickDiary: Bauakte?
    @State private var quickDefect: Bauakte?
    @State private var quickVideo: Bauakte?
    @State private var quickMaterial: Bauakte?
    /// Schnellaktion ohne heutigen Einsatz und ohne zuletzt geöffnete Bauakte: erst die Baustelle wählen.
    @State private var quickPick: QuickAction?
    @State private var quickTodayIds: [UUID] = []
    @State private var toast: BannerMessage?
    @State private var showsOutage = false
    /// Reiter „Kunden“ nur mit Recht „Kontakte sehen“ (Bauarbeiter nicht); vor dem Laden der Rechte sichtbar.
    @State private var seesCustomers = true
    /// Eigene Rechte (zuletzt bekannter Stand) für die Bereiche und das Erfassen.
    @State private var granted: Set<String> = []

    /// Reiter „Chat“: solange der Chat nicht abgeschaltet ist (vor dem ersten Abgleich angenommen).
    private var showsChat: Bool { model.active?.sync?.chat?.isAvailable ?? true }

    private var chatUnread: Int {
        guard let chat = model.active?.sync?.chat, chat.isAvailable, !chat.readOnly else { return 0 }
        return chat.unreadCount
    }

    /// Ankündigung eines Updates, Störungen, „Nur Ansicht“ und wartende Übertragungen, auf allen Hauptseiten.
    @ViewBuilder
    private var noticeStrips: some View {
        if let sync = model.active?.sync {
            UpdateAnnounceBanner(sync: sync)
            SystemStatusStrip(sync: sync, showsNotices: selection != .today, openOutage: { showsOutage = true })
            TransferStrip(sync: sync)
        }
    }

    var body: some View {
        AppShell(selection: $selection, items: items, areas: areas, creates: CreateItem.available(modules: modules, permissions: granted),
                 unread: push.unreadCount, select: select, create: create, search: { quick.pending = .search },
                 openInbox: { open(.inbox) }, notices: { noticeStrips }) { page($0).tint(Theme.accent) }
        // Hinter der Statusleiste bleibt es blau, auch wenn in einer Unterhaltung Hinweise über der Kopfzeile stehen (weiße Uhrzeit lesbar).
        .background(alignment: .top) { Theme.header(colorScheme).top.ignoresSafeArea(edges: .top).frame(height: 1) }
        .modifier(ServerOutageSheet(sync: model.active?.sync, isPresented: $showsOutage))
        .readOnlyOverrideDialog(isPresented: $confirmsOverride, sync: model.active?.sync)
        .onChange(of: showsChat) { _, visible in
            if !visible, selection == .chat { selection = .start }
        }
        .onChange(of: chatNavigation.tabRequest) { _, _ in
            if showsChat { selection = .chat }
        }
        .task { applyShotScene() }
        // Ausgeblendete Hinweise des Benutzers: gelten für Karten, Zeile und Leiste auf allen Reitern.
        .task { NoticeDismissals.shared.load(user: model.active.map { "\($0.user.id)" } ?? "anon") }
        .task(id: quick.pending) { await runQuickAction() }
        .fullScreenCover(item: $quickCamera) { bauakte in
            CameraView(bauakte: bauakte) { count in
                quickCamera = nil
                if count > 0 { toast = count == 1 ? "Foto gespeichert" : "\(count) Fotos gespeichert" }
            }
        }
        .largeSheet(item: $quickDiary) { bauakte in
            NewDiaryEntryView(bauakteId: bauakte.id) { quickDiary = nil }
        }
        .largeSheet(item: $quickDefect) { bauakte in
            NewWorkItemView(bauakteId: bauakte.id, initialKind: .defect) {
                quickDefect = nil
            }
        }
        .fullScreenCover(item: $quickVideo) { bauakte in
            VideoCaptureView(bauakte: bauakte) { saved in
                quickVideo = nil
                if saved { toast = "Video gespeichert" }
            }
        }
        .fullScreenCover(item: $quickMaterial) { bauakte in
            MaterialRequestScreen(bauakte: bauakte) { quickMaterial = nil }
        }
        .largeSheet(item: $quickPick) { action in
            BauakteQuickPicker(title: Self.pickerTitle(action), todayIds: quickTodayIds) { bauakte in
                quickPick = nil
                guard let bauakte else { return }
                Task {
                    // Erst wenn die Auswahl geschlossen ist, Kamera bzw. Formular öffnen.
                    try? await Task.sleep(for: .milliseconds(450))
                    open(action, for: bauakte)
                }
            }
        }
        .toast($toast)
        .task(id: model.active?.sync?.revision) {
            unreadTickets = await TicketReadState.unreadCount(model: model)
            if let store = model.active?.sync?.store {
                granted = await MyPermissions(store: store).cached()
                seesCustomers = BauakteRights.orUnknown(granted).seesCustomer
                if !seesCustomers, selection == .customers { selection = .start }
            }
            if let sync = model.active?.sync, sync.chat == nil { await sync.refreshChat() }
            if let inbox = try? await model.active?.client.notifications() { push.setUnread(inbox: inbox) }
        }
        // Nach einem vollständigen Abgleich: Dokumente und Fotos der heutigen und kommenden Einsätze vorab laden.
        .task(id: model.active?.sync?.revision) {
            guard let sync = model.active?.sync, sync.lastOutcome == .completed else { return }
            let today = await TodayContext.bauakteIds(model: model)
            // Eigener Auftrag: läuft weiter, auch wenn inzwischen etwas erfasst wird.
            Task { await sync.offline.refresh(todayExtra: today) }
        }
        .task { push.refreshPermission() }
        // Neues APNs-Token (oder nach der Anmeldung) beim Server registrieren.
        // Je Token und angemeldeter Person: nach Anmeldung oder Benutzerwechsel erneut beim Server melden.
        .task(id: "\(push.token ?? "")|\(model.active?.user.id.uuidString ?? "")") { await push.upload(model: model) }
        .task(id: push.pendingReadId) {
            guard let id = push.pendingReadId, let client = model.active?.client else { return }
            try? await client.markNotificationRead(id)
            push.pendingReadId = nil
            if let inbox = try? await client.notifications() { push.setUnread(inbox: inbox) }
        }
        // Chat-Mitteilung angetippt: im Reiter „Chat“ öffnen (nicht als Blatt über einem anderen Reiter).
        .task(id: push.pendingRoute) {
            guard showsChat, case let .chat(conversation) = push.pendingRoute else { return }
            push.pendingRoute = nil
            openChat(conversation)
        }
        // Übrige Benachrichtigungen: Objekt als Blatt über dem aktuellen Reiter öffnen.
        .largeSheet(item: Binding(get: { sheetRoute }, set: { push.pendingRoute = $0 })) { route in
            NavigationStack {
                NotificationTargetView(route: route)
                    .toolbar {
                        ToolbarItem(placement: .cancellationAction) { Button("Schließen") { push.pendingRoute = nil } }
                    }
            }
        }
    }

    @ViewBuilder
    private func page(_ tab: Tab) -> some View {
        switch tab {
        case .start:
            StartView(path: $startPath, chatAvailable: showsChat, chatUnread: chatUnread, unreadTickets: unreadTickets, open: openTile)
        case .today: HomeView(openChat: { conversation in openChat(conversation) })
        case .bauakten: BauaktenListView()
        case .chat: ChatTabView()
        case .customers: CustomerDirectoryView()
        case .more: MoreView()
        case .calendar:
            NavigationStack {
                CalendarView().navigationDestination(for: HomeRoute.self) { HomeRoutePage(route: $0) }
            }
        case .planning: PadPlanningView(canPlan: granted.contains("planning.manage"))
        case .inquiries: PadInquiryView()
        }
    }

    // MARK: Bereiche

    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }

    /// iPad in voller Breite: Kalender, Planung und Anfragen sind eigene Bereiche.
    private var hasPadAreas: Bool { sizeClass == .regular && UIDevice.current.userInterfaceIdiom == .pad }

    private var items: [AppBarItem] {
        var items = [AppBarItem(tab: .start, title: "Start", symbol: "house"), AppBarItem(tab: .today, title: "Heute", symbol: "sun.max"),
                     AppBarItem(tab: .bauakten, title: "Baustellen", symbol: "building.2")]
        if showsChat { items.append(AppBarItem(tab: .chat, title: "Chat", symbol: "bubble.left", badge: chatUnread)) }
        return items
    }

    /// Bereiche hinter den Kacheln der Startseite (nur mit Modul und Recht).
    private var areas: [Tab] {
        var tabs: [Tab] = seesCustomers ? [.customers, .more] : [.more]
        if UIDevice.current.userInterfaceIdiom == .pad {
            if modules.isOn(AppModules.calendar) { tabs.append(.calendar) }
            if modules.isOn(AppModules.planning) { tabs.append(.planning) }
            if Inquiry.isVisible(modules: modules, permissions: granted) { tabs.append(.inquiries) }
        }
        return tabs
    }

    /// „Start“ führt immer zu den Kacheln, auch wenn dort noch eine Seite offen ist.
    private func select(_ tab: Tab) {
        if tab == .start { startPath = [] }
        selection = tab
    }

    /// Seite über der Startseite öffnen.
    private func open(_ route: HomeRoute) {
        startPath = [route]
        selection = .start
    }

    private func openTile(_ tile: StartTile) {
        switch tile {
        case .bauakten: selection = .bauakten
        case .jobs: selection = .today
        case .chat: openChat(nil)
        case .customers: selection = .customers
        case .settings: selection = .more
        case .calendar: if hasPadAreas { selection = .calendar } else { open(.calendar) }
        case .dispatch: if hasPadAreas { selection = .planning } else { open(.dispatch) }
        case .inquiries: if hasPadAreas { selection = .inquiries } else { open(.inquiries) }
        case .week: open(.week)
        case .tasks: open(.tasks)
        case .timesheets: open(.timesheets)
        case .absences: open(.absences)
        case .fuel: open(.fuel)
        case .helpdesk: open(.tickets)
        // Foto, Tagesbericht und Material fragen zuerst nach der Baustelle (heutige Einsätze stehen oben). Wer das Material aller
        // Baustellen sehen darf, kommt zur Liste; dort erfasst das Pluszeichen.
        case .photo: quick.ask(.photo)
        case .diary: quick.ask(.diary)
        case .material: if MaterialOverview.isVisible(modules: modules, permissions: granted) { open(.material) } else { quick.ask(.material) }
        case .newSite: create(.newSite)
        }
    }

    private func create(_ item: CreateItem) {
        switch item {
        case .photo: quick.ask(.photo)
        case .video: quick.ask(.video)
        case .diary: quick.ask(.diary)
        case .material: quick.ask(.material)
        case .newSite:
            selection = .bauakten
            quick.createsSite = true
        }
    }

    /// Benachrichtigung als Blatt; Chats öffnet der Reiter „Chat“.
    private var sheetRoute: NotificationRoute? {
        if showsChat, case .chat = push.pendingRoute { return nil }
        return push.pendingRoute
    }

    /// Reiter „Chat“ zeigen und dort die Unterhaltung öffnen (`nil` = Liste).
    private func openChat(_ conversation: UUID?) {
        guard showsChat else { return }
        selection = .chat
        chatNavigation.open(conversation)
    }

    /// Schnellaktion ausführen: Foto bzw. Bautagebuch für den heutigen Einsatz, sonst die zuletzt geöffnete Bauakte;
    /// ohne beides wird die Baustelle gewählt. Erfasst wird immer zu einer Bauakte.
    private func runQuickAction() async {
        guard let service = model.active?.service, let (action, asks) = quick.take() else { return }
        if action == .search {
            selection = .bauakten
            quick.opensSearch = true
            return
        }
        if model.active?.sync?.isReadOnly == true {
            confirmsOverride = true
            return
        }
        if action == .diary, model.active?.sync?.modules.isOn(AppModules.diary) == false {
            toast = .warning("Das Bautagebuch ist in Ihrem Betrieb nicht eingeschaltet.")
            return
        }
        if action == .defect, model.active?.sync?.modules.isOn(AppModules.defects) == false {
            toast = .warning("Mängel sind in Ihrem Betrieb nicht eingeschaltet.")
            return
        }
        quickTodayIds = await TodayContext.bauakteIds(model: model)
        if asks {
            quickPick = action
            return
        }
        var target: Bauakte?
        // Zuerst der laufende Einsatz (sonst der nächste heute), dann die übrigen Baustellen von heute.
        if let id = await TodayContext.currentBauakteId(model: model) ?? quickTodayIds.first {
            target = try? await service.bauakte(id)
        }
        if target == nil {
            target = try? await service.recentBauakten(limit: 1).first
        }
        guard let target else {
            quickPick = action
            return
        }
        open(action, for: target)
    }

    private static func pickerTitle(_ action: QuickAction) -> String {
        switch action {
        case .photo: "Fotos: Baustelle wählen"
        case .defect: "Mangel: Baustelle wählen"
        case .video: "Video: Baustelle wählen"
        case .material: "Material: Baustelle wählen"
        case .diary, .search: "Tagesbericht: Baustelle wählen"
        }
    }

    private func open(_ action: QuickAction, for bauakte: Bauakte) {
        switch action {
        case .photo: quickCamera = bauakte
        case .diary: quickDiary = bauakte
        case .defect: quickDefect = bauakte
        case .video: quickVideo = bauakte
        case .material: quickMaterial = bauakte
        case .search: break
        }
    }

    /// Screenshot-Modus: passenden Reiter wählen.
    private func applyShotScene() {
        guard let scene = shotScene else { return }
        let tab = UIDevice.current.userInterfaceIdiom == .pad ? ShotRoute.padTab(for: scene) : ShotRoute.tab(for: scene)
        if tab == .start, let route = ShotRoute.startPage(for: scene) { startPath = [route] }
        selection = tab == .chat && !showsChat ? .start : tab
    }
}

/// Reiter „Chat“: Unterhaltungen als Startseite des Reiters (mit „Neuer Chat“ und Microsoft Teams in der Leiste).
private struct ChatTabView: View {
    @Environment(\.horizontalSizeClass) private var sizeClass

    var body: some View {
        if sizeClass == .regular {
            PadChatView()
        } else {
            NavigationStack {
                ChatListView(isTab: true)
                    .rootToolbar()
            }
        }
    }
}

/// Öffnet eine Unterhaltung im Reiter „Chat“ (aus „Heute“ oder einer Mitteilung).
@MainActor
@Observable
final class ChatNavigation {
    static let shared = ChatNavigation()

    /// Unterhaltung, die der Reiter als Nächstes öffnet.
    var pendingConversation: UUID?
    /// Zähler, damit dieselbe Unterhaltung auch ein zweites Mal geöffnet wird.
    private(set) var request = 0

    func open(_ conversation: UUID?) {
        pendingConversation = conversation
        request += 1
    }

    /// Zähler für „Reiter Chat zeigen“ (aus einer Bauakte; die Hauptnavigation wechselt dann den Reiter).
    private(set) var tabRequest = 0

    /// Reiter „Chat“ zeigen und dort die Unterhaltung öffnen (`nil` = Liste).
    func show(_ conversation: UUID?) {
        open(conversation)
        tabRequest += 1
    }
}

/// Zuordnung der Screenshot-Bildschirme zu den Reitern.
enum ShotRoute {
    /// iPad: Kalender, Planung und Anfragen sind eigene Bereiche.
    static func padTab(for scene: String) -> MainTabView.Tab {
        switch scene.split(separator: "-").first.map(String.init) ?? scene {
        case "kalender": .calendar
        case "disposition", "dispo", "besetzung", "woche": .planning
        case "anfragen", "anfrage": .inquiries
        default: tab(for: scene)
        }
    }

    /// Seite, die über der Startseite geöffnet ist.
    static func startPage(for scene: String) -> HomeRoute? {
        switch scene.split(separator: "-").first.map(String.init) ?? scene {
        case "anfragen", "anfrage": .inquiries
        case "material": .material
        case "meldung": .tickets
        case "aufgaben": .tasks
        case "woche": .week
        case "abwesenheit": .absences
        case "disposition", "dispo", "besetzung": .dispatch
        case "tankbelege", "tankbeleg": .fuel
        case "stundenzettel", "akkord": .timesheets
        case "kalender": .calendar
        default: nil
        }
    }

    static func tab(for scene: String) -> MainTabView.Tab {
        let prefix = scene.split(separator: "-").first.map(String.init) ?? scene
        switch prefix {
        case "baustellen", "bauakte", "archiv", "bereich", "tagesberichte", "neu", "erstbegehung", "abnahme", "foto", "kamera", "raum", "tagebuch", "mangel", "messung", "basisdaten", "abschnitt", "protokoll", "kontakt", "rechnungsplan", "lexware", "aufmass": return .bauakten
        case "kunden", "kundenkarte", "kundenkarte-lexware", "kundenkarte-adresse": return .customers
        case "chat": return .chat
        case "start", "anfragen", "anfrage", "material", "meldung", "aufgaben", "woche", "abwesenheit", "disposition", "dispo", "besetzung", "tankbelege", "tankbeleg", "stundenzettel", "akkord", "kalender": return .start
        case "mehr", "sicherheit", "sync", "postfach": return .more
        default: return .today
        }
    }
}

/// Gemeinsame Werkzeugleiste der Reiter-Startseiten: im Demomodus eine Kennzeichnung mit „Beenden“, bei Wartung ein
/// Hinweis. Nichts liegt über der Statusleiste oder verdeckt Inhalte.
struct RootToolbar: ViewModifier {
    /// Wartungssymbol oben links; die Heute-Seite zeigt die Wartung selbst (Hinweis und Abgleich-Symbol).
    var showsMaintenance = true
    @Environment(AppModel.self) private var model
    /// iPad: Beides steht in der Kopfzeile neben der Bildmarke (`RootBarMarks`).
    @Environment(\.hasPadBar) private var padBar

    func body(content: Content) -> some View {
        content
            .toolbar {
                if !padBar, model.isDemo, !ShotOptions.hidesDemoMarks {
                    ToolbarItem(placement: .topBarLeading) { DemoMark() }
                }
                if !padBar, showsMaintenance, MaintenanceMark.message(model) != nil {
                    ToolbarItem(placement: .topBarLeading) { MaintenanceMark() }
                }
            }
    }
}

/// Kennzeichen in der Kopfzeile des iPads: Demomodus und Wartung des Servers.
struct RootBarMarks: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        if model.isDemo, !ShotOptions.hidesDemoMarks {
            DemoMark()
                .padding(.horizontal, Space.m)
                .frame(height: Size.minTap)
                .background(Color(hex: 0x06173A), in: Capsule())
        }
        if MaintenanceMark.message(model) != nil {
            MaintenanceMark()
                .labelStyle(.iconOnly)
                .frame(width: Size.minTap, height: Size.minTap)
                .background(Theme.warningSoft, in: Circle())
        }
    }
}

private struct DemoMark: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        Menu {
            Section("Demomodus mit Beispieldaten. Es werden keine Daten gesendet.") {
                Button("Demo beenden", systemImage: "xmark.circle", role: .destructive) { model.requestDemo(false) }
                    .accessibilityIdentifier("endDemoButton")
            }
            DemoDisruptionMenu()
        } label: {
            Text("Demo")
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(.white)
        }
        .accessibilityLabel("Demomodus")
        .accessibilityIdentifier("demoBanner")
    }
}

private struct MaintenanceMark: View {
    @Environment(AppModel.self) private var model
    @State private var explains = false

    var body: some View {
        Button { explains = true } label: {
            Label("Wartung", systemImage: "wrench.and.screwdriver.fill")
                .foregroundStyle(Theme.warning)
        }
        .accessibilityIdentifier("maintenanceBanner")
        .accessibilityHint(Self.message(model) ?? "")
        .alert("Wartung des Servers", isPresented: $explains) {
            Button("OK", role: .cancel) {}
        } message: {
            Text("\(Self.message(model) ?? "Der Server wird gewartet.")\n\n\(note)")
        }
    }

    private var note: String {
        let sync = model.active?.sync
        if sync?.isRejectedByMaintenance == true { return "Sie können weiterarbeiten. Einträge bleiben auf dem Gerät und werden nach der Wartung übertragen." }
        return sync?.notices?.maintenance?.locksApps == false
            ? "Als Administrator können Sie weiterarbeiten. Alle anderen arbeiten mit den Daten auf dem Gerät weiter."
            : "Als Administrator können Sie weiterarbeiten. Für alle anderen ist die App bis zum Ende der Wartung gesperrt."
    }

    /// Text zur laufenden Wartung; ohne Wartung `nil`.
    static func message(_ model: AppModel) -> String? {
        guard let sync = model.active?.sync else { return nil }
        if let message = sync.maintenanceMessage { return message }
        if let maintenance = sync.notices?.maintenance, maintenance.active { return maintenance.message ?? "Der Server wird gewartet." }
        return nil
    }
}

extension View {
    func rootToolbar(showsMaintenance: Bool = true) -> some View { modifier(RootToolbar(showsMaintenance: showsMaintenance)) }
}

/// Demomodus: Störungen vorführen, wie sie im Betrieb auftreten können. Der Demoserver antwortet dann wie der echte.
private struct DemoDisruptionMenu: View {
    @Environment(AppModel.self) private var model
    @State private var state = DemoSwitchState()

    var body: some View {
        Section("Störungen vorführen") {
            Toggle("Backup-Server ausgefallen", systemImage: "externaldrive.badge.exclamationmark", isOn: binding(.backup))
            Toggle("Archiv-Server ausgefallen", systemImage: "archivebox", isOn: binding(.archive))
            Toggle("Server nicht erreichbar (Nur Ansicht)", systemImage: "wifi.slash", isOn: binding(.outage))
            Button("Wartung starten (sperrt die App)", systemImage: "wrench.and.screwdriver") {
                DemoSwitches.shared.startMaintenance()
                refresh()
            }
        }
    }

    private enum Switch {
        case backup, archive, outage
    }

    private func binding(_ which: Switch) -> Binding<Bool> {
        Binding(get: {
            _ = state.tick
            switch which {
            case .backup: return DemoSwitches.shared.backupDown
            case .archive: return DemoSwitches.shared.archiveDown
            case .outage: return DemoSwitches.shared.outage
            }
        }, set: { value in
            switch which {
            case .backup: DemoSwitches.shared.backupDown = value
            case .archive: DemoSwitches.shared.archiveDown = value
            case .outage: DemoSwitches.shared.outage = value
            }
            state.tick += 1
            refresh(outageStarted: which == .outage && value)
        })
    }

    private func refresh(outageStarted: Bool = false) {
        guard let sync = model.active?.sync else { return }
        sync.forceHealthRefresh()
        Task {
            await sync.run()
            // „Nur Ansicht“ greift nach 5 Minuten ohne Server; für die Vorführung wird die Zeit vorgespult.
            if outageStarted { sync.backdateLastContact(minutes: 6) }
        }
    }
}

@MainActor
@Observable
private final class DemoSwitchState {
    var tick = 0
}
