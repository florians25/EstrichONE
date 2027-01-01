import EstrichCore
import SwiftUI

/// Kalender wie eine gewohnte Kalender-App: Terminübersicht (fortlaufend, nach Tagen gruppiert, die Vorgabe), Tag, 3 Tage
/// und Monat, auf dem iPad zusätzlich die Woche (am iPhone wären sieben Spalten zu schmal für lesbare Termine). Eine einzige, kompakte Kopfzeile: Monat mit aufklappbarer Monatsübersicht, Suche, Heute und Ansicht. Auf dem
/// iPad zusätzlich eine Seitenleiste mit Monatsübersicht und Kalendern.
///
/// Beim Öffnen steht immer heute da, sofort mit dem gespeicherten Stand (kein Ladebildschirm); der aktuelle Stand kommt
/// still im Hintergrund nach (dünner Ladebalken). Geladen wird monatsweise, die Terminübersicht lädt beim Scrollen nach.
/// Die zuletzt gewählte Ansicht bleibt erhalten. Anlegen, Ändern, Löschen und Zu- oder Absagen gehen über die
/// Synchronisation (`calendarEvent.save`, `.delete`, `.respond`) und erscheinen sofort, auch ohne Verbindung.
///
/// Mit Planungsrecht plant „Einsatz (Baustelle)“ einen echten Einsatz (Baustelle, Tag, Mitarbeiter, Tätigkeit), und
/// Einsätze lassen sich verschieben; beides geht über die Outbox der Planung, ohne Verbindung vorgemerkt.
struct CalendarView: View {
    enum Mode: String, CaseIterable, Identifiable {
        case agenda, day, threeDays, week, month

        var id: String { rawValue }

        var title: String {
            switch self {
            case .agenda: "Liste"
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

        var isTimeGrid: Bool { self == .day || self == .threeDays || self == .week }
    }

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.hasPadBar) private var padBar
    @Environment(\.scenePhase) private var scenePhase
    /// Zuletzt gewählte Ansicht (bleibt beim nächsten Öffnen).
    @SwiftUI.AppStorage("calendar.mode") private var storedMode = ""
    /// Seitenleiste auf dem iPad.
    @SwiftUI.AppStorage("calendar.sidebar") private var sidebarOn = true
    /// Stundenhöhe im Zeitraster (mit zwei Fingern änderbar, bleibt erhalten).
    @SwiftUI.AppStorage("calendar.hourHeight") private var hourHeight = 56.0
    /// Ganztägige Leiste im Zeitraster aufgeklappt (bleibt erhalten).
    @SwiftUI.AppStorage("calendar.allDayExpanded") private var allDayExpanded = false
    /// Verschiebung beim Wischen (Zeitraster und Monat folgen dem Finger).
    @State private var pagerOffset: CGFloat = 0
    /// Rückgängig nach dem Verschieben eines Termins.
    @State private var undo: CalendarUndo?
    @State private var chosenMode: Mode?
    /// Angezeigter Tag; beim Öffnen immer heute.
    @State private var focus = CalendarGrid.calendar.startOfDay(for: CalendarClock.now)
    /// Gewählter Tag in der Monatsansicht (dessen Termine stehen darunter).
    @State private var selectedDay = CalendarGrid.calendar.startOfDay(for: CalendarClock.now)

    /// Geladene Monate (Monatserster) mit ihrem Stand.
    @State private var pages: [Date: CalendarAgenda.Snapshot] = [:]
    @State private var loadingPages: Set<Date> = []
    /// Zusammengeführter Stand aller geladenen Monate und daraus die sichtbaren Einträge (abseits des Hauptthreads berechnet).
    @State private var snapshot: CalendarAgenda.Snapshot?
    @State private var entries: [CalendarEntry] = []
    /// Einträge je Tag (Monat und Raster lesen nur die sichtbaren Tage).
    @State private var dayIndex = CalendarDayIndex([], calendar: CalendarGrid.calendar)
    @State private var markedDays: Set<Date> = []
    /// Monate der Terminübersicht (zusammenhängend) und ihre Zeilen.
    @State private var agendaPages: ClosedRange<Date>?
    @State private var feedRows: [CalendarAgendaFeed.Row] = []
    @State private var agendaJump: CalendarAgendaJump?
    @State private var rebuildGeneration = 0
    @State private var loaded = false
    @State private var refreshing = 0
    @State private var sceneApplied = false
    @State private var swipeEdge: Edge = .trailing

    @State private var selected: CalendarEntry?
    @State private var dayList: Date?
    @State private var editor: CalendarEditorRequest?
    /// Neuer Termin im kurzen Blatt; der Platzhalter im Raster folgt Beginn und Ende.
    @State private var quickDraft: CalendarEventDraft?
    /// Höhe des kurzen Anlegens: öffnet groß, heruntergezogen halb.
    @State private var quickDetent = PresentationDetent.large
    @State private var showsFilter = false
    @State private var showsMonths = false
    @State private var showsSearch = false
    @State private var toast: BannerMessage?
    @State private var pendingIds: Set<UUID> = []
    @State private var openBauakte: UUID?
    /// Nach dem Schließen eines Blatts: Bauakte öffnen bzw. Bearbeiten beginnen.
    @State private var afterSheet: (() -> Void)?
    /// „Einsatz (Baustelle)“: Beginn für „Mitarbeiter einplanen“.
    @State private var planAt: IdentifiedDay?
    /// Einsatz verschieben (Tag und Uhrzeit).
    @State private var moving: CalendarOverlayItem?
    /// Vorgemerkte Einsätze (ohne Verbindung geplant), im Kalender als ausstehend.
    @State private var plannedOffline: [PlanningOutbox.Entry] = []
    @State private var openStaffing: String?
    /// Termin aus einer Benachrichtigung: öffnen, sobald der Stand geladen ist.
    @State private var openRequest: CalendarOpenRequest?
    /// Monate, deren Laden abgebrochen wurde (z. B. beim schnellen Wischen): beim nächsten Bedarf erneut holen.
    @State private var interruptedPages: Set<Date> = []

    /// `openEventId`: Termin aus einer Benachrichtigung öffnen (an `openDay`, sonst am nächstgelegenen Tag).
    init(openEventId: UUID? = nil, openDay: Date? = nil) {
        let day = CalendarGrid.calendar.startOfDay(for: openDay ?? CalendarClock.now)
        _focus = State(initialValue: day)
        _selectedDay = State(initialValue: day)
        _openRequest = State(initialValue: openEventId.map { CalendarOpenRequest(eventId: $0, day: openDay.map { CalendarGrid.calendar.startOfDay(for: $0) }) })
    }

    private var calendar: Calendar { CalendarGrid.calendar }
    private var mode: Mode {
        // Zuletzt gewählte Ansicht, sonst die Liste (`CalendarViewKind` im Kern). Ohne iPad-Breite (iPhone, geteilte Ansicht)
        // nie die Woche: sie wird dann zur Liste.
        let wanted = chosenMode ?? shotMode ?? Mode(rawValue: CalendarViewKind.restore(shotScene == nil ? storedMode : nil, regular: regular).rawValue) ?? .agenda
        return Mode(rawValue: (CalendarViewKind(rawValue: wanted.rawValue) ?? .agenda).shown(regular: regular).rawValue) ?? .agenda
    }
    private var regular: Bool { sizeClass == .regular }
    /// Ansichten im Menü: am iPhone ohne Woche.
    private var modes: [Mode] { CalendarViewKind.available(regular: regular).compactMap { Mode(rawValue: $0.rawValue) } }
    /// Screenshots: Ansicht sofort (nicht erst nach dem Laden).
    private var shotMode: Mode? {
        switch shotScene ?? "" {
        case "kalender-woche", "kalender-woche-gross": .week
        case "kalender-tag", "kalender-tag-gescrollt", "kalender-platzhalter": .day
        case "kalender-3tage": .threeDays
        case "kalender-monat", "kalender-monat-leer": .month
        case "kalender-liste": .agenda
        default: nil
        }
    }
    private var showsSidebar: Bool { sizeClass == .regular && sidebarOn }
    private var agenda: CalendarAgenda? { model.active?.sync.map { CalendarAgenda(store: $0.store) } }

    /// Einsätze planen und verschieben: Ebene Baustellenplanung mit Planungsrecht.
    private var canPlan: Bool { snapshot?.layer("planning")?.canPlan == true }
    private var planningOutbox: PlanningOutbox? { model.active?.sync.map { PlanningOutbox(store: $0.store) } }

    var body: some View {
        VStack(spacing: 0) {
        HStack(spacing: 0) {
            if showsSidebar {
                sidebar
                    .frame(width: 280)
                    .transition(.move(edge: .leading).combined(with: .opacity))
            }
            VStack(spacing: 0) {
                if showsMonths, !showsSidebar {
                    CalendarMiniMonth(selected: focus, marked: markedDays, calendar: calendar) { pick($0) }
                        .padding(.horizontal, Space.m)
                        .padding(.bottom, Space.s)
                        .background(Theme.surface)
                        .transition(.move(edge: .top).combined(with: .opacity))
                        .zIndex(1)
                    Divider()
                }
                if let snapshot, !snapshot.isCurrent, refreshing == 0, loadingPages.isEmpty {
                    HStack(spacing: Space.s) {
                        Label("Keine Verbindung, Stand \(snapshot.loadedAt.shortStamp)", systemImage: "icloud.slash")
                            .font(Typo.meta)
                            .foregroundStyle(Theme.textSecondary)
                        Button("Erneut versuchen") { Task { await sync() } }
                            .font(Typo.meta)
                            .accessibilityIdentifier("calendarRetry")
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, Space.xs)
                    .background(Theme.fill)
                }
                AnyView(content)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .overlay(alignment: .top) {
                        // Still im Hintergrund aktualisieren: dünner Balken statt Ladekreis über dem Inhalt.
                        if refreshing > 0, snapshot != nil { CalendarLoadingBar() }
                    }
                    .clipped()
            }
        }
        }
        .background(Theme.canvas)
        .pageTitle("Kalender")
        .appBarAdd("Neuer Termin", isActive: canAdd, action: add)
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { toolbarContent }
        .overlay(alignment: .bottomTrailing) { if sizeClass != .regular, padBar { newButton } }
        .overlay(alignment: .bottom) {
            if let undo {
                CalendarUndoBar(undo: undo) {
                    self.undo = nil
                    undo.action()
                }
                .padding(.bottom, padBar ? 84 : Space.l)
                .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .task(id: undo?.id) {
            guard undo != nil else { return }
            try? await Task.sleep(for: .seconds(6))
            withAnimation(.snappy) { undo = nil }
        }
        .fullScreenCover(isPresented: $showsSearch) {
            CalendarSearchView(snapshot: snapshot, calendar: calendar) { entry in
                afterSearch(entry)
            }
        }
        .toast($toast)
        .task { await start() }
        .task(id: neededKey) { await ensurePages(neededPages) }
        .task(id: model.active?.sync?.revision ?? 0) {
            if loaded { await refresh(relevantPages) }
        }
        .task(id: "\(loaded)|\(refreshing)|\(rebuildGeneration)|\(openRequest?.attempt ?? -1)") { await openRequested() }
        .onChange(of: scenePhase) { _, phase in
            // Zurück im Vordergrund: still aktualisieren (andere Geräte oder das Büro haben inzwischen geändert).
            if phase == .active, loaded, refreshing == 0 { Task { await refresh(relevantPages) } }
        }
        .refreshable { await sync() }
        .largeSheet(item: $selected, onDismiss: runAfterSheet) { chosen in
            // Aktuelle Fassung nach dem Neuladen (gleiche Kennung bzw. Serie und Datum); fehlt sie, bleibt die gewählte.
            let entry = CalendarSelection.current(chosen, in: entries)
            NavigationStack {
                CalendarEntryDetailView(entry: entry, snapshot: snapshot, calendar: calendar,
                                        onEdit: { scope in afterSheet = { Task { await edit(entry, scope: scope) } }; selected = nil },
                                        onDelete: { scope in Task { await delete(entry, scope: scope) }; selected = nil },
                                        onRespond: { choice in Task { await respond(entry, choice) } },
                                        onOpenBauakte: { id in afterSheet = { openBauakte = id }; selected = nil },
                                        onMove: entry.overlayItem?.editable == true && canPlan
                                            ? { item in afterSheet = { moving = item }; selected = nil } : nil,
                                        onStaffing: entry.overlayItem?.editable == true && canPlan
                                            ? { day in afterSheet = { openStaffing = day }; selected = nil } : nil,
                                        loadRepeatText: { await repeatText(entry) })
            }
            // Antippen öffnet das Detail sofort ganz (auch Einsätze und Abwesenheiten), nicht erst halb.
            .presentationDetents([.large])
        }
        .largeSheet(item: Binding(get: { dayList.map(IdentifiedDay.init) }, set: { dayList = $0?.date }), onDismiss: runAfterSheet) { day in
            NavigationStack {
                CalendarDayListView(day: day.date, entries: entries.filter { $0.touches(day: day.date, calendar: calendar) }, calendar: calendar) { entry in
                    afterSheet = { selected = entry }
                    dayList = nil
                } openDay: {
                    afterSheet = { focus = day.date; setMode(.day) }
                    dayList = nil
                }
            }
            .presentationDetents([.large])
        }
        .sheet(isPresented: Binding(get: { quickDraft != nil }, set: { if !$0 { quickDraft = nil } }), onDismiss: runAfterSheet) {
            // Keine erzwungen entpackte Bindung: Beim Schließen (Sichern, Weitere Optionen) ist der Entwurf schon leer, während
            // Felder des Blatts ihn noch lesen. Dann gilt der zuletzt gezeigte Stand statt eines Absturzes.
            if let shown = quickDraft {
                NavigationStack {
                    CalendarQuickCreateView(draft: Binding(get: { quickDraft ?? shown }, set: { value in if quickDraft != nil { quickDraft = value } }), calendars: snapshot?.writableCalendars ?? []) { value in
                        Task { await save(value) }
                    } moreOptions: { value in
                        afterSheet = { editor = CalendarEditorRequest(draft: value, isNew: true) }
                        quickDraft = nil
                    }
                }
                // Öffnet groß; heruntergezogen bleibt das Raster dahinter sichtbar.
                .presentationDetents([.medium, .large], selection: $quickDetent)
                .modifier(PageSizedSheet())
                // Raster dahinter bleibt bedienbar: Platzhalter verschieben, anderes Feld antippen.
                .presentationBackgroundInteraction(.enabled(upThrough: .medium))
            }
        }
        .largeSheet(item: $editor, onDismiss: runAfterSheet) { request in
            NavigationStack {
                CalendarEditorView(request: request, calendars: snapshot?.writableCalendars ?? [],
                                   categories: snapshot?.categories ?? [],
                                   planAssignment: canPlan && request.isNew ? { start in
                                       afterSheet = { planAssignment(at: start) }
                                       editor = nil
                                   } : nil,
                                   invitationsEnabled: snapshot?.invitationsEnabled ?? false) { draft in
                    Task { await save(draft) }
                }
            }
            .interactiveDismissDisabled()
        }
        .largeSheet(item: $planAt) { start in
            // Echter Einsatz der Baustellenplanung: dieselbe Eingabe wie „Mitarbeiter einplanen“ (Outbox, offline vorgemerkt).
            StaffingQuickSheet(initialDay: start.date, initialTime: start.date, title: "Einsatz anlegen") { message in
                planAt = nil
                if let message { toast = message }
                Task { await sync() }
            }
        }
        .largeSheet(item: $moving) { item in
            NavigationStack {
                CalendarAssignmentMoveView(item: item, calendar: calendar) { change in
                    moving = nil
                    Task { await apply(change) }
                }
            }
        }
        .navigationDestination(item: $openStaffing) { DispatchView(initialDay: CalendarDay.date($0) ?? .now) }
        .largeSheet(isPresented: $showsFilter) {
            NavigationStack {
                CalendarFilterView(snapshot: snapshot, mode: mode, setMode: { item in
                    setMode(item)
                    showsFilter = false
                }) { key, hidden in
                    Task { await setHidden(hidden, key: key) }
                } setFilter: { filter in
                    Task { await setFilter(filter) }
                }
            }
        }
        .navigationDestination(item: $openBauakte) { BauakteDetailView(bauakteId: $0) }
    }

    // MARK: Kopfzeile

    /// Eine Kopfzeile in der Navigationsleiste: Monat (antippen öffnet die Monatsübersicht), Suche, Heute und Ansicht.
    /// Der Titel „Kalender“ bleibt für Zurück und VoiceOver erhalten, steht aber nicht doppelt sichtbar da.
    @ToolbarContentBuilder
    private var toolbarContent: some ToolbarContent {
        ToolbarItem(placement: .principal) {
            Color.clear.frame(width: 1, height: 1).accessibilityHidden(true)
        }
        // iPad: alles in der blauen Kopfzeile, auch Blättern und „Neuer Termin“; über dem Kalender schwebt nichts.
        if sizeClass == .regular {
            ToolbarItemGroup(placement: .topBarLeading) {
                Button { withAnimation(.snappy) { sidebarOn.toggle() } } label: { Image(systemName: "sidebar.left") }
                    .accessibilityLabel(sidebarOn ? "Seitenleiste ausblenden" : "Seitenleiste einblenden")
                    .accessibilityIdentifier("calendarSidebarButton")
            }
            ToolbarItem(placement: .topBarLeading) { titleButton(font: .headline) }
            ToolbarItemGroup(placement: .topBarTrailing) {
                Button { move(-1) } label: { Image(systemName: "chevron.left") }
                    .accessibilityLabel("Zurück")
                    .accessibilityIdentifier("calendarPrevious")
                Button("Heute") { goToday() }
                    .accessibilityIdentifier("calendarToday")
                Button { move(1) } label: { Image(systemName: "chevron.right") }
                    .accessibilityLabel("Weiter")
                    .accessibilityIdentifier("calendarNext")
            }
            ToolbarItemGroup(placement: .topBarTrailing) {
                searchButton
                modeMenu
                if canAdd {
                    Button(action: add) { Image(systemName: "plus") }
                        .accessibilityLabel("Neuer Termin")
                        .accessibilityIdentifier("calendarNewButton")
                }
            }
        } else {
            ToolbarItem(placement: .topBarLeading) { titleButton(font: .headline) }
            ToolbarItemGroup(placement: .topBarTrailing) {
                searchButton
                Button { goToday() } label: { Image(systemName: "\(calendar.component(.day, from: CalendarClock.now)).square") }
                    .accessibilityLabel("Heute")
                    .accessibilityIdentifier("calendarToday")
                modeMenu
            }
        }
    }

    /// Zeitraum als Titel; antippen öffnet die Monatsübersicht (mit Seitenleiste blendet es diese ein).
    private func titleButton(font: Font) -> some View {
        Button {
            withAnimation(.snappy) {
                if sizeClass == .regular, !sidebarOn { sidebarOn = true } else if !showsSidebar { showsMonths.toggle() }
            }
        } label: {
            HStack(spacing: 4) {
                Text(title)
                    .font(font)
                    .lineLimit(1)
                    .minimumScaleFactor(0.7)
                    .foregroundStyle(Theme.textPrimary)
                if !showsSidebar {
                    Image(systemName: "chevron.down")
                        .font(.caption.weight(.bold))
                        .foregroundStyle(Theme.textSecondary)
                        .rotationEffect(.degrees(showsMonths ? 180 : 0))
                }
            }
            // iPhone: Die Navigationsleiste schneidet den Titel sonst links an („ezember“).
            .padding(.leading, sizeClass == .regular ? 0 : 6)
            .fixedSize(horizontal: sizeClass != .regular, vertical: false)
            // iPad: feste Breite für den längsten Zeitraum („28. Dez. bis 3. Jan. 2027“). Die Leiste misst einen Knopf nur einmal,
            // ein längerer Titel wäre sonst beidseitig abgeschnitten; beim Blättern bleibt die Kopfzeile außerdem ruhig.
            .frame(width: sizeClass == .regular ? 216 : nil)
            .dynamicTypeSize(...DynamicTypeSize.accessibility1)
        }
        .accessibilityIdentifier("calendarTitle")
        .accessibilityHint(showsSidebar ? "" : "Monatsübersicht ein- oder ausblenden")
    }

    private var searchButton: some View {
        Button { showsSearch = true } label: { Image(systemName: "magnifyingglass") }
            .accessibilityLabel("Termine suchen")
            .accessibilityIdentifier("calendarSearchButton")
    }

    /// Ansicht wählen (Liste, Tag, 3 Tage, Woche, Monat), ohne Seitenleiste auch die Auswahl der Kalender.
    private var modeMenu: some View {
        Menu {
            Picker("Ansicht", selection: Binding(get: { mode }, set: { setMode($0) })) {
                ForEach(modes) { item in
                    Label(item.title, systemImage: item.symbol).tag(item)
                }
            }
            if !showsSidebar {
                Divider()
                Button { showsFilter = true } label: {
                    Label("Kalender auswählen", systemImage: "checklist")
                }
                .accessibilityIdentifier("calendarFilterButton")
            }
        } label: {
            Image(systemName: mode.symbol)
        }
        .accessibilityLabel("Ansicht, \(mode.title)")
        .accessibilityIdentifier("calendarModeMenu")
    }

    /// Neuer Termin mit beschreibbarem Kalender, sonst (Planungsrecht) ein Einsatz.
    private var canAdd: Bool { snapshot?.writableCalendars.isEmpty == false || canPlan }

    private func add() {
        if snapshot?.writableCalendars.isEmpty == false { newEvent(at: nil) } else { planAssignment(at: nil) }
    }

    /// Schwebender Knopf „Neuer Termin“.
    @ViewBuilder
    private var newButton: some View {
        if canAdd {
            Button(action: add) {
                Image(systemName: "plus")
                    .font(.title2.weight(.semibold))
                    .foregroundStyle(Theme.onSky)
                    .frame(width: 56, height: 56)
                    .floatingBrandBackground()
            }
            .accessibilityLabel("Neuer Termin")
            .accessibilityIdentifier("calendarNewButton")
            .padding(Space.l)
        }
    }

    /// Seitenleiste (iPad): Monatsübersicht, darunter Kalender, Kategorien und Ebenen zum Ein- und Ausblenden.
    private var sidebar: some View {
        CalendarSidebar(snapshot: snapshot, selected: focus, marked: markedDays, calendar: calendar) { pick($0) } setHidden: { key, hidden in
            Task { await setHidden(hidden, key: key) }
        } setFilter: { filter in
            Task { await setFilter(filter) }
        }
        .background(Theme.surface)
        .accessibilityIdentifier("calendarSidebar")
    }

    private var titleDay: Date {
        mode.isTimeGrid ? (visibleDays.first ?? focus) : focus
    }

    private var title: String {
        let day = titleDay
        if sizeClass == .regular {
            switch mode {
            case .day:
                return day.formatted(.dateTime.weekday(.wide).day().month(.wide).year())
            case .threeDays, .week:
                guard let first = visibleDays.first, let last = visibleDays.last else { return "" }
                if calendar.isDate(first, equalTo: last, toGranularity: .month) {
                    return "\(first.formatted(.dateTime.day())). bis \(last.formatted(.dateTime.day().month(.wide).year()))"
                }
                return "\(first.formatted(.dateTime.day().month(.abbreviated))) bis \(last.formatted(.dateTime.day().month(.abbreviated).year()))"
            case .agenda, .month:
                break
            }
        }
        return calendar.isDate(day, equalTo: CalendarClock.now, toGranularity: .year)
            ? day.formatted(.dateTime.month(.wide)) : day.formatted(.dateTime.month(.wide).year())
    }

    private var visibleDays: [Date] {
        switch mode {
        case .day: [focus]
        case .threeDays: (0 ..< 3).compactMap { calendar.date(byAdding: .day, value: $0, to: focus) }
        case .week: CalendarGrid.week(of: focus, calendar: calendar)
        case .agenda, .month: []
        }
    }

    // MARK: Inhalt

    @ViewBuilder
    private var content: some View {
        if loaded, snapshot == nil, refreshing == 0, loadingPages.isEmpty {
            ContentUnavailableView {
                Label("Kalender nicht verfügbar", systemImage: "icloud.slash")
            } description: {
                Text("Der Kalender wird geladen, sobald eine Verbindung besteht. Danach bleibt er auch ohne Verbindung auf dem Gerät.")
            } actions: {
                Button("Erneut laden") { Task { await refresh(relevantPages) } }
            }
        } else if snapshot == nil {
            // Erster Start ohne gespeicherten Stand: Platzhalter in Form der Liste.
            ListSkeleton()
                .frame(maxHeight: .infinity, alignment: .top)
        } else {
            switch mode {
            case .agenda:
                CalendarAgendaList(rows: feedRows, snapshot: snapshot, calendar: calendar, jump: agendaJump) { entry in
                    open(entry)
                } reachedStart: {
                    Task { await extendAgenda(by: -1) }
                } reachedEnd: {
                    Task { await extendAgenda(by: 1) }
                } topDay: { day in
                    if !calendar.isDate(day, equalTo: focus, toGranularity: .month) { focus = day }
                }
            case .month:
                monthView
            case .day, .threeDays, .week:
                CalendarTimeGrid(days: visibleDays, step: mode == .week ? 7 : visibleDays.count, index: dayIndex, snapshot: snapshot,
                                 calendar: calendar, hourHeight: $hourHeight, pagerOffset: $pagerOffset, allDayExpanded: $allDayExpanded,
                                 placeholder: placeholder, canMove: canMove) { entry in
                    open(entry)
                } create: { start, end in
                    newEvent(at: start, end: end)
                } openDay: { day in
                    focus = day
                    setMode(.day)
                } showMore: { day in
                    showDay(day)
                } page: { direction in
                    commitMove(direction)
                } move: { entry, start, end in
                    moveEntry(entry, start: start, end: end)
                } movePlaceholder: { start, end in
                    guard var draft = quickDraft else { return }
                    draft.start = start
                    draft.end = max(end, start.addingTimeInterval(15 * 60))
                    quickDraft = draft
                }
            }
        }
    }

    /// Termin antippen: Detail öffnen. Ist das Blatt „Neuer Termin“ offen (das Raster bleibt dahinter bedienbar), schließt es
    /// zuerst; zwei Blätter gleichzeitig lassen sich nicht zeigen. Ein zweites Antippen, während das Detail erscheint, bleibt ohne Wirkung.
    private func open(_ entry: CalendarEntry) {
        let current = CalendarSelection.current(entry, in: entries)
        if quickDraft != nil {
            afterSheet = { selected = current }
            quickDraft = nil
            return
        }
        guard selected == nil, dayList == nil, editor == nil else { return }
        selected = current
    }

    /// „+N“: alle Termine des Tages (wie beim Antippen erst das Blatt „Neuer Termin“ schließen).
    private func showDay(_ day: Date) {
        if quickDraft != nil {
            afterSheet = { dayList = day }
            quickDraft = nil
            return
        }
        guard selected == nil, dayList == nil else { return }
        dayList = day
    }

    /// Platzhalter des neuen Termins im Zeitraster (nur mit Uhrzeit).
    private var placeholder: (start: Date, end: Date)? {
        guard let quickDraft, !quickDraft.allDay else { return nil }
        return (quickDraft.start, quickDraft.end)
    }

    /// Termine, die sich im Raster ziehen lassen: eigene Rechte, keine ganztägigen, nicht noch unterwegs.
    private func canMove(_ entry: CalendarEntry) -> Bool {
        guard let occurrence = entry.occurrence else { return false }
        return occurrence.canEdit && !entry.isBanner(calendar: calendar) && !entry.pending
    }

    /// Monat: Raster mit Terminzeilen (folgt beim Wischen dem Finger), darunter die Termine des gewählten Tages. Am Telefon
    /// wählt ein Tippen den Tag, ein zweites Tippen öffnet ihn; auf dem iPad öffnet ein Tippen auf einen Termin diesen.
    private var monthView: some View {
        GeometryReader { geometry in
            let compact = sizeClass != .regular
            VStack(spacing: 0) {
                CalendarPager(offset: pagerOffset, width: geometry.size.width - (compact ? 2 * Space.m : 0)) { offset in
                    let month = CalendarPaging.shift(focus, by: offset, calendar: calendar)
                    CalendarMonthGrid(month: month, index: dayIndex, snapshot: snapshot, calendar: calendar,
                                      selectedDay: offset == 0 ? selectedDay : nil, compact: compact) { entry in
                        open(entry)
                    } pickDay: { day in
                        pickMonthDay(day)
                    }
                }
                .modifier(CalendarSwipePaging(offset: $pagerOffset, width: geometry.size.width - (compact ? 2 * Space.m : 0)) { direction in commitMove(direction) })
                .frame(height: compact ? max(300, geometry.size.height * 0.58) : max(300, geometry.size.height * 0.72))
                .clipShape(RoundedRectangle(cornerRadius: compact ? Radius.l : 0, style: .continuous))
                .overlay { if compact { RoundedRectangle(cornerRadius: Radius.l, style: .continuous).strokeBorder(Theme.separator, lineWidth: 1) } }
                .padding(compact ? Space.m : 0)
                CalendarDayAgenda(day: selectedDay, entries: dayIndex.entries(on: selectedDay), snapshot: snapshot, calendar: calendar) { entry in
                    open(entry)
                } openDay: {
                    focus = selectedDay
                    setMode(.day)
                }
            }
        }
    }

    /// Tag im Monat angetippt: wählen (Termine darunter); ist er schon gewählt, öffnet er sich in der Tagesansicht. Ein Tag
    /// des Nachbarmonats blättert dorthin.
    private func pickMonthDay(_ day: Date) {
        let start = calendar.startOfDay(for: day)
        if calendar.isDate(start, inSameDayAs: selectedDay) {
            focus = start
            setMode(.day)
            return
        }
        withAnimation(.snappy) {
            selectedDay = start
            if !calendar.isDate(start, equalTo: focus, toGranularity: .month) { focus = start }
        }
    }

    private func setMode(_ item: Mode) {
        withAnimation(.snappy) { chosenMode = item }
        if shotScene == nil { storedMode = item.rawValue }
        if item == .month { selectedDay = calendar.isDate(focus, equalTo: CalendarClock.now, toGranularity: .month) ? calendar.startOfDay(for: CalendarClock.now) : focus }
        if item == .agenda { Task { await showInAgenda(focus) } }
    }

    /// Pfeile (iPad): wie Wischen, mit Einrasten auf den Nachbarzeitraum.
    private func move(_ direction: Int) {
        if mode == .agenda {
            commitMove(direction)
        } else {
            withAnimation(.snappy) { commitMove(direction) }
        }
    }

    /// Einen Zeitraum vor oder zurück (nach dem Wischen ohne Animation, der Inhalt steht schon da).
    private func commitMove(_ direction: Int) {
        swipeEdge = direction > 0 ? .trailing : .leading
        let next: Date? = switch mode {
        case .day: calendar.date(byAdding: .day, value: direction, to: focus)
        case .threeDays: calendar.date(byAdding: .day, value: 3 * direction, to: focus)
        case .week: calendar.date(byAdding: .day, value: 7 * direction, to: focus)
        case .agenda, .month: calendar.date(byAdding: .month, value: direction, to: CalendarGrid.firstOfMonth(focus, calendar: calendar))
        }
        guard let next else { return }
        let day = calendar.startOfDay(for: next)
        focus = day
        if mode == .month {
            selectedDay = calendar.isDate(day, equalTo: CalendarClock.now, toGranularity: .month) ? calendar.startOfDay(for: CalendarClock.now) : day
        }
        if mode == .agenda { Task { await showInAgenda(day) } }
    }

    /// Heute: in jeder Ansicht zurück zu heute.
    private func goToday() {
        let today = calendar.startOfDay(for: CalendarClock.now)
        swipeEdge = focus > today ? .leading : .trailing
        pick(today)
    }

    /// Tag aus der Monatsübersicht oder „Heute“: dorthin springen.
    private func pick(_ day: Date) {
        let start = calendar.startOfDay(for: day)
        withAnimation(.snappy) {
            focus = start
            selectedDay = start
            if sizeClass != .regular { showsMonths = false }
        }
        if mode == .agenda { Task { await showInAgenda(start) } }
    }

    // MARK: Laden

    /// Monate, die die aktuelle Ansicht braucht (die Übersicht lädt selbst nach).
    private var neededPages: [Date] {
        switch mode {
        case .agenda: []
        case .month:
            // Nachbarmonate gleich mit: beim Wischen steht nichts leer da.
            [0, 1, -1].map { CalendarPaging.shift(focus, by: $0, calendar: calendar) }
        case .day, .threeDays, .week:
            Array(Set(timeGridSpan.map { CalendarPaging.page(containing: $0, calendar: calendar) })).sorted()
        }
    }

    /// Erster und letzter Tag der drei gezeichneten Zeiträume (davor, aktuell, danach).
    private var timeGridSpan: [Date] {
        let step = mode == .week ? 7 : max(1, visibleDays.count)
        guard let first = visibleDays.first, let last = visibleDays.last else { return [] }
        return [calendar.date(byAdding: .day, value: -step, to: first), first, last, calendar.date(byAdding: .day, value: step, to: last)].compactMap { $0 }
    }

    private var neededKey: String { neededPages.map { CalendarDay.string($0, calendar: calendar) }.joined(separator: ",") }

    /// Beim Aktualisieren: die Monate, die gerade zu sehen sind.
    private var relevantPages: [Date] {
        guard mode == .agenda, let agendaPages else { return neededPages }
        var result: [Date] = []
        var page = agendaPages.lowerBound
        while page <= agendaPages.upperBound {
            result.append(page)
            page = CalendarPaging.shift(page, by: 1, calendar: calendar)
        }
        return result
    }

    /// Beim Öffnen: Monat von heute, danach Folge- und Vormonat (Übersicht), immer ab heute.
    private func start() async {
        // Zurück aus einer Folgeseite: Stand und Position bleiben.
        guard agendaPages == nil else { return }
        // Älterer Stand: Am iPhone gibt es keine Woche mehr, gespeichert wird dort die Liste.
        if shotScene == nil, !regular, CalendarViewKind.restore(storedMode, regular: true) == .week { storedMode = CalendarViewKind.agenda.stored }
        // Aus einer Benachrichtigung: der Tag des Termins statt heute.
        let today = calendar.startOfDay(for: focus)
        let initial = CalendarPaging.initialPages(today: today, calendar: calendar)
        if agendaPages == nil, let first = initial.min(), let last = initial.max() { agendaPages = first ... last }
        agendaJump = CalendarAgendaJump(day: today)
        await ensurePages(initial)
    }

    /// Fehlende Monate: sofort aus dem Speicher, dann still vom Server.
    private func ensurePages(_ wanted: [Date]) async {
        let missing = wanted.filter { (pages[$0] == nil || interruptedPages.contains($0)) && !loadingPages.contains($0) }
        guard !missing.isEmpty else { return }
        interruptedPages.subtract(missing)
        loadingPages.formUnion(missing)
        await loadInstant(missing)
        await rebuild()
        await refresh(missing)
        loadingPages.subtract(missing)
    }

    private func loadInstant(_ list: [Date]) async {
        guard let agenda else { return }
        for page in list where pages[page] == nil {
            let range = CalendarPaging.range(of: page, calendar: calendar)
            if let instant = await agenda.instant(from: range.from, to: range.to, calendar: calendar) { pages[page] = instant }
        }
    }

    /// Monate vom Server holen (ohne Verbindung bleibt der gespeicherte Stand).
    private func refresh(_ list: [Date]) async {
        guard let agenda else {
            loaded = true
            return
        }
        refreshing += 1
        plannedOffline = await planningOutbox?.entries() ?? []
        for (index, page) in list.enumerated() {
            // Abgebrochen (Ansicht gewechselt, weitergewischt): nicht als „keine Verbindung“ werten, später erneut laden.
            if Task.isCancelled {
                interruptedPages.formUnion(list[index...])
                break
            }
            let range = CalendarPaging.range(of: page, calendar: calendar)
            if let fresh = await agenda.load(from: range.from, to: range.to, using: model.active?.client, calendar: calendar) {
                if Task.isCancelled, !fresh.isCurrent {
                    interruptedPages.insert(page)
                    if pages[page] == nil { pages[page] = fresh }
                    continue
                }
                pages[page] = fresh
                // Erster Monat da: gleich zeigen, die übrigen kommen dazu.
                if index == 0, list.count > 1 { await rebuild() }
            }
        }
        pendingIds = await agenda.pendingEventIds()
        refreshing -= 1
        loaded = true
        await rebuild()
    }

    /// Übersicht: angrenzenden Monat laden und anhängen (höchstens zwei Jahre in jede Richtung).
    private func extendAgenda(by direction: Int) async {
        guard let range = agendaPages else { return }
        let page = CalendarPaging.shift(direction < 0 ? range.lowerBound : range.upperBound, by: direction, calendar: calendar)
        let today = CalendarPaging.page(containing: CalendarClock.now, calendar: calendar)
        guard !loadingPages.contains(page), abs(calendar.dateComponents([.month], from: today, to: page).month ?? 0) <= 24 else { return }
        loadingPages.insert(page)
        await loadInstant([page])
        if let current = agendaPages { agendaPages = min(current.lowerBound, page) ... max(current.upperBound, page) }
        await rebuild()
        await refresh([page])
        loadingPages.remove(page)
    }

    /// Übersicht zu einem Tag: Monat davor bis Monat danach laden, dann dorthin scrollen.
    private func showInAgenda(_ day: Date) async {
        let page = CalendarPaging.page(containing: day, calendar: calendar)
        if let range = agendaPages, range.contains(page) {
            agendaJump = CalendarAgendaJump(day: day)
            return
        }
        let around = [page, CalendarPaging.shift(page, by: 1, calendar: calendar), CalendarPaging.shift(page, by: -1, calendar: calendar)]
        let missing = around.filter { pages[$0] == nil && !loadingPages.contains($0) }
        loadingPages.formUnion(missing)
        await loadInstant(missing)
        agendaPages = (around.min() ?? page) ... (around.max() ?? page)
        await rebuild()
        agendaJump = CalendarAgendaJump(day: day)
        await refresh(missing)
        loadingPages.subtract(missing)
    }

    /// Einträge, Zeilen der Übersicht und markierte Tage abseits des Hauptthreads berechnen.
    private func rebuild() async {
        rebuildGeneration += 1
        let generation = rebuildGeneration
        let all = Array(pages.values)
        let pending = pendingIds
        let planned = plannedOffline
        let calendar = calendar
        let span = agendaPages.flatMap { CalendarPaging.span(of: [$0.lowerBound, $0.upperBound], calendar: calendar) }
        let today = CalendarClock.now
        let result = await Task.detached(priority: .userInitiated) { () -> CalendarBuild in
            guard let merged = CalendarPaging.merge(all) else { return CalendarBuild() }
            var list = merged.entries(calendar: calendar)
            for index in list.indices {
                if let occurrence = list[index].occurrence, pending.contains(occurrence.eventId) { list[index].pending = true }
            }
            let known = Set(list.compactMap { $0.overlayItem?.id })
            for entry in planned where entry.error == nil {
                guard case let .staffNew(id, _, title, day, activity, startTime, endTime, _, _, _) = entry.change, !known.contains(id),
                      var item = CalendarPlannedEntry.entry(id: id, title: title, day: day, activity: activity, startTime: startTime,
                                                            endTime: endTime, calendar: calendar) else { continue }
                item.pending = true
                list.append(item)
            }
            // Jede Kennung nur einmal: doppelte bringen Listen und Raster zum Absturz.
            list = CalendarEntry.unique(list)
            let rows = span.map { CalendarAgendaFeed.rows(list, from: $0.from, to: $0.to, today: today, calendar: calendar) } ?? []
            let marked = Set(list.map { calendar.startOfDay(for: $0.start) })
            return CalendarBuild(snapshot: merged, entries: list, index: CalendarDayIndex(list, calendar: calendar), rows: rows, marked: marked)
        }.value
        guard generation == rebuildGeneration else { return }
        snapshot = result.snapshot
        entries = result.entries
        dayIndex = result.index
        feedRows = result.rows
        markedDays = result.marked
        // Screenshots: Zustand herstellen, sobald der erste Stand da ist (auch aus dem Speicher), nicht erst nach dem Laden.
        if snapshot != nil { Task { await applyShotScene() } }
    }

    /// Termin aus einer Benachrichtigung öffnen: im geladenen Stand suchen, sonst beim Server nachfragen (gelöscht, nicht
    /// mehr sichtbar oder an einem anderen Tag).
    private func openRequested() async {
        guard let request = openRequest, loaded, refreshing == 0, loadingPages.isEmpty else { return }
        if let entry = CalendarFocus.entry(in: entries, eventId: request.eventId, day: request.day, calendar: calendar) {
            openRequest = nil
            pick(entry.start)
            selected = entry
            return
        }
        guard request.attempt == 0, let agenda else {
            openRequest = nil
            toast = .info("Der Termin ist im Kalender nicht zu sehen. Vielleicht ist der Kalender ausgeblendet.")
            return
        }
        let result = await agenda.lookup(request.eventId, using: model.active?.client)
        // Abgebrochen (neuer Stand kam dazwischen): der nächste Durchlauf fragt erneut.
        guard !Task.isCancelled, openRequest == request else { return }
        switch result {
        case let .found(detail):
            let day = request.day ?? LocalDateTime.date(detail.start, calendar: calendar).map { calendar.startOfDay(for: $0) } ?? focus
            openRequest = CalendarOpenRequest(eventId: request.eventId, day: day, attempt: 1)
            pick(day)
            await ensurePages(neededPages)
        case .gone:
            openRequest = nil
            toast = .info("Dieser Termin wurde gelöscht oder ist für Sie nicht mehr sichtbar.")
        case .unavailable:
            openRequest = nil
            toast = .info("Der Termin kann ohne Verbindung nicht geöffnet werden.")
        }
    }

    /// Ausstehende Änderungen senden (Termine und vorgemerkte Einsätze), dann neu laden.
    private func sync() async {
        await model.active?.sync?.run()
        if let client = model.active?.client { _ = await planningOutbox?.flush(using: client) }
        await refresh(relevantPages)
    }

    // MARK: Ändern

    /// „Einsatz (Baustelle)“: Baustelle, Mitarbeiter und Tätigkeit wählen; Tag und Uhrzeit aus dem Kalender.
    private func planAssignment(at start: Date?) {
        planAt = IdentifiedDay(date: start ?? CalendarGrid.nextSlot(on: focus, calendar: calendar))
    }

    /// Einsatz verschieben: online sofort, ohne Verbindung vorgemerkt und beim nächsten Laden gesendet.
    private func apply(_ change: PlanChange) async {
        guard let active = model.active else { return }
        do throws(APIError) {
            let result = try await active.client.apply(change)
            toast = .success("Einsatz verschoben" + (result.warnings.first.map { ". Hinweis: \($0)" } ?? ""))
        } catch {
            if error == .offline, let planningOutbox, (try? await planningOutbox.add(change)) != nil {
                toast = .info("Keine Verbindung. Verschieben vorgemerkt, wird beim nächsten Laden gesendet.")
            } else {
                toast = .error(error.serverMessage ?? error.message)
            }
        }
        await sync()
    }

    /// Neuer Termin: Entwurf im Raster und kurzes Blatt mit Titel, Zeit und Kalender; „Weitere Optionen“ öffnet das volle
    /// Formular. Ohne Ende eine Stunde.
    private func newEvent(at start: Date?, end chosenEnd: Date? = nil) {
        guard let calendarId = snapshot?.writableCalendars.first?.id else { return }
        let begin = start ?? CalendarGrid.nextSlot(on: mode == .month ? selectedDay : focus, calendar: calendar)
        let end = chosenEnd.flatMap { $0 > begin ? $0 : nil } ?? calendar.date(byAdding: .hour, value: 1, to: begin) ?? begin
        // Blatt schon offen: anderes Feld angetippt, Platzhalter springt dorthin (Eingaben bleiben).
        if var draft = quickDraft {
            draft.start = begin
            draft.end = end
            quickDraft = draft
            return
        }
        var draft = CalendarEventDraft(calendarId: calendarId, start: begin, end: end, calendar: calendar)
        // Erinnerung standardmäßig 30 Minuten vorher.
        draft.reminderMinutes = [30]
        quickDetent = .large
        quickDraft = draft
    }

    /// Termin im Raster verschoben oder in der Dauer geändert: sofort an der neuen Stelle (optimistisch), gespeichert über
    /// die Outbox. Schlägt es fehl, springt er zurück und eine Meldung erklärt warum; sonst „Rückgängig“.
    private func moveEntry(_ entry: CalendarEntry, start: Date, end: Date, isUndo: Bool = false) {
        guard let occurrence = entry.occurrence, let agenda else { return }
        let original = entry
        let moved = CalendarEntry(id: entry.id, title: entry.title, subtitle: entry.subtitle, start: start, end: end, allDay: entry.allDay,
                                  color: entry.color, source: entry.source)
        if let index = entries.firstIndex(where: { $0.id == entry.id }) {
            entries[index] = moved
            dayIndex = CalendarDayIndex(entries, calendar: calendar)
        }
        Task {
            var detail = await agenda.detail(occurrence.eventId, using: model.active?.client)
            if detail == nil, pendingIds.contains(occurrence.eventId) { detail = CalendarEventDetail(occurrence: occurrence) }
            guard let detail else {
                rollback(original)
                toast = .warning("Ohne Verbindung lässt sich dieser Termin nicht verschieben. Öffnen Sie ihn einmal mit Verbindung.")
                return
            }
            let scope: CalendarEditScope = occurrence.isRecurring ? .occurrence : .series
            var draft = CalendarEventDraft(editing: detail, occurrence: occurrence, scope: scope, calendar: calendar)
            draft.start = start
            draft.end = end
            do throws(CalendarDraftError) {
                _ = try await agenda.save(draft)
                if !isUndo, !occurrence.isRecurring {
                    withAnimation(.snappy) {
                        undo = CalendarUndo(text: "Termin verschoben auf \(start.formatted(.dateTime.weekday(.abbreviated).hour().minute()))") {
                            moveEntry(moved, start: original.start, end: original.end, isUndo: true)
                        }
                    }
                }
                await reapplyLocal()
                await sync()
            } catch {
                rollback(original)
                toast = .error(error.message)
            }
        }
    }

    private func rollback(_ entry: CalendarEntry) {
        if let index = entries.firstIndex(where: { $0.id == entry.id }) {
            withAnimation(.snappy) {
                entries[index] = entry
                dayIndex = CalendarDayIndex(entries, calendar: calendar)
            }
        }
    }

    /// Wiederholung eines Serientermins als Satz (Regel und erster Termin aus dem Termin mit allen Angaben).
    private func repeatText(_ entry: CalendarEntry) async -> String? {
        guard let occurrence = entry.occurrence, let agenda,
              let detail = await agenda.detail(occurrence.eventId, using: model.active?.client),
              let first = LocalDateTime.date(detail.start, calendar: calendar) else { return nil }
        let text = CalendarRepeat.text(detail.recurrence, start: first, calendar: calendar)
        return text.isEmpty ? nil : text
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
            quickDraft = nil
            toast = .success(model.active?.sync?.isOffline == true ? "Gespeichert, wird übertragen, sobald eine Verbindung besteht" : "Termin gespeichert")
            await reapplyLocal()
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
            await reapplyLocal()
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
            await reapplyLocal()
            await sync()
        } catch {
            toast = .error("Die Antwort konnte nicht gespeichert werden.")
        }
    }

    /// Lokale Änderungen sofort zeigen: gespeicherten Stand aller Monate mit den ungesendeten Änderungen neu lesen.
    private func reapplyLocal() async {
        guard let agenda else { return }
        for (page, current) in pages {
            let range = CalendarPaging.range(of: page, calendar: calendar)
            if let local = await agenda.instant(from: range.from, to: range.to, calendar: calendar) {
                var updated = local
                updated.isCurrent = current.isCurrent
                pages[page] = updated
            }
        }
        pendingIds = await agenda.pendingEventIds()
        await rebuild()
    }

    private func setHidden(_ hidden: Bool, key: String) async {
        await agenda?.setHidden(hidden, key: key, using: model.active?.client)
        await reapplyLocal()
    }

    private func setFilter(_ filter: String) async {
        await agenda?.setPlanningFilter(filter, using: model.active?.client)
        await reapplyLocal()
    }

    /// Suchtreffer: zum Tag springen und den Termin öffnen.
    private func afterSearch(_ entry: CalendarEntry) {
        showsSearch = false
        pick(entry.start)
        Task {
            try? await Task.sleep(for: .milliseconds(450))
            open(entry)
        }
    }

    private func runAfterSheet() {
        let action = afterSheet
        afterSheet = nil
        action?()
    }

    /// Screenshot-Modus: Ansicht, Monatsübersicht, Filter, Termin oder Formular (einmal nach dem ersten Laden).
    private func applyShotScene() async {
        guard let shotScene, shotScene.hasPrefix("kalender"), !sceneApplied else { return }
        sceneApplied = true
        switch shotScene {
        case "kalender-woche", "kalender-woche-gross": chosenMode = .week
        case "kalender-tag", "kalender-tag-gescrollt": chosenMode = .day
        case "kalender-3tage": chosenMode = .threeDays
        case "kalender-monat": chosenMode = .month
        case "kalender-monat-leer":
            // Gewählter Tag ohne Termine (erster freier Tag des Monats außer heute): leere Tagesliste unter dem Monat.
            chosenMode = .month
            let today = calendar.startOfDay(for: CalendarClock.now)
            let first = calendar.dateInterval(of: .month, for: today)?.start ?? today
            if let empty = (0 ..< 31).lazy.compactMap({ calendar.date(byAdding: .day, value: $0, to: first) }).filter({ $0 != today })
                .first(where: { day in calendar.isDate(day, equalTo: today, toGranularity: .month) && !entries.contains { $0.touches(day: day, calendar: calendar) } }) {
                selectedDay = empty
            }
        case "kalender-liste": chosenMode = .agenda
        case "kalender-filter", "kalender-menue":
            try? await Task.sleep(for: .milliseconds(400))
            showsFilter = true
        case "kalender-monate":
            withAnimation(.snappy) { showsMonths = true }
        case "kalender-suche":
            try? await Task.sleep(for: .milliseconds(400))
            showsSearch = true
        case "kalender-termin", "kalender-detail":
            try? await Task.sleep(for: .milliseconds(400))
            // Nächster Serientermin ab heute (Wiederholung unter der Zeit), sonst ein Termin mit Einladung bzw. der erste.
            let today = calendar.startOfDay(for: CalendarClock.now)
            if selected == nil {
                selected = entries.filter { $0.occurrence?.isRecurring == true && $0.start >= today }.min { $0.start < $1.start }
                    ?? entries.first { $0.occurrence?.myResponse != nil } ?? entries.first { !$0.allDay }
            }
        case "kalender-neu":
            try? await Task.sleep(for: .milliseconds(400))
            if quickDraft == nil {
                newEvent(at: CalendarGrid.nextSlot(on: CalendarClock.now, calendar: calendar))
                if let start = quickDraft?.start { quickDraft?.recurrence = CalendarRepeat.rule(of: .weekly, start: start, calendar: calendar) }
            }
        case "kalender-neu-wiederholung", "kalender-neu-benutzerdefiniert":
            // Volles Formular: Wiederholung direkt unter Beginn und Ende (Vorlage bzw. benutzerdefiniert mit Zusammenfassung).
            try? await Task.sleep(for: .milliseconds(400))
            if editor == nil, let calendarId = snapshot?.writableCalendars.first?.id {
                let start = CalendarGrid.nextSlot(on: CalendarClock.now, calendar: calendar)
                var draft = CalendarEventDraft(calendarId: calendarId, start: start, end: start.addingTimeInterval(3600), calendar: calendar)
                draft.reminderMinutes = [30]
                if shotScene == "kalender-neu-wiederholung" {
                    draft.title = "Baustellenrunde Kolonne Nord"
                    draft.recurrence = CalendarRepeat.rule(of: .workdays, start: start, calendar: calendar)
                } else {
                    draft.title = "Feuchtemessung Wohnanlage"
                    let until = calendar.date(byAdding: .month, value: 4, to: start) ?? start
                    draft.recurrence = CalendarRecurrence(frequency: "weekly", interval: 2, weekdays: ["monday", "wednesday"],
                                                          until: CalendarDay.string(until, calendar: calendar))
                }
                editor = CalendarEditorRequest(draft: draft, isNew: true)
            }
        case "kalender-platzhalter":
            chosenMode = .day
            try? await Task.sleep(for: .milliseconds(400))
            if quickDraft == nil { newEvent(at: calendar.date(bySettingHour: 16, minute: 30, second: 0, of: focus)) }
        case "kalender-einsatz":
            try? await Task.sleep(for: .milliseconds(400))
            if planAt == nil { planAssignment(at: calendar.date(bySettingHour: 7, minute: 0, second: 0, of: focus)) }
        default: break
        }
    }
}

/// Ergebnis der Berechnung abseits des Hauptthreads.
private struct CalendarBuild: Sendable {
    var snapshot: CalendarAgenda.Snapshot?
    var entries: [CalendarEntry] = []
    var index = CalendarDayIndex([], calendar: CalendarGrid.calendar)
    var rows: [CalendarAgendaFeed.Row] = []
    var marked: Set<Date> = []
}

/// „Rückgängig“ nach dem Verschieben.
struct CalendarUndo: Identifiable {
    let id = UUID()
    let text: String
    let action: @MainActor () -> Void
}

/// Leiste unten mit „Rückgängig“ (blendet nach einigen Sekunden aus).
struct CalendarUndoBar: View {
    let undo: CalendarUndo
    let perform: () -> Void

    var body: some View {
        HStack(spacing: Space.m) {
            Text(undo.text)
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
            Button("Rückgängig", action: perform)
                .font(Typo.subheadStrong)
                .tint(Theme.accent)
                .accessibilityIdentifier("calendarUndoButton")
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.m)
        .background(Capsule().fill(Theme.surface).shadow(color: .black.opacity(0.2), radius: 10, y: 4))
        .overlay { Capsule().strokeBorder(Theme.separator, lineWidth: 0.5) }
        .padding(.horizontal, Space.l)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("calendarUndoBar")
    }
}

/// Sprung in der Terminübersicht (jedes Mal neu, auch zum selben Tag).
struct CalendarAgendaJump: Equatable {
    let day: Date
    let token = UUID()
}

private struct IdentifiedDay: Identifiable {
    let date: Date
    var id: Date { date }
}

/// Vorgemerkter Einsatz (ohne Verbindung im Kalender geplant) als Eintrag der Ebene Baustellenplanung.
enum CalendarPlannedEntry {
    static func entry(id: UUID, title: String, day: String, activity: String, startTime: String?, endTime: String?, calendar: Calendar) -> CalendarEntry? {
        guard let date = CalendarDay.date(day) else { return nil }
        let midnight = calendar.startOfDay(for: date)
        func at(_ time: String) -> Date? {
            let parts = time.split(separator: ":").compactMap { Int($0) }
            return calendar.date(bySettingHour: parts.first ?? 0, minute: parts.dropFirst().first ?? 0, second: 0, of: midnight)
        }
        let start = startTime.flatMap(at) ?? midnight
        let end: Date = if let startTime, at(startTime) != nil {
            endTime.flatMap(at).flatMap { $0 > start ? $0 : nil } ?? start.addingTimeInterval(2 * 3600)
        } else {
            calendar.date(byAdding: .day, value: 1, to: midnight) ?? midnight
        }
        let item = CalendarOverlayItem(layer: "planning", id: id, title: title, subtitle: activity, day: day,
                                       start: LocalDateTime.string(start, calendar: calendar), end: LocalDateTime.string(end, calendar: calendar),
                                       allDay: startTime == nil, color: "#5D6D7E")
        return CalendarEntry(item, calendar: calendar)
    }
}

/// Formular zum Anlegen oder Ändern.
struct CalendarEditorRequest: Identifiable {
    let id = UUID()
    var draft: CalendarEventDraft
    let isNew: Bool
}

/// Uhrzeit des Kalenders (Jetzt-Linie, erste sichtbare Stunde, nächster freier Termin). Im Screenshot-Modus fest auf
/// heute 09:41, damit die Aufnahmen unabhängig von der Uhrzeit des Testrechners gleich aussehen.
enum CalendarClock {
    nonisolated(unsafe) static var fixed: Date?
    static var now: Date { fixed ?? .now }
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
        CalendarPaging.range(of: date, calendar: calendar)
    }

    static func monthDays(_ date: Date, calendar: Calendar) -> [Date] {
        let start = window(around: date, calendar: calendar).from
        return (0 ..< 42).compactMap { calendar.date(byAdding: .day, value: $0, to: start) }
    }

    /// Nächste volle Stunde (heute) bzw. 9 Uhr an einem anderen Tag.
    static func nextSlot(on day: Date, calendar: Calendar) -> Date {
        if calendar.isDate(day, inSameDayAs: CalendarClock.now) {
            let next = calendar.date(byAdding: .hour, value: 1, to: CalendarClock.now) ?? CalendarClock.now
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
    /// Karte in der zart getönten Kalenderfarbe; deckend, damit Linien des Rasters nicht durchscheinen.
    var softTint: Color { CalendarTone.soft(color) }
    /// Kräftige Schrift in der Kalenderfarbe, hell wie dunkel gut lesbar.
    var textOnTint: Color { CalendarTone.ink(color) }
    /// Einsatz der Baustellenplanung.
    var isAssignment: Bool { overlayItem?.layer == "planning" }
}

/// Farben der Termine aus der Kalenderfarbe: Fläche zart getönt, Schrift im selben Ton dunkel (hell) bzw. hell (dunkel).
enum CalendarTone {
    static func soft(_ hex: String?) -> Color { mixed(hex, light: (0xFFFFFF, 0.82), dark: (0x16213A, 0.66)) }
    static func ink(_ hex: String?) -> Color { mixed(hex, light: (0x06173A, 0.62), dark: (0xFFFFFF, 0.72)) }

    private static func mixed(_ hex: String?, light: (UInt32, CGFloat), dark: (UInt32, CGFloat)) -> Color {
        let base = UIColor(Color(hexString: hex) ?? Theme.navyLight)
        let lightColor = blend(base, UIColor(hex: light.0), light.1)
        let darkColor = blend(base, UIColor(hex: dark.0), dark.1)
        return Color(uiColor: UIColor { $0.userInterfaceStyle == .dark ? darkColor : lightColor })
    }

    private static func blend(_ color: UIColor, _ other: UIColor, _ share: CGFloat) -> UIColor {
        var (red, green, blue, alpha): (CGFloat, CGFloat, CGFloat, CGFloat) = (0, 0, 0, 0)
        var (otherRed, otherGreen, otherBlue, otherAlpha): (CGFloat, CGFloat, CGFloat, CGFloat) = (0, 0, 0, 0)
        color.getRed(&red, green: &green, blue: &blue, alpha: &alpha)
        other.getRed(&otherRed, green: &otherGreen, blue: &otherBlue, alpha: &otherAlpha)
        return UIColor(red: red + (otherRed - red) * share, green: green + (otherGreen - green) * share, blue: blue + (otherBlue - blue) * share, alpha: 1)
    }
}

/// Termin, der aus einer Benachrichtigung geöffnet werden soll.
struct CalendarOpenRequest: Equatable {
    let eventId: UUID
    let day: Date?
    var attempt = 0
}
