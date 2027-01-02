import EstrichCore
import SwiftUI
import UIKit

/// Hinzufügen auf der gezeigten Seite; ersetzt dort das Menü am Pluszeichen der schwebenden Navigation.
struct AppBarAdd {
    /// Eine von mehreren Möglichkeiten auf der Seite (z. B. Aufgabe oder Mangel).
    struct Option: Identifiable {
        let title: String
        let symbol: String
        let action: @MainActor () -> Void
        var id: String { title }
    }

    let title: String
    var options: [Option] = []
    var action: @MainActor () -> Void = {}
}

/// Was die gezeigte Seite der schwebenden Navigation mitteilt: ausblenden (Unterhaltung im Chat) und ihr Pluszeichen.
@MainActor
@Observable
final class AppBar {
    static let shared = AppBar()

    private(set) var isHidden = false
    /// Beschriftung des Pluszeichens der Seite; ohne sie öffnet das Pluszeichen das Menü.
    private(set) var addTitle: String?
    /// Beschriftungen, wenn die Seite mehreres hinzufügen kann.
    private(set) var optionTitles: [String] = []
    @ObservationIgnored private var add: AppBarAdd?
    /// Knöpfe der gezeigten Seite in der Kopfzeile des iPads; ohne sie stehen dort Suche und Mitteilungen.
    private(set) var padItems: PadBarItems?

    /// Höhe der Navigation samt Abstand zum Inhalt.
    static let height: CGFloat = 72

    func show(hidden: Bool, add: AppBarAdd?) {
        self.add = add
        if isHidden != hidden { isHidden = hidden }
        if addTitle != add?.title { addTitle = add?.title }
        let titles = add?.options.map(\.title) ?? []
        if optionTitles != titles { optionTitles = titles }
    }

    func setPadItems(_ items: PadBarItems) { padItems = items }
    /// Nur die eigenen Knöpfe wegnehmen: Beim Wechsel meldet sich die neue Seite an, bevor die alte geht.
    func clearPadItems(_ id: UUID) {
        if padItems?.id == id { padItems = nil }
    }

    func performAdd() { add?.action() }
    func symbol(_ title: String) -> String { add?.options.first { $0.title == title }?.symbol ?? "plus" }
    func perform(_ title: String) { add?.options.first { $0.title == title }?.action() }
}

/// Rückweg zur Startseite. Das Ziel ist immer dasselbe, deshalb gelten alle Werte als gleich und die Seiten werden nicht
/// bei jeder Aktualisierung neu aufgebaut.
struct BackToStart: Equatable, Sendable {
    let action: @MainActor @Sendable () -> Void

    @MainActor func callAsFunction() { action() }

    static func == (lhs: BackToStart, rhs: BackToStart) -> Bool { true }
}

extension EnvironmentValues {
    /// Zurück zur Startseite, für Bereiche, die über eine Kachel geöffnet wurden (iPhone).
    @Entry var backToStart: BackToStart?
    /// Platz, den die schwebende Navigation unten braucht; auf dem iPad 0.
    @Entry var appBarHeight: CGFloat = 0
    /// Auf dieser Seite steht die schwebende Navigation nicht.
    @Entry var hidesAppBar = false
    /// Hinzufügen dieser Seite am Pluszeichen der Navigation.
    @Entry var appBarAdd: AppBarAdd?
}

/// Knöpfe einer Seite in der Kopfzeile des iPads, links neben der Bildmarke und rechts vor dem Pluszeichen.
struct PadBarItems {
    let id: UUID
    var leading: AnyView?
    let trailing: AnyView
    /// Suche und Mitteilungen weglassen (Bauakte: dort steht die Suche über der Liste).
    var replacesDefaults = false
}

/// iPad: Die Seite hat keine eigene Titelzeile, ihre Knöpfe stehen in der Kopfzeile neben den Bereichen.
private struct PadBarPage<Leading: View, Trailing: View>: ViewModifier {
    let isActive: Bool
    let replacesDefaults: Bool
    @ViewBuilder let leading: () -> Leading
    @ViewBuilder let trailing: () -> Trailing
    @State private var id = UUID()
    @State private var isShown = false
    @State private var presence = PadBarPresence()

    func body(content: Content) -> some View {
        content
            .toolbar(isActive ? .hidden : .automatic, for: .navigationBar)
            .background {
                if isActive, isShown {
                    PadBarPublisher(items: PadBarItems(id: id, leading: AnyView(leading()), trailing: AnyView(trailing()),
                                                           replacesDefaults: replacesDefaults), presence: presence)
                        .frame(width: 0, height: 0)
                        .accessibilityHidden(true)
                }
            }
            .onAppear {
                presence.isVisible = true
                isShown = true
            }
            .onDisappear {
                presence.isVisible = false
                isShown = false
                AppBar.shared.clearPadItems(id)
            }
    }
}

/// Ob die Seite gerade zu sehen ist. Als Objekt, damit eine schon eingereihte Meldung den aktuellen Stand sieht: Sonst blieben die
/// Knöpfe einer verdeckten Seite neben denen der Unterseite stehen.
@MainActor
private final class PadBarPresence {
    var isVisible = false
}

/// Meldet die Knöpfe bei jeder Aktualisierung der Seite neu, damit Menüs den aktuellen Stand zeigen.
private struct PadBarPublisher: UIViewRepresentable {
    let items: PadBarItems
    let presence: PadBarPresence

    final class Coordinator {
        var isGone = false
    }

    func makeCoordinator() -> Coordinator { Coordinator() }
    func makeUIView(context: Context) -> UIView { UIView() }

    func updateUIView(_ view: UIView, context: Context) {
        let items = items, presence = presence, coordinator = context.coordinator
        // Nicht mitten in der Aktualisierung der Ansicht.
        Task { @MainActor in
            if !coordinator.isGone, presence.isVisible { AppBar.shared.setPadItems(items) }
        }
    }

    static func dismantleUIView(_ view: UIView, coordinator: Coordinator) { coordinator.isGone = true }
}

/// Runder dunkler Knopf der blauen Kopfzeile des iPads.
struct PadBarSymbol: View {
    private let image: Image

    init(_ name: String) { image = Image(systemName: name) }
    /// Senkrechte Punkte für „Weitere Aktionen“.
    init(more: Void) { image = .moreVertical }

    var body: some View {
        image
            .font(.system(size: 18, weight: .medium))
            .foregroundStyle(.white)
            .frame(width: Size.minTap, height: Size.minTap)
            .background(Color(hex: 0x06173A), in: Circle())
            .overlay(Circle().strokeBorder(.white.opacity(0.14), lineWidth: 1))
            .contentShape(Circle())
    }
}

extension Image {
    /// Drei Punkte senkrecht: Menü mit weiteren Aktionen in der Kopfzeile.
    static let moreVertical: Image = {
        let weight = UIImage.SymbolConfiguration(pointSize: 18, weight: .semibold)
        guard let dots = UIImage(systemName: "ellipsis", withConfiguration: weight) else { return Image(systemName: "ellipsis") }
        let side = max(dots.size.width, dots.size.height)
        let turned = UIGraphicsImageRenderer(size: CGSize(width: side, height: side)).image { context in
            context.cgContext.translateBy(x: side / 2, y: side / 2)
            context.cgContext.rotate(by: .pi / 2)
            dots.draw(in: CGRect(x: -dots.size.width / 2, y: -dots.size.height / 2, width: dots.size.width, height: dots.size.height))
        }
        return Image(uiImage: turned.withRenderingMode(.alwaysTemplate))
    }()
}

extension View {
    /// iPad: Knöpfe dieser Seite in die Kopfzeile setzen und die eigene Titelzeile weglassen; außen um `pageTitle` setzen.
    func padBarPage(isActive: Bool, replacesDefaults: Bool = false, @ViewBuilder leading: @escaping () -> some View,
                    @ViewBuilder trailing: @escaping () -> some View) -> some View {
        modifier(PadBarPage(isActive: isActive, replacesDefaults: replacesDefaults, leading: leading, trailing: trailing))
    }

    func padBarPage(isActive: Bool, @ViewBuilder trailing: @escaping () -> some View) -> some View {
        padBarPage(isActive: isActive, leading: { EmptyView() }, trailing: trailing)
    }

    /// Legt das Hinzufügen der Seite auf das Pluszeichen der schwebenden Navigation; außen um `pageTitle` setzen.
    func appBarAdd(_ title: String, isActive: Bool = true, action: @escaping @MainActor () -> Void) -> some View {
        environment(\.appBarAdd, isActive ? AppBarAdd(title: title, action: action) : nil)
    }

    /// Wie oben mit mehreren Möglichkeiten; eine einzige wird ohne Menü ausgeführt.
    func appBarAdd(_ options: [AppBarAdd.Option]) -> some View {
        environment(\.appBarAdd, options.isEmpty ? nil : options.count == 1
            ? AppBarAdd(title: options[0].title, action: options[0].action)
            : AppBarAdd(title: "Hinzufügen", options: options))
    }
}

/// Eintrag im Menü am Pluszeichen.
enum CreateItem: String, CaseIterable, Identifiable {
    case photo, video, diary, material, newSite

    var id: String { rawValue }

    var title: String {
        switch self {
        case .photo: "Foto aufnehmen"
        case .video: "Video aufnehmen"
        case .diary: "Tagesbericht"
        case .material: "Material erfassen"
        case .newSite: "Neue Baustelle"
        }
    }

    var symbol: String {
        switch self {
        case .photo: "camera"
        case .video: "video"
        case .diary: "square.and.pencil"
        case .material: "shippingbox"
        case .newSite: "building.2"
        }
    }

    /// Nur, was Module und Rechte erlauben.
    static func available(modules: AppModules, permissions: Set<String>) -> [CreateItem] {
        let tiles = StartTile.available(modules: modules, permissions: permissions, chatAvailable: false)
        return allCases.filter { item in
            switch item {
            case .photo, .video: tiles.contains(.photo)
            case .diary: tiles.contains(.diary)
            case .material: MaterialAccess(modules: modules, permissions: permissions).offersRequest
            case .newSite: tiles.contains(.newSite)
            }
        }
    }
}

/// Zähler auf einem Symbol oder einer Kachel.
struct AlertBadge: View {
    let count: Int

    var body: some View {
        if count > 0 {
            Text(count > 99 ? "99+" : "\(count)")
                .font(.caption2.weight(.bold).monospacedDigit())
                .foregroundStyle(.white)
                .padding(.horizontal, 5)
                .frame(minWidth: 20, minHeight: 20)
                .background(Theme.badge, in: Capsule())
                .fixedSize()
                .accessibilityHidden(true)
        }
    }
}

/// Hauptbereich in der Navigation.
struct AppBarItem: Identifiable {
    let tab: MainTabView.Tab
    let title: String
    let symbol: String
    var badge = 0
    var id: MainTabView.Tab { tab }
}

/// Navigation des iPhones: schwebende Leiste mit den Hauptbereichen und daneben das Pluszeichen zum Erfassen. Ab iOS 26 aus
/// Liquid Glass, davor aus dem Material des Systems. Bei sehr großer Schrift nur Symbole mit der Großanzeige des Systems.
struct FloatingAppBar: View {
    let items: [AppBarItem]
    /// Hervorgehobener Bereich; Bereiche ohne eigenen Platz gehören zu „Start“.
    let active: MainTabView.Tab
    let creates: [CreateItem]
    let select: (MainTabView.Tab) -> Void
    let create: (CreateItem) -> Void
    private static let size: CGFloat = 62

    var body: some View {
        HStack(spacing: Space.m) {
            HStack(spacing: 0) {
                ForEach(items) { button($0) }
            }
            .padding(Space.xs)
            .frame(maxWidth: 420)
            .frame(height: Self.size)
            .glassBar()
            BarPlus(creates: creates, create: create) { plusLabel }
        }
        .frame(maxWidth: .infinity)
        .padding(.horizontal, Space.l)
        .padding(.bottom, Space.xxs)
        .dynamicTypeSize(...DynamicTypeSize.xLarge)
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Navigation")
    }

    private func button(_ item: AppBarItem) -> some View {
        let isSelected = item.tab == active
        return Button { select(item.tab) } label: {
            VStack(spacing: 2) {
                Image(systemName: item.symbol)
                    .symbolVariant(isSelected ? .fill : .none)
                    .font(.system(size: 20, weight: .medium))
                    .frame(width: 40, height: 26)
                    .overlay(alignment: .topTrailing) { AlertBadge(count: item.badge).offset(x: 6, y: -4) }
                Text(item.title)
                    .font(.caption2.weight(isSelected ? .bold : .medium))
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .foregroundStyle(isSelected ? Theme.accent : Theme.textPrimary)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(isSelected ? Theme.accent.opacity(0.14) : .clear, in: Capsule())
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(item.badge > 0 ? "\(item.title), \(item.badge) neu" : item.title)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier("tab-\(item.title)")
        .accessibilityShowsLargeContentViewer { Label(item.title, systemImage: item.symbol) }
    }

    private var plusLabel: some View {
        Image(systemName: "plus")
            .font(.title2.weight(.semibold))
            .foregroundStyle(Theme.onSky)
            .frame(width: Self.size, height: Self.size)
            .floatingBrandBackground()
            .contentShape(Circle())
    }
}

/// Pluszeichen der Navigation: fügt auf der gezeigten Seite hinzu, sonst öffnet es das Menü zum Erfassen.
private struct BarPlus<Content: View>: View {
    let creates: [CreateItem]
    let create: (CreateItem) -> Void
    @ViewBuilder let label: () -> Content
    @State private var bar = AppBar.shared

    var body: some View {
        if !bar.optionTitles.isEmpty {
            Menu {
                ForEach(bar.optionTitles, id: \.self) { title in
                    Button(title, systemImage: bar.symbol(title)) { bar.perform(title) }
                }
            } label: { label() }
                .menuOrder(.fixed)
                .accessibilityLabel("Hinzufügen")
                .accessibilityIdentifier("appBarAdd")
        } else if let title = bar.addTitle {
            Button { bar.performAdd() } label: { label() }
                .buttonStyle(.plain)
                .accessibilityLabel(title)
                .accessibilityIdentifier("appBarAdd")
        } else if !creates.isEmpty {
            CreateMenu(creates: creates, create: create, label: label)
        }
    }
}

/// Menü zum Erfassen und Anlegen; die Baustelle wird danach gewählt.
struct CreateMenu<Content: View>: View {
    let creates: [CreateItem]
    let create: (CreateItem) -> Void
    @ViewBuilder let label: () -> Content

    var body: some View {
        Menu {
            ForEach(creates) { item in
                Button(item.title, systemImage: item.symbol) { create(item) }
                    .accessibilityIdentifier("create-\(item.rawValue)")
            }
        } label: {
            label()
        }
        .menuOrder(.fixed)
        .accessibilityLabel("Erfassen")
        .accessibilityHint("Foto, Video, Tagesbericht oder Material erfassen")
        .accessibilityIdentifier("createMenu")
    }
}

/// Kopfzeile des iPads in einer Zeile: links die Bildmarke, mittig die Hauptbereiche, rechts die Knöpfe der Seite (sonst Suche
/// und Mitteilungen) und das Pluszeichen.
struct PadTopBar: View {
    let items: [AppBarItem]
    let active: MainTabView.Tab
    let creates: [CreateItem]
    let unread: Int
    let select: (MainTabView.Tab) -> Void
    let create: (CreateItem) -> Void
    let search: () -> Void
    let openInbox: () -> Void
    @Environment(\.colorScheme) private var colorScheme
    @State private var bar = AppBar.shared
    @State private var width: CGFloat = 1000

    /// Schmal (hochkant, geteilter Bildschirm): Nur der gewählte Bereich ist beschriftet, damit links und rechts Platz bleibt.
    private var isCompact: Bool { width < 960 }

    var body: some View {
        PadBarRow(gap: Space.s) {
            HStack(spacing: Space.s) {
                Button { select(.start) } label: { AppIconTile(size: 42) }
                    .buttonStyle(.plain)
                    .accessibilityLabel("Startseite")
                    .accessibilityIdentifier("padHome")
                if let leading = bar.padItems?.leading { leading }
                RootBarMarks()
            }
            HStack(spacing: Space.xs) {
                ForEach(Array(items.enumerated()), id: \.element.id) { index, item in button(item, number: index + 1) }
            }
            .padding(Space.xs)
            .background(Color(hex: 0x06173A).opacity(0.72), in: Capsule())
            .overlay(Capsule().strokeBorder(.white.opacity(0.14), lineWidth: 1))
            HStack(spacing: Space.s) {
                if bar.padItems?.replacesDefaults != true {
                    Button(action: search) { PadBarSymbol("magnifyingglass") }
                        .buttonStyle(.plain)
                        .accessibilityLabel("Baustelle, Kunde oder Ort suchen")
                        .accessibilityIdentifier("padSearch")
                    Button(action: openInbox) {
                        PadBarSymbol("bell").overlay(alignment: .topTrailing) { AlertBadge(count: unread).offset(x: 5, y: -5) }
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(unread > 0 ? UnreadBadge.accessibilityLabel(unread) : "Benachrichtigungen")
                    .accessibilityIdentifier("notificationBell")
                }
                if let page = bar.padItems { page.trailing }
                BarPlus(creates: creates, create: create) {
                    Image(systemName: "plus")
                        .font(.title3.weight(.semibold))
                        .foregroundStyle(Theme.onSky)
                        .frame(width: Size.minTap, height: Size.minTap)
                        .background(Theme.sky, in: Circle())
                        .contentShape(Circle())
                }
            }
        }
        .padding(.horizontal, Space.l)
        .padding(.top, Space.xs)
        .padding(.bottom, Space.s)
        .dynamicTypeSize(...DynamicTypeSize.xLarge)
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .background(LinearGradient(colors: [Theme.header(colorScheme).top, Theme.header(colorScheme).bottom], startPoint: .top, endPoint: .bottom)
            .ignoresSafeArea(edges: [.top, .horizontal]))
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Navigation")
        .accessibilityIdentifier("padTopBar")
    }

    private func button(_ item: AppBarItem, number: Int) -> some View {
        let isSelected = item.tab == active
        return Button { select(item.tab) } label: {
            HStack(spacing: Space.s) {
                Image(systemName: item.symbol)
                if !isCompact || isSelected { Text(item.title).lineLimit(1).fixedSize() }
                AlertBadge(count: item.badge)
            }
            .font(.callout.weight(.semibold))
            .foregroundStyle(isSelected ? Color(hex: 0x0B4BAB) : .white)
            .padding(.horizontal, isCompact ? Space.m : Space.l)
            .frame(minWidth: Size.minTap)
            .frame(height: 42)
            .background(isSelected ? Color.white : Color.clear, in: Capsule())
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .hoverEffect(.highlight)
        .keyboardShortcut(KeyEquivalent(Character("\(number)")), modifiers: .command)
        .accessibilityLabel(item.badge > 0 ? "\(item.title), \(item.badge) neu" : item.title)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier("tab-\(item.title)")
    }
}

/// Ordnet die Kopfzeile des iPads: links, Mitte, rechts. Die Bereiche stehen mittig; reicht der Platz dafür nicht (geteilter
/// Bildschirm, viele Knöpfe), rücken sie so weit zur Seite, dass sie die Knöpfe nicht berühren.
struct PadBarRow: Layout {
    let gap: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let sizes = subviews.map { $0.sizeThatFits(.unspecified) }
        let natural = sizes.map(\.width).reduce(0, +) + gap * CGFloat(max(0, sizes.count - 1))
        return CGSize(width: proposal.replacingUnspecifiedDimensions(by: CGSize(width: natural, height: 0)).width,
                      height: sizes.map(\.height).max() ?? 0)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 3 else { return }
        let sizes = subviews.map { $0.sizeThatFits(.unspecified) }
        let first = bounds.minX + sizes[0].width + gap
        let last = bounds.maxX - sizes[2].width - gap - sizes[1].width
        let center = max(first, min(bounds.midX - sizes[1].width / 2, last))
        for (index, x) in [bounds.minX, center, bounds.maxX - sizes[2].width].enumerated() {
            subviews[index].place(at: CGPoint(x: x, y: bounds.midY), anchor: .leading, proposal: ProposedViewSize(sizes[index]))
        }
    }
}

/// Bildmarke wie das App-Symbol.
struct AppIconTile: View {
    var size: CGFloat = 32

    var body: some View {
        Image("AppIconTile")
            .resizable()
            .scaledToFit()
            .frame(width: size, height: size)
            .clipShape(RoundedRectangle(cornerRadius: size * 0.24, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: size * 0.24, style: .continuous).strokeBorder(.white.opacity(0.28), lineWidth: 1))
            .accessibilityHidden(true)
    }
}

private extension View {
    /// Fläche der schwebenden Navigation.
    @ViewBuilder
    func glassBar() -> some View {
        #if compiler(>=6.2)
        if #available(iOS 26, *) {
            glassEffect(.regular.interactive(), in: Capsule())
        } else {
            materialBar()
        }
        #else
        materialBar()
        #endif
    }

    func materialBar() -> some View {
        background(.regularMaterial, in: Capsule())
            .overlay(Capsule().strokeBorder(Theme.separator, lineWidth: 1))
            .shadow(color: .black.opacity(0.18), radius: 12, y: 4)
    }
}

/// Aufbau der App. iPhone und schmale Fenster: die Seite über die ganze Fläche, unten die schwebende Navigation. iPad: oben die
/// Kopfzeile mit den Bereichen. Auswahl, Blätterstand und offene Eingaben bleiben beim Wechsel und beim Ändern der Fenstergröße
/// erhalten.
struct AppShell<Page: View, Notices: View>: View {
    @Binding var selection: MainTabView.Tab
    let items: [AppBarItem]
    /// Bereiche ohne eigenen Platz in der Navigation, geöffnet über die Startseite.
    let areas: [MainTabView.Tab]
    let creates: [CreateItem]
    let unread: Int
    let select: (MainTabView.Tab) -> Void
    let create: (CreateItem) -> Void
    let search: () -> Void
    let openInbox: () -> Void
    /// Hinweiszeilen (Übertragung, Störung, Update): iPhone als Karte über der schwebenden Navigation, iPad unter der Kopfzeile.
    /// Über der blauen Kopfzeile würden sie diese zerteilen.
    @ViewBuilder let notices: () -> Notices
    @ViewBuilder let page: (MainTabView.Tab) -> Page

    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var bar = AppBar.shared
    /// Höhe der Hinweise über der schwebenden Navigation; ohne Hinweise 0.
    @State private var noticeHeight: CGFloat = 0

    private var isWide: Bool { sizeClass == .regular && UIDevice.current.userInterfaceIdiom == .pad }
    private var active: MainTabView.Tab { items.contains { $0.tab == selection } ? selection : .start }

    /// Bereiche im Aufbau. In schmalen Fenstern höchstens fünf: Ab dem sechsten schaltet das System eine eigene Liste davor.
    private var tabs: [MainTabView.Tab] {
        items.map(\.tab) + areas.filter { isWide || $0 == selection }
    }

    private var allTabs: [MainTabView.Tab] { items.map(\.tab) + areas }

    /// Rückweg zur Startseite für Bereiche ohne eigenen Platz in der Navigation.
    private func backAction(_ tab: MainTabView.Tab) -> BackToStart? {
        guard !isWide, areas.contains(tab) else { return nil }
        return BackToStart { select(.start) }
    }

    /// Reiter des Systems ohne dessen Leiste: Nur der gewählte Bereich ist aktiv, die übrigen behalten ihren Stand.
    private var content: some View {
        TabView(selection: $selection) {
            ForEach(tabs, id: \.self) { tab in
                page(tab)
                    .environment(\.backToStart, backAction(tab))
                    .toolbar(.hidden, for: .tabBar)
                    .tag(tab)
            }
        }
    }

    /// Schwebende Navigation auf dem iPhone und in schmalen Fenstern; beim Schreiben bleibt sie unter der Tastatur.
    @ViewBuilder
    private var floatingBar: some View {
        if !isWide, !bar.isHidden {
            VStack(spacing: 0) {
                Spacer(minLength: 0)
                noticeCard
                FloatingAppBar(items: items, active: active, creates: creates, select: select, create: create)
            }
            .ignoresSafeArea(.keyboard, edges: .bottom)
            .transition(.move(edge: .bottom).combined(with: .opacity))
        }
    }

    private var noticeCard: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.xl, style: .continuous)
        return VStack(spacing: 0) { notices() }
            .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { noticeHeight = $0 }
            .background(Theme.surface)
            .clipShape(shape)
            .overlay { if noticeHeight > 0 { shape.strokeBorder(Theme.separator, lineWidth: 1) } }
            .shadow(color: .black.opacity(noticeHeight > 0 ? 0.12 : 0), radius: 8, y: 2)
            .padding(.horizontal, Space.l)
            .padding(.bottom, noticeHeight > 0 ? Space.s : 0)
    }

    /// Platz, den Navigation und Hinweise unten auf jeder Seite brauchen.
    private var bottomHeight: CGFloat {
        isWide ? 0 : AppBar.height + (noticeHeight > 0 && !bar.isHidden ? noticeHeight + Space.s : 0)
    }

    var body: some View {
        VStack(spacing: 0) {
            if isWide {
                PadTopBar(items: items, active: active, creates: creates, unread: unread, select: select, create: create,
                          search: search, openInbox: openInbox)
            }
            // Ohne schwebende Navigation (Unterhaltung im Chat) stehen die Hinweise oben.
            if isWide || bar.isHidden { notices() }
            content
        }
        .overlay { floatingBar }
        .animation(.snappy, value: bar.isHidden)
        .environment(\.hasPadBar, isWide)
        .environment(\.appBarHeight, bottomHeight)
        // Bereich durch Modul oder Recht entfallen: zurück zur Startseite.
        .onChange(of: allTabs) { _, new in
            if !new.contains(selection) { selection = .start }
        }
        .onChange(of: selection) { _, _ in Keyboard.dismiss() }
    }
}
