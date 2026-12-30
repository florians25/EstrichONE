import EstrichCore
import SwiftUI

/// Mehr › Materialanforderungen: angeforderte Positionen aller Baustellen wie am Desktop (Modul „Bestellungen“, Recht „Material sehen“), je
/// Baustelle ein Abschnitt, nächster Termin zuerst. Das Büro erledigt Positionen direkt mit „Bestellt“ oder „Aus Lager“; Antippen öffnet das
/// Material der Baustelle.
struct MaterialOverviewView: View {
    @Environment(AppModel.self) private var model
    @State private var filter = MaterialOverviewFilter.open
    @State private var search = ""
    @State private var items: [MaterialOverviewLine] = []
    @State private var loaded = false
    @State private var error: String?
    @State private var manages = false
    @State private var busy = false
    @State private var opened: Bauakte?
    @State private var toast: BannerMessage?

    private var groups: [MaterialOverviewGroup] { MaterialOverview.groups(items, search: search) }

    var body: some View {
        List {
            Section {
                Picker("Anzeige", selection: $filter) {
                    ForEach(MaterialOverviewFilter.allCases) { Text($0.title).tag($0) }
                }
                .pickerStyle(.segmented)
                .accessibilityIdentifier("materialOverviewFilter")
            }
            .listRowInsets(EdgeInsets())
            .listRowBackground(Color.clear)
            if loaded, groups.isEmpty {
                Section {
                    if let error {
                        EmptyStateView(symbol: "wifi.slash", title: "Nicht verfügbar", message: error)
                    } else if search.isEmpty {
                        EmptyStateView(symbol: "shippingbox", title: filter == .open ? "Nichts offen" : "Keine Materialanforderungen",
                                       message: "In dieser Auswahl steht kein angefordertes Material.")
                    } else {
                        EmptyStateView(symbol: "magnifyingglass", title: "Nichts gefunden", message: "Bitte einen anderen Suchbegriff eingeben.")
                    }
                }
            }
            ForEach(groups) { group in
                Section {
                    ForEach(group.lines) { row($0) }
                } header: {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(group.title).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                        if let address = group.address { Text(address).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
                    }
                    .textCase(nil)
                    .accessibilityElement(children: .combine)
                }
            }
        }
        .listStyle(.insetGrouped)
        .overlay { if !loaded { ListSkeleton() } }
        .searchable(text: $search, prompt: "Material, Baustelle oder Person")
        .pageTitle("Materialanforderungen")
        .navigationBarTitleDisplayMode(.inline)
        .fullScreenCover(item: $opened) { bauakte in
            MaterialRequestScreen(bauakte: bauakte, focusEntry: false) { opened = nil }
        }
        .toast($toast)
        .task(id: "\(filter.rawValue)|\(opened == nil)") { if opened == nil { await load() } }
        .refreshable { await load() }
    }

    private func row(_ item: MaterialOverviewLine) -> some View {
        let line = item.shoppingLine
        let today = CalendarDay.string(.now)
        return HStack(alignment: .top, spacing: Space.m) {
            // Offen mit „Bestellt“ und „Aus Lager“ in der Zeile: Das Symbol wäre doppelt.
            if !(manages && line.status == .requested && !line.locked) {
                ShoppingStatusIcon(line: line, font: .title3)
                    .frame(width: 26)
                    .padding(.top, 2)
            }
            VStack(alignment: .leading, spacing: Space.xs) {
                Button { Task { await open(item) } } label: {
                    HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(line.description).font(Typo.body).foregroundStyle(Theme.textPrimary)
                            if let needed = item.neededText(today: today) {
                                Text(needed).font(Typo.meta).foregroundStyle(item.isOverdue(today: today) ? Theme.danger : Theme.textSecondary)
                            }
                            if !item.detail.isEmpty { Text(item.detail).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
                        }
                        .multilineTextAlignment(.leading)
                        .fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        Text(line.quantityText)
                            .font(Typo.subheadStrong.monospacedDigit())
                            .foregroundStyle(Theme.textPrimary)
                            .fixedSize()
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityValue(line.statusText)
                .accessibilityHint("Material der Baustelle öffnen")
                .accessibilityIdentifier("materialOverviewRow")
                if manages, !line.locked {
                    MaterialDecisionButtons(name: line.description, status: line.status) { status in
                        Task { await decide(item, status) }
                    }
                    .disabled(busy)
                }
            }
        }
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .contain)
    }

    private func load() async {
        let permissions = await MaterialPermissions.load(model)
        manages = MaterialAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions).canManage
        guard let client = model.active?.client else {
            error = "Materialanforderungen sind nur mit Verbindung zum Server verfügbar."
            loaded = true
            return
        }
        do throws(APIError) {
            items = try await client.materialOverview(filter)
            error = nil
        } catch {
            items = []
            self.error = error == .offline ? "Materialanforderungen sind nur mit Verbindung zum Server verfügbar." : (error.serverMessage ?? error.message)
        }
        loaded = true
    }

    private func decide(_ item: MaterialOverviewLine, _ status: MaterialRequestStatus) async {
        guard let client = model.active?.client else { return }
        busy = true
        defer { busy = false }
        do throws(APIError) {
            try await client.decideMaterial(item.id, status)
            let name = item.line.description
            toast = BannerMessage(kind: .success, text: status == .requested ? "\(name): wieder offen" : "\(name): \(status.siteTitle)")
            await load()
        } catch {
            toast = .error(error == .offline ? "Der Stand lässt sich nur mit Verbindung zum Server ändern." : (error.serverMessage ?? error.message))
        }
    }

    private func open(_ item: MaterialOverviewLine) async {
        if let bauakte = try? await model.active?.service?.bauakte(item.bauakteId) {
            opened = bauakte
        } else {
            toast = .warning("Die Bauakte ist auf diesem Gerät nicht verfügbar.")
        }
    }
}
