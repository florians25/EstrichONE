import SwiftUI
#if DEBUG
import UIKit
#endif

/// Filterknopf der Hauptlisten (Kunden, Baustellen, Helpdesk) in der Symbolleiste, wie in Mail und Dateien: Trichter im
/// Kreis, gefüllt, sobald ein Filter vom Standard abweicht. Die Auswahl steht im Menü, nicht als Segment über der Liste.
struct ListFilterMenu<Content: View>: View {
    /// Weicht der Filter vom Standard ab?
    let isActive: Bool
    /// Kurzbeschreibung des Filters für VoiceOver (z. B. „Firmen, inkl. archivierte“).
    let summary: String
    var identifier = "listFilterMenu"
    @ViewBuilder let content: () -> Content

    var body: some View {
        Menu {
            content()
        } label: {
            Label("Filter", systemImage: isActive ? "line.3.horizontal.decrease.circle.fill" : "line.3.horizontal.decrease.circle")
        }
        .accessibilityLabel("Filter")
        .accessibilityValue(summary)
        .accessibilityIdentifier(identifier)
    }
}

/// Dezente Zeile über dem ersten Abschnitt, solange ein Filter aktiv ist: Trichter, Beschreibung und „Aufheben“.
/// Steht im Kopf des ersten Abschnitts, also ohne zusätzliche Listenzeile.
struct ListFilterCaption: View {
    let text: String
    let reset: () -> Void

    var body: some View {
        HStack(spacing: Space.s) {
            Label(text, systemImage: "line.3.horizontal.decrease")
                .labelStyle(TightLabelStyle())
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
                .lineLimit(1)
                .accessibilityLabel("Gefiltert: \(text)")
            Spacer(minLength: Space.s)
            Button("Aufheben", action: reset)
                .font(Typo.metaStrong)
                .foregroundStyle(Theme.accent)
                .buttonStyle(.borderless)
                .accessibilityLabel("Filter aufheben")
                .accessibilityIdentifier("clearListFilter")
        }
        .textCase(nil)
    }
}

#if DEBUG
/// Screenshot-Modus: öffnet das Menü eines Knopfs in der Symbolleiste (z. B. Filter), damit die Aufnahme die Auswahl
/// zeigt. SwiftUI kann ein `Menu` nicht selbst öffnen; hier über den Knopf der Navigationsleiste und seine
/// Kontextmenü-Interaktion (private Schnittstelle, nur Debug), ersatzweise wie VoiceOver über `accessibilityActivate`.
@MainActor
enum ShotMenuOpener {
    /// Mehrere Versuche, bis die Symbolleiste steht.
    static func open(identifier: String, label: String) async {
        for _ in 0..<4 {
            if tryOpen(identifier: identifier, label: label) { return }
            try? await Task.sleep(for: .milliseconds(600))
        }
    }

    private static func tryOpen(identifier: String, label: String) -> Bool {
        let windows = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.flatMap(\.windows).filter { !$0.isHidden }
        var roots: [UIView] = []
        // 1. Knöpfe der Navigationsleisten (UIBarButtonItem mit Menü).
        for bar in windows.flatMap({ views(in: $0) }).compactMap({ $0 as? UINavigationBar }) {
            for item in bar.items ?? [] {
                let buttons = (item.rightBarButtonItems ?? []) + item.trailingItemGroups.flatMap(\.barButtonItems)
                    + (item.leftBarButtonItems ?? [])
                for button in buttons where button.menu != nil || button.accessibilityIdentifier == identifier {
                    let matches = button.accessibilityIdentifier == identifier || button.accessibilityLabel == label || button.title == label
                    if matches, let view = button.value(forKey: "view") as? UIView { roots.append(view) }
                }
            }
        }
        // 2. Ansichten mit passender Kennung oder Beschriftung.
        roots += windows.flatMap { views(in: $0) }.filter { $0.accessibilityIdentifier == identifier || $0.accessibilityLabel == label }
        for root in roots {
            if let interaction = contextMenu(near: root) {
                present(interaction.0, in: interaction.1)
                return true
            }
        }
        if let first = roots.first { return first.accessibilityActivate() }
        return false
    }

    private static func views(in root: UIView) -> [UIView] {
        [root] + root.subviews.flatMap { views(in: $0) }
    }

    /// Kontextmenü-Interaktion in der Ansicht, darunter oder in den nächsten Ebenen darüber.
    private static func contextMenu(near view: UIView) -> (UIContextMenuInteraction, UIView)? {
        for candidate in views(in: view) {
            if let interaction = candidate.interactions.compactMap({ $0 as? UIContextMenuInteraction }).first { return (interaction, candidate) }
        }
        var current = view.superview
        var depth = 0
        while let item = current, depth < 3 {
            if let interaction = item.interactions.compactMap({ $0 as? UIContextMenuInteraction }).first { return (interaction, item) }
            current = item.superview
            depth += 1
        }
        return nil
    }

    private static func present(_ interaction: UIContextMenuInteraction, in view: UIView) {
        let selector = NSSelectorFromString("_presentMenuAtLocation:")
        if interaction.responds(to: selector), let method = class_getMethodImplementation(type(of: interaction), selector) {
            typealias Present = @convention(c) (AnyObject, Selector, CGPoint) -> Void
            unsafeBitCast(method, to: Present.self)(interaction, selector, CGPoint(x: view.bounds.midX, y: view.bounds.midY))
        } else {
            _ = view.accessibilityActivate()
        }
    }
}
#endif
