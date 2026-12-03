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
/// die Vollbild-Ansicht `MaterialRequestScreen`. Nur mit Modul „Bestellungen“ und Recht; mit Leserecht allein nur zum Ansehen.
struct MaterialSummarySection: View {
    let bauakte: Bauakte
    let open: () -> Void

    @Environment(AppModel.self) private var model
    @State private var permissions: Set<String> = []
    @State private var lines: [ShoppingLine] = []

    private var access: MaterialAccess {
        MaterialAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions, cancelled: bauakte.status == .cancelled)
    }

    var body: some View {
        Group {
            if access.canSee {
                Section {
                    Button(action: open) {
                        HStack(spacing: Space.m) {
                            Image(systemName: "shippingbox")
                                .font(.title3)
                                .foregroundStyle(Theme.accent)
                                .frame(width: 28)
                                .accessibilityHidden(true)
                            VStack(alignment: .leading, spacing: 2) {
                                Text(access.offersRequest ? "Material anfordern" : "Materialbedarf ansehen")
                                    .font(Typo.bodyStrong).foregroundStyle(Theme.accent)
                                Text(ShoppingOverview.summary(lines)).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                            }
                            Spacer(minLength: 0)
                            Chevron()
                        }
                        .frame(minHeight: Size.minTap)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("materialRequestOpen")
                    let openLines = ShoppingOverview.open(lines)
                    ForEach(openLines.prefix(3)) { line in
                        Button(action: open) {
                            HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(line.description).font(Typo.body).foregroundStyle(Theme.textPrimary).lineLimit(1)
                                    Text([line.statusText, line.pending ? "wird übertragen" : nil].compactMap { $0 }.joined(separator: ", "))
                                        .font(Typo.meta).foregroundStyle(Theme.textSecondary)
                                }
                                Spacer(minLength: Space.s)
                                Text("\(ShoppingQuantity.text(line.quantity)) \(line.unit)")
                                    .font(Typo.bodyStrong.monospacedDigit()).foregroundStyle(Theme.textPrimary)
                            }
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                    }
                    if openLines.count > 3 {
                        Button("Alle anzeigen (\(lines.count))", action: open)
                            .frame(minHeight: Size.minTap)
                    }
                } header: {
                    HStack {
                        Text("Materialbedarf")
                        Spacer()
                        if !lines.isEmpty {
                            Button("Alle anzeigen", action: open)
                                .font(Typo.subhead)
                                .textCase(nil)
                                .accessibilityIdentifier("materialShowAll")
                        }
                    }
                }
                .id("materialSection")
            }
        }
        .task(id: model.active?.sync?.revision ?? 0) { await load() }
    }

    private func load() async {
        guard let store = model.active?.sync?.store else { return }
        permissions = await MaterialPermissions.load(model)
        let service = ShoppingListService(store: store)
        lines = await service.lines(bauakteId: bauakte.id)
        guard access.canSee, let client = model.active?.client, let fresh = try? await client.materialRequests(bauakteId: bauakte.id) else { return }
        await service.remember(fresh, bauakteId: bauakte.id)
        lines = await service.lines(bauakteId: bauakte.id, server: fresh)
    }
}

/// Vollbild-Ansicht „Materialbedarf“ einer Bauakte (aus „Erfassen“, „Heute“ und der Bauakte): oben die Eingabe, sofort bereit
/// (Material frei oder Artikelsuche, Menge mit Plus und Minus, Einheit, Hinzufügen), darunter alle Zeilen mit Stand. Zeilen abhaken
/// (Auf Lager, Bestellt, Erhalten, Erledigt), Bemerkung je Zeile, wischen zum Entfernen. Funktioniert offline (Outbox); Lager oder
/// Bestellung entscheidet das Büro, Zeilen in einer Bestellung ändert nur das Büro. Mit Leserecht allein ohne Eingabe.
struct MaterialRequestScreen: View {
    let bauakte: Bauakte
    let close: () -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var permissions: Set<String> = []
    @State private var loaded = false
    @State private var lines: [ShoppingLine] = []
    @State private var catalog: OrderCatalog?
    @State private var draft = ShoppingDraft()
    @State private var quantityText = "1"
    @State private var searching = false
    @State private var editing: ShoppingLine?
    @State private var pdfURL: URL?
    @State private var loadingPDF = false
    @State private var toast: BannerMessage?
    @FocusState private var addFocused: Bool

    private var access: MaterialAccess {
        MaterialAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions, cancelled: bauakte.status == .cancelled)
    }

    private var sorted: [ShoppingLine] { lines.sorted { ($0.sortRank, $0.description) < ($1.sortRank, $1.description) } }

    var body: some View {
        NavigationStack {
            List {
                Section {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(bauakte.title).font(Typo.headline).foregroundStyle(Theme.textPrimary)
                        let subtitle = [bauakte.number, bauakte.addressLine].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: ", ")
                        if !subtitle.isEmpty {
                            Text(subtitle).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                        }
                    }
                    .accessibilityElement(children: .combine)
                }
                if loaded, !access.canSee {
                    Section {
                        Text("Für den Materialbedarf fehlt Ihnen die Berechtigung. Bitte wenden Sie sich an das Büro.")
                            .foregroundStyle(Theme.textSecondary)
                    }
                } else {
                    if access.canRequest { entry }
                    linesSection
                }
            }
            .listStyle(.insetGrouped)
            .listSectionSpacing(.compact)
            .navigationTitle("Materialbedarf")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig", action: close).accessibilityIdentifier("materialDone") } }
            .task(id: model.active?.sync?.revision ?? 0) { await load() }
            .sheet(isPresented: $searching) {
                if let catalog {
                    ArticleSearchView(catalog: catalog) { article in
                        draft.pick(article)
                        quantityText = ShoppingQuantity.text(draft.quantity)
                        searching = false
                        addFocused = true
                    }
                }
            }
            .sheet(item: $editing) { line in
                ShoppingLineEditor(line: line) { changed in Task { await save(changed) } }
            }
            .quickLookPreview($pdfURL)
            .toast($toast)
        }
        .accessibilityIdentifier("materialRequestScreen")
    }

    /// Eingabe „Material anfordern“: Feld sofort fokussiert, Artikelsuche, Menge mit Plus und Minus, Einheit, Hinzufügen.
    private var entry: some View {
        Section {
            HStack(spacing: Space.s) {
                TextField("Material", text: Binding(get: { draft.text }, set: { draft.setText($0) }), prompt: Text("z. B. Randdämmstreifen"))
                    .focused($addFocused)
                    .submitLabel(.done)
                    .onSubmit { Task { await add() } }
                    .frame(minHeight: Size.minTap)
                    .accessibilityIdentifier("shoppingAdd")
                Button {
                    searching = true
                } label: {
                    Image(systemName: "magnifyingglass").frame(width: 44, height: 44)
                }
                .buttonStyle(.borderless)
                .disabled(catalog == nil)
                .accessibilityLabel("Artikel suchen")
                .accessibilityIdentifier("shoppingSearch")
            }
            HStack(spacing: Space.s) {
                Text("Menge").foregroundStyle(Theme.textSecondary)
                Spacer(minLength: 0)
                Button {
                    draft.step(-1)
                    quantityText = ShoppingQuantity.text(draft.quantity)
                } label: {
                    Image(systemName: "minus").frame(width: 44, height: 44)
                }
                .disabled(draft.quantity <= 1)
                .accessibilityLabel("Weniger")
                TextField("Menge", text: $quantityText)
                    .keyboardType(.decimalPad)
                    .multilineTextAlignment(.center)
                    .font(Typo.bodyStrong.monospacedDigit())
                    .frame(width: 64)
                    .onChange(of: quantityText) { _, value in draft.setQuantity(value) }
                    .accessibilityIdentifier("shoppingQuantityInput")
                Button {
                    draft.step(1)
                    quantityText = ShoppingQuantity.text(draft.quantity)
                } label: {
                    Image(systemName: "plus").frame(width: 44, height: 44)
                }
                .accessibilityLabel("Mehr")
            }
            .buttonStyle(.borderless)
            HStack(spacing: Space.s) {
                Text("Einheit").foregroundStyle(Theme.textSecondary)
                Spacer(minLength: 0)
                TextField("Einheit", text: $draft.unit)
                    .multilineTextAlignment(.trailing)
                    .frame(maxWidth: 110)
                Menu {
                    ForEach(ShoppingDraft.units, id: \.self) { unit in
                        Button(unit) { draft.unit = unit }
                    }
                } label: {
                    Image(systemName: "chevron.up.chevron.down").frame(width: 44, height: 44)
                }
                .accessibilityLabel("Einheit wählen")
            }
            Button {
                Task { await add() }
            } label: {
                Label("Hinzufügen", systemImage: "plus.circle.fill")
            }
            .estrichButton(.primary, size: .regular, fullWidth: true)
            .disabled(!draft.canAdd)
            .listRowBackground(Color.clear)
            .listRowInsets(EdgeInsets(top: Space.xs, leading: 0, bottom: Space.xs, trailing: 0))
            .accessibilityIdentifier("shoppingAddButton")
        } header: {
            Text("Material anfordern")
        } footer: {
            Text("Wird auf dem Gerät gespeichert und übertragen, sobald eine Verbindung besteht.")
        }
    }

    private var linesSection: some View {
        Section {
            ForEach(sorted) { line in
                let editable = access.canRequest && (!line.locked || access.canManage)
                ShoppingLineRow(line: line, editable: editable, canTick: editable) { changed in
                    Task { await save(changed) }
                } edit: {
                    editing = line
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
            }
            if lines.isEmpty {
                Text(access.canRequest ? "Noch nichts angefordert. Tragen Sie oben ein, was auf der Baustelle gebraucht wird." : "Noch nichts angefordert.")
                    .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            } else {
                Button {
                    Task { await openList() }
                } label: {
                    Label(loadingPDF ? "Materialliste wird geladen" : "Materialliste (PDF)", systemImage: "doc.richtext")
                        .frame(minHeight: 44)
                }
                .disabled(loadingPDF)
                .accessibilityIdentifier("materialListButton")
            }
        } header: {
            Text(lines.isEmpty ? "Angefordert" : "Angefordert (\(lines.count))")
        } footer: {
            Text(access.canRequest ? "Lager oder Bestellung entscheidet das Büro. Zeilen in einer Bestellung ändert nur noch das Büro."
                                   : "Nur Ansicht. Anfordern dürfen Sie in dieser Bauakte nicht.")
        }
        .id("materialSection")
    }

    private func load() async {
        guard let store = model.active?.sync?.store else { return }
        permissions = await MaterialPermissions.load(model)
        let service = ShoppingListService(store: store)
        lines = await service.lines(bauakteId: bauakte.id)
        if !loaded {
            loaded = true
            if access.canRequest {
                try? await Task.sleep(for: .milliseconds(350))
                addFocused = true
            }
        }
        if access.canSee, let client = model.active?.client, let fresh = try? await client.materialRequests(bauakteId: bauakte.id) {
            await service.remember(fresh, bauakteId: bauakte.id)
            lines = await service.lines(bauakteId: bauakte.id, server: fresh)
        }
        if catalog == nil, access.canRequest { catalog = await OrderCatalogStore(store: store).load(using: model.active?.client) }
        await fillShotSample(service)
    }

    /// Screenshot-Modus: typische Zeilen, damit die Ansicht nicht leer ist.
    private func fillShotSample(_ service: ShoppingListService) async {
        guard shotScene == "bauakte-anforderung", lines.isEmpty, access.canRequest else { return }
        for line in [ShoppingLine(description: "Kantenschutz", quantity: 4), ShoppingLine(description: "Estrichzusatz", quantity: 2, unit: "Eimer"),
                     ShoppingLine(description: "PE-Folie", quantity: 2, unit: "Rolle", status: .fromStock)] {
            try? await service.save(line, bauakteId: bauakte.id)
        }
        lines = await service.lines(bauakteId: bauakte.id)
    }

    private func add() async {
        guard let line = draft.line else { return }
        if await save(line) {
            draft = draft.cleared()
            quantityText = ShoppingQuantity.text(draft.quantity)
        }
        addFocused = true
    }

    @discardableResult
    private func save(_ line: ShoppingLine) async -> Bool {
        guard let store = model.active?.sync?.store else { return false }
        do {
            try await ShoppingListService(store: store).save(line, bauakteId: bauakte.id)
            model.active?.sync?.localChangeMade()
            lines = await ShoppingListService(store: store).lines(bauakteId: bauakte.id)
            return true
        } catch {
            toast = .error((error as? MaterialRequestError)?.message ?? "Die Zeile konnte nicht gespeichert werden.")
            return false
        }
    }

    private func remove(_ line: ShoppingLine) async {
        guard let store = model.active?.sync?.store else { return }
        try? await ShoppingListService(store: store).delete(line.id)
        model.active?.sync?.localChangeMade()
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
            }
        } catch {
            toast = .error(error.message)
        }
    }
}

/// Zeile: Häkchen-Menü für den Stand, Material, Menge mit Plus und Minus (große Tippflächen), Antippen öffnet die Bearbeitung.
struct ShoppingLineRow: View {
    let line: ShoppingLine
    let editable: Bool
    let canTick: Bool
    let change: (ShoppingLine) -> Void
    let edit: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(alignment: .center, spacing: Space.s) {
                Menu {
                    ForEach([MaterialRequestStatus.requested, .fromStock, .ordered, .delivered, .done], id: \.self) { status in
                        Button {
                            var changed = line
                            changed.status = status
                            change(changed)
                        } label: {
                            Label(Self.title(status), systemImage: status == line.status ? "checkmark" : Self.symbol(status))
                        }
                    }
                } label: {
                    Image(systemName: line.isChecked ? "checkmark.circle.fill" : line.status == .ordered ? "cart.circle" : "circle")
                        .font(.title2)
                        .foregroundStyle(line.isChecked ? Theme.success : line.status == .ordered ? Theme.warning : Theme.textTertiary)
                        .frame(width: 44, height: 44)
                }
                .disabled(!canTick)
                .accessibilityLabel("Stand \(line.statusText), ändern")
                Button(action: edit) {
                    VStack(alignment: .leading, spacing: Space.xxs) {
                        Text(line.description).font(Typo.body).strikethrough(line.isChecked).foregroundStyle(Theme.textPrimary)
                        Text([line.statusText, line.articleNumber.map { "Art.-Nr. \($0)" }, line.notes.isEmpty ? nil : line.notes,
                              line.pending ? "wird übertragen" : nil].compactMap { $0 }.joined(separator: ", "))
                            .font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(2)
                        if line.locked, let number = line.orderNumber {
                            Label("In Bestellung \(number). Änderungen nur durch das Büro.", systemImage: "lock")
                                .font(Typo.meta).foregroundStyle(Theme.textTertiary)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .disabled(!editable)
                HStack(spacing: 0) {
                    Button {
                        var changed = line
                        changed.step(-1)
                        change(changed)
                    } label: {
                        Image(systemName: "minus").frame(width: 40, height: 44)
                    }
                    .disabled(!editable || line.quantity <= 1)
                    .accessibilityLabel("Weniger \(line.description)")
                    Text("\(ShoppingQuantity.text(line.quantity)) \(line.unit)")
                        .font(Typo.bodyStrong.monospacedDigit())
                        .frame(minWidth: 64)
                        .accessibilityIdentifier("shoppingQuantity")
                    Button {
                        var changed = line
                        changed.step(1)
                        change(changed)
                    } label: {
                        Image(systemName: "plus").frame(width: 40, height: 44)
                    }
                    .disabled(!editable)
                    .accessibilityLabel("Mehr \(line.description)")
                }
                .buttonStyle(.borderless)
            }
        }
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

/// Zeile bearbeiten: Material, Menge, Einheit, benötigt bis, Bemerkung.
struct ShoppingLineEditor: View {
    @State var line: ShoppingLine
    let save: (ShoppingLine) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var quantity = ""
    @State private var hasDate = false
    @State private var date = Date()

    var body: some View {
        NavigationStack {
            Form {
                Section("Material") {
                    TextField("Bezeichnung", text: $line.description)
                    if let number = line.articleNumber { LabeledContent("Artikelnummer", value: number) }
                }
                Section("Menge") {
                    HStack {
                        TextField("Menge", text: $quantity).keyboardType(.decimalPad)
                        TextField("Einheit", text: $line.unit).frame(maxWidth: 110)
                    }
                }
                Section("Benötigt bis") {
                    Toggle("Termin angeben", isOn: $hasDate)
                    if hasDate { DatePicker("Benötigt bis", selection: $date, displayedComponents: .date) }
                }
                Section("Bemerkung") {
                    TextField("z. B. Breite 4 m", text: $line.notes, axis: .vertical).lineLimit(1...4)
                }
            }
            .navigationTitle("Zeile bearbeiten")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Speichern") {
                        line.quantity = ShoppingQuantity.parse(quantity) ?? line.quantity
                        line.neededBy = hasDate ? CalendarDay.string(date) : nil
                        save(line)
                        dismiss()
                    }
                }
            }
            .onAppear {
                quantity = ShoppingQuantity.text(line.quantity)
                if let needed = line.neededBy, let day = CalendarDay.date(needed) {
                    hasDate = true
                    date = day
                }
            }
        }
    }
}

/// Artikelsuche (Bezeichnung, Artikelnummer, Lieferant); Antippen übernimmt den Artikel in die Eingabe.
struct ArticleSearchView: View {
    let catalog: OrderCatalog
    let pick: (OrderArticle) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var text = ""
    @State private var picked: Set<UUID> = []

    var body: some View {
        NavigationStack {
            List(catalog.search(text)) { article in
                Button {
                    pick(article)
                    picked.insert(article.id)
                } label: {
                    HStack {
                        VStack(alignment: .leading, spacing: Space.xxs) {
                            Text(article.name).font(Typo.body)
                            Text([article.articleNumber.map { "Art.-Nr. \($0)" }, "je \(article.unit)", article.supplierName, article.sourceTitle]
                                .compactMap { $0 }.joined(separator: ", "))
                                .font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        }
                        Spacer()
                        if picked.contains(article.id) {
                            Image(systemName: "checkmark.circle.fill").foregroundStyle(Theme.success).accessibilityLabel("auf der Liste")
                        }
                    }
                    .frame(minHeight: 44)
                }
                .buttonStyle(.plain)
            }
            .overlay {
                if catalog.search(text).isEmpty {
                    ContentUnavailableView("Keine Artikel gefunden", systemImage: "magnifyingglass",
                                           description: Text("Suchen Sie nach Bezeichnung, Artikelnummer oder Lieferant."))
                }
            }
            .searchable(text: $text, placement: .navigationBarDrawer(displayMode: .always), prompt: "Bezeichnung, Artikelnummer, Lieferant")
            .navigationTitle("Artikel suchen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Fertig") { dismiss() } } }
        }
    }
}
