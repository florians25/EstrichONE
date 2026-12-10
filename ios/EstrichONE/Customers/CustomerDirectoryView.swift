import Contacts
import ContactsUI
import EstrichCore
import QuickLook
import SwiftUI

/// Kundenkartei: Suche in der Navigationsleiste (Name, Kundennummer, Ort, Telefon), Filter Firmen/Privat und archivierte
/// Kunden im Filtermenü der Symbolleiste, alphabetische Abschnitte mit Index, Wischaktionen (Anrufen, Nachricht, E-Mail, Route). Offline lesbar aus der verschlüsselten Ablage; Anlage und Änderung über die
/// Synchronisation. iPad: Liste links, Kundenkarte rechts.
struct CustomerDirectoryView: View {
    enum Filter: String, CaseIterable, Identifiable {
        case all, companies, people
        var id: String { rawValue }
        var title: String {
            switch self {
            case .all: "Alle"
            case .companies: "Firmen"
            case .people: "Privat"
            }
        }
        var symbol: String {
            switch self {
            case .all: "person.2"
            case .companies: "building.2"
            case .people: "person"
            }
        }
    }

    @Environment(AppModel.self) private var model
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.openURL) private var openURL
    @Environment(\.shotScene) private var shotScene
    @State private var search = ""
    @State private var filter: Filter = .all
    @State private var contacts: [Contact] = []
    /// Laufende Baustellen je Kunde.
    @State private var running: [UUID: Int] = [:]
    @State private var loaded = false
    @State private var selection: UUID?
    @State private var path: [UUID] = []
    @State private var creating = false
    /// iPad: sichtbare Spalten und gemessene Breite der Split-Ansicht (`SplitColumns`).
    @State private var columns: NavigationSplitViewVisibility = .all
    @State private var splitWidth: CGFloat = 0
    /// Archivierte Kunden einblenden (standardmäßig aus, wie im Büro).
    @State private var showArchived = false

    var body: some View {
        Group {
            if sizeClass == .regular {
                NavigationSplitView(columnVisibility: $columns) {
                    list.navigationSplitViewColumnWidth(min: 320, ideal: SplitColumns.listWidth, max: 460)
                } detail: {
                    NavigationStack {
                        if let selection {
                            CustomerCardView(contactId: selection).id(selection)
                        } else {
                            ContentUnavailableView("Kunde wählen", systemImage: "person.crop.rectangle.stack",
                                                   description: Text("Links einen Kunden antippen oder neu anlegen."))
                        }
                    }
                }
                .navigationSplitViewStyle(.balanced)
                .splitColumns($columns, width: $splitWidth, selection: selection, keepsList: shotScene == "kunden-liste")
            } else {
                NavigationStack(path: $path) {
                    list.navigationDestination(for: UUID.self) { CustomerCardView(contactId: $0) }
                }
            }
        }
        .sheet(isPresented: $creating) {
            CustomerEditView(contact: nil) { id in
                creating = false
                guard let id else { return }
                if sizeClass == .regular { selection = id } else { path.append(id) }
            }
        }
        .task(id: "\(search)|\(model.active?.sync?.revision ?? 0)") { await reload() }
        #if DEBUG
        .task(id: shotScene) {
            // Screenshot-Modus „kunden-filter“: Filtermenü geöffnet; „kunden-gefiltert“: Firmen samt archivierten.
            if shotScene == "kunden-gefiltert" { filter = .companies; showArchived = true }
            guard shotScene == "kunden-filter" else { return }
            try? await Task.sleep(for: .milliseconds(1000))
            await ShotMenuOpener.open(identifier: "customerFilterMenu", label: "Filter")
        }
        #endif
    }

    /// Zahl der archivierten Kunden (im Filtermenü).
    private var archivedCount: Int { contacts.filter(\.isArchived).count }

    private var filterActive: Bool { filter != .all || showArchived }

    /// Beschreibung des aktiven Filters („Firmen, inkl. archivierte“), sonst `nil`.
    private var filterSummary: String? {
        switch (filter, showArchived) {
        case (.all, false): nil
        case (.all, true): "Alle Kunden, inkl. archivierte"
        case (let kind, false): kind.title
        case (let kind, true): "\(kind.title), inkl. archivierte"
        }
    }

    private func resetFilter() {
        withAnimation(.snappy) {
            filter = .all
            showArchived = false
        }
    }

    private var filterMenu: some View {
        ListFilterMenu(isActive: filterActive, summary: filterSummary ?? "Alle Kunden", identifier: "customerFilterMenu") {
            Picker("Kundenart", selection: $filter.animation(.snappy)) {
                ForEach(Filter.allCases) { Label($0.title, systemImage: $0.symbol).tag($0) }
            }
            .pickerStyle(.inline)
            .accessibilityIdentifier("customerFilter")
            Section {
                Toggle(isOn: $showArchived.animation(.snappy)) {
                    // Zahl als zweite Zeile, damit der Titel im Menü nicht umbricht.
                    Label("Archivierte anzeigen", systemImage: "archivebox")
                    Text(archivedCount == 0 ? "Keine archivierten Kunden" : archivedCount == 1 ? "1 archivierter Kunde" : "\(archivedCount) archivierte Kunden")
                }
                .disabled(archivedCount == 0 && !showArchived)
                .accessibilityIdentifier("customerShowArchived")
            }
            if filterActive {
                Section {
                    Button("Filter zurücksetzen", systemImage: "arrow.counterclockwise") { resetFilter() }
                }
            }
        }
    }

    private var filtered: [Contact] {
        contacts.filter { contact in
            if contact.isArchived, !showArchived { return false }
            switch filter {
            case .all: return true
            case .companies: return contact.isCompany
            case .people: return !contact.isCompany
            }
        }
    }

    /// Nach Anfangsbuchstaben gruppiert erst ab dieser Zahl (sonst stünde jeder Kunde in einem eigenen Abschnitt).
    private static let groupThreshold = 15

    private var groups: [(letter: String, contacts: [Contact])] {
        if filtered.count < Self.groupThreshold {
            return filtered.isEmpty ? [] : [("", filtered.sorted { $0.name.localizedCompare($1.name) == .orderedAscending })]
        }
        let grouped = Dictionary(grouping: filtered) { Self.letter(of: $0.name) }
        return grouped.keys.sorted { $0 == "#" ? false : ($1 == "#" ? true : $0 < $1) }
            .map { ($0, (grouped[$0] ?? []).sorted { $0.name.localizedCompare($1.name) == .orderedAscending }) }
    }

    @ViewBuilder
    private var list: some View {
        ScrollViewReader { proxy in
            Group {
                if sizeClass == .regular {
                    List(selection: $selection) { rows }
                } else {
                    List { rows }
                }
            }
            .listStyle(.insetGrouped)
            .listSectionSpacing(.compact)
            .overlay(alignment: .trailing) {
                if groups.count > 4, search.isEmpty {
                    LetterIndex(letters: groups.map(\.letter)) { letter in
                        withAnimation { proxy.scrollTo("section-\(letter)", anchor: .top) }
                    }
                    .padding(.trailing, 2)
                }
            }
        }
        .navigationTitle("Kunden")
        .searchable(text: $search, placement: .navigationBarDrawer(displayMode: .always), prompt: "Name, Kundennummer, Ort oder Telefon")
        .toolbar {
            ToolbarItem(placement: .primaryAction) { filterMenu }
            ToolbarItem(placement: .primaryAction) {
                Button { creating = true } label: { Label("Neuer Kunde", systemImage: "plus") }
                    .accessibilityIdentifier("newCustomerToolbarButton")
            }
        }
        .rootToolbar()
        .refreshable { await model.active?.sync?.run() }
    }

    @ViewBuilder
    private var rows: some View {
        if !loaded {
            Section {
                ForEach(0..<6, id: \.self) { _ in
                    HStack(spacing: Space.m) {
                        Circle().fill(Theme.fillStrong).frame(width: 44, height: 44)
                        VStack(alignment: .leading, spacing: Space.s) {
                            SkeletonBar(width: 160, height: 14)
                            SkeletonBar(width: 110, height: 11)
                        }
                    }
                    .padding(.vertical, Space.xs)
                }
            }
            .pulsing()
        } else if filtered.isEmpty {
            if search.isEmpty, !contacts.isEmpty, let summary = filterSummary {
                ContentUnavailableView {
                    Label("Keine passenden Kunden", systemImage: "line.3.horizontal.decrease.circle")
                } description: {
                    Text("Für den Filter „\(summary)“ gibt es keine Kunden.")
                } actions: {
                    Button("Filter zurücksetzen") { resetFilter() }
                        .estrichButton(.secondary, size: .regular)
                }
                .listRowBackground(Color.clear)
            } else if search.isEmpty {
                ContentUnavailableView {
                    Label("Noch keine Kunden", systemImage: "person.2")
                } description: {
                    Text("Kunden erscheinen nach dem Abgleich oder können hier angelegt werden, auch ohne Verbindung.")
                } actions: {
                    Button { creating = true } label: { Label("Neuer Kunde", systemImage: "plus") }
                        .estrichButton(.primary, size: .regular)
                }
                .listRowBackground(Color.clear)
            } else {
                ContentUnavailableView.search(text: search)
                    .listRowBackground(Color.clear)
            }
        }
        ForEach(groups, id: \.letter) { group in
            Section {
                ForEach(group.contacts) { contact in
                    NavigationLink(value: contact.id) {
                        CustomerRow(contact: contact, running: running[contact.id] ?? 0)
                    }
                    .swipeActions(edge: .leading, allowsFullSwipe: true) {
                        if let url = ContactLink.phone(CustomerCardView.preferredPhone(contact)) {
                            Button { openURL(url) } label: { Label("Anrufen", systemImage: "phone.fill") }.tint(Theme.accentFill)
                        }
                        if let url = CustomerDirectoryView.messageURL(contact) {
                            Button { openURL(url) } label: { Label("Nachricht", systemImage: "message.fill") }.tint(Theme.textSecondary)
                        }
                    }
                    .swipeActions(edge: .trailing) {
                        if let url = ContactLink.email(contact.email) {
                            Button { openURL(url) } label: { Label("E-Mail", systemImage: "envelope.fill") }.tint(Theme.textSecondary)
                        }
                        if let url = MapsLink.url(address: contact.addressLine) {
                            Button { openURL(url) } label: { Label("Route", systemImage: "car.fill") }.tint(Theme.textTertiary)
                        }
                    }
                    .contextMenu {
                        if let url = ContactLink.phone(CustomerCardView.preferredPhone(contact)) {
                            Button("Anrufen", systemImage: "phone") { openURL(url) }
                        }
                        if let url = ContactLink.email(contact.email) {
                            Button("E-Mail schreiben", systemImage: "envelope") { openURL(url) }
                        }
                        if let url = MapsLink.url(address: contact.addressLine) {
                            Button("Route starten", systemImage: "car") { openURL(url) }
                        }
                    }
                }
            } header: {
                VStack(alignment: .leading, spacing: Space.s) {
                    // Aktiver Filter dezent im Kopf des ersten Abschnitts, ohne eigene Zeile.
                    if group.letter == groups.first?.letter, let summary = filterSummary {
                        ListFilterCaption(text: summary) { resetFilter() }
                    }
                    Text(group.letter.isEmpty ? (group.contacts.count == 1 ? "1 Kunde" : "\(group.contacts.count) Kunden") : group.letter)
                }
            }
            .id("section-\(group.letter)")
        }
    }

    private func reload() async {
        guard let service = model.active?.service else { return }
        let query = search.trimmingCharacters(in: .whitespaces)
        contacts = (try? await service.contacts(search: query.isEmpty ? nil : query)) ?? []
        let bauakten = (try? await service.bauakten()) ?? []
        var counts: [UUID: Int] = [:]
        for bauakte in bauakten where !bauakte.phase.isClosed {
            if let customer = bauakte.customerId { counts[customer, default: 0] += 1 }
        }
        running = counts
        loaded = true
        // Screenshot-Modus: Kundenkarte des Privatkunden öffnen (iPad: auch bei „kunden“ rechts eine Karte zeigen).
        if shotScene == "kundenkarte" || shotScene == "kundenkarte-lexware" || shotScene == "kundenkarte-adresse" || ((shotScene == "kunden" || shotScene == "kunden-liste") && sizeClass == .regular), path.isEmpty, selection == nil,
           let first = contacts.first(where: { !$0.isCompany }) ?? contacts.first {
            if sizeClass == .regular { selection = first.id } else { path.append(first.id) }
        }
    }

    static func letter(of name: String) -> String {
        let first = name.trimmingCharacters(in: .whitespaces).folding(options: .diacriticInsensitive, locale: .current).prefix(1).uppercased()
        return first.first?.isLetter == true ? first : "#"
    }

    /// SMS an die erste Mobilnummer (sonst keine).
    static func messageURL(_ contact: Contact) -> URL? {
        guard let mobile = contact.phones.first(where: { $0.kind == .mobile })?.number else { return nil }
        let digits = mobile.filter { $0.isNumber || $0 == "+" }
        return digits.count >= 3 ? URL(string: "sms:\(digits)") : nil
    }
}

/// Listenzeile: Avatar, Name, darunter Ort und Kundennummer; rechts die Zahl laufender Baustellen.
struct CustomerRow: View {
    let contact: Contact
    var running = 0
    /// Ausgewählte Zeile (iPad-Seitenleiste): weiß auf Akzentfarbe.
    @Environment(\.backgroundProminence) private var prominence

    var body: some View {
        let selected = prominence == .increased
        HStack(spacing: Space.m) {
            Avatar(name: contact.name, isCompany: contact.isCompany, size: 44)
            VStack(alignment: .leading, spacing: 2) {
                Text(contact.name)
                    .font(Typo.headline)
                    .foregroundStyle(selected ? Color.white : Theme.textPrimary)
                    .lineLimit(2)
                let details = [contact.isArchived ? "Archiviert" : nil, contact.isCompany ? "Firma" : nil, contact.city, contact.customerNumber]
                    .compactMap { $0?.isEmpty == false ? $0 : nil }
                Text(details.isEmpty ? "Keine weiteren Angaben" : details.joined(separator: ", "))
                    .font(Typo.subhead)
                    .foregroundStyle(selected ? Color.white.opacity(0.85) : Theme.textSecondary)
                    .lineLimit(1)
                // Laufende Baustellen unter dem Namen statt als Kapsel daneben – so wird in schmalen Spalten nichts abgeschnitten.
                if running > 0 {
                    Label(running == 1 ? "1 laufende Baustelle" : "\(running) laufende Baustellen", systemImage: "building.2")
                        .labelStyle(TightLabelStyle())
                        .font(Typo.metaStrong)
                        .foregroundStyle(selected ? Color.white : Theme.accent)
                        .lineLimit(1)
                }
            }
            Spacer(minLength: Space.s)
            SyncStateBadge(state: contact.syncState)
        }
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("customerRow-\(contact.name)")
    }
}

/// Seitlicher Buchstaben-Index zum Springen.
private struct LetterIndex: View {
    let letters: [String]
    let jump: (String) -> Void

    var body: some View {
        VStack(spacing: 1) {
            ForEach(letters, id: \.self) { letter in
                Button(letter) { jump(letter) }
                    .font(.caption2.weight(.bold))
                    .foregroundStyle(Theme.accent)
                    .frame(width: 20, height: 16)
                    .accessibilityLabel("Zu \(letter) springen")
            }
        }
        .padding(.vertical, 6)
        .background(.ultraThinMaterial, in: Capsule())
    }
}

/// Kundenkarte wie in der Kontakte-App: großer Avatar, Name, Art und Kundennummer, runde Schnellaktionen mit
/// Beschriftung; darunter alle Nummern und E-Mail-Adressen, Anschriften mit Route, Notizen und die Bauakten des Kunden.
struct CustomerCardView: View {
    let contactId: UUID

    @Environment(AppModel.self) private var model
    @Environment(\.openURL) private var openURL
    @State private var contact: Contact?
    @State private var bauakten: [Bauakte] = []
    @State private var loaded = false
    @State private var editing = false
    @State private var editingAddress = false
    @State private var shownAddressShot = false
    @State private var creatingBauakte = false
    @State private var openedBauakte: UUID?
    /// „Gleich danach“ aus der Anlage: Kamera bzw. Erstbegehung für die neue Bauakte.
    @State private var captureFor: Bauakte?
    @State private var inspectFor: Bauakte?
    @State private var exporting = false
    @State private var removing = false
    @State private var canEdit = false
    @State private var canDelete = false
    /// Lexware Office nur mit Recht „Belege und Beträge sehen“ (Mitarbeiter auf der Baustelle sehen den Abschnitt nicht).
    @State private var permissions: Set<String> = []
    /// Folgt dem Modulzustand: Nach dem Start meldet erst die Synchronisation, dass Lexware Office eingeschaltet ist.
    /// Wie im Web: Modul und Recht „Belege und Beträge sehen“. Solange der Modulzustand noch nicht vom Server kam, entscheidet
    /// die Abfrage des Lexware-Status (Modul an und Anbindung eingerichtet), ob der Abschnitt erscheint.
    private var lexwareShown: Bool {
        (model.active?.sync?.modules ?? .allOn).isOn(AppModules.lexware) && permissions.contains("invoices.read")
    }
    /// Lexware-Angaben des Kunden (online geladen, offline der zuletzt geladene Stand).
    @State private var lexware = CustomerLexwareLoader()
    /// Recht „Beleg-PDF öffnen“.
    @State private var canOpenPdf = false
    /// Beleg-PDF aus Lexware Office; die Vorschau hängt an der Liste, nicht an einem Abschnitt.
    @State private var pdfURL: URL?
    @Environment(\.shotScene) private var shotScene
    @Environment(\.dismiss) private var dismiss

    /// Breite Darstellung (iPad): Kontaktdaten links, Bauakten rechts.
    @State private var width: CGFloat = 0
    @Environment(\.horizontalSizeClass) private var sizeClass
    private var isWide: Bool { sizeClass == .regular && width >= 700 }

    var body: some View {
        Group {
            if isWide, let contact {
                HStack(alignment: .top, spacing: 0) {
                    ScrollViewReader { proxy in
                        List { contactSections(contact) }
                            .listStyle(.insetGrouped)
                            .quickLookPreview($pdfURL)
                            .refreshable { await refreshLexware() }
                            .onChange(of: lexware.state != nil, initial: true) { _, ready in shotScroll(proxy, ready: ready) }
                    }
                    List { bauaktenSection(contact) }
                        .listStyle(.insetGrouped)
                        .frame(width: max(320, width * 0.42))
                }
                .background(Color(uiColor: .systemGroupedBackground))
            } else {
                ScrollViewReader { proxy in
                    List {
                        if let contact {
                            contactSections(contact)
                            bauaktenSection(contact)
                        } else if loaded {
                            ContentUnavailableView("Kunde nicht auf diesem Gerät", systemImage: "person.crop.circle.badge.questionmark")
                                .listRowBackground(Color.clear)
                        } else {
                            Section { SkeletonCard(lines: 3) }
                                .listRowBackground(Color.clear)
                        }
                    }
                    .listStyle(.insetGrouped)
                    .quickLookPreview($pdfURL)
                    .refreshable { await refreshLexware() }
                    // Screenshot-Modus „kundenkarte-lexware“: zum Abschnitt Lexware Office blättern, sobald er geladen ist.
                    .onChange(of: lexware.state != nil, initial: true) { _, ready in shotScroll(proxy, ready: ready) }
                }
            }
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .navigationTitle(contact?.name ?? "Kunde")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            if let contact {
                ToolbarItem(placement: .primaryAction) {
                    Menu {
                        Button("Bearbeiten", systemImage: "pencil") { editing = true }
                        Button("In Kontakte übernehmen", systemImage: "person.crop.circle.badge.plus") { exporting = true }
                        if let url = ContactLink.phone(Self.preferredPhone(contact)) {
                            Button("Anrufen", systemImage: "phone") { openURL(url) }
                        }
                        if contact.anonymizedAt == nil, canEdit, contact.isArchived {
                            Button("Reaktivieren", systemImage: "arrow.uturn.backward") { Task { await reactivate(contact) } }
                        }
                        if contact.anonymizedAt == nil, canEdit || canDelete {
                            Button(contact.isArchived ? "Löschen …" : "Löschen oder archivieren …", systemImage: "trash", role: .destructive) { removing = true }
                                .accessibilityIdentifier("customerRemove")
                        }
                    } label: {
                        Label("Aktionen", systemImage: "ellipsis.circle")
                    }
                    .accessibilityIdentifier("customerActions")
                }
            }
        }
        .sheet(isPresented: $editing) {
            if let contact {
                CustomerEditView(contact: contact) { _ in
                    editing = false
                    Task { await reload() }
                }
            }
        }
        .sheet(isPresented: $editingAddress) {
            if let contact {
                CustomerAddressEditView(contact: contact) { saved in
                    editingAddress = false
                    if saved { Task { await reload() } }
                }
            }
        }
        .task(id: canEdit && contact != nil) {
            // Screenshot-Modus „kundenkarte-adresse“: Blatt öffnen, sobald Kunde und Rechte geladen sind.
            guard shotScene == "kundenkarte-adresse", canEdit, contact != nil, !shownAddressShot else { return }
            shownAddressShot = true
            try? await Task.sleep(for: .milliseconds(500))
            editingAddress = true
        }
        .sheet(isPresented: $creatingBauakte) {
            NewBauakteView(initialCustomer: contact) { id, next in
                creatingBauakte = false
                openedBauakte = id
                guard next.followUp != .open else { return }
                Task {
                    // Erst wenn das Anlageblatt geschlossen ist, Kamera bzw. Erstbegehung öffnen.
                    try? await Task.sleep(for: .milliseconds(600))
                    let created = try? await model.active?.service?.bauakte(id)
                    if next.followUp == .photo { captureFor = created } else { inspectFor = created }
                }
            }
        }
        .fullScreenCover(item: $captureFor) { bauakte in
            CameraView(bauakte: bauakte) { _ in captureFor = nil }
        }
        .sheet(item: $inspectFor) { bauakte in
            InspectionEntryView(bauakte: bauakte) { inspectFor = nil }
        }
        .sheet(isPresented: $exporting) {
            if let contact {
                SystemContactSheet(contact: contact) { exporting = false }
                    .ignoresSafeArea()
            }
        }
        .sheet(isPresented: $removing) {
            if let contact {
                CustomerRemovalView(contact: contact, canDelete: canDelete, canArchive: canEdit) { deleted in
                    if deleted { dismiss() } else { Task { await reload() } }
                }
            }
        }
        .navigationDestination(item: $openedBauakte) { BauakteDetailView(bauakteId: $0) }
        .task(id: model.active?.sync?.revision) { await reload() }
        .task {
            // Rechte einmal frisch laden (Löschen/Archivieren im Aktionsmenü), danach zwischengespeichert.
            guard let store = model.active?.sync?.store else { return }
            let granted = await MyPermissions(store: store).load(using: model.active?.client)
            canEdit = granted.contains("contacts.edit")
            canDelete = granted.contains("contacts.delete")
            permissions = granted
            canOpenPdf = CustomerLexwarePresentation.canOpenPdf(granted)
        }
        .task(id: lexwareShown) {
            if lexwareShown { await lexware.load(model.active, contactId: contactId) }
        }
    }

    /// Screenshot-Modus „kundenkarte-lexware“: zum Abschnitt Lexware Office blättern, sobald er geladen ist. Zweimal, weil beim
    /// ersten Versuch die Zeilen darunter teils noch nicht stehen.
    private func shotScroll(_ proxy: ScrollViewProxy, ready: Bool) {
        guard ready, shotScene == "kundenkarte-lexware" else { return }
        Task {
            for delay in [300, 900] {
                try? await Task.sleep(for: .milliseconds(delay))
                withAnimation { proxy.scrollTo("customerLexware", anchor: UnitPoint(x: 0.5, y: 0.2)) }
            }
        }
    }

    /// Nach unten ziehen: Kunde und Lexware-Angaben neu laden (Belege frisch aus Lexware Office).
    private func refreshLexware() async {
        await reload()
        if lexwareShown { await lexware.load(model.active, contactId: contactId, refresh: true) }
    }


    @ViewBuilder
    private func contactSections(_ contact: Contact) -> some View {
        Section {
            header(contact)
        }
        .listRowBackground(Color.clear)
        .listRowInsets(EdgeInsets(top: 0, leading: 0, bottom: Space.s, trailing: 0))
        if !contact.phones.isEmpty {
            Section("Telefon") {
                ForEach(contact.phones) { phone in
                    if let url = ContactLink.phone(phone.number) {
                        Button { openURL(url) } label: {
                            channelRow(title: [phone.kind.title, phone.label].compactMap { $0 }.joined(separator: ", "), value: phone.number,
                                       symbol: phone.kind == .mobile ? "iphone" : (phone.kind == .fax ? "faxmachine" : "phone"),
                                       preferred: Self.isPreferred(phone, contact))
                        }
                    }
                }
            }
        }
        if !contact.emails.isEmpty {
            Section("E-Mail") {
                ForEach(contact.emails) { email in
                    if let url = ContactLink.email(email.address) {
                        Button { openURL(url) } label: {
                            channelRow(title: email.label ?? "E-Mail", value: email.address, symbol: "envelope",
                                       preferred: contact.preferredChannel == .email && email == contact.emails.first)
                        }
                    }
                }
            }
        }
        Section("Anschrift") {
            addressRow("Anschrift", contact.addressLine)
            if let billing = contact.billingAddress?.line { addressRow("Rechnung", billing) }
            if let delivery = contact.deliveryAddress?.line { addressRow("Lieferung", delivery) }
            // Anschrift bearbeiten (Recht „Kunden bearbeiten“ wie im Web). Das Blatt hängt an der Ansicht, nicht am Abschnitt
            // (sonst öffnete es sich je Zeile und schlösse sofort wieder).
            if canEdit, contact.anonymizedAt == nil {
                Button {
                    editingAddress = true
                } label: {
                    Label(contact.addressLine == nil ? "Anschrift ergänzen" : "Anschrift bearbeiten", systemImage: "pencil")
                }
                .accessibilityIdentifier("customerAddressEdit")
            }
        }
        if lexwareShown {
            CustomerLexwareSections(contactId: contact.id, loader: lexware, canOpenPdf: canOpenPdf, pdfURL: $pdfURL)
        }
        if contact.website != nil || contact.notes != nil {
            Section("Weitere Angaben") {
                if let website = contact.website, let url = URL(string: website.hasPrefix("http") ? website : "https://\(website)") {
                    Link(destination: url) { Label(website, systemImage: "globe") }
                }
                if let notes = contact.notes?.compactText {
                    Label(notes, systemImage: "text.bubble").font(Typo.subhead)
                }
            }
        }
    }

    @ViewBuilder
    private func bauaktenSection(_ contact: Contact) -> some View {
        Section {
            ForEach(bauakten) { bauakte in
                NavigationLink {
                    BauakteDetailView(bauakteId: bauakte.id)
                } label: {
                    BauakteRow(bauakte: bauakte)
                }
            }
            Button { creatingBauakte = true } label: {
                Label("Neue Bauakte für \(contact.name)", systemImage: "folder.badge.plus")
            }
            .accessibilityIdentifier("newBauakteForCustomerButton")
        } header: {
            Text("Bauakten (\(bauakten.count))")
        }
    }

    private func header(_ contact: Contact) -> some View {
        VStack(spacing: Space.m) {
            Avatar(name: contact.name, isCompany: contact.isCompany, size: 84)
            VStack(spacing: Space.xs) {
                let prefix = [contact.salutation, contact.title].compactMap { $0 }.joined(separator: " ")
                if !prefix.isEmpty, prefix != contact.name.split(separator: " ").first.map(String.init) {
                    Text(prefix).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                Text(contact.name)
                    .font(Typo.title)
                    .foregroundStyle(Theme.textPrimary)
                    .multilineTextAlignment(.center)
                    .accessibilityIdentifier("customerCardName")
                Text([contact.isCompany ? "Firma" : "Privat", contact.customerNumber.map { "Kd.-Nr. \($0)" } ?? "noch ohne Kundennummer"]
                    .joined(separator: ", "))
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
                if let channel = contact.preferredChannel {
                    Chip(text: "Bevorzugt: \(channel.title)", symbol: "star.fill", tone: .accent)
                        .padding(.top, 2)
                }
            }
            HStack(spacing: Space.s) {
                quickAction("Anrufen", "phone.fill", ContactLink.phone(Self.preferredPhone(contact)))
                quickAction("Nachricht", "message.fill", CustomerDirectoryView.messageURL(contact))
                quickAction("E-Mail", "envelope.fill", ContactLink.email(contact.email))
                quickAction("Route", "car.fill", MapsLink.url(address: contact.addressLine))
            }
            SyncStateBadge(state: contact.syncState)
        }
        .frame(maxWidth: .infinity)
        .padding(.top, Space.s)
    }

    /// Schnellaktion wie in der Kontakte-App; ohne Ziel ausgegraut.
    private func quickAction(_ title: String, _ symbol: String, _ url: URL?) -> some View {
        Button {
            if let url { openURL(url) }
        } label: {
            Label(title, systemImage: symbol)
        }
        .buttonStyle(ActionTileStyle())
        .disabled(url == nil)
        .accessibilityLabel(title)
    }

    private func channelRow(title: String, value: String, symbol: String, preferred: Bool) -> some View {
        HStack(spacing: Space.m) {
            Image(systemName: symbol)
                .font(.body.weight(SymbolWeight.content))
                .foregroundStyle(Theme.textSecondary)
                .frame(width: 26)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                Text(value).font(Typo.body).foregroundStyle(Theme.accent)
            }
            Spacer(minLength: 0)
            if preferred {
                Image(systemName: "star.fill").foregroundStyle(Theme.warning).accessibilityLabel("Bevorzugt")
            }
        }
        .contentShape(Rectangle())
    }

    @ViewBuilder
    private func addressRow(_ title: String, _ value: String?) -> some View {
        HStack(spacing: Space.m) {
            Image(systemName: "mappin.and.ellipse")
                .font(.body.weight(SymbolWeight.content))
                .foregroundStyle(Theme.textSecondary)
                .frame(width: 26)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                Text(value ?? "Keine Anschrift hinterlegt").font(Typo.body)
                    .foregroundStyle(value == nil ? Theme.textSecondary : Theme.textPrimary)
            }
            Spacer(minLength: 0)
            if let url = MapsLink.url(address: value) {
                Link(destination: url) { Label("Route", systemImage: "arrow.triangle.turn.up.right.diamond.fill") }
                    .buttonStyle(IconButtonStyle())
            }
        }
    }

    private func reactivate(_ contact: Contact) async {
        guard let client = model.active?.client else { return }
        do {
            try await client.reactivateCustomer(contact.id)
            await model.active?.sync?.run()
        } catch {
            // Ohne Verbindung bleibt der Kunde archiviert; der nächste Versuch klappt mit Netz.
        }
    }

    private func reload() async {
        guard let service = model.active?.service else { return }
        if let store = model.active?.sync?.store {
            let granted = await MyPermissions(store: store).cached()
            canEdit = granted.contains("contacts.edit")
            canDelete = granted.contains("contacts.delete")
            permissions = granted
            canOpenPdf = CustomerLexwarePresentation.canOpenPdf(granted)
        }
        contact = try? await service.contact(contactId)
        bauakten = ((try? await service.bauakten(ofCustomer: contactId)) ?? [])
            .sorted { ($0.status.sortRank, $0.number ?? "") < ($1.status.sortRank, $1.number ?? "") }
        loaded = true
    }

    static func preferredPhone(_ contact: Contact) -> String? {
        switch contact.preferredChannel {
        case .mobile: contact.phones.first { $0.kind == .mobile }?.number ?? contact.phone
        case .phone: contact.phones.first { $0.kind != .mobile && $0.kind != .fax }?.number ?? contact.phone
        default: contact.phone
        }
    }

    static func isPreferred(_ phone: ContactPhone, _ contact: Contact) -> Bool {
        guard contact.preferredChannel == .phone || contact.preferredChannel == .mobile else { return false }
        return phone.number == preferredPhone(contact)
    }
}

/// Kunde anlegen oder bearbeiten: Art, Name, Anrede, Anschrift, beliebig viele Nummern und E-Mail-Adressen mit Art,
/// bevorzugter Kontaktweg, Website, Notiz. Neu angelegt: Dublettenprüfung lokal und – mit Verbindung – auf dem Server.
struct CustomerEditView: View {
    let contact: Contact?
    let onDone: (UUID?) -> Void

    @Environment(AppModel.self) private var model
    @State private var edit = CustomerEdit()
    @State private var loaded = false
    @State private var similar: [Contact] = []
    @State private var error: String?
    @State private var saving = false

    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }
    /// Rechte des Benutzers: Lexware Office nur mit „Belege und Beträge sehen“.
    @State private var permissions: Set<String> = []

    /// Nur mit eingeschaltetem Modul Lexware Office und Leserecht: aus = der Kunde bleibt nur in EstrichONE. Ohne Recht bleibt
    /// der Wert unverändert (wird nicht mitgesendet bzw. bei neuen Kunden gilt die Vorgabe des Servers).
    @ViewBuilder
    private var lexwareSection: some View {
        if Lexware.visible(modules: modules, permissions: permissions) {
            Section {
                Toggle("Mit Lexware Office abgleichen", isOn: Binding(get: { edit.lexwareSync ?? false }, set: { edit.lexwareSync = $0 }))
                    .accessibilityIdentifier("customerEditLexwareSync")
            } footer: {
                Text("Aus: keine Übertragung nach Lexware Office.")
            }
        }
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    Picker("Art", selection: $edit.isCompany) {
                        Text("Privat").tag(false)
                        Text("Firma").tag(true)
                    }
                    .pickerStyle(.segmented)
                    TextField(edit.isCompany ? "Firmenname" : "Name", text: $edit.name)
                        .textContentType(edit.isCompany ? .organizationName : .name)
                        .accessibilityIdentifier("customerEditName")
                    // Kundennummer nur aus dem Nummernkreis (Server): schreibgeschützt, ohne weitere Hinweise.
                    LabeledContent("Kundennummer") {
                        Text(contact?.customerNumber ?? "wird automatisch vergeben").foregroundStyle(.secondary)
                    }
                    .accessibilityIdentifier("customerEditNumber")
                    if !edit.isCompany {
                        HStack {
                            TextField("Anrede", text: $edit.salutation)
                            TextField("Titel", text: $edit.title)
                        }
                    }
                }
                if contact == nil {
                    SimilarCustomersSection(similar: similar) { existing in onDone(existing.id) }
                }
                Section("Anschrift") {
                    TextField("Straße und Hausnummer", text: $edit.street).textContentType(.fullStreetAddress)
                    HStack {
                        TextField("PLZ", text: $edit.postalCode).keyboardType(.numberPad).frame(maxWidth: 90)
                        TextField("Ort", text: $edit.city).textContentType(.addressCity)
                    }
                }
                Section {
                    ForEach($edit.phones) { $phone in
                        HStack {
                            Picker("Art", selection: $phone.kind) {
                                ForEach(ContactPhoneKind.allCases) { Text($0.title).tag($0) }
                            }
                            .labelsHidden()
                            .fixedSize()
                            TextField("Nummer", text: $phone.number).keyboardType(.phonePad).textContentType(.telephoneNumber)
                        }
                    }
                    .onDelete { edit.phones.remove(atOffsets: $0) }
                    Button { edit.phones.append(ContactPhone(kind: edit.phones.isEmpty ? .mobile : .landline, number: "")) } label: {
                        Label("Telefonnummer hinzufügen", systemImage: "plus")
                    }
                    .accessibilityIdentifier("addPhoneButton")
                } header: {
                    Text("Telefon")
                }
                Section {
                    ForEach($edit.emails) { $email in
                        TextField("E-Mail-Adresse", text: $email.address)
                            .keyboardType(.emailAddress).textContentType(.emailAddress).textInputAutocapitalization(.never)
                    }
                    .onDelete { edit.emails.remove(atOffsets: $0) }
                    Button { edit.emails.append(ContactEmail(address: "")) } label: {
                        Label("E-Mail-Adresse hinzufügen", systemImage: "plus")
                    }
                } header: {
                    Text("E-Mail")
                }
                Section("Weitere Angaben") {
                    Picker("Bevorzugter Kontaktweg", selection: $edit.preferredChannel) {
                        Text("Keine Angabe").tag(ContactChannel?.none)
                        ForEach(ContactChannel.allCases) { Text($0.title).tag(Optional($0)) }
                    }
                    TextField("Website", text: $edit.website).keyboardType(.URL).textInputAutocapitalization(.never)
                    TextField("Notiz", text: $edit.notes, axis: .vertical).lineLimit(2...6)
                }
                lexwareSection
            }
            .errorBanner($error, identifier: "customerEditError")
            .navigationTitle(contact == nil ? "Neuer Kunde" : "Kunde bearbeiten")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { onDone(nil) } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await save() } }.disabled(saving)
                        .accessibilityIdentifier("saveCustomerButton")
                }
            }
            .onAppear {
                guard !loaded else { return }
                loaded = true
                if let contact { edit = CustomerEdit(contact) }
                // Neuer Kunde: Vorgabe aus den Lexware-Einstellungen. Ohne Modul bleibt das Feld leer und wird nicht gesendet.
                if contact == nil { edit.lexwareSync = modules.lexwareOn ? modules.lexwareSyncDefault : nil }
            }
            .task(id: "\(edit.name)|\(edit.phones.first?.number ?? "")|\(edit.emails.first?.address ?? "")|\(edit.city)") {
                await checkDuplicates()
            }
            .task { permissions = await MaterialPermissions.load(model) }
        }
    }

    private func checkDuplicates() async {
        guard contact == nil, let active = model.active else { return }
        try? await Task.sleep(for: .milliseconds(300))
        guard !Task.isCancelled else { return }
        let input = edit.asNewCustomer
        let local = (try? await active.service?.similarCustomers(to: input)) ?? []
        similar = local
        guard input.name.trimmingCharacters(in: .whitespaces).count >= 3,
              let remote = try? await active.client.contactDuplicates(of: input), !Task.isCancelled else { return }
        similar = CustomerChooser.merged(local, remote)
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        saving = true
        defer { saving = false }
        do throws(BauakteError) {
            let id = try await service.saveCustomer(edit, id: contact?.id)
            model.active?.sync?.localChangeMade()
            onDone(id)
        } catch {
            self.error = error.message
        }
    }
}

/// Kunden in die Kontakte-App übernehmen (Systemdialog „Neuer Kontakt“, vorausgefüllt).
struct SystemContactSheet: UIViewControllerRepresentable {
    let contact: Contact
    let onDone: () -> Void

    func makeUIViewController(context: Context) -> UINavigationController {
        let controller = CNContactViewController(forNewContact: Self.makeContact(contact))
        controller.delegate = context.coordinator
        return UINavigationController(rootViewController: controller)
    }

    func updateUIViewController(_ controller: UINavigationController, context: Context) {}

    func makeCoordinator() -> Coordinator { Coordinator(onDone: onDone) }

    final class Coordinator: NSObject, CNContactViewControllerDelegate, @unchecked Sendable {
        let onDone: () -> Void
        init(onDone: @escaping () -> Void) { self.onDone = onDone }

        nonisolated func contactViewController(_ viewController: CNContactViewController, didCompleteWith contact: CNContact?) {
            MainActor.assumeIsolated { self.onDone() }
        }
    }

    static func makeContact(_ contact: Contact) -> CNMutableContact {
        let result = CNMutableContact()
        if contact.isCompany {
            result.organizationName = contact.name
            result.contactType = .organization
        } else {
            let parts = contact.name.split(separator: " ")
            result.givenName = parts.dropLast().joined(separator: " ")
            result.familyName = parts.last.map(String.init) ?? contact.name
            result.namePrefix = [contact.salutation, contact.title].compactMap { $0 }.joined(separator: " ")
        }
        result.phoneNumbers = contact.phones.map { phone in
            let label = switch phone.kind {
            case .mobile: CNLabelPhoneNumberMobile
            case .fax: CNLabelPhoneNumberWorkFax
            case .office: CNLabelWork
            case .private: CNLabelHome
            case .landline: CNLabelPhoneNumberMain
            }
            return CNLabeledValue(label: label, value: CNPhoneNumber(stringValue: phone.number))
        }
        result.emailAddresses = contact.emails.map { CNLabeledValue(label: CNLabelWork, value: $0.address as NSString) }
        if contact.addressLine != nil {
            let address = CNMutablePostalAddress()
            address.street = contact.street ?? ""
            address.postalCode = contact.postalCode ?? ""
            address.city = contact.city ?? ""
            address.country = "Deutschland"
            result.postalAddresses = [CNLabeledValue(label: CNLabelWork, value: address)]
        }
        if let website = contact.website {
            result.urlAddresses = [CNLabeledValue(label: CNLabelWork, value: website as NSString)]
        }
        return result
    }
}
