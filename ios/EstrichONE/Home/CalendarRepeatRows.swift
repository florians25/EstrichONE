import EstrichCore
import SwiftUI

/// Wiederholung direkt bei der Zeit wie im Web: Auswahl „Wiederholen“ (Nie, Täglich, Werktags, Wöchentlich am …, Monatlich
/// am …, Jährlich, Benutzerdefiniert). „Benutzerdefiniert“ klappt darunter auf: alle n Tage, Wochen, Monate oder Jahre,
/// Wochentage, Ende (nie, am Datum, nach n Terminen) und eine Zusammenfassung als Satz. Texte und Regeln aus
/// `CalendarRepeat` (EstrichCore, unit-getestet). Schreibt die Regel in `draft.recurrence`.
struct CalendarRepeatRows: View {
    /// Kennung der Zusammenfassung (zum Hinblättern).
    static let summaryId = "calendarRepeatSummary"
    @Binding var draft: CalendarEventDraft
    @State private var choice: CalendarRepeatChoice

    init(draft: Binding<CalendarEventDraft>) {
        _draft = draft
        let value = draft.wrappedValue
        _choice = State(initialValue: CalendarRepeatChoice(rule: value.recurrence, start: value.start, calendar: value.calendar))
    }

    private var calendar: Calendar { draft.calendar }

    var body: some View {
        Picker(selection: $choice.preset) {
            ForEach(CalendarRepeat.options(start: draft.start, calendar: calendar), id: \.preset) { option in
                Text(option.text).tag(option.preset)
            }
        } label: {
            Label("Wiederholen", systemImage: "repeat")
        }
        .accessibilityIdentifier("calendarRepeatPicker")
        .onChange(of: choice) { _, value in
            draft.recurrence = value.rule(start: draft.start, calendar: calendar)
        }
        .onChange(of: draft.start) { _, start in
            // Ein einzelner Wochentag folgt dem Beginn; Vorlagen rechnen ohnehin vom Beginn aus.
            choice.custom.follow(start: start, calendar: calendar)
            draft.recurrence = choice.rule(start: start, calendar: calendar)
        }
        if choice.preset == .custom {
            LabeledContent("Wiederholen alle") {
                HStack(spacing: Space.s) {
                    Text("\(choice.custom.interval)").monospacedDigit().foregroundStyle(Theme.textPrimary)
                    Stepper("Abstand", value: $choice.custom.interval, in: 1 ... 99).labelsHidden()
                }
            }
            .accessibilityIdentifier("calendarRepeatInterval")
            Picker("Einheit", selection: $choice.custom.frequency) {
                ForEach(CalendarRepeatCustom.frequencies, id: \.self) { frequency in
                    Text(CalendarRepeatCustom.unit(frequency, interval: choice.custom.interval)).tag(frequency)
                }
            }
            .accessibilityIdentifier("calendarRepeatUnit")
            if choice.custom.frequency == "weekly" {
                VStack(alignment: .leading, spacing: Space.s) {
                    Text("An Wochentagen").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    HStack(spacing: Space.xs) {
                        ForEach(CalendarRepeat.weekdays, id: \.self) { weekday in
                            let chosen = choice.custom.weekdays.contains(weekday)
                            Button { choice.custom.toggle(weekday) } label: {
                                Text(CalendarRepeat.shortName(weekday))
                                    .font(Typo.bodyStrong)
                                    .foregroundStyle(chosen ? Theme.onAccent : Theme.textPrimary)
                                    .frame(maxWidth: .infinity, minHeight: 36)
                                    .background { Circle().fill(chosen ? Theme.accentFill : Color.clear) }
                                    .overlay { if !chosen { Circle().strokeBorder(Theme.separator) } }
                                    .contentShape(Circle())
                            }
                            .buttonStyle(.plain)
                            .accessibilityLabel(CalendarRepeat.name(weekday))
                            .accessibilityAddTraits(chosen ? .isSelected : [])
                        }
                    }
                }
                .padding(.vertical, Space.xs)
            }
            LabeledContent("Endet") {
                Picker("Endet", selection: $choice.custom.end) {
                    ForEach(CalendarRepeatCustom.End.allCases, id: \.self) { Text($0.title).tag($0) }
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .fixedSize()
            }
            .accessibilityIdentifier("calendarRepeatEnd")
            if choice.custom.end == .until {
                DatePicker("Letzter Tag", selection: $choice.custom.until, in: calendar.startOfDay(for: draft.start)..., displayedComponents: .date)
            } else if choice.custom.end == .count {
                LabeledContent("Anzahl") {
                    HStack(spacing: Space.s) {
                        Text("\(choice.custom.count) Terminen").monospacedDigit().foregroundStyle(Theme.textPrimary)
                        Stepper("Anzahl", value: $choice.custom.count, in: 1 ... 999).labelsHidden()
                    }
                }
            }
            let summary = choice.summary(start: draft.start, calendar: calendar)
            if !summary.isEmpty {
                Text(summary)
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
                    .accessibilityIdentifier(Self.summaryId)
                    .id(Self.summaryId)
            }
        }
    }
}
