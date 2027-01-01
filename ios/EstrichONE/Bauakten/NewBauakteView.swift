import CoreLocation
import EstrichCore
import SwiftUI

/// Schnellanlage auf der Baustelle (09), offline möglich. Standard ist ein geführter Assistent in sechs Schritten
/// (Kunde, Baustelle, Objekt und Estrich, Baustellenbedingungen mit Mischplatz-Fotos, Termine mit Wunschtermin,
/// Abschluss mit allen Freitexten); wer es eilig hat, schaltet auf das einseitige Formular um (die Wahl bleibt
/// gespeichert). Pflicht sind Bezeichnung und Kunde, vorhanden oder neu erfasst; ein neuer Kunde wird mit der Bauakte
/// übertragen und verknüpft. Das Blatt lässt sich nicht wegwischen: Abbrechen fragt nach, wenn schon etwas erfasst ist.
/// Eingaben wie bei „Basisdaten erfassen“: große Kacheln für Wertelisten und Ja/Nein, Plus und Minus für Zahlen, Kalender für
/// Termine, hinterlegte Textfelder (`BasicsFieldInput`). iPad: Inhalt in lesbarer Breite.
struct NewBauakteView: View {
    /// Was nach der Anlage geschieht.
    enum Next {
        case open
        case photograph
        /// Man ist beim Kunden vor Ort: gleich die Erstbegehung der neuen Bauakte durchführen.
        case inspect
    }

    /// Neue (oder ähnliche, vorhandene) Bauakte; danach öffnen, fotografieren oder Erstbegehung durchführen.
    let onCreated: (UUID, Next) -> Void
    /// Aus der Kundenkartei: dieser Kunde ist schon gewählt.
    var initialCustomer: Contact?

    init(initialCustomer: Contact? = nil, onCreated: @escaping (UUID, Next) -> Void) {
        self.initialCustomer = initialCustomer
        self.onCreated = onCreated
    }

    enum Mode: String, CaseIterable, Identifiable {
        case wizard
        case form
        var id: String { rawValue }
        var title: String { self == .wizard ? "Assistent" : "Formular" }
    }

    enum Step: Int, CaseIterable {
        case customer
        case site
        case project
        case conditions
        case schedule
        case details

        var title: String {
            switch self {
            case .customer: "Kunde"
            case .site: "Baustelle"
            case .project: "Objekt"
            case .conditions: "Bedingungen"
            case .schedule: "Termine"
            case .details: "Abschluss"
            }
        }

        var question: String {
            switch self {
            case .customer: "Für wen bauen wir?"
            case .site: "Wo ist die Baustelle?"
            case .project: "Was wird gebaut?"
            case .conditions: "Wie sieht es vor Ort aus?"
            case .schedule: "Wann wünscht der Kunde?"
            case .details: "Alles richtig?"
            }
        }

        var hint: String {
            switch self {
            case .customer: "Vorhandenen Kunden suchen oder neu erfassen, auch ohne Verbindung."
            case .site: "Adresse, Bezeichnung und Art. Den Standort übernimmt die App auf Knopfdruck."
            case .project: "Objekt, Fläche, Geschosse und Estrich. Alle Angaben sind optional und später ergänzbar."
            case .conditions: "Zugang, Mischplatz mit Fotos, Anlieferung, Wasser und Strom, Restsand."
            case .schedule: "Wunschtermin und Priorität. Die Ausführung ergibt sich aus der Einsatzplanung."
            case .details: "Hinweise und Beschreibung ergänzen, Angaben prüfen und anlegen. Die Übertragung erfolgt, sobald eine Verbindung besteht."
            }
        }
    }

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @SwiftUI.AppStorage("newBauakteMode") private var mode: Mode = .wizard
    @State private var step: Step = .customer
    @State private var input = NewBauakte(title: "")
    /// Zuletzt automatisch eingetragene Bezeichnung; solange sie unverändert ist, folgt sie Kunde und Adresse.
    @State private var automaticTitle = ""
    @State private var customer: Contact?
    @State private var newCustomer: NewCustomer?
    @State private var lexware = LexwareCheckState()
    /// Kundensuche der Kundenauswahl; ihre Abfragen laufen einmal am Formular.
    @State private var customerSearch = CustomerSearch()
    @State private var locating = false
    @State private var locationHint: String?
    @State private var similar: [Bauakte] = []
    @State private var errorMessage: String?
    @State private var saving = false
    /// Ziel nach dem Anlegen, während die Rückfrage „Ohne Prüfung anlegen“ offen ist.
    @State private var pendingNext: Next = .open
    /// Was gleich nach der Anlage geschieht (eine Hauptschaltfläche „Anlegen“ statt drei gleichrangiger).
    @State private var afterCreation: Next = .open
    @State private var location = LocationProvider()
    /// Formular-Schema des Büros (offline: zuletzt geladener Stand); ohne Schema die festen Felder.
    @State private var schema: FormSchema?
    @State private var lists = ValueLists([])
    /// Fotos zu Feldern mit Fotos (Mischplatz), nach Schlüssel in `project` (z. B. „mixingSitePhotoIds“); nach dem Anlegen gespeichert.
    @State private var fieldPhotos: [String: [Data]] = [:]
    /// Feld, für das „Foto aufnehmen“ die Kamera öffnet (``FieldPhotoCamera`` an der Liste).
    @State private var cameraFor: String?
    /// Rückfrage beim Abbrechen, wenn schon etwas erfasst ist.
    @State private var confirmsCancel = false
    /// Bildschirmtastatur offen: Die Leiste unten macht solange Platz.
    @State private var isTyping = false
    @FocusState private var focus: Field?

    private enum Field: Hashable {
        case title, street, postalCode, city
    }

    var body: some View {
        NavigationStack {
            ScrollViewReader { proxy in
                form
                    // Kundensuche: Suchfeld nach oben, damit die Treffer über der Tastatur stehen.
                    .onChange(of: customerSearch.isSearching) { showSearch(proxy) }
                    .onChange(of: customerSearch.results.map(\.id)) { showSearch(proxy) }
                    // Hinweise über den Feldern schieben das Feld mit dem Fokus nach unten: wieder sichtbar machen.
                    .onChange(of: customerSearch.similar.map(\.id)) { revealInput() }
                    .onChange(of: lexware.hits.count) { revealInput() }
            }
            .formKeyboard(isTyping: $isTyping)
            // iPad: lesbare Breite statt über die ganze Fläche gezogener Felder. Der gruppierte Hintergrund reicht über die
            // ganze Breite des Blatts (hell und dunkel), damit links und rechts keine abweichende Fläche entsteht.
            .scrollContentBackground(.hidden)
            .frame(maxWidth: sizeClass == .regular ? 760 : .infinity)
            .frame(maxWidth: .infinity)
            .background(Theme.canvas.ignoresSafeArea())
            .errorBanner($errorMessage, identifier: "newBauakteError")
            .pageTitle("Neue Bauakte")
            .navigationBarTitleDisplayMode(.inline)
            .alert(LexwareCustomerCheck.uncheckedTitle, isPresented: $lexware.askUnchecked) {
                Button("Ohne Prüfung anlegen") { Task { await create(next: pendingNext, uncheckedConfirmed: true) } }
                Button("Abbrechen", role: .cancel) {}
            } message: {
                Text(LexwareCustomerCheck.uncheckedQuestion)
            }
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") {
                        if hasInput { confirmsCancel = true } else { dismiss() }
                    }
                    .accessibilityIdentifier("newBauakteCancel")
                }
                ToolbarItem(placement: .primaryAction) {
                    Menu {
                        Picker("Darstellung", selection: $mode) {
                            Label("Schritt für Schritt", systemImage: "list.number").tag(Mode.wizard)
                            Label("Alles auf einer Seite", systemImage: "list.bullet").tag(Mode.form)
                        }
                    } label: {
                        Label("Darstellung", systemImage: "slider.horizontal.3")
                    }
                    .accessibilityIdentifier("newBauakteModePicker")
                }
            }
            .confirmationDialog("Anlage abbrechen?", isPresented: $confirmsCancel, titleVisibility: .visible) {
                Button("Eingaben verwerfen", role: .destructive) { dismiss() }
                Button("Weiter bearbeiten", role: .cancel) {}
            } message: {
                Text("Die bisherigen Angaben gehen verloren.")
            }
            .safeAreaInset(edge: .bottom) { if !isTyping { bottomBar } }
            .modifier(FieldPhotoCamera(target: $cameraFor) { key, photo in
                if (fieldPhotos[key] ?? []).count < FieldPhotos.max { fieldPhotos[key, default: []].append(photo) }
            })
            .task(id: shotScene) { await applyShotScene() }
            .onAppear {
                if customer == nil, newCustomer == nil, let initialCustomer {
                    customer = initialCustomer
                    if mode == .wizard { step = .site }
                }
            }
            .onChange(of: mode) {
                Keyboard.dismiss()
                errorMessage = nil
            }
            .onChange(of: step) {
                // Kein Feld öffnet die Tastatur von selbst: erst sehen, was der Schritt fragt.
                Keyboard.dismiss()
                errorMessage = nil
            }
            .task(id: "\(input.title)|\(input.street ?? "")|\(input.city ?? "")|\(input.latitude ?? 0)") { await findSimilar() }
            .onChange(of: suggestion, initial: true) { fillTitle() }
            .customerChooserTasks(customerSearch, model: model, newCustomer: newCustomer, lexware: $lexware)
            .sensoryFeedback(.selection, trigger: step)
            .task {
                guard let service = model.active?.service else { return }
                schema = await service.formSchema(using: model.active?.client)
                lists = await service.valueLists()
            }
        }
        .presentationDetents([.large])
        // iPad: großes Blatt statt des schmalen Formularblatts, damit Kacheln und Kalender Platz haben.
        .modifier(PageSizedSheet())
        // Nicht versehentlich wegwischen: Schließen nur über „Abbrechen“ (mit Rückfrage) oder „Anlegen“.
        .interactiveDismissDisabled()
    }

    private var form: some View {
        Form {
            if mode == .wizard {
                Section {
                    VStack(alignment: .leading, spacing: Space.m) {
                        StepProgress(steps: Step.allCases.map(\.title), current: step.rawValue)
                        VStack(alignment: .leading, spacing: Space.xs) {
                            Text(step.question)
                                .font(Typo.title)
                                .foregroundStyle(Theme.textPrimary)
                                .accessibilityAddTraits(.isHeader)
                            Text(step.hint)
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    .listRowBackground(Color.clear)
                    .listRowInsets(EdgeInsets(top: Space.s, leading: Space.xs, bottom: Space.s, trailing: Space.xs))
                }
                switch step {
                case .customer:
                    customerSection
                case .site:
                    // Erst die Adresse: daraus entsteht der Vorschlag für die Bezeichnung.
                    siteSection
                    titleSection
                case .project:
                    projectFields
                case .conditions:
                    conditionFields
                case .schedule:
                    scheduleFields
                case .details:
                    freeTextFields
                    summarySection
                }
            } else {
                customerSection
                siteSection
                titleSection
                projectFields
                conditionFields
                scheduleFields
                freeTextFields
                afterCreationSection
            }
            similarSection
        }
    }

    /// Suchfeld an den oberen Rand rücken, solange darin geschrieben wird.
    private func showSearch(_ proxy: ScrollViewProxy) {
        guard customerSearch.isSearching else { return }
        Task {
            // Erst nach dem Einblenden der Tastatur steht der sichtbare Bereich fest.
            try? await Task.sleep(for: .milliseconds(350))
            guard customerSearch.isSearching else { return }
            withAnimation { proxy.scrollTo(CustomerSearch.fieldID, anchor: .top) }
        }
    }

    private func revealInput() {
        guard isTyping else { return }
        Task {
            try? await Task.sleep(for: .milliseconds(250))
            Keyboard.revealInput()
        }
    }

    /// Schon etwas erfasst? Dann fragt „Abbrechen“ nach.
    private var hasInput: Bool {
        input.title != automaticTitle || newCustomer != nil || (customer != nil && customer?.id != initialCustomer?.id) || input.street != nil
            || input.city != nil || !(input.projectData ?? [:]).isEmpty || !input.project.isEmpty || input.siteNotes != nil
            || input.description != nil || !fieldPhotos.values.allSatisfy(\.isEmpty)
    }

    // MARK: Abschnitte

    private var titleSection: some View {
        Section {
            VStack(alignment: .leading, spacing: Space.s) {
                BasicsInputLabel(title: "Bezeichnung", required: true)
                HStack(spacing: Space.s) {
                    TextField("z. B. Müller, Landshut", text: $input.title)
                        .focused($focus, equals: .title)
                        .submitLabel(.done)
                        .textInputAutocapitalization(.sentences)
                        .basicsTextInput()
                        .accessibilityIdentifier("newTitleField")
                    if !input.title.isEmpty {
                        Button {
                            input.title = ""
                            focus = .title
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .foregroundStyle(Theme.textTertiary)
                                .frame(width: Size.minTap, height: Size.minTap)
                        }
                        .buttonStyle(.borderless)
                        .accessibilityLabel("Bezeichnung leeren")
                        .accessibilityIdentifier("newTitleClear")
                    }
                }
                if input.title.isEmpty, !suggestion.isEmpty {
                    Button {
                        automaticTitle = suggestion
                        input.title = suggestion
                    } label: {
                        Label("Vorschlag übernehmen: \(suggestion)", systemImage: "text.badge.plus")
                            .frame(maxWidth: .infinity, minHeight: Size.minTap, alignment: .leading)
                    }
                    .buttonStyle(.borderless)
                }
            }
            .padding(.vertical, Space.xs)
            VStack(alignment: .leading, spacing: Space.s) {
                BasicsInputLabel(title: "Art")
                kindTiles
            }
            .padding(.vertical, Space.xs)
        } header: {
            Text("Bauvorhaben")
        }
    }

    @ViewBuilder
    private var customerSection: some View {
        if customer == nil {
            // Vorhandener oder neuer Kunde als zwei große Kacheln; die Suche bzw. die Felder folgen darunter.
            Section {
                HStack(spacing: Space.s) {
                    ChoiceButton(title: "Kunde suchen", symbol: "magnifyingglass", isSelected: newCustomer == nil) {
                        withAnimation { newCustomer = nil }
                    }
                    .accessibilityIdentifier("customerModeSearch")
                    ChoiceButton(title: "Neuer Kunde", symbol: "person.crop.circle.badge.plus", isSelected: newCustomer != nil) {
                        if newCustomer == nil {
                            withAnimation { newCustomer = NewCustomer(name: customerSearch.search.trimmingCharacters(in: .whitespaces)) }
                        }
                    }
                    .accessibilityIdentifier("customerModeNew")
                }
                .listRowInsets(EdgeInsets(top: Space.s, leading: Space.s, bottom: Space.s, trailing: Space.s))
            }
        }
        CustomerChooser(customer: $customer, newCustomer: $newCustomer, lexware: $lexware,
                        siteAddress: (street: input.street, postalCode: input.postalCode, city: input.city), state: customerSearch)
    }

    private var siteSection: some View {
        Section {
            VStack(alignment: .leading, spacing: Space.s) {
                Button {
                    Keyboard.dismiss()
                    Task { await useCurrentLocation() }
                } label: {
                    ActionLabel("Aktuellen Standort übernehmen", systemImage: "location.fill", isBusy: locating)
                }
                .estrichButton(.secondary, size: .regular, fullWidth: true)
                .disabled(locating)
                .accessibilityIdentifier("newUseLocation")
                if let address = customerAddress, input.street == nil, input.city == nil {
                    Button {
                        input.street = address.street
                        input.postalCode = address.postalCode
                        input.city = address.city
                    } label: {
                        Label("Adresse des Kunden übernehmen", systemImage: "arrow.down.doc")
                    }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("newUseCustomerAddress")
                }
                if let locationHint {
                    Text(locationHint)
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .fullRowSeparator()
            .padding(.vertical, Space.xs)
            VStack(alignment: .leading, spacing: Space.s) {
                BasicsInputLabel(title: "Straße und Hausnummer")
                TextField("z. B. Birkenweg 14", text: binding(\.street))
                    .textContentType(.fullStreetAddress)
                    .focused($focus, equals: .street)
                    .submitLabel(.next)
                    .onSubmit { focus = .postalCode }
                    .basicsTextInput()
                    .accessibilityIdentifier("newStreetField")
                HStack(alignment: .top, spacing: Space.s) {
                    VStack(alignment: .leading, spacing: Space.s) {
                        BasicsInputLabel(title: "PLZ")
                        TextField("PLZ", text: binding(\.postalCode))
                            .keyboardType(.numberPad)
                            .textContentType(.postalCode)
                            .focused($focus, equals: .postalCode)
                            .basicsTextInput()
                            .accessibilityIdentifier("newPostalCodeField")
                    }
                    .frame(maxWidth: 120)
                    VStack(alignment: .leading, spacing: Space.s) {
                        BasicsInputLabel(title: "Ort")
                        TextField("Ort", text: binding(\.city))
                            .textContentType(.addressCity)
                            .focused($focus, equals: .city)
                            .submitLabel(.done)
                            .basicsTextInput()
                            .accessibilityIdentifier("newCityField")
                    }
                }
            }
            .padding(.vertical, Space.xs)
        } header: {
            Text("Adresse der Baustelle")
        } footer: {
            Text("Kann später ergänzt werden.")
        }
    }

    private var projectValues: Binding<[String: JSONValue]> {
        Binding { input.projectData ?? [:] } set: { input.projectData = $0 }
    }

    /// Felder des Schemas in derselben großen Eingabe wie „Basisdaten erfassen“; Angaben „nur bei Ja“ erst bei „ja“, Fotos zum
    /// Feld (Mischplatz) werden vorgemerkt und nach dem Anlegen gespeichert.
    private func schemaSections(_ schema: FormSchema, step: BasicsStep) -> some View {
        let guide = BasicsGuide(schema: schema)
        let values = input.projectData ?? [:]
        return ForEach(guide.groups(step)) { group in
            Section {
                ForEach(group.fields.filter { schema.isShown($0, in: values) }) { field in
                    VStack(alignment: .leading, spacing: Space.s) {
                        BasicsFieldInput(field: field, schema: schema, lists: lists, values: projectValues,
                                         important: guide.importantKeys.contains(field.key), dictation: guide.offersDictation(field))
                        if field.photoKey != nil {
                            FieldPhotoDrafts(title: field.label, photos: Binding {
                                fieldPhotos[field.photoKey ?? field.key] ?? []
                            } set: { fieldPhotos[field.photoKey ?? field.key] = $0 }) {
                                Keyboard.dismiss()
                                cameraFor = field.photoKey ?? field.key
                            }
                        }
                    }
                    .fullRowSeparator()
                }
            } header: {
                Text(group.label)
            }
        }
    }

    /// Objekt, Fläche, Estrich: Felder des Schemas außer Baustellenbedingungen, Terminen und Freitexten. Alles optional.
    /// Ausführung von/bis wird nicht gefragt: sie ergibt sich aus der Einsatzplanung.
    @ViewBuilder
    private var projectFields: some View {
        if let schema {
            schemaSections(schema, step: .object)
        } else {
            ProjectFields(project: $input.project)
        }
    }

    /// Zugang, Mischplatz mit Fotos, Anlieferung mit Sattelzug, Wasser und Strom (Ort nur bei „ja“), Restsand.
    @ViewBuilder
    private var conditionFields: some View {
        if let schema { schemaSections(schema, step: .conditions) }
    }

    /// Wunschtermin und Priorität.
    @ViewBuilder
    private var scheduleFields: some View {
        if let schema { schemaSections(schema, step: .schedule) }
    }

    /// Freitexte erst zum Schluss: Hinweise und Zugang, Beschreibung und mehrzeilige Felder des Schemas.
    @ViewBuilder
    private var freeTextFields: some View {
        SiteNotesSection(text: Binding { input.siteNotes ?? "" } set: { input.siteNotes = $0.isEmpty ? nil : $0 })
        Section {
            FreeTextEditor(title: "Beschreibung", prompt: "Bauvorhaben, Besonderheiten, Absprachen", text: binding(\.description),
                           identifier: "newDescriptionField")
            DictationRow(text: binding(\.description), identifier: "dictateDescription")
        }
        if let schema { schemaSections(schema, step: .texts) }
    }

    private var projectBadges: [String] {
        if let schema { return schema.badges(for: input.projectData ?? [:], lists: lists) }
        return input.project.badges
    }

    /// Art der Bauakte als Kacheln (wie Wertelisten der Basisdaten).
    private var kindTiles: some View {
        LazyVGrid(columns: [GridItem(.adaptive(minimum: 132), spacing: Space.s)], spacing: Space.s) {
            ForEach(BauakteTemplate.allCases, id: \.self) { template in
                let selected = input.template == template
                ChoiceButton(title: template.title, symbol: selected ? "checkmark.circle.fill" : "circle", isSelected: selected) {
                    input.template = template
                }
                .accessibilityIdentifier("newKind-\(template.rawValue)")
            }
        }
    }

    @ViewBuilder
    private var summarySection: some View {
        Section {
            LabeledContent("Bauvorhaben", value: input.title.isEmpty ? "nicht angegeben" : input.title)
            LabeledContent("Kunde", value: customer?.name ?? newCustomer.map { "\($0.name) (neu)" } ?? "nicht gewählt")
            LabeledContent("Baustelle", value: addressLine ?? "noch ohne Adresse")
            LabeledContent("Art", value: input.template.title)
            if !projectBadges.isEmpty {
                LabeledContent("Kenndaten", value: projectBadges.joined(separator: ", "))
            }
            if let schema {
                ForEach(schema.creationParts.conditions + schema.creationParts.schedule) { field in
                    if schema.isShown(field, in: input.projectData ?? [:]),
                       let value = FormSchema.display(field, FormSchema.value(field, in: input.projectData ?? [:]), lists: lists) {
                        LabeledContent(field.label, value: value)
                    }
                }
                let photoCount = fieldPhotos.values.map(\.count).reduce(0, +)
                if photoCount > 0 {
                    LabeledContent("Fotos", value: photoCount == 1 ? "1 Foto" : "\(photoCount) Fotos")
                }
            }
        } header: {
            Text("Übersicht")
        }
        afterCreationSection
    }

    /// Was nach „Anlegen“ geschieht: Akte öffnen, fotografieren oder gleich die Erstbegehung.
    private var afterCreationSection: some View {
        Section {
            HStack(spacing: Space.s) {
                ChoiceButton(title: "Akte öffnen", symbol: "folder", isSelected: afterCreation == .open) { afterCreation = .open }
                    .accessibilityIdentifier("afterCreateOpen")
                ChoiceButton(title: "Fotografieren", symbol: "camera", isSelected: afterCreation == .photograph) { afterCreation = .photograph }
                    .accessibilityIdentifier("afterCreatePhotograph")
                // Nur mit eingeschaltetem Modul „Erstbegehung“ (ab Werk aus).
                if inspectionsOn {
                    ChoiceButton(title: "Erstbegehung", symbol: "checklist", isSelected: afterCreation == .inspect) { afterCreation = .inspect }
                        .accessibilityIdentifier("createAndInspectButton")
                }
            }
            .listRowInsets(EdgeInsets(top: Space.s, leading: Space.s, bottom: Space.s, trailing: Space.s))
        } header: {
            Text("Gleich danach")
        } footer: {
            if inspectionsOn {
                Text("Die Erstbegehung kann im Anschluss erfasst werden.")
            }
        }
    }

    /// Modul „Erstbegehung“ eingeschaltet (ältere Server ohne Modulliste: an).
    private var inspectionsOn: Bool { (model.active?.sync?.modules ?? .allOn).isOn(AppModules.inspections) }

    @ViewBuilder
    private var similarSection: some View {
        if !similar.isEmpty, mode == .form || step != .customer {
            Section {
                ForEach(similar) { bauakte in
                    Button {
                        onCreated(bauakte.id, .open)
                    } label: {
                        Label {
                            VStack(alignment: .leading) {
                                Text("Ähnliche Bauakte: \(bauakte.number.map { "\($0), " } ?? "")\(bauakte.title)")
                                if let address = bauakte.addressLine { Text(address).font(.footnote) }
                                Text("Öffnen statt neu anlegen").font(.footnote.weight(.semibold))
                            }
                        } icon: {
                            Image(systemName: "exclamationmark.triangle.fill")
                        }
                        .foregroundStyle(Theme.warning)
                    }
                    .accessibilityIdentifier("similarBauakte")
                }
            }
        }
    }

    /// Unten: im Assistenten Zurück/Weiter, im letzten Schritt bzw. im Formular die beiden Anlage-Schaltflächen.
    private var bottomBar: some View {
        // Alle Schaltflächen gleich groß, einzeilig.
        VStack(spacing: 8) {
            if mode == .wizard, step != .details {
                HStack(spacing: 10) {
                    if step != .customer {
                        Button { goBack() } label: { Label("Zurück", systemImage: "chevron.left") }
                            .estrichButton(.secondary, size: .regular, fullWidth: true)
                            .accessibilityIdentifier("wizardBackButton")
                    }
                    Button { goNext() } label: {
                        HStack(spacing: Space.s) {
                            Text("Weiter")
                            Image(systemName: "chevron.right").imageScale(.medium).accessibilityHidden(true)
                        }
                    }
                        .estrichButton(.primary, size: .regular, fullWidth: true)
                        .accessibilityIdentifier("wizardNextButton")
                }
            } else {
                HStack(spacing: 10) {
                    if mode == .wizard {
                        Button { goBack() } label: { Label("Zurück", systemImage: "chevron.left") }
                            .estrichButton(.secondary, size: .regular, fullWidth: true)
                            .accessibilityIdentifier("wizardBackButton")
                    }
                    Button {
                        Task { await create(next: afterCreation) }
                    } label: {
                        Label("Anlegen", systemImage: "checkmark")
                    }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("createButton")
                }
            }
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .disabled(saving)
        // iPad: Schaltflächen in der Breite des Formulars, die Leiste selbst über die ganze Breite.
        .frame(maxWidth: sizeClass == .regular ? 760 - 2 * Space.l : .infinity)
        .frame(maxWidth: .infinity)
        .padding(.horizontal, Space.l)
        .padding(.top, Space.m)
        .padding(.bottom, Space.s)
        .background(Theme.surface.ignoresSafeArea(edges: .bottom))
    }

    /// Screenshot-Modus: Schritt „neu-2“ … „neu-6“ mit Beispieleingaben zeigen.
    private func applyShotScene() async {
        // Kundenschritt mit den Feldern für einen neuen Kunden.
        if shotScene == "neu-kunde" {
            mode = .wizard
            step = .customer
            newCustomer = NewCustomer(name: "")
            return
        }
        guard let scene = shotScene, scene.hasPrefix("neu-"), let number = Int(scene.dropFirst(4)), number > 1,
              let service = model.active?.service else { return }
        mode = .wizard
        if customer == nil {
            customer = ((try? await service.contacts()) ?? []).first { !$0.isCompany }
        }
        input.street = "Birkenweg 14"
        input.postalCode = "84036"
        input.city = "Landshut"
        if number >= 3 {
            input.project.objectType = .efh
            input.project.totalArea = 168
            input.projectData = ["objectType": .string("efh"), "totalArea": .number(168), "screedType": .string("ct"), "floors": .string("EG, OG, Garage"),
                                 "nominalThicknessMm": .number(65), "underfloorHeating": .bool(true)]
        }
        if number >= 4 {
            input.projectData?["buildingAccess"] = .string("Über die Garage, Schlüssel beim Nachbarn")
            input.projectData?["mixingSite"] = .string("Hofeinfahrt links, befestigt")
            input.projectData?["semiTrailerAccess"] = .bool(false)
            input.projectData?["semiTrailerNote"] = .string("Enge Zufahrt, nur Solofahrzeug")
            input.projectData?["waterOnSite"] = .bool(true)
            input.projectData?["waterOnSiteLocation"] = .string("Außenhahn an der Garage")
            input.projectData?["powerOnSite"] = .bool(false)
            input.projectData?["residualSand"] = .string("bigPack")
            if let photo = DemoContent.make().photos.first(where: { $0.caption == "Pumpe am Straßenrand" })?.jpeg {
                fieldPhotos["mixingSitePhotoIds"] = [photo]
            }
        }
        if number >= 5 {
            let wish = Calendar.current.date(byAdding: .day, value: 21, to: .now) ?? .now
            input.projectData?["desiredDate"] = .string(CalendarDay.string(wish))
            input.projectData?["priority"] = .string("normal")
        }
        if number >= 6 {
            input.siteNotes = "Pumpe am Straßenrand aufstellen, Nachbarn vorher informieren."
        }
        step = Step(rawValue: min(number - 1, Step.details.rawValue)) ?? .site
    }

    // MARK: Ablauf

    private func goNext() {
        if let problem = problem(upTo: step) {
            errorMessage = problem
            return
        }
        if let next = Step(rawValue: step.rawValue + 1) {
            withAnimation { step = next }
        }
    }

    private func goBack() {
        if let previous = Step(rawValue: step.rawValue - 1) {
            withAnimation { step = previous }
        }
    }

    /// Fehlende Pflichtangaben bis einschließlich `step`.
    private func problem(upTo step: Step) -> String? {
        if customer == nil {
            guard let newCustomer else { return "Bitte einen Kunden wählen oder neu anlegen." }
            do throws(BauakteError) {
                try newCustomer.validate()
            } catch {
                return error.message
            }
        }
        if step.rawValue >= Step.site.rawValue, input.title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return BauakteError.titleRequired.message
        }
        if step.rawValue >= Step.project.rawValue, let schema {
            // Pflichtfelder je Schritt: Objekt, Bedingungen, Termine; Freitexte im Abschluss.
            let parts = schema.creationParts
            let checked: [FormSchema.Field] = (step.rawValue >= Step.project.rawValue ? parts.object.flatMap(\.fields) : [])
                + (step.rawValue >= Step.conditions.rawValue ? parts.conditions : [])
                + (step.rawValue >= Step.schedule.rawValue ? parts.schedule : [])
                + (step.rawValue >= Step.details.rawValue ? parts.texts : [])
            let values = input.projectData ?? [:]
            let missing = checked.filter { $0.required && schema.isShown($0, in: values) && FormSchema.isEmpty(FormSchema.value($0, in: values)) }
            if !missing.isEmpty { return "Bitte noch angeben: \(missing.map(\.label).joined(separator: ", "))." }
        }
        return nil
    }

    private var customerAddress: (street: String?, postalCode: String?, city: String?)? {
        if let customer, customer.addressLine != nil {
            return (street: customer.street, postalCode: customer.postalCode, city: customer.city)
        }
        if let newCustomer, newCustomer.street != nil || newCustomer.city != nil {
            return (street: newCustomer.street, postalCode: newCustomer.postalCode, city: newCustomer.city)
        }
        return nil
    }

    private var addressLine: String? {
        let place = [input.postalCode, input.city].compactMap { $0?.isEmpty == false ? $0 : nil }.joined(separator: " ")
        let parts = [input.street, place].compactMap { $0?.isEmpty == false ? $0 : nil }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// Bezeichnung aus Kunde und Baustelle: „Huber, Landshut“.
    private var suggestion: String {
        SiteTitle.suggest(customer: customer?.name ?? newCustomer?.name, isCompany: customer?.isCompany ?? newCustomer?.isCompany ?? false,
                          street: input.street, city: input.city)
    }

    /// Trägt die Bezeichnung ein, solange sie niemand von Hand geändert oder geleert hat.
    private func fillTitle() {
        guard input.title == automaticTitle else { return }
        automaticTitle = suggestion
        input.title = suggestion
    }

    private func binding(_ keyPath: WritableKeyPath<NewBauakte, String?>) -> Binding<String> {
        Binding(get: { input[keyPath: keyPath] ?? "" }, set: { input[keyPath: keyPath] = $0.isEmpty ? nil : $0 })
    }

    private func useCurrentLocation() async {
        locating = true
        defer { locating = false }
        do throws(LocationProvider.Failure) {
            let current = try await location.currentLocation()
            input.latitude = current.coordinate.latitude
            input.longitude = current.coordinate.longitude
            if let address = await location.address(for: current) {
                input.street = address.street ?? input.street
                input.postalCode = address.postalCode ?? input.postalCode
                input.city = address.city ?? input.city
                locationHint = "Adresse aus dem Standort übernommen. Bitte prüfen."
            } else {
                // Offline: nur Koordinaten (09, Abschnitt 3).
                locationHint = "Standort gespeichert. Die Adresse kann ohne Verbindung nicht ermittelt werden."
            }
        } catch .denied {
            locationHint = "Kein Zugriff auf den Standort. Die Adresse kann von Hand eingegeben werden."
        } catch {
            locationHint = "Der Standort konnte nicht bestimmt werden."
        }
    }

    private func findSimilar() async {
        try? await Task.sleep(for: .milliseconds(400))
        guard !Task.isCancelled, let service = model.active?.service else { return }
        let candidate = DuplicateFinder.Candidate(title: input.title, street: input.street, city: input.city,
                                                  latitude: input.latitude, longitude: input.longitude)
        similar = (try? await service.similar(to: candidate)) ?? []
    }

    private func create(next: Next, uncheckedConfirmed: Bool = false) async {
        guard let service = model.active?.service else { return }
        if let problem = problem(upTo: .details) {
            errorMessage = problem
            return
        }
        // Neuer Kunde: erst in Lexware Office prüfen, dann anlegen. Bei Treffern oder ohne Antwort nur nach ausdrücklicher Entscheidung.
        if customer == nil {
            switch await LexwareCustomerCheck.confirm(model, newCustomer, state: $lexware) {
            case .hits:
                errorMessage = LexwareCustomerCheck.existsMessage
                return
            case .unavailable:
                if !uncheckedConfirmed {
                    pendingNext = next
                    lexware.askUnchecked = true
                    return
                }
            case .proceed:
                break
            }
        }
        saving = true
        defer { saving = false }
        var data = input
        data.customerId = customer?.id
        if let schema, let values = data.projectData { data.projectData = schema.clearingHidden(values) }
        do throws(BauakteError) {
            let id = try await service.create(data, newCustomer: newCustomer)
            await storeFieldPhotos(of: id, project: data.projectData, service: service)
            model.active?.sync?.localChangeMade()
            onCreated(id, next)
        } catch {
            errorMessage = error.message
        }
    }

    /// Fotos zu Feldern (Mischplatz) mit der neuen Bauakte speichern und im Projekt vermerken (offline möglich).
    private func storeFieldPhotos(of id: UUID, project: [String: JSONValue]?, service: BauakteService) async {
        var values = project ?? [:]
        var changed = false
        for (key, photos) in fieldPhotos where !photos.isEmpty {
            let caption = schema?.fields.first { $0.photoKey == key }?.label
            var ids: [UUID] = []
            for photo in photos {
                if let fileId = try? await service.addPhoto(photo, to: id, capturedAt: .now, caption: caption) { ids.append(fileId) }
            }
            if !ids.isEmpty {
                values = FieldPhotos.setting(ids, key: key, in: values)
                changed = true
            }
        }
        if changed { try? await service.updateProject(json: values, of: id) }
    }
}

/// iPad (ab iOS 18): Blatt in Seitengröße statt des schmalen Formularblatts; auf dem iPhone ohne Wirkung.
struct PageSizedSheet: ViewModifier {
    var enabled = true

    func body(content: Content) -> some View {
        if #available(iOS 18.0, *) {
            if enabled {
                content.presentationSizing(.page)
            } else {
                content
            }
        } else {
            content
        }
    }
}

extension View {
    /// Fenster der App: öffnen immer groß, auf dem iPhone in voller Höhe, auf dem iPad als Seitenblatt. Statt `sheet` verwenden.
    func largeSheet<Content: View>(isPresented: Binding<Bool>, onDismiss: (() -> Void)? = nil,
                                   @ViewBuilder content: @escaping () -> Content) -> some View {
        sheet(isPresented: isPresented, onDismiss: onDismiss) { content().fullEditSheet() }
    }

    func largeSheet<Item: Identifiable, Content: View>(item: Binding<Item?>, onDismiss: (() -> Void)? = nil,
                                                       @ViewBuilder content: @escaping (Item) -> Content) -> some View {
        sheet(item: item, onDismiss: onDismiss) { content($0).fullEditSheet() }
    }

    /// Bearbeitungsfenster in der Bauakte: immer ganz geöffnet (nur volle Höhe, kein halbes Blatt), auf dem iPad als Seitenblatt.
    func fullEditSheet() -> some View {
        presentationDetents([.large])
            .modifier(PageSizedSheet())
            .environment(\.splitState, nil)
            .environment(\.isSidebarColumn, false)
            .environment(\.backToStart, nil)
            .environment(\.appBarHeight, 0)
    }
}
