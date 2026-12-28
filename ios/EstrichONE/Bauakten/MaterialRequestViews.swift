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

/// Vollbild-Ansicht „Material“ einer Bauakte (aus „Heute“, „Erfassen“ und der Bauakte) mit zwei Reitern.
/// „Anfordern“: häufig gebrauchtes Material als Kacheln (ein Tipp legt es auf die Liste, jeder weitere erhöht die Menge), darüber die Suche
/// für alles andere, darunter „Ihre Liste“ mit Menge und Einheit, einmal Lieferart und Termin für alle Positionen und unten der große
/// Knopf „Anfordern“ (Outbox, auch ohne Verbindung). „Letzte Anforderung übernehmen“ füllt die Liste mit den Positionen vom letzten Mal.
/// „Stand“: angeforderte Positionen nach Stand, mit „Erhalten“ in der Zeile. Antippen öffnet die Bearbeitung, wischen und langes Drücken
/// bieten die übrigen Aktionen. Lager oder Bestellung entscheidet das Büro; mit Leserecht allein nur der Stand.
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
                .navigationTitle("Material")
                .navigationBarTitleDisplayMode(.inline)
                .toolbar { toolbar }
                .safeAreaInset(edge: .bottom) { sendBar }
                .task(id: model.active?.sync?.revision ?? 0) { await load() }
                .largeSheet(item: $editing) { line in
                    ShoppingLineEditor(line: line, bauakteId: bauakte.id, floors: floors, canRemove: access.canRequest && (line.draft || !line.locked),
                                       canEdit: access.canRequest && (line.draft || !line.locked || access.canManage),
                                       requestAgain: access.canRequest && !line.draft ? { () -> Void in Task { await requestAgain(line) } } : nil) { changed in
                        Task { await save(changed) }
                    } remove: {
                        Task { await remove(line) }
                    }
                    .fullEditSheet()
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
                    quickSection
                    draftSection
                    optionsSection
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

    /// Die acht naheliegendsten Artikel: häufig auf dieser Baustelle, zuletzt verwendet, dann der Materialstamm.
    private var quickItems: [ShoppingSuggestion] {
        ShoppingSuggestions.list(query: "", catalog: catalog, recents: recents, frequent: ShoppingSuggestions.frequent(lines), limit: 8)
    }

    @ViewBuilder
    private var quickSection: some View {
        let items = quickItems
        let last = draftLines.isEmpty ? ShoppingOverview.lastRequest(lines) : []
        Section {
            if !items.isEmpty {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 150), spacing: Space.s)], spacing: Space.s) {
                    ForEach(items) { quickTile($0) }
                }
                .listRowBackground(Color.clear)
                // Die Liste schneidet die Ecken des Abschnitts rund ab: Kacheln mit gleicher Rundung und etwas Abstand, damit
                // Rand und Ecken der äußeren Kacheln ganz bleiben.
                .listRowInsets(EdgeInsets(top: 3, leading: 3, bottom: 3, trailing: 3))
                .listRowSeparator(.hidden)
            } else {
                Button { searching = true } label: {
                    Label("Material suchen oder eingeben", systemImage: "magnifyingglass")
                        .frame(maxWidth: .infinity, minHeight: Size.minTap, alignment: .leading)
                }
                .accessibilityIdentifier("shoppingEmptyAdd")
            }
        } header: {
            Text("Was wird gebraucht?")
        }
        Section {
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
            Picker(selection: $floor) {
                Text("Ohne Angabe").tag("")
                ForEach(floors, id: \.self) { Text($0).tag($0) }
            } label: {
                Label("Geschoss", systemImage: "square.3.layers.3d")
            }
            .pickerStyle(.menu)
            .accessibilityIdentifier("shoppingFloor")
        } footer: {
            Text("Das Geschoss gilt für neue Positionen.")
        }
    }

    /// Kachel: Bezeichnung und Einheit; auf der Liste mit Menge und grünem Rand.
    private func quickTile(_ item: ShoppingSuggestion) -> some View {
        let wanted = FloorChoice.normalize(floor)
        let present = lines.first { $0.draft && item.matches($0) && $0.unit == item.unit && $0.floor == wanted }
        let shape = RoundedRectangle(cornerRadius: Radius.xl, style: .continuous)
        return Button {
            Task { await add(item) }
        } label: {
            // Bezeichnung über die ganze Breite, damit lange Wörter („Randdämmstreifen“) nicht getrennt werden.
            VStack(alignment: .leading, spacing: 2) {
                Text(item.tileName)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textPrimary)
                    // Eine Schriftgröße für alle Kacheln; lange Namen bekommen eine dritte Zeile.
                    .lineLimit(3)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: Space.xs)
                HStack(spacing: Space.s) {
                    Text(present?.quantityText ?? "je \(item.unit)")
                        .font(present == nil ? Typo.meta : Typo.meta.bold())
                        .foregroundStyle(present == nil ? Theme.textSecondary : Theme.success)
                        .contentTransition(.numericText())
                    Spacer(minLength: 0)
                    Image(systemName: present == nil ? "plus.circle.fill" : "checkmark.circle.fill")
                        .font(.title3)
                        .foregroundStyle(present == nil ? Theme.accent : Theme.success)
                        .accessibilityHidden(true)
                }
            }
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.m)
            .frame(maxWidth: .infinity, minHeight: 92, maxHeight: .infinity, alignment: .leading)
            .background(Theme.surface, in: shape)
            .overlay(shape.strokeBorder(present == nil ? Theme.separator : Theme.success, lineWidth: 1))
            .contentShape(shape)
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(item.name) hinzufügen")
        .accessibilityValue(present.map { "auf der Liste, \($0.quantityText)" } ?? "")
        .accessibilityIdentifier("shoppingQuick")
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
        if access.canRequest, shownTab == .request, drafts > 0, !searching {
            Button {
                Task { if await requestAll() { withAnimation(.snappy) { tab = .status } } }
            } label: {
                Text(drafts == 1 ? "1 Position anfordern" : "\(drafts) Positionen anfordern")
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
        let sections = ShoppingOverview.sections(lines).filter { $0.group != .open }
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
                    Label(line.isChecked ? "Öffnen" : "Erhalten", systemImage: line.isChecked ? "arrow.uturn.backward" : "checkmark")
                }
                .tint(line.isChecked ? Theme.textTertiary : Theme.success)
            }
        }
        .swipeActions(edge: .trailing) {
            if access.canRequest, !line.locked {
                Button(role: .destructive) {
                    Task { await remove(line) }
                } label: {
                    Label(line.canWithdraw ? "Zurückziehen" : "Entfernen", systemImage: line.canWithdraw ? "arrow.uturn.backward" : "trash")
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
            if access.canRequest {
                Button("Erneut anfordern", systemImage: "arrow.clockwise") { Task { await requestAgain(line) } }
            }
            if access.canRequest, !line.locked {
                Button(line.canWithdraw ? "Anforderung zurückziehen" : "Entfernen", systemImage: line.canWithdraw ? "arrow.uturn.backward" : "trash",
                       role: .destructive) { Task { await remove(line) } }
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
    }

    // MARK: Suche

    @ViewBuilder
    private var suggestions: some View {
        let items = ShoppingSuggestions.list(query: query, catalog: catalog, recents: recents, frequent: ShoppingSuggestions.frequent(lines))
        let frequent = items.filter(\.isFrequent)
        let recent = items.filter { $0.recent && !$0.isFrequent }
        let others = items.filter { !$0.recent && !$0.isFrequent }
        if !frequent.isEmpty {
            Section("Häufig auf dieser Baustelle") {
                ForEach(frequent) { suggestionRow($0) }
            }
        }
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
            // „Alle anzeigen“ beginnt mit dem Stand, solange nichts Offenes auf der Liste steht.
            if !focusEntry, drafts == 0, !lines.isEmpty { tab = .status }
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

    /// Vorschlag übernehmen: neue offene Position bzw. Menge plus 1; eine offene Suche bleibt für die nächste Position aktiv.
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
    let change: (ShoppingLine) -> Void
    let edit: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Button(action: edit) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(line.description).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                        if let meta = line.metaText { Text(meta).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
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
            HStack(spacing: Space.s) {
                InlineQuantity(line: line, change: change)
                UnitMenu(line: line, change: change)
                Spacer(minLength: 0)
            }
        }
        .listRowInsets(EdgeInsets(top: Space.xxs, leading: Space.l, bottom: 0, trailing: Space.l))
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
        case .inProgress: "shippingbox.circle"
        case .ordered: "cart.circle"
        case .delivered: "checkmark.circle.fill"
        case .rejected: "xmark.circle"
        }
    }

    private var tint: Color {
        switch line.group {
        case .open: Theme.accent
        case .requested: Theme.textTertiary
        case .inProgress: Theme.accent
        case .ordered: Theme.warning
        case .delivered: Theme.success
        case .rejected: Theme.danger
        }
    }
}

/// Angeforderte Position: Symbol des Stands, Material und Zusatz, rechts die Menge; „Erhalten“ als Knopf in der Zeile, sobald man sie
/// abhaken darf. Antippen öffnet die Bearbeitung.
struct ShoppingLineRow: View {
    let line: ShoppingLine
    let canTick: Bool
    let toggle: () -> Void
    let edit: () -> Void

    private var offersReceipt: Bool { canTick && !line.isChecked && line.status != .rejected }

    var body: some View {
        HStack(alignment: .center, spacing: Space.m) {
            ShoppingStatusIcon(line: line, font: .title3)
                .frame(width: 26)
            VStack(alignment: .leading, spacing: 0) {
                Button(action: edit) {
                    HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(line.description)
                                .font(Typo.body)
                                .foregroundStyle(line.isChecked ? Theme.textSecondary : Theme.textPrimary)
                                .fixedSize(horizontal: false, vertical: true)
                            if let meta = line.metaText {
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
                if offersReceipt {
                    Button("Erhalten", systemImage: "checkmark", action: toggle)
                        .buttonStyle(.bordered)
                        .tint(Theme.success)
                        .font(Typo.subheadStrong)
                        .padding(.bottom, Space.s)
                        .accessibilityLabel("\(line.description) erhalten")
                        .accessibilityIdentifier("shoppingReceived")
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

/// Position bearbeiten: Material, Menge mit Ziffernfeld und Stepper, Einheit, Geschoss, Wunschtermin, Lieferart, kurze Bemerkung und
/// ein Foto (z. B. vom Etikett). Bei angeforderten Positionen darunter der Verlauf, „Erneut anfordern“ und, solange offen, „Zurückziehen“.
struct ShoppingLineEditor: View {
    @State var line: ShoppingLine
    let bauakteId: UUID
    let floors: [String]
    let canRemove: Bool
    var canEdit = true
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
