import CoreLocation
import EstrichCore
import SwiftUI

/// „Heute“, der Arbeitsplatz für den Tag, als Liste im Stil der Systemapps: oben Datum und Begrüßung als großer Titel mit dem
/// Abgleich, darunter Mitteilungen und Störungen als je eine Zeile (für Planer die Disposition des Tages). Dann „Meine Einsätze
/// heute“ aus der Tagesbesetzung (Personen sind nicht fest einer Kolonne zugeordnet) in zeitlicher Reihenfolge als kompakte
/// Zeilen (Uhrzeit, Bauvorhaben, Adresse, Tätigkeit mit kleinen Symbolen); der laufende bzw. nächste Einsatz zeigt darunter
/// Route, Anrufen, Chat, Ankunft und Abschluss sowie Hinweise der Disposition. Alles Weitere steht in der Bauakte. Danach „Nächste Einsätze“, für Planung und
/// Bauleitung alle Einsätze des Tages mit Besetzung, „Hinweise“ (offene Mängel und Aufgaben, Freigaben, Stundenzettel,
/// Material, Benachrichtigungen), Planung und zuletzt geöffnet. Weitere Aktionen stehen im
/// Kontextmenü, beim Wischen und oben rechts. Auf dem iPad zweispaltig: links die Liste, rechts die gewählte Seite.
/// Lokale Daten erscheinen sofort, frische Planung kommt im Hintergrund dazu.
struct HomeView: View {
    /// Öffnet den Reiter „Chat“ (mit Unterhaltung bzw. der Liste).
    var openChat: (UUID?) -> Void = { _ in }
    /// Wechselt den Reiter (Startkacheln auf dem iPad).
    var openTab: (MainTabView.Tab) -> Void = { _ in }

    @Environment(AppModel.self) private var model
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.shotScene) private var shotScene
    @Environment(\.dynamicTypeSize) private var typeSize
    @State private var path: [HomeRoute] = []
    /// iPad: in der rechten Spalte gezeigte Seite.
    @State private var selection: HomeRoute?
    @State private var columns = NavigationSplitViewVisibility.all
    /// iPad: gemessene Breite der Split-Ansicht (`SplitColumns`): zu schmal für beide Spalten zeigt nach der Auswahl nur den Inhalt.
    @State private var splitWidth: CGFloat = 0
    @State private var planning: MyPlanning.Snapshot?
    @State private var dispatch: DispatchData.Day?
    /// Recht zur Planung (`planning.manage`, zuletzt bekannter Stand): „Disposition heute“ oben statt „Wer fährt wohin“ unten.
    @State private var canPlan = false
    /// „Mitarbeiter einplanen“ (Planer): Personen in wenigen Tipps auf eine Baustelle planen.
    @State private var quickStaffing = false
    /// „Vorlesen“ in der Einfachen Ansicht; endet beim Verlassen der Seite, nicht beim Blättern.
    @State private var reader = ReadAloud()
    /// Tagesplan für „Disposition heute“ (nur Planer).
    @State private var todayPlan: DayPlan?
    @State private var todayPlanLoaded = false
    @State private var items: [WorkItem] = []
    @State private var recent: [Bauakte] = []
    @State private var bauakten: [UUID: Bauakte] = [:]
    @State private var loaded = false
    @State private var cameraFor: Bauakte?
    /// Kachel „Neue Baustelle“: geführtes Anlegen; danach öffnet die Bauakte (auf Wunsch mit Kamera oder Anlageprotokoll).
    @State private var creatingSite = false
    @State private var inspectFor: Bauakte?
    @State private var diaryFor: Bauakte?
    @State private var defectFor: Bauakte?
    /// Materialbedarf im Vollbild (aus dem Einsatz oder nach „Material anfordern“ mit Baustellenauswahl).
    @State private var materialFor: Bauakte?
    @State private var pickingMaterialSite = false
    @State private var materialTodayIds: [UUID] = []
    /// Offene Materialpositionen der heutigen Baustellen (lokal bzw. zuletzt geladen) und die Baustelle mit den meisten.
    @State private var openMaterial = 0
    @State private var materialSiteId: UUID?
    /// Stundenzettel, die auf mich warten (online).
    @State private var waitingTimesheets = 0
    /// Rechte (zuletzt bekannter Stand) für „Material anfordern“ und „Stundenzettel“.
    @State private var permissions: Set<String> = []
    /// Heute festgehaltene Ankunft und Abschluss je Baustelle (auf dem Gerät gemerkt).
    @State private var visits: [UUID: SiteVisit] = [:]
    /// Vorschlag, Ankunft bzw. Abschluss als Eintrag im Bautagebuch festzuhalten.
    @State private var visitProposal: VisitProposal?
    @State private var toast: BannerMessage?
    @State private var push = PushCenter.shared
    /// Baustellenbedingungen und Chat der heutigen Baustellen.
    @State private var extras: [UUID: TodaySiteExtras] = [:]
    /// „Noch zu tun“ aus dem neuesten Tagesbericht der heutigen Baustellen.
    @State private var openTasks: [UUID: DiaryEntry] = [:]
    /// Offene Urlaubsanträge, über die man entscheiden darf (online).
    @State private var pendingApprovals = 0
    /// Uhr für „Jetzt“/„in 2 Std.“ (minütlich; im Screenshot-Modus fest 9:41).
    @State private var now = Date.now
    /// Zuletzt bekannter Standort (nur wenn schon erlaubt) für die Entfernung.
    @State private var here: CLLocation?
    /// Wetter von heute an der Baustelle bzw. am Lager (nur mit Verbindung).
    @State private var weather: WeatherToday?
    @Environment(\.openURL) private var openURL

    /// iPad in voller Breite: zwei Spalten (bei sehr großer Schrift bleibt es bei einer Spalte).
    /// Kalender in der Kopfzeile: Modul an und „Kalender nutzen“ (bei älteren Rollen „Planung sehen“), wie unter „Mehr“.
    private var showsCalendar: Bool {
        modules.isOn(AppModules.calendar) && (permissions.contains("calendar.read") || permissions.contains("planning.read"))
    }

    private var isSplit: Bool { sizeClass == .regular && !typeSize.isAccessibilitySize }

    /// Module der Suite (zuletzt bekannter Stand; ohne Angabe alles an).
    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }

    private var jobs: [TodayJob] {
        TodayJob.make(assignments: planning?.assignments(on: CalendarDay.string(.now)) ?? [], board: dispatch?.board, bauakten: bauakten,
                      me: model.active?.user.id)
    }

    /// Eigene Einplanungen auf interne Bereiche heute (z. B. VERW Bürozeit).
    private var internalToday: [InternalSlot] { planning?.internalSlots(on: CalendarDay.string(.now)) ?? [] }

    /// „Ihr Tag“ aus den Einsätzen, der Disposition und den Flächen der Baustellen.
    private var overview: TodayOverview {
        let list = jobs
        let areas = Dictionary(list.compactMap { job in bauakten[job.bauakteId]?.project.totalArea.map { (job.bauakteId, $0) } },
                               uniquingKeysWith: { first, _ in first })
        return TodayOverview.make(jobs: list.map { TodayOverview.Job(bauakteId: $0.bauakteId, start: $0.startText, crewName: $0.crewName,
                                                                     people: $0.people, resources: $0.resources) },
                                  board: dispatch?.board, areas: areas)
    }

    private func phase(of job: TodayJob) -> TodayGlance.Phase {
        TodayGlance.phase(start: job.startText, end: job.endText, now: now)
    }

    /// Ausgeklappter Einsatz: der laufende, sonst der nächste, sonst der letzte des Tages.
    private func focusJob(in list: [TodayJob]) -> TodayJob? {
        TodayGlance.focusIndex(list.map(phase(of:))).map { list[$0] }
    }

    private var chatAvailable: Bool { model.active?.sync?.chat?.isAvailable ?? false }

    /// „Material anfordern“: Modul „Bestellungen“ und Recht `materials.request` bzw. `materials.manage`.
    private var requestsMaterial: Bool { MaterialAccess(modules: modules, permissions: permissions).offersRequest }

    private var timesheetAccess: TimesheetAccess { TimesheetAccess(modules: modules, permissions: permissions) }

    private func distance(to job: TodayJob) -> String? {
        guard let here, let latitude = job.latitude, let longitude = job.longitude else { return nil }
        return TodayGlance.distanceText(meters: TodayGlance.distance(fromLatitude: here.coordinate.latitude, longitude: here.coordinate.longitude,
                                                                     toLatitude: latitude, longitude: longitude))
    }

    /// Nächste eigene Einsätze nach heute (aus der Tagesbesetzung, geladen sind die nächsten Tage).
    private var upcoming: [Assignment] {
        TodayStaffing.upcoming(planning?.range.assignments ?? [], after: CalendarDay.string(.now))
    }

    private var weekCount: Int {
        let today = CalendarDay.string(.now)
        return planning?.range.assignments.filter { $0.day >= today }.count ?? 0
    }

    private var greeting: (salutation: String, name: String?) {
        TodayHints.greeting(name: model.active?.user.displayName ?? "", hour: Calendar.current.component(.hour, from: now))
    }

    var body: some View {
        Group {
            if isSplit {
                NavigationSplitView(columnVisibility: $columns) {
                    sidebar
                        .navigationSplitViewColumnWidth(min: 340, ideal: SplitColumns.listWidth, max: 460)
                } detail: {
                    NavigationStack(path: $path) {
                        detailRoot
                            .navigationDestination(for: HomeRoute.self) { route in destination(route) }
                    }
                    .id(selection)
                }
                .navigationSplitViewStyle(.balanced)
                .splitColumns($columns, width: $splitWidth, selection: selection)
                .onChange(of: selection) { path = [] }
            } else {
                NavigationStack(path: $path) {
                    sidebar
                        .navigationDestination(for: HomeRoute.self) { route in destination(route) }
                }
            }
        }
        .task(id: model.active?.sync?.revision) { await reload() }
        .task(id: shotScene) {
            // Uhr für „Jetzt“/„in 2 Std.“: minütlich; für Screenshots fest 9:41 (wie die Statusleiste).
            while !Task.isCancelled {
                now = shotScene == nil ? .now : (Calendar.current.date(bySettingHour: 9, minute: 41, second: 0, of: .now) ?? .now)
                try? await Task.sleep(for: .seconds(60))
            }
        }
        .task(id: "\(loaded)|\(isSplit)|\(model.active?.sync?.lastOutcome == nil)|\(SplitColumns.fitsSideBySide(width: splitWidth))") {
            // iPad: rechts gleich die Bauakte des laufenden bzw. nächsten Einsatzes zeigen, erst nach dem ersten Abgleich
            // (sonst lädt die Bauakte bei jedem Zwischenstand des Abgleichs mit).
            // Nur wenn Liste und Bauakte nebeneinander passen; hochkant bliebe sonst nur die Bauakte und „Heute“ wäre verdeckt.
            guard loaded, isSplit, selection == nil, model.active?.sync?.lastOutcome != nil, SplitColumns.fitsSideBySide(width: splitWidth),
                  let focus = focusJob(in: jobs) else { return }
            selection = .bauakte(focus.bauakteId)
        }
        .fullScreenCover(item: $cameraFor) { bauakte in
            CameraView(bauakte: bauakte) { count in
                cameraFor = nil
                if count > 0 { toast = count == 1 ? "Foto gespeichert" : "\(count) Fotos gespeichert" }
            }
        }
        .sheet(isPresented: $creatingSite) {
            NewBauakteView { id, next in
                creatingSite = false
                show(.bauakte(id))
                guard next.followUp != .open else { return }
                Task {
                    // Erst wenn das Anlageblatt geschlossen ist, Kamera bzw. Protokoll öffnen.
                    try? await Task.sleep(for: .milliseconds(600))
                    let created = try? await model.active?.service?.bauakte(id)
                    if next.followUp == .photo { cameraFor = created } else { inspectFor = created }
                }
            }
        }
        .sheet(item: $inspectFor) { bauakte in
            InspectionEntryView(bauakte: bauakte) { inspectFor = nil }
        }
        .sheet(item: $diaryFor) { bauakte in
            NewDiaryEntryView(bauakteId: bauakte.id) { diaryFor = nil }
        }
        .sheet(item: $defectFor) { bauakte in
            NewWorkItemView(bauakteId: bauakte.id, initialKind: .defect) { defectFor = nil }
        }
        .fullScreenCover(item: $materialFor) { bauakte in
            MaterialRequestScreen(bauakte: bauakte) { materialFor = nil }
        }
        .sheet(isPresented: $pickingMaterialSite) {
            BauakteQuickPicker(task: .material, todayIds: materialTodayIds) { bauakte in
                pickingMaterialSite = false
                guard let bauakte else { return }
                Task {
                    // Erst wenn die Auswahl geschlossen ist, die Ansicht öffnen.
                    try? await Task.sleep(for: .milliseconds(450))
                    materialFor = bauakte
                }
            }
        }
        .sheet(isPresented: $quickStaffing) {
            StaffingQuickSheet { message in
                quickStaffing = false
                guard let message else { return }
                toast = message
                Task { await reload() }
            }
        }
        .confirmationDialog(visitProposal?.title ?? "", isPresented: Binding(get: { visitProposal != nil }, set: { if !$0 { visitProposal = nil } }),
                            titleVisibility: .visible, presenting: visitProposal) { proposal in
            Button("Im Bautagebuch festhalten") { Task { await log(proposal) } }
                .accessibilityIdentifier("confirmVisitButton")
            Button("Abbrechen", role: .cancel) {}
        } message: { proposal in
            Text("\(proposal.siteTitle): Die Uhrzeit wird als Eintrag im Bautagebuch gespeichert und mit der Bauakte übertragen.")
        }
        .toast($toast)
    }

    /// Die Liste „Heute“ (iPhone ganzseitig, iPad linke Spalte).
    private var sidebar: some View {
        ScrollViewReader { proxy in
            Group {
                if isSplit {
                    List(selection: $selection) { listContent }
                } else {
                    List { listContent }
                }
            }
            .listStyle(.insetGrouped)
            .task(id: loaded) {
                // Screenshot-Modus: „…-unten“ zeigt den unteren Teil, „heute-einfach-mitte“ die Knöpfe für die Arbeit.
                guard loaded, let shotScene else { return }
                try? await Task.sleep(for: .milliseconds(300))
                switch shotScene {
                case "heute-unten", "heute-einfach-unten": proxy.scrollTo("bottom", anchor: .bottom)
                case "heute-einfach-mitte": proxy.scrollTo("simple-work", anchor: .top)
                default: break
                }
            }
        }
        .onDisappear { reader.stop() }
        .navigationTitle("Heute")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            // Sichtbar: Kalender (ein Tipp vom Start) und Benachrichtigungen; Abgleich, Material und Teams im Menü „…“.
            ToolbarItem(placement: .primaryAction) { moreMenu }
            if showsCalendar {
                ToolbarItem(placement: .primaryAction) {
                    Button { show(.calendar) } label: { Image(systemName: "calendar") }
                        .accessibilityLabel("Kalender")
                        .accessibilityIdentifier("homeCalendarButton")
                }
            }
            ToolbarItem(placement: .primaryAction) {
                NotificationBell(count: shotScene == "heute-glocke" ? 128 : push.unreadCount) { show(.inbox) }
            }
        }
        .rootToolbar(showsMaintenance: false)
        .refreshable {
            await model.active?.sync?.run()
            await reload()
        }
    }

    @ViewBuilder
    private var listContent: some View {
        headerSection
        if simple {
            simpleContent
        } else {
            fullContent
        }
        Color.clear.frame(height: 1)
            .listRowBackground(Color.clear)
            .listRowInsets(EdgeInsets())
            .id("bottom")
    }

    @ViewBuilder
    private var fullContent: some View {
        offerSection
        if modules.isOn(AppModules.planning) {
            jobsSection
            internalSection
            upcomingSection
        }
        recentSection
        // Weiteres zum Tag steht unten und kleiner: Übersicht für die Planung, Hinweise, Abwesende.
        Group {
            dayInfoSection
            hintsSection
            planningSection
            if modules.isOn(AppModules.planning), canPlan { staffingSection }
        }
        .dynamicTypeSize(minorTypeSize)
    }

    /// Zwei Stufen kleiner als am Gerät eingestellt; bei großer Bedienungshilfen-Schrift unverändert.
    private var minorTypeSize: DynamicTypeSize {
        let all = DynamicTypeSize.allCases
        guard !typeSize.isAccessibilitySize, let index = all.firstIndex(of: typeSize) else { return typeSize }
        return all[max(index - 2, 0)]
    }

    // MARK: Einfache Ansicht

    /// Große Schrift und auf „Heute“ nur das Nötige (Mehr › Einfache Ansicht).
    private var simple: Bool {
        SimpleMode.shared.isOn(model.active?.user.id) || shotScene?.hasPrefix("heute-einfach") == true
    }

    @ViewBuilder
    private var offerSection: some View {
        let user = model.active?.user.id
        if shotScene == nil, !model.isDemo, SimpleMode.shared.isUnanswered(user) {
            Section {
                SimpleViewOffer { SimpleMode.shared.set(true, for: user) } decline: { SimpleMode.shared.answer(user) }
            }
            .accessibilityIdentifier("simpleViewOffer")
        }
    }

    /// Der laufende bzw. nächste Einsatz groß, weitere Einsätze als Zeilen, Hinweise nur bei Bedarf, dann Kacheln und Büro.
    @ViewBuilder
    private var simpleContent: some View {
        let allowed = StartTile.available(modules: modules, permissions: permissions, chatAvailable: chatAvailable)
        let list = modules.isOn(AppModules.planning) ? jobs : []
        let focus = focusJob(in: list)
        if let focus {
            Section("Meine Baustelle heute") {
                SimpleJobRows(job: focus, canCapture: bauakten[focus.bauakteId] != nil, allowed: allowed,
                              openTasks: DiaryJournal.clean(openTasks[focus.bauakteId]?.journal.openTasks), reader: reader) { perform($0, for: focus) }
            }
            if list.count > 1 {
                Section("Weitere Einsätze heute") {
                    ForEach(list.filter { $0.id != focus.id }) { jobRow($0) }
                }
            }
            if modules.isOn(AppModules.planning) { internalSection }
        } else if modules.isOn(AppModules.planning) {
            jobsSection
            internalSection
        }
        hintsSection
        Section {
            StartTilesGrid(tiles: allowed.filter { tile in
                switch tile {
                case .jobs, .bauakten, .chat, .calendar, .newSite: true
                // Mit Einsatz stehen Foto, Tagesbericht und Material schon als große Knöpfe an der Baustelle.
                case .photo, .diary, .material: focus == nil
                case .customers: false
                }
            }, minimum: 130) { openTile($0) }
                .listRowBackground(Color.clear)
                .listRowInsets(EdgeInsets(top: Space.xs, leading: 0, bottom: Space.xs, trailing: 0))
            if let url = ContactLink.phone(SimpleMode.shared.officePhone) {
                BigButton(title: "Büro anrufen", symbol: "phone.fill") { openURL(url) }
                    .accessibilityIdentifier("simpleOffice")
                    .listRowBackground(Color.clear)
                    .listRowInsets(EdgeInsets(top: Space.xs, leading: 0, bottom: Space.xs, trailing: 0))
            }
            Button("Zur normalen Ansicht") { SimpleMode.shared.set(false, for: model.active?.user.id) }
                .buttonStyle(.borderless)
                .frame(maxWidth: .infinity, minHeight: 44)
                .listRowBackground(Color.clear)
                .accessibilityIdentifier("simpleViewLeave")
        }
        .listRowSeparator(.hidden)
    }

    // MARK: Startkacheln

    /// Große Kacheln für die Hauptbereiche (nur mit Modul und Recht); in der einfachen Ansicht stehen sie unter dem Einsatz.
    private var startTiles: [StartTile] {
        guard !simple else { return [] }
        return StartTile.available(modules: modules, permissions: permissions, chatAvailable: chatAvailable)
    }

    @ViewBuilder
    private var startRow: some View {
        let tiles = startTiles
        if !tiles.isEmpty {
            StartTilesGrid(tiles: tiles, wide: UIDevice.current.userInterfaceIdiom == .phone) { openTile($0) }
                .listRowBackground(Color.clear)
                .listRowSeparator(.hidden)
                .listRowInsets(EdgeInsets(top: Space.xs, leading: 0, bottom: Space.m, trailing: 0))
        }
    }

    private func openTile(_ tile: StartTile) {
        switch tile {
        case .jobs: show(.week)
        case .bauakten: openTab(.bauakten)
        case .customers: openTab(.customers)
        case .chat: openChat(nil)
        case .calendar: show(.calendar)
        case .newSite: creatingSite = true
        // Foto, Tagesbericht und Material fragen immer zuerst nach der Baustelle (heutige Einsätze stehen oben).
        case .photo: QuickActionCenter.shared.ask(.photo)
        case .diary: QuickActionCenter.shared.ask(.diary)
        case .material:
            Task {
                materialTodayIds = await TodayContext.bauakteIds(model: model)
                pickingMaterialSite = true
            }
        }
    }

    /// iPad, rechte Spalte ohne Auswahl.
    @ViewBuilder
    private var detailRoot: some View {
        if let selection {
            destination(selection)
        } else {
            ContentUnavailableView("Nichts ausgewählt", systemImage: "sidebar.left",
                                   description: Text("Wählen Sie links einen Einsatz oder eine Liste."))
        }
    }

    @ViewBuilder
    private func destination(_ route: HomeRoute) -> some View {
        switch route {
        case let .bauakte(id): BauakteDetailView(bauakteId: id)
        case .tasks: MyTasksView()
        case .week: MyWeekView()
        case .sync: if let sync = model.active?.sync { SyncView(sync: sync) }
        case .dispatch: DispatchView()
        case .inbox: NotificationInboxView()
        case .chat: ChatListView()
        case .approvals: AbsenceOverviewView(opensApprovals: true)
        case .timesheets: TimesheetListView()
        case let .staffing(day): StaffingPlanView(initialDay: day)
        case .calendar: CalendarView()
        }
    }

    /// Seite öffnen: auf dem iPad rechts, auf dem iPhone als nächste Seite.
    private func show(_ route: HomeRoute) {
        if isSplit {
            selection = route
        } else {
            path.append(route)
        }
    }

    // MARK: Kopf: Datum, Begrüßung, Mitteilungen

    /// Datum und Begrüßung als großer Titel mit dem Abgleich; darunter Mitteilungen bzw. Störungen als je eine Zeile.
    /// Ohne Mitteilungen bleibt nur der Titel (keine leere Fläche).
    private var headerSection: some View {
        Section {
            // Suche und große Kacheln ganz oben, direkt unter der Begrüßung.
            if !simple { searchRow }
            startRow
            statusRows
        } header: {
            VStack(alignment: .leading, spacing: 2) {
                Text(Date.now.formatted(.dateTime.weekday(.wide).day().month(.wide)))
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(.secondary)
                    .textCase(.uppercase)
                    .accessibilityIdentifier("todayDate")
                // Gruß und Name immer in zwei Zeilen: „Guten Tag,“ und darunter „M. Huber“.
                // Das Wetter steht rechts daneben, damit das Datum auch in der schmalen Spalte des iPads in eine Zeile passt.
                // Bei großer Bedienungshilfen-Schrift steht es darunter.
                let stacked = typeSize.isAccessibilitySize
                let layout = stacked ? AnyLayout(VStackLayout(alignment: .leading, spacing: 2)) : AnyLayout(HStackLayout(alignment: .top, spacing: Space.s))
                layout {
                    VStack(alignment: .leading, spacing: 0) {
                        let greeting = greeting
                        Text(greeting.salutation).font(greeting.name == nil ? .largeTitle.bold() : .title2.weight(.semibold))
                            .lineLimit(greeting.name == nil ? 2 : 1)
                            .minimumScaleFactor(0.6)
                        if let name = greeting.name {
                            Text(name).font(.largeTitle.bold()).lineLimit(1).minimumScaleFactor(0.6)
                        }
                    }
                    .foregroundStyle(Color.primary)
                    .accessibilityElement(children: .combine)
                    .accessibilityAddTraits(.isHeader)
                    .accessibilityIdentifier("todayGreeting")
                    if !stacked { Spacer(minLength: 0) }
                    weatherLabel
                        .padding(.top, Space.xs)
                }
                syncHint
                    .padding(.top, 2)
            }
            .textCase(nil)
            .padding(.bottom, Space.xs)
            .listRowInsets(EdgeInsets(top: 0, leading: 4, bottom: 0, trailing: 0))
        }
    }

    /// Wetter klein rechts neben der Begrüßung: Symbol und Temperatur, darunter Spanne und Regen.
    @ViewBuilder
    private var weatherLabel: some View {
        if let weather {
            VStack(alignment: .trailing, spacing: 0) {
                HStack(spacing: Space.xs) {
                    Image(systemName: weather.symbol).symbolRenderingMode(.multicolor)
                    Text(weather.temperatureText).monospacedDigit().foregroundStyle(Color.primary)
                }
                .font(.subheadline.weight(.semibold))
                if let detail = weather.detailText {
                    Text(detail).font(.caption).foregroundStyle(.secondary)
                }
            }
            .lineLimit(1)
            .fixedSize()
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(["Wetter", weather.place, weather.text, weather.temperatureText, weather.detailText].compactMap { $0 }.joined(separator: ", "))
            .accessibilityIdentifier("todayWeather")
        }
    }

    /// Suchfeld der Startseite: öffnet die Suche über alle Baustellen und Kunden.
    private var searchRow: some View {
        Button { QuickActionCenter.shared.pending = .search } label: {
            Label("Baustelle, Kunde oder Ort suchen", systemImage: "magnifyingglass")
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
                .padding(.horizontal, Space.m)
                .background(Theme.surface, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .listRowBackground(Color.clear)
        .listRowSeparator(.hidden)
        .listRowInsets(EdgeInsets(top: 0, leading: 0, bottom: Space.xs, trailing: 0))
        .accessibilityIdentifier("homeSearch")
    }

    /// Disposition des Tages und Abwesende.
    @ViewBuilder
    private var dayInfoSection: some View {
        let showsAbsent = modules.isOn(AppModules.planning) && loaded && !jobs.isEmpty && !overview.absent.isEmpty
        if showsAbsent || (modules.isOn(AppModules.planning) && canPlan) {
            Section("Weiteres zum Tag") {
                dispatchRow
                if showsAbsent { dayStrip }
            }
        }
    }

    /// App-Update, Wartung, Übertragungsfehler, Mitteilungen der Verwaltung und Teams, jeweils höchstens eine Zeile.
    @ViewBuilder
    private var statusRows: some View {
        if model.updates.showsBanner {
            AppUpdateNotice(center: model.updates)
                .listRowBackground(Color.clear)
                .listRowInsets(EdgeInsets(top: Space.xs, leading: 0, bottom: Space.xs, trailing: 0))
        }
        if let sync = model.active?.sync {
            if let message = sync.maintenanceMessage {
                Button { show(.sync) } label: {
                    TodayStatusRow(tone: .warning, symbol: "wrench.and.screwdriver.fill", title: "Wartung des Servers",
                                   subtitle: "\(message) Erfasstes bleibt auf dem Gerät.")
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("maintenanceRow")
            } else if sync.summary?.hasProblems == true {
                Button { show(.sync) } label: {
                    TodayStatusRow(tone: .error, symbol: "exclamationmark.icloud.fill", title: "Übertragung prüfen",
                                   subtitle: "Einige Änderungen wurden nicht übernommen.")
                }
                .buttonStyle(.plain)
                .listRowBackground(Theme.dangerSoft)
                .accessibilityIdentifier("syncProblemRow")
            }
            TodayNoticesRow(sync: sync)
        }
        if let notice = model.active?.sync?.teams?.rolloutNotice, !notice.isEmpty {
            TeamsRolloutNotice(text: notice)
        }
    }

    /// Planer: Disposition des Tages als eine Zeile („3 Kolonnen, freigegeben“); Tippen öffnet die Tagesansicht.
    @ViewBuilder
    private var dispatchRow: some View {
        if modules.isOn(AppModules.planning), canPlan, !simple {
            NavigationLink(value: HomeRoute.dispatch) {
                HStack(spacing: Space.m) {
                    if !typeSize.isAccessibilitySize {
                        Image(systemName: "car.2")
                            .foregroundStyle(Color.accentColor)
                            .frame(width: 30)
                            .accessibilityHidden(true)
                    }
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Disposition heute")
                        Text(todayPlan.map { DispatchSummary.text($0) } ?? (todayPlanLoaded ? "Plan für heute nicht verfügbar" : "Wird geladen"))
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    if let plan = todayPlan {
                        switch DispatchSummary.tone(plan) {
                        case .success:
                            Image(systemName: "checkmark.seal.fill").foregroundStyle(Color.green).accessibilityLabel("Freigegeben")
                        case .warning:
                            Image(systemName: "arrow.triangle.2.circlepath").foregroundStyle(Color.orange).accessibilityLabel("Geändert seit Freigabe")
                        case .neutral:
                            EmptyView()
                        }
                    }
                }
                .accessibilityElement(children: .combine)
            }
            .accessibilityHint("Öffnet die Disposition des Tages")
            .accessibilityIdentifier("dispatchTile")
        }
    }

    /// Wer aus der Kolonne heute fehlt, als eine Zeile.
    @ViewBuilder
    private var dayStrip: some View {
        let day = overview
        if !day.absent.isEmpty {
            Label("Heute abwesend: \(day.absent.joined(separator: "; "))", systemImage: "person.crop.circle.badge.xmark")
                .font(.subheadline)
                .foregroundStyle(Color.orange)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("todaySummaryAbsent")
        }
    }

    /// „…“ oben rechts: Abgleich (mit Stand), „Material anfordern“ (mit Baustellenauswahl), Stundenzettel und Microsoft Teams.
    private var moreMenu: some View {
        let state = syncState
        return Menu {
            Button { show(.sync) } label: {
                Label("Abgleich: \(state.text)", systemImage: state.symbol)
            }
            .accessibilityIdentifier("syncStatusIcon")
            // Material anfordern: Baustelle wählen (heutige Einsätze zuerst), dann der Materialbedarf im Vollbild.
            if requestsMaterial {
                Button(SiteTask.material.title, systemImage: SiteTask.material.symbol) {
                    Task {
                        materialTodayIds = await TodayContext.bauakteIds(model: model)
                        pickingMaterialSite = true
                    }
                }
                .accessibilityIdentifier("homeMaterialRequest")
            }
            if timesheetAccess.isVisible {
                Button("Stundenzettel", systemImage: "clock.badge.checkmark") { show(.timesheets) }
                    .accessibilityIdentifier("homeTimesheets")
            }
            // Der Chat hat einen eigenen Reiter; Microsoft Teams öffnet die Teams-App.
            if let teams = model.active?.sync?.teams, teams.available {
                OpenInTeamsButton(targets: teams.homeTargets)
            }
        } label: {
            Label("Weitere Aktionen", systemImage: state.problem ? "exclamationmark.icloud" : "ellipsis.circle")
                .foregroundStyle(state.problem ? Color.red : Color.accentColor)
        }
        .accessibilityLabel("Weitere Aktionen, Abgleich: \(state.text)")
        .accessibilityIdentifier("homeMoreMenu")
    }

    private var syncState: (symbol: String, text: String, problem: Bool) {
        guard let sync = model.active?.sync else { return ("icloud.slash", "Nicht verbunden", false) }
        if sync.isRunning { return ("arrow.triangle.2.circlepath", "Wird abgeglichen", false) }
        if sync.maintenanceMessage != nil { return ("wrench.and.screwdriver", "Wartung", false) }
        if sync.isOffline {
            // Offline: sagen, wie viel sicher auf dem Gerät wartet; die Zeile über den Reitern nennt es im Einzelnen.
            let count = sync.transfer.waitingCount
            return ("icloud.slash", count == 0 ? "Offline" : (count == 1 ? "Offline, 1 wartet" : "Offline, \(count) warten"), false)
        }
        if sync.summary?.hasProblems == true { return ("exclamationmark.icloud", "Bitte prüfen", true) }
        if let summary = sync.summary, !summary.isSettled { return ("icloud.and.arrow.up", "Wird übertragen", false) }
        return ("checkmark.icloud", "Alles übertragen", false)
    }

    /// Abgleich in einer Zeile unter der Begrüßung: Symbol und kurzer Text, bei Problemen rot. Alter Planungsstand mit Uhrzeit.
    private var syncHint: some View {
        let state = syncState
        let stale: String? = planning.flatMap { $0.isCurrent ? nil : "Planung, Stand \($0.loadedAt.shortStamp)" }
        let spoken = "Abgleich: \(state.text)" + (stale.map { ", \($0)" } ?? "")
        return Button { show(.sync) } label: {
            Label(stale ?? state.text, systemImage: state.symbol)
                .lineLimit(1)
                .foregroundStyle(state.problem ? Color.red : Color.secondary)
        }
        .buttonStyle(.plain)
        .font(.footnote)
        .disabled(model.active?.sync == nil)
        .accessibilityLabel(spoken)
        .accessibilityIdentifier("todaySyncHint")
    }

    // MARK: Einsätze

    /// Alle Einsätze des Tages in zeitlicher Reihenfolge; der laufende bzw. nächste ist ausgeklappt.
    @ViewBuilder
    private var jobsSection: some View {
        if !loaded {
            Section("Meine Einsätze heute") {
                ForEach(0..<2, id: \.self) { _ in
                    TodayJobRow.placeholder
                }
            }
        } else if jobs.isEmpty && !internalToday.isEmpty {
            EmptyView()
        } else if jobs.isEmpty {
            Section("Meine Einsätze heute") {
                ContentUnavailableView {
                    Label("Heute nicht eingeteilt", systemImage: "calendar")
                } description: {
                    Text("Sie sind heute für keinen Einsatz eingeteilt. Einsätze erscheinen hier, sobald die Planung Sie einteilt.")
                } actions: {
                    Button("Meine Woche") { show(.week) }
                        .buttonStyle(.bordered)
                }
            }
            .accessibilityIdentifier("todayAssignments")
        } else {
            let list = jobs
            let focus = focusJob(in: list)
            Section {
                ForEach(list) { job in
                    jobRow(job)
                    if job.id == focus?.id {
                        TodayJobDetails(job: job, canCapture: bauakten[job.bauakteId] != nil, chatAvailable: chatAvailable,
                                        requestsMaterial: requestsMaterial, openTasks: openTasks[job.bauakteId]) { action in
                            perform(action, for: job)
                        }
                    }
                }
            } header: {
                Text(list.count == 1 ? "Meine Einsätze heute" : "Meine Einsätze heute (\(list.count))")
            }
            .accessibilityIdentifier("todayAssignments")
        }
    }

    /// Heute auf einem internen Bereich (z. B. VERW): Bereich, Zeit, Kolleginnen und Kollegen; ohne Bauakte und Route.
    @ViewBuilder
    private var internalSection: some View {
        let slots = internalToday
        if loaded, !slots.isEmpty {
            Section("Intern heute") {
                ForEach(slots) { slot in
                    InternalSlotRow(slot: slot, me: model.active?.user.id)
                }
            }
            .accessibilityIdentifier("todayInternal")
        }
    }

    /// Einsatz als Zeile; Tippen öffnet die Bauakte. Wischen nach rechts: Foto, Mangel; nach links: Route, Anrufen.
    private func jobRow(_ job: TodayJob) -> some View {
        let canCapture = bauakten[job.bauakteId] != nil
        return NavigationLink(value: HomeRoute.bauakte(job.bauakteId)) {
            TodayJobRow(job: job, phase: phase(of: job), distance: distance(to: job), conditions: extras[job.bauakteId]?.conditions ?? [],
                        unread: extras[job.bauakteId]?.chat?.unreadCount ?? 0)
        }
        .swipeActions(edge: .leading, allowsFullSwipe: true) {
            if canCapture {
                Button("Foto", systemImage: "camera") { perform(.photo, for: job) }
                    .tint(.blue)
                Button("Mangel", systemImage: "exclamationmark.triangle") { perform(.defect, for: job) }
                    .tint(.orange)
            }
        }
        .swipeActions(edge: .trailing, allowsFullSwipe: true) {
            if job.route != nil {
                Button("Route", systemImage: "arrow.triangle.turn.up.right.diamond") { perform(.route, for: job) }
                    .tint(.blue)
            }
            if job.phone != nil {
                Button("Anrufen", systemImage: "phone") { perform(.call, for: job) }
                    .tint(.green)
            }
        }
        .contextMenu {
            TodayJobMenu(job: job, canCapture: canCapture, chatAvailable: chatAvailable, requestsMaterial: requestsMaterial) { action in
                perform(action, for: job)
            }
        }
        .accessibilityIdentifier("todayJob-\(job.title)")
    }

    private func perform(_ action: TodayJobAction, for job: TodayJob) {
        let bauakte = bauakten[job.bauakteId]
        switch action {
        case .open: show(.bauakte(job.bauakteId))
        case .photo: cameraFor = bauakte
        case .diary: diaryFor = bauakte
        case .defect: defectFor = bauakte
        case .material: materialFor = bauakte
        case .route: if let url = job.route { openURL(url) }
        case .call: if let url = job.phone { openURL(url) }
        case .chat: openChat(extras[job.bauakteId]?.chat?.id)
        case .arrived, .finished:
            guard let bauakte else { return }
            if model.active?.sync?.isReadOnly == true {
                toast = .warning("Nur Ansicht: Erfassen ist gerade gesperrt.")
                return
            }
            let time = Date.now
            let arrival = action == .arrived
            let text = arrival ? SiteVisitLog.arrivalText(at: time)
                               : SiteVisitLog.finishText(at: time, arrivedAt: visits[bauakte.id]?.arrivedAt)
            visitProposal = VisitProposal(bauakteId: bauakte.id, siteTitle: bauakte.title, isArrival: arrival, time: time, text: text)
        }
    }

    /// Ankunft bzw. Abschluss: Eintrag im Bautagebuch anlegen (zuerst auf dem Gerät) und die Uhrzeit für „Heute“ merken.
    private func log(_ proposal: VisitProposal) async {
        let result = await SiteVisitRecorder.record(proposal, model: model)
        if let visit = result.visit { visits[proposal.bauakteId] = visit }
        if let banner = result.banner { toast = banner }
    }

    // MARK: Hinweise, Planung

    private var hints: [TodayHint] {
        TodayHints.make(TodayHintInput(
            showsTasks: modules.anyOn(AppModules.tasks, AppModules.defects), tasksLoaded: loaded, openTasks: items.count,
            openDefects: items.filter { $0.kind == .defect }.count, pendingApprovals: pendingApprovals,
            timesheetsWaiting: timesheetAccess.isVisible ? waitingTimesheets : 0, timesheetsPiecework: timesheetAccess.isPieceworkOnly,
            openMaterial: requestsMaterial ? openMaterial : 0, materialSite: materialSiteId.flatMap { bauakten[$0]?.title },
            unreadMessages: push.unreadCount))
    }

    /// Was heute Aufmerksamkeit braucht, Wichtiges zuerst; jede Zeile führt zu ihrer Liste.
    @ViewBuilder
    private var hintsSection: some View {
        let list = hints
        if !list.isEmpty {
            Section("Hinweise") {
                ForEach(list) { hint in
                    hintRow(hint)
                }
            }
            .accessibilityIdentifier("quickAccess")
        }
    }

    @ViewBuilder
    private func hintRow(_ hint: TodayHint) -> some View {
        let label = TodayHintRow(hint: hint)
        switch hint.kind {
        case .tasks:
            NavigationLink(value: HomeRoute.tasks) { label }.accessibilityIdentifier("myTasksTile")
        case .approvals:
            NavigationLink(value: HomeRoute.approvals) { label }.accessibilityIdentifier("approvalsTile")
        case .timesheets:
            NavigationLink(value: HomeRoute.timesheets) { label }.accessibilityIdentifier("timesheetsTile")
        case .messages:
            NavigationLink(value: HomeRoute.inbox) { label }.accessibilityIdentifier("messagesTile")
        case .material:
            Button {
                if let id = materialSiteId, let bauakte = bauakten[id] { materialFor = bauakte }
            } label: {
                HStack {
                    label
                    Chevron()
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("materialTile")
        }
    }

    /// Wer fährt wohin (Planer erreichen die Disposition schon oben) und Meine Woche.
    @ViewBuilder
    private var planningSection: some View {
        if modules.isOn(AppModules.planning) {
            Section("Planung") {
                if !canPlan {
                    NavigationLink(value: HomeRoute.dispatch) {
                        overviewRow("Wer fährt wohin", symbol: "car.2", value: dispatch == nil ? "" : "\(dispatch?.board?.crewGroups.count ?? 0)")
                    }
                    .accessibilityIdentifier("dispatchTile")
                }
                NavigationLink(value: HomeRoute.week) {
                    overviewRow("Meine Woche", symbol: "calendar", value: planning == nil ? "" : "\(weekCount)")
                }
                .accessibilityIdentifier("myWeekTile")
                // Planer: Tagesbesetzung steht sonst bei „Alle Einsätze heute“ (die erst mit geladenem Tagesplan erscheint).
                if canPlan, todayPlan == nil {
                    staffingLink
                }
            }
        }
    }

    private func overviewRow(_ title: String, symbol: String, value: String) -> some View {
        LabeledContent {
            Text(value).monospacedDigit()
        } label: {
            Label(title, systemImage: symbol)
        }
    }

    // MARK: Nächste Einsätze, Tagesübersicht, zuletzt geöffnet

    /// Nächste eigene Einsätze nach heute: Tag und Uhrzeit, Baustelle, Adresse und wer mit eingeteilt ist.
    @ViewBuilder
    private var upcomingSection: some View {
        let list = upcoming
        if loaded, !list.isEmpty {
            let today = CalendarDay.string(.now)
            let me = model.active?.user.id
            Section("Nächste Einsätze") {
                ForEach(list) { item in
                    NavigationLink(value: HomeRoute.bauakte(item.bauakteId)) {
                        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(TodayStaffing.dayLabel(item.day, today: today))
                                    .font(.subheadline.weight(.semibold))
                                Text(item.startText ?? "ganztägig")
                                    .font(.subheadline.monospacedDigit())
                                    .foregroundStyle(.secondary)
                            }
                            .frame(minWidth: 92, alignment: .leading)
                            VStack(alignment: .leading, spacing: 2) {
                                Text(item.bauakteTitle)
                                if let address = item.bauakteAddress {
                                    Text(address)
                                        .font(.subheadline).foregroundStyle(.secondary)
                                        .lineLimit(1)
                                }
                                Text(TodayStaffing.colleaguesText(item.people, me: me))
                                    .font(.subheadline).foregroundStyle(.secondary)
                                if let crew = item.crewName {
                                    Text(crew)
                                        .font(.footnote).foregroundStyle(.secondary)
                                }
                            }
                        }
                        .padding(.vertical, Space.xxs)
                        .accessibilityElement(children: .combine)
                    }
                }
            }
            .accessibilityIdentifier("upcomingAssignments")
        }
    }

    /// Planung und Bauleitung: alle Einsätze des Tages mit Tagesbesetzung; unbesetzte und Hinweise fallen auf.
    @ViewBuilder
    private var staffingSection: some View {
        if let plan = todayPlan {
            let rows = TodayStaffing.overview(plan)
            Section {
                staffingLink
                if rows.isEmpty {
                    ContentUnavailableView("Nichts eingeplant", systemImage: "calendar.badge.exclamationmark",
                                           description: Text("Für heute ist noch kein Einsatz geplant."))
                } else {
                    ForEach(rows) { row in
                        NavigationLink(value: HomeRoute.bauakte(row.bauakteId)) {
                            StaffingRow(row: row)
                        }
                    }
                }
                if !plan.free.isEmpty {
                    ValueRow("Ohne Einsatz", value: plan.free.map(\.name).joined(separator: ", "), symbol: "person.badge.clock")
                }
            } header: {
                Text("Alle Einsätze heute")
            } footer: {
                Text(TodayStaffing.summary(rows))
            }
            .accessibilityIdentifier("staffingOverview")
        }
    }

    /// Mitarbeiter einplanen (Schnellblatt) und Personen je Tag den Einsätzen zuteilen (Tagesbesetzung).
    @ViewBuilder
    private var staffingLink: some View {
        Button { quickStaffing = true } label: {
            Label("Mitarbeiter einplanen", systemImage: "person.badge.plus")
                .font(Typo.bodyStrong)
                .foregroundStyle(Theme.accent)
        }
        .accessibilityHint("Mitarbeiter auf eine Baustelle planen, auch für mehrere Tage")
        .accessibilityIdentifier("staffingQuickTile")
        NavigationLink(value: HomeRoute.staffing(CalendarDay.string(.now))) {
            Label("Besetzung planen", systemImage: "person.2.badge.gearshape")
        }
        .accessibilityHint("Personen den Einsätzen eines Tages zuteilen")
        .accessibilityIdentifier("staffingPlanTile")
    }

    @ViewBuilder
    private var recentSection: some View {
        let shown = Set(jobs.map(\.bauakteId))
        let list = Array(recent.filter { !shown.contains($0.id) }.prefix(3))
        if !list.isEmpty {
            Section("Zuletzt geöffnet") {
                ForEach(list) { bauakte in
                    NavigationLink(value: HomeRoute.bauakte(bauakte.id)) {
                        BauakteRow(bauakte: bauakte)
                    }
                    // Weniger Tippen: Foto direkt aus der Liste (Wischen nach rechts oder lange drücken).
                    .swipeActions(edge: .leading, allowsFullSwipe: true) {
                        Button("Foto", systemImage: "camera") { cameraFor = bauakte }
                            .tint(.blue)
                    }
                    .contextMenu {
                        Button("Foto aufnehmen", systemImage: "camera") { cameraFor = bauakte }
                        Button("Bautagebuch-Eintrag", systemImage: "book") { diaryFor = bauakte }
                        if let url = MapsLink.url(for: bauakte) {
                            Link(destination: url) { Label("Route starten", systemImage: "arrow.triangle.turn.up.right.diamond") }
                        }
                    }
                }
            }
        }
    }

    // MARK: Laden

    /// Zuerst der lokale Stand (sofort), dann frische Planung vom Server.
    private func reload() async {
        guard let service = model.active?.service, let store = model.active?.sync?.store else { return }
        let day = CalendarDay.string(.now)
        if planning == nil { planning = await MyPlanning(store: store).cached() }
        if dispatch == nil { dispatch = await DispatchData.cached(day: day, model: model) }
        permissions = await MyPermissions(store: store).cached()
        canPlan = permissions.contains("planning.manage")
        if canPlan, todayPlan == nil { todayPlan = await DayPlanStore.cached(day: day, model: model)?.plan }
        await loadLocal(service)
        loaded = true

        planning = await MyPlanning(store: store).load(using: model.active?.client) ?? planning
        dispatch = await DispatchData.load(day: day, model: model) ?? dispatch
        // Rechte frisch vom Server (der Zwischenstand kann beim ersten Start noch leer sein).
        permissions = await MyPermissions(store: store).load(using: model.active?.client)
        canPlan = permissions.contains("planning.manage")
        if canPlan, modules.isOn(AppModules.planning) {
            todayPlan = await DayPlanStore.load(day: day, model: model) ?? todayPlan
            todayPlanLoaded = true
        }
        await loadLocal(service)
        await loadOnline()
    }

    /// Mit Verbindung: frische Chat-Liste (letzte Nachricht je Baustelle) und offene Anträge zur Genehmigung.
    private func loadOnline() async {
        guard let active = model.active else { return }
        weather = await active.client.weatherToday(bauakteId: focusJob(in: jobs)?.bauakteId) ?? weather
        // Nummer für „Büro anrufen“ (Einfache Ansicht), auch später ohne Netz da.
        if let company = try? await active.client.companyContact() {
            SimpleMode.shared.updateOfficePhone(company.phone, remember: !model.isDemo)
        }
        if active.sync?.chat?.isAvailable == true, let fresh = try? await active.client.chatConversationsWithData() {
            try? await active.sync?.store.setMeta(ChatListView.cacheKey, String(decoding: fresh.data, as: UTF8.self))
            applyChats(fresh.items)
        }
        if modules.isOn(AppModules.absence) {
            pendingApprovals = ((try? await active.client.pendingAbsenceRequests()) ?? []).count
        }
        // Stundenzettel, die auf mich warten: im Vormonat (Abrechnung) und im laufenden Monat.
        let access = timesheetAccess
        if access.isVisible {
            let current = TimesheetMonth.standard(today: .now).next
            var count = 0
            for month in [current.previous, current] {
                if let list = try? await active.client.timesheets(month) {
                    count += TodayHints.waitingTimesheets(list, pieceworkOnly: access.isPieceworkOnly)
                }
            }
            waitingTimesheets = count
        }
    }

    /// Letzte Nachricht je Baustelle aus der Chat-Liste übernehmen.
    private func applyChats(_ list: [ChatConversation]) {
        let bySite = Dictionary(list.compactMap { conversation in conversation.bauakteId.map { ($0, conversation) } },
                                uniquingKeysWith: { lhs, rhs in (lhs.lastMessageAt ?? .distantPast) >= (rhs.lastMessageAt ?? .distantPast) ? lhs : rhs })
        for (id, conversation) in bySite where extras[id] != nil || jobs.contains(where: { $0.bauakteId == id }) {
            extras[id, default: TodaySiteExtras()].chat = conversation.lastMessageText == nil ? nil : conversation
        }
    }

    private func loadLocal(_ service: BauakteService) async {
        items = ((try? await service.myWorkItems()) ?? []).sorted { lhs, rhs in
            // Mängel und Fälliges zuerst.
            if (lhs.kind == .defect) != (rhs.kind == .defect) { return lhs.kind == .defect }
            return (lhs.dueDate ?? "9999") < (rhs.dueDate ?? "9999")
        }
        recent = (try? await service.recentBauakten(limit: 6)) ?? []
        here = shotScene != nil ? CLLocation(latitude: 48.5468, longitude: 12.1350) : LocationProvider.recentLocation()
        var ids = Set((planning?.assignments(on: CalendarDay.string(.now)) ?? []).map(\.bauakteId))
        ids.formUnion(dispatch?.board?.mySiteIds ?? [])
        ids.formUnion(items.compactMap(\.bauakteId))
        var found: [UUID: Bauakte] = [:]
        for id in ids {
            if let bauakte = try? await service.bauakte(id) { found[id] = bauakte }
        }
        bauakten = found

        let today = CalendarDay.string(.now)
        if let store = model.active?.sync?.store {
            var known: [UUID: SiteVisit] = [:]
            for id in Set(jobs.map(\.bauakteId)) {
                known[id] = await SiteVisitStore(store: store).visit(of: id, day: today)
            }
            visits = known
        }

        // Baustellenbedingungen der heutigen Baustellen (Strom und Wasser als Symbol am Einsatz); Chat aus der zuletzt geladenen Liste.
        var siteExtras: [UUID: TodaySiteExtras] = [:]
        let valueLists = await service.valueLists()
        for id in Set(jobs.map(\.bauakteId)) {
            guard let bauakte = bauakten[id] else { continue }
            siteExtras[id] = TodaySiteExtras(chat: extras[id]?.chat,
                                             conditions: SiteConditions.lines(bauakte.project, lists: valueLists)
                                                 .filter { SiteConditions.crewKeys.contains($0.key) })
        }
        extras = siteExtras

        // „Noch zu tun“ für den heutigen Einsatz: was beim letzten Tagesbericht der Baustelle offen geblieben ist.
        var open: [UUID: DiaryEntry] = [:]
        for id in Set(jobs.map(\.bauakteId)) {
            if let entry = DiaryEntry.latestOpenTasks((try? await service.diary(of: id)) ?? []) { open[id] = entry }
        }
        openTasks = open

        // Offene Materialpositionen der heutigen Baustellen (Serverstand auf dem Gerät mit noch nicht gesendeten Änderungen).
        if requestsMaterial, let store = model.active?.sync?.store {
            let shopping = ShoppingListService(store: store)
            var total = 0
            var most: (id: UUID, count: Int)?
            for id in Set(jobs.map(\.bauakteId)) {
                let count = await shopping.lines(bauakteId: id).filter(\.status.isOpen).count
                total += count
                if count > 0, count > (most?.count ?? 0) { most = (id, count) }
            }
            openMaterial = total
            materialSiteId = most?.id
        }
        if let store = model.active?.sync?.store, model.active?.sync?.chat?.isAvailable != false,
           let text = try? await store.meta(ChatListView.cacheKey), let cached = ChatConversation.decodeList(Data(text.utf8)) {
            applyChats(cached)
        }
    }

    static func firstName(_ name: String) -> String {
        name.split(separator: " ").first.map(String.init) ?? name
    }
}

/// Vorschlag für einen Eintrag im Bautagebuch zu Ankunft oder Abschluss.
struct VisitProposal: Equatable {
    let bauakteId: UUID
    let siteTitle: String
    let isArrival: Bool
    let time: Date
    /// Text des Eintrags („Angekommen um 07:42 Uhr.“).
    let text: String

    /// Titel der Rückfrage, ohne den Punkt am Ende.
    var title: String { text.hasSuffix(".") ? String(text.dropLast()) : text }
}
