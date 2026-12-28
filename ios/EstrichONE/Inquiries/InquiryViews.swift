import EstrichCore
import QuickLook
import SwiftUI

/// Mehr › Anfragen: Kundenanfragen aus Webformular, Telefon und E-Mail. Wartende Kunden stehen oben.
struct InquiryListView: View {
    /// iPad: gewählte Anfrage steht rechts neben der Liste statt als nächste Seite.
    var target: Binding<UUID?>?
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var openOnly = true
    @State private var search = ""
    @State private var items: [Inquiry] = []
    @State private var loaded = false
    @State private var error: String?
    @State private var opened: UUID?

    private var visible: [Inquiry] { Inquiry.sorted(items, search: search) }

    var body: some View {
        List {
            Section {
                Picker("Anzeige", selection: $openOnly) {
                    Text("Offen").tag(true)
                    Text("Alle").tag(false)
                }
                .pickerStyle(.segmented)
                .accessibilityIdentifier("inquiryFilter")
            }
            .listRowInsets(EdgeInsets())
            .listRowBackground(Color.clear)
            Section {
                if let error, items.isEmpty {
                    EmptyStateView(symbol: "wifi.slash", title: "Nicht verfügbar", message: error)
                } else if loaded, visible.isEmpty {
                    if search.isEmpty {
                        EmptyStateView(symbol: "envelope.open", title: openOnly ? "Keine offenen Anfragen" : "Keine Anfragen",
                                       message: "Anfragen aus Webformular, Telefon und E-Mail stehen hier.")
                    } else {
                        EmptyStateView(symbol: "magnifyingglass", title: "Nichts gefunden", message: "Bitte einen anderen Suchbegriff eingeben.")
                    }
                }
                ForEach(visible) { item in
                    Button { opened = item.id } label: { InquiryRow(item: item) }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("inquiryRow")
                        .selectedRow(target?.wrappedValue == item.id)
                }
            }
        }
        .overlay { if !loaded { ListSkeleton() } }
        .searchable(text: $search, prompt: "Name, Ort oder Nummer")
        .pageTitle("Anfragen")
        .navigationDestination(item: target == nil ? $opened : .constant(nil)) { InquiryDetailView(inquiryId: $0) }
        .onChange(of: opened) { _, new in
            guard let target, let new else { return }
            target.wrappedValue = new
            opened = nil
        }
        .task(id: "\(openOnly)|\(opened == nil)|\(target?.wrappedValue?.uuidString ?? "")") { if opened == nil { await load() } }
        .refreshable { await load() }
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            items = try await client.inquiries(openOnly: openOnly)
            error = nil
            if shotScene == "anfrage-detail", !loaded { opened = visible.first?.id }
        } catch {
            self.error = error == .offline ? "Anfragen sind nur mit Verbindung zum Server verfügbar." : (error.serverMessage ?? error.message)
        }
        loaded = true
    }
}

private struct InquiryRow: View {
    let item: Inquiry

    var body: some View {
        HStack(alignment: .top, spacing: Space.s) {
            StatusDot(color: item.awaitingReply ? Theme.accent : .clear, size: 9)
                .padding(.top, 6)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: Space.xs) {
                HStack(alignment: .firstTextBaseline) {
                    Text(item.title)
                        .font(item.awaitingReply ? Typo.bodyStrong : Typo.body)
                        .foregroundStyle(Theme.textPrimary)
                        .lineLimit(2)
                    Spacer(minLength: Space.s)
                    Text(item.calledAt.formatted(.relative(presentation: .named)))
                        .font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(1)
                }
                if !item.summary.isEmpty {
                    Text(item.summary).font(Typo.subhead).foregroundStyle(Theme.textSecondary).lineLimit(2)
                }
                InquiryChips(item: item)
            }
            Chevron().padding(.top, 6)
        }
        .padding(.vertical, Space.xxs)
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

private struct InquiryChips: View {
    let item: Inquiry

    private var tone: Chip.Tone {
        switch item.inquiryStatus {
        case .open: .accent
        case .inProgress: .warning
        case .converted: .success
        case .cancelled: .neutral
        }
    }

    var body: some View {
        HStack(spacing: Space.s) {
            Chip(text: item.inquiryStatus.title, tone: tone)
            if item.awaitingReply { Chip(text: "Wartet auf Antwort", symbol: "bubble.left", tone: .danger) }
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
    @State private var preview: URL?
    @State private var toast: BannerMessage?

    private var trimmed: String { text.trimmingCharacters(in: .whitespacesAndNewlines) }

    var body: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Space.m) {
                if let detail {
                    header(detail.inquiry)
                    notes(detail)
                    facts(detail)
                    if let message = detail.inquiry.notes?.trimmingCharacters(in: .whitespacesAndNewlines), !message.isEmpty {
                        Card(spacing: Space.s) {
                            Text("Nachricht").font(Typo.labelStrong).foregroundStyle(Theme.textSecondary)
                            Text(message).font(Typo.body).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    if !detail.files.isEmpty { files(detail.files) }
                    Text("Verlauf").font(Typo.section).foregroundStyle(Theme.textPrimary)
                    ForEach(detail.history.filter { !$0.isNote }) { InquiryEntryRow(entry: $0) }
                    if canEdit, !detail.canReply {
                        Text(detail.replyHint).font(Typo.meta).foregroundStyle(Theme.textSecondary).fixedSize(horizontal: false, vertical: true)
                    }
                } else if let error {
                    EmptyStateView(symbol: "wifi.slash", title: "Nicht verfügbar", message: error)
                } else {
                    ProgressView().frame(maxWidth: .infinity).padding(.top, Space.xxl)
                }
            }
            .padding(Space.l)
            .readableWidth(760)
        }
        .background(Theme.canvas)
        .scrollDismissesKeyboard(.interactively)
        .safeAreaInset(edge: .bottom) {
            if canEdit, let detail, detail.canReply { composer(detail) }
        }
        .pageTitle(detail?.inquiry.number ?? "Anfrage")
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
        .sheet(isPresented: $addsNote) { noteSheet }
        .quickLookPreview($preview)
        .onChange(of: preview) { _, new in if new == nil { FilePreview.removeCopies() } }
        .toast($toast)
        .task { await load() }
        .refreshable { await load() }
    }

    // MARK: Teile

    private func header(_ item: Inquiry) -> some View {
        Card(spacing: Space.s) {
            InquiryChips(item: item)
            Text(item.title).font(Typo.section).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
            if let name = item.callerName, !name.isEmpty, name != item.title {
                Text(name).font(Typo.body).foregroundStyle(Theme.textPrimary)
            }
            if let subject = item.subject, !subject.isEmpty {
                Text(subject).font(Typo.body).foregroundStyle(Theme.textSecondary).fixedSize(horizontal: false, vertical: true)
            }
            if let phone = item.callerPhone, let url = ContactLink.phone(phone) {
                linkRow(phone, kind: .call, hint: "Anrufen", url: url)
            }
            if let mail = item.callerEmail, let url = ContactLink.email(mail) {
                linkRow(mail, kind: .mail, hint: "E-Mail schreiben", url: url)
            }
            if let address = item.address, let url = URL(string: "https://maps.apple.com/")?.appending(queryItems: [
                URLQueryItem(name: "daddr", value: address.replacingOccurrences(of: "\n", with: ", ")),
            ]) {
                linkRow(address, kind: .route, hint: "Route öffnen", url: url)
            }
            if let bauakte = item.convertedBauakteId {
                NavigationLink {
                    BauakteDetailView(bauakteId: bauakte)
                } label: {
                    rowLabel("Bauakte \(item.convertedBauakteNumber ?? "öffnen")", symbol: "folder")
                }
                .buttonStyle(.plain)
            }
        }
    }

    /// Interne Notizen direkt unter dem Kontakt, neueste zuerst.
    @ViewBuilder
    private func notes(_ detail: InquiryDetail) -> some View {
        let notes = Array(detail.history.filter(\.isNote).reversed())
        if canEdit || !notes.isEmpty {
            Card(spacing: Space.s) {
                HStack {
                    Text("Interne Notizen").font(Typo.labelStrong).foregroundStyle(Theme.textSecondary)
                    Spacer(minLength: Space.s)
                    if canEdit {
                        Button("Notiz", systemImage: "plus") { addsNote = true }
                            .font(Typo.subheadStrong)
                            .buttonStyle(.borderless)
                            .frame(minHeight: 44)
                            .accessibilityLabel("Interne Notiz hinzufügen")
                            .accessibilityIdentifier("addInquiryNote")
                    }
                }
                if notes.isEmpty {
                    Text("Noch keine Notiz.").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                ForEach(notes) { entry in
                    VStack(alignment: .leading, spacing: 2) {
                        Text(entry.text ?? "").font(Typo.body).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
                        Text([entry.userName, entry.at.shortStamp].compactMap { $0 }.joined(separator: ", ")).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                    }
                    .padding(Space.m)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Theme.warningSoft, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    .accessibilityElement(children: .combine)
                }
            }
        }
    }

    private var noteSheet: some View {
        let value = noteText.trimmingCharacters(in: .whitespacesAndNewlines)
        return NavigationStack {
            Form {
                Section {
                    TextField("Notiz", text: $noteText, axis: .vertical)
                        .lineLimit(4...12)
                        .accessibilityIdentifier("inquiryNoteField")
                } footer: {
                    Text("Nur im Betrieb sichtbar, nicht für den Kunden.")
                }
            }
            .navigationTitle("Interne Notiz")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { addsNote = false } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await saveNote(value) } }.disabled(busy || value.isEmpty)
                }
            }
        }
        .presentationDetents([.medium, .large])
        .interactiveDismissDisabled(!value.isEmpty)
    }

    /// Angabe mit rundem Knopf rechts wie bei den Kontakten der Bauakte; die ganze Zeile ist antippbar.
    private func linkRow(_ title: String, kind: RoundAction.Kind, hint: String, url: URL) -> some View {
        Button { openURL(url) } label: {
            HStack(spacing: Space.m) {
                Text(title).font(Typo.body).foregroundStyle(Theme.textPrimary).multilineTextAlignment(.leading)
                Spacer(minLength: 0)
                Image(systemName: kind.symbol)
                    .font(.body.weight(SymbolWeight.control))
                    .foregroundStyle(kind.ink)
                    .frame(width: Size.minTap, height: Size.minTap)
                    .background(kind.fill, in: Circle())
                    .accessibilityHidden(true)
            }
            .contentShape(Rectangle())
        }
            .buttonStyle(.plain)
            .accessibilityHint(hint)
    }

    private func rowLabel(_ title: String, symbol: String) -> some View {
        HStack(spacing: Space.m) {
            Image(systemName: symbol).foregroundStyle(Theme.accent).frame(width: 24).accessibilityHidden(true)
            Text(title).font(Typo.body).foregroundStyle(Theme.textPrimary).multilineTextAlignment(.leading)
            Spacer(minLength: 0)
            Chevron()
        }
        .frame(minHeight: 44)
        .contentShape(Rectangle())
    }

    private func facts(_ detail: InquiryDetail) -> some View {
        let item = detail.inquiry
        var rows: [(label: String, value: String)] = []
        if let area = item.area { rows.append(("Fläche", area)) }
        if let type = item.screedType, !type.isEmpty { rows.append(("Estrichart", type)) }
        if let day = item.desiredStart {
            rows.append(("Wunschtermin", CalendarDay.date(day)?.formatted(.dateTime.day(.twoDigits).month(.twoDigits).year()) ?? day))
        }
        rows += detail.answers.map { (label: $0.label, value: $0.value) }
        rows.append(("Eingang", item.sourceTitle))
        if let name = item.handledByName { rows.append(("Zuständig", name)) }
        return Card(spacing: Space.m) {
            // Beschriftung über dem Wert: lange Antworten brechen ruhig um. Eigene Felder dürfen gleich heißen, daher nach Position.
            ForEach(rows.indices, id: \.self) { index in
                VStack(alignment: .leading, spacing: 2) {
                    Text(rows[index].label).font(Typo.label).foregroundStyle(Theme.textSecondary)
                    Text(rows[index].value).font(Typo.body).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
                }
                .accessibilityElement(children: .combine)
            }
        }
    }

    private func files(_ files: [InquiryFile]) -> some View {
        Card(spacing: Space.xs) {
            Text("Dateien").font(Typo.labelStrong).foregroundStyle(Theme.textSecondary)
            ForEach(files) { file in
                Button { Task { await open(file) } } label: { rowLabel(file.name, symbol: file.isImage ? "photo" : "doc") }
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
            Label("Status ändern", systemImage: "ellipsis.circle")
        }
        .disabled(busy)
        .accessibilityIdentifier("inquiryStatusMenu")
    }

    private func composer(_ detail: InquiryDetail) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            Text(detail.replyHint).font(Typo.meta).foregroundStyle(Theme.textSecondary).fixedSize(horizontal: false, vertical: true)
            HStack(alignment: .bottom, spacing: Space.s) {
                TextField("Antwort an den Kunden", text: $text, axis: .vertical)
                    .lineLimit(1...6)
                    .padding(.horizontal, Space.m).padding(.vertical, Space.s + 2)
                    .background(Theme.surface, in: RoundedRectangle(cornerRadius: 20, style: .continuous))
                    .accessibilityIdentifier("inquiryReplyField")
                Button { Task { await send(detail) } } label: {
                    if busy { ProgressView().frame(width: 44, height: 44) } else {
                        Image(systemName: "arrow.up.circle.fill").font(.system(size: 32)).frame(width: 44, height: 44)
                    }
                }
                .disabled(busy || trimmed.isEmpty)
                .accessibilityLabel("Antwort senden")
                .accessibilityIdentifier("sendInquiryReply")
            }
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.s)
        .background(.bar)
    }

    // MARK: Laden und Speichern

    private func load() async {
        guard let client = model.active?.client else { return }
        if let store = model.active?.sync?.store {
            canEdit = await MyPermissions(store: store).load(using: client).contains(Inquiry.editPermission)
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
