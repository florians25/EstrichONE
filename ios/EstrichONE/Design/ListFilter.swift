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
/// zeigt. SwiftUI kann ein `Menu` nicht selbst öffnen; hier über die Kontextmenü-Interaktion des Knopfs (nur Debug).
@MainActor
enum ShotMenuOpener {
    static func open(identifier: String, label: String) {
        let windows = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.flatMap(\.windows)
        for window in windows where !window.isHidden {
            if let (view, interaction) = find(in: window, identifier: identifier, label: label) {
                present(interaction, in: view)
                return
            }
        }
    }

    private static func matches(_ view: UIView, identifier: String, label: String) -> Bool {
        var current: UIView? = view
        var depth = 0
        while let item = current, depth < 4 {
            if item.accessibilityIdentifier == identifier || item.accessibilityLabel == label { return true }
            current = item.superview
            depth += 1
        }
        return view.subviews.contains { $0.accessibilityIdentifier == identifier || $0.accessibilityLabel == label }
    }

    private static func find(in view: UIView, identifier: String, label: String) -> (UIView, UIContextMenuInteraction)? {
        if let interaction = view.interactions.compactMap({ $0 as? UIContextMenuInteraction }).first,
           matches(view, identifier: identifier, label: label) {
            return (view, interaction)
        }
        for sub in view.subviews {
            if let found = find(in: sub, identifier: identifier, label: label) { return found }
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
