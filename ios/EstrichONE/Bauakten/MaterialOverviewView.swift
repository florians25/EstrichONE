import EstrichCore
import SwiftUI

/// Materialbedarf: erfasste Positionen aller Baustellen wie am Desktop (Modul „Bestellungen“, Recht „Material sehen“), je
/// Baustelle ein Abschnitt, nächster Termin zuerst. Das Büro hakt Positionen direkt als „Bestellt“ an und trägt bei Bedarf den
/// Händler ein oder stellt „Aus Lager“ bereit; Antippen öffnet das Material der Baustelle.
struct MaterialOverviewView: View {
    @Environment(AppModel.self) private var model
    @State private var filter = MaterialOverviewFilter.open
    @State private var search = ""
    @State private var items: [MaterialOverviewLine] = []
    @State private var loaded = false
    @State private var error: String?
    @State private var manages = false
    @State private var requests = false
    @State private var busy = false
    @State private var merchants: [String] = []
    /// Gerade eingetippte Händler, noch nicht gespeichert.
    @State private var typedMerchants: [UUID: String] = [:]
    /// Eben geänderte Positionen: bleiben bis zum nächsten Laden stehen, mit Vorschlägen für den Händler.
    @State private var touched: Set<UUID> = []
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
                        EmptyStateView(symbol: "shippingbox", title: filter == .open ? "Nichts offen" : "Kein Material",
                                       message: "In dieser Auswahl steht kein Material.")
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
        .listSearch(text: $search, prompt: "Material, Baustelle, Person oder Händler")
        .pageTitle("Materialbedarf")
        .appBarAdd("Material erfassen", isActive: requests) { QuickActionCenter.shared.ask(.material) }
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
        let detail = item.detail(merchant: !manages || line.locked)
        return HStack(alignment: .top, spacing: Space.m) {
            // Mit dem Kästchen „Bestellt“ in der Zeile wäre das Symbol doppelt.
            if !(manages && [.requested, .ordered].contains(line.status) && !line.locked) {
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
                            if !detail.isEmpty { Text(detail).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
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
                    MaterialDecisionControls(name: line.description, status: line.status,
                                             merchant: Binding(get: { typedMerchants[item.id] ?? item.line.orderedFrom ?? "" }, set: { typedMerchants[item.id] = $0 }),
                                             merchants: merchants, suggests: touched.contains(item.id)) { status in
                        Task { await decide(item, status) }
                    } commit: {
                        Task { await saveMerchants() }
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
        let access = MaterialAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions)
        manages = access.canManage
        requests = access.offersRequest
        guard let client = model.active?.client else {
            error = "Der Materialbedarf ist nur mit Verbindung zum Server verfügbar."
            loaded = true
            return
        }
        do throws(APIError) {
            items = try await client.materialOverview(filter)
            touched = []
            error = nil
        } catch {
            items = []
            self.error = error == .offline ? "Der Materialbedarf ist nur mit Verbindung zum Server verfügbar." : (error.serverMessage ?? error.message)
        }
        loaded = true
        if manages, merchants.isEmpty { merchants = (try? await client.materialMerchants()) ?? [] }
    }

    /// Getippte Händler speichern; ohne Haken „Bestellt“ entfallen sie.
    private func saveMerchants() async {
        guard let client = model.active?.client else { return }
        for (id, typed) in typedMerchants {
            let name = typed.trimmingCharacters(in: .whitespacesAndNewlines)
            if let item = items.first(where: { $0.id == id }), item.line.status == .ordered, name != item.line.orderedFrom ?? "" {
                do throws(APIError) {
                    try await client.decideMaterial(id, .ordered, orderedFrom: name)
                    show(item, .ordered, name.isEmpty ? nil : name)
                    merchants = MaterialMerchants.remember(name, in: merchants)
                } catch {
                    toast = .error(error == .offline ? "Der Händler lässt sich nur mit Verbindung zum Server speichern." : (error.serverMessage ?? error.message))
                    return
                }
            }
            if typedMerchants[id] == typed { typedMerchants[id] = nil }
        }
    }

    /// Eigene Änderung in der Zeile zeigen, ohne die Liste neu zu laden: Die Position bleibt stehen.
    private func show(_ item: MaterialOverviewLine, _ status: MaterialRequestStatus, _ merchant: String?) {
        guard let index = items.firstIndex(where: { $0.id == item.id }) else { return }
        items[index].line = items[index].line.deciding(status, orderedFrom: merchant)
        touched.insert(item.id)
    }

    private func decide(_ item: MaterialOverviewLine, _ status: MaterialRequestStatus) async {
        guard let client = model.active?.client else { return }
        busy = true
        defer { busy = false }
        do throws(APIError) {
            try await client.decideMaterial(item.id, status)
            let name = item.line.description
            toast = BannerMessage(kind: .success, text: status == .requested ? "\(name): wieder offen" : "\(name): \(status.siteTitle)")
            withAnimation(.snappy) { show(item, status, item.line.orderedFrom) }
        } catch {
            toast = .error(error == .offline ? "Der Status lässt sich nur mit Verbindung zum Server ändern." : (error.serverMessage ?? error.message))
        }
    }

    private func open(_ item: MaterialOverviewLine) async {
        await saveMerchants()
        if let bauakte = try? await model.active?.service?.bauakte(item.bauakteId) {
            opened = bauakte
        } else {
            toast = .warning("Die Bauakte ist auf diesem Gerät nicht verfügbar.")
        }
    }
}
