import SwiftUI

/// iPad: Liste links, Inhalt rechts (Baustellen, Kunden) in einer `NavigationSplitView` im Stil `.balanced`. Die Liste
/// liegt dabei nie über dem Inhalt, sondern verkleinert ihn. Ist das Fenster zu schmal für beide Spalten (hochkant,
/// Split View, Fenster), zeigt die App nach der Auswahl eines Eintrags nur den Inhalt; die Liste blendet die
/// Seitenleisten-Taste in der Kopfzeile (`BrandBar`) wieder ein (wie in Mail). Im Querformat und in breiten Fenstern bleiben beide stehen.
enum SplitColumns {
    /// Breite der Listenspalte (`navigationSplitViewColumnWidth(ideal:)` der Listen).
    static let listWidth: CGFloat = 380
    /// Breite, die der Inhalt neben der Liste mindestens behalten soll (Bauakte mit Schnellaktionen in einer Zeile).
    static let minimumDetailWidth: CGFloat = 560

    /// Passen Liste und Inhalt nebeneinander? Unbekannte Breite (noch nicht gemessen) zählt als breit.
    static func fitsSideBySide(width: CGFloat) -> Bool {
        width <= 0 || width - listWidth >= minimumDetailWidth
    }

    /// Sichtbare Spalten für die Breite der Split-Ansicht: ohne Auswahl immer die Liste, mit Auswahl bei wenig Platz nur
    /// der Inhalt.
    static func visibility(width: CGFloat, hasSelection: Bool) -> NavigationSplitViewVisibility {
        hasSelection && !fitsSideBySide(width: width) ? .detailOnly : .all
    }
}

extension EnvironmentValues {
    /// Sichtbare Spalten der umgebenden Split-Ansicht (iPad); ohne Split-Ansicht `nil`.
    @Entry var splitColumns: Binding<NavigationSplitViewVisibility>?
    /// Die Ansicht steht in der Listenspalte der Split-Ansicht.
    @Entry var isSidebarColumn = false
    /// iPad: Der Kalender hat oben keinen rollenden Inhalt, das Glas der Reiterleiste wird dort dunkel. Er meldet das hier,
    /// damit der gewählte Reiter weiß statt dunkelblau auf dunkelblau erscheint.
    @Entry var tabBarIsDark: Binding<Bool>?
}

extension View {
    /// Misst die Breite der Split-Ansicht und passt die sichtbaren Spalten an Breite und Auswahl an (`SplitColumns`).
    /// `keepsList`: Liste trotz Auswahl stehen lassen (Screenshot-Modus „…-liste“).
    func splitColumns<Selection: Equatable>(_ columns: Binding<NavigationSplitViewVisibility>, width: Binding<CGFloat>,
                                            selection: Selection?, keepsList: Bool = false) -> some View {
        onGeometryChange(for: CGFloat.self) { $0.size.width } action: { newWidth in
            let wasSideBySide = SplitColumns.fitsSideBySide(width: width.wrappedValue)
            width.wrappedValue = newWidth
            // Nur beim Wechsel zwischen breit und schmal (Drehen, Fenstergröße), nicht bei jeder kleinen Änderung:
            // Eine von Hand eingeblendete Liste bleibt stehen.
            if wasSideBySide != SplitColumns.fitsSideBySide(width: newWidth) {
                columns.wrappedValue = keepsList ? .all : SplitColumns.visibility(width: newWidth, hasSelection: selection != nil)
            }
        }
        .onChange(of: selection) { _, newValue in
            columns.wrappedValue = keepsList ? .all : SplitColumns.visibility(width: width.wrappedValue, hasSelection: newValue != nil)
        }
        .environment(\.splitColumns, columns)
        .overlay { SplitStatusBand() }
    }
}

/// Die Split-Ansicht malt ihren hellen Grund bis unter die Statusleiste. Dort dunkelblau wie die Kopfzeile, damit Uhrzeit und
/// Empfang (weiß) lesbar bleiben. Liegt unter der Reiterleiste.
private struct SplitStatusBand: View {
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        GeometryReader { proxy in
            Theme.header(colorScheme).top
                .frame(height: proxy.safeAreaInsets.top)
                .offset(y: -proxy.safeAreaInsets.top)
        }
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}
