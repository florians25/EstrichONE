import Foundation

/// Vorgeschlagener Empfänger aus der Bauakte (Kunde, Ansprechpartner, Beteiligte).
public struct CustomerMailRecipientOption: Decodable, Sendable, Equatable, Hashable, Identifiable {
    public let name: String
    public let address: String
    /// Herkunft für die Anzeige, z. B. „Kunde“ oder „Architekt“.
    public let source: String
    public let preselected: Bool

    public var id: String { address.lowercased() }

    public init(name: String, address: String, source: String, preselected: Bool) {
        self.name = name
        self.address = address
        self.source = source
        self.preselected = preselected
    }
}

/// Anhang aus der Bauakte: gespeichertes Dokument (`file:{id}`) oder Bericht, der beim Senden erzeugt wird (`report:…`).
public struct CustomerMailAttachmentOption: Decodable, Sendable, Equatable, Hashable, Identifiable {
    public let key: String
    public let name: String
    public let group: String
    public let sizeBytes: Int64?

    public var id: String { key }

    public init(key: String, name: String, group: String, sizeBytes: Int64? = nil) {
        self.key = key
        self.name = name
        self.group = group
        self.sizeBytes = sizeBytes
    }
}

/// Vorlage mit bereits eingesetzten Angaben der Bauakte; `{{dokumente}}` ersetzt der Server beim Senden durch die Anhänge.
public struct CustomerMailTemplate: Decodable, Sendable, Equatable, Hashable, Identifiable {
    public let key: String
    public let name: String
    public let subject: String
    public let body: String

    public var id: String { key }

    public init(key: String, name: String, subject: String, body: String) {
        self.key = key
        self.name = name
        self.subject = subject
        self.body = body
    }
}

/// Auswahl „Senden als“: `name` ist der Anzeigename im Absender (immer der Betrieb), `replyTo` die Adresse für Antworten.
/// `kind`: `account` (Postfach des Kontos), `list` (Firmenadresse) oder `own` (eigene Adresse).
public struct MailSenderOption: Decodable, Sendable, Equatable, Hashable, Identifiable {
    public let address: String
    public let name: String
    public let kind: String
    public let sendAs: Bool
    public let replyTo: String
    public let isDefault: Bool

    public var id: String { address }
    public var label: String { name.isEmpty ? address : "\(name) <\(address)>" }

    public init(address: String, name: String, kind: String = "list", sendAs: Bool = false, replyTo: String, isDefault: Bool = false) {
        self.address = address
        self.name = name
        self.kind = kind
        self.sendAs = sendAs
        self.replyTo = replyTo
        self.isDefault = isDefault
    }
}

/// Antwort von `GET bauakten/{id}/mail/compose`: alles für das Blatt „Per E-Mail senden“.
public struct CustomerMailCompose: Decodable, Sendable, Equatable {
    /// Versand möglich; sonst erklärt `hint`, was fehlt (E-Mail-Konto in der Verwaltung einrichten).
    public let configured: Bool
    public let transport: String?
    public let senderAddress: String?
    public let hint: String?
    public let recipients: [CustomerMailRecipientOption]
    public let attachments: [CustomerMailAttachmentOption]
    public let templates: [CustomerMailTemplate]
    public let defaultTemplateKey: String
    /// Adresse des angemeldeten Benutzers für „Kopie an mich“.
    public let userEmail: String?
    /// Erlaubte Absender („Senden als“); nur diese nimmt der Server an.
    public let senders: [MailSenderOption]?
    public let defaultSender: String?

    public init(configured: Bool, transport: String? = nil, senderAddress: String? = nil, hint: String? = nil,
                recipients: [CustomerMailRecipientOption], attachments: [CustomerMailAttachmentOption], templates: [CustomerMailTemplate],
                defaultTemplateKey: String, userEmail: String? = nil, senders: [MailSenderOption]? = nil, defaultSender: String? = nil) {
        self.configured = configured
        self.transport = transport
        self.senderAddress = senderAddress
        self.hint = hint
        self.recipients = recipients
        self.attachments = attachments
        self.templates = templates
        self.defaultTemplateKey = defaultTemplateKey
        self.userEmail = userEmail
        self.senders = senders
        self.defaultSender = defaultSender
    }
}

public struct CustomerMailAddress: Codable, Sendable, Equatable {
    public let address: String
    public let name: String?

    public init(address: String, name: String? = nil) {
        self.address = address
        self.name = name
    }
}

/// Anfrage an `POST bauakten/{id}/mail` (gleicher Endpunkt wie die Weboberfläche).
public struct CustomerMailSendRequest: Encodable, Sendable, Equatable {
    public let to: [CustomerMailAddress]
    public let subject: String
    public let body: String
    public let attachments: [String]
    public let templateKey: String?
    public let copyToMe: Bool
    public let replyToMe: Bool
    /// „Senden als“; leer = Standard-Absender.
    public let senderAddress: String?
}

public struct CustomerMailSendResponse: Decodable, Sendable, Equatable {
    /// `queued`, sonst Grund (z. B. `notConfigured`).
    public let outcome: String
    public let mailId: UUID?
    public let message: String?
}

/// Entwurf im Blatt „Per E-Mail senden“: Auswahl, Vorlage und Prüfung, ohne Oberfläche.
public struct CustomerMailDraft: Equatable, Sendable {
    /// Recht für den Versand an Kunden (Web und Apps).
    public static let permission = "mail.send.customer"
    public static let maxRecipients = 20

    public var selected: Set<String>
    /// Weitere Adressen, getrennt durch Komma, Semikolon, Leerzeichen oder Zeilenumbruch.
    public var extra = ""
    public var templateKey: String
    public var subject: String
    public var body: String
    public var attachments: Set<String>
    public var copyToMe = false
    /// Gewählter Absender („Senden als“); leer = Standard-Absender.
    public var senderAddress: String?

    public init(compose: CustomerMailCompose, attachment: String? = nil) {
        selected = Set(compose.recipients.filter(\.preselected).map(\.id))
        let initial = attachment.flatMap { key in compose.attachments.first { $0.key == key } }
        // Mit gewähltem Dokument passt die Vorlage „Unterlagen“ (falls vorhanden) besser als die allgemeine Nachricht.
        let preferred = initial == nil ? compose.defaultTemplateKey : "customer.documents"
        let template = compose.templates.first { $0.key == preferred } ?? compose.templates.first { $0.key == compose.defaultTemplateKey }
            ?? compose.templates.first
        templateKey = template?.key ?? ""
        subject = template?.subject ?? ""
        body = template?.body ?? ""
        attachments = initial.map { [$0.key] } ?? []
        senderAddress = compose.defaultSender ?? compose.senders?.first(where: \.isDefault)?.address
    }

    /// Gewählter Absender aus der Liste des Servers (für die Anzeige „Antworten an“).
    public func sender(in compose: CustomerMailCompose) -> MailSenderOption? {
        let list = compose.senders ?? []
        return list.first { $0.address == senderAddress } ?? list.first(where: \.isDefault) ?? list.first
    }

    /// Vorlage übernehmen (Betreff und Text werden ersetzt).
    public mutating func apply(_ template: CustomerMailTemplate) {
        templateKey = template.key
        subject = template.subject
        body = template.body
    }

    public static func parse(_ text: String) -> [String] {
        text.split(whereSeparator: { ",; \n\t".contains($0) }).map { String($0) }.filter { !$0.isEmpty }
    }

    /// Einfache Prüfung wie im Web; der Server prüft streng (u. a. keine Steuerzeichen, genau eine Adresse).
    public static func isValidAddress(_ address: String) -> Bool {
        guard address.count <= 254, !address.contains(where: { $0.isWhitespace || "<>\",;()[]\\".contains($0) }) else { return false }
        let parts = address.split(separator: "@", omittingEmptySubsequences: false)
        guard parts.count == 2, !parts[0].isEmpty, parts[1].contains("."), !parts[1].hasPrefix("."), !parts[1].hasSuffix(".") else { return false }
        return true
    }

    /// Alle Empfänger (gewählte Vorschläge und weitere Adressen), ohne Doppelte.
    public func recipients(from options: [CustomerMailRecipientOption]) -> [CustomerMailAddress] {
        var seen = Set<String>()
        var result: [CustomerMailAddress] = []
        for option in options where selected.contains(option.id) && seen.insert(option.id).inserted {
            result.append(CustomerMailAddress(address: option.address, name: option.name.isEmpty ? nil : option.name))
        }
        for address in Self.parse(extra) where seen.insert(address.lowercased()).inserted {
            result.append(CustomerMailAddress(address: address))
        }
        return result
    }

    /// Grund, warum noch nicht gesendet werden kann; `nil` = bereit.
    public func problem(options: [CustomerMailRecipientOption]) -> String? {
        let invalid = Self.parse(extra).filter { !Self.isValidAddress($0) }
        if let first = invalid.first { return "„\(first)“ ist keine gültige E-Mail-Adresse." }
        let count = recipients(from: options).count
        if count == 0 { return "Bitte mindestens einen Empfänger wählen." }
        if count > Self.maxRecipients { return "Höchstens \(Self.maxRecipients) Empfänger je E-Mail." }
        if subject.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { return "Bitte einen Betreff eingeben." }
        if body.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { return "Bitte einen Text eingeben." }
        return nil
    }

    public func request(options: [CustomerMailRecipientOption], attachmentOrder: [CustomerMailAttachmentOption]) -> CustomerMailSendRequest {
        CustomerMailSendRequest(
            to: recipients(from: options),
            subject: subject.replacingOccurrences(of: "\r", with: " ").replacingOccurrences(of: "\n", with: " ").trimmingCharacters(in: .whitespaces),
            body: body, attachments: attachmentOrder.map(\.key).filter { attachments.contains($0) },
            templateKey: templateKey.isEmpty ? nil : templateKey, copyToMe: copyToMe, replyToMe: false,
            senderAddress: senderAddress?.isEmpty == false ? senderAddress : nil)
    }
}

extension AuthorizedClient {
    /// Empfänger, Vorlagen und Anhänge für „Per E-Mail senden“; nur online.
    public func customerMailCompose(bauakteId: UUID) async throws(APIError) -> CustomerMailCompose {
        try await get("bauakten/\(bauakteId.key)/mail/compose")
    }

    /// E-Mail an Kunden bzw. Beteiligte in die Warteschlange des Servers stellen (Verlauf in der Bauakte).
    public func sendCustomerMail(bauakteId: UUID, _ request: CustomerMailSendRequest) async throws(APIError) -> CustomerMailSendResponse {
        try await post("bauakten/\(bauakteId.key)/mail", body: request)
    }
}
