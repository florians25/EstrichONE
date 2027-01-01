import EstrichCore
import Foundation

/// Stundenzettel im Demomodus: ein Monat mit mehreren Mitarbeitern in allen Ständen (in Bearbeitung, in der Akkordpflege,
/// Akkord gepflegt, abgeschlossen, ohne Stundenzettel). Speichern rechnet wie der Server; Übergeben, Zurückgeben, Abschließen
/// und Wieder öffnen ändern den Stand. Namen und Baustellen sind frei erfunden.
final class DemoTimesheets {
    private static func id(_ number: Int) -> UUID { UUID(uuidString: String(format: "0193a1b2-de10-7000-8000-00000000%04d", number))! }

    private struct Person {
        let id: UUID
        let name: String
        let number: String
        let rate: Double
    }

    private let people = [
        Person(id: id(1), name: "Jonas Bauer", number: "104", rate: 19.80),
        Person(id: id(2), name: "Stefan Koch", number: "107", rate: 21.20),
        Person(id: id(3), name: "Daniel Seidl", number: "112", rate: 18.40),
        Person(id: id(4), name: "Tobias Lang", number: "118", rate: 20.10),
        Person(id: id(5), name: "Ali Demir", number: "121", rate: 18.90),
        Person(id: id(6), name: "Peter Wolf", number: "125", rate: 22.00),
        Person(id: id(7), name: "Milan Novak", number: "129", rate: 19.20),
        Person(id: id(8), name: "Karl Winter", number: "131", rate: 20.60),
    ]
    private let pieceworkUsers = [TimesheetPieceworkUser(id: id(901), name: "Sabine Kraus"),
                                  TimesheetPieceworkUser(id: id(902), name: "Martin Eder")]
    private let sites = ["EFH Schneider, Neubau", "MFH Gartenstraße", "Halle Ergolding", "Praxis Altdorf"]
    private var sheets: [UUID: Timesheet] = [:]
    private let calendar = Calendar(identifier: .gregorian)

    init() {}

    /// Anfrage an `timesheets…`; `nil` heißt: nicht zuständig.
    func handle(method: String, path: String, query: [URLQueryItem], body: Data?) -> (Int, Data) {
        let parts = path.split(separator: "/").map(String.init)
        switch (method, parts.count) {
        case ("GET", 0):
            let year = query.first { $0.name == "year" }?.value.flatMap(Int.init) ?? 2026
            let month = query.first { $0.name == "month" }?.value.flatMap(Int.init) ?? 11
            return ok(list(TimesheetMonth(year: year, month: month)))
        case ("POST", 0):
            guard let body, let request = try? JSONSerialization.jsonObject(with: body) as? [String: Any],
                  let employee = (request["employeeId"] as? String).flatMap(UUID.init(uuidString:)),
                  let person = people.first(where: { $0.id == employee }),
                  let year = request["year"] as? Int, let month = request["month"] as? Int else { return problem(400, "Angaben unvollständig.") }
            let sheet = make(person, month: TimesheetMonth(year: year, month: month), status: .draft, filled: false)
            sheets[sheet.id] = sheet
            return ok(sheet)
        case ("GET", 1) where parts[0] == "piecework-users":
            return ok(pieceworkUsers)
        case ("GET", 1):
            guard let sheet = sheet(parts[0]) else { return problem(404, "Stundenzettel nicht gefunden.") }
            return ok(sheet)
        case ("PUT", 1):
            guard let sheet = sheet(parts[0]), let body, let request = try? JSONCoding.decoder.decode(TimesheetSaveRequest.self, from: body) else {
                return problem(400, "Angaben unvollständig.")
            }
            if let version = request.version, version != sheet.version {
                return problem(409, "Der Stundenzettel wurde inzwischen geändert. Bitte laden Sie ihn neu.")
            }
            let saved = save(sheet, request)
            sheets[saved.id] = saved
            return ok(saved)
        case ("POST", 2) where parts[1] == "workflow":
            guard let sheet = sheet(parts[0]), let body, let request = try? JSONSerialization.jsonObject(with: body) as? [String: Any],
                  let action = (request["action"] as? String).flatMap(TimesheetAction.init(rawValue:)) else { return problem(400, "Angaben unvollständig.") }
            let comment = (request["comment"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines)
            if action == .reopen, comment?.isEmpty != false { return problem(400, "Bitte geben Sie einen Grund an.") }
            let userName = (request["userId"] as? String).flatMap(UUID.init(uuidString:)).flatMap { id in pieceworkUsers.first { $0.id == id }?.name }
            let changed = workflow(sheet, action: action, userName: userName, comment: comment)
            sheets[changed.id] = changed
            return ok(changed)
        default:
            return problem(404, "Nicht gefunden.")
        }
    }

    // MARK: Daten

    private func sheet(_ text: String) -> Timesheet? {
        UUID(uuidString: text).flatMap { sheets[$0] }
    }

    /// Stand je Mitarbeiter im Monat; beim ersten Abruf eines Monats angelegt.
    private func list(_ month: TimesheetMonth) -> [TimesheetListItem] {
        let states: [TimesheetStatus?] = [.pieceworkDone, .piecework, .piecework, .closed, nil, .piecework, .draft, .pieceworkDone]
        return people.enumerated().map { index, person in
            let id = sheetId(person, month)
            if sheets[id] == nil, let status = states[index] {
                sheets[id] = make(person, month: month, status: status, filled: true)
            }
            guard let sheet = sheets[id] else {
                return TimesheetListItem(employeeId: person.id, employeeName: person.name, personnelNumber: person.number, timesheetId: nil,
                                         status: nil, statusText: "Kein Stundenzettel")
            }
            return TimesheetListItem(employeeId: person.id, employeeName: person.name, personnelNumber: person.number, timesheetId: sheet.id,
                                     status: sheet.status, statusText: sheet.statusText, hours: sheet.totals.hours, piece: sheet.totals.piece,
                                     pieceworkUserName: sheet.pieceworkUserName)
        }
    }

    private func sheetId(_ person: Person, _ month: TimesheetMonth) -> UUID {
        let suffix = String(format: "%04d%02d%02d", month.year, month.month, people.firstIndex { $0.id == person.id } ?? 0)
        return UUID(uuidString: "0193a1b2-de11-7000-8000-0000\(suffix)") ?? UUID()
    }

    private func make(_ person: Person, month: TimesheetMonth, status: TimesheetStatus, filled: Bool) -> Timesheet {
        let seed = people.firstIndex { $0.id == person.id } ?? 0
        var days: [TimesheetDay] = []
        var workday = 0
        for date in dates(month) {
            let text = CalendarDay.string(date, calendar: utc)
            let weekday = utc.component(.weekday, from: date)
            let weekend = weekday == 1 || weekday == 7
            let holiday = Self.holiday(month: month.month, day: utc.component(.day, from: date))
            let short = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"][weekday - 1]
            guard filled, !weekend, holiday == nil else {
                days.append(TimesheetDay(date: text, weekday: short, weekend: weekend, holidayName: holiday, kind: holiday == nil ? .none : .holiday))
                continue
            }
            workday += 1
            // Krank in der zweiten Woche, ein Urlaubstag in der dritten; sonst Baustellentage mit Akkord an jedem zweiten Tag.
            if workday == 7 + seed % 3 {
                days.append(TimesheetDay(date: text, weekday: short, kind: .sick))
                continue
            }
            if workday == 8 + seed % 3 {
                days.append(TimesheetDay(date: text, weekday: short, kind: .sickCertified))
                continue
            }
            if workday == 13 {
                days.append(TimesheetDay(date: text, weekday: short, kind: .vacation, absenceHint: nil, fromAbsence: true))
                continue
            }
            let early = workday % 4 == 0
            let start = early ? "06:30:00" : "07:00:00"
            let end = workday % 5 == 0 ? "15:00:00" : "16:30:00"
            let pause = 30
            if status == .piecework {
                // In der Akkordpflege arbeiten alle in einer Kolonne: gleiche Baustelle und Fläche, zwei Tage sind noch offen.
                let inStock = workday % 5 == 0
                let area = inStock ? nil : Double(160 + (workday * 37) % 130) / 2
                let isOpen = workday == 3 || workday == 4
                days.append(TimesheetDay(date: text, weekday: short, start: start, end: end, breakMinutes: pause,
                                         pieceAmount: isOpen ? nil : TimesheetMath.pieceSuggestion(area: area, workers: 3, rate: 4.2),
                                         workers: inStock ? nil : 3, area: area, site: inStock ? "Lager" : sites[workday / 3 % sites.count],
                                         away: workday % 6 == 0))
                continue
            }
            let piece = workday % 2 == 1
            let area: Double? = piece ? Double(80 + (workday * 7 + seed * 11) % 90) : nil
            days.append(TimesheetDay(date: text, weekday: short, start: start, end: end, breakMinutes: pause,
                                     pieceAmount: piece && status != .draft ? (area ?? 0) * 4.5 / 2 : nil, workers: piece ? 2 : nil, area: area,
                                     site: sites[(workday / 3 + seed) % sites.count], away: workday % 6 == 0))
        }
        let header = TimesheetHeader(hourlyRate: person.rate, supplement: 0, pieceRate: status == .piecework ? 4.2 : 4.5, dailyHours: 8)
        var history: [TimesheetEvent] = []
        let stamp = APIDate.format(utc.date(from: DateComponents(year: month.next.year, month: month.next.month, day: 3, hour: 8)) ?? .now)
        if status != .draft {
            history.append(TimesheetEvent(at: stamp, userName: "Büro", text: "Zur Akkordpflege übergeben"))
        }
        if status == .pieceworkDone || status == .closed {
            history.insert(TimesheetEvent(at: stamp, userName: pieceworkUsers[0].name, text: "Akkord gepflegt, zurück an das Büro"), at: 0)
        }
        if status == .closed {
            history.insert(TimesheetEvent(at: stamp, userName: "Büro", text: "Abgeschlossen"), at: 0)
        }
        let draft = Timesheet(id: sheetId(person, month), employeeId: person.id, employeeName: person.name, personnelNumber: person.number,
                              year: month.year, month: month.month, monthTitle: month.title, status: status, statusText: status.title,
                              hourlyRateEffective: person.rate, supplementEffective: 0, rateSource: "aus den Personaldaten", header: header,
                              days: days, pieceworkUserName: status == .draft ? nil : pieceworkUsers[0].name, history: history, can: .none, version: 1)
        return recompute(draft, days: days, header: header, status: status, history: history, pieceworkUserName: draft.pieceworkUserName, version: 1)
    }

    /// Speichern wie der Server: Tage übernehmen, Dauer und Summen neu rechnen, Version erhöhen.
    private func save(_ sheet: Timesheet, _ request: TimesheetSaveRequest) -> Timesheet {
        let inputs = Dictionary(request.days.map { ($0.date, $0) }, uniquingKeysWith: { first, _ in first })
        let days = sheet.days.map { day -> TimesheetDay in
            guard let input = inputs[day.date] else { return day }
            return TimesheetDay(date: day.date, weekday: day.weekday, weekend: day.weekend, holidayName: day.holidayName, start: input.start,
                                end: input.end, breakMinutes: input.breakMinutes, kind: input.kind, kindFraction: input.kindFraction,
                                pieceAmount: input.pieceAmount, workers: input.workers, area: input.area, bauakteId: input.bauakteId, site: input.site,
                                away: input.away, note: input.note)
        }
        return recompute(sheet, days: days, header: request.header, status: sheet.status, history: sheet.history ?? [],
                         pieceworkUserName: sheet.pieceworkUserName, version: sheet.version + 1)
    }

    private func workflow(_ sheet: Timesheet, action: TimesheetAction, userName: String?, comment: String?) -> Timesheet {
        let status: TimesheetStatus = switch action {
        case .handOver: .piecework
        case .return: .pieceworkDone
        case .recall, .reopen: .draft
        case .close: .closed
        }
        let event = TimesheetEvent(at: APIDate.format(.now), userName: "Max Huber", text: action.doneText, comment: comment)
        let worker = action == .handOver ? (userName ?? "Alle mit dem Recht „Akkord pflegen“") : sheet.pieceworkUserName
        return recompute(sheet, days: sheet.days, header: sheet.header, status: status, history: [event] + (sheet.history ?? []),
                         pieceworkUserName: worker, version: sheet.version + 1)
    }

    private func recompute(_ sheet: Timesheet, days: [TimesheetDay], header: TimesheetHeader, status: TimesheetStatus, history: [TimesheetEvent],
                           pieceworkUserName: String?, version: Int64) -> Timesheet {
        var minutes = 0
        var piece = 0.0
        var area = 0.0
        var away = 0
        let computed = days.map { day -> TimesheetDay in
            let worked = TimesheetMath.workMinutes(start: day.start.map { String($0.prefix(5)) }, end: day.end.map { String($0.prefix(5)) },
                                                   pause: day.breakMinutes)
            minutes += worked
            piece += day.pieceAmount ?? 0
            area += day.area ?? 0
            away += day.away ? 1 : 0
            return TimesheetDay(date: day.date, weekday: day.weekday, weekend: day.weekend, holidayName: day.holidayName, start: day.start, end: day.end,
                                breakMinutes: day.breakMinutes, kind: day.kind, kindFraction: day.kindFraction, pieceAmount: day.pieceAmount,
                                workers: day.workers, area: day.area, bauakteId: day.bauakteId, site: day.site, away: day.away, note: day.note,
                                minutes: worked, pieceSuggestion: TimesheetMath.pieceSuggestion(area: day.area, workers: day.workers, rate: header.pieceRate),
                                absenceHint: day.absenceHint, fromAbsence: day.fromAbsence)
        }
        let amounts = TimesheetMath.amounts(minutes: minutes, rate: sheet.hourlyRateEffective, supplement: sheet.supplementEffective)
        let totals = TimesheetServerTotals(minutes: minutes, hours: Double(minutes) / 60, wage: amounts.wage, total: amounts.total, piece: piece,
                                           area: area, awayDays: away)
        return Timesheet(id: sheet.id, employeeId: sheet.employeeId, employeeName: sheet.employeeName, personnelNumber: sheet.personnelNumber,
                         year: sheet.year, month: sheet.month, monthTitle: sheet.monthTitle, status: status, statusText: status.title,
                         hourlyRateEffective: sheet.hourlyRateEffective, supplementEffective: sheet.supplementEffective, rateSource: sheet.rateSource,
                         header: header, days: computed, totals: totals, pieceworkUserName: status == .draft ? nil : pieceworkUserName,
                         history: history, can: Self.abilities(status), version: version)
    }

    /// Demo als Büro mit „Bearbeiten“, „Freigeben“ und „Akkord pflegen“ (wie die Rechte des Demobenutzers).
    private static func abilities(_ status: TimesheetStatus) -> TimesheetAbilities {
        switch status {
        case .draft, .pieceworkDone: TimesheetAbilities(editAll: true, handOver: true, close: true, export: true)
        case .piecework: TimesheetAbilities(editPiecework: true, return: true, recall: true, export: true)
        case .closed: TimesheetAbilities(reopen: true, export: true)
        }
    }

    // MARK: Kalender

    private var utc: Calendar {
        var calendar = calendar
        calendar.timeZone = TimeZone(identifier: "UTC")!
        return calendar
    }

    private func dates(_ month: TimesheetMonth) -> [Date] {
        guard let first = utc.date(from: DateComponents(year: month.year, month: month.month, day: 1)),
              let range = utc.range(of: .day, in: .month, for: first) else { return [] }
        return range.compactMap { utc.date(byAdding: .day, value: $0 - 1, to: first) }
    }

    /// Bundesweite und bayerische Feiertage mit festem Datum (für die Demo genügt das).
    private static func holiday(month: Int, day: Int) -> String? {
        switch (month, day) {
        case (1, 1): "Neujahr"
        case (1, 6): "Heilige Drei Könige"
        case (5, 1): "Tag der Arbeit"
        case (8, 15): "Mariä Himmelfahrt"
        case (10, 3): "Tag der Deutschen Einheit"
        case (11, 1): "Allerheiligen"
        case (12, 25): "1. Weihnachtsfeiertag"
        case (12, 26): "2. Weihnachtsfeiertag"
        default: nil
        }
    }

    // MARK: Antworten

    private func ok(_ value: some Encodable) -> (Int, Data) {
        ((try? JSONCoding.encoder.encode(value)).map { (200, $0) }) ?? (500, Data())
    }

    private func problem(_ status: Int, _ detail: String) -> (Int, Data) {
        (status, Data(#"{"status":\#(status),"title":"Fehler","detail":"\#(detail)","code":"TIMESHEET"}"#.utf8))
    }
}
