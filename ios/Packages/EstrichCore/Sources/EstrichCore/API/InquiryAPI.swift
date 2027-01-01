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

/// Reiter der Anfragenliste.
public enum InquiryFilter: String, CaseIterable, Sendable, Identifiable {
    case open, inProgress, done

    public var id: String { rawValue }
    public var title: String {
        switch self {
        case .open: "Offen"
        case .inProgress: "In Arbeit"
        case .done: "Erledigt"
        }
    }

    public func contains(_ status: InquiryStatus) -> Bool {
        switch self {
        case .open: status == .open
        case .inProgress: status == .inProgress
        case .done: status == .converted || status == .cancelled
        }
    }
}

/// Anfrage aus Webformular, Telefon oder E-Mail (`GET calls?kind=inquiry`).
public struct Inquiry: Decodable, Sendable, Equatable, Identifiable {
    public static let readPermission = "contacts.read"
    public static let editPermission = "contacts.edit"
    public static let convertPermission = "bauakten.create"

    public let id: UUID
    public let number: String?
    public let source: String
    public let callerName: String?
    public let callerPhone: String?
    public let callerEmail: String?
    public let company: String?
    public let customerId: UUID?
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

    /// Zeile der Liste: Gewünschtes, Fläche und Ort.
    public var wish: String {
        let town = Self.filled([sitePostalCode, siteCity].compactMap(Self.filled).joined(separator: " "))
        return [Self.filled(subject) ?? Self.filled(screedType), area, town].compactMap { $0 }.joined(separator: ", ")
    }

    /// „Wunschtermin ab 18. Januar“.
    public var wishedStart: String? {
        guard let desiredStart, let day = CalendarDay.date(String(desiredStart.prefix(10))) else { return nil }
        return "Wunschtermin ab " + day.formatted(.dateTime.day().month(.wide).locale(Locale(identifier: "de_DE")))
    }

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

    /// Nach Eingang gegliedert: Heute, Diese Woche, Früher; leere Gruppen entfallen.
    public static func grouped(_ items: [Inquiry], now: Date = .now, calendar: Calendar = .current) -> [(title: String, items: [Inquiry])] {
        func group(_ item: Inquiry) -> Int {
            if calendar.isDate(item.calledAt, inSameDayAs: now) { return 0 }
            return calendar.isDate(item.calledAt, equalTo: now, toGranularity: .weekOfYear) ? 1 : 2
        }
        return ["Heute", "Diese Woche", "Früher"].enumerated().compactMap { index, title in
            let part = items.filter { group($0) == index }
            return part.isEmpty ? nil : (title, part)
        }
    }

    /// Angabe ohne Leerzeichen am Rand; `nil`, wenn leer.
    public static func text(_ value: String?) -> String? { filled(value) }

    /// Gleicher Kunde: gleiche Telefonnummer, E-Mail-Adresse oder gleicher Name.
    public func matches(_ contact: Contact) -> Bool {
        func digits(_ text: String?) -> String { String((text ?? "").filter(\.isNumber).suffix(8)) }
        let phone = digits(callerPhone)
        if phone.count >= 6, contact.phones.contains(where: { digits($0.number) == phone }) || digits(contact.phone) == phone { return true }
        if let mail = Self.filled(callerEmail)?.lowercased(), contact.email?.lowercased() == mail { return true }
        return contact.name.compare(title, options: [.caseInsensitive, .diacriticInsensitive]) == .orderedSame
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

/// Anfrage in eine Bauakte umwandeln (`POST calls/{id}/convert`). Leere Angaben lässt der Server unverändert.
public struct InquiryConversion: Codable, Sendable, Equatable {
    public var title: String
    /// Vorhandener Kunde; ohne Auswahl legt der Server den Anfragenden als neuen Kunden an.
    public var customerId: UUID?
    public var createCustomer = true
    public var siteStreet: String
    public var sitePostalCode: String
    public var siteCity: String
    public var callerName: String
    public var phone: String
    public var email: String
    /// `planned` (beauftragt) oder `inquiry` (noch kein Auftrag).
    public var status = "planned"
    public var copyFiles = true
    public var notifyCustomer: Bool

    public init(_ detail: InquiryDetail) {
        let item = detail.inquiry
        func text(_ value: String?) -> String { Inquiry.filled(value) ?? "" }
        let name = text(item.company).isEmpty ? text(item.callerName) : text(item.company)
        let suggested = SiteTitle.suggest(customer: name, isCompany: !text(item.company).isEmpty, street: item.siteStreet, city: item.siteCity)
        title = suggested.isEmpty ? text(item.subject) : suggested
        customerId = item.customerId
        siteStreet = text(item.siteStreet)
        sitePostalCode = text(item.sitePostalCode)
        siteCity = text(item.siteCity)
        callerName = text(item.callerName)
        phone = text(item.callerPhone)
        email = text(item.callerEmail)
        notifyCustomer = detail.notifiesCustomer
    }

    public var isValid: Bool {
        let mail = email.trimmingCharacters(in: .whitespaces)
        return !title.trimmingCharacters(in: .whitespaces).isEmpty && title.count <= 200 && (mail.isEmpty || (mail.contains("@") && mail.contains(".")))
    }
}

public struct InquiryConversionResult: Decodable, Sendable, Equatable {
    public let bauakteId: UUID
    public let bauakteNumber: String?
    public let filesFailed: Int?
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

    public func convertInquiry(_ id: UUID, _ input: InquiryConversion) async throws(APIError) -> InquiryConversionResult {
        try await post("calls/\(id.key)/convert", body: input)
    }

    /// Stand setzen; die E-Mail an den Kunden geht nur hinaus, wenn der Betrieb sie freigegeben hat.
    public func setInquiryStatus(_ id: UUID, _ status: InquiryStatus, notifyCustomer: Bool) async throws(APIError) -> InquiryDetail {
        let _: Inquiry = try await post("calls/\(id.key)/status", body: InquiryStatusBody(status: status, notifyCustomer: notifyCustomer))
        return try await inquiry(id)
    }
}
