import Foundation

/// Lexware Office in der App (nur lesend): Daten des verknüpften Lexware-Kontakts und zugeordnete Belege in der Bauakte,
/// Beleg als PDF und die Prüfung beim Anlegen eines Kunden. Rechnungen und Angebote entstehen ausschließlich in Lexware
/// Office; die App ordnet nichts zu und bearbeitet nichts.
public struct LexwareDeviationField: Decodable, Equatable, Sendable {
    public let field: String
    public let label: String?
    public let estrichOne: String?
    public let lexware: String?
}

public struct LexwareSyncState: Decodable, Equatable, Sendable {
    public let state: String
    public let syncedAt: String?
    public let deviations: [LexwareDeviationField]?
    public let error: String?

    public init(state: String, syncedAt: String? = nil, deviations: [LexwareDeviationField]? = nil, error: String? = nil) {
        self.state = state
        self.syncedAt = syncedAt
        self.deviations = deviations
        self.error = error
    }
}

public struct LexwareBauakteContact: Decodable, Equatable, Sendable {
    public let lexwareContactId: String
    public let name: String?
    public let number: String?
    public let url: String?
    public let street: String?
    public let postalCode: String?
    public let city: String?
    public let email: String?
    public let differingFields: [String]?
    public let sync: LexwareSyncState?
}

public struct LexwareVoucher: Decodable, Equatable, Identifiable, Sendable {
    public let id: String
    public let type: String
    public let number: String?
    public let voucherDate: String?
    public let grossAmount: Double?
    public let status: String

    public init(id: String, type: String, number: String?, voucherDate: String?, grossAmount: Double?, status: String) {
        self.id = id
        self.type = type
        self.number = number
        self.voucherDate = voucherDate
        self.grossAmount = grossAmount
        self.status = status
    }
}

/// Rechnungsplan der Bauakte (nur lesend): `GET bauakten/{id}/lexware/plan` bzw. `sales/bauakten/{id}/plan`.
/// Ältere Server liefern nur Text und Summen; Belege und Beträge sind deshalb optional.
public struct SalesPlan: Decodable, Equatable, Sendable {
    public let orderNet: Double?
    public let invoicedNet: Double
    public let text: String
    public let progressPercent: Double?
    public let orderGross: Double?
    public let downPaymentsNet: Double?
    public let downPaymentCount: Int?
    public let paidGross: Double?
    public let openGross: Double?
    public let notBilledNet: Double?
    public let finalInvoiceExists: Bool?
    public let vouchers: [SalesPlanVoucher]?

    public init(orderNet: Double?, invoicedNet: Double, text: String, progressPercent: Double?, orderGross: Double? = nil,
                downPaymentsNet: Double? = nil, downPaymentCount: Int? = nil, paidGross: Double? = nil, openGross: Double? = nil,
                notBilledNet: Double? = nil, finalInvoiceExists: Bool? = nil, vouchers: [SalesPlanVoucher]? = nil) {
        self.orderNet = orderNet
        self.invoicedNet = invoicedNet
        self.text = text
        self.progressPercent = progressPercent
        self.orderGross = orderGross
        self.downPaymentsNet = downPaymentsNet
        self.downPaymentCount = downPaymentCount
        self.paidGross = paidGross
        self.openGross = openGross
        self.notBilledNet = notBilledNet
        self.finalInvoiceExists = finalInvoiceExists
        self.vouchers = vouchers
    }

    /// Anteil der Auftragssumme, der berechnet ist (0 bis 1), für einen schlichten Balken; ohne Auftragssumme nichts.
    public var billedFraction: Double? {
        guard let orderNet, orderNet > 0 else { return nil }
        return min(1, max(0, invoicedNet / orderNet))
    }
}

/// Beleg im Rechnungsplan (`SalesListItem`).
public struct SalesPlanVoucher: Decodable, Equatable, Sendable {
    public let voucherId: UUID?
    public let lexwareId: String?
    public let type: String
    public let typeName: String
    public let number: String?
    public let title: String?
    public let voucherDate: String?
    public let dueDate: String?
    public let net: Double?
    public let gross: Double?
    public let openAmount: Double?
    public let status: String
    public let lexwareUrl: String?

    enum CodingKeys: String, CodingKey {
        case voucherId = "id"
        case lexwareId, type, typeName, number, title, voucherDate, dueDate, net, gross, openAmount, status, lexwareUrl
    }

    public init(voucherId: UUID? = nil, lexwareId: String?, type: String, typeName: String, number: String?, title: String?,
                voucherDate: String?, dueDate: String?, net: Double?, gross: Double?, openAmount: Double?, status: String, lexwareUrl: String? = nil) {
        self.voucherId = voucherId
        self.lexwareId = lexwareId
        self.type = type
        self.typeName = typeName
        self.number = number
        self.title = title
        self.voucherDate = voucherDate
        self.dueDate = dueDate
        self.net = net
        self.gross = gross
        self.openAmount = openAmount
        self.status = status
        self.lexwareUrl = lexwareUrl
    }
}

/// Zeile des Rechnungsplans in der App: Bezeichnung links, Betrag rechts, Status und Fälligkeit als Sekundärtext.
public struct SalesPlanRow: Equatable, Identifiable, Sendable {
    public let id: String
    public let title: String
    /// Belegnummer und Datum, z. B. „RE-1042 vom 03.11.2026“.
    public let detail: String
    /// „fällig 17.11.2026“ bei offenen Rechnungen, sonst leer.
    public let due: String
    public let amount: String
    public let status: String
    public let tone: LexwareTone
    public let lexwareURL: URL?
}

/// Summenzeile des Rechnungsplans.
public struct SalesPlanTotal: Equatable, Identifiable, Sendable {
    public let label: String
    public let amount: String
    public let emphasized: Bool

    public var id: String { label }
}

/// Darstellung des Rechnungsplans: Belege in der Reihenfolge des Auftrags und Summen (wie in der Weboberfläche).
public enum SalesPlanPresentation {
    /// Auftragsbestätigungen und angenommene Angebote, dann Rechnungen, dann Gutschriften, jeweils nach Datum.
    /// Nur Belege aus Lexware Office; stornierte, offene Angebote und Entwürfe von Auftragsbestätigungen zählen nicht.
    public static func rows(_ plan: SalesPlan) -> [SalesPlanRow] {
        func rank(_ voucher: SalesPlanVoucher) -> Int {
            switch voucher.type {
            case "orderconfirmation", "quotation": 0
            case "invoice": 1
            default: 2
            }
        }
        let relevant = (plan.vouchers ?? []).filter { voucher in
            guard voucher.lexwareId != nil, voucher.status != "voided" else { return false }
            if voucher.type == "orderconfirmation" { return voucher.status != "draft" }
            return voucher.type != "quotation" || voucher.status == "accepted"
        }
        let sorted = relevant.enumerated().sorted { lhs, rhs in
            let left = (rank(lhs.element), lhs.element.voucherDate ?? "", lhs.offset)
            let right = (rank(rhs.element), rhs.element.voucherDate ?? "", rhs.offset)
            return left < right
        }
        return sorted.map { offset, voucher in
            let ownTitle = voucher.title.flatMap { $0.isEmpty ? nil : $0 }
            let title = voucher.type == "quotation" ? "Angebot (angenommen)" : (ownTitle ?? voucher.typeName)
            let number = voucher.number.flatMap { $0.isEmpty ? nil : $0 } ?? "ohne Nummer"
            let date = Lexware.date(voucher.voucherDate)
            let open = voucher.status == "open" || voucher.status == "overdue"
            let due = Lexware.isPayable(voucher.type) && open && voucher.dueDate != nil ? "fällig \(Lexware.date(voucher.dueDate))" : ""
            return SalesPlanRow(id: voucher.lexwareId ?? voucher.voucherId?.uuidString ?? "\(offset)", title: title,
                                detail: date.isEmpty ? number : "\(number) vom \(date)", due: due,
                                amount: Lexware.euro(voucher.gross ?? voucher.net),
                                status: Lexware.statusText(voucher.status, type: voucher.type),
                                tone: Lexware.statusTone(voucher.status, type: voucher.type),
                                lexwareURL: voucher.lexwareUrl.flatMap(URL.init(string:)))
        }
    }

    /// Summen: Auftrag, berechnet und noch nicht berechnet (netto), bezahlt und offen (brutto). Fehlende Werte entfallen.
    public static func totals(_ plan: SalesPlan) -> [SalesPlanTotal] {
        var totals: [SalesPlanTotal] = []
        if let order = plan.orderNet { totals.append(SalesPlanTotal(label: "Auftragssumme netto", amount: Lexware.euro(order), emphasized: true)) }
        totals.append(SalesPlanTotal(label: "Berechnet netto", amount: Lexware.euro(plan.invoicedNet), emphasized: false))
        if let notBilled = plan.notBilledNet { totals.append(SalesPlanTotal(label: "Noch nicht berechnet", amount: Lexware.euro(notBilled), emphasized: false)) }
        if let paid = plan.paidGross { totals.append(SalesPlanTotal(label: "Bezahlt brutto", amount: Lexware.euro(paid), emphasized: false)) }
        if let open = plan.openGross { totals.append(SalesPlanTotal(label: "Offen brutto", amount: Lexware.euro(open), emphasized: open > 0)) }
        return totals
    }

    /// Kurzfassung für die Zeile in der Bauakte, z. B. „65 % berechnet, 2 Abschläge“.
    public static func summary(_ plan: SalesPlan) -> String {
        var parts: [String] = []
        if let fraction = plan.billedFraction { parts.append("\(Int((fraction * 100).rounded())) % berechnet") }
        if let count = plan.downPaymentCount, count > 0 { parts.append(count == 1 ? "1 Abschlag" : "\(count) Abschläge") }
        if plan.finalInvoiceExists == true { parts.append("Schlussrechnung gestellt") }
        if parts.isEmpty { parts.append(plan.invoicedNet > 0 ? "\(Lexware.euro(plan.invoicedNet)) berechnet" : "Noch nichts berechnet") }
        return parts.joined(separator: ", ")
    }
}

/// Antwort von `GET bauakten/{id}/lexware`.
public struct BauakteLexware: Decodable, Equatable, Sendable {
    public let vouchers: [LexwareVoucher]
    public let contact: LexwareBauakteContact?
    public let summary: String?
    /// Der Benutzer darf Belege zuordnen und Zuordnungen lösen (Recht „Belege zuordnen“; ältere Server: fehlt).
    public let canAssign: Bool?
    /// Der Benutzer darf Belege als PDF öffnen (Recht „Beleg-PDF öffnen“, `lexware.open`; ältere Server: fehlt).
    public let canOpen: Bool?
}

/// Beleg zum Zuordnen (`GET bauakten/{id}/lexware/candidates`): Vorschläge mit Grund, vom Server gerankt.
public struct LexwareVoucherCandidate: Decodable, Equatable, Identifiable, Sendable {
    public let lexwareId: String
    public let type: String
    public let number: String?
    public let voucherDate: String?
    public let grossAmount: Double?
    public let status: String
    public let contactName: String?
    public let assignedBauakteId: String?
    public let assignedBauakte: String?
    public let suggested: Bool?
    public let suggestionReason: String?

    public var id: String { lexwareId }

    public init(lexwareId: String, type: String, number: String?, voucherDate: String?, grossAmount: Double?, status: String, contactName: String?,
                assignedBauakteId: String? = nil, assignedBauakte: String? = nil, suggested: Bool? = nil, suggestionReason: String? = nil) {
        self.lexwareId = lexwareId
        self.type = type
        self.number = number
        self.voucherDate = voucherDate
        self.grossAmount = grossAmount
        self.status = status
        self.contactName = contactName
        self.assignedBauakteId = assignedBauakteId
        self.assignedBauakte = assignedBauakte
        self.suggested = suggested
        self.suggestionReason = suggestionReason
    }

    /// Als Zeile wie ein zugeordneter Beleg (Titel, Datum und Betrag, Status).
    public var asVoucher: LexwareVoucher {
        LexwareVoucher(id: lexwareId, type: type, number: number, voucherDate: voucherDate, grossAmount: grossAmount, status: status)
    }
}

public struct BauakteVoucherCandidates: Decodable, Equatable, Sendable {
    public let customerLinked: Bool
    public let vouchers: [LexwareVoucherCandidate]
}

/// Anfrage zum Zuordnen eines Belegs.
public struct AssignLexwareVoucher: Encodable, Equatable, Sendable {
    public let lexwareId: String
    public let type: String

    public init(lexwareId: String, type: String) {
        self.lexwareId = lexwareId
        self.type = type
    }
}

/// Zuordnungsdialog der App: Vorschläge oben mit Grund, darunter die übrigen Belege; bei der Suche nur Treffer.
public enum LexwareAssignment {
    public static let suggestionsTitle = "Vorschläge"
    public static let numberReason = "Nennt diese Bauakte"

    public static func split(_ vouchers: [LexwareVoucherCandidate], searched: Bool) -> (suggestions: [LexwareVoucherCandidate], others: [LexwareVoucherCandidate]) {
        if searched { return ([], vouchers) }
        return (vouchers.filter { $0.suggested == true }, vouchers.filter { $0.suggested != true })
    }

    /// Kurzer Grund des Vorschlags (ältere Server ohne Grund: Bauaktennummer).
    public static func reason(_ voucher: LexwareVoucherCandidate) -> String? {
        guard voucher.suggested == true else { return nil }
        return voucher.suggestionReason ?? numberReason
    }

    /// Hinweis zu bereits anderswo zugeordneten Belegen (nur Suchergebnis).
    public static func takenText(_ voucher: LexwareVoucherCandidate, bauakteId: UUID) -> String? {
        guard let other = voucher.assignedBauakteId else { return nil }
        if other.lowercased() == bauakteId.uuidString.lowercased() { return "Dieser Bauakte bereits zugeordnet" }
        return "Bereits zugeordnet: \(voucher.assignedBauakte ?? "andere Bauakte")"
    }

    /// Hinweis, wenn nichts vorgeschlagen wird.
    public static func emptyText(customerLinked: Bool, searched: Bool) -> String {
        if searched { return "Kein Beleg mit dieser Nummer gefunden. Entwürfe haben noch keine Nummer." }
        return customerLinked ? "Zu diesem Kunden gibt es in Lexware Office keine weiteren Belege."
            : "Kein neuer Beleg passt zu Adresse, Kunde oder Bauvorhaben. Suchen Sie den Beleg über seine Nummer."
    }
}

public struct LexwareContactSummary: Decodable, Equatable, Sendable {
    public let id: String
    public let name: String
    public let customerNumber: String?
    public let street: String?
    public let postalCode: String?
    public let city: String?
    public let linkedContactId: String?
    public let linkedContactName: String?
}

public struct LexwareContactCandidate: Decodable, Equatable, Identifiable, Sendable {
    public let contact: LexwareContactSummary
    public let reasons: [String]

    public var id: String { contact.id }
}

/// Antwort von `POST lexware/contacts/check`.
public struct LexwareContactCheck: Decodable, Equatable, Sendable {
    public let checked: Bool
    public let message: String?
    public let candidates: [LexwareContactCandidate]
    public let canImport: Bool
}

public struct LexwareCheckRequest: Encodable, Equatable, Sendable {
    public let name: String?
    public let kind: String
    public let phone: String?
    public let street: String?
    public let postalCode: String?
    public let city: String?
}

public struct LexwareImportRequest: Encodable, Sendable {
    public let createAnyway: Bool

    public init(createAnyway: Bool = false) {
        self.createAnyway = createAnyway
    }
}

public struct LexwareImportResult: Decodable, Equatable, Sendable {
    public let imported: Bool
    public let contactId: String?
}

/// Farbton eines Status in der Oberfläche.
public enum LexwareTone: Equatable, Sendable {
    case neutral
    case info
    case success
    case warning
    case danger
}

/// Texte und Regeln der Lexware-Anzeige, gleich auf iOS und Android.
public enum Lexware {
    public static let existsWarning = "Achtung: Dieser Kunde ist bereits in Lexware Office vorhanden."
    public static let draftHint = "Für Entwürfe stellt Lexware Office kein PDF bereit."
    public static let offlineHint = "Das PDF ist nur mit Verbindung zum Server verfügbar."
    public static let differsText = "weicht von EstrichONE ab"
    public static let noPdfPermission = "Zum Öffnen des PDF fehlt Ihnen das Recht „Beleg-PDF öffnen“."

    /// Lexware Office nur mit eingeschaltetem Modul und dem Recht „Belege und Beträge sehen“ (`invoices.read`). Ohne dieses
    /// Recht blendet die App Lexware Office vollständig aus, auch am Kunden (Mitarbeiter auf der Baustelle).
    public static func visible(modules: AppModules, permissions: Set<String>) -> Bool {
        modules.lexwareOn && permissions.contains("invoices.read")
    }

    /// Beleg als PDF öffnen (`lexware.open`): Angabe des Servers; ältere Server ohne Angabe prüfen erst beim Öffnen.
    public static func canOpen(_ data: BauakteLexware) -> Bool {
        data.canOpen ?? true
    }

    public static func typeText(_ type: String) -> String {
        switch type {
        case "invoice": "Rechnung"
        case "quotation": "Angebot"
        case "creditnote": "Gutschrift"
        case "orderconfirmation": "Auftragsbestätigung"
        case "deliverynote": "Lieferschein"
        default: "Beleg"
        }
    }

    /// Belege ohne Zahlungsbedeutung: Auftragsbestätigung und Lieferschein sind festgeschrieben „erstellt“, nie „offen“.
    public static func isPayable(_ type: String) -> Bool { type == "invoice" || type == "creditnote" }

    /// Status je Belegart: „Offen“ nur bei Rechnung, Gutschrift und Angebot (dort: noch nicht angenommen).
    public static func statusText(_ status: String, type: String) -> String {
        if (type == "orderconfirmation" || type == "deliverynote") && status == "open" { return "Erstellt" }
        if !isPayable(type) && type != "quotation" && (status == "overdue" || status == "paid" || status == "paidoff") { return "Erstellt" }
        return statusText(status)
    }

    public static func statusTone(_ status: String, type: String) -> LexwareTone {
        statusText(status, type: type) == "Erstellt" ? .neutral : statusTone(status)
    }

    public static func statusText(_ status: String) -> String {
        switch status {
        case "draft": "Entwurf"
        case "open": "Offen"
        case "overdue": "Überfällig"
        case "paid", "paidoff": "Bezahlt"
        case "accepted": "Angenommen"
        case "rejected": "Abgelehnt"
        case "voided": "Storniert"
        default: "Unbekannt"
        }
    }

    public static func statusTone(_ status: String) -> LexwareTone {
        switch status {
        case "open": .info
        case "overdue", "rejected": .danger
        case "paid", "paidoff", "accepted": .success
        case "voided": .warning
        default: .neutral
        }
    }

    public static func pdfAvailable(_ voucher: LexwareVoucher) -> Bool {
        voucher.status != "draft"
    }

    /// Titel einer Belegzeile, z. B. „Rechnung RE1042“; Entwürfe haben noch keine Nummer.
    public static func title(_ voucher: LexwareVoucher) -> String {
        let number = voucher.number ?? (voucher.status == "draft" ? "wird automatisch vergeben" : "ohne Nummer")
        return "\(typeText(voucher.type)) \(number)"
    }

    public static func fileName(_ voucher: LexwareVoucher) -> String {
        let allowed = Set("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_")
        let number = String((voucher.number ?? "").filter { allowed.contains($0) })
        return number.isEmpty ? "\(typeText(voucher.type)).pdf" : "\(typeText(voucher.type))-\(number).pdf"
    }

    /// Betrag in deutscher Schreibweise, z. B. „1.190,00 €“.
    public static func euro(_ value: Double?) -> String {
        guard let value else { return "" }
        let cents = Int((abs(value) * 100).rounded())
        var whole = String(cents / 100)
        var grouped = ""
        while whole.count > 3 {
            grouped = "." + String(whole.suffix(3)) + grouped
            whole = String(whole.dropLast(3))
        }
        let fraction = cents % 100
        return "\(value < 0 ? "-" : "")\(whole)\(grouped),\(fraction < 10 ? "0" : "")\(fraction) €"
    }

    /// Datum `2026-10-01` als „01.10.2026“.
    public static func date(_ iso: String?) -> String {
        guard let iso else { return "" }
        let parts = iso.prefix(10).split(separator: "-")
        guard parts.count == 3 else { return "" }
        return "\(parts[2]).\(parts[1]).\(parts[0])"
    }

    /// Zweite Zeile eines Belegs: Datum und Betrag.
    public static func detail(_ voucher: LexwareVoucher) -> String {
        [date(voucher.voucherDate), euro(voucher.grossAmount)].filter { !$0.isEmpty }.joined(separator: ", ")
    }

    public static func address(_ contact: LexwareBauakteContact) -> String {
        let place = [contact.postalCode, contact.city].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " ")
        return [contact.street ?? "", place].filter { !$0.isEmpty }.joined(separator: ", ")
    }

    public static func differs(_ contact: LexwareBauakteContact, _ fields: String...) -> Bool {
        let differing = contact.differingFields ?? []
        return fields.contains { differing.contains($0) }
    }

    /// Stand des Abgleichs als Text.
    public static func syncText(_ sync: LexwareSyncState?) -> String {
        guard let sync else { return "" }
        let count = sync.deviations?.count ?? 0
        switch sync.state {
        case "synced": return "Abgeglichen"
        case "deviations": return count == 1 ? "1 Abweichung offen" : "\(count) Abweichungen offen"
        case "pending": return "Abgleich steht aus"
        case "error": return "Abgleich fehlgeschlagen"
        case "missing": return "Kontakt in Lexware Office nicht mehr vorhanden"
        case "archived": return "Kontakt in Lexware Office archiviert"
        case "paused": return "Abgleich ruht"
        case "disabled": return "Abgleich ausgeschaltet"
        case "off": return "Änderungsabgleich ausgeschaltet"
        default: return ""
        }
    }

    public static func syncTone(_ sync: LexwareSyncState?) -> LexwareTone {
        switch sync?.state {
        case "synced": .success
        case "deviations", "archived": .warning
        case "pending": .info
        case "error", "missing": .danger
        default: .neutral
        }
    }

    /// „Zuletzt abgeglichen: 26.11.2026“ aus dem Zeitpunkt des Servers.
    public static func syncedAt(_ sync: LexwareSyncState?) -> String? {
        guard let at = sync?.syncedAt, at.count >= 10 else { return nil }
        let day = date(at)
        return day.isEmpty ? nil : "Zuletzt abgeglichen: \(day)"
    }

    /// Anfrage der Prüfung beim Anlegen eines Kunden; ohne Name ab drei Zeichen wird nicht geprüft.
    public static func checkRequest(name: String, company: Bool, street: String = "", postalCode: String = "", city: String = "",
                                    phone: String = "") -> LexwareCheckRequest? {
        func text(_ value: String) -> String? {
            let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
            return trimmed.isEmpty ? nil : trimmed
        }
        guard let trimmed = text(name), trimmed.count >= 3 else { return nil }
        return LexwareCheckRequest(name: trimmed, kind: company ? "company" : "person", phone: text(phone), street: text(street),
                                   postalCode: text(postalCode), city: text(city))
    }

    /// Zeile zu einem Treffer: Kundennummer, Anschrift und Grund der Übereinstimmung.
    public static func candidateLine(_ candidate: LexwareContactCandidate) -> String {
        let contact = candidate.contact
        let place = [contact.postalCode, contact.city].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " ")
        let address = [contact.street ?? "", place].filter { !$0.isEmpty }.joined(separator: ", ")
        let number = contact.customerNumber.map { "Kundennummer \($0)" } ?? "ohne Kundennummer"
        return [number, address, candidate.reasons.joined(separator: ", ")].filter { !$0.isEmpty }.joined(separator: ", ")
    }

    /// Übernehmen geht nur mit dem Recht dazu und wenn der Kontakt noch zu keinem Kunden gehört.
    public static func canImport(_ check: LexwareContactCheck, _ candidate: LexwareContactCandidate) -> Bool {
        check.canImport && candidate.contact.linkedContactId == nil
    }
}

/// Antwort auf das Hochladen eines Eingangsbelegs (Modul „Eingangsbelege“), gekürzt auf das, was die App zeigt.
public struct PurchaseUploadResult: Decodable, Sendable, Equatable {
    public struct Document: Decodable, Sendable, Equatable {
        public let id: UUID
        public let fileName: String
        public let formatName: String
        public let problemCount: Int

        public init(id: UUID, fileName: String, formatName: String, problemCount: Int) {
            self.id = id
            self.fileName = fileName
            self.formatName = formatName
            self.problemCount = problemCount
        }
    }

    public let document: Document
    public let duplicate: Bool?

    public init(document: Document, duplicate: Bool?) {
        self.document = document
        self.duplicate = duplicate
    }
}

public extension Lexware {
    /// Höchstgröße je Beleg (wie Lexware Office).
    static let purchaseMaxBytes = 5 * 1024 * 1024

    /// Meldung nach dem Hochladen eines Eingangsbelegs.
    static func purchaseUploadText(_ result: PurchaseUploadResult) -> String {
        if result.duplicate == true {
            return "Diesen Beleg gibt es schon. Er wurde nicht ein zweites Mal hochgeladen."
        }
        var text = "Beleg hochgeladen (\(result.document.formatName)). Das Büro gibt ihn an Lexware Office weiter."
        if result.document.problemCount > 0 {
            text += " Bei der E-Rechnung fehlen Angaben; das Büro prüft sie."
        }
        return text
    }

    /// Prüfung vor dem Hochladen; liefert die Meldung oder `nil`.
    static func purchaseUploadProblem(byteCount: Int) -> String? {
        if byteCount == 0 { return "Die Datei ist leer." }
        if byteCount > purchaseMaxBytes { return "Der Beleg ist größer als 5 MB. Bitte als kleineres Foto oder PDF hochladen." }
        return nil
    }
}

public extension AuthorizedClient {
    /// Eingangsbeleg hochladen (Foto, PDF oder XRechnung) und der Bauakte zuordnen; der Server liest E-Rechnungen und erkennt
    /// doppelte Dateien. Weitergegeben an Lexware Office wird im Büro.
    func uploadPurchase(_ data: Data, fileName: String, bauakteId: UUID?) async throws(APIError) -> PurchaseUploadResult {
        var query = [URLQueryItem(name: "fileName", value: fileName), URLQueryItem(name: "source", value: "app")]
        if let bauakteId { query.append(URLQueryItem(name: "bauakteId", value: bauakteId.uuidString.lowercased())) }
        return try await send(APIRequest(method: "POST", path: "purchases/documents", query: query, body: data, contentType: "application/octet-stream"))
    }

    /// Rechnungsplan der Bauakte aus den zugeordneten Belegen (`bauakten/{id}/lexware/plan`, auch ohne Modul „Verkauf“);
    /// ältere Server kennen nur den Plan des Verkaufs. Ohne Modul oder Recht liefert der Server einen Fehler.
    func salesPlan(_ bauakteId: UUID) async throws(APIError) -> SalesPlan {
        let id = bauakteId.uuidString.lowercased()
        do {
            return try await get("bauakten/\(id)/lexware/plan")
        } catch {
            return try await get("sales/bauakten/\(id)/plan")
        }
    }

    /// Lexware-Daten der Bauakte: Kontakt des verknüpften Kunden, Abgleichstand und zugeordnete Belege.
    func bauakteLexware(_ bauakteId: UUID) async throws(APIError) -> BauakteLexware {
        try await get("bauakten/\(bauakteId.uuidString.lowercased())/lexware")
    }

    /// Belege zum Zuordnen: ohne Nummer Vorschläge (Adresse, Kunde, Bauvorhaben, Bauaktennummer) und Belege des Kunden,
    /// mit Nummer die freie Suche über die Belegnummer. Nur mit dem Recht „Belege zuordnen“.
    func lexwareCandidates(_ bauakteId: UUID, number: String? = nil) async throws(APIError) -> BauakteVoucherCandidates {
        let query = number.map { [URLQueryItem(name: "number", value: $0)] } ?? [URLQueryItem(name: "refresh", value: "true")]
        return try await get("bauakten/\(bauakteId.uuidString.lowercased())/lexware/candidates", query: query)
    }

    /// Beleg der Bauakte zuordnen (nur in EstrichONE; in Lexware Office ändert sich nichts).
    func assignLexwareVoucher(_ bauakteId: UUID, _ voucher: LexwareVoucherCandidate) async throws(APIError) -> LexwareVoucher {
        try await post("bauakten/\(bauakteId.uuidString.lowercased())/lexware/vouchers/assign",
                       body: AssignLexwareVoucher(lexwareId: voucher.lexwareId, type: voucher.type))
    }

    /// Zuordnung lösen (`linkId` = ID des zugeordneten Belegs in EstrichONE); der Beleg bleibt in Lexware Office unverändert.
    func unassignLexwareVoucher(_ bauakteId: UUID, linkId: String) async throws(APIError) {
        let _: NoContent = try await send(APIRequest(method: "DELETE",
            path: "bauakten/\(bauakteId.uuidString.lowercased())/lexware/vouchers/\(linkId.lowercased())"))
    }

    /// Beleg-PDF, vom Server aus Lexware Office durchgereicht; für Entwürfe meldet der Server, dass es kein PDF gibt.
    func lexwareVoucherPDF(bauakteId: UUID, linkId: String) async throws(APIError) -> Data {
        try await get("bauakten/\(bauakteId.uuidString.lowercased())/lexware/vouchers/\(linkId.lowercased())/document")
    }

    func checkLexwareContact(_ request: LexwareCheckRequest) async throws(APIError) -> LexwareContactCheck {
        try await post("lexware/contacts/check", body: request)
    }

    /// Kontakt aus Lexware Office als Kunde übernehmen: Der Server legt ihn mit den Lexware-Daten an und verknüpft ihn.
    func importLexwareContact(_ lexwareContactId: String) async throws(APIError) -> LexwareImportResult {
        try await post("lexware/contacts/\(lexwareContactId)/import", body: LexwareImportRequest())
    }
}
