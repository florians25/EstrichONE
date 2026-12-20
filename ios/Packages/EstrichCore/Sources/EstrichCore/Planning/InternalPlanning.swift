import Foundation

/// Interner Planbereich (Stammdaten der Firma), z. B. „VERW Verwaltung“ für Bürozeit, „LAGER“ oder „WERKST“.
/// Personen werden dort wie auf einer Baustelle eingeplant, nur ohne Bauakte, Adresse und Route (`GET /planning/areas`).
public struct InternalArea: Codable, Equatable, Hashable, Sendable, Identifiable {
    public let id: UUID
    public let code: String
    public let name: String
    public var color: String?
    public var isActive: Bool
    public var sortOrder: Int

    public init(id: UUID, code: String, name: String, color: String? = nil, isActive: Bool = true, sortOrder: Int = 0) {
        self.id = id
        self.code = code
        self.name = name
        self.color = color
        self.isActive = isActive
        self.sortOrder = sortOrder
    }

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = try c.decode(UUID.self, forKey: .id)
        code = try c.decode(String.self, forKey: .code)
        name = try c.decodeIfPresent(String.self, forKey: .name) ?? ""
        color = try c.decodeIfPresent(String.self, forKey: .color)
        isActive = try c.decodeIfPresent(Bool.self, forKey: .isActive) ?? true
        sortOrder = try c.decodeIfPresent(Int.self, forKey: .sortOrder) ?? 0
    }

    private enum CodingKeys: String, CodingKey { case id, code, name, color, isActive, sortOrder }

    /// „VERW Verwaltung“
    public var label: String { name.isEmpty ? code : "\(code) \(name)" }
}

/// Einplanung auf einen internen Bereich an einem Tag (`InternalAssignmentView`); ohne Uhrzeit ganztägig.
public struct InternalSlot: Codable, Equatable, Sendable, Identifiable {
    public let id: UUID
    public let areaId: UUID
    public let areaCode: String
    public let areaName: String
    public var areaColor: String?
    public let day: String
    public var startTime: String?
    public var endTime: String?
    public var people: [StaffingDay.Person]
    public var notes: String?
    public var warnings: [String]
    /// Aus dem Standard-Arbeitsplan (wiederkehrend, ohne Speichern); sonst `nil`.
    public var standardRuleId: UUID?

    public init(id: UUID, areaId: UUID, areaCode: String, areaName: String, areaColor: String? = nil, day: String, startTime: String? = nil,
                endTime: String? = nil, people: [StaffingDay.Person], notes: String? = nil, warnings: [String] = [], standardRuleId: UUID? = nil) {
        self.id = id
        self.areaId = areaId
        self.areaCode = areaCode
        self.areaName = areaName
        self.areaColor = areaColor
        self.day = day
        self.startTime = startTime
        self.endTime = endTime
        self.people = people
        self.notes = notes
        self.warnings = warnings
        self.standardRuleId = standardRuleId
    }

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = try c.decode(UUID.self, forKey: .id)
        areaId = try c.decode(UUID.self, forKey: .areaId)
        areaCode = try c.decodeIfPresent(String.self, forKey: .areaCode) ?? ""
        areaName = try c.decodeIfPresent(String.self, forKey: .areaName) ?? ""
        areaColor = try c.decodeIfPresent(String.self, forKey: .areaColor)
        day = try c.decode(String.self, forKey: .day)
        startTime = try c.decodeIfPresent(String.self, forKey: .startTime)
        endTime = try c.decodeIfPresent(String.self, forKey: .endTime)
        people = try c.decodeIfPresent([StaffingDay.Person].self, forKey: .people) ?? []
        notes = try c.decodeIfPresent(String.self, forKey: .notes)
        warnings = try c.decodeIfPresent([String].self, forKey: .warnings) ?? []
        standardRuleId = try c.decodeIfPresent(UUID.self, forKey: .standardRuleId)
    }

    private enum CodingKeys: String, CodingKey { case id, areaId, areaCode, areaName, areaColor, day, startTime, endTime, people, notes, warnings, standardRuleId }

    /// „Interner Bereich“ bzw. „Standard-Arbeitsplan“ (wiederkehrend)
    public var kindText: String { standardRuleId == nil ? "Interner Bereich" : "Standard-Arbeitsplan" }

    /// „VERW Verwaltung“
    public var label: String { areaName.isEmpty ? areaCode : "\(areaCode) \(areaName)" }
    /// „ganztags“, „08:00 bis 12:00“, „ab 08:00“
    public var timeText: String {
        switch (startTime.map { String($0.prefix(5)) }, endTime.map { String($0.prefix(5)) }) {
        case let (start?, end?): "\(start) bis \(end)"
        case let (start?, nil): "ab \(start)"
        default: "ganztags"
        }
    }

    public func contains(_ person: UUID) -> Bool { people.contains { $0.id == person } }
}

/// Personen auf einen internen Bereich planen (`POST /planning/internal`): je Tag ein Eintrag, Personen werden ergänzt.
public struct InternalPlanRequest: Encodable, Equatable, Sendable {
    public let areaId: UUID
    public let userIds: [UUID]
    public let days: [String]
    public let startTime: String?
    public let endTime: String?
    public let notes: String?

    public init(areaId: UUID, userIds: [UUID], days: [String], startTime: String? = nil, endTime: String? = nil, notes: String? = nil) {
        self.areaId = areaId
        self.userIds = userIds
        self.days = days
        self.startTime = startTime
        self.endTime = endTime
        self.notes = notes
    }
}

/// Antwort von `POST /planning/internal`.
public struct InternalPlanResult: Decodable, Equatable, Sendable {
    public let items: [InternalSlot]
    public let warnings: [String]

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        items = try c.decodeIfPresent([InternalSlot].self, forKey: .items) ?? []
        warnings = try c.decodeIfPresent([String].self, forKey: .warnings) ?? []
    }

    private enum CodingKeys: String, CodingKey { case items, warnings }
}

/// Speichern eines Eintrags (`PUT /planning/internal/{id}`), z. B. eine Person herausnehmen.
struct InternalSaveRequest: Encodable, Sendable {
    let areaId: UUID
    let day: String
    let startTime: String?
    let endTime: String?
    let userIds: [UUID]
    let notes: String?
}

extension AuthorizedClient {
    /// Aktive interne Bereiche (`GET /planning/areas`), sortiert wie in den Stammdaten.
    public func internalAreas() async throws(APIError) -> [InternalArea] {
        let list: [InternalArea] = try await get("planning/areas")
        return list.filter(\.isActive).sorted { ($0.sortOrder, $0.code) < ($1.sortOrder, $1.code) }
    }

    /// Personen auf einen Bereich planen; nur mit Verbindung.
    public func planInternal(_ request: InternalPlanRequest) async throws(APIError) -> InternalPlanResult {
        try await post("planning/internal", body: request)
    }

    /// Eine Person aus einem Eintrag nehmen; war sie die letzte, wird der Eintrag gelöscht. Nur mit Verbindung.
    public func removeFromInternal(_ slot: InternalSlot, person: UUID) async throws(APIError) {
        let rest = slot.people.map(\.id).filter { $0 != person }
        let path = "planning/internal/\(slot.id.key)"
        if rest.isEmpty {
            let _: NoContent = try await send(APIRequest(method: "DELETE", path: path))
            return
        }
        let body: Data
        do {
            body = try JSONCoding.encoder.encode(InternalSaveRequest(areaId: slot.areaId, day: slot.day, startTime: slot.startTime,
                                                                     endTime: slot.endTime, userIds: rest, notes: slot.notes))
        } catch {
            throw .invalidResponse
        }
        let _: NoContent = try await send(APIRequest(method: "PUT", path: path, body: body, contentType: "application/json"))
    }
}
