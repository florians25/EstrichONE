import Foundation

/// Digitales Aufmaß der Bauakte. Gerechnet wird nur auf dem Server nach der gewählten Ausgabe der ATV DIN 18353; die App erfasst Maße
/// und zeigt das Ergebnis. Daten wie `measurements/…` der Schnittstelle.
public enum TakeOffKind: String, Codable, Sendable, CaseIterable, Identifiable {
    case area, opening, edgeStrip, movementJoint, controlJoint, profile, edge, interruption, step, measuringPoint, fixture

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .area: "Fläche"
        case .opening: "Aussparung"
        case .edgeStrip: "Randdämmstreifen"
        case .movementJoint: "Bewegungsfuge"
        case .controlJoint: "Scheinfuge"
        case .profile: "Profil, Schiene"
        case .edge: "Kante, Sockel, Kehle"
        case .interruption: "Unterbrechung"
        case .step: "Stufe"
        case .measuringPoint: "CM-Messstelle"
        case .fixture: "Durchführung, Einbauteil"
        }
    }

    public var unit: String {
        switch self {
        case .area, .opening: "m²"
        case .step, .measuringPoint, .fixture: "Stück"
        default: "m"
        }
    }

    public var isArea: Bool { self == .area || self == .opening }
    public var isPiece: Bool { unit == "Stück" }
    /// Längenmaße, zu denen eine Unterbrechung gehören kann.
    public static let lengths: [TakeOffKind] = [.edgeStrip, .movementJoint, .controlJoint, .profile, .edge]
}

public struct TakeOffLine: Codable, Sendable, Equatable {
    public var kind: TakeOffKind
    public var text: String?
    public var count: Double
    public var expression: String
    public var target: TakeOffKind?
    public var perimeter: String?

    public init(kind: TakeOffKind, text: String? = nil, count: Double = 1, expression: String, target: TakeOffKind? = nil, perimeter: String? = nil) {
        self.kind = kind
        self.text = text
        self.count = count
        self.expression = expression
        self.target = target
        self.perimeter = perimeter
    }

    /// Rechenansatz zum Lesen: „7,40 x 5,20“, mit Anzahl „2 mal (…)“.
    public var formulaText: String {
        let text = expression.replacingOccurrences(of: "*", with: "x")
        return count == 1 ? text : "\(TakeOffText.number(count, 0...3)) mal (\(text))"
    }
}

public struct TakeOffArea: Codable, Sendable, Equatable, Identifiable {
    public var id: UUID
    public var roomId: UUID?
    public var floor: String?
    public var name: String
    public var screedType: String?
    public var thicknessMillimeters: Int?
    public var heated: Bool
    public var thicknessPoints: [Int]
    public var lines: [TakeOffLine]
    public var note: String?

    public init(id: UUID = .v7(), roomId: UUID? = nil, floor: String? = nil, name: String, screedType: String? = nil, thicknessMillimeters: Int? = nil,
                heated: Bool = false, thicknessPoints: [Int] = [], lines: [TakeOffLine] = [], note: String? = nil) {
        self.id = id
        self.roomId = roomId
        self.floor = floor
        self.name = name
        self.screedType = screedType
        self.thicknessMillimeters = thicknessMillimeters
        self.heated = heated
        self.thicknessPoints = thicknessPoints
        self.lines = lines
        self.note = note
    }

    public var title: String {
        [floor, name].compactMap { $0?.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.joined(separator: ", ")
    }

    /// „Zementestrich CT, 65 mm, Heizestrich“, mit Messpunkten der Mittelwert.
    public func detail(_ result: TakeOffAreaResult?) -> String {
        var parts = [screedType].compactMap { $0 }.filter { !$0.isEmpty }
        if let average = result?.averageThickness, !thicknessPoints.isEmpty {
            parts.append("im Mittel \(TakeOffText.number(average, 0...1)) mm")
        } else if let thicknessMillimeters {
            parts.append("\(thicknessMillimeters) mm")
        }
        if heated { parts.append("Heizestrich") }
        return parts.joined(separator: ", ")
    }
}

public struct TakeOffLineResult: Codable, Sendable, Equatable {
    public let quantity: Double?
    /// `true` abgezogen, `false` übermessen; sonst ohne Bedeutung.
    public let deducted: Bool?
    public let workingLength: Double?
    public let problem: String?

    public init(quantity: Double? = nil, deducted: Bool? = nil, workingLength: Double? = nil, problem: String? = nil) {
        self.quantity = quantity
        self.deducted = deducted
        self.workingLength = workingLength
        self.problem = problem
    }
}

public struct TakeOffAreaResult: Codable, Sendable, Equatable, Identifiable {
    public let id: UUID
    public let lines: [TakeOffLineResult]
    public let gross: Double
    public let deduction: Double
    public let net: Double
    public let averageThickness: Double?
    public let volume: Double?
}

public struct TakeOffTotal: Codable, Sendable, Equatable {
    public let kind: TakeOffKind
    public let quantity: Double
}

public struct TakeOffResult: Codable, Sendable, Equatable {
    public let areas: [TakeOffAreaResult]
    public let deduction: Double
    public let overmeasured: Double
    public let net: Double
    public let volume: Double
    public let workingLength: Double
    public let totals: [TakeOffTotal]
    public let hasProblems: Bool

    /// Kennzahlen über dem Aufmaß: die vier wichtigsten immer, weitere nur mit Wert.
    public var figures: [TakeOffFigure] {
        var list = [TakeOffFigure(label: "Fläche", value: TakeOffText.number(net), unit: "m²"),
                    TakeOffFigure(label: "Volumen", value: TakeOffText.number(volume), unit: "m³"),
                    TakeOffFigure(label: "Abgezogen", value: TakeOffText.number(deduction), unit: "m²"),
                    TakeOffFigure(label: "Übermessen", value: TakeOffText.number(overmeasured), unit: "m²")]
        if workingLength > 0 { list.append(TakeOffFigure(label: "Anarbeiten", value: TakeOffText.number(workingLength), unit: "m")) }
        return list + totals.map { TakeOffFigure(label: $0.kind.title, value: TakeOffText.quantity($0.quantity, $0.kind), unit: $0.kind.unit) }
    }
}

public struct TakeOffFigure: Sendable, Equatable, Identifiable {
    public let label: String
    public let value: String
    public let unit: String
    public var id: String { label }
}

public struct TakeOffRules: Codable, Sendable, Equatable {
    public let normId: UUID?
    public let standard: String
    public let edition: String
    public let openingLimit: Double
    public let interruptionLimit: Double

    public var text: String {
        "Gerechnet nach \(standard):\(edition). Aussparungen bis \(TakeOffText.number(openingLimit)) m² je Stück und Unterbrechungen bis "
            + "\(TakeOffText.number(interruptionLimit)) m je Stück werden übermessen, größere vollständig abgezogen. Fugen werden übermessen."
    }
}

public enum TakeOffBasis: String, Codable, Sendable, CaseIterable {
    case site, plan
    public var title: String { self == .site ? "Baustelle" : "Zeichnung" }
}

public enum TakeOffStatus: String, Codable, Sendable {
    case draft, final
    public var title: String { self == .final ? "Abgeschlossen" : "Entwurf" }
}

public struct TakeOffSummary: Decodable, Sendable, Equatable, Identifiable {
    public let id: UUID
    public let number: Int
    public let title: String
    public let measuredOn: String
    public let status: TakeOffStatus
    public let net: Double
    public let volume: Double
    public let areaCount: Int

    public var detail: String {
        ["Nr. \(number)", areaCount == 1 ? "1 Fläche" : "\(areaCount) Flächen",
         CalendarDay.date(measuredOn)?.formatted(.dateTime.day(.twoDigits).month(.twoDigits).year().locale(TakeOffText.german))]
            .compactMap { $0 }.joined(separator: ", ")
    }
}

public struct TakeOffSheet: Decodable, Sendable, Equatable, Identifiable {
    public static let readPermission = "measurements.read"
    public static let editPermission = "measurements.edit"

    public let id: UUID
    public let bauakteId: UUID
    public let number: Int
    public var title: String
    public var measuredOn: String
    public var basis: TakeOffBasis
    public let status: TakeOffStatus
    public var note: String?
    public let rules: TakeOffRules
    public var areas: [TakeOffArea]
    public let result: TakeOffResult
    public let version: Int

    /// Nur, wenn der Server das Modul ausdrücklich meldet: Ältere Server kennen es nicht.
    public static func isVisible(modules: AppModules, permissions: Set<String>) -> Bool {
        modules.states[AppModules.measurements] == true && permissions.contains(readPermission)
    }

    public func result(of area: UUID) -> TakeOffAreaResult? { result.areas.first { $0.id == area } }
}

/// Ausgabe einer Zahl und Hinweise zu einer Zeile.
public enum TakeOffText {
    static let german = Locale(identifier: "de_DE")

    public static func number(_ value: Double, _ digits: ClosedRange<Int> = 2...2) -> String {
        value.formatted(.number.precision(.fractionLength(digits)).locale(german))
    }

    public static func quantity(_ value: Double, _ kind: TakeOffKind) -> String {
        kind.isPiece && value == value.rounded() ? number(value, 0...0) : number(value)
    }

    /// Ergebnis einer Zeile („-0,72 m²“) und was damit geschah („Abzug, Anarbeiten 3,40 m“).
    public static func result(_ line: TakeOffLine, _ result: TakeOffLineResult?) -> (value: String?, remark: String?, isProblem: Bool) {
        guard let result else { return (nil, nil, false) }
        if let problem = result.problem { return (nil, problem, true) }
        let quantity = quantity(result.quantity ?? 0, line.kind) + " " + line.kind.unit
        switch result.deducted {
        case false?: return ("0,00 \(line.kind.unit)", "\(quantity) übermessen", false)
        case true?: return ("-\(quantity)", result.workingLength.map { "Abzug, Anarbeiten \(number($0)) m" } ?? "Abzug", false)
        case nil: return (quantity, nil, false)
        }
    }
}

/// Eingabe einer Zeile. Flächen werden als Länge und Breite, als fertiges Maß oder als Rechenansatz erfasst, alles andere als Maß oder
/// Rechenansatz; an den Server geht immer ein Rechenansatz.
public struct TakeOffLineInput: Sendable, Equatable {
    public enum Mode: String, Sendable, CaseIterable {
        case size, total, formula
    }

    public var kind: TakeOffKind { didSet { if !kind.isArea, mode == .size { mode = .total } } }
    public var mode: Mode
    public var text = ""
    public var count = "1"
    public var length = ""
    public var width = ""
    public var total = ""
    public var formula = ""
    public var target: TakeOffKind = .edgeStrip
    public var perimeter = ""

    public init(kind: TakeOffKind) {
        self.kind = kind
        mode = kind.isArea ? .size : .total
        if kind.isPiece { total = "1" }
    }

    public init(_ line: TakeOffLine) {
        self.init(kind: line.kind)
        text = line.text ?? ""
        count = TakeOffText.number(line.count, 0...3)
        perimeter = line.perimeter ?? ""
        target = line.target ?? .edgeStrip
        let parts = line.expression.components(separatedBy: CharacterSet(charactersIn: "*xX×")).map { $0.trimmingCharacters(in: .whitespaces) }
        if kind.isArea, parts.count == 2, parts.allSatisfy({ Self.value($0) != nil }) {
            mode = .size
            length = parts[0]
            width = parts[1]
        } else if Self.value(line.expression) != nil {
            mode = .total
            total = line.expression
        } else {
            mode = .formula
            formula = line.expression
        }
    }

    public var modes: [Mode] { kind.isArea ? [.size, .total, .formula] : [.total, .formula] }

    public func title(of mode: Mode) -> String {
        switch mode {
        case .size: "Länge und Breite"
        case .total: kind.isArea ? "Fläche in m²" : kind.isPiece ? "Stück" : "Länge in m"
        case .formula: "Rechenansatz"
        }
    }

    public var expression: String {
        switch mode {
        case .size: length.isBlank || width.isBlank ? "" : "\(length.trimmed) * \(width.trimmed)"
        case .total: total.trimmed
        case .formula: formula.trimmed
        }
    }

    /// Was vor dem Übernehmen noch fehlt; Feinheiten prüft der Server.
    public var missing: String? {
        switch mode {
        case .size where Self.value(length) == nil || Self.value(width) == nil: "Bitte Länge und Breite eingeben."
        case .total where Self.value(total) == nil: "Bitte das Maß eingeben."
        case .formula where formula.isBlank: "Bitte den Rechenansatz eingeben."
        default: Self.value(count) == nil ? "Bitte die Anzahl eingeben." : nil
        }
    }

    public var line: TakeOffLine {
        TakeOffLine(kind: kind, text: text.isBlank ? nil : text.trimmed, count: Self.value(count) ?? 1, expression: expression,
                    target: kind == .interruption ? target : nil, perimeter: kind == .opening && !perimeter.isBlank ? perimeter.trimmed : nil)
    }

    /// „4,20“ oder „4.20“.
    static func value(_ text: String) -> Double? {
        let clean = text.trimmed.replacingOccurrences(of: ",", with: ".")
        guard !clean.isEmpty, clean.allSatisfy({ $0.isASCII && ($0.isNumber || $0 == "." || $0 == "-") }) else { return nil }
        return Double(clean)
    }

    /// Gemessene Dicken „62; 65 70“; ungültige Angaben entfallen.
    public static func thicknessPoints(_ text: String) -> [Int] {
        text.split { !$0.isNumber }.compactMap { Int($0) }.filter { (1...500).contains($0) }
    }
}

private extension String {
    var trimmed: String { trimmingCharacters(in: .whitespacesAndNewlines) }
    var isBlank: Bool { trimmed.isEmpty }
}

private struct NewTakeOffBody: Encodable, Sendable { let id: UUID; let title: String?; let basis: TakeOffBasis; let fromRooms: Bool }

private struct SaveTakeOffBody: Encodable, Sendable {
    let version: Int
    let title: String
    let measuredOn: String
    let basis: TakeOffBasis
    let note: String?
    let normId: UUID?
    let areas: [TakeOffArea]
}

extension AuthorizedClient {
    public func takeOffs(of bauakte: UUID) async throws(APIError) -> [TakeOffSummary] {
        try await get("bauakten/\(bauakte.key)/measurements")
    }

    public func takeOff(_ id: UUID) async throws(APIError) -> TakeOffSheet { try await get("measurements/\(id.key)") }

    public func createTakeOff(in bauakte: UUID, id: UUID, title: String?, basis: TakeOffBasis, fromRooms: Bool) async throws(APIError) -> TakeOffSheet {
        try await post("bauakten/\(bauakte.key)/measurements", body: NewTakeOffBody(id: id, title: title, basis: basis, fromRooms: fromRooms))
    }

    /// Speichern und rechnen; `version` schützt vor dem Überschreiben fremder Änderungen (409).
    public func saveTakeOff(_ sheet: TakeOffSheet) async throws(APIError) -> TakeOffSheet {
        let body = try? JSONEncoder().encode(SaveTakeOffBody(version: sheet.version, title: sheet.title, measuredOn: sheet.measuredOn, basis: sheet.basis,
                                                             note: sheet.note, normId: sheet.rules.normId, areas: sheet.areas))
        return try await send(APIRequest(method: "PUT", path: "measurements/\(sheet.id.key)", body: body, contentType: "application/json"))
    }

    public func finalizeTakeOff(_ id: UUID) async throws(APIError) -> TakeOffSheet { try await post("measurements/\(id.key)/finalize") }
    public func reopenTakeOff(_ id: UUID) async throws(APIError) -> TakeOffSheet { try await post("measurements/\(id.key)/reopen") }
    public func applyTakeOffToRooms(_ id: UUID) async throws(APIError) -> TakeOffSheet { try await post("measurements/\(id.key)/apply-rooms") }
    public func takeOffPDF(_ id: UUID) async throws(APIError) -> Data { try await get("measurements/\(id.key)/sheet.pdf") }

    public func deleteTakeOff(_ id: UUID) async throws(APIError) {
        let _: NoContent = try await send(APIRequest(method: "DELETE", path: "measurements/\(id.key)"))
    }
}

/// Estricharten des Betriebs zur Auswahl.
public struct TakeOffScreed: Decodable, Sendable {
    public let name: String
    public let isActive: Bool
}

extension AuthorizedClient {
    public func screedNames() async throws(APIError) -> [String] {
        let list: [TakeOffScreed] = try await get("screed-types")
        return list.filter(\.isActive).map(\.name)
    }
}
