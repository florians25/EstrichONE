import Foundation

// Akkordpflege in der App: Stand je Tag, Vorschläge, Wochen und die Sicht je Baustelle. Gerechnet wird wie im Stundenzettel
// (`TimesheetMath.pieceSuggestion`), gespeichert werden nur die Akkordangaben eines Tages.

/// Stand eines Tages in der Akkordpflege.
public enum PieceworkState: Equatable, Sendable {
    /// Betrag ist eingetragen.
    case done
    /// Betrag ergibt sich aus Fläche, Satz und Arbeitern und wartet auf die Übernahme.
    case suggestion
    /// Baustelle mit Bauakte, aber ohne Fläche.
    case missingArea
    /// Lager, Büro, Urlaub und andere Tage ohne Akkord.
    case none

    public var title: String {
        switch self {
        case .done: "Gepflegt"
        case .suggestion: "Vorschlag"
        case .missingArea: "Ohne Fläche"
        case .none: "Kein Akkord"
        }
    }
}

/// Akkordangaben eines Tages zum Sichern.
public struct PieceworkEntry: Equatable, Sendable {
    public var area: Double?
    public var workers: Int?
    public var amount: Double?

    public init(area: Double?, workers: Int?, amount: Double?) {
        self.area = area
        self.workers = workers
        self.amount = amount
    }
}

/// Summen eines Stundenzettels in der Akkordpflege.
public struct PieceworkSummary: Equatable, Sendable {
    public let done: Double
    public let suggested: Double
    public let area: Double
    public let doneArea: Double
    public let minutes: Int
    /// Tage mit Vorschlag, der noch nicht übernommen ist.
    public let open: Int

    public var total: Double { done + suggested }
    public var hoursText: String { PieceworkCare.hoursText(minutes) }
}

/// Woche der Tagesliste.
public struct PieceworkWeek: Equatable, Identifiable, Sendable {
    public let number: Int
    public let rows: [TimesheetRow]

    public var id: String { rows.first?.date ?? String(number) }
    public var title: String { "Woche \(number)" }

    /// „14. bis 18. Dezember“, bei einem einzelnen Tag „14. Dezember“.
    public var rangeText: String {
        guard let first = rows.first, let last = rows.last else { return "" }
        let end = PieceworkCare.dayAndMonth(last.date)
        guard first.date != last.date else { return end }
        return "\(Int(first.date.suffix(2)) ?? 0). bis \(end)"
    }
}

/// Eine Baustelle an einem Tag mit allen, die dort laut Stundenzettel gearbeitet haben.
public struct PieceworkSiteDay: Equatable, Identifiable, Sendable {
    public struct Member: Equatable, Identifiable, Sendable {
        public let sheetId: UUID
        public let name: String
        public let row: TimesheetRow
        public let pieceRate: Double?

        public var id: UUID { sheetId }
    }

    public let key: String
    public let site: String
    public let date: String
    public let members: [Member]

    public var id: String { "\(key)|\(date)" }

    /// Fläche der Kolonne: Jeder Stundenzettel nennt die ganze Fläche, deshalb zählt die größte Angabe.
    public var area: Double? { members.compactMap { TimesheetMath.parseAmount($0.row.areaText).value }.max() }
    public var pieceRate: Double? { members.compactMap(\.pieceRate).first }
    public var amount: Double { members.reduce(0) { $0 + (TimesheetMath.parseAmount($1.row.pieceText).value ?? 0) } }

    public var state: PieceworkState {
        let states = members.map { PieceworkCare.state($0.row, rate: $0.pieceRate) }
        if states.contains(.suggestion) { return .suggestion }
        if states.contains(.missingArea) { return .missingArea }
        return states.contains(.done) ? .done : .none
    }
}

public enum PieceworkCare {
    // MARK: Tage

    public static func state(_ row: TimesheetRow, rate: Double?) -> PieceworkState {
        if TimesheetMath.parseAmount(row.pieceText).value != nil { return .done }
        if row.suggestion(pieceRate: rate) != nil { return .suggestion }
        let hasArea = TimesheetMath.parseAmount(row.areaText).value.map { $0 > 0 } ?? false
        return row.bauakteId != nil && row.minutes > 0 && !hasArea ? .missingArea : .none
    }

    /// Betrag eines Tages: eingetragen oder vorgeschlagen.
    public static func amount(_ row: TimesheetRow, rate: Double?) -> Double? {
        TimesheetMath.parseAmount(row.pieceText).value ?? row.suggestion(pieceRate: rate)
    }

    public static func summary(_ rows: [TimesheetRow], rate: Double?) -> PieceworkSummary {
        var done = 0.0, suggested = 0.0, area = 0.0, doneArea = 0.0
        var open = 0
        for row in rows {
            let size = TimesheetMath.parseAmount(row.areaText).value ?? 0
            area += size
            switch state(row, rate: rate) {
            case .done:
                done += TimesheetMath.parseAmount(row.pieceText).value ?? 0
                doneArea += size
            case .suggestion:
                suggested += row.suggestion(pieceRate: rate) ?? 0
                open += 1
            case .missingArea, .none:
                break
            }
        }
        return PieceworkSummary(done: done, suggested: suggested, area: area, doneArea: doneArea, minutes: rows.reduce(0) { $0 + $1.minutes }, open: open)
    }

    /// Alle offenen Vorschläge als Einträge je Tag.
    public static func suggestions(_ rows: [TimesheetRow], rate: Double?) -> [String: PieceworkEntry] {
        var result: [String: PieceworkEntry] = [:]
        for row in rows where state(row, rate: rate) == .suggestion {
            result[row.date] = PieceworkEntry(area: TimesheetMath.parseAmount(row.areaText).value,
                                              workers: TimesheetMath.parseWorkers(row.workersText).value ?? 1, amount: row.suggestion(pieceRate: rate))
        }
        return result
    }

    /// Nächster Tag mit offenem Vorschlag, zuerst nach `date`, dann von vorn.
    public static func nextOpen(_ rows: [TimesheetRow], after date: String, rate: Double?) -> String? {
        let open = rows.filter { $0.date != date && state($0, rate: rate) == .suggestion }.map(\.date)
        return open.first { $0 > date } ?? open.first
    }

    /// Eingaben in die Zeilen übernehmen; alles andere bleibt unverändert.
    public static func apply(_ entries: [String: PieceworkEntry], to rows: [TimesheetRow]) -> [TimesheetRow] {
        rows.map { row in
            guard let entry = entries[row.date] else { return row }
            var changed = row
            changed.areaText = entry.area.map { TimesheetMath.number($0) } ?? ""
            changed.workersText = entry.workers.map { $0 > 0 ? String($0) : "" } ?? ""
            changed.pieceText = entry.amount.map { TimesheetMath.number($0) } ?? ""
            return changed
        }
    }

    /// Fläche oder Arbeiter geändert: Ein Betrag, der dem bisherigen Vorschlag entsprach, rechnet mit; ein von Hand eingetragener bleibt.
    public static func recalculated(_ row: TimesheetRow, area: Double?, workers: Int?, rate: Double?) -> PieceworkEntry {
        let old = TimesheetMath.parseAmount(row.pieceText).value
        let followed = old != nil && old == row.suggestion(pieceRate: rate)
        return PieceworkEntry(area: area, workers: workers,
                              amount: followed ? TimesheetMath.pieceSuggestion(area: area, workers: workers, rate: rate) : old)
    }

    // MARK: Wochen

    /// Tage mit Arbeitszeit oder Akkord, nach Kalenderwochen.
    public static func weeks(_ rows: [TimesheetRow]) -> [PieceworkWeek] {
        var result: [(number: Int, rows: [TimesheetRow])] = []
        for row in rows where row.minutes > 0 || state(row, rate: nil) == .done {
            guard let date = CalendarDay.date(row.date, calendar: iso) else { continue }
            let number = iso.component(.weekOfYear, from: date)
            if result.last?.number == number { result[result.count - 1].rows.append(row) } else { result.append((number, [row])) }
        }
        return result.map { PieceworkWeek(number: $0.number, rows: $0.rows) }
    }

    // MARK: Baustellen

    /// Gleiche Baustelle: gleiche Bauakte, ohne Bauakte der gleiche Text.
    public static func siteKey(_ row: TimesheetRow) -> String? {
        if let id = row.bauakteId { return id.uuidString.lowercased() }
        let text = row.site.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        return text.isEmpty ? nil : text
    }

    /// Baustellentage mit Akkord aus mehreren Stundenzetteln, neueste zuerst.
    public static func siteDays(_ sheets: [Timesheet]) -> [PieceworkSiteDay] {
        var groups: [String: (key: String, site: String, date: String, members: [PieceworkSiteDay.Member])] = [:]
        for sheet in sheets {
            for row in TimesheetEditing.rows(sheet) where row.minutes > 0 {
                guard let key = siteKey(row) else { continue }
                let member = PieceworkSiteDay.Member(sheetId: sheet.id, name: sheet.employeeName, row: row, pieceRate: sheet.pieceRate)
                groups["\(key)|\(row.date)", default: (key, row.site, row.date, [])].members.append(member)
            }
        }
        return groups.values
            .map { group in
                PieceworkSiteDay(key: group.key, site: group.site, date: group.date,
                                 members: group.members.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending })
            }
            .filter { $0.state != .none }
            .sorted { ($1.date, $0.site) < ($0.date, $1.site) }
    }

    /// Betrag gleich verteilen; übrige Cent gehen an die Ersten, damit die Summe stimmt.
    public static func split(_ total: Double, into count: Int) -> [Double] {
        guard count > 0 else { return [] }
        let cents = Int((total * 100).rounded())
        return (0..<count).map { Double(cents / count + ($0 < cents % count ? 1 : 0)) / 100 }
    }

    /// Betrag der ganzen Kolonne auf Cent.
    public static func crewAmount(area: Double?, rate: Double?) -> Double? { TimesheetMath.pieceSuggestion(area: area, workers: 1, rate: rate) }

    // MARK: Texte

    /// „60,0“ bzw. „118,25“: eine Nachkommastelle, zwei nur bei Bedarf.
    public static func areaText(_ value: Double) -> String {
        let tenths = value * 10
        return TimesheetMath.number(value, digits: abs(tenths - tenths.rounded()) < 0.0001 ? 1 : 2)
    }

    /// Stunden mit einer Nachkommastelle („8,5“, „7,75“).
    public static func hoursText(_ minutes: Int) -> String { areaText(Double(minutes) / 60) }

    public static func workersText(_ count: Int) -> String { "\(count) Arbeiter" }

    /// „18. Dezember“.
    public static func dayAndMonth(_ date: String) -> String {
        TimesheetEditing.longDayTitle(date).split(separator: ",").last.map { $0.trimmingCharacters(in: .whitespaces) } ?? date
    }

    /// Tag der letzten Übergabe aus dem Verlauf („18. Dezember“).
    public static func handedOverText(_ sheet: Timesheet, calendar: Calendar = .current) -> String? {
        let event = (sheet.history ?? []).filter { $0.text.contains("übergeben") }.max { $0.at < $1.at }
        guard let event, let date = APIDate.parse(event.at) else { return nil }
        return dayAndMonth(CalendarDay.string(date, calendar: calendar))
    }

    private static let iso: Calendar = {
        var calendar = Calendar(identifier: .iso8601)
        calendar.timeZone = TimeZone(identifier: "UTC") ?? .current
        return calendar
    }()
}
