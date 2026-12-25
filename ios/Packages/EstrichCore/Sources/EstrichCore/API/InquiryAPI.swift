import Foundation

/// Stand einer Anfrage; Unbekanntes (neuerer Server) gilt als offen.
public enum InquiryStatus: String, Codable, Sendable, CaseIterable, Identifiable {
    case open, inProgress, converted, cancelled

    public var id: String { rawValue }

    public init(from decoder: any Decoder) throws {
        self = InquiryStatus(rawValue: try decoder.singleValueContainer().decode(String.self)) ?? .open
    }

    public var title: String {
        switch self {
        case .open: "Offen"
        case .inProgress: "In Bearbeitung"
        case .converted: "Bauakte erstellt"
        case .cancelled: "Abgebrochen"
        }
    }
}

/// Anfrage aus Webformular, Telefon oder E-Mail (`GET calls?kind=inquiry`).
public struct Inquiry: Decodable, Sendable, Equatable, Identifiable {
    public static let readPermission = "contacts.read"
    public static let editPermission = "contacts.edit"

    public let id: UUID
    public let number: String?
    public let source: String
    public let callerName: String?
    public let callerPhone: String?
    public let callerEmail: String?
    public let company: String?
    public let subject: String?
    public let notes: String?
    public let inquiryStatus: InquiryStatus
    public let areaSquareMeters: Double?
    public let screedType: String?
    public let desiredStart: String?
    public let siteStreet: String?
    public let sitePostalCode: String?
    public let siteCity: String?
    public let convertedBauakteId: UUID?
    public let convertedBauakteNumber: String?
    public let handledByName: String?
    public let calledAt: Date
    public let formName: String?
    /// Kunde hat zuletzt geschrieben und wartet auf Antwort.
    public let awaitingReply: Bool

    /// Anfragen sind sichtbar mit Modul „Anrufe und Anfragen“ und dem Recht „Kunden sehen“.
    public static func isVisible(modules: AppModules, permissions: Set<String>) -> Bool {
        modules.isOn(AppModules.calls) && permissions.contains(readPermission)
    }

    public var title: String { Self.filled(company) ?? Self.filled(callerName) ?? "Ohne Namen" }
    public var isOpen: Bool { inquiryStatus == .open || inquiryStatus == .inProgress }

    /// Straße in der ersten, Postleitzahl und Ort in der zweiten Zeile.
    public var address: String? {
        let town = Self.filled([sitePostalCode, siteCity].compactMap(Self.filled).joined(separator: " "))
        return Self.filled([Self.filled(siteStreet), town].compactMap { $0 }.joined(separator: "\n"))
    }

    public var area: String? {
        areaSquareMeters.map { $0.formatted(.number.precision(.fractionLength(0...2)).locale(Locale(identifier: "de_DE"))) + " m²" }
    }

    /// Zweite Zeile der Liste: Betreff, Ort und Fläche.
    public var summary: String { [Self.filled(subject), Self.filled(siteCity), area].compactMap { $0 }.joined(separator: ", ") }

    public var sourceTitle: String {
        switch source {
        case "website": formName.map { "Webformular \($0)" } ?? "Webformular"
        case "phone": "Telefon"
        case "email": "E-Mail"
        case "personal": "Persönlich"
        default: "Sonstiges"
        }
    }

    /// Wartende Kunden zuerst, dann die neuesten; Suche in Name, Betreff, Ort und Nummer.
    public static func sorted(_ items: [Inquiry], search: String = "") -> [Inquiry] {
        let text = search.trimmingCharacters(in: .whitespaces).lowercased()
        return items
            .filter { item in
                text.isEmpty || [item.number, item.callerName, item.company, item.subject, item.siteCity].contains { $0?.lowercased().contains(text) == true }
            }
            .sorted { $0.awaitingReply != $1.awaitingReply ? $0.awaitingReply : $0.calledAt > $1.calledAt }
    }

    static func filled(_ text: String?) -> String? {
        guard let text = text?.trimmingCharacters(in: .whitespacesAndNewlines), !text.isEmpty else { return nil }
        return text
    }
}

public struct InquiryAnswer: Decodable, Sendable, Equatable {
    public let label: String
    public let value: String
}

public struct InquiryFile: Decodable, Sendable, Equatable, Hashable, Identifiable {
    public let id: UUID
    public let name: String
    public let contentType: String
    public let sizeBytes: Int64

    public var isImage: Bool { contentType.hasPrefix("image/") }
    public var contentPath: String { "files/\(id.uuidString.lowercased())/content" }
}

/// Verlauf: Eingang, Status, Notiz, Nachricht an den Kunden, Antwort des Kunden, E-Mail.
public struct InquiryEntry: Decodable, Sendable, Equatable, Identifiable {
    public let id: UUID
    public let kind: String
    public let text: String?
    public let status: InquiryStatus?
    public let userName: String?
    public let at: Date

    public var isFromCustomer: Bool { kind == "customerMessage" }
    public var isNote: Bool { kind == "note" }
    public var isMessage: Bool { isFromCustomer || isNote || kind == "messageToCustomer" }

    /// Zeile für Ereignisse ohne Sprechblase.
    public var eventText: String {
        switch kind {
        case "received": "Anfrage eingegangen"
        case "statusChanged": "Status: \(status?.title ?? "geändert")"
        case "assigned": text.map { "Zuständig: \($0)" } ?? "Zuständigkeit geändert"
        case "converted": ["Bauakte erstellt", text].compactMap { $0 }.joined(separator: ", ")
        default: text ?? ""
        }
    }
}

public struct InquiryDetail: Decodable, Sendable, Equatable {
    public let inquiry: Inquiry
    public let answers: [InquiryAnswer]
    public let entries: [InquiryEntry]
    public let files: [InquiryFile]
    public let statusUrl: String?
    public let canMail: Bool
    /// `on`: Bei einem neuen Stand bekommt der Kunde eine E-Mail.
    public let updateMails: String?

    /// Verlauf vom ältesten zum neuesten Eintrag.
    public var history: [InquiryEntry] { entries.sorted { $0.at < $1.at } }
    /// Eine Nachricht erreicht den Kunden per E-Mail oder im Kundenportal; sonst sind nur Notizen möglich.
    public var canReply: Bool { canMail || statusUrl != nil }
    public var notifiesCustomer: Bool { updateMails == "on" }

    /// Wohin eine Antwort geht, für die Zeile am Eingabefeld.
    public var replyHint: String {
        switch (canMail, statusUrl != nil) {
        case (true, true): "Der Kunde bekommt eine E-Mail und sieht die Nachricht im Kundenportal."
        case (true, false): "Der Kunde bekommt eine E-Mail."
        case (false, true): "Der Kunde sieht die Nachricht nur im Kundenportal, eine E-Mail ist nicht möglich."
        case (false, false): "Antworten ist nicht möglich: Es fehlt die E-Mail-Adresse des Kunden oder das E-Mail-Konto des Betriebs."
        }
    }
}

private struct InquiryMessageBody: Encodable, Sendable { let text: String; let byMail: Bool }
private struct InquiryNoteBody: Encodable, Sendable { let text: String }
private struct InquiryStatusBody: Encodable, Sendable { let status: InquiryStatus; let notifyCustomer: Bool }

extension AuthorizedClient {
    public func inquiries(openOnly: Bool) async throws(APIError) -> [Inquiry] {
        var query = [URLQueryItem(name: "kind", value: "inquiry"), URLQueryItem(name: "limit", value: "500")]
        if openOnly { query.append(URLQueryItem(name: "open", value: "true")) }
        return try await get("calls", query: query)
    }

    public func inquiry(_ id: UUID) async throws(APIError) -> InquiryDetail {
        try await get("inquiries/\(id.key)")
    }

    /// Nachricht an den Kunden: Kundenportal und, wenn möglich, E-Mail.
    public func answerInquiry(_ id: UUID, text: String, byMail: Bool) async throws(APIError) -> InquiryDetail {
        try await post("inquiries/\(id.key)/messages", body: InquiryMessageBody(text: text, byMail: byMail))
    }

    public func addInquiryNote(_ id: UUID, text: String) async throws(APIError) -> InquiryDetail {
        try await post("inquiries/\(id.key)/notes", body: InquiryNoteBody(text: text))
    }

    /// Stand setzen; die E-Mail an den Kunden geht nur hinaus, wenn der Betrieb sie freigegeben hat.
    public func setInquiryStatus(_ id: UUID, _ status: InquiryStatus, notifyCustomer: Bool) async throws(APIError) -> InquiryDetail {
        let _: Inquiry = try await post("calls/\(id.key)/status", body: InquiryStatusBody(status: status, notifyCustomer: notifyCustomer))
        return try await inquiry(id)
    }
}
