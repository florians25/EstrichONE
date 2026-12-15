import EstrichCore
import SwiftUI

// MARK: Monatsübersicht

/// Kleine Monatsübersicht (aufklappbar unter der Kopfzeile, auf dem iPad in der Seitenleiste): heute im gefüllten Kreis,
/// der gewählte Tag hell hinterlegt, Tage mit Terminen mit Punkt. Wischen oder Pfeile blättern die Monate.
struct CalendarMiniMonth: View {
    let selected: Date
    let marked: Set<Date>
    let calendar: Calendar
    let pick: (Date) -> Void
    @State private var month: Date?
    @State private var edge: Edge = .trailing

    private let weekdays = ["M", "D", "M", "D", "F", "S", "S"]
    private var shown: Date { month ?? CalendarGrid.firstOfMonth(selected, calendar: calendar) }

    var body: some View {
        VStack(spacing: Space.xs) {
            HStack(spacing: 0) {
                Text(shown.formatted(.dateTime.month(.wide).year()))
                    .font(Typo.bodyStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
                Spacer(minLength: Space.s)
                Button { step(-1) } label: { Image(systemName: "chevron.left").frame(width: 40, height: 40) }
                    .accessibilityLabel("Vorheriger Monat")
                Button { step(1) } label: { Image(systemName: "chevron.right").frame(width: 40, height: 40) }
                    .accessibilityLabel("Nächster Monat")
            }
            HStack(spacing: 0) {
                ForEach(Array(weekdays.enumerated()), id: \.offset) { _, letter in
                    Text(letter)
                        .font(Typo.label)
                        .foregroundStyle(Theme.textTertiary)
                        .frame(maxWidth: .infinity)
                }
            }
            .accessibilityHidden(true)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 0), count: 7), spacing: 0) {
                ForEach(CalendarGrid.monthDays(shown, calendar: calendar), id: \.self) { day in
                    dayButton(day)
                }
            }
            .id(shown)
            .transition(.push(from: edge))
        }
        .dynamicTypeSize(...DynamicTypeSize.xxxLarge)
        .contentShape(Rectangle())
        .gesture(DragGesture(minimumDistance: 20).onEnded { value in
            guard abs(value.translation.width) > 50, abs(value.translation.width) > abs(value.translation.height) else { return }
            step(value.translation.width < 0 ? 1 : -1)
        })
        .onChange(of: selected) { month = nil }
        .clipped()
        .accessibilityIdentifier("calendarMiniMonth")
    }

    private func step(_ direction: Int) {
        edge = direction > 0 ? .trailing : .leading
        withAnimation(.snappy) {
            month = calendar.date(byAdding: .month, value: direction, to: shown)
        }
    }

    private func dayButton(_ day: Date) -> some View {
        let inMonth = calendar.isDate(day, equalTo: shown, toGranularity: .month)
        let today = calendar.isDateInToday(day)
        let chosen = calendar.isDate(day, inSameDayAs: selected)
        let hasEvents = marked.contains(calendar.startOfDay(for: day))
        return Button { pick(day) } label: {
            VStack(spacing: 1) {
                Text(day.formatted(.dateTime.day()))
                    .font(.subheadline.weight(today || chosen ? .semibold : .regular).monospacedDigit())
                    .lineLimit(1)
                    .minimumScaleFactor(0.6)
                    .foregroundStyle(today ? Theme.onAccent : chosen ? Theme.accent : inMonth ? Theme.textPrimary : Theme.textTertiary)
                    .frame(width: 32, height: 32)
                    .background {
                        if today {
                            Circle().fill(Theme.accentFill)
                        } else if chosen {
                            Circle().fill(Theme.accentSoft)
                        }
                    }
                Circle()
                    .fill(hasEvents ? (inMonth ? Theme.textSecondary : Theme.textTertiary) : Color.clear)
                    .frame(width: 4, height: 4)
            }
            .frame(maxWidth: .infinity, minHeight: 40)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(CalendarDayTitle.text(day, calendar: calendar) + (hasEvents ? ", mit Terminen" : ""))
        .accessibilityAddTraits(chosen ? .isSelected : [])
    }
}

// MARK: Ladebalken

/// Dünner, laufender Balken oben am Inhalt, solange im Hintergrund aktualisiert wird (der Inhalt bleibt bedienbar).
struct CalendarLoadingBar: View {
    @State private var moving = false

    var body: some View {
        GeometryReader { geometry in
            Capsule()
                .fill(Theme.accent)
                .frame(width: geometry.size.width * 0.3, height: 2.5)
                .offset(x: moving ? geometry.size.width : -geometry.size.width * 0.3)
        }
        .frame(height: 2.5)
        .clipped()
        .allowsHitTesting(false)
        .onAppear {
            withAnimation(.easeInOut(duration: 1.1).repeatForever(autoreverses: false)) { moving = true }
        }
        .accessibilityElement()
        .accessibilityLabel("Wird aktualisiert")
        .accessibilityIdentifier("calendarLoadingBar")
    }
}

// MARK: Termine eines Tages (Monatsansicht)

/// Unter dem Monatsraster: Termine des gewählten Tages als Karten, „Tag öffnen“ wechselt in die Tagesansicht.
struct CalendarDayAgenda: View {
    let day: Date
    let entries: [CalendarEntry]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    let openDay: () -> Void

    var body: some View {
        let privateCalendars = Set((snapshot?.calendars ?? []).filter(\.isPrivateCalendar).map(\.id))
        ScrollView {
            VStack(alignment: .leading, spacing: 6) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    VStack(alignment: .leading, spacing: 0) {
                        Text(CalendarDayTitle.text(day, calendar: calendar))
                            .font(Typo.bodyStrong)
                            .foregroundStyle(calendar.isDateInToday(day) ? Theme.accent : Theme.textPrimary)
                            .accessibilityAddTraits(.isHeader)
                        if let holiday = snapshot?.holiday(on: day, calendar: calendar) {
                            Text(holiday).font(Typo.meta).foregroundStyle(Theme.danger)
                        }
                    }
                    Spacer(minLength: Space.s)
                    Button("Tag öffnen", action: openDay)
                        .font(Typo.subheadStrong)
                        .accessibilityIdentifier("calendarOpenDay")
                }
                .padding(.bottom, Space.xs)
                if entries.isEmpty {
                    Text("Keine Termine")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textTertiary)
                        .padding(.vertical, Space.s)
                }
                ForEach(CalendarDayLayout.sortedForDay(entries)) { entry in
                    Button { select(entry) } label: {
                        CalendarAgendaCard(entry: entry, day: day, calendar: calendar,
                                           isPrivate: entry.occurrence.map { privateCalendars.contains($0.calendarId) } ?? false)
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("calendarAgendaRow")
                }
            }
            .padding(.horizontal, Space.l)
            .padding(.top, Space.m)
            .padding(.bottom, 96)
        }
        .background(Theme.canvas)
        .accessibilityIdentifier("calendarMonthDayList")
    }
}

// MARK: Schnell anlegen

/// Neuer Termin in einem kurzen Blatt: Titel (mit Tastaturfokus), Zeit und Kalender; der Platzhalter im Raster folgt den
/// Eingaben und lässt sich dort verschieben. „Weitere Optionen“ übernimmt die Eingaben ins volle
/// Formular (Ort, Erinnerung, Wiederholung, Teilnehmer, Kategorie).
struct CalendarQuickCreateView: View {
    let calendars: [CalendarInfo]
    let save: (CalendarEventDraft) -> Void
    let moreOptions: (CalendarEventDraft) -> Void
    @Binding var draft: CalendarEventDraft
    @State private var error: String?
    @FocusState private var titleFocused: Bool
    @Environment(\.dismiss) private var dismiss
    @Environment(\.shotScene) private var shotScene

    init(draft: Binding<CalendarEventDraft>, calendars: [CalendarInfo], save: @escaping (CalendarEventDraft) -> Void,
         moreOptions: @escaping (CalendarEventDraft) -> Void) {
        self.calendars = calendars
        self.save = save
        self.moreOptions = moreOptions
        _draft = draft
    }

    private var start: Binding<Date> {
        Binding(get: { draft.start }, set: { value in
            // Dauer beibehalten, wenn der Beginn verschoben wird.
            let duration = max(0, draft.end.timeIntervalSince(draft.start))
            draft.start = value
            draft.end = value.addingTimeInterval(duration)
        })
    }

    var body: some View {
        Form {
            Section {
                TextField("Titel", text: $draft.title)
                    .font(.title3.weight(.semibold))
                    .focused($titleFocused)
                    .submitLabel(.done)
                    .onSubmit(submit)
                    .accessibilityIdentifier("calendarQuickTitle")
            }
            Section {
                Toggle("Ganztägig", isOn: $draft.allDay)
                    .accessibilityIdentifier("calendarQuickAllDay")
                DatePicker("Beginn", selection: start, displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
                DatePicker("Ende", selection: $draft.end, in: draft.start..., displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
            }
            if !calendars.isEmpty {
                Section {
                    Picker("Kalender", selection: $draft.calendarId) {
                        ForEach(calendars) { info in
                            Label {
                                Text(info.name)
                            } icon: {
                                Image(systemName: info.isPrivateCalendar ? "lock.circle.fill" : "circle.fill")
                                    .foregroundStyle(Color(hexString: info.shownColor) ?? Theme.accent)
                            }
                            .tag(Optional(info.id))
                        }
                    }
                    .accessibilityIdentifier("calendarQuickCalendar")
                }
            }
            if let error {
                Section { Text(error).foregroundStyle(Theme.danger) }
            }
            Section {
                Button { moreOptions(draft) } label: {
                    Label("Weitere Optionen", systemImage: "slider.horizontal.3")
                }
                .accessibilityIdentifier("calendarQuickMore")
            } footer: {
                Text("Ort, Erinnerung, Wiederholung, Teilnehmer und Kategorie")
            }
        }
        .navigationTitle("Neuer Termin")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
            ToolbarItem(placement: .confirmationAction) {
                Button("Sichern", action: submit)
                    .disabled(draft.title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    .accessibilityIdentifier("calendarQuickSave")
            }
        }
        .onAppear {
            if shotScene == "kalender-neu" || shotScene == "kalender-platzhalter", draft.title.isEmpty { draft.title = "Aufmaß Wohnanlage" }
            titleFocused = shotScene == nil
        }
    }

    private func submit() {
        if let problem = draft.validate() {
            error = problem.message
            return
        }
        save(draft)
    }
}
