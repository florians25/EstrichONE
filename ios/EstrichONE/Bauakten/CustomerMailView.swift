import EstrichCore
import SwiftUI

/// Auslöser für das Blatt „Per E-Mail senden“: optional mit vorgewähltem Anhang (`file:{id}` oder `report:…`).
struct CustomerMailTarget: Identifiable, Equatable {
    let attachment: String?
    var id: String { attachment ?? "-" }
}

/// Protokoll oder Dokument der Bauakte per E-Mail an Kunden und Beteiligte senden. Empfänger, Vorlagen und Anhänge kommen
/// vom Server (gleicher Endpunkt wie im Web); der Versand läuft über das eingerichtete Firmenkonto mit Signatur und
/// erscheint im Verlauf der Bauakte. Nur mit Verbindung zum Server.
struct CustomerMailView: View {
    let bauakteId: UUID
    var attachment: String?
    /// Bestätigung für die Meldung in der Bauakte.
    let onSent: (String) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @State private var compose: CustomerMailCompose?
    @State private var draft: CustomerMailDraft?
    @State private var loadError: String?
    @State private var sendError: String?
    @State private var sending = false

    static let offlineText = "Der Versand per E-Mail ist nur mit Verbindung zum Server möglich. Bitte Netzverbindung prüfen und erneut versuchen."

    var body: some View {
        NavigationStack {
            content
                .navigationTitle("Per E-Mail senden")
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
                    if let compose, compose.configured, draft != nil {
                        ToolbarItem(placement: .confirmationAction) {
                            if sending {
                                ProgressView()
                            } else {
                                Button("Senden") { Task { await send(compose) } }
                                    .disabled(draft?.problem(options: compose.recipients) != nil)
                                    .accessibilityIdentifier("customerMailSend")
                            }
                        }
                    }
                }
        }
        .task { if compose == nil { await load() } }
    }

    @ViewBuilder
    private var content: some View {
        if let loadError {
            ContentUnavailableView {
                Label("Keine Verbindung", systemImage: "wifi.slash")
            } description: {
                Text(loadError)
            } actions: {
                Button("Erneut versuchen") { Task { await load() } }
                    .buttonStyle(.borderedProminent).tint(Theme.accentFill)
            }
        } else if let compose, !compose.configured {
            ContentUnavailableView {
                Label("E-Mail nicht eingerichtet", systemImage: "envelope.badge.shield.half.filled")
            } description: {
                Text(compose.hint ?? "Für den Versand muss im Web unter Verwaltung, E-Mail ein Konto eingerichtet sein.")
            }
        } else if let compose, draft != nil {
            form(compose)
        } else {
            ProgressView("Wird geladen …")
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
    }

    private func form(_ compose: CustomerMailCompose) -> some View {
        Form {
            if let sendError {
                Section {
                    Label(sendError, systemImage: "exclamationmark.triangle.fill")
                        .foregroundStyle(Theme.danger)
                }
            }
            if let senders = compose.senders, !senders.isEmpty {
                Section {
                    if senders.count > 1 {
                        Picker("Senden als", selection: binding(\.senderAddress)) {
                            ForEach(senders) { Text($0.label).tag(Optional($0.address)) }
                        }
                        .accessibilityIdentifier("customerMailSender")
                    } else if let only = senders.first {
                        LabeledContent("Absender", value: only.label)
                    }
                } header: {
                    Text("Absender")
                } footer: {
                    if let chosen = draft?.sender(in: compose) {
                        Text("Antworten gehen an: \(chosen.replyTo.isEmpty ? chosen.address : chosen.replyTo)")
                    }
                }
            }
            Section {
                ForEach(compose.recipients) { recipient in
                    let chosen = draft?.selected.contains(recipient.id) == true
                    Button {
                        if chosen { draft?.selected.remove(recipient.id) } else { draft?.selected.insert(recipient.id) }
                    } label: {
                        HStack(spacing: Space.m) {
                            Image(systemName: chosen ? "checkmark.circle.fill" : "circle")
                                .foregroundStyle(chosen ? Theme.accent : Color.secondary)
                                .imageScale(.large)
                            VStack(alignment: .leading, spacing: 2) {
                                Text(recipient.name.isEmpty ? recipient.address : recipient.name)
                                    .foregroundStyle(Color.primary)
                                Text(recipient.name.isEmpty ? recipient.source : "\(recipient.address), \(recipient.source)")
                                    .font(.footnote)
                                    .foregroundStyle(Color.secondary)
                            }
                        }
                    }
                    .accessibilityAddTraits(chosen ? .isSelected : [])
                }
                TextField("Weitere Adressen", text: binding(\.extra), axis: .vertical)
                    .keyboardType(.emailAddress)
                    .textContentType(.emailAddress)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .accessibilityIdentifier("customerMailExtra")
            } header: {
                Text("Empfänger")
            } footer: {
                if compose.recipients.isEmpty {
                    Text("Für Kunde und Beteiligte ist keine E-Mail-Adresse hinterlegt. Weitere Adressen durch Komma trennen.")
                } else {
                    Text("Weitere Adressen durch Komma trennen.")
                }
            }

            Section("Nachricht") {
                if compose.templates.count > 1 {
                    Picker("Vorlage", selection: Binding(
                        get: { draft?.templateKey ?? "" },
                        set: { key in if let template = compose.templates.first(where: { $0.key == key }) { draft?.apply(template) } })) {
                        ForEach(compose.templates) { Text($0.name).tag($0.key) }
                    }
                }
                TextField("Betreff", text: binding(\.subject))
                    .accessibilityIdentifier("customerMailSubject")
                TextEditor(text: binding(\.body))
                    .frame(minHeight: 180)
                    .accessibilityLabel("Text")
                    .accessibilityIdentifier("customerMailBody")
            }

            if !compose.attachments.isEmpty {
                ForEach(groups(compose.attachments)) { group in
                    Section(group.name) {
                        ForEach(group.items) { item in
                            Toggle(isOn: Binding(
                                get: { draft?.attachments.contains(item.key) == true },
                                set: { on in if on { draft?.attachments.insert(item.key) } else { draft?.attachments.remove(item.key) } })) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(item.name)
                                    if let size = item.sizeBytes {
                                        Text(ByteCountFormatter.string(fromByteCount: size, countStyle: .file))
                                            .font(.footnote)
                                            .foregroundStyle(Color.secondary)
                                    }
                                }
                            }
                        }
                    }
                }
            }

            Section {
                if let me = compose.userEmail {
                    Toggle(isOn: binding(\.copyToMe)) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text("Kopie an mich")
                            Text(me).font(.footnote).foregroundStyle(Color.secondary)
                        }
                    }
                }
            } footer: {
                Text("Die Signatur wird beim Senden angefügt. Die E-Mail erscheint im Verlauf der Bauakte.")
            }
        }
    }

    private func binding<Value>(_ path: WritableKeyPath<CustomerMailDraft, Value>) -> Binding<Value> where Value: Equatable {
        Binding(get: { draft![keyPath: path] }, set: { draft?[keyPath: path] = $0 })
    }

    private struct AttachmentGroup: Identifiable {
        let name: String
        let items: [CustomerMailAttachmentOption]
        var id: String { name }
    }

    /// Anhänge in der Reihenfolge des Servers, gruppiert (z. B. „Neu erzeugen“, „Protokolle“, „Pläne“).
    private func groups(_ items: [CustomerMailAttachmentOption]) -> [AttachmentGroup] {
        var order: [String] = []
        var map: [String: [CustomerMailAttachmentOption]] = [:]
        for item in items {
            if map[item.group] == nil { order.append(item.group) }
            map[item.group, default: []].append(item)
        }
        return order.map { AttachmentGroup(name: $0, items: map[$0] ?? []) }
    }

    private func load() async {
        loadError = nil
        guard let client = model.active?.client else {
            loadError = Self.offlineText
            return
        }
        do {
            let loaded = try await client.customerMailCompose(bauakteId: bauakteId)
            compose = loaded
            draft = CustomerMailDraft(compose: loaded, attachment: attachment)
        } catch {
            loadError = error == .offline ? Self.offlineText : error.message
        }
    }

    private func send(_ compose: CustomerMailCompose) async {
        guard let draft, let client = model.active?.client else {
            sendError = Self.offlineText
            return
        }
        if let problem = draft.problem(options: compose.recipients) {
            sendError = problem
            return
        }
        sending = true
        defer { sending = false }
        sendError = nil
        do {
            let request = draft.request(options: compose.recipients, attachmentOrder: compose.attachments)
            let response = try await client.sendCustomerMail(bauakteId: bauakteId, request)
            guard response.outcome == "queued" else {
                sendError = response.message ?? "Die E-Mail konnte nicht gesendet werden."
                return
            }
            let count = request.to.count
            onSent(count == 1 ? "E-Mail an \(request.to[0].address) wird gesendet." : "E-Mail an \(count) Empfänger wird gesendet.")
            dismiss()
        } catch {
            sendError = error == .offline ? Self.offlineText : error.message
        }
    }
}
