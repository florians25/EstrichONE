import EstrichCore
import SwiftUI

// MARK: Termin ansehen

/// Termin bzw. Eintrag einer Ebene: Zeit, Kalender, Ort, Bauakte, Teilnehmer; Zu- oder Absagen, Bearbeiten, Löschen.
/// Einsätze der Baustellenplanung führen zur Bauakte; mit Planungsrecht lassen sie sich verschieben und besetzen.
struct CalendarEntryDetailView: View {
    let entry: CalendarEntry
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let onEdit: (CalendarEditScope) -> Void
    let onDelete: (CalendarEditScope) -> Void
    let onRespond: (CalendarResponseChoice) -> Void
    let onOpenBauakte: (UUID) -> Void
    /// Einsatz verschieben (nur mit Planungsrecht).
    var onMove: ((CalendarOverlayItem) -> Void)? = nil
    /// Tagesbesetzung des Tages öffnen (nur mit Planungsrecht).
    var onStaffing: ((String) -> Void)? = nil
    /// Wiederholung als Satz („Werktags (Mo bis Fr)“), aus dem Termin mit allen Angaben (auch offline zuletzt geladen).
    var loadRepeatText: (() async -> String?)? = nil
    @Environment(\.dismiss) private var dismiss
    @State private var repeatText: String?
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
                        Text(CalendarSelection.title(entry)).font(Typo.title)
                        Text(when).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                        if entry.occurrence?.isRecurring == true, let repeatText {
                            Label(repeatText, systemImage: "repeat")
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                                .accessibilityLabel("Wiederholung, \(repeatText)")
                                .accessibilityIdentifier("calendarRepeatText")
                        }
                    }
                }
                .padding(.vertical, Space.xs)
                // Ort gleich unter der Zeit: das Wichtigste für unterwegs, ohne das Blatt aufzuziehen.
                if let location = entry.occurrence?.location, !location.isEmpty {
                    HStack(spacing: Space.m) {
                        Label {
                            Text(location).font(Typo.body).foregroundStyle(Theme.textPrimary)
                        } icon: {
                            Image(systemName: "mappin.and.ellipse").foregroundStyle(Theme.textSecondary)
                        }
                        .accessibilityLabel("Ort, \(location)")
                        Spacer(minLength: Space.s)
                        if let url = MapsLink.url(address: location) {
                            Link(destination: url) {
                                Label("Route", systemImage: "car.fill").font(Typo.subheadStrong)
                            }
                            .buttonStyle(.bordered)
                            .accessibilityIdentifier("calendarRouteButton")
                        }
                    }
                }
            }
            if let occurrence = entry.occurrence {
                eventSections(occurrence)
            } else if let item = entry.overlayItem {
                overlaySections(item)
            }
        }
        .listStyle(.insetGrouped)
        .pageTitle(entry.overlayItem == nil ? "Termin" : entry.overlayItem?.layer == "absences" ? "Abwesenheit" : "Einsatz")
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
            Button("Diesen und alle folgenden") { onEdit(.following) }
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
        .task(id: entry.id) {
            guard entry.occurrence?.isRecurring == true else { return }
            repeatText = await loadRepeatText?() ?? "Serientermin"
        }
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
            if let name = occurrence.categoryName {
                LabeledContent("Kategorie") {
                    HStack(spacing: Space.xs) {
                        Circle().fill(Color(hexString: occurrence.categoryColor ?? "") ?? Theme.accent).frame(width: 10, height: 10)
                        Text(name)
                    }
                }
            }
            if let reminders = occurrence.reminderMinutes, !reminders.isEmpty {
                LabeledContent("Erinnerung", value: reminders.sorted().map(CalendarReminderOption.text).joined(separator: ", "))
            }
            if !occurrence.participants.isEmpty {
                LabeledContent("Teilnehmer") {
                    Text(occurrence.participants.map(\.name).joined(separator: ", ")).multilineTextAlignment(.trailing)
                }
            }
            if let count = occurrence.externalAttendeeCount, count > 0 {
                LabeledContent("Externe Teilnehmer", value: "\(count)")
            }
            if occurrence.showAs == "Free" {
                LabeledContent("Anzeigen als", value: "Frei")
            }
            if occurrence.visibility == "Private" {
                LabeledContent("Sichtbarkeit", value: occurrence.masked == true ? "Privater Termin" : "Privat, andere sehen nur „Beschäftigt“")
            }
            if entry.pending {
                Label("Noch nicht übertragen", systemImage: "arrow.up.circle").foregroundStyle(Theme.textSecondary)
            }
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
        if let description = occurrence.description, !description.isEmpty {
            Section("Notizen") { Text(description).font(Typo.body) }
        }
        if let count = occurrence.attachmentCount, count > 0 {
            CalendarAttachmentsSection(eventId: occurrence.eventId)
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
            if let address = item.address {
                LabeledContent("Adresse") { Text(address).multilineTextAlignment(.trailing) }
                if let url = MapsLink.url(address: address) {
                    Link(destination: url) { Label("Route", systemImage: "car.fill") }
                }
            }
            if let notes = item.notes, !notes.isEmpty { LabeledContent("Hinweis", value: notes) }
            ForEach(item.warnings, id: \.self) { warning in
                Label(warning, systemImage: "exclamationmark.triangle").foregroundStyle(Theme.warning)
            }
        } footer: {
            Text(item.layer == "absences" ? "Aus Urlaub und Abwesenheit, nur lesend."
                 : onMove != nil ? "Einsatz der Baustellenplanung. Änderungen gelten auch in Bauakte, Wochenplan und Disposition."
                 : "Aus der Baustellenplanung, nur lesend. Ändern in der Disposition.")
        }
        if item.layer == "planning", onMove != nil || onStaffing != nil {
            Section {
                if let onMove {
                    Button { onMove(item) } label: { Label("Verschieben", systemImage: "calendar.badge.clock") }
                        .accessibilityIdentifier("calendarMoveAssignment")
                }
                if let onStaffing {
                    Button { onStaffing(item.day) } label: { Label("Personen einteilen", systemImage: "person.badge.plus") }
                        .accessibilityIdentifier("calendarAssignmentStaffing")
                }
            }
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
    /// Kategorien zur Auswahl (aktive; eine schon gesetzte inaktive bleibt erhalten).
    var categories: [CalendarCategory] = []
    /// „Einsatz (Baustelle)“ (nur neu und mit Planungsrecht): wechselt zur Einsatzplanung mit dem gewählten Beginn.
    var planAssignment: ((Date) -> Void)? = nil
    /// Einladungen und Zusagen eingeschaltet (Einstellung des Büros); sonst sind Teilnehmer zugeordnete Personen.
    var invitationsEnabled = false
    let save: (CalendarEventDraft) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var draft: CalendarEventDraft
    @State private var error: String?
    @FocusState private var titleFocused: Bool
    @Environment(\.shotScene) private var shotScene

    init(request: CalendarEditorRequest, calendars: [CalendarInfo], categories: [CalendarCategory] = [], planAssignment: ((Date) -> Void)? = nil,
         invitationsEnabled: Bool = false, save: @escaping (CalendarEventDraft) -> Void) {
        self.request = request
        self.calendars = calendars
        self.categories = categories
        self.planAssignment = planAssignment
        self.invitationsEnabled = invitationsEnabled
        self.save = save
        _draft = State(initialValue: request.draft)
    }

    /// Art des Eintrags als Chips wie im Google Kalender (Termin, Baustelle, Abwesenheit).
    private static let kinds: [(value: String, title: String)] = [("appointment", "Termin"), ("siteVisit", "Baustelle"), ("vacation", "Abwesenheit")]
    /// Zwölf Kalenderfarben wie im Web und auf Android (alle mit heller oder dunkler Schrift nach WCAG AA lesbar).
    static let colors: [(hex: String, name: String)] = [
        ("#AA0808", "Rot"), ("#E57373", "Koralle"), ("#E76500", "Orange"), ("#F2C230", "Gelb"), ("#8D6E00", "Ocker"), ("#188918", "Grün"),
        ("#00838F", "Petrol"), ("#0064D9", "Blau"), ("#1B3B6F", "Dunkelblau"), ("#7800A4", "Violett"), ("#C0399F", "Magenta"), ("#5D6D7E", "Graphit"),
    ]

    /// Teilnehmer werden in der Weboberfläche gepflegt; Einladungen per E-Mail nur, wenn eingeschaltet.
    private var participantsText: String {
        let count = draft.participantUserIds.count + draft.externalAttendees.count
        if count > 0 { return "\(count) Teilnehmer, Pflege in der Weboberfläche" }
        return invitationsEnabled ? "Teilnehmer und Einladungen per E-Mail in der Weboberfläche" : "Teilnehmer in der Weboberfläche zuordnen"
    }

    /// Beim Bearbeiten gleich aufgeklappt, wenn dort schon etwas steht.
    private var hasMore: Bool {
        !request.isNew && (!draft.notes.isEmpty || draft.categoryId != nil || draft.color != nil || !draft.reminderMinutes.isEmpty || draft.kind == "private")
    }

    /// Farbe der gewählten Kategorie (gilt ohne eigene Farbe).
    private var categoryColor: String? {
        draft.categoryId.flatMap { id in categories.first { $0.id == id }?.color }
    }

    var body: some View {
        ScrollViewReader { proxy in
        Form {
            Section {
                FieldBox("Titel", required: true) {
                    TextField("z. B. Besprechung", text: $draft.title, axis: .vertical)
                        .lineLimit(1 ... 3)
                        .focused($titleFocused)
                        .basicsTextInput()
                        .accessibilityIdentifier("calendarTitleField")
                }
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: Space.s) {
                        ForEach(Self.kinds, id: \.value) { kind in
                            let chosen = draft.kind == kind.value || (kind.value == "appointment" && !Self.kinds.contains { $0.value == draft.kind })
                            Button { draft.kind = kind.value } label: {
                                Text(kind.title)
                                    .font(Typo.bodyStrong)
                                    .foregroundStyle(chosen ? Theme.onAccent : Theme.textPrimary)
                                    .padding(.horizontal, Space.l)
                                    .frame(minHeight: Size.minTap)
                                    .background { RoundedRectangle(cornerRadius: Radius.m, style: .continuous).fill(chosen ? Theme.accentFill : Theme.surface) }
                                    .overlay { if !chosen { RoundedRectangle(cornerRadius: Radius.m, style: .continuous).strokeBorder(Theme.fieldBorder) } }
                            }
                            .buttonStyle(.plain)
                            .accessibilityAddTraits(chosen ? .isSelected : [])
                        }
                        if let planAssignment {
                            Button { planAssignment(draft.allDay ? Calendar.current.date(bySettingHour: 7, minute: 0, second: 0, of: draft.start) ?? draft.start : draft.start) } label: {
                                Label("Einsatz (Baustelle)", systemImage: "building.2")
                                    .font(Typo.bodyStrong)
                                    .foregroundStyle(Theme.textPrimary)
                                    .padding(.horizontal, Space.l)
                                    .frame(minHeight: Size.minTap)
                                    .overlay { RoundedRectangle(cornerRadius: Radius.m, style: .continuous).strokeBorder(Theme.fieldBorder) }
                            }
                            .buttonStyle(.plain)
                            .accessibilityHint("Echten Einsatz planen: Baustelle, Mitarbeiter und Tätigkeit")
                            .accessibilityIdentifier("calendarPlanAssignment")
                        }
                    }
                }
            }
            .listRowSeparator(.hidden)
            Section {
                Toggle(isOn: $draft.allDay) { Label("Ganztägig", systemImage: "clock") }
                DatePicker("Beginn", selection: $draft.start, displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
                DatePicker("Ende", selection: $draft.end, in: draft.start..., displayedComponents: draft.allDay ? [.date] : [.date, .hourAndMinute])
                // Wiederholung direkt bei der Zeit (nicht bei einem einzelnen Termin einer Serie).
                if draft.scope != .occurrence {
                    CalendarRepeatRows(draft: $draft)
                }
            }
            Section {
                FormTextField(title: "Ort", text: $draft.location, prompt: "Adresse oder Raum", identifier: "calendarLocationField")
            }
            MoreFields("Erinnerung, Kategorie, Farbe, Notizen, Kalender", isFilled: hasMore) {
                Section {
                    if calendars.count > 1 || draft.calendarId == nil {
                        Picker(selection: $draft.calendarId) {
                            ForEach(calendars) { info in
                                Label {
                                    Text(info.name)
                                } icon: {
                                    Image(uiImage: CalendarQuickCreateView.dot("circle.fill", color: Color(hexString: info.shownColor) ?? Theme.accent))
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
                Section {
                    Label {
                        Text(participantsText)
                            .foregroundStyle(Theme.textSecondary)
                    } icon: { Image(systemName: "person.2") }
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
                    if !categories.isEmpty {
                        Picker(selection: $draft.categoryId) {
                            Text("Keine Kategorie").tag(UUID?.none)
                            ForEach(categories.filter { $0.active || $0.id == draft.categoryId }) { category in
                                Label {
                                    Text(category.name)
                                } icon: {
                                    Image(systemName: "circle.fill").foregroundStyle(Color(hexString: category.color) ?? Theme.accent)
                                }
                                .tag(Optional(category.id))
                            }
                        } label: {
                            Label("Kategorie", systemImage: "tag")
                        }
                        .accessibilityIdentifier("calendarCategoryPicker")
                    }
                    HStack(spacing: Space.s) {
                        Image(systemName: "paintpalette").foregroundStyle(Theme.textSecondary)
                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: Space.s) {
                                Button { draft.color = nil } label: {
                                    Text(categoryColor == nil ? "Kalenderfarbe" : "Farbe der Kategorie").font(Typo.meta).padding(.horizontal, Space.s).frame(minHeight: 30)
                                        .overlay { Capsule().strokeBorder(draft.color == nil ? Theme.accent : Theme.separator, lineWidth: draft.color == nil ? 2 : 1) }
                                }
                                .buttonStyle(.plain)
                                ForEach(Self.colors, id: \.hex) { color in
                                    let chosen = draft.color?.uppercased() == color.hex
                                    Button { draft.color = color.hex } label: {
                                        Circle().fill(Color(hexString: color.hex) ?? Theme.accent).frame(width: 28, height: 28)
                                            .overlay {
                                                if chosen {
                                                    Image(systemName: "checkmark").font(.caption.bold())
                                                        .foregroundStyle(CalendarContrast.prefersDarkText(color.hex) ? Color(hex: 0x1D1D1F) : .white)
                                                }
                                            }
                                    }
                                    .buttonStyle(.plain)
                                    .accessibilityLabel("Farbe \(color.name)")
                                    .accessibilityAddTraits(chosen ? .isSelected : [])
                                }
                            }
                        }
                    }
                    FormTextField(title: "Beschreibung", text: $draft.notes, prompt: "Notizen zum Termin", lines: 2 ... 8, dictation: true, identifier: "calendarNotesField")
                }
            }
            if !request.isNew, draft.scope != .series {
                Section {
                    Text(draft.scope == .occurrence ? "Änderungen gelten nur für diesen Termin der Serie."
                         : "Änderungen gelten für diesen und alle folgenden Termine der Serie.")
                        .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
            }
        }
        .task {
            // Bildschirmfoto „Benutzerdefiniert“: bis zur Zusammenfassung blättern.
            guard shotScene == "kalender-neu-benutzerdefiniert" else { return }
            try? await Task.sleep(for: .milliseconds(900))
            withAnimation { proxy.scrollTo(CalendarRepeatRows.summaryId, anchor: .bottom) }
        }
        }
        .pageTitle(request.isNew ? "Neuer Termin" : "Termin bearbeiten")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .cancellationAction) {
                Button { dismiss() } label: { Image(systemName: "xmark") }
                    .accessibilityLabel("Abbrechen")
            }
        }
        .saveBar("Speichern", id: "calendarSaveButton") {
            if let problem = draft.validate() {
                error = problem.message
            } else {
                save(draft)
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
        .onAppear { if request.isNew, shotScene == nil { titleFocused = true } }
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
    /// In der Seitenleiste (iPad): ohne Ansichten, Titel und „Fertig“.
    var embedded = false
    let setHidden: (String, Bool) -> Void
    let setFilter: (String) -> Void
    @Environment(\.dismiss) private var dismiss
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var hidden: [String: Bool] = [:]
    @State private var filter = "mine"

    var body: some View {
        if embedded {
            list
                .listStyle(.sidebar)
                .scrollContentBackground(.hidden)
        } else {
            list
                .listStyle(.insetGrouped)
                .pageTitle("Ansichten und Kalender")
                .navigationBarTitleDisplayMode(.inline)
                .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { dismiss() } } }
        }
    }

    private var list: some View {
        List {
            if !embedded {
            Section {
                // Am iPhone ohne Woche (`CalendarViewKind.available`).
                ForEach(CalendarViewKind.available(regular: sizeClass == .regular).compactMap { CalendarView.Mode(rawValue: $0.rawValue) }) { item in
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
                                HStack(spacing: Space.xs) {
                                    Text(info.name).foregroundStyle(Theme.textPrimary)
                                    if info.isPrivateCalendar {
                                        Image(systemName: "lock.fill").font(.caption).foregroundStyle(Theme.textSecondary)
                                            .accessibilityLabel("Privat, nur für Sie sichtbar")
                                    }
                                }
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
            let categories = (snapshot?.categories ?? []).filter(\.active)
            if !categories.isEmpty {
                Section {
                    ForEach(categories) { category in
                        let isHidden = hidden[category.preferenceKey] ?? category.isHidden
                        Button {
                            hidden[category.preferenceKey] = !isHidden
                            setHidden(category.preferenceKey, !isHidden)
                        } label: {
                            HStack(spacing: Space.m) {
                                Image(systemName: isHidden ? "square" : "checkmark.square.fill")
                                    .font(.title3)
                                    .foregroundStyle(Color(hexString: category.color) ?? Theme.accent)
                                Text(category.name).foregroundStyle(Theme.textPrimary)
                            }
                        }
                        .accessibilityIdentifier("calendarCategoryToggle")
                    }
                } header: {
                    Text("Kategorien")
                } footer: {
                    Text("Termine ohne Kategorie bleiben immer sichtbar. Kategorien pflegen Sie in der Weboberfläche.")
                }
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
                    Text("Die Baustellenplanung zeigt die Einsätze aus der Disposition im Kalender, farbig je Baustelle. Mit Planungsrecht planen und verschieben Sie Einsätze direkt hier. Abwesenheiten zeigen Urlaub und Krankheit.")
                }
            }
            Section {
                NavigationLink {
                    CalendarFeedsView(calendars: snapshot?.calendars ?? [], planningAvailable: snapshot?.layer("planning")?.available == true)
                } label: {
                    Label("Kalender abonnieren", systemImage: "link")
                }
                .accessibilityIdentifier("calendarFeedsLink")
            } header: {
                Text("In anderen Kalender-Apps")
            } footer: {
                Text("Abo-Adresse (iCal) für Apple Kalender, Outlook oder den Kalender auf dem Handy: nur lesend, jederzeit neu erzeugen oder widerrufen.")
            }
        }
        .onAppear {
            let current = snapshot?.layer("planning")?.filter ?? "mine"
            filter = current.hasPrefix("crew:") ? "all" : current
        }
    }
}

// MARK: Einsatz verschieben

/// Einsatz der Baustellenplanung im Kalender verschieben: Tag, Beginn und Ende. Ändert den Einsatz selbst (Bauakte,
/// Wochenplan, Disposition); gesendet über die Outbox der Planung (`PlanChange.move`).
struct CalendarAssignmentMoveView: View {
    let item: CalendarOverlayItem
    let calendar: Calendar
    let done: (PlanChange) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var day = Date.now
    @State private var hasTime = true
    @State private var start = PlanTime.date(PlanningWorkday.start)
    @State private var hasEnd = false
    @State private var end = PlanTime.date(PlanningWorkday.end)
    @State private var prepared = false

    var body: some View {
        Form {
            Section {
                Text(item.title).font(Typo.bodyStrong)
                if let subtitle = item.subtitle { Text(subtitle).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
            }
            Section {
                DatePicker("Tag", selection: $day, displayedComponents: .date)
                Toggle("Uhrzeit festlegen", isOn: $hasTime.animation())
                if hasTime {
                    DatePicker("Beginn", selection: $start, displayedComponents: .hourAndMinute)
                    Toggle("Ende festlegen", isOn: $hasEnd.animation())
                    if hasEnd { DatePicker("Ende", selection: $end, displayedComponents: .hourAndMinute) }
                }
            } footer: {
                Text("Kolonne, Mitarbeiter und Tätigkeit bleiben. Ohne Verbindung wird das Verschieben vorgemerkt.")
            }
        }
        .pageTitle("Einsatz verschieben")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
        }
        .saveBar("Verschieben", disabled: hasTime && hasEnd && PlanTime.text(end) <= PlanTime.text(start), id: "calendarMoveConfirm") {
            let target = CalendarDay.string(day, calendar: calendar)
            let begin = hasTime ? PlanTime.text(start) : nil
            let finish = hasTime && hasEnd ? PlanTime.text(end) : nil
            done(.move(id: item.id, title: item.title, day: target, crewId: nil, startTime: begin, endTime: finish, setTime: true))
        }
        .onAppear {
            guard !prepared else { return }
            prepared = true
            day = CalendarDay.date(item.day, calendar: calendar) ?? .now
            hasTime = item.startTime != nil
            if let startTime = item.startTime { start = PlanTime.date(startTime) }
            hasEnd = item.endTime != nil
            if let endTime = item.endTime { end = PlanTime.date(endTime) }
        }
    }
}
