import SwiftUI

/// iPad: feste Liste links, Inhalt rechts (Baustellen, Kunden, Chat, Mehr), bündig nebeneinander und ohne schwebende Karte.
/// Ist das Fenster zu schmal für beide Spalten (hochkant, geteilter Bildschirm), steht zuerst die Liste über die ganze Breite,
/// nach der Auswahl nur der Inhalt mit „Zurück“ zur Liste. Im Querformat bleiben beide stehen; die Liste lässt sich ausblenden.
enum SplitColumns {
    /// Breite der Navigationsleiste links daneben (`PadRail`).
    static let railWidth: CGFloat = 104
    /// Breite der Listenspalte.
    static let listWidth: CGFloat = 340
    /// iPad 13 Zoll quer: etwas breitere Liste, damit Namen und Status in eine Zeile passen.
    static let wideListWidth: CGFloat = 380

    static func listWidth(for width: CGFloat) -> CGFloat { width >= 1240 ? wideListWidth : listWidth }

    /// Breite, die der Inhalt neben der Liste mindestens behalten soll (Bauakte mit Schnellaktionen in einer Zeile).
    static let minimumDetailWidth: CGFloat = 580
    /// Ansicht „Vor Ort“ der Bauakte ab dieser Breite (iPad 11 Zoll hochkant neben der Navigationsleiste).
    static let onSiteContent: CGFloat = 720
    /// Ab dieser Breite teilt sich der Inhalt selbst in zwei Spalten (Bauakte mit Bereich, Kunde mit Bauakten).
    static let twoColumnContent: CGFloat = 860

    /// Passen Liste und Inhalt nebeneinander? Unbekannte Breite (noch nicht gemessen) zählt als breit.
    static func fitsSideBySide(width: CGFloat) -> Bool {
        width <= 0 || width - listWidth >= minimumDetailWidth
    }

    /// Sichtbare Spalten: ohne Auswahl immer die Liste, mit Auswahl bei wenig Platz nur der Inhalt.
    static func visibility(width: CGFloat, hasSelection: Bool) -> NavigationSplitViewVisibility {
        hasSelection && !fitsSideBySide(width: width) ? .detailOnly : .all
    }
}

/// Stand der umgebenden Spalten für die Knöpfe der Kopfzeile (`BrandBar`).
struct SplitState {
    let showsList: Bool
    /// Liste und Inhalt passen nebeneinander: Liste aus- und einblenden, sonst „Zurück“ zur Liste.
    let fitsBoth: Bool
    let setList: @MainActor (Bool) -> Void
}

extension EnvironmentValues {
    /// Spalten der umgebenden Ansicht (iPad); ohne Spalten `nil`.
    @Entry var splitState: SplitState?
    /// Die Ansicht steht in der Listenspalte.
    @Entry var isSidebarColumn = false
    /// iPad: Die Navigationsleiste links steht. Bereiche, die dort einen eigenen Eintrag haben, stehen dann nicht noch einmal unter „Mehr“.
    @Entry var hasPadRail = false
}

/// Liste und Inhalt nebeneinander. Beide bleiben im Aufbau, auch wenn gerade nur eine Spalte zu sehen ist (Blätterstand und Suche
/// bleiben erhalten).
struct PadSplit<Selection: Equatable, Master: View, Detail: View>: View {
    @Binding var selection: Selection?
    /// Liste trotz Auswahl stehen lassen (Screenshot-Modus „…-liste“).
    var keepsList = false
    @ViewBuilder let list: () -> Master
    @ViewBuilder let detail: () -> Detail
    @State private var width: CGFloat = 0
    /// Von Hand ausgeblendete Liste (nur wenn beide Spalten Platz haben).
    @State private var hidesList = false

    private var fits: Bool { SplitColumns.fitsSideBySide(width: width) }
    private var showsList: Bool {
        fits ? !hidesList : keepsList || SplitColumns.visibility(width: width, hasSelection: selection != nil) == .all
    }
    private var showsDetail: Bool { fits || !showsList }

    var body: some View {
        PadSplitLayout(showsBoth: showsList && showsDetail) {
            list()
                .environment(\.isSidebarColumn, true)
                .opacity(showsList ? 1 : 0)
                .allowsHitTesting(showsList)
                .accessibilityHidden(!showsList)
            detail()
                .opacity(showsDetail ? 1 : 0)
                .allowsHitTesting(showsDetail)
                .accessibilityHidden(!showsDetail)
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .environment(\.splitState, SplitState(showsList: showsList, fitsBoth: fits) { shown in
            withAnimation(.snappy) {
                if fits { hidesList = !shown } else if shown { selection = nil }
            }
        })
    }
}

/// Eine ausgeblendete Spalte behält ihre Maße, als stünde sie allein.
private struct PadSplitLayout: Layout {
    let showsBoth: Bool

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        proposal.replacingUnspecifiedDimensions(by: CGSize(width: 800, height: 600))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 else { return }
        let fits = SplitColumns.fitsSideBySide(width: bounds.width)
        let listWidth = fits ? min(SplitColumns.listWidth(for: bounds.width), bounds.width) : bounds.width
        let detailX = showsBoth ? listWidth : 0
        subviews[0].place(at: bounds.origin, proposal: ProposedViewSize(width: listWidth, height: bounds.height))
        subviews[1].place(at: CGPoint(x: bounds.minX + detailX, y: bounds.minY),
                          proposal: ProposedViewSize(width: bounds.width - detailX, height: bounds.height))
    }
}

/// Zeile einer Liste: auf dem iPhone öffnet sie die nächste Seite, auf dem iPad wählt sie den Inhalt der rechten Spalte.
struct MasterRow<ID: Hashable, Label: View>: View {
    let id: ID
    @Binding var selection: ID?
    let selects: Bool
    @ViewBuilder let label: () -> Label

    var body: some View {
        if selects {
            Button { selection = id } label: {
                label()
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .selectedRow(selection == id)
        } else {
            NavigationLink(value: id, label: label)
        }
    }
}

extension View {
    /// Gewählte Zeile der Listenspalte: zart blau hinterlegt.
    func selectedRow(_ isSelected: Bool) -> some View {
        listRowBackground(isSelected ? Theme.accentSoft : nil)
            .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}
