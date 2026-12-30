import EstrichCore
import SwiftUI

/// Bereich „Mehr“: Person und Abgleich oben, Benachrichtigungen, Planung (Disposition bzw. „Wer fährt wohin“, Meine Woche),
/// Service, Gerät und Server, Sperren und Abmelden (07, Abschnitt 2).
struct MoreView: View {
    enum Route: String, Identifiable, Hashable {
        case sync, tasks, dispatch, week, calendar, absences, tickets, inbox, chat, security, device, fuel, timesheets, inquiries, material
        var id: String { rawValue }
    }

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    /// iPad: Kalender, Planung und Anfragen stehen in der Navigationsleiste links.
    @Environment(\.hasPadRail) private var rail
    @State private var route: Route?
    @State private var confirmSignOut = false
    @State private var unsentBeforeSignOut = 0
    @State private var reporting = false
    @State private var unreadTickets = 0
    @State private var push = PushCenter.shared
    @State private var crewChats: [TeamsCrewChat] = []
    /// Recht „Eigene Tankbelege erfassen“ (zuletzt bekannter Stand).
    @State private var canRecordFuel = false
    /// Recht zur Planung (`planning.manage`, zuletzt bekannter Stand): „Disposition“ statt „Wer fährt wohin“.
    @State private var canPlan = false
    /// Alle eigenen Rechte (zuletzt bekannter Stand), z. B. für „Stundenzettel“.
    @State private var granted: Set<String> = []

    /// Module der Suite (zuletzt bekannter Stand; ohne Angabe alles an).
    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }

    /// Kalender: Modul an und „Kalender nutzen“ (bei älteren Rollen „Planung sehen“).
    private var showsCalendar: Bool {
        modules.isOn(AppModules.calendar) && (granted.contains("calendar.read") || granted.contains("planning.read"))
    }

    /// Stundenzettel: Modul an und ein Recht zum Bearbeiten, Freigeben oder Akkord pflegen.
    private var showsTimesheets: Bool { TimesheetAccess(modules: modules, permissions: granted).isVisible }

    /// Materialanforderungen aller Baustellen: Modul „Bestellungen“ und Recht „Material sehen“.
    private var showsMaterial: Bool { MaterialOverview.isVisible(modules: modules, permissions: granted) }

    private var splits: Bool { sizeClass == .regular }
    /// iPad: rechts gezeigte Seite; ohne Wahl die Benachrichtigungen.
    private var shownRoute: Route? { splits ? route ?? .inbox : nil }

    var body: some View {
        Group {
            if splits {
                PadSplit(selection: $route) {
                    NavigationStack { list }
                } detail: {
                    NavigationStack {
                        page(shownRoute ?? .inbox)
                            .navigationDestination(for: HomeRoute.self) { HomeRoutePage(route: $0) }
                    }
                    .id(shownRoute)
                }
            } else {
                NavigationStack {
                    list
                        .navigationDestination(item: $route) { page($0) }
                        .navigationDestination(for: HomeRoute.self) { HomeRoutePage(route: $0) }
                }
            }
        }
        .confirmationDialog("Abmelden?", isPresented: $confirmSignOut, titleVisibility: .visible) {
            Button(unsentBeforeSignOut > 0 ? "Trotzdem abmelden und Daten löschen" : "Abmelden", role: .destructive) {
                Task { await model.signOut() }
            }
        } message: {
            if unsentBeforeSignOut > 0 {
                Text("\(unsentBeforeSignOut) Änderungen sind noch nicht übertragen. Beim Abmelden gehen sie verloren. Bitte vorher eine Verbindung herstellen und die Übertragung abwarten.")
            }
        }
        .largeSheet(isPresented: $reporting) {
            ReportProblemView { reporting = false }
        }
        .task { applyShotScene() }
        .task(id: model.active?.sync?.revision ?? 0) {
            if let store = model.active?.sync?.store {
                let granted = await MyPermissions(store: store).cached()
                self.granted = granted
                canRecordFuel = granted.contains("fuel.record")
                canPlan = granted.contains("planning.manage")
            }
        }
        .task(id: model.active?.sync?.teams?.available == true) {
            crewChats = model.active?.sync?.teams?.available == true ? await model.active?.client.myTeamsCrewChats() ?? [] : []
        }
        .task(id: "\(model.active?.sync?.revision ?? 0)|\(route == nil)") {
            if route == nil || splits { unreadTickets = await TicketReadState.unreadCount(model: model) }
        }
    }

    @ViewBuilder
    private func page(_ route: Route) -> some View {
        switch route {
        case .sync: if let sync = model.active?.sync { SyncView(sync: sync) }
        case .tasks: MyTasksView()
        case .dispatch: DispatchView()
        case .week: MyWeekView()
        case .calendar: CalendarView()
        case .absences: AbsenceOverviewView()
        case .tickets: MyTicketsView()
        case .inbox: NotificationInboxView()
        case .chat: ChatListView()
        case .security: LockSettingsView()
        case .device: DeviceAndAppView()
        case .fuel: FuelReceiptsView()
        case .inquiries: InquiryListView()
        case .material: MaterialOverviewView()
        case .timesheets: TimesheetListView()
        }
    }

    /// iPhone: Bereiche ohne eigenen Reiter stehen oben als Kacheln, sonst (geteilter Bildschirm) als Zeilen.
    private var showsAreaTiles: Bool { !rail && !splits && !areaTiles.isEmpty }

    /// Kalender, Planung und Anfragen als Kacheln (nur mit Modul und Recht).
    private var areaTiles: [AreaTile] {
        var tiles: [AreaTile] = []
        if showsCalendar { tiles.append(AreaTile(id: "calendarRow", title: "Kalender", symbol: "calendar") { route = .calendar }) }
        if modules.isOn(AppModules.planning) {
            tiles.append(AreaTile(id: "dispatchRow", title: canPlan ? "Disposition" : "Wer fährt wohin", symbol: "car.2") { route = .dispatch })
            tiles.append(AreaTile(id: "weekRow", title: "Meine Woche", symbol: "list.bullet.clipboard") { route = .week })
        }
        if Inquiry.isVisible(modules: modules, permissions: granted) {
            tiles.append(AreaTile(id: "inquiriesRow", title: "Anfragen", symbol: "envelope.open") { route = .inquiries })
        }
        if showsMaterial {
            tiles.append(AreaTile(id: "materialRow", title: "Material", symbol: "shippingbox") { route = .material })
        }
        return tiles
    }

    private var list: some View {
        List {
            if let user = model.active?.user {
                Section {
                    HStack(spacing: Space.m) {
                        Avatar(name: user.displayName, size: 56)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(user.displayName)
                                .font(Typo.headline)
                                .accessibilityIdentifier("currentUserName")
                            Text([user.userName, model.deviceRegistration?.name].compactMap { $0 }.joined(separator: ", "))
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                        }
                    }
                    .padding(.vertical, Space.xs)
                    if let sync = model.active?.sync {
                        Button { route = .sync } label: {
                            row("Synchronisation", symbol: "arrow.triangle.2.circlepath", detail: syncDetail(sync), detailTint: syncTint(sync))
                        }
                        .accessibilityIdentifier("syncLink")
                        .selectedRow(shownRoute == .sync)
                    }
                }
            }

            if showsAreaTiles {
                Section {
                    AreaTilesGrid(tiles: areaTiles).freeCardRow()
                }
            }

            Section {
                Button { route = .inbox } label: {
                    row("Benachrichtigungen", symbol: "bell", detail: push.unreadCount > 0 ? "\(push.unreadCount) neu" : pushDetail,
                        detailTint: push.unreadCount > 0 ? Theme.accent : Theme.textSecondary)
                }
                .accessibilityIdentifier("inboxRow")
                .selectedRow(shownRoute == .inbox)
                // Der Chat hat einen eigenen Reiter und steht hier nicht noch einmal.
                // Microsoft Teams (Modus „Teams“ oder „beides“): öffnet die Teams-App; dazu die Teams-Chats der eigenen Kolonnen.
                if let teams = model.active?.sync?.teams, teams.available {
                    Button { Task { await TeamsOpener.open(teams.homeTargets) } } label: {
                        row("Microsoft Teams", symbol: "person.2.wave.2", detail: teams.siteTeamName, detailTint: Theme.textSecondary)
                    }
                    .accessibilityIdentifier("teamsRow")
                    ForEach(crewChats) { chat in
                        Button { Task { await TeamsOpener.open(chat.targets) } } label: {
                            row(chat.title, symbol: "person.3", detail: "Teams-Chat", detailTint: Theme.textSecondary)
                        }
                        .accessibilityIdentifier("teamsCrewChatRow")
                    }
                }
            }

            let showsInquiries = !rail && Inquiry.isVisible(modules: modules, permissions: granted)
            if !showsAreaTiles, showsInquiries || showsMaterial {
                Section("Büro") {
                    if showsInquiries {
                        Button { route = .inquiries } label: { row("Anfragen", symbol: "envelope.open") }
                            .accessibilityIdentifier("inquiriesRow")
                    }
                    if showsMaterial {
                        Button { route = .material } label: { row("Materialanforderungen", symbol: "shippingbox") }
                            .accessibilityIdentifier("materialRow")
                            .selectedRow(shownRoute == .material)
                    }
                }
            }

            // Planung: Planer öffnen hier die Disposition (Schnelldisposition), alle anderen „Wer fährt wohin“.
            if !rail, !showsAreaTiles, modules.isOn(AppModules.planning) || showsCalendar {
                Section("Planung") {
                    if showsCalendar {
                        Button { route = .calendar } label: { row("Kalender", symbol: "calendar.badge.clock") }
                            .accessibilityIdentifier("calendarRow")
                    }
                    if modules.isOn(AppModules.planning) {
                        Button { route = .dispatch } label: {
                            row(canPlan ? "Disposition" : "Wer fährt wohin", symbol: "car.2")
                        }
                        .accessibilityIdentifier("dispatchRow")
                        Button { route = .week } label: { row("Meine Woche", symbol: "calendar") }
                            .accessibilityIdentifier("weekRow")
                    }
                }
            }

            // Systemeinstellungen › Module: Einträge abgeschalteter Module erscheinen nicht. Meine Aufgaben steht auf
            // „Heute“ und hier nicht noch einmal.
            if modules.anyOn(AppModules.absence, AppModules.helpdesk) || (modules.isOn(AppModules.fuel) && canRecordFuel) || showsTimesheets {
                Section("Service") {
                    if modules.isOn(AppModules.absence) {
                        Button { route = .absences } label: { row("Urlaub und Abwesenheit", symbol: "sun.max") }
                            .accessibilityIdentifier("absencesRow")
                            .selectedRow(shownRoute == .absences)
                    }
                    if showsTimesheets {
                        Button { route = .timesheets } label: { row("Stundenzettel", symbol: "clock.badge.checkmark") }
                            .accessibilityIdentifier("timesheetsRow")
                            .selectedRow(shownRoute == .timesheets)
                    }
                    if modules.isOn(AppModules.fuel), canRecordFuel {
                        Button { route = .fuel } label: { row("Tankbelege", symbol: "fuelpump") }
                            .accessibilityIdentifier("fuelReceiptsRow")
                            .selectedRow(shownRoute == .fuel)
                    }
                    if modules.isOn(AppModules.helpdesk) {
                        Button { route = .tickets } label: {
                            row("IT-Service/Helpdesk", symbol: "tray.full", detail: unreadTickets > 0 ? "\(unreadTickets) neu" : nil,
                                detailTint: Theme.accent)
                        }
                        .accessibilityIdentifier("helpdeskRow")
                        .selectedRow(shownRoute == .tickets)
                        Button { reporting = true } label: { row("Problem melden", symbol: "exclamationmark.bubble", chevron: false) }
                            .accessibilityIdentifier("reportProblemButton")
                    }
                }
            }

            Section {
                if let registration = model.deviceRegistration, registration.kind == .personal, model.active != nil {
                    Button { route = .security } label: {
                        row(securityTitle, symbol: securitySymbol, detail: model.lockPreferences.delay.title)
                    }
                    .accessibilityIdentifier("lockSettingsRow")
                    .selectedRow(shownRoute == .security)
                }
                Button { route = .device } label: {
                    row("Gerät, Server und App", symbol: "iphone", detail: model.updates.showsBanner ? "Update" : nil, detailTint: Theme.accent)
                }
                .accessibilityIdentifier("deviceRow")
                .selectedRow(shownRoute == .device)
            }

            Section {
                if model.isPoolDevice {
                    Button { model.lock() } label: { row("Benutzer wechseln", symbol: "person.2", chevron: false) }
                        .accessibilityIdentifier("switchUserButton")
                } else {
                    Button { model.lock() } label: { row("Sperren", symbol: "lock", chevron: false) }
                        .accessibilityIdentifier("lockButton")
                }
                Button(role: .destructive) {
                    Task {
                        unsentBeforeSignOut = await model.unsentItems()
                        confirmSignOut = true
                    }
                } label: {
                    row("Abmelden", symbol: "rectangle.portrait.and.arrow.right", tint: Theme.danger, titleColor: Theme.danger, chevron: false)
                }
                .accessibilityIdentifier("signOutButton")
            } footer: {
                Text("Abmelden beendet die Sitzung und löscht Ihre Daten auf diesem Gerät.")
            }
        }
        .listStyle(.insetGrouped)
        .contentMargins(.top, Space.m, for: .scrollContent)
        .pageTitle("Mehr")
        .navigationBarTitleDisplayMode(.inline)
        .rootToolbar()
    }

    private func row(_ title: String, symbol: String, detail: String? = nil, detailTint: Color = Theme.textSecondary,
                     tint: Color = Theme.accent, titleColor: Color = Theme.textPrimary, chevron: Bool = true) -> some View {
        HStack(spacing: Space.m) {
            IconBadge(symbol: symbol, tint: tint, background: tint.opacity(0.12), size: 30)
            Text(title).font(Typo.body).foregroundStyle(titleColor)
            Spacer(minLength: Space.s)
            if let detail {
                Text(detail).font(Typo.subhead).foregroundStyle(detailTint).lineLimit(1)
            }
            if chevron { Chevron() }
        }
        .frame(minHeight: 36)
        .contentShape(Rectangle())
    }

    private func syncDetail(_ sync: SyncController) -> String {
        if sync.isRunning { return "läuft …" }
        if sync.maintenanceMessage != nil { return "Wartung" }
        if sync.isOffline { return "offline" }
        if sync.summary?.hasProblems == true { return "bitte prüfen" }
        if let summary = sync.summary, !summary.isSettled { return "\(summary.pendingOperations + summary.pendingUploads) ausstehend" }
        return "aktuell"
    }

    private func syncTint(_ sync: SyncController) -> Color {
        if sync.summary?.hasProblems == true { return Theme.danger }
        if sync.maintenanceMessage != nil { return Theme.warning }
        return Theme.textSecondary
    }

    /// Screenshot-Modus: Unterseite öffnen.
    private func applyShotScene() {
        switch shotScene {
        case "sync", "sync-warteschlange": route = .sync
        case "sicherheit": route = .security
        case "mehr-zuruecksetzen", "mehr-speicher": route = .device
        case let scene? where scene.hasPrefix("postfach"): route = .inbox
        case let scene? where scene.hasPrefix("dispo") || scene.hasPrefix("besetzung"): route = .dispatch
        case "tankbelege", "tankbeleg-neu": route = .fuel
        case "aufgaben": route = .tasks
        case "anfragen", "anfrage-detail": route = .inquiries
        case let scene? where scene.hasPrefix("material-"): route = .material
        case let scene? where scene.hasPrefix("stundenzettel"): route = .timesheets
        case "woche": route = .week
        case let scene? where scene.hasPrefix("kalender"): route = .calendar
        case "abwesenheit", "abwesenheit-antrag", "abwesenheit-genehmigung", "abwesenheit-aenderung": route = .absences
        case "meldung", "meldung-detail", "meldung-bearbeitung", "meldung-bewertung", "meldung-it", "meldung-aufnehmen", "meldung-anleitung", "meldung-support": route = .tickets
        default: break
        }
    }

    /// „Sperre und Face ID“ – Bezeichnung nach der Biometrie des Geräts (Aufnahmen: wie auf einem iPhone mit Face ID).
    private var securityBiometry: BiometryKind { shotScene != nil ? .faceID : BiometryKind.current }
    private var securityTitle: String {
        securityBiometry == .none ? "Sperre und Gerätecode" : "Sperre und \(securityBiometry.name)"
    }
    private var securitySymbol: String { securityBiometry == .none ? "lock" : securityBiometry.symbol }

    private var pushDetail: String? {
        switch push.permission {
        case .allowed: "Push an"
        case .denied: "Push aus"
        default: nil
        }
    }

    static func describe(_ status: DeviceStatus) -> String {
        switch status {
        case .pending: "wartet auf Freigabe"
        case .active: "freigegeben"
        case .locked: "gesperrt"
        case .retired: "entfernt"
        }
    }
}

/// Mehr › „Gerät, Server und App“: alles, was selten gebraucht wird – Gerät, Server, App-Update, Konto und Zurücksetzen.
struct DeviceAndAppView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var confirmReset = false
    @State private var confirmDeletion = false
    @State private var deletionRequested = false
    @State private var usage: StorageUsage?
    @State private var clearing = false
    @State private var toast: BannerMessage?

    var body: some View {
        List {
            if let registration = model.deviceRegistration {
                Section("Dieses Gerät") {
                    LabeledContent("Name", value: registration.name)
                    LabeledContent("Nutzung", value: registration.kind == .pool ? "Poolgerät" : "Persönliches Gerät")
                    LabeledContent("Status", value: MoreView.describe(registration.status))
                }
            }

            if let sync = model.active?.sync {
                storageSection(sync)
            }

            if let server = model.server {
                Section("Server") {
                    ServerDetails(server: server)
                        .listRowInsets(EdgeInsets())
                }
            }

            AppUpdateSection()

            Section {
                if model.active != nil {
                    Button("Konto löschen beantragen", role: .destructive) { confirmDeletion = true }
                        .accessibilityIdentifier("requestAccountDeletion")
                }
                Button("App zurücksetzen", role: .destructive) { confirmReset = true }
                    .accessibilityIdentifier("resetAppButton")
            } footer: {
                Text("EstrichONE \(AppEnvironment.appVersionText)")
            }
        }
        .listStyle(.insetGrouped)
        .pageTitle("Gerät, Server und App")
        .navigationBarTitleDisplayMode(.inline)
        .refreshable { await model.refreshDeviceStatus() }
        .confirmationDialog("Konto löschen beantragen?", isPresented: $confirmDeletion, titleVisibility: .visible) {
            Button("Löschung beantragen", role: .destructive) { Task { await requestDeletion() } }
        } message: {
            Text("Die Administration Ihres Betriebs erhält einen Antrag über den Helpdesk und löscht Ihr Benutzerkonto samt persönlicher Daten (gesetzliche Aufbewahrungspflichten ausgenommen). Bis dahin können Sie die App weiter nutzen.")
        }
        .alert("Antrag gestellt", isPresented: $deletionRequested) {
            Button("OK", role: .cancel) {}
        } message: {
            Text("Der Antrag liegt im Helpdesk. Zum sofortigen Entfernen Ihrer Daten von diesem Gerät: Abmelden.")
        }
        .resetAppConfirmation(isPresented: $confirmReset)
        .toast($toast)
        .task(id: model.active?.sync?.revision) {
            usage = await model.active?.sync?.storageUsage()
        }
        .task {
            // Screenshot-Modus: Rückfrage „App zurücksetzen“ zeigen.
            if shotScene == "mehr-zuruecksetzen" { confirmReset = true }
        }
    }

    /// Speicher: was die App belegt, was davon noch hochgeladen werden muss, und „Cache leeren“ (nie Unhochgeladenes).
    private func storageSection(_ sync: SyncController) -> some View {
        Section {
            LabeledContent {
                if let usage {
                    Text(Self.megabytes(usage.total)).monospacedDigit()
                } else {
                    ProgressView()
                }
            } label: {
                Text("Belegt durch EstrichONE")
                if let usage {
                    Text(usage.pendingUpload > 0 ? "davon \(Self.megabytes(usage.pendingUpload)) noch nicht hochgeladen" : "alles hochgeladen")
                }
            }
            .accessibilityElement(children: .combine)
            .accessibilityIdentifier("storageUsage")
            Button {
                Task { await clearCache(sync) }
            } label: {
                HStack {
                    Text("Cache leeren")
                    Spacer()
                    if clearing { ProgressView() } else { Text(releasableText).foregroundStyle(.secondary) }
                }
            }
            .disabled(clearing || usage == nil)
            .accessibilityIdentifier("clearCacheButton")
        } header: {
            Text("Speicher")
        } footer: {
            Text("Nicht übertragene Daten bleiben erhalten.")
        }
    }

    private var releasableText: String {
        guard let usage, usage.releasable > 0 else { return "" }
        return "etwa \(Self.megabytes(usage.releasable))"
    }

    private func clearCache(_ sync: SyncController) async {
        clearing = true
        let before = usage?.total ?? 0
        await sync.clearCache(thumbnails: model.active?.thumbnails)
        let after = await sync.storageUsage()
        usage = after
        clearing = false
        let freed = max(0, before - after.total)
        toast = freed > 0 ? "\(Self.megabytes(freed)) freigegeben" : "Cache geleert"
    }

    static func megabytes(_ bytes: Int64) -> String {
        ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file)
    }

    /// Apple-Vorgabe 5.1.1(v): Löschung des Kontos aus der App heraus anstoßen. Konten legt der Betrieb an; der Antrag
    /// geht als Meldung an die Administration (offline vorgemerkt), die das Konto im Web löscht.
    private func requestDeletion() async {
        let name = model.active?.user.displayName ?? ""
        _ = try? await model.report(NewTicket(title: "Antrag auf Löschung meines Benutzerkontos",
                                              description: "\(name) beantragt in der App die Löschung des eigenen Benutzerkontos und der persönlichen Daten.",
                                              category: .access), includeDiagnostics: false, attachments: [])
        deletionRequested = true
    }
}
