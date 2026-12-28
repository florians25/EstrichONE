import EstrichCore
import SwiftUI
import UIKit

/// Kopfbereiche und Bedienelemente im Erscheinungsbild von EstrichONE: dunkelblaue Kopfzeile mit weißer Schrift, gelbe
/// Hauptaktion, heller Seitenhintergrund. Knöpfe in den Leisten und die Reiterleiste bleiben Systemelemente (Liquid Glass ab iOS 26).
struct BrandBar: ViewModifier {
    /// Unter der Leiste folgt ein eigener Kopf (`BrandHeader`): nur die obere Farbe, der Verlauf läuft im Kopf weiter.
    var joinsHeader = false
    /// Die Seite ersetzt den Zurück-Knopf gerade selbst (z. B. bei ungespeicherten Änderungen).
    var hidesBack = false
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.dismiss) private var dismiss
    @Environment(\.splitState) private var split
    @Environment(\.isSidebarColumn) private var isSidebar
    /// iPad: Kopfzeilen stehen nebeneinander, deshalb einfarbig (ein Verlauf je Spalte ergäbe eine Naht).
    @Environment(\.hasPadRail) private var rail
    @State private var canGoBack = false
    /// iPad: Liste ausblenden (in der Liste) bzw. wieder einblenden (im Inhalt). Hochkant führt der Knopf zurück zur Liste.
    private var showsListButton: Bool {
        guard let split else { return false }
        return isSidebar ? split.fitsBoth : !split.showsList && !canGoBack
    }

    func body(content: Content) -> some View {
        let colors = Theme.header(colorScheme)
        content
            .modifier(HeaderEdge(color: colors.top))
            .scrollContentBackground(.hidden)
            .background(Theme.canvas.ignoresSafeArea())
            // Das Glas des Zurück-Knopfs lässt sich nicht färben: eigener Knopf an derselben Stelle, Wischen vom Rand bleibt.
            .navigationBarBackButtonHidden(canGoBack || hidesBack)
            .toolbar {
                if showsListButton, let split {
                    ToolbarItem(placement: .topBarLeading) {
                        Button { split.setList(!isSidebar) } label: { Image(systemName: split.fitsBoth ? "sidebar.left" : "chevron.left") }
                            .accessibilityLabel(isSidebar ? "Liste ausblenden" : split.fitsBoth ? "Liste einblenden" : "Zurück zur Liste")
                            .accessibilityIdentifier("sidebarToggle")
                    }
                }
                if canGoBack, !hidesBack {
                    ToolbarItem(placement: .topBarLeading) {
                        Button { dismiss() } label: { Image(systemName: "chevron.left") }
                            .accessibilityLabel("Zurück")
                            .accessibilityIdentifier("BackButton")
                    }
                }
            }
            .toolbarBackground(LinearGradient(colors: [colors.top, joinsHeader || rail ? colors.top : colors.bottom],
                                              startPoint: .topLeading, endPoint: .bottomTrailing), for: .navigationBar)
            .toolbarBackground(.visible, for: .navigationBar)
            .toolbarColorScheme(.dark, for: .navigationBar)
            .background(DarkBarButtons(canGoBack: $canGoBack, allowsSwipe: !hidesBack).frame(width: 0, height: 0).accessibilityHidden(true))
    }
}

/// iPad ab iOS 26: Knöpfe aus Glas färben sich nach dem Inhalt, der unter der Kopfzeile durchrollt, mal hell, mal dunkel. Eine feine Linie in Kopffarbe trennt den Inhalt von der Kopfzeile:
/// Er rollt nicht mehr darunter durch, das Glas bleibt überall dunkel mit weißer Schrift.
private struct HeaderEdge: ViewModifier {
    let color: Color

    func body(content: Content) -> some View {
        if #available(iOS 26, *), UIDevice.current.userInterfaceIdiom == .pad {
            VStack(spacing: 0) {
                // Einen Punkt unter die Leiste gezogen: Dazwischen scheint der helle Hintergrund nicht durch.
                color.frame(height: 2).padding(.top, -1).accessibilityHidden(true)
                content
            }
        } else {
            content
        }
    }
}

/// Symbol für Knöpfe der Kopfzeile. Breite Symbole (zwei Personen, Teams) werden eingepasst, sonst zieht das System den runden
/// Knopf zu einer Kapsel auseinander.
struct BarSymbol: View {
    /// Größte Breite, bei der der Knopf ein Kreis bleibt.
    static let maxWidth: CGFloat = 25
    let name: String

    init(_ name: String) { self.name = name }

    var body: some View {
        Image(systemName: name)
            .resizable()
            .scaledToFit()
            .fontWeight(.medium)
            .frame(width: Self.maxWidth, height: 22)
    }
}

/// Knöpfe und Suchfeld der dunkelblauen Kopfzeile: dunkelblau getöntes Glas mit weißen Symbolen (ab iOS 26). Ohne Tönung bleibt
/// das Glas im hellen Erscheinungsbild hellblau, weiße Symbole gingen darauf unter. SwiftUI legt Knöpfe bei Änderungen neu an oder
/// setzt sie zurück, deshalb werden sie beobachtet und sofort wieder gefärbt.
private struct DarkBarButtons: UIViewControllerRepresentable {
    @Binding var canGoBack: Bool
    let allowsSwipe: Bool

    func makeUIViewController(context: Context) -> Controller { Controller() }

    func updateUIViewController(_ controller: Controller, context: Context) {
        controller.allowsSwipe = allowsSwipe
        controller.onPlace = { deeper in
            if canGoBack != deeper { canGoBack = deeper }
        }
    }

    final class Controller: UIViewController, UIGestureRecognizerDelegate {
        var allowsSwipe = true
        var onPlace: (_ deeper: Bool) -> Void = { _ in }
        private weak var entry: UINavigationItem?
        private var entryObservers: [NSKeyValueObservation] = []
        private var itemObservers: [NSKeyValueObservation] = []
        private var fieldObserver: NSKeyValueObservation?
        private static let ink = UIColor(red: 0.03, green: 0.09, blue: 0.31, alpha: 1)

        override func viewWillAppear(_ animated: Bool) {
            super.viewWillAppear(animated)
            attach()
        }

        override func viewDidAppear(_ animated: Bool) {
            super.viewDidAppear(animated)
            attach()
        }

        /// Seite dieses Controllers im Navigationsbereich.
        private var page: UIViewController? {
            var current: UIViewController? = self
            while let candidate = current {
                if candidate.parent is UINavigationController { return candidate }
                current = candidate.parent
            }
            return nil
        }

        private func attach() {
            guard let page, let navigation = page.navigationController else { return }
            guard #available(iOS 26, *) else {
                // Vor iOS 26 gibt es keine Glasflächen: Der Zurück-Knopf des Systems ist weiß und bleibt.
                onPlace(false)
                return
            }
            onPlace((navigation.viewControllers.firstIndex(of: page) ?? 0) > 0)
            // Mit eigenem Zurück-Knopf schaltet das System das Wischen vom Rand sonst ab.
            navigation.interactivePopGestureRecognizer?.delegate = self
            if entry !== page.navigationItem {
                let item = page.navigationItem
                entry = item
                let changed: @Sendable () -> Void = { [weak self] in MainActor.assumeIsolated { self?.refresh() } }
                entryObservers = [
                    item.observe(\.leftBarButtonItems) { _, _ in changed() },
                    item.observe(\.rightBarButtonItems) { _, _ in changed() },
                    item.observe(\.leadingItemGroups) { _, _ in changed() },
                    item.observe(\.trailingItemGroups) { _, _ in changed() },
                    item.observe(\.searchController) { _, _ in changed() },
                ]
            }
            refresh()
        }

        private func refresh() {
            guard #available(iOS 26, *), let entry else { return }
            if let field = entry.searchController?.searchBar.searchTextField {
                Self.darken(field)
                // SwiftUI setzt das Feld bei Änderungen zurück, wie bei den Knöpfen.
                fieldObserver = field.observe(\.backgroundColor) { field, _ in MainActor.assumeIsolated { Self.darken(field) } }
            }
            var items: [UIBarButtonItem] = entry.leftBarButtonItems ?? []
            items += entry.rightBarButtonItems ?? []
            for group in entry.leadingItemGroups + entry.trailingItemGroups { items += group.barButtonItems }
            items.forEach(Self.darken)
            itemObservers = items.flatMap { item in
                [
                    item.observe(\.style) { item, _ in MainActor.assumeIsolated { Self.darken(item) } },
                    item.observe(\.tintColor) { item, _ in MainActor.assumeIsolated { Self.darken(item) } },
                ]
            }
        }

        private static func darken(_ field: UISearchTextField) {
            if field.backgroundColor != ink { field.backgroundColor = ink }
        }

        private static func darken(_ item: UIBarButtonItem) {
            if item.tintColor != ink { item.tintColor = ink }
            if item.style != UIBarButtonItem.Style.done { item.style = UIBarButtonItem.Style.done }
        }

        func gestureRecognizerShouldBegin(_ gestureRecognizer: UIGestureRecognizer) -> Bool {
            guard allowsSwipe, let page, let navigation = page.navigationController else { return false }
            return navigation.viewControllers.count > 1 && navigation.transitionCoordinator == nil
        }
    }
}

extension View {
    /// Titel einer Übersichts- oder Detailseite mit dunkelblauer Kopfzeile. Eingabemasken (Blätter) behalten `navigationTitle`.
    /// Immer kompakt in der Leiste: Der große Systemtitel bliebe auf Dunkelblau dunkel und kostet Platz.
    func pageTitle(_ title: String, joinsHeader: Bool = false, hidesBack: Bool = false) -> some View {
        navigationTitle(title)
            .navigationBarTitleDisplayMode(.inline)
            .modifier(BrandBar(joinsHeader: joinsHeader, hidesBack: hidesBack))
    }

    /// Gelbe Fläche eines schwebenden Knopfs: ab iOS 26 Liquid Glass, davor eine deckende Fläche mit Schatten.
    @ViewBuilder
    func floatingBrandBackground() -> some View {
        #if compiler(>=6.2)
        if #available(iOS 26, *) {
            glassEffect(.regular.tint(Theme.brand).interactive(), in: Capsule())
        } else {
            background(Theme.brand, in: Capsule()).shadow(color: .black.opacity(0.25), radius: 8, y: 3)
        }
        #else
        background(Theme.brand, in: Capsule()).shadow(color: .black.opacity(0.25), radius: 8, y: 3)
        #endif
    }
}

/// Stand der Übertragung in einem Wort (Kopfzeile) und als Satz (Menü, VoiceOver).
struct SyncBadgeState: Equatable {
    var symbol: String
    var short: String
    var text: String
    var problem = false
    /// Nur wenn etwas zu prüfen ist, im Kopf anzeigen. Offline, Wartung und Wartendes stehen schon in der Zeile über den Reitern.
    var needsAttention = false

    @MainActor
    static func make(_ sync: SyncController?) -> SyncBadgeState {
        guard let sync else { return SyncBadgeState(symbol: "icloud.slash", short: "Offline", text: "Nicht verbunden") }
        if sync.isRunning { return SyncBadgeState(symbol: "arrow.triangle.2.circlepath", short: "Überträgt", text: "Wird abgeglichen") }
        if sync.maintenanceMessage != nil { return SyncBadgeState(symbol: "wrench.and.screwdriver", short: "Wartung", text: "Wartung") }
        if sync.isOffline {
            // Offline: sagen, wie viel sicher auf dem Gerät wartet; die Zeile über den Reitern nennt es im Einzelnen.
            let count = sync.transfer.waitingCount
            return SyncBadgeState(symbol: "icloud.slash", short: count == 0 ? "Offline" : "\(count) offen",
                                  text: count == 0 ? "Offline" : (count == 1 ? "Offline, 1 wartet" : "Offline, \(count) warten"))
        }
        if sync.summary?.hasProblems == true {
            return SyncBadgeState(symbol: "exclamationmark.icloud", short: "Prüfen", text: "Bitte prüfen", problem: true, needsAttention: true)
        }
        if let summary = sync.summary, !summary.isSettled {
            return SyncBadgeState(symbol: "icloud.and.arrow.up", short: "Überträgt", text: "Wird übertragen")
        }
        return SyncBadgeState(symbol: "checkmark.icloud", short: "Übertragen", text: "Alles übertragen")
    }
}

/// Stand der Übertragung in der dunkelblauen Kopfzeile, wenn etwas ansteht: halbdurchsichtige Kapsel, öffnet die Seite Synchronisation.
struct SyncPill: View {
    let state: SyncBadgeState
    let open: () -> Void

    var body: some View {
        Button(action: open) {
            HStack(spacing: 5) {
                Image(systemName: state.symbol).imageScale(.small)
                Text(state.short).lineLimit(1)
            }
            .font(.subheadline.weight(.semibold))
            .foregroundStyle(.white)
            .padding(.horizontal, Space.m)
            .frame(minHeight: 32)
            .background(state.problem ? Color(hex: 0xC0262D) : Color.white.opacity(0.18), in: Capsule())
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .fixedSize()
        .accessibilityLabel("Abgleich: \(state.text)")
        .accessibilityHint("Öffnet die Synchronisation")
    }
}

/// Kopf unter der Navigationsleiste: Titel links, rechts der Stand der Übertragung, darunter Einzelheiten.
struct BrandHeader<Trailing: View, Detail: View, Below: View>: View {
    @ViewBuilder let trailing: () -> Trailing
    @ViewBuilder let detail: () -> Detail
    /// Zweite Zeile über die ganze Breite (z. B. die Suche auf dem iPhone).
    @ViewBuilder let below: () -> Below
    @Environment(\.hasPadRail) private var rail
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xs))
                                                  : AnyLayout(HStackLayout(alignment: .center, spacing: Space.m))
        VStack(alignment: .leading, spacing: Space.m) {
            layout {
                detail()
                    .frame(maxWidth: .infinity, alignment: .leading)
                trailing()
            }
            below()
        }
        .foregroundStyle(.white)
        .padding(.horizontal, Space.l)
        .padding(.bottom, Space.m)
        .frame(maxWidth: .infinity, alignment: .leading)
        // iPad: einfarbig wie die Kopfzeilen der übrigen Bereiche.
        .background(LinearGradient(colors: [Theme.headerTop, rail ? Theme.headerTop : Theme.headerBottom], startPoint: .top, endPoint: .bottom)
            // Überlappt die Leiste darüber: Sonst scheint an der Pixelkante der helle Hintergrund als feine Linie durch.
            .padding(.top, -2)
            .ignoresSafeArea(edges: .horizontal))
    }
}

/// Runder Schnellknopf in Zeilen: Anrufen grün, Route gelb, E-Mail und Chat zart blau.
struct RoundAction: View {
    enum Kind {
        case call, route, mail, message

        var symbol: String {
            switch self {
            case .call: "phone.fill"
            case .route: "location.fill"
            case .mail: "envelope.fill"
            case .message: "message.fill"
            }
        }
        var fill: Color {
            switch self {
            case .call: Theme.call
            case .route: Theme.brand
            case .mail, .message: Theme.accentSoft
            }
        }
        var ink: Color {
            switch self {
            case .call: .white
            case .route: Theme.onBrand
            case .mail, .message: Theme.accent
            }
        }
    }

    let kind: Kind
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: kind.symbol)
                .font(.body.weight(SymbolWeight.control))
                .foregroundStyle(kind.ink)
                .frame(width: Size.minTap, height: Size.minTap)
                .background(kind.fill, in: Circle())
                .contentShape(Circle())
        }
        .buttonStyle(.borderless)
    }
}

/// Runder Knopf mit Beschriftung darunter, mehrere nebeneinander gleich breit (Kundenkarte); ohne Ziel ausgegraut.
struct RoundActionTile: View {
    let title: String
    let kind: RoundAction.Kind
    let action: () -> Void
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        Button(action: action) {
            VStack(spacing: Space.xs) {
                Image(systemName: kind.symbol)
                    .font(.title3.weight(SymbolWeight.control))
                    .foregroundStyle(kind.ink)
                    .frame(width: 52, height: 52)
                    .background(kind.fill, in: Circle())
                Text(title)
                    .font(Typo.metaStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .frame(maxWidth: .infinity)
            .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .opacity(isEnabled ? 1 : 0.4)
        .accessibilityLabel(title)
    }
}

/// Gelber Knopf unten rechts mit Plus und Beschriftung: Hinzufügen auf einer Seite, gut mit dem Daumen erreichbar.
struct FloatingAddLabel: View {
    let title: String

    var body: some View {
        HStack(spacing: Space.s) {
            Image(systemName: "plus").font(.title3.weight(.semibold))
            Text(title).font(Typo.headline).lineLimit(1)
        }
        .foregroundStyle(Theme.onBrand)
        .padding(.horizontal, Space.l)
        .frame(minHeight: Size.row)
        .floatingBrandBackground()
        .contentShape(Capsule())
    }
}

/// Auswahl über einer Liste: gewählt dunkelblau gefüllt, sonst weiße Kapsel mit Rand.
struct FilterPill: View {
    let title: String
    let isSelected: Bool
    /// Schmaler Rand, damit mehrere Knöpfe in eine Zeile passen.
    var compact = false
    /// Teilt sich die Breite gleichmäßig mit den Knöpfen daneben (nur für kurze Bezeichnungen).
    var fills = false
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Text(title)
                .font(Typo.subheadStrong)
                .lineLimit(1)
                .foregroundStyle(isSelected ? Theme.onAccent : Theme.accent)
                .padding(.horizontal, fills ? Space.s : compact ? Space.m : Space.l)
                .frame(maxWidth: fills ? .infinity : nil, minHeight: 40)
                .background(isSelected ? Theme.accentFill : Theme.surface, in: Capsule())
                .overlay(Capsule().strokeBorder(isSelected ? Color.clear : Theme.separator, lineWidth: 1))
                .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}

/// Zeile als dunkelblaue Karte mit heller Schrift (nächster Termin).
struct NavyRow: ViewModifier {
    func body(content: Content) -> some View {
        content
            .environment(\.colorScheme, .dark)
            .listRowBackground(LinearGradient(colors: [Theme.headerTop, Theme.headerBottom], startPoint: .topLeading, endPoint: .bottomTrailing))
    }
}
