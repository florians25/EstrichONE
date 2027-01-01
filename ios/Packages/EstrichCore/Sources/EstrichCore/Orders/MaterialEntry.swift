import Foundation

/// Eine aus Text oder Diktat erkannte Position: Menge, Einheit (`nil`: nicht genannt) und Bezeichnung.
public struct MaterialEntry: Equatable, Sendable {
    public let quantity: Double
    public let unit: String?
    public let name: String

    public init(quantity: Double, unit: String?, name: String) {
        self.quantity = quantity
        self.unit = unit
        self.name = name
    }

    /// Als freie Position, bei genau gleicher Bezeichnung mit dem Artikel aus `known`. Die genannte Einheit hat Vorrang.
    public func suggestion(known: [ShoppingSuggestion] = []) -> ShoppingSuggestion {
        let wanted = name.lowercased()
        let same = known.first { !$0.isFree && $0.name.lowercased() == wanted } ?? known.first { $0.name.lowercased() == wanted }
        guard var suggestion = same else { return ShoppingSuggestion(name: name, unit: unit ?? ShoppingUnits.defaultUnit) }
        if let unit { suggestion.unit = unit }
        return suggestion
    }
}

/// Freie Eingabe für den Materialbedarf (wie `MaterialEntryParser` auf Android): „10 Rollen Randdämmstreifen, fünf Sack Zement und
/// 2 Paletten EPS 40 mm“ ergibt drei Positionen. Getrennt wird an Zeilenumbruch, Semikolon, Komma, Satzende und vor einer neuen
/// Mengenangabe; Maße wie „8 mm“ oder „4 m breit“ gehören zur Bezeichnung.
public enum MaterialEntryParser {
    private static let containers: [String: String] = [
        "stk": "Stk", "stck": "Stk", "stück": "Stk", "stücke": "Stk", "sack": "Sack", "säcke": "Sack", "säcken": "Sack",
        "eimer": "Eimer", "eimern": "Eimer", "rolle": "Rolle", "rollen": "Rolle", "palette": "Palette", "paletten": "Palette",
        "paket": "Paket", "pakete": "Paket", "karton": "Karton", "kartons": "Karton", "kanister": "Kanister", "bund": "Bund",
        "beutel": "Beutel", "dose": "Dose", "dosen": "Dose", "tube": "Tube", "tuben": "Tube", "kartusche": "Kartusche",
        "kartuschen": "Kartusche", "platte": "Platte", "platten": "Platte",
    ]
    private static let measures: [String: String] = [
        "kg": "kg", "kilo": "kg", "kilogramm": "kg", "t": "t", "tonne": "t", "tonnen": "t", "l": "l", "liter": "l",
        "m": "m", "meter": "m", "lfm": "m", "m²": "m²", "m2": "m²", "qm": "m²", "quadratmeter": "m²",
        "m³": "m³", "m3": "m³", "cbm": "m³", "kubikmeter": "m³",
    ]
    /// Nach einer Zahl: Maß in der Bezeichnung, keine Menge.
    private static let dimensions: Set<String> = ["mm", "cm", "millimeter", "zentimeter", "%", "prozent", "grad", "°c", "zoll", "er", "watt", "volt", "µ", "my"]
    private static let dimensionWords: Set<String> = ["breit", "breite", "lang", "länge", "hoch", "höhe", "dick", "dicke", "stark", "stärke", "tief"]
    private static let conjunctions: Set<String> = ["und", "sowie", "plus"]
    private static let fillers: Set<String> = ["wir", "ich", "brauche", "brauchen", "benötige", "benötigen", "benötigt", "bitte", "noch", "dazu", "außerdem", "und",
                                               "sowie", "plus", "dann", "auch", "bestellen", "bestelle"]
    /// Davor gehört eine Menge zur Bezeichnung („Palette mit 40 Sack“).
    private static let binding: Set<String> = ["mit", "à", "a", "je", "zu", "x", "für", "von", "ca", "ca.", "pro"]
    private static let halves: Set<String> = ["halbe", "halber", "halben", "halbes"]
    private static let times: Set<String> = ["x", "×", "mal"]
    private static let bullets: Set<String> = ["-", "*", "•"]

    private static let ones: [String: Int] = ["ein": 1, "eins": 1, "eine": 1, "einen": 1, "einem": 1, "einer": 1, "zwei": 2, "zwo": 2, "drei": 3,
                                              "vier": 4, "fünf": 5, "sechs": 6, "sieben": 7, "acht": 8, "neun": 9]
    private static let teens: [String: Int] = ["zehn": 10, "elf": 11, "zwölf": 12, "dreizehn": 13, "vierzehn": 14, "fünfzehn": 15, "sechzehn": 16,
                                               "siebzehn": 17, "achtzehn": 18, "neunzehn": 19]
    private static let tens: [String: Int] = ["zwanzig": 20, "dreißig": 30, "dreissig": 30, "vierzig": 40, "fünfzig": 50, "sechzig": 60, "siebzig": 70,
                                              "achtzig": 80, "neunzig": 90]

    public static func parse(_ text: String) -> [MaterialEntry] {
        pieces(text).flatMap(groups).compactMap(entry)
    }

    /// Wort ohne Satzzeichen am Ende, klein („Sack,“ wird „sack“).
    private static func key(_ word: String) -> String {
        var text = Substring(word.lowercased())
        while let last = text.last, ".,:!?".contains(last) { text = text.dropLast() }
        return String(text)
    }

    private static func word(_ words: [String], _ index: Int) -> String? { words.indices.contains(index) ? words[index] : nil }

    // MARK: Stücke an Zeilenumbruch, Semikolon, Komma und Satzende

    private static func pieces(_ text: String) -> [[String]] {
        var result: [[String]] = []
        for line in text.split(whereSeparator: { $0.isNewline || $0 == ";" }) {
            var parts: [[String]] = []
            for part in commaParts(String(line)) {
                let words = part.split(whereSeparator: \.isWhitespace).map(String.init).filter { !bullets.contains($0) }
                if words.isEmpty { continue }
                // „Folie, 4 m breit“: der Zusatz bleibt bei der Position.
                if var last = parts.last, isRemark(words) {
                    last[last.count - 1] += ","
                    parts[parts.count - 1] = last + words
                } else {
                    parts.append(words)
                }
            }
            result += parts.flatMap(sentences)
        }
        return result
    }

    private static func isDigit(_ character: Character) -> Bool { character.isASCII && character.isNumber }

    /// Komma trennt, außer zwischen zwei Ziffern („2,5“).
    private static func commaParts(_ line: String) -> [String] {
        let characters = Array(line)
        var parts: [String] = []
        var current = ""
        for (index, character) in characters.enumerated() {
            let decimal = index > 0 && index + 1 < characters.count && isDigit(characters[index - 1]) && isDigit(characters[index + 1])
            if character == ",", !decimal {
                parts.append(current)
                current = ""
            } else {
                current.append(character)
            }
        }
        return parts + [current]
    }

    private static func isRemark(_ words: [String]) -> Bool {
        if dimensionWords.contains(key(words[0])) { return true }
        guard number(words[0]) != nil else { return false }
        return words.dropFirst().prefix(2).contains { dimensionWords.contains(key($0)) } || dimensions.contains(key(word(words, 1) ?? ""))
    }

    /// Satzende vor einer neuen Menge („... Folie. 5 Sack Zement“).
    private static func sentences(_ words: [String]) -> [[String]] {
        var result: [[String]] = []
        var current: [String] = []
        for (index, word) in words.enumerated() {
            current.append(word)
            if word.count > 2, word.hasSuffix("."), index + 1 < words.count,
               quantity(words, index + 1) != nil || fillers.contains(key(words[index + 1])) {
                result.append(current)
                current = []
            }
        }
        if !current.isEmpty { result.append(current) }
        return result
    }

    // MARK: Mehrere Mengen in einem Stück

    private static func groups(_ words: [String]) -> [[String]] {
        var result: [[String]] = []
        var start = 0
        while start < words.count, fillers.contains(key(words[start])) { start += 1 }
        var index = start + 1
        while index < words.count {
            if conjunctions.contains(key(words[index])), quantity(words, index + 1) != nil || endsWithQuantity(words, start, index) {
                result.append(Array(words[start..<index]))
                start = index + 1
                index = start + 1
                continue
            }
            if startsNewGroup(words, start, index) {
                result.append(Array(words[start..<index]))
                start = index
            }
            index += 1
        }
        if start < words.count { result.append(Array(words[start...])) }
        return result
    }

    /// „Randdämmstreifen 10 Rollen und Folie …“: vor dem „und“ steht schon eine ganze Position mit der Menge am Ende.
    private static func endsWithQuantity(_ words: [String], _ start: Int, _ end: Int) -> Bool {
        end - start > 2 && quantity(words, start) == nil && containers[key(words[end - 1])] != nil && quantity(words, end - 2)?.next == end - 1
    }

    private static func startsNewGroup(_ words: [String], _ start: Int, _ index: Int) -> Bool {
        guard let found = quantity(words, index) else { return false }
        let before = words[index - 1]
        if binding.contains(key(before)) || number(before) != nil || halves.contains(key(before)) { return false }
        guard found.next < words.count, containers[key(words[found.next])] != nil else { return false }
        let following = found.next + 1
        guard following < words.count, !conjunctions.contains(key(words[following])) else { return false }
        // „Randdämmstreifen 10 Rollen“: die Menge steht hinten und gehört zur laufenden Position.
        guard let first = quantity(words, start) else { return quantity(words, following) == nil }
        // Zur laufenden Position muss schon eine Bezeichnung gehören, zur neuen ebenso.
        let described = first.next + (first.next < words.count && unitName(words[first.next]) != nil ? 1 : 0)
        return described < index
    }

    // MARK: Eine Position

    /// Menge an dieser Stelle; `nil`, wenn dort keine steht oder die Zahl ein Maß ist („8 mm“, „2 x 5“).
    private static func quantity(_ words: [String], _ index: Int) -> (value: Double, next: Int)? {
        guard let text = word(words, index) else { return nil }
        var next = index + 1
        var value: Double
        if let plain = number(text) {
            value = plain
            if let following = word(words, next).map(key) {
                if value == 1, let first = text.first, !isDigit(first), halves.contains(following) {
                    value = 0.5
                    next += 1
                } else if times.contains(following) {
                    next += 1
                }
            }
        } else if text.count > 1, let last = text.lowercased().last, "x×".contains(last), let plain = number(String(text.dropLast())) {
            value = plain
        } else {
            return nil
        }
        if let following = word(words, next) {
            if dimensions.contains(key(following)) { return nil }
            if next > index + 1, number(following) != nil, let first = following.first, isDigit(first) { return nil }
            if let after = word(words, next + 1), measures[key(following)] != nil, dimensionWords.contains(key(after)) { return nil }
        }
        guard (0.001...1_000_000).contains(value) else { return nil }
        return (value, next)
    }

    private static func unitName(_ word: String) -> String? { containers[key(word)] ?? measures[key(word)] }

    private static func entry(_ words: [String]) -> MaterialEntry? {
        guard !words.isEmpty else { return nil }
        if let leading = quantity(words, 0) {
            let unit = word(words, leading.next).flatMap(unitName)
            if let name = label(words.dropFirst(leading.next + (unit == nil ? 0 : 1))) {
                return MaterialEntry(quantity: leading.value, unit: unit, name: name)
            }
            // „5 Eimer“ ohne Bezeichnung: der Eimer selbst wird gebraucht.
            return label(words.dropFirst(leading.next)).map { MaterialEntry(quantity: leading.value, unit: nil, name: $0) }
        }
        // „Randdämmstreifen 10 Rollen“
        for index in words.indices.dropFirst() {
            guard let found = quantity(words, index), found.next == words.count - 1, !binding.contains(key(words[index - 1])),
                  let unit = containers[key(words[found.next])], let name = label(words.prefix(index)) else { continue }
            return MaterialEntry(quantity: found.value, unit: unit, name: name)
        }
        // „Sack Zement“: eine Einheit ohne Zahl ist einer davon.
        if words.count > 1, words[1].first?.isUppercase == true, let unit = containers[key(words[0])], let name = label(words.dropFirst()) {
            return MaterialEntry(quantity: 1, unit: unit, name: name)
        }
        return label(words[...]).map { MaterialEntry(quantity: 1, unit: nil, name: $0) }
    }

    private static func label(_ words: ArraySlice<String>) -> String? {
        let text = words.joined(separator: " ").trimmingCharacters(in: CharacterSet.whitespacesAndNewlines.union(CharacterSet(charactersIn: ".,:;!?")))
        guard text.contains(where: { $0.isLetter || $0.isNumber }) else { return nil }
        let short = text.prefix(300)
        return short.prefix(1).uppercased() + short.dropFirst()
    }

    // MARK: Zahlen

    /// „12“, „2,5“, „1.000“, „zwölf“, „fünfundzwanzig“, „zweihundert“, „anderthalb“, „zweieinhalb“.
    static func number(_ word: String) -> Double? {
        let text = word.lowercased()
        if let first = text.first, isDigit(first) { return digits(text) }
        switch text {
        case "½", "halbe", "halber", "halben": return 0.5
        case "anderthalb", "eineinhalb": return 1.5
        default: break
        }
        if text.hasSuffix("einhalb") { return whole(String(text.dropLast("einhalb".count))).map { Double($0) + 0.5 } }
        return whole(text).map(Double.init)
    }

    /// Ziffern mit Komma oder Punkt; „1.000“ und „1.250,5“ mit Tausenderpunkt.
    private static func digits(_ text: String) -> Double? {
        guard text.allSatisfy({ isDigit($0) || $0 == "." || $0 == "," }) else { return nil }
        let halves = text.split(separator: ",", omittingEmptySubsequences: false)
        guard halves.count <= 2 else { return nil }
        if halves.count == 2, !(1...3).contains(halves[1].count) || halves[1].contains(".") { return nil }
        let groups = halves[0].split(separator: ".", omittingEmptySubsequences: false)
        if groups.count > 1, (1...3).contains(groups[0].count), groups.dropFirst().allSatisfy({ $0.count == 3 }) {
            return Double(groups.joined() + (halves.count == 2 ? "." + halves[1] : ""))
        }
        guard (1...7).contains(groups[0].count) else { return nil }
        if groups.count == 1 { return Double(text.replacingOccurrences(of: ",", with: ".")) }
        return groups.count == 2 && halves.count == 1 && (1...3).contains(groups[1].count) ? Double(text) : nil
    }

    private static func whole(_ text: String) -> Int? {
        if text.isEmpty { return nil }
        if let value = ones[text] { return value }
        for (word, factor) in [("tausend", 1000), ("hundert", 100)] {
            guard let range = text.range(of: word) else { continue }
            var before = 1
            if range.lowerBound > text.startIndex {
                guard let value = whole(String(text[..<range.lowerBound])) else { return nil }
                before = value
            }
            var rest = String(text[range.upperBound...])
            if rest.hasPrefix("und") { rest = String(rest.dropFirst(3)) }
            if rest.isEmpty { return before * factor }
            return whole(rest).map { before * factor + $0 }
        }
        if let value = teens[text] ?? tens[text] { return value }
        guard let range = text.range(of: "und"), let one = ones[String(text[..<range.lowerBound])], let ten = tens[String(text[range.upperBound...])] else { return nil }
        return one + ten
    }
}

/// Gruppe beim Anfordern (Reiter über dem Textfeld, Werteliste „Materialgruppen“): Sand, Zement, Dämmung, Sonstiges.
public struct MaterialGroup: Equatable, Hashable, Identifiable, Sendable {
    public static let list = "materialGroup"
    public static let other = "other"
    public static let defaults = [MaterialGroup(key: "sand", label: "Sand"), MaterialGroup(key: "cement", label: "Zement"),
                                  MaterialGroup(key: "insulation", label: "Dämmung"), MaterialGroup(key: other, label: "Sonstiges")]

    public let key: String
    public let label: String

    public var id: String { key }

    public init(key: String, label: String) {
        self.key = key
        self.label = label
    }

    /// Gruppen aus den Wertelisten; ohne sie die vier üblichen.
    public static func all(_ lists: ValueLists) -> [MaterialGroup] {
        let items = lists.options(list).map { MaterialGroup(key: $0.key, label: $0.label) }
        return items.isEmpty ? defaults : items
    }

    /// Freier Text ohne Vorgabe.
    public var isFree: Bool { key == Self.other }

    /// Übliche Einheit, wenn keine genannt ist.
    public var unit: String? { ["sand": "t", "cement": "Sack", "insulation": "m²"][key] }

    public var placeholder: String {
        switch key {
        case "sand": "z. B. 5 t 0/8"
        case "cement": "z. B. 20 Sack"
        case "insulation": "z. B. 120 m² EPS 40 mm"
        case Self.other: "z. B. 10 Rollen Randdämmstreifen"
        default: "Menge und Sorte"
        }
    }

    /// Wortstamm („Dämm“), damit auch „Randdämmstreifen“ als genannt gilt.
    fileprivate func isNamed(in text: String) -> Bool {
        let label = label.lowercased()
        return text.lowercased().contains(label.hasSuffix("ung") ? String(label.dropLast(3)) : label)
    }
}

extension MaterialEntryParser {
    /// Freitext zur gewählten Gruppe (gleiche Regeln am Desktop und auf Android): „5 t 0/8“ unter Sand ergibt 5 t „Sand 0/8“, „20“ unter
    /// Zement 20 Sack „Zement“. Nennt der Text schon eine Gruppe oder ein bekanntes Material, bleiben die Bezeichnungen, wie sie sind.
    public static func parse(_ text: String, group: MaterialGroup?, groups all: [MaterialGroup] = MaterialGroup.defaults,
                             known: [ShoppingSuggestion] = []) -> [MaterialEntry] {
        grouped(text, parse(text), group: group, groups: all, known: known)
    }

    /// Genau eine Position aus dem Textfeld (wie auf Android): Komma und „und“ gehören zur Bezeichnung. Eine Menge mit Einheit im Text
    /// („5 t 0/8“) wird übernommen; `nil` ohne Bezeichnung.
    public static func single(_ text: String, group: MaterialGroup?, groups all: [MaterialGroup] = MaterialGroup.defaults,
                              known: [ShoppingSuggestion] = []) -> MaterialEntry? {
        var words = text.split(whereSeparator: \.isWhitespace).map(String.init).filter { !bullets.contains($0) }
        while words.count > 1, fillers.contains(key(words[0])) { words.removeFirst() }
        return grouped(text, [entry(words)].compactMap { $0 }, group: group, groups: all, known: known).first
    }

    private static func grouped(_ text: String, _ entries: [MaterialEntry], group: MaterialGroup?, groups all: [MaterialGroup],
                                known: [ShoppingSuggestion]) -> [MaterialEntry] {
        guard let group, !group.isFree else { return entries }
        let plain = text.trimmingCharacters(in: .whitespacesAndNewlines)
        if plain.isEmpty { return [MaterialEntry(quantity: 1, unit: group.unit, name: group.label)] }
        if let amount = number(plain), amount > 0 { return [MaterialEntry(quantity: amount, unit: group.unit, name: group.label)] }
        let read = entries.map { entry -> MaterialEntry in
            guard entry.unit == nil else { return entry }
            if let unit = unitName(entry.name) { return MaterialEntry(quantity: entry.quantity, unit: unit, name: group.label) }
            // „0/8 5 t“: lose Ware mit der Menge am Ende.
            let words = entry.name.split(separator: " ").map(String.init)
            guard entry.quantity == 1, words.count > 2, let unit = unitName(words[words.count - 1]), ["t", "m²", "m³"].contains(unit),
                  let amount = number(words[words.count - 2]), amount > 0 else { return entry }
            return MaterialEntry(quantity: amount, unit: unit, name: words.dropLast(2).joined(separator: " "))
        }
        let named = read.contains { entry in all.contains { !$0.isFree && $0.isNamed(in: entry.name) } }
        return read.map { entry in
            let isKnown = known.contains { $0.name.caseInsensitiveCompare(entry.name) == .orderedSame }
            let own = !isKnown && (!named || group.isNamed(in: entry.name))
            let prefixed = !named && !isKnown && entry.name != group.label
            return MaterialEntry(quantity: entry.quantity, unit: entry.unit ?? (own ? group.unit : nil),
                                 name: prefixed ? String("\(group.label) \(entry.name)".prefix(300)) : entry.name)
        }
    }
}

extension ShoppingBasket {
    /// Erkannte Positionen aus Text oder Diktat übernehmen. Freitext geht immer; nur bei genau gleicher Bezeichnung wird der Artikel aus
    /// `known` verknüpft. Dasselbe Material mit gleicher Einheit im selben Geschoss erhöht die Menge.
    public mutating func add(_ entries: [MaterialEntry], floor: String?, known: [ShoppingSuggestion] = []) {
        let wanted = FloorChoice.normalize(floor)
        for entry in entries {
            let suggestion = entry.suggestion(known: known)
            if var line = lines.first(where: { suggestion.matches($0) && $0.unit == suggestion.unit && $0.floor == wanted }) {
                line.step(entry.quantity)
                update(line)
            } else {
                var line = suggestion.line(floor: floor)
                line.quantity = (entry.quantity * 1000).rounded() / 1000
                append(line)
            }
        }
    }
}
