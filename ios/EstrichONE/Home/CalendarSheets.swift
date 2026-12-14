import EstrichCore
import SwiftUI

// MARK: Termin ansehen

/// Termin bzw. Eintrag einer Ebene: Zeit, Kalender, Ort, Bauakte, Teilnehmer; Zu- oder Absagen, Bearbeiten, Löschen.
/// Einsätze der Baustellenplanung sind nur lesend und führen zur Bauakte.
struct CalendarEntryDetailView: View {
    let entry: CalendarEntry
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let onEdit: (CalendarEditScope) -> Void
    let onDelete: (CalendarEditScope) -> Void
    let onRespond: (CalendarResponseChoice) -> Void
    let onOpenBauakte: (UUID) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var askEditScope = false
    @State private var askDeleteScope = false
    @State private var confirmDelete = false
    @State private var response: String?

    var body: some View {
        List {
            Section {
                HStack(alignment: .top, spacing: Space.m) {
                    RoundedRectangle(cornerRadius: 4, style: .continuous).fill(entry.tint).frame(width: 14, height: 14).padding(.top, 5)
                    VStack(alignment: .leading, spacing: Space.xs) {
                        Text(entry.title).font(Typo.title)
                        Text(when).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    }
                }
                .padding(.vertical, Space.xs)
            }
            if let occurrence = entry.occurrence {
                eventSections(occurrence)
            } else if let item = entry.overlayItem {
                overlaySections(item)
            }
        }
        .listStyle(.insetGrouped)
        .navigationTitle(entry.overlayItem == nil ? "Termin" : entry.overlayItem?.layer == "absences" ? "Abwesenheit" : "Einsatz")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .cancellationAction) { Button("Schließen") { dismiss() } }
            if let occurrence = entry.occurrence, occurrence.canEdit {
                ToolbarItem(placement: .primaryAction) {
                    Button("Bearbeiten") {
                        if occurrence.isRecurring { askEditScope = true } else { onEdit(.series) }
                    }
                    .accessibilityIdentifier("calendarEditButton")
                }
            }
        }
        .confirmationDialog("Serientermin bearbeiten", isPresented: $askEditScope, titleVisibility: .visible) {
            Button("Nur diesen Termin") { onEdit(.occurrence) }
            Button("Alle Termine der Serie") { onEdit(.series) }
        }
        .confirmationDialog("Serientermin löschen", isPresented: $askDeleteScope, titleVisibility: .visible) {
            Button("Nur diesen Termin", role: .destructive) { onDelete(.occurrence) }
            Button("Diesen und alle folgenden", role: .destructive) { onDelete(.following) }
            Button("Alle Termine der Serie", role: .destructive) { onDelete(.series) }
        }
        .confirmationDialog("Termin löschen?", isPresented: $confirmDelete, titleVisibility: .visible) {
            Button("Löschen", role: .destructive) { onDelete(.series) }
        } message: {
            Text("Der Termin wird für alle Teilnehmer gelöscht.")
        }
        .onAppear { response = entry.occurrence?.myResponse }
    }

    private var when: String {
        let date = entry.start.formatted(.dateTime.weekday(.wide).day().month(.wide).year())
        if entry.allDay {
            let last = calendar.date(byAdding: .day, value: -1, to: entry.end) ?? entry.end
            if calendar.isDate(last, inSameDayAs: entry.start) { return "\(date), ganztägig" }
            return "\(date) bis \(last.formatted(.dateTime.weekday(.wide).day().month(.wide))), ganztägig"
        }
        if calendar.isDate(entry.start, inSameDayAs: entry.end) {
            return "\(date), \(entry.start.formatted(date: .omitted, time: .shortened)) bis \(entry.end.formatted(date: .omitted, time: .shortened))"
        }
        return "\(date), \(entry.start.formatted(date: .omitted, time: .shortened)) bis \(entry.end.formatted(.dateTime.weekday(.abbreviated).day().month().hour().minute()))"
    }

    @ViewBuilder
    private func eventSections(_ occurrence: CalendarOccurrence) -> some View {
        if response != nil {
            Section("Ihre Antwort") {
                Picker("Antwort", selection: Binding(get: { CalendarResponseChoice(rawValue: response ?? "") }, set: { choice in
                    guard let choice else { return }
                    response = choice.rawValue
                    onRespond(choice)
                })) {
                    ForEach(CalendarResponseChoice.allCases, id: \.self) { Text($0.title).tag(Optional($0)) }
                }
                .pickerStyle(.segmented)
                .accessibilityIdentifier("calendarResponsePicker")
            }
        }
        Section {
            LabeledContent("Kalender") {
                HStack(spacing: Space.xs) {
                    Circle().fill(Color(hexString: occurrence.calendarColor) ?? Theme.accent).frame(width: 10, height: 10)
                    Text(occurrence.calendarName)
                }
            }
            if let location = occurrence.location, !location.isEmpty {
                LabeledContent("Ort", value: location)
            }
            if occurrence.isRecurring {
                LabeledContent("Wiederholung", value: "Serientermin")
            }
            if let reminders = occurrence.reminderMinutes, !reminders.isEmpty {
                LabeledContent("Erinnerung", value: reminders.sorted().map(CalendarReminderOption.text).joined(separator: ", "))
            }
            if !occurrence.participants.isEmpty {
                LabeledContent("Teilnehmer", value: occurrence.participants.map(\.name).joined(separator: ", "))
            }
            if let count = occurrence.externalAttendeeCount, count > 0 {
                LabeledContent("Externe Teilnehmer", value: "\(count)")
            }
            if entry.pending {
                Label("Noch nicht übertragen", systemImage: "arrow.up.circle").foregroundStyle(Theme.textSecondary)
            }
        }
        if let description = occurrence.description, !description.isEmpty {
            Section("Notizen") { Text(description).font(Typo.body) }
        }
        if let bauakteId = occurrence.bauakteId {
            Section {
                Button {
                    onOpenBauakte(bauakteId)
                } label: {
                    Label([occurrence.bauakteNumber, occurrence.bauakteTitle].compactMap { $0 }.joined(separator: " ").nonEmpty ?? "Bauakte öffnen",
                          systemImage: "folder")
                }
            } header: {
                Text("Bauakte")
            }
        }
        if occurrence.canEdit {
            Section {
                Button("Termin löschen", role: .destructive) {
                    if occurrence.isRecurring { askDeleteScope = true } else { confirmDelete = true }
                }
                .accessibilityIdentifier("calendarDeleteButton")
            }
        }
    }

    @ViewBuilder
    private func overlaySections(_ item: CalendarOverlayItem) -> some View {
        Section {
            if let subtitle = item.subtitle { LabeledContent("Einsatz", value: subtitle) }
            if let crew = item.crewName { LabeledContent("Kolonne", value: crew) }
            if !item.people.isEmpty { LabeledContent("Personen", value: item.people.map(\.name).joined(separator: ", ")) }
            if !item.resources.isEmpty { LabeledContent("Fahrzeuge und Geräte", value: item.resources.joined(separator: ", ")) }
            if let address = item.address { LabeledContent("Adresse", value: address) }
            if let notes = item.notes, !notes.isEmpty { LabeledContent("Hinweis", value: notes) }
            ForEach(item.warnings, id: \.self) { warning in
                Label(warning, systemImage: "exclamationmark.triangle").foregroundStyle(Theme.warning)
            }
        } footer: {
            Text(item.layer == "absences" ? "Aus Urlaub und Abwesenheit, nur lesend." : "Aus der Baustellenplanung, nur lesend. Ändern in der Disposition.")
        }
        if let bauakteId = item.bauakteId {
            Section {
                Button { onOpenBauakte(bauakteId) } label: { Label("Bauakte öffnen", systemImage: "folder") }
                    .accessibilityIdentifier("calendarOpenBauakte")
            }
        }
    }
}

private extension String {
    var nonEmpty: String? { isEmpty ? nil : self }
}

// MARK: Termin bearbeiten

struct CalendarEditorView: View {
    let request: CalendarEditorRequest
    let calendars: [CalendarInfo]
    let save: (CalendarEventDraft) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var draft: CalendarEventDraft
    @State private var error: String?
    @FocusState private var titleFocused: Bool

    init(request: CalendarEditorRequest, calendars: [CalendarInfo], save: @escaping (CalendarEventDraft) -> Void) {
        self.request = request
        self.calendars = calendars
        self.save = save
        _draft = State(initialValue: request.draft)
    }

    var body: some View {
        Form {
            Section {
                TextField("Titel", text: $draft.title)
                    .font(Typo.headline)
                    .focused($titleFocused)
                    .accessibilityIdentifier("calendarTitleField")
                if calendars.count > 1 || draft.calendarId == nil {
                    Picker("Kalender", selection: $draft.calendarId) {
                        ForEach(calendars) { info in
                            Label {
                                Text(info.name)
                            } icon: {
                                Image(systemName: "circle.fill").foregroundStyle(Color(hexString: info.shownColor) ?? Theme.accent)
                            }
                            .tag(Optional(info.id))
                        }
                    }
                }
            }
            Section {
                Toggle("Ganztägig", isOn: $draft.allDay)
                DatePicker("Beginn", selection: $draft.start, displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
                DatePicker("Ende", selection: $draft.end, in: draft.start..., displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
            }
            Section {
                TextField("Ort", text: $draft.location)
                TextField("Notizen", text: $draft.notes, axis: .vertical)
                    .lineLimit(3 ... 8)
            }
            Section {
                ForEach(CalendarReminderOption.minutes, id: \.self) { minutes in
                    Button {
                        if let index = draft.reminderMinutes.firstIndex(of: minutes) {
                            draft.reminderMinutes.remove(at: index)
                        } else if draft.reminderMinutes.count < 5 {
                            draft.reminderMinutes.append(minutes)
                        }
                    } label: {
                        HStack {
                            Text(CalendarReminderOption.text(minutes)).foregroundStyle(Theme.textPrimary)
                            Spacer()
                            if draft.reminderMinutes.contains(minutes) { Image(systemName: "checkmark").foregroundStyle(Theme.accent) }
                        }
                    }
                }
            } header: {
                Text("Erinnerungen")
            } footer: {
                Text("Erinnerungen kommen als Mitteilung auf Ihre Geräte, höchstens fünf je Termin.")
            }
            if !request.isNew, draft.scope == .occurrence {
                Section {
                    Text("Änderungen gelten nur für diesen Termin der Serie.").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
            }
            if !draft.participantUserIds.isEmpty || !draft.externalAttendees.isEmpty {
                Section {
                    Text("Teilnehmer bleiben unverändert. Teilnehmer und Einladungen per E-Mail pflegen Sie in der Weboberfläche.")
                        .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
            }
        }
        .navigationTitle(request.isNew ? "Neuer Termin" : "Termin bearbeiten")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
            ToolbarItem(placement: .confirmationAction) {
                Button("Sichern") {
                    if let problem = draft.validate() {
                        error = problem.message
                    } else {
                        save(draft)
                    }
                }
                .accessibilityIdentifier("calendarSaveButton")
            }
        }
        .onChange(of: draft.start) { old, new in
            // Dauer beibehalten, wie im Google Kalender.
            let duration = draft.end.timeIntervalSince(old)
            draft.end = new.addingTimeInterval(max(0, duration))
        }
        .alert("Termin prüfen", isPresented: Binding(get: { error != nil }, set: { if !$0 { error = nil } })) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(error ?? "")
        }
        .onAppear { if request.isNew { titleFocused = true } }
    }
}

// MARK: Kalender und Ebenen

/// Kalender und Ebenen ein- und ausblenden (gilt auf allen Geräten), Baustellenplanung: eigene oder alle Einsätze.
struct CalendarFilterView: View {
    let snapshot: CalendarAgenda.Snapshot?
    let setHidden: (String, Bool) -> Void
    let setFilter: (String) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var hidden: [String: Bool] = [:]
    @State private var filter = "mine"

    var body: some View {
        List {
            Section {
                ForEach(snapshot?.calendars ?? []) { info in
                    let key = info.id.uuidString.lowercased()
                    let isHidden = hidden[key] ?? info.isHidden
                    Button {
                        hidden[key] = !isHidden
                        setHidden(key, !isHidden)
                    } label: {
                        HStack(spacing: Space.m) {
                            Image(systemName: isHidden ? "square" : "checkmark.square.fill")
                                .font(.title3)
                                .foregroundStyle(Color(hexString: info.shownColor) ?? Theme.accent)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(info.name).foregroundStyle(Theme.textPrimary)
                                Text(info.ownerName.map { "\(info.kindText), \($0)" } ?? info.kindText)
                                    .font(Typo.meta).foregroundStyle(Theme.textSecondary)
                            }
                        }
                    }
                    .accessibilityIdentifier("calendarToggle")
                }
            } header: {
                Text("Meine Kalender")
            }
            let layers = (snapshot?.layers ?? []).filter(\.available)
            if !layers.isEmpty {
                Section {
                    ForEach(layers) { layer in
                        let isHidden = hidden[layer.preferenceKey] ?? layer.hidden
                        Button {
                            hidden[layer.preferenceKey] = !isHidden
                            setHidden(layer.preferenceKey, !isHidden)
                        } label: {
                            HStack(spacing: Space.m) {
                                Image(systemName: isHidden ? "square" : "checkmark.square.fill")
                                    .font(.title3)
                                    .foregroundStyle(Color(hexString: layer.color) ?? Theme.accent)
                                Text(layer.name).foregroundStyle(Theme.textPrimary)
                            }
                        }
                        .accessibilityIdentifier(layer.key == "planning" ? "calendarLayerPlanning" : "calendarLayerAbsences")
                        if layer.key == "planning", layer.canSeeAll, !isHidden {
                            Picker("Einsätze", selection: Binding(get: { filter }, set: { value in
                                filter = value
                                setFilter(value)
                            })) {
                                Text("Meine Einsätze").tag("mine")
                                Text("Alle Einsätze").tag("all")
                            }
                            .pickerStyle(.segmented)
                        }
                    }
                } header: {
                    Text("Ebenen")
                } footer: {
                    Text("Die Baustellenplanung zeigt die Einsätze aus der Disposition im Kalender, nur lesend. Ein Tippen öffnet die Bauakte.")
                }
            }
        }
        .listStyle(.insetGrouped)
        .navigationTitle("Kalender und Ebenen")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { dismiss() } } }
        .onAppear {
            let current = snapshot?.layer("planning")?.filter ?? "mine"
            filter = current.hasPrefix("crew:") ? "all" : current
        }
    }
}
