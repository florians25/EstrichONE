import Foundation

/// Tagesberichte einer Bauakte als Liste (Tablet): je Bericht eine Zeile mit Datum, Erfasst von, Anzahl Fotos und Videos,
/// „Noch zu tun“ ja oder nein und Status; aufgeklappt Was wurde gemacht, Noch zu tun, Anmerkungen, Kurzfragen mit Antworten
/// und die Fotos. Neuester Bericht oben. Wetter und Arbeitszeiten gehören nicht in die Übersicht (wie Android).
public enum DiaryReportList {
    /// Status eines Berichts in Worten (Übertragung und Unterschrift).
    public enum Status: String, Sendable {
        case problem, waiting, signed, transferred

        public var title: String {
            switch self {
            case .problem: "Bitte prüfen"
            case .waiting: "Wartet auf Übertragung"
            case .signed: "Unterschrieben"
            case .transferred: "Übertragen"
            }
        }
    }

    /// Kurzfrage mit Antwort („Baustelle besenrein hinterlassen?“, „Ja“).
    public struct Answer: Equatable, Sendable, Identifiable {
        public let key: String
        public let question: String
        public let answer: String
        public var id: String { key }
    }

    public struct Row: Identifiable, Equatable, Sendable {
        public let id: UUID
        /// Kalendertag (`yyyy-MM-dd`).
        public let day: String
        public let author: String
        public let photoCount: Int
        public let videoCount: Int
        public let hasOpenTasks: Bool
        public let status: Status
        /// „Was wurde gemacht?“
        public let done: String?
        public let openTasks: String?
        public let remarks: String?
        public let answers: [Answer]
        /// Fotos und Videos des Berichts (Reihenfolge wie erfasst).
        public let mediaIds: [UUID]

        /// „3 Fotos, 1 Video“, ohne Medien „Keine“.
        public var mediaText: String { DiaryReportList.mediaText(photos: photoCount, videos: videoCount) }
        /// Spalte „Noch zu tun“.
        public var openTasksText: String { hasOpenTasks ? "Ja" : "Nein" }
    }

    /// Ohne bekannten Namen (z. B. Verzeichnis noch nicht geladen).
    public static let unknownAuthor = "Nicht bekannt"

    /// Zeilen, neuester Bericht oben (Tag, dann Zeitpunkt der Erfassung).
    /// - Parameters:
    ///   - names: Anzeigenamen der Benutzer (Verzeichnis).
    ///   - questions: Kurzfragen aus dem Formular „Bautagebuch“ (mit Nachfragen bei „Ja“).
    public static func rows(_ entries: [DiaryEntry], names: [UUID: String], questions: [DiaryForm.Question]) -> [Row] {
        entries.sorted { a, b in
            a.day != b.day ? a.day > b.day : (a.createdAt ?? .distantPast) > (b.createdAt ?? .distantPast)
        }
        .map { entry in
            Row(id: entry.id, day: entry.day,
                author: entry.authorUserId.flatMap { names[$0] }.flatMap { DiaryJournal.clean($0) } ?? unknownAuthor,
                photoCount: entry.photoFileIds.count, videoCount: entry.videoFileIds.count,
                hasOpenTasks: DiaryJournal.clean(entry.journal.openTasks) != nil,
                status: status(entry),
                done: DiaryJournal.clean(entry.text), openTasks: DiaryJournal.clean(entry.journal.openTasks),
                remarks: DiaryJournal.clean(entry.journal.remarks),
                answers: answers(entry.journal.values, questions: questions),
                mediaIds: entry.photoFileIds + entry.videoFileIds)
        }
    }

    /// Übertragungsproblem vor „wartet“, danach Unterschrift, sonst übertragen.
    public static func status(_ entry: DiaryEntry) -> Status {
        switch entry.syncState {
        case .problem: .problem
        case .pending: .waiting
        case .synced: entry.hasSignature ? .signed : .transferred
        }
    }

    public static func mediaText(photos: Int, videos: Int) -> String {
        var parts: [String] = []
        if photos > 0 { parts.append(photos == 1 ? "1 Foto" : "\(photos) Fotos") }
        if videos > 0 { parts.append(videos == 1 ? "1 Video" : "\(videos) Videos") }
        return parts.isEmpty ? "Keine" : parts.joined(separator: ", ")
    }

    /// Beantwortete Kurzfragen in der Reihenfolge der Stammdaten; Nachfragen nur, wenn die Frage mit „Ja“ beantwortet ist.
    public static func answers(_ values: [String: JSONValue], questions: [DiaryForm.Question]) -> [Answer] {
        questions.flatMap { question -> [Answer] in
            var list: [Answer] = []
            if let text = answerText(question.field, values[question.field.key]) {
                list.append(Answer(key: question.field.key, question: question.field.label, answer: text))
            }
            if values[question.field.key]?.bool == true {
                list += question.followUps.compactMap { field in
                    answerText(field, values[field.key]).map { Answer(key: field.key, question: field.label, answer: $0) }
                }
            }
            return list
        }
    }

    /// Antwort in Worten: „Ja“ bzw. „Nein“, Zahlen mit Komma und Einheit, Text wie erfasst.
    public static func answerText(_ field: DiaryForm.Field, _ value: JSONValue?) -> String? {
        guard let value else { return nil }
        let unit = DiaryJournal.clean(field.unit)
        switch value {
        case let .bool(flag): return flag ? "Ja" : "Nein"
        case let .number(amount): return [Self.number(amount), unit].compactMap { $0 }.joined(separator: " ")
        case let .string(text):
            guard let clean = DiaryJournal.clean(text) else { return nil }
            return [clean, unit].compactMap { $0 }.joined(separator: " ")
        default: return nil
        }
    }

    /// Zahl in deutscher Schreibweise, höchstens zwei Nachkommastellen („12,5“, „68“).
    static func number(_ value: Double) -> String {
        if value.rounded() == value, abs(value) < 1e12 { return String(Int(value)) }
        var text = String(format: "%.2f", value)
        while text.hasSuffix("0") { text.removeLast() }
        if text.hasSuffix(".") { text.removeLast() }
        return text.replacingOccurrences(of: ".", with: ",")
    }
}
