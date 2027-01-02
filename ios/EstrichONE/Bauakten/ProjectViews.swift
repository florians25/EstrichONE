import EstrichCore
import SwiftUI

/// Eingabe der Werte des Bauvorhabens (Anlage und Bearbeiten): Objekt, Fläche, Estrich, Aufbau, Dämmung, Baustelle vor Ort
/// und – bei der Anlage – der geplante Zeitraum. Alles optional; Einheiten stehen am Feld.
struct ProjectFields: View {
    @Binding var project: BauakteProject
    /// Nur bei der Anlage (der Zeitraum wird danach im Büro geplant).
    var plannedStart: Binding<String?>? = nil
    var plannedEnd: Binding<String?>? = nil

    var body: some View {
        Section {
            FormPicker("Objektart", selection: $project.objectType) {
                Text("Keine Angabe").tag(BauakteProject.ObjectType?.none)
                ForEach(BauakteProject.ObjectType.allCases) { Text($0.title).tag(Optional($0)) }
            }
            .accessibilityIdentifier("projectObjectType")
            UnitField(title: "Fläche", unit: "m²") {
                TextField("Fläche", value: $project.totalArea, format: .number.precision(.fractionLength(0...2)))
                    .keyboardType(.decimalPad)
                    .accessibilityIdentifier("projectAreaField")
            }
            FloorMultiChips(title: "Geschosse", text: $project.floors)
            FormPicker("Priorität", selection: $project.priority) {
                Text("Keine Angabe").tag(BauakteProject.Priority?.none)
                ForEach(BauakteProject.Priority.allCases) { Text($0.title).tag(Optional($0)) }
            }
        } header: {
            Text("Bauvorhaben")
        }
        Section("Estrich") {
            FormPicker("Estrichart", selection: $project.screedType) {
                Text("Keine Angabe").tag(BauakteProject.ScreedType?.none)
                ForEach(BauakteProject.ScreedType.allCases) { Text($0.title).tag(Optional($0)) }
            }
            FormPicker("Aufbau", selection: $project.construction) {
                Text("Keine Angabe").tag(BauakteProject.Construction?.none)
                ForEach(BauakteProject.Construction.allCases) { Text($0.title).tag(Optional($0)) }
            }
            UnitField(title: "Nenndicke", unit: "mm") {
                TextField("Nenndicke", value: $project.nominalThicknessMm, format: .number).keyboardType(.numberPad)
            }
            LabeledTextField(title: "Festigkeitsklasse", prompt: "z. B. C25-F4", text: text(\.strengthClass))
            Toggle("Fußbodenheizung", isOn: flag(\.underfloorHeating))
            if project.underfloorHeating == true {
                LabeledTextField(title: "Heizungsart", prompt: "z. B. Nasssystem", text: text(\.heatingType))
            }
            LabeledTextField(title: "Dämmung", prompt: "z. B. EPS 035", text: text(\.insulation))
            UnitField(title: "Dämmdicke", unit: "mm") {
                TextField("Dämmdicke", value: $project.insulationThicknessMm, format: .number).keyboardType(.numberPad)
            }
        }
        Section("Vor Ort") {
            Toggle("Wasser vorhanden", isOn: flag(\.waterOnSite))
            Toggle("Strom vorhanden", isOn: flag(\.powerOnSite))
        }
        if let plannedStart, let plannedEnd {
            PlannedPeriodSection(plannedStart: plannedStart, plannedEnd: plannedEnd)
        }
    }

    private func text(_ keyPath: WritableKeyPath<BauakteProject, String?>) -> Binding<String> {
        Binding { project[keyPath: keyPath] ?? "" } set: { project[keyPath: keyPath] = $0.isEmpty ? nil : $0 }
    }

    private func flag(_ keyPath: WritableKeyPath<BauakteProject, Bool?>) -> Binding<Bool> {
        Binding { project[keyPath: keyPath] ?? false } set: { project[keyPath: keyPath] = $0 }
    }
}

/// Geplanter Zeitraum (nur bei der Anlage).
struct PlannedPeriodSection: View {
    let plannedStart: Binding<String?>
    let plannedEnd: Binding<String?>

    var body: some View {
        Section {
            Toggle("Zeitraum planen", isOn: Binding {
                plannedStart.wrappedValue != nil
            } set: { on in
                if on {
                    let start = Calendar.current.date(byAdding: .day, value: 7, to: .now) ?? .now
                    plannedStart.wrappedValue = CalendarDay.string(start)
                    plannedEnd.wrappedValue = CalendarDay.string(Calendar.current.date(byAdding: .day, value: 2, to: start) ?? start)
                } else {
                    plannedStart.wrappedValue = nil
                    plannedEnd.wrappedValue = nil
                }
            })
            if plannedStart.wrappedValue != nil {
                FormDate("Beginn", selection: day(plannedStart), displayedComponents: .date)
                FormDate("Ende", selection: day(plannedEnd), in: (plannedStart.wrappedValue.flatMap { CalendarDay.date($0) } ?? .distantPast)...,
                           displayedComponents: .date)
            }
        } header: {
            Text("Geplanter Zeitraum")
        }
    }

    private func day(_ value: Binding<String?>) -> Binding<Date> {
        Binding { value.wrappedValue.flatMap { CalendarDay.date($0) } ?? .now } set: { value.wrappedValue = CalendarDay.string($0) }
    }
}

/// Textfeld mit Beschriftung darüber, Beispiel als Platzhalter.
struct LabeledTextField: View {
    let title: String
    let prompt: String
    @Binding var text: String

    var body: some View {
        FieldBox(title) {
            TextField(prompt, text: $text)
                .basicsTextInput()
                .accessibilityLabel(title)
        }
    }
}

/// Zahlenfeld mit Einheit rechts.
private struct UnitField<Field: View>: View {
    let title: String
    let unit: String
    @ViewBuilder let field: () -> Field

    var body: some View {
        FieldBox(title) {
            HStack(spacing: Space.s) {
                field()
                Text(unit).foregroundStyle(Theme.textSecondary)
            }
            .basicsTextInput()
        }
    }
}

/// Abschnitt „Basisdaten“ in der Bauakte: alle Werte des Bauvorhabens und der geplante Zeitraum als Zeilen
/// (Bezeichnung links, Wert rechts) mit Symbolen; eigene mehrzeilige Felder des Büros als gut lesbare
/// Textblöcke darunter. Ohne Werte ein Leerzustand mit „Basisdaten erfassen“.
struct ProjectSection: View {
    let bauakte: Bauakte
    var schema: FormSchema?
    var lists = ValueLists([])
    /// Fotos der Bauakte (für Fotos zu Feldern wie dem Mischplatz).
    var photos: [FileItem] = []
    var onPhoto: (FileItem) -> Void = { _ in }
    /// Einzelnes Feld ändern (kleiner Stift an der Zeile); ohne Recht `nil`.
    var editField: ((FormSchema.Field) -> Void)?
    let edit: () -> Void

    /// Feld des Formulars zu einer Zeile; der geplante Zeitraum gehört zur Planung und hat keins.
    private func field(titled title: String) -> FormSchema.Field? {
        schema?.fields.first { title == "Wunschtermin" ? $0.key == "desiredDate" : $0.label == title }
    }

    @ViewBuilder
    private func pencil(_ field: FormSchema.Field?) -> some View {
        if let field, let editField {
            ElementEditButton(label: "\(field.label) bearbeiten") { editField(field) }
                .accessibilityIdentifier("editField-\(field.key)")
        }
    }

    var body: some View {
        let items = schema.map { Self.items(bauakte, schema: $0, lists: lists) } ?? Self.items(bauakte)
        let texts = Self.freeTexts(bauakte, schema: schema)
        Section {
            if items.isEmpty, texts.isEmpty {
                EmptyStateView(symbol: "list.bullet.rectangle", title: "Noch keine Basisdaten",
                               message: "Fläche, Estrichart, Dicke und Heizung der Baustelle für Kolonne und Büro.",
                               actionTitle: "Basisdaten erfassen", actionSymbol: "square.and.pencil", action: edit)
            } else {
                // Bezeichnung über Wert, linksbündig: kurze und lange Werte sehen gleich aus (`ValueRow`).
                ForEach(items, id: \.title) { item in
                    ValueRow(item.title, value: item.value, symbol: item.symbol) { pencil(field(titled: item.title)) }
                }
                ForEach(texts) { item in
                    HStack(alignment: .top, spacing: Space.s) {
                        FreeTextBlock(title: item.title, text: item.text, symbol: item.symbol)
                            .frame(maxWidth: .infinity, alignment: .leading)
                        pencil(schema?.fields.first { $0.key == item.id })
                    }
                }
            }
        }
        .accessibilityIdentifier("projectSection")
    }

    /// Freitext der Basisdaten (eigene mehrzeilige Felder des Büros).
    struct FreeTextItem: Identifiable, Equatable {
        let id: String
        let title: String
        let text: String
        let symbol: String
    }

    /// Fotos zu Feldern der Basisdaten (z. B. „Fotos zum Mischplatz“), nur gespeicherte Fotos dieser Bauakte.
    static func fieldPhotos(_ bauakte: Bauakte, schema: FormSchema?, photos: [FileItem]) -> [(title: String, files: [FileItem])] {
        guard let schema else { return [] }
        return schema.fields.compactMap { field in
            guard let key = field.photoKey else { return nil }
            let files = FieldPhotos.ids(in: bauakte.projectData, key: key).compactMap { id in photos.first { $0.id == id } }
            return files.isEmpty ? nil : (title: "Fotos zum \(field.label)", files: files)
        }
    }

    /// Eigene mehrzeilige Felder des Büros: nach dem Schema alle Felder vom Typ „Textbereich“.
    static func freeTexts(_ bauakte: Bauakte, schema: FormSchema?) -> [FreeTextItem] {
        guard let schema else { return [] }
        return schema.fields.filter { $0.type == .textarea }.compactMap { field in
            FreeText.clean(FormSchema.value(field, in: bauakte.projectData).string).map {
                FreeTextItem(id: field.key, title: field.label.replacingOccurrences(of: " / ", with: " und "), text: $0, symbol: "text.alignleft")
            }
        }
    }

    /// Werte nach dem Schema des Büros (eigene Felder eingeschlossen), Zeitraum zuerst.
    static func items(_ bauakte: Bauakte, schema: FormSchema, lists: ValueLists) -> [(title: String, value: String, symbol: String)] {
        let period: [(title: String, value: String, symbol: String)] = BauakteDetailView.period(bauakte).map { [(title: "Geplant", value: $0, symbol: "calendar")] } ?? []
        let desired: [(title: String, value: String, symbol: String)] = SiteConditions.desiredDateText(bauakte.project)
            .map { [(title: "Wunschtermin", value: $0, symbol: "calendar.badge.clock")] } ?? []
        // Mehrzeilige Freitexte erscheinen als eigene Textblöcke (`freeTexts`), Baustellenbedingungen im eigenen Abschnitt.
        let skipped = SiteConditions.fieldKeys.union(["desiredDate"])
        return period + desired + schema.fields.filter {
            $0.type != .textarea && !skipped.contains($0.key) && schema.isShown($0, in: bauakte.projectData)
        }.compactMap { field in
            FormSchema.display(field, FormSchema.value(field, in: bauakte.projectData), lists: lists)
                .map { (title: field.label, value: $0, symbol: field.builtinSymbol) }
        }
    }

    static func items(_ bauakte: Bauakte) -> [(title: String, value: String, symbol: String)] {
        let project = bauakte.project
        // Ohne geladene Auswahlliste ist nur der Schlüssel bekannt (z. B. „water“): dann genügt „Ja“.
        let heating = project.heatingType.flatMap { $0.first?.isLowercase == true ? nil : $0 }
        let rows: [(String, String?, String)] = [
            ("Geplant", BauakteDetailView.period(bauakte), "calendar"),
            ("Wunschtermin", SiteConditions.desiredDateText(project), "calendar.badge.clock"),
            ("Objektart", project.objectType?.title, "house"),
            ("Fläche", project.totalArea.map { "\($0.formatted(.number.precision(.fractionLength(0...2)))) m²" }, "square.dashed"),
            ("Geschosse", project.floors, "building.2"),
            ("Estrichart", project.screedType?.title, "square.stack.3d.up"),
            ("Aufbau", project.construction?.title, "square.3.layers.3d"),
            ("Nenndicke", project.nominalThicknessMm.map { "\($0) mm" }, "ruler"),
            ("Festigkeit", project.strengthClass, "scalemass"),
            ("Fußbodenheizung", project.underfloorHeating.map { $0 ? ["Ja", heating].compactMap { $0 }.joined(separator: ", ") : "Nein" }, "flame"),
            ("Dämmung", [project.insulation, project.insulationThicknessMm.map { "\($0) mm" }].compactMap { $0 }.joined(separator: ", "), "square.split.1x2"),
            ("Priorität", project.priority?.title, "flag"),
        ]
        return rows.compactMap { title, value, symbol in
            guard let value, !value.isEmpty else { return nil }
            return (title: title, value: value, symbol: symbol)
        }
    }
}

/// „Hinweise und Zugang“, Bemerkungen und die Werte des Bauvorhabens bearbeiten (offline, `bauakte.update` mit `siteNotes`,
/// `description` und `project`).
struct EditProjectView: View {
    let bauakte: Bauakte
    var schema: FormSchema?
    var lists = ValueLists([])
    let onDone: () -> Void

    @Environment(AppModel.self) private var model
    @State private var project = BauakteProject()
    @State private var values: [String: JSONValue] = [:]
    @State private var siteNotes = ""
    @State private var remarks = ""
    @State private var error: String?
    @State private var loaded = false

    var body: some View {
        NavigationStack {
            Form {
                SiteNotesSection(text: $siteNotes)
                RemarksSection(text: $remarks)
                if let schema {
                    SchemaProjectFields(schema: schema, lists: lists, values: $values) { field in
                        AnyView(FieldPhotosEditor(bauakteId: bauakte.id, field: field, values: $values))
                    }
                } else {
                    ProjectFields(project: $project)
                }
            }
            .errorBanner($error)
            .pageTitle("Basisdaten")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: onDone) }
            }
            .saveBar(id: "saveProjectButton") { Task { await save() } }
            .onAppear {
                if !loaded {
                    project = bauakte.project
                    values = bauakte.projectData
                    siteNotes = bauakte.siteNotesAndAccess ?? ""
                    remarks = bauakte.description ?? ""
                    loaded = true
                }
            }
        }
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        do throws(BauakteError) {
            if let schema {
                let missing = schema.missingRequired(in: values)
                guard missing.isEmpty else {
                    error = "Bitte noch angeben: \(missing.joined(separator: ", "))."
                    return
                }
                if try await service.updateBasics(of: bauakte, siteNotes: siteNotes, project: values != bauakte.projectData ? .object(values) : nil,
                                                  remarks: remarks) {
                    model.active?.sync?.localChangeMade()
                }
            } else if try await service.updateBasics(of: bauakte, siteNotes: siteNotes, project: project != bauakte.project ? project.json : nil,
                                                     remarks: remarks) {
                model.active?.sync?.localChangeMade()
            }
            onDone()
        } catch {
            self.error = error.message
        }
    }
}


/// „Hinweise und Zugang“ der Bauakte: ein Freitext für alles, was vor Ort wichtig ist (Anlage und Bearbeiten).
struct SiteNotesSection: View {
    @Binding var text: String

    var body: some View {
        Section {
            FreeTextEditor(title: "Hinweise und Zugang", prompt: "Zufahrt, Schlüssel, Strom, Wasser, Pumpenstandort, Behinderungen",
                           text: $text, identifier: "siteNotesField")
                .onChange(of: text) { _, value in
                    if value.count > Bauakte.maxSiteNotesLength { text = String(value.prefix(Bauakte.maxSiteNotesLength)) }
                }
        }
    }
}

/// Bemerkungen der Bauakte (Feld `description`): allgemeiner Freitext, in der Bauakte immer sichtbar.
struct RemarksSection: View {
    @Binding var text: String

    var body: some View {
        Section {
            FreeTextEditor(title: "Bemerkungen", prompt: "Absprachen, Besonderheiten, Hinweise für Büro und Kolonne", text: $text, identifier: "remarksField")
                .onChange(of: text) { _, value in
                    if value.count > Bauakte.maxRemarksLength { text = String(value.prefix(Bauakte.maxRemarksLength)) }
                }
        }
    }
}

/// Basisdaten nach dem Formular-Schema des Büros: je Gruppe ein Abschnitt, Felder in der Reihenfolge des Schemas,
/// Auswahl aus den Wertelisten (inaktive nur, wenn schon gesetzt), Pflichtfelder markiert.
struct SchemaProjectFields: View {
    let schema: FormSchema
    let lists: ValueLists
    @Binding var values: [String: JSONValue]
    /// Nur diese Gruppen zeigen (Schritte der Anlage); ohne Angabe alle Gruppen des Schemas.
    var groups: [FormSchema.Group]? = nil
    /// Ja/Nein-Felder als Auswahl „Keine Angabe, Ja, Nein“ (bei der Anlage, damit „nein“ ausdrückbar ist).
    var triState = false
    /// Fotos zu Feldern mit Fotos (z. B. Mischplatz) unter dem Feld.
    var photos: ((FormSchema.Field) -> AnyView)? = nil

    var body: some View {
        ForEach(groups ?? schema.groups) { group in
            Section {
                // Angaben „nur bei Ja“ (z. B. Ort des Wasseranschlusses) erscheinen erst, wenn das Ja/Nein-Feld auf „ja“ steht.
                ForEach(group.fields.filter { schema.isShown($0, in: values) }) { field in
                    fieldView(field)
                    if field.photoKey != nil, let photos { photos(field) }
                }
            } header: {
                Text(group.label)
            } footer: {
                // Hinweise zu Textfeldern stehen schon als Platzhalter im Feld.
                let help = group.fields.filter { $0.type != .text && $0.type != .textarea }
                    .compactMap { field in field.help.map { "\(field.label): \($0)" } }
                if !help.isEmpty { Text(help.joined(separator: "\n")) }
            }
        }
    }

    private func title(_ field: FormSchema.Field) -> String {
        field.required ? "\(field.label) *" : field.label
    }

    @ViewBuilder
    private func fieldView(_ field: FormSchema.Field) -> some View {
        let current = FormSchema.value(field, in: values)
        switch field.type {
        case .text where field.key == "floors" && field.path == "project.floors":
            // Geschosse werden gewählt, nicht getippt.
            FloorMultiChips(title: title(field), text: Binding {
                FormSchema.value(field, in: values).string
            } set: {
                values = FormSchema.setting($0.map { .string($0) } ?? .null, for: field, in: values)
            })
        case .text:
            FormTextField(title: title(field), text: text(field), prompt: field.help ?? "", identifier: "schemaField-\(field.key)")
        case .textarea:
            // Freitext: mehrzeilig und ausreichend hoch, Zeilenumbrüche bleiben erhalten.
            FreeTextEditor(title: title(field), prompt: field.help ?? "", text: text(field), identifier: "schemaField-\(field.key)")
        case .number, .integer:
            FormNumberField(title: title(field), text: number(field), unit: field.unit, prompt: field.type == .integer ? "0" : "0,0",
                            decimals: field.type != .integer, identifier: "schemaField-\(field.key)")
        case .select:
            FormPicker(title(field), selection: Binding<String> {
                current.string ?? ""
            } set: { values = FormSchema.setting($0.isEmpty ? .null : .string($0), for: field, in: values) }) {
                Text("Keine Angabe").tag("")
                ForEach(lists.options(field.list ?? "", keeping: current.string)) { item in
                    Text(item.isActive ? item.label : "\(item.label) (nicht mehr verwendet)").tag(item.key)
                }
            }
        case .boolean where triState:
            FormPicker(title(field), selection: Binding<Int> {
                current.bool.map { $0 ? 1 : 2 } ?? 0
            } set: {
                values = schema.clearingHidden(FormSchema.setting($0 == 0 ? .null : .bool($0 == 1), for: field, in: values))
            }) {
                Text("Keine Angabe").tag(0)
                Text("Ja").tag(1)
                Text("Nein").tag(2)
            }
            .accessibilityIdentifier("schemaField-\(field.key)")
        case .boolean:
            Toggle(title(field), isOn: Binding { current.bool ?? false } set: {
                values = schema.clearingHidden(FormSchema.setting(.bool($0), for: field, in: values))
            })
        case .check:
            // Prüfpunkte gibt es nur in der Erstbegehung; dort eigene Darstellung.
            EmptyView()
        case .date:
            let date = current.string.flatMap { CalendarDay.date($0) }
            Toggle(title(field), isOn: Binding { date != nil } set: { on in
                values = FormSchema.setting(on ? .string(CalendarDay.string(.now)) : .null, for: field, in: values)
            })
            if let date {
                FormDate(field.label, selection: Binding { date } set: {
                    values = FormSchema.setting(.string(CalendarDay.string($0)), for: field, in: values)
                }, displayedComponents: .date)
            }
        }
    }

    private func text(_ field: FormSchema.Field) -> Binding<String> {
        Binding {
            FormSchema.value(field, in: values).string ?? ""
        } set: {
            values = FormSchema.setting($0.isEmpty ? .null : .string($0), for: field, in: values)
        }
    }

    /// Zahl als Text (deutsches Komma erlaubt); leer = keine Angabe.
    private func number(_ field: FormSchema.Field) -> Binding<String> {
        Binding {
            guard let number = FormSchema.value(field, in: values).number else { return "" }
            return field.type == .integer ? String(Int(number)) : number.formatted(.number.grouping(.never).precision(.fractionLength(0...2)))
        } set: { text in
            let cleaned = text.replacingOccurrences(of: ",", with: ".").trimmingCharacters(in: .whitespaces)
            if cleaned.isEmpty {
                values = FormSchema.setting(.null, for: field, in: values)
            } else if let number = Double(cleaned) {
                values = FormSchema.setting(.number(field.type == .integer ? number.rounded() : number), for: field, in: values)
            }
        }
    }
}

extension FormSchema.Field {
    /// Symbol für eingebaute Felder; eigene Felder ohne.
    var builtinSymbol: String {
        switch key {
        case "projectType": "hammer"
        case "objectType": "house"
        case "totalArea": "square.dashed"
        case "floors": "building.2"
        case "screedType": "square.stack.3d.up"
        case "baseLeveling": "square.bottomhalf.filled"
        case "construction": "square.3.layers.3d"
        case "nominalThicknessMm": "ruler"
        case "strengthClass": "scalemass"
        case "underfloorHeating", "heatingType": "flame"
        case "insulation", "insulationThicknessMm": "square.split.1x2"
        case "waterOnSite", "waterOnSiteLocation": "drop"
        case "powerOnSite", "powerOnSiteLocation": "bolt"
        case "priority": "flag"
        case "desiredDate": "calendar.badge.clock"
        case "buildingAccess": "door.left.hand.open"
        case "mixingSite": "shippingbox"
        case "semiTrailerAccess", "semiTrailerNote": "truck.box"
        case "residualSand": "trash"
        default: "list.bullet"
        }
    }
}

/// Baustellenbedingungen der Bauakte als eigener Abschnitt (Übersicht und Basisdaten): Zugang zum Gebäude, Anlieferung (Sattelzug),
/// Mischplatz mit Vorschaubildern, Wasser und Strom mit Ort, Restsand (`SiteConditions`). Fehlende Angaben stehen als „Nicht erfasst“ da.
struct SiteConditionsSection: View {
    let bauakte: Bauakte
    var lists = ValueLists([])
    /// Fotos der Bauakte (Fotos zum Mischplatz daraus).
    var photos: [FileItem] = []
    var canEdit = true
    var onPhoto: (FileItem) -> Void = { _ in }
    /// Eine einzelne Bedingung ändern (Stift an der Zeile).
    let editField: (SiteCondition.Key) -> Void
    let edit: () -> Void

    var body: some View {
        let lines = SiteConditions.allLines(bauakte.project, lists: lists)
        let mixing = bauakte.project.mixingSitePhotoIds.compactMap { id in photos.first { $0.id == id } }
        Section {
            // Bezeichnung über Wert, linksbündig und vollständig umbrochen, auch bei langen Hinweisen (`ValueRow`).
            ForEach(lines) { line in
                ValueRow(line.label, value: line.value, symbol: line.symbol,
                         valueColor: line.value == SiteConditions.notRecorded ? Theme.textTertiary : Theme.textPrimary,
                         copyable: line.value != SiteConditions.notRecorded) {
                    if canEdit { ElementEditButton(label: "\(line.label) bearbeiten") { editField(line.key) } }
                }
                    .accessibilityIdentifier("siteCondition-\(line.key.rawValue)")
                    .id(line.key == lines.first?.key ? "siteConditions" : line.id)
            }
            if !mixing.isEmpty {
                VStack(alignment: .leading, spacing: Space.s) {
                    Label("Fotos zum Mischplatz", systemImage: "photo.on.rectangle")
                        .font(Typo.subhead.weight(.semibold))
                        .foregroundStyle(Theme.textSecondary)
                    PhotoGrid(photos: mixing, minimum: 72, onSelect: onPhoto)
                }
                .accessibilityIdentifier("fieldPhotos")
            }
        } header: {
            HStack {
                Text("Baustellenbedingungen")
                Spacer()
                if canEdit {
                    SectionEditButton(label: "Baustellenbedingungen bearbeiten", action: edit)
                }
            }
        }
        .accessibilityIdentifier("siteConditionsSection")
    }
}

extension FormSchema {
    /// Formularfeld zu einer Baustellenbedingung (Wasser und Strom mit Ort, Anlieferung mit Hinweis); `nil`, wenn das Büro es nicht führt.
    func conditionField(_ key: SiteCondition.Key) -> Field? {
        let name = switch key {
        case .buildingAccess: "buildingAccess"
        case .delivery: "semiTrailerAccess"
        case .mixingSite: "mixingSite"
        case .water: "waterOnSite"
        case .power: "powerOnSite"
        case .residualSand: "residualSand"
        }
        return fields.first { $0.key == name }
    }
}
