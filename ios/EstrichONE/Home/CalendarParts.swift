import EstrichCore
import SwiftUI
import UIKit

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

/// Unter dem Monatsraster: Termine des gewählten Tages als Liste, „Tag öffnen“ wechselt in die Tagesansicht.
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
                CalendarScheduleCards(day: day, entries: CalendarDayLayout.sortedForDay(entries), privateCalendars: privateCalendars,
                                      calendar: calendar, emptyText: "Keine Termine", select: select)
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

    static func dot(_ symbol: String, color: Color) -> UIImage {
        let image = UIImage(systemName: symbol) ?? UIImage()
        return image.withTintColor(UIColor(color), renderingMode: .alwaysOriginal)
    }
    let save: (CalendarEventDraft) -> Void
    let moreOptions: (CalendarEventDraft) -> Void
    @Binding var draft: CalendarEventDraft
    @State private var error: String?
    @State private var picksBauakte = false
    /// Gewählte Bauakte (Nummer und Bauvorhaben) für die Anzeige im Formular.
    @State private var bauakteText: String?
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
                CalendarRepeatRows(draft: $draft)
            }
            if !calendars.isEmpty {
                Section {
                    Picker("Kalender", selection: $draft.calendarId) {
                        ForEach(calendars) { info in
                            Label {
                                Text(info.name)
                            } icon: {
                                // Menüs zeichnen Symbole einfarbig; als fest eingefärbtes Bild bleibt die Kalenderfarbe sichtbar.
                                Image(uiImage: Self.dot(info.isPrivateCalendar ? "lock.circle.fill" : "circle.fill",
                                                        color: Color(hexString: info.shownColor) ?? Theme.accent))
                            }
                            .tag(Optional(info.id))
                        }
                    }
                    .accessibilityIdentifier("calendarQuickCalendar")
                }
            }
            Section {
                TextField("Ort", text: $draft.location)
                    .textContentType(.fullStreetAddress)
                    .accessibilityIdentifier("calendarQuickLocation")
                HStack {
                    Button { picksBauakte = true } label: {
                        Label(bauakteText ?? "Bauakte verknüpfen", systemImage: "folder")
                            .foregroundStyle(bauakteText == nil ? Theme.accent : Theme.textPrimary)
                            .lineLimit(1)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.borderless)
                    if bauakteText != nil {
                        Button {
                            draft.bauakteId = nil
                            bauakteText = nil
                        } label: { Image(systemName: "xmark.circle.fill").foregroundStyle(Theme.textTertiary) }
                        .buttonStyle(.borderless)
                        .accessibilityLabel("Bauakte entfernen")
                    }
                }
                .accessibilityIdentifier("calendarQuickBauakte")
            } footer: {
                Text("Optional. Mit Bauakte steht der Termin auch dort.")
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
                Text("Erinnerung, Teilnehmer, Kategorie und Notizen")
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
        .largeSheet(isPresented: $picksBauakte) {
            BauakteQuickPicker(title: "Bauakte verknüpfen", todayIds: []) { bauakte in
                if let bauakte {
                    draft.bauakteId = bauakte.id
                    bauakteText = [bauakte.number, bauakte.title].compactMap { $0 }.joined(separator: " ")
                    if draft.location.trimmingCharacters(in: .whitespaces).isEmpty, let address = bauakte.addressLine { draft.location = address }
                }
                picksBauakte = false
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

// MARK: Seitenleiste (iPad)

/// Seitenleiste auf dem iPad: kleiner Monat, darunter Kalender, Kategorien und Ebenen als kompakte Zeilen mit farbigem
/// Kästchen (aufklappbar), unten „Kalender abonnieren“. Keine Liste mit Gruppenrahmen, damit sie ruhig neben dem Raster steht.
struct CalendarSidebar: View {
    let snapshot: CalendarAgenda.Snapshot?
    let selected: Date
    let marked: Set<Date>
    let calendar: Calendar
    let pick: (Date) -> Void
    let setHidden: (String, Bool) -> Void
    let setFilter: (String) -> Void
    @State private var hidden: [String: Bool] = [:]
    @State private var collapsed: Set<String> = []
    @State private var filter = "mine"

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Space.l) {
                CalendarMiniMonth(selected: selected, marked: marked, calendar: calendar, pick: pick)
                if let snapshot {
                    section("Meine Kalender") {
                        ForEach(snapshot.calendars) { info in
                            let key = info.id.uuidString.lowercased()
                            row(info.name, color: info.shownColor, hidden: hidden[key] ?? info.isHidden,
                                isPrivate: info.isPrivateCalendar) { toggle(key, hidden[key] ?? info.isHidden) }
                                .accessibilityIdentifier("calendarToggle")
                        }
                    }
                    let categories = snapshot.categories.filter(\.active)
                    if !categories.isEmpty {
                        section("Kategorien") {
                            ForEach(categories) { category in
                                row(category.name, color: category.color, hidden: hidden[category.preferenceKey] ?? category.isHidden) {
                                    toggle(category.preferenceKey, hidden[category.preferenceKey] ?? category.isHidden)
                                }
                                .accessibilityIdentifier("calendarCategoryToggle")
                            }
                        }
                    }
                    let layers = snapshot.layers.filter(\.available)
                    if !layers.isEmpty {
                        section("Ebenen") {
                            ForEach(layers) { layer in
                                let isHidden = hidden[layer.preferenceKey] ?? layer.hidden
                                row(layer.name, color: layer.color, hidden: isHidden) { toggle(layer.preferenceKey, isHidden) }
                                    .accessibilityIdentifier(layer.key == "planning" ? "calendarLayerPlanning" : "calendarLayerAbsences")
                                if layer.key == "planning", layer.canSeeAll, !isHidden {
                                    Picker("Einsätze", selection: Binding(get: { filter }, set: { value in
                                        filter = value
                                        setFilter(value)
                                    })) {
                                        Text("Meine").tag("mine")
                                        Text("Alle").tag("all")
                                    }
                                    .pickerStyle(.segmented)
                                    .padding(.leading, 32)
                                    .padding(.vertical, Space.xs)
                                }
                            }
                        }
                    }
                    NavigationLink {
                        CalendarFeedsView(calendars: snapshot.calendars, planningAvailable: snapshot.layer("planning")?.available == true)
                    } label: {
                        Label("Kalender abonnieren", systemImage: "link")
                            .font(Typo.subhead)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.vertical, Space.s)
                            .contentShape(Rectangle())
                    }
                    .foregroundStyle(Theme.accent)
                    .accessibilityIdentifier("calendarFeedsLink")
                }
            }
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.m)
        }
        .scrollIndicators(.hidden)
        .onAppear {
            let current = snapshot?.layer("planning")?.filter ?? "mine"
            filter = current.hasPrefix("crew:") ? "all" : current
        }
    }

    private func toggle(_ key: String, _ isHidden: Bool) {
        hidden[key] = !isHidden
        setHidden(key, !isHidden)
    }

    /// Abschnitt mit Überschrift zum Auf- und Zuklappen.
    private func section<Content: View>(_ title: String, @ViewBuilder content: () -> Content) -> some View {
        let open = !collapsed.contains(title)
        return VStack(alignment: .leading, spacing: 0) {
            Button {
                withAnimation(.snappy) {
                    if open { collapsed.insert(title) } else { collapsed.remove(title) }
                }
            } label: {
                HStack {
                    Text(title)
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.textPrimary)
                    Spacer()
                    Image(systemName: "chevron.down")
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(Theme.textSecondary)
                        .rotationEffect(.degrees(open ? 0 : -90))
                }
                .padding(.vertical, Space.xs)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityAddTraits(.isHeader)
            .accessibilityValue(open ? "aufgeklappt" : "zugeklappt")
            if open {
                VStack(alignment: .leading, spacing: 0) { content() }
                    .transition(.opacity)
            }
        }
    }

    /// Zeile: farbiges Kästchen (gefüllt mit Haken, wenn sichtbar), Name, Schloss für private Kalender.
    private func row(_ name: String, color: String?, hidden isHidden: Bool, isPrivate: Bool = false, action: @escaping () -> Void) -> some View {
        let tint = Color(hexString: color) ?? Theme.accent
        return Button(action: action) {
            HStack(spacing: Space.m) {
                ZStack {
                    RoundedRectangle(cornerRadius: 4, style: .continuous)
                        .fill(isHidden ? Color.clear : tint)
                    RoundedRectangle(cornerRadius: 4, style: .continuous)
                        .strokeBorder(tint, lineWidth: 2)
                    if !isHidden {
                        Image(systemName: "checkmark")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundStyle(.white)
                    }
                }
                .frame(width: 20, height: 20)
                Text(name)
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(2)
                if isPrivate {
                    Image(systemName: "lock.fill")
                        .font(.caption2)
                        .foregroundStyle(Theme.textSecondary)
                        .accessibilityLabel("Privat, nur für Sie sichtbar")
                }
                Spacer(minLength: 0)
            }
            .frame(minHeight: 36)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isHidden ? [] : .isSelected)
        .accessibilityHint("Ein- oder ausblenden")
    }
}
