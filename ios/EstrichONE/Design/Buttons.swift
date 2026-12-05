import SwiftUI

/// Rangstufe einer Schaltfläche. Je Bildschirmbereich höchstens eine `primary`.
enum ButtonRank {
    /// Gefüllt in Markenblau, weiße Schrift – die eine Hauptaktion.
    case primary
    /// Früher eigene Akzentfarbe; heute gleich `primary` (eine Akzentfarbe).
    case accent
    /// Zart getönt, Schrift in Markenblau – Nebenaktionen.
    case secondary
    /// Nur Schrift; beim Drücken eine getönte Fläche.
    case tertiary
    /// Löschen, Verwerfen, Stornieren.
    case destructive
}

enum ButtonSize {
    /// Standardgröße wie `.controlSize(.regular)` großer Formularschaltflächen: 40 pt sichtbar, Tippfläche 44 pt.
    case regular
    /// Kompakt wie Systemschaltflächen in Zeilen und Leisten: 34 pt sichtbar, Tippfläche 44 pt.
    case compact

    /// Sichtbare Höhe der Kapsel.
    var visibleHeight: CGFloat {
        switch self {
        case .regular: Size.button
        case .compact: Size.buttonCompact
        }
    }
}

/// Schaltflächen von EstrichONE: Kapselform wie `.borderedProminent` bzw. `.bordered` des Systems, klare Rangfolge, normale
/// Schriftgröße, deutlicher Druckzustand mit leichter Haptik. Sichtbar 40 bzw. 34 pt hoch; die Tippfläche reicht über die Kapsel
/// hinaus bis mindestens 44 pt. Dynamic Type: Die Höhe ist eine Mindesthöhe; Beschriftungen dürfen in zwei Zeilen umbrechen.
struct EstrichButtonStyle: ButtonStyle {
    var rank: ButtonRank = .primary
    var size: ButtonSize = .regular
    var fullWidth = false

    func makeBody(configuration: Configuration) -> some View {
        EstrichButtonBody(configuration: configuration, rank: rank, size: size, fullWidth: fullWidth)
    }
}

private struct EstrichButtonBody: View {
    let configuration: ButtonStyleConfiguration
    let rank: ButtonRank
    let size: ButtonSize
    let fullWidth: Bool

    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        let pressed = configuration.isPressed
        let height = size.visibleHeight
        configuration.label
            .font(size == .regular ? .body.weight(rank == .tertiary ? .regular : .semibold) : .subheadline.weight(.semibold))
            .labelStyle(TightLabelStyle())
            .multilineTextAlignment(.center)
            .lineLimit(2)
            .foregroundStyle(foreground)
            .tint(foreground)
            .padding(.horizontal, size == .regular ? 16 : 12)
            .padding(.vertical, 4)
            .frame(maxWidth: fullWidth ? .infinity : nil, minHeight: height)
            .background { Capsule().fill(fill(pressed: pressed)) }
            // Unsichtbarer Rand: Tippfläche mindestens 44 pt, auch wenn die Kapsel kleiner ist.
            .padding(.vertical, max(0, (Size.minTap - height) / 2))
            .contentShape(Rectangle())
            .hoverEffect(.highlight)
            .scaleEffect(pressed ? 0.97 : 1)
            .opacity(isEnabled ? 1 : 0.4)
            .animation(.spring(response: 0.25, dampingFraction: 0.75), value: pressed)
            .sensoryFeedback(.impact(weight: .light, intensity: 0.6), trigger: pressed) { _, isPressed in
                isPressed && rank != .tertiary
            }
    }

    private var foreground: Color {
        switch rank {
        case .primary, .accent: Theme.onAccent
        case .secondary, .tertiary: Theme.accent
        case .destructive: Theme.danger
        }
    }

    private func fill(pressed: Bool) -> Color {
        switch rank {
        case .primary, .accent: pressed ? Theme.accentPressed : Theme.accentFill
        case .secondary: pressed ? Theme.fillStrong : Theme.accentSoft
        case .tertiary: pressed ? Theme.fill : .clear
        case .destructive: pressed ? Theme.fillStrong : Theme.dangerSoft
        }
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
/// fünf gleichrangigen Aktionen (Route, Anrufen, Chat); 48 pt hoch, ruhig getönt. `primary` tönt nur in der Akzentfarbe statt
/// gefüllt, damit die Leiste nicht wuchtig wirkt.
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
            .labelStyle(VerticalLabelStyle(iconTint: Theme.accent))
            .foregroundStyle(prominent ? Theme.accent : Theme.textPrimary)
            .frame(maxWidth: .infinity, minHeight: Size.tile)
            .background {
                shape.fill(prominent ? (pressed ? Theme.fillStrong : Theme.accentSoft) : (pressed ? Theme.fillStrong : Theme.fill))
            }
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
                .font(.callout.weight(SymbolWeight.content))
                .foregroundStyle(iconTint)
                .frame(height: 20)
                .accessibilityHidden(true)
            configuration.title
                .font(.caption.weight(.medium))
                .lineLimit(1)
                .minimumScaleFactor(0.8)
        }
        .padding(.horizontal, 4)
        .padding(.vertical, 4)
    }
}

/// Runde Symbolschaltfläche (44 pt), z. B. Anrufen oder Route in einer Zeile.
struct IconButtonStyle: ButtonStyle {
    var rank: ButtonRank = .secondary

    func makeBody(configuration: Configuration) -> some View {
        let pressed = configuration.isPressed
        let prominent = rank == .primary || rank == .accent
        configuration.label
            .labelStyle(.iconOnly)
            .font(.body.weight(SymbolWeight.control))
            .foregroundStyle(prominent ? Theme.onAccent : (rank == .destructive ? Theme.danger : Theme.accent))
            .frame(width: Size.minTap, height: Size.minTap)
            .background {
                Circle().fill(prominent ? (pressed ? Theme.accentPressed : Theme.accentFill) : (pressed ? Theme.fillStrong : Theme.accentSoft))
            }
            .contentShape(Circle())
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

/// Große Auswahl (z. B. „In Ordnung / Mangel / Entfällt“, Ergebnis der Abnahme): gut mit Handschuhen, die gewählte
/// Option deutlich getönt und umrandet – Farbe, Symbol und Text gemeinsam.
struct ChoiceButton: View {
    let title: String
    let symbol: String
    let isSelected: Bool
    var tone: Chip.Tone = .accent
    let action: () -> Void

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        Button(action: action) {
            VStack(spacing: 4) {
                Image(systemName: symbol)
                    .font(.body.weight(SymbolWeight.control))
                    .accessibilityHidden(true)
                Text(title)
                    .font(Typo.metaStrong)
                    .lineLimit(1)
                    .minimumScaleFactor(0.75)
            }
            .padding(.horizontal, 4)
            .frame(maxWidth: .infinity, minHeight: 48)
            .foregroundStyle(isSelected ? foreground : Theme.textSecondary)
            .background(isSelected ? background : Theme.fill, in: shape)
            .overlay(shape.strokeBorder(isSelected ? foreground.opacity(0.55) : .clear, lineWidth: 1.5))
            .contentShape(shape)
        }
        .buttonStyle(TileButtonStyle())
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .sensoryFeedback(.selection, trigger: isSelected)
    }

    private var foreground: Color {
        switch tone {
        case .neutral: Theme.textPrimary
        case .accent: Theme.accent
        case .success: Theme.success
        case .warning: Theme.warning
        case .danger: Theme.danger
        }
    }

    private var background: Color {
        switch tone {
        case .neutral: Theme.fillStrong
        case .accent: Theme.accentSoft
        case .success: Theme.successSoft
        case .warning: Theme.warningSoft
        case .danger: Theme.dangerSoft
        }
    }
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
        buttonStyle(EstrichButtonStyle(rank: .primary, size: .regular, fullWidth: true))
    }

    /// Nebenaktion neben oder unter einer Hauptaktion.
    func secondaryActionStyle() -> some View {
        buttonStyle(EstrichButtonStyle(rank: .secondary, size: .regular, fullWidth: true))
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
