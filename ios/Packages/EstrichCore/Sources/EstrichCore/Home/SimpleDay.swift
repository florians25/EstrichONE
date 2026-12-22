import Foundation

/// „Einfache Ansicht“: Der Tag in ganzen, kurzen Sätzen, zum Lesen in großer Schrift und zum Vorlesen. Gleich in beiden Apps.
public enum SimpleDay {
    public struct Job: Equatable, Sendable {
        public var title: String
        public var start: String?
        public var end: String?
        public var address: String?
        public var activity: String
        /// „mit Ben Beispiel“ bzw. „allein eingeteilt“.
        public var colleagues: String?
        public var openTasks: String?
        public var notes: String?
        public var warnings: [String]

        public init(title: String, start: String? = nil, end: String? = nil, address: String? = nil, activity: String,
                    colleagues: String? = nil, openTasks: String? = nil, notes: String? = nil, warnings: [String] = []) {
            self.title = title
            self.start = start
            self.end = end
            self.address = address
            self.activity = activity
            self.colleagues = colleagues
            self.openTasks = openTasks
            self.notes = notes
            self.warnings = warnings
        }
    }

    /// „Von 7:00 bis 13:00 Uhr“, „Ab 7:00 Uhr“, „Den ganzen Tag“.
    public static func timeText(start: String?, end: String?) -> String {
        switch (clock(start), clock(end)) {
        case let (start?, end?): "Von \(start) bis \(end) Uhr"
        case let (start?, nil): "Ab \(start) Uhr"
        default: "Den ganzen Tag"
        }
    }

    /// „Sie arbeiten mit Ben Beispiel.“ bzw. „Sie arbeiten heute allein.“; ohne Angabe nichts.
    public static func colleaguesText(_ colleagues: String?) -> String? {
        guard let colleagues, !colleagues.isEmpty else { return nil }
        return colleagues.hasPrefix("mit ") ? "Sie arbeiten \(colleagues)." : "Sie arbeiten heute allein."
    }

    /// Text zum Vorlesen: alle Angaben eines Einsatzes in ganzen Sätzen.
    public static func spokenText(_ job: Job) -> String {
        var parts = ["Ihre Baustelle: \(job.title)", timeText(start: job.start, end: job.end)]
        if let address = clean(job.address) { parts.append("Adresse: \(address)") }
        if let activity = clean(job.activity) { parts.append("Arbeit: \(activity)") }
        if let colleagues = colleaguesText(job.colleagues) { parts.append(colleagues) }
        parts += job.warnings.compactMap { clean($0).map { "Achtung: \($0)" } }
        if let open = clean(job.openTasks) { parts.append("Noch zu tun: \(open)") }
        if let notes = clean(job.notes) { parts.append("Hinweis vom Büro: \(notes)") }
        return parts.map { sentence($0) }.joined(separator: " ")
    }

    /// Führende Null weg: „07:00“ wird „7:00“.
    private static func clock(_ value: String?) -> String? {
        guard let value = clean(value) else { return nil }
        let short = String(value.prefix(5))
        return short.hasPrefix("0") ? String(short.dropFirst()) : short
    }

    private static func clean(_ value: String?) -> String? {
        guard let value else { return nil }
        let text = value.split(whereSeparator: \.isWhitespace).joined(separator: " ")
        return text.isEmpty ? nil : text
    }

    private static func sentence(_ text: String) -> String {
        guard let last = text.last else { return text }
        return ".!?".contains(last) ? text : text + "."
    }
}

/// Firmendaten (`GET /company`), hier für „Büro anrufen“.
public struct CompanyContact: Codable, Equatable, Sendable {
    public let name: String
    public let phone: String?

    public init(name: String, phone: String?) {
        self.name = name
        self.phone = phone
    }
}

extension AuthorizedClient {
    public func companyContact() async throws(APIError) -> CompanyContact {
        try await get("company")
    }
}
