import Foundation

public enum DiaryWeather: String, CaseIterable, Identifiable, Sendable {
    case sunny, cloudy, rain, snow, frost, wind

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .sunny: "Sonnig"
        case .cloudy: "Bewölkt"
        case .rain: "Regen"
        case .snow: "Schnee"
        case .frost: "Frost"
        case .wind: "Wind"
        }
    }

    public var symbol: String {
        switch self {
        case .sunny: "sun.max"
        case .cloudy: "cloud"
        case .rain: "cloud.rain"
        case .snow: "cloud.snow"
        case .frost: "thermometer.snowflake"
        case .wind: "wind"
        }
    }
}

/// Bautagebuch-Eintrag (Server: `DiaryEntryDto`).
public struct DiaryEntry: Identifiable, Equatable, Sendable {
    public let id: UUID
    public let bauakteId: UUID?
    public let authorUserId: UUID?
    /// Kalendertag (`yyyy-MM-dd`).
    public let day: String
    public let text: String
    public let weather: DiaryWeather?
    public let temperatureCelsius: Int?
    public let workersPresent: Int?
    public let createdAt: Date?
    /// Verknüpfte Fotos und Videos der Bauakte (Server: `photoFileIds`, `videoFileIds`).
    public let photoFileIds: [UUID]
    public let videoFileIds: [UUID]
    /// Erweiterte Angaben (Personal, Leistungen, Behinderungen, Baustellenwerte …).
    public let journal: DiaryJournal
    public let hasSignature: Bool
    public let signedByName: String?
    public let syncState: SyncState

    /// Behinderung oder Bedenken vermerkt?
    public var hasHindrance: Bool {
        journal.hindranceNotice || DiaryJournal.clean(journal.hindrances) != nil || DiaryJournal.clean(journal.concerns) != nil
    }

    public init(_ entity: LocalEntity) {
        let data = entity.data
        id = entity.id
        bauakteId = data["bauakteId"]?.string.flatMap(UUID.init(uuidString:))
        authorUserId = data["authorUserId"]?.string.flatMap(UUID.init(uuidString:))
        photoFileIds = (data["photoFileIds"]?.array ?? []).compactMap { $0.string.flatMap(UUID.init(uuidString:)) }
        videoFileIds = (data["videoFileIds"]?.array ?? []).compactMap { $0.string.flatMap(UUID.init(uuidString:)) }
        day = data["day"]?.string ?? ""
        text = data["text"]?.string ?? ""
        weather = data["weather"]?.string.flatMap(DiaryWeather.init(rawValue:))
        temperatureCelsius = data["temperatureCelsius"]?.number.map { Int($0) }
        workersPresent = data["workersPresent"]?.number.map { Int($0) }
        createdAt = data["createdAt"]?.string.flatMap(APIDate.parse)
        journal = DiaryJournal(data)
        hasSignature = data["hasSignature"]?.bool ?? false
        signedByName = data["signedByName"]?.string
        syncState = entity.syncState
    }
}

public struct NewDiaryEntry: Sendable {
    public var day: String
    public var text: String
    public var weather: DiaryWeather?
    public var temperatureCelsius: Int?
    public var workersPresent: Int?
    /// Fotos und Videos des Tages (schon auf dem Gerät gespeicherte Dateien der Bauakte).
    public var photoFileIds: [UUID]
    public var videoFileIds: [UUID]
    /// Erweiterte Angaben des Tages (alle optional).
    public var journal = DiaryJournal()
    /// Unterschrift des Bauleiters (PNG) mit Namen, optional.
    public var signaturePng: Data?
    public var signerName: String?

    /// Höchstzahlen je Eintrag (wie der Server).
    public static let maxPhotos = 50
    public static let maxVideos = 10

    public init(day: String, text: String, weather: DiaryWeather? = nil, temperatureCelsius: Int? = nil, workersPresent: Int? = nil,
                photoFileIds: [UUID] = [], videoFileIds: [UUID] = []) {
        self.day = day
        self.text = text
        self.weather = weather
        self.temperatureCelsius = temperatureCelsius
        self.workersPresent = workersPresent
        self.photoFileIds = photoFileIds
        self.videoFileIds = videoFileIds
    }
}

public enum InspectionKind: String, Sendable {
    case initialInspection
    case cmMeasurement

    public var title: String {
        switch self {
        case .initialInspection: "Erstbegehung"
        case .cmMeasurement: "CM-Messung"
        }
    }
}

public enum ScreedBinderKind: String, CaseIterable, Identifiable, Sendable {
    case cement
    case calciumSulfate

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .cement: "Zementestrich (CT)"
        case .calciumSulfate: "Calciumsulfatestrich (CA)"
        }
    }

    /// Grenzwert der Belegreife in CM-% – derselbe wie auf dem Server (`Inspection.LimitCmPercent`). Der Server
    /// bleibt maßgeblich; die App zeigt den Wert offline schon vor der Übertragung an.
    public func limit(heated: Bool) -> Double {
        switch (self, heated) {
        case (.cement, false): 2.0
        case (.cement, true): 1.8
        case (.calciumSulfate, false): 0.5
        case (.calciumSulfate, true): 0.3
        }
    }
}

public enum CheckResult: String, CaseIterable, Identifiable, Sendable {
    case ok
    case notOk
    case notApplicable

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .ok: "In Ordnung"
        case .notOk: "Mangel"
        case .notApplicable: "Entfällt"
        }
    }
}

/// Feste Punkte der Erstbegehung (wie `Inspection.InitialChecks` auf dem Server).
public enum InitialCheck: String, CaseIterable, Identifiable, Sendable {
    case substrate, edgeInsulation, heatingPressureTest, access, utilities

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .substrate: "Untergrund tragfähig, eben und sauber"
        case .edgeInsulation: "Randdämmstreifen vorhanden"
        case .heatingPressureTest: "Fußbodenheizung abgedrückt (Protokoll)"
        case .access: "Zufahrt und Pumpenstandort möglich"
        case .utilities: "Wasser und Strom vorhanden"
        }
    }
}

/// Prüfung (Server: `InspectionDto`). Nur anlegen; Korrektur = neue Prüfung mit Verweis.
public struct Inspection: Identifiable, Equatable, Sendable {
    public let id: UUID
    public let bauakteId: UUID?
    public let kind: InspectionKind
    public let performedByUserId: UUID?
    public let performedAt: Date?
    public let correctsInspectionId: UUID?
    public let remarks: String?
    /// Freie Notizen, beliebig lang und mehrzeilig (zusätzlich zur kurzen Bemerkung).
    public let notes: String?
    public let notRequired: Bool
    public let checks: [InitialCheck: CheckResult]
    public let photoFileIds: [UUID]
    public let location: String?
    public let binder: ScreedBinderKind?
    public let heated: Bool?
    public let thicknessMm: Int?
    public let measuredCmPercent: Double?
    public let limitCmPercent: Double?
    public let isReadyForCovering: Bool?
    /// Erstbegehung nach Schema: Prüfpunkte mit beliebigen Schlüsseln, Werte, Bemerkungen und Fotos je Punkt.
    public let checkResults: [String: CheckResult]
    public let values: [String: JSONValue]
    public let checkRemarks: [String: String]
    public let checkPhotos: [String: [UUID]]
    public let schemaVersion: Int?
    public let syncState: SyncState

    public init(_ entity: LocalEntity) {
        let data = entity.data
        id = entity.id
        bauakteId = data["bauakteId"]?.string.flatMap(UUID.init(uuidString:))
        kind = data["kind"]?.string.flatMap(InspectionKind.init(rawValue:)) ?? .initialInspection
        performedByUserId = data["performedByUserId"]?.string.flatMap(UUID.init(uuidString:))
        performedAt = data["performedAt"]?.string.flatMap(APIDate.parse)
        correctsInspectionId = data["correctsInspectionId"]?.string.flatMap(UUID.init(uuidString:))
        remarks = data["remarks"]?.string
        notes = data["notes"]?.string
        notRequired = data["notRequired"]?.bool ?? false
        var checks: [InitialCheck: CheckResult] = [:]
        for (key, value) in data["checks"]?.object ?? [:] {
            if let check = InitialCheck(rawValue: key), let result = value.string.flatMap(CheckResult.init(rawValue:)) {
                checks[check] = result
            }
        }
        self.checks = checks
        var results: [String: CheckResult] = [:]
        for (key, value) in data["checks"]?.object ?? [:] {
            if let result = value.string.flatMap(CheckResult.init(rawValue:)) { results[key] = result }
        }
        checkResults = results
        values = data["values"]?.object ?? [:]
        checkRemarks = (data["checkRemarks"]?.object ?? [:]).compactMapValues { $0.string }
        checkPhotos = (data["checkPhotos"]?.object ?? [:]).mapValues { ($0.array ?? []).compactMap { $0.string.flatMap(UUID.init(uuidString:)) } }
        schemaVersion = data["schemaVersion"]?.number.map { Int($0) }
        photoFileIds = (data["photoFileIds"]?.array ?? []).compactMap { $0.string.flatMap(UUID.init(uuidString:)) }
        location = data["location"]?.string
        binder = data["binder"]?.string.flatMap(ScreedBinderKind.init(rawValue:))
        heated = data["heated"]?.bool
        thicknessMm = data["thicknessMm"]?.number.map { Int($0) }
        measuredCmPercent = data["measuredCmPercent"]?.number
        // Vor der Übertragung fehlen die Serverwerte: lokal mit derselben Regel berechnen.
        let isHeated = data["heated"]?.bool ?? false
        let localLimit = data["binder"]?.string.flatMap(ScreedBinderKind.init(rawValue:)).map { $0.limit(heated: isHeated) }
        let limit = data["limitCmPercent"]?.number ?? localLimit
        limitCmPercent = limit
        if let ready = data["isReadyForCovering"]?.bool {
            isReadyForCovering = ready
        } else if let measured = data["measuredCmPercent"]?.number, let limit {
            isReadyForCovering = measured <= limit
        } else {
            isReadyForCovering = nil
        }
        syncState = entity.syncState
    }

    /// Erstbegehung mit mindestens einem Mangel.
    public var hasDefects: Bool { checkResults.values.contains(.notOk) }
}

public enum SiteRecordError: Error, Equatable, Sendable {
    case textRequired
    case locationRequired
    case reasonRequired
    case checksRequired
    case invalidMeasurement
    case fieldRequired(String)
    /// Mehr Fotos oder Videos, als ein Tagebucheintrag fassen kann.
    case tooManyMedia
    case storage
    /// „Nur Ansicht“: Server länger nicht erreichbar, Ändern gesperrt.
    case readOnly
    /// Bauakte nicht zugeteilt: nur ansehen.
    case notAssigned

    static func from(_ error: any Error) -> Self {
        if let error = error as? Self { return error }
        if error is BauakteNotAssignedError { return .notAssigned }
        return error is ReadOnlyModeError ? .readOnly : .storage
    }

    public var message: String {
        switch self {
        case .readOnly: ReadOnlyModeError.message
        case .notAssigned: BauakteNotAssignedError.message
        case .textRequired: "Bitte beschreiben, was heute auf der Baustelle geschah."
        case .locationRequired: "Bitte den Messort (Raum) angeben."
        case .reasonRequired: "Bitte begründen, warum keine Erstbegehung notwendig ist."
        case .checksRequired: "Bitte mindestens einen Prüfpunkt bewerten."
        case .invalidMeasurement: "Der Messwert muss zwischen 0 und 20 CM-% liegen."
        case let .fieldRequired(label): "Bitte noch angeben: \(label)."
        case .tooManyMedia: "Höchstens \(NewDiaryEntry.maxPhotos) Fotos und \(NewDiaryEntry.maxVideos) Videos je Eintrag."
        case .storage: "Die Daten konnten auf diesem Gerät nicht gespeichert werden."
        }
    }
}
