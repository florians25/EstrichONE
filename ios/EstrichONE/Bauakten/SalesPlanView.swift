import EstrichCore
import SwiftUI

/// Rechnungsplan der Bauakte (nur lesend): Stand der Abrechnung, je Beleg eine Zeile mit Bezeichnung links und Betrag
/// rechts, darunter Nummer, Datum und Fälligkeit; Summen in eigenem Abschnitt. Belege lassen sich in Lexware Office öffnen.
struct SalesPlanView: View {
    let plan: SalesPlan

    @Environment(\.openURL) private var openURL

    private var rows: [SalesPlanRow] { SalesPlanPresentation.rows(plan) }

    var body: some View {
        List {
            if let fraction = plan.billedFraction {
                Section {
                    VStack(alignment: .leading, spacing: 8) {
                        LabeledContent("Berechnet", value: "\(Int((fraction * 100).rounded())) %")
                        ProgressView(value: fraction)
                            .accessibilityHidden(true)
                    }
                    .accessibilityElement(children: .combine)
                }
            }
            if rows.isEmpty {
                Section {
                    if plan.text.isEmpty {
                        ContentUnavailableView("Keine Belege", systemImage: "doc.text")
                    } else {
                        Text(plan.text)
                    }
                }
            } else {
                Section("Belege") {
                    ForEach(rows) { row in
                        SalesPlanRowView(row: row)
                            .contextMenu {
                                if let url = row.lexwareURL {
                                    Button("In Lexware Office öffnen", systemImage: "arrow.up.forward.app") { openURL(url) }
                                    ShareLink(item: url)
                                }
                            }
                            .swipeActions(edge: .trailing) {
                                if let url = row.lexwareURL {
                                    Button("Öffnen", systemImage: "arrow.up.forward.app") { openURL(url) }
                                        .tint(.accentColor)
                                }
                            }
                    }
                }
            }
            Section("Summen") {
                ForEach(SalesPlanPresentation.totals(plan)) { total in
                    LabeledContent {
                        Text(total.amount)
                            .monospacedDigit()
                            .foregroundStyle(total.emphasized ? Color.primary : Color.secondary)
                    } label: {
                        Text(total.label)
                    }
                    .fontWeight(total.emphasized ? .semibold : nil)
                }
            }
        }
        .listStyle(.insetGrouped)
        .pageTitle("Rechnungsplan")
        .navigationBarTitleDisplayMode(.inline)
        .accessibilityIdentifier("salesPlanList")
    }
}

/// Beleg im Rechnungsplan: links Bezeichnung mit Nummer, Datum und Fälligkeit, rechts Betrag und Status.
/// Bei sehr großer Schrift untereinander.
private struct SalesPlanRowView: View {
    let row: SalesPlanRow

    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let stacked = typeSize.isAccessibilitySize
        let layout = stacked
            ? AnyLayout(VStackLayout(alignment: .leading, spacing: 4))
            : AnyLayout(HStackLayout(alignment: .firstTextBaseline, spacing: 12))
        layout {
            VStack(alignment: .leading, spacing: 2) {
                Text(row.title)
                Text(row.detail)
                    .font(.subheadline)
                    .foregroundStyle(Theme.textSecondary)
                if !row.due.isEmpty {
                    Text(row.due)
                        .font(.subheadline)
                        .foregroundStyle(row.tone == .danger ? row.tone.color : Color.secondary)
                }
            }
            if !stacked { Spacer(minLength: 8) }
            VStack(alignment: stacked ? .leading : .trailing, spacing: 2) {
                Text(row.amount)
                    .monospacedDigit()
                    .multilineTextAlignment(stacked ? .leading : .trailing)
                Text(row.status)
                    .font(.subheadline)
                    .foregroundStyle(row.tone == .danger ? row.tone.color : Color.secondary)
            }
        }
        .padding(.vertical, 2)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("salesPlanVoucher")
    }
}
