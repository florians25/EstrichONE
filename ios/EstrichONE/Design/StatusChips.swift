import EstrichCore
import SwiftUI

extension BauakteStatus {
    /// Gedämpfte Statusfarbe: grau (Anfrage, geplant), Markenblau (in Ausführung), Bernstein (Trocknung),
    /// Grün (abgeschlossen), Rot (storniert). Immer zusammen mit dem Text.
    var tint: Color {
        switch self {
        case .inquiry: Theme.textTertiary
        case .planned: Theme.textSecondary
        case .inProgress: Theme.accent
        case .drying: Theme.warning
        case .completed: Theme.success
        case .cancelled: Theme.danger
        }
    }

    /// Zart getönte Fläche zur Statusfarbe (Kennzeichnung in Listen und im Kopf der Bauakte).
    var softTint: Color {
        switch self {
        case .inquiry, .planned: Theme.fill
        case .inProgress: Theme.accentSoft
        case .drying: Theme.warningSoft
        case .completed: Theme.successSoft
        case .cancelled: Theme.dangerSoft
        }
    }

    var symbol: String {
        switch self {
        case .inquiry: "questionmark.circle"
        case .planned: "calendar"
        case .inProgress: "hammer"
        case .drying: "hourglass"
        case .completed: "checkmark.circle"
        case .cancelled: "xmark.circle"
        }
    }

    /// Kurz für Listen und Kapseln.
    var shortTitle: String {
        self == .drying ? "Trocknung" : title
    }

    /// Reihenfolge in Listen: was gerade läuft, zuerst.
    var sortRank: Int {
        switch self {
        case .inProgress: 0
        case .drying: 1
        case .planned: 2
        case .inquiry: 3
        case .completed: 4
        case .cancelled: 5
        }
    }
}

extension BauaktePhase {
    /// Farbe der Phase wie im Web (docs/bauakte-phasen.md): Anfrage grau, Angebot violett, Beauftragt blau, Geplant
    /// hellblau, In Ausführung dunkelblau, Trocknung orange, Belegreif türkis, Abgenommen und Abgeschlossen grün,
    /// Abgerechnet hellgrün, Prüfung Bernstein, abgelehnt rot, Pausiert ocker, Storniert hellgrau. Immer zusammen mit Text
    /// und Symbol; Kontrast der Schrift auf der getönten Fläche mindestens 4,5 : 1, hell wie dunkel.
    var tint: Color {
        switch self {
        case .inquiry: Theme.textSecondary
        case .quoted: Color.dynamic(light: 0x6B3FB8, dark: 0xB79CF5)
        case .ordered: Theme.accent
        case .planned: Color.dynamic(light: 0x00739E, dark: 0x5CC2EA)
        case .inProgress: Color.dynamic(light: 0x26419C, dark: 0x9DB2FF)
        case .drying: Color.dynamic(light: 0xA34F00, dark: 0xFFA65C)
        case .readyForCovering: Color.dynamic(light: 0x00756E, dark: 0x4FD1C5)
        case .accepted, .completed: Theme.success
        case .invoiced: Color.dynamic(light: 0x3D7A14, dark: 0x9BD86A)
        case .review: Theme.warning
        case .declined: Theme.danger
        case .paused: Color.dynamic(light: 0x82641A, dark: 0xD9B65A)
        case .cancelled: Theme.textTertiary
        }
    }

    var softTint: Color {
        switch self {
        case .inquiry, .cancelled: Theme.fill
        case .quoted: Color.dynamic(light: 0xF1EBFB, dark: 0x2A2140)
        case .ordered: Theme.accentSoft
        case .planned: Color.dynamic(light: 0xE3F3FA, dark: 0x10262F)
        case .inProgress: Color.dynamic(light: 0xE8ECFA, dark: 0x1B2140)
        case .drying: Color.dynamic(light: 0xFFEEDD, dark: 0x33220F)
        case .readyForCovering: Color.dynamic(light: 0xE0F4F2, dark: 0x0F2A28)
        case .accepted, .completed: Theme.successSoft
        case .invoiced: Color.dynamic(light: 0xEDF6E4, dark: 0x1C2A12)
        case .review: Theme.warningSoft
        case .declined: Theme.dangerSoft
        case .paused: Color.dynamic(light: 0xF6EFDC, dark: 0x2B2512)
        }
    }

    var symbol: String {
        switch self {
        case .inquiry: "questionmark.circle"
        case .quoted: "doc.text"
        case .ordered: "signature"
        case .planned: "calendar"
        case .inProgress: "hammer"
        case .drying: "hourglass"
        case .readyForCovering: "checkmark.seal"
        case .accepted: "hand.thumbsup"
        case .invoiced: "eurosign.circle"
        case .review: "magnifyingglass.circle"
        case .completed: "checkmark.circle"
        case .declined: "hand.thumbsdown"
        case .paused: "pause.circle"
        case .cancelled: "xmark.circle"
        }
    }

    /// Reihenfolge in Listen: was gerade läuft, zuerst.
    var sortRank: Int {
        switch self {
        case .inProgress: 0
        case .drying: 1
        case .readyForCovering: 2
        case .planned: 3
        case .ordered: 4
        case .accepted: 5
        case .invoiced: 6
        case .review: 7
        case .paused: 8
        case .quoted: 9
        case .inquiry: 10
        case .completed: 11
        case .declined: 12
        case .cancelled: 13
        }
    }
}

/// Status als Punkt und Text (ohne Fläche) – für Zeilen.
struct StatusLabel: View {
    let status: BauakteStatus
    /// Ausgewählte Zeile (iPad-Seitenleiste): Text und Punkt weiß auf Akzentfarbe.
    @Environment(\.backgroundProminence) private var prominence

    var body: some View {
        let selected = prominence == .increased
        HStack(spacing: 6) {
            StatusDot(color: selected ? .white : status.tint)
            Text(status.shortTitle)
                .strikethrough(status == .cancelled)
        }
        .font(Typo.metaStrong)
        .foregroundStyle(selected ? Color.white.opacity(0.9) : Theme.textSecondary)
        .lineLimit(1)
        .accessibilityElement(children: .combine)
        .accessibilityLabel("Status: \(status.title)")
    }
}

/// Übertragungszustand eines Datensatzes (15, Abschnitt 4): wartet · übertragen · Problem.
struct SyncStateBadge: View {
    let state: SyncState
    var showsSynced = false

    var body: some View {
        switch state {
        case .pending:
            Image(systemName: "arrow.up.circle")
                .font(.footnote.weight(.semibold))
                .foregroundStyle(Theme.textTertiary)
                .accessibilityLabel("Wird übertragen")
        case .problem:
            Label("Problem bei der Übertragung", systemImage: "exclamationmark.triangle.fill")
                .labelStyle(TightLabelStyle())
                .font(Typo.metaStrong)
                .foregroundStyle(Theme.danger)
        case .synced:
            if showsSynced {
                Image(systemName: "checkmark.icloud")
                    .font(.footnote.weight(.semibold))
                    .foregroundStyle(Theme.success)
                    .accessibilityLabel("Übertragen")
            }
        }
    }
}

/// Status als kleine farbige Kennzeichnung (getönte Kapsel mit Text) für Listen und Köpfe. Farben zentral über
/// `BauakteStatus.tint` und `softTint`, immer zusammen mit dem Text.
struct StatusBadge: View {
    let status: BauakteStatus
    @Environment(\.backgroundProminence) private var prominence

    var body: some View {
        let selected = prominence == .increased
        Text(status.shortTitle)
            .strikethrough(status == .cancelled)
            .font(Typo.labelStrong)
            .foregroundStyle(selected ? Color.white : status.tint)
            .padding(.horizontal, Space.s)
            .padding(.vertical, 3)
            .background(selected ? Color.white.opacity(0.2) : status.softTint, in: Capsule())
            .lineLimit(1)
            .fixedSize()
            .accessibilityLabel("Status: \(status.title)")
    }
}

/// Phase als kleine farbige Kennzeichnung (getönte Kapsel mit Symbol und Text) für Listen und Köpfe.
struct BauaktePhaseBadge: View {
    let phase: BauaktePhase
    @Environment(\.backgroundProminence) private var prominence

    var body: some View {
        let selected = prominence == .increased
        HStack(spacing: 4) {
            Image(systemName: phase.symbol)
                .imageScale(.small)
                .accessibilityHidden(true)
            Text(phase.title)
                .strikethrough(phase == .cancelled)
        }
        .font(Typo.labelStrong)
        .foregroundStyle(selected ? Color.white : phase.tint)
        .padding(.horizontal, Space.s)
        .padding(.vertical, 3)
        .background(selected ? Color.white.opacity(0.2) : phase.softTint, in: Capsule())
        .lineLimit(1)
        .fixedSize()
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Status: \(phase.title)")
        .accessibilityIdentifier("phaseBadge")
    }
}

/// Zeile einer Bauakte, kompakt in drei Zeilen: Bezeichnung mit farbigem Status rechts, Nummer und Ort (optional Kunde),
/// nächster Termin in Akzentfarbe. Überall gleich (Baustellen, Heute, Kunden, Auswahl).
struct BauakteRow: View {
    let bauakte: Bauakte
    var customerName: String?
    /// Nächster Termin: „Heute, 07:00, Kolonne Huber“ bzw. „Morgen, 07:30“.
    var today: String?
    @Environment(\.backgroundProminence) private var prominence
    @Environment(\.dynamicTypeSize) private var typeSize

    /// Ausgewählte Zeile (iPad-Seitenleiste): weiß auf Akzentfarbe statt Grau auf Blau.
    private var selected: Bool { prominence == .increased }
    private var secondary: Color { selected ? Color.white.opacity(0.85) : Theme.textSecondary }

    /// „2026-041, Landshut, Familie Schneider“
    private var meta: String {
        let city = bauakte.city?.trimmingCharacters(in: .whitespaces) ?? ""
        let place = city.isEmpty ? bauakte.addressLine : city
        return [bauakte.number ?? "Neu", place, customerName].compactMap { $0 }.joined(separator: ", ")
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            // Sehr große Schrift: Kennzeichen unter der Bezeichnung, damit sie nicht auf ein Wort zusammengedrückt wird.
            let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xs))
                                                      : AnyLayout(HStackLayout(alignment: .firstTextBaseline, spacing: Space.s))
            layout {
                Text(bauakte.title)
                    .font(Typo.headline)
                    .foregroundStyle(selected ? Color.white : Theme.textPrimary)
                    .lineLimit(typeSize.isAccessibilitySize ? 3 : 2)
                    .multilineTextAlignment(.leading)
                if !typeSize.isAccessibilitySize { Spacer(minLength: Space.xs) }
                HStack(spacing: Space.s) {
                    if bauakte.syncState != .synced {
                        SyncStateBadge(state: bauakte.syncState)
                    }
                    BauaktePhaseBadge(phase: bauakte.phase)
                }
            }
            Text(meta)
                .font(Typo.subhead)
                .monospacedDigit()
                .foregroundStyle(secondary)
                .lineLimit(1)
            if let today {
                Label(today, systemImage: "calendar")
                    .labelStyle(TightLabelStyle())
                    .font(Typo.metaStrong)
                    .foregroundStyle(selected ? Color.white : Theme.accent)
                    .lineLimit(1)
            }
        }
        .padding(.vertical, Space.xxs)
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
    }
}

/// Abschnittsüberschrift in Listen mit Anzahl und optionaler Aktion rechts (z. B. „+ Eintrag“).
struct SectionHeader<Trailing: View>: View {
    let title: String
    let count: Int?
    @ViewBuilder let trailing: () -> Trailing

    init(_ title: String, count: Int? = nil, @ViewBuilder trailing: @escaping () -> Trailing) {
        self.title = title
        self.count = count
        self.trailing = trailing
    }

    var body: some View {
        HStack(alignment: .firstTextBaseline) {
            Text(count.map { "\(title) (\($0))" } ?? title)
            Spacer()
            trailing()
                .textCase(nil)
        }
    }
}

extension SectionHeader where Trailing == EmptyView {
    init(_ title: String, count: Int? = nil) {
        self.init(title, count: count) { EmptyView() }
    }
}

/// Fortschritt eines Assistenten (ältere Aufrufer); Darstellung wie `StepProgress`.
struct WizardProgress: View {
    let steps: [String]
    let current: Int

    var body: some View {
        StepProgress(steps: steps, current: current)
    }
}
