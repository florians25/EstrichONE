import SwiftUI

/// Kachel mit Symbol auf getönter Fläche und Beschriftung: Startseite (mittig), Schnellzugriffe auf Heute und in der Bauakte
/// (linksbündig). Die wichtigste Aktion einer Seite ist gefüllt. Kacheln einer Reihe sind gleich groß.
struct ActionTile: View {
    let title: String
    let symbol: String
    var tone: Tone?
    var badge = 0
    var isFilled = false
    var isCentered = false
    var iconSize: CGFloat = 36
    var minHeight: CGFloat = 78
    let action: () -> Void
    @Environment(\.isEnabled) private var isEnabled
    @ScaledMetric(relativeTo: .subheadline) private var scale: CGFloat = 1

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.l, style: .continuous)
        Button(action: action) {
            VStack(alignment: isCentered ? .center : .leading, spacing: Space.s) {
                icon
                if !isCentered { Spacer(minLength: 0) }
                Text(title)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(isFilled ? .white : Theme.textPrimary)
                    .multilineTextAlignment(isCentered ? .center : .leading)
                    // Ein Wort nicht trennen, sondern etwas kleiner setzen; mehrere Wörter dürfen umbrechen.
                    .lineLimit(title.contains(" ") && !isCentered ? 2 : 1)
                    .minimumScaleFactor(0.7)
            }
            .padding(.vertical, Space.m)
            .padding(.horizontal, isCentered ? Space.xs : Space.m)
            .frame(maxWidth: .infinity, minHeight: minHeight, maxHeight: .infinity, alignment: isCentered ? .center : .leading)
            .background {
                if isFilled {
                    shape.fill(LinearGradient(colors: [Color(hex: 0x0C55B8), Color(hex: 0x08336F)], startPoint: .top, endPoint: .bottom))
                } else {
                    shape.fill(Theme.surface)
                }
            }
            .overlay(shape.strokeBorder(isFilled ? .clear : Theme.separator, lineWidth: 1))
            .overlay(alignment: .topTrailing) { AlertBadge(count: badge).padding(Space.s) }
            .contentShape(shape)
        }
        .buttonStyle(TileButtonStyle())
        .hoverEffect(.lift)
        .opacity(isEnabled ? 1 : 0.45)
        .accessibilityLabel(badge > 0 ? "\(title), \(badge)" : title)
    }

    private var icon: some View {
        let tone = tone ?? Tone.of(symbol: symbol)
        let side = iconSize * min(scale, 1.4)
        return Image(systemName: symbol)
            .font(.system(size: side * 0.5, weight: .medium))
            .foregroundStyle(isFilled ? .white : tone.ink)
            .frame(width: side, height: side)
            .background(isFilled ? Color.white.opacity(0.16) : tone.soft, in: RoundedRectangle(cornerRadius: side * 0.28, style: .continuous))
            .accessibilityHidden(true)
    }
}

/// Kacheln in gleich breiten Spalten; bei sehr großer Schrift weniger je Zeile.
struct TileGrid<Content: View>: View {
    var columns = 3
    var spacing: CGFloat = 10
    @ViewBuilder let content: () -> Content
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: spacing), count: typeSize.isAccessibilitySize ? max(1, columns / 2) : columns),
                  spacing: spacing) {
            content()
        }
    }
}

/// Schnellzugriff im Kopf der Bauakte: farbiges Symbol, darunter ein Wort. Sechs passen auf dem iPhone in eine Zeile.
struct HeadAction: View {
    let title: String
    let symbol: String
    var tone: Tone?
    var badge = 0
    var isFilled = false
    let action: () -> Void
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        Button(action: action) {
            VStack(spacing: 5) {
                let tone = tone ?? Tone.of(symbol: symbol)
                Image(systemName: symbol)
                    .font(.system(size: 19, weight: .medium))
                    .foregroundStyle(isFilled ? .white : tone.ink)
                    .frame(width: Size.minTap, height: Size.minTap)
                    .background(isFilled ? Theme.brand : tone.soft, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
                    .overlay(alignment: .topTrailing) { AlertBadge(count: badge).offset(x: 7, y: -6) }
                    .accessibilityHidden(true)
                Text(title)
                    .font(Typo.labelStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .frame(maxWidth: .infinity)
            .contentShape(Rectangle())
        }
        .buttonStyle(TileButtonStyle())
        .opacity(isEnabled ? 1 : 0.45)
        .accessibilityLabel(badge > 0 ? "\(title), \(badge)" : title)
    }
}

/// Zeile der Schnellzugriffe; bei sehr großer Schrift drei je Zeile.
struct HeadActionRow<Content: View>: View {
    @ViewBuilder let content: () -> Content
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        Group {
            if typeSize >= .xxLarge {
                TileGrid(columns: typeSize.isAccessibilitySize ? 4 : 3, spacing: Space.m, content: content)
            } else {
                HStack(alignment: .top, spacing: 0, content: content)
            }
        }
        .padding(.horizontal, 6)
        .padding(.vertical, 10)
    }
}
