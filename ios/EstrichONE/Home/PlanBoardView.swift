import EstrichCore
import SwiftUI

/// Einstieg in die Planung eines Tages: mit Planungsrecht die Disposition zum Bearbeiten (`PlanBoardView`), für alle anderen
/// „Wer fährt wohin“ nach Kolonnen, nur zum Lesen (`CrewPlanView`).
struct DispatchView: View {
    var initialDay: Date = .now

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var canPlan: Bool?

    /// Screenshot-Szenen der Ansicht nach Kolonnen.
    private static let crewScenes: Set<String> = ["dispo-zuweisen", "dispo-tauschen", "dispo-fahrzeug", "dispo-kolonnen", "disposition-kolonnen"]

    var body: some View {
        Group {
            if let shotScene, Self.crewScenes.contains(shotScene) {
                CrewPlanView(initialDay: initialDay)
            } else if let canPlan {
                if canPlan { PlanBoardView(initialDay: initialDay) } else { CrewPlanView(initialDay: initialDay) }
            } else {
                ListSkeleton().pageTitle("Planung")
            }
        }
        .task {
            guard canPlan == nil else { return }
            guard let store = model.active?.sync?.store else {
                canPlan = false
                return
            }
            let known = await MyPermissions(store: store).cached()
            if !known.isEmpty { canPlan = known.contains("planning.manage") }
            // Rechte frisch vom Server: Beim ersten Start ist noch nichts bekannt, später kann sich das Recht geändert haben.
            let fresh = await MyPermissions(store: store).load(using: model.active?.client)
            let allowed = fresh.contains("planning.manage")
            if canPlan != allowed { canPlan = allowed }
        }
    }
}

/// Disposition eines Tages auf einer Seite (Recht `planning.manage`): oben der Tag, darunter die Personen ohne Einsatz und die
/// Einsätze als Karten mit den eingeteilten Personen.
///
/// Zwei Wege zur Tagesbesetzung, beide mit großen Tippflächen: am Einsatz „Personen“ (Mehrfachauswahl) oder an der Person
/// (Einsatz wählen, umsetzen, herausnehmen). Auf dem iPad lassen sich Personen zusätzlich auf eine Karte ziehen. Die Einteilung
/// gilt immer nur für den gezeigten Tag. Verschieben, Uhrzeit und Entfernen stehen im Menü der Karte; Freigabe, Besetzung
/// übernehmen und die Ansicht nach Kolonnen (Reihenfolge, Fahrzeuge, Tausch) im Menü der Seite.
///
/// Dieselben Endpunkte wie das Web: `GET /planning/today`, `GET /planning/day/{day}`, `POST /planning/batch`. Ohne Verbindung
/// bleibt der zuletzt geladene Stand sichtbar, Änderungen werden vorgemerkt (`PlanningOutbox`) und beim nächsten Laden gesendet.
struct PlanBoardView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.hasPadBar) private var padBar
    @Environment(\.openURL) private var openURL

    @State private var date: Date
    /// Einsätze und Personen des Tages; vorgemerkte Änderungen sind eingerechnet.
    @State private var day: StaffingDay?
    /// Freigabe, Kolonnen, Ansprechpartner und Route zu den Einsätzen desselben Tages.
    @State private var plan: DayPlan?
    @State private var loadedAt: Date?
    @State private var isCurrent = true
    @State private var message: String?
    @State private var loading = false
    @State private var pending: [PlanningOutbox.Entry] = []
    @State private var toast: BannerMessage?
    /// Hinweise des Servers zur letzten Änderung (Konflikte blockieren nicht, die Planung entscheidet).
    @State private var notice: [String] = []
    @State private var sheet: BoardSheet?
    @State private var removing: StaffingDay.Job?
    @State private var copyScope: StaffingCopy.Scope?
    @State private var showsCrews = false
    @State private var showsAllFree = false
    @State private var width: CGFloat = 0

    init(initialDay: Date = .now) {
        _date = State(initialValue: Calendar.current.startOfDay(for: initialDay))
    }

    /// Offene Blätter der Seite.
    enum BoardSheet: Identifiable {
        case people(StaffingDay.Job)
        case person(StaffingDay.Person)
        case create(StaffingDay.Person?)
        case move(DayPlan.Stop, crewId: UUID?, timeOnly: Bool)
        case release, calendar, pending

        var id: String {
            switch self {
            case let .people(job): "people-\(job.id)"
            case let .person(person): "person-\(person.id)"
            case let .create(person): "create-\(person?.id.uuidString ?? "")"
            case let .move(stop, _, timeOnly): "move-\(stop.id)-\(timeOnly)"
            case .release: "release"
            case .calendar: "calendar"
            case .pending: "pending"
            }
        }
    }

    private var dayText: String { CalendarDay.string(date) }
    private var outbox: PlanningOutbox? { model.active?.sync.map { PlanningOutbox(store: $0.store) } }
    /// Tagesplan nur, wenn er zum gezeigten Tag gehört.
    private var currentPlan: DayPlan? { plan?.day == dayText ? plan : nil }

    /// iPad: Personen in einer eigenen Spalte rechts, wenn daneben noch zwei Karten Platz haben.
    private var showsPeopleColumn: Bool { sizeClass == .regular && !typeSize.isAccessibilitySize && width >= 900 }
    /// Ziehen und Ablegen auf dem iPad; auf dem iPhone reicht Antippen.
    private var allowsDragging: Bool { sizeClass == .regular }

    var body: some View {
        HStack(alignment: .top, spacing: 0) {
            board
            if showsPeopleColumn, let day {
                peopleColumn(day).frame(width: 300)
            }
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .background(Theme.canvas)
        .overlay { if loading && day == nil { ListSkeleton() } }
        .overlay(alignment: .bottomTrailing) { createButton }
        .pageTitle("Disposition")
        .appBarAdd("Einsatz anlegen", isActive: day != nil) { sheet = .create(nil) }
        .toolbar { ToolbarItem(placement: .primaryAction) { pageMenu } }
        .task(id: dayText) { await load() }
        .largeSheet(item: $sheet) { sheetView($0) }
        .navigationDestination(isPresented: $showsCrews) { CrewPlanView(initialDay: date) }
        .onChange(of: showsCrews) { _, shown in
            // Zurück aus der Ansicht nach Kolonnen: dort Geändertes zeigen.
            if !shown { Task { await load() } }
        }
        .confirmationDialog("Aus dem Plan nehmen?", isPresented: Binding { removing != nil } set: { if !$0 { removing = nil } },
                            titleVisibility: .visible, presenting: removing) { job in
            Button("„\(job.title)“ entfernen", role: .destructive) {
                Task { await send(.remove(id: job.assignmentId, title: job.title), done: "Aus dem Plan genommen") }
            }
        } message: { job in
            Text("\(job.activity) am \(dayTitle) wird gelöscht.")
        }
        .toast($toast)
        .sensoryFeedback(.success, trigger: day)
    }

    private var dayTitle: String { date.formatted(.dateTime.weekday(.wide).day().month(.wide)) }

    // MARK: Seite

    private var board: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Space.m) {
                DayStrip(day: $date) { sheet = .calendar }
                ForEach(Array(statusLines.enumerated()), id: \.offset) { $0.element }
                if let day {
                    if !showsPeopleColumn { freeCard(day) }
                    let jobs = DailyStaffing.schedule(day)
                    if jobs.isEmpty {
                        EmptyStateView(symbol: "calendar.badge.plus", title: "Noch keine Einsätze",
                                       message: "Mit „Einsatz anlegen“ planen Sie eine Baustelle und die Personen für diesen Tag.")
                            .background(Theme.surface, in: cardShape)
                    } else {
                        SectionHeading(jobs.count == 1 ? "1 Einsatz" : "\(jobs.count) Einsätze")
                        LazyVGrid(columns: columns, alignment: .leading, spacing: Space.m) {
                            ForEach(jobs) { job in jobCard(job, in: day) }
                        }
                    }
                    internalCard(day)
                    if !showsPeopleColumn { absentCard(day) }
                } else if !loading, let message {
                    EmptyStateView(symbol: "calendar.badge.exclamationmark", title: "Keine Planung", message: message)
                        .background(Theme.surface, in: cardShape)
                }
            }
            .padding(.horizontal, Space.l)
            .padding(.top, Space.s)
            // Platz für den Knopf unten rechts.
            .padding(.bottom, 96)
        }
        .refreshable { await load() }
        .accessibilityIdentifier("planBoard")
    }

    /// iPhone eine Spalte, iPad je nach Breite zwei oder drei.
    private var columns: [GridItem] {
        sizeClass == .regular && !typeSize.isAccessibilitySize
            ? [GridItem(.adaptive(minimum: 300), spacing: Space.m, alignment: .top)]
            : [GridItem(.flexible(), alignment: .top)]
    }

    private var cardShape: RoundedRectangle { RoundedRectangle(cornerRadius: Radius.xl, style: .continuous) }

    @ViewBuilder
    private var createButton: some View {
        if day != nil, padBar {
            Button { sheet = .create(nil) } label: { FloatingAddLabel(title: "Einsatz anlegen") }
                .buttonStyle(.plain)
                .padding(.trailing, showsPeopleColumn ? 300 + Space.l : Space.l)
                .padding(.bottom, Space.l)
                .accessibilityIdentifier("planBoardCreate")
        }
    }

    private var pageMenu: some View {
        Menu {
            if let currentPlan, currentPlan.stopCount > 0 || currentPlan.release != nil {
                Button(currentPlan.release == nil ? "Plan freigeben" : "Freigabe ansehen", systemImage: "checkmark.seal") { sheet = .release }
            }
            Button("Kolonnen und Fahrzeuge", systemImage: "truck.box") { showsCrews = true }
                .accessibilityIdentifier("planBoardCrews")
            Section("Besetzung übernehmen") {
                ForEach(StaffingCopy.Scope.allCases, id: \.self) { scope in
                    Button(StaffingCopy.title(scope), systemImage: scope == .previousWeek ? "calendar" : "clock.arrow.circlepath") {
                        copyScope = scope
                    }
                }
            }
        } label: {
            Label("Weitere Aktionen", systemImage: "ellipsis")
        }
        .disabled(day == nil)
        .accessibilityIdentifier("planBoardMenu")
        // Rückfrage am Menü (eigener Anker; mehrere Rückfragen an derselben Ansicht verdrängen sich).
        .confirmationDialog(copyQuestion, isPresented: Binding { copyScope != nil } set: { if !$0 { copyScope = nil } },
                            titleVisibility: .visible, presenting: copyScope) { scope in
            Button("Nur leere") { Task { await copy(scope, overwrite: false) } }
            Button("Alle ersetzen", role: .destructive) { Task { await copy(scope, overwrite: true) } }
            Button("Abbrechen", role: .cancel) {}
        } message: { _ in
            Text(StaffingCopy.explanation)
        }
    }

    private var copyQuestion: String {
        guard let scope = copyScope, let request = StaffingCopy.request(scope, day: dayText, overwrite: false) else { return "Besetzung übernehmen" }
        return StaffingCopy.question(request)
    }

    // MARK: Stand

    private var statusLines: [AnyView] {
        var lines: [AnyView] = []
        if !isCurrent, day != nil {
            lines.append(AnyView(NoticeLine(tone: .neutral, text: "Keine Verbindung. Stand \(loadedAt?.shortStamp ?? "unbekannt"), Änderungen werden vorgemerkt.",
                                            symbol: "wifi.slash")
                .accessibilityIdentifier("staffingOffline")))
        }
        if !pending.isEmpty {
            let failed = pending.contains { $0.error != nil }
            lines.append(AnyView(NoticeLine(tone: failed ? .danger : .warning,
                                            text: failed ? "Vorgemerkte Änderung abgelehnt" : (pending.count == 1 ? "1 Änderung vorgemerkt" : "\(pending.count) Änderungen vorgemerkt"),
                                            symbol: "tray.and.arrow.up", actionTitle: "Anzeigen") { sheet = .pending }))
        }
        if let holiday = day?.holiday {
            lines.append(AnyView(NoticeLine(tone: .info, text: "Feiertag: \(holiday)", symbol: "calendar")))
        }
        if let plan = currentPlan, plan.stopCount > 0 || plan.release != nil {
            if let release = plan.release {
                let changed = release.changedCount
                lines.append(AnyView(PlanStatusBar(
                    tone: changed > 0 ? .warning : .success,
                    symbol: changed > 0 ? "arrow.triangle.2.circlepath" : "checkmark.seal.fill",
                    title: changed > 0 ? "\(DispatchSummary.changes(changed)) seit Freigabe" : "Freigegeben",
                    detail: "\(release.releasedAt.shortStamp), \(release.releasedByName)",
                    actionTitle: changed > 0 ? "Neu freigeben" : "Freigabe", action: { sheet = .release },
                    removed: release.removed.map { "\($0.title), \($0.activity)" })
                    .accessibilityIdentifier("releaseStatus")))
            } else {
                lines.append(AnyView(PlanStatusBar(
                    tone: .neutral, symbol: "pencil.and.outline", title: "Entwurf", detail: "Noch nicht freigegeben",
                    actionTitle: "Freigeben", action: { sheet = .release }, removed: [])
                    .accessibilityIdentifier("releaseStatus")))
            }
        }
        for warning in notice {
            lines.append(AnyView(NoticeLine(tone: .warning, text: warning, symbol: "exclamationmark.triangle")))
        }
        return lines
    }

    // MARK: Einsatz

    /// Karte eines Einsatzes: Uhrzeit und Kolonne, Baustelle mit Adresse (Tippen öffnet die Bauakte), darunter die Personen.
    private func jobCard(_ job: StaffingDay.Job, in day: StaffingDay) -> some View {
        let names = DailyStaffing.shortNames(day)
        return VStack(alignment: .leading, spacing: Space.m) {
            HStack(alignment: .top, spacing: Space.xs) {
                NavigationLink(value: HomeRoute.bauakte(job.bauakteId)) {
                    VStack(alignment: .leading, spacing: 3) {
                        FlowLayout(spacing: 10) {
                            Text(job.timeText).font(Typo.subheadStrong.monospacedDigit()).foregroundStyle(Theme.accent)
                            if let crew = job.crewName {
                                HStack(spacing: 5) {
                                    StatusDot(color: Color(hexString: job.crewColor) ?? Theme.accent, size: 9)
                                    Text(crew).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                                }
                            }
                        }
                        Text(job.title).font(Typo.headline).foregroundStyle(Theme.textPrimary)
                        Text(job.activity).font(Typo.subhead).foregroundStyle(Theme.textPrimary)
                        if let address = job.address {
                            Text(address).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                        }
                    }
                    .multilineTextAlignment(.leading)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityHint("Öffnet die Bauakte")
                .accessibilityIdentifier("planJob-\(job.title)")
                jobMenu(job)
            }
            if job.isUnstaffed {
                Label("Noch niemand eingeteilt", systemImage: "exclamationmark.circle.fill")
                    .labelStyle(TightLabelStyle())
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.warning)
            }
            FlowLayout(spacing: Space.s) {
                ForEach(job.people) { person in
                    personChip(names[person.id] ?? person.name, person: person, from: job.id, hasConflict: !job.conflicts(of: person.id).isEmpty)
                }
                Button { sheet = .people(job) } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "person.badge.plus").imageScale(.medium).accessibilityHidden(true)
                        Text(job.isUnstaffed ? "Personen einteilen" : "Personen").lineLimit(1)
                    }
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.accent)
                    .padding(.horizontal, Space.m + 2)
                    .frame(minHeight: Size.minTap)
                    .background(Theme.accentSoft, in: Capsule())
                    .contentShape(Capsule())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Personen für \(job.title) wählen")
                .accessibilityIdentifier("planPeople-\(job.title)")
            }
            let hints = job.conflicts.map(\.text) + job.notes
            if !hints.isEmpty {
                VStack(alignment: .leading, spacing: Space.xs) {
                    ForEach(Array(Set(hints)).sorted(), id: \.self) { hint in
                        Label(hint, systemImage: "exclamationmark.triangle.fill")
                            .labelStyle(TightLabelStyle())
                            .font(Typo.meta)
                            .foregroundStyle(Theme.warning)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
            }
        }
        .padding(Space.l)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Theme.surface, in: cardShape)
        .contentShape(cardShape)
        .dropDestination(for: String.self) { items, _ in drop(items, on: job) }
    }

    private func jobMenu(_ job: StaffingDay.Job) -> some View {
        let stop = currentPlan.flatMap { plan in (plan.crews.flatMap(\.stops) + plan.withoutCrew).first { $0.assignmentId == job.assignmentId } }
        return Menu {
            Button("Personen wählen", systemImage: "person.badge.plus") { sheet = .people(job) }
            if let stop {
                Section {
                    Button("Verschieben", systemImage: "arrow.right.circle") { sheet = .move(stop, crewId: job.crewId, timeOnly: false) }
                    Button("Uhrzeit ändern", systemImage: "clock") { sheet = .move(stop, crewId: job.crewId, timeOnly: true) }
                    if job.crewId != nil {
                        Button("Auf nächsten freien Tag", systemImage: "calendar.badge.plus") {
                            Task { await send(.nextFreeDay(id: job.assignmentId, title: job.title), done: "Auf den nächsten freien Tag gelegt") }
                        }
                    }
                }
                Section {
                    if let url = stop.mapsURL {
                        Button("Route starten", systemImage: "arrow.triangle.turn.up.right.diamond") { openURL(url) }
                    }
                    if let url = ContactLink.phone(stop.siteContactPhone) {
                        Button("\(stop.siteContactName ?? "Ansprechpartner") anrufen", systemImage: "phone") { openURL(url) }
                    }
                }
            }
            Section {
                Button("Aus dem Plan nehmen", systemImage: "trash", role: .destructive) { removing = job }
            }
        } label: {
            Image(systemName: "ellipsis")
                .font(.body.weight(SymbolWeight.control))
                .foregroundStyle(Theme.accent)
                .frame(width: Size.minTap, height: Size.minTap)
                .background(Theme.fill, in: Circle())
                .contentShape(Circle())
        }
        .accessibilityLabel("Aktionen für \(job.title)")
        .accessibilityIdentifier("planJobMenu-\(job.title)")
    }

    // MARK: Personen

    /// Person als große Kapsel: Tippen öffnet die Auswahl des Einsatzes, auf dem iPad auch zum Ziehen.
    private func personChip(_ name: String, person: StaffingDay.Person, from source: UUID?, hasConflict: Bool = false) -> some View {
        Button { sheet = .person(person) } label: {
            HStack(spacing: 6) {
                if hasConflict {
                    Image(systemName: "exclamationmark.triangle.fill").imageScale(.small).accessibilityHidden(true)
                }
                Text(name).lineLimit(1)
            }
            .font(Typo.subheadStrong)
            .foregroundStyle(hasConflict ? Theme.warning : Theme.textPrimary)
            .padding(.horizontal, Space.m + 2)
            .frame(minHeight: Size.minTap)
            .background(hasConflict ? Theme.warningSoft : Theme.fill, in: Capsule())
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .modifier(StaffingDraggable(enabled: allowsDragging, payload: StaffingDrag.payload(person.id, from: source), name: name))
        .accessibilityLabel(person.name)
        .accessibilityHint("Einsatz wählen, umsetzen oder herausnehmen")
        .accessibilityIdentifier("planPerson-\(person.name)")
    }

    /// Personen ohne Einsatz. Bei vielen zunächst die ersten zehn, damit die Einsätze im Blick bleiben.
    @ViewBuilder
    private func freeCard(_ day: StaffingDay) -> some View {
        let names = DailyStaffing.shortNames(day)
        let limit = 10
        let shown = showsAllFree || day.free.count <= limit + 1 ? day.free : Array(day.free.prefix(limit))
        peopleCard(title: "Ohne Einsatz", count: day.free.count) {
            if day.free.isEmpty {
                Text("Alle verfügbaren Personen sind eingeteilt.").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            } else {
                FlowLayout(spacing: Space.s) {
                    ForEach(shown) { person in personChip(names[person.id] ?? person.name, person: person, from: nil) }
                    if shown.count < day.free.count {
                        Button("Alle \(day.free.count) anzeigen") { withAnimation(.snappy) { showsAllFree = true } }
                            .font(Typo.subheadStrong)
                            .foregroundStyle(Theme.accent)
                            .frame(minHeight: Size.minTap)
                            .padding(.horizontal, Space.s)
                    }
                }
            }
        }
        .accessibilityIdentifier("planFree")
    }

    @ViewBuilder
    private func absentCard(_ day: StaffingDay) -> some View {
        if !day.absent.isEmpty {
            peopleCard(title: "Abwesend", count: day.absent.count) {
                ForEach(day.absent) { absent in absentRow(absent, in: day) }
            }
        }
    }

    private func absentRow(_ absent: StaffingDay.Absent, in day: StaffingDay) -> some View {
        Button { sheet = .person(StaffingDay.Person(id: absent.id, name: absent.name)) } label: {
            personLine(absent.name, detail: DailyStaffing.status(of: absent.id, in: day).text)
        }
        .buttonStyle(.plain)
    }

    private func personLine(_ name: String, detail: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(name).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
            Text(detail).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
        }
        .multilineTextAlignment(.leading)
        .frame(maxWidth: .infinity, minHeight: Size.minTap, alignment: .leading)
        .contentShape(Rectangle())
    }

    private func peopleCard<Content: View>(title: String, count: Int?, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: Space.m) {
            HStack {
                Text(title).font(Typo.headline).foregroundStyle(Theme.textPrimary)
                Spacer(minLength: Space.s)
                if let count { Text("\(count)").font(Typo.headline.monospacedDigit()).foregroundStyle(Theme.textSecondary) }
            }
            content()
        }
        .padding(Space.l)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Theme.surface, in: cardShape)
        .accessibilityElement(children: .contain)
    }

    /// iPad: alle Personen des Tages rechts neben den Einsätzen, zum Antippen und Ziehen.
    private func peopleColumn(_ day: StaffingDay) -> some View {
        let assigned = DailyStaffing.people(day).filter { DailyStaffing.status(of: $0.id, in: day).kind == .assigned }
        return ScrollView {
            VStack(spacing: Space.m) {
                freeCard(day)
                if !assigned.isEmpty {
                    peopleCard(title: "Eingeteilt", count: assigned.count) {
                        ForEach(assigned) { person in
                            let status = DailyStaffing.status(of: person.id, in: day)
                            Button { sheet = .person(person) } label: {
                                personLine(person.name, detail: (status.jobs.map(\.title) + status.areas).joined(separator: ", "))
                            }
                            .buttonStyle(.plain)
                            .modifier(StaffingDraggable(enabled: true, payload: StaffingDrag.payload(person.id, from: nil), name: person.name))
                        }
                    }
                }
                absentCard(day)
            }
            .padding(.trailing, Space.l)
            .padding(.vertical, Space.s)
        }
        .accessibilityIdentifier("planPeopleColumn")
    }

    /// Einplanungen ohne Baustelle (z. B. VERW Bürozeit).
    @ViewBuilder
    private func internalCard(_ day: StaffingDay) -> some View {
        if !day.internalSlots.isEmpty {
            let names = DailyStaffing.shortNames(day)
            peopleCard(title: "Interne Bereiche", count: nil) {
                ForEach(day.internalSlots) { slot in
                    VStack(alignment: .leading, spacing: Space.s) {
                        FlowLayout(spacing: 10) {
                            HStack(spacing: 5) {
                                StatusDot(color: Color(hexString: slot.areaColor) ?? Theme.accent, size: 9)
                                Text(slot.label).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                            }
                            Text(slot.standardRuleId == nil ? slot.timeText : "\(slot.timeText), Standard")
                                .font(Typo.subhead.monospacedDigit()).foregroundStyle(Theme.textSecondary)
                        }
                        FlowLayout(spacing: Space.s) {
                            ForEach(slot.people) { person in personChip(names[person.id] ?? person.name, person: person, from: nil) }
                        }
                    }
                    .accessibilityElement(children: .contain)
                    .accessibilityIdentifier("planInternal-\(slot.areaCode)")
                }
            }
        }
    }

    /// Abgelegte Person: aus einem Einsatz oder der Spalte wird sie hierher umgesetzt.
    private func drop(_ items: [String], on job: StaffingDay.Job) -> Bool {
        guard let day, let item = items.first, let drag = StaffingDrag(item), drag.source != job.assignmentId, !job.contains(drag.person),
              let person = DailyStaffing.people(day).first(where: { $0.id == drag.person }) else { return false }
        Task { await staff(DailyStaffing.moving(person.id, from: drag.source, to: job.assignmentId, in: day), person: person, job: job) }
        return true
    }

    private func staff(_ changes: [PlanChange.StaffAssignment], person: StaffingDay.Person, job: StaffingDay.Job) async {
        let name = PersonName.short(person.name)
        await setStaff(changes, text: "\(name) bei \(job.title) einteilen", done: "\(name) bei \(job.title) eingeteilt")
    }

    // MARK: Blätter

    @ViewBuilder
    private func sheetView(_ item: BoardSheet) -> some View {
        switch item {
        case let .people(job):
            if let day {
                PlanPeopleSheet(job: job, day: day, dayTitle: dayTitle) { changes in
                    sheet = nil
                    guard let changes else { return }
                    let count = changes.last?.userIds.count ?? 0
                    let who = count == 1 ? "1 Person" : "\(count) Personen"
                    Task { await setStaff(changes, text: "\(job.title): \(who) einteilen", done: count == 0 ? "Besetzung geleert" : "\(who) bei \(job.title)") }
                }
            }
        case let .person(person):
            if let day {
                PlanPersonSheet(person: person, day: day, dayTitle: dayTitle) { action in
                    sheet = nil
                    guard let action else { return }
                    handle(action, person: person, in: day)
                }
            }
        case let .create(person):
            StaffingQuickSheet(initialDay: date, initialPeople: person.map { [$0.id] } ?? [], title: "Einsatz anlegen") { result in
                sheet = nil
                guard let result else { return }
                toast = result
                Task { await load() }
            }
        case let .move(stop, crewId, timeOnly):
            if let currentPlan {
                MoveStopSheet(stop: stop, crewId: crewId, day: date, plan: currentPlan, timeOnly: timeOnly) { change in
                    sheet = nil
                    if let change { Task { await send(change, done: timeOnly ? "Uhrzeit geändert" : "Verschoben") } }
                }
            }
        case .release:
            if let currentPlan {
                ReleasePlanSheet(day: date, plan: currentPlan) { action in
                    sheet = nil
                    if let action { Task { await release(action) } }
                }
            }
        case .calendar:
            NavigationStack {
                DatePicker("Tag", selection: $date, displayedComponents: .date)
                    .datePickerStyle(.graphical)
                    .padding()
                    .pageTitle("Tag wählen")
                    .navigationBarTitleDisplayMode(.inline)
                    .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { sheet = nil } } }
            }
        case .pending:
            PendingPlanChangesView(entries: $pending, outbox: outbox)
        }
    }

    private func handle(_ action: PlanPersonSheet.Action, person: StaffingDay.Person, in day: StaffingDay) {
        let name = PersonName.short(person.name)
        switch action {
        case let .assign(job, additional):
            let changes = additional ? DailyStaffing.adding(person.id, to: job.assignmentId, in: day)
                                     : DailyStaffing.moving(person.id, from: nil, to: job.assignmentId, in: day)
            Task { await staff(changes, person: person, job: job) }
        case let .remove(job):
            Task {
                await setStaff(DailyStaffing.removing(person.id, from: job.assignmentId, in: day), text: "\(name) aus \(job.title) nehmen",
                               done: "\(name) herausgenommen")
            }
        case let .removeInternal(slot):
            Task { await removeInternal(person, from: slot) }
        case .otherSite:
            Task {
                // Erst wenn das Blatt geschlossen ist, das nächste öffnen.
                try? await Task.sleep(for: .milliseconds(350))
                sheet = .create(person)
            }
        }
    }

    // MARK: Ändern

    /// Schreibschutz (Wartung, Speicher): Hinweis zeigen und nichts ändern.
    private func isBlocked() -> Bool {
        guard model.active?.sync?.isReadOnly == true else { return false }
        toast = .warning("Nur Ansicht: Planen ist gerade gesperrt.")
        return true
    }

    /// Tagesbesetzung: sofort im Stand zeigen, dann senden; bei Ablehnung den alten Stand zurück.
    private func setStaff(_ changes: [PlanChange.StaffAssignment], text: String, done: String) async {
        guard !changes.isEmpty, let current = day, !isBlocked() else { return }
        withAnimation(.snappy) { day = DailyStaffing.applying(changes, to: current) }
        await send(.staff(day: current.day, assignments: changes, text: text), done: done, restore: current)
    }

    /// Online sofort an den Server, ohne Verbindung vormerken.
    private func send(_ change: PlanChange, done: String, restore: StaffingDay? = nil) async {
        removing = nil
        guard let active = model.active, restore != nil || !isBlocked() else { return }
        do throws(APIError) {
            let result = try await active.client.apply(change)
            toast = .success(result.movedTo.flatMap { CalendarDay.date($0) }.map {
                "Verschoben auf \($0.formatted(.dateTime.weekday(.wide).day().month()))"
            } ?? done)
            await load()
            notice = result.warnings
        } catch {
            if error == .offline, let outbox {
                try? await outbox.add(change)
                pending = await outbox.entries()
                isCurrent = false
                toast = .info("Keine Verbindung, Änderung vorgemerkt")
            } else {
                if let restore, restore.day == dayText { day = restore }
                toast = .error(error.serverMessage ?? error.message)
            }
        }
    }

    /// Person aus einem internen Bereich nehmen (nur mit Verbindung).
    private func removeInternal(_ person: StaffingDay.Person, from slot: InternalSlot) async {
        guard let active = model.active, !isBlocked() else { return }
        do throws(APIError) {
            try await active.client.removeFromInternal(slot, person: person.id)
            toast = .success("\(PersonName.short(person.name)) aus \(slot.areaCode) herausgenommen")
            await load()
        } catch {
            toast = error == .offline ? .warning("Keine Verbindung. Interne Bereiche lassen sich nur mit Verbindung ändern.")
                                      : .error(error.serverMessage ?? error.message)
        }
    }

    /// Übernehmen nur mit Verbindung (wirkt auf den aktuellen Stand des Servers).
    private func copy(_ scope: StaffingCopy.Scope, overwrite: Bool) async {
        copyScope = nil
        guard let client = model.active?.client, !isBlocked(),
              let request = StaffingCopy.request(scope, day: dayText, overwrite: overwrite) else { return }
        do throws(APIError) {
            let result = try await client.copyStaffing(request)
            toast = .success(result.message)
            await load()
        } catch {
            toast = .error(error == .offline ? "Besetzung übernehmen geht nur mit Verbindung." : (error.serverMessage ?? error.message))
        }
    }

    /// Freigeben bzw. Freigabe zurücknehmen, nur mit Verbindung (hält den aktuellen Stand fest).
    private func release(_ action: ReleasePlanSheet.Action) async {
        guard let client = model.active?.client, !isBlocked() else { return }
        do throws(APIError) {
            switch action {
            case let .release(from, to, note):
                let infos = try await client.releasePlan(from: from, to: to, note: note)
                toast = .success(infos.count > 1 ? "\(infos.count) Tage freigegeben" : "Plan freigegeben")
            case let .withdraw(day):
                try await client.withdrawRelease(day: day)
                toast = .success("Freigabe zurückgenommen")
            }
            await load()
        } catch {
            toast = .error(error == .offline ? "Freigeben geht nur mit Verbindung." : (error.serverMessage ?? error.message))
        }
    }

    // MARK: Laden

    private func load() async {
        guard let active = model.active else { return }
        loading = true
        defer { loading = false }
        notice = []
        let requested = dayText
        // Beim Wechsel des Tages nie den Stand des vorherigen zeigen.
        if let day, day.day != requested { self.day = nil }
        if let outbox, !(await outbox.entries()).isEmpty {
            let result = await outbox.flush(using: active.client)
            if result.sent > 0 { toast = "\(result.sent) vorgemerkte \(result.sent == 1 ? "Änderung" : "Änderungen") gesendet" }
            notice = result.warnings
        }
        pending = await outbox?.entries() ?? []
        // Freigabe und Kolonnen gleichzeitig mit der Besetzung laden.
        let planTask = Task { await DayPlanStore.load(day: requested, model: model) }
        var base: StaffingDay?
        var problem: String?
        var current = true
        do throws(APIError) {
            base = try await active.client.staffingDay(requested)
            if let base { await StaffingStore.save(base, model: model) } else { problem = "Für die Planung fehlt Ihnen die Berechtigung." }
        } catch {
            if error.status == 403 {
                problem = "Für die Planung fehlt Ihnen die Berechtigung."
            } else {
                current = false
                if let stored = await StaffingStore.cached(day: requested, model: model) {
                    base = stored.day
                    if requested == dayText { loadedAt = stored.loadedAt }
                } else {
                    problem = error == .offline
                        ? "Ohne Verbindung ist dieser Tag nicht verfügbar. Einmal mit Verbindung geöffnet, bleibt er auf dem Gerät."
                        : error.message
                }
            }
        }
        let freshPlan = await planTask.value
        guard requested == dayText, !Task.isCancelled else { return }
        if current { loadedAt = .now }
        isCurrent = current
        message = problem
        plan = freshPlan
        day = base.map { DailyStaffing.applyingPending(pending.filter { $0.error == nil }.map(\.change), to: $0) }
        await applyShotScene()
    }

    /// Screenshot-Modus: Blatt oder Rückfrage der Szene öffnen.
    private func applyShotScene() async {
        guard let shotScene, let day, sheet == nil else { return }
        try? await Task.sleep(for: .milliseconds(400))
        switch shotScene {
        case "besetzung-auswahl": sheet = (day.jobs.first { $0.isUnstaffed } ?? day.jobs.first).map { .people($0) }
        case "besetzung-person": sheet = day.jobs.first { !$0.isUnstaffed }?.people.last.map { .person($0) }
        case "besetzung-uebernehmen": copyScope = .previousWorkday
        case "besetzung-einplanen", "besetzung-verw": sheet = .create(nil)
        case "dispo-verschieben":
            if let plan = currentPlan, let stop = plan.crews.flatMap(\.stops).first {
                sheet = .move(stop, crewId: plan.crew(of: stop.assignmentId)?.id, timeOnly: false)
            }
        case "dispo-freigabe": sheet = .release
        case "dispo-meldung": toast = .success("Plan freigegeben")
        default: break
        }
    }
}

// MARK: Ziehen und Zwischenspeicher

/// Ziehen nur auf dem iPad; auf dem iPhone bleibt langes Drücken ohne Wirkung.
struct StaffingDraggable: ViewModifier {
    let enabled: Bool
    let payload: String
    let name: String

    func body(content: Content) -> some View {
        if enabled {
            content.draggable(payload) {
                Text(name)
                    .font(Typo.subheadStrong)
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
