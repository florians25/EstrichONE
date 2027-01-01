import Foundation

/// Hilfen beim Anlegen einer Baustelle: Menge, Materialvorschlag, freie Kolonne und Kunde zur Adresse. Alles sind Vorschläge, der
/// Nutzer prüft und ändert sie. Den Aufbau gibt er selbst ein; ausgefüllt wird er nur aus einer gewählten Anfrage oder Baustelle.
public enum SiteSetup {
    /// Aufbau und Angaben einer vorhandenen Baustelle für eine neue: ohne Termine, Fläche, Fotos und Ortsangaben.
    public static func copied(from project: [String: JSONValue]) -> [String: JSONValue] {
        let left = FormSchema.siteConditionKeys.union(["desiredDate", "priority", "totalArea", "plannedStart", "plannedEnd", "siteAccess"])
        return project.filter { !left.contains($0.key) && !$0.key.hasSuffix("PhotoIds") && $0.value != .null }
    }

    // MARK: Menge und Material

    /// Estrichmenge in m³ aus Fläche und Nenndicke, auf eine Stelle gerundet.
    public static func volume(_ project: [String: JSONValue]) -> Double? {
        guard let area = project["totalArea"]?.number, let thickness = project["nominalThicknessMm"]?.number, area > 0, thickness > 0 else { return nil }
        return (area * thickness / 100).rounded() / 10
    }

    /// „Ungefähr 9,3 m³ Estrich“.
    public static func volumeText(_ project: [String: JSONValue]) -> String? {
        volume(project).map { "Ungefähr \(number($0)) m³ Estrich" }
    }

    static func number(_ value: Double) -> String {
        value.formatted(.number.precision(.fractionLength(0...1)).locale(Locale(identifier: "de_DE")))
    }

    /// Materialvorschlag aus Fläche und Aufbau. Überschlägige Mengen (Zementestrich: 300 kg Zement und 1,75 t Sand je m³, Dämmung
    /// mit 5 % und Folie mit 10 % Zuschlag, ein Meter Randdämmstreifen je m²); die Positionen bleiben Entwürfe bis zur Prüfung.
    public static func materials(_ project: [String: JSONValue], lists: ValueLists, neededBy: String? = nil) -> [ShoppingLine] {
        guard let area = project["totalArea"]?.number, area > 0 else { return [] }
        let volume = Self.volume(project)
        let screed = project["screedType"]?.string
        let leveling = project["baseLeveling"]?.string
        let heated = project["underfloorHeating"]?.bool == true
        let construction = project["construction"]?.string
        var lines: [ShoppingLine] = []
        func add(_ description: String, _ quantity: Double, _ unit: String, _ note: String = "") {
            guard quantity > 0 else { return }
            lines.append(ShoppingLine(description: description, quantity: quantity, unit: unit, notes: note, neededBy: neededBy, draft: true))
        }
        func mortar(_ volume: Double) {
            add("Estrichsand", (volume * 1.75 * 2).rounded(.up) / 2, "t")
            add("Zement", (volume * 300 / 25).rounded(.up), "Sack", "25 kg")
        }
        if let volume {
            if screed == "ct" || (screed == nil && leveling == "cement") {
                mortar(volume)
            } else if let screed {
                add(lists.label("screedType", screed) ?? "Estrich", volume, "m³")
            } else if let leveling {
                add(lists.label("baseLeveling", leveling) ?? "Ausgleich", volume, "m³")
            }
        }
        if let insulation = project["insulation"]?.string, !insulation.trimmingCharacters(in: .whitespaces).isEmpty {
            let thickness = project["insulationThicknessMm"]?.number.map { ", \(Int($0)) mm" } ?? ""
            add(insulation + thickness, (area * 1.05).rounded(.up), "m²")
        }
        if screed != nil, construction != "bonded" {
            add("Randdämmstreifen", area.rounded(.up), "m")
            add("PE-Folie", (area * 1.1).rounded(.up), "m²")
        }
        if construction == "bonded" { add("Haftbrücke", area.rounded(.up), "m²") }
        if heated, screed == "ct" { add("Estrichzusatz für Heizestrich", 1, "Stk", "Menge nach Angabe des Herstellers") }
        if heated { add("Fugenprofil", (area / 40).rounded(.up), "Stk") }
        return lines
    }

    // MARK: Kolonne und Kunde

    /// Kolonne für den Vorschlag: ohne Einsatz an diesem Tag und besetzt, die eigene zuerst.
    public static func freeCrew(in plan: DayPlan) -> DayPlan.Crew? {
        plan.sortedCrews.first { $0.stops.isEmpty && ($0.members.isEmpty || !$0.available.isEmpty) }
    }

    /// Kunde mit genau dieser Anschrift, sonst der Kunde einer vorhandenen Baustelle an dieser Adresse.
    public static func customer(street: String?, city: String?, contacts: [Contact], bauakten: [Bauakte]) -> Contact? {
        guard let wanted = DuplicateFinder.normalizeStreet(street), !wanted.isEmpty, let place = DuplicateFinder.normalize(city) else { return nil }
        func isHere(_ street: String?, _ city: String?) -> Bool {
            DuplicateFinder.normalizeStreet(street) == wanted && DuplicateFinder.normalize(city) == place
        }
        let active = contacts.filter { !$0.isArchived }
        if let found = active.first(where: { isHere($0.street, $0.city) }) { return found }
        guard let id = bauakten.first(where: { isHere($0.street, $0.city) && $0.customerId != nil })?.customerId else { return nil }
        return active.first { $0.id == id }
    }

    // MARK: Anfrage

    /// Angaben einer Anfrage in die Felder der Bauakte: Fläche, Estrichart (Schlüssel oder Bezeichnung der Werteliste) und Wunschtermin.
    public static func project(from inquiry: Inquiry, schema: FormSchema, lists: ValueLists) -> [String: JSONValue] {
        var result: [String: JSONValue] = [:]
        func set(_ key: String, _ value: JSONValue) {
            guard let field = schema.fields.first(where: { $0.key == key }) else { return }
            result = FormSchema.setting(value, for: field, in: result)
        }
        if let area = inquiry.areaSquareMeters, area > 0 { set("totalArea", .number(area)) }
        if let wish = inquiry.desiredStart, CalendarDay.date(String(wish.prefix(10))) != nil { set("desiredDate", .string(String(wish.prefix(10)))) }
        if let screed = inquiry.screedType?.trimmingCharacters(in: .whitespaces).lowercased(), !screed.isEmpty,
           let item = lists.options("screedType").first(where: { $0.key.lowercased() == screed || $0.label.lowercased() == screed }) {
            set("screedType", .string(item.key))
        }
        return result
    }

    // MARK: Übersicht

    /// „Heizestrich CT-C25-F4, 65 mm“ aus den Angaben zum Aufbau.
    public static func buildUpText(_ project: [String: JSONValue], lists: ValueLists) -> String? {
        let screed = project["screedType"]?.string.map { lists.short("screedType", $0) ?? $0 }
        let strength = project["strengthClass"]?.string.map { lists.label("strengthClass", $0) ?? $0 }
        let leveling = project["baseLeveling"]?.string.map { lists.label("baseLeveling", $0) ?? $0 }
        // „CA-C25-F4“ nennt die Estrichart schon.
        let kind = strength?.hasPrefix("C") == true && strength?.dropFirst().first?.isLetter == true ? strength
            : [screed, strength].compactMap { $0 }.joined(separator: "-")
        let detail = kind?.isEmpty == false ? kind : leveling
        let isHeated = project["underfloorHeating"]?.bool == true || project["construction"]?.string == "heated"
        let name = [isHeated ? "Heizestrich" : nil, detail].compactMap { $0 }.joined(separator: " ")
        let thickness = project["nominalThicknessMm"]?.number.map { "\(Int($0)) mm" }
        let parts = [name.isEmpty ? nil : name, thickness].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// „142,5 m², EG und OG“.
    public static func areaText(_ project: [String: JSONValue]) -> String? {
        let area = project["totalArea"]?.number.map { "\($0.formatted(.number.precision(.fractionLength(0...2)).locale(Locale(identifier: "de_DE")))) m²" }
        let floors = (project["floors"]?.string ?? "").split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        let text = floors.count > 1 ? floors.dropLast().joined(separator: ", ") + " und " + (floors.last ?? "") : floors.first
        let parts = [area, text].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }
}

/// Anlieferung auf der Baustelle, gespeichert in „Anlieferung mit Sattelzug möglich“ und dem Hinweis dazu.
public enum SiteDelivery: String, CaseIterable, Sendable, Identifiable {
    case semiTrailer = "Sattelzug"
    case rigid = "Solofahrzeug"
    case van = "Transporter"

    public var id: String { rawValue }

    public init?(_ project: [String: JSONValue]) {
        switch project["semiTrailerAccess"]?.bool {
        case true?: self = .semiTrailer
        case false?:
            let note = project["semiTrailerNote"]?.string ?? ""
            if note.localizedCaseInsensitiveContains(Self.van.rawValue) { self = .van } else { self = .rigid }
        case nil: return nil
        }
    }

    /// Setzt die Auswahl; ein eigener Hinweis bleibt stehen.
    public func set(in project: [String: JSONValue]) -> [String: JSONValue] {
        var result = project
        result["semiTrailerAccess"] = .bool(self == .semiTrailer)
        var words = (project["semiTrailerNote"]?.string ?? "").split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
        words.removeAll { text in text.isEmpty || Self.allCases.contains { "Nur \($0.rawValue)" == text } }
        if self != .semiTrailer { words.insert("Nur \(rawValue)", at: 0) }
        result["semiTrailerNote"] = words.isEmpty ? .null : .string(words.joined(separator: ", "))
        return result
    }
}
