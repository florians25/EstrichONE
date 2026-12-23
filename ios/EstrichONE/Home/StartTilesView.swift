import EstrichCore
import SwiftUI

/// Ruhige Startfläche oben auf „Heute“ mit großen Kacheln (Symbol und klare Beschriftung) für die Hauptbereiche,
/// damit beim Kunden vor Ort alles ohne Suchen erreichbar ist. Welche Kacheln erscheinen, bestimmt `StartTile.available`
/// (Module und Rechte). Große Trefferflächen; bei sehr großer Schrift weniger, dafür breitere Kacheln.
struct StartTilesGrid: View {
    let tiles: [StartTile]
    /// Mindestbreite einer Kachel; „Einfache Ansicht“ auf dem iPhone: zwei je Zeile.
    var minimum: CGFloat = 100
    /// iPhone: zwei breite Kacheln je Zeile, Symbol links neben der Beschriftung, damit der erste Einsatz sichtbar bleibt.
    var wide = false
    let open: (StartTile) -> Void

    @Environment(\.dynamicTypeSize) private var typeSize

    private var columns: [GridItem] {
        if wide { return Array(repeating: GridItem(.flexible(), spacing: Space.s), count: typeSize.isAccessibilitySize ? 1 : 2) }
        return [GridItem(.adaptive(minimum: typeSize.isAccessibilitySize ? 220 : minimum), spacing: Space.m, alignment: .top)]
    }

    var body: some View {
        VStack(spacing: wide ? Space.s : Space.m) {
            LazyVGrid(columns: columns, spacing: wide ? Space.s : Space.m) {
                ForEach(tiles.filter { $0 != .newSite || completesRow }) { button($0, wide: wide) }
            }
            // „Neue Baustelle“ über die ganze Breite, damit unter den Kacheln keine Lücke bleibt.
            if tiles.contains(.newSite), !completesRow { button(.newSite, wide: true) }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Bereiche")
        .accessibilityIdentifier("startTiles")
    }

    /// iPad (drei Kacheln je Zeile in der linken Spalte): „Neue Baustelle“ füllt den freien Platz der letzten Zeile.
    private var completesRow: Bool {
        !wide && minimum == 100 && !typeSize.isAccessibilitySize && tiles.count.isMultiple(of: 3)
    }

    private func button(_ tile: StartTile, wide: Bool) -> some View {
        Button { open(tile) } label: { StartTileLabel(tile: tile, wide: wide) }
            .buttonStyle(StartTileStyle())
            .accessibilityLabel(tile.title)
            .accessibilityHint(tile.detail)
            .accessibilityIdentifier("startTile-\(tile.rawValue)")
    }
}

private struct StartTileLabel: View {
    let tile: StartTile
    let wide: Bool
    @ScaledMetric(relativeTo: .title2) private var circle: CGFloat = 52
    @ScaledMetric(relativeTo: .title3) private var smallCircle: CGFloat = 40

    var body: some View {
        if wide {
            HStack(spacing: Space.s) {
                icon(.title3, size: smallCircle)
                Text(tile.title)
                    // Eine Größe, in der auch „Meine Einsätze“ ungekürzt passt, damit alle Kacheln gleich aussehen.
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.7)
                Spacer(minLength: 0)
            }
            .padding(.horizontal, Space.m)
            .frame(maxWidth: .infinity, minHeight: 64)
        } else {
            tall
        }
    }

    private func icon(_ font: Font, size: CGFloat) -> some View {
        Image(systemName: tile.symbol)
            .font(font.weight(SymbolWeight.content))
            .foregroundStyle(Theme.accent)
            .frame(width: size, height: size)
            .background(Theme.accentSoft, in: Circle())
            .accessibilityHidden(true)
    }

    private var tall: some View {
        VStack(spacing: Space.s) {
            icon(.title2, size: circle)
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
        // Alle Kacheln einer Zeile gleich hoch, auch wenn eine Beschriftung umbricht.
        .frame(maxWidth: .infinity, minHeight: 112, maxHeight: .infinity)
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
        case .newSite: "plus"
        case .chat: "bubble.left.and.bubble.right"
        }
    }
}
