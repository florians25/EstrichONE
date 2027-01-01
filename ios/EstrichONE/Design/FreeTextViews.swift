import EstrichCore
import SwiftUI

/// Freitext (Beschreibung, Hinweise und Zugang, Notizen, Hinweise der Disposition) als gut lesbarer Textblock:
/// Überschrift mit Symbol, Zeilenumbrüche bleiben erhalten, Links, Telefonnummern und E-Mail-Adressen sind antippbar,
/// lange Texte zunächst gekürzt mit „Mehr anzeigen“. Text lässt sich markieren und kopieren.
struct FreeTextBlock: View {
    let title: String
    let text: String
    var symbol: String = "text.alignleft"
    /// Zeilen, die gekürzt sichtbar sind.
    var collapsedLines = 6
    var tint: Color = Theme.accent
    /// Ohne Überschrift, wenn sie schon als Abschnittsüberschrift darübersteht (Bemerkungen).
    var showsTitle = true

    @State private var expanded = false

    var body: some View {
        let shown = FreeText.clean(text) ?? ""
        let long = FreeText.isLong(shown, lines: collapsedLines)
        VStack(alignment: .leading, spacing: Space.xs) {
            if showsTitle {
                // Symbol und Überschrift bündig mit dem Text darunter.
                Label {
                    Text(title)
                } icon: {
                    Image(systemName: symbol).foregroundStyle(tint)
                }
                .labelStyle(TightLabelStyle())
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textSecondary)
                .accessibilityAddTraits(.isHeader)
            }
            Text(FreeTextLinks.attributed(FreeText.withoutBullets(shown)))
                .font(Typo.subhead)
                .foregroundStyle(Theme.textPrimary)
                .lineSpacing(2)
                .lineLimit(long && !expanded ? collapsedLines : nil)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
                .textSelection(.enabled)
                .tint(Theme.accent)
            if long {
                Button(expanded ? "Weniger anzeigen" : "Mehr anzeigen") {
                    withAnimation(.snappy) { expanded.toggle() }
                }
                .font(Typo.subheadStrong)
                .buttonStyle(.borderless)
                .foregroundStyle(Theme.accent)
                .frame(minHeight: Size.minTap, alignment: .leading)
                .accessibilityIdentifier("freeTextMore")
            }
        }
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .contain)
    }
}

/// Kurze Hinweise an einem Kontakt der Bauakte (Hinweise und Zugang, Notiz zum Kunden): abgesetzter Block mit
/// Überschrift und Symbol, jede Zeile als eigener Absatz ohne Aufzählungszeichen. Telefonnummern und Links bleiben antippbar.
struct HintPointsBlock: View {
    let title: String
    let text: String
    var symbol: String = "info.circle"
    var tint: Color = Theme.accent

    var body: some View {
        let points = FreeText.points(text)
        if !points.isEmpty {
            VStack(alignment: .leading, spacing: Space.s) {
                Label {
                    Text(title)
                } icon: {
                    Image(systemName: symbol).foregroundStyle(tint)
                }
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textSecondary)
                .accessibilityAddTraits(.isHeader)
                // Fließtext mit Zeilenumbrüchen, ohne Aufzählungspunkte.
                VStack(alignment: .leading, spacing: Space.xs) {
                    ForEach(Array(points.enumerated()), id: \.offset) { _, point in
                        Text(FreeTextLinks.attributed(point))
                            .font(Typo.subhead)
                            .foregroundStyle(Theme.textPrimary)
                            .fixedSize(horizontal: false, vertical: true)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .textSelection(.enabled)
                            .tint(Theme.accent)
                    }
                }
            }
            .padding(Space.m)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier("hintPoints")
        }
    }
}

/// „Hinweise und Zugang“ als Hinweisblock in Warnfarbe, Zeile für Zeile ohne Aufzählungspunkte (Telefon und Tablet, `OnSiteBoard.siteNotePoints`). Punkte
/// mit Bezeichnung zeigen sie fett vorweg, „Nicht erfasst“ zurückhaltend. Mit `filled` eigener Hintergrund; in Listen übernimmt
/// die Zeile den Hintergrund.
struct ConditionPointsBlock: View {
    let points: [OnSiteBoard.ConditionPoint]
    var title: String?
    var filled = true

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            if let title {
                Label {
                    Text(title)
                } icon: {
                    Image(systemName: "exclamationmark.triangle").foregroundStyle(Theme.warning)
                }
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textSecondary)
                .accessibilityAddTraits(.isHeader)
            }
            ForEach(Array(points.enumerated()), id: \.element.id) { index, point in
                if index > 0 { Rectangle().fill(Theme.hintBorder).frame(height: 1) }
                // Jede Zeile als eigener Absatz, ohne Aufzählungspunkt.
                pointText(point)
                    .font(Typo.subhead)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .textSelection(.enabled)
                    .tint(Theme.accent)
                    .accessibilityElement(children: .combine)
                .accessibilityIdentifier("conditionPoint-\(point.id)")
            }
        }
        .padding(filled ? Space.m : 0)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(filled ? Theme.hint : Color.clear, in: RoundedRectangle(cornerRadius: Radius.l, style: .continuous))
        .overlay { if filled { RoundedRectangle(cornerRadius: Radius.l, style: .continuous).strokeBorder(Theme.hintBorder, lineWidth: 1) } }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("siteNotePoints")
    }

    private func pointText(_ point: OnSiteBoard.ConditionPoint) -> Text {
        let value = Text(FreeTextLinks.attributed(point.text)).foregroundStyle(point.missing ? Theme.textTertiary : Theme.textPrimary)
        guard let label = point.label else { return value }
        let name = Text(label + ": ").fontWeight(.semibold).foregroundStyle(Theme.textPrimary)
        return Text("\(name)\(value)")
    }
}

/// Eine Angabe der Bauakte (Wichtigste Angaben, Baustellenbedingungen, Kenndaten): Symbol, kleine Bezeichnung, darunter der
/// Wert. Jede Zeile ist gleich aufgebaut, egal wie lang der Wert ist; alles steht auf einer Linie links. Rechts der Stift
/// (nur mit Recht zum Bearbeiten) bzw. der Pfeil, wenn die Zeile einen Bereich öffnet.
struct FactLine: View {
    enum Mark { case edit, open }

    let label: String
    let value: String
    var symbol: String?
    var note: String?
    /// „Nicht erfasst“, „Keine Angabe“: zurückhaltend.
    var missing = false
    /// „Ja“ mit grünem Haken, „Nein“ mit Kreuz in Warnfarbe.
    var available: Bool?
    /// Zeichen rechts; die Zeile selbst ist der Knopf.
    var mark: Mark?
    /// Stift als eigener Knopf, wenn die Zeile selbst nicht antippbar ist (z. B. Telefonnummern im Text).
    var onEdit: (() -> Void)?
    /// Kennwerte: Bezeichnung links, Wert rechts, ohne Symbol. Passt beides nicht in eine Zeile, steht der Wert darunter.
    var inline = false

    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        HStack(spacing: Space.m) {
            if !inline {
                IconBadge(symbol: symbol ?? "list.bullet", size: 36)
                    .accessibilityHidden(true)
            }
            VStack(alignment: .leading, spacing: 1) {
                if inline, !typeSize.isAccessibilitySize, value.count <= 30 {
                    HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                        Text(label)
                            .font(Typo.subhead)
                            .foregroundStyle(Theme.textSecondary)
                        Spacer(minLength: 0)
                        valueLine
                            .multilineTextAlignment(.trailing)
                            .layoutPriority(1)
                    }
                } else {
                    Text(label)
                        .font(inline ? Typo.subhead : Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                    valueLine
                }
                if let note {
                    Text(FreeTextLinks.attributed(note))
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textPrimary)
                }
            }
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
            .tint(Theme.accent)
            .accessibilityElement(children: .combine)
            if let onEdit {
                Button(action: onEdit) {
                    pencil
                        .frame(width: Size.minTap, height: 36, alignment: .trailing)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.borderless)
                .accessibilityLabel("\(label) bearbeiten")
            } else if mark == .edit {
                pencil.accessibilityHidden(true)
            } else if mark == .open {
                Chevron()
            }
        }
        .padding(.vertical, 3)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var pencil: some View {
        Image(systemName: "pencil")
            .font(Typo.subhead)
            .foregroundStyle(Theme.accent)
    }

    private var valueLine: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
            if let available {
                Image(systemName: available ? "checkmark.circle.fill" : "xmark.circle.fill")
                    .font(Typo.meta)
                    .foregroundStyle(available ? Theme.success : Theme.warning)
                    .accessibilityHidden(true)
            }
            // Kurze Werte betont, längere Texte in normaler Stärke (ruhiger zu lesen).
            Text(FreeTextLinks.attributed(value))
                .font(missing || value.count > 40 ? Typo.subhead : Typo.subheadStrong)
                .foregroundStyle(missing ? Theme.textTertiary : Theme.textPrimary)
        }
    }
}

extension FactLine {
    /// Angabe der Baustellenbedingungen (`OnSiteBoard.conditionPoints`).
    init(point: OnSiteBoard.ConditionPoint, onEdit: (() -> Void)? = nil) {
        self.init(label: point.label ?? "Hinweis", value: point.status ?? point.text, symbol: point.symbol, note: point.note,
                  missing: point.missing, available: point.available, onEdit: onEdit)
    }

    init(item: InfoItem, mark: Mark? = nil) {
        self.init(label: item.label, value: item.value.isEmpty ? "Keine Angabe" : item.value, symbol: item.symbol, missing: item.value.isEmpty, mark: mark, inline: true)
    }
}

/// „Bearbeiten“ mit Stift rechts in der Abschnittsüberschrift, nur mit Recht zum Bearbeiten.
struct SectionEditButton: View {
    /// Vorgelesener Name („Baustellenbedingungen bearbeiten“).
    let label: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            // Schmale Karten: nur der Stift.
            ViewThatFits(in: .horizontal) {
                Label("Bearbeiten", systemImage: "pencil").labelStyle(TightLabelStyle()).lineLimit(1).fixedSize()
                Image(systemName: "pencil")
            }
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.accent)
                .textCase(nil)
                .frame(minWidth: Size.minTap, minHeight: 32, alignment: .trailing)
                .contentShape(Rectangle())
        }
        .accessibilityLabel(label)
    }
}

/// Mehrzeiliger Editor für Freitexte: Überschrift über dem Feld, ausreichend hoch (mindestens vier Zeilen), wächst mit
/// dem Text, Beispiel als Platzhalter. Für Formulare (`Form`/`List`).
struct FreeTextEditor: View {
    let title: String
    var prompt: String = ""
    @Binding var text: String
    var minLines = 4
    var maxLines = 14
    var identifier: String?

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            Text(title)
                .font(Typo.metaStrong)
                .foregroundStyle(Theme.textSecondary)
            TextField(prompt.isEmpty ? title : prompt, text: $text, axis: .vertical)
                .lineLimit(minLines...maxLines)
                .font(Typo.body)
                .accessibilityLabel(title)
                .accessibilityIdentifier(identifier ?? "freeTextEditor")
        }
        .padding(.vertical, Space.xs)
    }
}

/// Erkennt Links, Telefonnummern und E-Mail-Adressen im Freitext und macht sie antippbar.
enum FreeTextLinks {
    static func attributed(_ text: String) -> AttributedString {
        var result = AttributedString(text)
        let types = NSTextCheckingResult.CheckingType.link.rawValue | NSTextCheckingResult.CheckingType.phoneNumber.rawValue
        guard !text.isEmpty, let detector = try? NSDataDetector(types: types) else { return result }
        let range = NSRange(text.startIndex..., in: text)
        for match in detector.matches(in: text, range: range) {
            guard let swiftRange = Range(match.range, in: text),
                  let lower = AttributedString.Index(swiftRange.lowerBound, within: result),
                  let upper = AttributedString.Index(swiftRange.upperBound, within: result) else { continue }
            let url: URL? = switch match.resultType {
            case .phoneNumber: match.phoneNumber.flatMap { ContactLink.phone($0) }
            default: match.url
            }
            guard let url else { continue }
            result[lower..<upper].link = url
        }
        return result
    }
}

/// Fester Hinweis zur Herkunft der Bauakte (aus Anfrage übernommen); mit Schloss, weil er sich nicht ändern lässt.
struct OriginNoteRow: View {
    let text: String

    var body: some View {
        Label {
            Text(text)
                .font(Typo.subhead)
                .foregroundStyle(Theme.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
        } icon: {
            Image(systemName: "lock.fill").foregroundStyle(Theme.accent)
        }
        .labelStyle(TightLabelStyle())
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
        .accessibilityHint("Fester Hinweis, nicht änderbar")
        .accessibilityIdentifier("originNote")
    }
}
