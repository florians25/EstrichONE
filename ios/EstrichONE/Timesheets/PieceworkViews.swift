import EstrichCore
import SwiftUI

/// Akkordpflege: übergebene Stundenzettel je Mitarbeiter oder je Baustelle. Fläche, Arbeiter und Satz ergeben einen Vorschlag, der mit
/// einem Tipp übernommen wird. Auf dem iPad stehen links die Personen und rechts die Tage als Tabelle.
struct PieceworkView: View {
    enum Mode: Hashable { case people, sites }

    enum Target: Hashable {
        case sheet(UUID)
        case site(String)
        case day(UUID, String)
        case timesheet(UUID)
    }

    @Environment(AppModel.self) private var app
    @Environment(\.shotScene) private var shotScene
    @State private var model = PieceworkModel()
    @State private var mode = Mode.people
    @State private var opened: Target?
    /// Auswahl in der linken Spalte (iPad).
    @State private var selectedSheet: UUID?
    @State private var selectedSite: String?
    @State private var isWide = false
    @State private var didShowScene = false

    var body: some View {
        Group {
            if isWide { wide } else { overview }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(Theme.canvas)
        .onGeometryChange(for: CGFloat.self, of: { $0.size.width }, action: { isWide = $0 >= 900 })
        .pageTitle("Akkordpflege")
        .toolbar { ToolbarItem(placement: .primaryAction) { menu } }
        .navigationDestination(item: $opened) { target in
            switch target {
            case let .sheet(id): PieceworkEmployeeView(model: model, sheetId: id)
            case let .site(id): PieceworkSitePage(model: model, siteId: id)
            case let .day(id, date): PieceworkDayView(model: model, sheetId: id, date: date)
            case let .timesheet(id): TimesheetDetailView(id: id)
            }
        }
        .toast($model.toast)
        .task(id: model.month) {
            await model.load(using: app)
            await showScene()
        }
        .accessibilityIdentifier("piecework")
    }

    private var menu: some View {
        Menu {
            PieceworkMonthPicker(model: model)
            Button("Neu laden", systemImage: "arrow.clockwise") { Task { await model.load(using: app) } }
            if isWide, mode == .people, let id = currentSheet {
                Button("Stundenzettel ansehen", systemImage: "doc.text") { opened = .timesheet(id) }
            }
        } label: {
            Label { Text("Aktionen") } icon: { Image.moreVertical }
        }
        .accessibilityIdentifier("pieceworkMenu")
    }

    private var segments: some View {
        SegmentBar(items: [.init(value: Mode.people, title: "Mitarbeiter"), .init(value: Mode.sites, title: "Baustellen")], selection: mode) { mode = $0 }
    }

    // MARK: iPhone

    private var overview: some View {
        List {
            segments.freeRow()
            Section {
                MetricBar(items: [(value: "\(model.open.count)", label: "zu pflegen"), (value: "\(model.done.count)", label: "gepflegt"),
                                  (value: total, label: "Akkord")])
                    .rowInsets(EdgeInsets())
            } header: {
                HStack {
                    Text(model.month.title)
                    Spacer()
                    Menu { PieceworkMonthPicker(model: model) } label: {
                        Text("Monat wechseln").font(Typo.metaStrong).foregroundStyle(Theme.accent)
                    }
                    .accessibilityIdentifier("pieceworkMonth")
                }
            }
            if hasPlaceholder { placeholder } else if mode == .people { people } else { sites }
        }
        .refreshable { await model.load(using: app) }
        .frame(maxWidth: 760)
        .frame(maxWidth: .infinity)
    }

    private var total: String {
        let sum = model.sheets.reduce(0) { $0 + model.summary($1).done }
        return "\(TimesheetMath.number(sum, digits: 0)) €"
    }

    private var hasPlaceholder: Bool { !model.isLoaded || model.sheets.isEmpty }

    @ViewBuilder
    private var placeholder: some View {
        if model.isLoaded {
            EmptyStateView(symbol: "checkmark.circle", title: "Nichts zu pflegen",
                           message: "Für \(model.month.title) hat das Büro noch keinen Stundenzettel übergeben.")
                .freeRow()
        } else if let failure = model.failure {
            TimesheetOfflineView(error: failure) { Task { await model.load(using: app) } }
        } else {
            ProgressView("Wird geladen").frame(maxWidth: .infinity).padding(.top, Space.xl).freeRow()
        }
    }

    @ViewBuilder
    private var people: some View {
        if !model.open.isEmpty {
            Section("Zu pflegen") {
                ForEach(model.open) { sheet in
                    personRow(sheet, color: .amber, detail: PieceworkCare.handedOverText(sheet).map { "Übergeben am \($0)" } ?? "In der Akkordpflege") {
                        let open = model.summary(sheet).open
                        Chip(text: open > 0 ? "\(open) offen" : "Vollständig", tone: open > 0 ? .warning : .success)
                    }
                }
            }
        }
        if !model.done.isEmpty {
            Section("Gepflegt") {
                ForEach(model.done) { sheet in
                    personRow(sheet, color: .green, detail: "Zurück an das Büro") {
                        Text(TimesheetMath.money(model.summary(sheet).done))
                            .font(Typo.subheadStrong.monospacedDigit())
                            .foregroundStyle(Theme.textPrimary)
                            .fixedSize()
                    }
                }
            }
        }
    }

    private func personRow(_ sheet: Timesheet, color: Tone, detail: String, @ViewBuilder trailing: () -> some View) -> some View {
        Button { opened = .sheet(sheet.id) } label: {
            PieceworkPersonRow(name: sheet.employeeName, color: color, detail: detail, trailing: trailing())
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier("piecework-\(sheet.employeeName)")
    }

    @ViewBuilder
    private var sites: some View {
        let days = model.siteDays
        if days.isEmpty {
            EmptyStateView(symbol: "building.2", title: "Keine Baustelle offen", message: "In den übergebenen Stundenzetteln steht keine Baustelle mit Fläche.")
                .freeRow()
        } else {
            ForEach(Self.grouped(days), id: \.date) { group in
                Section(TimesheetEditing.longDayTitle(group.date)) {
                    ForEach(group.days) { day in
                        Button { opened = .site(day.id) } label: { PieceworkSiteRow(day: day) }
                            .buttonStyle(.plain)
                            .accessibilityIdentifier("pieceworkSite-\(day.date)")
                    }
                }
            }
        }
    }

    private static func grouped(_ days: [PieceworkSiteDay]) -> [(date: String, days: [PieceworkSiteDay])] {
        var result: [(date: String, days: [PieceworkSiteDay])] = []
        for day in days {
            if result.last?.date == day.date { result[result.count - 1].days.append(day) } else { result.append((day.date, [day])) }
        }
        return result
    }

    // MARK: iPad

    private var currentSheet: UUID? { selectedSheet.flatMap { model.sheet($0)?.id } ?? model.open.first?.id ?? model.done.first?.id }
    private var currentSite: String? { selectedSite.flatMap { model.siteDay($0)?.id } ?? model.siteDays.first?.id }

    @ViewBuilder
    private var wide: some View {
        if hasPlaceholder {
            List { placeholder }
        } else {
            HStack(spacing: 0) {
                List {
                    segments.freeRow()
                    if mode == .people { sidePeople } else { sideSites }
                }
                .frame(width: 300)
                Theme.separator.frame(width: 1)
                Group {
                    if mode == .people, let id = currentSheet {
                        PieceworkTable(model: model, sheetId: id) { opened = .day(id, $0) }.id(id)
                    } else if mode == .sites, let id = currentSite {
                        PieceworkSiteView(model: model, siteId: id, showsTitle: true).id(id)
                    } else {
                        EmptyStateView(symbol: "building.2", title: "Keine Baustelle offen",
                                       message: "In den übergebenen Stundenzetteln steht keine Baustelle mit Fläche.")
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }

    @ViewBuilder
    private var sidePeople: some View {
        if !model.open.isEmpty {
            Section("Zu pflegen") {
                ForEach(model.open) { sheet in
                    let open = model.summary(sheet).open
                    sideRow(sheet, color: .amber, detail: open == 0 ? "Vollständig" : (open == 1 ? "1 Tag offen" : "\(open) Tage offen"))
                }
            }
        }
        if !model.done.isEmpty {
            Section("Gepflegt") {
                ForEach(model.done) { sideRow($0, color: .green, detail: TimesheetMath.money(model.summary($0).done)) }
            }
        }
    }

    private func sideRow(_ sheet: Timesheet, color: Tone, detail: String) -> some View {
        let isSelected = sheet.id == currentSheet
        return Button { selectedSheet = sheet.id } label: {
            PieceworkPersonRow(name: sheet.employeeName, color: color, detail: detail, trailing: EmptyView())
        }
        .buttonStyle(.plain)
        .selectedRow(isSelected)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .accessibilityIdentifier("piecework-\(sheet.employeeName)")
    }

    private var sideSites: some View {
        ForEach(Self.grouped(model.siteDays), id: \.date) { group in
            Section(TimesheetEditing.longDayTitle(group.date)) {
                ForEach(group.days) { day in
                    let isSelected = day.id == currentSite
                    Button { selectedSite = day.id } label: { PieceworkSiteRow(day: day, isCompact: true) }
                        .buttonStyle(.plain)
                        .selectedRow(isSelected)
                        .accessibilityAddTraits(isSelected ? .isSelected : [])
                }
            }
        }
    }

    // MARK: Bilder

    /// Screenshot-Modus: Person, Tag oder Baustelle öffnen.
    private func showScene() async {
        guard let scene = shotScene, scene.hasPrefix("akkord-"), !didShowScene, model.isLoaded, let first = model.open.first else { return }
        didShowScene = true
        try? await Task.sleep(for: .milliseconds(400))
        let openDay = PieceworkCare.nextOpen(model.rows(first), after: "", rate: first.pieceRate)
        if scene.hasPrefix("akkord-baustelle") {
            mode = .sites
            let site = model.siteDays.first { $0.state == .suggestion }?.id
            if scene.hasPrefix("akkord-baustellen") || isWide { selectedSite = site } else { opened = site.map { .site($0) } }
        } else if scene.hasPrefix("akkord-tag"), let openDay {
            opened = .day(first.id, openDay)
        } else if scene.hasPrefix("akkord-mitarbeiter"), !isWide {
            opened = .sheet(first.id)
        }
    }
}

// MARK: - Zeilen

private struct PieceworkMonthPicker: View {
    let model: PieceworkModel

    var body: some View {
        Picker("Monat", selection: Binding { model.month } set: { if $0 != model.month { model.change(to: $0) } }) {
            ForEach(TimesheetMonth.recent(today: .now), id: \.self) { Text($0.title).tag($0) }
        }
    }
}

private struct PieceworkPersonRow<Trailing: View>: View {
    let name: String
    let color: Tone
    let detail: String
    let trailing: Trailing

    var body: some View {
        HStack(spacing: Space.m) {
            Avatar(name: name, size: 42, color: color)
            VStack(alignment: .leading, spacing: 2) {
                Text(name).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                Text(detail).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            trailing
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

private struct PieceworkSiteRow: View {
    let day: PieceworkSiteDay
    var isCompact = false

    var body: some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text(day.site).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                Text([day.area.map { "\(PieceworkCare.areaText($0)) m²" }, PieceworkCare.workersText(day.members.count)].compactMap { $0 }.joined(separator: ", "))
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
            .multilineTextAlignment(.leading)
            .frame(maxWidth: .infinity, alignment: .leading)
            PieceworkBadge(state: day.state, amount: isCompact || day.state != .done ? nil : day.amount)
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

/// Betrag und Stand untereinander, rechtsbündig.
private struct PieceworkBadge: View {
    let state: PieceworkState
    let amount: Double?

    var body: some View {
        VStack(alignment: .trailing, spacing: 3) {
            if let amount {
                Text(TimesheetMath.money(amount))
                    .font(Typo.subheadStrong.monospacedDigit())
                    .foregroundStyle(state == .suggestion ? Theme.warning : Theme.textPrimary)
            }
            switch state {
            case .done: Chip(text: state.title, tone: .success)
            case .suggestion: Chip(text: state.title, tone: .warning)
            case .missingArea: Chip(text: state.title)
            case .none: Text(state.title).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
        }
        .fixedSize()
    }
}

/// Feste Leiste am unteren Rand mit den Knöpfen der Seite.
private struct PieceworkFooter<Content: View>: View {
    @ViewBuilder let content: () -> Content

    var body: some View {
        HStack(spacing: Space.s + 1) { content() }
            .lineLimit(1)
            .minimumScaleFactor(0.8)
            .frame(maxWidth: 760 - 2 * Space.l)
            .frame(maxWidth: .infinity)
            .padding(.horizontal, Space.l)
            .padding(.top, Space.m)
            .padding(.bottom, Space.s)
            .background(Theme.surface.ignoresSafeArea(edges: .bottom))
            .overlay(alignment: .top) { Theme.separator.frame(height: 1) }
    }
}

/// Ergebnis in Markenblau: links die Rechnung, rechts der Betrag.
private struct PieceworkResult: View {
    let title: String
    var detail: String?
    let amount: Double?

    var body: some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 1) {
                Text(title)
                if let detail { Text(detail) }
            }
            .font(Typo.subhead)
            .foregroundStyle(Color(hex: 0xDCECFF))
            .multilineTextAlignment(.leading)
            .frame(maxWidth: .infinity, alignment: .leading)
            Text(amount.map { TimesheetMath.money($0) } ?? "0,00 €")
                .font(.title2.weight(.bold).monospacedDigit())
                .foregroundStyle(Theme.onAccent)
                .lineLimit(1)
                .minimumScaleFactor(0.7)
                .layoutPriority(1)
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.m)
        .frame(maxWidth: .infinity)
        .background(Theme.accentFill, in: RoundedRectangle(cornerRadius: Radius.l, style: .continuous))
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

/// Zahl mit Einheit (Fläche, Satz) als Text wie getippt.
private struct PieceworkNumberField: View {
    let label: String
    let unit: String
    @Binding var text: String
    let identifier: String
    @FocusState private var isFocused: Bool

    var body: some View {
        HStack(spacing: Space.s) {
            TextField("0", text: $text)
                .font(Typo.body.monospacedDigit())
                .foregroundStyle(TimesheetMath.parseAmount(text).isInvalid ? Theme.danger : Theme.textPrimary)
                .keyboardType(.decimalPad)
                .focused($isFocused)
                .frame(minHeight: PadEditor.control)
                .accessibilityLabel(label)
                .accessibilityIdentifier(identifier)
            Text(unit).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
        }
        .padControl(isFocused: isFocused)
    }
}

/// Anzahl mit Minus und Plus.
private struct PieceworkStepper: View {
    @Binding var value: Int

    var body: some View {
        HStack(spacing: 0) {
            step("minus", "Ein Arbeiter weniger", -1).disabled(value <= 1)
            Text("\(value)")
                .font(Typo.body.weight(.semibold).monospacedDigit())
                .foregroundStyle(Theme.textPrimary)
                .frame(maxWidth: .infinity)
                .accessibilityLabel("\(value) Arbeiter")
                .accessibilityIdentifier("pieceworkWorkers")
            step("plus", "Ein Arbeiter mehr", 1).disabled(value >= 99)
        }
        .padding(.horizontal, 5)
        .frame(minHeight: PadEditor.control)
        .fieldFrame()
    }

    private func step(_ symbol: String, _ label: String, _ delta: Int) -> some View {
        Button { value = min(99, max(1, value + delta)) } label: {
            Image(systemName: symbol)
                .font(.body.weight(.semibold))
                .foregroundStyle(Theme.accent)
                .frame(width: 42, height: 40)
                .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .accessibilityLabel(label)
    }
}

/// Zwei gleich breite Eingaben nebeneinander.
private struct PieceworkPair<First: View, Second: View>: View {
    @ViewBuilder let first: () -> First
    @ViewBuilder let second: () -> Second

    var body: some View {
        HStack(alignment: .top, spacing: Space.s + 1) {
            first().frame(maxWidth: .infinity)
            second().frame(maxWidth: .infinity)
        }
    }
}

// MARK: - Mitarbeiter

/// Ein Mitarbeiter auf dem iPhone: Summen, Vorschläge übernehmen, Tage nach Wochen.
struct PieceworkEmployeeView: View {
    @Bindable var model: PieceworkModel
    let sheetId: UUID

    @Environment(\.dismiss) private var dismiss
    @State private var opened: PieceworkView.Target?
    @State private var asksFinish = false

    var body: some View {
        Group {
            if let sheet = model.sheet(sheetId) { content(sheet) } else { ProgressView().frame(maxWidth: .infinity, maxHeight: .infinity) }
        }
        .pageTitle(model.sheet(sheetId)?.employeeName ?? "Akkordpflege")
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Menu {
                    Button("Stundenzettel ansehen", systemImage: "doc.text") { opened = .timesheet(sheetId) }
                } label: {
                    Label { Text("Aktionen") } icon: { Image.moreVertical }
                }
            }
        }
        .navigationDestination(item: $opened) { target in
            switch target {
            case let .day(id, date): PieceworkDayView(model: model, sheetId: id, date: date)
            case let .timesheet(id): TimesheetDetailView(id: id)
            case .sheet, .site: EmptyView()
            }
        }
        .modifier(PieceworkFinish(model: model, sheetId: sheetId, isPresented: $asksFinish) { dismiss() })
        .toast($model.toast)
        .accessibilityIdentifier("pieceworkEmployee")
    }

    private func content(_ sheet: Timesheet) -> some View {
        let rows = model.rows(sheet)
        let sums = PieceworkCare.summary(rows, rate: sheet.pieceRate)
        return List {
            Section {
                MetricBar(items: [(value: TimesheetMath.money(sums.done), label: "Akkord"), (value: "\(PieceworkCare.areaText(sums.doneArea)) m²", label: "Fläche"),
                                  (value: "\(sums.open)", label: "offen")])
                    .rowInsets(EdgeInsets())
            }
            if sheet.can.editPiecework, sums.open > 0 {
                PieceworkAdoptButton(model: model, sheet: sheet, count: sums.open, showsSymbol: true).freeRow()
            }
            ForEach(PieceworkCare.weeks(rows)) { week in
                Section {
                    ForEach(week.rows) { row in
                        Button { opened = .day(sheet.id, row.date) } label: { PieceworkDayRow(row: row, rate: sheet.pieceRate) }
                            .buttonStyle(.plain)
                            .disabled(!sheet.can.editPiecework)
                            .accessibilityIdentifier("pieceworkDay-\(row.date)")
                    }
                } header: {
                    HStack {
                        Text(week.title)
                        Spacer()
                        Text(week.rangeText).foregroundStyle(Theme.accent)
                    }
                }
            }
        }
        .frame(maxWidth: 760)
        .frame(maxWidth: .infinity)
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if sheet.can.return {
                PieceworkFooter {
                    Button { asksFinish = true } label: { ActionLabel("Fertig, zurück an das Büro", isBusy: model.isSaving) }
                        .estrichButton(.primary, size: .regular, fullWidth: true)
                        .disabled(model.isSaving)
                        .accessibilityIdentifier("pieceworkFinish")
                }
            }
        }
    }
}

/// Rückfrage vor der Rückgabe, mit Hinweis auf offene Vorschläge.
private struct PieceworkFinish: ViewModifier {
    let model: PieceworkModel
    let sheetId: UUID
    @Binding var isPresented: Bool
    let done: () -> Void

    func body(content: Content) -> some View {
        content.confirmationDialog("Zurück an das Büro geben?", isPresented: $isPresented, titleVisibility: .visible) {
            Button("Zurück an das Büro") { Task { if await model.finish(sheetId) { done() } } }
            Button("Abbrechen", role: .cancel) {}
        } message: {
            let open = model.sheet(sheetId).map { model.summary($0).open } ?? 0
            Text(open == 0 ? "Danach kann nur noch das Büro den Akkord ändern."
                 : "Es \(open == 1 ? "ist noch 1 Tag" : "sind noch \(open) Tage") offen. Danach kann nur noch das Büro den Akkord ändern.")
        }
    }
}

private struct PieceworkAdoptButton: View {
    let model: PieceworkModel
    let sheet: Timesheet
    let count: Int
    var showsSymbol = false

    var body: some View {
        Button {
            Task {
                let entries = PieceworkCare.suggestions(model.rows(sheet), rate: sheet.pieceRate)
                if await model.save(sheet.id, entries: entries) {
                    model.toast = BannerMessage(kind: .success, text: entries.count == 1 ? "1 Vorschlag übernommen" : "\(entries.count) Vorschläge übernommen")
                }
            }
        } label: {
            HStack(spacing: Space.s) {
                if showsSymbol { Image(systemName: "checkmark.circle") }
                Text(count == 1 ? "1 Vorschlag übernehmen" : "\(count) Vorschläge übernehmen")
            }
        }
        .estrichButton(.secondary, size: .regular, fullWidth: showsSymbol)
        .disabled(model.isSaving)
        .accessibilityIdentifier("pieceworkAdopt")
    }
}

private struct PieceworkDayRow: View {
    let row: TimesheetRow
    let rate: Double?

    var body: some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text("\(TimesheetEditing.longDayTitle(row.date).split(separator: ",").first.map(String.init) ?? row.weekday), \(TimesheetEditing.shortDate(row.date))")
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textPrimary)
                Text([row.site.isEmpty ? nil : row.site, "\(PieceworkCare.hoursText(row.minutes)) Std."].compactMap { $0 }.joined(separator: ", "))
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                if let area = TimesheetMath.parseAmount(row.areaText).value {
                    Text("\(PieceworkCare.areaText(area)) m², \(PieceworkCare.workersText(TimesheetMath.parseWorkers(row.workersText).value ?? 1))")
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            .multilineTextAlignment(.leading)
            .frame(maxWidth: .infinity, alignment: .leading)
            PieceworkBadge(state: PieceworkCare.state(row, rate: rate), amount: PieceworkCare.amount(row, rate: rate))
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

// MARK: - Tag

/// Akkord an einem Tag: Fläche, Arbeiter und Satz ergeben den Betrag; auf Wunsch gleich für die Kolonne.
struct PieceworkDayView: View {
    @Bindable var model: PieceworkModel
    let sheetId: UUID
    @State var date: String

    @Environment(\.dismiss) private var dismiss
    @State private var loadedDate: String?
    @State private var areaText = ""
    @State private var areaOrigin: String?
    @State private var workers = 1
    @State private var rateText = ""
    /// Von Hand eingetragener Betrag, sonst gilt die Rechnung.
    @State private var manual: Double?
    @State private var asksAmount = false
    @State private var amountText = ""
    @State private var shared: Set<UUID> = []
    @State private var isTyping = false

    init(model: PieceworkModel, sheetId: UUID, date: String) {
        self.model = model
        self.sheetId = sheetId
        _date = State(initialValue: date)
    }

    private var sheet: Timesheet? { model.sheet(sheetId) }
    private var row: TimesheetRow? { sheet.flatMap { model.rows($0).first { $0.date == date } } }
    private var area: Double? { TimesheetMath.parseAmount(areaText).value }
    private var rate: Double? { TimesheetMath.parseAmount(rateText).value }
    private var calculated: Double? { TimesheetMath.pieceSuggestion(area: area, workers: workers, rate: rate) }
    private var amount: Double? { manual ?? calculated }

    var body: some View {
        Group {
            if let sheet, let row { form(sheet, row) } else { ProgressView().frame(maxWidth: .infinity, maxHeight: .infinity) }
        }
        .pageTitle("Akkord am Tag")
        .onChange(of: date, initial: true) { fill() }
        .alert("Betrag von Hand eintragen", isPresented: $asksAmount) {
            TextField("Betrag in Euro", text: $amountText).keyboardType(.decimalPad)
            Button("Übernehmen") { manual = TimesheetMath.parseAmount(amountText).value }
            Button("Wieder berechnen") { manual = nil }
            Button("Abbrechen", role: .cancel) {}
        }
        .toast($model.toast)
        .accessibilityIdentifier("pieceworkDayView")
    }

    private func form(_ sheet: Timesheet, _ row: TimesheetRow) -> some View {
        let colleagues = model.colleagues(of: sheet, on: row)
        return Form {
            Section { head(sheet, row) }
            VStack(alignment: .leading, spacing: Space.m + 2) {
                WizardField(title: "Baustelle", origin: row.site.isEmpty ? nil : "aus dem Stundenzettel") {
                    HStack(spacing: Space.s) {
                        Text(row.site.isEmpty ? "Keine Angabe" : row.site)
                            .font(Typo.body)
                            .foregroundStyle(row.site.isEmpty ? Theme.textSecondary : Theme.textPrimary)
                            .frame(maxWidth: .infinity, alignment: .leading)
                        Image(systemName: "building.2").foregroundStyle(Theme.accent).accessibilityHidden(true)
                    }
                    .padControl()
                    .accessibilityElement(children: .combine)
                }
                WizardField(title: "Eingebaute Fläche", origin: areaOrigin) {
                    PieceworkNumberField(label: "Eingebaute Fläche", unit: "m²", text: $areaText, identifier: "pieceworkArea")
                }
                PieceworkPair {
                    WizardField(title: "Arbeiter") { PieceworkStepper(value: $workers) }
                } second: {
                    WizardField(title: "Satz je m²") {
                        PieceworkNumberField(label: "Satz je m²", unit: "€", text: $rateText, identifier: "pieceworkRate")
                    }
                }
                Button {
                    amountText = amount.map { TimesheetMath.number($0) } ?? ""
                    asksAmount = true
                } label: {
                    PieceworkResult(title: "Akkord für \(sheet.employeeName)", detail: calculation, amount: amount)
                }
                .buttonStyle(.plain)
                .accessibilityHint("Betrag von Hand ändern")
                .accessibilityIdentifier("pieceworkAmount")
            }
            .freeRow()
            if !colleagues.isEmpty {
                Section {
                    ForEach(colleagues) { other in
                        Toggle(isOn: Binding { shared.contains(other.id) } set: { if $0 { shared.insert(other.id) } else { shared.remove(other.id) } }) {
                            WizardRow(symbol: "person.2", tone: .green, title: "Auch für \(other.employeeName)", detail: "Gleiche Baustelle, gleicher Tag") { EmptyView() }
                        }
                        .tint(Theme.call)
                        .accessibilityIdentifier("pieceworkShare-\(other.employeeName)")
                    }
                }
            }
            Text("Der Betrag kann von Hand geändert werden. Zeiten pflegt das Büro.")
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 2)
                .freeRow()
        }
        .formKeyboard(isTyping: $isTyping)
        .onChange(of: areaText) { _, text in if areaOrigin != nil, TimesheetMath.parseAmount(text).value != model.reportedArea(row) { areaOrigin = nil } }
        .frame(maxWidth: 760)
        .frame(maxWidth: .infinity)
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if !isTyping {
                PieceworkFooter {
                    Button { dismiss() } label: { Text("Zurück") }
                        .estrichButton(.secondary, size: .regular, fullWidth: true)
                        .frame(width: 116)
                    Button { Task { await save(sheet) } } label: {
                        ActionLabel(PieceworkCare.nextOpen(model.rows(sheet), after: date, rate: sheet.pieceRate) == nil ? "Sichern" : "Sichern und weiter",
                                    isBusy: model.isSaving)
                    }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("pieceworkSave")
                }
                .disabled(model.isSaving)
            }
        }
    }

    private func head(_ sheet: Timesheet, _ row: TimesheetRow) -> some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text(TimesheetEditing.longDayTitle(row.date)).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                Text([sheet.employeeName, row.startText.isEmpty || row.endText.isEmpty ? nil : "\(row.startText) bis \(row.endText)",
                      "\(PieceworkCare.hoursText(row.minutes)) Std."].compactMap { $0 }.joined(separator: ", "))
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Chip(text: "Büro", tone: .accent)
        }
        .accessibilityElement(children: .combine)
    }

    private var calculation: String {
        if manual != nil { return "Von Hand eingetragen" }
        guard let area, let rate else { return "Fläche und Satz fehlen" }
        return "\(PieceworkCare.areaText(area)) m² x \(TimesheetMath.number(rate)) €, geteilt durch \(workers)"
    }

    /// Felder mit dem Stand des Tages füllen; fehlt die Fläche, kommt sie aus dem Tagesbericht.
    private func fill() {
        guard loadedDate != date, let sheet, let row else { return }
        loadedDate = date
        let stored = TimesheetMath.parseAmount(row.areaText).value
        let reported = model.reportedArea(row)
        areaText = (stored ?? reported).map { PieceworkCare.areaText($0) } ?? ""
        areaOrigin = reported != nil && (stored == nil || stored == reported) ? "aus dem Tagesbericht" : nil
        let colleagues = model.colleagues(of: sheet, on: row)
        let count = TimesheetMath.parseWorkers(row.workersText).value ?? colleagues.count + 1
        workers = count
        rateText = sheet.pieceRate.map { TimesheetMath.number($0) } ?? ""
        let entered = TimesheetMath.parseAmount(row.pieceText).value
        manual = entered == TimesheetMath.pieceSuggestion(area: stored ?? reported, workers: count, rate: sheet.pieceRate) ? nil : entered
        // Kolonne: Wer an diesem Tag noch keinen Betrag hat, bekommt ihn gleich mit.
        shared = Set(colleagues.filter { other in
            model.rows(other).contains { $0.date == date && TimesheetMath.parseAmount($0.pieceText).value == nil }
        }.map(\.id))
    }

    private func save(_ sheet: Timesheet) async {
        guard !TimesheetMath.parseAmount(areaText).isInvalid, !TimesheetMath.parseAmount(rateText).isInvalid else {
            model.toast = .error("Bitte prüfen Sie Fläche und Satz.")
            return
        }
        Keyboard.dismiss()
        // Ohne Fläche ist es kein Akkordtag, dann bleibt auch die Anzahl der Arbeiter leer.
        let entry = PieceworkEntry(area: area, workers: area == nil && manual == nil ? nil : workers, amount: amount)
        // Der Satz gilt für den Tag; nur wenn im Monat noch keiner steht, wird er dort übernommen.
        guard await model.save(sheet.id, entries: [date: entry], rate: sheet.pieceRate == nil ? rate : nil) else { return }
        guard await model.saveAll(date: date, entries: shared.map { ($0, entry) }) else { return }
        if let updated = model.sheet(sheetId), let next = PieceworkCare.nextOpen(model.rows(updated), after: date, rate: updated.pieceRate) {
            date = next
            model.toast = BannerMessage(kind: .success, text: "Gesichert")
        } else {
            model.toast = BannerMessage(kind: .success, text: "Gesichert, alle Tage sind gepflegt")
            dismiss()
        }
    }
}

// MARK: - Baustelle

/// Seite einer Baustelle auf dem iPhone.
struct PieceworkSitePage: View {
    @Bindable var model: PieceworkModel
    let siteId: String
    /// Name merken: Nach dem Sichern kann die Baustelle aus der Liste fallen.
    @State private var title = "Baustelle"

    var body: some View {
        PieceworkSiteView(model: model, siteId: siteId, showsTitle: false)
            .pageTitle(title)
            .toast($model.toast)
            .onAppear { title = model.siteDay(siteId)?.site ?? title }
    }
}

/// Akkord einer Kolonne an einem Tag: einmal Fläche und Satz, der Betrag verteilt sich auf alle.
struct PieceworkSiteView: View {
    private struct Share: Identifiable, Equatable {
        let id: UUID
        let name: String
        let minutes: Int
        var amount: Double
        /// Nachträglich hinzugefügt, kann wieder entfernt werden.
        var isAdded = false
    }

    let model: PieceworkModel
    let siteId: String
    let showsTitle: Bool

    @State private var day: PieceworkSiteDay?
    @State private var areaText = ""
    @State private var rateText = ""
    @State private var shares: [Share] = []
    @State private var editing: Share?
    @State private var amountText = ""
    @State private var isTyping = false

    private var area: Double? { TimesheetMath.parseAmount(areaText).value }
    private var rate: Double? { TimesheetMath.parseAmount(rateText).value }
    private var total: Double { PieceworkCare.crewAmount(area: area, rate: rate) ?? 0 }
    private var difference: Double { ((total - shares.reduce(0) { $0 + $1.amount }) * 100).rounded() / 100 }

    var body: some View {
        Group {
            if let day { form(day) } else { ProgressView().frame(maxWidth: .infinity, maxHeight: .infinity) }
        }
        .onAppear { if day == nil { fill() } }
        .alert(editing?.name ?? "Betrag", isPresented: Binding { editing != nil } set: { if !$0 { editing = nil } }, presenting: editing) { share in
            TextField("Betrag in Euro", text: $amountText).keyboardType(.decimalPad)
            Button("Übernehmen") {
                guard let index = shares.firstIndex(where: { $0.id == share.id }), !TimesheetMath.parseAmount(amountText).isInvalid else { return }
                shares[index].amount = TimesheetMath.parseAmount(amountText).value ?? 0
            }
            Button("Abbrechen", role: .cancel) {}
        }
        .accessibilityIdentifier("pieceworkSiteView")
    }

    private func form(_ day: PieceworkSiteDay) -> some View {
        Form {
            VStack(alignment: .leading, spacing: Space.m + 2) {
                VStack(alignment: .leading, spacing: 2) {
                    if showsTitle { Text(day.site).font(Typo.title).foregroundStyle(Theme.textPrimary) }
                    Text(TimesheetEditing.longDayTitle(day.date)).font(Typo.metaStrong).foregroundStyle(Theme.textSecondary)
                }
                .padding(.horizontal, 2)
                PieceworkPair {
                    WizardField(title: "Fläche") { PieceworkNumberField(label: "Fläche", unit: "m²", text: $areaText, identifier: "pieceworkSiteArea") }
                } second: {
                    WizardField(title: "Satz je m²") { PieceworkNumberField(label: "Satz je m²", unit: "€", text: $rateText, identifier: "pieceworkSiteRate") }
                }
                PieceworkResult(title: "Gesamt für die Kolonne", amount: total)
            }
            .freeRow()
            Section {
                ForEach(shares) { share in shareRow(share) }
            } header: {
                HStack {
                    Text("Aufteilung")
                    Spacer()
                    Button("Gleich verteilen") { distribute() }
                        .font(Typo.metaStrong)
                        .foregroundStyle(Theme.accent)
                        .accessibilityIdentifier("pieceworkDistribute")
                }
            }
            addButton(day).freeRow()
            note.freeRow()
        }
        .formKeyboard(isTyping: $isTyping)
        .onChange(of: total) { distribute() }
        .frame(maxWidth: 760)
        .frame(maxWidth: .infinity)
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if !isTyping {
                PieceworkFooter {
                    Button { Task { await save(day) } } label: { ActionLabel("Für alle sichern", isBusy: model.isSaving) }
                        .estrichButton(.primary, size: .regular, fullWidth: true)
                        .disabled(model.isSaving || total <= 0 || difference != 0 || shares.isEmpty)
                        .accessibilityIdentifier("pieceworkSaveAll")
                }
            }
        }
    }

    private func shareRow(_ share: Share) -> some View {
        Button {
            amountText = TimesheetMath.number(share.amount)
            editing = share
        } label: {
            PieceworkPersonRow(name: share.name, color: .blue, detail: share.minutes > 0 ? "\(PieceworkCare.hoursText(share.minutes)) Std." : "Keine Arbeitszeit an diesem Tag",
                               trailing: Text(TimesheetMath.money(share.amount)).font(Typo.subheadStrong.monospacedDigit()).foregroundStyle(Theme.textPrimary))
        }
        .buttonStyle(.plain)
        .contextMenu {
            if share.isAdded {
                Button("Entfernen", systemImage: "trash", role: .destructive) {
                    shares.removeAll { $0.id == share.id }
                    distribute()
                }
            }
        }
        .accessibilityHint("Betrag ändern")
    }

    private func addButton(_ day: PieceworkSiteDay) -> some View {
        let others = model.open.filter { sheet in !shares.contains { $0.id == sheet.id } }
        return Menu {
            ForEach(others) { sheet in
                Button(sheet.employeeName) {
                    let minutes = model.rows(sheet).first { $0.date == day.date }?.minutes ?? 0
                    shares.append(Share(id: sheet.id, name: sheet.employeeName, minutes: minutes, amount: 0, isAdded: true))
                    distribute()
                }
            }
            if others.isEmpty { Text("Alle übergebenen Personen sind dabei") }
        } label: {
            Label("Person hinzufügen", systemImage: "person.badge.plus")
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.accent)
                .frame(maxWidth: .infinity, minHeight: PadEditor.control)
                .fieldFrame()
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier("pieceworkAddPerson")
    }

    @ViewBuilder
    private var note: some View {
        if total <= 0 {
            WizardNote(kind: .info, text: "Tragen Sie Fläche und Satz ein, der Betrag verteilt sich dann auf alle.")
        } else if difference == 0 {
            WizardNote(kind: .good, text: sumText)
        } else {
            WizardNote(kind: .open, text: difference > 0 ? "Es fehlen noch \(TimesheetMath.money(difference)) bis zum Gesamtbetrag."
                       : "Die Aufteilung liegt \(TimesheetMath.money(-difference)) über dem Gesamtbetrag.")
        }
    }

    private var sumText: String {
        if let first = shares.first, shares.allSatisfy({ $0.amount == first.amount }) {
            return "Summe passt: \(shares.count) x \(TimesheetMath.money(first.amount)) ergibt \(TimesheetMath.money(total))."
        }
        return "Summe passt: Die Aufteilung ergibt \(TimesheetMath.money(total))."
    }

    private func distribute() {
        for (index, amount) in PieceworkCare.split(total, into: shares.count).enumerated() { shares[index].amount = amount }
    }

    private func fill() {
        guard let found = model.siteDay(siteId) else { return }
        areaText = (found.area ?? found.members.lazy.compactMap { model.reportedArea($0.row) }.first).map { PieceworkCare.areaText($0) } ?? ""
        rateText = found.pieceRate.map { TimesheetMath.number($0) } ?? ""
        shares = found.members.map { Share(id: $0.sheetId, name: $0.name, minutes: $0.row.minutes, amount: TimesheetMath.parseAmount($0.row.pieceText).value ?? 0) }
        // Schon vollständig gepflegt: vorhandene Aufteilung zeigen, sonst gleich verteilen.
        if found.state != .done || difference != 0 { distribute() }
        day = found
    }

    private func save(_ day: PieceworkSiteDay) async {
        Keyboard.dismiss()
        let entries = shares.map { (id: $0.id, entry: PieceworkEntry(area: area, workers: shares.count, amount: $0.amount)) }
        if await model.saveAll(date: day.date, entries: entries) {
            model.toast = BannerMessage(kind: .success, text: shares.count == 1 ? "Für 1 Person gesichert" : "Für \(shares.count) Personen gesichert")
        }
    }
}

// MARK: - Tabelle (iPad)

/// Tage eines Mitarbeiters als Tabelle; Fläche und Arbeiter lassen sich direkt eintragen und werden beim Verlassen des Felds gesichert.
private struct PieceworkTable: View {
    let model: PieceworkModel
    let sheetId: UUID
    let openDay: (String) -> Void
    @State private var asksFinish = false

    var body: some View {
        ScrollView {
            if let sheet = model.sheet(sheetId) { content(sheet).padding(.horizontal, Space.l + 2).padding(.vertical, Space.l) }
        }
        .scrollDismissesKeyboard(.interactively)
        .modifier(PieceworkFinish(model: model, sheetId: sheetId, isPresented: $asksFinish) {})
        .accessibilityIdentifier("pieceworkTable")
    }

    private func content(_ sheet: Timesheet) -> some View {
        let all = model.rows(sheet)
        let rows = PieceworkCare.weeks(all).flatMap(\.rows)
        let sums = PieceworkCare.summary(all, rate: sheet.pieceRate)
        return VStack(alignment: .leading, spacing: Space.m) {
            HStack(spacing: Space.s + 2) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(sheet.employeeName).font(Typo.title).foregroundStyle(Theme.textPrimary)
                    Text([sheet.monthTitle, sheet.pieceRate.map { "Satz \(TimesheetMath.number($0)) € je m²" } ?? "noch ohne Satz"].joined(separator: ", "))
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                if sheet.can.editPiecework, sums.open > 0 { PieceworkAdoptButton(model: model, sheet: sheet, count: sums.open) }
                if sheet.can.return {
                    Button { asksFinish = true } label: { Text("Zurück an das Büro") }
                        .estrichButton(.primary, size: .regular)
                        .disabled(model.isSaving)
                        .accessibilityIdentifier("pieceworkFinish")
                }
            }
            .lineLimit(1)
            card {
                MetricBar(items: [(value: TimesheetMath.money(sums.done), label: "Akkord gepflegt"), (value: TimesheetMath.money(sums.suggested), label: "Vorschläge"),
                                  (value: "\(PieceworkCare.areaText(sums.area)) m²", label: "Fläche"), (value: sums.hoursText, label: "Stunden")])
            }
            card {
                VStack(spacing: 0) {
                    PieceworkColumns(day: Text("Tag"), time: Text("Zeit"), hours: Text("Std."), site: Text("Baustelle"), area: Text("m²"), workers: Text("Arbeiter"),
                                     amount: Text("Akkord"), state: Text("Stand"))
                        .font(Typo.labelStrong)
                        .foregroundStyle(Theme.textSecondary)
                        .frame(minHeight: 40)
                    ForEach(rows) { row in
                        Theme.separator.frame(height: 1)
                        tableRow(sheet, row)
                    }
                    Theme.separator.frame(height: 1)
                    PieceworkColumns(day: Text("Summe"), time: EmptyView(), hours: Text(sums.hoursText), site: EmptyView(), area: Text(PieceworkCare.areaText(sums.area)),
                                     workers: EmptyView(), amount: Text(TimesheetMath.money(sums.total)), state: EmptyView())
                        .font(Typo.subheadStrong.monospacedDigit())
                        .foregroundStyle(Theme.textPrimary)
                        .frame(minHeight: 50)
                        .background(Theme.accentSoft)
                }
            }
            Text("Vorschlag aus Fläche, Satz und Anzahl der Arbeiter. Zeiten und Baustellen pflegt das Büro.")
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
                .padding(.horizontal, 2)
        }
    }

    private func card(@ViewBuilder _ content: () -> some View) -> some View {
        let shape = RoundedRectangle(cornerRadius: Radius.l, style: .continuous)
        return content()
            .frame(maxWidth: .infinity)
            .background(Theme.surface)
            .clipShape(shape)
            .overlay(shape.strokeBorder(Theme.separator, lineWidth: 1).allowsHitTesting(false))
    }

    private func tableRow(_ sheet: Timesheet, _ row: TimesheetRow) -> some View {
        let state = PieceworkCare.state(row, rate: sheet.pieceRate)
        let canEdit = sheet.can.editPiecework
        let showsFields = state != .none
        return PieceworkColumns(
            day: Text(Self.dayText(row)).fontWeight(.semibold),
            time: Text(row.startText.isEmpty || row.endText.isEmpty ? "" : "\(row.startText) bis \(row.endText)"),
            hours: Text(PieceworkCare.hoursText(row.minutes)),
            site: Text(row.site),
            area: Group {
                if showsFields {
                    PieceworkCell(text: row.areaText.isEmpty ? "" : TimesheetMath.parseAmount(row.areaText).value.map { PieceworkCare.areaText($0) } ?? "",
                                  label: "Fläche am \(row.dayText)", isEnabled: canEdit) { commit(sheet, row, area: TimesheetMath.parseAmount($0)) }
                }
            },
            workers: Group {
                if showsFields {
                    PieceworkCell(text: row.workersText, label: "Arbeiter am \(row.dayText)", isEnabled: canEdit) { commit(sheet, row, workers: TimesheetMath.parseWorkers($0)) }
                }
            },
            amount: Text(PieceworkCare.amount(row, rate: sheet.pieceRate).map { TimesheetMath.money($0) } ?? "")
                .fontWeight(.semibold)
                .foregroundStyle(state == .suggestion ? Theme.warning : Theme.textPrimary),
            state: Chip(text: state.title, tone: state == .done ? .success : (state == .suggestion ? .warning : .neutral)))
            .font(Typo.subhead.monospacedDigit())
            .foregroundStyle(Theme.textPrimary)
            .frame(minHeight: 50)
            .contentShape(Rectangle())
            .onTapGesture { if canEdit { openDay(row.date) } }
            .accessibilityAction(named: "Akkord am Tag öffnen") { if canEdit { openDay(row.date) } }
    }

    /// „Mo., 14.12.“
    private static func dayText(_ row: TimesheetRow) -> String { "\(row.weekday)., \(TimesheetEditing.shortDate(row.date))" }

    private func commit(_ sheet: Timesheet, _ row: TimesheetRow, area: TimesheetMath.Parsed<Double>? = nil, workers: TimesheetMath.Parsed<Int>? = nil) {
        guard area?.isInvalid != true, workers?.isInvalid != true else {
            model.toast = .error("Bitte prüfen Sie die Eingabe am \(row.dayText).")
            return
        }
        // Neuester Stand des Tages: Das andere Feld kann gerade erst gesichert worden sein.
        let current = model.sheet(sheet.id).flatMap { model.rows($0).first { $0.date == row.date } } ?? row
        let newArea = area.map(\.value) ?? TimesheetMath.parseAmount(current.areaText).value
        let newWorkers = workers.map(\.value) ?? TimesheetMath.parseWorkers(current.workersText).value
        let entry = PieceworkCare.recalculated(current, area: newArea, workers: newWorkers, rate: sheet.pieceRate)
        Task { await model.save(sheet.id, entries: [row.date: entry]) }
    }
}

/// Spalten der Tabelle, überall gleich breit.
private struct PieceworkColumns<Day: View, Time: View, Hours: View, Site: View, Area: View, Workers: View, Amount: View, Status: View>: View {
    let day: Day
    let time: Time
    let hours: Hours
    let site: Site
    let area: Area
    let workers: Workers
    let amount: Amount
    let state: Status

    var body: some View {
        HStack(spacing: Space.s) {
            day.frame(width: 92, alignment: .leading)
            time.frame(width: 112, alignment: .leading)
            hours.frame(width: 40, alignment: .trailing)
            site.frame(maxWidth: .infinity, alignment: .leading).padding(.leading, Space.s)
            area.frame(width: 74, alignment: .trailing)
            workers.frame(width: 64, alignment: .trailing)
            amount.frame(width: 88, alignment: .trailing)
            state.frame(width: 96, alignment: .trailing)
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .padding(.horizontal, Space.m + 2)
    }
}

/// Zahl direkt in der Tabelle; sichert beim Verlassen des Felds.
private struct PieceworkCell: View {
    let text: String
    let label: String
    let isEnabled: Bool
    let commit: (String) -> Void
    @State private var draft = ""
    @FocusState private var isFocused: Bool

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.s, style: .continuous)
        TextField("", text: $draft)
            .multilineTextAlignment(.trailing)
            .keyboardType(.decimalPad)
            .focused($isFocused)
            .disabled(!isEnabled)
            .padding(.horizontal, 9)
            .frame(height: 36)
            .background(Theme.surface, in: shape)
            .overlay(shape.strokeBorder(isFocused ? Theme.accent : Theme.fieldBorder, lineWidth: isFocused ? 2 : 1).allowsHitTesting(false))
            .onAppear { draft = text }
            .onChange(of: text) { _, new in if !isFocused { draft = new } }
            .onChange(of: isFocused) { _, focused in if !focused, draft != text { commit(draft) } }
            .onSubmit { isFocused = false }
            .accessibilityLabel(label)
    }
}
