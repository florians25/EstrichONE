import EstrichCore
import SwiftUI

// MARK: Karten und Abschnitte

extension View {
    /// Hintergrund einer Karte (ohne Innenabstand).
    func card(radius: CGFloat = Radius.xl) -> some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        return background(Theme.surface, in: shape)
            .overlay(shape.strokeBorder(Theme.separator, lineWidth: 1).allowsHitTesting(false))
    }

    /// Breite begrenzen und zentrieren (iPad quer, große Bildschirme).
    func readableWidth(_ width: CGFloat = Size.readableWidth) -> some View {
        frame(maxWidth: width).frame(maxWidth: .infinity)
    }
}

/// Karte mit Innenabstand; Inhalt linksbündig untereinander.
struct Card<Content: View>: View {
    var padding: CGFloat
    var spacing: CGFloat
    let content: Content

    init(padding: CGFloat = Space.l, spacing: CGFloat = Space.m, @ViewBuilder content: () -> Content) {
        self.padding = padding
        self.spacing = spacing
        self.content = content()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: spacing) { content }
            .padding(padding)
            .frame(maxWidth: .infinity, alignment: .leading)
            .card()
    }
}

/// Überschrift eines Abschnitts auf frei gestalteten Seiten, rechts optional eine Aktion („Alle“).
struct SectionHeading<Trailing: View>: View {
    let title: String
    let trailing: Trailing

    init(_ title: String, @ViewBuilder trailing: () -> Trailing) {
        self.title = title
        self.trailing = trailing()
    }

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Text(title)
                .font(Typo.sectionLabel)
                .foregroundStyle(Theme.textSecondary)
                .accessibilityAddTraits(.isHeader)
            Spacer(minLength: Space.s)
            trailing
                .font(Typo.subheadStrong)
                .tint(Theme.accent)
        }
        .padding(.horizontal, Space.xs)
    }
}

extension SectionHeading where Trailing == EmptyView {
    init(_ title: String) {
        self.init(title) { EmptyView() }
    }
}

/// „Alle (3)“ mit Pfeil – rechts neben einer Abschnittsüberschrift.
struct MoreLink: View {
    let title: String
    let action: () -> Void

    init(_ title: String = "Alle", action: @escaping () -> Void) {
        self.title = title
        self.action = action
    }

    var body: some View {
        Button(action: action) {
            HStack(spacing: 3) {
                Text(title)
                Image(systemName: "chevron.right").font(.caption.weight(.bold))
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .foregroundStyle(Theme.accent)
    }
}

/// Pfeil rechts in Zeilen, die eine Seite öffnen.
struct Chevron: View {
    var body: some View {
        Image(systemName: "chevron.right")
            .font(.footnote.weight(.semibold))
            .foregroundStyle(Theme.textTertiary)
            .accessibilityHidden(true)
    }
}

/// Trennlinie in Karten, eingerückt bis zum Text.
struct InsetDivider: View {
    var leading: CGFloat = 0
    @Environment(\.displayScale) private var displayScale

    var body: some View {
        Rectangle()
            .fill(Theme.separator)
            .frame(height: 1 / max(displayScale, 1))
            .padding(.leading, leading)
    }
}

// MARK: Symbole, Avatare, Chips

/// Symbol auf getönter Fläche vor Zeilen und in Karten. Ohne eigene Farben gilt der Ton des Symbols (``Tone/of(symbol:)``).
struct IconBadge: View {
    let symbol: String
    var tint: Color?
    var background: Color?
    /// Fester Farbton; ohne Angabe nach dem Symbol.
    var tone: Tone?
    var size: CGFloat = Size.iconBadge
    @ScaledMetric(relativeTo: .body) private var scale: CGFloat = 1

    var body: some View {
        let side = size * min(scale, 1.6)
        let tone = tone ?? Tone.of(symbol: symbol)
        Image(systemName: symbol)
            .font(.system(size: side * 0.48, weight: .medium))
            .foregroundStyle(tint ?? tone.ink)
            .frame(width: side, height: side)
            .background(background ?? tint?.opacity(0.14) ?? tone.soft, in: RoundedRectangle(cornerRadius: side * 0.28, style: .continuous))
            .accessibilityHidden(true)
    }
}

/// Initialen oder Firmensymbol auf getönter Fläche; derselbe Name hat immer denselben Ton.
struct Avatar: View {
    let name: String
    var isCompany = false
    var size: CGFloat = 40
    /// Feste Farbe (Stand in einer Liste) statt der Farbe zum Namen.
    var color: Tone?

    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: size * 0.28, style: .continuous).fill(tone.soft)
            if isCompany {
                Image(systemName: "building.2.fill").font(.system(size: size * 0.4, weight: .semibold))
            } else {
                Text(LocalUser.initials(of: name)).font(.system(size: size * 0.38, weight: .semibold, design: .rounded))
            }
        }
        .foregroundStyle(tone.ink)
        .frame(width: size, height: size)
        .accessibilityHidden(true)
    }

    private var tone: Tone { color ?? (isCompany ? .blue : Tone.of(name: name)) }
}

/// Ankreuzfeld für Auswahllisten.
struct CheckSquare: View {
    let isOn: Bool

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: 7, style: .continuous)
        shape
            .fill(isOn ? Theme.brand : Theme.surface)
            .overlay(shape.strokeBorder(isOn ? .clear : Theme.fieldBorder, lineWidth: 1.5))
            .overlay {
                if isOn { Image(systemName: "checkmark").font(.system(size: 13, weight: .bold)).foregroundStyle(Theme.onBrand) }
            }
            .frame(width: 26, height: 26)
            .accessibilityHidden(true)
    }
}

/// Farbe einer Kolonne: kleines abgerundetes Quadrat.
struct CrewMark: View {
    let color: Color

    var body: some View {
        RoundedRectangle(cornerRadius: 3, style: .continuous).fill(color).frame(width: 11, height: 11).accessibilityHidden(true)
    }
}

/// Knopf „Weitere Aktionen“ auf einer Karte.
struct CardMenuLabel: View {
    var body: some View {
        Image.moreVertical
            .foregroundStyle(Theme.accent)
            .frame(width: Size.minTap, height: Size.minTap)
            .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
            .contentShape(Rectangle())
    }
}

/// Kleiner Statuspunkt.
struct StatusDot: View {
    let color: Color
    var size: CGFloat = 8

    var body: some View {
        Circle().fill(color).frame(width: size, height: size).accessibilityHidden(true)
    }
}

/// Kurze Kennzeichnung als Kapsel: neutral, in Markenblau oder als Status.
struct Chip: View {
    enum Tone {
        case neutral, accent, success, warning, danger
    }

    let text: String
    /// Nur für Vorlesen und Farbwahl der Aufrufer; Kennzeichen zeigen kein Symbol.
    var symbol: String?
    var dot: Color?
    var tone: Tone = .neutral

    var body: some View {
        Text(text)
            .lineLimit(2)
            .fixedSize(horizontal: false, vertical: true)
            .font(Typo.labelStrong)
            .foregroundStyle(foreground)
            .padding(.horizontal, 9)
            .padding(.vertical, 4)
            .background(background, in: RoundedRectangle(cornerRadius: Radius.chip, style: .continuous))
    }

    private var foreground: Color {
        switch tone {
        case .neutral: Theme.textSecondary
        case .accent: Theme.accent
        case .success: Theme.success
        case .warning: Theme.warning
        case .danger: Theme.danger
        }
    }

    private var background: Color {
        switch tone {
        case .neutral: Theme.fill
        case .accent: Theme.accentSoft
        case .success: Theme.successSoft
        case .warning: Theme.warningSoft
        case .danger: Theme.dangerSoft
        }
    }
}

/// Angaben im Raster: je zwei kurze nebeneinander (Bezeichnung klein, darunter der Wert), lange über die ganze Breite.
struct FactGrid: View {
    struct Item: Identifiable {
        let id: Int
        let label: String
        let value: String
    }

    let items: [Item]
    @Environment(\.dynamicTypeSize) private var typeSize

    init(_ items: [(label: String, value: String)]) {
        self.items = items.enumerated().map { Item(id: $0.offset, label: $0.element.label, value: $0.element.value) }
    }

    private var rows: [[Item]] {
        var rows: [[Item]] = []
        var waiting: Item?
        for item in items {
            if typeSize.isAccessibilitySize || item.value.count > 22 || item.label.count > 24 {
                if let open = waiting { rows.append([open]) }
                waiting = nil
                rows.append([item])
            } else if let open = waiting {
                rows.append([open, item])
                waiting = nil
            } else {
                waiting = item
            }
        }
        if let waiting { rows.append([waiting]) }
        return rows
    }

    var body: some View {
        let rows = rows
        VStack(spacing: 0) {
            ForEach(rows.indices, id: \.self) { index in
                if index > 0 { Theme.separator.frame(height: 1) }
                HStack(spacing: 0) {
                    ForEach(rows[index]) { item in
                        if item.id != rows[index].first?.id { Theme.separator.frame(width: 1) }
                        VStack(alignment: .leading, spacing: 1) {
                            Text(item.label).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                            Text(FreeTextLinks.attributed(item.value)).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                        }
                        .padding(.horizontal, 15)
                        .padding(.vertical, 9)
                        .frame(maxWidth: .infinity, minHeight: 55, maxHeight: .infinity, alignment: .leading)
                        .accessibilityElement(children: .combine)
                    }
                }
                .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}

/// Kennzahlen nebeneinander in einer Karte (Stunden, Betrag, Fläche): Zahl groß, darunter die Bezeichnung.
struct MetricBar: View {
    let items: [(value: String, label: String)]

    var body: some View {
        HStack(spacing: 0) {
            ForEach(items.indices, id: \.self) { index in
                if index > 0 { Theme.separator.frame(width: 1) }
                VStack(spacing: 2) {
                    Text(items[index].value)
                        .font(.headline.weight(.bold).monospacedDigit())
                        .foregroundStyle(Theme.textPrimary)
                        .lineLimit(1)
                        .minimumScaleFactor(0.6)
                    Text(items[index].label)
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .lineLimit(1)
                        .minimumScaleFactor(0.7)
                }
                .padding(.horizontal, Space.xs)
                .padding(.vertical, 11)
                .frame(maxWidth: .infinity)
                .accessibilityElement(children: .combine)
            }
        }
        .fixedSize(horizontal: false, vertical: true)
    }
}

// MARK: Zeilen und Werte

/// Zeile mit Symbol, Titel, Untertitel und rechtem Zubehör (Wert, Pfeil, Knopf). Mindesthöhe 56 pt.
struct DetailRow<Trailing: View>: View {
    let symbol: String?
    let title: String
    var subtitle: String?
    var tint: Color = Theme.accent
    var titleColor: Color = Theme.textPrimary
    let trailing: Trailing

    init(_ title: String, subtitle: String? = nil, symbol: String? = nil, tint: Color = Theme.accent,
         titleColor: Color = Theme.textPrimary, @ViewBuilder trailing: () -> Trailing) {
        self.title = title
        self.subtitle = subtitle
        self.symbol = symbol
        self.tint = tint
        self.titleColor = titleColor
        self.trailing = trailing()
    }

    var body: some View {
        HStack(spacing: Space.m) {
            if let symbol {
                IconBadge(symbol: symbol, tint: tint, background: tint.opacity(0.12))
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(Typo.body)
                    .foregroundStyle(titleColor)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)
                if let subtitle {
                    Text(subtitle)
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                        .multilineTextAlignment(.leading)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            trailing
        }
        .frame(minHeight: Size.row - Space.m, alignment: .leading)
        .contentShape(Rectangle())
    }
}

extension DetailRow where Trailing == EmptyView {
    init(_ title: String, subtitle: String? = nil, symbol: String? = nil, tint: Color = Theme.accent, titleColor: Color = Theme.textPrimary) {
        self.init(title, subtitle: subtitle, symbol: symbol, tint: tint, titleColor: titleColor) { EmptyView() }
    }
}

/// Eine Angabe in Detailansichten (Bauakte, Basisdaten, Baustellenbedingungen, Kundenkarte, Lexware Office): Symbol links,
/// Bezeichnung klein und sekundär oben, Wert darunter in Primärschrift. Der Wert steht immer linksbündig unter der Bezeichnung
/// und bricht vollständig um, ob kurz oder lang; so sehen alle Zeilen gleich aus und haben dieselben Abstände.
/// VoiceOver liest „Bezeichnung: Wert“, langes Drücken bietet „Kopieren“. Rechts optional ein Zubehör (Stift, Route, Stern).
struct ValueRow<Accessory: View>: View {
    let label: String
    let value: String
    var symbol: String?
    /// Eigene Farbe des Symbols; sonst gilt sein Ton.
    var tint: Color?
    var valueColor: Color = Theme.textPrimary
    /// Zusatz unter dem Wert (z. B. „weicht von EstrichONE ab“).
    var note: String?
    var copyable = true
    let accessory: Accessory

    init(_ label: String, value: String, symbol: String? = nil, tint: Color? = nil, valueColor: Color = Theme.textPrimary,
         note: String? = nil, copyable: Bool = true, @ViewBuilder accessory: () -> Accessory) {
        self.label = label
        self.value = value
        self.symbol = symbol
        self.tint = tint
        self.valueColor = valueColor
        self.note = note
        self.copyable = copyable
        self.accessory = accessory()
    }

    var body: some View {
        HStack(spacing: Space.s) {
            HStack(spacing: Space.m) {
                if let symbol {
                    IconBadge(symbol: symbol, tint: tint, size: 36)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text(label)
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                    Text(value)
                        .font(Typo.bodyStrong)
                        .foregroundStyle(valueColor)
                    if let note {
                        Text(note)
                            .font(Typo.meta)
                            .foregroundStyle(Theme.textSecondary)
                    }
                }
                .multilineTextAlignment(.leading)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(Text([label + ": " + value, note].compactMap { $0 }.joined(separator: ", ")))
            .contextMenu {
                if copyable {
                    Button("Kopieren", systemImage: "doc.on.doc") { UIPasteboard.general.string = value }
                }
            }
            accessory
        }
        .padding(.vertical, Space.xxs)
        .frame(minHeight: Size.minTap, alignment: .leading)
        .contentShape(Rectangle())
    }
}

extension ValueRow where Accessory == EmptyView {
    init(_ label: String, value: String, symbol: String? = nil, tint: Color? = nil, valueColor: Color = Theme.textPrimary,
         note: String? = nil, copyable: Bool = true) {
        self.init(label, value: value, symbol: symbol, tint: tint, valueColor: valueColor, note: note, copyable: copyable) { EmptyView() }
    }
}

/// Beschriftung über Wert – für Kenndaten in Spalten.
struct InfoItem: Identifiable, Equatable {
    let label: String
    let value: String
    var symbol: String?
    var id: String { label }
}

struct InfoGrid: View {
    let items: [InfoItem]
    var columns = 2

    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: Space.l, alignment: .topLeading), count: max(1, columns)),
                  alignment: .leading, spacing: Space.l) {
            ForEach(items) { item in
                VStack(alignment: .leading, spacing: 3) {
                    Text(item.label)
                        .font(Typo.label)
                        .foregroundStyle(Theme.textSecondary)
                        .lineLimit(1)
                    Text(item.value)
                        .font(.callout.weight(.semibold))
                        .foregroundStyle(Theme.textPrimary)
                        .multilineTextAlignment(.leading)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .accessibilityElement(children: .combine)
            }
        }
    }
}

/// Kennzahl als Kachel: Symbol, große Zahl, Beschriftung. Antippbar über einen umgebenden Button.
struct MetricTile: View {
    let value: String
    let label: String
    let symbol: String
    var tint: Color = Theme.accent

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            Image(systemName: symbol)
                .font(.subheadline.weight(SymbolWeight.control))
                .foregroundStyle(tint)
                .accessibilityHidden(true)
            Text(value)
                .font(Typo.metric)
                .foregroundStyle(Theme.textPrimary)
                .lineLimit(1)
                .minimumScaleFactor(0.6)
            Text(label)
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
                .lineLimit(2, reservesSpace: true)
                .multilineTextAlignment(.leading)
        }
        .padding(Space.m + 2)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .card(radius: Radius.xl)
        .contentShape(RoundedRectangle(cornerRadius: Radius.xl, style: .continuous))
        .accessibilityElement(children: .combine)
    }
}

// MARK: Hinweise und Leerzustände

extension View {
    /// Frei stehende Fläche (Hinweis, Kachel, Suchfeld) als Zeile einer gruppierten Liste. Die Liste schneidet die Ecken ihrer
    /// Abschnitte rund zu; mit `Radius.xl` und diesem Abstand liegt die eigene Rundung vollständig innerhalb.
    func freeCardRow(bottom: CGFloat = 0) -> some View {
        freeRow().rowInsets(EdgeInsets(top: 0, leading: 0, bottom: bottom, trailing: 0))
    }

    /// Einzelne Zeile als eigene Karte, wenn darüber oder darunter frei stehende Flächen liegen: Die Liste rundet nur die erste
    /// und letzte Zeile eines Abschnitts, dazwischen blieben die Ecken sonst eckig.
    func singleCardRow(_ color: Color = Theme.surface) -> some View {
        rowFill(color)
    }
}


/// Hinweis mit Symbol, Titel und Text; Ton bestimmt die (gedämpfte) Farbe.
struct Callout: View {
    enum Tone {
        case info, warning, danger, success, neutral

        var symbol: String {
            switch self {
            case .info: "info.circle.fill"
            case .warning: "exclamationmark.triangle.fill"
            case .danger: "exclamationmark.octagon.fill"
            case .success: "checkmark.circle.fill"
            case .neutral: "text.bubble.fill"
            }
        }

        var foreground: Color {
            switch self {
            case .info: Theme.accent
            case .warning: Theme.warning
            case .danger: Theme.danger
            case .success: Theme.success
            case .neutral: Theme.textSecondary
            }
        }

        var background: Color {
            switch self {
            case .info: Theme.accentSoft
            case .warning: Theme.warningSoft
            case .danger: Theme.dangerSoft
            case .success: Theme.successSoft
            case .neutral: Theme.fill
            }
        }
    }

    let tone: Tone
    var title: String?
    let message: String
    var symbol: String?
    var actionTitle: String?
    var action: (() -> Void)?

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            Image(systemName: symbol ?? tone.symbol)
                .font(.body.weight(SymbolWeight.control))
                .foregroundStyle(tone.foreground)
                .frame(width: 22)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 3) {
                if let title {
                    Text(title).font(Typo.subheadStrong).foregroundStyle(tone == .neutral ? Theme.textPrimary : tone.foreground)
                }
                Text(message)
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                if let actionTitle, let action {
                    Button(actionTitle, action: action)
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.accent)
                        .frame(minHeight: Size.minTap)
                        .contentShape(Rectangle())
                }
            }
            Spacer(minLength: 0)
        }
        .padding(Space.m + 2)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(tone.background, in: RoundedRectangle(cornerRadius: Radius.xl, style: .continuous))
        .accessibilityElement(children: .combine)
    }
}

/// Meldet, ob eine Seite über ihren Kopf hinaus gescrollt ist – dann zeigt die Navigationsleiste den Titel
/// (wie Kontakte). Unter iOS 17 steht der Titel immer in der Leiste.
struct ScrolledPastHeader: ViewModifier {
    @Binding var isScrolled: Bool
    var threshold: CGFloat = 72

    func body(content: Content) -> some View {
        if #available(iOS 18.0, *) {
            content.onScrollGeometryChange(for: Bool.self) { geometry in
                geometry.contentOffset.y + geometry.contentInsets.top > threshold
            } action: { _, scrolled in
                isScrolled = scrolled
            }
        } else {
            content.onAppear { isScrolled = true }
        }
    }
}

extension View {
    func scrolledPastHeader(_ isScrolled: Binding<Bool>, threshold: CGFloat = 72) -> some View {
        modifier(ScrolledPastHeader(isScrolled: isScrolled, threshold: threshold))
    }
}

/// Auswählbares Feld (Textbaustein, Wetter, Geschoss): mindestens 44 pt hoch, gewählt in Akzentfarbe.
struct SelectableChipLabel: View {
    let title: String
    var symbol: String?
    let isSelected: Bool

    var body: some View {
        HStack(spacing: 6) {
            if let symbol {
                Image(systemName: symbol).imageScale(.small).accessibilityHidden(true)
            }
            Text(title).lineLimit(1)
        }
        .font(Typo.subheadStrong)
        .padding(.horizontal, Space.m + 2)
        .frame(minHeight: Size.minTap)
        .background(isSelected ? Theme.accentFill : Theme.surface, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: Radius.m, style: .continuous).strokeBorder(isSelected ? .clear : Theme.fieldBorder, lineWidth: 1))
        .foregroundStyle(isSelected ? Theme.onAccent : Theme.textPrimary)
        .contentShape(Rectangle())
    }
}

/// Knapper Hinweis in einer Zeile (z. B. Demomodus): Symbol, Text, optional eine Aktion rechts – nimmt kaum Platz weg.
struct NoticeLine: View {
    let tone: Callout.Tone
    let text: String
    var symbol: String?
    var actionTitle: String?
    var action: (() -> Void)?
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        // Sehr große Schrift: Aktion unter den Text statt daneben.
        let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xs))
                                                  : AnyLayout(HStackLayout(spacing: Space.s))
        layout {
            HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                Image(systemName: symbol ?? tone.symbol)
                    .font(.subheadline.weight(SymbolWeight.control))
                    .foregroundStyle(tone.foreground)
                    .accessibilityHidden(true)
                Text(text)
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textPrimary)
                    // Immer vollständig (mehrzeilig), nie mit „…“ gekürzt.
                    .fixedSize(horizontal: false, vertical: true)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            if let actionTitle, let action {
                Button(actionTitle, action: action)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.accent)
                    .fixedSize()
                    .frame(minHeight: Size.minTap)
                    .contentShape(Rectangle())
            }
        }
        .padding(.leading, Space.m)
        .padding(.trailing, actionTitle == nil ? Space.m : Space.s)
        .padding(.vertical, actionTitle == nil || typeSize.isAccessibilitySize ? Space.s + 2 : Space.xxs)
        .frame(minHeight: Size.minTap)
        .background(tone.background, in: RoundedRectangle(cornerRadius: Radius.xl, style: .continuous))
        .accessibilityElement(children: .combine)
    }
}

/// Leerzustand in einer Karte oder Liste: Symbol, Titel, kurzer Text, optional eine Aktion.
struct EmptyStateView: View {
    let symbol: String
    let title: String
    var message: String?
    var actionTitle: String?
    var actionSymbol = "plus"
    var action: (() -> Void)?

    var body: some View {
        VStack(spacing: Space.m) {
            IconBadge(symbol: symbol, size: 48)
            VStack(spacing: Space.xs) {
                Text(title)
                    .font(Typo.headline)
                    .foregroundStyle(Theme.textPrimary)
                    .multilineTextAlignment(.center)
                if let message {
                    Text(message)
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                        .multilineTextAlignment(.center)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            if let actionTitle, let action {
                Button(action: action) { Label(actionTitle, systemImage: actionSymbol) }
                    .estrichButton(.secondary)
                    .padding(.top, Space.xs)
            }
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, Space.xl)
        .padding(.horizontal, Space.l)
    }
}

// MARK: Fluss-Layout

/// Einfacher Fließumbruch (Chips, Kenndaten im Kopf).
struct ChipFlow<Content: View>: View {
    var spacing: CGFloat = 6
    @ViewBuilder let content: () -> Content

    var body: some View {
        FlowLayout(spacing: spacing) { content() }
    }
}

struct FlowLayout: Layout {
    var spacing: CGFloat

    /// Eigene Breite, höchstens die verfügbare (sehr große Schrift: lieber umbrechen als überstehen).
    private static func size(of subview: LayoutSubview, maxWidth: CGFloat) -> CGSize {
        let ideal = subview.sizeThatFits(.unspecified)
        guard ideal.width > maxWidth, maxWidth > 0 else { return ideal }
        return subview.sizeThatFits(ProposedViewSize(width: maxWidth, height: nil))
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width ?? 320
        var x: CGFloat = 0
        var y: CGFloat = 0
        var rowHeight: CGFloat = 0
        for subview in subviews {
            let size = Self.size(of: subview, maxWidth: width)
            if x > 0, x + size.width > width {
                x = 0
                y += rowHeight + spacing
                rowHeight = 0
            }
            x += size.width + spacing
            rowHeight = max(rowHeight, size.height)
        }
        return CGSize(width: width, height: y + rowHeight)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var x = bounds.minX
        var y = bounds.minY
        var rowHeight: CGFloat = 0
        for subview in subviews {
            let size = Self.size(of: subview, maxWidth: bounds.width)
            if x > bounds.minX, x + size.width > bounds.maxX {
                x = bounds.minX
                y += rowHeight + spacing
                rowHeight = 0
            }
            subview.place(at: CGPoint(x: x, y: y), proposal: ProposedViewSize(size))
            x += size.width + spacing
            rowHeight = max(rowHeight, size.height)
        }
    }
}
