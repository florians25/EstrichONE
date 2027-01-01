import EstrichCore
import SwiftUI
import UIKit

/// Feld einer Zeile in der Tagestabelle (für den Tastaturfokus).
struct TimesheetCell: Hashable {
    let date: String
    let field: TimesheetField
}

/// Ein Stundenzettel: auf dem iPad die Tage als Tabelle mit Spalten wie im Web (Tag, Anfang, Ende, Pause, Dauer, Art, Akkord,
/// Arbeiter, m², Baustelle, Ausw.), direkt in den Zellen bearbeitbar; auf dem iPhone als Liste, ein Tag je Blatt. Feiertage rot,
/// Krankheit orange. Was bearbeitet werden darf, sagt der Server (Büro alles, Akkordpflege nur die Akkordspalten).
/// Ein Tag öffnet sich auf iPhone und iPad als großes Blatt; dort lässt sich zum vorherigen
/// bzw. nächsten Tag blättern. Tastatur am iPad: Enter bzw. Pfeil nach unten zum gleichen Feld am nächsten Tag, Pfeil nach oben
/// zum Vortag, Befehlstaste S speichert.
struct TimesheetDetailView: View {
    let id: UUID

    @Environment(AppModel.self) private var model
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.shotScene) private var shotScene
    @Environment(\.dismiss) private var dismiss
    @State private var sheet: Timesheet?
    @State private var rows: [TimesheetRow] = []
    @State private var pieceRateText = ""
    @State private var failure: APIError?
    @State private var busy = false
    @State private var toast: BannerMessage?
    @State private var editing: TimesheetRow?
    @State private var copying: TimesheetRow?
    @State private var pdfURL: URL?
    @State private var pieceworkUsers: [TimesheetPieceworkUser] = []
    @State private var askHandOver = false
    @State private var askClose = false
    @State private var askReopen = false
    @State private var reopenReason = ""
    @State private var askDiscard = false
    @FocusState private var focus: TimesheetCell?

    private var mode: TimesheetEditMode { sheet.map { TimesheetEditMode($0.can) } ?? .readOnly }

    private var pieceRate: Double? { TimesheetMath.parseAmount(pieceRateText).value }

    private var dirty: Bool {
        guard let sheet else { return false }
        return TimesheetEditing.hasChanges(sheet, rows: rows, pieceRateText: mode.allowsPieceRate ? pieceRateText : nil)
    }

    var body: some View {
        Group {
            if let sheet {
                GeometryReader { proxy in
                    content(sheet, grid: sizeClass == .regular && !typeSize.isAccessibilitySize && proxy.size.width >= 720,
                            metrics: TimesheetGridMetrics(width: proxy.size.width))
                }
            } else if let failure {
                List { TimesheetOfflineView(error: failure) { Task { await load() } } }
            } else {
                ProgressView("Wird geladen")
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .pageTitle(sheet?.employeeName ?? "Stundenzettel", hidesBack: dirty)
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { toolbarContent }
        .task { if sheet == nil { await load() } }
        .onChange(of: focus) { old, _ in
            // Feld verlassen: Eingabe vereinheitlichen wie Excel nach Enter („7“ → 07:00).
            if let old { normalize(old.date) }
        }
        .largeSheet(item: $editing) { row in dayEditor(row) }
        .largeSheet(item: $copying) { row in
            TimesheetCopySheet(row: row, last: rows.last?.date ?? row.date) { until, options in copy(from: row, until: until, options: options) }
        }
        .quickLookPreview($pdfURL)
        .confirmationDialog("Zur Akkordpflege übergeben", isPresented: $askHandOver, titleVisibility: .visible) {
            ForEach(pieceworkUsers) { user in
                Button(user.name) { Task { await run(.handOver, userId: user.id) } }
            }
            Button("Alle mit dem Recht „Akkord pflegen“") { Task { await run(.handOver) } }
            Button("Abbrechen", role: .cancel) {}
        } message: {
            Text("Wer pflegt den Akkord? Die Person erhält eine Benachrichtigung.")
        }
        .confirmationDialog("Stundenzettel abschließen?", isPresented: $askClose, titleVisibility: .visible) {
            Button("Abschließen") { Task { await run(.close) } }
            Button("Abbrechen", role: .cancel) {}
        } message: {
            Text("Stundenlohn und Zuschlag werden festgeschrieben. Danach lässt sich der Stundenzettel nur nach dem Wiederöffnen ändern.")
        }
        .alert("Wieder öffnen", isPresented: $askReopen) {
            TextField("Grund", text: $reopenReason)
            Button("Wieder öffnen") { Task { await run(.reopen, comment: reopenReason) } }
            Button("Abbrechen", role: .cancel) {}
        } message: {
            Text("Bitte geben Sie einen Grund an. Er erscheint im Verlauf des Stundenzettels.")
        }
        .confirmationDialog("Änderungen verwerfen?", isPresented: $askDiscard, titleVisibility: .visible) {
            Button("Änderungen verwerfen", role: .destructive) { dismiss() }
            Button("Weiter bearbeiten", role: .cancel) {}
        }
        .toast($toast)
        .accessibilityIdentifier("timesheetDetail")
    }

    // MARK: Inhalt

    private func content(_ sheet: Timesheet, grid: Bool, metrics: TimesheetGridMetrics) -> some View {
        List {
            overviewSection(sheet)
            if grid {
                gridSection(sheet, metrics: metrics)
            } else {
                compactSection
                totalsSection(sheet)
            }
            historySection(sheet)
        }
        .listStyle(.insetGrouped)
        .scrollDismissesKeyboard(.interactively)
        .refreshable { if !dirty { await load() } }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            // iPad: Summenzeile immer sichtbar unter der Tabelle (wie die feste Fußzeile im Web).
            if grid {
                VStack(spacing: 0) {
                    Divider()
                    TimesheetGridTotals(totals: TimesheetEditing.totals(rows, rate: sheet.hourlyRateEffective, supplement: sheet.supplementEffective),
                                        metrics: metrics)
                        .padding(.horizontal, TimesheetGridMetrics.listInset)
                        .padding(.vertical, 10)
                }
                .background(Theme.surface.ignoresSafeArea(edges: .bottom))
            }
        }
    }

    private func overviewSection(_ sheet: Timesheet) -> some View {
        Section {
            HStack(spacing: 6) {
                Text("Status")
                Spacer(minLength: 8)
                Group {
                    Image(systemName: sheet.status.symbol)
                        .accessibilityHidden(true)
                    Text(sheet.statusText)
                }
                .foregroundStyle(sheet.status.tint)
            }
            .accessibilityElement(children: .combine)
            .accessibilityIdentifier("timesheetStatus")
            LabeledContent("Monat", value: sheet.monthTitle)
            if let number = sheet.personnelNumber {
                LabeledContent("Personalnummer", value: number)
            }
            LabeledContent {
                Text(TimesheetMath.money(sheet.hourlyRateEffective))
            } label: {
                Text("Stundenlohn")
                if !sheet.rateSource.isEmpty { Text(sheet.rateSource) }
            }
            LabeledContent("Akkordsatz je m²") {
                if mode.allowsPieceRate {
                    TextField("Akkordsatz", text: $pieceRateText, prompt: Text("Nicht gesetzt"))
                        .multilineTextAlignment(.trailing)
                        .keyboardType(.decimalPad)
                        .foregroundStyle(TimesheetMath.parseAmount(pieceRateText).isInvalid ? Theme.danger : Theme.textPrimary)
                        .frame(maxWidth: 160)
                        .accessibilityIdentifier("timesheetPieceRate")
                } else {
                    Text(sheet.header.pieceRate.map { TimesheetMath.money($0) } ?? "Nicht gesetzt")
                }
            }
            if let name = sheet.pieceworkUserName {
                LabeledContent("Akkordpflege", value: name)
            }
        } footer: {
            switch mode {
            case .piecework:
                Text("In der Akkordpflege sind nur die Akkordangaben änderbar.")
            case .readOnly:
                Text(sheet.status == .closed ? "Der Stundenzettel ist abgeschlossen." : "Sie können diesen Stundenzettel in diesem Status nur ansehen.")
            case .all:
                EmptyView()
            }
        }
    }

    /// iPad: Tabelle mit Kopfzeile, einer Zeile je Tag und Summenzeile.
    private func gridSection(_ sheet: Timesheet, metrics: TimesheetGridMetrics) -> some View {
        Section {
            TimesheetGridHeader(metrics: metrics)
            ForEach($rows) { $row in
                TimesheetGridRow(row: $row, mode: mode, metrics: metrics, focus: $focus, pieceRate: pieceRate,
                                 openDay: { editing = row }, move: { cell, step in move(from: cell, by: step) })
                    .listRowBackground(TimesheetRowBackground(tone: row.tone))
                    .contextMenu { rowMenu(row) }
            }
        } header: {
            Text("Tage")
        } footer: {
            if mode.isEditable {
                Text("Tippen Sie auf den Tag, um ihn in einem Fenster zu bearbeiten. Lange drücken zeigt weitere Aktionen.")
            }
        }
        .accessibilityIdentifier("timesheetGrid")
    }

    /// iPhone: ein Tag je Zeile; Tippen öffnet den Tag, Wischen übernimmt auf folgende Tage bzw. wie Vortag.
    private var compactSection: some View {
        Section("Tage") {
            ForEach(rows) { row in
                Group {
                    if mode.isEditable {
                        Button { editing = row } label: { TimesheetCompactRow(row: row) }
                            .foregroundStyle(.primary)
                    } else {
                        TimesheetCompactRow(row: row)
                    }
                }
                .listRowBackground(TimesheetRowBackground(tone: row.tone))
                .swipeActions(edge: .trailing) {
                    if mode == .all {
                        Button("Übernehmen", systemImage: "arrow.down.to.line") { copying = row }
                            .tint(Theme.accent)
                    }
                }
                .swipeActions(edge: .leading) {
                    if mode == .all, TimesheetEditing.sameAsPrevious(rows, date: row.date) != nil {
                        Button("Wie Vortag", systemImage: "arrow.uturn.down") { sameAsPrevious(row.date) }
                            .tint(.indigo)
                    }
                }
                .contextMenu { rowMenu(row) }
                .accessibilityIdentifier("timesheetDay-\(row.date)")
            }
        }
    }

    private func totalsSection(_ sheet: Timesheet) -> some View {
        let totals = TimesheetEditing.totals(rows, rate: sheet.hourlyRateEffective, supplement: sheet.supplementEffective)
        return Section("Summen") {
            LabeledContent("Arbeitsdauer", value: "\(totals.durationText) Std.")
            LabeledContent("Lohn", value: TimesheetMath.money(totals.wage))
            if sheet.supplementEffective != 0 {
                LabeledContent("Lohn gesamt", value: TimesheetMath.money(totals.total))
            }
            LabeledContent("Akkord", value: TimesheetMath.money(totals.piece))
            LabeledContent("m²", value: TimesheetMath.number(totals.area))
            LabeledContent("Tage auswärts", value: "\(totals.away)")
        }
        .monospacedDigit()
        .accessibilityIdentifier("timesheetTotals")
    }

    @ViewBuilder
    private func historySection(_ sheet: Timesheet) -> some View {
        if let history = sheet.history, !history.isEmpty {
            Section("Verlauf") {
                ForEach(Array(history.prefix(5).enumerated()), id: \.offset) { _, event in
                    VStack(alignment: .leading, spacing: 2) {
                        Text(event.text)
                        Text([APIDate.parse(event.at)?.formatted(date: .abbreviated, time: .shortened), event.userName, event.comment]
                            .compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: ", "))
                            .font(.footnote)
                            .foregroundStyle(Theme.textSecondary)
                    }
                    .accessibilityElement(children: .combine)
                }
            }
        }
    }

    @ViewBuilder
    private func rowMenu(_ row: TimesheetRow) -> some View {
        if mode.isEditable {
            Button("Tag bearbeiten", systemImage: "pencil") {
                editing = row
            }
        }
        if mode == .all {
            Button("Auf folgende Tage übernehmen", systemImage: "arrow.down.to.line") { copying = row }
            if TimesheetEditing.sameAsPrevious(rows, date: row.date) != nil {
                Button("Wie Vortag", systemImage: "arrow.uturn.down") { sameAsPrevious(row.date) }
            }
        }
        if mode.allows(.piece), TimesheetMath.parseAmount(row.pieceText) == .empty, let suggestion = row.suggestion(pieceRate: pieceRate) {
            Button("Akkordvorschlag übernehmen (\(TimesheetMath.money(suggestion)))", systemImage: "wand.and.stars") {
                if let index = rows.firstIndex(where: { $0.id == row.id }) { rows[index].pieceText = TimesheetMath.number(suggestion) }
            }
        }
    }

    /// Ein Tag zum Bearbeiten (großes Blatt). Beim Blättern zum Nachbartag wird der Tag übernommen (gespeichert wird
    /// wie gewohnt mit „Speichern“).
    private func dayEditor(_ row: TimesheetRow) -> some View {
        TimesheetDayEditor(row: row, rows: rows, mode: mode, pieceRate: pieceRate, commit: { changed in
            if let index = rows.firstIndex(where: { $0.id == changed.id }) { rows[index] = changed }
        }) { changed, copyAfterwards in
            if let index = rows.firstIndex(where: { $0.id == changed.id }) { rows[index] = changed }
            if copyAfterwards {
                Task {
                    // Erst wenn das Blatt geschlossen ist, das nächste öffnen.
                    try? await Task.sleep(for: .milliseconds(450))
                    copying = rows.first { $0.id == changed.id } ?? changed
                }
            }
        }
    }

    /// Tag der Zelle mit dem Tastaturfokus (iPad).
    private var focusedRow: TimesheetRow? {
        focus.flatMap { cell in rows.first { $0.date == cell.date } }
    }

    // MARK: Werkzeugleiste

    @ToolbarContentBuilder
    private var toolbarContent: some ToolbarContent {
        if dirty {
            ToolbarItem(placement: .cancellationAction) {
                Button("Verwerfen") { askDiscard = true }
                    .accessibilityIdentifier("timesheetDiscard")
            }
        }
        ToolbarItemGroup(placement: .primaryAction) {
            // Nur mit Änderungen: Ein gesperrter Knopf wäre auf der dunkelblauen Kopfzeile kaum lesbar.
            if mode.isEditable, dirty || busy {
                Button("Speichern") { Task { await save() } }
                    .fontWeight(.semibold)
                    .keyboardShortcut("s", modifiers: .command)
                    .disabled(!dirty || busy)
                    .accessibilityIdentifier("timesheetSave")
            }
            actionsMenu
        }
        ToolbarItemGroup(placement: .keyboard) {
            // iPad (Tabelle): gleiches Feld am Vortag bzw. Folgetag, Wie Vortag und Übernehmen für den Tag mit dem Fokus.
            if let cell = focus, let row = focusedRow {
                Button { move(from: cell, by: -1) } label: { Label("Vorheriger Tag", systemImage: "chevron.up") }
                    .disabled(TimesheetDayPosition(rows: rows, date: cell.date)?.previous == nil)
                    .accessibilityIdentifier("timesheetCellPrevious")
                Button { move(from: cell, by: 1) } label: { Label("Nächster Tag", systemImage: "chevron.down") }
                    .disabled(TimesheetDayPosition(rows: rows, date: cell.date)?.next == nil)
                    .accessibilityIdentifier("timesheetCellNext")
                if mode == .all {
                    Button("Wie Vortag") { sameAsPrevious(row.date) }
                        .disabled(TimesheetEditing.sameAsPrevious(rows, date: row.date) == nil)
                    Button("Übernehmen") {
                        focus = nil
                        copying = row
                    }
                    .accessibilityIdentifier("timesheetCellCopy")
                }
            }
            Spacer()
            Button("Fertig") { focus = nil }
        }
    }

    private var actionsMenu: some View {
        Menu {
            if let sheet {
                ForEach(TimesheetAction.available(sheet.can)) { action in
                    Button(action.title, systemImage: action.symbol) { start(action) }
                }
            }
            Section {
                Button("PDF ansehen und teilen", systemImage: "doc.richtext") { Task { await openPDF() } }
                Button("Neu laden", systemImage: "arrow.clockwise") { Task { await load() } }
                    .disabled(dirty)
            }
        } label: {
            if busy {
                ProgressView()
            } else {
                Label("Aktionen", systemImage: "ellipsis.circle")
            }
        }
        .disabled(sheet == nil || busy)
        .accessibilityIdentifier("timesheetActions")
    }

    // MARK: Abläufe

    private func load() async {
        guard let client = model.active?.client else {
            failure = .offline
            return
        }
        do throws(APIError) {
            apply(try await client.timesheet(id))
            failure = nil
        } catch {
            if sheet == nil { failure = error } else { toast = .error(error.message) }
            return
        }
        // Screenshot-Modus: einen Arbeitstag im Blatt zeigen bzw. in der Tabelle bearbeiten.
        if let scene = shotScene, scene.hasPrefix("stundenzettel-tag") || scene == "stundenzettel-bearbeiten", editing == nil {
            try? await Task.sleep(for: .milliseconds(500))
            guard let day = rows.first(where: { $0.dayType == .workday && $0.hasEntry }) else { return }
            if scene == "stundenzettel-bearbeiten" {
                focus = TimesheetCell(date: day.date, field: .end)
            } else {
                editing = day
            }
        }
    }

    private func apply(_ updated: Timesheet) {
        sheet = updated
        rows = TimesheetEditing.rows(updated)
        pieceRateText = updated.header.pieceRate.map { TimesheetMath.number($0) } ?? ""
    }

    @discardableResult
    private func save() async -> Bool {
        guard let client = model.active?.client, let current = sheet else { return false }
        focus = nil
        let request: TimesheetSaveRequest
        do throws(TimesheetInputError) {
            request = try TimesheetEditing.saveRequest(current, rows: rows, pieceRateText: mode.allowsPieceRate ? pieceRateText : nil)
        } catch {
            toast = .error(error.message)
            return false
        }
        busy = true
        defer { busy = false }
        do throws(APIError) {
            apply(try await client.saveTimesheet(current.id, request))
            toast = "Stundenzettel gespeichert"
            return true
        } catch {
            toast = .error(error == .offline
                           ? "Keine Verbindung zum Server. Ihre Eingaben bleiben hier erhalten; bitte speichern Sie, sobald eine Verbindung besteht."
                           : error.message)
            return false
        }
    }

    private func start(_ action: TimesheetAction) {
        switch action {
        case .handOver:
            Task {
                pieceworkUsers = (try? await model.active?.client.timesheetPieceworkUsers()) ?? []
                askHandOver = true
            }
        case .close:
            askClose = true
        case .reopen:
            reopenReason = ""
            askReopen = true
        case .return, .recall:
            Task { await run(action) }
        }
    }

    /// Ablaufschritt; ungespeicherte Änderungen werden vorher gespeichert.
    private func run(_ action: TimesheetAction, userId: UUID? = nil, comment: String? = nil) async {
        guard let client = model.active?.client, let current = sheet else { return }
        if dirty, mode.isEditable {
            guard await save() else { return }
        }
        busy = true
        defer { busy = false }
        do throws(APIError) {
            apply(try await client.timesheetWorkflow(current.id, action: action, userId: userId, comment: comment))
            toast = BannerMessage(kind: .success, text: action.doneText)
        } catch {
            toast = .error(error.message)
        }
    }

    /// PDF wie im Web (Querformat, Aufbau der Excel-Vorlage) in der Vorschau; dort auch Teilen und Drucken.
    private func openPDF() async {
        guard let client = model.active?.client, let current = sheet else { return }
        busy = true
        defer { busy = false }
        do throws(APIError) {
            let data = try await client.timesheetPDF(current.id)
            // Je Abruf eine eigene Datei: Die Vorschau zeigt sonst unter Umständen den vorigen Stand.
            let folder = FileManager.default.temporaryDirectory.appending(path: "Stundenzettel-\(UUID().uuidString)")
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: "Stundenzettel \(current.monthTitle) \(current.employeeName).pdf")
            try? data.write(to: url)
            pdfURL = url
        } catch {
            toast = .error(error.message)
        }
    }

    private func normalize(_ date: String) {
        if let index = rows.firstIndex(where: { $0.date == date }) { rows[index].normalize() }
    }

    /// Enter bzw. Pfeiltasten: gleiches Feld am nächsten (`step` 1) bzw. vorherigen Tag (`step` −1), wie in Excel. Nach dem
    /// letzten Tag endet die Eingabe.
    private func move(from cell: TimesheetCell, by step: Int) {
        guard let date = TimesheetDayPosition(rows: rows, date: cell.date)?.neighbor(step) else {
            if step > 0 { focus = nil }
            return
        }
        focus = TimesheetCell(date: date, field: cell.field)
    }

    private func sameAsPrevious(_ date: String) {
        guard let filled = TimesheetEditing.sameAsPrevious(rows, date: date), let index = rows.firstIndex(where: { $0.date == date }) else { return }
        rows[index] = filled
    }

    private func copy(from row: TimesheetRow, until: String, options: TimesheetCopyOptions) {
        normalize(row.date)
        let result = TimesheetEditing.copy(rows, from: row.date, until: until, options: options)
        rows = result.rows
        switch result.dates.count {
        case 0: toast = .warning("Kein passender Tag: Übernommen wird nur auf Arbeitstage ohne Art und ohne eigene Einträge.")
        case 1: toast = "Auf 1 Tag übernommen"
        default: toast = BannerMessage(kind: .success, text: "Auf \(result.dates.count) Tage übernommen")
        }
    }
}

// MARK: - Tabelle (iPad)

/// Spaltenbreiten der Tabelle; im Querformat breiter.
struct TimesheetGridMetrics {
    let day: CGFloat
    let time: CGFloat
    let pause: CGFloat
    let duration: CGFloat
    let kind: CGFloat
    let piece: CGFloat
    let workers: CGFloat
    let area: CGFloat
    let away: CGFloat
    let spacing: CGFloat
    /// Schmal (iPad 11 Zoll hochkant): Baustelle in einer zweiten Zeile statt in einer zu engen Spalte.
    let stacksSite: Bool

    init(width: CGFloat) {
        stacksSite = width < 880
        let wide = width >= 1000
        day = wide ? 92 : 70
        time = wide ? 64 : 54
        pause = wide ? 58 : 48
        duration = wide ? 56 : 46
        // Schmal (iPad hochkant): Art und Akkord knapper, damit die Baustelle lesbar bleibt.
        kind = wide ? 150 : 96
        piece = wide ? 92 : 68
        workers = wide ? 44 : 36
        area = wide ? 76 : 62
        away = 40
        spacing = wide ? 10 : 6
    }

    /// Abstand vom Rand bis zum Zeileninhalt in der gruppierten Liste (Rand der Liste und Einzug der Zeile), damit die feste
    /// Summenzeile unter den Spalten steht.
    static let listInset: CGFloat = 40
}

/// Hintergrund einer Zeile: Feiertag rot, Krankheit orange, Wochenende grau getönt.
struct TimesheetRowBackground: View {
    let tone: TimesheetDayTone

    var body: some View {
        Theme.surface
            .overlay(tint)
    }

    private var tint: Color {
        switch tone {
        case .holiday: Theme.danger.opacity(0.12)
        case .sick: Theme.warning.opacity(0.15)
        case .weekend: Color(uiColor: .systemFill).opacity(0.45)
        case .normal: Color.clear
        }
    }
}

extension TimesheetDayTone {
    /// Schriftfarbe für Tag und Art.
    var color: Color {
        switch self {
        case .holiday: Theme.danger
        case .sick: Theme.warning
        case .weekend: .secondary
        case .normal: .primary
        }
    }
}

struct TimesheetGridHeader: View {
    let metrics: TimesheetGridMetrics
    static let kindInset: CGFloat = 8

    var body: some View {
        HStack(spacing: metrics.spacing) {
            Text("Tag").frame(width: metrics.day, alignment: .leading)
            Text("Anfang").frame(width: metrics.time)
            Text("Ende").frame(width: metrics.time)
            Text("Pause").frame(width: metrics.pause)
            Text("Dauer").frame(width: metrics.duration, alignment: .trailing)
            // Abstand zur rechtsbündigen Dauer, sonst lesen sich die Köpfe als „Dauer Art“.
            Text("Art").padding(.leading, Self.kindInset).frame(width: metrics.kind, alignment: .leading)
            Text("Akkord").frame(width: metrics.piece, alignment: .trailing)
            Text("Arb.").frame(width: metrics.workers)
            Text("m²").frame(width: metrics.area, alignment: .trailing)
            if metrics.stacksSite {
                Spacer(minLength: 0)
            } else {
                Text("Baustelle").frame(maxWidth: .infinity, alignment: .leading)
            }
            Text("Ausw.").frame(width: metrics.away)
        }
        .font(.caption.weight(.semibold))
        .foregroundStyle(Theme.textSecondary)
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .accessibilityHidden(true)
    }
}

struct TimesheetGridRow: View {
    @Binding var row: TimesheetRow
    let mode: TimesheetEditMode
    let metrics: TimesheetGridMetrics
    var focus: FocusState<TimesheetCell?>.Binding
    let pieceRate: Double?
    /// Tag im Fenster öffnen.
    let openDay: () -> Void
    /// Fokus zum gleichen Feld am Nachbartag (−1 Vortag, +1 Folgetag).
    let move: (TimesheetCell, Int) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            cells
            if metrics.stacksSite, !row.site.isEmpty {
                // Bearbeiten im Fenster des Tages.
                Text(row.site)
                    .font(.footnote)
                    .foregroundStyle(Theme.textSecondary)
                    .lineLimit(1)
                    .padding(.leading, metrics.day + metrics.spacing)
            }
        }
        .font(.subheadline)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("timesheetDay-\(row.date)")
    }

    private var cells: some View {
        HStack(spacing: metrics.spacing) {
            dayButton.frame(width: metrics.day, alignment: .leading)
            cell(.start, text: $row.startText, width: metrics.time)
            cell(.end, text: $row.endText, width: metrics.time)
            cell(.pause, text: $row.pauseText, width: metrics.pause)
            Text(row.durationText)
                .monospacedDigit()
                .frame(width: metrics.duration, alignment: .trailing)
            kindCell.padding(.leading, TimesheetGridHeader.kindInset).frame(width: metrics.kind, alignment: .leading)
            cell(.piece, text: $row.pieceText, width: metrics.piece, alignment: .trailing,
                 prompt: row.suggestion(pieceRate: pieceRate).map { TimesheetMath.number($0) })
            cell(.workers, text: $row.workersText, width: metrics.workers)
            cell(.area, text: $row.areaText, width: metrics.area, alignment: .trailing)
            if metrics.stacksSite {
                Spacer(minLength: 0)
            } else {
                siteCell.frame(maxWidth: .infinity, alignment: .leading)
            }
            awayCell.frame(width: metrics.away)
        }
    }

    @ViewBuilder
    private var dayButton: some View {
        if mode.isEditable {
            Button(action: openDay) { dayCell }
                .buttonStyle(.borderless)
                .accessibilityLabel("\(row.dayText) bearbeiten")
                .accessibilityIdentifier("timesheetOpenDay-\(row.date)")
        } else {
            dayCell
        }
    }

    private var dayCell: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(row.dayText)
                .fontWeight(.semibold)
                .foregroundStyle(row.tone.color)
                .lineLimit(1)
            if let holiday = row.holidayName {
                Text(holiday)
                    .font(.caption2)
                    .foregroundStyle(Theme.danger)
                    .lineLimit(1)
            }
        }
    }

    @ViewBuilder
    private func cell(_ field: TimesheetField, text: Binding<String>, width: CGFloat, alignment: TextAlignment = .center,
                      prompt: String? = nil) -> some View {
        if mode.allows(field) {
            let invalid = row.invalid.contains(field)
            // Leere Zellen ohne Platzhalter (die Spaltenköpfe benennen sie); Akkord zeigt den Vorschlag grau.
            TextField(field.title, text: text, prompt: Text(prompt ?? ""))
                .multilineTextAlignment(alignment)
                .keyboardType(.numbersAndPunctuation)
                .autocorrectionDisabled()
                .monospacedDigit()
                .focused(focus, equals: TimesheetCell(date: row.date, field: field))
                .submitLabel(.next)
                .onSubmit { move(TimesheetCell(date: row.date, field: field), 1) }
                .onKeyPress(keys: [.upArrow, .downArrow]) { press in
                    move(TimesheetCell(date: row.date, field: field), press.key == .upArrow ? -1 : 1)
                    return .handled
                }
                .padding(.horizontal, 4)
                .padding(.vertical, 5)
                .background(invalid ? Theme.danger.opacity(0.18) : Color(uiColor: .tertiarySystemFill),
                            in: RoundedRectangle(cornerRadius: 6, style: .continuous))
                .frame(width: width)
                .accessibilityLabel("\(field.title), \(row.dayText)")
        } else {
            Text(text.wrappedValue)
                .monospacedDigit()
                .lineLimit(1)
                .frame(width: width, alignment: alignment == .trailing ? .trailing : .center)
        }
    }

    @ViewBuilder
    private var kindCell: some View {
        VStack(alignment: .leading, spacing: 0) {
            if mode.allows(.kind) {
                Menu {
                    Picker("Art", selection: $row.kind) {
                        ForEach(TimesheetKindChoice.allCases) { choice in
                            Text(choice.pickerTitle).tag(choice)
                        }
                    }
                } label: {
                    HStack(spacing: 4) {
                        if row.kind != .none {
                            Text(row.kind.title)
                                .foregroundStyle(row.tone.color)
                                .lineLimit(1)
                        }
                        Image(systemName: "chevron.up.chevron.down")
                            .imageScale(.small)
                            .foregroundStyle(Color(uiColor: .tertiaryLabel))
                    }
                }
                .buttonStyle(.borderless)
                .accessibilityLabel("Art, \(row.dayText)")
                .accessibilityValue(row.kind == .none ? "Keine" : row.kind.title)
            } else {
                Text(row.kind.title)
                    .foregroundStyle(row.tone.color)
                    .lineLimit(1)
            }
            if let hint = row.kindHint {
                Text(hint)
                    .font(.caption2)
                    .foregroundStyle(Theme.textSecondary)
                    .lineLimit(1)
            }
        }
    }

    @ViewBuilder
    private var siteCell: some View {
        if mode.allows(.site) {
            TextField("Baustelle", text: Binding(get: { row.site }, set: { value in
                // Freitext statt der gewählten Bauakte.
                row.site = value
                row.bauakteId = nil
            }), prompt: Text(""))
            .textFieldStyle(.plain)
            .lineLimit(1)
            .padding(.horizontal, 6)
            .padding(.vertical, 5)
            .background(Color(uiColor: .tertiarySystemFill), in: RoundedRectangle(cornerRadius: 6, style: .continuous))
            .focused(focus, equals: TimesheetCell(date: row.date, field: .site))
            .submitLabel(.next)
            .onSubmit { move(TimesheetCell(date: row.date, field: .site), 1) }
            .onKeyPress(keys: [.upArrow, .downArrow]) { press in
                move(TimesheetCell(date: row.date, field: .site), press.key == .upArrow ? -1 : 1)
                return .handled
            }
            .accessibilityLabel("Baustelle, \(row.dayText)")
        } else {
            Text(row.site)
                .lineLimit(1)
                .foregroundStyle(Theme.textSecondary)
        }
    }

    private var awayCell: some View {
        Button {
            row.away.toggle()
        } label: {
            Image(systemName: row.away ? "checkmark.circle.fill" : "circle")
                .foregroundStyle(row.away ? Color.accentColor : Color(uiColor: .tertiaryLabel))
                .frame(width: 32, height: 32)
                .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .disabled(!mode.allows(.away))
        .accessibilityLabel("Auswärts, \(row.dayText)")
        .accessibilityValue(row.away ? "Ja" : "Nein")
    }
}

/// Summenzeile unter der Tabelle (wie die Fußzeile im Web).
struct TimesheetGridTotals: View {
    let totals: TimesheetRowTotals
    let metrics: TimesheetGridMetrics

    private var wage: some View {
        Text("Lohn \(TimesheetMath.money(totals.wage))").foregroundStyle(Theme.textSecondary)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            columns
            if metrics.stacksSite { wage.padding(.leading, metrics.day + metrics.spacing) }
        }
        .font(.subheadline.weight(.semibold))
        .monospacedDigit()
        // Große Summen (z. B. 158:00 oder 1.067,00) verkleinert in einer Zeile statt umbrochen.
        .lineLimit(1)
        .minimumScaleFactor(0.7)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Summe: \(totals.durationText) Stunden, Akkord \(TimesheetMath.money(totals.piece)), \(TimesheetMath.number(totals.area)) m², Lohn \(TimesheetMath.money(totals.wage)), \(totals.away) Tage auswärts")
        .accessibilityIdentifier("timesheetGridTotals")
    }

    private var columns: some View {
        HStack(spacing: metrics.spacing) {
            Text("Summe").frame(width: metrics.day, alignment: .leading)
            Color.clear.frame(width: metrics.time * 2 + metrics.pause + metrics.spacing * 2, height: 1)
            Text(totals.durationText).frame(width: metrics.duration, alignment: .trailing)
            Color.clear.frame(width: metrics.kind, height: 1)
            Text(TimesheetMath.number(totals.piece)).frame(width: metrics.piece, alignment: .trailing)
            Color.clear.frame(width: metrics.workers, height: 1)
            Text(TimesheetMath.number(totals.area)).frame(width: metrics.area, alignment: .trailing)
            if metrics.stacksSite {
                Spacer(minLength: 0)
            } else {
                wage.frame(maxWidth: .infinity, alignment: .leading)
            }
            Text("\(totals.away)").frame(width: metrics.away)
        }
    }
}

// MARK: - Liste (iPhone)

struct TimesheetCompactRow: View {
    let row: TimesheetRow

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text(row.dayText)
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(row.tone.color)
                if let label = row.holidayName ?? (row.kind == .none ? nil : row.kind.title) {
                    Text(label)
                        .font(.caption)
                        .foregroundStyle(row.tone.color)
                        .lineLimit(2)
                }
            }
            .frame(width: 92, alignment: .leading)
            VStack(alignment: .leading, spacing: 2) {
                if !row.timesSummary.isEmpty {
                    Text(row.timesSummary)
                        .font(.subheadline)
                        .monospacedDigit()
                }
                if !row.site.isEmpty {
                    Text(row.site)
                        .font(.caption)
                        .foregroundStyle(Theme.textSecondary)
                        .lineLimit(1)
                }
                if let piece = row.pieceSummary {
                    Text(piece)
                        .font(.caption)
                        .foregroundStyle(Theme.textSecondary)
                }
                if row.away {
                    Label("Auswärts", systemImage: "car")
                        .font(.caption)
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Text(row.durationText)
                .font(.subheadline.monospacedDigit())
                .foregroundStyle(Theme.textSecondary)
        }
        .padding(.vertical, 2)
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

// MARK: - Blätter

/// Ein Tag zum Bearbeiten (großes Blatt): Zeit, Art, Akkord, Baustelle. Oben der Tag („Dienstag,
/// 8. Dezember“) und seine Lage („Tag 8 von 31“); unten wie in Mail Pfeile zum vorherigen bzw. nächsten Tag (auch per Wischen
/// nach links oder rechts und mit Befehlstaste und Pfeil). Beim Blättern wird der gezeigte Tag übernommen, am Monatsanfang
/// bzw. -ende ist der Pfeil gesperrt, bei ungültiger Eingabe ebenso. „Abbrechen“ verwirft nur die Änderungen am gezeigten Tag.
struct TimesheetDayEditor: View {
    @State private var row: TimesheetRow
    /// Stand des gezeigten Tages beim Öffnen bzw. Blättern (Änderungen erkennen).
    @State private var original: TimesheetRow
    /// Alle Tage des Stundenzettels (Stand der Tabelle) zum Blättern.
    let rows: [TimesheetRow]
    let mode: TimesheetEditMode
    let pieceRate: Double?
    /// Gezeigten Tag übernehmen, ohne das Blatt zu schließen (beim Blättern).
    let commit: (TimesheetRow) -> Void
    /// Geänderte Zeile und ob danach auf folgende Tage übernommen werden soll.
    let done: (TimesheetRow, Bool) -> Void
    @Environment(\.dismiss) private var dismiss
    @Environment(\.shotScene) private var shotScene
    @FocusState private var focused: TimesheetField?

    init(row: TimesheetRow, rows: [TimesheetRow], mode: TimesheetEditMode, pieceRate: Double?,
         commit: @escaping (TimesheetRow) -> Void, done: @escaping (TimesheetRow, Bool) -> Void) {
        _row = State(initialValue: row)
        _original = State(initialValue: row)
        self.rows = rows
        self.mode = mode
        self.pieceRate = pieceRate
        self.commit = commit
        self.done = done
    }

    private var position: TimesheetDayPosition? { TimesheetDayPosition(rows: rows, date: row.date) }

    /// Blättern nur mit gültigen Eingaben (sonst ginge die Eingabe verloren).
    private func canGo(_ step: Int) -> Bool { row.invalid.isEmpty && position?.neighbor(step) != nil }

    /// „Wie Vortag“ mit dem aktuellen Stand dieses Tages.
    private var sameAsPrevious: TimesheetRow? {
        guard mode == .all else { return nil }
        let current = rows.map { $0.date == row.date ? row : $0 }
        return TimesheetEditing.sameAsPrevious(current, date: row.date)
    }

    var body: some View {
        NavigationStack {
            form
                .pageTitle(TimesheetEditing.longDayTitle(row.date))
                .navigationBarTitleDisplayMode(.inline)
                .toolbar { toolbarContent }
                .simultaneousGesture(swipe)
        }
        .interactiveDismissDisabled(row != original)
        .task {
            // Screenshot-Modus: einmal zum nächsten Tag blättern.
            guard shotScene == "stundenzettel-tag-weiter" else { return }
            try? await Task.sleep(for: .milliseconds(900))
            go(1)
        }
        .accessibilityIdentifier("timesheetDayEditor")
    }

    private var form: some View {
        Form {
            if let holiday = row.holidayName {
                Section {
                    Label(holiday, systemImage: "flag")
                        .foregroundStyle(Theme.danger)
                }
            }
            Section("Arbeitszeit") {
                HStack(alignment: .top, spacing: Space.s) {
                    entry("Anfang", text: $row.startText, field: .start, prompt: "7:00", keyboard: .numbersAndPunctuation)
                    entry("Ende", text: $row.endText, field: .end, prompt: "16:30", keyboard: .numbersAndPunctuation)
                    entry("Pause", text: $row.pauseText, field: .pause, prompt: "0:30", keyboard: .numbersAndPunctuation)
                }
                .listRowSeparator(.hidden)
                Text("Kurz eingeben genügt: 7 oder 730, Pause in Minuten.")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                LabeledContent("Dauer", value: row.durationText.isEmpty ? "0:00" : row.durationText)
                    .monospacedDigit()
                if let filled = sameAsPrevious {
                    Button("Wie Vortag (\(filled.timesSummary))", systemImage: "arrow.uturn.down") { row = filled }
                        .accessibilityIdentifier("timesheetDaySameAsPrevious")
                }
            }
            Section {
                Picker("Art", selection: $row.kind) {
                    ForEach(TimesheetKindChoice.allCases) { choice in
                        Text(choice.pickerTitle).tag(choice)
                    }
                }
                .disabled(!mode.allows(.kind))
                .accessibilityIdentifier("timesheetDayKind")
            } footer: {
                if let hint = row.kindHint { Text(hint) }
            }
            Section {
                FieldBox("Baustelle") {
                    TextField("Name oder Ort", text: Binding(get: { row.site }, set: { value in
                        row.site = value
                        row.bauakteId = nil
                    }))
                    .focused($focused, equals: .site)
                    .disabled(!mode.allows(.site))
                    .basicsTextInput()
                }
            }
            MoreFields("Akkord, Auswärts, Notiz", isFilled: mode != .all || row.away || [row.pieceText, row.workersText, row.areaText, row.note].contains { !$0.isEmpty }) {
                Section("Akkord") {
                    HStack(alignment: .top, spacing: Space.s) {
                        entry("Akkord in €", text: $row.pieceText, field: .piece, prompt: "0,00", keyboard: .decimalPad)
                        entry("Arbeiter", text: $row.workersText, field: .workers, prompt: "1", keyboard: .numberPad)
                        entry("m²", text: $row.areaText, field: .area, prompt: "0,00", keyboard: .decimalPad)
                    }
                    .listRowSeparator(.hidden)
                    if mode.allows(.piece), let suggestion = row.suggestion(pieceRate: pieceRate),
                       TimesheetMath.parseAmount(row.pieceText).value != suggestion {
                        Button("Vorschlag übernehmen: \(TimesheetMath.money(suggestion))") {
                            row.pieceText = TimesheetMath.number(suggestion)
                        }
                    }
            }
            Section {
                Toggle("Auswärts (mehr als 8 Stunden)", isOn: $row.away)
                    .disabled(!mode.allows(.away))
                FieldBox("Notiz") {
                    TextField("z. B. Anfahrt geteilt", text: $row.note, axis: .vertical)
                        .lineLimit(1...4)
                        .focused($focused, equals: .note)
                        .disabled(!mode.allows(.note))
                        .basicsTextInput()
                }
            }
            }
            if mode == .all {
                Section {
                    Button("Auf folgende Tage übernehmen", systemImage: "arrow.down.to.line") { finish(copy: true) }
                        .disabled(!row.invalid.isEmpty)
                }
            }
        }
    }

    @ToolbarContentBuilder
    private var toolbarContent: some ToolbarContent {
        ToolbarItem(placement: .cancellationAction) {
            Button("Abbrechen") { dismiss() }
        }
        ToolbarItem(placement: .principal) {
            VStack(spacing: 0) {
                Text(TimesheetEditing.longDayTitle(row.date))
                    .font(.headline)
                    .foregroundStyle(row.tone == .weekend ? Theme.textPrimary : row.tone.color)
                if let position {
                    Text(position.text)
                        .font(.caption)
                        .foregroundStyle(Theme.textSecondary)
                        .accessibilityIdentifier("timesheetDayPosition")
                }
            }
            .lineLimit(1)
            .minimumScaleFactor(0.8)
            .accessibilityElement(children: .combine)
        }
        ToolbarItem(placement: .confirmationAction) {
            Button("Fertig") { finish(copy: false) }
                .disabled(!row.invalid.isEmpty)
                .accessibilityIdentifier("timesheetDayDone")
        }
        ToolbarItemGroup(placement: .bottomBar) {
            stepButtons(shortcuts: true)
            Spacer()
            if !row.invalid.isEmpty {
                Text("Bitte Eingabe prüfen")
                    .font(.footnote)
                    .foregroundStyle(Theme.danger)
            }
        }
        ToolbarItemGroup(placement: .keyboard) {
            stepButtons(shortcuts: false)
            Spacer()
            Button("Fertig") { focused = nil }
        }
    }

    /// Vorheriger und nächster Tag; die Tastenkürzel nur einmal (unten), nicht zusätzlich über der Tastatur.
    @ViewBuilder
    private func stepButtons(shortcuts: Bool) -> some View {
        Button { go(-1) } label: { Label("Vorheriger Tag", systemImage: "chevron.up") }
            .disabled(!canGo(-1))
            .keyboardShortcut(shortcuts ? KeyboardShortcut(.upArrow, modifiers: .command) : nil)
            .accessibilityIdentifier(shortcuts ? "timesheetDayPrevious" : "timesheetDayPreviousKeyboard")
        Button { go(1) } label: { Label("Nächster Tag", systemImage: "chevron.down") }
            .disabled(!canGo(1))
            .keyboardShortcut(shortcuts ? KeyboardShortcut(.downArrow, modifiers: .command) : nil)
            .accessibilityIdentifier(shortcuts ? "timesheetDayNext" : "timesheetDayNextKeyboard")
    }

    /// Waagerecht wischen wie im Kalender: nach links zum nächsten, nach rechts zum vorherigen Tag.
    private var swipe: some Gesture {
        DragGesture(minimumDistance: 40)
            .onEnded { value in
                let width = value.translation.width
                guard abs(width) > 90, abs(value.translation.height) < abs(width) / 2 else { return }
                go(width < 0 ? 1 : -1)
            }
    }

    private func entry(_ title: String, text: Binding<String>, field: TimesheetField, prompt: String, keyboard: UIKeyboardType) -> some View {
        FieldBox(title) {
            TextField(title, text: text, prompt: Text(prompt))
                .keyboardType(keyboard)
                .autocorrectionDisabled()
                .monospacedDigit()
                .foregroundStyle(row.invalid.contains(field) ? Theme.danger : Theme.textPrimary)
                .focused($focused, equals: field)
                .disabled(!mode.allows(field))
                .basicsTextInput()
        }
    }

    /// Zum Nachbartag blättern; der gezeigte Tag wird vorher übernommen.
    private func go(_ step: Int) {
        guard canGo(step), let date = position?.neighbor(step), let target = rows.first(where: { $0.date == date }) else { return }
        var result = row
        result.normalize()
        if result != original { commit(result) }
        withAnimation(.snappy) {
            row = target
            original = target
        }
    }

    private func finish(copy: Bool) {
        var result = row
        result.normalize()
        done(result, copy)
        dismiss()
    }
}

/// „Auf folgende Tage übernehmen“: bis Freitag oder Monatsende, welche Felder, ob Vorhandenes überschrieben wird.
struct TimesheetCopySheet: View {
    let row: TimesheetRow
    let last: String
    let apply: (String, TimesheetCopyOptions) -> Void
    @State private var options = TimesheetCopyOptions.standard
    @State private var untilWeek = true
    @Environment(\.dismiss) private var dismiss

    private var weekEnd: String { TimesheetEditing.copyUntilWeek(row.date, last: last) }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    FieldBox("Bis") {
                        FormChoice(values: [true, false], selection: $untilWeek, minWidth: 132, identifier: "timesheetCopyUntil") { week in
                            week ? "Ende der Woche, \(TimesheetEditing.shortDate(weekEnd))" : "Monatsende, \(TimesheetEditing.shortDate(last))"
                        }
                    }
                } footer: {
                    Text("Nur Arbeitstage ohne Abwesenheit.")
                }
                Section("Übernehmen") {
                    Toggle("Anfang, Ende und Pause", isOn: $options.times)
                    Toggle("Baustelle", isOn: $options.site)
                    Toggle("Akkord, Arbeiter und m²", isOn: $options.piece)
                    Toggle("Auswärts", isOn: $options.away)
                }
                Section {
                    Toggle("Vorhandene Einträge überschreiben", isOn: $options.overwrite)
                } footer: {
                    Text("Ohne diese Einstellung bleiben Tage mit eigenen Einträgen unverändert.")
                }
            }
            .pageTitle("Ab \(row.dayText) übernehmen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { dismiss() }
                }
            }
            .saveBar("Übernehmen", disabled: !options.copiesAnything, id: "timesheetCopyApply") {
                apply(untilWeek ? weekEnd : last, options)
                dismiss()
            }
        }
    }
}
