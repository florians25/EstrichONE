import EstrichCore
import SwiftUI

/// Eingabefelder für einen neuen Kunden (Zeilen eines Formularabschnitts).
struct CustomerFields: View {
    @Binding var customer: NewCustomer
    /// Adresse der Baustelle, falls schon erfasst – oft wohnt der Bauherr dort.
    var siteAddress: (street: String?, postalCode: String?, city: String?)?

    private enum Field: Hashable {
        case name, phone, email, street, postalCode, city
    }
    @FocusState private var focus: Field?

    var body: some View {
        // Privatperson oder Firma als große Kacheln (wie die Auswahl in „Basisdaten erfassen“).
        HStack(spacing: Space.s) {
            ChoiceButton(title: "Privatperson", symbol: "person", isSelected: !customer.isCompany) { customer.isCompany = false }
                .accessibilityIdentifier("customerKindPerson")
            ChoiceButton(title: "Firma", symbol: "building.2", isSelected: customer.isCompany) { customer.isCompany = true }
                .accessibilityIdentifier("customerKindCompany")
        }
        .padding(.vertical, Space.xxs)
        // Trennstrich über die ganze Breite; ohne Angabe beginnt er am zentrierten Text der ersten Kachel.
        .alignmentGuide(.listRowSeparatorLeading) { $0[.leading] }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("customerKindPicker")
        FieldBox(customer.isCompany ? "Firmenname" : "Vor- und Nachname", required: true) {
            TextField(customer.isCompany ? "z. B. Musterbau GmbH" : "z. B. Anna Muster", text: $customer.name)
                .textContentType(customer.isCompany ? .organizationName : .name)
                .focused($focus, equals: .name)
                .submitLabel(.next)
                .onSubmit { focus = .phone }
                .basicsTextInput()
                .accessibilityIdentifier("customerNameField")
        }
        FieldBox("Telefon") {
            TextField("Nummer", text: text(\.phone))
                .keyboardType(.phonePad)
                .textContentType(.telephoneNumber)
                .focused($focus, equals: .phone)
                .basicsTextInput()
                .accessibilityIdentifier("customerPhoneField")
        }
        FieldBox("E-Mail") {
            TextField("name@beispiel.de", text: text(\.email))
                .keyboardType(.emailAddress)
                .textContentType(.emailAddress)
                .textInputAutocapitalization(.never)
                .autocorrectionDisabled()
                .focused($focus, equals: .email)
                .submitLabel(.next)
                .onSubmit { focus = .street }
                .basicsTextInput()
                .accessibilityIdentifier("customerEmailField")
        }
        FieldBox("Straße und Hausnummer") {
            TextField("z. B. Birkenweg 14", text: text(\.street))
                .textContentType(.fullStreetAddress)
                .focused($focus, equals: .street)
                .submitLabel(.next)
                .onSubmit { focus = .postalCode }
                .basicsTextInput()
                .accessibilityIdentifier("customerStreetField")
        }
        HStack(alignment: .top, spacing: Space.s) {
            FieldBox("PLZ") {
                TextField("PLZ", text: text(\.postalCode))
                    .keyboardType(.numberPad)
                    .textContentType(.postalCode)
                    .focused($focus, equals: .postalCode)
                    .basicsTextInput()
            }
            .frame(maxWidth: 120)
            FieldBox("Ort") {
                TextField("Ort", text: text(\.city))
                    .textContentType(.addressCity)
                    .focused($focus, equals: .city)
                    .submitLabel(.done)
                    .basicsTextInput()
            }
        }
        .listRowSeparator(.hidden)
        // Kundennummer nur aus dem Nummernkreis (Server): schreibgeschützt, ohne weitere Hinweise.
        LabeledContent("Kundennummer") {
            Text("wird automatisch vergeben").foregroundStyle(Theme.textSecondary)
        }
        .accessibilityIdentifier("customerNumberAuto")
        if let siteAddress, siteAddress.street != nil || siteAddress.city != nil, customer.street == nil, customer.city == nil {
            Button {
                customer.street = siteAddress.street
                customer.postalCode = siteAddress.postalCode
                customer.city = siteAddress.city
            } label: {
                Label("Adresse der Baustelle übernehmen", systemImage: "arrow.down.doc")
                    .font(.subheadline)
            }
        }
    }

    private func text(_ keyPath: WritableKeyPath<NewCustomer, String?>) -> Binding<String> {
        Binding(get: { customer[keyPath: keyPath] ?? "" }, set: { customer[keyPath: keyPath] = $0.isEmpty ? nil : $0 })
    }
}

/// Kurzdarstellung eines Kunden mit Anruf- und E-Mail-Schaltflächen.
struct CustomerSummary: View {
    let contact: Contact
    var showsActions = true

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: contact.isCompany ? "building.2.fill" : "person.fill")
                .font(.subheadline)
                .foregroundStyle(Theme.accent)
                .frame(width: 34, height: 34)
                .background(Theme.accentSoft, in: Circle())
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(contact.name)
                    .font(.body.weight(.semibold))
                    .accessibilityIdentifier("customerName")
                let details = [contact.customerNumber, contact.phone, contact.addressLine].compactMap { $0 }
                if !details.isEmpty {
                    Text(details.joined(separator: ", "))
                        .font(.caption)
                        .foregroundStyle(Theme.textSecondary)
                        .lineLimit(2)
                }
                SyncStateBadge(state: contact.syncState)
            }
            Spacer(minLength: 4)
            if showsActions {
                if let url = ContactLink.phone(contact.phone) {
                    Link(destination: url) { Label("Kunde anrufen", systemImage: "phone.fill") }
                        .buttonStyle(IconButtonStyle(rank: .accent))
                        .accessibilityIdentifier("callCustomerButton")
                }
                if let url = ContactLink.email(contact.email) {
                    Link(destination: url) { Label("E-Mail an Kunden", systemImage: "envelope.fill") }
                        .buttonStyle(IconButtonStyle())
                }
            }
        }
    }
}

/// Kundensuche über die synchronisierten Kontakte (offline). Ohne Treffer: neuen Kunden anlegen.
/// Mit `onNew` übernimmt der Aufrufer die Anlage (z. B. als Teil der Schnellanlage), sonst wird der Kunde hier
/// sofort lokal angelegt und ausgewählt.
struct CustomerPickerView: View {
    let onSelect: (Contact) -> Void
    var onNew: ((String) -> Void)?

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @State private var search = ""
    @State private var contacts: [Contact] = []
    @State private var creating = false

    var body: some View {
        NavigationStack {
            List {
                Section {
                    Button {
                        if let onNew {
                            onNew(search.trimmingCharacters(in: .whitespaces))
                        } else {
                            creating = true
                        }
                    } label: {
                        Label(search.isEmpty ? "Neuen Kunden anlegen" : "„\(search.trimmingCharacters(in: .whitespaces))“ als neuen Kunden anlegen",
                              systemImage: "person.crop.circle.badge.plus")
                    }
                    .accessibilityIdentifier("createCustomerFromSearch")
                }
                Section {
                    ForEach(contacts) { contact in
                        Button {
                            onSelect(contact)
                        } label: {
                            CustomerSummary(contact: contact, showsActions: false)
                                .foregroundStyle(.primary)
                        }
                        .accessibilityIdentifier("customerResult")
                    }
                } footer: {
                    if contacts.isEmpty {
                        Text(search.isEmpty ? "Auf diesem Gerät sind noch keine Kunden vorhanden." : "Kein passender Kunde auf diesem Gerät.")
                    }
                }
            }
            .searchable(text: $search, placement: .navigationBarDrawer(displayMode: .always), prompt: "Name, Kundennummer, Ort oder Telefon")
            .pageTitle("Kunde")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } } }
            .task(id: "\(search)|\(model.active?.sync?.revision ?? 0)") {
                contacts = (try? await model.active?.service?.activeContacts(search: search)) ?? []
            }
            .navigationDestination(isPresented: $creating) {
                NewCustomerForm(initialName: search.trimmingCharacters(in: .whitespaces)) { contact in
                    onSelect(contact)
                }
            }
        }
    }
}

/// Neuer Kunde als eigenes Formular (z. B. nachträglich aus der Bauakte), sofort lokal gespeichert.
struct NewCustomerForm: View {
    let initialName: String
    let onCreated: (Contact) -> Void

    @Environment(AppModel.self) private var model
    @State private var customer = NewCustomer()
    @State private var similar: [Contact] = []
    @State private var errorMessage: String?
    @State private var saving = false
    @State private var lexware = LexwareCheckState()

    var body: some View {
        Form {
            Section {
                CustomerFields(customer: $customer)
            } footer: {
                Text("Der Kunde wird mit der nächsten Synchronisation übertragen.")
            }
            SimilarCustomersSection(similar: similar) { onCreated($0) }
            LexwareCheckSection(state: $lexware) { onCreated($0) }
        }
        .errorBanner($errorMessage)
        .pageTitle("Neuer Kunde")
        .navigationBarTitleDisplayMode(.inline)
        .saveBar(disabled: saving || lexware.running || customer.name.trimmingCharacters(in: .whitespaces).isEmpty, id: "saveCustomerButton") { Task { await save() } }
        .onAppear { if customer.name.isEmpty { customer.name = initialName } }
        .task(id: "\(customer.name)|\(customer.phone ?? "")|\(customer.email ?? "")") {
            try? await Task.sleep(for: .milliseconds(300))
            guard !Task.isCancelled else { return }
            similar = (try? await model.active?.service?.similarCustomers(to: customer)) ?? []
        }
        .task(id: LexwareCustomerCheck.key(customer)) {
            let result = await LexwareCustomerCheck.run(model, customer)
            if !Task.isCancelled { lexware = LexwareCheckState(check: result) }
        }
        .alert(LexwareCustomerCheck.uncheckedTitle, isPresented: $lexware.askUnchecked) {
            Button("Ohne Prüfung anlegen") { Task { await save(uncheckedConfirmed: true) } }
            Button("Abbrechen", role: .cancel) {}
        } message: {
            Text(LexwareCustomerCheck.uncheckedQuestion)
        }
    }

    /// Erst in Lexware Office prüfen, dann anlegen: bei Treffern oder ohne Antwort nur nach ausdrücklicher Entscheidung.
    private func save(uncheckedConfirmed: Bool = false) async {
        guard let service = model.active?.service else { return }
        switch await LexwareCustomerCheck.confirm(model, customer, state: $lexware) {
        case .hits:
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
        saving = true
        defer { saving = false }
        do throws(BauakteError) {
            let id = try await service.createCustomer(customer)
            model.active?.sync?.localChangeMade()
            if let contact = try? await service.contact(id) { onCreated(contact) }
        } catch {
            errorMessage = error.message
        }
    }
}

/// Hinweis auf mögliche Dubletten mit „Diesen verwenden“.
struct SimilarCustomersSection: View {
    let similar: [Contact]
    let use: (Contact) -> Void

    var body: some View {
        if !similar.isEmpty {
            Section {
                ForEach(similar.prefix(3)) { contact in
                    Button {
                        use(contact)
                    } label: {
                        HStack {
                            CustomerSummary(contact: contact, showsActions: false)
                                .foregroundStyle(.primary)
                            Text("Verwenden").font(.subheadline.weight(.semibold)).foregroundStyle(Theme.accent)
                        }
                    }
                    .accessibilityIdentifier("useSimilarCustomer")
                }
            } header: {
                Label("Bereits vorhanden?", systemImage: "exclamationmark.triangle.fill")
                    .foregroundStyle(Theme.warning)
            }
        }
    }
}

/// Kunde wählen oder neu erfassen – Pflichtangabe der Schnellanlage. Gesucht wird lokal (offline) und, mit
/// Verbindung, zusätzlich auf dem Server; beim Neuerfassen weist eine Dublettenprüfung auf vorhandene Kunden hin.
struct CustomerChooser: View {
    @Binding var customer: Contact?
    @Binding var newCustomer: NewCustomer?
    /// Stand der Prüfung gegen Lexware Office; die Schnellanlage prüft damit verbindlich vor dem Anlegen.
    @Binding var lexware: LexwareCheckState
    var siteAddress: (street: String?, postalCode: String?, city: String?)?

    /// Suche, Treffer und Dublettenhinweise; die Abfragen laufen einmal am Formular (`customerChooserTasks`), nicht je Zeile.
    @Bindable var state: CustomerSearch
    @FocusState private var searchFocused: Bool

    var body: some View {
        // Dublettenhinweis oberhalb der Eingabefelder, damit er nicht unter der Tastatur verschwindet.
        if newCustomer != nil {
            SimilarCustomersSection(similar: state.similar) { contact in
                withAnimation {
                    newCustomer = nil
                    customer = contact
                }
            }
            // Gibt es den Kunden in Lexware Office schon: Warnung mit „Aus Lexware Office übernehmen“ oder bewusst neu anlegen.
            LexwareCheckSection(state: $lexware) { contact in
                withAnimation {
                    newCustomer = nil
                    customer = contact
                }
            }
        }
        Section {
            if let customer {
                HStack {
                    CustomerSummary(contact: customer, showsActions: false)
                    Button {
                        withAnimation { self.customer = nil }
                    } label: {
                        Label("Kunde entfernen", systemImage: "xmark")
                    }
                    .buttonStyle(IconButtonStyle())
                    .accessibilityIdentifier("removeCustomerButton")
                }
            } else if newCustomer != nil {
                CustomerFields(customer: Binding(get: { newCustomer ?? NewCustomer() }, set: { newCustomer = $0 }),
                               siteAddress: siteAddress)
                Button(role: .destructive) {
                    withAnimation { newCustomer = nil }
                } label: {
                    Label("Neuen Kunden verwerfen", systemImage: "trash").font(.subheadline)
                }
            } else {
                HStack(spacing: 8) {
                    Image(systemName: "magnifyingglass").foregroundStyle(Theme.textSecondary).accessibilityHidden(true)
                    TextField("Kunde suchen: Name, Nummer, Ort", text: $state.search)
                        .textInputAutocapitalization(.words)
                        .autocorrectionDisabled()
                        .focused($searchFocused)
                        .submitLabel(.search)
                        .onChange(of: searchFocused) { state.isSearching = searchFocused }
                        .onDisappear { state.isSearching = false }
                        .accessibilityIdentifier("customerSearchField")
                }
                .id(CustomerSearch.fieldID)
                ForEach(state.results) { contact in
                    Button {
                        withAnimation { customer = contact }
                    } label: {
                        CustomerSummary(contact: contact, showsActions: false).foregroundStyle(.primary)
                    }
                    .accessibilityIdentifier("customerResult")
                }
                if state.search.isEmpty, !state.recent.isEmpty {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 8) {
                            ForEach(state.recent) { contact in
                                Button {
                                    withAnimation { customer = contact }
                                } label: {
                                    Label(contact.name, systemImage: "clock.arrow.circlepath")
                                }
                                .estrichButton(.secondary)
                            }
                        }
                    }
                }
                Button {
                    withAnimation { newCustomer = NewCustomer(name: state.search.trimmingCharacters(in: .whitespaces)) }
                } label: {
                    Label(state.search.trimmingCharacters(in: .whitespaces).isEmpty
                          ? "Neuen Kunden anlegen"
                          : "„\(state.search.trimmingCharacters(in: .whitespaces))“ als neuen Kunden anlegen",
                          systemImage: "person.crop.circle.badge.plus")
                }
                .accessibilityIdentifier("newCustomerButton")
            }
        } header: {
            Text(newCustomer != nil ? "Neuer Kunde *" : "Kunde *")
        } footer: {
            if newCustomer != nil {
                Text("Wird mit der Bauakte gespeichert.")
            } else if customer == nil {
                Text("Pflichtangabe.")
            }
        }
    }

    /// Lokale Treffer zuerst, Servertreffer ohne Doppelte dahinter.
    static func merged(_ local: [Contact], _ remote: [Contact]) -> [Contact] {
        let known = Set(local.map(\.id))
        return local + remote.filter { !known.contains($0.id) }
    }
}

/// Suche nach Kunden und Dublettenhinweise der Kundenauswahl. Die Abfragen hängen an einer festen Stelle (dem Formular, siehe
/// `customerChooserTasks`): Am Abschnitt liefen sie je Zeile und damit mehrfach.
@Observable
@MainActor
final class CustomerSearch {
    /// Zeile mit dem Suchfeld, zum Heranrollen über die Tastatur.
    static let fieldID = "customerSearchRow"

    var search = ""
    /// Es wird gerade im Suchfeld geschrieben.
    var isSearching = false
    var results: [Contact] = []
    var recent: [Contact] = []
    var similar: [Contact] = []

    func loadRecent(_ model: AppModel) async {
        recent = (try? await model.active?.service?.recentCustomers()) ?? []
    }

    func find(_ model: AppModel) async {
        let text = search.trimmingCharacters(in: .whitespaces)
        guard !text.isEmpty else {
            results = []
            return
        }
        try? await Task.sleep(for: .milliseconds(250))
        guard !Task.isCancelled, let active = model.active else { return }
        let local = Array(((try? await active.service?.activeContacts(search: text)) ?? []).prefix(8))
        results = local
        guard text.count >= 2, let remote = try? await active.client.searchContacts(text, limit: 8), !Task.isCancelled else { return }
        results = CustomerChooser.merged(local, remote)
    }

    func checkDuplicates(_ newCustomer: NewCustomer?, _ model: AppModel) async {
        guard let newCustomer else {
            similar = []
            return
        }
        try? await Task.sleep(for: .milliseconds(300))
        guard !Task.isCancelled, let active = model.active else { return }
        let local = (try? await active.service?.similarCustomers(to: newCustomer)) ?? []
        similar = local
        let name = newCustomer.name.trimmingCharacters(in: .whitespaces)
        guard name.count >= 3 || (newCustomer.phone ?? "").count >= 6 || (newCustomer.email ?? "").contains("@") else { return }
        // Online: Dublettenprüfung des Servers (Name, Telefon, E-Mail, Adresse) über alle Kunden.
        guard let remote = try? await active.client.contactDuplicates(of: newCustomer), !Task.isCancelled else { return }
        similar = CustomerChooser.merged(local, remote)
    }
}

extension View {
    /// Abfragen der Kundenauswahl einmal am Formular: letzte Kunden, Suche, Dublettenprüfung und Prüfung gegen Lexware Office.
    func customerChooserTasks(_ state: CustomerSearch, model: AppModel, newCustomer: NewCustomer?, lexware: Binding<LexwareCheckState>) -> some View {
        task { await state.loadRecent(model) }
            .task(id: state.search) { await state.find(model) }
            .task(id: "\(newCustomer?.name ?? "")|\(newCustomer?.phone ?? "")|\(newCustomer?.email ?? "")") {
                await state.checkDuplicates(newCustomer, model)
            }
            .task(id: LexwareCustomerCheck.key(newCustomer)) {
                let result = await LexwareCustomerCheck.run(model, newCustomer)
                if !Task.isCancelled { lexware.wrappedValue = LexwareCheckState(check: result) }
            }
    }
}
