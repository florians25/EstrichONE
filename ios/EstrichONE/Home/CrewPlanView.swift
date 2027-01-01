import EstrichCore
import SwiftUI

/// „Wer fährt wohin“ je Kolonne (`GET /planning/day/{day}`), für Planer als „Kolonnen und Fahrzeuge“ aus der Disposition: Tag wählen, je Kolonne Besetzung, Fahrzeuge und die
/// Baustellen in Fahrtreihenfolge mit Uhrzeit, Adresse (Route), Ansprechpartner (Anruf) und Notizen. Meine Kolonne steht
/// oben und ist hervorgehoben; Freigabestand und Änderungen seit der Freigabe sind markiert.
///
/// Schnelldisposition (Recht zur Planung): Baustelle zuweisen, verschieben (Tag/Kolonne/Uhrzeit), entfernen,
/// Reihenfolge ziehen, Mitarbeiter oder Fahrzeug tauschen – über dieselben Endpunkte wie das Cockpit im Web. Ohne
/// Verbindung werden Änderungen vorgemerkt und beim nächsten Laden gesendet.
struct CrewPlanView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var day: Date
    @State private var plan: DayPlan?
    @State private var loadedAt: Date?
    @State private var isCurrent = true
    @State private var message: String?
    @State private var loading = false
    @State private var pending: [PlanningOutbox.Entry] = []
    @State private var toast: BannerMessage?
    @State private var notice: [String] = []
    @State private var sheet: PlanSheet?
    @State private var removing: DayPlan.Stop?
    @State private var choosingDate = false
    @State private var editMode: EditMode = .inactive
    @State private var showsPending = false
    @State private var releasing = false
    /// Verfügbare Breite: ab etwa iPad-Hochformat Kolonnen als Karten nebeneinander.
    @State private var width: CGFloat = 0

    /// Breite Darstellung (iPad): Kolonnen als Raster; zum Sortieren wieder die Liste (Ziehen nur dort).
    private var usesBoard: Bool { sizeClass == .regular && width >= 680 && !editMode.isEditing && plan != nil }

    init(initialDay: Date = .now) {
        _day = State(initialValue: Calendar.current.startOfDay(for: initialDay))
    }

    private var dayText: String { CalendarDay.string(day) }

    var body: some View {
        Group {
            if usesBoard, let plan {
                board(plan)
            } else {
                list
            }
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .background(Theme.canvas)
        .overlay { if loading && plan == nil { ListSkeleton() } }
        .pageTitle(plan?.canPlan == true ? "Kolonnen und Fahrzeuge" : "Wer fährt wohin")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Menu { WeekMenu(day: $day) { choosingDate = true } } label: { Label("Tag wählen", systemImage: "calendar") }
                    .accessibilityIdentifier("dayMenu")
            }
            if plan?.canPlan == true, plan?.crews.contains(where: { $0.stops.count > 1 }) == true {
                ToolbarItem(placement: .primaryAction) {
                    // Als Symbol wie die Nachbarn: Der Text passte auf dem iPad nicht neben die Reiter.
                    Button { withAnimation { editMode = editMode.isEditing ? .inactive : .active } } label: {
                        Image(systemName: editMode.isEditing ? "checkmark" : "arrow.up.arrow.down")
                    }
                    .accessibilityLabel(editMode.isEditing ? "Reihenfolge fertig" : "Reihenfolge ändern")
                    .accessibilityIdentifier("reorderButton")
                }
            }
        }
        .task(id: dayText) { await load() }
        .refreshable { await load() }
        .largeSheet(item: $sheet) { sheet in sheetView(sheet) }
        .largeSheet(isPresented: $choosingDate) {
            NavigationStack {
                DatePicker("Tag", selection: $day, displayedComponents: .date)
                    .datePickerStyle(.graphical)
                    .padding()
                    .pageTitle("Tag wählen")
                    .navigationBarTitleDisplayMode(.inline)
                    .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { choosingDate = false } } }
            }
        }
        .largeSheet(isPresented: $showsPending) { PendingPlanChangesView(entries: $pending, outbox: outbox) }
        .confirmationDialog("Aus dem Plan nehmen?", isPresented: Binding { removing != nil } set: { if !$0 { removing = nil } },
                            titleVisibility: .visible, presenting: removing) { stop in
            Button("„\(stop.title)“ entfernen", role: .destructive) {
                Task { await perform(.remove(id: stop.assignmentId, title: stop.title)) }
            }
        } message: { stop in
            Text("\(stop.activity) am \(day.formatted(.dateTime.weekday(.wide).day().month())) wird gelöscht.")
        }
        .toast($toast)
        .sensoryFeedback(.success, trigger: plan)
    }

    /// Liste (iPhone, schmale Fenster, Reihenfolge ändern).
    private var list: some View {
        // Umsortieren durch Ziehen kann nur die Systemliste.
        List(system: editMode.isEditing) {
            Section {
                DayStrip(day: $day)
            }
            .freeRow()
            .rowInsets(EdgeInsets(top: 0, leading: 0, bottom: 0, trailing: 0))
            statusSection
            if let plan {
                ForEach(plan.sortedCrews) { crew in crewSection(crew, plan: plan) }
                if !plan.withoutCrew.isEmpty {
                    Section {
                        ForEach(plan.withoutCrew) { stop in stopRow(stop, crew: nil, plan: plan) }
                    } header: {
                        Text("Ohne Kolonne")
                    }
                }
                peopleSection(plan)
            } else if !loading, let message {
                Section { EmptyStateView(symbol: "calendar.badge.exclamationmark", title: "Keine Planung", message: message) }
            }
        }
        .listStyle(.insetGrouped)
        .listSectionSpacing(.compact)
        .environment(\.editMode, $editMode)
    }

    /// Raster für breite Bildschirme: je Kolonne eine Karte, nebeneinander (iPad hoch zwei, quer drei Spalten).
    private func board(_ plan: DayPlan) -> some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Space.l) {
                DayStrip(day: $day)
                    .padding(.top, Space.s)
                let lines = statusLines
                ForEach(lines.indices, id: \.self) { index in lines[index] }
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 340), spacing: Space.l, alignment: .top)],
                          alignment: .leading, spacing: Space.l) {
                    ForEach(plan.sortedCrews) { crew in crewCard(crew, plan: plan) }
                    if !plan.withoutCrew.isEmpty {
                        boardCard {
                            Text("Ohne Kolonne").font(Typo.headline).padding(Space.m)
                            stopList(plan.withoutCrew, crew: nil, plan: plan)
                        }
                    }
                    peopleCard(plan)
                }
            }
            .padding(.horizontal, Space.l)
            .padding(.bottom, Space.xl)
        }
        .accessibilityIdentifier("dispatchBoard")
    }

    private func crewCard(_ crew: DayPlan.Crew, plan: DayPlan) -> some View {
        boardCard {
            CrewCardHeader(crew: crew, canPlan: plan.canPlan, canSwapCrews: plan.crews.count > 1) { action in
                switch action {
                case .assign: sheet = .assign(crew: crew)
                case .swapPerson: sheet = .swap(crew: crew, vehicle: false)
                case .swapVehicle: sheet = .swap(crew: crew, vehicle: true)
                case .swapCrews: sheet = .swapCrews(crew: crew)
                }
            }
            .padding(Space.m)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(crew.isMine ? Theme.accentSoft : Theme.surface)
            if crew.stops.isEmpty {
                Divider()
                Text(crew.available.isEmpty ? "Heute nicht besetzt" : "Noch keine Baustelle")
                    .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    .padding(Space.m)
            } else {
                Divider()
                stopList(crew.stops, crew: crew, plan: plan)
            }
            if plan.canPlan {
                Divider()
                Button { sheet = .assign(crew: crew) } label: {
                    Label("Baustelle zuweisen", systemImage: "plus")
                        .font(Typo.subheadStrong)
                        .frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .foregroundStyle(Theme.accent)
                .padding(.horizontal, Space.m)
                .accessibilityIdentifier("assign-\(crew.name)")
            }
        }
    }

    /// Baustellen einer Karte; Aktionen über das Kontextmenü (lange drücken bzw. Rechtsklick).
    private func stopList(_ stops: [DayPlan.Stop], crew: DayPlan.Crew?, plan: DayPlan) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            ForEach(Array(stops.enumerated()), id: \.element.id) { index, stop in
                if index > 0 { Divider().padding(.leading, Space.m) }
                stopRow(stop, crew: crew, plan: plan)
                    .padding(.horizontal, Space.m)
                    .padding(.vertical, Space.s)
                    .background(Theme.surface)
            }
        }
    }

    @ViewBuilder
    private func peopleCard(_ plan: DayPlan) -> some View {
        if !plan.free.isEmpty || !plan.absent.isEmpty {
            boardCard {
                VStack(alignment: .leading, spacing: Space.s) {
                    Text("Mitarbeiter").font(Typo.headline)
                    if !plan.free.isEmpty {
                        Label("Frei: \(plan.free.map(\.name).joined(separator: ", "))", systemImage: "person.badge.clock")
                    }
                    if !plan.absent.isEmpty {
                        Label("Abwesend: \(plan.absent.map { "\($0.name) (\($0.absenceNote ?? "abwesend"))" }.joined(separator: ", "))",
                              systemImage: "person.fill.xmark")
                    }
                }
                .font(Typo.subhead)
                .padding(Space.m)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
    }

    private func boardCard<Content: View>(@ViewBuilder _ content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 0) { content() }
            .clipShape(RoundedRectangle(cornerRadius: Radius.xl, style: .continuous))
            .card()
    }

    // MARK: Abschnitte

    @ViewBuilder
    private var statusSection: some View {
        let lines = statusLines
        if !lines.isEmpty {
            Section {
                ForEach(lines.indices, id: \.self) { index in lines[index] }
            }
            .freeCardRow()
        }
    }

    private var statusLines: [AnyView] {
        var lines: [AnyView] = []
        if !isCurrent, let loadedAt {
            lines.append(AnyView(NoticeLine(tone: .neutral, text: "Keine Verbindung, Stand \(loadedAt.shortStamp)",
                                            symbol: "wifi.slash")))
        }
        if !pending.isEmpty {
            let failed = pending.contains { $0.error != nil }
            lines.append(AnyView(NoticeLine(tone: failed ? .danger : .warning,
                                            text: failed ? "Vorgemerkte Änderung abgelehnt" : "\(pending.count) \(pending.count == 1 ? "Änderung" : "Änderungen") vorgemerkt, Versand bei Verbindung",
                                            symbol: "tray.and.arrow.up", actionTitle: "Anzeigen") { showsPending = true }))
        }
        if let holiday = plan?.holiday {
            lines.append(AnyView(NoticeLine(tone: .info, text: "Feiertag: \(holiday)", symbol: "calendar")))
        }
        if let plan, plan.stopCount > 0 || plan.release != nil {
            // Eine ruhige Statuszeile: Freigabestand, kleine Schaltfläche, entfallene Einsätze zum Aufklappen.
            if let release = plan.release {
                let when = release.releasedAt.shortStamp
                let changed = release.changedCount
                lines.append(AnyView(PlanStatusBar(
                    tone: changed > 0 ? .warning : .success,
                    title: "Freigegeben \(when)",
                    detail: changed > 0 ? "\(changed) \(changed == 1 ? "Änderung" : "Änderungen") seit Freigabe" : "von \(release.releasedByName)",
                    actionTitle: plan.canPlan ? "Freigabe" : nil,
                    action: plan.canPlan ? { sheet = .release } : nil,
                    removed: release.removed.map { "\($0.title), \($0.activity)" })
                    .accessibilityIdentifier("releaseStatus")))
            } else {
                lines.append(AnyView(PlanStatusBar(
                    tone: .warning, title: "Entwurf", detail: "Noch nicht freigegeben",
                    actionTitle: plan.canPlan ? "Freigeben" : nil, action: plan.canPlan ? { sheet = .release } : nil, removed: [])
                    .accessibilityIdentifier("releaseStatus")))
            }
        }
        for warning in notice {
            lines.append(AnyView(NoticeLine(tone: .warning, text: warning, symbol: "exclamationmark.triangle")))
        }
        return lines
    }

    @ViewBuilder
    private func crewSection(_ crew: DayPlan.Crew, plan: DayPlan) -> some View {
        Section {
            CrewCardHeader(crew: crew, canPlan: plan.canPlan && !editMode.isEditing, canSwapCrews: plan.crews.count > 1) { action in
                switch action {
                case .assign: sheet = .assign(crew: crew)
                case .swapPerson: sheet = .swap(crew: crew, vehicle: false)
                case .swapVehicle: sheet = .swap(crew: crew, vehicle: true)
                case .swapCrews: sheet = .swapCrews(crew: crew)
                }
            }
            .selectedRow(crew.isMine)
            if crew.stops.isEmpty {
                Text(crew.available.isEmpty ? "Heute nicht besetzt" : "Noch keine Baustelle")
                    .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            }
            ForEach(crew.stops) { stop in stopRow(stop, crew: crew, plan: plan) }
                .onMove { from, to in
                    var ids = crew.stops.map(\.assignmentId)
                    ids.move(fromOffsets: from, toOffset: to)
                    // Uhrzeiten bleiben in ihrer Reihenfolge, die Baustellen tauschen die Plätze.
                    let times = crew.stops.map(\.startTime)
                    Task { await perform(.order(crewId: crew.id, day: dayText, assignmentIds: ids, startTimes: times)) }
                }
                .moveDisabled(!plan.canPlan)
            if plan.canPlan, !editMode.isEditing {
                Button { sheet = .assign(crew: crew) } label: { Label("Baustelle zuweisen", systemImage: "plus") }
                    .accessibilityIdentifier("assign-\(crew.name)")
            }
        }
    }

    /// Baustelle mit Bauakte (Tippen), für Planer rechts ein sichtbares Menü; dieselben Aktionen beim Wischen und lange Drücken.
    private func stopRow(_ stop: DayPlan.Stop, crew: DayPlan.Crew?, plan: DayPlan) -> some View {
        HStack(alignment: .top, spacing: Space.xs) {
            if usesBoard {
                NavigationLink(value: HomeRoute.bauakte(stop.bauakteId)) {
                    StopRow(stop: stop, tint: Color(hexString: crew?.color) ?? Theme.accent)
                }
                .buttonStyle(.plain)
            } else {
                // In der Liste ohne Pfeil: die ganze Zeile öffnet die Bauakte, Adresse und Anruf bleiben eigene Schaltflächen.
                StopRow(stop: stop, tint: Color(hexString: crew?.color) ?? Theme.accent)
                    .background {
                        NavigationLink(value: HomeRoute.bauakte(stop.bauakteId)) { EmptyView() }
                            .opacity(0)
                    }
            }
            if plan.canPlan, !editMode.isEditing {
                Menu {
                    stopActions(stop, crew: crew)
                } label: {
                    CardMenuLabel()
                }
                .buttonStyle(.borderless)
                .accessibilityLabel("Aktionen für \(stop.title)")
                .accessibilityIdentifier("stopMenu-\(stop.title)")
            }
        }
        .swipeActions(edge: .trailing) {
            if plan.canPlan {
                Button("Entfernen", systemImage: "trash", role: .destructive) { removing = stop }
                Button("Verschieben", systemImage: "arrow.right.circle") { sheet = .move(stop: stop, crewId: crew?.id, timeOnly: false) }
                    .tint(Theme.accentFill)
                if crew != nil {
                    Button("Freier Tag", systemImage: "calendar.badge.plus") {
                        Task { await perform(.nextFreeDay(id: stop.assignmentId, title: stop.title)) }
                    }
                    .tint(Theme.success)
                }
            }
        }
        .swipeActions(edge: .leading) {
            if plan.canPlan {
                Button("Morgen", systemImage: "forward") {
                    let next = CalendarDay.string(Calendar.current.date(byAdding: .day, value: 1, to: day) ?? day)
                    Task { await perform(.move(id: stop.assignmentId, title: stop.title, day: next, crewId: nil, startTime: nil, endTime: nil,
                                               setTime: false)) }
                }
                .tint(Theme.warning)
            }
        }
        .contextMenu {
            if plan.canPlan { stopActions(stop, crew: crew) }
        }
    }

    /// Aktionen eines Einsatzes (Menü und lange Drücken): verschieben, Uhrzeit, nächster freier Tag, aus dem Plan nehmen.
    @ViewBuilder
    private func stopActions(_ stop: DayPlan.Stop, crew: DayPlan.Crew?) -> some View {
        Button("Verschieben", systemImage: "arrow.right.circle") { sheet = .move(stop: stop, crewId: crew?.id, timeOnly: false) }
        Button("Uhrzeit ändern", systemImage: "clock") { sheet = .move(stop: stop, crewId: crew?.id, timeOnly: true) }
        if crew != nil {
            Button("Auf nächsten freien Tag", systemImage: "calendar.badge.plus") {
                Task { await perform(.nextFreeDay(id: stop.assignmentId, title: stop.title)) }
            }
        }
        Divider()
        Button("Aus dem Plan nehmen", systemImage: "trash", role: .destructive) { removing = stop }
    }

    @ViewBuilder
    private func peopleSection(_ plan: DayPlan) -> some View {
        if !plan.free.isEmpty || !plan.absent.isEmpty {
            Section {
                // Namen unter der Bezeichnung, linksbündig umbrochen (`ValueRow`).
                if !plan.free.isEmpty {
                    ValueRow("Frei", value: plan.free.map(\.name).joined(separator: ", "), symbol: "person.badge.clock")
                }
                if !plan.absent.isEmpty {
                    ValueRow("Abwesend", value: plan.absent.map { "\($0.name) (\($0.absenceNote ?? "abwesend"))" }.joined(separator: ", "),
                             symbol: "person.fill.xmark")
                }
            } header: {
                Text("Mitarbeiter")
            }
            .font(Typo.subhead)
        }
    }

    @ViewBuilder
    private func sheetView(_ sheet: PlanSheet) -> some View {
        if let plan {
            switch sheet {
            case let .assign(crew):
                // Dasselbe kompakte Blatt wie in der Bauakte; Kolonne und Tag sind vorbelegt.
                QuickPlanSheet(initialDay: day, initialCrew: crew.id) { result in
                    self.sheet = nil
                    if let result { Task { await perform(result.change) } }
                }
            case let .move(stop, crewId, timeOnly):
                MoveStopSheet(stop: stop, crewId: crewId, day: day, plan: plan, timeOnly: timeOnly) { change in
                    self.sheet = nil
                    if let change { Task { await perform(change) } }
                }
            case let .swap(crew, vehicle):
                SwapRosterSheet(crew: crew, day: dayText, plan: plan, vehicle: vehicle) { change in
                    self.sheet = nil
                    if let change { Task { await perform(change) } }
                }
            case let .swapCrews(crew):
                SwapCrewsSheet(crew: crew, day: dayText, plan: plan) { change in
                    self.sheet = nil
                    if let change { Task { await perform(change) } }
                }
            case .release:
                ReleasePlanSheet(day: day, plan: plan) { action in
                    self.sheet = nil
                    if let action { Task { await release(action) } }
                }
            }
        }
    }

    // MARK: Laden und Ändern

    private var outbox: PlanningOutbox? { model.active?.sync.map { PlanningOutbox(store: $0.store) } }

    private func load() async {
        guard let active = model.active else { return }
        loading = true
        defer { loading = false }
        notice = []
        if let outbox, !(await outbox.entries()).isEmpty {
            let result = await outbox.flush(using: active.client)
            if result.sent > 0 { toast = "\(result.sent) vorgemerkte \(result.sent == 1 ? "Änderung" : "Änderungen") gesendet" }
            notice = result.warnings
        }
        pending = await outbox?.entries() ?? []
        let requested = dayText
        do throws(APIError) {
            let fresh = try await active.client.dayPlan(requested)
            guard requested == dayText else { return }
            plan = fresh
            loadedAt = .now
            isCurrent = true
            message = nil
            await DayPlanStore.save(fresh, day: requested, model: model)
        } catch {
            guard requested == dayText else { return }
            if error.status == 403 {
                plan = nil
                message = "Für die Planung fehlt Ihnen die Berechtigung."
                return
            }
            if let stored = await DayPlanStore.cached(day: requested, model: model) {
                plan = stored.plan
                loadedAt = stored.loadedAt
                isCurrent = false
            } else {
                plan = nil
                isCurrent = false
                message = error == .offline ? "Ohne Verbindung ist die Planung für diesen Tag nicht verfügbar." : error.message
            }
        }
        if let shotScene, plan?.canPlan == true, sheet == nil, let crew = plan?.sortedCrews.first {
            try? await Task.sleep(for: .milliseconds(400))
            switch shotScene {
            case "dispo-zuweisen": sheet = .assign(crew: crew)
            case "dispo-verschieben":
                if let stop = plan?.crews.flatMap(\.stops).first { sheet = .move(stop: stop, crewId: plan?.crew(of: stop.assignmentId)?.id, timeOnly: false) }
            case "dispo-tauschen": sheet = .swap(crew: crew, vehicle: false)
            case "dispo-fahrzeug": sheet = .swap(crew: crew, vehicle: true)
            case "dispo-kolonnen": sheet = .swapCrews(crew: crew)
            case "dispo-freigabe": sheet = .release
            // Kurzmeldung nach dem Freigeben (Darstellung der Meldung über dem Tagesstreifen).
            case "dispo-meldung": toast = "Plan freigegeben"
            default: break
            }
        }
    }

    /// Online sofort an den Server; ohne Verbindung vormerken.
    private func perform(_ change: PlanChange) async {
        guard let active = model.active else { return }
        removing = nil
        do throws(APIError) {
            let result = try await active.client.apply(change)
            notice = result.warnings
            if let fresh = result.plan, fresh.day == dayText {
                plan = fresh
            }
            toast = .success(Self.doneText(change))
            if let movedTo = result.movedTo {
                toast = "Verschoben auf \(CalendarDay.date(movedTo)?.formatted(.dateTime.weekday(.wide).day().month()) ?? movedTo)"
            }
            await load()
            notice = result.warnings
        } catch {
            if error == .offline, let outbox {
                try? await outbox.add(change)
                pending = await outbox.entries()
                toast = .info("Keine Verbindung, Änderung vorgemerkt")
            } else {
                toast = .error(error.serverMessage ?? error.message)
            }
        }
    }

    private static func doneText(_ change: PlanChange) -> String {
        switch change {
        case .assign: "Eingeplant"
        case .move: "Verschoben"
        case .remove: "Aus dem Plan genommen"
        case .order: "Reihenfolge gesichert"
        case .swap: "Besetzung geändert"
        case .nextFreeDay: "Auf den nächsten freien Tag gelegt"
        case .swapCrews: "Kolonnen getauscht"
        case .staff: "Besetzung geändert"
        case .staffNew: "Eingeplant"
        }
    }

    /// Freigeben bzw. Freigabe zurücknehmen – nur online (hält den aktuellen Stand fest).
    private func release(_ action: ReleasePlanSheet.Action) async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            switch action {
            case let .release(from, to, note):
                let infos = try await client.releasePlan(from: from, to: to, note: note)
                toast = infos.count > 1 ? "\(infos.count) Tage freigegeben" : "Plan freigegeben"
            case let .withdraw(day):
                try await client.withdrawRelease(day: day)
                toast = "Freigabe zurückgenommen"
            }
            await load()
        } catch {
            toast = .error(error == .offline ? "Freigeben geht nur mit Verbindung." : (error.serverMessage ?? error.message))
        }
    }
}

/// Zuletzt geladener Tagesplan je Tag im lokalen Speicher (Tagesansicht und „Disposition heute“ auf der Startseite).
enum DayPlanStore {
    struct Stored: Codable {
        let plan: DayPlan
        let loadedAt: Date
    }

    private static func key(_ day: String) -> String { "day_plan_\(day)" }

    @MainActor
    static func cached(day: String, model: AppModel) async -> Stored? {
        guard let store = model.active?.sync?.store, let text = try? await store.meta(key(day)) else { return nil }
        return try? JSONCoding.decoder.decode(Stored.self, from: Data(text.utf8))
    }

    @MainActor
    static func save(_ plan: DayPlan, day: String, model: AppModel) async {
        guard let data = try? JSONCoding.encoder.encode(Stored(plan: plan, loadedAt: .now)) else { return }
        try? await model.active?.sync?.store.setMeta(key(day), String(decoding: data, as: UTF8.self))
    }

    /// Frisch vom Server (und gespeichert), sonst der zuletzt geladene Stand.
    @MainActor
    static func load(day: String, model: AppModel) async -> DayPlan? {
        guard let client = model.active?.client else { return nil }
        do throws(APIError) {
            let plan = try await client.dayPlan(day)
            await save(plan, day: day, model: model)
            return plan
        } catch {
            return await cached(day: day, model: model)?.plan
        }
    }
}

/// Offene Blätter der Schnelldisposition.
enum PlanSheet: Identifiable {
    case assign(crew: DayPlan.Crew)
    case move(stop: DayPlan.Stop, crewId: UUID?, timeOnly: Bool)
    case swap(crew: DayPlan.Crew, vehicle: Bool)
    case swapCrews(crew: DayPlan.Crew)
    case release

    var id: String {
        switch self {
        case let .assign(crew): "assign-\(crew.id)"
        case let .move(stop, _, timeOnly): "move-\(stop.id)-\(timeOnly)"
        case let .swap(crew, vehicle): "swap-\(crew.id)-\(vehicle)"
        case let .swapCrews(crew): "swap-crews-\(crew.id)"
        case .release: "release"
        }
    }
}

// MARK: Bausteine

/// Woche von Montag bis Sonntag als Karte, der gewählte Tag in Markenblau. Seitlich wischen wechselt die Woche; im Menü der Seite
/// stehen dieselben Wege als Text (`WeekMenu`).
struct DayStrip: View {
    @Binding var day: Date

    var body: some View {
        HStack(spacing: 0) {
            ForEach(Self.week(of: day), id: \.self) { date in tile(date) }
        }
        .padding(.horizontal, Space.xs)
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity)
        .card()
        .contentShape(Rectangle())
        .simultaneousGesture(DragGesture(minimumDistance: 28).onEnded { value in
            guard abs(value.translation.width) > 50, abs(value.translation.width) > 2 * abs(value.translation.height) else { return }
            withAnimation(.snappy) { day = Self.shifted(day, weeks: value.translation.width < 0 ? 1 : -1) }
        })
        .dynamicTypeSize(...DynamicTypeSize.xxLarge)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("dayStrip")
    }

    private func tile(_ date: Date) -> some View {
        let calendar = Calendar.current
        let selected = calendar.isDate(date, inSameDayAs: day)
        let today = calendar.isDateInToday(date)
        return Button { withAnimation(.snappy) { day = date } } label: {
            VStack(spacing: Space.xs) {
                Text(String(date.formatted(.dateTime.weekday(.abbreviated)).prefix(2)))
                    .font(Typo.labelStrong)
                    .foregroundStyle(today ? Theme.accent : Theme.textSecondary)
                Text(date.formatted(.dateTime.day()).replacingOccurrences(of: ".", with: ""))
                    .font(.body.weight(.bold).monospacedDigit())
                    .foregroundStyle(selected ? Theme.onBrand : today ? Theme.accent : Theme.textPrimary)
                    .frame(width: 38, height: 38)
                    .background(selected ? Theme.brand : .clear, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
            }
            .frame(maxWidth: .infinity)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(date.formatted(date: .complete, time: .omitted) + (today ? ", heute" : ""))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    /// Montag bis Sonntag der Woche, in der der Tag liegt.
    static func week(of day: Date) -> [Date] {
        var calendar = Calendar.current
        calendar.firstWeekday = 2
        let start = calendar.dateInterval(of: .weekOfYear, for: day)?.start ?? calendar.startOfDay(for: day)
        return (0..<7).compactMap { calendar.date(byAdding: .day, value: $0, to: start) }
    }

    static func shifted(_ day: Date, weeks: Int) -> Date { Calendar.current.date(byAdding: .day, value: 7 * weeks, to: day) ?? day }
}

/// Menüpunkte zum Blättern: heute, Woche vor und zurück, Tag im Kalender wählen.
struct WeekMenu: View {
    @Binding var day: Date
    let openCalendar: () -> Void

    var body: some View {
        Section {
            if !Calendar.current.isDateInToday(day) {
                Button("Heute", systemImage: "sun.max") { day = Calendar.current.startOfDay(for: .now) }
            }
            Button("Nächste Woche", systemImage: "chevron.right") { day = DayStrip.shifted(day, weeks: 1) }
            Button("Vorherige Woche", systemImage: "chevron.left") { day = DayStrip.shifted(day, weeks: -1) }
            Button("Tag wählen", systemImage: "calendar", action: openCalendar)
                .accessibilityIdentifier("chooseDay")
        }
    }
}

/// Kopf einer Kolonne: Farbe, Name, „Meine Kolonne“, Leitung, Besetzung (Abwesende markiert), Fahrzeuge, Konflikte.
struct CrewCardHeader: View {
    enum Action { case assign, swapPerson, swapVehicle, swapCrews }

    let crew: DayPlan.Crew
    let canPlan: Bool
    var canSwapCrews = true
    let action: (Action) -> Void

    /// Besetzung ohne Abwesende (die stehen als Hinweis darunter).
    private var memberText: String {
        PersonName.list(crew.members.filter { $0.absenceNote == nil }
            .map { $0.name + ($0.name == crew.leaderName ? " (Leitung)" : "") })
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(alignment: .center, spacing: Space.s) {
                RoundedRectangle(cornerRadius: 2).fill(Color(hexString: crew.color) ?? Theme.accent).frame(width: 4, height: 20)
                Text(crew.name).font(Typo.headline).foregroundStyle(Theme.textPrimary)
                if crew.isMine {
                    Text("Meine")
                        .font(Typo.labelStrong)
                        .foregroundStyle(Theme.accent)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 2)
                        .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.chip, style: .continuous))
                        .accessibilityLabel("Meine Kolonne")
                }
                Spacer(minLength: Space.s)
                if canPlan { adjustMenu }
            }
            .frame(minHeight: 32)
            // Besetzung und Geräte als ruhige Textzeilen statt vieler Chips.
            if !memberText.isEmpty {
                rosterLine(memberText, symbol: "person.2.fill")
            }
            if !crew.vehicles.isEmpty {
                rosterLine(crew.vehicles.map(\.name).joined(separator: ", "), symbol: "truck.box.fill")
            }
            ForEach(crew.members.filter { $0.absenceNote != nil }) { member in
                rosterLine("\(PersonName.short(member.name)), \(member.absenceNote ?? "abwesend")", symbol: "person.fill.xmark", tint: Theme.warning)
            }
            if crew.rosterChanged {
                rosterLine("Besetzung geändert", symbol: "arrow.triangle.swap", tint: Theme.accent)
            }
            if let note = crew.rosterNote {
                Text(note).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
            ForEach(crew.conflicts, id: \.self) { warning in
                rosterLine(warning, symbol: "exclamationmark.triangle.fill", tint: Theme.warning)
            }
        }
        .padding(.vertical, Space.xxs)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("crew-\(crew.name)")
    }

    private func rosterLine(_ text: String, symbol: String, tint: Color = Theme.textSecondary) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            Image(systemName: symbol)
                .font(.caption2)
                .foregroundStyle(tint)
                .frame(width: 16)
                .accessibilityHidden(true)
            Text(text)
                .font(Typo.meta)
                .foregroundStyle(tint)
                .fixedSize(horizontal: false, vertical: true)
        }
        .padding(.leading, 12)
    }

    /// Eine kleine Schaltfläche statt drei großer: Tauschen und Zuweisen im Menü, jeweils voll beschriftet.
    private var adjustMenu: some View {
        Menu {
            Button("Baustelle zuweisen", systemImage: "plus") { action(.assign) }
            Section("Tauschen") {
                Button("Mitarbeiter tauschen", systemImage: "person.2.badge.gearshape") { action(.swapPerson) }
                    .accessibilityIdentifier("swapPerson-\(crew.name)")
                Button("Fahrzeug tauschen", systemImage: "truck.box") { action(.swapVehicle) }
                    .accessibilityIdentifier("swapVehicle-\(crew.name)")
                if canSwapCrews {
                    Button("Kolonnen tauschen", systemImage: "arrow.left.arrow.right") { action(.swapCrews) }
                        .accessibilityIdentifier("swapCrews-\(crew.name)")
                }
            }
        } label: {
            Label("Anpassen", systemImage: "slider.horizontal.3")
                .labelStyle(TightLabelStyle())
                .font(Typo.metaStrong)
                .foregroundStyle(Theme.accent)
                .padding(.horizontal, 10)
                .padding(.vertical, 5)
                .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.chip, style: .continuous))
                .fixedSize()
        }
        .buttonStyle(.borderless)
        .accessibilityIdentifier("crewMenu-\(crew.name)")
    }
}

/// Freigabestand des Tages als eine kompakte Zeile: Symbol, Stand, kleine Schaltfläche; entfallene Einsätze aufklappbar.
struct PlanStatusBar: View {
    let tone: Callout.Tone
    let title: String
    var detail: String?
    var actionTitle: String?
    var action: (() -> Void)?
    var removed: [String] = []
    /// So hoch wie die Karte daneben (iPad).
    var fillsHeight = false
    @State private var showsRemoved = false

    /// Freigegeben und unverändert: weiße Karte. Entwurf und Änderungen warten auf die Freigabe: Bernstein.
    private var isDone: Bool { tone == .success }
    private var shape: RoundedRectangle { RoundedRectangle(cornerRadius: Radius.xl, style: .continuous) }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(alignment: .center, spacing: 10) {
                VStack(alignment: .leading, spacing: 1) {
                    Text(title).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                    if let detail {
                        Text(detail).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    }
                }
                .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: Space.s)
                if let actionTitle, let action {
                    Button(actionTitle, action: action)
                        .estrichButton(isDone ? .secondary : .primary)
                        .fixedSize()
                }
            }
            if !removed.isEmpty {
                Button {
                    withAnimation(.snappy) { showsRemoved.toggle() }
                } label: {
                    HStack(spacing: 6) {
                        Text("\(removed.count) \(removed.count == 1 ? "Einsatz" : "Einsätze") entfallen")
                        Image(systemName: "chevron.down")
                            .font(.caption2.weight(.semibold))
                            .rotationEffect(.degrees(showsRemoved ? 180 : 0))
                    }
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .frame(minHeight: 28)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("removedToggle")
                if showsRemoved {
                    VStack(alignment: .leading, spacing: 4) {
                        ForEach(removed, id: \.self) { line in
                            Text(line).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        }
                    }
                }
            }
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.m)
        .frame(maxWidth: .infinity, maxHeight: fillsHeight ? .infinity : nil, alignment: .leading)
        .background(isDone ? Theme.surface : Theme.hint, in: shape)
        .overlay(shape.strokeBorder(isDone ? Theme.separator : Theme.hintBorder, lineWidth: 1).allowsHitTesting(false))
        .accessibilityElement(children: .contain)
    }
}

/// Baustelle in der Fahrtreihenfolge: Nummer, Uhrzeit, Titel, Tätigkeit, Adresse mit Route, Ansprechpartner mit Anruf,
/// Notiz, Hinweise, Markierung „Neu“/„Geändert“ seit der Freigabe.
struct StopRow: View {
    let stop: DayPlan.Stop
    var tint: Color = Theme.accent
    @Environment(\.openURL) private var openURL

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            Text("\(stop.order)")
                .font(.subheadline.weight(.bold).monospacedDigit())
                .foregroundStyle(tint)
                .frame(width: 28, height: 28)
                .background(tint.opacity(0.14), in: Circle())
                .accessibilityLabel("Station \(stop.order)")
            VStack(alignment: .leading, spacing: 4) {
                HStack(spacing: Space.s) {
                    Text(stop.timeText).font(Typo.subheadStrong.monospacedDigit()).foregroundStyle(Theme.textPrimary)
                    if let change = stop.change {
                        Chip(text: change == "new" ? "Neu" : "Geändert", tone: .accent)
                    }
                }
                Text([stop.number, stop.title].compactMap { $0 }.joined(separator: ", "))
                    .font(Typo.body.weight(.semibold))
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                Text(stop.activity).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                if let address = stop.address {
                    Button {
                        if let url = stop.mapsURL { openURL(url) }
                    } label: {
                        Label(address, systemImage: "arrow.triangle.turn.up.right.diamond")
                            .labelStyle(TightLabelStyle())
                            .font(Typo.subhead)
                            .foregroundStyle(Theme.accent)
                            .multilineTextAlignment(.leading)
                    }
                    .buttonStyle(.borderless)
                    .accessibilityHint("Route in Karten starten")
                }
                if let name = stop.siteContactName ?? stop.siteContactPhone {
                    Button {
                        if let url = ContactLink.phone(stop.siteContactPhone) { openURL(url) }
                    } label: {
                        Label([name, stop.siteContactName == nil ? nil : stop.siteContactPhone].compactMap { $0 }.joined(separator: ", "),
                              systemImage: "phone")
                            .labelStyle(TightLabelStyle())
                            .font(Typo.subhead)
                            .foregroundStyle(stop.siteContactPhone == nil ? Theme.textSecondary : Theme.accent)
                    }
                    .buttonStyle(.borderless)
                    .disabled(stop.siteContactPhone == nil)
                }
                if let notes = stop.notes {
                    Label(notes, systemImage: "text.bubble")
                        .labelStyle(TightLabelStyle())
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                }
                if !stop.resources.isEmpty {
                    Text(stop.resources.map(\.name).joined(separator: ", ")).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                }
                ForEach(stop.warnings, id: \.self) { warning in
                    Label(warning, systemImage: "exclamationmark.triangle.fill")
                        .labelStyle(TightLabelStyle())
                        .font(Typo.metaStrong)
                        .foregroundStyle(Theme.warning)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.vertical, Space.xs)
        .accessibilityIdentifier("stop-\(stop.title)")
    }
}

/// Vorgemerkte Änderungen ansehen; abgelehnte verwerfen.
struct PendingPlanChangesView: View {
    @Binding var entries: [PlanningOutbox.Entry]
    let outbox: PlanningOutbox?
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            List {
                ForEach(entries) { entry in
                    VStack(alignment: .leading, spacing: 4) {
                        Text(entry.change.summary).font(Typo.body)
                        Text("Erfasst \(entry.createdAt.shortStamp)").font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        if let error = entry.error {
                            Label(error, systemImage: "xmark.octagon.fill").font(Typo.metaStrong).foregroundStyle(Theme.danger)
                        }
                    }
                    .swipeActions {
                        Button("Verwerfen", systemImage: "trash", role: .destructive) {
                            Task {
                                try? await outbox?.discard(entry.id)
                                entries = await outbox?.entries() ?? []
                            }
                        }
                    }
                }
            }
            .overlay { if entries.isEmpty { ContentUnavailableView("Nichts vorgemerkt", systemImage: "checkmark.circle") } }
            .pageTitle("Vorgemerkt")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { dismiss() } } }
        }
    }
}
