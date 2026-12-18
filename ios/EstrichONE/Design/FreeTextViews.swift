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
        VStack(alignment: .leading, spacing: Space.s) {
            if showsTitle {
                Label {
                    Text(title)
                } icon: {
                    Image(systemName: symbol).foregroundStyle(tint)
                }
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textSecondary)
                .accessibilityAddTraits(.isHeader)
            }
            Text(FreeTextLinks.attributed(shown))
                .font(Typo.body)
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
/// Überschrift und Symbol, jede Zeile als eigener Punkt. Telefonnummern und Links bleiben antippbar.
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
                VStack(alignment: .leading, spacing: Space.xs) {
                    ForEach(Array(points.enumerated()), id: \.offset) { _, point in
                        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                            if points.count > 1 {
                                Circle().fill(Theme.textTertiary).frame(width: 5, height: 5)
                                    .alignmentGuide(.firstTextBaseline) { $0[VerticalAlignment.center] + 4 }
                                    .accessibilityHidden(true)
                            }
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
            }
            .padding(Space.m)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier("hintPoints")
        }
    }
}

/// „Hinweise und Zugang“ als Hinweisblock in Warnfarbe mit Punkten (Telefon und Tablet, `OnSiteBoard.siteNotePoints`). Punkte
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
            ForEach(points) { point in
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    Circle().fill(Theme.warning).frame(width: 6, height: 6)
                        .alignmentGuide(.firstTextBaseline) { $0[VerticalAlignment.center] + 4 }
                        .accessibilityHidden(true)
                    pointText(point)
                        .font(Typo.body)
                        .fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .textSelection(.enabled)
                        .tint(Theme.accent)
                }
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("conditionPoint-\(point.id)")
            }
        }
        .padding(filled ? Space.m : 0)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(filled ? Theme.warningSoft : Color.clear, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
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

/// Eine Zeile der Baustellenbedingungen (Zugang zum Gebäude, Anlieferung, Mischplatz, Wasser, Strom, Restsand;
/// `OnSiteBoard.conditionPoints`) als ruhige Zeile: Bezeichnung klein über dem Wert, damit auch längere Angaben in
/// ganzen Zeilen gut lesbar bleiben; mit `labelWidth` Bezeichnung links und Wert rechts. „Nicht erfasst“ zurückhaltend.
struct SiteConditionRow: View {
    let point: OnSiteBoard.ConditionPoint
    var labelWidth: CGFloat?

    var body: some View {
        let layout = labelWidth == nil ? AnyLayout(VStackLayout(alignment: .leading, spacing: 2))
                                       : AnyLayout(HStackLayout(alignment: .firstTextBaseline, spacing: Space.m))
        layout {
            Text(point.label ?? "Hinweis")
                .font(labelWidth == nil ? Typo.metaStrong : Typo.subhead)
                .foregroundStyle(Theme.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
                .frame(width: labelWidth, alignment: .leading)
            Text(FreeTextLinks.attributed(point.text))
                .font(Typo.body)
                .foregroundStyle(point.missing ? Theme.textTertiary : Theme.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
                .textSelection(.enabled)
                .tint(Theme.accent)
        }
        .frame(maxWidth: .infinity, minHeight: 28, alignment: .leading)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("conditionPoint-\(point.id)")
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
