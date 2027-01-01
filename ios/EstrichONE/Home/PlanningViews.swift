import EstrichCore
import SwiftUI

/// Meine Woche: Einsätze der nächsten 7 Tage aus der Planung (offline der zuletzt geladene Stand).
struct MyWeekView: View {
    @Environment(AppModel.self) private var model
    @State private var snapshot: MyPlanning.Snapshot?
    @State private var loaded = false

    var body: some View {
        List {
            if let snapshot, !snapshot.isCurrent {
                Section {
                    Label("Keine Verbindung, Stand \(snapshot.loadedAt.shortStamp)", systemImage: "icloud.slash")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            if loaded, snapshot == nil {
                // Noch nie geladen und keine Verbindung: ehrlich sagen statt sieben Tage „Nichts eingeplant“.
                ContentUnavailableView {
                    Label("Planung nicht verfügbar", systemImage: "icloud.slash")
                } description: {
                    Text("Ihre Einsätze werden geladen, sobald eine Verbindung besteht. Zum erneuten Laden nach unten ziehen.")
                }
                .freeRow()
            } else {
            ForEach(days, id: \.self) { day in
                let items = snapshot?.assignments(on: day) ?? []
                let slots = snapshot?.internalSlots(on: day) ?? []
                Section {
                    if !loaded {
                        SkeletonBar(height: 16).pulsing()
                    } else if items.isEmpty && slots.isEmpty {
                        Text("Nichts eingeplant")
                            .font(Typo.subhead)
                            .foregroundStyle(Theme.textTertiary)
                    }
                    ForEach(items) { assignment in
                        NavigationLink(value: HomeRoute.bauakte(assignment.bauakteId)) {
                            HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                                Text(assignment.startText ?? "ganztägig")
                                    .font(assignment.startText == nil ? Typo.subhead : Typo.bodyStrong.monospacedDigit())
                                    .fixedSize()
                                    .frame(minWidth: 52, alignment: .leading)
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(assignment.bauakteTitle).font(Typo.body)
                                    Text([assignment.activity, assignment.crewName].compactMap { $0 }.joined(separator: ", "))
                                        .font(Typo.subhead)
                                        .foregroundStyle(Theme.textSecondary)
                                    if let address = assignment.bauakteAddress {
                                        Text(address).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                                    }
                                }
                            }
                            .padding(.vertical, Space.xs)
                        }
                    }
                    ForEach(slots) { slot in
                        InternalSlotRow(slot: slot, me: model.active?.user.id)
                    }
                } header: {
                    Text(title(of: day))
                }
            }
            }
        }
        .listStyle(.insetGrouped)
        .pageTitle("Meine Woche")
        .task {
            if let store = model.active?.sync?.store {
                snapshot = await MyPlanning(store: store).cached()
                loaded = snapshot != nil
            }
            await refresh()
        }
        .refreshable { await refresh() }
    }

    private func refresh() async {
        if let store = model.active?.sync?.store {
            snapshot = await MyPlanning(store: store).load(using: model.active?.client) ?? snapshot
        }
        loaded = true
    }

    private var days: [String] {
        (0..<7).compactMap { Calendar.current.date(byAdding: .day, value: $0, to: .now) }.map { CalendarDay.string($0) }
    }

    private func title(of day: String) -> String {
        guard let date = CalendarDay.date(day) else { return day }
        let text = date.formatted(.dateTime.weekday(.wide).day().month(.wide))
        if Calendar.current.isDateInToday(date) { return "Heute, \(text)" }
        if Calendar.current.isDateInTomorrow(date) { return "Morgen, \(text)" }
        return text
    }
}

/// Meine Aufgaben: offen, mir zugewiesen oder von mir ohne Zuständigen angelegt, nach Fälligkeit; abhaken per Kästchen
/// oder Wischen, antippen öffnet die Bauakte.
struct MyTasksView: View {
    @Environment(AppModel.self) private var model
    @State private var items: [WorkItem] = []
    @State private var titles: [UUID: String] = [:]
    @State private var opened: UUID?
    @State private var loaded = false
    @State private var search = ""

    /// Suche über Nummer, Titel, Beschreibung und Bauakte (Nummer, Bauvorhaben).
    private var shown: [WorkItem] {
        let words = search.lowercased().split(separator: " ").map(String.init)
        guard !words.isEmpty else { return items }
        return items.filter { item in
            let text = [item.number, item.title, item.description, item.bauakteId.flatMap { titles[$0] }]
                .compactMap { $0 }.joined(separator: " ").lowercased()
            return words.allSatisfy { text.contains($0) }
        }
    }

    var body: some View {
        List {
            if loaded, items.isEmpty {
                ContentUnavailableView("Keine offenen Aufgaben", systemImage: "checkmark.circle", description: Text("Offene Aufgaben und Mängel erscheinen hier."))
                    .freeRow()
            } else if loaded, shown.isEmpty {
                ContentUnavailableView.search(text: search)
                    .freeRow()
            }
            ForEach(Self.groups(shown), id: \.title) { group in
                Section("\(group.title) (\(group.items.count))") { rows(group.items) }
            }
        }
        .listStyle(.insetGrouped)
        .listSearch(text: $search, prompt: "Nummer, Titel oder Bauakte")
        .pageTitle("Meine Aufgaben")
        .navigationDestination(item: $opened) { BauakteDetailView(bauakteId: $0, initialArea: .work) }
        .task(id: model.active?.sync?.revision) { await reload() }
        .refreshable { await model.active?.sync?.run() }
    }

    /// Nach Fälligkeit: überfällig, bis Sonntag, später, ohne Termin; Mängel jeweils zuerst.
    static func groups(_ items: [WorkItem], now: Date = .now) -> [(title: String, items: [WorkItem])] {
        let calendar = Calendar(identifier: .iso8601)
        let today = calendar.startOfDay(for: now)
        func group(_ item: WorkItem) -> Int {
            guard let due = item.dueDate.flatMap({ CalendarDay.date($0) }) else { return 3 }
            if due < today { return 0 }
            return calendar.isDate(due, equalTo: now, toGranularity: .weekOfYear) ? 1 : 2
        }
        return ["Überfällig", "Diese Woche", "Später", "Ohne Termin"].enumerated().compactMap { index, title -> (title: String, items: [WorkItem])? in
            let part = items.filter { group($0) == index }
            let sorted = part.filter { $0.kind == .defect } + part.filter { $0.kind != .defect }
            return sorted.isEmpty ? nil : (title: title, items: sorted)
        }
    }

    private func rows(_ list: [WorkItem]) -> some View {
        ForEach(list) { item in
            WorkItemRow(item: item, showsBauakte: item.bauakteId.flatMap { titles[$0] },
                        onOpen: item.bauakteId.map { id in { opened = id } }) {
                Task { await toggle(item) }
            }
            .swipeActions(edge: .leading, allowsFullSwipe: true) {
                Button { Task { await toggle(item) } } label: { Label("Erledigt", systemImage: "checkmark") }
                    .tint(Theme.success)
            }
        }
    }

    private func reload() async {
        guard let service = model.active?.service else { return }
        items = ((try? await service.myWorkItems()) ?? []).sorted { ($0.dueDate ?? "9999") < ($1.dueDate ?? "9999") }
        let all = (try? await service.bauakten()) ?? []
        titles = Dictionary(all.map { ($0.id, [$0.number, $0.title].compactMap { $0 }.joined(separator: ", ")) }, uniquingKeysWith: { a, _ in a })
        loaded = true
    }

    private func toggle(_ item: WorkItem) async {
        try? await model.active?.service?.setStatus(item.isDone ? .open : .done, of: item.id)
        model.active?.sync?.localChangeMade()
        await reload()
    }
}

/// Interner Bereich als Zeile (Heute, Meine Woche): Zeit bzw. ganztags, „VERW Verwaltung“, wer noch dabei ist.
/// Keine Bauakte, keine Route und kein Anrufen.
struct InternalSlotRow: View {
    let slot: InternalSlot
    var me: UUID?

    private var others: [String] { PersonName.short(slot.people.filter { $0.id != me }.map(\.name)) }

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Text(slot.startTime.map { String($0.prefix(5)) } ?? "ganztägig")
                .font(slot.startTime == nil ? Typo.subhead : Typo.bodyStrong.monospacedDigit())
                .fixedSize()
                .frame(minWidth: 52, alignment: .leading)
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: Space.s) {
                    Text(slot.areaCode)
                        .font(Typo.subheadStrong.monospaced())
                        .padding(.horizontal, 6).padding(.vertical, 1)
                        .overlay(RoundedRectangle(cornerRadius: 4).stroke(Color(hexString: slot.areaColor) ?? Theme.accent, lineWidth: 1.5))
                    Text(slot.areaName).font(Typo.body)
                }
                Text(["\(slot.kindText), \(slot.timeText)", slot.notes].compactMap { $0 }.joined(separator: ", "))
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
                if !others.isEmpty {
                    Text("mit \(others.joined(separator: ", "))").font(Typo.meta).foregroundStyle(Theme.textSecondary)
                }
            }
        }
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("internalSlot-\(slot.areaCode)")
    }
}
