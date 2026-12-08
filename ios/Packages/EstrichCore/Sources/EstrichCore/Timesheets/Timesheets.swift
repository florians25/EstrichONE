import Foundation

// Stundenzettel in der App (Modul „Stundenzettel“, Endpunkte `timesheets…`): Typen der API, Eingabe wie in Excel und die
// Rechenregeln der Vorlage für die Sofortanzeige beim Tippen. Gleiche Regeln wie im Web (web/webapp/util/timesheets.ts,
// docs/stundenzettel-rechenregeln.md); maßgeblich bleibt die Berechnung des Servers nach dem Speichern.

/// Ablauf je Mitarbeiter und Monat (Werte wie auf dem Server).
public enum TimesheetStatus: String, Codable, CaseIterable, Sendable {
    case draft, piecework, pieceworkDone, closed

    /// Unbekannte Werte neuerer Server gelten als „In Bearbeitung“ (nichts bricht beim Lesen).
    public init(from decoder: any Decoder) throws {
        let raw = try decoder.singleValueContainer().decode(String.self)
        self = TimesheetStatus(rawValue: raw) ?? .draft
    }

    public var title: String {
        switch self {
        case .draft: "In Bearbeitung"
        case .piecework: "Zur Akkordpflege übergeben"
        case .pieceworkDone: "Akkord gepflegt"
        case .closed: "Abgeschlossen"
        }
    }

    /// SF Symbol zum Status (Liste und Detail einheitlich).
    public var symbol: String {
        switch self {
        case .draft: "pencil.circle"
        case .piecework: "arrow.right.circle"
        case .pieceworkDone: "arrow.uturn.left.circle"
        case .closed: "lock.circle"
        }
    }
}

/// Besondere Art eines Tages (Werte wie auf dem Server).
public enum TimesheetDayKind: String, Codable, CaseIterable, Sendable {
    case none, vacation, sick, sickCertified, holiday, unpaid, badWeather, otherPaid

    public init(from decoder: any Decoder) throws {
        let raw = try decoder.singleValueContainer().decode(String.self)
        self = TimesheetDayKind(rawValue: raw) ?? .none
    }
}

/// Auswahl „Art“ eines Tages wie im Web: der halbe Urlaubstag ist eine eigene Wahl.
public enum TimesheetKindChoice: String, CaseIterable, Identifiable, Sendable {
    case none
    case vacation
    case vacationHalf = "vacation-half"
    case sick, sickCertified, holiday, unpaid, badWeather, otherPaid

    public var id: String { rawValue }

    public init(kind: TimesheetDayKind, fraction: Double) {
        if kind == .vacation, fraction < 1 {
            self = .vacationHalf
        } else {
            self = TimesheetKindChoice(rawValue: kind.rawValue) ?? .none
        }
    }

    /// Anzeige in Tabelle und Auswahl; „keine Art“ ist leer.
    public var title: String {
        switch self {
        case .none: ""
        case .vacation: "Urlaub"
        case .vacationHalf: "Urlaub (halber Tag)"
        case .sick: "Krank"
        case .sickCertified: "Krank mit AU"
        case .holiday: "Feiertag"
        case .unpaid: "Unbezahlt"
        case .badWeather: "Schlechtwetter"
        case .otherPaid: "Bezahlt abwesend"
        }
    }

    /// Titel in Auswahllisten („Keine“ statt leer).
    public var pickerTitle: String { self == .none ? "Keine" : title }

    public var kind: TimesheetDayKind {
        self == .vacationHalf ? .vacation : (TimesheetDayKind(rawValue: rawValue) ?? .none)
    }

    public var fraction: Double { self == .vacationHalf ? 0.5 : 1 }

    public var isSick: Bool { self == .sick || self == .sickCertified }
}

/// Kopfwerte und Lohnarten (leer = berechnen). Die App ändert nur den Akkordsatz und gibt den Rest unverändert zurück.
public struct TimesheetHeader: Codable, Equatable, Sendable {
    public var hourlyRate: Double?
    public var supplement: Double?
    public var pieceRate: Double?
    public var dailyHours: Double?
    public var vacationEntitlement: Double?
    public var vacationCarryOver: Double?
    public var vacationHours: Double?
    public var unpaidDays: Double?
    public var holidayHours: Double?
    public var sickPayHours: Double?
    public var otherPaidHours: Double?
    public var badWeatherHours: Double?
    public var badWeatherFactor: Double?
    public var christmasBonus: Double?
    public var advancePayment: Double?
    public var notes: String?

    public init(hourlyRate: Double? = nil, supplement: Double? = nil, pieceRate: Double? = nil, dailyHours: Double? = nil,
                vacationEntitlement: Double? = nil, vacationCarryOver: Double? = nil, vacationHours: Double? = nil, unpaidDays: Double? = nil,
                holidayHours: Double? = nil, sickPayHours: Double? = nil, otherPaidHours: Double? = nil, badWeatherHours: Double? = nil,
                badWeatherFactor: Double? = nil, christmasBonus: Double? = nil, advancePayment: Double? = nil, notes: String? = nil) {
        self.hourlyRate = hourlyRate
        self.supplement = supplement
        self.pieceRate = pieceRate
        self.dailyHours = dailyHours
        self.vacationEntitlement = vacationEntitlement
        self.vacationCarryOver = vacationCarryOver
        self.vacationHours = vacationHours
        self.unpaidDays = unpaidDays
        self.holidayHours = holidayHours
        self.sickPayHours = sickPayHours
        self.otherPaidHours = otherPaidHours
        self.badWeatherHours = badWeatherHours
        self.badWeatherFactor = badWeatherFactor
        self.christmasBonus = christmasBonus
        self.advancePayment = advancePayment
        self.notes = notes
    }
}

/// Ein Tag, wie ihn der Server liefert (mit Rechenergebnis).
public struct TimesheetDay: Codable, Equatable, Sendable {
    public let date: String
    public let weekday: String
    public let weekend: Bool
    public let holidayName: String?
    public let start: String?
    public let end: String?
    public let breakMinutes: Int?
    public let kind: TimesheetDayKind
    public let kindFraction: Double
    public let pieceAmount: Double?
    public let workers: Int?
    public let area: Double?
    public let bauakteId: UUID?
    public let site: String?
    public let away: Bool
    public let note: String?
    public let minutes: Int
    public let pieceSuggestion: Double?
    public let absenceHint: String?
    /// Tagesart aus „Urlaub und Abwesenheit“ übernommen; ältere Server liefern den Wert nicht.
    public let fromAbsence: Bool?

    public init(date: String, weekday: String, weekend: Bool = false, holidayName: String? = nil, start: String? = nil, end: String? = nil,
                breakMinutes: Int? = nil, kind: TimesheetDayKind = .none, kindFraction: Double = 1, pieceAmount: Double? = nil, workers: Int? = nil,
                area: Double? = nil, bauakteId: UUID? = nil, site: String? = nil, away: Bool = false, note: String? = nil, minutes: Int = 0,
                pieceSuggestion: Double? = nil, absenceHint: String? = nil, fromAbsence: Bool? = nil) {
        self.date = date
        self.weekday = weekday
        self.weekend = weekend
        self.holidayName = holidayName
        self.start = start
        self.end = end
        self.breakMinutes = breakMinutes
        self.kind = kind
        self.kindFraction = kindFraction
        self.pieceAmount = pieceAmount
        self.workers = workers
        self.area = area
        self.bauakteId = bauakteId
        self.site = site
        self.away = away
        self.note = note
        self.minutes = minutes
        self.pieceSuggestion = pieceSuggestion
        self.absenceHint = absenceHint
        self.fromAbsence = fromAbsence
    }
}

/// Summen der Tage, wie sie der Server berechnet.
public struct TimesheetServerTotals: Codable, Equatable, Sendable {
    public let minutes: Int
    public let hours: Double
    public let wage: Double
    public let total: Double
    public let piece: Double
    public let area: Double
    public let awayDays: Int

    public init(minutes: Int = 0, hours: Double = 0, wage: Double = 0, total: Double = 0, piece: Double = 0, area: Double = 0, awayDays: Int = 0) {
        self.minutes = minutes
        self.hours = hours
        self.wage = wage
        self.total = total
        self.piece = piece
        self.area = area
        self.awayDays = awayDays
    }
}

/// Was der angemeldete Benutzer mit dem Stundenzettel tun darf (Rechte und Status, vom Server).
public struct TimesheetAbilities: Codable, Equatable, Sendable {
    public let editAll: Bool
    public let editPiecework: Bool
    public let handOver: Bool
    public let `return`: Bool
    public let recall: Bool
    public let close: Bool
    public let reopen: Bool
    public let export: Bool

    public init(editAll: Bool = false, editPiecework: Bool = false, handOver: Bool = false, return: Bool = false, recall: Bool = false,
                close: Bool = false, reopen: Bool = false, export: Bool = false) {
        self.editAll = editAll
        self.editPiecework = editPiecework
        self.handOver = handOver
        self.return = `return`
        self.recall = recall
        self.close = close
        self.reopen = reopen
        self.export = export
    }

    public static let none = TimesheetAbilities()
}

/// Verlaufseintrag (Übergaben, Rückgaben, Abschluss).
public struct TimesheetEvent: Codable, Equatable, Sendable {
    public let at: String
    public let userName: String
    public let text: String
    public let comment: String?

    public init(at: String, userName: String, text: String, comment: String? = nil) {
        self.at = at
        self.userName = userName
        self.text = text
        self.comment = comment
    }
}

/// Stundenzettel (`GET timesheets/{id}`), nur die Teile, die die App braucht.
public struct Timesheet: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let employeeId: UUID
    public let employeeName: String
    public let personnelNumber: String?
    public let year: Int
    public let month: Int
    public let monthTitle: String
    public let status: TimesheetStatus
    public let statusText: String
    public let hourlyRateEffective: Double
    public let supplementEffective: Double
    public let rateSource: String
    public let header: TimesheetHeader
    public let days: [TimesheetDay]
    public let totals: TimesheetServerTotals
    public let pieceworkUserName: String?
    public let history: [TimesheetEvent]?
    public let can: TimesheetAbilities
    public let version: Int64

    public init(id: UUID, employeeId: UUID, employeeName: String, personnelNumber: String? = nil, year: Int, month: Int, monthTitle: String,
                status: TimesheetStatus, statusText: String, hourlyRateEffective: Double = 0, supplementEffective: Double = 0, rateSource: String = "",
                header: TimesheetHeader = TimesheetHeader(), days: [TimesheetDay], totals: TimesheetServerTotals = TimesheetServerTotals(),
                pieceworkUserName: String? = nil, history: [TimesheetEvent]? = nil, can: TimesheetAbilities, version: Int64 = 1) {
        self.id = id
        self.employeeId = employeeId
        self.employeeName = employeeName
        self.personnelNumber = personnelNumber
        self.year = year
        self.month = month
        self.monthTitle = monthTitle
        self.status = status
        self.statusText = statusText
        self.hourlyRateEffective = hourlyRateEffective
        self.supplementEffective = supplementEffective
        self.rateSource = rateSource
        self.header = header
        self.days = days
        self.totals = totals
        self.pieceworkUserName = pieceworkUserName
        self.history = history
        self.can = can
        self.version = version
    }

    /// Akkordsatz für den Vorschlag (Kopfwert).
    public var pieceRate: Double? { header.pieceRate }
}

/// Zeile der Monatsübersicht (`GET timesheets?year=&month=`): ein Mitarbeiter, mit oder ohne Stundenzettel.
public struct TimesheetListItem: Codable, Equatable, Identifiable, Sendable {
    public let employeeId: UUID
    public let employeeName: String
    public let personnelNumber: String?
    public let timesheetId: UUID?
    public let status: TimesheetStatus?
    public let statusText: String
    public let hours: Double
    public let piece: Double
    public let pieceworkUserName: String?

    public var id: UUID { employeeId }

    public init(employeeId: UUID, employeeName: String, personnelNumber: String? = nil, timesheetId: UUID?, status: TimesheetStatus?,
                statusText: String, hours: Double = 0, piece: Double = 0, pieceworkUserName: String? = nil) {
        self.employeeId = employeeId
        self.employeeName = employeeName
        self.personnelNumber = personnelNumber
        self.timesheetId = timesheetId
        self.status = status
        self.statusText = statusText
        self.hours = hours
        self.piece = piece
        self.pieceworkUserName = pieceworkUserName
    }
}

/// Person mit dem Recht „Akkord pflegen“ (Auswahl bei der Übergabe).
public struct TimesheetPieceworkUser: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let name: String

    public init(id: UUID, name: String) {
        self.id = id
        self.name = name
    }
}

// MARK: - Monat

/// Monat der Übersicht mit deutschem Titel („November 2026“).
public struct TimesheetMonth: Equatable, Hashable, Sendable {
    public let year: Int
    public let month: Int

    public init(year: Int, month: Int) {
        self.year = year
        self.month = month
    }

    static let names = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"]

    public var title: String { "\(Self.names[max(0, min(11, month - 1))]) \(year)" }

    public var next: TimesheetMonth { month == 12 ? TimesheetMonth(year: year + 1, month: 1) : TimesheetMonth(year: year, month: month + 1) }

    public var previous: TimesheetMonth { month == 1 ? TimesheetMonth(year: year - 1, month: 12) : TimesheetMonth(year: year, month: month - 1) }

    /// Vormonat: Stundenzettel entstehen meist zu Beginn des Folgemonats (wie im Web).
    public static func standard(today: Date, calendar: Calendar = .current) -> TimesheetMonth {
        let parts = calendar.dateComponents([.year, .month], from: today)
        return TimesheetMonth(year: parts.year ?? 2026, month: parts.month ?? 1).previous
    }

    /// Die letzten zwölf Monate bis einschließlich des aktuellen (Auswahl), neueste zuerst.
    public static func recent(today: Date, count: Int = 13, calendar: Calendar = .current) -> [TimesheetMonth] {
        var month = standard(today: today, calendar: calendar).next
        var result: [TimesheetMonth] = []
        for _ in 0..<count {
            result.append(month)
            month = month.previous
        }
        return result
    }
}

// MARK: - Rechte

/// Ob die Stundenzettel in der App erscheinen: Modul „Stundenzettel“ eingeschaltet und ein Recht für die Monatsübersicht
/// (Bearbeiten, Freigeben oder Akkord pflegen).
public struct TimesheetAccess: Equatable, Sendable {
    public static let module = "timesheets"
    public static let listPermissions: Set<String> = ["timesheets.edit", "timesheets.release", "timesheets.piecework"]

    public let modules: AppModules
    public let permissions: Set<String>

    public init(modules: AppModules, permissions: Set<String>) {
        self.modules = modules
        self.permissions = permissions
    }

    public var isVisible: Bool { modules.isOn(Self.module) && !permissions.isDisjoint(with: Self.listPermissions) }

    /// Akkordpflege ohne Büro-Recht: die Übersicht zeigt zuerst, was in der Akkordpflege liegt.
    public var isPieceworkOnly: Bool {
        permissions.contains("timesheets.piecework") && !permissions.contains("timesheets.edit") && !permissions.contains("timesheets.release")
    }
}

/// Spalten bzw. Felder eines Tages.
public enum TimesheetField: String, CaseIterable, Hashable, Sendable {
    case start, end, pause, kind, piece, workers, area, site, away, note

    /// Name in Meldungen (wie im Web).
    public var title: String {
        switch self {
        case .start: "Anfang"
        case .end: "Ende"
        case .pause: "Pause"
        case .kind: "Art"
        case .piece: "Akkord"
        case .workers: "Anzahl Arbeiter"
        case .area: "m²"
        case .site: "Baustelle"
        case .away: "Ausw."
        case .note: "Notiz"
        }
    }

    /// Akkordspalten: diese darf die Akkordpflege ändern.
    public var isPiecework: Bool { self == .piece || self == .workers || self == .area }
}

/// Was bearbeitet werden darf (nach den Rechten des Servers): alles (Büro), nur Akkord (Akkordpflege) oder nichts.
public enum TimesheetEditMode: Equatable, Sendable {
    case readOnly, all, piecework

    public init(_ can: TimesheetAbilities) {
        self = can.editAll ? .all : (can.editPiecework ? .piecework : .readOnly)
    }

    public func allows(_ field: TimesheetField) -> Bool {
        switch self {
        case .all: true
        case .piecework: field.isPiecework
        case .readOnly: false
        }
    }

    /// Akkordsatz je m² (Kopfwert): Büro und Akkordpflege.
    public var allowsPieceRate: Bool { self != .readOnly }

    public var isEditable: Bool { self != .readOnly }
}

/// Ablaufschritte (`POST timesheets/{id}/workflow`, Texte wie im Web).
public enum TimesheetAction: String, CaseIterable, Identifiable, Sendable {
    case handOver, `return`, recall, close, reopen

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .handOver: "Zur Akkordpflege übergeben"
        case .return: "Akkord gepflegt, zurück an das Büro"
        case .recall: "Zurückholen"
        case .close: "Abschließen"
        case .reopen: "Wieder öffnen"
        }
    }

    public var symbol: String {
        switch self {
        case .handOver: "arrow.right.circle"
        case .return: "arrow.uturn.left.circle"
        case .recall: "arrow.uturn.backward"
        case .close: "lock"
        case .reopen: "lock.open"
        }
    }

    /// Rückmeldung nach dem Schritt.
    public var doneText: String {
        switch self {
        case .handOver: "Zur Akkordpflege übergeben"
        case .return: "Zurück an das Büro gegeben"
        case .recall: "Aus der Akkordpflege zurückgeholt"
        case .close: "Stundenzettel abgeschlossen"
        case .reopen: "Stundenzettel wieder geöffnet"
        }
    }

    /// Schritte, die der Server gerade erlaubt (Reihenfolge wie im Web).
    public static func available(_ can: TimesheetAbilities) -> [TimesheetAction] {
        var result: [TimesheetAction] = []
        if can.handOver { result.append(.handOver) }
        if can.return { result.append(.return) }
        if can.recall { result.append(.recall) }
        if can.close { result.append(.close) }
        if can.reopen { result.append(.reopen) }
        return result
    }
}

// MARK: - Eingabe und Rechenregeln

/// Eingabe wie in Excel und die Rechenregeln der Vorlage (identisch zu web/webapp/util/timesheets.ts).
public enum TimesheetMath {
    /// Uhrzeit tippen: „7“ → 07:00, „730“ bzw. „0730“ → 07:30, „7:30“, „7.30“, „7,30“ → 07:30. Ergebnis „HH:mm:00“.
    /// Leer → `.empty`, ungültig → `.invalid`.
    public static func parseTime(_ text: String) -> Parsed<String> {
        let value = text.trimmingCharacters(in: .whitespaces)
        if value.isEmpty { return .empty }
        var hours: Int
        var minutes: Int
        let parts = value.split(separator: ":", omittingEmptySubsequences: false).flatMap { $0.split(separator: ".", omittingEmptySubsequences: false) }
            .flatMap { $0.split(separator: ",", omittingEmptySubsequences: false) }
        if parts.count == 2 {
            guard isDigits(parts[0], max: 2), isDigits(parts[1], max: 2), let h = Int(parts[0]), let m = Int(parts[1].count == 1 ? "\(parts[1])0" : parts[1])
            else { return .invalid }
            hours = h
            minutes = m
        } else if parts.count == 1, isDigits(Substring(value), max: 4) {
            if value.count <= 2 {
                hours = Int(value) ?? 0
                minutes = 0
            } else {
                hours = Int(value.dropLast(2)) ?? 0
                minutes = Int(value.suffix(2)) ?? 0
            }
        } else {
            return .invalid
        }
        if hours == 24, minutes == 0 { hours = 0 }
        if hours > 23 || minutes > 59 { return .invalid }
        return .value(String(format: "%02d:%02d:00", hours, minutes))
    }

    /// Pause tippen: „0:30“ bzw. „1:15“ (Stunden:Minuten), „0,5“ (Stunden), ganze Zahlen bis 9 als Stunden, darüber als Minuten.
    public static func parsePause(_ text: String) -> Parsed<Int> {
        let value = text.trimmingCharacters(in: .whitespaces)
        if value.isEmpty { return .empty }
        var result: Int
        let colon = value.split(separator: ":", omittingEmptySubsequences: false)
        if colon.count == 2 {
            guard isDigits(colon[0], max: 2), colon[0].count >= 1, colon[1].count == 2, isDigits(colon[1], max: 2),
                  let h = Int(colon[0]), let m = Int(colon[1]) else { return .invalid }
            if m > 59 { return .invalid }
            result = h * 60 + m
        } else if isDecimal(value) {
            let hasSeparator = value.contains(".") || value.contains(",")
            guard let number = Double(value.replacingOccurrences(of: ",", with: ".")) else { return .invalid }
            result = hasSeparator || number <= 9 ? Int((number * 60).rounded()) : Int(number)
        } else {
            return .invalid
        }
        return result >= 0 && result <= 1440 ? .value(result) : .invalid
    }

    /// Zahl wie in Excel tippen: „1.234,5“, „1234,50“, „12.5“; „€“ und „m²“ werden ignoriert.
    public static func parseAmount(_ text: String) -> Parsed<Double> {
        var value = text.replacingOccurrences(of: "€", with: "").replacingOccurrences(of: "m²", with: "")
        value.removeAll { $0.isWhitespace }
        if value.isEmpty { return .empty }
        let normalized = value.contains(",") ? value.replacingOccurrences(of: ".", with: "").replacingOccurrences(of: ",", with: ".") : value
        var digits = Substring(normalized)
        if digits.hasPrefix("-") { digits = digits.dropFirst() }
        let pieces = digits.split(separator: ".", omittingEmptySubsequences: false)
        guard (pieces.count == 1 || pieces.count == 2), pieces.allSatisfy({ !$0.isEmpty && $0.allSatisfy(\.isASCIIDigit) }),
              let number = Double(normalized) else { return .invalid }
        return .value(number)
    }

    /// Anzahl Arbeiter: ganze Zahl von 1 bis 99.
    public static func parseWorkers(_ text: String) -> Parsed<Int> {
        let value = text.trimmingCharacters(in: .whitespaces)
        if value.isEmpty { return .empty }
        guard let number = Double(value), number.rounded() == number, number >= 1, number <= 99 else { return .invalid }
        return .value(Int(number))
    }

    /// „07:00:00“ → „07:00“.
    public static func shortTime(_ value: String?) -> String {
        guard let value else { return "" }
        return String(value.prefix(5))
    }

    /// Dauer wie das Excel-Format [h]:mm.
    public static func duration(_ minutes: Int) -> String {
        "\(minutes / 60):\(String(format: "%02d", minutes % 60))"
    }

    /// Arbeitsdauer wie in der Vorlage: =REST(Ende-Anfang-Pause;1), ohne Anfang oder Ende 0.
    public static func workMinutes(start: String?, end: String?, pause: Int?) -> Int {
        guard let start, let end, let from = minutesOfDay(start), let to = minutesOfDay(end) else { return 0 }
        let raw = to - from - (pause ?? 0)
        return ((raw % 1440) + 1440) % 1440
    }

    /// Tageszeile: Lohn = Dauer × Stundenlohn, Zuschlag = Dauer × Zuschlag, Lohn gesamt = beides.
    public static func amounts(minutes: Int, rate: Double, supplement: Double) -> (wage: Double, supplement: Double, total: Double) {
        let wage = Double(minutes) * rate / 60
        let extra = Double(minutes) * supplement / 60
        return (wage, extra, wage + extra)
    }

    /// Akkordvorschlag: m² × Akkordsatz ÷ Anzahl Arbeiter (auf Cent).
    public static func pieceSuggestion(area: Double?, workers: Int?, rate: Double?) -> Double? {
        guard let area, area > 0, let rate, rate > 0 else { return nil }
        return (area * rate * 100 / Double(max(workers ?? 1, 1))).rounded() / 100
    }

    /// Deutsche Schreibweise mit festen Nachkommastellen und Tausenderpunkten („1.234,50“).
    public static func number(_ value: Double, digits: Int = 2) -> String {
        let factor = pow(10, Double(digits))
        let rounded = (abs(value) * factor).rounded() / factor
        let whole = Int(rounded)
        var text = String(whole)
        var grouped = ""
        for (index, character) in text.reversed().enumerated() {
            if index > 0, index % 3 == 0 { grouped.append(".") }
            grouped.append(character)
        }
        text = String(grouped.reversed())
        if digits > 0 {
            let fraction = Int(((rounded - Double(whole)) * factor).rounded())
            text += "," + String(format: "%0\(digits)d", fraction)
        }
        return (value < 0 && rounded > 0 ? "-" : "") + text
    }

    /// Betrag mit Euro („1.234,50 €“).
    public static func money(_ value: Double) -> String { "\(number(value)) €" }

    /// Stunden („168,50 Std.“).
    public static func hours(_ value: Double) -> String { "\(number(value)) Std." }

    public enum Parsed<Value: Equatable & Sendable>: Equatable, Sendable {
        case empty
        case value(Value)
        case invalid

        public var value: Value? {
            if case let .value(value) = self { value } else { nil }
        }

        public var isInvalid: Bool { self == .invalid }
    }

    static func minutesOfDay(_ time: String) -> Int? {
        let parts = time.split(separator: ":")
        guard parts.count >= 2, let hours = Int(parts[0]), let minutes = Int(parts[1]) else { return nil }
        return hours * 60 + minutes
    }

    private static func isDigits(_ text: Substring, max: Int) -> Bool {
        !text.isEmpty && text.count <= max && text.allSatisfy(\.isASCIIDigit)
    }

    private static func isDecimal(_ text: String) -> Bool {
        let pieces = text.split(separator: ",", omittingEmptySubsequences: false).flatMap { $0.split(separator: ".", omittingEmptySubsequences: false) }
        let separators = text.filter { $0 == "," || $0 == "." }.count
        return separators <= 1 && (pieces.count == 1 || pieces.count == 2) && pieces.allSatisfy { !$0.isEmpty && $0.allSatisfy(\.isASCIIDigit) }
    }
}

extension Character {
    var isASCIIDigit: Bool { ("0"..."9").contains(self) }
}

// MARK: - Bearbeitbare Zeile

/// Markierung eines Tages: Feiertag rot, Krank orange, Wochenende grau (wie im Web).
public enum TimesheetDayTone: Equatable, Sendable {
    case normal, weekend, holiday, sick
}

/// Lage eines Tages im Stundenzettel zum Blättern im Tagesblatt (wie in Mail und Kalender): vorheriger und nächster Tag,
/// am Monatsanfang bzw. -ende keiner, dazu „Tag 8 von 31“.
public struct TimesheetDayPosition: Equatable, Sendable {
    /// Laufende Nummer ab 1.
    public let number: Int
    public let count: Int
    public let previous: String?
    public let next: String?

    public init?(dates: [String], date: String) {
        guard let index = dates.firstIndex(of: date) else { return nil }
        number = index + 1
        count = dates.count
        previous = index > 0 ? dates[index - 1] : nil
        next = index + 1 < dates.count ? dates[index + 1] : nil
    }

    public init?(rows: [TimesheetRow], date: String) {
        self.init(dates: rows.map(\.date), date: date)
    }

    /// „Tag 8 von 31“
    public var text: String { "Tag \(number) von \(count)" }

    /// Nachbartag in Richtung `step` (−1 vorheriger, +1 nächster).
    public func neighbor(_ step: Int) -> String? { step < 0 ? previous : next }
}

/// Bearbeitbare Zeile der Tagestabelle (Texte wie getippt, Rechenwerte sofort).
public struct TimesheetRow: Identifiable, Equatable, Sendable {
    public enum DayType: Equatable, Sendable { case workday, weekend, holiday }

    public static let fromAbsenceHint = "Aus Abwesenheiten"

    public var id: String { date }
    public let date: String
    public let weekday: String
    public let dayType: DayType
    public let holidayName: String?
    public var startText: String
    public var endText: String
    public var pauseText: String
    public var kind: TimesheetKindChoice
    public var pieceText: String
    public var workersText: String
    public var areaText: String
    public var bauakteId: UUID?
    public var site: String
    public var away: Bool
    public var note: String
    public let absenceHint: String?
    public let fromAbsenceKind: TimesheetKindChoice?

    public init(_ day: TimesheetDay) {
        date = day.date
        weekday = day.weekday
        dayType = day.holidayName != nil ? .holiday : (day.weekend ? .weekend : .workday)
        holidayName = day.holidayName
        startText = TimesheetMath.shortTime(day.start)
        endText = TimesheetMath.shortTime(day.end)
        pauseText = (day.breakMinutes ?? 0) > 0 ? TimesheetMath.duration(day.breakMinutes ?? 0) : ""
        kind = TimesheetKindChoice(kind: day.kind, fraction: day.kindFraction)
        pieceText = day.pieceAmount.map { TimesheetMath.number($0) } ?? ""
        workersText = (day.workers ?? 0) > 0 ? String(day.workers ?? 0) : ""
        areaText = day.area.map { TimesheetMath.number($0) } ?? ""
        bauakteId = day.bauakteId
        site = day.site ?? ""
        away = day.away
        note = day.note ?? ""
        absenceHint = day.absenceHint
        fromAbsenceKind = day.fromAbsence == true ? TimesheetKindChoice(kind: day.kind, fraction: day.kindFraction) : nil
    }

    /// „Mo 03.11.“
    public var dayText: String {
        let parts = date.split(separator: "-")
        guard parts.count == 3 else { return weekday }
        return "\(weekday) \(parts[2]).\(parts[1])."
    }

    /// Hinweis unter der Art: Abweichung zu „Urlaub und Abwesenheit“ bzw. „Aus Abwesenheiten“, solange unverändert.
    public var kindHint: String? {
        if let absenceHint, !absenceHint.isEmpty { return absenceHint }
        return fromAbsenceKind != nil && fromAbsenceKind == kind ? Self.fromAbsenceHint : nil
    }

    public var tone: TimesheetDayTone {
        if dayType == .holiday || kind == .holiday { return .holiday }
        if kind.isSick { return .sick }
        return dayType == .weekend ? .weekend : .normal
    }

    /// Ungültige Eingaben (rot markiert, Speichern nennt den Tag).
    public var invalid: [TimesheetField] {
        var result: [TimesheetField] = []
        if TimesheetMath.parseTime(startText).isInvalid { result.append(.start) }
        if TimesheetMath.parseTime(endText).isInvalid { result.append(.end) }
        if TimesheetMath.parsePause(pauseText).isInvalid { result.append(.pause) }
        if TimesheetMath.parseAmount(pieceText).isInvalid { result.append(.piece) }
        if TimesheetMath.parseWorkers(workersText).isInvalid { result.append(.workers) }
        if TimesheetMath.parseAmount(areaText).isInvalid { result.append(.area) }
        return result
    }

    /// Arbeitsdauer in Minuten aus den getippten Zeiten (ungültige Eingaben zählen als leer).
    public var minutes: Int {
        TimesheetMath.workMinutes(start: TimesheetMath.parseTime(startText).value, end: TimesheetMath.parseTime(endText).value,
                                  pause: TimesheetMath.parsePause(pauseText).value)
    }

    /// „8:30“ bzw. leer.
    public var durationText: String { minutes > 0 ? TimesheetMath.duration(minutes) : "" }

    /// Akkordvorschlag aus m², Arbeitern und Akkordsatz.
    public func suggestion(pieceRate: Double?) -> Double? {
        TimesheetMath.pieceSuggestion(area: TimesheetMath.parseAmount(areaText).value, workers: TimesheetMath.parseWorkers(workersText).value,
                                      rate: pieceRate)
    }

    /// Gültige Eingaben einheitlich schreiben (wie Excel nach Enter): „7“ → 07:00, „30“ → 0:30, „120“ → 120,00.
    public mutating func normalize() {
        if case let .value(time) = TimesheetMath.parseTime(startText) { startText = TimesheetMath.shortTime(time) }
        if case let .value(time) = TimesheetMath.parseTime(endText) { endText = TimesheetMath.shortTime(time) }
        switch TimesheetMath.parsePause(pauseText) {
        case let .value(pause): pauseText = pause > 0 ? TimesheetMath.duration(pause) : ""
        default: break
        }
        if case let .value(piece) = TimesheetMath.parseAmount(pieceText) { pieceText = TimesheetMath.number(piece) }
        if case let .value(area) = TimesheetMath.parseAmount(areaText) { areaText = TimesheetMath.number(area) }
        if case let .value(workers) = TimesheetMath.parseWorkers(workersText) { workersText = String(workers) }
    }

    /// Zeiten in einer Zeile („07:00 bis 16:30, Pause 0:30“); ohne Zeiten leer.
    public var timesSummary: String {
        let start = startText.trimmingCharacters(in: .whitespaces)
        let end = endText.trimmingCharacters(in: .whitespaces)
        guard !start.isEmpty || !end.isEmpty else { return "" }
        let range = start.isEmpty ? "bis \(end)" : (end.isEmpty ? "ab \(start)" : "\(start) bis \(end)")
        let pause = pauseText.trimmingCharacters(in: .whitespaces)
        return pause.isEmpty ? range : "\(range), Pause \(pause)"
    }

    /// Akkordangaben in einer Zeile („Akkord 120,00 €, 85,00 m², 2 Arbeiter“); ohne Angaben `nil`.
    public var pieceSummary: String? {
        let parts = [TimesheetMath.parseAmount(pieceText).value.map { "Akkord \(TimesheetMath.money($0))" },
                     TimesheetMath.parseAmount(areaText).value.map { "\(TimesheetMath.number($0)) m²" },
                     TimesheetMath.parseWorkers(workersText).value.map { $0 == 1 ? "1 Arbeiter" : "\($0) Arbeiter" }].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// Tag mit eigenen Einträgen (Zeiten, Baustelle, Akkord, Arbeiter, m² oder Ausw.).
    public var hasEntry: Bool {
        [startText, endText, pauseText, pieceText, workersText, areaText, site].contains { !$0.trimmingCharacters(in: .whitespaces).isEmpty } || away
    }

    /// Arbeitstag zum Übernehmen: kein Wochenende, kein Feiertag und keine Tagesart.
    public var isCopyWorkday: Bool { dayType == .workday && kind == .none }

    /// Eingaben des Tages für `PUT timesheets/{id}`.
    public func input() throws(TimesheetInputError) -> TimesheetDayInput {
        let bad = invalid
        if !bad.isEmpty { throw TimesheetInputError(dayText: dayText, fields: bad) }
        let trimmedSite = site.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedNote = note.trimmingCharacters(in: .whitespacesAndNewlines)
        return TimesheetDayInput(date: date, start: TimesheetMath.parseTime(startText).value, end: TimesheetMath.parseTime(endText).value,
                                 breakMinutes: TimesheetMath.parsePause(pauseText).value, kind: kind.kind, kindFraction: kind.fraction,
                                 pieceAmount: TimesheetMath.parseAmount(pieceText).value, workers: TimesheetMath.parseWorkers(workersText).value,
                                 area: TimesheetMath.parseAmount(areaText).value, bauakteId: bauakteId,
                                 site: bauakteId != nil || trimmedSite.isEmpty ? nil : trimmedSite, away: away,
                                 note: trimmedNote.isEmpty ? nil : trimmedNote)
    }
}

/// Ungültige Eingabe an einem Tag.
public struct TimesheetInputError: Error, Equatable, Sendable {
    public let dayText: String
    public let fields: [TimesheetField]

    public var message: String {
        dayText.isEmpty ? "Bitte prüfen Sie den Akkordsatz je m²."
            : "Bitte prüfen Sie die Eingaben am \(dayText) (\(fields.map(\.title).joined(separator: ", ")))."
    }
}

/// Ein Tag zum Speichern (`TimesheetDayInputDto` des Servers).
public struct TimesheetDayInput: Codable, Equatable, Sendable {
    public let date: String
    public let start: String?
    public let end: String?
    public let breakMinutes: Int?
    public let kind: TimesheetDayKind
    public let kindFraction: Double
    public let pieceAmount: Double?
    public let workers: Int?
    public let area: Double?
    public let bauakteId: UUID?
    public let site: String?
    public let away: Bool
    public let note: String?
}

/// `PUT timesheets/{id}`: Kopfwerte, alle Tage und der bekannte Stand (Versionsprüfung).
public struct TimesheetSaveRequest: Codable, Equatable, Sendable {
    public let header: TimesheetHeader
    public let days: [TimesheetDayInput]
    public let version: Int64?

    public init(header: TimesheetHeader, days: [TimesheetDayInput], version: Int64?) {
        self.header = header
        self.days = days
        self.version = version
    }
}

/// Summen der Zeilen (Summenzeile unter der Tabelle).
public struct TimesheetRowTotals: Equatable, Sendable {
    public let minutes: Int
    public let piece: Double
    public let area: Double
    public let wage: Double
    public let total: Double
    public let away: Int

    public var durationText: String { TimesheetMath.duration(minutes) }
}

/// Zeiten auf folgende Tage übernehmen: welche Felder und ob vorhandene Einträge überschrieben werden.
public struct TimesheetCopyOptions: Equatable, Sendable {
    public var times: Bool
    public var site: Bool
    public var piece: Bool
    public var away: Bool
    public var overwrite: Bool

    public init(times: Bool = true, site: Bool = true, piece: Bool = false, away: Bool = true, overwrite: Bool = false) {
        self.times = times
        self.site = site
        self.piece = piece
        self.away = away
        self.overwrite = overwrite
    }

    public static let standard = TimesheetCopyOptions()

    public var copiesAnything: Bool { times || site || piece || away }
}

/// Bearbeitung eines Stundenzettels in der App: Zeilen, Summen, Kopieren, Speichern.
public enum TimesheetEditing {
    public static func rows(_ sheet: Timesheet) -> [TimesheetRow] { sheet.days.map(TimesheetRow.init) }

    public static func totals(_ rows: [TimesheetRow], rate: Double, supplement: Double) -> TimesheetRowTotals {
        var minutes = 0
        var piece = 0.0
        var area = 0.0
        var away = 0
        for row in rows {
            minutes += row.minutes
            piece += TimesheetMath.parseAmount(row.pieceText).value ?? 0
            area += TimesheetMath.parseAmount(row.areaText).value ?? 0
            away += row.away ? 1 : 0
        }
        let amounts = TimesheetMath.amounts(minutes: minutes, rate: rate, supplement: supplement)
        return TimesheetRowTotals(minutes: minutes, piece: piece, area: area, wage: amounts.wage, total: amounts.total, away: away)
    }

    /// Anfrage zum Speichern; wirft bei ungültigen Eingaben (mit Tag und Feldern).
    public static func saveRequest(_ sheet: Timesheet, rows: [TimesheetRow], pieceRateText: String?) throws(TimesheetInputError) -> TimesheetSaveRequest {
        var header = sheet.header
        if let pieceRateText {
            switch TimesheetMath.parseAmount(pieceRateText) {
            case .empty: header.pieceRate = nil
            case let .value(rate): header.pieceRate = rate
            case .invalid: throw TimesheetInputError(dayText: "", fields: [.piece])
            }
        }
        var days: [TimesheetDayInput] = []
        for row in rows { days.append(try row.input()) }
        return TimesheetSaveRequest(header: header, days: days, version: sheet.version)
    }

    /// Geänderte Zeilen gegenüber dem Stand des Servers (nach dem Vereinheitlichen der Texte).
    public static func hasChanges(_ sheet: Timesheet, rows: [TimesheetRow], pieceRateText: String?) -> Bool {
        let original = Self.rows(sheet)
        let normalized = rows.map { row -> TimesheetRow in
            var copy = row
            copy.normalize()
            return copy
        }
        if normalized != original { return true }
        guard let pieceRateText else { return false }
        return TimesheetMath.parseAmount(pieceRateText).value != sheet.header.pieceRate
    }

    /// „06.11.“ aus „2026-11-06“.
    public static func shortDate(_ date: String) -> String {
        let parts = date.split(separator: "-")
        return parts.count == 3 ? "\(parts[2]).\(parts[1])." : date
    }

    /// „Dienstag, 8. Dezember“ aus „2026-12-08“ (Titel des Tagesblatts, unabhängig von der Spracheinstellung des Geräts).
    public static func longDayTitle(_ date: String) -> String {
        guard let day = CalendarDay.date(date, calendar: utc) else { return date }
        let weekdays = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"]
        let months = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"]
        let parts = utc.dateComponents([.weekday, .day, .month], from: day)
        guard let weekday = parts.weekday, let number = parts.day, let month = parts.month else { return date }
        return "\(weekdays[weekday - 1]), \(number). \(months[month - 1])"
    }

    /// Nächster Freitag nach dem Tag (am Freitag und am Wochenende der Freitag der Folgewoche), höchstens bis `last`.
    public static func copyUntilWeek(_ date: String, last: String) -> String {
        guard let day = CalendarDay.date(date, calendar: utc) else { return last }
        let weekday = utc.component(.weekday, from: day) // 1 = Sonntag … 6 = Freitag
        let jsDay = weekday - 1 // wie getUTCDay(): 0 = Sonntag
        let ahead = ((5 - jsDay + 7) % 7) == 0 ? 7 : (5 - jsDay + 7) % 7
        guard let friday = utc.date(byAdding: .day, value: ahead, to: day) else { return last }
        let text = CalendarDay.string(friday, calendar: utc)
        return text > last ? last : text
    }

    /// Zeiten eines Tages auf die folgenden Tage bis einschließlich `until` übernehmen. Übersprungen werden Wochenenden,
    /// Feiertage, Tage mit Tagesart und ohne `overwrite` Tage mit eigenen Einträgen.
    public static func copy(_ rows: [TimesheetRow], from sourceDate: String, until: String,
                            options: TimesheetCopyOptions) -> (rows: [TimesheetRow], dates: [String]) {
        guard let source = rows.first(where: { $0.date == sourceDate }), options.copiesAnything else { return (rows, []) }
        var dates: [String] = []
        let result = rows.map { row -> TimesheetRow in
            if row.date <= sourceDate || row.date > until || !row.isCopyWorkday { return row }
            if !options.overwrite && row.hasEntry { return row }
            var next = row
            if options.times {
                next.startText = source.startText
                next.endText = source.endText
                next.pauseText = source.pauseText
            }
            if options.site {
                next.site = source.site
                next.bauakteId = source.bauakteId
            }
            if options.piece {
                next.pieceText = source.pieceText
                next.workersText = source.workersText
                next.areaText = source.areaText
            }
            if options.away { next.away = source.away }
            dates.append(row.date)
            return next
        }
        return (result, dates)
    }

    /// Letzter Arbeitstag mit Zeiten vor dem Tag (für „Wie Vortag“).
    public static func previousWorkEntry(_ rows: [TimesheetRow], before date: String) -> TimesheetRow? {
        rows.last { $0.date < date && $0.dayType == .workday && (!$0.startText.trimmingCharacters(in: .whitespaces).isEmpty
            || !$0.endText.trimmingCharacters(in: .whitespaces).isEmpty) }
    }

    /// „Wie Vortag“: Zeiten und Baustelle des letzten erfassten Arbeitstags in einen leeren Tag; `nil`, wenn nicht möglich.
    public static func sameAsPrevious(_ rows: [TimesheetRow], date: String) -> TimesheetRow? {
        guard let target = rows.first(where: { $0.date == date }), !target.hasEntry,
              let previous = previousWorkEntry(rows, before: date) else { return nil }
        var next = target
        next.startText = previous.startText
        next.endText = previous.endText
        next.pauseText = previous.pauseText
        next.site = previous.site
        next.bauakteId = previous.bauakteId
        return next
    }

    /// Suche in der Monatsübersicht (Name und Personalnummer, ohne Groß-/Kleinschreibung und Akzente).
    public static func filter(_ items: [TimesheetListItem], search: String) -> [TimesheetListItem] {
        let needle = search.trimmingCharacters(in: .whitespaces).folding(options: [.caseInsensitive, .diacriticInsensitive], locale: nil)
        guard !needle.isEmpty else { return items }
        return items.filter { item in
            [item.employeeName, item.personnelNumber ?? ""].contains {
                $0.folding(options: [.caseInsensitive, .diacriticInsensitive], locale: nil).contains(needle)
            }
        }
    }

    /// Abschnitt der Monatsübersicht: Stundenzettel eines Status bzw. Mitarbeiter ohne Stundenzettel (`status == nil`).
    public struct Section: Equatable, Identifiable, Sendable {
        public let status: TimesheetStatus?
        public let items: [TimesheetListItem]

        public var id: String { status?.rawValue ?? "missing" }

        public var title: String { status?.title ?? "Ohne Stundenzettel" }
    }

    /// Monatsübersicht nach Status: was auf die Person wartet zuerst (Akkordpflege: „Zur Akkordpflege übergeben“; Büro:
    /// „Akkord gepflegt“ und „In Bearbeitung“), Abgeschlossenes und Mitarbeiter ohne Stundenzettel zuletzt.
    public static func sections(_ items: [TimesheetListItem], pieceworkFirst: Bool) -> [Section] {
        let order: [TimesheetStatus?] = pieceworkFirst ? [.piecework, .pieceworkDone, .draft, .closed, nil]
                                                       : [.pieceworkDone, .draft, .piecework, .closed, nil]
        return order.compactMap { status in
            let matching = items.filter { $0.timesheetId == nil ? status == nil : ($0.status ?? .draft) == status }
            return matching.isEmpty ? nil : Section(status: status, items: matching)
        }
    }

    private static let utc: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "UTC") ?? .current
        return calendar
    }()
}

// MARK: - API

extension AuthorizedClient {
    /// Monatsübersicht: alle Mitarbeiter mit oder ohne Stundenzettel.
    public func timesheets(_ month: TimesheetMonth) async throws(APIError) -> [TimesheetListItem] {
        try await get("timesheets", query: [URLQueryItem(name: "year", value: String(month.year)), URLQueryItem(name: "month", value: String(month.month))])
    }

    public func timesheet(_ id: UUID) async throws(APIError) -> Timesheet {
        try await get("timesheets/\(id.uuidString.lowercased())")
    }

    public func saveTimesheet(_ id: UUID, _ request: TimesheetSaveRequest) async throws(APIError) -> Timesheet {
        let body: Data
        do {
            body = try JSONCoding.encoder.encode(request)
        } catch {
            throw .invalidResponse
        }
        return try await send(APIRequest(method: "PUT", path: "timesheets/\(id.uuidString.lowercased())", body: body, contentType: "application/json"))
    }

    /// Ablaufschritt (Übergeben, Zurückgeben, Zurückholen, Abschließen, Wieder öffnen).
    public func timesheetWorkflow(_ id: UUID, action: TimesheetAction, userId: UUID? = nil, comment: String? = nil) async throws(APIError) -> Timesheet {
        try await post("timesheets/\(id.uuidString.lowercased())/workflow", body: TimesheetWorkflowRequest(action: action.rawValue, userId: userId, comment: comment))
    }

    /// Stundenzettel für einen Mitarbeiter und Monat anlegen (vorbelegt mit Feiertagen, Abwesenheiten und Planung).
    public func createTimesheet(employeeId: UUID, month: TimesheetMonth) async throws(APIError) -> Timesheet {
        try await post("timesheets", body: TimesheetCreateRequest(employeeId: employeeId, year: month.year, month: month.month))
    }

    public func timesheetPieceworkUsers() async throws(APIError) -> [TimesheetPieceworkUser] {
        try await get("timesheets/piecework-users")
    }

    /// Stundenzettel als PDF (Aufbau wie die Excel-Vorlage).
    public func timesheetPDF(_ id: UUID) async throws(APIError) -> Data {
        try await get("timesheets/\(id.uuidString.lowercased())/pdf")
    }
}

struct TimesheetCreateRequest: Codable, Sendable {
    let employeeId: UUID
    let year: Int
    let month: Int
}

struct TimesheetWorkflowRequest: Codable, Sendable {
    let action: String
    let userId: UUID?
    let comment: String?
}
