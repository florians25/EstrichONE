import EstrichCore
import SwiftUI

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

    /// Höhe der Navigation samt Abstand zum Inhalt.
    static let height: CGFloat = 72

    func show(hidden: Bool, add: AppBarAdd?) {
        self.add = add
        if isHidden != hidden { isHidden = hidden }
        if addTitle != add?.title { addTitle = add?.title }
        let titles = add?.options.map(\.title) ?? []
        if optionTitles != titles { optionTitles = titles }
    }

    func performAdd() { add?.action() }
    func symbol(_ title: String) -> String { add?.options.first { $0.title == title }?.symbol ?? "plus" }
    func perform(_ title: String) { add?.options.first { $0.title == title }?.action() }
}

extension EnvironmentValues {
    /// Zurück zur Startseite, für Bereiche, die über eine Kachel geöffnet wurden (iPhone).
    @Entry var backToStart: (@MainActor () -> Void)?
    /// Platz, den die schwebende Navigation unten braucht; auf dem iPad 0.
    @Entry var appBarHeight: CGFloat = 0
    /// Auf dieser Seite steht die schwebende Navigation nicht.
    @Entry var hidesAppBar = false
    /// Hinzufügen dieser Seite am Pluszeichen der Navigation.
    @Entry var appBarAdd: AppBarAdd?
}

extension View {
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
    @State private var bar = AppBar.shared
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
            plus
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

    @ViewBuilder
    private var plus: some View {
        if !bar.optionTitles.isEmpty {
            Menu {
                ForEach(bar.optionTitles, id: \.self) { title in
                    Button(title, systemImage: bar.symbol(title)) { bar.perform(title) }
                }
            } label: { plusLabel }
                .menuOrder(.fixed)
                .accessibilityLabel("Hinzufügen")
                .accessibilityIdentifier("appBarAdd")
        } else if let title = bar.addTitle {
            Button { bar.performAdd() } label: { plusLabel }
                .buttonStyle(.plain)
                .accessibilityLabel(title)
                .accessibilityIdentifier("appBarAdd")
        } else if !creates.isEmpty {
            CreateMenu(creates: creates, create: create) { plusLabel }
        }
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

/// Kopfzeile des iPads: links die Bildmarke, mittig die Hauptbereiche, rechts Suche, Mitteilungen und das Pluszeichen.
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
    private static let ink = Color(hex: 0x06173A)

    var body: some View {
        ZStack {
            HStack(spacing: Space.m) {
                Button { select(.start) } label: { AppIconTile(size: 42) }
                    .buttonStyle(.plain)
                    .accessibilityLabel("Startseite")
                    .accessibilityIdentifier("padHome")
                Spacer()
                Button(action: search) { round("magnifyingglass") }
                    .buttonStyle(.plain)
                    .accessibilityLabel("Baustelle, Kunde oder Ort suchen")
                    .accessibilityIdentifier("padSearch")
                Button(action: openInbox) {
                    round("bell").overlay(alignment: .topTrailing) { AlertBadge(count: unread).offset(x: 5, y: -5) }
                }
                .buttonStyle(.plain)
                .accessibilityLabel(unread > 0 ? UnreadBadge.accessibilityLabel(unread) : "Benachrichtigungen")
                .accessibilityIdentifier("notificationBell")
                if !creates.isEmpty {
                    CreateMenu(creates: creates, create: create) {
                        Image(systemName: "plus")
                            .font(.title3.weight(.semibold))
                            .foregroundStyle(Theme.onSky)
                            .frame(width: Size.minTap, height: Size.minTap)
                            .background(Theme.sky, in: Circle())
                            .contentShape(Circle())
                    }
                }
            }
            HStack(spacing: Space.xs) {
                ForEach(Array(items.enumerated()), id: \.element.id) { index, item in button(item, number: index + 1) }
            }
            .padding(Space.xs)
            .background(Self.ink.opacity(0.72), in: Capsule())
            .overlay(Capsule().strokeBorder(.white.opacity(0.12), lineWidth: 1))
        }
        .padding(.horizontal, Space.l)
        .padding(.top, Space.xs)
        .padding(.bottom, Space.s)
        .dynamicTypeSize(...DynamicTypeSize.xLarge)
        .background(Theme.header(colorScheme).top.ignoresSafeArea(edges: [.top, .horizontal]))
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Navigation")
        .accessibilityIdentifier("padTopBar")
    }

    private func round(_ symbol: String) -> some View {
        Image(systemName: symbol)
            .font(.system(size: 18, weight: .medium))
            .foregroundStyle(.white)
            .frame(width: Size.minTap, height: Size.minTap)
            .background(Self.ink, in: Circle())
            .contentShape(Circle())
    }

    private func button(_ item: AppBarItem, number: Int) -> some View {
        let isSelected = item.tab == active
        return Button { select(item.tab) } label: {
            HStack(spacing: Space.s) {
                Image(systemName: item.symbol).symbolVariant(isSelected ? .fill : .none)
                Text(item.title).lineLimit(1).fixedSize()
                AlertBadge(count: item.badge)
            }
            .font(.body.weight(.semibold))
            .foregroundStyle(isSelected ? Color(hex: 0x0B4BAB) : .white)
            .padding(.horizontal, Space.l)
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
struct AppShell<Page: View>: View {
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
    @ViewBuilder let page: (MainTabView.Tab) -> Page

    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var bar = AppBar.shared

    private var isWide: Bool { sizeClass == .regular && UIDevice.current.userInterfaceIdiom == .pad }
    private var active: MainTabView.Tab { items.contains { $0.tab == selection } ? selection : .start }

    /// Bereiche im Aufbau. In schmalen Fenstern höchstens fünf: Ab dem sechsten schaltet das System eine eigene Liste davor.
    private var tabs: [MainTabView.Tab] {
        items.map(\.tab) + areas.filter { isWide || $0 == selection }
    }

    private var allTabs: [MainTabView.Tab] { items.map(\.tab) + areas }

    /// Rückweg zur Startseite für Bereiche ohne eigenen Platz in der Navigation.
    private func backAction(_ tab: MainTabView.Tab) -> (@MainActor () -> Void)? {
        guard !isWide, areas.contains(tab) else { return nil }
        return { select(.start) }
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
                FloatingAppBar(items: items, active: active, creates: creates, select: select, create: create)
            }
            .ignoresSafeArea(.keyboard, edges: .bottom)
            .transition(.move(edge: .bottom).combined(with: .opacity))
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            if isWide {
                PadTopBar(items: items, active: active, creates: creates, unread: unread, select: select, create: create,
                          search: search, openInbox: openInbox)
            }
            content
        }
        .overlay { floatingBar }
        .animation(.snappy, value: bar.isHidden)
        .environment(\.hasPadBar, isWide)
        .environment(\.appBarHeight, isWide ? 0 : AppBar.height)
        // Bereich durch Modul oder Recht entfallen: zurück zur Startseite.
        .onChange(of: allTabs) { _, new in
            if !new.contains(selection) { selection = .start }
        }
        .onChange(of: selection) { _, _ in Keyboard.dismiss() }
    }
}
