import EstrichCore
import SwiftUI

/// Mehr › Stundenzettel: Monatsübersicht aller Mitarbeiter mit Status (wie im Web), nach Status gruppiert. Nur mit eingeschaltetem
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

    private var access: TimesheetAccess {
        TimesheetAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions)
    }

    var body: some View {
        List {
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
                .listRowBackground(Color.clear)
            }
        }
        .listStyle(.insetGrouped)
        .navigationTitle("Stundenzettel")
        .searchable(text: $search, prompt: "Mitarbeiter suchen")
        .toolbar {
            ToolbarItem(placement: .primaryAction) { monthMenu }
        }
        .safeAreaInset(edge: .top, spacing: 0) {
            // Monat gut sichtbar unter dem Titel; Blättern mit den Pfeilen wie im Kalender.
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
            .padding(.horizontal, 20)
            .padding(.vertical, 8)
            .background(.bar)
        }
        .refreshable { await load() }
        .task(id: month) { await load() }
        .navigationDestination(item: $opened) { id in
            TimesheetDetailView(id: id)
        }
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
            .foregroundStyle(.primary)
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
        HStack(alignment: .firstTextBaseline, spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text(item.employeeName)
                    .font(.body)
                Text(detail)
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
            }
            Spacer(minLength: 8)
            if let status = item.status, item.timesheetId != nil {
                Image(systemName: status.symbol)
                    .foregroundStyle(status.tint)
                    .accessibilityLabel(item.statusText)
            }
        }
        .padding(.vertical, 2)
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }

    private var detail: String {
        guard item.timesheetId != nil else {
            return [item.personnelNumber.map { "Pers.-Nr. \($0)" }, "Noch kein Stundenzettel"].compactMap { $0 }.joined(separator: ", ")
        }
        var parts = [item.personnelNumber.map { "Pers.-Nr. \($0)" }, TimesheetMath.hours(item.hours)].compactMap { $0 }
        if item.piece != 0 { parts.append("Akkord \(TimesheetMath.money(item.piece))") }
        if item.status == .piecework, let name = item.pieceworkUserName { parts.append("bei \(name)") }
        return parts.joined(separator: ", ")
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
                .buttonStyle(.bordered)
        }
        .listRowBackground(Color.clear)
        .accessibilityIdentifier("timesheetOffline")
    }
}

extension TimesheetStatus {
    /// Systemfarbe des Status (wie die Farben im Web: Bearbeitung blau, Akkordpflege orange, gepflegt lila, abgeschlossen grün).
    var tint: Color {
        switch self {
        case .draft: .blue
        case .piecework: .orange
        case .pieceworkDone: .purple
        case .closed: .green
        }
    }
}
