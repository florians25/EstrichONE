import EstrichCore
import SwiftUI
import UIKit

/// Kopfbereiche und Bedienelemente im Erscheinungsbild von EstrichONE: dunkelblaue Kopfzeile mit weißer Schrift, gelbe
/// Hauptaktion, heller Seitenhintergrund. Knöpfe in den Leisten und die Reiterleiste bleiben Systemelemente (Liquid Glass ab iOS 26).
struct BrandBar: ViewModifier {
    /// Unter der Leiste folgt ein eigener Kopf (`BrandHeader`): nur die obere Farbe, der Verlauf läuft im Kopf weiter.
    var joinsHeader = false
    @Environment(\.colorScheme) private var environmentScheme
    @Environment(\.deviceScheme) private var deviceScheme
    @Environment(\.shotScene) private var shotScene

    func body(content: Content) -> some View {
        let colorScheme = deviceScheme ?? environmentScheme
        let colors = Theme.header(colorScheme)
        content
            .overlay(alignment: .topLeading) {
                if HeaderGlass.variant(shotScene) == .inspect {
                    Text(HeaderReport.shared.text).font(.system(size: 6.5, design: .monospaced)).foregroundStyle(.black).background(.white).allowsHitTesting(false)
                }
            }
            .scrollContentBackground(.hidden)
            .background(Theme.canvas.ignoresSafeArea())
            .environment(\.colorScheme, colorScheme)
            .toolbarBackground(LinearGradient(colors: [colors.top, joinsHeader ? colors.top : colors.bottom],
                                              startPoint: .topLeading, endPoint: .bottomTrailing), for: .navigationBar)
            .toolbarBackground(.visible, for: .navigationBar)
            .toolbarColorScheme(.dark, for: .navigationBar)
            .background(DarkNavigationBar(variant: HeaderGlass.variant(shotScene)).frame(width: 0, height: 0).accessibilityHidden(true))
    }
}

/// Wie die Leiste die Glasknöpfe einfärbt; im Screenshot-Modus je Bildschirm verschieden, um die Wege im Bild zu vergleichen.
enum HeaderGlass {
    case navigation, environment, tint, walk, inspect

    static func variant(_ scene: String?) -> HeaderGlass {
        switch scene ?? "" {
        case let name where name.hasPrefix("bau"): .environment
        case let name where name.hasPrefix("kunden"): .tint
        case let name where name.hasPrefix("chat"): .walk
        case "mehr": .inspect
        default: .navigation
        }
    }
}

extension EnvironmentValues {
    /// Erscheinungsbild des Geräts, wenn der Navigationsbereich selbst dunkel gestellt ist.
    @Entry var deviceScheme: ColorScheme?
}

@MainActor @Observable final class HeaderReport {
    static let shared = HeaderReport()
    var text = ""
}

private struct DarkNavigationBar: UIViewControllerRepresentable {
    let variant: HeaderGlass
    func makeUIViewController(context: Context) -> Controller { Controller(variant: variant) }
    func updateUIViewController(_ controller: Controller, context: Context) {}

    final class Controller: UIViewController {
        let variant: HeaderGlass
        init(variant: HeaderGlass) { self.variant = variant; super.init(nibName: nil, bundle: nil) }
        @available(*, unavailable) required init?(coder: NSCoder) { nil }

        override func viewDidAppear(_ animated: Bool) {
            super.viewDidAppear(animated)
            for delay in [0.0, 0.5, 1.2] {
                Task { try? await Task.sleep(for: .seconds(delay)); apply() }
            }
        }

        private func apply() {
            guard let nav = navigationController else { HeaderReport.shared.text = "kein navigationController, parent \(String(describing: parent))"; return }
            switch variant {
            case .environment: break
            case .navigation:
                nav.navigationBar.overrideUserInterfaceStyle = .dark
                nav.view.overrideUserInterfaceStyle = .dark
            case .tint:
                let ink = UIColor(red: 0.03, green: 0.09, blue: 0.31, alpha: 1)
                nav.navigationBar.tintColor = ink
                for controller in nav.viewControllers {
                    let entry: UINavigationItem = controller.navigationItem
                    var items: [UIBarButtonItem] = entry.leftBarButtonItems ?? []
                    items += entry.rightBarButtonItems ?? []
                    for group in entry.trailingItemGroups + entry.leadingItemGroups { items += group.barButtonItems }
                    for item in items {
                        item.tintColor = ink
                        item.style = UIBarButtonItem.Style.done
                    }
                }
            case .walk: walk(nav.view, 0) { view, _ in if String(describing: type(of: view)).contains("Glass") || view is UIVisualEffectView { view.overrideUserInterfaceStyle = .dark } }
            case .inspect:
                var lines = ["nav \(type(of: nav)) p \(nav.parent.map { String(describing: type(of: $0)).prefix(40) } ?? "nil") bar \(nav.navigationBar.traitCollection.userInterfaceStyle.rawValue) ov \(nav.navigationBar.overrideUserInterfaceStyle.rawValue)"]
                walk(nav.navigationBar, 0) { view, depth in
                    lines.append(String(repeating: " ", count: depth) + "\(String(describing: type(of: view)).prefix(46)) \(view.traitCollection.userInterfaceStyle.rawValue)/\(view.overrideUserInterfaceStyle.rawValue) \(Int(view.frame.width))x\(Int(view.frame.height))")
                }
                HeaderReport.shared.text = lines.prefix(90).joined(separator: "\n")
            }
        }

        private func walk(_ view: UIView, _ depth: Int, _ visit: (UIView, Int) -> Void) {
            visit(view, depth)
            view.subviews.forEach { walk($0, depth + 1, visit) }
        }
    }
}

extension View {
    /// Titel einer Übersichts- oder Detailseite mit dunkelblauer Kopfzeile. Eingabemasken (Blätter) behalten `navigationTitle`.
    /// Immer kompakt in der Leiste: Der große Systemtitel bliebe auf Dunkelblau dunkel und kostet Platz.
    func pageTitle(_ title: String, joinsHeader: Bool = false) -> some View {
        navigationTitle(title)
            .navigationBarTitleDisplayMode(.inline)
            .modifier(BrandBar(joinsHeader: joinsHeader))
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
struct BrandHeader<Trailing: View, Detail: View>: View {
    @ViewBuilder let trailing: () -> Trailing
    @ViewBuilder let detail: () -> Detail
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xs))
                                                  : AnyLayout(HStackLayout(alignment: .center, spacing: Space.m))
        layout {
            detail()
                .frame(maxWidth: .infinity, alignment: .leading)
            trailing()
        }
        .foregroundStyle(.white)
        .padding(.horizontal, Space.l)
        .padding(.bottom, Space.m)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(LinearGradient(colors: [Theme.headerTop, Theme.headerBottom], startPoint: .top, endPoint: .bottom)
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
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Text(title)
                .font(Typo.subheadStrong)
                .lineLimit(1)
                .foregroundStyle(isSelected ? Theme.onAccent : Theme.accent)
                .padding(.horizontal, Space.l)
                .frame(minHeight: 40)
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

/// Knopf der Kopfzeile als dunkelblau getöntes Glas.
struct ProminentHeaderButton: ViewModifier {
    func body(content: Content) -> some View {
        #if compiler(>=6.2)
        if #available(iOS 26, *) {
            content.buttonStyle(.glassProminent).tint(Color(hex: 0x07174F))
        } else {
            content
        }
        #else
        content
        #endif
    }
}

/// Eigener dunkelblauer Knopf der Kopfzeile ohne den gemeinsamen Glashintergrund des Systems.
struct DarkHeaderItem<Label: View>: ToolbarContent {
    var placement: ToolbarItemPlacement = .primaryAction
    @ViewBuilder let label: () -> Label

    var body: some ToolbarContent {
        #if compiler(>=6.2)
        if #available(iOS 26, *) {
            ToolbarItem(placement: placement) {
                label()
                    .foregroundStyle(.white)
                    .frame(minWidth: 44, minHeight: 44)
                    .glassEffect(.regular.tint(Color(hex: 0x07174F)).interactive(), in: .capsule)
                    .environment(\.colorScheme, .dark)
            }
            .sharedBackgroundVisibility(.hidden)
        } else {
            ToolbarItem(placement: placement) { label() }
        }
        #else
        ToolbarItem(placement: placement) { label() }
        #endif
    }
}
