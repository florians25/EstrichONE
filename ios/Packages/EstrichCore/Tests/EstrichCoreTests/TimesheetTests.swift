import Foundation
import Testing
@testable import EstrichCore

/// Stundenzettel: gleiche Regeln wie im Web (web/test/timesheets.test.ts) und auf dem Server (docs/stundenzettel-rechenregeln.md).
@Suite("Stundenzettel")
struct TimesheetTests {
    private func day(_ date: String, _ weekday: String, weekend: Bool = false, holiday: String? = nil, start: String? = nil, end: String? = nil,
                     pause: Int? = nil, kind: TimesheetDayKind = .none, fraction: Double = 1, piece: Double? = nil, workers: Int? = nil,
                     area: Double? = nil, site: String? = nil, away: Bool = false, fromAbsence: Bool? = nil) -> TimesheetDay {
        TimesheetDay(date: date, weekday: weekday, weekend: weekend, holidayName: holiday, start: start, end: end, breakMinutes: pause, kind: kind,
                     kindFraction: fraction, pieceAmount: piece, workers: workers, area: area, site: site, away: away, fromAbsence: fromAbsence)
    }

    /// Erste Novemberwoche 2026: Mo 2. bis So 8., dazu Feiertag am Mi 4. (synthetisch).
    private var week: [TimesheetDay] {
        [day("2026-11-02", "Mo", start: "07:00:00", end: "16:00:00", pause: 30, site: "Neubau Musterstraße", away: true),
         day("2026-11-03", "Di"),
         day("2026-11-04", "Mi", holiday: "Beispielfeiertag", kind: .holiday),
         day("2026-11-05", "Do", start: "06:30:00", end: "15:00:00"),
         day("2026-11-06", "Fr", kind: .sickCertified),
         day("2026-11-07", "Sa", weekend: true),
         day("2026-11-08", "So", weekend: true),
         day("2026-11-09", "Mo"),
         day("2026-11-10", "Di", kind: .vacation, fraction: 0.5, fromAbsence: true)]
    }

    private func sheet(_ can: TimesheetAbilities = TimesheetAbilities(editAll: true), pieceRate: Double? = 4.5) -> Timesheet {
        Timesheet(id: UUID(), employeeId: UUID(), employeeName: "Beispiel, Anton", year: 2026, month: 11, monthTitle: "November 2026", status: .draft,
                  statusText: "In Bearbeitung", hourlyRateEffective: 20, supplementEffective: 1.5, header: TimesheetHeader(hourlyRate: 20, pieceRate: pieceRate),
                  days: week, can: can, version: 7)
    }

    @Test("Uhrzeit wie in Excel tippen")
    func parseTime() {
        #expect(TimesheetMath.parseTime("7") == .value("07:00:00"))
        #expect(TimesheetMath.parseTime("730") == .value("07:30:00"))
        #expect(TimesheetMath.parseTime("0730") == .value("07:30:00"))
        #expect(TimesheetMath.parseTime("7:30") == .value("07:30:00"))
        #expect(TimesheetMath.parseTime("7.30") == .value("07:30:00"))
        #expect(TimesheetMath.parseTime("7,3") == .value("07:30:00"))
        #expect(TimesheetMath.parseTime("1630") == .value("16:30:00"))
        #expect(TimesheetMath.parseTime("24") == .value("00:00:00"))
        #expect(TimesheetMath.parseTime(" ") == .empty)
        #expect(TimesheetMath.parseTime("25") == .invalid)
        #expect(TimesheetMath.parseTime("7:60") == .invalid)
        #expect(TimesheetMath.parseTime("7:30:00") == .invalid)
        #expect(TimesheetMath.parseTime("abc") == .invalid)
        #expect(TimesheetMath.parseTime("12345") == .invalid)
    }

    @Test("Pause: Stunden:Minuten, Dezimalstunden, bis 9 Stunden, darüber Minuten")
    func parsePause() {
        #expect(TimesheetMath.parsePause("0:30") == .value(30))
        #expect(TimesheetMath.parsePause("1:15") == .value(75))
        #expect(TimesheetMath.parsePause("0,5") == .value(30))
        #expect(TimesheetMath.parsePause("0.75") == .value(45))
        #expect(TimesheetMath.parsePause("1") == .value(60))
        #expect(TimesheetMath.parsePause("9") == .value(540))
        #expect(TimesheetMath.parsePause("30") == .value(30))
        #expect(TimesheetMath.parsePause("45") == .value(45))
        #expect(TimesheetMath.parsePause("") == .empty)
        #expect(TimesheetMath.parsePause("0:75") == .invalid)
        #expect(TimesheetMath.parsePause("1:5") == .invalid)
        #expect(TimesheetMath.parsePause("2000") == .invalid)
        #expect(TimesheetMath.parsePause("x") == .invalid)
    }

    @Test("Zahlen deutsch tippen und anzeigen")
    func amounts() {
        #expect(TimesheetMath.parseAmount("1.234,5") == .value(1234.5))
        #expect(TimesheetMath.parseAmount("1234,50 €") == .value(1234.5))
        #expect(TimesheetMath.parseAmount("12.5") == .value(12.5))
        #expect(TimesheetMath.parseAmount("85 m²") == .value(85))
        #expect(TimesheetMath.parseAmount("-20") == .value(-20))
        #expect(TimesheetMath.parseAmount("") == .empty)
        #expect(TimesheetMath.parseAmount("12,5,3") == .invalid)
        #expect(TimesheetMath.parseAmount("zwölf") == .invalid)
        #expect(TimesheetMath.parseWorkers("3") == .value(3))
        #expect(TimesheetMath.parseWorkers("0") == .invalid)
        #expect(TimesheetMath.parseWorkers("100") == .invalid)
        #expect(TimesheetMath.parseWorkers("1,5") == .invalid)
        #expect(TimesheetMath.number(1234.5) == "1.234,50")
        #expect(TimesheetMath.number(0.005) == "0,01")
        #expect(TimesheetMath.number(1_234_567.891) == "1.234.567,89")
        #expect(TimesheetMath.number(-12.3) == "-12,30")
        #expect(TimesheetMath.money(185) == "185,00 €")
        #expect(TimesheetMath.duration(510) == "8:30")
        #expect(TimesheetMath.duration(5) == "0:05")
    }

    @Test("Arbeitsdauer =REST(Ende-Anfang-Pause;1), ohne Anfang oder Ende 0, Lohn und Akkordvorschlag")
    func calculation() {
        #expect(TimesheetMath.workMinutes(start: "07:00:00", end: "16:00:00", pause: 30) == 510)
        #expect(TimesheetMath.workMinutes(start: "22:00:00", end: "06:00:00", pause: nil) == 480)
        #expect(TimesheetMath.workMinutes(start: "07:00:00", end: nil, pause: 30) == 0)
        #expect(TimesheetMath.workMinutes(start: "08:00:00", end: "08:00:00", pause: 30) == 1410)
        let amounts = TimesheetMath.amounts(minutes: 510, rate: 20, supplement: 1.5)
        #expect(amounts.wage == 170)
        #expect(amounts.supplement == 12.75)
        #expect(amounts.total == 182.75)
        #expect(TimesheetMath.pieceSuggestion(area: 85, workers: 2, rate: 4.5) == 191.25)
        #expect(TimesheetMath.pieceSuggestion(area: 10, workers: 3, rate: 1) == 3.33)
        #expect(TimesheetMath.pieceSuggestion(area: 85, workers: nil, rate: 4.5) == 382.5)
        #expect(TimesheetMath.pieceSuggestion(area: 85, workers: 2, rate: nil) == nil)
        #expect(TimesheetMath.pieceSuggestion(area: 0, workers: 2, rate: 4.5) == nil)
    }

    @Test("Zeilen: Anzeige, Markierung Feiertag und Krank, Hinweis aus Abwesenheiten, Summen")
    func rows() {
        let rows = TimesheetEditing.rows(sheet())
        #expect(rows[0].dayText == "Mo 02.11.")
        #expect(rows[0].startText == "07:00")
        #expect(rows[0].pauseText == "0:30")
        #expect(rows[0].durationText == "8:30")
        #expect(rows[0].tone == .normal)
        #expect(rows[2].tone == .holiday)
        #expect(rows[4].tone == .sick)
        #expect(rows[4].kind.title == "Krank mit AU")
        #expect(rows[5].tone == .weekend)
        #expect(rows[8].kind == .vacationHalf)
        #expect(rows[8].kind.fraction == 0.5)
        #expect(rows[8].kindHint == TimesheetRow.fromAbsenceHint)
        var changed = rows[8]
        changed.kind = .vacation
        #expect(changed.kindHint == nil)
        #expect(rows[0].timesSummary == "07:00 bis 16:00, Pause 0:30")
        #expect(rows[3].timesSummary == "06:30 bis 15:00")
        #expect(rows[1].timesSummary == "")
        #expect(rows[0].pieceSummary == nil)
        var piece = rows[1]
        piece.pieceText = "120"
        piece.areaText = "85"
        piece.workersText = "2"
        #expect(piece.pieceSummary == "Akkord 120,00 €, 85,00 m², 2 Arbeiter")
        #expect(TimesheetEditing.shortDate("2026-11-06") == "06.11.")

        let totals = TimesheetEditing.totals(rows, rate: 20, supplement: 1.5)
        #expect(totals.minutes == 510 + 510)
        #expect(totals.durationText == "17:00")
        #expect(totals.wage == 340)
        #expect(totals.total == 365.5)
        #expect(totals.away == 1)
    }

    @Test("Eingaben vereinheitlichen und Speichern mit Prüfung")
    func save() throws {
        let original = sheet()
        var rows = TimesheetEditing.rows(original)
        #expect(!TimesheetEditing.hasChanges(original, rows: rows, pieceRateText: "4,50"))
        rows[1].startText = "7"
        rows[1].endText = "1530"
        rows[1].pauseText = "30"
        rows[1].areaText = "85"
        rows[1].workersText = "2"
        #expect(rows[1].durationText == "8:00")
        #expect(rows[1].suggestion(pieceRate: 4.5) == 191.25)
        rows[1].normalize()
        #expect(rows[1].startText == "07:00")
        #expect(rows[1].endText == "15:30")
        #expect(rows[1].pauseText == "0:30")
        #expect(rows[1].areaText == "85,00")
        #expect(TimesheetEditing.hasChanges(original, rows: rows, pieceRateText: "4,50"))

        let request = try TimesheetEditing.saveRequest(original, rows: rows, pieceRateText: "5")
        #expect(request.version == 7)
        #expect(request.header.pieceRate == 5)
        #expect(request.header.hourlyRate == 20)
        #expect(request.days.count == 9)
        #expect(request.days[1] == TimesheetDayInput(date: "2026-11-03", start: "07:00:00", end: "15:30:00", breakMinutes: 30, kind: .none,
                                                     kindFraction: 1, pieceAmount: nil, workers: 2, area: 85, bauakteId: nil, site: nil,
                                                     away: false, note: nil))
        #expect(request.days[0].site == "Neubau Musterstraße")
        #expect(request.days[8].kind == .vacation)
        #expect(request.days[8].kindFraction == 0.5)

        rows[3].endText = "25:00"
        rows[3].pieceText = "zwölf"
        #expect(throws: TimesheetInputError(dayText: "Do 05.11.", fields: [.end, .piece])) {
            try TimesheetEditing.saveRequest(original, rows: rows, pieceRateText: nil)
        }
        #expect(TimesheetInputError(dayText: "Do 05.11.", fields: [.end, .piece]).message == "Bitte prüfen Sie die Eingaben am Do 05.11. (Ende, Akkord).")
        #expect(throws: TimesheetInputError(dayText: "", fields: [.piece])) {
            try TimesheetEditing.saveRequest(original, rows: TimesheetEditing.rows(original), pieceRateText: "vier")
        }

        // JSON wie der Server es erwartet (Art als Text, Zeiten „HH:mm:ss“, leere Werte weggelassen).
        let json = String(decoding: try JSONCoding.encoder.encode(request.days[1]), as: UTF8.self)
        #expect(json.contains("\"kind\":\"none\""))
        #expect(json.contains("\"start\":\"07:00:00\""))
        #expect(!json.contains("pieceAmount"))
    }

    @Test("Auf folgende Tage übernehmen: nur Arbeitstage ohne Art, ohne Überschreiben nur leere Tage")
    func copy() {
        let rows = TimesheetEditing.rows(sheet())
        #expect(TimesheetEditing.copyUntilWeek("2026-11-02", last: "2026-11-30") == "2026-11-06")
        #expect(TimesheetEditing.copyUntilWeek("2026-11-06", last: "2026-11-30") == "2026-11-13")
        #expect(TimesheetEditing.copyUntilWeek("2026-11-07", last: "2026-11-30") == "2026-11-13")
        #expect(TimesheetEditing.copyUntilWeek("2026-11-27", last: "2026-11-30") == "2026-11-30")

        let copied = TimesheetEditing.copy(rows, from: "2026-11-02", until: "2026-11-30", options: .standard)
        // Di 3. und Mo 9. (leer); nicht Feiertag, Krank, Wochenende, Urlaub; Do 5. hat schon Zeiten.
        #expect(copied.dates == ["2026-11-03", "2026-11-09"])
        #expect(copied.rows[1].startText == "07:00")
        #expect(copied.rows[1].pauseText == "0:30")
        #expect(copied.rows[1].site == "Neubau Musterstraße")
        #expect(copied.rows[1].away)
        #expect(copied.rows[3].startText == "06:30")

        let overwrite = TimesheetEditing.copy(rows, from: "2026-11-02", until: "2026-11-06",
                                              options: TimesheetCopyOptions(times: true, site: false, piece: false, away: false, overwrite: true))
        #expect(overwrite.dates == ["2026-11-03", "2026-11-05"])
        #expect(overwrite.rows[3].startText == "07:00")
        #expect(overwrite.rows[3].site == "")
        #expect(TimesheetEditing.copy(rows, from: "2026-11-02", until: "2026-11-30",
                                      options: TimesheetCopyOptions(times: false, site: false, piece: false, away: false)).dates.isEmpty)

        let same = TimesheetEditing.sameAsPrevious(rows, date: "2026-11-09")
        #expect(same?.startText == "06:30")
        #expect(same?.endText == "15:00")
        #expect(TimesheetEditing.sameAsPrevious(rows, date: "2026-11-05") == nil)
        #expect(TimesheetEditing.sameAsPrevious(rows, date: "2026-11-02") == nil)
    }

    @Test("Tagesblatt: vorheriger und nächster Tag, am Monatsanfang und -ende keiner, Titel und Position")
    func dayNavigation() {
        let rows = TimesheetEditing.rows(sheet())
        let first = TimesheetDayPosition(rows: rows, date: "2026-11-02")
        #expect(first?.previous == nil)
        #expect(first?.next == "2026-11-03")
        #expect(first?.text == "Tag 1 von 9")
        let middle = TimesheetDayPosition(rows: rows, date: "2026-11-06")
        #expect(middle?.previous == "2026-11-05")
        #expect(middle?.next == "2026-11-07")
        #expect(middle?.neighbor(-1) == "2026-11-05")
        #expect(middle?.neighbor(1) == "2026-11-07")
        #expect(middle?.number == 5)
        let last = TimesheetDayPosition(rows: rows, date: "2026-11-10")
        #expect(last?.next == nil)
        #expect(last?.neighbor(1) == nil)
        #expect(last?.text == "Tag 9 von 9")
        #expect(TimesheetDayPosition(rows: rows, date: "2026-12-01") == nil)

        let december = (1...31).map { String(format: "2026-12-%02d", $0) }
        #expect(TimesheetDayPosition(dates: december, date: "2026-12-08")?.text == "Tag 8 von 31")
        #expect(TimesheetDayPosition(dates: december, date: "2026-12-31")?.next == nil)
        #expect(TimesheetEditing.longDayTitle("2026-12-08") == "Dienstag, 8. Dezember")
        #expect(TimesheetEditing.longDayTitle("2026-11-01") == "Sonntag, 1. November")
        #expect(TimesheetEditing.longDayTitle("2026-03-02") == "Montag, 2. März")
        #expect(TimesheetEditing.longDayTitle("kein Datum") == "kein Datum")
    }

    @Test("Rechte: Modul und Recht, Akkordpflege bearbeitet nur Akkordspalten, Ablaufschritte vom Server")
    func rights() {
        let on = AppModules(states: ["timesheets": true])
        #expect(TimesheetAccess(modules: on, permissions: ["timesheets.edit"]).isVisible)
        #expect(TimesheetAccess(modules: on, permissions: ["timesheets.piecework"]).isVisible)
        #expect(TimesheetAccess(modules: on, permissions: ["timesheets.piecework"]).isPieceworkOnly)
        #expect(!TimesheetAccess(modules: on, permissions: ["timesheets.own"]).isVisible)
        #expect(!TimesheetAccess(modules: AppModules(states: ["timesheets": false]), permissions: ["timesheets.edit"]).isVisible)

        let office = TimesheetEditMode(TimesheetAbilities(editAll: true, editPiecework: false))
        #expect(office == .all)
        #expect(office.allows(.start) && office.allows(.piece) && office.allows(.site))
        let piecework = TimesheetEditMode(TimesheetAbilities(editPiecework: true))
        #expect(piecework == .piecework)
        #expect(piecework.allows(.piece) && piecework.allows(.workers) && piecework.allows(.area))
        #expect(!piecework.allows(.start) && !piecework.allows(.kind) && !piecework.allows(.site) && !piecework.allows(.away))
        #expect(piecework.allowsPieceRate)
        #expect(TimesheetEditMode(.none) == .readOnly)
        #expect(!TimesheetEditMode(.none).allows(.piece))

        #expect(TimesheetAction.available(TimesheetAbilities(editAll: true, handOver: true, close: true)) == [.handOver, .close])
        #expect(TimesheetAction.available(TimesheetAbilities(editPiecework: true, return: true)) == [.return])
        #expect(TimesheetAction.available(.none).isEmpty)
    }

    @Test("Akkordpflege speichert die übrigen Werte unverändert zurück")
    func pieceworkRoundTrip() throws {
        let original = sheet(TimesheetAbilities(editPiecework: true))
        var rows = TimesheetEditing.rows(original)
        rows[0].pieceText = "120"
        let request = try TimesheetEditing.saveRequest(original, rows: rows, pieceRateText: "4,5")
        #expect(request.days[0].start == "07:00:00")
        #expect(request.days[0].end == "16:00:00")
        #expect(request.days[0].breakMinutes == 30)
        #expect(request.days[0].pieceAmount == 120)
        #expect(request.days[0].away)
        #expect(request.days[2].kind == .holiday)
        #expect(request.header == original.header)
    }

    @Test("Monat, Suche und Antwort des Servers lesen")
    func monthSearchDecode() throws {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        let december = calendar.date(from: DateComponents(year: 2026, month: 12, day: 7))!
        #expect(TimesheetMonth.standard(today: december, calendar: calendar) == TimesheetMonth(year: 2026, month: 11))
        #expect(TimesheetMonth(year: 2026, month: 1).previous.title == "Dezember 2025")
        #expect(TimesheetMonth(year: 2026, month: 12).next == TimesheetMonth(year: 2027, month: 1))
        #expect(TimesheetMonth.recent(today: december, calendar: calendar).first == TimesheetMonth(year: 2026, month: 12))

        let items = [TimesheetListItem(employeeId: UUID(), employeeName: "Müller, Jörg", personnelNumber: "104", timesheetId: UUID(), status: .draft,
                                       statusText: "In Bearbeitung"),
                     TimesheetListItem(employeeId: UUID(), employeeName: "Beispiel, Anton", timesheetId: nil, status: nil, statusText: "Nicht angelegt")]
        #expect(TimesheetEditing.filter(items, search: "muller").count == 1)
        #expect(TimesheetEditing.filter(items, search: "104").count == 1)
        #expect(TimesheetEditing.filter(items, search: " ").count == 2)

        let json = """
        {"id":"0193a1b2-0000-7000-8000-000000000001","employeeId":"0193a1b2-0000-7000-8000-000000000002","employeeName":"Beispiel, Anton",
         "personnelNumber":null,"year":2026,"month":11,"monthTitle":"November 2026","status":"pieceworkDone","statusText":"Akkord gepflegt",
         "hourlyRateEffective":20.5,"supplementEffective":0,"rateSource":"Stundenlohn ab 01.01.2026","dailyHoursEffective":8,
         "header":{"hourlyRate":null,"supplement":null,"pieceRate":4.5,"dailyHours":null,"vacationEntitlement":null,"vacationCarryOver":null,
                   "vacationHours":null,"unpaidDays":null,"holidayHours":null,"sickPayHours":null,"otherPaidHours":null,"badWeatherHours":null,
                   "badWeatherFactor":null,"christmasBonus":null,"advancePayment":null,"notes":"Hinweis"},
         "days":[{"date":"2026-11-02","weekday":"Mo","weekend":false,"holidayName":null,"start":"07:00:00","end":"16:00:00","breakMinutes":30,
                  "kind":"futureKind","kindFraction":1,"pieceAmount":null,"workers":null,"area":null,"bauakteId":null,"site":null,"away":false,
                  "note":null,"minutes":510,"hours":8.5,"wage":174.25,"supplement":0,"total":174.25,"pieceSuggestion":null,"absenceHint":null}],
         "totals":{"minutes":510,"hours":8.5,"wage":174.25,"supplement":0,"total":174.25,"piece":0,"area":0,"awayDays":0,"vacationDays":0,
                   "sickDays":0,"holidayDays":0,"unpaidDays":0,"badWeatherDays":0,"otherPaidDays":0},
         "wages":{"lines":[],"gross":0,"advance":0,"timeWageHours":0,"paidHours":0},"yearSummary":{},"yearSource":"",
         "pieceworkUserId":null,"pieceworkUserName":"Akkord, Paula","handedOverAt":null,"closedAt":null,"closedByName":null,"sentToAdvisorAt":null,
         "history":[{"at":"2026-12-01T08:00:00+00:00","userName":"Büro","action":"saved","text":"Gespeichert","comment":null}],
         "can":{"editAll":true,"editPiecework":false,"handOver":true,"return":false,"recall":false,"close":true,"reopen":false,"export":true},
         "version":12}
        """
        let decoded = try JSONCoding.decoder.decode(Timesheet.self, from: Data(json.utf8))
        #expect(decoded.status == .pieceworkDone)
        #expect(decoded.days[0].kind == .none)
        #expect(decoded.days[0].fromAbsence == nil)
        #expect(decoded.header.pieceRate == 4.5)
        #expect(decoded.header.notes == "Hinweis")
        #expect(decoded.can.close)
        #expect(decoded.version == 12)
        #expect(TimesheetEditMode(decoded.can) == .all)
    }
}
