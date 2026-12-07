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
        .navigationTitle(sheet?.employeeName ?? "Stundenzettel")
        .navigationBarTitleDisplayMode(.inline)
        .navigationBarBackButtonHidden(dirty)
        .toolbar { toolbarContent }
        .task { if sheet == nil { await load() } }
        .onChange(of: focus) { old, _ in
            // Feld verlassen: Eingabe vereinheitlichen wie Excel nach Enter („7“ → 07:00).
            if let old { normalize(old.date) }
        }
        .sheet(item: $editing) { row in
            TimesheetDayEditor(row: row, mode: mode, pieceRate: pieceRate) { changed, copyAfterwards in
                if let index = rows.firstIndex(where: { $0.id == changed.id }) { rows[index] = changed }
                if copyAfterwards {
                    Task {
                        // Erst wenn das Blatt geschlossen ist, das nächste öffnen.
                        try? await Task.sleep(for: .milliseconds(450))
                        copying = changed
                    }
                }
            }
        }
        .sheet(item: $copying) { row in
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
                        .foregroundStyle(TimesheetMath.parseAmount(pieceRateText).isInvalid ? Color.red : Color.primary)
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
                Text("In der Akkordpflege lassen sich nur Akkord, Anzahl Arbeiter, m² und der Akkordsatz ändern.")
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
                TimesheetGridRow(row: $row, mode: mode, metrics: metrics, focus: $focus, pieceRate: pieceRate) { cell in advance(from: cell) }
                    .listRowBackground(TimesheetRowBackground(tone: row.tone))
                    .contextMenu { rowMenu(row) }
            }
            TimesheetGridTotals(totals: TimesheetEditing.totals(rows, rate: sheet.hourlyRateEffective, supplement: sheet.supplementEffective),
                                metrics: metrics)
        } header: {
            Text("Tage")
        } footer: {
            if mode.isEditable {
                Text("Uhrzeiten kurz tippen, z. B. 7 oder 1630; Pause als 30 oder 0:30. Lange drücken auf einen Tag: übernehmen auf folgende Tage, wie Vortag, Akkordvorschlag.")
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
                            .tint(.blue)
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
                            .foregroundStyle(.secondary)
                    }
                    .accessibilityElement(children: .combine)
                }
            }
        }
    }

    @ViewBuilder
    private func rowMenu(_ row: TimesheetRow) -> some View {
        if mode.isEditable {
            Button("Tag bearbeiten", systemImage: "pencil") { editing = row }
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
            if mode.isEditable {
                Button("Speichern") { Task { await save() } }
                    .fontWeight(.semibold)
                    .disabled(!dirty || busy)
                    .accessibilityIdentifier("timesheetSave")
            }
            actionsMenu
        }
        ToolbarItemGroup(placement: .keyboard) {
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
        // Screenshot-Modus: einen Arbeitstag im Blatt zeigen.
        if shotScene == "stundenzettel-tag", editing == nil {
            try? await Task.sleep(for: .milliseconds(500))
            editing = rows.first { $0.dayType == .workday && $0.hasEntry }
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

    /// Enter: gleiches Feld am nächsten Tag (wie in Excel).
    private func advance(from cell: TimesheetCell) {
        guard let index = rows.firstIndex(where: { $0.date == cell.date }), index + 1 < rows.count else {
            focus = nil
            return
        }
        focus = TimesheetCell(date: rows[index + 1].date, field: cell.field)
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

    init(width: CGFloat) {
        let wide = width >= 1000
        day = wide ? 92 : 70
        time = wide ? 64 : 54
        pause = wide ? 58 : 48
        duration = wide ? 56 : 46
        kind = wide ? 150 : 108
        piece = wide ? 92 : 74
        workers = wide ? 44 : 36
        area = wide ? 76 : 62
        away = 40
        spacing = wide ? 10 : 6
    }
}

/// Hintergrund einer Zeile: Feiertag rot, Krankheit orange, Wochenende grau getönt.
struct TimesheetRowBackground: View {
    let tone: TimesheetDayTone

    var body: some View {
        Color(uiColor: .secondarySystemGroupedBackground)
            .overlay(tint)
    }

    private var tint: Color {
        switch tone {
        case .holiday: Color.red.opacity(0.12)
        case .sick: Color.orange.opacity(0.15)
        case .weekend: Color(uiColor: .systemFill).opacity(0.45)
        case .normal: Color.clear
        }
    }
}

extension TimesheetDayTone {
    /// Schriftfarbe für Tag und Art.
    var color: Color {
        switch self {
        case .holiday: .red
        case .sick: .orange
        case .weekend: .secondary
        case .normal: .primary
        }
    }
}

struct TimesheetGridHeader: View {
    let metrics: TimesheetGridMetrics

    var body: some View {
        HStack(spacing: metrics.spacing) {
            Text("Tag").frame(width: metrics.day, alignment: .leading)
            Text("Anfang").frame(width: metrics.time)
            Text("Ende").frame(width: metrics.time)
            Text("Pause").frame(width: metrics.pause)
            Text("Dauer").frame(width: metrics.duration, alignment: .trailing)
            Text("Art").frame(width: metrics.kind, alignment: .leading)
            Text("Akkord").frame(width: metrics.piece, alignment: .trailing)
            Text("Arb.").frame(width: metrics.workers)
            Text("m²").frame(width: metrics.area, alignment: .trailing)
            Text("Baustelle").frame(maxWidth: .infinity, alignment: .leading)
            Text("Ausw.").frame(width: metrics.away)
        }
        .font(.caption.weight(.semibold))
        .foregroundStyle(.secondary)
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
    let submit: (TimesheetCell) -> Void

    var body: some View {
        HStack(spacing: metrics.spacing) {
            dayCell.frame(width: metrics.day, alignment: .leading)
            cell(.start, text: $row.startText, width: metrics.time)
            cell(.end, text: $row.endText, width: metrics.time)
            cell(.pause, text: $row.pauseText, width: metrics.pause)
            Text(row.durationText)
                .monospacedDigit()
                .frame(width: metrics.duration, alignment: .trailing)
            kindCell.frame(width: metrics.kind, alignment: .leading)
            cell(.piece, text: $row.pieceText, width: metrics.piece, alignment: .trailing,
                 prompt: row.suggestion(pieceRate: pieceRate).map { TimesheetMath.number($0) })
            cell(.workers, text: $row.workersText, width: metrics.workers)
            cell(.area, text: $row.areaText, width: metrics.area, alignment: .trailing)
            siteCell.frame(maxWidth: .infinity, alignment: .leading)
            awayCell.frame(width: metrics.away)
        }
        .font(.subheadline)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("timesheetDay-\(row.date)")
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
                    .foregroundStyle(.red)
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
                .onSubmit { submit(TimesheetCell(date: row.date, field: field)) }
                .padding(.horizontal, 4)
                .padding(.vertical, 5)
                .background(invalid ? Color.red.opacity(0.18) : Color(uiColor: .tertiarySystemFill),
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
                    .foregroundStyle(.secondary)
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
            .onSubmit { submit(TimesheetCell(date: row.date, field: .site)) }
            .accessibilityLabel("Baustelle, \(row.dayText)")
        } else {
            Text(row.site)
                .lineLimit(1)
                .foregroundStyle(.secondary)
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

    var body: some View {
        HStack(spacing: metrics.spacing) {
            Text("Summe").frame(width: metrics.day, alignment: .leading)
            Color.clear.frame(width: metrics.time * 2 + metrics.pause + metrics.spacing * 2, height: 1)
            Text(totals.durationText).frame(width: metrics.duration, alignment: .trailing)
            Color.clear.frame(width: metrics.kind, height: 1)
            Text(TimesheetMath.number(totals.piece)).frame(width: metrics.piece, alignment: .trailing)
            Color.clear.frame(width: metrics.workers, height: 1)
            Text(TimesheetMath.number(totals.area)).frame(width: metrics.area, alignment: .trailing)
            Text("Lohn \(TimesheetMath.money(totals.wage))")
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity, alignment: .leading)
                .lineLimit(1)
            Text("\(totals.away)").frame(width: metrics.away)
        }
        .font(.subheadline.weight(.semibold))
        .monospacedDigit()
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Summe: \(totals.durationText) Stunden, Akkord \(TimesheetMath.money(totals.piece)), \(TimesheetMath.number(totals.area)) m², Lohn \(TimesheetMath.money(totals.wage)), \(totals.away) Tage auswärts")
        .accessibilityIdentifier("timesheetGridTotals")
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
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
                if let piece = row.pieceSummary {
                    Text(piece)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
                if row.away {
                    Label("Auswärts", systemImage: "car")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Text(row.durationText)
                .font(.subheadline.monospacedDigit())
                .foregroundStyle(.secondary)
        }
        .padding(.vertical, 2)
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

// MARK: - Blätter

/// Ein Tag zum Bearbeiten (iPhone, und auf dem iPad über „Tag bearbeiten“): Zeit, Art, Akkord, Baustelle.
struct TimesheetDayEditor: View {
    @State private var row: TimesheetRow
    let mode: TimesheetEditMode
    let pieceRate: Double?
    /// Geänderte Zeile und ob danach auf folgende Tage übernommen werden soll.
    let done: (TimesheetRow, Bool) -> Void
    @Environment(\.dismiss) private var dismiss

    init(row: TimesheetRow, mode: TimesheetEditMode, pieceRate: Double?, done: @escaping (TimesheetRow, Bool) -> Void) {
        _row = State(initialValue: row)
        self.mode = mode
        self.pieceRate = pieceRate
        self.done = done
    }

    var body: some View {
        NavigationStack {
            Form {
                if let holiday = row.holidayName {
                    Section {
                        Label(holiday, systemImage: "flag")
                            .foregroundStyle(.red)
                    }
                }
                Section("Arbeitszeit") {
                    entry("Anfang", text: $row.startText, field: .start, prompt: "z. B. 7 oder 0730", keyboard: .numbersAndPunctuation)
                    entry("Ende", text: $row.endText, field: .end, prompt: "z. B. 1630", keyboard: .numbersAndPunctuation)
                    entry("Pause", text: $row.pauseText, field: .pause, prompt: "z. B. 30 oder 0:30", keyboard: .numbersAndPunctuation)
                    LabeledContent("Dauer", value: row.durationText.isEmpty ? "0:00" : row.durationText)
                        .monospacedDigit()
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
                Section("Akkord") {
                    entry("Akkord in €", text: $row.pieceText, field: .piece, prompt: "0,00", keyboard: .decimalPad)
                    entry("Anzahl Arbeiter", text: $row.workersText, field: .workers, prompt: "1", keyboard: .numberPad)
                    entry("m²", text: $row.areaText, field: .area, prompt: "0,00", keyboard: .decimalPad)
                    if mode.allows(.piece), let suggestion = row.suggestion(pieceRate: pieceRate),
                       TimesheetMath.parseAmount(row.pieceText).value != suggestion {
                        Button("Vorschlag übernehmen: \(TimesheetMath.money(suggestion))") {
                            row.pieceText = TimesheetMath.number(suggestion)
                        }
                    }
                }
                Section("Baustelle") {
                    TextField("Baustelle", text: Binding(get: { row.site }, set: { value in
                        row.site = value
                        row.bauakteId = nil
                    }))
                    .disabled(!mode.allows(.site))
                    Toggle("Auswärts (mehr als 8 Stunden)", isOn: $row.away)
                        .disabled(!mode.allows(.away))
                    TextField("Notiz", text: $row.note, axis: .vertical)
                        .lineLimit(1...4)
                        .disabled(!mode.allows(.note))
                }
                if mode == .all {
                    Section {
                        Button("Auf folgende Tage übernehmen", systemImage: "arrow.down.to.line") { finish(copy: true) }
                            .disabled(!row.invalid.isEmpty)
                    }
                }
            }
            .navigationTitle(row.dayText)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Fertig") { finish(copy: false) }
                        .disabled(!row.invalid.isEmpty)
                        .accessibilityIdentifier("timesheetDayDone")
                }
            }
        }
        .accessibilityIdentifier("timesheetDayEditor")
    }

    private func entry(_ title: String, text: Binding<String>, field: TimesheetField, prompt: String, keyboard: UIKeyboardType) -> some View {
        LabeledContent(title) {
            TextField(title, text: text, prompt: Text(prompt))
                .multilineTextAlignment(.trailing)
                .keyboardType(keyboard)
                .autocorrectionDisabled()
                .monospacedDigit()
                .foregroundStyle(row.invalid.contains(field) ? Color.red : Color.primary)
                .disabled(!mode.allows(field))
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
                    Picker("Bis", selection: $untilWeek) {
                        Text("Ende der Woche, \(TimesheetEditing.shortDate(weekEnd))").tag(true)
                        Text("Monatsende, \(TimesheetEditing.shortDate(last))").tag(false)
                    }
                } footer: {
                    Text("Übernommen wird auf Arbeitstage ohne Urlaub, Krankheit oder Feiertag.")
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
            .navigationTitle("Ab \(row.dayText) übernehmen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Übernehmen") {
                        apply(untilWeek ? weekEnd : last, options)
                        dismiss()
                    }
                    .disabled(!options.copiesAnything)
                    .accessibilityIdentifier("timesheetCopyApply")
                }
            }
        }
        .presentationDetents([.medium, .large])
    }
}
