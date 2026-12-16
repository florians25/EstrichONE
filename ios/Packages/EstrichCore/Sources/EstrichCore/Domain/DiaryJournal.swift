import Foundation

/// Niederschlag im Bautagebuch (Server: `DiaryPrecipitation`).
public enum DiaryPrecipitation: String, CaseIterable, Identifiable, Codable, Sendable {
    case none, light, moderate, heavy

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .none: "kein"
        case .light: "leicht"
        case .moderate: "mäßig"
        case .heavy: "stark"
        }
    }
}

/// Wind im Bautagebuch (Server: `DiaryWind`).
public enum DiaryWind: String, CaseIterable, Identifiable, Codable, Sendable {
    case calm, light, strong, storm

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .calm: "windstill"
        case .light: "schwach"
        case .strong: "stark"
        case .storm: "Sturm"
        }
    }
}

/// Person vor Ort mit Stunden (Server: `DiaryStaff`).
public struct DiaryStaff: Identifiable, Equatable, Codable, Sendable {
    /// Nur auf dem Gerät (Zeilen in Listen), wird nicht übertragen.
    public var id = UUID()
    public var userId: UUID?
    public var name: String
    public var hours: Double?
    public var role: String?

    public init(userId: UUID? = nil, name: String, hours: Double? = nil, role: String? = nil) {
        self.userId = userId
        self.name = name
        self.hours = hours
        self.role = role
    }

    init?(_ json: JSONValue) {
        guard let name = json["name"]?.string, !name.isEmpty else { return nil }
        self.init(userId: json["userId"]?.string.flatMap(UUID.init(uuidString:)), name: name, hours: json["hours"]?.number,
                  role: json["role"]?.string)
    }

    var json: JSONValue {
        .object(["userId": JSONValue(userId), "name": .string(name.trimmingCharacters(in: .whitespacesAndNewlines)),
                 "hours": JSONValue(hours), "role": JSONValue(DiaryJournal.clean(role))])
    }
}

/// Ausgeführte Leistung: Raum oder Fläche mit m², Estrichart und Dicke (Server: `DiaryWork`).
public struct DiaryWork: Identifiable, Equatable, Codable, Sendable {
    public var id = UUID()
    public var roomId: UUID?
    public var room: String
    public var areaSquareMeters: Double?
    public var screedType: String?
    public var thicknessMm: Int?
    public var note: String?

    public init(roomId: UUID? = nil, room: String, areaSquareMeters: Double? = nil, screedType: String? = nil, thicknessMm: Int? = nil,
                note: String? = nil) {
        self.roomId = roomId
        self.room = room
        self.areaSquareMeters = areaSquareMeters
        self.screedType = screedType
        self.thicknessMm = thicknessMm
        self.note = note
    }

    /// Leistung aus einem Raum der Bauakte (Bezeichnung mit Geschoss, Fläche, Dicke).
    public init(room: Room, screedType: String? = nil) {
        self.init(roomId: room.id, room: [room.name, room.floor].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " "),
                  areaSquareMeters: room.areaSquareMeters, screedType: screedType, thicknessMm: room.thicknessMillimeters)
    }

    init?(_ json: JSONValue) {
        guard let room = json["room"]?.string, !room.isEmpty else { return nil }
        self.init(roomId: json["roomId"]?.string.flatMap(UUID.init(uuidString:)), room: room, areaSquareMeters: json["areaSquareMeters"]?.number,
                  screedType: json["screedType"]?.string, thicknessMm: json["thicknessMm"]?.number.map { Int($0) }, note: json["note"]?.string)
    }

    var json: JSONValue {
        .object(["roomId": JSONValue(roomId), "room": .string(room.trimmingCharacters(in: .whitespacesAndNewlines)),
                 "areaSquareMeters": JSONValue(areaSquareMeters), "screedType": JSONValue(DiaryJournal.clean(screedType)),
                 "thicknessMm": JSONValue(thicknessMm.map(Double.init)), "note": JSONValue(DiaryJournal.clean(note))])
    }
}

/// Materialeingang mit Lieferschein (Server: `DiaryDelivery`).
public struct DiaryDelivery: Identifiable, Equatable, Codable, Sendable {
    public var id = UUID()
    public var material: String
    public var quantity: Double?
    public var unit: String?
    public var supplier: String?
    public var deliveryNote: String?

    public init(material: String, quantity: Double? = nil, unit: String? = nil, supplier: String? = nil, deliveryNote: String? = nil) {
        self.material = material
        self.quantity = quantity
        self.unit = unit
        self.supplier = supplier
        self.deliveryNote = deliveryNote
    }

    init?(_ json: JSONValue) {
        guard let material = json["material"]?.string, !material.isEmpty else { return nil }
        self.init(material: material, quantity: json["quantity"]?.number, unit: json["unit"]?.string, supplier: json["supplier"]?.string,
                  deliveryNote: json["deliveryNote"]?.string)
    }

    var json: JSONValue {
        .object(["material": .string(material.trimmingCharacters(in: .whitespacesAndNewlines)), "quantity": JSONValue(quantity),
                 "unit": JSONValue(DiaryJournal.clean(unit)), "supplier": JSONValue(DiaryJournal.clean(supplier)),
                 "deliveryNote": JSONValue(DiaryJournal.clean(deliveryNote))])
    }
}

/// Erweiterte Angaben des Tages nach VOB/B-Praxis (alles optional): Wetter mittags, Niederschlag, Wind, Arbeitszeit,
/// Personal mit Stunden, Geräte, Leistungen, Materialeingang, Behinderungen und Bedenken, Vorkommnisse, Anordnungen,
/// Besucher und eigene Baustellenwerte aus dem Formular „Bautagebuch“ der Stammdaten.
public struct DiaryJournal: Equatable, Codable, Sendable {
    public var temperatureNoonCelsius: Int?
    public var precipitation: DiaryPrecipitation?
    public var wind: DiaryWind?
    /// `HH:mm:ss`
    public var startTime: String?
    public var endTime: String?
    public var crew: String?
    public var staff: [DiaryStaff] = []
    public var equipment: [String] = []
    public var work: [DiaryWork] = []
    public var deliveries: [DiaryDelivery] = []
    public var hindrances: String?
    public var hindranceNotice = false
    public var concerns: String?
    public var incidents: String?
    public var instructions: String?
    public var visitors: String?
    /// „Was ist noch zu tun?“ für den nächsten Tag oder Einsatz.
    public var openTasks: String?
    /// „Sonstige Anmerkungen“.
    public var remarks: String?
    /// Eigene Felder (Schlüssel aus dem Formular).
    public var values: [String: JSONValue] = [:]

    public init() {}

    public static func clean(_ text: String?) -> String? {
        let trimmed = text?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        return trimmed.isEmpty ? nil : trimmed
    }

    /// Personen, Leistungen und Lieferungen ohne Namen fallen weg; leere Werte ebenso.
    public var cleaned: DiaryJournal {
        var copy = self
        copy.staff = staff.filter { !$0.name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
        copy.work = work.filter { !$0.room.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
        copy.deliveries = deliveries.filter { !$0.material.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
        copy.equipment = equipment.compactMap { Self.clean($0) }
        copy.values = values.filter { !FormSchema.isEmpty($0.value) && $0.value != .array([]) }
        return copy
    }

    /// Enthält der Tag außer dem Text eine Angabe?
    public var hasContent: Bool {
        let c = cleaned
        return !c.staff.isEmpty || !c.work.isEmpty || !c.deliveries.isEmpty || !c.equipment.isEmpty || !c.values.isEmpty
            || [hindrances, concerns, incidents, instructions, visitors, openTasks, remarks].contains { Self.clean($0) != nil } || hindranceNotice
    }

    /// Selbst erfasste Angaben ohne die Vorbelegung aus der Planung (Personal, Geräte): entscheidet, ob ein Entwurf
    /// aufbewahrt wird.
    public var hasEnteredContent: Bool {
        let c = cleaned
        return !c.work.isEmpty || !c.deliveries.isEmpty || !c.values.isEmpty || hindranceNotice
            || [hindrances, concerns, incidents, instructions, visitors, openTasks, remarks].contains { Self.clean($0) != nil }
    }

    /// Summe der Stunden aller Personen.
    public var totalHours: Double { staff.compactMap(\.hours).reduce(0, +) }
    /// Summe der ausgeführten Fläche.
    public var totalArea: Double { work.compactMap(\.areaSquareMeters).reduce(0, +) }

    /// Felder für `diary.create` (nur gesetzte, damit ältere Server nicht über unbekannte Angaben stolpern).
    var payload: [String: JSONValue] {
        let c = cleaned
        var result: [String: JSONValue] = [:]
        if let temperatureNoonCelsius { result["temperatureNoonCelsius"] = .number(Double(temperatureNoonCelsius)) }
        if let precipitation { result["precipitation"] = .string(precipitation.rawValue) }
        if let wind { result["wind"] = .string(wind.rawValue) }
        if let startTime = Self.clean(startTime) { result["startTime"] = .string(startTime) }
        if let endTime = Self.clean(endTime) { result["endTime"] = .string(endTime) }
        if let crew = Self.clean(crew) { result["crew"] = .string(crew) }
        if !c.staff.isEmpty { result["staff"] = .array(c.staff.map(\.json)) }
        if !c.equipment.isEmpty { result["equipment"] = .array(c.equipment.map(JSONValue.string)) }
        if !c.work.isEmpty { result["work"] = .array(c.work.map(\.json)) }
        if !c.deliveries.isEmpty { result["deliveries"] = .array(c.deliveries.map(\.json)) }
        if let text = Self.clean(hindrances) { result["hindrances"] = .string(text) }
        if hindranceNotice { result["hindranceNotice"] = .bool(true) }
        if let text = Self.clean(concerns) { result["concerns"] = .string(text) }
        if let text = Self.clean(incidents) { result["incidents"] = .string(text) }
        if let text = Self.clean(instructions) { result["instructions"] = .string(text) }
        if let text = Self.clean(visitors) { result["visitors"] = .string(text) }
        if let text = Self.clean(openTasks) { result["openTasks"] = .string(text) }
        if let text = Self.clean(remarks) { result["remarks"] = .string(text) }
        if !c.values.isEmpty { result["values"] = .object(c.values) }
        return result
    }

    /// Aus den Daten eines Eintrags (Sync).
    public init(_ data: JSONValue) {
        temperatureNoonCelsius = data["temperatureNoonCelsius"]?.number.map { Int($0) }
        precipitation = data["precipitation"]?.string.flatMap(DiaryPrecipitation.init(rawValue:))
        wind = data["wind"]?.string.flatMap(DiaryWind.init(rawValue:))
        startTime = data["startTime"]?.string
        endTime = data["endTime"]?.string
        crew = data["crew"]?.string
        staff = (data["staff"]?.array ?? []).compactMap { DiaryStaff($0) }
        equipment = (data["equipment"]?.array ?? []).compactMap { $0.string }
        work = (data["work"]?.array ?? []).compactMap { DiaryWork($0) }
        deliveries = (data["deliveries"]?.array ?? []).compactMap { DiaryDelivery($0) }
        hindrances = data["hindrances"]?.string
        hindranceNotice = data["hindranceNotice"]?.bool ?? false
        concerns = data["concerns"]?.string
        incidents = data["incidents"]?.string
        instructions = data["instructions"]?.string
        visitors = data["visitors"]?.string
        openTasks = data["openTasks"]?.string
        remarks = data["remarks"]?.string
        values = data["values"]?.object ?? [:]
    }

    /// Arbeitsstunden aus Beginn und Ende abzüglich Pause nach ArbZG (über 6 Std. 30 Min., über 9 Std. 45 Min.),
    /// auf Viertelstunden gerundet (wie im Web).
    public static func workHours(start: String?, end: String?) -> Double? {
        func minutes(_ text: String?) -> Int? {
            let parts = (text ?? "").split(separator: ":")
            guard parts.count >= 2, let h = Int(parts[0]), let m = Int(parts[1]) else { return nil }
            return h * 60 + m
        }
        guard let a = minutes(start), let b = minutes(end), b > a else { return nil }
        let total = b - a
        let pause = total > 9 * 60 ? 45 : total > 6 * 60 ? 30 : 0
        return (Double(total - pause) / 60 * 4).rounded() / 4
    }

    /// Vorbelegung aus der Einsatzplanung des Tages: Personen ohne Doppelte mit Stunden aus Beginn und Ende,
    /// Fahrzeuge und Maschinen, Kolonne, früheste und späteste Uhrzeit.
    public static func prefill(from assignments: [Assignment], day: String, bauakteId: UUID) -> DiaryJournal {
        let today = assignments.filter { $0.day == day && $0.bauakteId == bauakteId }.sorted { ($0.startTime ?? "99") < ($1.startTime ?? "99") }
        var journal = DiaryJournal()
        journal.startTime = today.compactMap { $0.startTime }.min()
        journal.endTime = today.compactMap { $0.endTime }.max()
        journal.crew = today.compactMap { $0.crewName }.first
        let hours = workHours(start: journal.startTime, end: journal.endTime)
        for person in today.flatMap({ $0.people }) where !journal.staff.contains(where: { $0.userId == person.id }) {
            journal.staff.append(DiaryStaff(userId: person.id, name: person.name, hours: hours))
        }
        var seen = Set<String>()
        journal.equipment = today.flatMap { $0.resources }.map { $0.name }.filter { seen.insert($0).inserted }
        return journal
    }
}

/// Standardabschnitte des Bautagebuchs (Schlüssel wie im Formular, Typ „section“).
public enum DiarySection: String, CaseIterable, Sendable {
    case weather, worktime, staff, equipment, work, deliveries, text, hindrances, incidents, instructions, visitors, media, signature

    public var title: String {
        switch self {
        case .weather: "Wetter"
        case .worktime: "Arbeitszeit und Kolonne"
        case .staff: "Personal vor Ort"
        case .equipment: "Geräte und Fahrzeuge"
        case .work: "Ausgeführte Leistungen"
        case .deliveries: "Materialeingang und Lieferscheine"
        case .text: "Tagesbericht"
        case .hindrances: "Behinderungen und Bedenken"
        case .incidents: "Besondere Vorkommnisse"
        case .instructions: "Anordnungen des Auftraggebers"
        case .visitors: "Besucher"
        case .media: "Fotos, Videos und Sprachnotizen"
        case .signature: "Unterschrift Bauleiter"
        }
    }
}

/// Formular „Bautagebuch“ (Verwaltung › Stammdaten): Reihenfolge, Gruppen, ausgeblendete Abschnitte und eigene Felder.
public struct DiaryForm: Equatable, Sendable {
    public enum FieldType: String, Sendable {
        case text, textarea, number, integer, boolean, select, date, time, photo
    }

    public struct Field: Equatable, Sendable, Identifiable {
        public let key: String
        public let label: String
        public let type: FieldType
        public let unit: String?
        public let help: String?
        public let list: String?
        public let required: Bool
        /// Nur bei „Ja“ auf diese Ja/Nein-Frage (Nachfrage).
        public let showIf: String?
        public var id: String { key }

        public init(key: String, label: String, type: FieldType, unit: String? = nil, help: String? = nil, list: String? = nil, required: Bool = false,
                    showIf: String? = nil) {
            self.key = key
            self.label = label
            self.type = type
            self.unit = unit
            self.help = help
            self.list = list
            self.required = required
            self.showIf = showIf
        }
    }

    /// Kurzfrage des Tagesberichts mit den Nachfragen bei „Ja“.
    public struct Question: Equatable, Sendable, Identifiable {
        public let field: Field
        public let followUps: [Field]
        public var id: String { field.key }
    }

    public enum Item: Equatable, Sendable, Identifiable {
        case section(DiarySection, label: String, help: String?, required: Bool)
        case field(Field)

        public var id: String {
            switch self {
            case let .section(section, _, _, _): "section-\(section.rawValue)"
            case let .field(field): "field-\(field.key)"
            }
        }
    }

    public struct Group: Equatable, Sendable, Identifiable {
        public let key: String
        public let label: String
        public let items: [Item]
        public var id: String { key }
    }

    public let groups: [Group]
    /// Kurzfragen aus den Stammdaten (Schlüssel, höchstens drei).
    public let quickKeys: [String]
    /// Felder und Textbausteine der kurzen Erfassung (Stammdaten › Tagesbericht).
    public let dailyReport: DailyReport

    /// Höchstzahl der Kurzfragen (wie der Server).
    public static let maxQuestions = 3
    private static let quickTypes: Set<FieldType> = [.boolean, .number, .integer, .select, .text]

    public init(groups: [Group], quickKeys: [String] = [], dailyReport: DailyReport = .standard) {
        self.groups = groups
        self.quickKeys = quickKeys
        self.dailyReport = dailyReport
    }

    /// Kurzfragen in der Reihenfolge der Stammdaten: aktive eigene Felder kompakter Typen, höchstens drei, mit Nachfragen.
    public var questions: [Question] {
        let all = fields
        var seen = Set<String>()
        return quickKeys.filter { seen.insert($0).inserted }
            .compactMap { key in all.first { $0.key == key && $0.showIf == nil && Self.quickTypes.contains($0.type) } }
            .prefix(Self.maxQuestions)
            .map { q in Question(field: q, followUps: all.filter { $0.showIf == q.key }) }
    }

    /// Ohne Formular (älterer Server): alle Standardabschnitte, keine eigenen Felder; Materialeingang und Wetter mit geringer Priorität am Ende.
    public static let standard = DiaryForm(groups: [
        Group(key: "tag", label: "Arbeitstag", items: standardItems([.worktime])),
        Group(key: "einsatz", label: "Personal und Leistung", items: standardItems([.staff, .equipment, .work])),
        Group(key: "bericht", label: "Bericht", items: standardItems([.text, .hindrances, .incidents, .instructions, .visitors])),
        Group(key: "nachweis", label: "Nachweise", items: standardItems([.media, .signature])),
        Group(key: "material", label: "Materialeingang", items: standardItems([.deliveries])),
        Group(key: "wetter", label: "Wetter", items: standardItems([.weather])),
    ])

    private static func standardItems(_ sections: [DiarySection]) -> [Item] {
        sections.map { section -> Item in Item.section(section, label: section.title, help: nil, required: false) }
    }

    /// Aus dem Schema (Sync-Entität `formSchema`, key „bautagebuch“): nur aktive Felder, die für die Objektart gelten.
    public init?(_ data: JSONValue, objectType: String?) {
        guard let groups = data["groups"]?.array else { return nil }
        self.groups = groups.compactMap { group -> Group? in
            guard let key = group["key"]?.string else { return nil }
            let items = (group["fields"]?.array ?? []).compactMap { field -> Item? in
                guard let key = field["key"]?.string, let type = field["type"]?.string else { return nil }
                if field["inactive"]?.bool == true { return nil }
                let types = (field["objectTypes"]?.array ?? []).compactMap(\.string)
                if !types.isEmpty, !(objectType.map { types.contains($0) } ?? false) { return nil }
                let label = field["label"]?.string ?? key
                let help = field["help"]?.string
                let required = field["required"]?.bool ?? false
                if type == "section" {
                    guard let section = DiarySection(rawValue: key) else { return nil }
                    return Item.section(section, label: label, help: help, required: required)
                }
                guard let fieldType = FieldType(rawValue: type) else { return nil }
                return .field(Field(key: key, label: label, type: fieldType, unit: field["unit"]?.string, help: help, list: field["list"]?.string,
                                    required: required, showIf: field["showIf"]?.string))
            }
            return items.isEmpty ? nil : Group(key: key, label: group["label"]?.string ?? key, items: items)
        }
        self.quickKeys = (data["keyFields"]?.array ?? []).compactMap(\.string)
        self.dailyReport = DailyReport(data["dailyReport"])
    }

    public var items: [Item] { groups.flatMap(\.items) }

    /// Sichtbare Standardabschnitte.
    public var sections: Set<DiarySection> {
        Set(items.compactMap { item -> DiarySection? in
            guard case let .section(section, _, _, _) = item else { return nil }
            return section
        })
    }

    /// Eigene Felder (Baustellenwerte).
    public var fields: [Field] {
        items.compactMap { item -> Field? in
            guard case let .field(field) = item else { return nil }
            return field
        }
    }

    /// Fehlende Pflichtangaben (Beschriftungen) in Anzeigereihenfolge.
    public func missingRequired(text: String, weather: DiaryWeather?, journal: DiaryJournal, hasSignature: Bool) -> [String] {
        let c = journal.cleaned
        return items.compactMap { item -> String? in
            switch item {
            case let .section(section, label, _, required):
                guard required else { return nil }
                let empty: Bool
                switch section {
                case .weather: empty = weather == nil
                case .text: empty = text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
                case .staff: empty = c.staff.isEmpty
                case .work: empty = c.work.isEmpty
                case .deliveries: empty = c.deliveries.isEmpty
                case .equipment: empty = c.equipment.isEmpty
                case .signature: empty = !hasSignature
                default: empty = false
                }
                return empty ? label : nil
            case let .field(field):
                guard field.required else { return nil }
                return c.values[field.key] == nil ? field.label : nil
            }
        }
    }
}

/// Kurze Erfassung des Tagesberichts in den Apps nach Stammdaten › Tagesbericht: welche Felder erscheinen, welche Pflicht sind,
/// ihre Beschriftungen und Platzhalter sowie die Textbausteine. Ohne oder mit unbekannter Einstellung gilt die Vorgabe (bisheriges Verhalten).
public struct DailyReport: Equatable, Sendable {
    public enum Key: String, CaseIterable, Sendable {
        case text, media, openTasks, remarks, staff, hindrances, weather
    }

    public struct Field: Equatable, Sendable {
        public let key: Key
        public let visible: Bool
        public let required: Bool
        public let label: String
        public let placeholder: String?

        public init(key: Key, visible: Bool, required: Bool, label: String, placeholder: String? = nil) {
            self.key = key
            self.visible = visible
            self.required = required
            self.label = label
            self.placeholder = placeholder
        }
    }

    public let fields: [Key: Field]
    public let phrases: [String]

    public static let defaultFields: [Field] = [
        Field(key: .text, visible: true, required: true, label: "Was wurde gemacht?", placeholder: "Zum Beispiel Estrich im EG eingebracht, 65 mm"),
        Field(key: .media, visible: true, required: false, label: "Fotos und Videos"),
        Field(key: .openTasks, visible: true, required: false, label: "Was ist noch zu tun?", placeholder: "Für den nächsten Tag oder Einsatz"),
        Field(key: .remarks, visible: true, required: false, label: "Sonstige Anmerkungen", placeholder: "Optional"),
        Field(key: .staff, visible: false, required: false, label: "Personal und Stunden"),
        Field(key: .hindrances, visible: false, required: false, label: "Behinderungen", placeholder: "Zum Beispiel Zufahrt gesperrt, Vorgewerk nicht fertig"),
        Field(key: .weather, visible: false, required: false, label: "Wetter"),
    ]

    public static let defaultPhrases = [
        "Estrich eingebracht", "Randdämmstreifen gesetzt", "Folie verlegt", "Aufheizen begonnen",
        "CM-Messung durchgeführt", "Baustelle nicht frei", "Wartezeit wegen Vorgewerk", "Material angeliefert",
    ]

    public static let standard = DailyReport(nil)

    /// Aus `dailyReport` des Formulars „bautagebuch“; fehlende oder unbekannte Angaben behalten die Vorgabe.
    /// „Was wurde gemacht?“ ist immer sichtbar und Pflicht, ein ausgeblendetes Feld nie Pflicht.
    public init(_ data: JSONValue?) {
        let stored = data?["fields"]?.array ?? []
        var fields: [Key: Field] = [:]
        for fallback in Self.defaultFields {
            guard let item = stored.first(where: { $0["key"]?.string == fallback.key.rawValue }) else {
                fields[fallback.key] = fallback
                continue
            }
            let visible = fallback.key == .text || (item["visible"]?.bool ?? fallback.visible)
            let required = fallback.key == .text || (visible && (item["required"]?.bool ?? fallback.required))
            let label = DiaryJournal.clean(item["label"]?.string) ?? fallback.label
            let placeholder = DiaryJournal.clean(item["placeholder"]?.string)
            fields[fallback.key] = Field(key: fallback.key, visible: visible, required: required, label: label, placeholder: placeholder)
        }
        self.fields = fields
        if let phrases = data?["phrases"]?.array {
            var seen = Set<String>()
            self.phrases = phrases.compactMap { DiaryJournal.clean($0.string) }.filter { seen.insert($0.lowercased()).inserted }
        } else {
            self.phrases = Self.defaultPhrases
        }
    }

    public func field(_ key: Key) -> Field {
        fields[key] ?? Self.defaultFields.first(where: { $0.key == key })!
    }

    public func isVisible(_ key: Key) -> Bool { field(key).visible }

    /// Fehlende Pflichtangaben der kurzen Erfassung (Beschriftungen in Anzeigereihenfolge).
    public func missingRequired(text: String, mediaCount: Int, journal: DiaryJournal, weather: DiaryWeather?) -> [String] {
        let c = journal.cleaned
        return Key.allCases.compactMap { key -> String? in
            let f = field(key)
            guard f.visible, f.required else { return nil }
            let empty: Bool
            switch key {
            case .text: empty = text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
            case .media: empty = mediaCount == 0
            case .openTasks: empty = DiaryJournal.clean(c.openTasks) == nil
            case .remarks: empty = DiaryJournal.clean(c.remarks) == nil
            case .staff: empty = c.staff.isEmpty
            case .hindrances: empty = DiaryJournal.clean(c.hindrances) == nil
            case .weather: empty = weather == nil
            }
            return empty ? f.label : nil
        }
    }
}

extension BauakteService {
    /// Formular „Bautagebuch“ aus dem Sync (offline), sonst vom Server, sonst die Standardabschnitte.
    public func diaryForm(objectType: String?, using client: AuthorizedClient?) async -> DiaryForm {
        if let synced = try? await store.entities(.formSchema).first(where: { $0.data["key"]?.string == "bautagebuch" }),
           let form = DiaryForm(synced.data, objectType: objectType) {
            return form
        }
        if let client, let fresh: JSONValue = try? await client.get("forms/bautagebuch"), let form = DiaryForm(fresh, objectType: objectType) {
            return form
        }
        return .standard
    }
}

extension DiaryEntry {
    /// „Noch zu tun“ für den nächsten Tag oder Einsatz: aus dem neuesten Tagesbericht der Baustelle, `nil`, wenn dort nichts offen ist
    /// (wie Web und Android).
    public static func latestOpenTasks(_ entries: [DiaryEntry]) -> DiaryEntry? {
        let newest = entries.max { a, b in
            a.day != b.day ? a.day < b.day : (a.createdAt ?? .distantPast) < (b.createdAt ?? .distantPast)
        }
        guard let newest, DiaryJournal.clean(newest.journal.openTasks) != nil else { return nil }
        return newest
    }
}
