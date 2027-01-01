import EstrichCore
import SwiftUI
import UIKit

/// Kopfbereiche und Bedienelemente im Erscheinungsbild von EstrichONE: blaue Kopfzeile mit weißer Schrift, Hauptaktion in
/// Markenblau, heller Seitenhintergrund. Knöpfe in den Leisten bleiben Systemelemente (Liquid Glass ab iOS 26).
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
    @Environment(\.hasPadBar) private var padBar
    @Environment(\.backToStart) private var backToStart
    @Environment(\.appBarHeight) private var barHeight
    @Environment(\.hidesAppBar) private var hidesAppBar
    @Environment(\.appBarAdd) private var add
    /// Stelle der Seite im Navigationsbereich.
    @State private var place = BarPlace()
    /// Vor iOS 26 bleibt der Zurück-Knopf des Systems.
    private var canGoBack: Bool { place.isDeeper && place.ownsBack }
    /// iPad: Liste ausblenden (in der Liste) bzw. wieder einblenden (im Inhalt). Hochkant führt der Knopf zurück zur Liste.
    private var showsListButton: Bool {
        guard let split, !place.isSheet else { return false }
        return isSidebar ? split.fitsBoth : !split.showsList && !place.isDeeper
    }

    /// Startseite und iPad: Dort gehört die Leiste zu einem größeren Kopf und bleibt einfarbig.
    private var showsGradient: Bool { !joinsHeader && (!padBar || place.isSheet) }

    func body(content: Content) -> some View {
        let colors = Theme.header(colorScheme)
        content
            .modifier(HeaderEdge(color: colors.bottom))
            .modifier(HeaderGradient(isOn: showsGradient))
            .scrollContentBackground(.hidden)
            .background(Theme.canvas.ignoresSafeArea())
            // Trennlinie zum Inhalt daneben: nur unter der blauen Kopfzeile, sonst steht dort ein heller Strich.
            .overlay(alignment: .trailing) {
                if isSidebar, let split, split.fitsBoth, split.showsList {
                    Theme.separator.frame(width: 1).ignoresSafeArea(edges: .bottom).allowsHitTesting(false).accessibilityHidden(true)
                }
            }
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
                // Bereich, der über eine Kachel der Startseite geöffnet wurde: zurück zur Startseite.
                if let backToStart, place.isKnown, !place.isDeeper, !place.isSheet {
                    ToolbarItem(placement: .topBarLeading) {
                        Button { backToStart() } label: { BackSymbol() }
                            .accessibilityLabel("Zurück zur Startseite")
                            .accessibilityIdentifier("backToStart")
                    }
                }
                if canGoBack, !hidesBack {
                    ToolbarItem(placement: .topBarLeading) {
                        Button { dismiss() } label: { BackSymbol() }
                            .accessibilityLabel("Zurück")
                            .accessibilityIdentifier("BackButton")
                    }
                }
            }
            .toolbarBackground(showsGradient ? Color.clear : padBar ? colors.bottom : colors.top, for: .navigationBar)
            .toolbarBackground(.visible, for: .navigationBar)
            .toolbarColorScheme(.dark, for: .navigationBar)
            .background(PageProbe(place: $place, allowsSwipe: !hidesBack, barHeight: hidesAppBar ? 0 : barHeight, add: add, publishes: !isSidebar)
                .frame(width: 0, height: 0).accessibilityHidden(true))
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

/// Verlauf der blauen Kopfzeile. Die Leiste des Systems zeigt nur eine einzelne Farbe, deshalb liegt er unter ihren Knöpfen über dem Inhalt.
private struct HeaderGradient: ViewModifier {
    let isOn: Bool
    @Environment(\.colorScheme) private var colorScheme

    func body(content: Content) -> some View {
        let colors = Theme.header(colorScheme)
        content.overlay(alignment: .top) {
            if isOn {
                Color.clear.frame(height: 0)
                    .background(LinearGradient(colors: [colors.top, colors.bottom], startPoint: .top, endPoint: .bottom).ignoresSafeArea(edges: [.top, .horizontal]))
                    .allowsHitTesting(false)
                    .accessibilityHidden(true)
            }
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

/// Pfeil zurück. Feste Maße halten ihn in der Mitte des runden Knopfs, auch wenn das System den Knopf einer anderen Seite weiterverwendet.
struct BackSymbol: View {
    var body: some View {
        Image(systemName: "chevron.left").frame(width: BarSymbol.maxWidth, height: 22)
    }
}

/// Wo eine Seite steht: auf dem Stapel, ganz vorn oder in einem Blatt.
struct BarPlace: Equatable {
    /// Schon eingehängt; vorher sind die übrigen Angaben nur Vorgaben.
    var isKnown = false
    /// Nicht die erste Seite ihres Navigationsbereichs.
    var isDeeper = false
    /// Eigener Zurück-Knopf (ab iOS 26).
    var ownsBack = false
    /// In einem Blatt oder Vollbild geöffnet.
    var isSheet = false
}

/// Knöpfe und Suchfeld der blauen Kopfzeile: nachtblau getöntes Glas mit weißen Symbolen (ab iOS 26), „Sichern“ hellblau. Ohne
/// Tönung bleibt das Glas im hellen Erscheinungsbild hellblau, weiße Symbole gingen darauf unter. SwiftUI legt Knöpfe bei Änderungen
/// neu an oder setzt sie zurück, deshalb werden sie beobachtet und sofort wieder gefärbt. Außerdem hält die Sonde unten Platz für
/// die schwebende Navigation frei und meldet ihr das Pluszeichen der Seite.
struct PageProbe: UIViewControllerRepresentable {
    @Binding var place: BarPlace
    var allowsSwipe = true
    /// Höhe der schwebenden Navigation; 0 blendet sie auf dieser Seite aus.
    var barHeight: CGFloat = 0
    var add: AppBarAdd?
    /// Die Listenspalte des iPads meldet nichts, maßgeblich ist der Inhalt daneben.
    var publishes = true

    func makeUIViewController(context: Context) -> Controller { Controller() }

    func updateUIViewController(_ controller: Controller, context: Context) {
        controller.allowsSwipe = allowsSwipe
        controller.barHeight = barHeight
        controller.add = add
        controller.publishes = publishes
        controller.onPlace = { new in
            if place != new { place = new }
        }
        controller.publishIfVisible()
    }

    final class Controller: UIViewController, UIGestureRecognizerDelegate {
        var allowsSwipe = true
        var barHeight: CGFloat = 0
        var add: AppBarAdd?
        var publishes = true
        var onPlace: (_ place: BarPlace) -> Void = { _ in }
        private var isShown = false
        private weak var entry: UINavigationItem?
        private var entryObservers: [NSKeyValueObservation] = []
        private var itemObservers: [NSKeyValueObservation] = []
        private var fieldObserver: NSKeyValueObservation?
        private static let ink = UIColor(hex: 0x06173A)
        private static let sky = UIColor(hex: 0x4CA4FF)
        /// Beschriftungen, die in der Kopfzeile hellblau hervorgehoben sind: abschließen und übernehmen.
        private static let confirming: Set<String> = ["Sichern", "Speichern", "Anlegen", "Senden", "Übernehmen", "Verschieben", "Tauschen",
                                                      "Freigeben", "Ergänzen", "Einplanen", "PDF erstellen", "Beantragen", "Weiter", "Fertigstellen"]

        override func viewWillAppear(_ animated: Bool) {
            super.viewWillAppear(animated)
            isShown = true
            attach()
            publishIfVisible()
        }

        override func viewDidDisappear(_ animated: Bool) {
            super.viewDidDisappear(animated)
            isShown = false
        }

        /// Platz für die schwebende Navigation und deren Pluszeichen; Blätter liegen darüber und bleiben außen vor.
        func publishIfVisible() {
            guard isShown, publishes, let page, !isSheet else { return }
            if page.additionalSafeAreaInsets.bottom != barHeight { page.additionalSafeAreaInsets.bottom = barHeight }
            let hidden = barHeight == 0, add = add
            // Nicht mitten in der Aktualisierung der Ansicht.
            Task { @MainActor in AppBar.shared.show(hidden: hidden, add: add) }
        }

        private var isSheet: Bool {
            var top: UIViewController = self
            while let parent = top.parent { top = parent }
            return top.presentingViewController != nil
        }

        override func viewDidAppear(_ animated: Bool) {
            super.viewDidAppear(animated)
            attach()
            clearStatusBar()
        }

        /// iPad: Liegt die Kopfzeile bildschirmfüllend direkt unter der Statusleiste, reichen die Knöpfe an die Uhrzeit heran;
        /// dann rückt sie etwas nach unten. Unter der Navigation der App und in Blättern ist Platz genug.
        private func clearStatusBar() {
            guard #available(iOS 26, *), UIDevice.current.userInterfaceIdiom == .pad,
                  let navigation = page?.navigationController, navigation.additionalSafeAreaInsets.top == 0,
                  let window = navigation.view.window, window.safeAreaInsets.top > 0,
                  navigation.view.convert(CGPoint.zero, to: window).y < 1 else { return }
            navigation.additionalSafeAreaInsets.top = 8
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
            var place = BarPlace(isKnown: true, isDeeper: (navigation.viewControllers.firstIndex(of: page) ?? 0) > 0, isSheet: isSheet)
            guard #available(iOS 26, *) else {
                // Vor iOS 26 gibt es keine Glasflächen: Der Zurück-Knopf des Systems ist weiß und bleibt.
                onPlace(place)
                return
            }
            place.ownsBack = true
            onPlace(place)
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
                    item.observe(\.isEnabled) { item, _ in MainActor.assumeIsolated { Self.darken(item) } },
                ]
            }
        }

        private static func darken(_ field: UISearchTextField) {
            if field.backgroundColor != ink { field.backgroundColor = ink }
        }

        private static func darken(_ item: UIBarButtonItem) {
            let confirms = item.isEnabled && confirming.contains(item.title ?? "")
            let tint = confirms ? sky : ink
            if item.tintColor != tint {
                item.tintColor = tint
                item.setTitleTextAttributes(confirms ? [.foregroundColor: ink] : nil, for: .normal)
            }
            if item.style != UIBarButtonItem.Style.done { item.style = UIBarButtonItem.Style.done }
        }

        func gestureRecognizerShouldBegin(_ gestureRecognizer: UIGestureRecognizer) -> Bool {
            guard allowsSwipe, let page, let navigation = page.navigationController else { return false }
            return navigation.viewControllers.count > 1 && navigation.transitionCoordinator == nil
        }
    }
}

extension View {
    /// Titel einer Seite oder Eingabemaske mit blauer Kopfzeile; Kamera und Bildbetrachter behalten `navigationTitle`.
    /// Immer kompakt in der Leiste: Der große Systemtitel bliebe auf Dunkelblau dunkel und kostet Platz.
    func pageTitle(_ title: String, joinsHeader: Bool = false, hidesBack: Bool = false) -> some View {
        navigationTitle(title)
            .navigationBarTitleDisplayMode(.inline)
            .modifier(BrandBar(joinsHeader: joinsHeader, hidesBack: hidesBack))
    }

    /// Hellblaue Fläche eines schwebenden Knopfs: ab iOS 26 Liquid Glass, davor eine deckende Fläche mit Schatten.
    @ViewBuilder
    func floatingBrandBackground() -> some View {
        #if compiler(>=6.2)
        if #available(iOS 26, *) {
            glassEffect(.regular.tint(Theme.sky).interactive(), in: Capsule())
        } else {
            background(Theme.sky, in: Capsule()).shadow(color: .black.opacity(0.25), radius: 8, y: 3)
        }
        #else
        background(Theme.sky, in: Capsule()).shadow(color: .black.opacity(0.25), radius: 8, y: 3)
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

/// Stand der Übertragung in der blauen Kopfzeile, wenn etwas ansteht: halbdurchsichtige Fläche, öffnet die Seite Synchronisation.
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
            .background(state.problem ? Color(hex: 0xC0262D) : Color.white.opacity(0.18), in: RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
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
    @Environment(\.hasPadBar) private var padBar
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
        // iPad: Der Verlauf liegt in der Kopfzeile darüber, hier geht dessen untere Farbe weiter.
        .background(LinearGradient(colors: [padBar ? Theme.headerBottom : Theme.headerTop, Theme.headerBottom], startPoint: .top, endPoint: .bottom)
            // Überlappt die Leiste darüber: Sonst scheint an der Pixelkante der helle Hintergrund als feine Linie durch.
            .padding(.top, -2)
            .ignoresSafeArea(edges: .horizontal))
    }
}

/// Schnellknopf in Zeilen: Anrufen grün, Route markenblau, E-Mail und Chat zart blau.
struct RoundAction: View {
    enum Kind {
        case call, route, mail, message

        var symbol: String {
            switch self {
            case .call: "phone"
            case .route: "location"
            case .mail: "envelope"
            case .message: "bubble.left"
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
                .background(kind.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
                .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
    }
}

/// Umschalter über einer Liste (z. B. Meine, Alle, Archiv): eine Leiste mit gleich breiten Feldern, das gewählte markenblau.
struct SegmentBar<Value: Hashable>: View {
    struct Item: Identifiable {
        let value: Value
        let title: String
        /// Ausführlich für VoiceOver, sonst wie `title`.
        var label: String?
        var id: Value { value }
    }

    let items: [Item]
    let selection: Value
    let select: (Value) -> Void

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        HStack(spacing: 0) {
            ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                let isSelected = item.value == selection
                Button { select(item.value) } label: {
                    Text(item.title)
                        .font(Typo.subheadStrong)
                        .lineLimit(1)
                        .minimumScaleFactor(0.75)
                        .foregroundStyle(isSelected ? Theme.onAccent : Theme.accent)
                        .padding(.horizontal, Space.xs)
                        .frame(maxWidth: .infinity, minHeight: Size.minTap)
                        .background(isSelected ? Theme.accentFill : Color.clear)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(item.label ?? item.title)
                .accessibilityAddTraits(isSelected ? .isSelected : [])
                // Trennstrich nur zwischen zwei nicht gewählten Feldern.
                if index < items.count - 1, !isSelected, items[index + 1].value != selection {
                    Rectangle().fill(Theme.separator).frame(width: 1, height: 22)
                }
            }
        }
        .background(Theme.surface)
        .clipShape(shape)
        .overlay(shape.strokeBorder(Theme.fieldBorder, lineWidth: 1).allowsHitTesting(false))
    }
}

/// Auswahl über einer Liste: gewählt markenblau gefüllt, sonst weiß mit Rand.
struct FilterPill: View {
    let title: String
    let isSelected: Bool
    let action: () -> Void

    private var shape: RoundedRectangle { RoundedRectangle(cornerRadius: Radius.m, style: .continuous) }

    var body: some View {
        Button(action: action) {
            Text(title)
                .font(Typo.subheadStrong)
                .lineLimit(1)
                .foregroundStyle(isSelected ? Theme.onAccent : Theme.accent)
                .padding(.horizontal, Space.l)
                .frame(minHeight: Size.minTap)
                .background(isSelected ? Theme.accentFill : Theme.surface, in: shape)
                .overlay(shape.strokeBorder(isSelected ? Color.clear : Theme.separator, lineWidth: 1))
                .contentShape(shape)
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}
