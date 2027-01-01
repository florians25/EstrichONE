import Foundation

/// Eintrag einer Werteliste (Sync-Entität `valueListItem`).
public struct ValueListItem: Equatable, Sendable, Identifiable {
    public let id: UUID
    public let list: String
    public let key: String
    public let label: String
    public let short: String?
    public let sortOrder: Int
    public let isActive: Bool

    init?(_ data: JSONValue, id: UUID) {
        guard let list = data["list"]?.string, let key = data["key"]?.string else { return nil }
        self.id = id
        self.list = list
        self.key = key
        label = data["label"]?.string ?? key
        short = data["shortLabel"]?.string ?? data["short"]?.string
        sortOrder = data["sortOrder"]?.number.map { Int($0) } ?? 0
        isActive = data["isActive"]?.bool ?? true
    }

    public init(list: String, key: String, label: String, short: String? = nil, sortOrder: Int = 0, isActive: Bool = true) {
        id = UUID()
        self.list = list
        self.key = key
        self.label = label
        self.short = short
        self.sortOrder = sortOrder
        self.isActive = isActive
    }
}

/// Wertelisten nach Listenname.
public struct ValueLists: Equatable, Sendable {
    public let items: [String: [ValueListItem]]

    public init(_ items: [ValueListItem]) {
        self.items = Dictionary(grouping: items, by: \.list).mapValues { $0.sorted { ($0.sortOrder, $0.label) < ($1.sortOrder, $1.label) } }
    }

    /// Angebotene Werte: nur aktive; ein vorhandener, inzwischen inaktiver Wert bleibt sichtbar.
    public func options(_ list: String, keeping current: String? = nil) -> [ValueListItem] {
        (items[list] ?? []).filter { $0.isActive || $0.key == current }
    }

    public func label(_ list: String, _ key: String) -> String? {
        items[list]?.first { $0.key == key }?.label
    }

    public func short(_ list: String, _ key: String) -> String? {
        items[list]?.first { $0.key == key }.map { $0.short ?? $0.label }
    }
}

/// Formular-Schema der Basisdaten (`GET /forms/bauakte` bzw. Sync-Entität `formSchema`, key „bauakte“).
public struct FormSchema: Equatable, Sendable {
    public enum FieldType: String, Sendable {
        case text, textarea, number, integer, select, boolean, date
        /// Prüfpunkt (Erstbegehung): ok / nicht ok / entfällt, mit optionaler Bemerkung.
        case check
    }

    public struct Field: Equatable, Sendable, Identifiable {
        public let key: String
        public let label: String
        public let type: FieldType
        public let list: String?
        /// `project.<key>` (eingebaut) oder `project.custom.<key>` (eigenes Feld).
        public let path: String
        public let required: Bool
        public let unit: String?
        public let help: String?
        public let badge: Bool
        /// Erstbegehung: Fotos je Punkt anbieten. Bauakte (eingebautes Feld, z. B. Mischplatz): Fotos zum Feld,
        /// Datei-IDs in `project.<feld>PhotoIds` (siehe `photoKey`).
        public let photos: Bool
        /// Nur zeigen, wenn das Ja/Nein-Feld mit diesem Schlüssel auf „ja“ steht (z. B. Ort des Wasseranschlusses).
        public let showIf: String?
        /// Erstbegehung: Basisdaten-Pfad, in den der Server den Wert übernimmt (z. B. `project.totalArea`).
        public let target: String?
        public var id: String { path }

        public init(key: String, label: String, type: FieldType, list: String? = nil, path: String, required: Bool = false,
                    unit: String? = nil, help: String? = nil, badge: Bool = false, photos: Bool = false, target: String? = nil,
                    showIf: String? = nil) {
            self.key = key
            self.label = label
            self.type = type
            self.list = list
            self.path = path
            self.required = required
            self.unit = unit
            self.help = help
            self.badge = badge
            self.photos = photos
            self.target = target
            self.showIf = showIf
        }

        /// Schlüssel der Foto-IDs in `project` (z. B. „mixingSitePhotoIds“), nur bei eingebauten Feldern mit Fotos.
        public var photoKey: String? {
            let parts = projectPath
            guard photos, path.hasPrefix("project."), parts.count == 1 else { return nil }
            return "\(parts[0])PhotoIds"
        }

        /// Weg innerhalb von `project`: `["totalArea"]` bzw. `["custom", "fliesen"]`.
        public var projectPath: [String] {
            let parts = path.split(separator: ".").map(String.init)
            return parts.first == "project" ? Array(parts.dropFirst()) : parts
        }
    }

    public struct Group: Equatable, Sendable, Identifiable {
        public let key: String
        public let label: String
        public let fields: [Field]
        public var id: String { key }

        public init(key: String, label: String, fields: [Field]) {
            self.key = key
            self.label = label
            self.fields = fields
        }
    }

    public init(key: String, version: Int, groups: [Group], keyFields: [String]? = nil) {
        self.key = key
        self.version = version
        self.groups = groups
        self.configuredKeyFields = keyFields
    }

    public let key: String
    public let version: Int
    public let groups: [Group]
    /// Wichtigste Angaben laut Server (Verwaltung › Stammdaten), `nil` bei älteren Servern.
    public let configuredKeyFields: [String]?

    /// Höchstzahl der Wichtigsten Angaben.
    public static let maxKeyFields = 10
    /// Vorgabe des Servers, wenn er (noch) keine Auswahl liefert.
    public static let defaultKeyFields = ["projectType", "screedType", "baseLeveling", "construction", "nominalThicknessMm", "totalArea", "underfloorHeating",
                                           "heatingType", "strengthClass", "desiredDate"]

    /// Wichtigste Angaben in Anzeigereihenfolge: Auswahl des Büros bzw. Vorgabe, nur vorhandene Felder ohne mehrzeilige
    /// Texte, höchstens zehn. Bemerkungen sind kein Feld des Schemas, sie stehen in der Bauakte immer separat.
    public var keyFields: [Field] {
        let byKey = Dictionary(fields.filter { $0.type != .textarea }.map { ($0.key, $0) }, uniquingKeysWith: { first, _ in first })
        var seen = Set<String>()
        return (configuredKeyFields ?? Self.defaultKeyFields).filter { seen.insert($0).inserted }.compactMap { byKey[$0] }
            .prefix(Self.maxKeyFields).map { $0 }
    }

    public init?(_ data: JSONValue) {
        guard let groups = data["groups"]?.array else { return nil }
        key = data["key"]?.string ?? "bauakte"
        version = data["version"]?.number.map { Int($0) } ?? 0
        configuredKeyFields = data["keyFields"]?.array.map { $0.compactMap(\.string) }
        self.groups = groups.compactMap { group in
            guard let key = group["key"]?.string else { return nil }
            let fields = (group["fields"]?.array ?? []).compactMap { field -> Field? in
                guard let key = field["key"]?.string, let type = field["type"]?.string.flatMap(FieldType.init(rawValue:)) else { return nil }
                // Früheres Feld „Zugang / Besonderheiten“ (ältere Server): Der Text gehört zu „Hinweise und Zugang“
                // der Bauakte (`Bauakte.siteNotesAndAccess`) und ist kein eigenes Formularfeld mehr.
                if field["path"]?.string == "project.siteAccess" { return nil }
                return Field(key: key, label: field["label"]?.string ?? key, type: type, list: field["list"]?.string,
                             path: field["path"]?.string ?? "project.custom.\(key)", required: field["required"]?.bool ?? false,
                             unit: field["unit"]?.string, help: field["help"]?.string, badge: field["badge"]?.bool ?? false,
                             photos: field["photos"]?.bool ?? false, target: field["target"]?.string, showIf: field["showIf"]?.string)
            }
            return Group(key: key, label: group["label"]?.string ?? key, fields: fields)
        }
    }

    public var fields: [Field] { groups.flatMap(\.fields) }

    /// Sichtbar? Felder mit `showIf` nur, wenn das zugehörige Ja/Nein-Feld auf „ja“ steht.
    public func isShown(_ field: Field, in project: [String: JSONValue]) -> Bool {
        guard let owner = field.showIf.flatMap({ key in fields.first { $0.key == key } }) else { return true }
        return Self.value(owner, in: project).bool == true
    }

    /// Freitext „nur bei Ja“ (z. B. Ort Wasseranschluss) leeren, wenn das Ja/Nein-Feld auf „nein“ steht (wie der Server).
    /// Auswahlwerte (z. B. Art der Fußbodenheizung) bleiben gespeichert und sind dann nur ausgeblendet.
    public func clearingHidden(_ project: [String: JSONValue]) -> [String: JSONValue] {
        var result = project
        for field in fields where field.showIf != nil && field.type != .select {
            guard let owner = fields.first(where: { $0.key == field.showIf }), Self.value(owner, in: result).bool == false else { continue }
            if !Self.isEmpty(Self.value(field, in: result)) { result = Self.setting(.null, for: field, in: result) }
        }
        return result
    }

    /// Fehlende Pflichtangaben (Beschriftungen), in Anzeigereihenfolge; ausgeblendete Felder zählen nicht.
    public func missingRequired(in project: [String: JSONValue]) -> [String] {
        fields.filter { $0.required && isShown($0, in: project) && Self.isEmpty(Self.value($0, in: project)) }.map(\.label)
    }

    /// Eingebaute Baustellenbedingungen (Gruppe „Baustelle“), auch wenn sie im Designer verschoben wurden.
    public static let siteConditionKeys: Set<String> = ["buildingAccess", "mixingSite", "semiTrailerAccess", "semiTrailerNote", "waterOnSite",
                                                        "waterOnSiteLocation", "powerOnSite", "powerOnSiteLocation", "residualSand"]

    /// Felder je Schritt der Anlage: Objekt und Estrich, Baustellenbedingungen, Termine (Wunschtermin, Priorität) und
    /// Freitexte (mehrzeilig, zuletzt). Ausführung von/bis ergibt sich aus der Planung und wird bei der Anlage nicht gefragt.
    public struct CreationParts: Equatable, Sendable {
        public let object: [Group]
        public let conditions: [Field]
        public let schedule: [Field]
        public let texts: [Field]
    }

    public var creationParts: CreationParts {
        let scheduleKeys = ["desiredDate", "priority"]
        let skipped: Set<String> = ["plannedStart", "plannedEnd"]
        let schedule = scheduleKeys.compactMap { key in fields.first { $0.key == key && $0.type != .textarea } }
        let isSite = { (group: Group) in group.key == "baustelle" || group.label.trimmingCharacters(in: .whitespaces).lowercased() == "baustelle" }
        let conditions = groups.flatMap { group in
            group.fields.filter { field in
                field.type != .textarea && !scheduleKeys.contains(field.key) && !skipped.contains(field.key)
                    && (isSite(group) || (field.path.hasPrefix("project.") && field.projectPath.count == 1 && Self.siteConditionKeys.contains(field.key)))
            }
        }
        let used = Set((schedule + conditions).map(\.key))
        let object = groups.map { group in
            Group(key: group.key, label: group.label,
                  fields: group.fields.filter { $0.type != .textarea && !used.contains($0.key) && !skipped.contains($0.key) })
        }.filter { !$0.fields.isEmpty }
        return CreationParts(object: object, conditions: conditions, schedule: schedule, texts: fields.filter { $0.type == .textarea })
    }

    /// Kurzangaben für den Kopf (Felder mit `badge`), z. B. „182,5 m²“, „Zementestrich CT“.
    public func badges(for project: [String: JSONValue], lists: ValueLists) -> [String] {
        fields.filter(\.badge).compactMap { field in
            Self.display(field, Self.value(field, in: project), lists: lists, short: true)
        }
    }

    public static func value(_ field: Field, in project: [String: JSONValue]) -> JSONValue {
        var current: JSONValue = .object(project)
        for part in field.projectPath {
            current = current[part] ?? .null
        }
        return current
    }

    public static func setting(_ value: JSONValue, for field: Field, in project: [String: JSONValue]) -> [String: JSONValue] {
        let path = field.projectPath
        guard let first = path.first else { return project }
        var result = project
        if path.count == 1 {
            result[first] = value
        } else {
            var nested = result[first]?.object ?? [:]
            nested[path[1]] = value
            result[first] = .object(nested)
        }
        return result
    }

    public static func isEmpty(_ value: JSONValue) -> Bool {
        switch value {
        case .null: true
        case let .string(text): text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        default: false
        }
    }

    /// Anzeigewert: Werteliste → Beschriftung, Zahl mit Einheit, ja/nein, Datum.
    public static func display(_ field: Field, _ value: JSONValue, lists: ValueLists, short: Bool = false) -> String? {
        switch value {
        case .null: return nil
        case let .string(text):
            guard !text.trimmingCharacters(in: .whitespaces).isEmpty else { return nil }
            if field.type == .select, let list = field.list {
                return (short ? lists.short(list, text) : lists.label(list, text)) ?? text
            }
            if field.type == .date, let date = CalendarDay.date(text) {
                return date.formatted(date: .abbreviated, time: .omitted)
            }
            return text
        case let .number(number):
            let text = field.type == .integer ? String(Int(number))
                : number.formatted(.number.precision(.fractionLength(0...2)).locale(Locale(identifier: "de_DE")))
            return [text, field.unit].compactMap { $0 }.joined(separator: " ")
        case let .bool(flag):
            return short ? (flag ? field.label : nil) : (flag ? "Ja" : "Nein")
        default:
            return nil
        }
    }
}

extension BauakteService {
    /// Schema der Basisdaten: aus dem Sync, sonst der zuletzt geladene Stand; `nil` = feste Felder verwenden.
    public func formSchema(using client: AuthorizedClient? = nil) async -> FormSchema? {
        await formSchema(key: "bauakte", using: client)
    }

    /// Formular-Schema (`bauakte`, `erstbegehung`): aus dem Sync, sonst vom Server (zwischengespeichert), sonst `nil`.
    public func formSchema(key: String, using client: AuthorizedClient?) async -> FormSchema? {
        if let synced = try? await store.entities(.formSchema).first(where: { $0.data["key"]?.string == key }),
           let schema = FormSchema(synced.data) {
            return schema
        }
        if let client, let fresh: JSONValue = try? await client.get("forms/\(key)"), let schema = FormSchema(fresh) {
            if let data = try? JSONCoding.encoder.encode(fresh) {
                try? await store.setMeta("form_schema_\(key)", String(decoding: data, as: UTF8.self))
            }
            return schema
        }
        guard let text = (try? await store.meta("form_schema_\(key)")) ?? nil,
              let cached = try? JSONCoding.decoder.decode(JSONValue.self, from: Data(text.utf8)) else { return nil }
        return FormSchema(cached)
    }

    /// Wertelisten aus dem Sync.
    public func valueLists() async -> ValueLists {
        let entities = (try? await store.entities(.valueListItem)) ?? []
        return ValueLists(entities.compactMap { ValueListItem($0.data, id: $0.id) })
    }

    /// Werte des Bauvorhabens als Ganzes setzen (inkl. `custom`), `bauakte.update` mit `changes.project`.
    public func updateProject(json: [String: JSONValue], of id: UUID) async throws(BauakteError) {
        do {
            try await store.update(.bauakte, id: id, changes: ["project": .object(json)])
        } catch {
            throw .from(error)
        }
    }
}
