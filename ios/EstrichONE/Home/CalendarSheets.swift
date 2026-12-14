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

    @State private var showsMore = false

    /// Art des Eintrags als Chips wie im Google Kalender (Termin, Baustelle, Abwesenheit).
    private static let kinds: [(value: String, title: String)] = [("appointment", "Termin"), ("siteVisit", "Baustelle"), ("vacation", "Abwesenheit")]
    private static let colors = ["#0A6ED1", "#188918", "#C0399F", "#6C32A9", "#E9730C", "#7A5B45", "#D04343", "#0F828F"]

    var body: some View {
        Form {
            Section {
                TextField("Titel hinzufügen", text: $draft.title, axis: .vertical)
                    .font(.title2)
                    .lineLimit(1 ... 3)
                    .focused($titleFocused)
                    .accessibilityIdentifier("calendarTitleField")
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: Space.s) {
                        ForEach(Self.kinds, id: \.value) { kind in
                            let chosen = draft.kind == kind.value || (kind.value == "appointment" && !Self.kinds.contains { $0.value == draft.kind })
                            Button { draft.kind = kind.value } label: {
                                Text(kind.title)
                                    .font(Typo.bodyStrong)
                                    .foregroundStyle(chosen ? Theme.onAccent : Theme.textPrimary)
                                    .padding(.horizontal, Space.m)
                                    .frame(minHeight: 34)
                                    .background { RoundedRectangle(cornerRadius: 8, style: .continuous).fill(chosen ? Theme.accentFill : Color.clear) }
                                    .overlay { if !chosen { RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Theme.separator) } }
                            }
                            .buttonStyle(.plain)
                            .accessibilityAddTraits(chosen ? .isSelected : [])
                        }
                    }
                }
            }
            .listRowSeparator(.hidden)
            Section {
                Toggle(isOn: $draft.allDay) { Label("Ganztägig", systemImage: "clock") }
                DatePicker("Beginn", selection: $draft.start, displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
                DatePicker("Ende", selection: $draft.end, in: draft.start..., displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
                if !showsMore {
                    Button("Weitere Optionen") { withAnimation { showsMore = true } }
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            if showsMore {
                Section {
                    if calendars.count > 1 || draft.calendarId == nil {
                        Picker(selection: $draft.calendarId) {
                            ForEach(calendars) { info in
                                Label {
                                    Text(info.name)
                                } icon: {
                                    Image(systemName: "circle.fill").foregroundStyle(Color(hexString: info.shownColor) ?? Theme.accent)
                                }
                                .tag(Optional(info.id))
                            }
                        } label: {
                            Label("Kalender", systemImage: "calendar")
                        }
                    }
                    Toggle(isOn: Binding(get: { draft.kind == "private" }, set: { draft.kind = $0 ? "private" : "appointment" })) {
                        Label("Privat", systemImage: "lock")
                    }
                }
            }
            Section {
                Label {
                    Text(draft.participantUserIds.isEmpty && draft.externalAttendees.isEmpty
                         ? "Teilnehmer und Einladungen per E-Mail in der Weboberfläche"
                         : "\(draft.participantUserIds.count + draft.externalAttendees.count) Teilnehmer, Pflege in der Weboberfläche")
                        .foregroundStyle(Theme.textSecondary)
                } icon: { Image(systemName: "person.2") }
                Label {
                    TextField("Ort hinzufügen", text: $draft.location)
                } icon: { Image(systemName: "mappin.and.ellipse") }
            }
            Section {
                ForEach(draft.reminderMinutes, id: \.self) { minutes in
                    HStack {
                        Label(CalendarReminderOption.text(minutes), systemImage: "bell")
                        Spacer()
                        Button { draft.reminderMinutes.removeAll { $0 == minutes } } label: { Image(systemName: "xmark").foregroundStyle(Theme.textSecondary) }
                            .buttonStyle(.plain)
                            .accessibilityLabel("Erinnerung entfernen")
                    }
                }
                if draft.reminderMinutes.count < 5 {
                    Menu {
                        ForEach(CalendarReminderOption.minutes.filter { !draft.reminderMinutes.contains($0) }, id: \.self) { minutes in
                            Button(CalendarReminderOption.text(minutes)) { draft.reminderMinutes.append(minutes) }
                        }
                    } label: {
                        Label("Weitere Erinnerung hinzufügen", systemImage: draft.reminderMinutes.isEmpty ? "bell" : "plus")
                    }
                }
            } footer: {
                Text("Erinnerungen kommen als Mitteilung auf Ihre Geräte, höchstens fünf je Termin.")
            }
            Section {
                HStack(spacing: Space.s) {
                    Image(systemName: "paintpalette").foregroundStyle(Theme.textSecondary)
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: Space.s) {
                            Button { draft.color = nil } label: {
                                Text("Kalenderfarbe").font(Typo.meta).padding(.horizontal, Space.s).frame(minHeight: 30)
                                    .overlay { Capsule().strokeBorder(draft.color == nil ? Theme.accent : Theme.separator, lineWidth: draft.color == nil ? 2 : 1) }
                            }
                            .buttonStyle(.plain)
                            ForEach(Self.colors, id: \.self) { hex in
                                Button { draft.color = hex } label: {
                                    Circle().fill(Color(hexString: hex) ?? Theme.accent).frame(width: 28, height: 28)
                                        .overlay { if draft.color?.uppercased() == hex { Image(systemName: "checkmark").font(.caption.bold()).foregroundStyle(.white) } }
                                }
                                .buttonStyle(.plain)
                                .accessibilityLabel("Farbe \(hex)")
                            }
                        }
                    }
                }
                Label {
                    TextField("Beschreibung hinzufügen", text: $draft.notes, axis: .vertical).lineLimit(2 ... 8)
                } icon: { Image(systemName: "text.alignleft") }
            }
            if !request.isNew, draft.scope == .occurrence {
                Section {
                    Text("Änderungen gelten nur für diesen Termin der Serie.").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
            }
        }
        .navigationTitle(request.isNew ? "Neuer Termin" : "Termin bearbeiten")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .cancellationAction) {
                Button { dismiss() } label: { Image(systemName: "xmark") }
                    .accessibilityLabel("Abbrechen")
            }
            ToolbarItem(placement: .confirmationAction) {
                Button("Speichern") {
                    if let problem = draft.validate() {
                        error = problem.message
                    } else {
                        save(draft)
                    }
                }
                .buttonStyle(.borderedProminent)
                .buttonBorderShape(.capsule)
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

// MARK: Suche

/// Suche als Vollbild wie im Google Kalender: Zurück und Suchfeld oben, Tastatur sofort offen, Treffer als Terminliste.
/// Mit Verbindung über den Server (ein halbes Jahr zurück, ein Jahr voraus), sonst im geladenen Zeitraum.
struct CalendarSearchView: View {
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let open: (CalendarEntry) -> Void
    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @Environment(\.shotScene) private var shotScene
    @State private var query = ""
    @State private var results: [CalendarEntry] = []
    @State private var searched = false
    @FocusState private var focused: Bool

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: Space.s) {
                Button { dismiss() } label: { Image(systemName: "chevron.left").font(.title3).frame(width: 44, height: 44) }
                    .accessibilityLabel("Zurück")
                TextField("Suchen", text: $query)
                    .font(.title3)
                    .focused($focused)
                    .submitLabel(.search)
                    .autocorrectionDisabled()
                    .accessibilityIdentifier("calendarSearchField")
                if !query.isEmpty {
                    Button { query = "" } label: { Image(systemName: "xmark.circle.fill").foregroundStyle(Theme.textTertiary) }
                        .accessibilityLabel("Suchbegriff löschen")
                }
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            Divider()
            List {
                if searched, results.isEmpty {
                    Text("Keine Termine gefunden").foregroundStyle(Theme.textSecondary)
                }
                ForEach(groups, id: \.day) { group in
                    Section(CalendarDayTitle.text(group.day, calendar: calendar)) {
                        ForEach(group.entries) { entry in
                            Button { open(entry) } label: { CalendarEntryRow(entry: entry, day: group.day, calendar: calendar) }
                                .buttonStyle(.plain)
                        }
                    }
                }
            }
            .listStyle(.plain)
        }
        .background(Theme.surface)
        .task(id: query) {
            let text = query.trimmingCharacters(in: .whitespaces)
            guard text.count >= 2 else { results = []; searched = false; return }
            try? await Task.sleep(for: .milliseconds(250))
            guard !Task.isCancelled else { return }
            await search(text)
        }
        .onAppear {
            focused = true
            if shotScene == "kalender-suche" { query = "Estrich" }
        }
    }

    private var groups: [(day: Date, entries: [CalendarEntry])] {
        Dictionary(grouping: results) { calendar.startOfDay(for: $0.start) }
            .map { ($0.key, $0.value.sorted { $0.start < $1.start }) }
            .sorted { $0.day < $1.day }
    }

    private func search(_ text: String) async {
        let colors = Dictionary((snapshot?.calendars ?? []).map { ($0.id, $0.shownColor) }, uniquingKeysWith: { first, _ in first })
        if let client = model.active?.client, let found = try? await client.calendarSearch(text) {
            results = found.compactMap { CalendarEntry($0, colors: colors, calendar: calendar) }
        } else {
            let needle = text.lowercased()
            results = (snapshot?.entries(calendar: calendar) ?? []).filter {
                $0.title.lowercased().contains(needle) || ($0.subtitle?.lowercased().contains(needle) ?? false)
            }
        }
        searched = true
    }
}

// MARK: Kalender und Ebenen

/// Kalender und Ebenen ein- und ausblenden (gilt auf allen Geräten), Baustellenplanung: eigene oder alle Einsätze.
struct CalendarFilterView: View {
    let snapshot: CalendarAgenda.Snapshot?
    var mode: CalendarView.Mode = .agenda
    var setMode: (CalendarView.Mode) -> Void = { _ in }
    let setHidden: (String, Bool) -> Void
    let setFilter: (String) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var hidden: [String: Bool] = [:]
    @State private var filter = "mine"

    var body: some View {
        List {
            Section {
                ForEach(CalendarView.Mode.allCases) { item in
                    Button { setMode(item) } label: {
                        Label(item.title, systemImage: item.symbol)
                            .foregroundStyle(item == mode ? Theme.accent : Theme.textPrimary)
                            .fontWeight(item == mode ? .semibold : .regular)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .listRowBackground(item == mode ? Theme.accentSoft : Theme.surface)
                    .accessibilityAddTraits(item == mode ? .isSelected : [])
                }
            } header: {
                Text("Ansicht")
            }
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
                    Text("Die Baustellenplanung zeigt die Einsätze aus der Disposition im Kalender, nur lesend. Ein Tippen öffnet die Bauakte. Abwesenheiten zeigen Urlaub und Krankheit.")
                }
            }
        }
        .listStyle(.insetGrouped)
        .navigationTitle("Ansichten und Kalender")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { dismiss() } } }
        .onAppear {
            let current = snapshot?.layer("planning")?.filter ?? "mine"
            filter = current.hasPrefix("crew:") ? "all" : current
        }
    }
}
