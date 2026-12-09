import Foundation

/// Lexware Office am Kunden (wie die Kundenseite im Web): Verknüpfung mit dem Lexware-Kontakt, Stand des Abgleichs,
/// Abweichungen, Anlage in Lexware Office und die Belege des Kontakts. Nur mit Modul, Recht „Belege und Beträge sehen“
/// (`invoices.read`) und eingerichteter Anbindung. Ohne Verbindung zeigt die App den zuletzt geladenen Stand mit Hinweis.
public struct LexwareContactLink: Codable, Equatable, Sendable {
    public let lexwareContactId: String
    public let name: String?
    public let number: String?
    public let url: String?
    public let origin: String?
    public let linkedAt: String?

    public init(lexwareContactId: String, name: String?, number: String?, url: String?, origin: String?, linkedAt: String?) {
        self.lexwareContactId = lexwareContactId
        self.name = name
        self.number = number
        self.url = url
        self.origin = origin
        self.linkedAt = linkedAt
    }
}

public struct LexwareCreationState: Codable, Equatable, Sendable {
    public let state: String
    public let error: String?
    public let at: String?

    public init(state: String, error: String? = nil, at: String? = nil) {
        self.state = state
        self.error = error
        self.at = at
    }
}

/// Antwort von `GET lexware/customers/{id}`; `canEdit` = Anbindung eingerichtet und Recht „Belege zuordnen“.
public struct CustomerLexware: Codable, Equatable, Sendable {
    public let contactId: String?
    public let link: LexwareContactLink?
    public let canEdit: Bool?
    public let syncEnabled: Bool?
    public let sync: LexwareSyncState?
    public let creation: LexwareCreationState?

    public init(contactId: String?, link: LexwareContactLink?, canEdit: Bool?, syncEnabled: Bool?, sync: LexwareSyncState? = nil,
                creation: LexwareCreationState? = nil) {
        self.contactId = contactId
        self.link = link
        self.canEdit = canEdit
        self.syncEnabled = syncEnabled
        self.sync = sync
        self.creation = creation
    }

    public var editable: Bool { canEdit == true }
    public var syncOn: Bool { syncEnabled == true }
}

/// Beleg des verknüpften Lexware-Kontakts (`GET lexware/customers/{id}/vouchers`).
public struct LexwareCustomerVoucher: Codable, Equatable, Identifiable, Sendable {
    public let lexwareId: String
    public let type: String
    public let number: String?
    public let voucherDate: String?
    public let dueDate: String?
    public let grossAmount: Double?
    public let status: String
    public let url: String?
    public let assignedBauakteId: String?
    public let assignedBauakte: String?

    public var id: String { lexwareId }

    public init(lexwareId: String, type: String, number: String?, voucherDate: String?, dueDate: String?, grossAmount: Double?, status: String,
                url: String?, assignedBauakteId: String? = nil, assignedBauakte: String? = nil) {
        self.lexwareId = lexwareId
        self.type = type
        self.number = number
        self.voucherDate = voucherDate
        self.dueDate = dueDate
        self.grossAmount = grossAmount
        self.status = status
        self.url = url
        self.assignedBauakteId = assignedBauakteId
        self.assignedBauakte = assignedBauakte
    }

    /// Als Belegzeile (Titel, Datum und Betrag, Status).
    public var asVoucher: LexwareVoucher {
        LexwareVoucher(id: lexwareId, type: type, number: number, voucherDate: voucherDate, grossAmount: grossAmount, status: status)
    }
}

public struct CustomerLexwareVouchers: Codable, Equatable, Sendable {
    public let linked: Bool
    public let vouchers: [LexwareCustomerVoucher]
    public let loadedAt: String?

    public init(linked: Bool, vouchers: [LexwareCustomerVoucher], loadedAt: String?) {
        self.linked = linked
        self.vouchers = vouchers
        self.loadedAt = loadedAt
    }
}

/// Antwort von `GET lexware/status` (gekürzt): Modul an, Anbindung eingerichtet.
public struct LexwareStatusInfo: Decodable, Equatable, Sendable {
    public let enabled: Bool
    public let configured: Bool
}

/// Zuletzt geladener Stand für den Offline-Betrieb.
public struct CustomerLexwareSnapshot: Codable, Equatable, Sendable {
    public let state: CustomerLexware
    public let vouchers: CustomerLexwareVouchers?
    public let savedAt: String

    public init(state: CustomerLexware, vouchers: CustomerLexwareVouchers?, savedAt: String) {
        self.state = state
        self.vouchers = vouchers
        self.savedAt = savedAt
    }
}

/// Text, Farbton und erklärender Hinweis einer Statuszeile.
public struct LexwareStateText: Equatable, Sendable {
    public let text: String
    public let tone: LexwareTone
    public let hint: String
    public let retry: Bool

    public init(_ text: String, _ tone: LexwareTone = .neutral, hint: String = "", retry: Bool = false) {
        self.text = text
        self.tone = tone
        self.hint = hint
        self.retry = retry
    }
}

/// Texte und Regeln der Lexware-Angaben am Kunden, gleich auf iOS und Android (Logik wie `web/webapp/util/lexware.ts`).
public enum CustomerLexwarePresentation {
    public static let title = "Lexware Office"
    public static let deviationsHint = "Beide Seiten haben unterschiedliche Angaben. Entscheiden Sie in der Weboberfläche unter Kunden, welche Angaben gelten."
    public static let linkHint = "Verknüpfen Sie den Kunden in der Weboberfläche unter Kunden mit seinem Kontakt in Lexware Office."
    public static let unlinkQuestion = "Der Kontakt und alle Rechnungen bleiben in Lexware Office erhalten. Neue Rechnungen lassen sich für diesen Kunden erst nach erneuter Verknüpfung erstellen."
    public static let noVouchers = "Zu diesem Kunden gibt es in Lexware Office noch keine Rechnungen oder Angebote."
    public static let offlineAction = "Nur mit Verbindung zum Server möglich."
    public static let unavailable = "Die Angaben aus Lexware Office sind nur mit Verbindung zum Server verfügbar."
    public static let configuredKey = "lexware_configured"

    /// Abschnitt nur mit Modul und Leserecht; ist bekannt, dass die Anbindung nicht eingerichtet ist, bleibt er ganz weg.
    public static func visible(modules: AppModules, permissions: Set<String>, configured: Bool?) -> Bool {
        Lexware.visible(modules: modules, permissions: permissions) && configured != false
    }

    /// Beleg-PDF nur mit dem Recht „Beleg-PDF öffnen“ (`lexware.open`).
    public static func canOpenPdf(_ permissions: Set<String>) -> Bool {
        permissions.contains("lexware.open")
    }

    public static func cacheKey(_ contactId: UUID) -> String {
        "lexware_customer_\(contactId.uuidString.lowercased())"
    }

    public static func linkText(_ link: LexwareContactLink?) -> LexwareStateText {
        link == nil ? LexwareStateText("Nicht verknüpft") : LexwareStateText("Verknüpft", .success)
    }

    public static func originText(_ origin: String?) -> String {
        switch origin {
        case "createdInLexware": "Aus EstrichONE in Lexware Office angelegt"
        case "importedFromLexware": "Aus Lexware Office übernommen"
        default: "Mit vorhandenem Kontakt verknüpft"
        }
    }

    /// Schalter „Mit Lexware Office abgleichen“ als Stand; umgeschaltet wird unter Bearbeiten.
    public static func syncSwitch(syncEnabled: Bool, linked: Bool) -> LexwareStateText {
        if syncEnabled { return LexwareStateText("Abgleich eingeschaltet", linked ? .success : .info) }
        if linked {
            return LexwareStateText("Abgleich ausgeschaltet", .warning,
                hint: "Der Abgleich ist ausgeschaltet, die Verknüpfung besteht aber noch. Der Kontakt und seine Rechnungen liegen weiter in Lexware Office. "
                    + "Lösen Sie die Verknüpfung, wenn der Kunde ganz in EstrichONE bleiben soll.")
        }
        return LexwareStateText("Nur in EstrichONE", .neutral,
            hint: "Dieser Kunde bleibt nur in EstrichONE. Schalten Sie den Abgleich unter Bearbeiten ein, um ihn mit Lexware Office zu verknüpfen.")
    }

    /// Stand des Änderungsabgleichs mit Hinweis (leer ohne Verknüpfung bzw. bei ausgeschaltetem Abgleich).
    public static func change(_ sync: LexwareSyncState?) -> LexwareStateText {
        guard let sync, sync.state != "disabled" else { return LexwareStateText("") }
        let day = Lexware.date(sync.syncedAt)
        let last = day.isEmpty ? "Noch nicht abgeglichen" : "Letzter Abgleich: \(day)"
        let hint: String = switch sync.state {
        case "synced": last
        case "deviations": "\(last). Beide Seiten haben unterschiedliche Angaben. Es wurde nichts überschrieben."
        case "pending": "\(last). Der Abgleich läuft in Kürze im Hintergrund."
        case "error": "\(last). \(sync.error ?? "")".trimmingCharacters(in: .whitespaces)
        case "missing": "Der verknüpfte Kontakt wurde in Lexware Office gelöscht. Lösen Sie die Verknüpfung und verknüpfen Sie den Kunden bei Bedarf neu."
        case "archived": "Der verknüpfte Kontakt ist in Lexware Office archiviert. Solange er archiviert ist, wird nichts abgeglichen."
        case "paused": "Archivierte Kunden werden nicht abgeglichen. Der Kontakt in Lexware Office bleibt unverändert."
        case "off": "Der Änderungsabgleich ist in den Einstellungen von Lexware Office ausgeschaltet."
        default: ""
        }
        return LexwareStateText(Lexware.syncText(sync), Lexware.syncTone(sync), hint: hint)
    }

    /// Stand der automatischen Anlage in Lexware Office (nur ohne Verknüpfung).
    public static func creation(_ data: CustomerLexware) -> LexwareStateText {
        guard data.link == nil, let creation = data.creation else { return LexwareStateText("") }
        switch creation.state {
        case "pending":
            return LexwareStateText("Anlage in Lexware Office ausstehend", .info,
                hint: "Der Kunde wird in Kürze im Hintergrund in Lexware Office angelegt, wenn es dort keinen ähnlichen Kontakt gibt.")
        case "duplicates":
            return LexwareStateText("Nicht automatisch angelegt: ähnlicher Kontakt in Lexware Office", .warning,
                hint: "In Lexware Office gibt es einen ähnlichen Kontakt. Prüfen Sie die Treffer in der Weboberfläche und verknüpfen Sie den Kunden oder legen Sie ihn bewusst neu an.")
        case "failed":
            return LexwareStateText("Anlage in Lexware Office fehlgeschlagen", .danger,
                hint: "\(creation.error ?? "") EstrichONE versucht es später erneut.".trimmingCharacters(in: .whitespaces), retry: data.editable)
        default:
            return LexwareStateText("")
        }
    }

    /// „Jetzt abgleichen“ wie im Web: verknüpft, Recht zum Zuordnen und ein Abgleich ist sinnvoll.
    public static func canRunSync(_ data: CustomerLexware) -> Bool {
        data.editable && data.link != nil && ["synced", "deviations", "pending", "error"].contains(data.sync?.state ?? "")
    }

    /// „Verknüpfung lösen“ nur mit dem Recht zum Zuordnen.
    public static func canUnlink(_ data: CustomerLexware) -> Bool {
        data.editable && data.link != nil
    }

    /// Hinweis „in der Weboberfläche verknüpfen“: nicht verknüpft, Abgleich an, keine laufende Anlage.
    public static func showsLinkHint(_ data: CustomerLexware) -> Bool {
        data.link == nil && data.syncOn && (data.creation == nil || data.creation?.state == "manual")
    }

    /// Zweites Datum: bei offenen Rechnungen „fällig“, bei Angeboten „gültig bis“.
    public static func dueText(_ voucher: LexwareCustomerVoucher) -> String {
        let day = Lexware.date(voucher.dueDate)
        guard !day.isEmpty, !["paid", "paidoff", "voided"].contains(voucher.status) else { return "" }
        if voucher.type == "quotation" { return "gültig bis \(day)" }
        return Lexware.isPayable(voucher.type) ? "fällig \(day)" : ""
    }

    /// Zweite Zeile eines Belegs: Datum, Betrag, Fälligkeit und zugeordnete Bauakte.
    public static func detail(_ voucher: LexwareCustomerVoucher) -> String {
        [Lexware.detail(voucher.asVoucher), dueText(voucher), voucher.assignedBauakte.map { "Bauakte \($0)" } ?? ""]
            .filter { !$0.isEmpty }.joined(separator: ", ")
    }

    /// Summen einer Belegliste (wie im Web): Rechnungen offen, davon überfällig, bezahlt; Angebote nach Stand.
    public static func summary(_ vouchers: [LexwareCustomerVoucher]) -> String {
        func of(_ type: String, _ statuses: String...) -> [LexwareCustomerVoucher] {
            vouchers.filter { $0.type == type && statuses.contains($0.status) }
        }
        func sum(_ list: [LexwareCustomerVoucher]) -> Double { list.reduce(0) { $0 + ($1.grossAmount ?? 0) } }
        var parts: [String] = []
        let invoices = vouchers.filter { $0.type == "invoice" }
        if !invoices.isEmpty {
            let open = of("invoice", "open", "overdue")
            let overdue = of("invoice", "overdue")
            let paid = of("invoice", "paid", "paidoff")
            let drafts = of("invoice", "draft")
            let details = [
                open.isEmpty ? "" : "offen \(Lexware.euro(sum(open)))",
                overdue.isEmpty ? "" : "davon überfällig \(Lexware.euro(sum(overdue)))",
                paid.isEmpty ? "" : "bezahlt \(Lexware.euro(sum(paid)))",
                drafts.isEmpty ? "" : "\(drafts.count) im Entwurf",
            ].filter { !$0.isEmpty }
            parts.append("\(invoices.count) \(invoices.count == 1 ? "Rechnung" : "Rechnungen")" + (details.isEmpty ? "" : ": \(details.joined(separator: ", "))"))
        }
        let quotations = vouchers.filter { $0.type == "quotation" }
        if !quotations.isEmpty {
            let open = of("quotation", "open")
            let accepted = of("quotation", "accepted")
            let rejected = of("quotation", "rejected")
            let details = [
                open.isEmpty ? "" : "\(open.count) offen",
                accepted.isEmpty ? "" : "angenommen \(Lexware.euro(sum(accepted)))",
                rejected.isEmpty ? "" : "\(rejected.count) abgelehnt",
            ].filter { !$0.isEmpty }
            parts.append("\(quotations.count) \(quotations.count == 1 ? "Angebot" : "Angebote")" + (details.isEmpty ? "" : ": \(details.joined(separator: ", "))"))
        }
        let others = vouchers.count - invoices.count - quotations.count
        if others > 0 { parts.append("\(others) \(others == 1 ? "weiterer Beleg" : "weitere Belege")") }
        return parts.joined(separator: ". ")
    }

    /// Hinweis ohne Verbindung mit dem Stand des Zwischenspeichers.
    public static func offlineText(_ savedAt: String?, timeZone: TimeZone = .current) -> String {
        guard let savedAt, let date = APIDate.parse(savedAt) else {
            return "Ohne Verbindung zum Server. Angezeigt wird der zuletzt geladene Stand."
        }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "de_DE")
        formatter.timeZone = timeZone
        formatter.dateFormat = "dd.MM.yyyy, HH:mm"
        return "Ohne Verbindung zum Server. Angezeigt wird der Stand vom \(formatter.string(from: date))."
    }

    /// Pfad des Beleg-PDFs am Kunden; die Adresse kodiert der Client (`URL.appending(path:)`), ein Schrägstrich in der ID
    /// würde den Pfad teilen und wird deshalb entfernt.
    public static func pdfPath(_ contactId: UUID, lexwareId: String) -> String {
        "lexware/customers/\(contactId.uuidString.lowercased())/vouchers/\(lexwareId.replacingOccurrences(of: "/", with: ""))/document"
    }

    /// Dateiname der PDF-Vorschau, z. B. „Rechnung-RE2026-0903.pdf“.
    public static func fileName(_ voucher: LexwareCustomerVoucher) -> String {
        Lexware.fileName(voucher.asVoucher)
    }
}

/// Zwischenspeicher der Lexware-Angaben je Kunde (verschlüsselter Speicher der App).
public struct CustomerLexwareCache: Sendable {
    public let store: LocalStore

    public init(store: LocalStore) { self.store = store }

    public func load(_ contactId: UUID) async -> CustomerLexwareSnapshot? {
        guard let text = (try? await store.meta(CustomerLexwarePresentation.cacheKey(contactId))) ?? nil else { return nil }
        return try? JSONCoding.decoder.decode(CustomerLexwareSnapshot.self, from: Data(text.utf8))
    }

    public func save(_ snapshot: CustomerLexwareSnapshot, for contactId: UUID) async {
        guard let data = try? JSONCoding.encoder.encode(snapshot), let text = String(data: data, encoding: .utf8) else { return }
        try? await store.setMeta(CustomerLexwarePresentation.cacheKey(contactId), text)
    }

    /// Ob die Anbindung eingerichtet ist (zuletzt bekannter Stand; `nil` = noch nie geladen).
    public func configured() async -> Bool? {
        guard let text = (try? await store.meta(CustomerLexwarePresentation.configuredKey)) ?? nil else { return nil }
        return text == "true"
    }

    public func setConfigured(_ configured: Bool) async {
        try? await store.setMeta(CustomerLexwarePresentation.configuredKey, configured ? "true" : "false")
    }
}

public extension AuthorizedClient {
    func lexwareStatus() async throws(APIError) -> LexwareStatusInfo {
        try await get("lexware/status")
    }

    func customerLexware(_ contactId: UUID) async throws(APIError) -> CustomerLexware {
        try await get("lexware/customers/\(contactId.uuidString.lowercased())")
    }

    /// Belege des verknüpften Kontakts (kurzer Cache auf dem Server; `refresh` lädt neu aus Lexware Office).
    func customerLexwareVouchers(_ contactId: UUID, refresh: Bool = false) async throws(APIError) -> CustomerLexwareVouchers {
        try await get("lexware/customers/\(contactId.uuidString.lowercased())/vouchers",
                      query: refresh ? [URLQueryItem(name: "refresh", value: "true")] : [])
    }

    /// Änderungsabgleich für diesen Kunden jetzt ausführen (Recht „Belege zuordnen“).
    func runCustomerLexwareSync(_ contactId: UUID) async throws(APIError) -> CustomerLexware {
        try await post("lexware/customers/\(contactId.uuidString.lowercased())/sync/run")
    }

    /// Automatische Anlage in Lexware Office erneut versuchen (der Server prüft vorher erneut auf Dubletten).
    func retryCustomerLexwareCreation(_ contactId: UUID) async throws(APIError) -> CustomerLexware {
        try await post("lexware/customers/\(contactId.uuidString.lowercased())/create/retry")
    }

    /// Verknüpfung lösen; in Lexware Office wird nichts gelöscht.
    func unlinkCustomerLexware(_ contactId: UUID) async throws(APIError) {
        let _: NoContent = try await send(APIRequest(method: "DELETE", path: "lexware/customers/\(contactId.uuidString.lowercased())/link"))
    }

    /// Beleg-PDF des verknüpften Kontakts (Recht „Beleg-PDF öffnen“); für Entwürfe gibt es keines.
    func customerVoucherPDF(_ contactId: UUID, lexwareId: String) async throws(APIError) -> Data {
        try await get(CustomerLexwarePresentation.pdfPath(contactId, lexwareId: lexwareId))
    }
}
