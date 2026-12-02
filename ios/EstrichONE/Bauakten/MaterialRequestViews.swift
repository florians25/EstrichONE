import EstrichCore
import SwiftUI

/// Materialanforderungen der Bauakte mit Stand je Position und „Material anfordern“. Ob das Material aus dem Lager kommt oder bestellt
/// wird, entscheidet das Büro. Offline erfasste Anforderungen stehen mit „wird übertragen“ in der Liste. Die Materialliste gibt es als PDF.
struct MaterialRequestsSection: View {
    let bauakte: Bauakte
    var readOnly = false

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var permissions: Set<String> = []
    @State private var requests: [MaterialRequest] = []
    @State private var pending: [PendingMaterialRequest] = []
    @State private var offline = false
    @State private var requesting = false
    @State private var pdfURL: URL?
    @State private var loadingPDF = false
    @State private var toast: String?

    private var canRequest: Bool { !readOnly && (permissions.contains("materials.request") || permissions.contains("materials.manage")) }
    private var canSee: Bool { canRequest || permissions.contains("materials.read") }

    var body: some View {
        Group {
            if canSee {
                Section {
                    if canRequest {
                        Button {
                            requesting = true
                        } label: {
                            Label("Material anfordern", systemImage: "shippingbox")
                                .font(Typo.bodyStrong)
                        }
                        .accessibilityIdentifier("requestMaterialButton")
                    }
                    ForEach(pending) { request in
                        HStack(spacing: Space.m) {
                            Image(systemName: "arrow.triangle.2.circlepath").foregroundStyle(Theme.warning).accessibilityHidden(true)
                            VStack(alignment: .leading, spacing: Space.xxs) {
                                Text(request.summary).font(Typo.body).lineLimit(2)
                                Text(request.state == .problem ? "Übertragung fehlgeschlagen, siehe Synchronisation" : "Wird übertragen")
                                    .font(Typo.meta).foregroundStyle(request.state == .problem ? Theme.danger : Theme.textSecondary)
                            }
                        }
                        .accessibilityElement(children: .combine)
                    }
                    ForEach(requests) { request in
                        ForEach(request.lines) { line in
                            RequestLineRow(line: line, request: request)
                        }
                    }
                    if requests.isEmpty, pending.isEmpty {
                        Text(offline ? "Der Stand wird angezeigt, sobald eine Verbindung besteht." : "Noch kein Material angefordert.")
                            .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    }
                    if !requests.isEmpty {
                        Button {
                            Task { await openList() }
                        } label: {
                            Label(loadingPDF ? "Materialliste wird geladen" : "Materialliste (PDF)", systemImage: "doc.richtext")
                        }
                        .disabled(loadingPDF)
                        .accessibilityIdentifier("materialListButton")
                    }
                } header: {
                    Text("Material")
                } footer: {
                    if canRequest {
                        Text("Artikel und Mengen anfordern. Ob das Material aus dem Lager kommt oder bestellt wird, entscheidet das Büro.")
                    }
                }
                .id("materialSection")
            }
        }
        .task(id: model.active?.sync?.revision ?? 0) { await load() }
        .sheet(isPresented: $requesting) {
            RequestMaterialView(bauakte: bauakte) { message in
                toast = message
                Task { await load() }
            }
        }
        .quickLookPreview($pdfURL)
        .toast($toast)
        .task(id: shotScene) {
            if shotScene == "bauakte-anforderung", canRequest, !requesting { requesting = true }
        }
    }

    private func load() async {
        guard let store = model.active?.sync?.store else { return }
        permissions = await MyPermissions(store: store).cached()
        if permissions.isEmpty { permissions = await MyPermissions(store: store).load(using: model.active?.client) }
        pending = await MaterialRequestService(store: store).pending(bauakteId: bauakte.id)
        guard canSee, let client = model.active?.client else { return }
        do throws(APIError) {
            requests = try await client.materialRequests(bauakteId: bauakte.id)
            offline = false
        } catch {
            offline = error == .offline
        }
    }

    /// Materialliste als PDF (Vorschau mit Teilen und Drucken).
    private func openList() async {
        guard let client = model.active?.client else {
            toast = "Die Materialliste gibt es nur mit Verbindung zum Server."
            return
        }
        loadingPDF = true
        defer { loadingPDF = false }
        do throws(APIError) {
            let data = try await client.materialListPDF(bauakteId: bauakte.id)
            let url = FileManager.default.temporaryDirectory.appending(path: "Materialliste \(bauakte.number ?? bauakte.title).pdf")
            try? data.write(to: url)
            pdfURL = url
        } catch {
            toast = error.message
        }
    }
}

/// Angeforderte Position: Material, Menge, Stand und Quelle (Lager oder Bestellung).
struct RequestLineRow: View {
    let line: MaterialRequestLine
    let request: MaterialRequest

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xxs) {
            HStack(alignment: .firstTextBaseline) {
                Text(line.description).font(Typo.body)
                Spacer(minLength: Space.s)
                Text("\(MaterialRequestDraft.text(line.quantity)) \(line.unit)").font(Typo.bodyStrong.monospacedDigit())
            }
            HStack(alignment: .center) {
                RequestStatusChip(status: line.status)
                Text(line.sourceText ?? request.neededText).font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(2)
            }
            if let notes = line.notes {
                Text(notes).font(Typo.meta).foregroundStyle(Theme.textTertiary)
            }
        }
        .accessibilityElement(children: .combine)
    }
}

/// Stand als kleine Kapsel (immer mit Text).
struct RequestStatusChip: View {
    let status: MaterialRequestStatus

    var body: some View {
        Text(status.title)
            .font(Typo.labelStrong)
            .foregroundStyle(tint)
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background(soft, in: Capsule())
            .accessibilityLabel("Stand \(status.title)")
    }

    private var tint: Color {
        switch status {
        case .requested: Theme.accent
        case .ordered: Theme.warning
        case .fromStock, .delivered: Theme.success
        case .done: Theme.textSecondary
        case .rejected: Theme.danger
        }
    }

    private var soft: Color {
        switch status {
        case .requested: Theme.accentSoft
        case .ordered: Theme.warningSoft
        case .fromStock, .delivered: Theme.successSoft
        case .done: Theme.fill
        case .rejected: Theme.dangerSoft
        }
    }
}

/// „Material anfordern“: Artikel suchen, Mengen und Bemerkung je Position, benötigt bis, Bemerkung. Speichert immer zuerst auf dem
/// Gerät und überträgt über die Warteschlange (auch offline).
struct RequestMaterialView: View {
    let bauakte: Bauakte
    let done: (String) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @Environment(\.shotScene) private var shotScene
    @State private var catalog: OrderCatalog?
    @State private var draft = MaterialRequestDraft()
    @State private var hasDate = false
    @State private var date = Calendar.current.date(byAdding: .day, value: 2, to: Date()) ?? Date()
    @State private var searching = false
    @State private var error: String?
    @State private var busy = false

    var body: some View {
        NavigationStack {
            Form {
                if let error {
                    Section { Text(error).foregroundStyle(Theme.danger).font(Typo.subhead) }
                }
                Section {
                    ForEach($draft.lines) { $line in
                        VStack(alignment: .leading, spacing: Space.xs) {
                            if line.article == nil {
                                TextField("Bezeichnung", text: $line.description)
                            } else {
                                Text(line.description).font(Typo.bodyStrong)
                            }
                            HStack {
                                Text([line.article?.articleNumber.map { "Art.-Nr. \($0)" }, line.article?.sourceTitle].compactMap { $0 }.joined(separator: ", "))
                                    .font(Typo.meta).foregroundStyle(Theme.textSecondary)
                                Spacer()
                                TextField("Menge", text: $line.quantity)
                                    .keyboardType(.decimalPad)
                                    .multilineTextAlignment(.trailing)
                                    .frame(maxWidth: 90)
                                    .accessibilityLabel("Menge \(line.description)")
                                    .accessibilityIdentifier("requestQuantity")
                                Text(line.unit).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                            }
                            TextField("Bemerkung (optional)", text: $line.notes).font(Typo.subhead)
                        }
                    }
                    .onDelete { draft.lines.remove(atOffsets: $0) }
                    Button {
                        searching = true
                    } label: {
                        Label("Artikel suchen", systemImage: "magnifyingglass")
                    }
                    .disabled(catalog == nil)
                    .accessibilityIdentifier("requestSearchArticles")
                    if catalog?.allowFreeLines ?? true {
                        Button {
                            draft.lines.append(RequestLineDraft(article: nil, unit: "Stk"))
                        } label: {
                            Label("Freie Position", systemImage: "plus")
                        }
                    }
                } header: {
                    Text("Material und Mengen")
                } footer: {
                    Text(catalog.map { "\($0.sourceHint) Lager oder Bestellung entscheidet das Büro." }
                         ?? "Die Artikel stehen nach der ersten Verbindung zum Server bereit. Freie Positionen gehen immer.")
                }
                Section("Benötigt bis") {
                    Toggle("Termin angeben", isOn: $hasDate)
                    if hasDate {
                        DatePicker("Benötigt bis", selection: $date, in: Date()..., displayedComponents: .date)
                    }
                }
                Section("Bemerkung") {
                    TextField("z. B. für den 1. Bauabschnitt", text: $draft.notes, axis: .vertical)
                        .lineLimit(2...5)
                }
            }
            .navigationTitle("Material anfordern")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Anfordern") { Task { await save() } }
                        .disabled(busy)
                        .accessibilityIdentifier("requestSave")
                }
            }
            .disabled(busy)
            .sheet(isPresented: $searching) {
                if let catalog {
                    ArticleSearchView(catalog: catalog) { article in draft.add(article) }
                }
            }
        }
        .task { await loadCatalog() }
    }

    private func loadCatalog() async {
        guard let store = model.active?.sync?.store else { return }
        catalog = await OrderCatalogStore(store: store).load(using: model.active?.client)
        if shotScene != nil, let catalog, draft.lines.isEmpty {
            // Screenshot-Modus: typische Anforderung vorbelegt.
            for article in catalog.articles.prefix(3) { draft.add(article) }
            let amounts = ["60", "8", "2"]
            for index in draft.lines.indices { draft.lines[index].quantity = amounts[min(index, 2)] }
            if draft.lines.count > 2 { draft.lines[2].notes = "Breite 4 m" }
            hasDate = true
            draft.notes = "Für den 1. Bauabschnitt"
        }
    }

    private func save() async {
        draft.neededBy = hasDate ? date : nil
        guard let store = model.active?.sync?.store else { return }
        busy = true
        defer { busy = false }
        do throws(MaterialRequestError) {
            try await MaterialRequestService(store: store).record(draft, bauakteId: bauakte.id)
            model.active?.sync?.localChangeMade()
            done(draft.lines.count == 1 ? "Material angefordert (1 Position)" : "Material angefordert (\(draft.lines.count) Positionen)")
            dismiss()
        } catch {
            self.error = error.message
        }
    }
}

/// Artikelsuche (Bezeichnung, Artikelnummer, Lieferant); Antippen übernimmt den Artikel.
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
                            Image(systemName: "checkmark.circle.fill").foregroundStyle(Theme.success).accessibilityLabel("übernommen")
                        }
                    }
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
