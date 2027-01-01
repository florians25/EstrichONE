import EstrichCore
import SwiftUI

/// „Einsatz anlegen“ (Recht `planning.manage`): Baustelle, Tag oder mehrere Tage, Kolonne auf Wunsch, Personen in einer
/// Mehrfachauswahl mit Status (frei, eingeteilt, abwesend), Uhrzeit und Tätigkeit. Aus der Bauakte ist die Baustelle vorbelegt,
/// aus Heute und der Disposition wird sie gewählt (am Tag geplante Baustellen zuerst). Eine Kolonne wählt ihre verfügbaren
/// Mitarbeiter gleich mit aus. Je Tag ergänzt die App den vorhandenen Einsatz der Baustelle um die gewählten Personen, sonst
/// legt sie einen Einsatz mit dieser Besetzung an (`StaffingQuickPlan`). Ohne Verbindung vorgemerkt.
struct StaffingQuickSheet: View {
    /// Vorbelegte Baustelle; ohne Angabe wird sie im Blatt gewählt.
    var target: QuickPlanSheet.Target?
    var initialDay: Date = .now
    /// Vorbelegte Uhrzeit (z. B. aus dem Kalender: Tippen ins Raster); ohne Angabe die Tagesarbeitszeit der Firma.
    var initialTime: Date? = nil
    /// Vorgewählte Personen (aus der Disposition: Person auf eine weitere Baustelle planen).
    var initialPeople: Set<UUID> = []
    /// Titel des Blatts (aus der Bauakte: „Mitarbeiter einplanen“).
    var title = "Einsatz anlegen"
    /// Ergebnis als Meldung; `nil` = abgebrochen.
    let done: (BannerMessage?) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var chosen: QuickPlanSheet.Target?
    /// Interner Bereich statt Baustelle (z. B. VERW für Bürozeit).
    @State private var area: InternalArea?
    @State private var start = Calendar.current.startOfDay(for: .now)
    @State private var dayCount = 1
    @State private var skipWeekends = true
    /// Tagesbesetzung des ersten Tages (Personen, Status, vorhandener Einsatz).
    @State private var staffing: StaffingDay?
    @State private var staffingCurrent = true
    @State private var loading = true
    @State private var selected: Set<UUID> = []
    @State private var activity = QuickPlan.activities[0]
    @State private var hasTime = true
    // Tagesarbeitszeit der Firma (Verwaltung › Firma › Planung), z. B. 06:30 bis 15:00 Uhr.
    @State private var startTime = PlanTime.date(PlanningWorkday.start)
    @State private var hasEnd = true
    @State private var endTime = PlanTime.date(PlanningWorkday.end)
    /// Kolonnen des ersten Tages mit ihren verfügbaren Mitarbeitern.
    @State private var crews: [DayPlan.Crew] = []
    @State private var crewId: UUID?
    @State private var saving = false
    @State private var prepared = false

    private var current: QuickPlanSheet.Target? { target ?? chosen }
    private var startText: String { CalendarDay.string(start) }
    private var days: [String] { StaffingQuickPlan.days(from: start, count: dayCount, skipWeekends: skipWeekends) }

    /// Personen des Tages: frei zuerst, dann eingeteilt, dann abwesend; je Gruppe nach Namen.
    private var people: [StaffingDay.Person] {
        guard let staffing else { return [] }
        func rank(_ person: StaffingDay.Person) -> Int {
            switch DailyStaffing.status(of: person.id, in: staffing).kind {
            case .free: 0
            case .assigned: 1
            case .absent: 2
            }
        }
        return DailyStaffing.people(staffing).sorted { (rank($0), $0.name.lowercased()) < (rank($1), $1.name.lowercased()) }
    }

    private var chosenPeople: [StaffingDay.Person] { people.filter { selected.contains($0.id) } }

    private var existingJob: StaffingDay.Job? {
        guard area == nil else { return nil }
        return current.flatMap { StaffingQuickPlan.existingJob(of: $0.id, in: staffing) }
    }

    /// Am ersten Tag schon auf dem gewählten Bereich eingeplant.
    private func onArea(_ person: UUID) -> Bool {
        guard let area else { return false }
        return staffing?.internalSlots.contains { $0.areaId == area.id && $0.contains(person) } == true
    }

    var body: some View {
        NavigationStack {
            Form {
                siteSection
                daySection
                crewSection
                peopleSection
                if area != nil { areaTimeSection } else { jobSection }
            }
            .pageTitle(title)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { done(nil) } }
            }
            .safeAreaInset(edge: .bottom) { confirmBar }
        }
        .fullEditSheet()
        .interactiveDismissDisabled(!selected.isEmpty)
        .onAppear {
            guard !prepared else { return }
            prepared = true
            start = Calendar.current.startOfDay(for: initialDay)
            if let initialTime {
                startTime = initialTime
                hasTime = true
                // Ende der Tagesarbeitszeit nur, wenn der gewählte Beginn davor liegt.
                hasEnd = PlanTime.text(initialTime) < PlanningWorkday.end
            }
            activity = QuickPlan.defaultActivity(for: target?.status)
            selected = initialPeople
        }
        .task(id: startText) { await loadStaffing() }
        .task(id: startText) {
            let requested = startText
            let plan = await DayPlanStore.load(day: requested, model: model)
            guard requested == startText, !Task.isCancelled else { return }
            crews = plan?.crews ?? []
            if let crewId, !crews.contains(where: { $0.id == crewId }) { self.crewId = nil }
        }
    }

    // MARK: Abschnitte

    @ViewBuilder
    private var siteSection: some View {
        Section(target == nil ? "Baustelle oder Bereich" : "Baustelle") {
            if let area {
                HStack(spacing: Space.m) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(area.label).font(Typo.bodyStrong).fixedSize(horizontal: false, vertical: true)
                        Text("Interner Bereich ohne Baustelle").font(Typo.meta).foregroundStyle(Theme.textSecondary)
                    }
                    Spacer(minLength: 0)
                    Button("Ändern") { self.area = nil }
                        .font(Typo.subheadStrong)
                        .buttonStyle(.borderless)
                }
                .accessibilityIdentifier("staffingQuickArea")
            } else if let current {
                HStack(spacing: Space.m) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(current.title).font(Typo.bodyStrong).fixedSize(horizontal: false, vertical: true)
                        if let subtitle = current.subtitle, !subtitle.isEmpty {
                            Text(subtitle).font(Typo.meta).foregroundStyle(Theme.textSecondary).fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    Spacer(minLength: 0)
                    if target == nil {
                        Button("Ändern") { chosen = nil }
                            .font(Typo.subheadStrong)
                            .buttonStyle(.borderless)
                    }
                }
                .accessibilityIdentifier("staffingQuickSite")
            } else {
                NavigationLink {
                    StaffingSitePicker(staffing: staffing, onPickArea: { picked in
                        area = picked
                        hasTime = false
                    }) { site in
                        chosen = site
                        activity = QuickPlan.defaultActivity(for: site.status)
                    }
                } label: {
                    Label("Baustelle oder Bereich wählen", systemImage: "building.2")
                }
                .accessibilityIdentifier("staffingQuickChooseSite")
            }
        }
    }

    private var daySection: some View {
        Section {
            DatePicker("Ab", selection: $start, displayedComponents: .date)
                .accessibilityIdentifier("staffingQuickDate")
            Stepper(value: $dayCount, in: 1...StaffingQuickPlan.maxDays) {
                LabeledContent("Tage", value: dayCount == 1 ? "1 Tag" : "\(dayCount) Tage")
            }
            .accessibilityIdentifier("staffingQuickDays")
            if dayCount > 1 {
                Toggle("Wochenende auslassen", isOn: $skipWeekends)
            }
        } header: {
            Text("Tag")
        } footer: {
            if dayCount > 1 {
                Text(days.map { PlanChange.displayDay($0) }.joined(separator: ", "))
            }
        }
    }

    /// Kolonne auf Wunsch (Farbe im Plan, Fahrzeuge); besteht der Einsatz schon, behält er seine Kolonne.
    @ViewBuilder
    private var crewSection: some View {
        if area == nil, existingJob == nil, !crews.isEmpty {
            Section {
                Picker("Kolonne", selection: Binding(get: { crewId }, set: { chooseCrew($0) })) {
                    Text("Ohne Kolonne").tag(UUID?.none)
                    ForEach(crews) { crew in Text(crew.name).tag(UUID?.some(crew.id)) }
                }
                .accessibilityIdentifier("staffingQuickCrew")
            } footer: {
                if crewId != nil {
                    Text("Die verfügbaren Mitarbeiter der Kolonne sind unten ausgewählt und lassen sich ändern.")
                }
            }
        }
    }

    /// Kolonne wählen: ihre verfügbaren Mitarbeiter ersetzen die Auswahl der bisherigen Kolonne, einzeln Gewählte bleiben.
    private func chooseCrew(_ id: UUID?) {
        let before = Set(crews.first { $0.id == crewId }?.available.map(\.id) ?? [])
        let known = Set(people.map(\.id))
        crewId = id
        selected = selected.subtracting(before).union(crews.first { $0.id == id }?.available.map(\.id).filter(known.contains) ?? [])
    }

    @ViewBuilder
    private var peopleSection: some View {
        Section {
            if let staffing {
                if people.isEmpty {
                    Text("Keine Mitarbeiter für diesen Tag bekannt.")
                        .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                ForEach(people) { person in
                    personRow(person, in: staffing)
                }
            } else if loading {
                HStack(spacing: Space.s) {
                    ProgressView()
                    Text("Mitarbeiter werden geladen …").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
            } else {
                Text("Ohne Verbindung ist die Besetzung dieses Tages nicht bekannt. Öffnen Sie den Tag einmal mit Verbindung, dann bleibt er auf dem Gerät.")
                    .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            }
        } header: {
            HStack {
                Text("Mitarbeiter")
                Spacer()
                if !selected.isEmpty {
                    Text("\(selected.count) gewählt").monospacedDigit()
                }
            }
        } footer: {
            VStack(alignment: .leading, spacing: Space.xs) {
                if let staffing, current != nil || area != nil {
                    ForEach(StaffingQuickPlan.hints(for: chosenPeople, bauakteId: area == nil ? current?.id : nil, areaId: area?.id, in: staffing),
                            id: \.self) { hint in
                        Label(hint, systemImage: "exclamationmark.triangle.fill")
                            .foregroundStyle(Color.orange)
                    }
                }
                if staffing != nil, !staffingCurrent {
                    Text("Keine Verbindung. Status nach dem zuletzt geladenen Stand.")
                }
            }
        }
    }

    private func personRow(_ person: StaffingDay.Person, in staffing: StaffingDay) -> some View {
        let status = DailyStaffing.status(of: person.id, in: staffing)
        let already = existingJob?.contains(person.id) == true || onArea(person.id)
        let isOn = already || selected.contains(person.id)
        return Button {
            if selected.contains(person.id) { selected.remove(person.id) } else { selected.insert(person.id) }
        } label: {
            HStack(spacing: Space.m) {
                Image(systemName: isOn ? "checkmark.circle.fill" : "circle")
                    .font(.title3)
                    .foregroundStyle(isOn ? Theme.accent : Theme.textTertiary)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(person.name).font(Typo.body).foregroundStyle(Theme.textPrimary)
                    Text(already ? "Bereits hier eingeteilt" : status.text)
                        .font(Typo.subhead)
                        .foregroundStyle(status.kind == .absent && !already ? Color.orange : Theme.textSecondary)
                        .lineLimit(2)
                }
                Spacer(minLength: 0)
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(already)
        .accessibilityAddTraits(isOn ? .isSelected : [])
        .accessibilityIdentifier("staffingQuickPerson-\(person.name)")
    }

    private var jobSection: some View {
        Section {
            if let existingJob {
                Label {
                    Text("Am \(PlanChange.displayDay(startText)) besteht schon ein Einsatz: \(existingJob.timeText), \(existingJob.activity)"
                         + (existingJob.crewName.map { ", \($0)" } ?? "") + ". Die Personen werden dort ergänzt.")
                } icon: {
                    Image(systemName: "info.circle")
                }
                .font(Typo.subhead)
                .foregroundStyle(Theme.textSecondary)
            }
            Picker("Tätigkeit", selection: $activity) {
                ForEach(QuickPlan.activities, id: \.self) { Text($0).tag($0) }
            }
            .accessibilityIdentifier("staffingQuickActivity")
            Toggle("Uhrzeit festlegen", isOn: $hasTime.animation())
            if hasTime {
                DatePicker("Beginn", selection: $startTime, displayedComponents: .hourAndMinute)
                Toggle("Ende festlegen", isOn: $hasEnd.animation())
                if hasEnd {
                    DatePicker("Ende", selection: $endTime, displayedComponents: .hourAndMinute)
                }
            }
        } header: {
            Text("Einsatz")
        } footer: {
            if existingJob != nil || dayCount > 1 {
                Text("Vorhandene Einsätze dieser Baustelle behalten Uhrzeit, Tätigkeit und Kolonne.")
            }
        }
    }

    /// Interner Bereich: ganztägig oder mit Uhrzeit, ohne Tätigkeit und Kolonne.
    private var areaTimeSection: some View {
        Section {
            Toggle("Ganztägig", isOn: Binding(get: { !hasTime }, set: { hasTime = !$0 }).animation())
                .accessibilityIdentifier("staffingQuickAllDay")
            if hasTime {
                DatePicker("Von", selection: $startTime, displayedComponents: .hourAndMinute)
                Toggle("Ende festlegen", isOn: $hasEnd.animation())
                if hasEnd {
                    DatePicker("Bis", selection: $endTime, displayedComponents: .hourAndMinute)
                }
            }
        } header: {
            Text("Zeit")
        } footer: {
            Text("Interne Zeit ohne Bauakte, z. B. Büro, Lager oder Schulung. Erscheint im Wochenplan als eigene Zeile.")
        }
    }

    private var confirmBar: some View {
        Button {
            Task { await submit() }
        } label: {
            Text(selected.isEmpty ? (allowsEmpty ? "Ohne Personen anlegen" : "Einplanen") : "\(StaffingQuickPlan.peopleText(chosenPeople)) einplanen")
                .lineLimit(1)
                .frame(maxWidth: .infinity)
        }
        .estrichButton(.primary, size: .regular, fullWidth: true)
        .disabled((current == nil && area == nil) || (selected.isEmpty && !allowsEmpty) || saving)
        .accessibilityIdentifier("staffingQuickConfirm")
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.s)
        .background(Theme.surface.ignoresSafeArea(edges: .bottom))
    }

    /// Neuer Einsatz ohne Personen: Die Besetzung folgt später in der Disposition.
    private var allowsEmpty: Bool { area == nil && current != nil && existingJob == nil }

    // MARK: Laden und Senden

    private func loadStaffing() async {
        let requested = startText
        loading = true
        defer { if requested == startText { loading = false } }
        let (loaded, fresh) = await Self.staffing(for: requested, model: model)
        guard requested == startText, !Task.isCancelled else { return }
        staffing = loaded
        staffingCurrent = fresh
        // Wer nicht mehr in der Liste steht, ist auch nicht gewählt.
        let known = Set(people.map(\.id))
        selected = selected.filter(known.contains)
        applyShotScene()
    }

    /// Tagesbesetzung eines Tages: frisch vom Server (dann gespeichert), sonst der zuletzt geladene Stand.
    static func staffing(for day: String, model: AppModel) async -> (StaffingDay?, Bool) {
        guard let active = model.active else { return (nil, false) }
        do throws(APIError) {
            if let fresh = try await active.client.staffingDay(day) {
                await StaffingStore.save(fresh, model: model)
                return (fresh, true)
            }
            return (nil, true)
        } catch {
            return (await StaffingStore.cached(day: day, model: model)?.day, false)
        }
    }

    private func submit() async {
        if let area {
            await submit(area: area)
            return
        }
        guard let current, let active = model.active, !selected.isEmpty || allowsEmpty else { return }
        if active.sync?.isReadOnly == true {
            done(.warning("Nur Ansicht: Planen ist gerade gesperrt."))
            return
        }
        saving = true
        defer { saving = false }
        let team = chosenPeople
        let begin = hasTime ? PlanTime.text(startTime) : nil
        let end = hasTime && hasEnd ? PlanTime.text(endTime) : nil
        var changes: [PlanChange] = []
        for day in days {
            let dayStaffing = day == startText ? staffing : await Self.staffing(for: day, model: model).0
            if let change = StaffingQuickPlan.change(bauakteId: current.id, title: current.title, day: day, staffing: dayStaffing, people: team,
                                                     activity: activity, startTime: begin, endTime: end, crewId: crewId, allowsEmpty: allowsEmpty) {
                changes.append(change)
            }
        }
        guard !changes.isEmpty else {
            done(.info(team.isEmpty ? "Der Einsatz besteht bereits." : "Die gewählten Personen sind dort bereits eingeteilt."))
            return
        }
        var queued = 0
        var offline = false
        var warnings: [String] = []
        let outbox = active.sync.map { PlanningOutbox(store: $0.store) }
        for change in changes {
            if !offline {
                do throws(APIError) {
                    warnings += try await active.client.apply(change).warnings
                    continue
                } catch {
                    guard error == .offline else {
                        done(.error(error.serverMessage ?? error.message))
                        return
                    }
                    offline = true
                }
            }
            if let outbox, (try? await outbox.add(change)) != nil { queued += 1 }
        }
        if queued < changes.count, let store = active.sync?.store {
            // Eigene Einsätze neu laden, damit Heute und „Nächster Termin“ den neuen Stand zeigen.
            _ = await MyPlanning(store: store).load(using: active.client)
        }
        let text = StaffingQuickPlan.confirmation(people: team.count, days: changes.count)
        if offline {
            done(.info(queued > 0 ? "Keine Verbindung. \(text), vorgemerkt. Versand beim Öffnen der Disposition."
                                  : "Keine Verbindung. Die Änderung konnte nicht vorgemerkt werden."))
        } else {
            done(.success(text + (warnings.first.map { ". Hinweis: \($0)" } ?? "")))
        }
    }

    /// Interner Bereich: direkt an den Server (`POST /planning/internal`), ohne Verbindung nicht möglich.
    private func submit(area: InternalArea) async {
        guard let active = model.active, !selected.isEmpty else { return }
        if active.sync?.isReadOnly == true {
            done(.warning("Nur Ansicht: Planen ist gerade gesperrt."))
            return
        }
        saving = true
        defer { saving = false }
        let team = chosenPeople
        let request = InternalPlanRequest(areaId: area.id, userIds: team.map(\.id), days: days,
                                          startTime: hasTime ? PlanTime.text(startTime) : nil,
                                          endTime: hasTime && hasEnd ? PlanTime.text(endTime) : nil)
        do throws(APIError) {
            let result = try await active.client.planInternal(request)
            if let store = active.sync?.store {
                _ = await MyPlanning(store: store).load(using: active.client)
            }
            let text = StaffingQuickPlan.internalConfirmation(people: team, area: area.code, days: days.count)
            done(.success(text + (result.warnings.first.map { ". Hinweis: \($0)" } ?? "")))
        } catch {
            done(error == .offline ? .warning("Keine Verbindung. Interne Bereiche lassen sich nur mit Verbindung planen.")
                                   : .error(error.serverMessage ?? error.message))
        }
    }

    /// Screenshot-Modus: Baustelle (falls offen) und zwei freie Personen vorwählen.
    private func applyShotScene() {
        guard let shotScene, shotScene.hasSuffix("einplanen") || shotScene.hasSuffix("mitarbeiter") || shotScene.hasSuffix("verw"), selected.isEmpty,
              let staffing else { return }
        if shotScene.hasSuffix("verw"), area == nil, target == nil {
            Task {
                if let first = try? await model.active?.client.internalAreas().first {
                    area = first
                    hasTime = false
                }
            }
        }
        if current == nil, let job = staffing.jobs.first(where: \.isUnstaffed) ?? staffing.jobs.first {
            chosen = QuickPlanSheet.Target(id: job.bauakteId, title: [job.number, job.title].compactMap { $0 }.joined(separator: ", "), subtitle: job.address)
        }
        selected = Set(people.filter { DailyStaffing.status(of: $0.id, in: staffing).kind == .free }.prefix(2).map(\.id))
    }
}

/// Baustelle für „Mitarbeiter einplanen“: am Tag geplante Baustellen zuerst, dann die Bauakten auf dem Gerät (Suche).
struct StaffingSitePicker: View {
    let staffing: StaffingDay?
    /// Interner Bereich gewählt (z. B. VERW); ohne Angabe nur Baustellen.
    var onPickArea: ((InternalArea) -> Void)? = nil
    let onPick: (QuickPlanSheet.Target) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @State private var search = ""
    @State private var local: [Bauakte] = []
    @State private var areas: [InternalArea] = []

    private var planned: [QuickPlanSheet.Target] {
        var seen = Set<UUID>()
        let text = search.trimmingCharacters(in: .whitespaces)
        return (staffing?.jobs ?? []).sorted { $0.order < $1.order }.filter { seen.insert($0.bauakteId).inserted }
            .map { QuickPlanSheet.Target(id: $0.bauakteId, title: [$0.number, $0.title].compactMap { $0 }.joined(separator: ", "), subtitle: $0.address) }
            .filter { text.isEmpty || $0.title.localizedStandardContains(text) }
    }

    var body: some View {
        let plannedIds = Set(planned.map(\.id))
        List {
            if let onPickArea, !areas.isEmpty, search.isEmpty {
                Section {
                    ForEach(areas) { area in
                        Button {
                            onPickArea(area)
                            dismiss()
                        } label: {
                            HStack(spacing: Space.m) {
                                Text(area.code)
                                    .font(Typo.subheadStrong.monospaced())
                                    .padding(.horizontal, 6).padding(.vertical, 2)
                                    .overlay(RoundedRectangle(cornerRadius: 4).stroke(Color(hexString: area.color) ?? Theme.accent, lineWidth: 1.5))
                                Text(area.name).font(Typo.body).foregroundStyle(Theme.textPrimary)
                            }
                        }
                        .accessibilityIdentifier("staffingArea-\(area.code)")
                    }
                } header: {
                    Text("Interne Bereiche")
                } footer: {
                    Text("Für Bürozeit, Lager oder Schulung: ohne Bauakte, im Wochenplan als eigene Zeile.")
                }
            }
            if !planned.isEmpty {
                Section("Am Tag geplant") {
                    ForEach(planned) { site in row(site) }
                }
            }
            Section("Bauakten") {
                let others = local.filter { !plannedIds.contains($0.id) && !$0.phase.isClosed }.prefix(60)
                if others.isEmpty {
                    Text("Keine passenden Bauakten auf diesem Gerät.")
                        .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                ForEach(Array(others)) { bauakte in row(QuickPlanSheet.Target(bauakte)) }
            }
        }
        .searchable(text: $search, placement: .navigationBarDrawer(displayMode: .always), prompt: "Baustelle suchen")
        .pageTitle("Baustelle wählen")
        .navigationBarTitleDisplayMode(.inline)
        .task {
            guard onPickArea != nil else { return }
            areas = (try? await model.active?.client.internalAreas()) ?? []
        }
        .task(id: search) {
            try? await Task.sleep(for: .milliseconds(150))
            guard !Task.isCancelled else { return }
            let text = search.trimmingCharacters(in: .whitespaces)
            local = (try? await model.active?.service?.bauakten(search: text.isEmpty ? nil : text)) ?? []
        }
    }

    private func row(_ site: QuickPlanSheet.Target) -> some View {
        Button {
            onPick(site)
            dismiss()
        } label: {
            VStack(alignment: .leading, spacing: 2) {
                Text(site.title).font(Typo.body).foregroundStyle(Theme.textPrimary)
                if let subtitle = site.subtitle, !subtitle.isEmpty {
                    Text(subtitle).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                }
            }
        }
        .accessibilityIdentifier("staffingSite-\(site.title)")
    }
}
