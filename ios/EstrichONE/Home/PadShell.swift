import EstrichCore
import SwiftUI

/// Eintrag der Navigationsleiste auf dem iPad.
struct PadRailItem: Identifiable {
    let tab: MainTabView.Tab
    let title: String
    let symbol: String
    var badge = 0
    var id: MainTabView.Tab { tab }
}

/// Aufbau der App auf dem iPad: links eine feste, dunkelblaue Navigationsleiste mit allen Hauptbereichen, daneben der gewählte
/// Bereich über die ganze Höhe. In schmalen Fenstern (geteilter Bildschirm) steht dieselbe Navigation unten. Auswahl,
/// Blätterstand und offene Eingaben bleiben beim Wechsel und beim Ändern der Fenstergröße erhalten.
struct PadShell<Page: View>: View {
    @Binding var selection: MainTabView.Tab
    let items: [PadRailItem]
    /// „Neu“ in der Navigationsleiste (nur, was die Rechte erlauben).
    let creates: [StartTile]
    let create: (StartTile) -> Void
    @ViewBuilder let page: (MainTabView.Tab) -> Page

    @Environment(\.horizontalSizeClass) private var sizeClass

    private var isWide: Bool { sizeClass == .regular }

    /// Bereiche im Aufbau. In schmalen Fenstern höchstens fünf: Ab dem sechsten schaltet das System eine eigene Liste „Mehr“ davor.
    private var tabs: [MainTabView.Tab] {
        let all = items.map(\.tab)
        guard !isWide else { return all }
        let own: [MainTabView.Tab] = [.calendar, .planning, .inquiries]
        return own.contains(selection) ? all.filter { $0 == selection || (!own.contains($0) && $0 != .customers) } : all.filter { !own.contains($0) }
    }

    var body: some View {
        HStack(spacing: 0) {
            if isWide {
                PadRail(selection: $selection, items: items, creates: creates, create: create)
            }
            VStack(spacing: 0) {
                // Reiter des Systems ohne dessen Leiste: Nur der gewählte Bereich ist aktiv, die übrigen behalten ihren Stand.
                TabView(selection: $selection) {
                    ForEach(tabs, id: \.self) { tab in
                        page(tab)
                            .toolbar(.hidden, for: .tabBar)
                            .tag(tab)
                    }
                }
                if !isWide {
                    PadBottomBar(selection: $selection, items: items.filter { ![.calendar, .planning, .inquiries].contains($0.tab) })
                }
            }
        }
        .environment(\.hasPadRail, isWide)
        // Bereich durch Modul oder Recht entfallen: zurück zu „Heute“.
        .onChange(of: items.map(\.tab)) { old, new in
            if old.contains(selection), !new.contains(selection) { selection = .today }
        }
        .onChange(of: selection) { _, _ in Keyboard.dismiss() }
    }
}

/// Dunkelblaue Leiste links: oben „Neu“, darunter die Bereiche mit Symbol und Beschriftung, unten „Mehr“.
private struct PadRail: View {
    @Binding var selection: MainTabView.Tab
    let items: [PadRailItem]
    let creates: [StartTile]
    let create: (StartTile) -> Void
    @Environment(\.colorScheme) private var colorScheme
    /// Kleine iPads quer: etwas flachere Knöpfe, damit alle Bereiche ohne Blättern zu sehen sind.
    @State private var isLow = false

    private var buttonWidth: CGFloat { SplitColumns.railWidth - 2 * Space.s }

    var body: some View {
        VStack(spacing: Space.s) {
            if !creates.isEmpty {
                Menu {
                    ForEach(creates) { tile in
                        Button(tile.title, systemImage: tile.symbol) { create(tile) }
                            .accessibilityIdentifier("railCreate-\(tile.rawValue)")
                    }
                } label: {
                    Image(systemName: "plus")
                        .font(.title.weight(.semibold))
                        .foregroundStyle(Theme.onBrand)
                        .frame(width: isLow ? 54 : 62, height: isLow ? 54 : 62)
                        .background(Theme.brand, in: Circle())
                        .contentShape(Circle())
                }
                .accessibilityLabel("Neu")
                .accessibilityHint("Baustelle anlegen, Foto oder Tagesbericht erfassen")
                .accessibilityIdentifier("railCreate")
                .hoverEffect(.lift)
                .padding(.top, Space.m)
                .padding(.bottom, Space.s)
            }
            ScrollView {
                VStack(spacing: Space.xs) {
                    ForEach(items.filter { $0.tab != .more }) { button($0) }
                }
            }
            .scrollIndicators(.hidden)
            .scrollBounceBehavior(.basedOnSize)
            ForEach(items.filter { $0.tab == .more }) { button($0) }
                .padding(.bottom, Space.s)
        }
        .frame(width: SplitColumns.railWidth)
        .frame(maxHeight: .infinity)
        .onGeometryChange(for: Bool.self) { $0.size.height < 770 } action: { isLow = $0 }
        .background(Theme.header(colorScheme).bottom.ignoresSafeArea())
        // Die Beschriftungen haben eine feste Breite; sehr große Schrift bricht sonst Wörter um.
        .dynamicTypeSize(...DynamicTypeSize.xLarge)
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Navigation")
        .accessibilityIdentifier("padRail")
    }

    /// Tastatur: Befehlstaste mit der Nummer des Bereichs von oben.
    private func shortcut(_ item: PadRailItem) -> KeyEquivalent {
        KeyEquivalent(Character("\((items.firstIndex { $0.tab == item.tab } ?? 0) + 1)"))
    }

    private func button(_ item: PadRailItem) -> some View {
        let isSelected = selection == item.tab
        return Button { selection = item.tab } label: {
            VStack(spacing: Space.xs) {
                Image(systemName: item.symbol)
                    .symbolVariant(isSelected ? .fill : .none)
                    .font(.system(size: isLow ? 23 : 26, weight: .medium))
                    .frame(width: 60, height: isLow ? 30 : 36)
                    .overlay(alignment: .topTrailing) { PadBadge(count: item.badge) }
                Text(item.title)
                    .font((isLow ? Font.footnote : .subheadline).weight(isSelected ? .bold : .semibold))
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .foregroundStyle(isSelected ? .white : .white.opacity(0.88))
            .frame(width: buttonWidth, height: isLow ? 62 : 74)
            // Gewählter Bereich: die ganze Kachel hinterlegt, auf einen Blick zu sehen.
            .background(isSelected ? Color.white.opacity(0.2) : .clear, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
            .contentShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
        }
        .buttonStyle(.plain)
        .hoverEffect(.highlight)
        .keyboardShortcut(shortcut(item), modifiers: .command)
        .accessibilityLabel(item.badge > 0 ? "\(item.title), \(item.badge) neu" : item.title)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier("rail-\(item.title)")
    }
}

/// Dieselbe Navigation unten, wenn das Fenster für die Leiste links zu schmal ist.
private struct PadBottomBar: View {
    @Binding var selection: MainTabView.Tab
    let items: [PadRailItem]
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        HStack(spacing: 0) {
            ForEach(items) { item in
                // Bereiche ohne eigenen Platz (Kalender, Planung, Anfragen) gehören unten zu „Mehr“.
                let isSelected = selection == item.tab || (item.tab == .more && !items.contains { $0.tab == selection })
                Button { selection = item.tab } label: {
                    VStack(spacing: 3) {
                        Image(systemName: item.symbol)
                            .symbolVariant(isSelected ? .fill : .none)
                            .font(.title3)
                            .frame(width: 48, height: 26)
                            .overlay(alignment: .topTrailing) { PadBadge(count: item.badge) }
                        Text(item.title).font(.caption2.weight(.medium)).lineLimit(1)
                    }
                    .foregroundStyle(isSelected ? .white : .white.opacity(0.78))
                    .frame(maxWidth: .infinity, minHeight: 52)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(isSelected ? .isSelected : [])
            }
        }
        .dynamicTypeSize(...DynamicTypeSize.xLarge)
        .background(Theme.header(colorScheme).bottom.ignoresSafeArea(edges: .bottom))
    }
}

/// Zähler an einem Symbol der Navigation.
private struct PadBadge: View {
    let count: Int

    var body: some View {
        if count > 0 {
            Text(count > 99 ? "99+" : "\(count)")
                .font(.caption2.weight(.bold).monospacedDigit())
                .foregroundStyle(.white)
                .padding(.horizontal, 5)
                .frame(minWidth: 18, minHeight: 18)
                .background(Theme.badge, in: Capsule())
                .offset(x: 2, y: -4)
                .accessibilityHidden(true)
        }
    }
}

/// Bereich „Planung“ auf dem iPad: Disposition, Tagesbesetzung und Meine Woche unter einem Dach, Wechsel in der Kopfzeile.
struct PadPlanningView: View {
    enum Mode: Hashable {
        case dispatch, staffing, week
    }

    let canPlan: Bool
    @Environment(\.shotScene) private var shotScene
    @State private var chosen: Mode?

    private var mode: Mode {
        if let chosen { return chosen }
        guard let shotScene else { return .dispatch }
        return shotScene.hasPrefix("besetzung") ? .staffing : shotScene == "woche" ? .week : .dispatch
    }

    var body: some View {
        NavigationStack {
            Group {
                switch mode {
                case .dispatch: DispatchView()
                case .staffing: StaffingPlanView()
                case .week: MyWeekView()
                }
            }
            .toolbar {
                ToolbarItem(placement: .principal) {
                    Picker("Planung", selection: Binding(get: { mode }, set: { chosen = $0 })) {
                        Text(canPlan ? "Disposition" : "Wer fährt wohin").tag(Mode.dispatch)
                        if canPlan || mode == .staffing { Text("Besetzung").tag(Mode.staffing) }
                        Text("Meine Woche").tag(Mode.week)
                    }
                    .pickerStyle(.segmented)
                    .frame(width: 380)
                    .accessibilityIdentifier("planningMode")
                }
            }
            .navigationDestination(for: HomeRoute.self) { HomeRoutePage(route: $0) }
        }
    }
}

/// Liste links, gewählte Unterhaltung rechts.
struct PadChatView: View {
    @State private var target: ChatListView.Target?

    var body: some View {
        PadSplit(selection: $target) {
            NavigationStack {
                ChatListView(target: $target, isTab: true)
                    .rootToolbar()
            }
        } detail: {
            NavigationStack {
                if let target {
                    ChatConversationView(conversationId: target.id, title: target.title, kind: target.kind, focusMessage: target.message)
                } else {
                    ContentUnavailableView("Unterhaltung wählen", systemImage: "bubble.left.and.bubble.right",
                                           description: Text("Links eine Unterhaltung antippen."))
                        .pageTitle("")
                }
            }
            .id(target)
        }
    }
}

/// Liste links, gewählte Anfrage rechts.
struct PadInquiryView: View {
    @State private var target: UUID?

    var body: some View {
        PadSplit(selection: $target) {
            NavigationStack { InquiryListView(target: $target) }
        } detail: {
            NavigationStack {
                if let target {
                    InquiryDetailView(inquiryId: target)
                } else {
                    ContentUnavailableView("Anfrage wählen", systemImage: "envelope.open", description: Text("Links eine Anfrage antippen."))
                        .pageTitle("")
                }
            }
            .id(target)
        }
    }
}

/// Seite zu einem Ziel aus „Heute“, „Planung“ und „Mehr“.
struct HomeRoutePage: View {
    let route: HomeRoute
    @Environment(AppModel.self) private var model

    var body: some View {
        switch route {
        case let .bauakte(id): BauakteDetailView(bauakteId: id)
        case .tasks: MyTasksView()
        case .week: MyWeekView()
        case .sync: if let sync = model.active?.sync { SyncView(sync: sync) }
        case .dispatch: DispatchView()
        case .inbox: NotificationInboxView()
        case .chat: ChatListView()
        case .approvals: AbsenceOverviewView(opensApprovals: true)
        case .timesheets: TimesheetListView()
        case let .staffing(day): StaffingPlanView(initialDay: day)
        case .calendar: CalendarView()
        }
    }
}
