import EstrichCore
import SwiftUI

/// Zusätzliches zur Baustelle eines Einsatzes (lokal bzw. zuletzt geladen): Leistung laut Basisdaten, Hinweise und Zugang,
/// angeheftete Notizen, letzte Nachricht im Chat der Baustelle.
struct TodaySiteExtras: Equatable {
    /// „120 m², Zementestrich CT, 65 mm“
    var facts: String?
    /// „Hinweise und Zugang“ der Bauakte (ein Text; ältere Server: Hinweise und Zugang zusammengeführt).
    var access: String?
    /// Angeheftete Notizen (Schlüssel, Absprachen).
    var pinned: [String] = []
    /// Unterhaltung der Baustelle im Chat (mit letzter Nachricht).
    var chat: ChatConversation?
    /// Baustellenbedingungen für die Kolonne: Zugang zum Gebäude, Wasser und Strom mit Ort, Restsand.
    var conditions: [SiteCondition] = []

    var isEmpty: Bool { facts == nil && access == nil && pinned.isEmpty && chat == nil && conditions.isEmpty }
}

/// Ein Einsatz in „Alle Einsätze heute“ (Planung und Bauleitung): Uhrzeit, Baustelle, Tagesbesetzung, Kolonne und Fahrzeuge
/// als Nebeninfo; ohne Besetzung rot, Hinweise (doppelt eingeteilt, abwesend) orange.
struct StaffingRow: View {
    let row: TodayStaffing.Row
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xs))
                                                  : AnyLayout(HStackLayout(alignment: .firstTextBaseline, spacing: Space.m))
        layout {
            Text(row.timeText)
                .font(.subheadline.monospacedDigit())
                .foregroundStyle(.secondary)
                .frame(minWidth: 56, alignment: .leading)
            VStack(alignment: .leading, spacing: 2) {
                Text(row.title)
                    .fixedSize(horizontal: false, vertical: true)
                Label(row.peopleText, systemImage: row.isUnstaffed ? "person.crop.circle.badge.exclamationmark" : "person.2")
                    .labelStyle(TightLabelStyle())
                    .font(.subheadline)
                    .foregroundStyle(row.isUnstaffed ? Color.red : Color.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                if let side = row.sideText {
                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                        if row.crewName != nil {
                            Circle()
                                .fill(Color(hexString: row.crewColor) ?? Color.accentColor)
                                .frame(width: 8, height: 8)
                                .accessibilityHidden(true)
                        }
                        Text(side)
                            .font(.footnote)
                            .foregroundStyle(.secondary)
                    }
                }
                ForEach(row.warnings, id: \.self) { warning in
                    Label(warning, systemImage: "exclamationmark.triangle.fill")
                        .labelStyle(TightLabelStyle())
                        .font(.footnote)
                        .foregroundStyle(Color.orange)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.vertical, 2)
        .accessibilityElement(children: .combine)
        .accessibilityHint("Öffnet die Bauakte")
    }
}
