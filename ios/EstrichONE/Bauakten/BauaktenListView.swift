import EstrichCore
import SwiftUI

/// Reiter „Baustellen“: oben „Meine Baustellen“ (zuständig oder als Beteiligter eingetragen) und „Alle Baustellen“ (auch nicht
/// zugeteilte, online geladen), Suche in der Navigationsleiste, Filter (Heute, Laufend, Archiv, Alle, Status) im Filtermenü der
/// Symbolleiste, darunter kompakte Zeilen mit
/// Bezeichnung, farbigem Status, Nummer, Ort und nächstem Termin. Laufende nach Stand gruppiert, heute im Einsatz zuerst,
/// innerhalb einer Gruppe nach dem nächsten Termin. Was auf dem Gerät liegt, geht auch offline.
/// iPad: Liste links, Bauakte rechts.
struct BauaktenListView: View {
    enum Owner: String, CaseIterable, Identifiable {
        case mine, all
        var id: String { rawValue }
        var title: String { self == .mine ? "Meine Baustellen" : "Alle Baustellen" }
        var shortTitle: String { self == .mine ? "Meine" : "Alle" }
    }

    enum Scope: String, CaseIterable, Identifiable {
        case today, running, archive, all
        var id: String { rawValue }
        /// Bezeichnung im Filtermenü.
        var menuTitle: String {
            switch self {
            case .today: "Heute im Einsatz"
            case .running: "Laufende"
            case .archive: "Archiv"
            case .all: "Laufende und Archiv"
            }
        }
        var symbol: String {
            switch self {
            case .today: "calendar"
            case .running: "building.2"
            case .archive: "archivebox"
            case .all: "tray.full"
            }
        }
        var title: String {
            switch self {
            case .today: "Heute im Einsatz"
            case .running: "Laufende"
            case .archive: "Abgeschlossen, storniert, abgelehnt"
            case .all: "Laufende und Archiv"
            }
        }
    }

    @Environment(\.hasPadRail) private var rail
    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(AppModel.self) private var model
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.shotScene) private var shotScene
    @Environment(\.openURL) private var openURL
    @State private var search = ""
    @State private var searching = false
    @State private var quick = QuickActionCenter.shared
    @State private var scope: Scope = .running
    /// Zuletzt gewählter Reiter; leer beim ersten Start: „Meine“, ohne eigene Baustellen „Alle“.
    @SwiftUI.AppStorage("baustellen.reiter") private var savedOwner = ""
    /// Bauakten, in denen man als Beteiligter eingetragen ist (oder zuständig), vom Server.
    @State private var memberOf: Set<UUID> = []
    /// Filter je Phase; `nil` = nach Bereich (Heute, Laufend, Archiv, Alle).
    @State private var phaseFilter: BauaktePhase?
    /// Aktivierte Status (Statuskonfiguration); `nil`: alle.
    @State private var enabledPhases: Set<String>?
    @State private var all: [Bauakte] = []
    @State private var customers: [UUID: String] = [:]
    @State private var today: [UUID: String] = [:]
    /// Nächster Termin je Bauakte ab heute (Tag `yyyy-MM-dd` und Text „Morgen, 07:30, Kolonne Huber“).
    @State private var upcoming: [UUID: (day: String, text: String)] = [:]
    @State private var loaded = false
    @State private var path: [UUID] = []
    @State private var selection: UUID?
    @State private var creating = false
    @State private var captureFor: Bauakte?
    @State private var inspectFor: Bauakte?
    /// Nicht zugeteilte Bauakten vom Server (nur online, nur ansehen) bei Suche und unter „Alle Baustellen“.
    @State private var others: [RemoteBauakte] = []
    /// Recht zur Planung (`planning.manage`, zuletzt bekannter Stand): „Einplanen“ beim Wischen und im Kontextmenü.
    @State private var canPlan = false
    /// Recht zum Anlegen (`bauakten.create`): „Neue Bauakte“ nur dann anbieten.
    @State private var canCreate = true
    @State private var planFor: Bauakte?
    @State private var toast: BannerMessage?

    /// Gruppen der laufenden Bauakten nach Phase (was läuft, zuerst).
    private static let groups: [BauaktePhase] = BauaktePhase.allCases.filter { !$0.isClosed }.sorted { $0.sortRank < $1.sortRank }

    var body: some View {
        Group {
            if sizeClass == .regular {
                PadSplit(selection: $selection, keepsList: shotScene == "bauakte-liste") {
                    NavigationStack { list }
                } detail: {
                    NavigationStack {
                        if let selection {
                            BauakteDetailView(bauakteId: selection)
                        } else {
                            ContentUnavailableView("Baustelle wählen", systemImage: "building.2",
                                                   description: Text("Links eine Bauakte antippen oder mit „+“ eine neue anlegen."))
                                .pageTitle("")
                        }
                    }
                    .id(selection)
                }
            } else {
                NavigationStack(path: $path) {
                    list
                        .navigationDestination(for: UUID.self) { BauakteDetailView(bauakteId: $0) }
                }
            }
        }
        .largeSheet(isPresented: $creating) {
            NewBauakteView { id, next in
                creating = false
                open(id)
                if next.followUp != .open {
                    Task {
                        // Erst wenn das Anlageblatt geschlossen ist, Kamera bzw. Erstbegehung öffnen.
                        try? await Task.sleep(for: .milliseconds(600))
                        let created = try? await model.active?.service?.bauakte(id)
                        if next.followUp == .photo { captureFor = created } else { inspectFor = created }
                    }
                }
            }
        }
        .fullScreenCover(item: $captureFor) { bauakte in
            CameraView(bauakte: bauakte) { _ in captureFor = nil }
        }
        .largeSheet(item: $inspectFor) { bauakte in
            InspectionEntryView(bauakte: bauakte) { inspectFor = nil }
        }
        .largeSheet(item: $planFor) { bauakte in
            QuickPlanSheet(target: QuickPlanSheet.Target(bauakte)) { result in
                planFor = nil
                guard let result else { return }
                Task {
                    let outcome = await QuickPlanRunner.perform(result.change, confirmation: result.confirmation, model: model)
                    toast = outcome.banner
                    if outcome.sent { await reload() }
                }
            }
        }
        .toast($toast)
        .task(id: quick.createsSite) {
            // „Neu“ in der Navigationsleiste des iPads.
            guard quick.createsSite else { return }
            quick.createsSite = false
            creating = true
        }
        .task(id: quick.opensSearch) {
            // „Suchen“ auf „Heute“: Liste zeigen und das Suchfeld öffnen, sobald sie steht.
            guard quick.opensSearch else { return }
            path = []
            selection = nil
            try? await Task.sleep(for: .milliseconds(350))
            guard !Task.isCancelled else { return }
            searching = true
            quick.opensSearch = false
        }
        .task(id: "\(search)|\(scope.rawValue)|\(owner.rawValue)|\(phaseFilter?.rawValue ?? "")|\(model.active?.sync?.revision ?? 0)") { await reload() }
    }

    // MARK: Liste

    @ViewBuilder
    private var list: some View {
        ScrollViewReader { proxy in
            List { content }
            #if DEBUG
            .task(id: shotScene) {
                // Screenshot-Modus „baustellen-archiv“: Liste bis zum Knopf „Archiv“ gerollt.
                guard shotScene == "baustellen-archiv" else { return }
                try? await Task.sleep(for: .milliseconds(1200))
                withAnimation { proxy.scrollTo("archiveRow", anchor: .center) }
            }
            #endif
        }
        .listStyle(.insetGrouped)
        .contentMargins(.top, Space.m, for: .scrollContent)
        .pageTitle("Baustellen")
        .searchable(text: $search, isPresented: $searching, prompt: "Nummer, Bauvorhaben, Kunde, Ort")
        .toolbar {
            ToolbarItem(placement: .primaryAction) { filterMenu }
        }
        .navigationBarTitleDisplayMode(.inline)
        // „Neue Bauakte“ schwebt unten rechts, gut mit dem Daumen erreichbar; die Liste lässt sich darüber hinaus blättern.
        .safeAreaInset(edge: .bottom, alignment: .trailing, spacing: 0) {
            // iPad: „Neue Baustelle“ steht im gelben „+“ der Navigationsleiste; hier bleibt nur das Tastenkürzel.
            if canCreate, rail {
                Button("Neue Bauakte") { creating = true }
                    .keyboardShortcut("n", modifiers: .command)
                    .opacity(0)
                    .frame(width: 0, height: 0)
                    .accessibilityHidden(true)
            } else if canCreate {
                Button { creating = true } label: {
                    Image(systemName: "plus")
                        .font(.title2.weight(.semibold))
                        .foregroundStyle(Theme.onBrand)
                        .frame(width: Size.row, height: Size.row)
                        .floatingBrandBackground()
                        .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .keyboardShortcut("n", modifiers: .command)
                .padding(.trailing, Space.l)
                .padding(.vertical, Space.m)
                .accessibilityLabel("Neue Bauakte")
                .accessibilityIdentifier("newBauakteButton")
            }
        }
        .rootToolbar()
        .refreshable { await model.active?.sync?.run() }
        #if DEBUG
        .task(id: shotScene) {
            // Screenshot-Modus „baustellen-filter“: Filtermenü geöffnet.
            guard shotScene == "baustellen-filter" else { return }
            try? await Task.sleep(for: .milliseconds(1000))
            await ShotMenuOpener.open(identifier: "bauakteFilterMenu", label: "Filter")
        }
        #endif
    }

    // MARK: Filter

    /// Standard: laufende Baustellen ohne Filter je Status.
    private var filterActive: Bool { scope != .running || phaseFilter != nil }

    private var filterSummary: String {
        phaseFilter.map { "Status \($0.title)" } ?? scope.menuTitle
    }

    private func resetFilter() {
        withAnimation(.snappy) {
            scope = .running
            phaseFilter = nil
        }
    }

    /// Bereich (Heute, Laufend, Archiv, Alle) oder Status; ein Bereich hebt den Status auf und umgekehrt.
    private var scopeSelection: Binding<Scope?> {
        Binding(get: { phaseFilter == nil ? scope : nil }, set: { new in
            guard let new else { return }
            withAnimation(.snappy) {
                phaseFilter = nil
                scope = new
            }
        })
    }

    private var filterMenu: some View {
        ListFilterMenu(isActive: filterActive, summary: filterSummary, identifier: "bauakteFilterMenu") {
            Picker("Anzeigen", selection: scopeSelection) {
                ForEach(Scope.allCases) { Label($0.menuTitle, systemImage: $0.symbol).tag(Scope?.some($0)) }
            }
            .pickerStyle(.inline)
            .accessibilityIdentifier("bauakteFilter")
            // Filter je Phase (alle Phasen, auch Altakten).
            Menu {
                Picker("Status", selection: $phaseFilter.animation(.snappy)) {
                    Text("Alle Status").tag(BauaktePhase?.none)
                    ForEach(BauaktePhase.allCases.filter { $0.isEnabled(in: enabledPhases) || $0 == phaseFilter }, id: \.self) { phase in
                        Label(phase.title, systemImage: phase.symbol).tag(BauaktePhase?.some(phase))
                    }
                }
                .pickerStyle(.inline)
            } label: {
                Label("Nach Status", systemImage: phaseFilter?.symbol ?? "flag")
                Text(phaseFilter?.title ?? "Alle Status")
            }
            .accessibilityIdentifier("phaseFilter")
            if filterActive {
                Section {
                    Button("Filter zurücksetzen", systemImage: "arrow.counterclockwise") { resetFilter() }
                }
            }
        }
    }

    private func isMine(_ bauakte: Bauakte) -> Bool {
        MySites.contains(bauakte, userId: model.active?.user.id, memberOf: memberOf)
    }

    private var owner: Owner {
        if let saved = Owner(rawValue: savedOwner) { return saved }
        return !loaded || all.contains { isMine($0) && !$0.phase.isClosed } ? .mine : .all
    }

    /// Bauakten des gewählten Reiters.
    private var owned: [Bauakte] { owner == .mine ? all.filter(isMine) : all }

    /// Nicht auf dem Gerät liegende Bauakten passend zum Filter (nur „Alle Baustellen“ und Suche).
    private var shownOthers: [RemoteBauakte] {
        if !search.isEmpty { return others }
        guard owner == .all else { return [] }
        return others.filter { item in
            if let phaseFilter { return item.bauakte.phase == phaseFilter }
            switch scope {
            case .today: return false
            case .running: return !item.bauakte.phase.isClosed
            case .archive: return item.bauakte.phase.isClosed
            case .all: return true
            }
        }
    }

    private var ownerPicker: some View {
        Group {
            // Alle drei passen immer ganz in die Zeile: ist sie zu schmal (Listenspalte auf dem iPad, kleine iPhones), mit kurzer
            // Bezeichnung. Nur bei sehr großer Schrift lässt sich die Zeile schieben.
            if !typeSize.isAccessibilitySize {
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: Space.s) { ownerPills(short: false) }
                    HStack(spacing: Space.s) { ownerPills(short: true) }
                }
            } else {
                ScrollView(.horizontal) {
                    HStack(spacing: Space.s) { ownerPills(short: false) }
                }
                .scrollIndicators(.hidden)
                .scrollClipDisabled()
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel("Baustellen")
        .listRowBackground(Color.clear)
        .listRowInsets(EdgeInsets())
        .accessibilityIdentifier("bauakteOwner")
    }

    @ViewBuilder
    private func ownerPills(short: Bool) -> some View {
        ForEach(Owner.allCases) { item in
            FilterPill(title: short ? item.shortTitle : item.title, isSelected: scope != .archive && owner == item, compact: true, fills: short) {
                savedOwner = item.rawValue
                if scope == .archive { resetFilter() }
            }
            .accessibilityLabel(item.title)
        }
        FilterPill(title: "Archiv", isSelected: scope == .archive, compact: true, fills: short) {
            withAnimation(.snappy) {
                phaseFilter = nil
                scope = .archive
            }
        }
    }

    private var visible: [Bauakte] {
        let archived: (Bauakte) -> Bool = { $0.phase.isClosed }
        if !search.isEmpty { return all }
        let all = owned
        if let phaseFilter { return all.filter { $0.phase == phaseFilter } }
        switch scope {
        case .today: return all.filter { today[$0.id] != nil }
        case .running: return all.filter { !archived($0) }
        case .archive: return all.filter(archived)
        case .all: return all
        }
    }

    /// Sortierung: heute im Einsatz zuerst, dann nach Stand (laufend vor geplant), dann nach nächstem Termin und Nummer.
    private func sorted(_ list: [Bauakte]) -> [Bauakte] {
        list.sorted { lhs, rhs in
            let left = (today[lhs.id] == nil ? 1 : 0, lhs.phase.sortRank, upcoming[lhs.id]?.day ?? "9999", lhs.number ?? "")
            let right = (today[rhs.id] == nil ? 1 : 0, rhs.phase.sortRank, upcoming[rhs.id]?.day ?? "9999", rhs.number ?? "")
            return left < right
        }
    }

    @ViewBuilder
    private var content: some View {
        // Die Suche geht immer über alle Baustellen.
        if search.isEmpty {
            Section { ownerPicker }
        }
        localContent
        let others = shownOthers
        if !others.isEmpty {
            Section {
                ForEach(others) { item in
                    MasterRow(id: item.id, selection: $selection, selects: sizeClass == .regular) {
                        HStack(spacing: Space.s) {
                            BauakteRow(bauakte: item.bauakte)
                            Spacer(minLength: 0)
                            Image(systemName: "eye")
                                .foregroundStyle(Theme.textSecondary)
                                .accessibilityLabel("Nur ansehen")
                        }
                    }
                    .accessibilityIdentifier("onlineBauakteRow")
                }
            } header: {
                Text("Weitere Baustellen (\(others.count))")
            } footer: {
                Text("Nicht zugeteilt, nur ansehen. Zum Bearbeiten in der Bauakte „\(BauakteViewOnly.join)“ wählen.")
            }
        }
    }

    @ViewBuilder
    private var localContent: some View {
        let shown = visible
        if !loaded {
            Section {
                ForEach(0..<5, id: \.self) { _ in
                    VStack(alignment: .leading, spacing: Space.s) {
                        SkeletonBar(width: 200, height: 16)
                        SkeletonBar(width: 150, height: 12)
                        SkeletonBar(width: 90, height: 12)
                    }
                    .padding(.vertical, Space.xs)
                }
            }
            .pulsing()
        } else if shown.isEmpty, !shownOthers.isEmpty {
            // Nur weitere Baustellen vom Server: kein Leerhinweis darüber.
            EmptyView()
        } else if shown.isEmpty {
            if search.isEmpty, owner == .mine, scope == .running, phaseFilter == nil {
                ContentUnavailableView {
                    Label("Keine eigenen Baustellen", systemImage: "building.2")
                } description: {
                    Text("Hier stehen Baustellen, für die Sie zuständig oder als Beteiligter eingetragen sind.")
                } actions: {
                    Button("Alle Baustellen anzeigen") { savedOwner = Owner.all.rawValue }
                        .estrichButton(.primary, size: .regular)
                }
                .listRowBackground(Color.clear)
            } else if search.isEmpty, let phaseFilter {
                ContentUnavailableView {
                    Label("Keine Bauakten mit diesem Status", systemImage: phaseFilter.symbol)
                } description: {
                    Text("Zurzeit hat keine Bauakte auf diesem Gerät den Status „\(phaseFilter.title)“.")
                } actions: {
                    Button("Filter aufheben") { self.phaseFilter = nil }
                        .estrichButton(.secondary, size: .regular)
                }
                .listRowBackground(Color.clear)
            } else if search.isEmpty {
                ContentUnavailableView {
                    Label(scope == .archive ? "Keine abgeschlossenen Bauakten" : scope == .today ? "Heute kein Einsatz" : "Keine laufenden Baustellen",
                          systemImage: scope == .today ? "calendar" : "building.2")
                } description: {
                    Text(scope == .archive ? "Abgeschlossene, stornierte und abgelehnte Bauakten erscheinen hier."
                         : scope == .today ? "Baustellen, auf denen Sie heute eingeplant sind, erscheinen hier."
                         : !canCreate ? "Laufende Baustellen erscheinen hier."
                         : "Neue Bauakten legen Sie mit „+“ an, auch ohne Verbindung.")
                } actions: {
                    if scope != .archive, scope != .today {
                        if canCreate {
                            Button { creating = true } label: { Label("Neue Bauakte", systemImage: "plus") }
                                .estrichButton(.primary, size: .regular)
                        }
                    } else {
                        Button("Laufende anzeigen") { resetFilter() }
                            .estrichButton(.secondary, size: .regular)
                    }
                }
                .listRowBackground(Color.clear)
            } else {
                ContentUnavailableView.search(text: search)
                    .listRowBackground(Color.clear)
            }
        } else if !search.isEmpty || scope != .running || phaseFilter != nil {
            Section {
                rows(sorted(shown))
            } header: {
                if search.isEmpty {
                    // Aktiver Filter dezent im Kopf des Abschnitts, ohne eigene Zeile.
                    ListFilterCaption(text: "\(phaseFilter.map { "Status \($0.title)" } ?? scope.title) (\(shown.count))") { resetFilter() }
                } else {
                    Text("Treffer (\(shown.count))")
                }
            }
        } else {
            let todays = shown.filter { today[$0.id] != nil }
            if !todays.isEmpty {
                Section("Heute im Einsatz (\(todays.count))") { rows(sorted(todays)) }
            }
            ForEach(Self.groups, id: \.self) { phase in
                let group = sorted(shown.filter { $0.phase == phase && today[$0.id] == nil })
                if !group.isEmpty {
                    Section {
                        rows(group)
                    } header: {
                        // Überschrift mit Symbol in der Farbe der Phase, wie das Kennzeichen in den Zeilen.
                        Label {
                            Text("\(phase.title) (\(group.count))")
                        } icon: {
                            Image(systemName: phase.symbol).foregroundStyle(phase.tint)
                        }
                        .labelStyle(TightLabelStyle())
                    }
                }
            }
            let archived = owned.count - shown.count
            if archived > 0 {
                Section {
                    Button { scope = .archive } label: {
                        HStack {
                            Label("Archiv", systemImage: "archivebox")
                                .foregroundStyle(Theme.textPrimary)
                            Spacer()
                            Text("\(archived)").foregroundStyle(Theme.textSecondary)
                            Chevron()
                        }
                    }
                    .accessibilityIdentifier("archiveRow")
                }
                .id("archiveRow")
            }
        }
    }

    private func rows(_ list: [Bauakte]) -> some View {
        ForEach(list) { bauakte in
            MasterRow(id: bauakte.id, selection: $selection, selects: sizeClass == .regular) {
                BauakteRow(bauakte: bauakte, customerName: bauakte.customerId.flatMap { customers[$0] },
                           today: today[bauakte.id] ?? upcoming[bauakte.id]?.text)
            }
            .swipeActions(edge: .leading) {
                Button { captureFor = bauakte } label: { Label("Foto", systemImage: "camera.fill") }
                    .tint(Theme.accentFill)
            }
            .swipeActions(edge: .trailing) {
                if plans(bauakte) {
                    Button { planFor = bauakte } label: { Label("Einplanen", systemImage: "calendar.badge.plus") }
                        .tint(Theme.accentFill)
                }
                if let url = MapsLink.url(for: bauakte) {
                    Button { openURL(url) } label: { Label("Route", systemImage: "arrow.triangle.turn.up.right.diamond") }
                        .tint(Theme.textSecondary)
                }
            }
            .contextMenu {
                Button("Öffnen", systemImage: "folder") { open(bauakte.id) }
                Button("Foto aufnehmen", systemImage: "camera") { captureFor = bauakte }
                if plans(bauakte) {
                    Button("Einplanen", systemImage: "calendar.badge.plus") { planFor = bauakte }
                }
                if let url = MapsLink.url(for: bauakte) {
                    Button("Route starten", systemImage: "arrow.triangle.turn.up.right.diamond") { openURL(url) }
                }
                if let url = ContactLink.phone(bauakte.siteContactPhone) {
                    Button("Ansprechpartner anrufen", systemImage: "phone") { openURL(url) }
                }
            }
        }
    }

    /// „Einplanen“ nur für die Planung und nicht für Altakten (abgeschlossen, storniert, abgelehnt).
    private func plans(_ bauakte: Bauakte) -> Bool {
        canPlan && !bauakte.phase.isClosed
    }

    private func open(_ id: UUID) {
        if sizeClass == .regular { selection = id } else { path.append(id) }
    }

    // MARK: Laden

    private func reload() async {
        guard let service = model.active?.service else { return }
        all = (try? await service.bauakten(search: search)) ?? []
        if let store = model.active?.sync?.store {
            let sites = MySites(store: store)
            if !loaded { memberOf = await sites.cached() }
            memberOf = await sites.load(using: model.active?.client)
        }
        // Nicht zugeteilte (nicht auf dem Gerät) online dazuholen, soweit die Rechte sie zeigen.
        if owner == .all || !search.isEmpty, let client = model.active?.client {
            let local = Set(all.map(\.id))
            let includeOld = scope == .archive || scope == .all || phaseFilter?.isClosed == true
            let found = (try? await search.isEmpty ? client.allOnlineBauakten(includeOld: includeOld)
                : client.onlineBauakten(search: search, includeOld: includeOld)) ?? []
            others = found.filter { !local.contains($0.id) }
        } else {
            others = []
        }
        let contacts = (try? await service.contacts()) ?? []
        customers = Dictionary(contacts.map { ($0.id, $0.name) }, uniquingKeysWith: { first, _ in first })
        if let store = model.active?.sync?.store {
            enabledPhases = await PhaseConfiguration(store: store).cached()
            let granted = await MyPermissions(store: store).cached()
            canCreate = BauakteRights.orUnknown(granted).createsBauakten
            let modules: AppModules = model.active?.sync?.modules ?? .allOn
            canPlan = modules.isOn(AppModules.planning) && granted.contains("planning.manage")
            let day = CalendarDay.string(.now)
            let planned = (await MyPlanning(store: store).cached())?.range.assignments
                .filter { $0.day >= day }
                .sorted { ($0.day, $0.startTime ?? "99") < ($1.day, $1.startTime ?? "99") } ?? []
            var texts: [UUID: String] = [:]
            var next: [UUID: (day: String, text: String)] = [:]
            for assignment in planned where next[assignment.bauakteId] == nil {
                let text = TodayGlance.appointmentText(day: assignment.day, start: assignment.startText, detail: assignment.crewName, today: day)
                next[assignment.bauakteId] = (assignment.day, text)
                if assignment.day == day { texts[assignment.bauakteId] = text }
            }
            today = texts
            upcoming = next
        }
        loaded = true
        applyShotScene()
    }

    /// Screenshot-Modus: Baustelle oder Anlage öffnen.
    private func applyShotScene() {
        guard let scene = shotScene, scene != "baustellen", scene != "baustellen-filter", scene != "baustellen-archiv", path.isEmpty, selection == nil, !creating else { return }
        if scene.hasPrefix("neu-") {
            creating = true
        } else if scene == "erstbegehung-offen", let planned = all.first(where: { $0.status == .planned && !$0.initialInspectionWaived }) {
            // Hinweiskarte „Erstbegehung noch nicht ausgeführt“ mit „Erstbegehung nicht erforderlich“.
            open(planned.id)
        } else if scene == "erstbegehung-entfaellt", let waived = all.first(where: \.initialInspectionWaived) {
            open(waived.id)
        } else if scene.hasPrefix("archiv-"), let archived = all.first(where: { $0.id.uuidString.lowercased() == DemoContent.kita }) {
            // Ausgelagerte Akte (Kindergarten, abgeschlossen): Fotos und Dokumente mit Archiv-Symbol.
            open(archived.id)
        } else if let first = all.first(where: { $0.status == .inProgress }) ?? all.first {
            open(first.id)
        }
    }
}

/// Navigation in der Karten-App des Systems statt eingebetteter Fremdkarte (02, Abschnitt 4). Nicht den Link des Servers
/// (`navigationUrl`) öffnen: Er führt für die Weboberfläche zu OpenStreetMap in den Browser.
enum MapsLink {
    static func url(for bauakte: Bauakte) -> URL? {
        var components = URLComponents(string: "https://maps.apple.com/")
        if let latitude = bauakte.latitude, let longitude = bauakte.longitude {
            components?.queryItems = [URLQueryItem(name: "daddr", value: "\(latitude),\(longitude)")]
        } else if let address = bauakte.addressLine {
            components?.queryItems = [URLQueryItem(name: "daddr", value: address)]
        } else {
            return nil
        }
        return components?.url
    }

    /// Route zu einer Adresse ohne Koordinaten.
    static func url(address: String?) -> URL? {
        guard let address, !address.trimmingCharacters(in: .whitespaces).isEmpty else { return nil }
        var components = URLComponents(string: "https://maps.apple.com/")
        components?.queryItems = [URLQueryItem(name: "daddr", value: address)]
        return components?.url
    }
}

/// Telefon und E-Mail als Systemlinks (Anruf über die Telefon-App, E-Mail über die Mail-App).
enum ContactLink {
    static func phone(_ number: String?) -> URL? {
        guard let number else { return nil }
        let digits = number.filter { $0.isNumber || $0 == "+" }
        return digits.count >= 3 ? URL(string: "tel:\(digits)") : nil
    }

    static func email(_ address: String?) -> URL? {
        guard let address = address?.trimmingCharacters(in: .whitespaces), address.contains("@") else { return nil }
        return URL(string: "mailto:\(address.addingPercentEncoding(withAllowedCharacters: .urlUserAllowed) ?? address)")
    }
}
