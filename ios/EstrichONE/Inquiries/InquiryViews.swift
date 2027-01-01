import EstrichCore
import QuickLook
import SwiftUI

/// Mehr › Anfragen: Kundenanfragen aus Webformular, Telefon und E-Mail. Wartende Kunden stehen oben.
struct InquiryListView: View {
    /// iPad: gewählte Anfrage steht rechts neben der Liste statt als nächste Seite.
    var target: Binding<UUID?>?
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var filter: InquiryFilter = .open
    @State private var search = ""
    @State private var items: [Inquiry] = []
    @State private var loaded = false
    @State private var error: String?
    @State private var opened: UUID?

    private var visible: [Inquiry] { Inquiry.sorted(items.filter { filter.contains($0.inquiryStatus) }, search: search) }

    var body: some View {
        List {
            Section {
                SegmentPicker("Anzeige", selection: $filter) {
                    ForEach(InquiryFilter.allCases) { item in
                        let count = items.filter { item.contains($0.inquiryStatus) }.count
                        Text(item == .done || count == 0 ? item.title : "\(item.title) \(count)").tag(item)
                    }
                }
                .accessibilityIdentifier("inquiryFilter")
            }
            .freeCardRow()
            if visible.isEmpty {
                Section {
                    if let error, items.isEmpty {
                        EmptyStateView(symbol: "wifi.slash", title: "Nicht verfügbar", message: error)
                    } else if loaded, search.isEmpty {
                        EmptyStateView(symbol: "envelope.open", title: "Keine Anfragen", message: "Anfragen aus Webformular, Telefon und E-Mail stehen hier.")
                    } else if loaded {
                        EmptyStateView(symbol: "magnifyingglass", title: "Nichts gefunden", message: "Bitte einen anderen Suchbegriff eingeben.")
                    }
                }
            }
            ForEach(Inquiry.grouped(visible), id: \.title) { group in
                Section(group.title) {
                    ForEach(group.items) { item in
                        Button { opened = item.id } label: { InquiryRow(item: item) }
                            .buttonStyle(.plain)
                            .accessibilityIdentifier("inquiryRow")
                            .selectedRow(target?.wrappedValue == item.id)
                    }
                }
            }
        }
        .overlay { if !loaded { ListSkeleton() } }
        .listSearch(text: $search, prompt: "Name, Ort oder Nummer suchen")
        .pageTitle("Anfragen")
        .navigationDestination(item: target == nil ? $opened : .constant(nil)) { InquiryDetailView(inquiryId: $0) }
        .onChange(of: opened) { _, new in
            guard let target, let new else { return }
            target.wrappedValue = new
            opened = nil
        }
        .task(id: "\(filter == .done)|\(opened == nil)|\(target?.wrappedValue?.uuidString ?? "")") { if opened == nil { await load() } }
        .refreshable { await load() }
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            items = try await client.inquiries(openOnly: filter != .done)
            error = nil
            // Nichts Neues, aber Anfragen in Arbeit: gleich diese zeigen.
            if !loaded, filter == .open, !items.contains(where: { $0.inquiryStatus == .open }), !items.isEmpty { filter = .inProgress }
            if shotScene == "anfrage-detail", !loaded { opened = Inquiry.sorted(items).first?.id }
        } catch {
            self.error = error == .offline ? "Anfragen sind nur mit Verbindung zum Server verfügbar." : (error.serverMessage ?? error.message)
        }
        loaded = true
    }
}

private struct InquiryRow: View {
    let item: Inquiry

    var body: some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 3) {
                Text(item.title)
                    .font(Typo.bodyStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(2)
                if !item.wish.isEmpty {
                    Text(item.wish).lineLimit(2)
                }
                if let start = item.wishedStart { Text(start) }
            }
            .font(Typo.meta)
            .foregroundStyle(Theme.textSecondary)
            .frame(maxWidth: .infinity, alignment: .leading)
            InquiryBadge(item: item)
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

/// Ein Kennzeichen je Anfrage: Wer wartet, geht vor.
private struct InquiryBadge: View {
    let item: Inquiry

    var body: some View {
        if item.awaitingReply {
            Chip(text: "Nachricht", tone: .warning).accessibilityLabel("Wartet auf Antwort")
        } else {
            switch item.inquiryStatus {
            case .open: Chip(text: "Neu", tone: .accent)
            case .inProgress: Chip(text: "In Arbeit", tone: .accent)
            case .converted: Chip(text: "Bauakte", tone: .success)
            case .cancelled: Chip(text: "Abgebrochen")
            }
        }
    }
}

/// Eine Anfrage: Kontakt, interne Notizen, Angaben, Dateien und Verlauf; unten die Antwort an den Kunden.
struct InquiryDetailView: View {
    let inquiryId: UUID

    @Environment(AppModel.self) private var model
    @Environment(\.openURL) private var openURL
    @State private var detail: InquiryDetail?
    @State private var error: String?
    @State private var text = ""
    @State private var addsNote = false
    @State private var noteText = ""
    @State private var busy = false
    @State private var canEdit = false
    @State private var asksStatus: InquiryStatus?
    @State private var canConvert = false
    @State private var replies = false
    @State private var conversion: InquiryConversion?
    @State private var created: UUID?
    @State private var preview: URL?
    @State private var toast: BannerMessage?

    private var trimmed: String { text.trimmingCharacters(in: .whitespacesAndNewlines) }

    var body: some View {
        List {
            if let detail {
                header(detail.inquiry)
                Section("Angaben") { facts(detail).rowInsets(EdgeInsets()) }
                if let message = Inquiry.text(detail.inquiry.notes) {
                    Section("Nachricht") { FreeTextBlock(title: "", text: message, showsTitle: false) }
                }
                if !detail.files.isEmpty { files(detail.files) }
                notes(detail)
                history(detail)
            } else if let error {
                EmptyStateView(symbol: "wifi.slash", title: "Nicht verfügbar", message: error)
            } else {
                ProgressView().frame(maxWidth: .infinity).padding(.top, Space.xxl).freeRow()
            }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if let detail, canConvert, detail.inquiry.inquiryStatus != .converted {
                Button { conversion = InquiryConversion(detail) } label: { ActionLabel("Bauakte anlegen", isBusy: false) }
                    .primaryActionStyle()
                    .controlSize(.large)
                    .disabled(busy)
                    .accessibilityIdentifier("convertInquiryButton")
                    .padding(.horizontal, Space.l)
                    .padding(.top, Space.s)
                    .padding(.bottom, Space.m)
                    .frame(maxWidth: .infinity)
                    .background(Theme.surface.ignoresSafeArea(edges: .bottom))
                    .overlay(alignment: .top) { Theme.separator.frame(height: 1) }
            }
        }
        .pageTitle("Anfrage")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            if canEdit, let detail, detail.inquiry.isOpen {
                ToolbarItem(placement: .primaryAction) { statusMenu(detail) }
            }
        }
        .confirmationDialog("Soll der Kunde darüber eine E-Mail bekommen?",
                            isPresented: Binding(get: { asksStatus != nil }, set: { if !$0 { asksStatus = nil } }),
                            titleVisibility: .visible, presenting: asksStatus) { status in
            Button("\(status.title), mit E-Mail") { Task { await setStatus(status, notify: true) } }
            Button("\(status.title), ohne E-Mail") { Task { await setStatus(status, notify: false) } }
            Button("Abbrechen", role: .cancel) {}
        }
        .largeSheet(isPresented: $addsNote) { noteSheet }
        .largeSheet(isPresented: $replies) { replySheet }
        .largeSheet(isPresented: Binding(get: { conversion != nil }, set: { if !$0 { conversion = nil } })) {
            if let conversion, let detail {
                InquiryConversionSheet(detail: detail, input: conversion) { result in
                    self.conversion = nil
                    guard let result else { return }
                    created = result.bauakteId
                    Task {
                        await model.active?.sync?.run()
                        await load()
                    }
                }
            }
        }
        .navigationDestination(item: $created) { BauakteDetailView(bauakteId: $0) }
        .quickLookPreview($preview)
        .onChange(of: preview) { _, new in if new == nil { FilePreview.removeCopies() } }
        .toast($toast)
        .task { await load() }
        .refreshable { await load() }
    }

    // MARK: Teile

    /// Kopf: Nummer und Eingang, Name, Adresse; rechts anrufen. Darunter E-Mail, Route und Bauakte.
    private func header(_ item: Inquiry) -> some View {
        Section {
            HStack(spacing: Space.m) {
                VStack(alignment: .leading, spacing: 2) {
                    Text([item.number, item.calledAt.shortStamp].compactMap { $0 }.joined(separator: ", "))
                    Text(item.title).font(.title3.weight(.bold)).foregroundStyle(Theme.textPrimary)
                    if let name = Inquiry.text(item.callerName), name != item.title { Text(name) }
                    if let address = item.address { Text(address.replacingOccurrences(of: "\n", with: ", ")) }
                    InquiryBadge(item: item).padding(.top, Space.xs)
                }
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
                if let phone = Inquiry.text(item.callerPhone), let url = ContactLink.phone(phone) {
                    RoundAction(kind: .call) { openURL(url) }
                        .accessibilityLabel("\(item.title) anrufen")
                }
            }
            if let mail = Inquiry.text(item.callerEmail), let url = ContactLink.email(mail) {
                Button { openURL(url) } label: { rowLabel(mail, symbol: "envelope") }
                    .buttonStyle(.plain)
                    .accessibilityHint("E-Mail schreiben")
            }
            if let address = item.address, let url = URL(string: "https://maps.apple.com/")?.appending(queryItems: [
                URLQueryItem(name: "daddr", value: address.replacingOccurrences(of: "\n", with: ", ")),
            ]) {
                Button { openURL(url) } label: { rowLabel("Route öffnen", symbol: "location") }.buttonStyle(.plain)
            }
            if let bauakte = item.convertedBauakteId {
                Button { created = bauakte } label: { rowLabel("Bauakte \(item.convertedBauakteNumber ?? "öffnen")", symbol: "folder") }
                    .buttonStyle(.plain)
            }
        }
    }

    /// Interne Notizen, neueste zuerst.
    @ViewBuilder
    private func notes(_ detail: InquiryDetail) -> some View {
        let notes = Array(detail.history.filter(\.isNote).reversed())
        if canEdit || !notes.isEmpty {
            Section {
                if notes.isEmpty {
                    Text("Noch keine Notiz").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                ForEach(notes) { entry in
                    VStack(alignment: .leading, spacing: 2) {
                        Text(entry.text ?? "").font(Typo.subhead).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
                        Text([entry.userName, entry.at.shortStamp].compactMap { $0 }.joined(separator: ", ")).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .rowFill(Theme.hint, border: Theme.hintBorder)
                    .accessibilityElement(children: .combine)
                }
            } header: {
                HStack {
                    Text("Interne Notizen")
                    Spacer()
                    if canEdit {
                        headerButton("Notiz", symbol: "plus") { addsNote = true }
                            .accessibilityLabel("Interne Notiz hinzufügen")
                            .accessibilityIdentifier("addInquiryNote")
                    }
                }
            }
        }
    }

    private func history(_ detail: InquiryDetail) -> some View {
        Section {
            ForEach(detail.history.filter { !$0.isNote }) { InquiryEntryRow(entry: $0).freeRow() }
        } header: {
            HStack {
                Text("Verlauf")
                Spacer()
                if canEdit, detail.canReply {
                    headerButton("Antworten", symbol: "arrowshape.turn.up.left") { replies = true }
                        .accessibilityIdentifier("replyInquiryButton")
                }
            }
        } footer: {
            if canEdit, !detail.canReply { Text(detail.replyHint) }
        }
    }

    private func headerButton(_ title: String, symbol: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Label(title, systemImage: symbol)
                .labelStyle(TightLabelStyle())
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.accent)
                .frame(minWidth: Size.minTap, minHeight: 32, alignment: .trailing)
                .contentShape(Rectangle())
        }
    }

    private var replySheet: some View {
        NavigationStack {
            Form {
                Section {
                    PadTextInput(prompt: "Antwort an den Kunden", label: "Antwort", text: $text, lines: 6...16, dictation: true,
                                 identifier: "inquiryReplyField")
                } footer: {
                    Text(detail?.replyHint ?? "")
                }
            }
            .pageTitle("Antworten")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { replies = false } }
            }
            .saveBar("Senden", disabled: trimmed.isEmpty, busy: busy, id: "sendInquiryReply") {
                Task {
                    guard let detail else { return }
                    await send(detail)
                }
            }
        }
        .interactiveDismissDisabled(!trimmed.isEmpty)
    }

    private var noteSheet: some View {
        let value = noteText.trimmingCharacters(in: .whitespacesAndNewlines)
        return NavigationStack {
            Form {
                Section {
                    PadTextInput(prompt: "z. B. Rückruf am Montag vereinbart", label: "Notiz", text: $noteText, lines: 4...12, dictation: true,
                                 identifier: "inquiryNoteField")
                        .padding(.vertical, Space.xs)
                } footer: {
                    Text("Nur im Betrieb sichtbar, nicht für den Kunden.")
                }
            }
            .pageTitle("Interne Notiz")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { addsNote = false } }
            }
            .saveBar(disabled: busy || value.isEmpty, id: "saveInquiryViews") { Task { await saveNote(value) } }
        }
        .interactiveDismissDisabled(!value.isEmpty)
    }

    private func rowLabel(_ title: String, symbol: String, detail: String? = nil) -> some View {
        HStack(spacing: Space.m) {
            IconBadge(symbol: symbol, size: 36)
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary).multilineTextAlignment(.leading)
                if let detail { Text(detail).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Chevron()
        }
        .contentShape(Rectangle())
    }

    private func facts(_ detail: InquiryDetail) -> some View {
        let item = detail.inquiry
        var rows: [(label: String, value: String)] = []
        if let subject = Inquiry.text(item.subject) { rows.append(("Anliegen", subject)) }
        if let type = Inquiry.text(item.screedType) { rows.append(("Estrichart", type)) }
        if let area = item.area { rows.append(("Fläche", area)) }
        if let day = item.desiredStart {
            rows.append(("Wunschtermin", CalendarDay.date(day)?.formatted(.dateTime.day(.twoDigits).month(.twoDigits).year()) ?? day))
        }
        rows += detail.answers.map { (label: $0.label, value: $0.value) }
        rows.append(("Eingang", item.sourceTitle))
        if let name = item.handledByName { rows.append(("Zuständig", PersonName.short(name))) }
        return FactGrid(rows)
    }

    private func files(_ files: [InquiryFile]) -> some View {
        Section("Anhänge") {
            ForEach(files) { file in
                Button { Task { await open(file) } } label: {
                    rowLabel(file.name, symbol: file.isImage ? "photo" : "doc.text", detail: file.sizeBytes.formatted(.byteCount(style: .file)))
                }
                .buttonStyle(.plain)
                .accessibilityHint("Datei öffnen")
            }
        }
    }

    private func statusMenu(_ detail: InquiryDetail) -> some View {
        Menu {
            Section("Status ändern") {
                ForEach([InquiryStatus.open, .inProgress, .cancelled].filter { $0 != detail.inquiry.inquiryStatus }) { status in
                    Button(status.title) {
                        // Nur fragen, wenn der Kunde wirklich eine E-Mail bekäme.
                        if detail.notifiesCustomer, status != .open { asksStatus = status } else { Task { await setStatus(status, notify: false) } }
                    }
                }
            }
        } label: {
            Label { Text("Status ändern") } icon: { Image.moreVertical }
        }
        .disabled(busy)
        .accessibilityIdentifier("inquiryStatusMenu")
    }

    // MARK: Laden und Speichern

    private func load() async {
        guard let client = model.active?.client else { return }
        if let store = model.active?.sync?.store {
            let granted = await MyPermissions(store: store).load(using: client)
            canEdit = granted.contains(Inquiry.editPermission)
            canConvert = canEdit && granted.contains(Inquiry.convertPermission)
        }
        do throws(APIError) {
            detail = try await client.inquiry(inquiryId)
            error = nil
        } catch {
            if detail == nil { self.error = message(error) }
        }
    }

    private func send(_ current: InquiryDetail) async {
        guard let client = model.active?.client, !trimmed.isEmpty else { return }
        busy = true
        defer { busy = false }
        let value = String(trimmed.prefix(4000))
        do throws(APIError) {
            detail = try await client.answerInquiry(inquiryId, text: value, byMail: current.canMail)
            text = ""
            replies = false
            toast = .success("Antwort gesendet")
        } catch {
            toast = .error(message(error))
        }
    }

    /// Ohne Verbindung bleibt der Text erhalten und lässt sich danach erneut sichern.
    private func saveNote(_ value: String) async {
        guard let client = model.active?.client, !value.isEmpty else { return }
        busy = true
        defer { busy = false }
        do throws(APIError) {
            detail = try await client.addInquiryNote(inquiryId, text: String(value.prefix(4000)))
            noteText = ""
            toast = .success("Notiz gespeichert")
        } catch {
            toast = .error(message(error))
        }
        addsNote = false
    }

    private func setStatus(_ status: InquiryStatus, notify: Bool) async {
        guard let client = model.active?.client else { return }
        busy = true
        defer { busy = false }
        do throws(APIError) {
            detail = try await client.setInquiryStatus(inquiryId, status, notifyCustomer: notify)
            toast = .success("Status: \(status.title)")
        } catch {
            toast = .error(message(error))
        }
    }

    private func open(_ file: InquiryFile) async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            let data: Data = try await client.get(file.contentPath)
            let name = file.name as NSString
            preview = FilePreview.temporaryCopy(of: data, id: file.id, name: name.deletingPathExtension,
                                                pathExtension: name.pathExtension.isEmpty ? (file.isImage ? "jpg" : "pdf") : name.pathExtension)
            if preview == nil { toast = .error("Die Datei lässt sich gerade nicht öffnen.") }
        } catch {
            toast = .error(message(error))
        }
    }

    private func message(_ error: APIError) -> String {
        error == .offline ? "Keine Verbindung. Anfragen sind nur online verfügbar." : (error.serverMessage ?? error.message)
    }
}

private struct InquiryEntryRow: View {
    let entry: InquiryEntry

    private var author: String {
        if entry.isFromCustomer { return "Kunde" }
        return entry.userName ?? "Betrieb"
    }

    var body: some View {
        if entry.isMessage {
            let own = !entry.isFromCustomer
            VStack(alignment: own ? .trailing : .leading, spacing: 4) {
                Text(author).font(Typo.labelStrong).foregroundStyle(Theme.textSecondary)
                Text(entry.text ?? "")
                    .font(Typo.body)
                    .padding(.horizontal, Space.m).padding(.vertical, Space.s + 2)
                    .foregroundStyle(own ? Theme.onAccent : Theme.textPrimary)
                    .background(own ? Theme.accentFill : Theme.surface,
                                in: RoundedRectangle(cornerRadius: 18, style: .continuous))
                Text(entry.at.shortStamp).font(.caption2).foregroundStyle(Theme.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: own ? .trailing : .leading)
            .padding(own ? .leading : .trailing, 48)
            .accessibilityElement(children: .combine)
        } else {
            Text("\(entry.eventText), \(entry.at.shortStamp)")
                .font(.caption)
                .foregroundStyle(Theme.textSecondary)
                .frame(maxWidth: .infinity)
                .multilineTextAlignment(.center)
        }
    }
}

/// „Bauakte anlegen“ aus einer Anfrage: nur das Nötigste prüfen, Fehlendes ergänzen. Alle übrigen Angaben übernimmt der Server.
private struct InquiryConversionSheet: View {
    let detail: InquiryDetail
    @State var input: InquiryConversion
    /// `nil` = abgebrochen.
    let onFinish: (InquiryConversionResult?) -> Void

    @Environment(AppModel.self) private var model
    @State private var match: Contact?
    @State private var usesMatch = true
    @State private var busy = false
    @State private var error: String?

    /// Was in der Anfrage fehlt, steht als eigener Abschnitt; Bekanntes muss niemand noch einmal ansehen.
    private var asksContact: Bool {
        [detail.inquiry.callerName, detail.inquiry.callerPhone, detail.inquiry.callerEmail].contains { Inquiry.text($0) == nil }
    }

    var body: some View {
        NavigationStack {
            Form {
                if let error { Section { Callout(tone: .danger, message: error) }.freeCardRow() }
                Section("Bauvorhaben") {
                    field("Bezeichnung", text: $input.title, id: "conversionTitle")
                    FieldBox("Stand") {
                        SegmentPicker("Stand", selection: $input.status) {
                            Text("Beauftragt").tag("planned")
                            Text("Noch kein Auftrag").tag("inquiry")
                        }
                    }
                }
                Section("Baustellenadresse") {
                    field("Straße und Hausnummer", text: $input.siteStreet, id: "conversionStreet")
                    field("Postleitzahl", text: $input.sitePostalCode, id: "conversionPostalCode").keyboardType(.numberPad)
                    field("Ort", text: $input.siteCity, id: "conversionCity")
                }
                if asksContact { contactFields }
                Section {
                    if let match {
                        Toggle(isOn: $usesMatch) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("Vorhandener Kunde").font(Typo.subheadStrong)
                                Text([match.name, match.city].compactMap { $0 }.joined(separator: ", ")).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                            }
                        }
                        .accessibilityIdentifier("conversionMatch")
                    }
                    if !detail.files.isEmpty {
                        Toggle(detail.files.count == 1 ? "Datei übernehmen" : "\(detail.files.count) Dateien übernehmen", isOn: $input.copyFiles)
                    }
                    if detail.notifiesCustomer {
                        Toggle("Kunden per E-Mail benachrichtigen", isOn: $input.notifyCustomer)
                    }
                } header: {
                    Text("Übernehmen")
                } footer: {
                    Text(input.customerId == nil && !(match != nil && usesMatch)
                         ? "\(detail.inquiry.title) wird als neuer Kunde angelegt. Alle weiteren Angaben stehen danach in der Bauakte."
                         : "Alle weiteren Angaben stehen danach in der Bauakte.")
                }
            }
            .pageTitle("Bauakte anlegen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { onFinish(nil) } }
            }
            .saveBar("Bauakte anlegen", disabled: !input.isValid, busy: busy, id: "saveConversion") { Task { await save() } }
            .task { await findCustomer() }
        }
        .interactiveDismissDisabled(busy)
    }

    private var contactFields: some View {
        Section("Diese Angaben fehlen noch") {
            if Inquiry.text(detail.inquiry.callerName) == nil { field("Ansprechpartner", text: $input.callerName, id: "conversionName") }
            if Inquiry.text(detail.inquiry.callerPhone) == nil {
                field("Telefon", text: $input.phone, id: "conversionPhone").keyboardType(.phonePad)
            }
            if Inquiry.text(detail.inquiry.callerEmail) == nil {
                field("E-Mail", text: $input.email, id: "conversionEmail").keyboardType(.emailAddress).textInputAutocapitalization(.never)
            }
        }
    }

    private func field(_ title: String, text: Binding<String>, id: String) -> some View {
        FieldBox(title) {
            PadTextInput(prompt: "", label: title, text: text, lines: 1...2, dictation: false, identifier: id)
        }
    }

    /// Kunde mit gleicher Telefonnummer, E-Mail-Adresse oder gleichem Namen, damit niemand doppelt angelegt wird.
    private func findCustomer() async {
        guard input.customerId == nil, let client = model.active?.client else { return }
        let found = (try? await client.searchContacts(detail.inquiry.title)) ?? []
        match = found.first { detail.inquiry.matches($0) }
    }

    private func save() async {
        guard let client = model.active?.client else { return }
        busy = true
        defer { busy = false }
        var value = input
        if value.customerId == nil, usesMatch { value.customerId = match?.id }
        do throws(APIError) {
            onFinish(try await client.convertInquiry(detail.inquiry.id, value))
        } catch {
            self.error = error == .offline ? "Keine Verbindung. Die Bauakte lässt sich nur online anlegen." : (error.serverMessage ?? error.message)
        }
    }
}
