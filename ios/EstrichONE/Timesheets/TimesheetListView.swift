import EstrichCore
import SwiftUI

/// Bereich „Stundenzettel“: Wer nur den Akkord pflegt, sieht gleich die Akkordpflege, das Büro die Monatsübersicht.
struct TimesheetAreaView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var isPieceworkOnly: Bool?

    var body: some View {
        Group {
            switch isPieceworkOnly {
            case true?: PieceworkView()
            case false?: TimesheetListView()
            case nil: ProgressView("Wird geladen").frame(maxWidth: .infinity, maxHeight: .infinity).pageTitle("Stundenzettel")
            }
        }
        .task {
            guard isPieceworkOnly == nil else { return }
            var permissions: Set<String> = []
            if let store = model.active?.sync?.store { permissions = await MyPermissions(store: store).load(using: model.active?.client) }
            let access = TimesheetAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions)
            isPieceworkOnly = access.isPieceworkOnly || shotScene?.hasPrefix("akkord") == true
        }
    }
}

/// Stundenzettel: Monatsübersicht aller Mitarbeiter mit Status (wie im Web), nach Status gruppiert. Nur mit eingeschaltetem
/// Modul „Stundenzettel“ und einem Recht (Bearbeiten, Freigeben oder Akkord pflegen); nur online.
struct TimesheetListView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var month = TimesheetMonth.standard(today: .now)
    @State private var items: [TimesheetListItem]?
    @State private var failure: APIError?
    @State private var search = ""
    @State private var opened: UUID?
    @State private var permissions: Set<String> = []
    @State private var creating: UUID?
    @State private var toast: BannerMessage?
    @State private var showsPiecework = false

    private var access: TimesheetAccess {
        TimesheetAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions)
    }

    var body: some View {
        List {
            // Monat gut sichtbar über der Liste; Blättern mit den Pfeilen wie im Kalender.
            Section {
                HStack {
                    Button { month = month.previous } label: { Image(systemName: "chevron.left") }
                        .accessibilityLabel("Vormonat")
                    Spacer()
                    Text(month.title)
                        .font(.headline)
                        .accessibilityIdentifier("timesheetMonth")
                    Spacer()
                    Button { month = month.next } label: { Image(systemName: "chevron.right") }
                        .accessibilityLabel("Folgemonat")
                }
                .buttonStyle(.borderless)
            }
            if permissions.contains("timesheets.piecework") {
                Section {
                    Button { showsPiecework = true } label: {
                        WizardRow(symbol: "eurosign", tone: .amber, title: "Akkordpflege", detail: "Flächen und Beträge eintragen") { Chevron() }
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("openPiecework")
                }
            }
            if let items {
                let shown = TimesheetEditing.filter(items, search: search)
                if items.isEmpty {
                    ContentUnavailableView("Keine Mitarbeiter", systemImage: "person.2",
                                           description: Text("Für \(month.title) gibt es keine beschäftigten Mitarbeiter."))
                } else if shown.isEmpty {
                    ContentUnavailableView.search(text: search)
                } else {
                    ForEach(TimesheetEditing.sections(shown, pieceworkFirst: access.isPieceworkOnly)) { section in
                        Section {
                            ForEach(section.items) { item in row(item) }
                        } header: {
                            Text("\(section.title) (\(section.items.count))")
                        }
                    }
                }
            } else if let failure {
                TimesheetOfflineView(error: failure) { Task { await load() } }
            } else {
                HStack {
                    Spacer()
                    ProgressView("Wird geladen")
                    Spacer()
                }
                .freeRow()
            }
        }
        .listStyle(.insetGrouped)
        .listSearch(text: $search, prompt: "Mitarbeiter suchen")
        .pageTitle("Stundenzettel")
        .toolbar {
            ToolbarItem(placement: .primaryAction) { monthMenu }
        }
        .refreshable { await load() }
        .task(id: month) { await load() }
        .navigationDestination(item: $opened) { id in
            TimesheetDetailView(id: id)
        }
        .navigationDestination(isPresented: $showsPiecework) { PieceworkView() }
        .toast($toast)
        .accessibilityIdentifier("timesheetList")
    }

    private var monthMenu: some View {
        Menu {
            Picker("Monat", selection: $month) {
                ForEach(TimesheetMonth.recent(today: .now), id: \.self) { entry in
                    Text(entry.title).tag(entry)
                }
            }
        } label: {
            Label("Monat wählen", systemImage: "calendar")
        }
        .accessibilityIdentifier("timesheetMonthMenu")
    }

    @ViewBuilder
    private func row(_ item: TimesheetListItem) -> some View {
        if let id = item.timesheetId {
            Button { opened = id } label: {
                TimesheetListRow(item: item)
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("timesheet-\(item.employeeName)")
        } else {
            TimesheetListRow(item: item)
                .contextMenu {
                    if permissions.contains("timesheets.edit") {
                        Button("Stundenzettel anlegen", systemImage: "plus") { Task { await create(item) } }
                    }
                }
                .swipeActions(edge: .trailing) {
                    if permissions.contains("timesheets.edit") {
                        Button("Anlegen", systemImage: "plus") { Task { await create(item) } }
                            .tint(.accentColor)
                    }
                }
        }
    }

    private func load() async {
        if let store = model.active?.sync?.store {
            permissions = await MyPermissions(store: store).load(using: model.active?.client)
        }
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            let loaded = try await client.timesheets(month)
            items = loaded
            failure = nil
            // Screenshot-Modus: den ersten Stundenzettel mit gepflegtem Akkord bzw. den ersten überhaupt öffnen.
            if let scene = shotScene, scene.hasPrefix("stundenzettel-"), opened == nil {
                opened = (loaded.first { $0.status == .pieceworkDone } ?? loaded.first { $0.timesheetId != nil })?.timesheetId
            }
        } catch {
            items = nil
            failure = error
        }
    }

    private func create(_ item: TimesheetListItem) async {
        guard let client = model.active?.client, creating == nil else { return }
        creating = item.employeeId
        defer { creating = nil }
        do throws(APIError) {
            let sheet = try await client.createTimesheet(employeeId: item.employeeId, month: month)
            await load()
            opened = sheet.id
        } catch {
            toast = .error(error.message)
        }
    }
}

/// Zeile der Monatsübersicht: Name mit Personalnummer, Stunden und Akkord; rechts der Status in Farbe.
struct TimesheetListRow: View {
    let item: TimesheetListItem

    var body: some View {
        HStack(spacing: Space.m) {
            Avatar(name: item.employeeName, size: 40)
            VStack(alignment: .leading, spacing: 3) {
                Text(item.employeeName).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                Text(detail).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            if item.timesheetId != nil {
                VStack(alignment: .trailing, spacing: 3) {
                    Text(TimesheetMath.hours(item.hours)).font(Typo.subheadStrong.monospacedDigit()).foregroundStyle(Theme.textPrimary)
                    if let status = item.status {
                        Text(item.statusText).font(Typo.metaStrong).foregroundStyle(status.tint)
                    }
                }
                .fixedSize()
            }
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }

    private var detail: String {
        guard item.timesheetId != nil else {
            return [item.personnelNumber.map { "Pers.-Nr. \($0)" }, "Noch kein Stundenzettel"].compactMap { $0 }.joined(separator: ", ")
        }
        var parts = [item.personnelNumber.map { "Pers.-Nr. \($0)" }].compactMap { $0 }
        if item.piece != 0 { parts.append("Akkord \(TimesheetMath.money(item.piece))") }
        if item.status == .piecework, let name = item.pieceworkUserName { parts.append("bei \(name)") }
        return parts.isEmpty ? "Ohne Personalnummer" : parts.joined(separator: ", ")
    }
}

/// Ohne Verbindung: verständliche Meldung mit „Erneut versuchen“ (Stundenzettel sind nur online verfügbar).
struct TimesheetOfflineView: View {
    let error: APIError
    let retry: () -> Void

    var body: some View {
        ContentUnavailableView {
            Label(error == .offline ? "Keine Verbindung" : "Nicht verfügbar", systemImage: error == .offline ? "wifi.slash" : "exclamationmark.triangle")
        } description: {
            Text(error == .offline
                 ? "Stundenzettel lassen sich nur mit Verbindung zum Server ansehen und pflegen. Bitte prüfen Sie die Netzverbindung."
                 : error.message)
        } actions: {
            Button("Erneut versuchen", action: retry)
                .estrichButton(.secondary)
        }
        .freeRow()
        .accessibilityIdentifier("timesheetOffline")
    }
}

extension TimesheetStatus {
    /// Farbe des Status: Bearbeitung blau, Akkordpflege bernstein, gepflegt türkis, abgeschlossen grün.
    var tint: Color {
        switch self {
        case .draft: Theme.accent
        case .piecework: Theme.warning
        case .pieceworkDone: Tone.turquoise.ink
        case .closed: Theme.success
        }
    }
}
