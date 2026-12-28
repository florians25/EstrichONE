import Foundation

/// Schritte der geführten Erfassung „Basisdaten erfassen“ in der App, in derselben Reihenfolge wie im Web und im Assistenten
/// der Anlage: Objekt und Estrich, Baustellenbedingungen, Termine, Beteiligte, Freitexte.
public enum BasicsStep: String, CaseIterable, Codable, Sendable, Identifiable {
    case object
    case conditions
    case schedule
    case parties
    case texts

    public var id: String { rawValue }

    /// Überschrift des Schritts (Liste der Schritte, Fortschritt auf dem iPad und Tablet).
    public var title: String {
        switch self {
        case .object: "Objekt und Estrich"
        case .conditions: "Baustellenbedingungen"
        case .schedule: "Termine"
        case .parties: "Beteiligte"
        case .texts: "Freitexte"
        }
    }

    /// Kurz für den Fortschritt auf dem Telefon.
    public var shortTitle: String {
        switch self {
        case .object: "Objekt"
        case .conditions: "Bedingungen"
        case .schedule: "Termine"
        case .parties: "Beteiligte"
        case .texts: "Freitexte"
        }
    }

    /// Frage oben im Schritt (wie im Assistenten der Anlage).
    public var question: String {
        switch self {
        case .object: "Was wird gebaut?"
        case .conditions: "Wie sieht es vor Ort aus?"
        case .schedule: "Wann wünscht der Kunde?"
        case .parties: "Wer ist beteiligt?"
        case .texts: "Was sollten alle wissen?"
        }
    }

    public var hint: String {
        switch self {
        case .object: "Objekt, Fläche, Geschosse und Estrich. Antippen genügt, Zahlen mit Plus und Minus."
        case .conditions: "Zugang, Mischplatz mit Fotos, Anlieferung, Wasser und Strom, Restsand."
        case .schedule: "Wunschtermin und Priorität. Die Ausführung ergibt sich aus der Einsatzplanung."
        case .parties: "Kunde, Ansprechpartner vor Ort, Bauleiter und weitere Beteiligte."
        case .texts: "Hinweise und Zugang, Bemerkungen und weitere Freitexte, gern diktiert."
        }
    }

    /// SF-Symbol-Name (iOS); Android wählt eigene Symbole.
    public var symbol: String {
        switch self {
        case .object: "house"
        case .conditions: "shippingbox"
        case .schedule: "calendar"
        case .parties: "person.2"
        case .texts: "text.alignleft"
        }
    }

    public var next: BasicsStep? { Self.allCases.firstIndex(of: self).flatMap { Self.allCases.indices.contains($0 + 1) ? Self.allCases[$0 + 1] : nil } }
    public var previous: BasicsStep? { Self.allCases.firstIndex(of: self).flatMap { $0 > 0 ? Self.allCases[$0 - 1] : nil } }
    public var number: Int { (Self.allCases.firstIndex(of: self) ?? 0) + 1 }
}

/// Stand eines Schritts: vollständig, oder es fehlen Pflichtangaben bzw. wichtige Angaben (Wichtigste Angaben des Büros).
public struct BasicsStepState: Equatable, Sendable {
    /// Fehlende Pflichtfelder (Beschriftungen).
    public let missingRequired: [String]
    /// Fehlende wichtige Felder, die nicht Pflicht sind (Beschriftungen).
    public let missingImportant: [String]
    /// Ausgefüllte und angebotene Felder des Schritts.
    public let filled: Int
    public let total: Int

    public var isMarked: Bool { !missingRequired.isEmpty || !missingImportant.isEmpty }
    /// Alles, was fehlt, Pflicht zuerst.
    public var missing: [String] { missingRequired + missingImportant }

    /// „Noch offen: Estrichart, Nenndicke“; ohne Lücken `nil`.
    public var openText: String? {
        missing.isEmpty ? nil : "Noch offen: \(missing.joined(separator: ", "))"
    }
}

/// Geführte Erfassung der Basisdaten nach dem Formular-Schema des Büros: Felder je Schritt, Stand je Schritt (für die
/// Markierung im Fortschritt), Einstieg aus einem Block der Bauakte und die passende Eingabe je Feld.
public struct BasicsGuide: Sendable {
    public let schema: FormSchema

    public init(schema: FormSchema) {
        self.schema = schema
    }

    /// Wichtige Felder: die Wichtigsten Angaben des Büros (Verwaltung, Stammdaten).
    public var importantKeys: Set<String> { Set(schema.keyFields.map(\.key)) }

    /// Gruppen eines Schritts (Abschnitte im Formular); Beteiligte haben keine Felder des Schemas.
    public func groups(_ step: BasicsStep) -> [FormSchema.Group] {
        let parts = schema.creationParts
        switch step {
        case .object: return parts.object
        case .conditions: return parts.conditions.isEmpty ? [] : [FormSchema.Group(key: "baustelle", label: "Baustellenbedingungen", fields: parts.conditions)]
        case .schedule: return parts.schedule.isEmpty ? [] : [FormSchema.Group(key: "termine", label: "Termine", fields: parts.schedule)]
        case .parties: return []
        case .texts: return parts.texts.isEmpty ? [] : [FormSchema.Group(key: "freitexte", label: "Weitere Freitexte", fields: parts.texts)]
        }
    }

    public func fields(_ step: BasicsStep) -> [FormSchema.Field] {
        groups(step).flatMap(\.fields)
    }

    /// Schritt, in dem ein Feld erfasst wird (Einstieg aus einer Zeile der Bauakte); unbekannte Felder: `nil`.
    public func step(containing key: String) -> BasicsStep? {
        BasicsStep.allCases.first { step in fields(step).contains { $0.key == key } }
    }

    /// Stand eines Schritts für die aktuellen Werte; ausgeblendete Felder („nur bei Ja“) zählen nicht.
    public func state(_ step: BasicsStep, values: [String: JSONValue]) -> BasicsStepState {
        let shown = fields(step).filter { schema.isShown($0, in: values) }
        let empty = shown.filter { FormSchema.isEmpty(FormSchema.value($0, in: values)) }
        let important = importantKeys
        return BasicsStepState(missingRequired: empty.filter(\.required).map(\.label),
                               missingImportant: empty.filter { !$0.required && important.contains($0.key) }.map(\.label),
                               filled: shown.count - empty.count, total: shown.count)
    }

    /// Erster Schritt mit Lücken (Einstieg „Basisdaten erfassen“); alles erfasst: der erste Schritt.
    public func firstOpenStep(values: [String: JSONValue]) -> BasicsStep {
        BasicsStep.allCases.first { state($0, values: values).isMarked } ?? .object
    }

    /// Schritt mit der ersten fehlenden Pflichtangabe (beim Sichern dorthin springen).
    public func firstStepMissingRequired(values: [String: JSONValue]) -> BasicsStep? {
        BasicsStep.allCases.first { !state($0, values: values).missingRequired.isEmpty }
    }

    /// Wie ein Feld erfasst wird: große Kacheln für kurze Wertelisten und Ja/Nein, Plus und Minus für Zahlen, sonst Auswahlliste
    /// bzw. Text.
    public enum Input: Equatable, Sendable {
        /// Kacheln (höchstens `maxTiles` Werte).
        case tiles
        /// Lange Werteliste: eigene Auswahlliste.
        case list
        /// „Ja, Nein, Keine Angabe“ als drei Kacheln.
        case yesNo
        /// Zahl mit Plus und Minus (Schrittweite `stepSize`) und Ziffernblock.
        case stepper
        case date
        case floors
        case text
        case longText
    }

    /// Höchstzahl der Werte, die als Kacheln erscheinen.
    public static let maxTiles = 6

    /// Ab dieser Länge (Zeichen) passt ein Wert nicht mehr gut in eine schmale Kachel.
    public static let longTileLabel = 22

    /// Kacheln als Zeilen untereinander (Symbol links, Text umbrechend), sobald ein Wert lang ist, z. B. Produktnamen:
    /// In schmalen Kacheln würden lange Bezeichnungen sonst mitten im Wort umbrechen oder abgeschnitten.
    public static func tilesAsRows(_ labels: [String]) -> Bool {
        labels.contains { $0.count > longTileLabel }
    }

    public static func input(for field: FormSchema.Field, lists: ValueLists, current: String? = nil) -> Input {
        switch field.type {
        case .select: lists.options(field.list ?? "", keeping: current).count <= maxTiles ? .tiles : .list
        case .boolean: .yesNo
        case .number, .integer: .stepper
        case .date: .date
        case .textarea: .longText
        case .text: field.key == "floors" && field.path == "project.floors" ? .floors : .text
        case .check: .text
        }
    }

    /// Zeilen der breiten Ansicht (iPad): kurze Eingaben paarweise nebeneinander, breite allein. Ein Feld „nur bei Ja“ steht
    /// neben seiner Frage. Bliebe vor einer breiten Eingabe ein Platz leer, rückt die nächste kurze Eingabe auf.
    public func rows(_ fields: [FormSchema.Field], values: [String: JSONValue], lists: ValueLists) -> [[FormSchema.Field]] {
        var rest = fields.filter { schema.isShown($0, in: values) }
        func isWide(_ field: FormSchema.Field) -> Bool { Self.isWideInput(field, values: values, lists: lists) }
        var rows: [[FormSchema.Field]] = []
        while !rest.isEmpty {
            let field = rest.removeFirst()
            guard !isWide(field), let next = rest.first else {
                rows.append([field])
                continue
            }
            let nextLeads = rest.dropFirst().first.map { $0.showIf == next.key && !isWide($0) } ?? false
            if !isWide(next), next.showIf == field.key || !nextLeads {
                rows.append([field, rest.removeFirst()])
            } else if field.type != .text, let index = rest.firstIndex(where: { candidate in
                !isWide(candidate) && candidate.type != .text && candidate.showIf == nil && !rest.contains { $0.showIf == candidate.key }
            }) {
                rows.append([field, rest.remove(at: index)])
            } else {
                rows.append([field])
            }
        }
        return rows
    }

    /// Eingaben, die in der breiten Ansicht die ganze Zeile brauchen: Kacheln, Geschosse, lange Texte und Felder mit Fotos.
    public static func isWideInput(_ field: FormSchema.Field, values: [String: JSONValue], lists: ValueLists) -> Bool {
        let current = FormSchema.value(field, in: values).string
        switch input(for: field, lists: lists, current: current) {
        case .list, .yesNo, .stepper, .date: return false
        case .text: return field.photoKey != nil
        case .floors, .longText: return true
        case .tiles:
            let labels = lists.options(field.list ?? "", keeping: current).map(\.label)
            return !tilesAsRows(labels) && labels.count > 2
        }
    }

    /// Schrittweite für Plus und Minus: Millimeter in 5er-Schritten, Flächen in ganzen m², sonst 1.
    public static func stepSize(_ field: FormSchema.Field) -> Double {
        field.unit?.lowercased() == "mm" ? 5 : 1
    }

    /// Plus und Minus: neuer Wert, nie unter null; ohne Wert beginnt Plus bei der Schrittweite.
    public static func stepped(_ value: Double?, by delta: Double, field: FormSchema.Field) -> Double {
        let size = stepSize(field)
        guard let value else { return delta > 0 ? size : 0 }
        // Auf das Raster der Schrittweite: 63 mm + 5 = 65 mm, 63 mm - 5 = 60 mm.
        let snapped = delta > 0 ? (floor(value / size) + 1) * size : (ceil(value / size) - 1) * size
        let result = max(0, snapped)
        return field.type == .integer ? result.rounded() : result
    }

    /// Diktat wie in der Erstbegehung: bei Freitexten und den Textangaben der Baustellenbedingungen.
    public func offersDictation(_ field: FormSchema.Field) -> Bool {
        field.type == .textarea || (field.type == .text && fields(.conditions).contains { $0.key == field.key })
    }
}

/// Entwurf der Basisdaten: Werte, Hinweise und Bemerkungen, der zuletzt geöffnete Schritt und der Stand beim Öffnen. Leer
/// (nicht aufbewahrt) ist er, solange nichts geändert wurde.
public struct BasicsDraft: FieldDraft {
    public var values: [String: JSONValue]
    public var siteNotes: String
    public var remarks: String
    public var step: String
    public var baseValues: [String: JSONValue]
    public var baseSiteNotes: String
    public var baseRemarks: String

    public init(values: [String: JSONValue], siteNotes: String, remarks: String, step: BasicsStep,
                baseValues: [String: JSONValue], baseSiteNotes: String, baseRemarks: String) {
        self.values = values
        self.siteNotes = siteNotes
        self.remarks = remarks
        self.step = step.rawValue
        self.baseValues = baseValues
        self.baseSiteNotes = baseSiteNotes
        self.baseRemarks = baseRemarks
    }

    public var currentStep: BasicsStep { BasicsStep(rawValue: step) ?? .object }

    /// Etwas geändert? Leere Angaben und fehlende Schlüssel gelten als gleich, Leerzeichen am Rand zählen nicht.
    public var hasChanges: Bool {
        Self.normalized(values) != Self.normalized(baseValues) || Self.trimmed(siteNotes) != Self.trimmed(baseSiteNotes)
            || Self.trimmed(remarks) != Self.trimmed(baseRemarks)
    }

    public var isEmpty: Bool { !hasChanges }

    /// Geänderte Felder (Schlüssel in `project`, eigene Felder als „custom.<schlüssel>“).
    public var changedKeys: [String] {
        let now = Self.flat(Self.normalized(values))
        let before = Self.flat(Self.normalized(baseValues))
        return Set(now.keys).union(before.keys).filter { now[$0] != before[$0] }.sorted()
    }

    static func trimmed(_ text: String) -> String { text.trimmingCharacters(in: .whitespacesAndNewlines) }

    /// Ohne leere Angaben (auch in `custom`).
    public static func normalized(_ values: [String: JSONValue]) -> [String: JSONValue] {
        var result: [String: JSONValue] = [:]
        for (key, value) in values {
            switch value {
            case let .object(nested):
                let inner = normalized(nested)
                if !inner.isEmpty { result[key] = .object(inner) }
            case let .array(items):
                if !items.isEmpty { result[key] = value }
            default:
                if !FormSchema.isEmpty(value) { result[key] = value }
            }
        }
        return result
    }

    private static func flat(_ values: [String: JSONValue]) -> [String: JSONValue] {
        var result: [String: JSONValue] = [:]
        for (key, value) in values {
            if key == "custom", case let .object(nested) = value {
                for (inner, item) in nested { result["custom.\(inner)"] = item }
            } else {
                result[key] = value
            }
        }
        return result
    }
}

extension DraftKind {
    public static let basics = "basics"
}
