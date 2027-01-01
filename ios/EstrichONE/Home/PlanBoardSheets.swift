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
                section("Eingeteilt", current)
                section("Frei", others.filter { kind($0) == .free })
                section("Bei anderem Einsatz", others.filter { kind($0) == .assigned })
                section("Abwesend", others.filter { kind($0) == .absent })
                if current.isEmpty, others.isEmpty {
                    if query.isEmpty {
                        Text("Keine Mitarbeiter für diesen Tag bekannt.").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    } else {
                        ContentUnavailableView.search(text: search)
                    }
                }
            }
            .listStyle(.insetGrouped)
            .listSectionSpacing(.compact)
            .searchable(text: $search, placement: .navigationBarDrawer(displayMode: .always), prompt: "Name suchen")
            .pageTitle(job.title)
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
        let others = (status.jobs.filter { $0.id != job.id }.map(\.title) + status.areas).joined(separator: ", ")
        // Wo die Person sonst noch steht; „Frei“ sagt schon die Überschrift.
        let detail = status.absence != nil ? status.text : (others.isEmpty ? nil : (here ? "Auch bei \(others)" : others))
        return Button {
            if isOn { selected.remove(person.id) } else { selected.insert(person.id) }
        } label: {
            HStack(spacing: Space.m) {
                Image(systemName: isOn ? "checkmark.circle.fill" : "circle")
                    .font(.title2)
                    .foregroundStyle(isOn ? Theme.accent : Theme.textTertiary)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(person.name).font(Typo.body).foregroundStyle(Theme.textPrimary)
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
            Text("Gilt für \(dayTitle).")
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
                .frame(maxWidth: .infinity)
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.s)
        .background(Theme.surface.ignoresSafeArea(edges: .bottom))
    }

    private var confirmTitle: String {
        switch selected.count {
        case 0: job.people.isEmpty ? "Personen auswählen" : "Alle herausnehmen"
        case 1: "1 Person übernehmen"
        default: "\(selected.count) Personen übernehmen"
        }
    }
}

/// Eine Person für den Tag einteilen: Einsatz antippen setzt sie dorthin um, auf Wunsch zusätzlich; hier auch herausnehmen.
struct PlanPersonSheet: View {
    enum Action {
        case assign(StaffingDay.Job, additional: Bool)
        case remove(StaffingDay.Job)
        case removeInternal(InternalSlot)
        /// Baustelle, die an dem Tag noch nicht geplant ist.
        case otherSite
    }

    let person: StaffingDay.Person
    let day: StaffingDay
    let dayTitle: String
    let done: (Action?) -> Void

    @State private var additional = false

    var body: some View {
        let jobs = DailyStaffing.groups(day).flatMap(\.jobs)
        let current = jobs.filter { $0.contains(person.id) }
        let slots = day.internalSlots.filter { $0.contains(person.id) }
        let targets = jobs.filter { !$0.contains(person.id) }
        NavigationStack {
            List {
                if let absent = day.absent.first(where: { $0.id == person.id }) {
                    Section {
                        Label(absent.absenceNote?.isEmpty == false ? "An diesem Tag: \(absent.absenceNote ?? "")" : "An diesem Tag abwesend",
                              systemImage: "exclamationmark.triangle.fill")
                            .foregroundStyle(Theme.warning)
                    }
                }
                if !current.isEmpty || !slots.isEmpty {
                    Section("Eingeteilt") {
                        ForEach(current) { job in
                            currentRow(title: job.title, detail: detail(job)) { done(.remove(job)) }
                        }
                        ForEach(slots) { slot in
                            currentRow(title: slot.label, detail: slot.timeText) { done(.removeInternal(slot)) }
                        }
                    }
                }
                Section {
                    ForEach(targets) { job in
                        Button { done(.assign(job, additional: additional && !current.isEmpty)) } label: {
                            HStack(spacing: Space.m) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(job.title).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                                    Text(detail(job)).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                                    Text(job.isUnstaffed ? "Noch niemand eingeteilt" : PersonName.list(job.people.map(\.name)))
                                        .font(Typo.subhead)
                                        .foregroundStyle(job.isUnstaffed ? Theme.warning : Theme.textSecondary)
                                }
                                .multilineTextAlignment(.leading)
                                Spacer(minLength: 0)
                                Image(systemName: current.isEmpty || additional ? "plus.circle.fill" : "arrow.right.circle.fill")
                                    .font(.title2)
                                    .foregroundStyle(Theme.accent)
                                    .accessibilityHidden(true)
                            }
                            .frame(minHeight: Size.row)
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("planTarget-\(job.title)")
                    }
                    Button { done(.otherSite) } label: {
                        Label("Andere Baustelle oder Bereich", systemImage: "building.2")
                            .frame(minHeight: Size.minTap)
                    }
                    .accessibilityIdentifier("planOtherSite")
                } header: {
                    Text(current.isEmpty ? "Wohin?" : (additional ? "Zusätzlich einteilen bei" : "Umsetzen nach"))
                }
                if !current.isEmpty, !targets.isEmpty {
                    Section {
                        Toggle("Bisherigen Einsatz behalten", isOn: $additional.animation())
                            .accessibilityIdentifier("planAdditional")
                    } footer: {
                        Text("Einschalten, wenn die Person an diesem Tag auf mehreren Baustellen arbeitet.")
                    }
                }
            }
            .listStyle(.insetGrouped)
            .listSectionSpacing(.compact)
            .pageTitle(person.name)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { done(nil) } }
            }
            .safeAreaInset(edge: .bottom, spacing: 0) {
                Text("Gilt für \(dayTitle).")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, Space.s)
                    .background(Theme.surface.ignoresSafeArea(edges: .bottom))
            }
        }
    }

    private func detail(_ job: StaffingDay.Job) -> String { [job.timeText, job.crewName].compactMap { $0 }.joined(separator: ", ") }

    private func currentRow(title: String, detail: String, remove: @escaping () -> Void) -> some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                Text(detail).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            }
            Spacer(minLength: 0)
            Button("Herausnehmen", role: .destructive, action: remove)
                .font(Typo.subheadStrong)
                .buttonStyle(.borderless)
                .fixedSize()
                .frame(minHeight: Size.minTap)
                .accessibilityIdentifier("planRemove-\(title)")
        }
        .frame(minHeight: Size.minTap)
    }
}
