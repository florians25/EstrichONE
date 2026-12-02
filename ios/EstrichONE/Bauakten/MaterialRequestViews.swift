import EstrichCore
import SwiftUI

/// Einkaufsliste der Bauakte: fortlaufende Liste statt einzelner Formulare. Zeilen schnell hinzufügen (Freitext, Return übernimmt,
/// oder Artikel suchen), Mengen mit Plus und Minus, abhaken (Auf Lager, Bestellt, Erhalten, Erledigt), Bemerkung je Zeile, wischen zum
/// Entfernen. Funktioniert offline (Outbox); Lager oder Bestellung entscheidet das Büro, Zeilen in einer Bestellung ändert nur das Büro.
struct ShoppingListSection: View {
    let bauakte: Bauakte
    var readOnly = false

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var permissions: Set<String> = []
    @State private var lines: [ShoppingLine] = []
    @State private var catalog: OrderCatalog?
    @State private var newText = ""
    @State private var searching = false
    @State private var editing: ShoppingLine?
    @State private var pdfURL: URL?
    @State private var loadingPDF = false
    @State private var toast: BannerMessage?
    @FocusState private var addFocused: Bool

    private var canRequest: Bool { !readOnly && (permissions.contains("materials.request") || permissions.contains("materials.manage")) }
    private var canManage: Bool { permissions.contains("materials.manage") }
    private var canSee: Bool { canRequest || permissions.contains("materials.read") }
    private var sorted: [ShoppingLine] { lines.sorted { ($0.sortRank, $0.description) < ($1.sortRank, $1.description) } }

    var body: some View {
        Group {
            if canSee {
                Section {
                    if canRequest {
                        HStack(spacing: Space.s) {
                            TextField("Material hinzufügen", text: $newText)
                                .focused($addFocused)
                                .submitLabel(.next)
                                .onSubmit { Task { await add(article: nil) } }
                                .frame(minHeight: 44)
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
                            Button {
                                Task { await add(article: nil) }
                            } label: {
                                Image(systemName: "plus.circle.fill").font(.title2).frame(width: 44, height: 44)
                            }
                            .buttonStyle(.borderless)
                            .disabled(newText.trimmingCharacters(in: .whitespaces).isEmpty)
                            .accessibilityLabel("Hinzufügen")
                        }
                    }
                    ForEach(sorted) { line in
                        ShoppingLineRow(line: line, editable: canRequest && (!line.locked || canManage), canTick: canRequest && (!line.locked || canManage)) { changed in
                            Task { await save(changed) }
                        } edit: {
                            editing = line
                        }
                        .swipeActions(edge: .trailing) {
                            if canRequest, !line.locked {
                                Button(role: .destructive) {
                                    Task { await remove(line) }
                                } label: {
                                    Label("Entfernen", systemImage: "trash")
                                }
                            }
                        }
                    }
                    if lines.isEmpty {
                        Text("Noch nichts auf der Liste. Tragen Sie oben ein, was auf der Baustelle gebraucht wird.")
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
                    Text("Materialbedarf")
                } footer: {
                    if canRequest {
                        Text("Lager oder Bestellung entscheidet das Büro. Zeilen in einer Bestellung ändert nur noch das Büro. Funktioniert auch ohne Verbindung.")
                    }
                }
                .id("materialSection")
            }
        }
        .task(id: model.active?.sync?.revision ?? 0) { await load() }
        .sheet(isPresented: $searching) {
            if let catalog {
                ArticleSearchView(catalog: catalog) { article in Task { await add(article: article) } }
            }
        }
        .sheet(item: $editing) { line in
            ShoppingLineEditor(line: line) { changed in Task { await save(changed) } }
        }
        .quickLookPreview($pdfURL)
        .toast($toast)
    }

    private func load() async {
        guard let store = model.active?.sync?.store else { return }
        permissions = await MyPermissions(store: store).cached()
        if permissions.isEmpty { permissions = await MyPermissions(store: store).load(using: model.active?.client) }
        let service = ShoppingListService(store: store)
        var server: [MaterialRequest]?
        if canSee, let client = model.active?.client, let fresh = try? await client.materialRequests(bauakteId: bauakte.id) {
            server = fresh
            await service.remember(fresh, bauakteId: bauakte.id)
        }
        lines = await service.lines(bauakteId: bauakte.id, server: server)
        if catalog == nil, canRequest { catalog = await OrderCatalogStore(store: store).load(using: model.active?.client) }
        if shotScene == "bauakte-anforderung", lines.isEmpty == false { addFocused = true }
    }

    private func add(article: OrderArticle?) async {
        let text = newText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard article != nil || !text.isEmpty else { return }
        let line = ShoppingLine(article: article, text: text)
        newText = ""
        await save(line)
        addFocused = true
    }

    private func save(_ line: ShoppingLine) async {
        guard let store = model.active?.sync?.store else { return }
        do {
            try await ShoppingListService(store: store).save(line, bauakteId: bauakte.id)
            model.active?.sync?.localChangeMade()
            lines = await ShoppingListService(store: store).lines(bauakteId: bauakte.id)
        } catch {
            toast = .error((error as? MaterialRequestError)?.message ?? "Die Zeile konnte nicht gespeichert werden.")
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

/// Artikelsuche (Bezeichnung, Artikelnummer, Lieferant); Antippen setzt den Artikel auf die Liste.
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
