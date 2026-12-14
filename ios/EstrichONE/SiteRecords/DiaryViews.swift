import EstrichCore
import SwiftUI

/// Bautagebuch-Eintrag nach VOB/B-Praxis: Abschnitte und eigene Baustellenwerte in der Reihenfolge des Formulars
/// „Bautagebuch“ (Verwaltung › Stammdaten, offline über den Abgleich). Personal, Kolonne, Arbeitszeit und Geräte kommen aus
/// der Tagesbesetzung, Leistungen aus den Räumen, Wetter (geringe Priorität) eingeklappt am Ende, Zahlen mit Plus und Minus. Schnell erfasst
/// über Textbausteine oder per Diktat; die Eingaben werden laufend als Entwurf gesichert und nach einem Abbruch oder
/// Neustart wieder angeboten.
struct NewDiaryEntryView: View {
    static let phrases = [
        "Estrich eingebracht", "Randdämmstreifen gesetzt", "Folie verlegt", "Aufheizen begonnen",
        "CM-Messung durchgeführt", "Baustelle nicht frei", "Wartezeit wegen Vorgewerk", "Material angeliefert",
    ]
    static let units = ["t", "kg", "Sack", "m³", "Palette", "Stück", "l"]

    let bauakteId: UUID
    /// Vorschlag für den Text (z. B. „Angekommen um 07:42 Uhr.“); ein gespeicherter Entwurf hat Vorrang.
    var suggestedText = ""
    let onDone: () -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var keeper = DraftKeeper<DiaryDraft>(kind: DraftKind.diary)
    @State private var restoredAt: Date?
    @State private var started = false
    @State private var day = Date.now
    @State private var text = ""
    @State private var weather: DiaryWeather?
    /// Wetterbereich aufgeklappt (ab Werk zu, bei vorhandenen Angaben offen).
    @State private var showsWeather = false
    /// Materialeingang aufgeklappt (ab Werk zu, bei vorhandenen Lieferungen offen).
    @State private var showsDeliveries = false
    @State private var recordsTemperature = false
    @State private var temperature = 10
    @State private var noonTemperature = 14
    @State private var workers = 0
    @State private var recordsTime = false
    @State private var start = NewDiaryEntryView.time("07:00:00")
    @State private var end = NewDiaryEntryView.time("16:00:00")
    @State private var journal = DiaryJournal()
    /// Formular aus den Stammdaten (ohne Abgleich: alle Standardabschnitte).
    @State private var form = DiaryForm.standard
    @State private var lists = ValueLists([])
    @State private var rooms: [Room] = []
    @State private var screedType: String?
    @State private var plannedEquipment: [String] = []
    @State private var prefilled = false
    @State private var newEquipment = ""
    @State private var signing = false
    @State private var signature: Data?
    @State private var signerName = ""
    /// Verknüpfte Fotos und Videos (bereits in der Bauakte gesichert).
    @State private var media: [UUID] = []
    @State private var error: String?
    @FocusState private var focused: Bool

    private var sections: Set<DiarySection> { form.sections }
    private var canSave: Bool { !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || journal.hasContent }

    var body: some View {
        NavigationStack {
            ScrollViewReader { proxy in
                Form {
                    if let restoredAt {
                        DraftRestoredNotice(savedAt: restoredAt) { discardDraft() }
                    }
                    DatePicker("Tag", selection: $day, in: ...Date.now, displayedComponents: .date)
                    if prefilled {
                        Label("Personal, Arbeitszeit und Geräte aus der Einsatzplanung übernommen. Bitte prüfen.", systemImage: "calendar.badge.checkmark")
                            .font(Typo.meta)
                            .foregroundStyle(Theme.textSecondary)
                            .accessibilityIdentifier("diaryPrefillNotice")
                    }
                    ForEach(form.groups) { group in
                        groupSections(group)
                    }
                }
                .task(id: media.count) {
                    // Screenshot „tagebuch-medien“: bis zu den Fotos und Videos scrollen.
                    guard shotScene == "tagebuch-medien", !media.isEmpty else { return }
                    try? await Task.sleep(for: .milliseconds(600))
                    withAnimation { proxy.scrollTo("diaryMedia", anchor: .bottom) }
                }
                .task(id: form) {
                    // Screenshots der erweiterten Erfassung: zu Personal und Leistungen bzw. zu den Baustellenwerten.
                    // „tagebuch-wetter“: ans Ende zum (aufgeklappten) Wetter.
                    let target = shotScene == "tagebuch-erweitert" ? "section-staff" : shotScene == "tagebuch-werte" ? "group-baustellenwerte"
                        : shotScene == "tagebuch-wetter" ? "section-weather" : nil
                    guard let target, form != .standard || target == "section-staff" else { return }
                    try? await Task.sleep(for: .milliseconds(700))
                    withAnimation { proxy.scrollTo(target, anchor: target == "section-weather" ? .bottom : .top) }
                }
            }
            .errorBanner($error)
            .navigationTitle("Bautagebuch")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: onDone) }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await save() } }
                        .disabled(!canSave)
                        .accessibilityIdentifier("saveDiaryButton")
                }
            }
            .sheet(isPresented: $signing) {
                SignatureView(title: "Unterschrift Bauleiter", signerName: $signerName) { data in
                    if let data { signature = data }
                    signing = false
                }
            }
            .task {
                // Nur beim ersten Erscheinen: Nach der Kamera (Vollbild) erscheint das Formular erneut, der Entwurf
                // überschriebe dann die eben aufgenommenen Fotos und Videos.
                guard !started else { return }
                started = true
                await loadContext()
                await restoreDraft()
                // Mit wiederhergestelltem Entwurf bleibt die Tastatur zu, damit der Hinweis zu sehen ist.
                focused = restoredAt == nil && shotScene == nil && sections.contains(.text) && !prefilled
            }
            .autosavesDraft(keeper, value: draft)
            .keepsScreenAwake()
        }
    }

    // MARK: Gruppen und Abschnitte

    @ViewBuilder
    private func groupSections(_ group: DiaryForm.Group) -> some View {
        let rows = group.items.filter { $0.id != "section-media" }
        if !rows.isEmpty {
            Section {
                ForEach(rows) { item in
                    itemRows(item)
                }
            } header: {
                Text(group.label).id("group-\(group.key)")
            }
        }
        if group.items.contains(where: { $0.id == "section-media" }) {
            DiaryMediaSection(bauakteId: bauakteId, attached: $media, error: $error)
                .id("diaryMedia")
        }
    }

    @ViewBuilder
    private func itemRows(_ item: DiaryForm.Item) -> some View {
        switch item {
        case let .section(section, label, help, required):
            sectionRows(section, label: label, help: help, required: required)
        case let .field(field):
            customField(field)
        }
    }

    @ViewBuilder
    private func sectionRows(_ section: DiarySection, label: String, help: String?, required: Bool) -> some View {
        switch section {
        case .weather:
            weatherRows(label: label, required: required)
        case .worktime:
            worktimeRows
        case .staff:
            staffRows(label: label, help: help, required: required)
        case .equipment:
            equipmentRows(label: label, required: required)
        case .work:
            workRows(label: label, help: help, required: required)
        case .deliveries:
            deliveryRows(label: label, required: required)
        case .text:
            textRows(label: label, required: required)
        case .hindrances:
            hindranceRows
        case .incidents:
            longText(label, text: binding(\.incidents), prompt: "z. B. Unfall, Diebstahl, Schaden", identifier: "diaryIncidents")
        case .instructions:
            longText(label, text: binding(\.instructions), prompt: "Wer hat was angeordnet?", identifier: "diaryInstructions")
        case .visitors:
            longText(label, text: binding(\.visitors), prompt: "z. B. Architekt, Bauherr, Gutachter mit Uhrzeit", identifier: "diaryVisitors")
        case .media:
            EmptyView()
        case .signature:
            signatureRows(label: label, required: required)
        }
    }

    /// Wetter in einer Zeile für den eingeklappten Bereich.
    private var weatherSummary: String {
        let parts = [weather?.title, recordsTemperature ? "morgens \(temperature) °C, mittags \(noonTemperature) °C" : nil,
                     journal.precipitation.map { "Niederschlag \($0.title)" },
                     journal.wind.map { $0 == .calm ? $0.title : "Wind \($0.title)" }].compactMap { $0 }
        return parts.isEmpty ? "Keine Angabe" : parts.joined(separator: ", ")
    }

    /// Wetter hat im Tagebuch geringe Priorität: kompakt in einem eingeklappten Bereich.
    @ViewBuilder
    private func weatherRows(label: String, required: Bool) -> some View {
        DisclosureGroup(isExpanded: $showsWeather.animation()) {
            ChipFlow(spacing: Space.s) {
                ForEach(DiaryWeather.allCases) { option in
                    Button {
                        weather = weather == option ? nil : option
                    } label: {
                        SelectableChipLabel(title: option.title, symbol: option.symbol, isSelected: weather == option)
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(weather == option ? .isSelected : [])
                }
            }
            .sensoryFeedback(.selection, trigger: weather)
            .padding(.vertical, Space.xs)
            Toggle("Temperatur erfassen", isOn: $recordsTemperature.animation())
            if recordsTemperature {
                Stepper("Morgens \(temperature) °C", value: $temperature, in: -20...45)
                Stepper("Mittags \(noonTemperature) °C", value: $noonTemperature, in: -20...45)
            }
            VStack(alignment: .leading, spacing: Space.s) {
                Text("Niederschlag").font(Typo.subheadStrong).foregroundStyle(Theme.textSecondary)
                ChipFlow(spacing: Space.s) {
                    ForEach(DiaryPrecipitation.allCases) { option in
                        Button {
                            journal.precipitation = journal.precipitation == option ? nil : option
                        } label: {
                            SelectableChipLabel(title: option.title, symbol: nil, isSelected: journal.precipitation == option)
                        }
                        .buttonStyle(.plain)
                    }
                }
                Text("Wind").font(Typo.subheadStrong).foregroundStyle(Theme.textSecondary)
                ChipFlow(spacing: Space.s) {
                    ForEach(DiaryWind.allCases) { option in
                        Button {
                            journal.wind = journal.wind == option ? nil : option
                        } label: {
                            SelectableChipLabel(title: option.title, symbol: nil, isSelected: journal.wind == option)
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
            .padding(.vertical, Space.xs)
        } label: {
            VStack(alignment: .leading, spacing: Space.xs) {
                BasicsInputLabel(title: label, required: required)
                Text(weatherSummary).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
        }
        .id("section-weather")
        .accessibilityIdentifier("diaryWeather")
    }

    @ViewBuilder
    private var worktimeRows: some View {
        Toggle("Arbeitszeit erfassen", isOn: $recordsTime.animation())
            .id("section-worktime")
        if recordsTime {
            DatePicker("Beginn", selection: $start, displayedComponents: .hourAndMinute)
            DatePicker("Ende", selection: $end, displayedComponents: .hourAndMinute)
        }
        TextField("Kolonne", text: binding(\.crew))
            .accessibilityIdentifier("diaryCrew")
        if !sections.contains(.staff) {
            Stepper(workers == 0 ? "Anwesende: keine Angabe" : "Anwesende: \(workers)", value: $workers, in: 0...50)
        }
    }

    @ViewBuilder
    private func staffRows(label: String, help: String?, required: Bool) -> some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            BasicsInputLabel(title: label, required: required)
            Text(staffSummary(help: help))
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
        }
        .id("section-staff")
        ForEach($journal.staff) { $person in
            VStack(alignment: .leading, spacing: Space.xs) {
                TextField("Name", text: $person.name)
                    .font(Typo.bodyStrong)
                    .textContentType(.name)
                Stepper(value: Binding { person.hours ?? 0 } set: { person.hours = $0 == 0 ? nil : $0 }, in: 0...24, step: 0.25) {
                    Text(person.hours.map { "\(Self.number($0)) Std." } ?? "Stunden: keine Angabe")
                        .monospacedDigit()
                }
            }
            .padding(.vertical, Space.xs)
        }
        .onDelete { journal.staff.remove(atOffsets: $0) }
        Button {
            journal.staff.append(DiaryStaff(name: "", hours: currentHours))
        } label: {
            Label("Person hinzufügen", systemImage: "person.badge.plus")
        }
        .accessibilityIdentifier("diaryAddPerson")
        if recordsTime, let hours = currentHours, !journal.staff.isEmpty {
            Button {
                for index in journal.staff.indices { journal.staff[index].hours = hours }
            } label: {
                Label("Stunden aus Arbeitszeit: \(Self.number(hours)) Std. je Person", systemImage: "clock.arrow.circlepath")
            }
        }
    }

    @ViewBuilder
    private func equipmentRows(label: String, required: Bool) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            BasicsInputLabel(title: label, required: required)
            let suggestions = plannedEquipment.filter { !journal.equipment.contains($0) }
            if !journal.equipment.isEmpty || !suggestions.isEmpty {
                ChipFlow(spacing: Space.s) {
                    ForEach(journal.equipment, id: \.self) { item in
                        Button {
                            journal.equipment.removeAll { $0 == item }
                        } label: {
                            SelectableChipLabel(title: item, symbol: "xmark", isSelected: true)
                        }
                        .buttonStyle(.plain)
                        .accessibilityHint("Entfernen")
                    }
                    ForEach(suggestions, id: \.self) { item in
                        Button {
                            journal.equipment.append(item)
                        } label: {
                            SelectableChipLabel(title: item, symbol: "plus", isSelected: false)
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
            HStack {
                TextField("Gerät oder Fahrzeug", text: $newEquipment)
                    .onSubmit(addEquipment)
                    .submitLabel(.done)
                Button("Hinzufügen", action: addEquipment)
                    .disabled(newEquipment.trimmingCharacters(in: .whitespaces).isEmpty)
            }
        }
        .padding(.vertical, Space.xs)
        .id("section-equipment")
    }

    @ViewBuilder
    private func workRows(label: String, help: String?, required: Bool) -> some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            BasicsInputLabel(title: label, required: required)
            Text(workSummary(help: help))
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
        }
        .id("section-work")
        ForEach($journal.work) { $row in
            VStack(alignment: .leading, spacing: Space.s) {
                TextField("Raum oder Fläche", text: $row.room)
                    .font(Typo.bodyStrong)
                BasicsNumberInput(field: Self.areaField, value: $row.areaSquareMeters)
                HStack {
                    TextField("Estrichart", text: Binding { row.screedType ?? "" } set: { row.screedType = $0.isEmpty ? nil : $0 })
                    Stepper(value: Binding { row.thicknessMm ?? 0 } set: { row.thicknessMm = $0 == 0 ? nil : $0 }, in: 0...200, step: 5) {
                        Text(row.thicknessMm.map { "\($0) mm" } ?? "Dicke").monospacedDigit()
                    }
                }
            }
            .padding(.vertical, Space.xs)
        }
        .onDelete { journal.work.remove(atOffsets: $0) }
        if !rooms.isEmpty {
            Menu {
                ForEach(rooms) { room in
                    Button {
                        journal.work.append(DiaryWork(room: room, screedType: screedType))
                    } label: {
                        Text([room.name, room.floor, room.areaSquareMeters.map { "\(Self.number($0)) m²" }].compactMap { $0 }.joined(separator: ", "))
                    }
                }
            } label: {
                Label("Raum der Bauakte übernehmen", systemImage: "square.split.2x2")
            }
            .accessibilityIdentifier("diaryWorkFromRoom")
        }
        Button {
            journal.work.append(DiaryWork(room: "", screedType: screedType))
        } label: {
            Label("Fläche hinzufügen", systemImage: "plus")
        }
    }

    /// Lieferungen in einer Zeile für den eingeklappten Bereich.
    private var deliverySummary: String {
        let named = journal.deliveries.map { $0.material.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
        guard !named.isEmpty else { return "Keine Angabe" }
        return "\(named.count == 1 ? "1 Lieferung" : "\(named.count) Lieferungen"): \(named.joined(separator: ", "))"
    }

    /// Materialeingang hat im Tagebuch geringe Priorität: kompakt in einem eingeklappten Bereich.
    @ViewBuilder
    private func deliveryRows(label: String, required: Bool) -> some View {
        DisclosureGroup(isExpanded: $showsDeliveries.animation()) {
            ForEach($journal.deliveries) { $row in
                VStack(alignment: .leading, spacing: Space.s) {
                    TextField("Material", text: $row.material)
                        .font(Typo.bodyStrong)
                    HStack {
                        BasicsNumberInput(field: Self.quantityField, value: $row.quantity)
                        Picker("Einheit", selection: Binding { row.unit ?? "t" } set: { row.unit = $0 }) {
                            ForEach(Self.units, id: \.self) { Text($0).tag($0) }
                        }
                        .labelsHidden()
                    }
                    HStack {
                        TextField("Lieferant", text: Binding { row.supplier ?? "" } set: { row.supplier = $0.isEmpty ? nil : $0 })
                        TextField("Lieferschein-Nr.", text: Binding { row.deliveryNote ?? "" } set: { row.deliveryNote = $0.isEmpty ? nil : $0 })
                    }
                }
                .padding(.vertical, Space.xs)
            }
            .onDelete { journal.deliveries.remove(atOffsets: $0) }
            Button {
                journal.deliveries.append(DiaryDelivery(material: "", unit: "t"))
            } label: {
                Label("Lieferung hinzufügen", systemImage: "shippingbox")
            }
        } label: {
            VStack(alignment: .leading, spacing: Space.xs) {
                BasicsInputLabel(title: label, required: required)
                Text(deliverySummary).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
        }
        .id("section-deliveries")
        .accessibilityIdentifier("diaryDeliveries")
    }

    @ViewBuilder
    private func textRows(label: String, required: Bool) -> some View {
        BasicsInputLabel(title: label, required: required)
            .id("section-text")
        TextField("z. B. Estrich im EG eingebracht, 65 mm", text: $text, axis: .vertical)
            .lineLimit(4...12)
            .focused($focused)
            .accessibilityIdentifier("diaryTextField")
        DictationRow(text: $text)
        // Alle Textbausteine auf einen Blick (umbrechend statt seitlich zu wischen), groß genug für Handschuhe.
        ChipFlow(spacing: Space.s) {
            ForEach(Self.phrases, id: \.self) { phrase in
                Button { append(phrase) } label: {
                    SelectableChipLabel(title: phrase, symbol: "plus", isSelected: false)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.vertical, Space.xs)
        .accessibilityIdentifier("diaryPhrases")
    }

    @ViewBuilder
    private var hindranceRows: some View {
        longText("Behinderungen", text: binding(\.hindrances), prompt: "z. B. Fenster im OG offen, Vorgewerk nicht fertig", identifier: "diaryHindrances")
            .id("section-hindrances")
        Toggle(isOn: $journal.hindranceNotice) {
            VStack(alignment: .leading, spacing: 2) {
                Text("Behinderungsanzeige")
                Text("Nach § 6 Abs. 1 VOB/B erforderlich bzw. erstattet").font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
        }
        .tint(Theme.warning)
        .accessibilityIdentifier("diaryHindranceNotice")
        longText("Bedenken", text: binding(\.concerns), prompt: "Bedenken nach § 4 Abs. 3 VOB/B", identifier: "diaryConcerns")
    }

    private func longText(_ label: String, text: Binding<String>, prompt: String, identifier: String) -> some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            Text(label).font(Typo.subheadStrong).foregroundStyle(Theme.textSecondary)
            TextField(prompt, text: text, axis: .vertical)
                .lineLimit(2...8)
                .accessibilityLabel(label)
                .accessibilityIdentifier(identifier)
        }
        .padding(.vertical, Space.xs)
    }

    @ViewBuilder
    private func signatureRows(label: String, required: Bool) -> some View {
        if let signature, let image = UIImage(data: signature) {
            VStack(alignment: .leading, spacing: Space.s) {
                BasicsInputLabel(title: label, required: required)
                Image(uiImage: image)
                    .resizable()
                    .scaledToFit()
                    .frame(maxHeight: 90)
                    .background(Color.white, in: RoundedRectangle(cornerRadius: Radius.s))
                Text(signerName).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
            .id("section-signature")
            Button("Unterschrift entfernen", role: .destructive) { self.signature = nil }
        } else {
            Button {
                if signerName.isEmpty { signerName = model.active?.user.displayName ?? "" }
                signing = true
            } label: {
                Label(required ? "\(label) *" : label, systemImage: "signature")
            }
            .id("section-signature")
            .accessibilityIdentifier("diarySignButton")
        }
    }

    // MARK: Eigene Felder (Baustellenwerte)

    @ViewBuilder
    private func customField(_ field: DiaryForm.Field) -> some View {
        switch field.type {
        case .time:
            let current = journal.values[field.key]?.string
            VStack(alignment: .leading, spacing: Space.xs) {
                BasicsInputLabel(title: field.label, required: field.required)
                if let current {
                    DatePicker(field.label, selection: Binding { Self.time(current) } set: { journal.values[field.key] = .string(Self.timeString($0)) },
                               displayedComponents: .hourAndMinute)
                        .labelsHidden()
                } else {
                    Button("Uhrzeit erfassen") { journal.values[field.key] = .string(Self.timeString(.now)) }
                }
            }
            .padding(.vertical, Space.xs)
            .id("field-\(field.key)")
        case .photo:
            let count = journal.values[field.key]?.array?.count ?? 0
            VStack(alignment: .leading, spacing: Space.xs) {
                BasicsInputLabel(title: field.label, required: field.required)
                Button {
                    journal.values[field.key] = media.isEmpty ? nil : .array(media.map { JSONValue($0) })
                } label: {
                    Label(count == 0 ? "Fotos dieses Eintrags zuordnen" : "\(count) \(count == 1 ? "Foto" : "Fotos") zugeordnet", systemImage: "photo")
                }
                .disabled(media.isEmpty)
                if let help = field.help { Text(help).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
            }
            .padding(.vertical, Space.xs)
            .id("field-\(field.key)")
        default:
            if let schemaField = Self.schemaField(field) {
                BasicsFieldInput(field: schemaField, schema: valuesSchema, lists: lists, values: $journal.values,
                                 dictation: field.type == .textarea)
                    .id("field-\(field.key)")
            }
        }
    }

    /// Eigene Felder als Formular der Basisdaten (für die Eingaben mit Kacheln, Plus und Minus).
    private var valuesSchema: FormSchema {
        FormSchema(key: "bautagebuch", version: 0, groups: [FormSchema.Group(key: "werte", label: "Baustellenwerte",
                                                                             fields: form.fields.compactMap(Self.schemaField))])
    }

    static func schemaField(_ field: DiaryForm.Field) -> FormSchema.Field? {
        let type: FormSchema.FieldType
        switch field.type {
        case .text: type = .text
        case .textarea: type = .textarea
        case .number: type = .number
        case .integer: type = .integer
        case .boolean: type = .boolean
        case .select: type = .select
        case .date: type = .date
        case .time, .photo: return nil
        }
        return FormSchema.Field(key: field.key, label: field.label, type: type, list: field.list, path: field.key, required: field.required,
                                unit: field.unit, help: field.help)
    }

    static let areaField = FormSchema.Field(key: "area", label: "Fläche", type: .number, path: "area", unit: "m²")
    static let quantityField = FormSchema.Field(key: "quantity", label: "Menge", type: .number, path: "quantity")

    // MARK: Hilfen

    private func staffSummary(help: String?) -> String {
        guard !journal.staff.isEmpty else { return help ?? "Wer war heute vor Ort?" }
        let count = journal.staff.count
        let people = count == 1 ? "1 Person" : "\(count) Personen"
        let total = journal.totalHours
        return total > 0 ? "\(people), \(Self.number(total)) Std." : people
    }

    private func workSummary(help: String?) -> String {
        guard !journal.work.isEmpty else { return help ?? "Räume und Flächen" }
        let count = journal.work.count
        let rows = count == 1 ? "1 Fläche" : "\(count) Flächen"
        let area = journal.totalArea
        return area > 0 ? "\(rows), \(Self.number(area)) m²" : rows
    }

    private func binding(_ keyPath: WritableKeyPath<DiaryJournal, String?>) -> Binding<String> {
        Binding { journal[keyPath: keyPath] ?? "" } set: { journal[keyPath: keyPath] = $0.isEmpty ? nil : $0 }
    }

    private var currentHours: Double? {
        recordsTime ? DiaryJournal.workHours(start: Self.timeString(start), end: Self.timeString(end)) : nil
    }

    private func addEquipment() {
        let item = newEquipment.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !item.isEmpty else { return }
        if !journal.equipment.contains(item) { journal.equipment.append(item) }
        newEquipment = ""
    }

    static func number(_ value: Double) -> String {
        value.formatted(.number.precision(.fractionLength(0...2)).locale(Locale(identifier: "de_DE")))
    }

    /// „07:00:00“ als Uhrzeit von heute.
    static func time(_ text: String) -> Date {
        let parts = text.split(separator: ":").compactMap { Int($0) }
        return Calendar.current.date(bySettingHour: parts.first ?? 7, minute: parts.count > 1 ? parts[1] : 0, second: 0, of: .now) ?? .now
    }

    static func timeString(_ date: Date) -> String {
        let parts = Calendar.current.dateComponents([.hour, .minute], from: date)
        return String(format: "%02d:%02d:00", parts.hour ?? 0, parts.minute ?? 0)
    }

    private var currentJournal: DiaryJournal {
        var result = journal
        result.temperatureNoonCelsius = recordsTemperature ? noonTemperature : nil
        result.startTime = recordsTime ? Self.timeString(start) : nil
        result.endTime = recordsTime ? Self.timeString(end) : nil
        return result
    }

    private var draft: DiaryDraft {
        DiaryDraft(day: CalendarDay.string(day), text: text, weather: weather?.rawValue,
                   temperature: recordsTemperature ? temperature : nil, workers: workers, media: media.isEmpty ? nil : media,
                   journal: currentJournal)
    }

    /// Formular, Wertelisten, Räume und Vorbelegung aus der Einsatzplanung (offline aus dem gespeicherten Stand).
    private func loadContext() async {
        guard let service = model.active?.service else { return }
        let bauakte = try? await service.bauakte(bauakteId)
        form = await service.diaryForm(objectType: bauakte?.project.objectType?.rawValue, using: model.active?.client)
        lists = await service.valueLists()
        rooms = (try? await service.rooms(of: bauakteId)) ?? []
        screedType = bauakte?.project.screedType?.title
        guard let store = model.active?.sync?.store, let planning = await MyPlanning(store: store).cached() else { return }
        plannedEquipment = Array(Set(planning.range.assignments.filter { $0.bauakteId == bauakteId }.flatMap { $0.resources.map(\.name) })).sorted()
        let planned = DiaryJournal.prefill(from: planning.range.assignments, day: CalendarDay.string(day), bauakteId: bauakteId)
        guard !planned.staff.isEmpty || !planned.equipment.isEmpty else { return }
        journal.staff = planned.staff
        journal.equipment = planned.equipment
        journal.crew = planned.crew
        if let startTime = planned.startTime {
            recordsTime = true
            start = Self.time(startTime)
            if let endTime = planned.endTime { end = Self.time(endTime) }
        }
        prefilled = true
    }

    private func restoreDraft() async {
        let stored = await keeper.restore(scope: bauakteId, model: model)
        #if DEBUG
        if shotScene == "tagebuch-entwurf" {
            text = "Estrich im EG eingebracht, 65 mm.\nRanddämmstreifen im Bad nachgesetzt."
            weather = .cloudy
            workers = 3
            restoredAt = Date.now.addingTimeInterval(-25 * 60)
            return
        }
        if shotScene == "tagebuch-medien" {
            // Zwei Demofotos des Einfamilienhauses als bereits aufgenommene Medien.
            text = "Estrich im OG eingebracht, Randstreifen nachgesetzt."
            media = ["0193a1b2-de00-7000-8000-00000000a003", "0193a1b2-de00-7000-8000-00000000a005"].compactMap(UUID.init(uuidString:))
            return
        }
        if shotScene == "tagebuch-erweitert" || shotScene == "tagebuch-werte" || shotScene == "tagebuch-wetter" {
            showsWeather = shotScene == "tagebuch-wetter"
            // Erweiterte Erfassung: Personal aus der Planung, Leistungen aus den Räumen, Lieferung, Baustellenwerte, Behinderung.
            text = "Estrich im OG eingebracht, 65 mm."
            weather = .cloudy
            recordsTemperature = true
            temperature = 6
            noonTemperature = 11
            journal.precipitation = DiaryPrecipitation.none
            journal.wind = .light
            if journal.staff.isEmpty {
                journal.staff = [DiaryStaff(name: "Max Huber", hours: 8.5, role: "Vorarbeiter"), DiaryStaff(name: "Lukas Brandl", hours: 8.5)]
            }
            journal.work = rooms.prefix(2).map { DiaryWork(room: $0, screedType: screedType) }
            if journal.work.isEmpty { journal.work = [DiaryWork(room: "Wohnen OG", areaSquareMeters: 32.5, screedType: screedType, thicknessMm: 65)] }
            journal.deliveries = [DiaryDelivery(material: "Estrichsand 0/8", quantity: 18, unit: "t", supplier: "Kieswerk Demo", deliveryNote: "LS 4712")]
            journal.values = ["estrichTemperatur": .number(12.5), "raumluftfeuchte": .number(64), "fensterEingebaut": .bool(true)]
            journal.hindrances = "Zufahrt bis 9 Uhr durch Kran blockiert."
            return
        }
        if shotScene != nil { return }
        #endif
        guard let stored, !stored.value.isEmpty else {
            if text.isEmpty { text = suggestedText }
            return
        }
        text = stored.value.text
        day = CalendarDay.date(stored.value.day) ?? day
        weather = stored.value.weather.flatMap(DiaryWeather.init(rawValue:))
        if let degrees = stored.value.temperature {
            recordsTemperature = true
            temperature = degrees
        }
        workers = stored.value.workers
        media = stored.value.media ?? []
        if let saved = stored.value.journal {
            journal = saved
            if let noon = saved.temperatureNoonCelsius { noonTemperature = noon }
            if let startTime = saved.startTime {
                recordsTime = true
                start = Self.time(startTime)
                if let endTime = saved.endTime { end = Self.time(endTime) }
            }
            prefilled = false
        }
        showsWeather = weather != nil || recordsTemperature || journal.precipitation != nil || journal.wind != nil
        showsDeliveries = !journal.deliveries.isEmpty
        restoredAt = stored.savedAt
    }

    private func discardDraft() {
        text = suggestedText
        weather = nil
        showsWeather = false
        showsDeliveries = false
        recordsTemperature = false
        workers = 0
        media = []
        journal = DiaryJournal()
        day = .now
        restoredAt = nil
        Task {
            await keeper.discardRestored()
            await loadContext()
        }
    }

    /// Textbaustein anfügen: neuer Satz bzw. neue Zeile, falls schon Text da ist.
    private func append(_ phrase: String) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        text = trimmed.isEmpty ? phrase : "\(trimmed)\n\(phrase)"
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        let entryJournal = currentJournal
        let missing = form.missingRequired(text: text, weather: weather, journal: entryJournal, hasSignature: signature != nil)
        if !missing.isEmpty {
            error = "Bitte noch angeben: \(missing.joined(separator: ", "))."
            return
        }
        if signature != nil, signerName.trimmingCharacters(in: .whitespaces).isEmpty {
            error = "Bitte den Namen zur Unterschrift angeben."
            return
        }
        do throws(SiteRecordError) {
            let videos = Set((try? await service.files(of: bauakteId))?.filter(\.isVideo).map(\.id) ?? [])
            let staffCount = entryJournal.cleaned.staff.count
            var input = NewDiaryEntry(day: CalendarDay.string(day), text: text, weather: weather,
                                      temperatureCelsius: recordsTemperature ? temperature : nil,
                                      workersPresent: staffCount > 0 ? staffCount : (workers == 0 ? nil : workers),
                                      photoFileIds: media.filter { !videos.contains($0) },
                                      videoFileIds: media.filter { videos.contains($0) })
            input.journal = entryJournal
            input.signaturePng = signature
            input.signerName = signerName
            try await service.addDiaryEntry(input, to: bauakteId)
            model.active?.sync?.localChangeMade()
            await keeper.finish()
            onDone()
        } catch {
            self.error = error.message
        }
    }
}

struct DiaryRow: View {
    let entry: DiaryEntry
    var authorName: String?
    /// Datum in der Zeile, wenn kein Abschnittskopf es zeigt.
    var showsDate = false
    /// Verknüpfte Fotos und Videos (soweit auf dem Gerät bekannt), als Miniaturen unter dem Text.
    var media: [FileItem] = []
    var onOpenMedia: ((FileItem) -> Void)?

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            summary
            if !media.isEmpty {
                DiaryMediaStrip(files: media, onOpen: onOpenMedia)
            }
        }
        .padding(.vertical, Space.xs)
    }

    private var summary: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(spacing: Space.s) {
                if showsDate {
                    Text(Self.dayTitle(entry.day)).font(Typo.subheadStrong).foregroundStyle(Theme.textSecondary)
                }
                if entry.hasHindrance {
                    Chip(text: entry.journal.hindranceNotice ? "Behinderungsanzeige" : "Behinderung", symbol: "exclamationmark.triangle.fill", tone: .warning)
                }
                Spacer(minLength: 0)
                SyncStateBadge(state: entry.syncState)
            }
            if !entry.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                Text(entry.text.trimmingCharacters(in: .whitespacesAndNewlines))
                    .font(Typo.body)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            if let facts = Self.facts(entry) {
                Text(facts).font(Typo.subhead).foregroundStyle(Theme.textPrimary)
            }
            if let hindrance = DiaryJournal.clean(entry.journal.hindrances) {
                Text("Behinderung: \(hindrance)").font(Typo.subhead).foregroundStyle(Theme.warning)
                    .fixedSize(horizontal: false, vertical: true)
            }
            let people = entry.journal.staff.isEmpty ? entry.workersPresent.map { "\($0) \($0 == 1 ? "Person" : "Personen") vor Ort" } : nil
            let signed = entry.hasSignature ? "unterschrieben von \(entry.signedByName ?? "Bauleitung")" : nil
            let meta = [authorName, people, signed].compactMap { $0 }
            if !meta.isEmpty {
                Text(meta.joined(separator: ", ")).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
        }
        .accessibilityElement(children: .combine)
    }

    /// Kurzinfo: Personal mit Stunden, ausgeführte Fläche, Geräte (Materialeingang und Wetter nur im Eintrag und im Bericht).
    static func facts(_ entry: DiaryEntry) -> String? {
        let journal = entry.journal
        var parts: [String] = []
        if !journal.staff.isEmpty {
            let people = journal.staff.count == 1 ? "1 Person" : "\(journal.staff.count) Personen"
            parts.append(journal.totalHours > 0 ? "\(people), \(NewDiaryEntryView.number(journal.totalHours)) Std." : people)
        }
        if journal.totalArea > 0 {
            parts.append("\(NewDiaryEntryView.number(journal.totalArea)) m² ausgeführt")
        } else if !journal.work.isEmpty {
            parts.append(journal.work.count == 1 ? "1 Leistung" : "\(journal.work.count) Leistungen")
        }
        if !journal.equipment.isEmpty { parts.append(journal.equipment.joined(separator: ", ")) }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// „Heute · Montag, 26. Oktober“, „Gestern · …“, sonst „Freitag, 23. Oktober“ (Jahr nur, wenn nicht das laufende).
    static func dayTitle(_ day: String, now: Date = .now) -> String {
        guard let date = CalendarDay.date(day) else { return day }
        let calendar = Calendar.current
        let sameYear = calendar.component(.year, from: date) == calendar.component(.year, from: now)
        let text = sameYear ? date.formatted(.dateTime.weekday(.wide).day().month(.wide))
                            : date.formatted(.dateTime.weekday(.wide).day().month(.wide).year())
        if calendar.isDateInToday(date) { return "Heute, \(text)" }
        if calendar.isDateInYesterday(date) { return "Gestern, \(text)" }
        return text
    }
}
