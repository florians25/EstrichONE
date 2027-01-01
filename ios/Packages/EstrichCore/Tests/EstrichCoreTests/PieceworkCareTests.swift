import Foundation
import Testing
@testable import EstrichCore

@Suite("Akkordpflege")
struct PieceworkCareTests {
    private static func day(_ date: String, area: Double? = nil, workers: Int? = nil, piece: Double? = nil, site: String? = "EFH Schneider",
                            bauakteId: UUID? = nil) -> TimesheetRow {
        TimesheetRow(TimesheetDay(date: date, weekday: "Mo", start: "07:00:00", end: "16:00:00", breakMinutes: 30, pieceAmount: piece,
                                  workers: workers, area: area, bauakteId: bauakteId, site: site))
    }

    private static func sheet(_ name: String, _ days: [TimesheetDay]) -> Timesheet {
        Timesheet(id: UUID(), employeeId: UUID(), employeeName: name, year: 2026, month: 12, monthTitle: "Dezember 2026", status: .piecework,
                  statusText: "", header: TimesheetHeader(pieceRate: 4.2), days: days,
                  history: [TimesheetEvent(at: "2026-12-18T10:00:00Z", userName: "Büro", text: "Zur Akkordpflege übergeben")], can: .none)
    }

    @Test("Stand eines Tages")
    func states() {
        #expect(PieceworkCare.state(Self.day("2026-12-14", area: 142.5, workers: 3, piece: 199.5), rate: 4.2) == .done)
        #expect(PieceworkCare.state(Self.day("2026-12-16", area: 60, workers: 2), rate: 4.2) == .suggestion)
        #expect(PieceworkCare.state(Self.day("2026-12-16", bauakteId: UUID()), rate: 4.2) == .missingArea)
        #expect(PieceworkCare.state(Self.day("2026-12-18", site: "Lager"), rate: 4.2) == .none)
    }

    @Test("Summen und Übernahme der Vorschläge")
    func summary() {
        let rows = [Self.day("2026-12-14", area: 142.5, workers: 3, piece: 199.5), Self.day("2026-12-15", area: 96, workers: 3, piece: 134.4),
                    Self.day("2026-12-16", area: 60, workers: 2), Self.day("2026-12-17", area: 118, workers: 2), Self.day("2026-12-18", site: "Lager")]
        let sums = PieceworkCare.summary(rows, rate: 4.2)
        #expect(TimesheetMath.money(sums.done) == "333,90 €")
        #expect(TimesheetMath.money(sums.suggested) == "373,80 €")
        #expect(sums.doneArea == 238.5)
        #expect(sums.area == 416.5)
        #expect(sums.open == 2)
        let entries = PieceworkCare.suggestions(rows, rate: 4.2)
        #expect(entries["2026-12-16"] == PieceworkEntry(area: 60, workers: 2, amount: 126))
        let adopted = PieceworkCare.apply(entries, to: rows)
        #expect(PieceworkCare.summary(adopted, rate: 4.2).open == 0)
        #expect(PieceworkCare.nextOpen(rows, after: "2026-12-16", rate: 4.2) == "2026-12-17")
        #expect(PieceworkCare.nextOpen(rows, after: "2026-12-17", rate: 4.2) == "2026-12-16")
        #expect(PieceworkCare.nextOpen(adopted, after: "2026-12-16", rate: 4.2) == nil)
    }

    @Test("Geänderte Fläche rechnet mit, ein Betrag von Hand bleibt")
    func recalculated() {
        let followed = PieceworkCare.recalculated(Self.day("2026-12-16", area: 60, workers: 2, piece: 126), area: 80, workers: 2, rate: 4.2)
        #expect(followed.amount == 168)
        let manual = PieceworkCare.recalculated(Self.day("2026-12-16", area: 60, workers: 2, piece: 150), area: 80, workers: 2, rate: 4.2)
        #expect(manual.amount == 150)
    }

    @Test("Wochen mit Zeitraum")
    func weeks() {
        let weeks = PieceworkCare.weeks([Self.day("2026-12-11"), Self.day("2026-12-14"), Self.day("2026-12-18")])
        #expect(weeks.map(\.title) == ["Woche 50", "Woche 51"])
        #expect(weeks.map(\.rangeText) == ["11. Dezember", "14. bis 18. Dezember"])
    }

    @Test("Baustelle mit Kolonne, Aufteilung auf den Cent")
    func siteDays() {
        func day(_ area: Double?) -> TimesheetDay {
            TimesheetDay(date: "2026-12-14", weekday: "Mo", start: "07:00:00", end: "16:00:00", breakMinutes: 30, workers: 3, area: area, site: "EFH Schneider")
        }
        let sheets = [Self.sheet("Timo Kaya", [day(nil)]), Self.sheet("Lukas Brandl", [day(142.5)]), Self.sheet("Markus Huber", [day(142.5)])]
        let days = PieceworkCare.siteDays(sheets)
        #expect(days.count == 1)
        #expect(days.first?.members.map(\.name) == ["Lukas Brandl", "Markus Huber", "Timo Kaya"])
        #expect(days.first?.area == 142.5)
        #expect(days.first?.state == .suggestion)
        #expect(PieceworkCare.crewAmount(area: 142.5, rate: 4.2) == 598.5)
        #expect(PieceworkCare.split(598.5, into: 3) == [199.5, 199.5, 199.5])
        #expect(PieceworkCare.split(100, into: 3) == [33.34, 33.33, 33.33])
        #expect(PieceworkCare.handedOverText(sheets[0]) == "18. Dezember")
    }

    @Test("Texte")
    func texts() {
        #expect(PieceworkCare.areaText(60) == "60,0")
        #expect(PieceworkCare.areaText(118.25) == "118,25")
        #expect(PieceworkCare.hoursText(510) == "8,5")
    }
}
