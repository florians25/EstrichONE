import EstrichCore
import SwiftUI

/// Neue Baustelle, offline möglich: Startseite „Womit beginnen?“ (Standort, Anfrage, Kunde, ähnliche Baustelle), vier Schritte
/// (Baustelle, Aufbau, Vor Ort, Abschluss) und eine Ergebnisseite. Adresse, Kunde und Name des Bauvorhabens schlägt die App vor, den
/// Aufbau gibt der Nutzer selbst ein. Nach dem Anlegen bereitet sie Einsatz, Materialliste und Chat vor; gesendet wird nichts ohne
/// Bestätigung. Pflicht sind Name und Kunde, dazu Pflichtfelder des Formulars. Felder, die nicht direkt zu sehen sind, stehen unter
/// „Weitere Angaben“ des jeweiligen Schritts. iPad quer: Schritte links, Eingaben in zwei Spalten.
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

    /// Darstellung der Bearbeitungsfenster (Basisdaten, Erstbegehung).
    enum Mode: String, CaseIterable, Identifiable {
        case wizard
        case form
        var id: String { rawValue }
        var title: String { self == .wizard ? "Assistent" : "Formular" }
    }

    enum Step: Int, CaseIterable {
        case site, buildUp, onSite, finish

        var title: String {
            switch self {
            case .site: "Baustelle"
            case .buildUp: "Aufbau"
            case .onSite: "Vor Ort"
            case .finish: "Abschluss"
            }
        }

        var symbol: String {
            switch self {
            case .site: "mappin.and.ellipse"
            case .buildUp: "square.3.layers.3d"
            case .onSite: "truck.box"
            case .finish: "checklist"
            }
        }

        var question: String {
            switch self {
            case .site: "Kunde und Baustelle"
            case .buildUp: "Was wird eingebaut?"
            case .onSite: "Wie sieht es vor Ort aus?"
            case .finish: "Passt alles?"
            }
        }

        var hint: String {
            switch self {
            case .site: "Kunde wählen, die Adresse kommt automatisch."
            case .buildUp: "Bitte eintragen, was schon bekannt ist."
            case .onSite: "Sprechen oder antippen genügt."
            case .finish: "Nach dem Anlegen erledigt die App den Rest."
            }
        }
    }

    private enum Source: String, Identifiable {
        case customer, inquiry, site
        var id: String { rawValue }
    }

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @Environment(\.shotScene) private var shotScene
    /// `nil`: Startseite „Womit beginnen?“.
    @State private var step: Step?
    @State private var visited: Set<Step> = []
    @State private var width: CGFloat = 0
    @State private var picker: Source?
    @State private var input = NewBauakte(title: "")
    /// Zuletzt automatisch eingetragener Name; solange er unverändert ist, folgt er Kunde und Adresse.
    @State private var automaticTitle = ""
    @State private var addressOrigin: String?
    /// Adresse, zu der `addressOrigin` gehört; nach einer Änderung von Hand entfällt der Hinweis.
    @State private var takenAddress: String?
    @State private var customer: Contact?
    /// Der Kunde wurde über die Adresse gefunden.
    @State private var matchedCustomer: UUID?
    /// Nach „Ändern“ nicht wieder denselben Kunden vorschlagen.
    @State private var matchesCustomer = true
    @State private var newCustomer: NewCustomer?
    @State private var lexware = LexwareCheckState()
    @State private var customerSearch = CustomerSearch()
    @State private var locating = false
    @State private var locationHint: String?
    @State private var similar: [Bauakte] = []
    /// Adresse, für die schon nach vorhandenen Bauakten gesucht wurde.
    @State private var checkedAddress: String?
    @State private var errorMessage: String?
    @State private var saving = false
    @State private var location = LocationProvider()
    /// Formular-Schema des Büros (offline: zuletzt geladener Stand); ohne Schema die festen Felder.
    @State private var schema: FormSchema?
    @State private var lists = ValueLists([])
    /// Fotos zu Feldern mit Fotos (Mischplatz), nach Schlüssel in `project`; nach dem Anlegen gespeichert.
    @State private var fieldPhotos: [String: [Data]] = [:]
    @State private var cameraFor: String?
    @State private var confirmsCancel = false
    /// Bildschirmtastatur offen: Die Leiste unten macht solange Platz.
    @State private var isTyping = false

    @State private var permissions: Set<String> = []
    @State private var sites: [Bauakte] = []
    @State private var inquiries: [Inquiry] = []
    /// Gewählte Anfrage: Sie wird beim Anlegen zur Bauakte (Dateien und Verlauf bleiben erhalten).
    @State private var inquiry: InquiryDetail?
    @State private var freeCrew: DayPlan.Crew?
    @State private var suggestsPlan = true
    @State private var preparesMaterials = true
    @State private var opensChat = true
    @State private var notifiesCustomer = false

    @State private var creation: SiteCreation?
    @State private var materialFor: Bauakte?
    @State private var showsMail = false

    /// Breit genug für Schritte links und zwei Spalten (iPad quer).
    private var isWide: Bool { width >= 980 }

    var body: some View {
        window
            .largeSheet(item: $picker) { pickerPage($0) }
            .largeSheet(item: $materialFor) { bauakte in
                MaterialRequestScreen(bauakte: bauakte, focusEntry: false) { materialFor = nil }
            }
            .largeSheet(isPresented: $showsMail) {
                if let id = creation?.id {
                    CustomerMailView(bauakteId: id) { _ in
                        showsMail = false
                        creation?.mail = false
                    }
                }
            }
            .customerChooserTasks(customerSearch, model: model, newCustomer: newCustomer, lexware: $lexware)
            .modifier(WizardTasks(addressKey: addressKey, planKey: "\(day ?? "")|\(canPlan)", load: load, checkAddress: checkAddress, loadFreeCrew: loadFreeCrew))
            .onAppear {
                guard customer == nil, newCustomer == nil, let initialCustomer else { return }
                takeCustomer(initialCustomer)
            }
            .onChange(of: step) {
                // Kein Feld öffnet die Tastatur von selbst: erst sehen, was der Schritt fragt.
                Keyboard.dismiss()
                errorMessage = nil
                if let step { visited.insert(step) }
            }
            .onChange(of: suggestion, initial: true) { fillTitle() }
            .onChange(of: addressLine) { _, line in if line != takenAddress { addressOrigin = nil } }
            .onChange(of: customer?.id) { _, id in if id != nil { takeCustomerAddress() } }
            // Nicht versehentlich wegwischen: Schließen nur über „Abbrechen“ (mit Rückfrage) oder „Anlegen“.
            .interactiveDismissDisabled()
    }

    private var addressKey: String { "\(input.title)|\(input.street ?? "")|\(input.city ?? "")|\(input.latitude ?? 0)" }

    private var window: some View {
        NavigationStack {
            page
                .background(Theme.canvas.ignoresSafeArea())
                .onGeometryChange(for: CGFloat.self, of: { $0.size.width }, action: { width = $0 })
                .errorBanner($errorMessage, identifier: "newBauakteError")
                .pageTitle(creation == nil ? "Neue Baustelle" : "Bauakte")
                .navigationBarTitleDisplayMode(.inline)
                .toolbar { toolbar }
                .alert(LexwareCustomerCheck.uncheckedTitle, isPresented: $lexware.askUnchecked) {
                    Button("Ohne Prüfung anlegen") { Task { await create(uncheckedConfirmed: true) } }
                    Button("Abbrechen", role: .cancel) {}
                } message: {
                    Text(LexwareCustomerCheck.uncheckedQuestion)
                }
                .confirmationDialog("Anlage abbrechen?", isPresented: $confirmsCancel, titleVisibility: .visible) {
                    Button("Eingaben verwerfen", role: .destructive) { dismiss() }
                    Button("Weiter bearbeiten", role: .cancel) {}
                } message: {
                    Text("Die bisherigen Angaben gehen verloren.")
                }
                .safeAreaInset(edge: .bottom, spacing: 0) {
                    if creation == nil, let step, !isTyping, !isWide { bottomBar(step) }
                }
                .modifier(FieldPhotoCamera(target: $cameraFor) { key, photo in
                    if (fieldPhotos[key] ?? []).count < FieldPhotos.max { fieldPhotos[key, default: []].append(photo) }
                })
                .sensoryFeedback(.selection, trigger: step)
        }
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        if let creation {
            ToolbarItem(placement: .topBarLeading) {
                Button { onCreated(creation.id, .open) } label: { Image(systemName: "chevron.left") }
                    .accessibilityLabel("Bauakte öffnen")
                    .accessibilityIdentifier("siteCreationBack")
            }
            ToolbarItem(placement: .topBarTrailing) {
                Menu {
                    Button("Fotos aufnehmen", systemImage: "camera") { onCreated(creation.id, .photograph) }
                        .accessibilityIdentifier("afterCreatePhotograph")
                    // Nur mit eingeschaltetem Modul „Erstbegehung“ (ab Werk aus).
                    if inspectionsOn {
                        Button("Erstbegehung durchführen", systemImage: "checklist") { onCreated(creation.id, .inspect) }
                            .accessibilityIdentifier("createAndInspectButton")
                    }
                } label: {
                    Image(systemName: "ellipsis").rotationEffect(.degrees(90))
                }
                .accessibilityLabel("Weitere Funktionen")
                .accessibilityIdentifier("siteCreationMenu")
            }
        } else {
            ToolbarItem(placement: .cancellationAction) {
                Button("Abbrechen") {
                    if hasInput { confirmsCancel = true } else { dismiss() }
                }
                .disabled(saving)
                .accessibilityIdentifier("newBauakteCancel")
            }
            if isWide, step != nil {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Anlegen") { Task { await create() } }
                        .disabled(saving)
                        .accessibilityIdentifier("createButton")
                }
            }
        }
    }

    // MARK: Seiten

    @ViewBuilder
    private var page: some View {
        if let creation {
            SiteCreationView(creation: creation, confirmPlan: { Task { await confirmPlan() } },
                             showMaterials: { Task { materialFor = try? await model.active?.service?.bauakte(creation.id) } },
                             showMail: { showsMail = true }, open: { onCreated(creation.id, .open) })
                .frame(maxWidth: 760)
                .frame(maxWidth: .infinity)
        } else if let step {
            if isWide {
                HStack(spacing: 0) {
                    WizardSteps(items: Step.allCases.map { .init(id: $0.rawValue, title: $0.title, symbol: $0.symbol, isDone: isDone($0)) },
                                current: step.rawValue) { self.step = Step(rawValue: $0) }
                        .frame(width: 290)
                    wideStep(step).id(step)
                }
            } else {
                narrowStep(step).id(step)
            }
        } else {
            start
        }
    }

    private func isDone(_ step: Step) -> Bool { visited.contains(step) && step != .finish && problem(in: step) == nil }

    private func narrowStep(_ step: Step) -> some View {
        ScrollViewReader { proxy in
            Form {
                VStack(alignment: .leading, spacing: Space.l) {
                    StepProgress(steps: Step.allCases.map(\.title), current: step.rawValue)
                    WizardQuestion(title: step.question, hint: step.hint)
                }
                .freeRow()
                stepContent(step)
            }
            .modifier(SearchReveal(proxy: proxy, search: customerSearch, lexwareHits: lexware.hits.count, isTyping: isTyping))
        }
        .formKeyboard(isTyping: $isTyping)
        .scrollContentBackground(.hidden)
        .frame(maxWidth: 760)
        .frame(maxWidth: .infinity)
    }

    private func wideStep(_ step: Step) -> some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: Space.xl) {
                    WizardQuestion(title: step.question, hint: step.hint)
                    HStack(alignment: .top, spacing: Space.xl + 2) {
                        WizardColumn { leading(step) }
                        WizardColumn { trailing(step) }
                    }
                }
                .padding(.horizontal, Space.xl + 4)
                .padding(.vertical, Space.xl)
            }
            .modifier(SearchReveal(proxy: proxy, search: customerSearch, lexwareHits: lexware.hits.count, isTyping: isTyping))
        }
        .formKeyboard(isTyping: $isTyping)
    }

    @ViewBuilder
    private func stepContent(_ step: Step) -> some View {
        switch step {
        case .buildUp:
            // Auf dem Telefon in der Reihenfolge, in der man es abfragt: Fläche, Estrich, Dicke, Geschosse.
            WizardStack {
                number("totalArea")
                pair { menu("screedType") } _: { menu("strengthClass") }
                pair { number("nominalThicknessMm") } _: { insulation }
                heating
                menu("baseLeveling")
                floors
                volumeNote
            }
            buildUpMore
        default:
            leading(step)
            trailing(step)
        }
    }

    @ViewBuilder
    private func leading(_ step: Step) -> some View {
        switch step {
        case .site:
            // Erst der Kunde: Seine Anschrift steht danach schon bei der Adresse.
            if customer != nil { WizardStack { customerCard } } else { customerSection }
            WizardStack {
                address
                map
            }
        case .buildUp:
            WizardStack {
                number("totalArea")
                floors
                heating
                volumeNote
            }
            buildUpMore
        case .onSite:
            WizardStack {
                access
                mixingSite
            }
        case .finish:
            summary
        }
    }

    @ViewBuilder
    private func trailing(_ step: Step) -> some View {
        switch step {
        case .site:
            WizardStack {
                titleField
                addressNote
            }
            similarSection
        case .buildUp:
            WizardStack {
                menu("screedType")
                menu("strengthClass")
                number("nominalThicknessMm")
                insulation
                menu("baseLeveling")
            }
        case .onSite:
            WizardStack {
                delivery
                supplies
                desiredDate
            }
            more(.onSite, shown: Self.onSiteKeys)
        case .finish:
            automations
            finishMore
        }
    }

    // MARK: Start

    private var start: some View {
        List {
            WizardQuestion(title: "Womit beginnen?", hint: "Die App füllt danach so viel wie möglich selbst aus.")
                .freeRow()
            Section {
                Button {
                    step = .site
                    Task { await useCurrentLocation() }
                } label: {
                    WizardRow(symbol: "location", tone: .green, title: "Ich bin vor Ort", detail: "Adresse aus dem Standort übernehmen") { Chevron() }
                }
                .accessibilityIdentifier("startLocation")
                if offersInquiries {
                    Button { picker = .inquiry } label: {
                        WizardRow(symbol: "envelope", tone: .amber, title: "Aus einer Anfrage", detail: "Kunde, Adresse und Angaben sind schon da") {
                            if inquiries.isEmpty { Chevron() } else { Chip(text: "\(inquiries.count) offen", tone: .warning) }
                        }
                    }
                    .accessibilityIdentifier("startInquiry")
                }
                Button { picker = .customer } label: {
                    WizardRow(symbol: "person.crop.square", tone: .blue, title: "Bestehender Kunde", detail: customerHint) { Chevron() }
                }
                .accessibilityIdentifier("startCustomer")
                Button { picker = .site } label: {
                    WizardRow(symbol: "square.on.square", tone: .turquoise, title: "Ähnliche Baustelle", detail: "Aufbau und Angaben übernehmen") { Chevron() }
                }
                .accessibilityIdentifier("startSimilar")
            }
            .buttonStyle(.plain)
            Section {
                Button { step = .site } label: {
                    Label("Adresse selbst eingeben", systemImage: "pencil").frame(maxWidth: .infinity)
                }
                .estrichButton(.secondary, size: .regular, fullWidth: true)
                .accessibilityIdentifier("startManual")
                .freeRow()
            }
            if offersInquiries, !inquiries.isEmpty {
                Section("Offene Anfragen") {
                    ForEach(inquiries.prefix(3)) { item in
                        Button { Task { await take(item) } } label: { WizardInquiryRow(item: item) }
                            .buttonStyle(.plain)
                            .accessibilityIdentifier("newFromInquiry")
                    }
                }
            }
        }
        .disabled(saving)
        .frame(maxWidth: 760)
        .frame(maxWidth: .infinity)
    }

    private var customerHint: String { modules.lexwareOn ? "Aus der Kundenliste oder Lexware" : "Aus der Kundenliste" }

    @ViewBuilder
    private func pickerPage(_ picker: Source) -> some View {
        switch picker {
        case .customer:
            CustomerPickerView { contact in
                self.picker = nil
                takeCustomer(contact)
            } onNew: { name in
                self.picker = nil
                customer = nil
                newCustomer = NewCustomer(name: name)
                step = .site
            }
        case .inquiry:
            WizardInquiryPicker(items: inquiries) { item in
                self.picker = nil
                Task { await take(item) }
            }
        case .site:
            WizardSitePicker(sites: sites, lists: lists) { site in
                self.picker = nil
                input.projectData = SiteSetup.copied(from: site.projectData)
                step = .site
            }
        }
    }

    // MARK: Schritt 1, Baustelle

    @ViewBuilder
    private var map: some View {
        if let latitude = input.latitude, let longitude = input.longitude {
            WizardMap(latitude: latitude, longitude: longitude)
        }
    }

    private var address: some View {
        WizardField(title: "Adresse", origin: addressOrigin) {
            WizardTextField(prompt: "Straße und Hausnummer", label: "Straße und Hausnummer", text: binding(\.street), contentType: .fullStreetAddress,
                            symbol: "location.viewfinder", symbolLabel: "Aktuellen Standort übernehmen", symbolIdentifier: "newUseLocation",
                            isBusy: locating, identifier: "newStreetField") {
                Keyboard.dismiss()
                Task { await useCurrentLocation() }
            }
            HStack(spacing: Space.s + 1) {
                WizardTextField(prompt: "PLZ", label: "PLZ", text: binding(\.postalCode), contentType: .postalCode, keyboard: .numberPad,
                                identifier: "newPostalCodeField")
                    .frame(width: 104)
                WizardTextField(prompt: "Ort", label: "Ort", text: binding(\.city), contentType: .addressCity, identifier: "newCityField")
            }
            if let customerAddress, offersCustomerAddress, !locating {
                Button { setAddress(ofCustomer: customerAddress) } label: {
                    Label("Adresse des Kunden übernehmen", systemImage: "arrow.down.doc").frame(maxWidth: .infinity)
                }
                .estrichButton(.secondary, size: .regular, fullWidth: true)
                .accessibilityIdentifier("newUseCustomerAddress")
            }
            if let locationHint {
                Text(locationHint)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.horizontal, 2)
            }
        }
    }

    @ViewBuilder
    private var customerCard: some View {
        if let customer {
            WizardField(title: "Kunde", origin: matchedCustomer == customer.id ? "passt zur Adresse" : nil) {
                HStack(spacing: Space.m) {
                    Avatar(name: customer.name, isCompany: customer.isCompany, size: 40)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(customer.name)
                            .font(Typo.bodyStrong)
                            .foregroundStyle(Theme.textPrimary)
                            .accessibilityIdentifier("customerName")
                        if let detail = customer.phone ?? customer.addressLine ?? customer.customerNumber {
                            Text(detail).font(Typo.subhead).foregroundStyle(Theme.textSecondary).lineLimit(1)
                        }
                    }
                    Spacer(minLength: Space.s)
                    Button {
                        withAnimation {
                            self.customer = nil
                            matchedCustomer = nil
                            matchesCustomer = false
                        }
                    } label: {
                        Chip(text: "Ändern", tone: .accent).frame(minHeight: Size.minTap).contentShape(Rectangle())
                    }
                    .buttonStyle(.borderless)
                    .accessibilityLabel("Kunde ändern")
                    .accessibilityIdentifier("removeCustomerButton")
                }
                .padding(.horizontal, Space.l)
                .padding(.vertical, Space.s)
                .card()
            }
        }
    }

    @ViewBuilder
    private var customerSection: some View {
        // Vorhandener oder neuer Kunde als zwei große Kacheln; die Suche bzw. die Felder folgen darunter.
        Section {
            HStack(spacing: Space.s) {
                PadChoice(title: "Kunde suchen", isSelected: newCustomer == nil) {
                    withAnimation { newCustomer = nil }
                }
                .accessibilityIdentifier("customerModeSearch")
                PadChoice(title: "Neuer Kunde", isSelected: newCustomer != nil) {
                    if newCustomer == nil {
                        withAnimation { newCustomer = NewCustomer(name: customerSearch.search.trimmingCharacters(in: .whitespaces)) }
                    }
                }
                .accessibilityIdentifier("customerModeNew")
            }
            .freeRow()
        }
        CustomerChooser(customer: $customer, newCustomer: $newCustomer, lexware: $lexware,
                        siteAddress: (street: input.street, postalCode: input.postalCode, city: input.city), state: customerSearch)
    }

    private var titleField: some View {
        WizardField(title: "Bauvorhaben", origin: !input.title.isEmpty && input.title == automaticTitle ? "aus Name und Ort" : nil) {
            WizardTextField(prompt: "z. B. Müller, Landshut", label: "Bauvorhaben", text: $input.title, symbol: "pencil",
                            symbolLabel: "Bauvorhaben ändern", symbolIdentifier: "newTitleEdit", identifier: "newTitleField")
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
    }

    @ViewBuilder
    private var addressNote: some View {
        if similar.isEmpty, let checkedAddress, checkedAddress == addressLine {
            WizardNote(kind: .good, text: "An dieser Adresse gibt es noch keine Bauakte.")
        }
    }

    @ViewBuilder
    private var similarSection: some View {
        if !similar.isEmpty {
            Section("Vielleicht schon angelegt") {
                ForEach(similar) { bauakte in
                    Button { onCreated(bauakte.id, .open) } label: {
                        WizardRow(symbol: "folder", tone: .amber, title: [bauakte.number, bauakte.title].compactMap { $0 }.joined(separator: ", "),
                                  detail: bauakte.addressLine ?? "Öffnen statt neu anlegen") {
                            Chip(text: "Öffnen", tone: .warning)
                        }
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("similarBauakte")
                }
            }
        }
    }

    // MARK: Schritt 2, Aufbau

    private static let buildUpKeys: Set<String> = ["totalArea", "screedType", "strengthClass", "nominalThicknessMm", "insulation", "floors",
                                                   "underfloorHeating", "heatingType", "baseLeveling"]
    private static let onSiteKeys: Set<String> = ["mixingSite", "semiTrailerAccess", "waterOnSite", "waterOnSiteLocation", "powerOnSite",
                                                  "powerOnSiteLocation", "desiredDate"]

    private var values: [String: JSONValue] { input.projectData ?? [:] }

    /// Feld des Formulars, wenn es der Betrieb verwendet und es gerade sichtbar ist.
    private func field(_ key: String) -> FormSchema.Field? {
        guard let schema, let field = schema.fields.first(where: { $0.key == key }), schema.isShown(field, in: values) else { return nil }
        return field
    }

    private func value(_ field: FormSchema.Field) -> JSONValue { FormSchema.value(field, in: values) }

    private func set(_ value: JSONValue, _ field: FormSchema.Field) {
        input.projectData = FormSchema.setting(value, for: field, in: values)
    }

    private func set(text: String?, _ field: FormSchema.Field) {
        if let text, !text.isEmpty { set(.string(text), field) } else { set(.null, field) }
    }

    private func set(flag: Bool, _ field: FormSchema.Field) { set(value(field).bool == flag ? .null : .bool(flag), field) }

    /// Wert eines Textfelds des Formulars.
    private func textBinding(_ field: FormSchema.Field) -> Binding<String> {
        Binding { value(field).string ?? "" } set: { set(text: $0, field) }
    }

    private func label(_ field: FormSchema.Field) -> String { field.required ? "\(field.label) *" : field.label }

    @ViewBuilder
    private func number(_ key: String) -> some View {
        if let field = field(key) {
            WizardField(title: label(field)) {
                WizardNumberField(field: field, value: Binding { value(field).number } set: { number in
                    if let number { set(.number(number), field) } else { set(.null, field) }
                })
            }
        }
    }

    @ViewBuilder
    private func menu(_ key: String) -> some View {
        if let field = field(key) {
            let current = value(field).string
            WizardField(title: label(field)) {
                FieldMenu(field: field, options: lists.options(field.list ?? "", keeping: current), selection: current) {
                    set(text: $0, field)
                }
            }
        }
    }

    @ViewBuilder
    private var insulation: some View {
        if let field = field("insulation") {
            let options = lists.options("insulation").map(\.label)
            let current = value(field).string
            WizardField(title: label(field)) {
                if options.isEmpty {
                    PadTextInput(prompt: field.help ?? "Keine Angabe", label: field.label, text: textBinding(field), lines: 1...2, dictation: false, identifier: "schemaField-insulation")
                } else {
                    WizardTextMenu(label: field.label, options: options, value: current, identifier: "basicsList-insulation") {
                        set(text: $0, field)
                    }
                }
            }
        }
    }

    @ViewBuilder
    private var heating: some View {
        if let field = field("underfloorHeating") {
            WizardField(title: label(field)) { yesNo(field) }
            menu("heatingType")
        }
    }

    private func yesNo(_ field: FormSchema.Field) -> some View {
        let flag = value(field).bool
        return HStack(spacing: Space.s) {
            PadChoice(title: "Ja", isSelected: flag == true) { set(flag: true, field) }
                .accessibilityIdentifier("basicsYes-\(field.key)")
            PadChoice(title: "Nein", isSelected: flag == false) { set(flag: false, field) }
                .accessibilityIdentifier("basicsNo-\(field.key)")
        }
    }

    @ViewBuilder
    private var floors: some View {
        if let field = field("floors") {
            let text = value(field).string
            let common = ["KG", "EG", "OG", "DG"]
            let chosen = FloorChoice.parse(text)
            // Weitere Geschosse erscheinen als Kachel, sobald sie gewählt sind.
            let others = chosen.filter { floor in !common.contains { FloorChoice.same($0, floor) } }
            WizardField(title: label(field)) {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: Space.s), count: 4), spacing: Space.s) {
                    ForEach(common + others, id: \.self) { floor in
                        PadChoice(title: floor, isSelected: chosen.contains { FloorChoice.same($0, floor) }) {
                            set(text: FloorChoice.toggle(floor, in: text), field)
                        }
                        .accessibilityIdentifier("floorsChip-\(floor)")
                    }
                }
                Menu {
                    ForEach(FloorChoice.standard.filter { floor in !(common + others).contains { FloorChoice.same($0, floor) } }, id: \.self) { floor in
                        Button(floor) { set(text: FloorChoice.toggle(floor, in: text), field) }
                    }
                } label: {
                    Label("Weiteres Geschoss", systemImage: "plus")
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.accent)
                        .frame(minHeight: 36)
                        .contentShape(Rectangle())
                }
                .accessibilityIdentifier("floorsMore")
            }
        }
    }

    @ViewBuilder
    private var volumeNote: some View {
        if let text = SiteSetup.volumeText(values) {
            WizardNote(kind: .info, title: text, text: "Berechnet aus Fläche und Nenndicke")
        }
    }

    @ViewBuilder
    private var buildUpMore: some View {
        if schema != nil { more(.buildUp, shown: Self.buildUpKeys) } else { ProjectFields(project: $input.project) }
    }

    /// Übrige Felder des Formulars, zugeklappt; fehlt dort eine Pflichtangabe, sind sie von selbst offen.
    @ViewBuilder
    private func more(_ step: Step, shown: Set<String>) -> some View {
        if let schema {
            let guide = BasicsGuide(schema: schema)
            let all: [FormSchema.Group] = Self.parts(of: step).flatMap { guide.groups($0) }
            let groups: [FormSchema.Group] = all
                .map { FormSchema.Group(key: $0.key, label: $0.label, fields: $0.fields.filter { !shown.contains($0.key) && schema.isShown($0, in: values) }) }
                .filter { !$0.fields.isEmpty }
            let fields = groups.flatMap(\.fields)
            if !fields.isEmpty || step == .buildUp {
                MoreFields(fields.isEmpty ? "Art der Bauakte" : fields.prefix(4).map(\.label).joined(separator: ", "),
                           isFilled: fields.contains { $0.required || !FormSchema.isEmpty(value($0)) }) {
                    if step == .buildUp {
                        WizardStack { WizardField(title: "Art der Bauakte") { kindTiles } }
                    }
                    ForEach(groups) { group in
                        Section(group.label) {
                            ForEach(group.fields) { schemaInput($0, schema: schema, guide: guide) }
                        }
                    }
                }
            }
        }
    }

    private static func parts(of step: Step) -> [BasicsStep] {
        switch step {
        case .site: []
        case .buildUp: [.object]
        case .onSite: [.conditions, .schedule]
        case .finish: [.texts]
        }
    }

    private func schemaInput(_ field: FormSchema.Field, schema: FormSchema, guide: BasicsGuide) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            BasicsFieldInput(field: field, schema: schema, lists: lists, values: Binding { values } set: { input.projectData = $0 },
                             important: guide.importantKeys.contains(field.key), dictation: guide.offersDictation(field))
            if let key = field.photoKey { photoStrip(key) }
        }
        .freeRow()
    }

    private var kindTiles: some View {
        LazyVGrid(columns: [GridItem(.flexible(), spacing: Space.s), GridItem(.flexible(), spacing: Space.s)], spacing: Space.s) {
            ForEach(BauakteTemplate.allCases, id: \.self) { template in
                PadChoice(title: template.title, isSelected: input.template == template) { input.template = template }
                    .accessibilityIdentifier("newKind-\(template.rawValue)")
            }
        }
    }

    // MARK: Schritt 3, Vor Ort

    private var access: some View {
        WizardField(title: "Zugang und Hinweise") {
            PadTextInput(prompt: "Zufahrt, Schlüssel, Pumpenstandort", label: "Zugang und Hinweise", text: Binding { input.siteNotes ?? "" } set: {
                input.siteNotes = $0.isEmpty ? nil : String($0.prefix(Bauakte.maxSiteNotesLength))
            }, lines: 1...8, dictation: true, identifier: "siteNotesField")
        }
    }

    /// Mischplatz: Fotos und Beschreibung, getippt oder gesprochen.
    @ViewBuilder
    private var mixingSite: some View {
        if let field = field("mixingSite") {
            WizardField(title: label(field)) {
                if let key = field.photoKey { photoStrip(key) }
                PadTextInput(prompt: "Wo kann gemischt werden?", label: field.label, text: textBinding(field), lines: 1...6, dictation: true, identifier: "schemaField-mixingSite")
            }
        }
    }

    private func photoStrip(_ key: String) -> some View {
        WizardPhotoStrip(photos: Binding { fieldPhotos[key] ?? [] } set: { fieldPhotos[key] = $0 }) {
            Keyboard.dismiss()
            cameraFor = key
        }
    }

    @ViewBuilder
    private var delivery: some View {
        if let field = field("semiTrailerAccess") {
            let current = SiteDelivery(values)
            WizardField(title: field.required ? "Anlieferung *" : "Anlieferung") {
                HStack(spacing: Space.s) {
                    ForEach(SiteDelivery.allCases) { kind in
                        PadChoice(title: kind.rawValue, isSelected: current == kind) { input.projectData = kind.set(in: values) }
                            .accessibilityIdentifier("delivery-\(kind.rawValue)")
                    }
                }
            }
        }
    }

    @ViewBuilder
    private var supplies: some View {
        let water = field("waterOnSite"), power = field("powerOnSite")
        if water != nil || power != nil {
            HStack(alignment: .top, spacing: Space.s) {
                if let water { WizardField(title: "Wasser") { yesNo(water) } }
                if let power { WizardField(title: "Strom") { yesNo(power) } }
            }
        }
        text("waterOnSiteLocation")
        text("powerOnSiteLocation")
    }

    @ViewBuilder
    private func text(_ key: String) -> some View {
        if let field = field(key) {
            WizardField(title: label(field)) {
                PadTextInput(prompt: field.help ?? "Keine Angabe", label: field.label, text: textBinding(field), lines: 1...4, dictation: true, identifier: "schemaField-\(key)")
            }
        }
    }

    @ViewBuilder
    private var desiredDate: some View {
        if let field = field("desiredDate") {
            WizardField(title: label(field)) {
                WizardDateField(label: field.label, day: Binding { value(field).string } set: { set(text: $0, field) })
                if let freeCrew, day != nil {
                    Text("\(freeCrew.name) ist an diesem Tag noch frei.")
                        .font(Typo.metaStrong)
                        .foregroundStyle(Theme.success)
                        .padding(.horizontal, 2)
                        .accessibilityIdentifier("freeCrewHint")
                }
            }
        }
    }

    // MARK: Schritt 4, Abschluss

    private var summary: some View {
        Section {
            summaryRow("Kunde", customer?.name ?? newCustomer.map { "\($0.name) (neu)" } ?? "nicht gewählt")
            summaryRow("Baustelle", addressLine ?? "noch ohne Adresse")
            summaryRow("Bauvorhaben", input.title.isEmpty ? "nicht angegeben" : input.title)
            if let text = SiteSetup.buildUpText(values, lists: lists) { summaryRow("Aufbau", text) }
            if let text = SiteSetup.areaText(values) { summaryRow("Fläche", text) }
            if let date = day.flatMap({ CalendarDay.date($0) }) {
                summaryRow("Termin", date.formatted(.dateTime.weekday(.abbreviated).day(.twoDigits).month(.twoDigits).year().locale(Locale(identifier: "de_DE"))))
            }
        }
    }

    private func summaryRow(_ title: String, _ value: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Text(title).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            Spacer(minLength: Space.s)
            Text(value).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary).multilineTextAlignment(.trailing)
        }
        .accessibilityElement(children: .combine)
    }

    @ViewBuilder
    private var automations: some View {
        let hasMaterials = !SiteSetup.materials(values, lists: lists).isEmpty
        if canPlan || canRequestMaterial || chatOn || canMail {
            Section("Das erledigt die App") {
                if canPlan {
                    automation("calendar", .turquoise, "Einsatz vorschlagen", planHint, isOn: $suggestsPlan, isPossible: freeCrew != nil)
                }
                if canRequestMaterial {
                    automation("shippingbox", .amber, "Materialliste vorbereiten",
                               hasMaterials ? "Aus Fläche und Aufbau berechnet" : "Dafür Fläche und Aufbau angeben", isOn: $preparesMaterials, isPossible: hasMaterials)
                }
                if chatOn {
                    automation("message", .blue, "Chat eröffnen", "Mit Kolonne und Bauleitung", isOn: $opensChat, isPossible: true)
                }
                if canMail {
                    automation("envelope", .blue, "Kunden benachrichtigen", mailHint, isOn: $notifiesCustomer, isPossible: hasMailAddress)
                }
            }
        }
    }

    private func automation(_ symbol: String, _ tone: Tone, _ title: String, _ detail: String, isOn: Binding<Bool>, isPossible: Bool) -> some View {
        WizardRow(symbol: symbol, tone: tone, title: title, detail: detail) {
            Toggle(title, isOn: isPossible ? isOn : .constant(false))
                .labelsHidden()
                .tint(Theme.success)
                .disabled(!isPossible)
                .accessibilityIdentifier("automation-\(symbol)")
        }
    }

    private var planHint: String {
        guard let day, let date = CalendarDay.date(day) else { return "Dafür einen Wunschtermin angeben" }
        let text = date.formatted(.dateTime.day().month(.wide).locale(Locale(identifier: "de_DE")))
        return freeCrew.map { "\($0.name), \(text)" } ?? "Am \(text) ist keine Kolonne frei"
    }

    private var hasMailAddress: Bool { !(customer?.email ?? newCustomer?.email ?? "").trimmingCharacters(in: .whitespaces).isEmpty }
    private var mailHint: String {
        if !hasMailAddress { return "Für den Kunden ist keine E-Mail hinterlegt" }
        return inquiry == nil ? "E-Mail, Versand nach Ihrer Prüfung" : "E-Mail zur übernommenen Anfrage"
    }

    private var finishMore: some View {
        let guide = schema.map { BasicsGuide(schema: $0) }
        let fields = guide?.groups(.texts).flatMap(\.fields) ?? []
        return MoreFields("Bemerkungen und Freitexte", isFilled: input.description != nil || fields.contains { $0.required || !FormSchema.isEmpty(value($0)) }) {
            Section {
                FreeTextEditor(title: "Bemerkungen", prompt: "Bauvorhaben, Besonderheiten, Absprachen", text: binding(\.description),
                               identifier: "newDescriptionField")
            }
            if let schema, let guide {
                ForEach(fields.filter { schema.isShown($0, in: values) }) { schemaInput($0, schema: schema, guide: guide) }
            }
        }
    }

    // MARK: Leiste unten

    private func bottomBar(_ step: Step) -> some View {
        HStack(spacing: Space.s + 1) {
            if step != .site {
                Button { self.step = Step(rawValue: step.rawValue - 1) } label: { Text("Zurück") }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .frame(width: 116)
                    .accessibilityIdentifier("wizardBackButton")
            }
            if step == .finish {
                Button { Task { await create() } } label: { ActionLabel("Baustelle anlegen", isBusy: saving) }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("createButton")
            } else {
                Button { goNext(step) } label: { Text("Weiter") }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("wizardNextButton")
            }
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .disabled(saving)
        .frame(maxWidth: 760 - 2 * Space.l)
        .frame(maxWidth: .infinity)
        .padding(.horizontal, Space.l)
        .padding(.top, Space.m)
        .padding(.bottom, Space.s)
        .background(Theme.surface.ignoresSafeArea(edges: .bottom))
        .overlay(alignment: .top) { Theme.separator.frame(height: 1) }
    }

    // MARK: Ablauf

    private func goNext(_ step: Step) {
        if let problem = problem(in: step) {
            errorMessage = problem
            return
        }
        self.step = Step(rawValue: step.rawValue + 1)
    }

    /// Fehlende Pflichtangaben eines Schritts.
    private func problem(in step: Step) -> String? {
        if step == .site {
            if customer == nil {
                guard let newCustomer else { return "Bitte einen Kunden wählen oder neu anlegen." }
                do throws(BauakteError) {
                    try newCustomer.validate()
                } catch {
                    return error.message
                }
            }
            return input.title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? BauakteError.titleRequired.message : nil
        }
        guard let schema else { return nil }
        let parts = schema.creationParts
        let checked: [FormSchema.Field] = switch step {
        case .site: []
        case .buildUp: parts.object.flatMap(\.fields)
        case .onSite: parts.conditions + parts.schedule
        case .finish: parts.texts
        }
        let missing = checked.filter { $0.required && schema.isShown($0, in: values) && FormSchema.isEmpty(value($0)) }
        return missing.isEmpty ? nil : "Bitte noch angeben: \(missing.map(\.label).joined(separator: ", "))."
    }

    /// Schon etwas erfasst? Dann fragt „Abbrechen“ nach.
    private var hasInput: Bool {
        input.title != automaticTitle || newCustomer != nil || (customer != nil && customer?.id != initialCustomer?.id) || input.street != nil
            || input.city != nil || !values.isEmpty || !input.project.isEmpty || input.siteNotes != nil
            || input.description != nil || !fieldPhotos.values.allSatisfy(\.isEmpty)
    }

    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }
    /// Modul „Erstbegehung“ eingeschaltet (ältere Server ohne Modulliste: an).
    private var inspectionsOn: Bool { modules.isOn(AppModules.inspections) }
    private var offersInquiries: Bool { Inquiry.isVisible(modules: modules, permissions: permissions) && permissions.contains(Inquiry.convertPermission) }
    private var canPlan: Bool { modules.isOn(AppModules.planning) && permissions.contains("planning.manage") }
    private var canRequestMaterial: Bool { MaterialAccess(modules: modules, permissions: permissions).canRequest }
    private var canMail: Bool { permissions.contains(CustomerMailDraft.permission) }
    private var chatOn: Bool { model.active?.sync?.chat.map { $0.isAvailable && !$0.readOnly } ?? false }
    private var day: String? { values["desiredDate"]?.string }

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

    /// Name aus Kunde und Baustelle: „Huber, Landshut“.
    private var suggestion: String {
        SiteTitle.suggest(customer: customer?.name ?? newCustomer?.name, isCompany: customer?.isCompany ?? newCustomer?.isCompany ?? false,
                          street: input.street, city: input.city)
    }

    /// Trägt den Namen ein, solange ihn niemand von Hand geändert oder geleert hat.
    private func fillTitle() {
        guard input.title == automaticTitle else { return }
        automaticTitle = suggestion
        input.title = suggestion
    }

    private func binding(_ keyPath: WritableKeyPath<NewBauakte, String?>) -> Binding<String> {
        Binding(get: { input[keyPath: keyPath] ?? "" }, set: { input[keyPath: keyPath] = $0.isEmpty ? nil : $0 })
    }

    private func takeAddress(_ address: (street: String?, postalCode: String?, city: String?), origin: String) {
        input.street = address.street ?? input.street
        input.postalCode = address.postalCode ?? input.postalCode
        input.city = address.city ?? input.city
        takenAddress = addressLine
        addressOrigin = origin
    }

    private static let fromCustomer = "vom Kunden"

    /// Kunde aus der Kartei gewählt: Seine Anschrift gilt als Baustelle. Eine schon eingetragene Adresse (von Hand, Standort, Anfrage)
    /// bleibt stehen; die des vorher gewählten Kunden wird ersetzt.
    private func takeCustomerAddress() {
        guard let customerAddress, !locating, addressLine == nil || addressOrigin == Self.fromCustomer else { return }
        setAddress(ofCustomer: customerAddress)
    }

    /// Ersetzt alle Teile der Adresse, damit nichts vom vorigen Kunden stehen bleibt.
    private func setAddress(ofCustomer address: (street: String?, postalCode: String?, city: String?)) {
        input.street = address.street
        input.postalCode = address.postalCode
        input.city = address.city
        takenAddress = addressLine
        addressOrigin = Self.fromCustomer
    }

    /// Steht schon eine andere Adresse da, lässt sich die des Kunden mit einem Tipp übernehmen.
    private var offersCustomerAddress: Bool {
        guard let customerAddress else { return false }
        return input.street != customerAddress.street || input.postalCode != customerAddress.postalCode || input.city != customerAddress.city
    }

    /// Kunde gewählt; seine Anschrift übernimmt `takeCustomerAddress`.
    private func takeCustomer(_ contact: Contact) {
        newCustomer = nil
        customer = contact
        step = .site
    }

    /// Anfrage übernehmen: Kunde, Adresse und die Angaben, die der Kunde selbst gemacht hat.
    private func take(_ item: Inquiry) async {
        guard let active = model.active else { return }
        saving = true
        defer { saving = false }
        let detail: InquiryDetail
        do throws(APIError) {
            detail = try await active.client.inquiry(item.id)
        } catch {
            errorMessage = error == .offline ? "Keine Verbindung. Anfragen lassen sich nur online übernehmen." : (error.serverMessage ?? error.message)
            return
        }
        let proposal = InquiryConversion(detail)
        inquiry = detail
        notifiesCustomer = proposal.notifyCustomer
        func filled(_ text: String) -> String? { text.isEmpty ? nil : text }
        takeAddress((street: filled(proposal.siteStreet), postalCode: filled(proposal.sitePostalCode), city: filled(proposal.siteCity)), origin: "aus der Anfrage")
        if addressLine == nil { addressOrigin = nil }
        let contacts = (try? await active.service?.contacts()) ?? []
        if let known = proposal.customerId.flatMap({ id in contacts.first { $0.id == id } }) ?? contacts.first(where: { !$0.isArchived && item.matches($0) }) {
            newCustomer = nil
            customer = known
        } else {
            customer = nil
            newCustomer = NewCustomer(name: item.title, isCompany: item.company?.isEmpty == false, phone: filled(proposal.phone), email: filled(proposal.email),
                                      street: input.street, postalCode: input.postalCode, city: input.city)
        }
        if let schema {
            input.projectData = values.merging(SiteSetup.project(from: item, schema: schema, lists: lists)) { _, new in new }
        }
        step = .site
    }

    private func load() async {
        guard let active = model.active, let service = active.service else { return }
        schema = await service.formSchema(using: active.client)
        lists = await service.valueLists()
        sites = (try? await service.bauakten(search: "")) ?? []
        if let store = active.sync?.store { permissions = await MyPermissions(store: store).load(using: active.client) }
        if offersInquiries {
            inquiries = Inquiry.sorted(((try? await active.client.inquiries(openOnly: true)) ?? []).filter { $0.isOpen && $0.convertedBauakteId == nil }, search: "")
        }
        await applyShotScene()
    }

    private func useCurrentLocation() async {
        locating = true
        locationHint = nil
        defer { locating = false }
        do throws(LocationProvider.Failure) {
            let current = try await location.currentLocation()
            input.latitude = current.coordinate.latitude
            input.longitude = current.coordinate.longitude
            if let address = await location.address(for: current) {
                takeAddress((street: address.street, postalCode: address.postalCode, city: address.city), origin: "aus dem Standort")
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

    /// Zur Adresse: schon vorhandene Bauakten und der passende Kunde.
    private func checkAddress() async {
        try? await Task.sleep(for: .milliseconds(400))
        guard !Task.isCancelled, let service = model.active?.service else { return }
        let candidate = DuplicateFinder.Candidate(title: input.title, street: input.street, city: input.city,
                                                  latitude: input.latitude, longitude: input.longitude)
        let found = (try? await service.similar(to: candidate)) ?? []
        guard !Task.isCancelled else { return }
        similar = found
        checkedAddress = input.street != nil && input.city != nil ? addressLine : nil
        guard matchesCustomer, customer == nil, newCustomer == nil, customerSearch.search.isEmpty, checkedAddress != nil else { return }
        let contacts = (try? await service.contacts()) ?? []
        if let match = SiteSetup.customer(street: input.street, city: input.city, contacts: contacts, bauakten: sites), !Task.isCancelled {
            customer = match
            matchedCustomer = match.id
        }
    }

    private func loadFreeCrew() async {
        freeCrew = nil
        guard canPlan, let day, let plan = await DayPlanStore.load(day: day, model: model), !Task.isCancelled else { return }
        freeCrew = SiteSetup.freeCrew(in: plan)
    }

    // MARK: Anlegen

    private func create(uncheckedConfirmed: Bool = false) async {
        guard !saving, creation == nil, let active = model.active, let service = active.service else { return }
        for step in Step.allCases {
            if let problem = problem(in: step) {
                self.step = step
                // Erst nach dem Wechsel: Er räumt alte Meldungen weg.
                try? await Task.sleep(for: .milliseconds(50))
                errorMessage = problem
                return
            }
        }
        saving = true
        defer { saving = false }
        // Neuer Kunde: erst in Lexware Office prüfen, dann anlegen. Bei Treffern oder ohne Antwort nur nach ausdrücklicher Entscheidung.
        if customer == nil {
            switch await LexwareCustomerCheck.confirm(model, newCustomer, state: $lexware) {
            case .hits:
                step = .site
                try? await Task.sleep(for: .milliseconds(50))
                errorMessage = LexwareCustomerCheck.existsMessage
                return
            case .unavailable:
                if !uncheckedConfirmed {
                    lexware.askUnchecked = true
                    return
                }
            case .proceed:
                break
            }
        }
        var data = input
        data.customerId = customer?.id
        if let schema, let values = data.projectData { data.projectData = schema.clearingHidden(values) }
        let id: UUID
        var missing: [String] = []
        if let inquiry {
            guard let result = await convert(inquiry, data, service: service) else { return }
            id = result.id
            if !result.isComplete { missing.append("Aufbau und Hinweise") }
        } else {
            do throws(BauakteError) {
                id = try await service.create(data, newCustomer: newCustomer)
            } catch {
                errorMessage = error.message
                return
            }
            await storeFieldPhotos(of: id, project: data.projectData, service: service)
        }
        active.sync?.localChangeMade()

        var result = SiteCreation(id: id, title: data.title, photos: fieldPhotos.values.map(\.count).reduce(0, +))
        if canRequestMaterial, preparesMaterials, let store = active.sync?.store {
            let lines = SiteSetup.materials(data.projectData ?? [:], lists: lists, neededBy: day)
            if !lines.isEmpty, (try? await ShoppingListService(store: store).setBasket(ShoppingBasket(lines: lines), bauakteId: id)) != nil {
                result.materials = lines.count
            }
        }
        if canPlan, suggestsPlan, let freeCrew, let day {
            result.plan = .init(day: day, crewId: freeCrew.id, crewName: freeCrew.name, start: QuickPlan.suggestedStart(for: freeCrew))
        }
        // Eine übernommene Anfrage beantwortet der Server selbst, sonst öffnet die Ergebnisseite die vorbereitete E-Mail.
        result.mail = canMail && notifiesCustomer && hasMailAddress && inquiry == nil
        result.chat = chatOn && opensChat ? .running : nil
        result.missing = missing + missingFields()
        withAnimation { creation = result }
        await finish(id)
    }

    /// Nach dem Übertragen: Nummer vom Server und Chat der Baustelle.
    private func finish(_ id: UUID) async {
        guard let active = model.active else { return }
        _ = await active.sync?.pushNow()
        let created = try? await active.service?.bauakte(id)
        creation?.number = created?.number
        guard creation?.chat != nil else { return }
        do throws(APIError) {
            let group = try await active.client.openBauakteChatGroup(id)
            creation?.chat = .done(group.members.count == 1 ? "1 Person eingeladen" : "\(group.members.count) Personen eingeladen")
        } catch {
            creation?.chat = .failed(error == .offline ? "Keine Verbindung, später in der Bauakte eröffnen" : "Später in der Bauakte eröffnen")
        }
    }

    /// Anfrage auf dem Server zur Bauakte machen und die eigenen Angaben ergänzen. `nil`: nicht angelegt, Meldung steht oben.
    private func convert(_ detail: InquiryDetail, _ data: NewBauakte, service: BauakteService) async -> (id: UUID, isComplete: Bool)? {
        guard let active = model.active else { return nil }
        // Ein eben erst angelegter Kunde muss auf dem Server sein, bevor die Anfrage auf ihn zeigt.
        _ = await active.sync?.pushNow()
        var value = InquiryConversion(detail)
        value.title = data.title
        value.siteStreet = data.street ?? ""
        value.sitePostalCode = data.postalCode ?? ""
        value.siteCity = data.city ?? ""
        value.customerId = customer?.id
        value.createCustomer = customer == nil
        value.notifyCustomer = notifiesCustomer && hasMailAddress
        if let newCustomer {
            value.callerName = newCustomer.name
            value.phone = newCustomer.phone ?? ""
            value.email = newCustomer.email ?? ""
        }
        let id: UUID
        do throws(APIError) {
            id = try await active.client.convertInquiry(detail.inquiry.id, value).bauakteId
        } catch {
            errorMessage = error == .offline ? "Keine Verbindung. Eine Anfrage lässt sich nur online übernehmen." : (error.serverMessage ?? error.message)
            return nil
        }
        // Die Bauakte kommt mit der nächsten Übertragung auf das Gerät, dann folgen die eigenen Angaben.
        _ = await active.sync?.pushNow()
        guard let created = try? await service.bauakte(id) else { return (id, false) }
        func joined(_ old: String?, _ new: String?) -> JSONValue? {
            guard let new, !new.isEmpty, old?.contains(new) != true else { return nil }
            return .string([old, new].compactMap { $0?.isEmpty == false ? $0 : nil }.joined(separator: "\n"))
        }
        let project = created.projectData.merging(data.projectData ?? [:]) { old, new in new == .null ? old : new }
        var changes: [String: JSONValue] = ["project": .object(project)]
        if let notes = joined(created.siteNotes, data.siteNotes) { changes["siteNotes"] = notes }
        if let remarks = joined(created.description, data.description) { changes["description"] = remarks }
        guard (try? await service.update(id, changes: changes)) != nil else { return (id, false) }
        await storeFieldPhotos(of: id, project: project, service: service)
        return (id, true)
    }

    /// Vorgeschlagenen Einsatz nach Bestätigung in die Planung übernehmen.
    private func confirmPlan() async {
        guard let creation, let plan = creation.plan else { return }
        self.creation?.plan?.progress = .running
        _ = await model.active?.sync?.pushNow()
        let change = PlanChange.assign(id: .v7(), bauakteId: creation.id, title: creation.title, crewId: plan.crewId, day: plan.day,
                                       activity: QuickPlan.defaultActivity(for: .planned), startTime: plan.start,
                                       endTime: plan.start < PlanningWorkday.end ? PlanningWorkday.end : nil)
        let outcome = await QuickPlanRunner.perform(change, confirmation: "\(plan.crewName), \(plan.start.prefix(5)) eingeplant", model: model)
        self.creation?.plan?.progress = outcome.kind == .error ? .failed(outcome.message) : .done(outcome.message)
    }

    /// Wichtige Angaben, die noch fehlen, für „Noch offen“.
    private func missingFields() -> [String] {
        var result: [String] = []
        if addressLine == nil { result.append("Adresse der Baustelle") }
        if (customer?.phone ?? newCustomer?.phone ?? "").isEmpty { result.append("Telefon des Kunden") }
        if let schema {
            let important = BasicsGuide(schema: schema).importantKeys
            result += schema.fields.filter { important.contains($0.key) && schema.isShown($0, in: values) && FormSchema.isEmpty(value($0)) }.map(\.label)
        }
        return Array(result.prefix(4))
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

    // MARK: Screenshots

    /// Screenshot-Modus: „neu-start“, „neu-1“ bis „neu-4“, „neu-kunde“ und „neu-fertig“ mit Beispieleingaben.
    private func applyShotScene() async {
        guard let scene = shotScene, scene.hasPrefix("neu-"), step == nil, let service = model.active?.service else { return }
        let name = scene.dropFirst(4).split(separator: "-").first.map(String.init) ?? ""
        if name == "start" { return }
        if name == "kunde" {
            newCustomer = NewCustomer(name: "")
            step = .site
            return
        }
        customer = ((try? await service.contacts()) ?? []).first { !$0.isCompany }
        matchedCustomer = customer?.id
        input.latitude = 48.5442
        input.longitude = 12.1469
        takeAddress((street: "Ahornweg 3", postalCode: "84028", city: "Landshut"), origin: Self.fromCustomer)
        var wish = Calendar.current.date(byAdding: .day, value: 10, to: .now) ?? .now
        while Calendar.current.isDateInWeekend(wish) { wish = Calendar.current.date(byAdding: .day, value: 1, to: wish) ?? wish.addingTimeInterval(86_400) }
        input.projectData = ["totalArea": .number(142.5), "screedType": "ct", "strengthClass": "C25-F4", "nominalThicknessMm": 65,
                             "insulation": "EPS 035 DEO", "insulationThicknessMm": 40, "underfloorHeating": true, "heatingType": "water",
                             "construction": "heated", "floors": "EG, OG", "waterOnSite": true, "powerOnSite": true,
                             "mixingSite": "Hofeinfahrt links, befestigt", "desiredDate": .string(CalendarDay.string(wish))]
        input.projectData = SiteDelivery.rigid.set(in: values)
        input.siteNotes = "Über die Garage, Schlüssel beim Nachbarn (Hausnr. 5)"
        fieldPhotos["mixingSitePhotoIds"] = DemoContent.make().photos.prefix(2).map(\.jpeg)
        visited = Set(Step.allCases)
        if name == "fertig" {
            step = .finish
            await loadFreeCrew()
            await create()
        } else {
            let number = Int(name) ?? 1
            visited = Set(Step.allCases.prefix(number))
            step = Step(rawValue: number - 1) ?? .site
        }
    }
}

/// Eingaben eines Schritts untereinander, ohne Karte darum.
private struct WizardStack<Content: View>: View {
    @ViewBuilder let content: () -> Content

    var body: some View {
        VStack(alignment: .leading, spacing: Space.m + 2) { content() }
            .padding(.top, Space.xs)
            .freeRow()
    }
}

/// Zwei Eingaben nebeneinander, gleich breit.
private func pair<First: View, Second: View>(@ViewBuilder _ first: () -> First, @ViewBuilder _ second: () -> Second) -> some View {
    HStack(alignment: .top, spacing: Space.s + 1) {
        first()
        second()
    }
}

/// Abfragen der Anlage: einmal laden, zur Adresse nach Bauakten und Kunden sehen, zum Wunschtermin nach einer freien Kolonne.
private struct WizardTasks: ViewModifier {
    let addressKey: String
    let planKey: String
    let load: @MainActor () async -> Void
    let checkAddress: @MainActor () async -> Void
    let loadFreeCrew: @MainActor () async -> Void

    func body(content: Content) -> some View {
        content
            .task { await load() }
            .task(id: addressKey) { await checkAddress() }
            .task(id: planKey) { await loadFreeCrew() }
    }
}

/// Spalte der breiten Ansicht.
private struct WizardColumn<Content: View>: View {
    @ViewBuilder let content: () -> Content

    var body: some View {
        Group {
            if #available(iOS 18.0, *) {
                CardColumn { content() }
            } else {
                VStack(alignment: .leading, spacing: Space.m) { content() }
            }
        }
        .frame(maxWidth: .infinity, alignment: .topLeading)
    }
}

/// Kundensuche: Suchfeld an den oberen Rand rücken, damit die Treffer über der Tastatur stehen. Schieben neue Hinweise das Feld mit dem
/// Fokus nach unten, wird es wieder sichtbar gemacht.
private struct SearchReveal: ViewModifier {
    let proxy: ScrollViewProxy
    let search: CustomerSearch
    let lexwareHits: Int
    let isTyping: Bool

    func body(content: Content) -> some View {
        content
            .onChange(of: search.isSearching) { showSearch() }
            .onChange(of: search.results.map(\.id)) { showSearch() }
            .onChange(of: search.similar.map(\.id)) { revealInput() }
            .onChange(of: lexwareHits) { revealInput() }
    }

    private func showSearch() {
        guard search.isSearching else { return }
        Task {
            // Erst nach dem Einblenden der Tastatur steht der sichtbare Bereich fest.
            try? await Task.sleep(for: .milliseconds(350))
            guard search.isSearching else { return }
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

    /// Neue Baustelle: über den ganzen Bildschirm, auf dem iPad mit Schritten links und zwei Spalten.
    func siteWizard<Content: View>(isPresented: Binding<Bool>, @ViewBuilder content: @escaping () -> Content) -> some View {
        fullScreenCover(isPresented: isPresented) {
            content()
                .environment(\.splitState, nil)
                .environment(\.isSidebarColumn, false)
                .environment(\.backToStart, nil)
                .environment(\.appBarHeight, 0)
        }
    }

    /// Bearbeitungsfenster in der Bauakte: immer ganz geöffnet (nur volle Höhe, kein halbes Blatt), auf dem iPad als Seitenblatt.
    func fullEditSheet() -> some View {
        presentationDetents([.large])
            .presentationCornerRadius(Radius.l)
            .modifier(PageSizedSheet())
            .environment(\.splitState, nil)
            .environment(\.isSidebarColumn, false)
            .environment(\.backToStart, nil)
            .environment(\.appBarHeight, 0)
    }
}
