import EstrichCore
import SwiftUI

/// Startseite: Begrüßung mit Datum und Stand der Übertragung, darunter nur Kacheln, eine je Bereich der App. Welche Kacheln
/// erscheinen, bestimmt `StartTile.available` (Module und Rechte). Zähler zeigen, wo etwas wartet.
struct StartView: View {
    @Binding var path: [HomeRoute]
    let chatAvailable: Bool
    let chatUnread: Int
    let unreadTickets: Int
    let open: (StartTile) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.hasPadBar) private var padBar
    @Environment(\.dynamicTypeSize) private var typeSize
    @State private var push = PushCenter.shared
    @State private var permissions: Set<String> = []
    @State private var jobsToday = 0
    @State private var openTasks = 0
    @State private var openInquiries = 0
    @State private var now = Date.now

    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }
    private var tiles: [StartTile] { StartTile.available(modules: modules, permissions: permissions, chatAvailable: chatAvailable) }
    private var syncState: SyncBadgeState { SyncBadgeState.make(model.active?.sync) }

    var body: some View {
        NavigationStack(path: $path) {
            grid
                .safeAreaInset(edge: .top, spacing: 0) { if !padBar { header } }
                .pageTitle("Start", joinsHeader: true)
                .toolbar { bar }
                .rootToolbar(showsMaintenance: false)
                .navigationDestination(for: HomeRoute.self) { HomeRoutePage(route: $0) }
        }
        .task(id: model.active?.sync?.revision) { await load() }
        .task(id: shotScene) {
            // Begrüßung nach der Tageszeit: für Aufnahmen fest 9:41 wie die Statusleiste.
            while !Task.isCancelled {
                now = shotScene == nil ? .now : (Calendar.current.date(bySettingHour: 9, minute: 41, second: 0, of: .now) ?? .now)
                try? await Task.sleep(for: .seconds(300))
            }
        }
    }

    // MARK: Kopf

    private var greeting: String {
        let parts = TodayHints.greeting(name: model.active?.user.displayName ?? "", hour: Calendar.current.component(.hour, from: now))
        return [parts.salutation, parts.name].compactMap { $0 }.joined(separator: " ")
    }

    private var dateText: String { Date.now.formatted(.dateTime.weekday(.wide).day().month(.wide)) }

    private var header: some View {
        BrandHeader {
            SyncPill(state: syncState) { path.append(.sync) }
                .disabled(model.active?.sync == nil)
                .accessibilityIdentifier("startSync")
        } detail: {
            greetingText
        } below: {
            EmptyView()
        }
        .dynamicTypeSize(...DynamicTypeSize.accessibility2)
    }

    private var greetingText: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(greeting)
                .font(.title3.bold())
                .lineLimit(typeSize.isAccessibilitySize ? 3 : 1)
                .minimumScaleFactor(0.7)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier("startGreeting")
            Text(dateText)
                .font(.subheadline)
                .foregroundStyle(.white.opacity(0.85))
                .accessibilityIdentifier("startDate")
        }
        .foregroundStyle(.white)
    }

    @ToolbarContentBuilder
    private var bar: some ToolbarContent {
        if padBar {
            ToolbarItem(placement: .principal) {
                greetingText.frame(maxWidth: .infinity, alignment: .leading)
            }
            ToolbarItem(placement: .primaryAction) {
                Button { path.append(.sync) } label: {
                    Label(syncState.short, systemImage: syncState.symbol).labelStyle(.titleAndIcon)
                }
                .disabled(model.active?.sync == nil)
                .accessibilityLabel("Abgleich: \(syncState.text)")
                .accessibilityIdentifier("startSync")
            }
        } else {
            ToolbarItem(placement: .principal) {
                HStack(spacing: Space.s) {
                    AppIconTile(size: 32)
                    Text("EstrichONE").font(.headline).foregroundStyle(.white)
                }
                .accessibilityElement(children: .combine)
                .accessibilityLabel("EstrichONE")
            }
            ToolbarItem(placement: .primaryAction) {
                Button { QuickActionCenter.shared.pending = .search } label: { Image(systemName: "magnifyingglass") }
                    .accessibilityLabel("Baustelle, Kunde oder Ort suchen")
                    .accessibilityIdentifier("homeSearch")
            }
            ToolbarItem(placement: .primaryAction) {
                NotificationBell(count: push.unreadCount) { path.append(.inbox) }
            }
        }
    }

    // MARK: Kacheln

    private var grid: some View {
        GeometryReader { proxy in
            let columns = padBar ? (proxy.size.width >= 900 ? 6 : 3) : 3
            let spacing: CGFloat = padBar ? Space.l : 10
            let edge: CGFloat = padBar ? Space.xl : Space.l
            let rows = CGFloat(max(1, (tiles.count + columns - 1) / columns))
            // Alle Kacheln auf einen Blick, wenn der Platz reicht; sonst wird geblättert.
            let fitting = (proxy.size.height - 2 * (padBar ? edge : Space.m) - (rows - 1) * spacing) / rows
            let height = min(max(fitting, padBar ? 130 : 84), padBar ? 230 : 122)
            ScrollView {
                TileGrid(columns: columns, spacing: spacing) {
                    ForEach(tiles) { tile in
                        ActionTile(title: tile == .dispatch && !permissions.contains("planning.manage") ? "Wer fährt wohin" : tile.title,
                                   symbol: tile.symbol, tone: tile.tone, badge: badge(tile), isCentered: true,
                                   iconSize: padBar ? 64 : 40, minHeight: height) { open(tile) }
                            .accessibilityHint(tile.detail)
                            .accessibilityIdentifier("startTile-\(tile.rawValue)")
                    }
                }
                .padding(.horizontal, edge)
                .padding(.vertical, padBar ? edge : Space.m)
            }
            .scrollBounceBehavior(.basedOnSize)
            .accessibilityIdentifier("startTiles")
        }
    }

    private func badge(_ tile: StartTile) -> Int {
        switch tile {
        case .jobs: jobsToday
        case .chat: chatUnread
        case .tasks: openTasks
        case .inquiries: openInquiries
        case .helpdesk: unreadTickets
        default: 0
        }
    }

    private func load() async {
        guard let active = model.active, let service = active.service, let store = active.sync?.store else { return }
        permissions = await MyPermissions(store: store).cached()
        jobsToday = (await MyPlanning(store: store).cached())?.assignments(on: CalendarDay.string(.now)).count ?? 0
        openTasks = ((try? await service.myWorkItems()) ?? []).count
        permissions = await MyPermissions(store: store).load(using: active.client)
        if Inquiry.isVisible(modules: modules, permissions: permissions) {
            openInquiries = ((try? await active.client.inquiries(openOnly: true)) ?? []).count
        }
        jobsToday = (await MyPlanning(store: store).load(using: active.client))?.assignments(on: CalendarDay.string(.now)).count ?? jobsToday
    }
}

extension StartTile {
    /// SF Symbol der Kachel (wie an den übrigen Stellen der App).
    var symbol: String {
        switch self {
        case .bauakten: "building.2"
        case .jobs: "sun.max"
        case .calendar: "calendar"
        case .photo: "camera"
        case .diary: "square.and.pencil"
        case .material: "shippingbox"
        case .chat: "bubble.left.and.bubble.right"
        case .customers: "person.crop.square"
        case .dispatch: "car.2"
        case .week: "list.bullet.clipboard"
        case .inquiries: "envelope.open"
        case .tasks: "checkmark.square"
        case .timesheets: "clock"
        case .absences: "beach.umbrella"
        case .fuel: "fuelpump"
        case .newSite: "plus"
        case .helpdesk: "lifepreserver"
        case .settings: "gearshape"
        }
    }

    /// Farbton nach der Bedeutung (docs/corporate-design.md).
    var tone: Tone {
        switch self {
        case .bauakten, .chat, .customers, .inquiries, .newSite: .blue
        case .jobs, .calendar, .dispatch, .week: .turquoise
        case .photo, .diary, .material: .amber
        case .timesheets, .absences, .fuel: .green
        case .tasks: .coral
        case .helpdesk, .settings: .grey
        }
    }
}
