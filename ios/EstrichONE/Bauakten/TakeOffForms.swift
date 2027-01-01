import EstrichCore
import SwiftUI

struct TakeOffAreaDraft: Identifiable {
    let area: TakeOffArea
    let isNew: Bool
    var id: UUID { area.id }
}

struct TakeOffLineDraft: Identifiable {
    let id = UUID()
    /// Stelle der Zeile; `nil` für eine neue.
    let index: Int?
    let input: TakeOffLineInput
}

/// Angaben einer Fläche: Geschoss, Bezeichnung, Estrichart und Dicke.
struct TakeOffAreaForm: View {
    let draft: TakeOffAreaDraft
    let context: FloorContext
    let screeds: [String]
    let onDone: (TakeOffArea?) -> Void
    let onDelete: () -> Void

    @State private var floor: String
    @State private var name: String
    @State private var screed: String
    @State private var thickness: String
    @State private var heated: Bool
    @State private var points: String
    @State private var note: String

    init(draft: TakeOffAreaDraft, context: FloorContext, screeds: [String], onDone: @escaping (TakeOffArea?) -> Void, onDelete: @escaping () -> Void) {
        self.draft = draft
        self.context = context
        self.screeds = screeds
        self.onDone = onDone
        self.onDelete = onDelete
        let area = draft.area
        _floor = State(initialValue: area.floor ?? "")
        _name = State(initialValue: area.name)
        _screed = State(initialValue: area.screedType ?? "")
        _thickness = State(initialValue: area.thicknessMillimeters.map(String.init) ?? "")
        _heated = State(initialValue: area.heated)
        _points = State(initialValue: area.thicknessPoints.map(String.init).joined(separator: "; "))
        _note = State(initialValue: area.note ?? "")
    }

    private var trimmedName: String { name.trimmingCharacters(in: .whitespacesAndNewlines) }
    /// Der Server nimmt 10 bis 300 mm an.
    private var thicknessProblem: Bool {
        guard !thickness.isEmpty else { return false }
        return Int(thickness).map { !(10...300).contains($0) } ?? true
    }

    private var screedChoices: [String] { screed.isEmpty || screeds.contains(screed) ? screeds : screeds + [screed] }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    FieldBox("Geschoss") { FloorChips(choices: context.choices, selection: $floor) }
                    FormTextField(title: "Raum oder Bereich", text: $name, prompt: "z. B. Wohnen", required: true, dictation: true, identifier: "takeOffAreaName")
                    FormPicker("Estrichart", selection: $screed) {
                        Text("Keine Angabe").tag("")
                        ForEach(screedChoices, id: \.self) { Text($0).tag($0) }
                    }
                    FormNumberField(title: "Nenndicke", text: $thickness, unit: "mm", prompt: "65", decimals: false,
                                    hint: thicknessProblem ? "Bitte 10 bis 300 mm eingeben." : nil, identifier: "takeOffThickness")
                    FieldBox("Heizestrich") {
                        FormChoice(values: [true, false], selection: $heated, identifier: "takeOffHeated") { $0 ? "Ja" : "Nein" }
                    }
                }
                MoreFields("Gemessene Dicken, Bemerkung", isFilled: !points.isEmpty || !note.isEmpty) {
                    FormTextField(title: "Gemessene Dicken in mm", text: $points, prompt: "z. B. 62; 65; 70",
                                  hint: "Mit Messpunkten rechnet das Volumen mit dem Mittelwert.", identifier: "takeOffPoints")
                    FormTextField(title: "Bemerkung", text: $note, lines: 2...6, dictation: true, identifier: "takeOffAreaNote")
                }
                if !draft.isNew {
                    Button("Fläche löschen", systemImage: "trash", role: .destructive, action: onDelete)
                        .foregroundStyle(Theme.danger)
                        .accessibilityIdentifier("takeOffDeleteArea")
                }
            }
            .pageTitle(draft.isNew ? "Neue Fläche" : "Fläche")
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { onDone(nil) } } }
            .saveBar("Übernehmen", disabled: trimmedName.isEmpty || thicknessProblem, id: "takeOffSaveArea") { finish() }
        }
    }

    private func finish() {
        var area = draft.area
        area.floor = floor.isEmpty ? nil : floor
        area.name = trimmedName
        area.screedType = screed.isEmpty ? nil : screed
        area.thicknessMillimeters = Int(thickness)
        area.heated = heated
        area.thicknessPoints = TakeOffLineInput.thicknessPoints(points)
        let text = note.trimmingCharacters(in: .whitespacesAndNewlines)
        area.note = text.isEmpty ? nil : text
        onDone(area)
    }
}

/// Ein Maß: Länge und Breite, fertiges Maß oder Rechenansatz, dazu Anzahl und Bezeichnung.
struct TakeOffLineForm: View {
    let draft: TakeOffLineDraft
    let onDone: (TakeOffLine?) -> Void
    let onDelete: () -> Void

    @State private var input: TakeOffLineInput
    @State private var shownProblem: String?

    init(draft: TakeOffLineDraft, onDone: @escaping (TakeOffLine?) -> Void, onDelete: @escaping () -> Void) {
        self.draft = draft
        self.onDone = onDone
        self.onDelete = onDelete
        _input = State(initialValue: draft.input)
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    FormPicker("Art", selection: $input.kind) {
                        ForEach(TakeOffKind.allCases) { Text($0.title).tag($0) }
                    }
                    FieldBox("Eingabe als") {
                        FormChoice(values: input.modes, selection: $input.mode, identifier: "takeOffMode") { input.title(of: $0) }
                    }
                    measure
                    FormNumberField(title: "Anzahl", text: $input.count, unit: "mal", prompt: "1", identifier: "takeOffCount")
                    if input.kind == .interruption {
                        FormPicker("Gehört zu", selection: $input.target) {
                            ForEach(TakeOffKind.lengths) { Text($0.title).tag($0) }
                        }
                    }
                    if input.kind == .opening, input.mode != .size {
                        FormTextField(title: "Umfang in m", text: $input.perimeter, prompt: "z. B. 3,40", hint: "Für das Anarbeiten abgezogener Aussparungen.",
                                      identifier: "takeOffPerimeter")
                    }
                    FormTextField(title: "Bezeichnung", text: $input.text, prompt: "z. B. Nische", dictation: true, identifier: "takeOffLineText")
                }
                if let shownProblem { Text(shownProblem).foregroundStyle(Theme.danger) }
                if draft.index != nil {
                    Button("Maß löschen", systemImage: "trash", role: .destructive, action: onDelete)
                        .foregroundStyle(Theme.danger)
                        .accessibilityIdentifier("takeOffDeleteLine")
                }
            }
            .pageTitle(input.kind.title)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { onDone(nil) } } }
            .saveBar("Übernehmen", id: "takeOffSaveLine") {
                shownProblem = input.missing
                if shownProblem == nil { onDone(input.line) }
            }
        }
    }

    @ViewBuilder
    private var measure: some View {
        switch input.mode {
        case .size:
            HStack(alignment: .top, spacing: Space.m) {
                FormNumberField(title: "Länge", text: $input.length, unit: "m", prompt: "0,00", identifier: "takeOffLength")
                FormNumberField(title: "Breite", text: $input.width, unit: "m", prompt: "0,00", identifier: "takeOffWidth")
            }
            .freeRow()
        case .total:
            FormNumberField(title: input.title(of: .total), text: $input.total, unit: input.kind.unit, identifier: "takeOffTotal")
        case .formula:
            FormTextField(title: "Rechenansatz", text: $input.formula, prompt: "z. B. (4,20 + 1,50) * 3,85", hint: "Erlaubt sind + - * / und Klammern.",
                          identifier: "takeOffFormula")
        }
    }
}

/// Bezeichnung, Datum, Grundlage und Bemerkung des Aufmaßes.
struct TakeOffHeadForm: View {
    let store: TakeOffStore
    let onDone: () -> Void

    @State private var title: String
    @State private var day: Date
    @State private var basis: TakeOffBasis
    @State private var note: String

    init(store: TakeOffStore, onDone: @escaping () -> Void) {
        self.store = store
        self.onDone = onDone
        _title = State(initialValue: store.sheet.title)
        _day = State(initialValue: CalendarDay.date(store.sheet.measuredOn) ?? .now)
        _basis = State(initialValue: store.sheet.basis)
        _note = State(initialValue: store.sheet.note ?? "")
    }

    private var trimmedTitle: String { title.trimmingCharacters(in: .whitespacesAndNewlines) }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    FormTextField(title: "Bezeichnung", text: $title, required: true, dictation: true, identifier: "takeOffHeadTitle")
                    FormDate("Gemessen am", selection: $day, displayedComponents: .date)
                    FieldBox("Gemessen nach") {
                        FormChoice(values: TakeOffBasis.allCases, selection: $basis, identifier: "takeOffHeadBasis") { $0.title }
                    }
                    FormTextField(title: "Bemerkung", text: $note, lines: 2...6, dictation: true, identifier: "takeOffHeadNote")
                }
            }
            .pageTitle("Angaben")
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: onDone) } }
            .saveBar("Übernehmen", disabled: trimmedTitle.isEmpty, id: "takeOffSaveHead") {
                let text = note.trimmingCharacters(in: .whitespacesAndNewlines)
                store.change { sheet in
                    sheet.title = trimmedTitle
                    sheet.measuredOn = CalendarDay.string(day)
                    sheet.basis = basis
                    sheet.note = text.isEmpty ? nil : text
                }
                onDone()
            }
        }
    }
}
