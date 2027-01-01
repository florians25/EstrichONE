import SwiftUI

/// Rangstufe einer Schaltfläche. Je Bildschirmbereich höchstens eine `primary`. Abgebildet auf die Systemstile.
enum ButtonRank {
    /// Markenblau gefüllt, weiße Schrift: die eine Hauptaktion.
    case primary
    /// Früher eigene Akzentfarbe; heute gleich `primary` (eine Akzentfarbe).
    case accent
    /// Weiß mit feinem Rand, Schrift in Markenblau: Nebenaktionen.
    case secondary
    /// Nur Schrift; beim Drücken eine getönte Fläche.
    case tertiary
    /// Löschen, Verwerfen, Stornieren.
    case destructive
}

enum ButtonSize {
    /// Standard für Formulare und Einrichtung, 48 pt hoch.
    case regular
    /// Kompakt in Zeilen und Leisten, 44 pt hoch.
    case compact
}

/// Schaltflächen von EstrichONE, überall gleich: `primary` bzw. `accent` markenblau gefüllt mit weißer Schrift, `secondary` weiß
/// mit feinem Rand und blauer Schrift, `tertiary` nur Schrift, `destructive` wie `secondary` in Rot. Nebeneinanderliegende sind
/// gleich hoch. `fullWidth` streckt die Beschriftung über die ganze Breite. Die Schrift folgt Dynamic Type.
struct EstrichButtonStyle: PrimitiveButtonStyle {
    var rank: ButtonRank = .primary
    var size: ButtonSize = .regular
    var fullWidth = false

    func makeBody(configuration: Configuration) -> some View {
        Button(role: rank == .destructive ? .destructive : configuration.role, action: configuration.trigger) {
            configuration.label
        }
        .buttonStyle(FlatButtonStyle(rank: rank, size: size, fullWidth: fullWidth))
    }
}

private struct FlatButtonStyle: ButtonStyle {
    let rank: ButtonRank
    let size: ButtonSize
    let fullWidth: Bool

    func makeBody(configuration: Configuration) -> some View {
        FlatButtonBody(configuration: configuration, rank: rank, size: size, fullWidth: fullWidth)
    }
}

private struct FlatButtonBody: View {
    let configuration: ButtonStyleConfiguration
    let rank: ButtonRank
    let size: ButtonSize
    let fullWidth: Bool
    @Environment(\.isEnabled) private var isEnabled

    private var isFilled: Bool { rank == .primary || rank == .accent }
    private var ink: Color { isFilled ? Theme.onBrand : rank == .destructive ? Theme.danger : Theme.accent }
    private var fill: Color {
        let pressed = configuration.isPressed
        if isFilled { return pressed ? Theme.brandPressed : Theme.brand }
        if rank == .tertiary { return pressed ? Theme.fill : .clear }
        return pressed ? Theme.fillStrong : Theme.surface
    }

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        configuration.label
            .labelStyle(TightLabelStyle())
            .font(size == .regular ? Typo.headline : Typo.subheadStrong)
            .multilineTextAlignment(.center)
            .modifier(ButtonLines(fullWidth: fullWidth))
            .foregroundStyle(ink)
            .padding(.horizontal, rank == .tertiary ? Space.s : size == .regular ? Space.l : Space.m)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: fullWidth ? .infinity : nil, minHeight: size == .regular ? 48 : Size.minTap)
            .background(fill, in: shape)
            .overlay(shape.strokeBorder(isFilled || rank == .tertiary ? .clear : Theme.fieldBorder, lineWidth: 1))
            .contentShape(shape)
            .hoverEffect(.highlight)
            .opacity(isEnabled ? 1 : 0.45)
            .sensoryFeedback(.impact(weight: .light, intensity: 0.6), trigger: configuration.isPressed) { _, pressed in pressed }
    }
}

/// Knöpfe über die ganze Breite einzeilig, damit nebeneinanderliegende gleich hoch sind; bei sehr großer Schrift zwei Zeilen.
private struct ButtonLines: ViewModifier {
    let fullWidth: Bool
    @Environment(\.dynamicTypeSize) private var typeSize

    func body(content: Content) -> some View {
        content
            .lineLimit(fullWidth && !typeSize.isAccessibilitySize ? 1 : 2)
            .minimumScaleFactor(0.8)
    }
}

/// Symbol und Text dicht beieinander (wie in Systemschaltflächen).
struct TightLabelStyle: LabelStyle {
    func makeBody(configuration: Configuration) -> some View {
        HStack(spacing: 7) {
            configuration.icon
                .imageScale(.medium)
                .accessibilityHidden(true)
            configuration.title
        }
    }
}

/// Aktion als Kachel: kleines Symbol über kurzer Beschriftung, wie die Schnellaktionen der Kontakte-App. Für Leisten mit drei bis
/// fünf gleichrangigen Aktionen (Route, Anrufen, Chat); 62 pt hoch, hell mit Rand und blauer Schrift. `primary` ist blau gefüllt.
struct ActionTileStyle: ButtonStyle {
    var rank: ButtonRank = .secondary

    func makeBody(configuration: Configuration) -> some View {
        ActionTileBody(configuration: configuration, rank: rank)
    }
}

private struct ActionTileBody: View {
    let configuration: ButtonStyleConfiguration
    let rank: ButtonRank
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        let pressed = configuration.isPressed
        let prominent = rank == .primary || rank == .accent
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        configuration.label
            .labelStyle(VerticalLabelStyle(iconTint: prominent ? Theme.onBrand : Theme.accent))
            .foregroundStyle(prominent ? Theme.onBrand : Theme.accent)
            .frame(maxWidth: .infinity, minHeight: 62)
            .background {
                shape.fill(prominent ? (pressed ? Theme.brandPressed : Theme.brand) : (pressed ? Theme.fillStrong : Theme.canvas))
            }
            .overlay(shape.strokeBorder(prominent ? .clear : Theme.separator, lineWidth: 1))
            .contentShape(shape)
            .hoverEffect(.highlight)
            .scaleEffect(pressed ? 0.96 : 1)
            .opacity(isEnabled ? 1 : 0.4)
            .animation(.spring(response: 0.25, dampingFraction: 0.75), value: pressed)
            .sensoryFeedback(.impact(weight: .light, intensity: 0.6), trigger: pressed) { _, isPressed in isPressed }
    }
}

private struct VerticalLabelStyle: LabelStyle {
    let iconTint: Color

    func makeBody(configuration: Configuration) -> some View {
        VStack(spacing: 2) {
            configuration.icon
                .font(.title3.weight(.medium))
                .foregroundStyle(iconTint)
                .frame(height: 24)
                .accessibilityHidden(true)
            configuration.title
                .font(.footnote.weight(.semibold))
                .lineLimit(1)
                .minimumScaleFactor(0.8)
        }
        .padding(.horizontal, 4)
        .padding(.vertical, 4)
    }
}

/// Reihe gleichrangiger Aktionen in einer Karte (z. B. Einplanen, Mitarbeiter, Verschieben): alle Knöpfe gleich breit und gleich
/// hoch, Symbol über einzeiliger Beschriftung (`ActionTileStyle`), nie getrennt. Bei sehr großer Schrift (Bedienungshilfen)
/// stehen die Knöpfe untereinander über die ganze Breite, Symbol links neben dem Text.
struct ActionButtonRow<Content: View>: View {
    @Environment(\.dynamicTypeSize) private var typeSize
    private let content: Content

    init(@ViewBuilder content: () -> Content) {
        self.content = content()
    }

    var body: some View {
        if typeSize.isAccessibilitySize {
            VStack(spacing: Space.s) { content }
                .buttonStyle(ActionRowButtonStyle())
        } else {
            HStack(alignment: .top, spacing: Space.s) { content }
                .buttonStyle(ActionTileStyle())
        }
    }
}

/// Aktion über die ganze Breite, Symbol links neben dem Text (gestapelte `ActionButtonRow` bei großer Schrift).
struct ActionRowButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        ActionRowButtonBody(configuration: configuration)
    }
}

private struct ActionRowButtonBody: View {
    let configuration: ButtonStyleConfiguration
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        let pressed = configuration.isPressed
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        configuration.label
            .labelStyle(TightLabelStyle())
            .font(Typo.subheadStrong)
            .foregroundStyle(Theme.accent)
            .multilineTextAlignment(.leading)
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity, minHeight: Size.tile, alignment: .leading)
            .background { shape.fill(pressed ? Theme.fillStrong : Theme.fill) }
            .contentShape(shape)
            .hoverEffect(.highlight)
            .opacity(isEnabled ? 1 : 0.4)
            .sensoryFeedback(.impact(weight: .light, intensity: 0.6), trigger: pressed) { _, isPressed in isPressed }
    }
}

/// Symbolschaltfläche (44 pt), z. B. Anrufen oder Route in einer Zeile.
struct IconButtonStyle: ButtonStyle {
    var rank: ButtonRank = .secondary

    func makeBody(configuration: Configuration) -> some View {
        let pressed = configuration.isPressed
        let prominent = rank == .primary || rank == .accent
        configuration.label
            .labelStyle(.iconOnly)
            .font(.body.weight(SymbolWeight.control))
            .foregroundStyle(prominent ? Theme.onBrand : (rank == .destructive ? Theme.danger : Theme.accent))
            .frame(width: Size.minTap, height: Size.minTap)
            .background {
                RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
                    .fill(prominent ? (pressed ? Theme.brandPressed : Theme.brand) : (pressed ? Theme.fillStrong : Theme.accentSoft))
            }
            .contentShape(Rectangle())
            .hoverEffect(.highlight)
            .scaleEffect(pressed ? 0.92 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.75), value: pressed)
            .sensoryFeedback(.impact(weight: .light, intensity: 0.6), trigger: pressed) { _, isPressed in isPressed }
    }
}

/// Beschriftung für Schaltflächen über die ganze Breite (Einrichtung, Anmeldung, Formulare), optional mit Ladeanzeige.
struct ActionLabel: View {
    let title: LocalizedStringKey
    let systemImage: String?
    var isBusy = false

    init(_ title: LocalizedStringKey, systemImage: String? = nil, isBusy: Bool = false) {
        self.title = title
        self.systemImage = systemImage
        self.isBusy = isBusy
    }

    var body: some View {
        HStack(spacing: 8) {
            if isBusy {
                ProgressView().controlSize(.small)
            } else if let systemImage {
                Image(systemName: systemImage)
                    .imageScale(.medium)
                    .accessibilityHidden(true)
            }
            Text(title)
        }
        .frame(maxWidth: .infinity)
    }
}

/// Kachel mit Druckzustand (leicht kleiner, abgedunkelt) und Haptik.
struct TileButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .overlay {
                RoundedRectangle(cornerRadius: Radius.l, style: .continuous)
                    .fill(Color.black.opacity(configuration.isPressed ? 0.06 : 0))
            }
            .scaleEffect(configuration.isPressed ? 0.97 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.75), value: configuration.isPressed)
            .sensoryFeedback(.impact(weight: .light, intensity: 0.6), trigger: configuration.isPressed) { _, pressed in pressed }
    }
}

/// „Sichern“ im blauen Kopf: hellblau mit dunkler Schrift, rund.
struct HeaderSaveStyle: ButtonStyle {
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(Typo.bodyStrong)
            .foregroundStyle(Theme.onSky)
            .padding(.horizontal, Space.l)
            .frame(minHeight: Size.minTap)
            .background(Theme.sky, in: Capsule())
            .opacity(isEnabled ? (configuration.isPressed ? 0.8 : 1) : 0.5)
            .contentShape(Capsule())
    }
}

/// Große Auswahl (z. B. „In Ordnung / Mangel / Entfällt“, Ergebnis der Abnahme): gut mit Handschuhen, die gewählte
/// Option in Markenblau gefüllt (Ergebnisse in ihrer Statusfarbe getönt), Farbe, Symbol und Text gemeinsam.
struct ChoiceButton: View {
    /// Kachel: Symbol über dem Text, zentriert. Zeile: Symbol links, Text linksbündig über die ganze Breite (lange Werte).
    enum Layout {
        case tile
        case row
    }

    let title: String
    let symbol: String
    let isSelected: Bool
    var tone: Chip.Tone = .accent
    var layout: Layout = .tile
    let action: () -> Void

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        Button {
            // Auswahl statt Text: eine noch offene Tastatur nicht über den Kacheln stehen lassen.
            Keyboard.dismiss()
            action()
        } label: {
            label
                .foregroundStyle(isSelected ? foreground : Theme.textSecondary)
                .background(isSelected ? background : Theme.surface, in: shape)
                .overlay(shape.strokeBorder(isSelected ? border : Theme.fieldBorder, lineWidth: isSelected ? 1.5 : 1))
                .contentShape(shape)
        }
        .buttonStyle(TileButtonStyle())
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .sensoryFeedback(.selection, trigger: isSelected)
    }

    /// Text bricht um statt abgeschnitten zu werden (lange Werte, große Schrift).
    @ViewBuilder
    private var label: some View {
        switch layout {
        case .tile:
            VStack(spacing: 4) {
                Image(systemName: symbol)
                    .font(.body.weight(SymbolWeight.control))
                    .accessibilityHidden(true)
                Text(title)
                    .font(Typo.metaStrong)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, minHeight: 48)
        case .row:
            HStack(spacing: Space.m) {
                Image(systemName: symbol)
                    .font(.body.weight(SymbolWeight.control))
                    .accessibilityHidden(true)
                Text(title)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(isSelected ? foreground : Theme.textPrimary)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.m)
            .frame(maxWidth: .infinity, minHeight: 48, alignment: .leading)
        }
    }

    private var foreground: Color {
        switch tone {
        case .neutral: Theme.textPrimary
        case .accent: Theme.onAccent
        case .success: Theme.success
        case .warning: Theme.warning
        case .danger: Theme.danger
        }
    }

    private var background: Color {
        switch tone {
        case .neutral: Theme.fillStrong
        case .accent: Theme.accentFill
        case .success: Theme.successSoft
        case .warning: Theme.warningSoft
        case .danger: Theme.dangerSoft
        }
    }

    private var border: Color { tone == .accent ? .clear : foreground.opacity(0.55) }
}

/// Zeilen in Karten: beim Drücken grau hinterlegt wie Listenzeilen.
struct RowButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .background(configuration.isPressed ? Theme.fill : .clear)
            .contentShape(Rectangle())
    }
}

extension View {
    /// Hauptaktion über die ganze Breite.
    func primaryActionStyle() -> some View {
        buttonStyle(EstrichButtonStyle(rank: .primary, size: .regular, fullWidth: true)).freeRow()
    }

    /// Nebenaktion neben oder unter einer Hauptaktion.
    func secondaryActionStyle() -> some View {
        buttonStyle(EstrichButtonStyle(rank: .secondary, size: .regular, fullWidth: true)).freeRow()
    }

    /// Kurzform für die übrigen Stufen und Größen.
    func estrichButton(_ rank: ButtonRank, size: ButtonSize = .compact, fullWidth: Bool = false) -> some View {
        buttonStyle(EstrichButtonStyle(rank: rank, size: size, fullWidth: fullWidth))
    }

    /// Bedienelement über Kamerabild oder Foto: ab iOS 26 Liquid Glass, davor eine dunkle, deckende Kapsel.
    @ViewBuilder
    func overlayControlStyle() -> some View {
        #if compiler(>=6.2)
        if #available(iOS 26, *) {
            self.buttonStyle(.glass).controlSize(.regular)
        } else {
            self.buttonStyle(OverlayControlStyle())
        }
        #else
        self.buttonStyle(OverlayControlStyle())
        #endif
    }
}

/// Dunkle Kapsel für Bedienelemente auf Fotos (vor iOS 26).
struct OverlayControlStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.subheadline.weight(.semibold))
            .labelStyle(TightLabelStyle())
            .foregroundStyle(.white)
            .padding(.horizontal, 14)
            .frame(minHeight: Size.minTap)
            .background(.black.opacity(configuration.isPressed ? 0.7 : 0.5), in: Capsule())
            .overlay(Capsule().strokeBorder(.white.opacity(0.2)))
            .contentShape(Capsule())
            .scaleEffect(configuration.isPressed ? 0.96 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.75), value: configuration.isPressed)
    }
}
