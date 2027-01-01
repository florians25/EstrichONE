import EstrichCore
import SwiftUI

/// Zusätzliches zur Baustelle eines Einsatzes (lokal bzw. zuletzt geladen): Baustellenbedingungen für die Kolonne und die
/// Unterhaltung der Baustelle im Chat (neue Nachrichten).
struct TodaySiteExtras: Equatable {
    /// Unterhaltung der Baustelle im Chat (mit letzter Nachricht).
    var chat: ChatConversation?
    /// Baustellenbedingungen für die Kolonne: Zugang zum Gebäude, Wasser und Strom mit Ort, Restsand.
    var conditions: [SiteCondition] = []
}

/// Ein Einsatz in „Alle Einsätze heute“ (Planung und Bauleitung), kompakt wie „Meine Einsätze heute“: links Beginn und Ende,
/// rechts Baustelle, Tagesbesetzung (ohne Besetzung rot) und Kolonne mit Fahrzeugen; Hinweise (doppelt eingeteilt, abwesend)
/// als orange Zeile. Jede Zeile höchstens einzeilig, vollständig im Bedienungshilfen-Text.
struct StaffingRow: View {
    let row: TodayStaffing.Row
    /// iPad: Baustelle, Mitarbeiter und Kolonne als Spalten nebeneinander.
    var wide = false
    @Environment(\.dynamicTypeSize) private var typeSize

    private var large: Bool { typeSize.isAccessibilitySize }

    /// „07:00 bis 13:00“ geteilt in Beginn und Ende; „ganztägig“ bleibt eine Angabe.
    private var times: (start: String, end: String?) {
        let parts = row.timeText.components(separatedBy: " bis ")
        return parts.count == 2 ? (parts[0], parts[1]) : (row.timeText, nil)
    }

    var body: some View {
        Group {
            if wide { table } else { stacked }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(spokenText)
        .accessibilityHint("Öffnet die Bauakte")
    }

    private var table: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(alignment: .firstTextBaseline, spacing: Space.l) {
                Text(row.timeText)
                    .font(.subheadline.weight(.semibold).monospacedDigit())
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
                    .frame(width: 128, alignment: .leading)
                VStack(alignment: .leading, spacing: 2) {
                    Text(row.title).font(.headline)
                    if let address = row.address {
                        Text(address).font(.footnote).foregroundStyle(Theme.textSecondary)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                VStack(alignment: .leading, spacing: 2) {
                    Text(row.peopleText)
                        .font(.subheadline)
                        .foregroundStyle(row.isUnstaffed ? Theme.danger : Theme.textPrimary)
                    if let side = row.sideText {
                        HStack(alignment: .firstTextBaseline, spacing: 6) {
                            if row.crewName != nil {
                                Circle().fill(Color(hexString: row.crewColor) ?? Color.accentColor).frame(width: 8, height: 8)
                            }
                            Text(side).foregroundStyle(Theme.textSecondary)
                        }
                        .font(.footnote)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .lineLimit(1)
            if let warning = row.warnings.first {
                Label(row.warnings.count > 1 ? "\(warning) (+\(row.warnings.count - 1))" : warning, systemImage: "exclamationmark.triangle.fill")
                    .labelStyle(TightLabelStyle())
                    .font(.footnote)
                    .foregroundStyle(Theme.warning)
                    .lineLimit(1)
            }
        }
        .padding(.vertical, Space.xs)
    }

    private var stacked: some View {
        let layout = large ? AnyLayout(VStackLayout(alignment: .leading, spacing: 2))
                           : AnyLayout(HStackLayout(alignment: .firstTextBaseline, spacing: Space.m))
        return layout {
            if large {
                Text(row.timeText)
                    .font(.subheadline.monospacedDigit())
                    .foregroundStyle(Theme.textSecondary)
            } else {
                VStack(alignment: .leading, spacing: 1) {
                    Text(times.start)
                        .font(.subheadline.weight(.semibold).monospacedDigit())
                    if let end = times.end {
                        Text(end).font(.caption.monospacedDigit()).foregroundStyle(Theme.textSecondary)
                    }
                }
                .lineLimit(1)
                .frame(minWidth: 52, alignment: .leading)
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(row.title)
                    .font(.headline)
                    .lineLimit(large ? 3 : 1)
                Label(row.peopleText, systemImage: row.isUnstaffed ? "person.crop.circle.badge.exclamationmark" : "person.2")
                    .labelStyle(TightLabelStyle())
                    .font(.subheadline)
                    .foregroundStyle(row.isUnstaffed ? Theme.danger : Theme.textSecondary)
                    .lineLimit(large ? 2 : 1)
                if let side = row.sideText {
                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                        if row.crewName != nil {
                            Circle()
                                .fill(Color(hexString: row.crewColor) ?? Color.accentColor)
                                .frame(width: 7, height: 7)
                        }
                        Text(side)
                            .foregroundStyle(Theme.textSecondary)
                            .lineLimit(1)
                    }
                    .font(.footnote)
                }
                if let warning = row.warnings.first {
                    Label(row.warnings.count > 1 ? "\(warning) (+\(row.warnings.count - 1))" : warning,
                          systemImage: "exclamationmark.triangle.fill")
                        .labelStyle(TightLabelStyle())
                        .font(.footnote)
                        .foregroundStyle(Theme.warning)
                        .lineLimit(1)
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.vertical, 2)
    }

    private var spokenText: String {
        var parts = [row.timeText, row.title]
        if let number = row.number { parts.append(number) }
        parts.append(row.isUnstaffed ? "Niemand eingeteilt" : "Im Einsatz: \(row.peopleText)")
        if let side = row.sideText { parts.append(side) }
        if let address = row.address { parts.append(address) }
        parts += row.warnings.map { "Hinweis: \($0)" }
        return parts.joined(separator: ". ")
    }
}
