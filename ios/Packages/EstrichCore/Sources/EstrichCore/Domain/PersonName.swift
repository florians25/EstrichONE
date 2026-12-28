import Foundation

/// Kurzform von Personennamen für enge Stellen (Heute, Besetzung, Kalender, Bauakte): „Florian Scheibel“ wird „F. Scheibel“.
/// Gleiche Regel wie im Web (personName.ts), auf dem Server und auf Android. Bleiben zwei Personen in der Kurzform gleich
/// (Max und Maria Huber), steht bei beiden der volle Name. Protokolle, Unterschriften und Profil zeigen den vollen Namen.
public enum PersonName {
    /// Namenszusätze, die zum Nachnamen gehören („Anna von der Heide“ wird „A. von der Heide“).
    private static let particles: Set<String> = ["von", "vom", "van", "der", "den", "de", "del", "della", "di", "da", "dos", "du",
                                                 "la", "le", "zu", "zum", "zur", "ten", "ter", "el", "al", "bin"]
    /// Titel vor dem Namen entfallen in der Kurzform.
    private static let titles: Set<String> = ["dr.", "prof.", "dipl.-ing.", "ing.", "herr", "frau"]
    /// Geschütztes Leerzeichen: Initiale und Nachname stehen immer in einer Zeile.
    private static let gap = "\u{00A0}"
    private static let ambiguous = AmbiguousNames()

    /// Alle Personen des Betriebs bekannt machen (aus dem Verzeichnis), damit gleiche Kurzformen erkannt werden.
    public static func register(_ names: [String]) {
        ambiguous.replace(duplicates(names))
    }

    /// „F. Scheibel“; einzelne Wörter und schon gekürzte Namen bleiben unverändert, mehrdeutige Namen stehen voll.
    public static func short(_ name: String) -> String {
        let full = squash(name)
        let short = abbreviate(full)
        return ambiguous.contains(short.lowercased()) ? full : short
    }

    /// Mehrere Personen in Kurzform; gleiche Kurzformen innerhalb der Liste werden ausgeschrieben.
    public static func short(_ names: [String]) -> [String] {
        let same = duplicates(names)
        return names.map { same.contains(abbreviate(squash($0)).lowercased()) ? squash($0) : short($0) }
    }

    /// Aufzählung in Kurzform: „M. Huber, L. Brandl“.
    public static func list(_ names: [String]) -> String {
        short(names).joined(separator: ", ")
    }

    private static func squash(_ name: String) -> String {
        name.split(whereSeparator: \.isWhitespace).joined(separator: " ")
    }

    /// Rechtsformen und „&“: Der Name gehört zu einer Firma, auch wenn der Kunde als Person geführt wird.
    private static let companyWords: Set<String> = ["gmbh", "mbh", "ag", "kg", "kgaa", "ohg", "ug", "gbr", "se", "e.k.", "e.k", "ek", "e.v.", "e.v", "ev", "eg", "&"]

    /// Nachname einer Person („Anna von der Heide“ wird „von der Heide“); Firmen behalten ihren Namen.
    public static func surname(_ name: String, isCompany: Bool = false) -> String {
        let full = squash(name)
        let isFirm = full.contains("&") || full.lowercased().split(whereSeparator: { " ,()".contains($0) }).contains { companyWords.contains(String($0)) }
        if isCompany || isFirm { return full }
        let (words, start, _) = split(full)
        return words[start...].joined(separator: " ")
    }

    private static func abbreviate(_ name: String) -> String {
        let (words, start, note) = split(name)
        guard words.count > 1 else { return name }
        // Der erste Name zählt; Doppelnamen mit Bindestrich behalten beide Anfangsbuchstaben.
        let initial = words[0].split(separator: "-").map { "\($0.prefix(1).uppercased())." }.joined(separator: "-")
        return initial.isEmpty ? name : initial + gap + words[start...].joined(separator: gap) + note
    }

    /// Wörter ohne Titel in der Reihenfolge Vorname, Nachname; `start` ist der Beginn des Nachnamens.
    private static func split(_ name: String) -> (words: [String], start: Int, note: String) {
        // Zusätze in Klammern bleiben stehen: „Max Huber (Leitung)“.
        var core = name
        var note = ""
        if name.hasSuffix(")"), let open = name.firstIndex(of: "(") {
            core = name[..<open].trimmingCharacters(in: .whitespaces)
            note = " " + name[open...]
        }
        let comma = core.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
        if comma.count == 2, !comma[0].isEmpty, !comma[1].isEmpty { core = "\(comma[1]) \(comma[0])" }
        var words = core.split(separator: " ").map(String.init)
        while words.count > 1, titles.contains(words[0].lowercased()) { words.removeFirst() }
        var start = max(words.count - 1, 0)
        while start > 1, particles.contains(words[start - 1].lowercased()) { start -= 1 }
        return (words, start, note)
    }

    private static func duplicates(_ names: [String]) -> Set<String> {
        var owners: [String: Set<String>] = [:]
        for name in names.map(squash) { owners[abbreviate(name).lowercased(), default: []].insert(name.lowercased()) }
        return Set(owners.filter { $0.value.count > 1 }.keys)
    }
}

/// Mehrdeutige Kurzformen des Betriebs, aus allen Aufgaben lesbar.
private final class AmbiguousNames: @unchecked Sendable {
    private let lock = NSLock()
    private var values: Set<String> = []

    func replace(_ new: Set<String>) {
        lock.lock()
        defer { lock.unlock() }
        values = new
    }

    func contains(_ value: String) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        return values.contains(value)
    }
}
