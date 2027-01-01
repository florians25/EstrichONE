import EstrichCore
import PhotosUI
import SwiftUI

/// Rechte zum Materialbedarf (zuletzt bekannter Stand auf dem Gerät, sonst frisch vom Server).
@MainActor
enum MaterialPermissions {
    static func load(_ model: AppModel, refresh: Bool = false) async -> Set<String> {
        guard let store = model.active?.sync?.store else { return [] }
        var permissions = await MyPermissions(store: store).cached()
        if permissions.isEmpty || refresh { permissions = await MyPermissions(store: store).load(using: model.active?.client) }
        return permissions
    }
}

/// Vollbild-Ansicht „Material“ einer Bauakte (aus „Heute“, „Erfassen“ und der Bauakte) mit zwei Reitern.
/// „Anfordern“: Gruppe antippen (Sand, Zement, Dämmung, Sonstiges) und Menge und Sorte hinschreiben oder diktieren, auch mehrere Positionen
/// in einem Satz („10 Rollen Folie und 5 Sack Zement“);
/// darunter „Ihre Liste“ mit Menge und Einheit, einmal Lieferart und Termin für alle Positionen und unten der große Knopf „Anfordern“
/// (Outbox, auch ohne Verbindung). Nachrangig: „Letzte Anforderung übernehmen“ und „Aus Artikeln wählen“ mit der Suche im Stamm.
/// „Stand“: angeforderte Positionen nach Stand; das Büro hakt „Bestellt“ an, trägt bei Bedarf den Händler ein
/// oder stellt „Aus Lager“ bereit. Antippen öffnet die Bearbeitung,
/// wischen und langes Drücken bieten die übrigen Aktionen. Mit Leserecht allein nur der Stand.
struct MaterialRequestScreen: View {
    let bauakte: Bauakte
    var focusEntry = true
    let close: () -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    enum Tab: Hashable { case request, status }

    @State private var tab: Tab = .request
    @State private var permissions: Set<String> = []
    @State private var loaded = false
    @State private var lines: [ShoppingLine] = []
    @State private var catalog: OrderCatalog?
    @State private var recents: [ShoppingSuggestion] = []
    @State private var entryText = ""
    /// Von Hand gewählt; `nil`: aus dem Text bzw. der Gruppe.
    @State private var entryQuantity: Double?
    @State private var entryUnit: String?
    @State private var groups = MaterialGroup.defaults
    @State private var groupKey = MaterialGroup.other
    @State private var merchants: [String] = []
    /// Gerade eingetippte Händler, noch nicht gespeichert.
    @State private var typedMerchants: [UUID: String] = [:]
    /// Eben angehakte Positionen bleiben in ihrem Abschnitt stehen, bis der Reiter gewechselt wird.
    @State private var pinned: [UUID: ShoppingGroup] = [:]
    @State private var pickingArticles = false
    @State private var floor = ""
    @State private var floors: [String] = FloorChoice.standard
    @State private var editing: ShoppingLine?
    @State private var pdfURL: URL?
    @State private var loadingPDF = false
    @State private var requesting = false
    @State private var confirmClose = false
    @State private var added = 0
    @State private var sent = 0
    @State private var width: CGFloat = 0
    @State private var toast: BannerMessage?

    private var access: MaterialAccess {
        MaterialAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions, cancelled: bauakte.status == .cancelled)
    }

    private var service: ShoppingListService? {
        (model.active?.sync?.store).map { ShoppingListService(store: $0) }
    }

    private var subtitle: String {
        [bauakte.number, bauakte.title].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " ")
    }

    private var drafts: Int { ShoppingOverview.draftCount(lines) }

    /// iPad: Liste in lesbarer Breite mittig, wie Einstellungen.
    private var sideMargin: CGFloat { max(0, (width - 760) / 2) }

    var body: some View {
        NavigationStack {
            list
                .contentMargins(.horizontal, sideMargin > 0 ? sideMargin : nil, for: .scrollContent)
                .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
                .navigationTitle("Material")
                .navigationBarTitleDisplayMode(.inline)
                .toolbar { toolbar }
                .safeAreaInset(edge: .bottom) { sendBar }
                .task(id: model.active?.sync?.revision ?? 0) { await load() }
                .onChange(of: tab) {
                    pinned = [:]
                    Task { await saveMerchants() }
                }
                .largeSheet(item: $editing) { line in
                    ShoppingLineEditor(line: line, bauakteId: bauakte.id, floors: floors, canRemove: access.canRequest && line.canRemove(manages: access.canManage),
                                       canEdit: access.canRequest && line.canChange(manages: access.canManage),
                                       merchants: access.canManage && !line.locked ? merchants : nil,
                                       requestAgain: access.canRequest && !line.draft ? { () -> Void in Task { await requestAgain(line) } } : nil) { changed in
                        Task {
                            if !line.draft { pin(line) }
                            if await save(changed), let name = changed.orderedFrom { merchants = await service?.rememberMerchant(name) ?? merchants }
                        }
                    } remove: {
                        Task { await remove(line) }
                    }
                    .fullEditSheet()
                    .presentationDragIndicator(.visible)
                }
                .largeSheet(isPresented: $pickingArticles) {
                    MaterialArticlePicker(catalog: $catalog, recents: recents, lines: lines, floor: floor) { suggestion in
                        Task { await add(suggestion) }
                    }
                }
                .confirmationDialog("Noch nicht angefordert", isPresented: $confirmClose, titleVisibility: .visible) {
                    Button(drafts == 1 ? "1 Position anfordern" : "\(drafts) Positionen anfordern") {
                        Task { if await requestAll() { close() } }
                    }
                    Button("Später anfordern") {
                        Task {
                            await saveMerchants()
                            close()
                        }
                    }
                    Button("Abbrechen", role: .cancel) {}
                } message: {
                    Text("Offene Positionen bleiben auf diesem Gerät, bis Sie sie anfordern.")
                }
                .sensoryFeedback(.impact(weight: .light), trigger: added)
                .sensoryFeedback(.success, trigger: sent)
                .quickLookPreview($pdfURL)
                .toast($toast)
        }
        .accessibilityIdentifier("materialRequestScreen")
    }

    private var list: some View {
        List {
            if loaded, !access.canSee {
                Section {
                    Text("Für den Materialbedarf fehlt Ihnen die Berechtigung. Bitte wenden Sie sich an das Büro.")
                        .foregroundStyle(Theme.textSecondary)
                } header: {
                    Text(subtitle)
                }
            } else {
                Section {
                    if access.canRequest {
                        Picker("Ansicht", selection: $tab.animation(.snappy)) {
                            Text("Anfordern").tag(Tab.request)
                            Text(requestedCount > 0 ? "Stand (\(requestedCount))" : "Stand").tag(Tab.status)
                        }
                        .pickerStyle(.segmented)
                        .labelsHidden()
                        .listRowBackground(Color.clear)
                        .listRowInsets(EdgeInsets())
                        .accessibilityIdentifier("materialTab")
                    }
                } header: {
                    Text(subtitle).textCase(nil).lineLimit(2)
                }
                if !loaded, lines.isEmpty {
                    ProgressView("Material wird geladen")
                        .frame(maxWidth: .infinity, minHeight: 120)
                        .listRowBackground(Color.clear)
                } else if shownTab == .request {
                    entrySection
                    draftSection
                    optionsSection
                    moreSection
                } else {
                    statusSections
                }
            }
        }
        .listStyle(.insetGrouped)
        .listSectionSpacing(.compact)
        .scrollDismissesKeyboard(.interactively)
        .animation(.snappy, value: lines)
    }

    // MARK: Reiter „Anfordern“

    private var shownTab: Tab { access.canRequest ? tab : .status }

    private var draftLines: [ShoppingLine] { lines.filter(\.draft) }

    private var requestedCount: Int { lines.count - drafts }

    private var entrySection: some View {
        Section {
            VStack(alignment: .leading, spacing: Space.m) {
                if groups.count <= 4 {
                    groupPicker.pickerStyle(.segmented).labelsHidden()
                } else {
                    groupPicker.pickerStyle(.menu)
                }
                MaterialEntryField(text: $entryText, quantity: $entryQuantity, unit: $entryUnit, group: group, read: read) { Task { await addEntry() } }
            }
            .padding(.vertical, Space.xs)
            Picker(selection: $floor) {
                Text("Ohne Angabe").tag("")
                ForEach(floors, id: \.self) { Text($0).tag($0) }
            } label: {
                Label("Geschoss", systemImage: "square.3.layers.3d")
            }
            .pickerStyle(.menu)
            .accessibilityIdentifier("shoppingFloor")
        } header: {
            Text("Was wird gebraucht?")
        } footer: {
            Text("Das Geschoss gilt für neue Positionen.")
        }
    }

    private var group: MaterialGroup? { groups.first { $0.key == groupKey } }

    private var groupPicker: some View {
        Picker("Materialgruppe", selection: $groupKey) {
            ForEach(groups) { Text($0.label).tag($0.key) }
        }
        .accessibilityIdentifier("materialGroup")
    }

    private func read(_ text: String) -> MaterialEntry? {
        MaterialEntryParser.single(text, group: group, groups: groups, known: ShoppingSuggestions.known(catalog: catalog, recents: recents))
    }

    /// Position, wie sie auf die Liste kommt.
    private var pending: MaterialEntry? {
        read(entryText).map { MaterialEntry(quantity: entryQuantity ?? $0.quantity, unit: entryUnit ?? $0.unit, name: $0.name) }
    }

    /// Eingetippt, aber noch nicht auf der Liste: „Anfordern“ nimmt die Position mit.
    private var hasPending: Bool { !entryText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && pending != nil }

    /// Weitere Wege zur Liste, bewusst nachrangig: Artikel aus dem Stamm und die letzte Anforderung.
    private var moreSection: some View {
        let last = draftLines.isEmpty ? ShoppingOverview.lastRequest(lines) : []
        return Section {
            if !last.isEmpty {
                Button { Task { await repeatLast(last) } } label: {
                    Label {
                        VStack(alignment: .leading, spacing: 2) {
                            Text("Letzte Anforderung übernehmen")
                            Text(last.count == 1 ? "1 Position" : "\(last.count) Positionen")
                                .font(Typo.meta)
                                .foregroundStyle(Theme.textSecondary)
                        }
                    } icon: {
                        Image(systemName: "arrow.clockwise")
                    }
                    .frame(maxWidth: .infinity, minHeight: Size.minTap, alignment: .leading)
                }
                .accessibilityIdentifier("shoppingRepeatLast")
            }
            Button { pickingArticles = true } label: {
                Label("Aus Artikeln wählen", systemImage: "magnifyingglass")
                    .frame(maxWidth: .infinity, minHeight: Size.minTap, alignment: .leading)
            }
            .accessibilityIdentifier("materialArticles")
        }
    }

    /// Die Position aus Text, Menge und Einheit auf die Liste; die Felder sind danach leer für die nächste.
    private func addEntry() async {
        guard let entry = pending else { return }
        entryText = ""
        entryQuantity = nil
        entryUnit = nil
        let known = ShoppingSuggestions.known(catalog: catalog, recents: recents)
        await updateAll { $0.add([entry], floor: floor.isEmpty ? nil : floor, known: known) }
        await service?.rememberRecent(entry.suggestion(known: known))
        recents = await service?.recents() ?? recents
        added += 1
    }

    @ViewBuilder
    private var draftSection: some View {
        let drafts = draftLines
        if !drafts.isEmpty {
            Section("Ihre Liste (\(drafts.count))") {
                ForEach(drafts) { draftRow($0) }
            }
        }
    }

    /// Einmal für die ganze Liste statt je Position; Abweichungen in der Bearbeitung der Position.
    @ViewBuilder
    private var optionsSection: some View {
        let drafts = draftLines
        if !drafts.isEmpty {
            let days = Set(drafts.map { $0.neededBy ?? "" })
            let needed = days.count == 1 ? drafts[0].neededBy.flatMap { CalendarDay.date($0) } : nil
            Section {
                Picker("Lieferart", selection: Binding(get: { Set(drafts.map(\.delivery)).count == 1 ? drafts[0].delivery : nil },
                                                       set: { mode in if let mode { Task { await updateAll { $0.setDelivery(mode) } } } })) {
                    ForEach(MaterialDeliveryMode.allCases) { Text($0.shortTitle).tag(MaterialDeliveryMode?.some($0)) }
                }
                .pickerStyle(.segmented)
                .accessibilityIdentifier("shoppingAllDelivery")
                Toggle("Termin angeben", isOn: Binding(get: { days != [""] }, set: { on in
                    let tomorrow = Calendar.current.date(byAdding: .day, value: 1, to: .now) ?? .now
                    Task { await updateAll { $0.setNeededBy(on ? CalendarDay.string(tomorrow) : nil) } }
                }))
                .accessibilityIdentifier("shoppingAllNeeded")
                if days != [""] {
                    DatePicker("Benötigt bis", selection: Binding(get: { needed ?? .now }, set: { date in
                        Task { await updateAll { $0.setNeededBy(CalendarDay.string(date)) } }
                    }), in: Calendar.current.startOfDay(for: .now)..., displayedComponents: .date)
                }
            } header: {
                Text("Für alle Positionen")
            } footer: {
                if days.count > 1 { Text("Die Positionen haben unterschiedliche Termine. Ein neues Datum gilt für alle.") }
            }
        }
    }

    /// Großer Knopf unten, sobald etwas auf der Liste steht.
    @ViewBuilder
    private var sendBar: some View {
        let count = drafts + (hasPending ? 1 : 0)
        if access.canRequest, shownTab == .request, count > 0 {
            Button {
                Task { if await requestAll() { withAnimation(.snappy) { tab = .status } } }
            } label: {
                Text(count == 1 ? "Anfordern" : "\(count) Positionen anfordern")
                    .monospacedDigit()
                    .contentTransition(.numericText())
            }
            .estrichButton(.primary, size: .regular, fullWidth: true)
            .disabled(requesting)
            .accessibilityIdentifier("materialRequestSend")
            .frame(maxWidth: 760)
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity)
            .background(.bar)
        }
    }

    private func updateAll(_ change: (inout ShoppingBasket) -> Void) async {
        guard let service else { return }
        var basket = await service.basket(bauakteId: bauakte.id)
        change(&basket)
        do {
            try await service.setBasket(basket, bauakteId: bauakte.id)
        } catch {
            toast = .error("Die Liste konnte nicht gespeichert werden.")
        }
        lines = await service.lines(bauakteId: bauakte.id)
    }

    private func repeatLast(_ last: [ShoppingLine]) async {
        await updateAll { basket in
            for line in last { basket.append(line.copyForRequest()) }
        }
        added += 1
    }

    // MARK: Reiter „Stand“

    @ViewBuilder
    private var statusSections: some View {
        let sections = ShoppingOverview.sections(lines, pinned: pinned).filter { $0.group != .open }
        if loaded, sections.isEmpty {
            Section {
                ContentUnavailableView("Noch nichts angefordert", systemImage: "shippingbox",
                                       description: Text("Angeforderte Positionen stehen hier mit ihrem Stand."))
                    .listRowBackground(Color.clear)
            }
        }
        ForEach(sections) { section in
            Section {
                ForEach(section.lines) { row($0) }
            } header: {
                HStack {
                    Text(section.group.title)
                    Spacer()
                    Text("\(section.lines.count)").monospacedDigit()
                }
                .accessibilityElement(children: .combine)
            } footer: {
                if let hint = footer(section.group, last: section.id == sections.last?.id) { Text(hint) }
            }
        }
    }

    private func footer(_ group: ShoppingGroup, last: Bool) -> String? {
        if !access.canRequest { return last ? "Nur Ansicht. Anfordern dürfen Sie in dieser Bauakte nicht." : nil }
        if access.canManage, group == .requested { return "Bestelltes anhaken und bei Bedarf den Händler eintragen." }
        return group.hint
    }

    /// Händler einer Zeile: gerade getippt, sonst gespeichert.
    private func merchant(_ line: ShoppingLine) -> Binding<String> {
        Binding(get: { typedMerchants[line.id] ?? line.orderedFrom ?? "" }, set: { typedMerchants[line.id] = $0 })
    }

    private func pin(_ line: ShoppingLine) {
        if pinned[line.id] == nil { pinned[line.id] = line.group }
    }

    /// Getippte Händler speichern; ohne Haken „Bestellt“ entfallen sie.
    private func saveMerchants() async {
        for (id, text) in typedMerchants {
            if let line = lines.first(where: { $0.id == id }), line.isOrdered {
                let changed = line.ordered(from: text)
                if changed != line, await save(changed), let name = changed.orderedFrom { merchants = await service?.rememberMerchant(name) ?? merchants }
            }
            if typedMerchants[id] == text { typedMerchants[id] = nil }
        }
    }

    /// Offene Position: Menge und Einheit direkt in der Zeile, Antippen bearbeitet, Wischen entfernt.
    private func draftRow(_ line: ShoppingLine) -> some View {
        DraftLineRow(line: line, merchant: access.canManage ? merchant(line) : nil, merchants: merchants) { changed in
            Task { await save(changed) }
        } saveMerchant: {
            Task { await saveMerchants() }
        } edit: {
            editing = line
        }
        .swipeActions(edge: .trailing) {
            Button(role: .destructive) {
                Task { await remove(line) }
            } label: {
                Label("Entfernen", systemImage: "trash")
            }
        }
        .contextMenu {
            Button("Bearbeiten", systemImage: "pencil") { editing = line }
            Button("Entfernen", systemImage: "trash", role: .destructive) { Task { await remove(line) } }
        }
    }

    private func row(_ line: ShoppingLine) -> some View {
        let editable = access.canRequest && line.canChange(manages: access.canManage)
        let removable = access.canRequest && line.canRemove(manages: access.canManage)
        // „Bestellt“ und „Aus Lager“ setzt das Büro; was in einer Bestellung beim Lieferanten steht, ändert sich nur dort.
        let decides = access.canManage && !line.locked
        let decide: (MaterialRequestStatus) -> Void = { status in
            pin(line)
            Task { await save(line.deciding(status)) }
        }
        return ShoppingLineRow(line: line, decide: decides ? decide : nil, merchant: merchant(line), merchants: merchants, suggests: pinned[line.id] != nil) {
            Task { await saveMerchants() }
        } edit: {
            editing = line
        }
        .swipeActions(edge: .leading, allowsFullSwipe: true) {
            if decides {
                Button {
                    decide(line.toggled().status)
                } label: {
                    Label(line.isChecked ? "Wieder öffnen" : "Bestellt", systemImage: line.isChecked ? "arrow.uturn.backward" : "checkmark")
                }
                .tint(line.isChecked ? Theme.textTertiary : Theme.success)
            }
        }
        .swipeActions(edge: .trailing) {
            if removable {
                Button(role: .destructive) {
                    Task { await remove(line) }
                } label: {
                    Label(line.canWithdraw ? "Zurückziehen" : "Entfernen", systemImage: line.canWithdraw ? "arrow.uturn.backward" : "trash")
                }
            }
        }
        .contextMenu {
            if decides {
                Picker("Stand", selection: Binding(get: { line.status }, set: { decide($0) })) {
                    ForEach([MaterialRequestStatus.requested, .ordered, .fromStock], id: \.self) { status in
                        Label(status.siteTitle, systemImage: ShoppingLineRow.symbol(status)).tag(status)
                    }
                }
            }
            if editable {
                Button("Bearbeiten", systemImage: "pencil") { editing = line }
            }
            if access.canRequest {
                Button("Erneut anfordern", systemImage: "arrow.clockwise") { Task { await requestAgain(line) } }
            }
            if removable {
                Button(line.canWithdraw ? "Anforderung zurückziehen" : "Entfernen", systemImage: line.canWithdraw ? "arrow.uturn.backward" : "trash",
                       role: .destructive) { Task { await remove(line) } }
            }
        }
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .cancellationAction) {
            Button("Fertig") {
                if drafts > 0, access.canRequest {
                    confirmClose = true
                } else {
                    Task {
                        await saveMerchants()
                        close()
                    }
                }
            }
            .accessibilityIdentifier("materialDone")
        }
        ToolbarItem(placement: .topBarTrailing) {
            Menu {
                Button {
                    Task { await openList() }
                } label: {
                    Label("Materialliste (PDF)", systemImage: "doc.richtext")
                }
                .disabled(lines.isEmpty || loadingPDF)
            } label: {
                if loadingPDF {
                    ProgressView()
                } else {
                    Label("Weitere Aktionen", systemImage: "ellipsis.circle")
                }
            }
            .accessibilityIdentifier("materialListButton")
        }
    }

    // MARK: Laden und Speichern

    private func load() async {
        guard let service else { return }
        permissions = await MaterialPermissions.load(model)
        lines = await service.lines(bauakteId: bauakte.id)
        recents = await service.recents()
        let first = !loaded
        if first {
            loaded = true
            floors = await FloorContext.load(model, bauakteId: bauakte.id).choices
            if let lists = await model.active?.service?.valueLists() { groups = MaterialGroup.all(lists) }
            if group == nil { groupKey = groups[0].key }
            merchants = await service.merchants()
        }
        if access.canSee, let client = model.active?.client, let fresh = try? await client.materialRequests(bauakteId: bauakte.id) {
            await service.remember(fresh, bauakteId: bauakte.id)
            lines = await service.lines(bauakteId: bauakte.id, server: fresh)
        }
        // Aus der Liste aller Baustellen: mit dem Stand beginnen, solange nichts Offenes auf der Liste steht.
        if first, !focusEntry, drafts == 0 || shotScene == "bauakte-materialliste", !lines.isEmpty { tab = .status }
        if catalog == nil, access.canRequest, let store = model.active?.sync?.store {
            catalog = await OrderCatalogStore(store: store).load(using: model.active?.client)
        }
        if first, access.canManage, let client = model.active?.client, let fresh = try? await client.materialMerchants() {
            await service.setMerchants(fresh)
            merchants = fresh
        }
        await fillShotSample(service)
        if access.canRequest, shotScene == "bauakte-anforderung-suche", !pickingArticles { pickingArticles = true }
    }

    /// Screenshot-Modus: typische offene und angeforderte Positionen, zuletzt verwendetes Material.
    private func fillShotSample(_ service: ShoppingListService) async {
        guard let scene = shotScene, scene.hasPrefix("bauakte-anforderung"), access.canRequest else { return }
        if await service.basket(bauakteId: bauakte.id).isEmpty, !lines.contains(where: \.draft) {
            var basket = ShoppingBasket()
            let samples: [(ShoppingSuggestion, String?, Double, String)] = [
                (ShoppingSuggestion(name: "Randdämmstreifen 8 mm", unit: "Rolle"), "EG", 6, ""),
                (ShoppingSuggestion(name: "Abdeckfolie 0,2 mm", unit: "Rolle"), "OG", 2, "4 m breit"),
                (ShoppingSuggestion(name: "Kantenschutz"), nil, 12, ""),
            ]
            for (suggestion, floor, quantity, note) in samples {
                var line = basket.add(suggestion, floor: floor)
                line.quantity = quantity
                line.setNote(floor: floor, note: note)
                basket.update(line)
            }
            try? await service.setBasket(basket, bauakteId: bauakte.id)
            if !lines.contains(where: { $0.description == "Estrichzusatz" }) {
                try? await service.save(ShoppingLine(description: "Estrichzusatz", quantity: 2, unit: "Eimer"), bauakteId: bauakte.id)
            }
            for suggestion in [ShoppingSuggestion(name: "Estrichzusatz", unit: "Eimer"), ShoppingSuggestion(name: "Bewegungsfugenprofil"),
                               ShoppingSuggestion(name: "Kantenschutz"), ShoppingSuggestion(name: "Randdämmstreifen 8 mm", unit: "Rolle")] {
                await service.rememberRecent(suggestion)
            }
            lines = await service.lines(bauakteId: bauakte.id)
            recents = await service.recents()
        }
        if scene == "bauakte-anforderung-eingabe" {
            groupKey = "sand"
            entryText = "5 t 0/8"
        }
        if scene == "bauakte-anforderung-zeile", editing == nil {
            try? await Task.sleep(for: .milliseconds(400))
            if var line = lines.first(where: { $0.draft && $0.floor == "OG" }) ?? lines.first(where: \.draft) {
                line.deliveryMode = .pickup
                line.neededBy = CalendarDay.string(Calendar.current.date(byAdding: .day, value: 2, to: .now) ?? .now)
                editing = line
            }
        }
        // „bauakte-anforderung-verlauf“: bestellte Position mit Verlauf (Beispiel, wie ihn der Server liefert).
        if scene == "bauakte-anforderung-verlauf", editing == nil {
            try? await Task.sleep(for: .milliseconds(400))
            let start = Calendar.current.startOfDay(for: .now)
            func at(_ hours: Double) -> String { APIDate.format(start.addingTimeInterval(hours * 3600 - 86_400)) }
            editing = ShoppingLine(description: "Randdämmstreifen 8 mm", quantity: 6, unit: "Rolle", notes: "EG", status: .ordered,
                                   orderNumber: "B-2026-0012", locked: true, deliveryMode: .site, history: [
                MaterialLineEvent(status: "requested", at: at(7.25), byName: "Max Demo"),
                MaterialLineEvent(status: "fromStock", at: at(9.5), byName: "Büro", note: "Lager prüfen"),
                MaterialLineEvent(status: "ordered", at: at(10), byName: "Büro", note: "Bestellung B-2026-0012"),
            ])
        }
    }

    /// Vorschlag übernehmen: neue offene Position bzw. Menge plus 1.
    private func add(_ suggestion: ShoppingSuggestion) async {
        guard let service else { return }
        var basket = await service.basket(bauakteId: bauakte.id)
        basket.add(suggestion, floor: floor.isEmpty ? nil : floor)
        do {
            try await service.setBasket(basket, bauakteId: bauakte.id)
        } catch {
            toast = .error("Die Position konnte nicht gespeichert werden.")
            return
        }
        await service.rememberRecent(suggestion)
        recents = await service.recents()
        lines = await service.lines(bauakteId: bauakte.id)
        added += 1
    }

    /// „Anfordern“: alle offenen Positionen in die Outbox; `true`, wenn alles geklappt hat.
    @discardableResult
    private func requestAll() async -> Bool {
        guard let service, drafts > 0 || hasPending else { return true }
        requesting = true
        defer { requesting = false }
        if hasPending { await addEntry() }
        await saveMerchants()
        do {
            let count = try await service.request(bauakteId: bauakte.id)
            model.active?.sync?.localChangeMade()
            lines = await service.lines(bauakteId: bauakte.id)
            sent += 1
            toast = BannerMessage(kind: .success, text: count == 1 ? "1 Position angefordert. Sie wird übertragen, sobald eine Verbindung besteht."
                                                               : "\(count) Positionen angefordert. Sie werden übertragen, sobald eine Verbindung besteht.")
            return true
        } catch {
            lines = await service.lines(bauakteId: bauakte.id)
            toast = .error((error as? MaterialRequestError)?.message ?? "Die Positionen konnten nicht angefordert werden.")
            return false
        }
    }

    @discardableResult
    private func save(_ line: ShoppingLine) async -> Bool {
        guard let service else { return false }
        do {
            if line.draft {
                guard !line.description.trimmingCharacters(in: .whitespaces).isEmpty, line.quantity > 0 else { throw MaterialRequestError.invalidLine }
                var basket = await service.basket(bauakteId: bauakte.id)
                basket.update(line)
                try await service.setBasket(basket, bauakteId: bauakte.id)
            } else {
                try await service.save(line, bauakteId: bauakte.id)
                model.active?.sync?.localChangeMade()
            }
            lines = await service.lines(bauakteId: bauakte.id)
            return true
        } catch {
            toast = .error((error as? MaterialRequestError)?.message ?? "Die Zeile konnte nicht gespeichert werden.")
            return false
        }
    }

    private func remove(_ line: ShoppingLine) async {
        guard let service else { return }
        if line.draft {
            var basket = await service.basket(bauakteId: bauakte.id)
            basket.remove(line.id)
            try? await service.setBasket(basket, bauakteId: bauakte.id)
        } else {
            try? await service.delete(line.id)
            model.active?.sync?.localChangeMade()
        }
        lines.removeAll { $0.id == line.id }
        toast = line.canWithdraw ? "Anforderung \(line.description) zurückgezogen" : "\(line.description) von der Liste entfernt"
    }

    /// „Erneut anfordern“: gleiche Position (Menge, Einheit, Geschoss, Lieferart) als neue offene Zeile; angefordert wird mit „Anfordern“.
    private func requestAgain(_ line: ShoppingLine) async {
        guard let service else { return }
        var basket = await service.basket(bauakteId: bauakte.id)
        basket.append(line.copyForRequest())
        do {
            try await service.setBasket(basket, bauakteId: bauakte.id)
        } catch {
            toast = .error("Die Position konnte nicht gespeichert werden.")
            return
        }
        lines = await service.lines(bauakteId: bauakte.id)
        added += 1
        toast = BannerMessage(kind: .success, text: "\(line.description) steht wieder auf Ihrer Liste. Mit „Anfordern“ senden.")
        withAnimation(.snappy) { tab = .request }
    }

    /// Materialliste als PDF (Vorschau mit Teilen und Drucken). Zuerst werden die eben erfassten Zeilen übertragen, sonst fehlen sie im PDF.
    private func openList() async {
        guard let client = model.active?.client else {
            toast = .warning("Die Materialliste gibt es nur mit Verbindung zum Server.")
            return
        }
        loadingPDF = true
        defer { loadingPDF = false }
        await saveMerchants()
        let outcome = await model.active?.sync?.pushNow()
        do throws(APIError) {
            let data = try await client.materialListPDF(bauakteId: bauakte.id)
            // Je Abruf eine eigene Datei: Die Vorschau zeigt sonst unter Umständen den vorigen Stand.
            let folder = FileManager.default.temporaryDirectory.appending(path: "Materialliste-\(UUID().uuidString)")
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: "Materialliste \(bauakte.number ?? bauakte.title).pdf")
            try? data.write(to: url)
            pdfURL = url
            if let outcome, outcome != .completed {
                toast = .warning("Noch nicht übertragene Zeilen fehlen in der Materialliste. Bitte mit Verbindung erneut öffnen.")
            } else if drafts > 0 {
                toast = .warning("Offene Positionen stehen erst nach „Anfordern“ in der Materialliste.")
            }
        } catch {
            toast = .error(error.message)
        }
    }
}

/// Eine Position für den Materialbedarf: Text mit Mikrofon, Menge und Einheit, darunter „Auf die Liste“. Eingabetaste und Ende des Diktats übernehmen ebenso.
/// Tonaufnahmen werden nie gespeichert.
private struct MaterialEntryField: View {
    @Binding var text: String
    @Binding var quantity: Double?
    @Binding var unit: String?
    let group: MaterialGroup?
    /// Liest den Text mit der gewählten Gruppe.
    let read: (String) -> MaterialEntry?
    let commit: () -> Void

    @State private var speech = Dictation()
    @State private var base = ""

    private var isBlank: Bool { text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }

    private var title: String {
        if isBlank, let group, !group.isFree { return "\(group.label) auf die Liste" }
        return "Auf die Liste"
    }

    var body: some View {
        let entry = read(text)
        let shownUnit = unit ?? entry?.unit ?? group?.unit ?? ShoppingUnits.defaultUnit
        VStack(alignment: .leading, spacing: Space.m) {
            HStack(alignment: .top, spacing: Space.xs) {
                TextField(group?.placeholder ?? "Menge und Sorte", text: $text, axis: .vertical)
                    .lineLimit(1...4)
                    .font(Typo.body)
                    .submitLabel(.done)
                    .padding(.vertical, Space.m)
                    .accessibilityLabel("Material eingeben")
                    .accessibilityIdentifier("materialEntry")
                if speech.isSupported {
                    Button(action: toggle) {
                        Image(systemName: speech.isActive ? "stop.circle.fill" : "mic.fill")
                            .font(.title3.weight(SymbolWeight.control))
                            .foregroundStyle(speech.isActive ? Theme.danger : Theme.accent)
                            .frame(width: Size.minTap, height: Size.minTap)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(speech.isActive ? "Diktat beenden" : "Material diktieren")
                    .accessibilityIdentifier("materialDictate")
                }
            }
            .padding(.leading, Space.l)
            .padding(.trailing, Space.xs)
            .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
            if let note {
                Text(note)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            HStack(spacing: Space.s) {
                MaterialAmountField(value: quantity ?? entry?.quantity ?? 1) { quantity = $0 }
                Menu {
                    Picker("Einheit", selection: Binding(get: { shownUnit }, set: { unit = $0 })) {
                        ForEach(ShoppingUnits.choices(including: shownUnit), id: \.self) { Text($0).tag($0) }
                    }
                } label: {
                    HStack(spacing: Space.xs) {
                        Text(shownUnit).lineLimit(1)
                        Spacer(minLength: 0)
                        Image(systemName: "chevron.up.chevron.down").imageScale(.small)
                    }
                    .font(Typo.body)
                    .foregroundStyle(Theme.accent)
                    .padding(.horizontal, Space.m)
                    .frame(maxWidth: .infinity, minHeight: Size.minTap)
                    .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
                    .contentShape(Rectangle())
                }
                .accessibilityLabel("Einheit")
                .accessibilityValue(shownUnit)
                .accessibilityIdentifier("materialEntryUnit")
            }
            Button(action: finish) {
                Label(title, systemImage: "plus")
            }
            .estrichButton(.secondary, size: .regular, fullWidth: true)
            .disabled(entry == nil)
            .accessibilityIdentifier("materialEntryAdd")
        }
        .onAppear { speech.onTranscript = { transcript in text = base + transcript } }
        .onDisappear { if speech.isActive { speech.stop() } }
        .onChange(of: text) { old, new in
            // Eingabetaste: übernehmen statt Zeilenumbruch.
            if new == old + "\n" { text = old; commit(); return }
            // Neue Menge oder Einheit im Text: sie ersetzt die Auswahl von Hand.
            let before = read(old)
            let now = read(new)
            if let now, now.quantity != 1, now.quantity != before?.quantity { quantity = nil }
            if let now, now.unit != nil, now.unit != group?.unit, now.unit != before?.unit { unit = nil }
        }
        .onChange(of: speech.isActive) { was, active in
            // Ende des Diktats: die Position steht gleich auf der Liste.
            if was, !active, !speech.transcript.isEmpty { commit() }
        }
    }

    private var note: String? {
        guard speech.isActive else { return speech.problem }
        return speech.onDevice ? "Bitte sprechen. Die Erkennung läuft auf dem Gerät, es wird nichts aufgezeichnet."
                               : "Bitte sprechen. Es wird nichts aufgezeichnet."
    }

    private func finish() {
        Keyboard.dismiss()
        if speech.isActive { speech.stop() } else { commit() }
    }

    private func toggle() {
        if speech.isActive {
            speech.stop()
            return
        }
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        base = trimmed.isEmpty ? "" : trimmed + " "
        Keyboard.dismiss()
        speech.toggle()
    }
}

/// Artikel aus Materialstamm bzw. Lexware Office mit Suche; ein Tipp legt den Artikel auf die Liste, jeder weitere erhöht die Menge.
private struct MaterialArticlePicker: View {
    /// Als Bindung: Der Katalog wird im Hintergrund geladen, das Fenster zeigt ihn dann sofort.
    @Binding var catalog: OrderCatalog?
    let recents: [ShoppingSuggestion]
    let lines: [ShoppingLine]
    let floor: String
    let add: (ShoppingSuggestion) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var query = ""

    private var items: [ShoppingSuggestion] {
        ShoppingSuggestions.list(query: query, catalog: catalog, recents: recents, limit: 100).filter { !$0.isFree }
    }

    var body: some View {
        NavigationStack {
            List {
                if items.isEmpty {
                    ContentUnavailableView(query.isEmpty ? "Keine Artikel" : "Kein Artikel gefunden", systemImage: "magnifyingglass",
                                           description: Text("Material ohne Artikel können Sie direkt hinschreiben oder diktieren."))
                        .listRowBackground(Color.clear)
                }
                ForEach(items) { suggestionRow($0) }
            }
            .searchable(text: $query, placement: .navigationBarDrawer(displayMode: .always), prompt: "Bezeichnung oder Artikelnummer")
            .autocorrectionDisabled()
            .navigationTitle("Artikel wählen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Fertig") { dismiss() }.accessibilityIdentifier("materialArticlesDone")
                }
            }
        }
    }

    private func suggestionRow(_ suggestion: ShoppingSuggestion) -> some View {
        let wanted = FloorChoice.normalize(floor)
        let present = lines.first { $0.draft && suggestion.matches($0) && $0.unit == suggestion.unit && $0.floor == wanted }
        return Button {
            add(suggestion)
        } label: {
            HStack(spacing: Space.m) {
                Image(systemName: suggestion.isFrequent ? "star" : (suggestion.isFree ? "character.cursor.ibeam" : (suggestion.recent ? "clock.arrow.circlepath" : "shippingbox")))
                    .font(.body)
                    .foregroundStyle(Theme.textSecondary)
                    .frame(width: 24)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(suggestion.isFree && !suggestion.recent ? "„\(suggestion.name)“" : suggestion.name)
                        .font(Typo.body)
                        .foregroundStyle(Theme.textPrimary)
                        .lineLimit(2)
                    Text(suggestion.detail).font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(1)
                }
                Spacer(minLength: Space.s)
                if let present {
                    Text(present.quantityText)
                        .font(Typo.subheadStrong.monospacedDigit())
                        .foregroundStyle(Theme.success)
                        .contentTransition(.numericText())
                }
                Image(systemName: present == nil ? "plus.circle.fill" : "checkmark.circle.fill")
                    .font(.title3)
                    .symbolRenderingMode(.hierarchical)
                    .foregroundStyle(present == nil ? Theme.accent : Theme.success)
                    .accessibilityHidden(true)
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(suggestion.name) hinzufügen")
        .accessibilityValue(present.map { "auf der Liste, \($0.quantityText)" } ?? "")
        .accessibilityIdentifier("shoppingSuggestion")
    }
}

/// Menge der neuen Position: Minus, Zahl zum Antippen und Überschreiben, Plus.
private struct MaterialAmountField: View {
    let value: Double
    let change: (Double) -> Void

    @State private var text = ""
    @FocusState private var focused: Bool

    var body: some View {
        HStack(spacing: 0) {
            Button { step(-1) } label: {
                Image(systemName: "minus").frame(width: Size.minTap, height: Size.minTap).contentShape(Rectangle())
            }
            .disabled(value <= 1)
            .accessibilityLabel("Menge verringern")
            TextField(ShoppingQuantity.text(value), text: $text)
                .keyboardType(.decimalPad)
                .multilineTextAlignment(.center)
                .font(Typo.bodyStrong.monospacedDigit())
                .focused($focused)
                .frame(maxWidth: .infinity, minHeight: Size.minTap)
                .accessibilityLabel("Menge")
                .accessibilityIdentifier("materialEntryQuantity")
            Button { step(1) } label: {
                Image(systemName: "plus").frame(width: Size.minTap, height: Size.minTap).contentShape(Rectangle())
            }
            .accessibilityLabel("Menge erhöhen")
        }
        .buttonStyle(.borderless)
        .font(.subheadline.weight(SymbolWeight.control))
        .frame(maxWidth: .infinity)
        .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
        .onAppear { text = ShoppingQuantity.text(value) }
        .onChange(of: value) { _, new in
            if !focused || (!text.isEmpty && ShoppingQuantity.parse(text) != new) { text = ShoppingQuantity.text(new) }
        }
        .onChange(of: text) { _, new in
            if focused, let amount = ShoppingQuantity.parse(new), amount > 0, amount != value { change(amount) }
        }
        // Antippen leert das Feld: „20“ eintippen, ohne die alte Zahl zu löschen.
        .onChange(of: focused) { _, on in text = on ? "" : ShoppingQuantity.text(value) }
    }

    private func step(_ delta: Double) {
        let next = max(1, ((value + delta) * 1000).rounded() / 1000)
        text = ShoppingQuantity.text(next)
        change(next)
    }
}

/// Menge direkt in der Zeile: Minus, Zahl, Plus in einer getönten Kapsel (Tippfläche je 44 pt hoch); für VoiceOver ein Regler.
private struct InlineQuantity: View {
    let line: ShoppingLine
    let change: (ShoppingLine) -> Void

    var body: some View {
        HStack(spacing: 0) {
            Button { step(-1) } label: {
                Image(systemName: "minus").frame(width: Size.minTap, height: Size.minTap).contentShape(Rectangle())
            }
            .disabled(line.quantity <= 1)
            Text(ShoppingQuantity.text(line.quantity))
                .font(Typo.bodyStrong.monospacedDigit())
                .frame(minWidth: 30)
                .contentTransition(.numericText())
            Button { step(1) } label: {
                Image(systemName: "plus").frame(width: Size.minTap, height: Size.minTap).contentShape(Rectangle())
            }
        }
        .buttonStyle(.borderless)
        .font(.subheadline.weight(SymbolWeight.control))
        .background(Theme.fill, in: Capsule().inset(by: 6))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Menge")
        .accessibilityValue(line.quantityText)
        .accessibilityAdjustableAction { direction in
            switch direction {
            case .increment: step(1)
            case .decrement: step(-1)
            @unknown default: break
            }
        }
        .accessibilityIdentifier("shoppingQuantity")
    }

    private func step(_ delta: Double) {
        var changed = line
        changed.step(delta)
        if changed.quantity != line.quantity { change(changed) }
    }
}

/// Einheit direkt in der Zeile als Menü.
private struct UnitMenu: View {
    let line: ShoppingLine
    let change: (ShoppingLine) -> Void

    var body: some View {
        Menu {
            Picker("Einheit", selection: Binding(get: { line.unit }, set: { unit in
                var changed = line
                changed.unit = unit
                change(changed)
            })) {
                ForEach(ShoppingUnits.choices(including: line.unit), id: \.self) { Text($0).tag($0) }
            }
        } label: {
            HStack(spacing: 3) {
                Text(line.unit)
                Image(systemName: "chevron.up.chevron.down").imageScale(.small)
            }
            .font(Typo.subhead)
            .foregroundStyle(Theme.accent)
            .frame(minWidth: 52, minHeight: Size.minTap, alignment: .trailing)
            .contentShape(Rectangle())
        }
        .accessibilityLabel("Einheit")
        .accessibilityValue(line.unit)
        .accessibilityIdentifier("shoppingUnit")
    }
}

/// Position auf „Ihrer Liste“: Material und Zusatz über die ganze Breite (Antippen bearbeitet), darunter Menge und Einheit.
struct DraftLineRow: View {
    let line: ShoppingLine
    /// „Bestellt bei“ im Büro; `nil` ohne das Recht dazu.
    var merchant: Binding<String>?
    var merchants: [String] = []
    let change: (ShoppingLine) -> Void
    var saveMerchant: () -> Void = {}
    let edit: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Button(action: edit) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(line.description).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                        if let meta = line.metaText(merchant: merchant == nil) { Text(meta).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
                    }
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    Image(systemName: "pencil").font(Typo.subhead).foregroundStyle(Theme.accent).accessibilityHidden(true)
                }
                .padding(.top, Space.s)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityHint("Bearbeiten")
            if merchant == nil {
                HStack(spacing: Space.s) {
                    amount
                    Spacer(minLength: 0)
                }
            } else {
                // Schmale Anzeige oder große Schrift: das Kästchen in die nächste Zeile.
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: Space.s) {
                        amount
                        Spacer(minLength: Space.s)
                        check
                    }
                    VStack(alignment: .leading, spacing: 0) {
                        HStack(spacing: Space.s) { amount }
                        check
                    }
                }
                if let merchant, line.isOrdered {
                    MaterialMerchantField(name: line.description, text: merchant, merchants: merchants, suggests: true, commit: saveMerchant)
                        .padding(.bottom, Space.m)
                }
            }
        }
        .listRowInsets(EdgeInsets(top: Space.xxs, leading: Space.l, bottom: 0, trailing: Space.l))
        .accessibilityElement(children: .contain)
    }

    @ViewBuilder
    private var amount: some View {
        InlineQuantity(line: line, change: change)
        UnitMenu(line: line, change: change)
    }

    private var check: some View {
        MaterialOrderedCheck(name: line.description, isOn: line.isOrdered) { change(line.ordered($0)) }
    }
}

/// Stand als Symbol: gestrichelter Kreis (noch nicht angefordert), leerer Kreis (offen), Kiste (aus Lager), grüner Haken (bestellt),
/// rotes Kreuz (abgelehnt).
struct ShoppingStatusIcon: View {
    let line: ShoppingLine
    var font: Font = .title2

    var body: some View {
        Image(systemName: symbol)
            .font(font)
            .symbolRenderingMode(.hierarchical)
            .foregroundStyle(tint)
            .accessibilityHidden(true)
    }

    private var symbol: String {
        switch line.group {
        case .open: "circle.dashed"
        case .requested: "circle"
        case .inProgress: "shippingbox.circle"
        case .ordered, .delivered: "checkmark.circle.fill"
        case .rejected: "xmark.circle"
        }
    }

    private var tint: Color {
        switch line.group {
        case .open: Theme.accent
        case .requested: Theme.textTertiary
        case .inProgress: Theme.accent
        case .ordered, .delivered: Theme.success
        case .rejected: Theme.danger
        }
    }
}

/// Angeforderte Position: Symbol des Stands, Material und Zusatz, rechts die Menge; im Büro darunter das Kästchen „Bestellt“ mit Händler.
/// Antippen öffnet die Bearbeitung.
struct ShoppingLineRow: View {
    let line: ShoppingLine
    /// Stand setzen; `nil` ohne das Recht dazu.
    let decide: ((MaterialRequestStatus) -> Void)?
    let merchant: Binding<String>
    let merchants: [String]
    /// Händler gleich vorschlagen (eben angehakt).
    let suggests: Bool
    let saveMerchant: () -> Void
    let edit: () -> Void

    var body: some View {
        HStack(alignment: .center, spacing: Space.m) {
            // Mit dem Kästchen „Bestellt“ in der Zeile wäre das Symbol doppelt.
            if decide == nil || ![.requested, .ordered].contains(line.status) {
                ShoppingStatusIcon(line: line, font: .title3)
                    .frame(width: 26)
            }
            VStack(alignment: .leading, spacing: 0) {
                Button(action: edit) {
                    HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(line.description)
                                .font(Typo.body)
                                .foregroundStyle(line.isChecked ? Theme.textSecondary : Theme.textPrimary)
                                .fixedSize(horizontal: false, vertical: true)
                            if let meta = line.metaText(merchant: decide == nil) {
                                Text(meta).font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(2)
                            }
                        }
                        .multilineTextAlignment(.leading)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        Text(line.quantityText)
                            .font(Typo.subheadStrong.monospacedDigit())
                            .foregroundStyle(line.isChecked ? Theme.textSecondary : Theme.textPrimary)
                            .fixedSize()
                            .accessibilityIdentifier("shoppingQuantity")
                    }
                    .padding(.vertical, Space.s)
                    .frame(minHeight: Size.minTap)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityValue(line.statusText)
                if let decide {
                    MaterialDecisionControls(name: line.description, status: line.status, merchant: merchant, merchants: merchants, suggests: suggests,
                                             decide: decide, commit: saveMerchant)
                        .padding(.bottom, Space.s)
                }
            }
            .sensoryFeedback(.success, trigger: line.isChecked) { _, checked in checked }
            if line.locked {
                Image(systemName: "lock.fill")
                    .font(.footnote)
                    .foregroundStyle(Theme.textTertiary)
                    .accessibilityLabel("In einer Bestellung, Änderungen nur durch das Büro")
            }
        }
        .listRowInsets(EdgeInsets(top: 0, leading: Space.l, bottom: 0, trailing: Space.l))
        .accessibilityElement(children: .contain)
    }

    static func symbol(_ status: MaterialRequestStatus) -> String {
        switch status {
        case .requested: "circle"
        case .fromStock: "shippingbox"
        case .ordered: "checkmark"
        case .delivered: "checkmark.circle"
        case .done: "checkmark"
        case .rejected: "xmark"
        }
    }
}

/// Kästchen „Bestellt“ hinter einer Position.
struct MaterialOrderedCheck: View {
    let name: String
    let isOn: Bool
    let change: (Bool) -> Void

    var body: some View {
        Button { change(!isOn) } label: {
            HStack(spacing: Space.s) {
                Image(systemName: isOn ? "checkmark.square.fill" : "square")
                    .font(.title3)
                    .foregroundStyle(isOn ? Theme.success : Theme.textSecondary)
                    .contentTransition(.symbolEffect(.replace))
                Text("Bestellt")
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(1)
                    .fixedSize()
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(name): Bestellt")
        .accessibilityValue(isOn ? "angehakt" : "nicht angehakt")
        .accessibilityAddTraits(.isToggle)
        .accessibilityAction { change(!isOn) }
        .accessibilityIdentifier("materialOrdered")
    }
}

/// „Bestellt bei“: freier Text, darunter höchstens drei zuletzt eingetragene Händler zum Antippen.
struct MaterialMerchantField: View {
    let name: String
    @Binding var text: String
    let merchants: [String]
    /// Vorschläge auch ohne Eingabe zeigen; sonst erst beim Eintippen.
    var suggests = false
    var commit: () -> Void = {}

    @FocusState private var focused: Bool

    private var matches: [String] { focused || (suggests && text.isEmpty) ? MaterialMerchants.matches(merchants, text: text) : [] }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            TextField("Bestellt bei (optional)", text: $text)
                .font(Typo.body)
                .focused($focused)
                .submitLabel(.done)
                .autocorrectionDisabled()
                .padding(.horizontal, Space.m)
                .frame(minHeight: Size.minTap)
                .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
                .accessibilityLabel("\(name): Bestellt bei")
                .accessibilityIdentifier("materialMerchant")
            if !matches.isEmpty {
                FlowLayout(spacing: Space.s) {
                    ForEach(matches, id: \.self) { merchant in
                        Button {
                            text = merchant
                            focused = false
                            commit()
                        } label: {
                            Text(merchant).font(Typo.subhead).lineLimit(1)
                        }
                        .buttonStyle(.bordered)
                        .buttonBorderShape(.capsule)
                        .accessibilityLabel("Bestellt bei \(merchant)")
                        .accessibilityIdentifier("materialMerchantSuggestion")
                    }
                }
            }
        }
        .onChange(of: focused) { _, now in if !now { commit() } }
    }
}

/// Büro: Kästchen „Bestellt“ mit dem Händler darunter, ausnahmsweise „Aus Lager“; bei anderem Stand „Wieder öffnen“.
struct MaterialDecisionControls: View {
    let name: String
    let status: MaterialRequestStatus
    @Binding var merchant: String
    let merchants: [String]
    let suggests: Bool
    let decide: (MaterialRequestStatus) -> Void
    let commit: () -> Void

    var body: some View {
        switch status {
        case .requested, .ordered:
            VStack(alignment: .leading, spacing: Space.xs) {
                HStack(spacing: Space.m) {
                    MaterialOrderedCheck(name: name, isOn: status == .ordered) { decide($0 ? .ordered : .requested) }
                    Spacer(minLength: 0)
                    if status == .requested {
                        Button("Aus Lager") { decide(.fromStock) }
                            .buttonStyle(.borderless)
                            .font(Typo.subhead)
                            .frame(minHeight: Size.minTap)
                            .accessibilityLabel("\(name): Aus Lager")
                            .accessibilityIdentifier("materialFromStock")
                    }
                }
                if status == .ordered {
                    MaterialMerchantField(name: name, text: $merchant, merchants: merchants, suggests: suggests, commit: commit)
                }
            }
        default:
            Button("Wieder öffnen") { decide(.requested) }
                .buttonStyle(.borderless)
                .font(Typo.subhead)
                .frame(minHeight: Size.minTap)
                .accessibilityLabel("\(name) wieder öffnen")
                .accessibilityIdentifier("materialReopen")
        }
    }
}

/// Position bearbeiten: Material, Menge mit Ziffernfeld und Stepper, Einheit, Geschoss, Wunschtermin, Lieferart, kurze Bemerkung und
/// ein Foto (z. B. vom Etikett). Bei angeforderten Positionen darunter der Verlauf, „Erneut anfordern“ und, solange offen, „Zurückziehen“.
struct ShoppingLineEditor: View {
    @State var line: ShoppingLine
    let bauakteId: UUID
    let floors: [String]
    let canRemove: Bool
    var canEdit = true
    /// Vorschläge für „Bestellt bei“; `nil` ohne das Recht, Bestelltes zu vermerken.
    var merchants: [String]?
    var requestAgain: (() -> Void)?
    let save: (ShoppingLine) -> Void
    let remove: () -> Void

    @Environment(\.dismiss) private var dismiss
    @Environment(AppModel.self) private var model
    @State private var picked: PhotosPickerItem?
    @State private var photo: FileItem?
    @State private var addingPhoto = false
    @State private var cameraTarget: String?
    @State private var quantity = ""
    @State private var floor = ""
    @State private var note = ""
    @State private var hasDate = false
    @State private var date = Date()

    private var floorChoices: [String] {
        floor.isEmpty || floors.contains(floor) ? floors : floors + [floor]
    }

    private var valid: Bool {
        !line.description.trimmingCharacters(in: .whitespaces).isEmpty && (ShoppingQuantity.parse(quantity) ?? 0) > 0
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    TextField("Bezeichnung", text: $line.description, axis: .vertical)
                        .font(Typo.bodyStrong)
                        .lineLimit(1...3)
                        .accessibilityIdentifier("shoppingEditName")
                    if let number = line.articleNumber { LabeledContent("Artikelnummer", value: number) }
                }
                Section {
                    LabeledContent("Menge") {
                        HStack(spacing: Space.m) {
                            TextField("Menge", text: $quantity)
                                .keyboardType(.decimalPad)
                                .multilineTextAlignment(.trailing)
                                .font(Typo.body.monospacedDigit())
                                .frame(maxWidth: 90)
                                .accessibilityIdentifier("shoppingEditQuantity")
                            Stepper("Menge", onIncrement: { step(1) }, onDecrement: { step(-1) })
                                .labelsHidden()
                        }
                    }
                    Picker("Einheit", selection: $line.unit) {
                        ForEach(ShoppingUnits.choices(including: line.unit), id: \.self) { Text($0).tag($0) }
                    }
                    Picker("Geschoss", selection: $floor) {
                        Text("Ohne Angabe").tag("")
                        ForEach(floorChoices, id: \.self) { Text($0).tag($0) }
                    }
                }
                if let merchants, [.requested, .ordered].contains(line.status) {
                    Section {
                        Toggle("Bestellt", isOn: Binding(get: { line.isOrdered }, set: { line = line.ordered($0) }).animation())
                            .accessibilityIdentifier("shoppingEditOrdered")
                        if line.isOrdered {
                            MaterialMerchantField(name: line.description, text: Binding(get: { line.orderedFrom ?? "" }, set: { line.orderedFrom = $0 }),
                                                  merchants: merchants, suggests: true)
                        }
                    }
                }
                Section {
                    Picker("Lieferart", selection: Binding(get: { line.delivery }, set: { line.deliveryMode = $0 })) {
                        ForEach(MaterialDeliveryMode.allCases) { mode in
                            Text(mode.shortTitle).tag(mode)
                        }
                    }
                    .pickerStyle(.segmented)
                    .accessibilityIdentifier("shoppingEditDelivery")
                    Toggle("Benötigt bis", isOn: $hasDate.animation())
                    if hasDate { DatePicker("Datum", selection: $date, in: Date.now.addingTimeInterval(-86_400)..., displayedComponents: .date) }
                    TextField("Bemerkung (optional)", text: $note, axis: .vertical)
                        .lineLimit(1...4)
                } footer: {
                    Text(line.delivery == .pickup ? "Das Material wird im Lager abgeholt." : "Das Material wird auf die Baustelle geliefert.")
                }
                photoSection
                if !line.draft {
                    Section("Verlauf") {
                        ForEach(line.timeline) { step in
                            VStack(alignment: .leading, spacing: 2) {
                                HStack {
                                    Text(step.title).font(Typo.bodyStrong)
                                    Spacer()
                                    if let date = step.date {
                                        Text(date.formatted(.dateTime.day(.twoDigits).month(.twoDigits).hour().minute()))
                                            .font(Typo.meta.monospacedDigit())
                                            .foregroundStyle(Theme.textSecondary)
                                    }
                                }
                                if let detail = step.detail {
                                    Text(detail).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                                }
                            }
                            .accessibilityElement(children: .combine)
                        }
                    }
                    .accessibilityIdentifier("shoppingEditHistory")
                }
                if let requestAgain {
                    Section {
                        Button("Erneut anfordern", systemImage: "arrow.clockwise") {
                            requestAgain()
                            dismiss()
                        }
                        .accessibilityIdentifier("shoppingRequestAgain")
                    } footer: {
                        Text("Legt die gleiche Position noch einmal auf Ihre Liste.")
                    }
                }
                if canRemove {
                    Section {
                        Button(line.canWithdraw ? "Anforderung zurückziehen" : "Position entfernen", role: .destructive) {
                            remove()
                            dismiss()
                        }
                        .accessibilityIdentifier("shoppingWithdraw")
                    } footer: {
                        if line.canWithdraw { Text("Möglich, solange das Büro noch nicht entschieden hat.") }
                    }
                }
            }
            .modifier(FieldPhotoCamera(target: $cameraTarget) { _, data in
                Task { await attach(data) }
            })
            .navigationTitle("Position")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Speichern") {
                        line.quantity = ShoppingQuantity.parse(quantity).flatMap { $0 > 0 ? $0 : nil } ?? line.quantity
                        line.setNote(floor: floor.isEmpty ? nil : floor, note: note)
                        line.neededBy = hasDate ? CalendarDay.string(date) : nil
                        line = line.ordered(from: line.orderedFrom ?? "")
                        save(line)
                        dismiss()
                    }
                    .disabled(!valid || !canEdit)
                    .accessibilityIdentifier("shoppingEditSave")
                }
            }
            .task(id: line.photoFileId) { await loadPhoto() }
            .onChange(of: picked) { _, item in
                guard let item else { return }
                Task {
                    defer { picked = nil }
                    guard let data = try? await item.loadTransferable(type: Data.self), UIImage(data: data) != nil else { return }
                    let prepared = await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value
                    await attach(prepared)
                }
            }
            .onAppear {
                quantity = ShoppingQuantity.text(line.quantity)
                let parts = ShoppingNote.split(line.notes, choices: floors)
                floor = parts.floor ?? ""
                note = parts.note
                if let needed = line.neededBy, let day = CalendarDay.date(needed) {
                    hasDate = true
                    date = day
                }
            }
        }
    }

    private func step(_ delta: Double) {
        let value = ShoppingQuantity.parse(quantity) ?? line.quantity
        quantity = ShoppingQuantity.text(max(1, ((value + delta) * 1000).rounded() / 1000))
    }

    /// Optional ein Foto (Etikett, Verpackung, Stelle auf der Baustelle); gespeichert wird es mit der Position.
    @ViewBuilder
    private var photoSection: some View {
        Section {
            if line.photoFileId != nil {
                HStack(spacing: Space.m) {
                    Group {
                        if let photo {
                            PhotoThumbnail(file: photo, showsCaption: false)
                        } else {
                            Theme.fill.overlay { Image(systemName: "photo").foregroundStyle(Theme.textTertiary) }
                        }
                    }
                    .frame(width: 72, height: 72)
                    .clipShape(RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                    Text(photo == nil ? "Foto angehängt, wird übertragen" : "Foto angehängt")
                        .font(Typo.body)
                        .foregroundStyle(Theme.textSecondary)
                    Spacer()
                    Button("Entfernen", role: .destructive) { line.photoFileId = nil }
                        .buttonStyle(.borderless)
                        .accessibilityIdentifier("shoppingPhotoRemove")
                }
            } else {
                if DiaryCameraView.isAvailable {
                    Button("Foto aufnehmen", systemImage: "camera") { cameraTarget = "material" }
                        .accessibilityIdentifier("shoppingPhotoCamera")
                }
                PhotosPicker(selection: $picked, matching: .images) {
                    Label("Foto aus der Mediathek", systemImage: "photo.on.rectangle")
                }
                .disabled(addingPhoto)
                .accessibilityIdentifier("shoppingPhotoAdd")
            }
        } header: {
            Text("Foto (optional)")
        }
    }

    private func attach(_ data: Data) async {
        guard let service = model.active?.service else { return }
        addingPhoto = true
        defer { addingPhoto = false }
        if let id = try? await service.addPhoto(data, to: bauakteId, capturedAt: .now, caption: "Materialanforderung \(line.description)") {
            model.active?.sync?.localChangeMade()
            line.photoFileId = id
        }
    }

    private func loadPhoto() async {
        guard let id = line.photoFileId else { photo = nil; return }
        photo = ((try? await model.active?.service?.files(of: bauakteId)) ?? []).first { $0.id == id }
    }
}
