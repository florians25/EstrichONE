import EstrichCore
import SwiftUI

/// Kontakt der Bauakte als Karte: Initialen, Name, Rolle, Firma, alle Nummern und E-Mail zum Antippen, Anschrift mit
/// Route. Hauptkontakt mit Stern. Bearbeiten, Rolle ändern, Hauptkontakt und Entfernen über Menü und Wischen.
struct PartyCard: View {
    let party: BauakteParty
    var canEdit = true
    var onEdit: () -> Void = {}
    var onRole: (PartyRole) -> Void = { _ in }
    var onPrimary: () -> Void = {}
    var onRemove: () -> Void = {}
    @Environment(\.openURL) private var openURL

    var body: some View {
        VStack(alignment: .leading, spacing: Space.m) {
            HStack(alignment: .top, spacing: Space.m) {
                ZStack {
                    Circle().fill(party.isPrimary ? Theme.accentFill : Theme.accentSoft)
                    Text(party.initials.isEmpty ? "?" : party.initials)
                        .font(.system(size: 16, weight: .semibold, design: .rounded))
                        .foregroundStyle(party.isPrimary ? Theme.onAccent : Theme.accent)
                }
                .frame(width: 44, height: 44)
                .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 3) {
                    Text(party.name)
                        .font(Typo.headline)
                        .foregroundStyle(Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                    if let company = party.company, company != party.name {
                        Text(company).font(Typo.subhead).foregroundStyle(Theme.textSecondary).lineLimit(2)
                    }
                    HStack(spacing: Space.xs) {
                        Chip(text: party.role.title, tone: .accent)
                        if party.isPrimary { Chip(text: "Hauptkontakt", symbol: "star.fill", tone: .neutral) }
                        if party.syncState != .synced { SyncStateBadge(state: party.syncState) }
                    }
                    .padding(.top, 2)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                if canEdit {
                    ElementEditButton(label: "\(party.name) bearbeiten", action: onEdit)
                    Menu { menuItems } label: {
                        Image.moreVertical
                            .font(.body.weight(.semibold))
                            .frame(width: Size.minTap, height: Size.minTap)
                            .contentShape(Rectangle())
                    }
                    .foregroundStyle(Theme.textSecondary)
                    .accessibilityLabel("Aktionen für \(party.name)")
                }
            }
            let phones = party.allPhones
            if !phones.isEmpty || party.email != nil || party.address != nil {
                VStack(spacing: 0) {
                    ForEach(Array(phones.enumerated()), id: \.offset) { index, phone in
                        if index > 0 { InsetDivider() }
                        linkRow(symbol: phone.kind == .mobile ? "iphone" : "phone", label: phone.kind.title, value: phone.number,
                                url: ContactLink.phone(phone.number))
                    }
                    if let email = party.email {
                        if !phones.isEmpty { InsetDivider() }
                        linkRow(symbol: "envelope", label: "E-Mail", value: email, url: ContactLink.email(email))
                    }
                    if let address = party.address {
                        if !phones.isEmpty || party.email != nil { InsetDivider() }
                        linkRow(symbol: "map", label: "Anschrift", value: address, url: MapsLink.url(address: address))
                    }
                }
                .padding(.horizontal, Space.m)
                .background(Theme.fill.opacity(0.6), in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
            }
            // Notiz zum Kontakt als eigener Block mit Überschrift, je Zeile ein Punkt.
            if let note = party.note {
                HintPointsBlock(title: "Notiz", text: note, symbol: "note.text")
            }
        }
        .padding(.vertical, Space.xs)
        .contextMenu { if canEdit { menuItems } }
        .swipeActions(edge: .trailing) {
            if canEdit {
                Button("Entfernen", systemImage: "trash", role: .destructive, action: onRemove)
                Button("Bearbeiten", systemImage: "pencil", action: onEdit).tint(Theme.accentFill)
            }
        }
        .swipeActions(edge: .leading) {
            if canEdit, !party.isPrimary {
                Button("Hauptkontakt", systemImage: "star", action: onPrimary).tint(Theme.warning)
            }
        }
        .accessibilityIdentifier("partyCard-\(party.name)")
    }

    @ViewBuilder
    private var menuItems: some View {
        Button("Bearbeiten", systemImage: "pencil", action: onEdit)
        Menu("Rolle ändern", systemImage: "person.text.rectangle") {
            ForEach(PartyRole.allCases, id: \.self) { role in
                Button { onRole(role) } label: {
                    if role == party.role { Label(role.title, systemImage: "checkmark") } else { Text(role.title) }
                }
            }
        }
        if !party.isPrimary {
            Button("Als Hauptkontakt", systemImage: "star", action: onPrimary)
        }
        if let phone = party.allPhones.first {
            Button("Nummer kopieren", systemImage: "doc.on.doc") { UIPasteboard.general.string = phone.number }
        }
        Divider()
        Button("Aus der Bauakte entfernen", systemImage: "trash", role: .destructive, action: onRemove)
    }

    private func linkRow(symbol: String, label: String, value: String, url: URL?) -> some View {
        Button {
            if let url { openURL(url) }
        } label: {
            HStack(spacing: Space.m) {
                Image(systemName: symbol).foregroundStyle(Theme.accent).frame(width: 22)
                VStack(alignment: .leading, spacing: 1) {
                    Text(label).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                    Text(value).font(Typo.subhead).foregroundStyle(url == nil ? Theme.textPrimary : Theme.accent).lineLimit(2)
                        .multilineTextAlignment(.leading)
                }
                Spacer(minLength: 0)
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(label): \(value)")
    }
}

/// Kontakt hinzufügen oder bearbeiten: bestehenden Kontakt aus dem Kundenstamm suchen oder neu erfassen –
/// mit Dublettenprüfung gegen den Kundenstamm des Geräts. Wird offline gespeichert und per Abgleich übertragen.
struct PartyEditView: View {
    let bauakteId: UUID
    /// `nil` = neuer Kontakt.
    let party: BauakteParty?
    let done: (String?) -> Void

    enum Mode: String, CaseIterable, Identifiable {
        case existing = "Aus Kundenstamm"
        case new = "Neu erfassen"
        var id: String { rawValue }
    }

    @Environment(AppModel.self) private var model
    @State private var mode: Mode = .existing
    @State private var edit = PartyEdit()
    @State private var search = ""
    @State private var candidates: [Contact] = []
    @State private var duplicates: [Contact] = []
    @State private var linked: Contact?
    @State private var error: String?
    @State private var saving = false
    @FocusState private var focused: Bool

    var body: some View {
        NavigationStack {
            Form {
                if party == nil {
                    Section {
                        SegmentPicker("Art", selection: $mode) {
                            ForEach(Mode.allCases) { Text($0.rawValue).tag($0) }
                        }
                        .freeRow()
                        .rowInsets(EdgeInsets())
                    }
                }
                if mode == .existing, party == nil, linked == nil {
                    existingSection
                } else {
                    if let linked {
                        Section {
                            HStack(spacing: Space.m) {
                                Avatar(name: linked.name, isCompany: linked.isCompany, size: 40)
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(linked.name).font(Typo.body)
                                    Text([linked.customerNumber, linked.addressLine].compactMap { $0 }.joined(separator: ", "))
                                        .font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(1)
                                }
                                Spacer()
                                if party == nil {
                                    Button("Ändern") {
                                        self.linked = nil
                                        edit.contactId = nil
                                    }
                                    .font(Typo.subheadStrong)
                                }
                            }
                        } header: {
                            Text("Aus dem Kundenstamm")
                        } footer: {
                            Text("Eigene Angaben gelten nur für diese Bauakte.")
                        }
                    }
                    detailsSection
                    if !duplicates.isEmpty, linked == nil {
                        duplicateSection
                    }
                }
                if let error {
                    Section { Text(error).foregroundStyle(Theme.danger) }
                }
            }
            .pageTitle(party == nil ? "Neuer Kontakt" : "Kontakt")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { done(nil) } }
            }
            .saveBar(disabled: saving || (mode == .existing && linked == nil && party == nil), id: "savePartyButton") { Task { await save() } }
            .task { await start() }
            .task(id: search) { await loadCandidates() }
            .task(id: "\(edit.name)|\(edit.phone)|\(edit.mobile)|\(edit.email)") { await checkDuplicates() }
        }
        .fullEditSheet()
    }

    private var existingSection: some View {
        Section {
            TextField("Name, Firma, Ort oder Nummer", text: $search)
                .focused($focused)
                .textInputAutocapitalization(.words)
                .autocorrectionDisabled()
            if candidates.isEmpty {
                Text(search.isEmpty ? "Keine Kontakte im Kundenstamm dieses Geräts." : "Kein Treffer. Kontakt über „Neu erfassen“ anlegen.")
                    .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            }
            ForEach(candidates.prefix(30)) { contact in
                Button { use(contact) } label: {
                    HStack(spacing: Space.m) {
                        Avatar(name: contact.name, isCompany: contact.isCompany, size: 36)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(contact.name).font(Typo.body).foregroundStyle(Theme.textPrimary)
                            let line = [contact.customerNumber, contact.city, contact.phone].compactMap { $0 }.joined(separator: ", ")
                            if !line.isEmpty { Text(line).font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(1) }
                        }
                        Spacer()
                        Image(systemName: "plus.circle").foregroundStyle(Theme.accent)
                    }
                }
            }
        } header: {
            Text("Bestehenden Kontakt suchen")
        }
    }

    /// Zuerst Name, Rolle und Nummer, damit man vor Ort schnell fertig ist; der Rest unter „Weitere Angaben“.
    @ViewBuilder
    private var detailsSection: some View {
        Section {
            FormTextField(title: "Name", text: $edit.name, prompt: linked == nil ? "Vor- und Nachname" : "Wie im Kundenstamm", required: linked == nil,
                          identifier: "partyNameField")
                .textContentType(.name)
            FieldBox("Rolle") {
                FormChoice(values: PartyRole.allCases, selection: $edit.role, minWidth: 132, identifier: "partyRoleChoice") { $0.title }
            }
            FormTextField(title: "Mobil", text: $edit.mobile, prompt: "Nummer", identifier: "partyMobileField")
                .keyboardType(.phonePad)
            FormTextField(title: "Telefon", text: $edit.phone, prompt: "Nummer", identifier: "partyPhoneField")
                .keyboardType(.phonePad)
                .textContentType(.telephoneNumber)
            Toggle("Hauptkontakt der Bauakte", isOn: $edit.isPrimary)
        }
        MoreFields("Firma, E-Mail, Anschrift, Notiz", isFilled: [edit.company, edit.email, edit.street, edit.postalCode, edit.city, edit.note].contains { !$0.isEmpty }) {
            Section {
                FormTextField(title: "Firma", text: $edit.company, prompt: "Firmenname", identifier: "partyCompanyField")
                    .textContentType(.organizationName)
                FormTextField(title: "E-Mail", text: $edit.email, prompt: "name@beispiel.de", identifier: "partyEmailField")
                    .keyboardType(.emailAddress).textInputAutocapitalization(.never)
                    .autocorrectionDisabled().textContentType(.emailAddress)
            }
            Section("Anschrift") {
                AddressInputs(street: $edit.street, postalCode: $edit.postalCode, city: $edit.city, identifier: "party")
            }
            Section {
                FormTextField(title: "Notiz", text: $edit.note, prompt: "z. B. erreichbar ab 7 Uhr", lines: 2...5, dictation: true, identifier: "partyNoteField")
            }
        }
    }

    private var duplicateSection: some View {
        Section {
            ForEach(duplicates.prefix(3)) { contact in
                Button { use(contact) } label: {
                    HStack(spacing: Space.m) {
                        Image(systemName: "person.2.badge.gearshape").foregroundStyle(Theme.warning).frame(width: 22)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(contact.name).font(Typo.body).foregroundStyle(Theme.textPrimary)
                            Text([contact.customerNumber, contact.phone, contact.email].compactMap { $0 }.joined(separator: ", "))
                                .font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(1)
                        }
                        Spacer()
                        Text("Verwenden").font(Typo.subheadStrong).foregroundStyle(Theme.accent)
                    }
                }
            }
        } header: {
            Text("Bereits im Kundenstamm?")
        } footer: {
            Text("„Verwenden“ verknüpft den vorhandenen Kontakt.")
        }
    }

    private func start() async {
        if let party, let entity = try? await model.active?.service?.store.entity(.bauakteParty, party.id) {
            edit = PartyEdit(entity)
            if let id = party.contactId { linked = try? await model.active?.service?.contact(id) }
            mode = .new
        } else if party == nil {
            focused = true
        }
    }

    private func use(_ contact: Contact) {
        linked = contact
        edit.contactId = contact.id
        if edit.name.trimmingCharacters(in: .whitespaces).isEmpty || mode == .existing { edit.name = "" }
        mode = .new
        duplicates = []
    }

    private func loadCandidates() async {
        guard party == nil, let service = model.active?.service else { return }
        try? await Task.sleep(for: .milliseconds(150))
        candidates = (try? await service.partyCandidates(search: search, bauakteId: bauakteId)) ?? []
    }

    private func checkDuplicates() async {
        guard linked == nil, party == nil, let service = model.active?.service else { return }
        try? await Task.sleep(for: .milliseconds(300))
        let phone = edit.phone.isEmpty ? edit.mobile : edit.phone
        duplicates = (try? await service.similarCustomers(to: NewCustomer(name: edit.name, phone: phone, email: edit.email))) ?? []
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        saving = true
        defer { saving = false }
        do throws(BauakteError) {
            try await service.saveParty(edit, id: party?.id, bauakteId: bauakteId)
            model.active?.sync?.localChangeMade()
            done(party == nil ? "Kontakt hinzugefügt" : "Kontakt gesichert")
        } catch {
            self.error = error.message
        }
    }
}

/// Kontakt im Bearbeitungsblatt: neu (ohne Eintrag) oder vorhanden.
struct PartyEditing: Identifiable {
    let id = UUID()
    var party: BauakteParty?
}
