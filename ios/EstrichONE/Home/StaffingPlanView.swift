import EstrichCore
import SwiftUI

/// Tagesbesetzung planen (Recht `planning.manage`): Personen sind nicht fest einer Kolonne zugeordnet, sondern werden je Tag
/// den Einsätzen zugeteilt. Oben der Tag (Vortag, Folgetag, Kalender), darunter die Einsätze des Tages nach Kolonne mit ihrer
/// Besetzung. Einteilen über eine Auswahl mit Suche und Status (frei, bei anderem Einsatz, abwesend) samt Konflikthinweisen,
/// Herausnehmen per Wischen, Umsetzen über das Kontextmenü, „Besetzung übernehmen“ vom Vortag bzw. aus der Vorwoche wie im
/// Web-Cockpit. Auf dem iPad zweispaltig (Einsätze | Personen) mit Ziehen und Ablegen.
///
/// Dieselben Endpunkte wie das Web: `GET /planning/today?day=`, `POST /planning/batch` (`staffUserIds`), `POST
/// /planning/staffing/copy`. Ohne Verbindung bleibt der zuletzt geladene Stand des Tages sichtbar; Änderungen der Besetzung
/// werden vorgemerkt (Warteschlange der Schnelldisposition) und beim nächsten Laden gesendet. Übernehmen geht nur online.
struct StaffingPlanView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.dynamicTypeSize) private var typeSize
    @State private var date: Date
    /// Angezeigter Stand (Server bzw. Zwischenspeicher, vorgemerkte Änderungen eingerechnet).
    @State private var day: StaffingDay?
    @State private var loadedAt: Date?
    @State private var isCurrent = true
    @State private var message: String?
    @State private var loading = false
    @State private var pending: [PlanningOutbox.Entry] = []
    @State private var toast: BannerMessage?
    /// Hinweise des Servers zur letzten Änderung (Konflikte blockieren nicht, die Planung entscheidet).
    @State private var notice: [String] = []
    @State private var picking: StaffingDay.Job?
    @State private var choosingDate = false
    @State private var copyScope: StaffingCopy.Scope?
    @State private var showsPending = false
    /// Person ist schon bei einem anderen Einsatz: zusätzlich einteilen oder hierher umsetzen.
    @State private var proposal: Proposal?
    /// „Einplanen“: Mitarbeiter in wenigen Tipps auf eine Baustelle planen (auch mehrere Tage).
    @State private var quickPlanning = false

    init(initialDay: String? = nil) {
        let start = initialDay.flatMap { CalendarDay.date($0) } ?? .now
        _date = State(initialValue: Calendar.current.startOfDay(for: start))
    }

    private var dayText: String { CalendarDay.string(date) }

    /// Gemessene Breite der Seite.
    @State private var width: CGFloat = 0

    /// iPad ab etwa 780 pt (auch hochkant): Einsätze links, Personen rechts; schmale Fenster und sehr große Schrift: eine Spalte.
    private var isSplit: Bool {
        sizeClass == .regular && !typeSize.isAccessibilitySize && (width <= 0 || width >= 780)
    }

    private var outbox: PlanningOutbox? { model.active?.sync.map { PlanningOutbox(store: $0.store) } }

    struct Proposal: Identifiable {
        let person: StaffingDay.Person
        let job: StaffingDay.Job
        let others: [StaffingDay.Job]
        var id: String { "\(person.id)-\(job.id)" }
    }

    var body: some View {
        Group {
            if isSplit {
                HStack(spacing: 0) {
                    jobList
                    Divider().ignoresSafeArea(edges: .bottom)
                    peopleList
                        .frame(width: 340)
                }
            } else {
                jobList
            }
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .safeAreaInset(edge: .top, spacing: 0) { dayBar }
        .overlay { if loading && day == nil { ListSkeleton() } }
        .navigationTitle("Tagesbesetzung")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Button { quickPlanning = true } label: { Label("Einplanen", systemImage: "person.badge.plus") }
                    .disabled(day == nil)
                    .accessibilityHint("Mitarbeiter auf eine Baustelle planen, auch für mehrere Tage")
                    .accessibilityIdentifier("staffingQuickPlan")
            }
            ToolbarItem(placement: .primaryAction) { copyMenu }
        }
        .sheet(isPresented: $quickPlanning) {
            StaffingQuickSheet(initialDay: date) { message in
                quickPlanning = false
                guard let message else { return }
                toast = message
                Task { await load() }
            }
        }
        .task(id: dayText) { await load() }
        .refreshable { await load() }
        .sheet(item: $picking) { job in
            if let day {
                StaffingPersonPicker(job: job, day: day) { person in
                    picking = nil
                    choose(person, for: job)
                }
            }
        }
        .sheet(isPresented: $choosingDate) {
            NavigationStack {
                DatePicker("Tag", selection: $date, displayedComponents: .date)
                    .datePickerStyle(.graphical)
                    .padding()
                    .navigationTitle("Tag wählen")
                    .navigationBarTitleDisplayMode(.inline)
                    .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { choosingDate = false } } }
            }
            .presentationDetents([.medium, .large])
        }
        .sheet(isPresented: $showsPending) { PendingPlanChangesView(entries: $pending, outbox: outbox) }
        .confirmationDialog(proposal.map { "\($0.person.name) ist schon eingeteilt" } ?? "",
                            isPresented: Binding { proposal != nil } set: { if !$0 { proposal = nil } },
                            titleVisibility: .visible, presenting: proposal) { proposal in
            Button("Zusätzlich einteilen") { Task { await add(proposal.person, to: proposal.job) } }
            Button("Hierher umsetzen") { Task { await move(proposal.person, from: nil, to: proposal.job) } }
            Button("Abbrechen", role: .cancel) {}
        } message: { proposal in
            Text("Bereits bei \(proposal.others.map(\.title).joined(separator: ", ")). Beim Umsetzen wird \(proposal.person.name) dort herausgenommen.")
        }
        .toast($toast)
        .sensoryFeedback(.success, trigger: day)
    }

    // MARK: Tag

    /// Tag mit Vortag und Folgetag, Tippen auf das Datum öffnet den Kalender.
    private var dayBar: some View {
        HStack(spacing: Space.s) {
            Button { shift(-1) } label: { Image(systemName: "chevron.backward") }
                .accessibilityLabel("Vortag")
                .accessibilityIdentifier("staffingPrevDay")
            Spacer(minLength: 0)
            Button { choosingDate = true } label: {
                VStack(spacing: 0) {
                    Text(date.formatted(.dateTime.weekday(.wide).day().month(.wide)))
                        .font(.headline)
                        .foregroundStyle(Color.primary)
                    Text(relativeDay)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
                .lineLimit(1)
                .minimumScaleFactor(0.8)
            }
            .accessibilityHint("Öffnet den Kalender")
            .accessibilityIdentifier("staffingDate")
            Spacer(minLength: 0)
            Button { shift(1) } label: { Image(systemName: "chevron.forward") }
                .accessibilityLabel("Folgetag")
                .accessibilityIdentifier("staffingNextDay")
        }
        .buttonStyle(.borderless)
        .font(.title3)
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.s)
        .background(.bar)
        .overlay(alignment: .bottom) { Divider() }
    }

    private var relativeDay: String {
        let calendar = Calendar.current
        if calendar.isDateInToday(date) { return "Heute" }
        if calendar.isDateInTomorrow(date) { return "Morgen" }
        if calendar.isDateInYesterday(date) { return "Gestern" }
        if let holiday = day?.holiday { return holiday }
        return calendar.isDateInWeekend(date) ? "Wochenende" : "Kalenderwoche \(calendar.component(.weekOfYear, from: date))"
    }

    private func shift(_ days: Int) {
        withAnimation(.snappy) { date = Calendar.current.date(byAdding: .day, value: days, to: date) ?? date }
    }

    // MARK: Einsätze

    private var jobList: some View {
        List {
            statusSection
            if let day {
                let groups = DailyStaffing.groups(day)
                if groups.isEmpty && day.internalSlots.isEmpty {
                    Section {
                        ContentUnavailableView("Nichts eingeplant", systemImage: "calendar.badge.exclamationmark",
                                               description: Text("Für diesen Tag ist noch kein Einsatz geplant. Mit „Einplanen“ planen Sie Mitarbeiter direkt auf eine Baustelle."))
                    }
                }
                ForEach(groups) { group in
                    Section {
                        ForEach(group.jobs) { job in
                            jobRows(job, in: day)
                        }
                    } header: {
                        groupHeader(group)
                    }
                }
                internalSection(day)
                if !isSplit {
                    freeSection(day)
                    absentSection(day)
                }
            } else if !loading, let message {
                Section { EmptyStateView(symbol: "person.2.slash", title: "Keine Tagesbesetzung", message: message) }
            }
        }
        .listStyle(.insetGrouped)
        .listSectionSpacing(.compact)
        .accessibilityIdentifier("staffingJobs")
    }

    @ViewBuilder
    private var statusSection: some View {
        let offline = !isCurrent && day != nil
        if offline || !pending.isEmpty || !notice.isEmpty || day?.holiday != nil {
            Section {
                if let holiday = day?.holiday {
                    Label("Feiertag: \(holiday)", systemImage: "flag")
                        .foregroundStyle(.secondary)
                }
                if offline {
                    Label {
                        Text("Ohne Verbindung: Stand \(loadedAt?.shortStamp ?? "unbekannt"). Änderungen der Besetzung werden vorgemerkt und beim nächsten Laden gesendet.")
                    } icon: {
                        Image(systemName: "icloud.slash")
                    }
                    .foregroundStyle(.secondary)
                    .accessibilityIdentifier("staffingOffline")
                }
                if !pending.isEmpty {
                    Button { showsPending = true } label: {
                        LabeledContent {
                            Text("\(pending.count)").monospacedDigit()
                        } label: {
                            Label(pending.count == 1 ? "1 Änderung vorgemerkt" : "\(pending.count) Änderungen vorgemerkt",
                                  systemImage: "tray.and.arrow.up")
                        }
                    }
                    .accessibilityIdentifier("staffingPending")
                }
                ForEach(notice, id: \.self) { text in
                    Label(text, systemImage: "exclamationmark.triangle.fill")
                        .foregroundStyle(Color.orange)
                        .font(.subheadline)
                }
            } footer: {
                if let day { Text(DailyStaffing.summary(day)) }
            }
        } else if let day {
            Section {} footer: { Text(DailyStaffing.summary(day)) }
        }
    }

    private func groupHeader(_ group: DailyStaffing.Group) -> some View {
        HStack(spacing: Space.xs) {
            if group.crewId != nil {
                Circle()
                    .fill(Color(hexString: group.color) ?? Theme.accent)
                    .frame(width: 9, height: 9)
                    .accessibilityHidden(true)
            }
            Text(group.name)
            Spacer()
            Text(group.people.count == 1 ? "1 Person" : "\(group.people.count) Personen")
                .monospacedDigit()
        }
    }

    /// Einsatz als Kopfzeile, darunter je eingeteilte Person eine Zeile und „Person einteilen“.
    @ViewBuilder
    private func jobRows(_ job: StaffingDay.Job, in day: StaffingDay) -> some View {
        StaffingJobHeader(job: job)
            .dropDestination(for: String.self) { items, _ in drop(items, on: job) }
            .accessibilityIdentifier("staffingJob-\(job.title)")
        ForEach(job.people) { person in
            personRow(person, in: job, day: day)
                .dropDestination(for: String.self) { items, _ in drop(items, on: job) }
        }
        Button { picking = job } label: {
            Label("Person einteilen", systemImage: "person.badge.plus")
        }
        .padding(.leading, Space.l)
        .dropDestination(for: String.self) { items, _ in drop(items, on: job) }
        .accessibilityIdentifier("staffingAdd-\(job.title)")
    }

    private func personRow(_ person: StaffingDay.Person, in job: StaffingDay.Job, day: StaffingDay) -> some View {
        let conflicts = job.conflicts(of: person.id)
        return HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Image(systemName: conflicts.isEmpty ? "person.fill" : "person.fill.questionmark")
                .foregroundStyle(conflicts.isEmpty ? Color.secondary : Color.orange)
                .frame(width: 22)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(person.name)
                ForEach(conflicts, id: \.self) { conflict in
                    Text(conflict.text)
                        .font(.footnote)
                        .foregroundStyle(Color.orange)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .padding(.leading, Space.l)
        .accessibilityElement(children: .combine)
        .accessibilityHint("Zum Herausnehmen nach links wischen")
        .modifier(StaffingDraggable(enabled: isSplit, payload: StaffingDrag.payload(person.id, from: job.id), name: person.name))
        .swipeActions(edge: .trailing, allowsFullSwipe: true) {
            Button("Herausnehmen", systemImage: "person.badge.minus", role: .destructive) {
                Task { await remove(person, from: job) }
            }
        }
        .contextMenu {
            let targets = day.jobs.filter { $0.assignmentId != job.assignmentId }
            if !targets.isEmpty {
                Menu("Umsetzen nach", systemImage: "arrow.right.circle") {
                    ForEach(targets) { target in
                        Button([target.crewName, target.title].compactMap { $0 }.joined(separator: ", ")) {
                            Task { await move(person, from: job.assignmentId, to: target) }
                        }
                    }
                }
            }
            Button("Herausnehmen", systemImage: "person.badge.minus", role: .destructive) {
                Task { await remove(person, from: job) }
            }
        }
        .accessibilityIdentifier("staffingPerson-\(person.name)")
    }

    // MARK: Interne Bereiche (z. B. VERW)

    /// Einplanungen auf interne Bereiche ohne Baustelle: Uhrzeit bzw. ganztags und Personen; Herausnehmen per Wischen.
    @ViewBuilder
    private func internalSection(_ day: StaffingDay) -> some View {
        if !day.internalSlots.isEmpty {
            Section("Interne Bereiche") {
                ForEach(day.internalSlots) { slot in
                    HStack(spacing: Space.m) {
                        RoundedRectangle(cornerRadius: 2).fill(Color(hexString: slot.areaColor) ?? Theme.accent).frame(width: 4, height: 20)
                            .accessibilityHidden(true)
                        Text(slot.label).font(Typo.bodyStrong)
                        Spacer(minLength: 0)
                        Text(slot.standardRuleId == nil ? slot.timeText : "\(slot.timeText), Standard").font(Typo.subhead).foregroundStyle(Theme.textSecondary).monospacedDigit()
                    }
                    .accessibilityElement(children: .combine)
                    .accessibilityIdentifier("staffingInternal-\(slot.areaCode)")
                    ForEach(slot.people) { person in
                        HStack(spacing: Space.m) {
                            Image(systemName: "person.fill").foregroundStyle(Color.secondary).frame(width: 22).accessibilityHidden(true)
                            Text(person.name)
                        }
                        .padding(.leading, Space.l)
                        .accessibilityElement(children: .combine)
                        .accessibilityHint("Zum Herausnehmen nach links wischen")
                        .swipeActions(edge: .trailing, allowsFullSwipe: true) {
                            Button("Herausnehmen", systemImage: "person.badge.minus", role: .destructive) {
                                Task { await removeInternal(person, from: slot) }
                            }
                        }
                        .contextMenu {
                            Button("Herausnehmen", systemImage: "person.badge.minus", role: .destructive) {
                                Task { await removeInternal(person, from: slot) }
                            }
                        }
                        .accessibilityIdentifier("staffingInternalPerson-\(person.name)")
                    }
                }
            }
        }
    }

    /// Person aus einem internen Bereich nehmen (nur mit Verbindung); danach den Tag neu laden.
    private func removeInternal(_ person: StaffingDay.Person, from slot: InternalSlot) async {
        guard let active = model.active else { return }
        if active.sync?.isReadOnly == true {
            toast = .warning("Nur Ansicht: Planen ist gerade gesperrt.")
            return
        }
        do throws(APIError) {
            try await active.client.removeFromInternal(slot, person: person.id)
            toast = .success("\(person.name) aus \(slot.areaCode) herausgenommen")
            await load()
        } catch {
            toast = error == .offline ? .warning("Keine Verbindung. Interne Bereiche lassen sich nur mit Verbindung ändern.")
                                      : .error(error.serverMessage ?? error.message)
        }
    }

    // MARK: Personen

    @ViewBuilder
    private func freeSection(_ day: StaffingDay) -> some View {
        Section {
            if day.free.isEmpty {
                Text("Alle verfügbaren Personen sind eingeteilt.")
                    .foregroundStyle(.secondary)
            }
            ForEach(day.free) { person in
                poolRow(person, status: "Frei", day: day)
            }
        } header: {
            Text("Ohne Einsatz")
        } footer: {
            if !day.free.isEmpty {
                Text(isSplit ? "Zum Einteilen auf einen Einsatz ziehen oder auf das Plus tippen." : "Zum Einteilen auf das Plus tippen und einen Einsatz wählen.")
            }
        }
        .accessibilityIdentifier("staffingFree")
    }

    @ViewBuilder
    private func absentSection(_ day: StaffingDay) -> some View {
        if !day.absent.isEmpty {
            Section("Abwesend") {
                ForEach(day.absent) { absent in
                    poolRow(StaffingDay.Person(id: absent.id, name: absent.name), status: DailyStaffing.status(of: absent.id, in: day).text, day: day)
                }
            }
        }
    }

    /// Personen-Spalte auf dem iPad: ohne Einsatz, eingeteilt (zum Umsetzen), abwesend. Alles lässt sich auf Einsätze ziehen.
    private var peopleList: some View {
        List {
            if let day {
                freeSection(day)
                let assigned = DailyStaffing.people(day).filter { DailyStaffing.status(of: $0.id, in: day).kind == .assigned }
                if !assigned.isEmpty {
                    Section("Eingeteilt") {
                        ForEach(assigned) { person in
                            poolRow(person, status: DailyStaffing.status(of: person.id, in: day).text, day: day)
                        }
                    }
                }
                absentSection(day)
            }
        }
        .listStyle(.insetGrouped)
        .accessibilityIdentifier("staffingPeople")
    }

    /// Person aus „Ohne Einsatz“, „Eingeteilt“ oder „Abwesend“: ziehen (iPad) oder per Kontextmenü einem Einsatz zuteilen.
    private func poolRow(_ person: StaffingDay.Person, status: String, day: StaffingDay) -> some View {
        let kind = DailyStaffing.status(of: person.id, in: day).kind
        return HStack(spacing: Space.m) {
            Image(systemName: kind == .absent ? "person.fill.xmark" : (kind == .free ? "person" : "person.fill.checkmark"))
                .foregroundStyle(kind == .absent ? Color.orange : (kind == .free ? Color.accentColor : Color.secondary))
                .frame(width: 22)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(person.name)
                Text(status)
                    .font(.footnote)
                    .foregroundStyle(kind == .absent ? Color.orange : Color.secondary)
                    .lineLimit(2)
            }
            Spacer(minLength: 0)
            Menu {
                ForEach(day.jobs.filter { !$0.contains(person.id) }) { job in
                    Button([job.crewName, job.title].compactMap { $0 }.joined(separator: ", ")) { choose(person, for: job) }
                }
            } label: {
                Image(systemName: "plus.circle")
                    .imageScale(.large)
            }
            .disabled(day.jobs.allSatisfy { $0.contains(person.id) })
            .accessibilityLabel("\(person.name) einteilen")
        }
        .contentShape(Rectangle())
        .modifier(StaffingDraggable(enabled: isSplit, payload: StaffingDrag.payload(person.id, from: nil), name: person.name))
        .accessibilityIdentifier("staffingPool-\(person.name)")
    }

    // MARK: Aktionen

    /// Person für einen Einsatz gewählt: bei einem anderen Einsatz (nicht Tour derselben Kolonne) nachfragen, sonst einteilen.
    private func choose(_ person: StaffingDay.Person, for job: StaffingDay.Job) {
        guard let day else { return }
        let others = DailyStaffing.hints(adding: person, to: job.assignmentId, in: day)
            .filter { $0.kind == .double }.compactMap { conflict in conflict.otherAssignmentId.flatMap { day.job($0) } }
        if others.isEmpty {
            Task { await add(person, to: job) }
        } else {
            Task {
                // Erst wenn die Auswahl geschlossen ist, nachfragen.
                try? await Task.sleep(for: .milliseconds(350))
                proposal = Proposal(person: person, job: job, others: others)
            }
        }
    }

    /// Abgelegte Person: aus einem Einsatz gezogen wird umgesetzt, aus der Personenspalte eingeteilt.
    private func drop(_ items: [String], on job: StaffingDay.Job) -> Bool {
        guard let day, let item = items.first, let drag = StaffingDrag(item),
              let person = DailyStaffing.people(day).first(where: { $0.id == drag.person }) else { return false }
        if let source = drag.source {
            guard source != job.assignmentId else { return false }
            Task { await move(person, from: source, to: job) }
        } else {
            choose(person, for: job)
        }
        return true
    }

    private func add(_ person: StaffingDay.Person, to job: StaffingDay.Job) async {
        guard let day else { return }
        await perform(DailyStaffing.adding(person.id, to: job.assignmentId, in: day),
                      text: "\(person.name) bei \(job.title) einteilen", done: "\(person.name) eingeteilt")
    }

    private func remove(_ person: StaffingDay.Person, from job: StaffingDay.Job) async {
        guard let day else { return }
        await perform(DailyStaffing.removing(person.id, from: job.assignmentId, in: day),
                      text: "\(person.name) aus \(job.title) nehmen", done: "\(person.name) herausgenommen")
    }

    private func move(_ person: StaffingDay.Person, from source: UUID?, to job: StaffingDay.Job) async {
        guard let day else { return }
        await perform(DailyStaffing.moving(person.id, from: source, to: job.assignmentId, in: day),
                      text: "\(person.name) zu \(job.title) umsetzen", done: "\(person.name) umgesetzt")
    }

    /// Sofort im Stand zeigen, dann senden; ohne Verbindung vormerken, bei Ablehnung den alten Stand zurück.
    private func perform(_ changes: [PlanChange.StaffAssignment], text: String, done: String) async {
        guard !changes.isEmpty, let active = model.active, let current = day else { return }
        proposal = nil
        if active.sync?.isReadOnly == true {
            toast = .warning("Nur Ansicht: Planen ist gerade gesperrt.")
            return
        }
        let change = PlanChange.staff(day: current.day, assignments: changes, text: text)
        withAnimation { day = DailyStaffing.applying(changes, to: current) }
        do throws(APIError) {
            let result = try await active.client.apply(change)
            toast = .success(done)
            await load()
            notice = result.warnings
        } catch {
            if error == .offline, let outbox {
                try? await outbox.add(change)
                pending = await outbox.entries()
                isCurrent = false
                toast = .info("Keine Verbindung, Änderung vorgemerkt")
            } else {
                day = current
                toast = .error(error.serverMessage ?? error.message)
            }
        }
    }

    private var copyMenu: some View {
        Menu {
            Section("Besetzung übernehmen") {
                ForEach(StaffingCopy.Scope.allCases, id: \.self) { scope in
                    Button(StaffingCopy.title(scope), systemImage: scope == .previousWeek ? "calendar" : "clock.arrow.circlepath") {
                        copyScope = scope
                    }
                }
            }
        } label: {
            Label("Besetzung übernehmen", systemImage: "doc.on.doc")
        }
        .disabled(day == nil)
        .accessibilityIdentifier("staffingCopyMenu")
        // Rückfrage am Menü (eigener Anker; mehrere Rückfragen an derselben Ansicht verdrängen sich).
        .confirmationDialog(copyQuestion, isPresented: Binding { copyScope != nil } set: { if !$0 { copyScope = nil } },
                            titleVisibility: .visible, presenting: copyScope) { scope in
            Button("Nur leere") { Task { await copy(scope, overwrite: false) } }
                .accessibilityIdentifier("copyOnlyEmpty")
            Button("Alle ersetzen", role: .destructive) { Task { await copy(scope, overwrite: true) } }
                .accessibilityIdentifier("copyOverwrite")
            Button("Abbrechen", role: .cancel) {}
        } message: { _ in
            Text(StaffingCopy.explanation)
        }
    }

    private var copyQuestion: String {
        guard let scope = copyScope, let request = StaffingCopy.request(scope, day: dayText, overwrite: false) else { return "Besetzung übernehmen" }
        return StaffingCopy.question(request)
    }

    /// Übernehmen nur mit Verbindung (wirkt auf den aktuellen Stand des Servers).
    private func copy(_ scope: StaffingCopy.Scope, overwrite: Bool) async {
        copyScope = nil
        guard let client = model.active?.client, let request = StaffingCopy.request(scope, day: dayText, overwrite: overwrite) else { return }
        do throws(APIError) {
            let result = try await client.copyStaffing(request)
            toast = .success(result.message)
            await load()
        } catch {
            toast = .error(error == .offline ? "Besetzung übernehmen geht nur mit Verbindung." : (error.serverMessage ?? error.message))
        }
    }

    // MARK: Laden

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
        var base: StaffingDay?
        do throws(APIError) {
            let fresh = try await active.client.staffingDay(requested)
            guard requested == dayText else { return }
            guard let fresh else {
                day = nil
                message = "Für die Planung fehlt Ihnen die Berechtigung."
                return
            }
            base = fresh
            loadedAt = .now
            isCurrent = true
            message = nil
            await StaffingStore.save(fresh, model: model)
        } catch {
            guard requested == dayText else { return }
            if error.status == 403 {
                day = nil
                message = "Für die Planung fehlt Ihnen die Berechtigung."
                return
            }
            if let stored = await StaffingStore.cached(day: requested, model: model) {
                base = stored.day
                loadedAt = stored.loadedAt
            } else {
                message = error == .offline
                    ? "Ohne Verbindung ist die Tagesbesetzung für diesen Tag nicht verfügbar. Öffnen Sie den Tag einmal mit Verbindung, dann bleibt er auf dem Gerät."
                    : error.message
            }
            isCurrent = false
        }
        day = base.map { DailyStaffing.applyingPending(pending.filter { $0.error == nil }.map(\.change), to: $0) }
        await applyShotScene()
    }

    /// Screenshot-Modus: Auswahl bzw. Rückfrage „Besetzung übernehmen“ öffnen.
    private func applyShotScene() async {
        guard let shotScene, let day, picking == nil else { return }
        try? await Task.sleep(for: .milliseconds(400))
        switch shotScene {
        case "besetzung-auswahl":
            picking = day.jobs.first { $0.isUnstaffed } ?? day.jobs.first
        case "besetzung-uebernehmen":
            copyScope = .previousWorkday
        case "besetzung-einplanen", "besetzung-verw":
            quickPlanning = true
        default:
            break
        }
    }
}

/// Kopfzeile eines Einsatzes: Uhrzeit, Nummer und Baustelle, Tätigkeit, Hinweise; ohne Besetzung deutlich markiert.
struct StaffingJobHeader: View {
    let job: StaffingDay.Job

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Text(job.startText ?? "ganztägig")
                .font(.subheadline.monospacedDigit().weight(.semibold))
                .frame(minWidth: 52, alignment: .leading)
            VStack(alignment: .leading, spacing: 2) {
                Text([job.number, job.title].compactMap { $0 }.joined(separator: ", "))
                    .font(.headline)
                Text(job.endText.map { "\(job.activity), bis \($0)" } ?? job.activity)
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
                if job.isUnstaffed {
                    Label("Niemand eingeteilt", systemImage: "person.crop.circle.badge.exclamationmark")
                        .font(.footnote)
                        .foregroundStyle(Color.orange)
                }
                ForEach(job.notes, id: \.self) { note in
                    Label(note, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(Color.orange)
                }
            }
        }
        .padding(.vertical, 2)
        .accessibilityElement(children: .combine)
    }
}

/// Auswahl einer Person für einen Einsatz: Suche, gruppiert nach frei, bei anderem Einsatz, abwesend; mit Konflikthinweisen.
struct StaffingPersonPicker: View {
    let job: StaffingDay.Job
    let day: StaffingDay
    let onPick: (StaffingDay.Person) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var search = ""

    var body: some View {
        NavigationStack {
            let list = DailyStaffing.candidates(for: job.assignmentId, in: day, search: search)
            List {
                Section {
                    StaffingJobHeader(job: job)
                }
                if list.isEmpty {
                    ContentUnavailableView.search(text: search)
                }
                section("Frei", list.filter { DailyStaffing.status(of: $0.id, in: day).kind == .free })
                section("Bei anderem Einsatz", list.filter { DailyStaffing.status(of: $0.id, in: day).kind == .assigned })
                section("Abwesend", list.filter { DailyStaffing.status(of: $0.id, in: day).kind == .absent })
            }
            .listStyle(.insetGrouped)
            .searchable(text: $search, placement: .navigationBarDrawer(displayMode: .always), prompt: "Name")
            .navigationTitle("Person einteilen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } } }
        }
    }

    @ViewBuilder
    private func section(_ title: String, _ people: [StaffingDay.Person]) -> some View {
        if !people.isEmpty {
            Section(title) {
                ForEach(people) { person in
                    let status = DailyStaffing.status(of: person.id, in: day)
                    let hints = DailyStaffing.hints(adding: person, to: job.assignmentId, in: day)
                    Button { onPick(person) } label: {
                        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                            Image(systemName: hints.isEmpty ? "person" : "exclamationmark.triangle.fill")
                                .foregroundStyle(hints.isEmpty ? Color.accentColor : Color.orange)
                                .frame(width: 22)
                                .accessibilityHidden(true)
                            VStack(alignment: .leading, spacing: 2) {
                                Text(person.name).foregroundStyle(Color.primary)
                                if status.kind != .free || hints.isEmpty {
                                    Text(status.text)
                                        .font(.footnote)
                                        .foregroundStyle(.secondary)
                                }
                                ForEach(hints, id: \.self) { hint in
                                    Text(hint.text)
                                        .font(.footnote)
                                        .foregroundStyle(Color.orange)
                                        .fixedSize(horizontal: false, vertical: true)
                                }
                            }
                            Spacer(minLength: 0)
                        }
                        .contentShape(Rectangle())
                        .accessibilityElement(children: .combine)
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("staffingPick-\(person.name)")
                }
            }
        }
    }
}

/// Ziehen nur in der zweispaltigen Darstellung (iPad); auf dem iPhone bleibt langes Drücken für das Kontextmenü.
private struct StaffingDraggable: ViewModifier {
    let enabled: Bool
    let payload: String
    let name: String

    func body(content: Content) -> some View {
        if enabled {
            content.draggable(payload) {
                Label(name, systemImage: "person.fill")
                    .padding(.horizontal, Space.m)
                    .padding(.vertical, Space.s)
                    .background(.regularMaterial, in: Capsule())
            }
        } else {
            content
        }
    }
}

/// Gezogene Person: `eo-person:<Person>` aus der Personenspalte oder `eo-person:<Person>:<Einsatz>` aus einem Einsatz.
struct StaffingDrag {
    let person: UUID
    let source: UUID?

    static func payload(_ person: UUID, from source: UUID?) -> String {
        "eo-person:\(person.uuidString)" + (source.map { ":\($0.uuidString)" } ?? "")
    }

    init?(_ text: String) {
        let parts = text.split(separator: ":").map(String.init)
        guard parts.count >= 2, parts[0] == "eo-person", let person = UUID(uuidString: parts[1]) else { return nil }
        self.person = person
        source = parts.count > 2 ? UUID(uuidString: parts[2]) : nil
    }
}

/// Zuletzt geladene Tagesbesetzung je Tag im lokalen Speicher (offline sichtbar).
enum StaffingStore {
    struct Stored: Codable {
        let day: StaffingDay
        let loadedAt: Date
    }

    private static func key(_ day: String) -> String { "staffing_day_\(day)" }

    @MainActor
    static func cached(day: String, model: AppModel) async -> Stored? {
        guard let store = model.active?.sync?.store, let text = try? await store.meta(key(day)) else { return nil }
        return try? JSONCoding.decoder.decode(Stored.self, from: Data(text.utf8))
    }

    @MainActor
    static func save(_ staffing: StaffingDay, model: AppModel) async {
        guard let data = try? JSONCoding.encoder.encode(Stored(day: staffing, loadedAt: .now)) else { return }
        try? await model.active?.sync?.store.setMeta(key(staffing.day), String(decoding: data, as: UTF8.self))
    }
}
