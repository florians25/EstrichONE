import EstrichCore
import SwiftUI

/// iPad: ruhige Startfläche oben auf „Heute“ mit großen Kacheln (Symbol und klare Beschriftung) für die Hauptbereiche,
/// damit beim Kunden vor Ort alles ohne Suchen erreichbar ist. Welche Kacheln erscheinen, bestimmt `StartTile.available`
/// (Module und Rechte). Große Trefferflächen; bei sehr großer Schrift weniger, dafür breitere Kacheln.
struct StartTilesGrid: View {
    let tiles: [StartTile]
    /// Mindestbreite einer Kachel; „Einfache Ansicht“ auf dem iPhone: zwei je Zeile.
    var minimum: CGFloat = 100
    let open: (StartTile) -> Void

    @Environment(\.dynamicTypeSize) private var typeSize

    private var columns: [GridItem] {
        [GridItem(.adaptive(minimum: typeSize.isAccessibilitySize ? 220 : minimum), spacing: Space.m, alignment: .top)]
    }

    var body: some View {
        LazyVGrid(columns: columns, spacing: Space.m) {
            ForEach(tiles) { tile in
                Button { open(tile) } label: { StartTileLabel(tile: tile) }
                    .buttonStyle(StartTileStyle())
                    .accessibilityLabel(tile.title)
                    .accessibilityHint(tile.detail)
                    .accessibilityIdentifier("startTile-\(tile.rawValue)")
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Bereiche")
        .accessibilityIdentifier("startTiles")
    }
}

private struct StartTileLabel: View {
    let tile: StartTile
    @ScaledMetric(relativeTo: .title2) private var circle: CGFloat = 52

    var body: some View {
        VStack(spacing: Space.s) {
            Image(systemName: tile.symbol)
                .font(.title2.weight(SymbolWeight.content))
                .foregroundStyle(Theme.accent)
                .frame(width: circle, height: circle)
                .background(Theme.accentSoft, in: Circle())
                .accessibilityHidden(true)
            Text(tile.title)
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textPrimary)
                .multilineTextAlignment(.center)
                // Ein Wort („Tagesbericht“) nicht trennen, sondern etwas kleiner setzen; mehrere Wörter dürfen umbrechen.
                .lineLimit(tile.title.contains(" ") ? 2 : 1)
                .minimumScaleFactor(0.75)
        }
        .padding(.vertical, Space.l)
        .padding(.horizontal, Space.xs)
        .frame(maxWidth: .infinity, minHeight: 112)
    }
}

/// Kachel als Fläche auf dem Hintergrund der Liste, beim Drücken leicht dunkler und kleiner.
private struct StartTileStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        let shape = RoundedRectangle(cornerRadius: Radius.l, style: .continuous)
        configuration.label
            .background(configuration.isPressed ? Theme.fillStrong : Theme.surface, in: shape)
            .overlay(shape.strokeBorder(Theme.separator, lineWidth: 1))
            .contentShape(shape)
            .hoverEffect(.highlight)
            .scaleEffect(configuration.isPressed ? 0.97 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.75), value: configuration.isPressed)
    }
}

extension StartTile {
    /// SF Symbol der Kachel (wie an den übrigen Stellen der App).
    var symbol: String {
        switch self {
        case .jobs: "list.bullet.clipboard"
        case .bauakten: "building.2"
        case .photo: "camera"
        case .diary: "book"
        case .material: "shippingbox"
        case .calendar: "calendar"
        case .customers: "person.2"
        case .chat: "bubble.left.and.bubble.right"
        }
    }
}
