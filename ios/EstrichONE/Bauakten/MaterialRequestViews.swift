import EstrichCore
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

/// Materialbedarf in der Bauakte, kompakt: Stand, die offenen Zeilen und „Material anfordern“ bzw. „Alle anzeigen“. Beides öffnet
/// die Vollbild-Ansicht `MaterialRequestScreen` („Material anfordern“ mit Eingabe, „Alle anzeigen“ ohne Tastatur). Nur mit Modul
/// „Bestellungen“ und Recht; mit Leserecht allein nur zum Ansehen. Die Rechte kommen von der Bauakte (`access`): Ein leerer Abschnitt
/// in einer Liste lädt sonst nie nach.
struct MaterialSummarySection: View {
    let bauakte: Bauakte
    let access: MaterialAccess
    let request: () -> Void
    let showAll: () -> Void

    @Environment(AppModel.self) private var model
    @State private var lines: [ShoppingLine] = []

    var body: some View {
        if access.canSee {
            Section {
                Button(action: access.offersRequest ? request : showAll) {
                    HStack(spacing: Space.m) {
                        Image(systemName: "shippingbox")
                            .font(.body.weight(SymbolWeight.content))
                            .foregroundStyle(Theme.accent)
                            .frame(width: 28)
                            .accessibilityHidden(true)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(access.offersRequest ? "Material anfordern" : "Materialbedarf ansehen")
                                .font(Typo.body).foregroundStyle(Theme.accent)
                            Text(ShoppingOverview.summary(lines)).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        }
                        Spacer(minLength: 0)
                        Chevron()
                    }
                    .frame(minHeight: Size.minTap)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("materialRequestOpen")
                // Laden nur an dieser Zeile: am Abschnitt liefe es für jede Zeile erneut.
                .task(id: model.active?.sync?.revision ?? 0) { await load() }
                ForEach(ShoppingOverview.open(lines).prefix(3)) { line in
                    Button(action: showAll) {
                        HStack(spacing: Space.m) {
                            ShoppingStatusIcon(line: line, font: .body)
                                .frame(width: 28)
                            Text(line.description).font(Typo.body).foregroundStyle(Theme.textPrimary).lineLimit(1)
                            Spacer(minLength: Space.s)
                            Text(line.quantityText).font(Typo.subhead.monospacedDigit()).foregroundStyle(Theme.textSecondary)
                        }
                        .frame(minHeight: Size.minTap)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
            } header: {
                HStack {
                    Text("Materialbedarf")
                    Spacer()
                    if !lines.isEmpty {
                        Button("Alle anzeigen", action: showAll)
                            .font(Typo.subhead)
                            .textCase(nil)
                            .accessibilityIdentifier("materialShowAll")
                    }
                }
            }
            .id("materialSection")
        }
    }

    private func load() async {
        guard let store = model.active?.sync?.store else { return }
        let service = ShoppingListService(store: store)
        lines = await service.lines(bauakteId: bauakte.id)
        guard access.canSee, let client = model.active?.client, let fresh = try? await client.materialRequests(bauakteId: bauakte.id) else { return }
        await service.remember(fresh, bauakteId: bauakte.id)
        lines = await service.lines(bauakteId: bauakte.id, server: fresh)
    }
}

/// Vollbild-Ansicht „Materialbedarf“ einer Bauakte (aus „Erfassen“, „Heute“ und der Bauakte), aufgebaut wie Erinnerungen: oben die Suche
/// „Material suchen oder eingeben“ mit Vorschlägen (zuletzt verwendet, Materialstamm bzw. Lexware Office, freie Position). Ein Tipp auf
/// einen Vorschlag legt die Position unter „Offen“ ab, die Suche bleibt aktiv, damit mehrere Positionen schnell hintereinander gehen;
/// derselbe Vorschlag erhöht die Menge. Menge und Einheit lassen sich direkt in der Zeile ändern, Antippen öffnet die Bearbeitung
/// (Geschoss, Notiz, Termin). „Anfordern“ in der Symbolleiste legt alle offenen Positionen in die Outbox (auch ohne Verbindung); danach
/// stehen sie unter Angefordert, Bestellt oder Geliefert. Kreis antippen oder nach rechts wischen hakt ab (mit Haptik), nach links
/// wischen entfernt, langes Drücken bietet jeden Stand. Lager oder Bestellung entscheidet das Büro, Zeilen in einer Bestellung ändert nur
/// das Büro. Mit Leserecht allein ohne Suche und ohne Anfordern.
struct MaterialRequestScreen: View {
    let bauakte: Bauakte
    var focusEntry = true
    let close: () -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var permissions: Set<String> = []
    @State private var loaded = false
    @State private var lines: [ShoppingLine] = []
    @State private var catalog: OrderCatalog?
    @State private var recents: [ShoppingSuggestion] = []
    @State private var query = ""
    @State private var searching = false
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
                .modifier(MaterialSearch(enabled: access.canRequest, query: $query, isPresented: $searching, submit: submitSearch) { suggestions })
                .navigationTitle("Materialbedarf")
                .navigationBarTitleDisplayMode(.large)
                .toolbar { toolbar }
                .task(id: model.active?.sync?.revision ?? 0) { await load() }
                .sheet(item: $editing) { line in
                    ShoppingLineEditor(line: line, floors: floors, canRemove: access.canRequest && (line.draft || !line.locked)) { changed in
                        Task { await save(changed) }
                    } remove: {
                        Task { await remove(line) }
                    }
                    .presentationDetents([.medium])
                    .presentationDragIndicator(.visible)
                }
                .confirmationDialog("Noch nicht angefordert", isPresented: $confirmClose, titleVisibility: .visible) {
                    Button(drafts == 1 ? "1 Position anfordern" : "\(drafts) Positionen anfordern") {
                        Task { if await requestAll() { close() } }
                    }
                    Button("Später anfordern", action: close)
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
                        Picker(selection: $floor) {
                            Text("Ohne Angabe").tag("")
                            ForEach(floors, id: \.self) { Text($0).tag($0) }
                        } label: {
                            Label("Geschoss", systemImage: "building.2")
                        }
                        .pickerStyle(.menu)
                        .accessibilityIdentifier("shoppingFloor")
                    }
                } header: {
                    Text(subtitle)
                } footer: {
                    if access.canRequest {
                        Text("Material über die Suche hinzufügen. Das Geschoss gilt für neue Positionen.")
                    }
                }
                if loaded, lines.isEmpty {
                    Section {
                        ContentUnavailableView {
                            Label("Noch kein Material", systemImage: "shippingbox")
                        } description: {
                            Text(access.canRequest ? "Suchen Sie Material aus dem Materialstamm oder geben Sie es frei ein."
                                                   : "Für diese Bauakte ist noch nichts angefordert.")
                        } actions: {
                            if access.canRequest {
                                Button("Material hinzufügen") { searching = true }
                                    .buttonStyle(.borderedProminent)
                                    .accessibilityIdentifier("shoppingEmptyAdd")
                            }
                        }
                        .listRowBackground(Color.clear)
                    }
                }
                groups
            }
        }
        .listStyle(.insetGrouped)
        .listSectionSpacing(.compact)
        .scrollDismissesKeyboard(.interactively)
        .animation(.snappy, value: lines)
    }

    @ViewBuilder
    private var groups: some View {
        let sections = ShoppingOverview.sections(lines)
        ForEach(sections) { section in
            Section {
                ForEach(section.lines) { line in
                    if line.draft { draftRow(line) } else { row(line) }
                }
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
        return group.hint
    }

    /// Offene Position: Menge und Einheit direkt in der Zeile, Antippen bearbeitet, Wischen entfernt.
    private func draftRow(_ line: ShoppingLine) -> some View {
        DraftLineRow(line: line) { changed in
            Task { await save(changed) }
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
        let editable = access.canRequest && (!line.locked || access.canManage)
        return ShoppingLineRow(line: line, canTick: editable) {
            Task { await save(line.toggled()) }
        } edit: {
            editing = line
        }
        .swipeActions(edge: .leading, allowsFullSwipe: true) {
            if editable {
                Button {
                    Task { await save(line.toggled()) }
                } label: {
                    Label(line.isChecked ? "Öffnen" : "Abhaken", systemImage: line.isChecked ? "arrow.uturn.backward" : "checkmark")
                }
                .tint(line.isChecked ? Theme.textTertiary : Theme.success)
            }
        }
        .swipeActions(edge: .trailing) {
            if access.canRequest, !line.locked {
                Button(role: .destructive) {
                    Task { await remove(line) }
                } label: {
                    Label("Entfernen", systemImage: "trash")
                }
            }
        }
        .contextMenu {
            if editable {
                Picker("Stand", selection: Binding(get: { line.status }, set: { status in
                    var changed = line
                    changed.status = status
                    Task { await save(changed) }
                })) {
                    ForEach([MaterialRequestStatus.requested, .fromStock, .ordered, .delivered, .done], id: \.self) { status in
                        Label(ShoppingLineRow.title(status), systemImage: ShoppingLineRow.symbol(status)).tag(status)
                    }
                }
                Button("Bearbeiten", systemImage: "pencil") { editing = line }
            }
            if access.canRequest, !line.locked {
                Button("Entfernen", systemImage: "trash", role: .destructive) { Task { await remove(line) } }
            }
        }
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .cancellationAction) {
            Button("Fertig") {
                if drafts > 0, access.canRequest { confirmClose = true } else { close() }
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
        if access.canRequest {
            ToolbarItem(placement: .confirmationAction) {
                Button {
                    Task { await requestAll() }
                } label: {
                    Text(drafts > 0 ? "Anfordern (\(drafts))" : "Anfordern").monospacedDigit()
                }
                .disabled(drafts == 0 || requesting)
                .accessibilityIdentifier("materialRequestSend")
            }
        }
    }

    // MARK: Suche

    @ViewBuilder
    private var suggestions: some View {
        let items = ShoppingSuggestions.list(query: query, catalog: catalog, recents: recents)
        let recent = items.filter(\.recent)
        let others = items.filter { !$0.recent }
        if !recent.isEmpty {
            Section("Zuletzt verwendet") {
                ForEach(recent) { suggestionRow($0) }
            }
        }
        if !others.isEmpty {
            Section(query.trimmingCharacters(in: .whitespaces).isEmpty ? "Artikel" : "Vorschläge") {
                ForEach(others) { suggestionRow($0) }
            }
        }
    }

    private func suggestionRow(_ suggestion: ShoppingSuggestion) -> some View {
        let wanted = FloorChoice.normalize(floor)
        let present = lines.first { $0.draft && suggestion.matches($0) && $0.unit == suggestion.unit && $0.floor == wanted }
        return Button {
            Task { await add(suggestion) }
        } label: {
            HStack(spacing: Space.m) {
                Image(systemName: suggestion.isFree ? "character.cursor.ibeam" : (suggestion.recent ? "clock.arrow.circlepath" : "shippingbox"))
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

    private func submitSearch() {
        guard let suggestion = ShoppingSuggestions.best(query: query, catalog: catalog, recents: recents) else { return }
        Task { await add(suggestion) }
    }

    // MARK: Laden und Speichern

    private func load() async {
        guard let service else { return }
        permissions = await MaterialPermissions.load(model)
        lines = await service.lines(bauakteId: bauakte.id)
        recents = await service.recents()
        if !loaded {
            loaded = true
            floors = await FloorContext.load(model, bauakteId: bauakte.id).choices
            // Die Suche öffnet nicht mehr von selbst; sie erscheint erst beim Tippen auf das Suchfeld oder „Material hinzufügen“.
            // Nur die Screenshot-Szene zeigt sie geöffnet.
            if access.canRequest, focusEntry, shotScene == "bauakte-anforderung-suche" {
                try? await Task.sleep(for: .milliseconds(350))
                searching = true
            }
        }
        if access.canSee, let client = model.active?.client, let fresh = try? await client.materialRequests(bauakteId: bauakte.id) {
            await service.remember(fresh, bauakteId: bauakte.id)
            lines = await service.lines(bauakteId: bauakte.id, server: fresh)
        }
        if catalog == nil, access.canRequest, let store = model.active?.sync?.store {
            catalog = await OrderCatalogStore(store: store).load(using: model.active?.client)
        }
        await fillShotSample(service)
    }

    /// Screenshot-Modus: typische offene und angeforderte Positionen, zuletzt verwendetes Material.
    private func fillShotSample(_ service: ShoppingListService) async {
        guard let scene = shotScene, scene.hasPrefix("bauakte-anforderung") || scene == "bauakte-materialliste", access.canRequest else { return }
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
        if scene == "bauakte-anforderung-zeile", editing == nil {
            try? await Task.sleep(for: .milliseconds(400))
            editing = lines.first { $0.draft && $0.floor == "OG" } ?? lines.first(where: \.draft)
        }
    }

    /// Vorschlag übernehmen: neue offene Position bzw. Menge plus 1; die Suche bleibt aktiv für die nächste Position.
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
        query = ""
        added += 1
    }

    /// „Anfordern“: alle offenen Positionen in die Outbox; `true`, wenn alles geklappt hat.
    @discardableResult
    private func requestAll() async -> Bool {
        guard let service, drafts > 0 else { return true }
        requesting = true
        defer { requesting = false }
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
        toast = "\(line.description) von der Liste entfernt"
    }

    /// Materialliste als PDF (Vorschau mit Teilen und Drucken). Zuerst werden die eben erfassten Zeilen übertragen, sonst fehlen sie im PDF.
    private func openList() async {
        guard let client = model.active?.client else {
            toast = .warning("Die Materialliste gibt es nur mit Verbindung zum Server.")
            return
        }
        loadingPDF = true
        defer { loadingPDF = false }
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

/// Suche „Material suchen oder eingeben“ mit Vorschlägen; nur wer anfordern darf.
private struct MaterialSearch<Suggestions: View>: ViewModifier {
    let enabled: Bool
    @Binding var query: String
    @Binding var isPresented: Bool
    let submit: () -> Void
    @ViewBuilder let suggestions: () -> Suggestions

    func body(content: Content) -> some View {
        if enabled {
            content
                .searchable(text: $query, isPresented: $isPresented, placement: .navigationBarDrawer(displayMode: .always),
                            prompt: "Material suchen oder eingeben")
                .searchSuggestions { suggestions() }
                .onSubmit(of: .search, submit)
                .autocorrectionDisabled()
        } else {
            content
        }
    }
}

/// Menge direkt in der Zeile: Minus, Zahl, Plus in einer getönten Kapsel (Tippfläche je 44 pt hoch); für VoiceOver ein Regler.
private struct InlineQuantity: View {
    let line: ShoppingLine
    let change: (ShoppingLine) -> Void

    var body: some View {
        HStack(spacing: 0) {
            Button { step(-1) } label: {
                Image(systemName: "minus").frame(width: 36, height: Size.minTap).contentShape(Rectangle())
            }
            .disabled(line.quantity <= 1)
            Text(ShoppingQuantity.text(line.quantity))
                .font(Typo.bodyStrong.monospacedDigit())
                .frame(minWidth: 30)
                .contentTransition(.numericText())
            Button { step(1) } label: {
                Image(systemName: "plus").frame(width: 36, height: Size.minTap).contentShape(Rectangle())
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

/// Offene Position: gestrichelter Kreis, Material und darunter Geschoss und Notiz; Menge und Einheit rechtsbündig in der zweiten Zeile.
struct DraftLineRow: View {
    let line: ShoppingLine
    let change: (ShoppingLine) -> Void
    let edit: () -> Void

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            ShoppingStatusIcon(line: line)
                .frame(width: 28)
                .padding(.top, 2)
            VStack(alignment: .leading, spacing: 0) {
                Button(action: edit) {
                    Text(line.description)
                        .font(Typo.body)
                        .foregroundStyle(Theme.textPrimary)
                        .lineLimit(2)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityHint("Bearbeiten")
                HStack(spacing: Space.s) {
                    Button(action: edit) {
                        Text(line.metaText ?? "Ohne Geschoss")
                            .font(Typo.meta)
                            .foregroundStyle(Theme.textSecondary)
                            .lineLimit(1)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    InlineQuantity(line: line, change: change)
                    UnitMenu(line: line, change: change)
                }
            }
        }
        .padding(.top, Space.xs)
        .listRowInsets(EdgeInsets(top: Space.xxs, leading: Space.l, bottom: 0, trailing: Space.m))
        .accessibilityElement(children: .contain)
    }
}

/// Stand als Symbol: gestrichelter Kreis (offen, noch nicht angefordert), leerer Kreis (angefordert), Wagen (bestellt), grüner Haken
/// (geliefert), rotes Kreuz (abgelehnt).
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
        case .ordered: "cart.circle"
        case .delivered: "checkmark.circle.fill"
        case .rejected: "xmark.circle"
        }
    }

    private var tint: Color {
        switch line.group {
        case .open: Theme.accent
        case .requested: Theme.textTertiary
        case .ordered: Theme.warning
        case .delivered: Theme.success
        case .rejected: Theme.danger
        }
    }
}

/// Angeforderte Zeile wie in Erinnerungen: links der Kreis zum Abhaken (Farbe je Stand, Haptik), daneben das Material, darunter dezent
/// Geschoss, Artikelnummer, Bestellung und Notiz; die Menge rechtsbündig. Antippen öffnet die Bearbeitung.
struct ShoppingLineRow: View {
    let line: ShoppingLine
    let canTick: Bool
    let toggle: () -> Void
    let edit: () -> Void

    var body: some View {
        HStack(alignment: .center, spacing: Space.xs) {
            Button(action: toggle) {
                ShoppingStatusIcon(line: line)
                    .frame(width: Size.minTap, height: Size.minTap)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.borderless)
            // Nicht ausgrauen (Zeilen in einer Bestellung bleiben gut lesbar), nur nicht antippbar.
            .allowsHitTesting(canTick)
            .accessibilityLabel(line.isChecked ? "\(line.description) wieder öffnen" : "\(line.description) abhaken")
            .accessibilityValue(line.statusText)
            .sensoryFeedback(.success, trigger: line.isChecked) { _, checked in checked }
            Button(action: edit) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(line.description)
                            .font(Typo.body)
                            .foregroundStyle(line.isChecked ? Theme.textSecondary : Theme.textPrimary)
                            .strikethrough(line.isChecked, color: Theme.textTertiary)
                            .fixedSize(horizontal: false, vertical: true)
                        if let meta = line.metaText {
                            Text(meta).font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(2)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    Text(line.quantityText)
                        .font(Typo.subhead.monospacedDigit())
                        .foregroundStyle(Theme.textSecondary)
                        .multilineTextAlignment(.trailing)
                        .fixedSize()
                        .accessibilityIdentifier("shoppingQuantity")
                }
                .padding(.vertical, Space.xs)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .allowsHitTesting(canTick)
            if line.locked {
                Image(systemName: "lock.fill")
                    .font(.footnote)
                    .foregroundStyle(Theme.textTertiary)
                    .accessibilityLabel("In einer Bestellung, Änderungen nur durch das Büro")
            }
        }
        .listRowInsets(EdgeInsets(top: 0, leading: Space.xs, bottom: 0, trailing: Space.l))
        .accessibilityElement(children: .contain)
    }

    static func title(_ status: MaterialRequestStatus) -> String {
        ShoppingLine(description: "", status: status).statusText
    }

    static func symbol(_ status: MaterialRequestStatus) -> String {
        switch status {
        case .requested: "circle"
        case .fromStock: "shippingbox"
        case .ordered: "cart"
        case .delivered: "checkmark.circle"
        case .done: "checkmark"
        case .rejected: "xmark"
        }
    }
}

/// Position bearbeiten (kompaktes Blatt mit halber Höhe): Material, Menge mit Ziffernfeld und Stepper, Einheit, Geschoss, Termin, Notiz.
struct ShoppingLineEditor: View {
    @State var line: ShoppingLine
    let floors: [String]
    let canRemove: Bool
    let save: (ShoppingLine) -> Void
    let remove: () -> Void

    @Environment(\.dismiss) private var dismiss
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
                Section {
                    Toggle("Benötigt bis", isOn: $hasDate.animation())
                    if hasDate { DatePicker("Datum", selection: $date, displayedComponents: .date) }
                    TextField("Notiz (optional)", text: $note, axis: .vertical)
                        .lineLimit(1...4)
                }
                if canRemove {
                    Section {
                        Button("Position entfernen", role: .destructive) {
                            remove()
                            dismiss()
                        }
                    }
                }
            }
            .navigationTitle("Position")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Speichern") {
                        line.quantity = ShoppingQuantity.parse(quantity).flatMap { $0 > 0 ? $0 : nil } ?? line.quantity
                        line.setNote(floor: floor.isEmpty ? nil : floor, note: note)
                        line.neededBy = hasDate ? CalendarDay.string(date) : nil
                        save(line)
                        dismiss()
                    }
                    .disabled(!valid)
                    .accessibilityIdentifier("shoppingEditSave")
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
}
