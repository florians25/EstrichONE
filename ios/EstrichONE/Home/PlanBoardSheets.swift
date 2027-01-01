import EstrichCore
import SwiftUI

/// Personen eines Einsatzes für den Tag wählen: alle Mitarbeiter mit Häkchen und Status, ein Tipp auf „Übernehmen“.
/// Wer schon bei einem anderen Einsatz steht, wird dort auf Wunsch gleich herausgenommen.
struct PlanPeopleSheet: View {
    let job: StaffingDay.Job
    let day: StaffingDay
    let dayTitle: String
    /// Neue Besetzung (der gewählte Einsatz zuletzt); `nil` = abgebrochen.
    let done: ([PlanChange.StaffAssignment]?) -> Void

    @State private var selected: Set<UUID>
    @State private var movesOthers = true
    @State private var search = ""

    init(job: StaffingDay.Job, day: StaffingDay, dayTitle: String, done: @escaping ([PlanChange.StaffAssignment]?) -> Void) {
        self.job = job
        self.day = day
        self.dayTitle = dayTitle
        self.done = done
        _selected = State(initialValue: Set(job.people.map(\.id)))
    }

    /// Gewählte in der Reihenfolge der Liste (Eingeteilte behalten ihren Platz).
    private var chosen: [UUID] { DailyStaffing.people(day).map(\.id).filter(selected.contains) }
    private var elsewhere: [StaffingConflict] { DailyStaffing.elsewhere(chosen, besides: job.assignmentId, in: day) }
    private var isUnchanged: Bool { selected == Set(job.people.map(\.id)) }

    var body: some View {
        NavigationStack {
            let query = search.trimmingCharacters(in: .whitespaces)
            let others = DailyStaffing.candidates(for: job.assignmentId, in: day, search: search)
            let current = job.people.filter { query.isEmpty || $0.name.localizedStandardContains(query) }
            List {
                Section {
                    PlanDayHead(day: [dayTitle, job.startText].compactMap { $0 }.joined(separator: ", "), title: job.title, detail: job.activity)
                }
                Section {
                    PageSearchField(text: $search, prompt: "Person suchen").freeCardRow()
                }
                section("In diesem Einsatz", current)
                section("Ohne Einsatz", others.filter { kind($0) == .free })
                section("Bereits eingeteilt", others.filter { kind($0) == .assigned })
                section("Abwesend", others.filter { kind($0) == .absent })
                if current.isEmpty, others.isEmpty {
                    Section {
                        Text(query.isEmpty ? "Keine Mitarbeiter für diesen Tag bekannt." : "Keine Person mit „\(query)“ gefunden.")
                            .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    }
                }
            }
            .listSectionSpacing(.compact)
            .pageTitle("Personen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { done(nil) } } }
            .safeAreaInset(edge: .bottom, spacing: 0) { confirmBar }
        }
        .fullEditSheet()
        .interactiveDismissDisabled(!isUnchanged)
    }

    private func kind(_ person: StaffingDay.Person) -> DailyStaffing.Status.Kind { DailyStaffing.status(of: person.id, in: day).kind }

    @ViewBuilder
    private func section(_ title: String, _ people: [StaffingDay.Person]) -> some View {
        if !people.isEmpty {
            Section(title) {
                ForEach(people) { person in row(person) }
            }
        }
    }

    private func row(_ person: StaffingDay.Person) -> some View {
        let isOn = selected.contains(person.id)
        let status = DailyStaffing.status(of: person.id, in: day)
        let here = job.contains(person.id)
        let others = (status.jobs.filter { $0.id != job.id }.map { [$0.startText, $0.title].compactMap { $0 }.joined(separator: " ") } + status.areas)
            .joined(separator: ", ")
        // Wo die Person an dem Tag sonst noch steht.
        let detail = status.absence != nil ? status.text : others.isEmpty ? (here ? nil : "Kein Einsatz an diesem Tag") : (here ? "Auch bei \(others)" : others)
        return Button {
            if isOn { selected.remove(person.id) } else { selected.insert(person.id) }
        } label: {
            HStack(spacing: Space.m) {
                CheckSquare(isOn: isOn)
                VStack(alignment: .leading, spacing: 2) {
                    Text(person.name).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                    if let detail {
                        Text(detail).font(Typo.subhead).foregroundStyle(status.absence != nil ? Theme.warning : Theme.textSecondary)
                    }
                }
                Spacer(minLength: 0)
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isOn ? .isSelected : [])
        .accessibilityIdentifier("planPick-\(person.name)")
    }

    private var confirmBar: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            let moved = elsewhere
            if !moved.isEmpty {
                Toggle(isOn: $movesOthers) {
                    Text(Set(moved.compactMap(\.userId)).count == 1 ? "Aus dem bisherigen Einsatz herausnehmen" : "Aus den bisherigen Einsätzen herausnehmen")
                        .font(Typo.subhead)
                }
                .accessibilityIdentifier("planMoveOthers")
            }
            Button {
                done(DailyStaffing.setting(chosen, on: job.assignmentId, in: day, movingOthers: movesOthers))
            } label: {
                Text(confirmTitle).lineLimit(1).frame(maxWidth: .infinity)
            }
            .estrichButton(.primary, size: .regular, fullWidth: true)
            .disabled(isUnchanged)
            .accessibilityIdentifier("planPeopleConfirm")
        }
        .saveBar()
    }

    private var confirmTitle: String {
        switch selected.count {
        case 0: job.people.isEmpty ? "Personen auswählen" : "Alle herausnehmen"
        case 1: "1 Person einteilen"
        default: "\(selected.count) Personen einteilen"
        }
    }
}

/// Kopf der Einteilung: Tag, darunter worum es geht.
private struct PlanDayHead: View {
    let day: String
    let title: String
    var detail: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 3) {
            Text(day).font(Typo.subheadStrong.monospacedDigit()).foregroundStyle(Theme.accent)
            Text(title).font(Typo.headline).foregroundStyle(Theme.textPrimary)
            if let detail, !detail.isEmpty { Text(detail).font(Typo.subhead).foregroundStyle(Theme.textSecondary) }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
    }
}

private extension View {
    /// Leiste am unteren Rand mit der Hauptaktion des Blatts.
    func saveBar() -> some View {
        padding(.horizontal, Space.l)
            .padding(.vertical, Space.m)
            .background(Theme.surface.ignoresSafeArea(edges: .bottom))
            .overlay(alignment: .top) { Theme.separator.frame(height: 1) }
    }
}

/// Eine Person für den Tag einteilen: Baustellen ankreuzen, „Übernehmen“. Ein Häkchen weg nimmt die Person dort heraus.
struct PlanPersonSheet: View {
    enum Action {
        /// Alle Einsätze, in denen die Person an dem Tag stehen soll.
        case jobs(Set<UUID>)
        case removeInternal(InternalSlot)
        /// Baustelle, die an dem Tag noch nicht geplant ist.
        case otherSite
    }

    let person: StaffingDay.Person
    let day: StaffingDay
    let dayTitle: String
    let done: (Action?) -> Void

    private let before: Set<UUID>
    @State private var chosen: Set<UUID>

    init(person: StaffingDay.Person, day: StaffingDay, dayTitle: String, done: @escaping (Action?) -> Void) {
        self.person = person
        self.day = day
        self.dayTitle = dayTitle
        self.done = done
        before = Set(day.jobs.filter { $0.contains(person.id) }.map(\.assignmentId))
        _chosen = State(initialValue: before)
    }

    private var slots: [InternalSlot] { day.internalSlots.filter { $0.contains(person.id) } }
    private var absence: StaffingDay.Absent? { day.absent.first { $0.id == person.id } }

    private var stand: String {
        if let absence { return absence.absenceNote.flatMap { $0.isEmpty ? nil : $0 } ?? "Abwesend" }
        let count = before.count
        if count == 0 { return slots.first?.label ?? "Kein Einsatz an diesem Tag" }
        return count == 1 ? "1 Einsatz an diesem Tag" : "\(count) Einsätze an diesem Tag"
    }

    var body: some View {
        NavigationStack {
            List {
                Section { PlanDayHead(day: dayTitle, title: stand) }
                if absence != nil {
                    Section {
                        Label("Die Person ist an diesem Tag abwesend.", systemImage: "exclamationmark.triangle")
                            .labelStyle(TightLabelStyle())
                            .font(Typo.subhead)
                            .foregroundStyle(Theme.warning)
                            .rowFill(Theme.hint, border: Theme.hintBorder)
                    }
                }
                if !slots.isEmpty {
                    Section("Betrieb und Büro") {
                        ForEach(slots) { slot in slotRow(slot) }
                    }
                }
                let jobs = DailyStaffing.schedule(day)
                if !jobs.isEmpty {
                    Section {
                        ForEach(jobs) { job in row(job) }
                    } header: {
                        Text("Auf welche Baustelle?")
                    } footer: {
                        if chosen.count > 1 { Text("An diesem Tag auf \(chosen.count) Baustellen eingeteilt.") }
                    }
                }
                Section {
                    Button { done(.otherSite) } label: {
                        Label("Neuen Einsatz anlegen", systemImage: "plus").frame(maxWidth: .infinity)
                    }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("planOtherSite")
                    .freeCardRow()
                }
            }
            .listSectionSpacing(.compact)
            .pageTitle(PersonName.short(person.name))
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { done(nil) } }
            }
            .safeAreaInset(edge: .bottom, spacing: 0) {
                Button { done(.jobs(chosen)) } label: { Text("Übernehmen").frame(maxWidth: .infinity) }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .disabled(chosen == before)
                    .accessibilityIdentifier("planPersonConfirm")
                    .saveBar()
            }
        }
        .fullEditSheet()
        .interactiveDismissDisabled(chosen != before)
    }

    private func row(_ job: StaffingDay.Job) -> some View {
        let isOn = chosen.contains(job.assignmentId)
        let count = job.people.count
        let staff = count == 0 ? "noch niemand" : count == 1 ? "1 Person" : "\(count) Personen"
        return Button {
            if isOn { chosen.remove(job.assignmentId) } else { chosen.insert(job.assignmentId) }
        } label: {
            HStack(spacing: Space.m) {
                Text(job.startText ?? "ganztags")
                    .font(Typo.bodyStrong.monospacedDigit())
                    .foregroundStyle(Theme.accent)
                    .fixedSize()
                VStack(alignment: .leading, spacing: 2) {
                    Text(job.title).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                    Text("\(job.activity), \(staff)").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                .multilineTextAlignment(.leading)
                .frame(maxWidth: .infinity, alignment: .leading)
                CheckSquare(isOn: isOn)
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isOn ? .isSelected : [])
        .accessibilityIdentifier("planTarget-\(job.title)")
    }

    private func slotRow(_ slot: InternalSlot) -> some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text(slot.label).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                Text(slot.timeText).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            }
            Spacer(minLength: 0)
            Button("Herausnehmen", role: .destructive) { done(.removeInternal(slot)) }
                .font(Typo.subheadStrong)
                .buttonStyle(.borderless)
                .fixedSize()
                .frame(minHeight: Size.minTap)
                .accessibilityIdentifier("planRemove-\(slot.label)")
        }
        .frame(minHeight: Size.minTap)
    }
}
