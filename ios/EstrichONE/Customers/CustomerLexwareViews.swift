import EstrichCore
import SwiftUI

/// Lexware-Angaben eines Kunden: Stand der Anbindung, Verknüpfung, Abgleich und Belege. Lädt online und hält den Stand
/// im verschlüsselten Speicher vor; ohne Verbindung bleibt der zuletzt geladene Stand mit Hinweis sichtbar.
@MainActor
@Observable
final class CustomerLexwareLoader {
    private(set) var snapshot: CustomerLexwareSnapshot?
    /// Ohne Verbindung: Es wird der zwischengespeicherte Stand gezeigt.
    private(set) var offline = false
    /// Anbindung eingerichtet (`nil` = noch nie geladen).
    private(set) var configured: Bool?
    private(set) var loading = false
    private(set) var vouchersError: String?
    /// Laufende Aktion („sync“, „retry“, „unlink“) bzw. ID des Belegs, dessen PDF lädt.
    var working: String?
    /// Meldung nach einer Aktion; erscheint als Hinweis an der ersten Zeile des Abschnitts.
    var message: String?
    private var contactId: UUID?

    var state: CustomerLexware? { snapshot?.state }
    var vouchers: [LexwareCustomerVoucher] { snapshot?.vouchers?.vouchers ?? [] }

    func load(_ account: ActiveAccount?, contactId: UUID, refresh: Bool = false) async {
        guard let account else { return }
        let cache = account.sync.map { CustomerLexwareCache(store: $0.store) }
        if self.contactId != contactId {
            self.contactId = contactId
            snapshot = await cache?.load(contactId)
            offline = false
            vouchersError = nil
        }
        if configured == nil { configured = await cache?.configured() }
        loading = true
        defer { loading = false }
        do throws(APIError) {
            let status = try await account.client.lexwareStatus()
            // Modul aus oder Anbindung nicht eingerichtet: nichts anzeigen (wie im Web).
            let usable = status.enabled && status.configured
            configured = usable
            await cache?.setConfigured(usable)
            guard usable else { return }
        } catch {
            if error == .offline {
                offline = true
            } else {
                // Älterer Server ohne Lexware Office: Abschnitt bleibt aus.
                configured = false
            }
            return
        }
        let state: CustomerLexware
        do throws(APIError) {
            state = try await account.client.customerLexware(contactId)
        } catch {
            offline = error == .offline
            if !offline, snapshot == nil { message = error.message }
            return
        }
        offline = false
        var vouchers: CustomerLexwareVouchers?
        vouchersError = nil
        if state.link != nil {
            do throws(APIError) {
                vouchers = try await account.client.customerLexwareVouchers(contactId, refresh: refresh)
            } catch {
                vouchersError = error == .offline ? CustomerLexwarePresentation.unavailable : error.message
            }
        }
        apply(state, vouchers: vouchers, cache: cache, contactId: contactId)
    }

    private func apply(_ state: CustomerLexware, vouchers: CustomerLexwareVouchers?, cache: CustomerLexwareCache?, contactId: UUID) {
        let fresh = CustomerLexwareSnapshot(state: state, vouchers: vouchers, savedAt: APIDate.format(Date()))
        snapshot = fresh
        Task { await cache?.save(fresh, for: contactId) }
    }

    /// Aktionen wie im Web (Recht „Belege zuordnen“, der Server prüft selbst).
    enum Action: String {
        case sync, retry, unlink

        var success: String {
            switch self {
            case .sync: "Mit Lexware Office abgeglichen."
            case .retry: "Die Anlage in Lexware Office wurde erneut angestoßen."
            case .unlink: "Verknüpfung gelöst."
            }
        }
    }

    /// Aktion auf dem Server ausführen, danach abgleichen und neu laden.
    func run(_ action: Action, _ account: ActiveAccount?, contactId: UUID) async {
        guard let account else { return }
        working = action.rawValue
        defer { working = nil }
        do throws(APIError) {
            switch action {
            case .sync: _ = try await account.client.runCustomerLexwareSync(contactId)
            case .retry: _ = try await account.client.retryCustomerLexwareCreation(contactId)
            case .unlink: try await account.client.unlinkCustomerLexware(contactId)
            }
            message = action.success
        } catch {
            message = error == .offline ? CustomerLexwarePresentation.offlineAction : error.message
            return
        }
        // Der Abgleich kann Angaben des Kunden geändert haben: lokal abgleichen, dann die Lexware-Angaben neu laden.
        await account.sync?.run()
        await load(account, contactId: contactId)
    }
}

/// Lexware Office auf der Kundenkarte (wie die Kundenseite im Web): Verknüpfung mit Kontakt und Kundennummer in Lexware
/// Office, Abgleich und Änderungsabgleich mit Hinweisen, Anlage in Lexware Office, Abweichungen und die Belege des Kontakts.
/// Aktionen wie im Web nur mit dem Recht „Belege zuordnen“: Jetzt abgleichen, Anlage erneut versuchen, Verknüpfung lösen.
/// Abweichungen entscheiden und verknüpfen geht in der Weboberfläche. Ohne eingerichtete Anbindung erscheint nichts.
struct CustomerLexwareSections: View {
    let contactId: UUID
    let loader: CustomerLexwareLoader
    /// Recht „Beleg-PDF öffnen“.
    let canOpenPdf: Bool
    /// Beleg-PDF; die Vorschau hängt an der Liste der Kundenkarte, nicht an den Abschnitten.
    @Binding var pdfURL: URL?

    @Environment(AppModel.self) private var model
    @Environment(\.openURL) private var openURL
    @State private var unlinking = false

    var body: some View {
        if loader.configured != false {
            if let data = loader.state {
                statusSection(data)
                if let deviations = data.sync?.deviations, data.link != nil, !deviations.isEmpty {
                    Section {
                        ForEach(deviations, id: \.field) { deviation in
                            VStack(alignment: .leading, spacing: 4) {
                                Text(deviation.label ?? deviation.field).font(.subheadline.weight(.semibold))
                                valueLine("EstrichONE", deviation.estrichOne)
                                valueLine("Lexware Office", deviation.lexware)
                            }
                            .padding(.vertical, 2)
                            .accessibilityElement(children: .combine)
                        }
                    } header: {
                        Text("Abweichungen zu Lexware Office")
                    } footer: {
                        Text(CustomerLexwarePresentation.deviationsHint)
                    }
                }
                if data.link != nil {
                    vouchersSection
                }
            } else if loader.loading {
                Section(CustomerLexwarePresentation.title) {
                    HStack(spacing: 12) {
                        ProgressView()
                        Text("Angaben aus Lexware Office werden geladen").foregroundStyle(Color.secondary)
                    }
                }
            } else if loader.offline {
                Section(CustomerLexwarePresentation.title) {
                    Text(CustomerLexwarePresentation.unavailable).font(.footnote).foregroundStyle(Color.secondary)
                }
            } else if let message = loader.message {
                // Laden fehlgeschlagen und noch kein Stand auf dem Gerät: Meldung des Servers statt eines leeren Abschnitts.
                Section(CustomerLexwarePresentation.title) {
                    Text(message).font(.footnote).foregroundStyle(Color.secondary)
                }
            }
        }
    }

    @ViewBuilder
    private func statusSection(_ data: CustomerLexware) -> some View {
        let link = data.linkStatus
        Section {
            LabeledContent("Verknüpfung") {
                Text(link.text).foregroundStyle(link.tone.color)
            }
            .id("customerLexware")
            .accessibilityIdentifier("customerLexwareLink")
            // Meldungen hängen an dieser einen Zeile: am Abschnitt würden sie je Zeile wiederholt und sofort geschlossen.
            .alert(CustomerLexwarePresentation.title, isPresented: Binding(get: { loader.message != nil }, set: { if !$0 { loader.message = nil } })) {
                Button("OK", role: .cancel) {}
            } message: {
                Text(loader.message ?? "")
            }
            if let contact = data.link {
                LabeledContent("Kontakt in Lexware", value: contact.name ?? "Lexware-Kontakt")
                LabeledContent("Kundennummer in Lexware", value: contact.number ?? "ohne Kundennummer")
                    .accessibilityIdentifier("customerLexwareNumber")
                LabeledContent("Herkunft", value: CustomerLexwarePresentation.originText(contact.origin))
                let since = Lexware.date(contact.linkedAt)
                if !since.isEmpty {
                    LabeledContent("Verknüpft seit", value: since)
                }
            }
            stateRow("Abgleich", CustomerLexwarePresentation.syncSwitch(syncEnabled: data.syncOn, linked: data.link != nil))
                .accessibilityIdentifier("customerLexwareSync")
            let change = CustomerLexwarePresentation.change(data.link == nil ? nil : data.sync)
            if !change.text.isEmpty {
                stateRow("Änderungsabgleich", change)
                    .accessibilityIdentifier("customerLexwareChange")
            }
            let creation = CustomerLexwarePresentation.creation(data)
            if !creation.text.isEmpty {
                stateRow("Anlage", creation)
                if creation.retry {
                    actionButton("Erneut versuchen", "arrow.clockwise", .retry)
                }
            }
            if CustomerLexwarePresentation.showsLinkHint(data) {
                Text(CustomerLexwarePresentation.linkHint).font(.footnote).foregroundStyle(Color.secondary)
            }
            if let text = data.link?.url, let url = URL(string: text) {
                Button {
                    openURL(url)
                } label: {
                    Label("In Lexware öffnen", systemImage: "arrow.up.forward.app")
                }
                .accessibilityIdentifier("customerLexwareOpen")
            }
            if CustomerLexwarePresentation.canRunSync(data) {
                actionButton("Jetzt abgleichen", "arrow.triangle.2.circlepath", .sync)
                .accessibilityIdentifier("customerLexwareSyncNow")
            }
            if CustomerLexwarePresentation.canUnlink(data) {
                Button(role: .destructive) {
                    unlinking = true
                } label: {
                    Label("Verknüpfung lösen", systemImage: "link.badge.minus")
                }
                .disabled(loader.working != nil)
                .accessibilityIdentifier("customerLexwareUnlink")
                .confirmationDialog("Verknüpfung mit Lexware Office lösen?", isPresented: $unlinking, titleVisibility: .visible) {
                    Button("Lösen", role: .destructive) {
                        Task {
                            await loader.run(.unlink, model.active, contactId: contactId)
                        }
                    }
                    Button("Abbrechen", role: .cancel) {}
                } message: {
                    Text(CustomerLexwarePresentation.unlinkQuestion)
                }
            }
        } header: {
            Text(CustomerLexwarePresentation.title)
        } footer: {
            if loader.offline {
                Label(CustomerLexwarePresentation.offlineText(loader.snapshot?.savedAt), systemImage: "wifi.slash")
                    .accessibilityIdentifier("customerLexwareOffline")
            }
        }
    }

    private var vouchersSection: some View {
        Section {
            if loader.vouchers.isEmpty {
                Text(loader.vouchersError ?? CustomerLexwarePresentation.noVouchers)
                    .font(.footnote)
                    .foregroundStyle(Color.secondary)
            }
            ForEach(loader.vouchers) { voucher in
                Button {
                    Task { await open(voucher) }
                } label: {
                    voucherRow(voucher)
                }
                .disabled(loader.working != nil)
                .accessibilityIdentifier("customerLexwareVoucher")
                .swipeActions(edge: .leading) {
                    if let text = voucher.url, let url = URL(string: text) {
                        Button("In Lexware öffnen", systemImage: "arrow.up.forward.app") { openURL(url) }
                            .tint(Theme.accent)
                    }
                }
                .contextMenu {
                    Button("PDF anzeigen", systemImage: "doc.text") { Task { await open(voucher) } }
                    if let text = voucher.url, let url = URL(string: text) {
                        Button("In Lexware öffnen", systemImage: "arrow.up.forward.app") { openURL(url) }
                    }
                }
            }
        } header: {
            Text("Belege aus Lexware Office")
        } footer: {
            let summary = CustomerLexwarePresentation.summary(loader.vouchers)
            if !summary.isEmpty {
                Text(summary).accessibilityIdentifier("customerLexwareSummary")
            }
        }
    }

    private func voucherRow(_ voucher: LexwareCustomerVoucher) -> some View {
        let item = voucher.asVoucher
        return HStack(spacing: 12) {
            Image(systemName: "doc.text")
                .foregroundStyle(canOpenPdf && Lexware.pdfAvailable(item) ? Theme.accent : Color.secondary)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(Lexware.title(item)).foregroundStyle(Color.primary)
                Text(CustomerLexwarePresentation.detail(voucher)).font(.footnote).foregroundStyle(Color.secondary)
            }
            Spacer(minLength: 8)
            if loader.working == voucher.id {
                ProgressView()
            } else {
                Text(Lexware.statusText(voucher.status, type: voucher.type))
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(Lexware.statusTone(voucher.status, type: voucher.type).color)
            }
        }
    }

    private func stateRow(_ label: String, _ state: LexwareStateText) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack(alignment: .firstTextBaseline) {
                Text(label)
                Spacer(minLength: 8)
                Text(state.text)
                    .multilineTextAlignment(.trailing)
                    .foregroundStyle(state.tone.color)
            }
            if !state.hint.isEmpty {
                Text(state.hint).font(.footnote).foregroundStyle(Color.secondary)
            }
        }
        .accessibilityElement(children: .combine)
    }

    private func valueLine(_ side: String, _ value: String?) -> some View {
        HStack(alignment: .firstTextBaseline) {
            Text(side).font(.footnote).foregroundStyle(Color.secondary)
            Spacer(minLength: 8)
            Text(value?.isEmpty == false ? value ?? "" : "(leer)")
                .font(.footnote)
                .multilineTextAlignment(.trailing)
        }
    }

    private func actionButton(_ title: String, _ symbol: String, _ action: CustomerLexwareLoader.Action) -> some View {
        Button {
            Task { await loader.run(action, model.active, contactId: contactId) }
        } label: {
            HStack {
                Label(title, systemImage: symbol)
                Spacer()
                if loader.working == action.rawValue { ProgressView() }
            }
        }
        .disabled(loader.working != nil)
    }

    /// Beleg-PDF vom Server (aus Lexware Office durchgereicht), angezeigt mit QuickLook. Für Entwürfe gibt es kein PDF.
    private func open(_ voucher: LexwareCustomerVoucher) async {
        guard canOpenPdf else {
            loader.message = Lexware.noPdfPermission
            return
        }
        guard Lexware.pdfAvailable(voucher.asVoucher) else {
            loader.message = Lexware.draftHint
            return
        }
        guard let client = model.active?.client else {
            loader.message = Lexware.offlineHint
            return
        }
        loader.working = voucher.id
        defer { loader.working = nil }
        do throws(APIError) {
            let data: Data = try await client.customerVoucherPDF(contactId, lexwareId: voucher.lexwareId)
            let folder = FileManager.default.temporaryDirectory.appending(path: "Vorschau", directoryHint: .isDirectory)
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: CustomerLexwarePresentation.fileName(voucher))
            do {
                try data.write(to: url, options: [.atomic, .completeFileProtection])
                pdfURL = url
            } catch {
                loader.message = "Das PDF konnte nicht gespeichert werden."
            }
        } catch {
            loader.message = error == .offline ? Lexware.offlineHint : error.message
        }
    }
}

private extension CustomerLexware {
    var linkStatus: LexwareStateText { CustomerLexwarePresentation.linkText(link) }
}
