import EstrichCore
import SwiftUI

/// Kalender wie der Google Kalender: Terminübersicht, Tag, 3 Tage, Woche und Monat. Überschneidende Termine stehen im
/// Zeitraster nebeneinander, die Monatsansicht zeigt je Tag einige Termine und „+n weitere“. Kalender und Ebenen
/// (Baustellenplanung, Abwesenheiten) lassen sich ein- und ausblenden; das gilt auf allen Geräten des Benutzers.
///
/// Offline bleibt der zuletzt geladene Stand sichtbar. Anlegen, Ändern, Löschen und Zu- oder Absagen gehen über die
/// Synchronisation (`calendarEvent.save`, `.delete`, `.respond`) und erscheinen sofort. Erinnerungen kommen als Mitteilung.
struct CalendarView: View {
    enum Mode: String, CaseIterable, Identifiable {
        case agenda, day, threeDays, week, month

        var id: String { rawValue }

        var title: String {
            switch self {
            case .agenda: "Terminübersicht"
            case .day: "Tag"
            case .threeDays: "3 Tage"
            case .week: "Woche"
            case .month: "Monat"
            }
        }

        var symbol: String {
            switch self {
            case .agenda: "list.bullet"
            case .day: "calendar.day.timeline.left"
            case .threeDays: "rectangle.split.3x1"
            case .week: "calendar"
            case .month: "square.grid.3x3"
            }
        }
    }

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var chosenMode: Mode?
    @State private var focus = CalendarGrid.calendar.startOfDay(for: .now)

    /// Übersicht: im laufenden Monat ab heute (wie im Google Kalender), sonst ab dem Monatsersten.
    private var agendaStart: Date {
        calendar.isDate(focus, equalTo: .now, toGranularity: .month)
            ? calendar.startOfDay(for: .now) : CalendarGrid.firstOfMonth(focus, calendar: calendar)
    }
    @State private var snapshot: CalendarAgenda.Snapshot?
    @State private var loaded = false
    @State private var loading = false
    @State private var selected: CalendarEntry?
    @State private var dayList: Date?
    @State private var editor: CalendarEditorRequest?
    @State private var showsFilter = false
    @State private var showsMonths = false
    @State private var showsSearch = false
    @State private var toast: BannerMessage?
    @State private var pendingIds: Set<UUID> = []
    @State private var openBauakte: UUID?
    /// Nach dem Schließen eines Blatts: Bauakte öffnen bzw. Bearbeiten beginnen.
    @State private var afterSheet: (() -> Void)?

    private var calendar: Calendar { CalendarGrid.calendar }
    private var mode: Mode { chosenMode ?? (sizeClass == .regular ? .week : .agenda) }
    private var agenda: CalendarAgenda? { model.active?.sync.map { CalendarAgenda(store: $0.store) } }
    private var window: (from: Date, to: Date) { CalendarGrid.window(around: focus, calendar: calendar) }
    private var entries: [CalendarEntry] {
        var all = snapshot?.entries(calendar: calendar) ?? []
        for index in all.indices {
            if let occurrence = all[index].occurrence, pendingIds.contains(occurrence.eventId) { all[index].pending = true }
        }
        return all
    }

    var body: some View {
        VStack(spacing: 0) {
            header
            if let snapshot, !snapshot.isCurrent {
                Label("Keine Verbindung, Stand \(snapshot.loadedAt.shortStamp)", systemImage: "icloud.slash")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, Space.xs)
                    .background(Theme.fill)
            }
            content
                .simultaneousGesture(DragGesture(minimumDistance: 30).onEnded { value in
                    // Wischen blättert wie im Google Kalender (nicht in der Terminübersicht, die selbst scrollt).
                    guard mode != .agenda, abs(value.translation.width) > 80, abs(value.translation.width) > abs(value.translation.height) * 2 else { return }
                    withAnimation(.snappy) { move(value.translation.width < 0 ? 1 : -1) }
                })
        }
        .background(Theme.canvas)
        .overlay { if !loaded { ListSkeleton() } }
        .navigationTitle("Kalender")
        .navigationBarTitleDisplayMode(.inline)
        .overlay(alignment: .bottomTrailing) {
            // Schwebender Knopf „Neuer Termin“ wie im Google Kalender.
            if snapshot?.writableCalendars.isEmpty == false {
                Button { newEvent(at: nil) } label: {
                    Image(systemName: "plus")
                        .font(.title2.weight(.semibold))
                        .foregroundStyle(Theme.onAccent)
                        .frame(width: 58, height: 58)
                        .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Theme.accentFill))
                        .shadow(color: .black.opacity(0.25), radius: 6, y: 3)
                }
                .accessibilityLabel("Neuer Termin")
                .accessibilityIdentifier("calendarNewButton")
                .padding(Space.l)
            }
        }
        .fullScreenCover(isPresented: $showsSearch) {
            CalendarSearchView(snapshot: snapshot, calendar: calendar) { entry in
                afterSearch(entry)
            }
        }
        .toast($toast)
        .task(id: CalendarDay.string(window.from, calendar: calendar)) { await reload() }
        .task(id: model.active?.sync?.revision ?? 0) {
            if loaded { await reload() }
        }
        .refreshable { await sync() }
        .sheet(item: $selected, onDismiss: runAfterSheet) { entry in
            NavigationStack {
                CalendarEntryDetailView(entry: entry, snapshot: snapshot, calendar: calendar,
                                        onEdit: { scope in afterSheet = { Task { await edit(entry, scope: scope) } }; selected = nil },
                                        onDelete: { scope in Task { await delete(entry, scope: scope) }; selected = nil },
                                        onRespond: { choice in Task { await respond(entry, choice) } },
                                        onOpenBauakte: { id in afterSheet = { openBauakte = id }; selected = nil })
            }
            .presentationDetents([.medium, .large])
        }
        .sheet(item: Binding(get: { dayList.map(IdentifiedDay.init) }, set: { dayList = $0?.date })) { day in
            NavigationStack {
                CalendarDayListView(day: day.date, entries: entries.filter { $0.touches(day: day.date, calendar: calendar) }, calendar: calendar) { entry in
                    afterSheet = { selected = entry }
                    dayList = nil
                } openDay: {
                    afterSheet = { focus = day.date; chosenMode = .day }
                    dayList = nil
                }
            }
            .presentationDetents([.medium, .large])
        }
        .sheet(item: $editor) { request in
            NavigationStack {
                CalendarEditorView(request: request, calendars: snapshot?.writableCalendars ?? []) { draft in
                    Task { await save(draft) }
                }
            }
            .interactiveDismissDisabled()
        }
        .sheet(isPresented: $showsFilter) {
            NavigationStack {
                CalendarFilterView(snapshot: snapshot, mode: mode, setMode: { item in
                    chosenMode = item
                    showsFilter = false
                }) { key, hidden in
                    Task { await setHidden(hidden, key: key) }
                } setFilter: { filter in
                    Task { await setFilter(filter) }
                }
            }
            .presentationDetents([.medium, .large])
        }
        .navigationDestination(item: $openBauakte) { BauakteDetailView(bauakteId: $0) }
    }

    // MARK: Kopf

    /// Kopf wie im Google Kalender: Menü (Ansichten und Kalender), Monat mit Aufklapp-Pfeil (Monatsleiste), Suche,
    /// Heute mit Tageszahl. Wischen nach links oder rechts blättert.
    private var header: some View {
        VStack(spacing: Space.s) {
            HStack(spacing: Space.xs) {
                Button { showsFilter = true } label: {
                    Image(systemName: "line.3.horizontal").font(.title3).frame(width: 44, height: 44)
                }
                .accessibilityLabel("Ansichten und Kalender")
                .accessibilityIdentifier("calendarFilterButton")
                Button { withAnimation(.snappy) { showsMonths.toggle() } } label: {
                    HStack(spacing: 4) {
                        Text(title)
                            .font(.title3.weight(.semibold))
                            .lineLimit(1)
                            .minimumScaleFactor(0.8)
                            .foregroundStyle(Theme.textPrimary)
                        Image(systemName: showsMonths ? "arrowtriangle.up.fill" : "arrowtriangle.down.fill")
                            .font(.caption2)
                            .foregroundStyle(Theme.textSecondary)
                    }
                }
                .accessibilityIdentifier("calendarTitle")
                .accessibilityHint("Monatsauswahl ein- oder ausblenden")
                Spacer(minLength: Space.xs)
                if sizeClass == .regular {
                    Button { move(-1) } label: { Image(systemName: "chevron.left").frame(width: 36, height: 44) }
                        .accessibilityLabel("Zurück")
                        .accessibilityIdentifier("calendarPrevious")
                    Button { move(1) } label: { Image(systemName: "chevron.right").frame(width: 36, height: 44) }
                        .accessibilityLabel("Weiter")
                        .accessibilityIdentifier("calendarNext")
                }
                Button { showsSearch = true } label: {
                    Image(systemName: "magnifyingglass").font(.title3).frame(width: 44, height: 44)
                }
                .accessibilityLabel("Termine suchen")
                .accessibilityIdentifier("calendarSearchButton")
                Button { focus = calendar.startOfDay(for: .now) } label: {
                    Image(systemName: "\(calendar.component(.day, from: .now)).square").font(.title3).frame(width: 44, height: 44)
                }
                .accessibilityLabel("Heute")
                .accessibilityIdentifier("calendarToday")
            }
            .padding(.horizontal, Space.s)
            if showsMonths { monthStrip }
            if sizeClass == .regular {
                Picker("Ansicht", selection: Binding(get: { mode }, set: { chosenMode = $0 })) {
                    ForEach(Mode.allCases) { Text($0.title).tag($0) }
                }
                .pickerStyle(.segmented)
                .frame(maxWidth: 560)
                .padding(.horizontal, Space.m)
            }
        }
        .padding(.vertical, Space.xs)
        .background(Theme.surface)
        .overlay(alignment: .bottom) { Divider() }
    }

    /// Monatsleiste: Monate als Chips, vor dem Januar die Jahreszahl; der gewählte Monat gefüllt.
    private var monthStrip: some View {
        let first = CalendarGrid.firstOfMonth(focus, calendar: calendar)
        let months = (-6 ... 17).compactMap { calendar.date(byAdding: .month, value: $0, to: first) }
        return ScrollViewReader { proxy in
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: Space.s) {
                    ForEach(months, id: \.self) { month in
                        if calendar.component(.month, from: month) == 1 {
                            Text(month.formatted(.dateTime.year()))
                                .font(Typo.bodyStrong)
                                .foregroundStyle(Theme.textSecondary)
                        }
                        let current = calendar.isDate(month, equalTo: focus, toGranularity: .month)
                        Button {
                            focus = calendar.isDate(month, equalTo: .now, toGranularity: .month) ? calendar.startOfDay(for: .now) : month
                            withAnimation(.snappy) { showsMonths = false }
                        } label: {
                            Text(month.formatted(.dateTime.month(.abbreviated)))
                                .font(Typo.bodyStrong)
                                .lineLimit(1)
                                .fixedSize()
                                .foregroundStyle(current ? Theme.onAccent : Theme.textPrimary)
                                .padding(.horizontal, Space.m)
                                .frame(minHeight: 34)
                                .background { Capsule().fill(current ? Theme.accentFill : Color.clear) }
                                .overlay { if !current { Capsule().strokeBorder(Theme.separator, lineWidth: 1) } }
                        }
                        .buttonStyle(.plain)
                        .id(month)
                    }
                }
                .padding(.horizontal, Space.m)
            }
            .onAppear { proxy.scrollTo(first, anchor: .leading) }
        }
        .accessibilityIdentifier("calendarMonthStrip")
    }

    private var title: String {
        if sizeClass != .regular {
            return calendar.isDate(focus, equalTo: .now, toGranularity: .year)
                ? focus.formatted(.dateTime.month(.wide)) : focus.formatted(.dateTime.month(.wide).year())
        }
        switch mode {
        case .day:
            return focus.formatted(.dateTime.weekday(.wide).day().month(.wide).year())
        case .threeDays, .week:
            let days = visibleDays
            guard let first = days.first, let last = days.last else { return "" }
            if calendar.isDate(first, equalTo: last, toGranularity: .month) {
                return "\(first.formatted(.dateTime.day())). bis \(last.formatted(.dateTime.day().month(.wide).year()))"
            }
            return "\(first.formatted(.dateTime.day().month(.abbreviated))) bis \(last.formatted(.dateTime.day().month(.abbreviated).year()))"
        case .agenda, .month:
            return focus.formatted(.dateTime.month(.wide).year())
        }
    }

    private var visibleDays: [Date] {
        switch mode {
        case .day: [focus]
        case .threeDays: (0 ..< 3).compactMap { calendar.date(byAdding: .day, value: $0, to: focus) }
        case .week:
            CalendarGrid.week(of: focus, calendar: calendar)
        case .agenda, .month: []
        }
    }

    private func move(_ direction: Int) {
        let next: Date? = switch mode {
        case .day: calendar.date(byAdding: .day, value: direction, to: focus)
        case .threeDays: calendar.date(byAdding: .day, value: 3 * direction, to: focus)
        case .week: calendar.date(byAdding: .day, value: 7 * direction, to: focus)
        case .agenda, .month: calendar.date(byAdding: .month, value: direction, to: CalendarGrid.firstOfMonth(focus, calendar: calendar))
        }
        if let next { focus = calendar.startOfDay(for: next) }
    }

    // MARK: Inhalt

    @ViewBuilder
    private var content: some View {
        if loaded, snapshot == nil {
            ContentUnavailableView {
                Label("Kalender nicht verfügbar", systemImage: "icloud.slash")
            } description: {
                Text("Der Kalender wird geladen, sobald eine Verbindung besteht. Danach bleibt er auch ohne Verbindung auf dem Gerät.")
            } actions: {
                Button("Erneut laden") { Task { await reload() } }
            }
            .frame(maxHeight: .infinity)
        } else {
            switch mode {
            case .agenda:
                CalendarAgendaList(from: max(window.from, agendaStart), to: window.to, entries: entries,
                                   snapshot: snapshot, calendar: calendar) { selected = $0 } loadMore: { move(1) }
            case .month:
                CalendarMonthGrid(month: focus, entries: entries, snapshot: snapshot, calendar: calendar) { entry in
                    selected = entry
                } openDay: { day in
                    dayList = day
                }
                .dynamicTypeSize(...DynamicTypeSize.xxLarge)
            case .day, .threeDays, .week:
                CalendarTimeGrid(days: visibleDays, entries: entries, snapshot: snapshot, calendar: calendar) { entry in
                    selected = entry
                } create: { start in
                    newEvent(at: start)
                } openDay: { day in
                    focus = day
                    chosenMode = .day
                } showMore: { day in
                    dayList = day
                }
            }
        }
    }

    // MARK: Laden und Ändern

    private func reload() async {
        guard let agenda else {
            loaded = true
            return
        }
        loading = true
        let range = window
        snapshot = await agenda.load(from: range.from, to: range.to, using: model.active?.client, calendar: calendar) ?? snapshot
        pendingIds = await agenda.pendingEventIds()
        loading = false
        loaded = true
        await applyShotScene()
    }

    /// Ausstehende Änderungen senden, dann neu laden.
    private func sync() async {
        await model.active?.sync?.run()
        await reload()
    }

    private func newEvent(at start: Date?) {
        guard let calendarId = snapshot?.writableCalendars.first?.id else { return }
        let begin = start ?? CalendarGrid.nextSlot(on: focus, calendar: calendar)
        let end = calendar.date(byAdding: .hour, value: 1, to: begin) ?? begin
        var draft = CalendarEventDraft(calendarId: calendarId, start: begin, end: end, calendar: calendar)
        // Wie im Google Kalender: Erinnerung standardmäßig 30 Minuten vorher.
        draft.reminderMinutes = [30]
        editor = CalendarEditorRequest(draft: draft, isNew: true)
    }

    private func edit(_ entry: CalendarEntry, scope: CalendarEditScope) async {
        guard let occurrence = entry.occurrence, let agenda else { return }
        var detail = await agenda.detail(occurrence.eventId, using: model.active?.client)
        if detail == nil, pendingIds.contains(occurrence.eventId) { detail = CalendarEventDetail(occurrence: occurrence) }
        guard let detail else {
            toast = .warning("Ohne Verbindung lässt sich dieser Termin nicht bearbeiten. Öffnen Sie ihn einmal mit Verbindung.")
            return
        }
        editor = CalendarEditorRequest(draft: CalendarEventDraft(editing: detail, occurrence: occurrence, scope: scope, calendar: calendar), isNew: false)
    }

    private func save(_ draft: CalendarEventDraft) async {
        guard let agenda else { return }
        do {
            try await agenda.save(draft)
            editor = nil
            toast = .success(model.active?.sync?.isOffline == true ? "Gespeichert, wird übertragen, sobald eine Verbindung besteht" : "Termin gespeichert")
            await sync()
        } catch {
            toast = .error(error.message)
        }
    }

    private func delete(_ entry: CalendarEntry, scope: CalendarEditScope) async {
        guard let occurrence = entry.occurrence, let agenda else { return }
        do {
            try await agenda.delete(occurrence.eventId, occurrence: occurrence.occurrenceDate, scope: scope)
            toast = .success("Termin gelöscht")
            await sync()
        } catch {
            toast = .error("Der Termin konnte nicht gelöscht werden.")
        }
    }

    private func respond(_ entry: CalendarEntry, _ choice: CalendarResponseChoice) async {
        guard let occurrence = entry.occurrence, let agenda else { return }
        do {
            try await agenda.respond(occurrence.eventId, choice)
            toast = .success(choice == .declined ? "Abgesagt" : choice == .accepted ? "Zugesagt" : "Mit Vielleicht geantwortet")
            await sync()
        } catch {
            toast = .error("Die Antwort konnte nicht gespeichert werden.")
        }
    }

    private func setHidden(_ hidden: Bool, key: String) async {
        await agenda?.setHidden(hidden, key: key, using: model.active?.client)
        await reload()
    }

    private func setFilter(_ filter: String) async {
        await agenda?.setPlanningFilter(filter, using: model.active?.client)
        await reload()
    }

    /// Suchtreffer: zum Tag springen und den Termin öffnen.
    private func afterSearch(_ entry: CalendarEntry) {
        showsSearch = false
        focus = calendar.startOfDay(for: entry.start)
        if mode == .month { chosenMode = .day }
        Task {
            try? await Task.sleep(for: .milliseconds(450))
            selected = entry
        }
    }

    private func runAfterSheet() {
        let action = afterSheet
        afterSheet = nil
        action?()
    }

    /// Screenshot-Modus: Ansicht, Filter, Termin oder Formular.
    private func applyShotScene() async {
        guard let shotScene, shotScene.hasPrefix("kalender") else { return }
        switch shotScene {
        case "kalender-woche": chosenMode = .week
        case "kalender-tag": chosenMode = .day
        case "kalender-3tage": chosenMode = .threeDays
        case "kalender-monat": chosenMode = .month
        case "kalender-liste": chosenMode = .agenda
        case "kalender-filter", "kalender-menue":
            try? await Task.sleep(for: .milliseconds(400))
            showsFilter = true
        case "kalender-monate":
            chosenMode = .month
            showsMonths = true
        case "kalender-suche":
            try? await Task.sleep(for: .milliseconds(400))
            showsSearch = true
        case "kalender-termin":
            try? await Task.sleep(for: .milliseconds(400))
            if selected == nil { selected = entries.first { $0.occurrence?.myResponse != nil } ?? entries.first { !$0.allDay } }
        case "kalender-neu":
            try? await Task.sleep(for: .milliseconds(400))
            if editor == nil { newEvent(at: CalendarGrid.nextSlot(on: focus, calendar: calendar)) }
        default: break
        }
    }
}

private struct IdentifiedDay: Identifiable {
    let date: Date
    var id: Date { date }
}

/// Formular zum Anlegen oder Ändern.
struct CalendarEditorRequest: Identifiable {
    let id = UUID()
    var draft: CalendarEventDraft
    let isNew: Bool
}

/// Raster der Ansichten: Wochen beginnen am Montag.
enum CalendarGrid {
    static let calendar: Calendar = {
        var calendar = Calendar.current
        calendar.firstWeekday = 2
        calendar.minimumDaysInFirstWeek = 4
        return calendar
    }()

    static func firstOfMonth(_ date: Date, calendar: Calendar) -> Date {
        calendar.date(from: calendar.dateComponents([.year, .month], from: date)) ?? date
    }

    static func startOfWeek(_ date: Date, calendar: Calendar) -> Date {
        calendar.dateInterval(of: .weekOfYear, for: date)?.start ?? calendar.startOfDay(for: date)
    }

    static func week(of date: Date, calendar: Calendar) -> [Date] {
        let start = startOfWeek(date, calendar: calendar)
        return (0 ..< 7).compactMap { calendar.date(byAdding: .day, value: $0, to: start) }
    }

    /// Sechs Wochen ab dem Montag vor dem Monatsersten (Monatsraster); geladen wird immer dieser Zeitraum.
    static func window(around date: Date, calendar: Calendar) -> (from: Date, to: Date) {
        let start = startOfWeek(firstOfMonth(date, calendar: calendar), calendar: calendar)
        return (start, calendar.date(byAdding: .day, value: 41, to: start) ?? start)
    }

    static func monthDays(_ date: Date, calendar: Calendar) -> [Date] {
        let start = window(around: date, calendar: calendar).from
        return (0 ..< 42).compactMap { calendar.date(byAdding: .day, value: $0, to: start) }
    }

    /// Nächste volle Stunde (heute) bzw. 9 Uhr an einem anderen Tag.
    static func nextSlot(on day: Date, calendar: Calendar) -> Date {
        if calendar.isDateInToday(day) {
            let next = calendar.date(byAdding: .hour, value: 1, to: .now) ?? .now
            return calendar.date(bySetting: .minute, value: 0, of: next) ?? next
        }
        return calendar.date(bySettingHour: 9, minute: 0, second: 0, of: day) ?? day
    }

    static func timeText(_ entry: CalendarEntry, on day: Date? = nil, calendar: Calendar) -> String {
        if entry.allDay { return "Ganztägig" }
        let start = entry.start.formatted(date: .omitted, time: .shortened)
        let end = entry.end.formatted(date: .omitted, time: .shortened)
        if let day, entry.isBanner(calendar: calendar) {
            if calendar.isDate(entry.start, inSameDayAs: day) { return "ab \(start)" }
            if calendar.isDate(entry.end, inSameDayAs: day) { return "bis \(end)" }
            return "Ganztägig"
        }
        return "\(start) bis \(end)"
    }
}

extension CalendarEntry {
    var tint: Color { Color(hexString: color) ?? Theme.accent }
    /// Schrift auf der Kalenderfarbe: dunkel oder weiß, je nachdem, was nach WCAG besser lesbar ist.
    var textOnTint: Color { CalendarContrast.prefersDarkText(color) ? Color(hex: 0x1D1D1F) : .white }
}
