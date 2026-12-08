import Foundation

/// Geschosse zur Auswahl mit einem Tipp (wie `Floors` im Android-Kern): zuerst die Geschosse der Bauakte (Formularfeld
/// „Geschosse“, z. B. „KG, EG, OG“ oder „EG bis 3. OG“, und die Geschosse der Räume), dahinter die übliche Liste. Sortiert
/// wird in der Reihenfolge des Baus: Tiefgarage, Keller, Erdgeschoss, Garage, Obergeschosse, Dach, Außenbereich. Getippt wird ein
/// Geschoss nur im Ausnahmefall („Weitere …“); vorhandene freie Werte bleiben erhalten und erscheinen in der Liste.
public enum FloorChoice {
    /// Übliche Geschosse, immer vollständig angeboten.
    public static let standard = ["KG", "EG", "OG", "1. OG", "2. OG", "3. OG", "DG", "Spitzboden", "Tiefgarage", "Garage", "Außenbereich"]

    private static let aliases: [String: String] = [
        "KELLER": "KG", "KELLERGESCHOSS": "KG", "ERDGESCHOSS": "EG", "OBERGESCHOSS": "OG", "DACHGESCHOSS": "DG",
        "UNTERGESCHOSS": "UG", "TG": "Tiefgarage", "AUSSEN": "Außenbereich",
    ]

    /// Vergleichsschlüssel: groß, ohne Leerzeichen („1. og“ und „1.OG“ sind gleich).
    public static func key(_ floor: String?) -> String {
        (floor ?? "").filter { !$0.isWhitespace }.uppercased()
    }

    /// Nummer eines Obergeschosses aus dem Schlüssel („2.OG“, „2OG“ → 2).
    private static func upperNumber(_ key: String) -> Int? {
        guard key.hasSuffix("OG") else { return nil }
        var digits = String(key.dropLast(2))
        if digits.hasSuffix(".") { digits.removeLast() }
        guard (1...2).contains(digits.count), digits.allSatisfy(\.isASCII), let number = Int(digits) else { return nil }
        return number
    }

    /// Einheitliche Schreibweise („eg“ → „EG“, „1.og“ → „1. OG“, „Erdgeschoss“ → „EG“); Unbekanntes bleibt, nur getrimmt.
    public static func normalize(_ floor: String?) -> String? {
        let text = (floor ?? "").split(whereSeparator: \.isWhitespace).joined(separator: " ")
        guard !text.isEmpty else { return nil }
        let key = key(text)
        if let known = standard.first(where: { Self.key($0) == key }) { return known }
        if key == "UG" { return "UG" }
        if let alias = aliases[key] { return alias }
        if let number = upperNumber(key) { return "\(number). OG" }
        return text
    }

    /// Rang in der Reihenfolge des Baus; ohne Angabe ganz hinten, Unbekanntes vor „ohne Angabe“.
    public static func rank(_ floor: String?) -> Int {
        let key = key(normalize(floor))
        if key.isEmpty { return 1000 }
        switch key {
        case "TIEFGARAGE": return -10
        case "KG", "UG": return 0
        case "EG": return 10
        // Garage (ebenerdig, oft Anbau): nach dem Erdgeschoss, vor den Obergeschossen.
        case "GARAGE": return 15
        case "OG": return 20
        case "DG": return 80
        case "SPITZBODEN": return 90
        case "AUSSENBEREICH": return 95
        default:
            if let number = upperNumber(key) { return 11 + 10 * min(number, 6) }
            return 500
        }
    }

    private static let ladderTop = 9

    /// Stufe für „EG bis 3. OG“: KG 0, EG 1, n. OG n + 1, DG, Spitzboden; sonst `nil`.
    private static func step(_ floor: String) -> Int? {
        let key = key(floor)
        switch key {
        case "KG", "UG": return 0
        case "EG": return 1
        case "OG": return 2
        case "DG": return ladderTop + 2
        case "SPITZBODEN": return ladderTop + 3
        default:
            guard let number = upperNumber(key), (1...ladderTop).contains(number) else { return nil }
            return number + 1
        }
    }

    private static func name(ofStep step: Int) -> String {
        switch step {
        case 0: "KG"
        case 1: "EG"
        case ladderTop + 2: "DG"
        case ladderTop + 3: "Spitzboden"
        default: "\(step - 1). OG"
        }
    }

    private static func unique(_ floors: [String]) -> [String] {
        var seen = Set<String>()
        return floors.filter { seen.insert(key($0)).inserted }
    }

    /// Stabil nach Rang sortieren.
    private static func sorted(_ floors: [String]) -> [String] {
        floors.enumerated().sorted { (rank($0.element), $0.offset) < (rank($1.element), $1.offset) }.map(\.element)
    }

    /// Geschosse aus dem Formularfeld („KG, EG, OG“, „EG bis 3. OG“, „EG/OG“), einheitlich geschrieben, ohne Doppelte.
    public static func parse(_ text: String?) -> [String] {
        var result: [String] = []
        let unified = (text ?? "").replacingOccurrences(of: " und ", with: ",")
        for part in unified.split(whereSeparator: { ",;/+&\n".contains($0) }).map(String.init) {
            if let range = part.range(of: " bis ") {
                let from = normalize(String(part[..<range.lowerBound])).flatMap(step)
                let to = normalize(String(part[range.upperBound...])).flatMap(step)
                if let from, let to, from <= to {
                    // „EG bis 3. OG“: EG, 1. OG, 2. OG, 3. OG (das allgemeine „OG“ zählt dabei als 1. OG).
                    result += (from...to).map { name(ofStep: $0) }
                    continue
                }
            }
            if let single = normalize(part) { result.append(single) }
        }
        return unique(result)
    }

    /// Geschosse der Bauakte: aus dem Formularfeld und den Räumen, in der Reihenfolge des Baus.
    public static func ofBauakte(planned: String?, roomFloors: [String?]) -> [String] {
        sorted(unique(parse(planned) + roomFloors.compactMap { normalize($0) }))
    }

    /// Vollständige Auswahl: Geschosse der Bauakte (mit dem aktuellen Wert, auch wenn er frei eingegeben wurde) zuerst,
    /// dahinter die übrigen der üblichen Liste in deren Reihenfolge.
    public static func choices(planned: String?, roomFloors: [String?], current: String? = nil) -> [String] {
        let own = sorted(unique(ofBauakte(planned: planned, roomFloors: roomFloors) + [normalize(current)].compactMap { $0 }))
        let keys = Set(own.map { key($0) })
        return own + standard.filter { !keys.contains(key($0)) }
    }

    /// Gleiches Geschoss (Schreibweise egal).
    public static func same(_ a: String?, _ b: String?) -> Bool {
        let left = key(normalize(a))
        return !left.isEmpty && left == key(normalize(b))
    }

    /// Mehrfachauswahl im Formularfeld „Geschosse“: Geschoss hinzufügen oder entfernen, Ergebnis sortiert („KG, EG, OG“).
    public static func toggle(_ floor: String, in text: String?) -> String? {
        let current = parse(text)
        let next = current.contains { same($0, floor) } ? current.filter { !same($0, floor) } : current + [normalize(floor)].compactMap { $0 }
        let joined = sorted(next).joined(separator: ", ")
        return joined.isEmpty ? nil : joined
    }

    /// Namen der Räume eines Geschosses, ohne Doppelte; ohne Geschoss keine.
    public static func rooms(_ rooms: [(name: String, floor: String?)], on floor: String?) -> [String] {
        var seen = Set<String>()
        return rooms.filter { same($0.floor, floor) }
            .map { $0.name.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty && seen.insert($0.lowercased()).inserted }
    }

    /// Ort für Beschriftung und Messort: „Bad OG“, nur „OG“ oder nur „Bad“; leer `nil`.
    public static func location(floor: String?, room: String?) -> String? {
        let floorText = normalize(floor)
        let roomText = (room ?? "").trimmingCharacters(in: .whitespaces)
        guard !roomText.isEmpty else { return floorText }
        guard let floorText else { return roomText }
        if " \(roomText) ".localizedCaseInsensitiveContains(" \(floorText) ")
            || roomText.split(separator: " ").contains(where: { same(String($0), floorText) }) {
            return roomText
        }
        return "\(roomText) \(floorText)"
    }

    /// Titel eines Mangels oder einer Aufgabe mit Ort davor („Bad OG: Riss an der Tür“); ohne Ort oder wenn er schon davor
    /// steht, unverändert.
    public static func titled(_ title: String, floor: String?, room: String?) -> String {
        let text = title.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let place = location(floor: floor, room: room), !text.lowercased().hasPrefix(place.lowercased()) else { return text }
        return "\(place): \(text)"
    }

    /// Ort zurück in Geschoss und Raum zerlegen („Bad OG“ → OG, Bad), damit die Auswahl wieder markiert ist.
    public static func split(_ location: String?, choices: [String]) -> (floor: String?, room: String?) {
        let text = (location ?? "").trimmingCharacters(in: .whitespaces)
        guard !text.isEmpty else { return (nil, nil) }
        for floor in choices.sorted(by: { $0.count > $1.count }) {
            if same(text, floor) { return (floor, nil) }
            if text.lowercased().hasSuffix(" \(floor.lowercased())") {
                let room = String(text.dropLast(floor.count + 1)).trimmingCharacters(in: .whitespaces)
                return (floor, room.isEmpty ? nil : room)
            }
        }
        return (nil, text)
    }
}

/// Letzte Auswahl von Geschoss und Raum je Bauakte: Wer mehrere Fotos, Messungen oder Mängel im selben Geschoss erfasst,
/// muss es nur einmal wählen. Liegt verschlüsselt in der Datenbank des Geräts (Tabelle `meta`), nicht in der Outbox.
public struct FloorMemory: Sendable {
    private let store: LocalStore

    public init(store: LocalStore) {
        self.store = store
    }

    static func key(_ bauakteId: UUID) -> String { "floor.last.\(bauakteId.uuidString.lowercased())" }

    /// Auswahl merken; ohne Geschoss wird die gemerkte Auswahl gelöscht.
    public func remember(floor: String?, room: String? = nil, for bauakteId: UUID) async {
        let value = FloorChoice.normalize(floor).map { "\($0)|\((room ?? "").trimmingCharacters(in: .whitespaces))" } ?? ""
        try? await store.setMeta(Self.key(bauakteId), value)
    }

    /// Zuletzt gewähltes Geschoss mit Raum; nichts gewählt: `nil`.
    public func last(for bauakteId: UUID) async -> (floor: String, room: String?)? {
        guard let text = try? await store.meta(Self.key(bauakteId)), !text.isEmpty else { return nil }
        let parts = text.split(separator: "|", maxSplits: 1, omittingEmptySubsequences: false).map(String.init)
        guard let floor = parts.first, !floor.isEmpty else { return nil }
        let room = parts.count > 1 && !parts[1].isEmpty ? parts[1] : nil
        return (floor, room)
    }
}

extension FloorChoice {
    /// Auswahl für eine Bauakte: Formularfeld „Geschosse“ der Basisdaten und die Geschosse der Räume.
    public static func choices(project: BauakteProject?, rooms: [Room], current: String? = nil) -> [String] {
        choices(planned: project?.floors, roomFloors: rooms.map(\.floor), current: current)
    }

    /// Räume der Bauakte auf einem Geschoss (Namen in der Reihenfolge der Raumliste).
    public static func rooms(_ rooms: [Room], on floor: String?) -> [String] {
        self.rooms(rooms.map { (name: $0.name, floor: $0.floor) }, on: floor)
    }
}
