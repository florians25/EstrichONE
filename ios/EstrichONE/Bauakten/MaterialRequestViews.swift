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
            .task(id: model.active?.sync?.revision ?? 0) { await load() }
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

/// Vollbild-Ansicht „Materialbedarf“ einer Bauakte (aus „Erfassen“, „Heute“ und der Bauakte), aufgebaut wie eine Einkaufsliste: oben eine
/// kompakte Eingabezeile (Material frei oder Artikelsuche, Menge mit Plus und Minus, Einheit als Menü, Hinzufügen oder Zeilenschaltung),
/// darunter die Zeilen gruppiert nach Stand. Kreis antippen oder nach rechts wischen hakt ab, nach links wischen entfernt, Antippen
/// öffnet die Bearbeitung, langes Drücken bietet jeden Stand. Die Tastatur öffnet sich nur mit `focusEntry` („Material anfordern“).
/// Funktioniert offline (Outbox); Lager oder Bestellung entscheidet das Büro, Zeilen in einer Bestellung ändert nur das Büro.
/// Mit Leserecht allein ohne Eingabe.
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
    @State private var draft = ShoppingDraft()
    @State private var quantityText = "1"
    @State private var searching = false
    @State private var editing: ShoppingLine?
    @State private var pdfURL: URL?
    @State private var loadingPDF = false
    @State private var toast: BannerMessage?
    @FocusState private var focus: EntryField?

    private enum EntryField: Hashable { case material, quantity }

    private var access: MaterialAccess {
        MaterialAccess(modules: model.active?.sync?.modules ?? .allOn, permissions: permissions, cancelled: bauakte.status == .cancelled)
    }

    private var subtitle: String {
        [bauakte.number, bauakte.title].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " ")
    }

    var body: some View {
        NavigationStack {
            List {
                if loaded, !access.canSee {
                    Section {
                        Text("Für den Materialbedarf fehlt Ihnen die Berechtigung. Bitte wenden Sie sich an das Büro.")
                            .foregroundStyle(Theme.textSecondary)
                    } header: {
                        Text(subtitle)
                    }
                } else {
                    if access.canRequest {
                        entry
                    } else {
                        // Baustelle als Kopfzeile, wie der Name einer Liste in Erinnerungen.
                        Section {} header: { Text(subtitle) }
                    }
                    sections
                }
            }
            .listStyle(.insetGrouped)
            .listSectionSpacing(.compact)
            .scrollDismissesKeyboard(.interactively)
            .navigationTitle("Materialbedarf")
            .navigationBarTitleDisplayMode(.large)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    Button {
                        Task { await openList() }
                    } label: {
                        if loadingPDF {
                            ProgressView()
                        } else {
                            Label("Materialliste (PDF)", systemImage: "doc.richtext")
                        }
                    }
                    .disabled(lines.isEmpty || loadingPDF)
                    .accessibilityIdentifier("materialListButton")
                }
                ToolbarItem(placement: .confirmationAction) { Button("Fertig", action: close).accessibilityIdentifier("materialDone") }
                ToolbarItemGroup(placement: .keyboard) {
                    Spacer()
                    Button("Tastatur ausblenden", systemImage: "keyboard.chevron.compact.down") { focus = nil }
                }
            }
            .task(id: model.active?.sync?.revision ?? 0) { await load() }
            .sheet(isPresented: $searching) {
                if let catalog {
                    ArticleSearchView(catalog: catalog) { article in
                        draft.pick(article)
                        quantityText = ShoppingQuantity.text(draft.quantity)
                        searching = false
                    }
                }
            }
            .sheet(item: $editing) { line in
                ShoppingLineEditor(line: line) { changed in Task { await save(changed) } }
                    .presentationDetents([.medium, .large])
            }
            .quickLookPreview($pdfURL)
            .toast($toast)
        }
        .accessibilityIdentifier("materialRequestScreen")
    }

    /// Eingabezeile: Material (frei oder Suche), darunter Menge, Einheit und Hinzufügen in einer Zeile.
    private var entry: some View {
        Section {
            HStack(spacing: Space.m) {
                Image(systemName: "plus.circle.fill")
                    .font(.title2)
                    .foregroundStyle(draft.canAdd ? Theme.accent : Theme.textTertiary)
                    .accessibilityHidden(true)
                TextField("Material", text: Binding(get: { draft.text }, set: { draft.setText($0) }), prompt: Text("Neues Material"))
                    .focused($focus, equals: .material)
                    .submitLabel(.done)
                    .onSubmit { Task { await add() } }
                    .frame(minHeight: Size.minTap)
                    .accessibilityIdentifier("shoppingAdd")
                if catalog != nil {
                    Button {
                        searching = true
                    } label: {
                        Image(systemName: "magnifyingglass").frame(width: Size.minTap, height: Size.minTap)
                    }
                    .buttonStyle(.borderless)
                    .accessibilityLabel("Artikel suchen")
                    .accessibilityIdentifier("shoppingSearch")
                }
            }
            HStack(spacing: Space.s) {
                QuantityStepper(text: $quantityText, canDecrease: draft.quantity > 1, focus: $focus, field: .quantity) { delta in
                    draft.step(delta)
                    quantityText = ShoppingQuantity.text(draft.quantity)
                }
                .onChange(of: quantityText) { _, value in draft.setQuantity(value) }
                Menu {
                    Picker("Einheit", selection: $draft.unit) {
                        ForEach(unitChoices, id: \.self) { Text($0).tag($0) }
                    }
                } label: {
                    HStack(spacing: 4) {
                        Text(draft.unit).monospacedDigit()
                        Image(systemName: "chevron.up.chevron.down").imageScale(.small)
                    }
                    .font(Typo.subhead)
                    .padding(.horizontal, Space.m)
                    .frame(minHeight: 32)
                    .background(Theme.fill, in: Capsule())
                    .frame(minHeight: Size.minTap)
                    .contentShape(Rectangle())
                }
                .accessibilityLabel("Einheit \(draft.unit)")
                .accessibilityIdentifier("shoppingUnit")
                Spacer(minLength: 0)
                Button {
                    Task { await add() }
                } label: {
                    Text("Hinzufügen")
                }
                .estrichButton(.primary)
                .disabled(!draft.canAdd)
                .accessibilityIdentifier("shoppingAddButton")
            }
            .buttonStyle(.borderless)
        } header: {
            Text(subtitle)
        } footer: {
            Text("Wird auch ohne Verbindung gespeichert und später übertragen.")
        }
    }

    /// Einheit aus dem Artikel bleibt wählbar, auch wenn sie nicht in der Standardliste steht.
    private var unitChoices: [String] {
        ShoppingDraft.units.contains(draft.unit) ? ShoppingDraft.units : [draft.unit] + ShoppingDraft.units
    }

    @ViewBuilder
    private var sections: some View {
        let groups = ShoppingOverview.sections(lines)
        if lines.isEmpty {
            Section {
                VStack(spacing: Space.xs) {
                    Image(systemName: "cart").font(.title2).foregroundStyle(Theme.textTertiary).accessibilityHidden(true)
                    Text("Noch nichts angefordert").font(Typo.bodyStrong)
                    if access.canRequest {
                        Text("Tragen Sie oben ein, was auf der Baustelle gebraucht wird.")
                            .font(Typo.subhead).foregroundStyle(Theme.textSecondary).multilineTextAlignment(.center)
                    }
                }
                .frame(maxWidth: .infinity)
                .padding(.vertical, Space.m)
            }
        }
        ForEach(groups) { group in
            Section {
                ForEach(group.lines) { line in
                    row(line)
                }
            } header: {
                Text(group.title)
            } footer: {
                if group.id == groups.last?.id {
                    Text(access.canRequest ? "Lager oder Bestellung entscheidet das Büro." : "Nur Ansicht. Anfordern dürfen Sie in dieser Bauakte nicht.")
                }
            }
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

    private func load() async {
        guard let store = model.active?.sync?.store else { return }
        permissions = await MaterialPermissions.load(model)
        let service = ShoppingListService(store: store)
        lines = await service.lines(bauakteId: bauakte.id)
        if !loaded {
            loaded = true
            // Tastatur nur beim Öffnen über „Material anfordern“; „Alle anzeigen“ zeigt die Liste frei.
            if access.canRequest, focusEntry {
                try? await Task.sleep(for: .milliseconds(350))
                focus = .material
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
        guard shotScene == "bauakte-anforderung" || shotScene == "bauakte-materialliste", lines.isEmpty, access.canRequest else { return }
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
        focus = .material
    }

    @discardableResult
    private func save(_ line: ShoppingLine) async -> Bool {
        guard let store = model.active?.sync?.store else { return false }
        do {
            try await ShoppingListService(store: store).save(line, bauakteId: bauakte.id)
            model.active?.sync?.localChangeMade()
            let updated = await ShoppingListService(store: store).lines(bauakteId: bauakte.id)
            withAnimation { lines = updated }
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
        withAnimation { lines.removeAll { $0.id == line.id } }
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

/// Menge kompakt: Minus, Zahl (eintippbar), Plus in einer getönten Kapsel; jede Taste 44 pt breit und hoch.
private struct QuantityStepper<Field: Hashable>: View {
    @Binding var text: String
    let canDecrease: Bool
    var focus: FocusState<Field?>.Binding
    let field: Field
    let step: (Double) -> Void

    var body: some View {
        HStack(spacing: 0) {
            Button { step(-1) } label: {
                Image(systemName: "minus").frame(width: 36, height: Size.minTap).contentShape(Rectangle())
            }
            .disabled(!canDecrease)
            .accessibilityLabel("Weniger")
            TextField("Menge", text: $text)
                .keyboardType(.decimalPad)
                .multilineTextAlignment(.center)
                .font(Typo.bodyStrong.monospacedDigit())
                .focused(focus, equals: field)
                .frame(width: 44)
                .accessibilityIdentifier("shoppingQuantityInput")
            Button { step(1) } label: {
                Image(systemName: "plus").frame(width: 36, height: Size.minTap).contentShape(Rectangle())
            }
            .accessibilityLabel("Mehr")
        }
        .font(.body.weight(SymbolWeight.control))
        .background(Theme.fill, in: Capsule().inset(by: 6))
    }
}

/// Stand als Symbol: leerer Kreis (offen), Wagen (bestellt), grüner Haken (erledigt), rotes Kreuz (abgelehnt).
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
        case .open: "circle"
        case .ordered: "cart.circle"
        case .done: "checkmark.circle.fill"
        case .rejected: "xmark.circle"
        }
    }

    private var tint: Color {
        switch line.group {
        case .open: Theme.textTertiary
        case .ordered: Theme.warning
        case .done: Theme.success
        case .rejected: Theme.danger
        }
    }
}

/// Zeile wie in einer Einkaufsliste: links der Kreis zum Abhaken (Farbe je Stand), daneben das Material fett, darunter Menge und
/// Einheit, ganz unten dezent Artikelnummer, Bestellung und Bemerkung. Antippen öffnet die Bearbeitung.
struct ShoppingLineRow: View {
    let line: ShoppingLine
    let canTick: Bool
    let toggle: () -> Void
    let edit: () -> Void

    var body: some View {
        HStack(alignment: .center, spacing: Space.s) {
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
                VStack(alignment: .leading, spacing: 2) {
                    Text(line.description)
                        .font(Typo.bodyStrong)
                        .foregroundStyle(line.isChecked ? Theme.textSecondary : Theme.textPrimary)
                        .strikethrough(line.isChecked, color: Theme.textTertiary)
                        .fixedSize(horizontal: false, vertical: true)
                    Text(line.quantityText)
                        .font(Typo.subhead.monospacedDigit())
                        .foregroundStyle(Theme.textSecondary)
                        .accessibilityIdentifier("shoppingQuantity")
                    if let meta = line.metaText {
                        Text(meta).font(Typo.meta).foregroundStyle(Theme.textTertiary).lineLimit(2)
                    }
                }
                .padding(.vertical, Space.xxs)
                .frame(maxWidth: .infinity, alignment: .leading)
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
        .listRowInsets(EdgeInsets(top: Space.xxs, leading: Space.xs, bottom: Space.xxs, trailing: Space.l))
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
