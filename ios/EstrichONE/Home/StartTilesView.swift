import EstrichCore
import SwiftUI

/// Ruhige Startfläche oben auf „Heute“ mit großen Kacheln (Symbol und klare Beschriftung) für die Hauptbereiche,
/// damit beim Kunden vor Ort alles ohne Suchen erreichbar ist. Welche Kacheln erscheinen, bestimmt `StartTile.available`
/// (Module und Rechte). Große Trefferflächen; bei sehr großer Schrift weniger, dafür breitere Kacheln.
struct StartTilesGrid: View {
    let tiles: [StartTile]
    /// iPhone: zwei breite Kacheln je Zeile, Symbol links neben der Beschriftung, damit der erste Einsatz sichtbar bleibt.
    var wide = false
    /// iPad: feste Zahl Kacheln je Zeile, alle gleich groß.
    var perRow: Int?
    let open: (StartTile) -> Void

    @Environment(\.dynamicTypeSize) private var typeSize

    private var columns: [GridItem] {
        if let perRow { return Array(repeating: GridItem(.flexible(), spacing: Space.s), count: max(1, perRow)) }
        if wide { return Array(repeating: GridItem(.flexible(), spacing: Space.s), count: typeSize.isAccessibilitySize ? 1 : 2) }
        return [GridItem(.adaptive(minimum: typeSize.isAccessibilitySize ? 220 : 100), spacing: Space.m, alignment: .top)]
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

    /// „Neue Baustelle“ steht mit in der Reihe (iPad) statt darunter über die ganze Breite.
    private var completesRow: Bool {
        perRow.map { tiles.count.isMultiple(of: $0) } ?? (!wide && !typeSize.isAccessibilitySize && tiles.count.isMultiple(of: 3))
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

    var body: some View {
        if wide {
            WideTileLabel(title: tile.title, symbol: tile.symbol)
        } else {
            tall
        }
    }

    private var tall: some View {
        VStack(spacing: Space.s) {
            TileIcon(symbol: tile.symbol, font: .title2, size: circle)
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

/// Breite Kachel: Symbol links, Beschriftung in einer Zeile.
struct WideTileLabel: View {
    let title: String
    let symbol: String
    @ScaledMetric(relativeTo: .title3) private var circle: CGFloat = 40

    var body: some View {
        HStack(spacing: Space.s) {
            TileIcon(symbol: symbol, font: .title3, size: circle)
            Text(title)
                // Eine Größe, in der auch „Neue Baustelle“ ungekürzt passt, damit alle Kacheln gleich aussehen.
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textPrimary)
                .lineLimit(1)
                .minimumScaleFactor(0.7)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, Space.m)
        .frame(maxWidth: .infinity, minHeight: 64)
    }
}

/// Symbol der Kachel im hellblauen Kreis.
private struct TileIcon: View {
    let symbol: String
    let font: Font
    let size: CGFloat

    var body: some View {
        Image(systemName: symbol)
            .font(font.weight(SymbolWeight.content))
            .foregroundStyle(Theme.accent)
            .frame(width: size, height: size)
            .background(Theme.accentSoft, in: Circle())
            .accessibilityHidden(true)
    }
}

/// Kachel als Fläche auf dem Hintergrund der Liste, beim Drücken leicht dunkler und kleiner.
struct StartTileStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        let shape = RoundedRectangle(cornerRadius: Radius.xl, style: .continuous)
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

/// Bereich als Kachel unter „Mehr“ auf dem iPhone.
struct AreaTile: Identifiable {
    let id: String
    let title: String
    let symbol: String
    let action: () -> Void
}

/// Zwei gleich große Kacheln je Zeile, Symbol links neben der Beschriftung (sehr große Schrift: eine je Zeile).
struct AreaTilesGrid: View {
    let tiles: [AreaTile]
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let perRow = typeSize.isAccessibilitySize ? 1 : 2
        // Bleibt eine Kachel übrig, geht sie über die ganze Breite; daneben entsteht keine Lücke.
        let paired = tiles.count - tiles.count % perRow
        VStack(spacing: Space.s) {
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: Space.s), count: perRow), spacing: Space.s) {
                ForEach(tiles.prefix(paired)) { button($0) }
            }
            ForEach(tiles.dropFirst(paired)) { button($0) }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Bereiche")
    }

    private func button(_ tile: AreaTile) -> some View {
        Button(action: tile.action) { WideTileLabel(title: tile.title, symbol: tile.symbol) }
            .buttonStyle(StartTileStyle())
            .accessibilityLabel(tile.title)
            .accessibilityIdentifier(tile.id)
    }
}
