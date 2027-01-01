import EstrichCore
import QuickLook
import SwiftUI

/// Aufmaß bearbeiten. iPhone: Übersicht mit den Flächen, eine Fläche öffnet sich als eigene Seite. iPad: Flächen links, die gewählte
/// Fläche mit ihren Maßen rechts.
struct TakeOffEditor: View {
    let store: TakeOffStore
    let bauakte: Bauakte
    let canEdit: Bool
    let permissions: Set<String>
    let onDeleted: () -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.shotScene) private var shotScene
    @State private var selected: UUID?
    @State private var pushed: UUID?
    @State private var editing: TakeOffAreaDraft?
    @State private var editsHead = false
    @State private var question: Question?
    @State private var pdfURL: URL?
    @State private var isBusy = false
    @State private var toast: BannerMessage?
    @State private var context = FloorContext()
    @State private var screeds: [String] = BauakteProject.ScreedType.allCases.map(\.title)

    enum Question: String, Identifiable {
        case finalize, delete
        var id: String { rawValue }
    }

    private var isWide: Bool { sizeClass == .regular }
    private var edits: Bool { canEdit && !store.isFinal }

    var body: some View {
        content
            .pageTitle(store.sheet.title)
            .toolbar { ToolbarItem(placement: .primaryAction) { menu } }
            .largeSheet(item: $editing) { draft in areaForm(draft) }
            .largeSheet(isPresented: $editsHead) { TakeOffHeadForm(store: store) { editsHead = false } }
            .confirmationDialog(question == .delete ? "Aufmaß löschen?" : "Aufmaß abschließen?",
                                isPresented: Binding { question != nil } set: { if !$0 { question = nil } },
                                titleVisibility: .visible, presenting: question) { which in
                if which == .delete {
                    Button("Löschen", role: .destructive) { Task { await delete() } }
                } else {
                    Button("Abschließen") { Task { await run(.finalize) } }
                }
            } message: { which in
                Text(which == .delete ? "Das Aufmaß mit allen Maßen wird gelöscht."
                                      : "Das Aufmaßblatt wird als PDF in der Bauakte abgelegt. Danach lässt sich nichts mehr ändern, bis das Aufmaß wieder geöffnet wird.")
            }
            .quickLookPreview($pdfURL)
            .toast($toast)
            .task { await prepare() }
    }

    @ViewBuilder
    private var content: some View {
        if isWide {
            HStack(spacing: 0) {
                overview.frame(width: 360)
                Theme.separator.frame(width: 1).ignoresSafeArea(edges: .bottom)
                if let id = selected, store.area(id) != nil {
                    page(id).id(id)
                } else {
                    EmptyStateView(symbol: "square.dashed", title: "Keine Fläche gewählt", message: "Links eine Fläche antippen oder eine neue anlegen.")
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .background(Theme.canvas)
                }
            }
        } else {
            overview
                .navigationDestination(item: $pushed) { id in
                    page(id).pageTitle(store.area(id)?.name ?? "Fläche")
                }
        }
    }

    private func page(_ id: UUID) -> some View {
        TakeOffAreaPage(store: store, areaId: id, canEdit: edits) { editing = TakeOffAreaDraft(area: $0, isNew: false) }
    }

    private func areaForm(_ draft: TakeOffAreaDraft) -> some View {
        TakeOffAreaForm(draft: draft, context: context, screeds: screeds) { area in
            editing = nil
            guard let area else { return }
            if draft.isNew {
                store.change { $0.areas.append(area) }
                show(area.id)
            } else {
                store.changeArea(area.id) { $0 = area }
            }
        } onDelete: {
            editing = nil
            pushed = nil
            let id = draft.area.id
            selected = store.sheet.areas.first { $0.id != id }?.id
            store.change { $0.areas.removeAll { $0.id == id } }
        }
    }

    // MARK: Übersicht

    private var overview: some View {
        List {
            stateSection
            figures
            areas
            Section {
                detailRow("Gemessen am", CalendarDay.date(store.sheet.measuredOn)?.formatted(date: .numeric, time: .omitted) ?? store.sheet.measuredOn)
                detailRow("Gemessen nach", store.sheet.basis.title)
                if let note = store.sheet.note, !note.isEmpty { Text(note).foregroundStyle(Theme.textPrimary) }
                if edits {
                    Button("Angaben bearbeiten", systemImage: "pencil") { editsHead = true }
                        .foregroundStyle(Theme.accent)
                        .accessibilityIdentifier("takeOffHead")
                }
            } header: {
                Text("Angaben")
            } footer: {
                Text(store.sheet.rules.text)
            }
            if edits, !store.sheet.areas.isEmpty {
                Button { question = .finalize } label: { Label("Aufmaß abschließen", systemImage: "checkmark") }
                    .secondaryActionStyle()
                    .disabled(isBusy)
                    .accessibilityIdentifier("takeOffFinalize")
            }
        }
        .accessibilityIdentifier("takeOffOverview")
    }

    @ViewBuilder
    private var stateSection: some View {
        Section {
            HStack(spacing: Space.s) {
                TakeOffStatusMark(status: store.sheet.status)
                Spacer(minLength: 0)
                if !store.isFinal {
                    Text(store.stateText)
                        .font(Typo.subhead)
                        .foregroundStyle(store.stateText == "Nicht gespeichert" ? Theme.danger : Theme.textSecondary)
                        .accessibilityIdentifier("takeOffState")
                }
            }
            .freeRow()
            if case let .failed(text) = store.state {
                NoticeLine(tone: .danger, text: text, symbol: "exclamationmark.triangle", actionTitle: store.hasConflict ? "Neu laden" : "Erneut") {
                    Task {
                        if store.hasConflict, let problem = await store.reload() { toast = .error(problem) } else { await store.save() }
                    }
                }
            }
        }
    }

    private var figures: some View {
        Section {
            ForEach(store.sheet.result.figures) { figure in detailRow(figure.label, "\(figure.value) \(figure.unit)") }
        } header: {
            Text("Ergebnis")
        } footer: {
            if store.sheet.result.hasProblems { Text("Einzelne Maße sind unvollständig und noch nicht gerechnet.").foregroundStyle(Theme.warning) }
        }
    }

    private var areas: some View {
        Section {
            ForEach(store.sheet.areas) { area in
                areaRow(area).selectedRow(isWide && selected == area.id)
            }
            if edits {
                Button("Fläche hinzufügen", systemImage: "plus") { addArea() }
                    .foregroundStyle(Theme.accent)
                    .accessibilityIdentifier("takeOffAddArea")
            }
        } header: {
            Text("Flächen")
        }
    }

    private func areaRow(_ area: TakeOffArea) -> some View {
        let result = store.sheet.result(of: area.id)
        let hasProblem = result?.lines.contains { $0.problem != nil } == true
        return Button { show(area.id) } label: {
            HStack(spacing: Space.s) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(area.title).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                    Text(area.detail(result)).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    if hasProblem { Text("Maße unvollständig").font(Typo.subheadStrong).foregroundStyle(Theme.warning) }
                }
                .multilineTextAlignment(.leading)
                .frame(maxWidth: .infinity, alignment: .leading)
                Text("\(TakeOffText.number(result?.net ?? 0)) m²")
                    .font(Typo.subheadStrong.monospacedDigit())
                    .foregroundStyle(Theme.accent)
                    .fixedSize()
                if !isWide { Chevron() }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier("takeOffArea-\(area.name)")
    }

    private func detailRow(_ label: String, _ value: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Text(label).foregroundStyle(Theme.textSecondary)
            Spacer(minLength: 0)
            Text(value).font(Typo.subheadStrong.monospacedDigit()).foregroundStyle(Theme.textPrimary).multilineTextAlignment(.trailing)
        }
        .font(Typo.subhead)
        .accessibilityElement(children: .combine)
    }

    private var menu: some View {
        Menu {
            Button("Aufmaßblatt als PDF", systemImage: "doc.text") { Task { await openPDF() } }
            if store.isFinal {
                if canEdit {
                    Button("Wieder öffnen", systemImage: "lock.open") { Task { await run(.reopen) } }
                }
            } else if canEdit {
                if permissions.contains("bauakten.edit"), !store.sheet.areas.isEmpty {
                    Button("In Räume übernehmen", systemImage: "square.grid.2x2") {
                        Task { await run(.applyToRooms) }
                    }
                }
                Section { Button("Löschen", systemImage: "trash", role: .destructive) { question = .delete } }
            }
        } label: {
            Label { Text("Weitere Aktionen") } icon: { Image.moreVertical }
        }
        .disabled(isBusy)
        .accessibilityIdentifier("takeOffMenu")
    }

    // MARK: Abläufe

    private func show(_ id: UUID) {
        if isWide { selected = id } else { pushed = id }
    }

    /// Neue Fläche mit den Angaben der letzten: Geschoss, Estrichart, Dicke und Heizestrich wiederholen sich meist.
    private func addArea() {
        let last = store.sheet.areas.last
        let area = TakeOffArea(floor: last?.floor ?? context.last?.floor, name: "", screedType: last?.screedType,
                               thicknessMillimeters: last?.thicknessMillimeters, heated: last?.heated ?? false)
        editing = TakeOffAreaDraft(area: area, isNew: true)
    }

    private func prepare() async {
        if isWide, selected == nil { selected = store.sheet.areas.first?.id }
        if shotScene == "aufmass-flaeche" || shotScene == "aufmass-zeile", let first = store.sheet.areas.first { show(first.id) }
        context = await FloorContext.load(model, bauakteId: bauakte.id)
        if let names = try? await model.active?.client.screedNames(), !names.isEmpty { screeds = names }
    }

    private func run(_ action: TakeOffStore.Action) async {
        isBusy = true
        defer { isBusy = false }
        if let problem = await store.perform(action) { toast = .error(problem) } else { toast = .success(action.done) }
    }

    private func delete() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            try await client.deleteTakeOff(store.id)
            onDeleted()
        } catch {
            toast = .error(error.message)
        }
    }

    private func openPDF() async {
        isBusy = true
        defer { isBusy = false }
        guard await store.save() else {
            toast = .error("Bitte zuerst die Eingaben speichern.")
            return
        }
        do throws(APIError) {
            let data = try await store.pdf()
            let folder = FileManager.default.temporaryDirectory.appending(path: "Vorschau", directoryHint: .isDirectory)
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: "Aufmass \(bauakte.number ?? "") Nr \(store.sheet.number).pdf")
            do {
                try data.write(to: url, options: [.atomic, .completeFileProtection])
                pdfURL = url
            } catch {
                toast = .error("Das PDF konnte nicht gespeichert werden.")
            }
        } catch {
            toast = .error(error.message)
        }
    }
}

/// Eine Fläche mit ihren Maßen. Die häufigen Maße stehen als große Kacheln bereit, ein Tipp öffnet die Eingabe.
struct TakeOffAreaPage: View {
    let store: TakeOffStore
    let areaId: UUID
    let canEdit: Bool
    let editArea: (TakeOffArea) -> Void

    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var line: TakeOffLineDraft?

    private static let common: [TakeOffKind] = [.area, .opening, .edgeStrip, .movementJoint, .measuringPoint]

    private static func symbol(_ kind: TakeOffKind) -> String {
        switch kind {
        case .area: "square"
        case .opening: "square.dashed"
        case .edgeStrip: "rectangle"
        case .movementJoint: "arrow.left.and.right"
        default: "drop"
        }
    }

    var body: some View {
        List {
            if let area = store.area(areaId) {
                let result = store.sheet.result(of: areaId)
                head(area, result)
                if canEdit { adding }
                if !area.lines.isEmpty {
                    Section {
                        ForEach(Array(area.lines.enumerated()), id: \.offset) { index, item in
                            row(item, result: result?.lines.indices.contains(index) == true ? result?.lines[index] : nil, index: index)
                        }
                    } header: {
                        Text("Maße")
                    }
                }
                if let note = area.note, !note.isEmpty {
                    Section("Bemerkung") { Text(note) }
                }
            }
        }
        .accessibilityIdentifier("takeOffAreaPage")
        .largeSheet(item: $line) { draft in
            TakeOffLineForm(draft: draft) { new in
                line = nil
                guard let new else { return }
                store.changeArea(areaId) { area in
                    if let index = draft.index, area.lines.indices.contains(index) { area.lines[index] = new } else { area.lines.append(new) }
                }
            } onDelete: {
                line = nil
                store.changeArea(areaId) { area in
                    if let index = draft.index, area.lines.indices.contains(index) { area.lines.remove(at: index) }
                }
            }
        }
        .task {
            if shotScene == "aufmass-zeile", let first = store.area(areaId)?.lines.first {
                try? await Task.sleep(for: .milliseconds(700))
                line = TakeOffLineDraft(index: 0, input: TakeOffLineInput(first))
            }
        }
    }

    private func head(_ area: TakeOffArea, _ result: TakeOffAreaResult?) -> some View {
        Section {
            HStack(alignment: .top, spacing: Space.m) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(area.title).font(Typo.headline).foregroundStyle(Theme.textPrimary)
                    Text(area.detail(result)).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                if canEdit {
                    Button { editArea(area) } label: {
                        Image(systemName: "pencil").frame(width: Size.minTap, height: Size.minTap).contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .foregroundStyle(Theme.accent)
                    .accessibilityLabel("Fläche bearbeiten")
                    .accessibilityIdentifier("takeOffEditArea")
                }
            }
            HStack(spacing: Space.m) {
                figure("Fläche", TakeOffText.number(result?.net ?? 0), "m²")
                figure("Abgezogen", TakeOffText.number(result?.deduction ?? 0), "m²")
                figure("Volumen", TakeOffText.number(result?.volume ?? 0), "m³")
            }
        }
    }

    private func figure(_ label: String, _ value: String, _ unit: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(label).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            Text("\(value) \(unit)").font(Typo.bodyStrong.monospacedDigit()).foregroundStyle(Theme.textPrimary)
                .lineLimit(1).minimumScaleFactor(0.7)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
    }

    private var adding: some View {
        Section {
            TileGrid(columns: sizeClass == .regular ? 6 : 3) {
                ForEach(Self.common) { kind in
                    ActionTile(title: kind.title, symbol: Self.symbol(kind), tone: kind.isArea ? .blue : .amber) { add(kind) }
                        .accessibilityIdentifier("takeOffAdd-\(kind.rawValue)")
                }
                ActionTile(title: "Weitere", symbol: "plus", tone: .grey) { add(.controlJoint) }
                    .accessibilityIdentifier("takeOffAddOther")
            }
            .freeCardRow()
        } header: {
            Text("Maß hinzufügen")
        }
    }

    private func add(_ kind: TakeOffKind) { line = TakeOffLineDraft(index: nil, input: TakeOffLineInput(kind: kind)) }

    private func row(_ item: TakeOffLine, result: TakeOffLineResult?, index: Int) -> some View {
        let shown = TakeOffText.result(item, result)
        return Button { line = TakeOffLineDraft(index: index, input: TakeOffLineInput(item)) } label: {
            HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                VStack(alignment: .leading, spacing: 3) {
                    Text([item.kind.title, item.text].compactMap { $0 }.joined(separator: ", ")).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                    Text(item.formulaText).font(Typo.subhead.monospacedDigit()).foregroundStyle(Theme.textSecondary)
                    if let remark = shown.remark {
                        Text(remark).font(Typo.subhead).foregroundStyle(shown.isProblem ? Theme.warning : Theme.textSecondary)
                    }
                }
                .multilineTextAlignment(.leading)
                .frame(maxWidth: .infinity, alignment: .leading)
                if let value = shown.value {
                    Text(value).font(Typo.subheadStrong.monospacedDigit()).foregroundStyle(Theme.accent).fixedSize()
                }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(!canEdit)
        .accessibilityIdentifier("takeOffLine-\(index)")
    }
}
