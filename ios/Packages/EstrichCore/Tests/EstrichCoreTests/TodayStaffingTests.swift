import Foundation
import Testing
@testable import EstrichCore

@Suite("Heute nach der Tagesbesetzung")
struct TodayStaffingTests {
    static let me = UUID(uuidString: "01a00000-0000-7000-8000-0000000000e1")!
    static let ben = UUID(uuidString: "01a00000-0000-7000-8000-0000000000e2")!

    static func assignment(_ day: String, _ start: String?, title: String) throws -> Assignment {
        let start = start.map { "\"\($0)\"" } ?? "null"
        let json = """
            {"id":"\(UUID().uuidString)","day":"\(day)","startTime":\(start),"activity":"Estrich","bauakteId":"\(UUID().uuidString)",
             "bauakteNumber":null,"bauakteTitle":"\(title)","bauakteAddress":null,"crewName":null,"people":[],"resources":[],"notes":null,"warnings":[]}
            """
        return try JSONCoding.decoder.decode(Assignment.self, from: Data(json.utf8))
    }

    @Test("Mitarbeitende im Einsatz ohne die angemeldete Person")
    func colleagues() {
        let people = [Assignment.Person(id: Self.me, name: "Ich"), Assignment.Person(id: Self.ben, name: "Ben Beispiel")]
        #expect(TodayStaffing.colleaguesText(people, me: Self.me) == "mit B.\u{00A0}Beispiel")
        #expect(TodayStaffing.colleaguesText(people, me: Self.me, full: true) == "mit Ben Beispiel", "zum Vorlesen ganz")
        #expect(TodayStaffing.colleaguesText([Assignment.Person(id: Self.me, name: "Ich")], me: Self.me) == "allein eingeteilt")
    }

    @Test("Nächste Einsätze: nach heute, zeitlich, begrenzt")
    func upcoming() throws {
        let list = try [
            Self.assignment("2026-12-10", "07:00:00", title: "C"),
            Self.assignment("2026-12-08", "07:00:00", title: "heute"),
            Self.assignment("2026-12-09", "10:00:00", title: "B"),
            Self.assignment("2026-12-09", "06:30:00", title: "A"),
        ]
        #expect(TodayStaffing.upcoming(list, after: "2026-12-08").map(\.bauakteTitle) == ["A", "B", "C"])
        #expect(TodayStaffing.upcoming(list, after: "2026-12-08", limit: 1).map(\.bauakteTitle) == ["A"])
    }

    @Test("Tagesbezeichnung")
    func dayLabel() {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        #expect(TodayStaffing.dayLabel("2026-12-09", today: "2026-12-08", calendar: calendar) == "Morgen")
        #expect(TodayStaffing.dayLabel("2026-12-10", today: "2026-12-08", calendar: calendar) == "Übermorgen")
        #expect(TodayStaffing.dayLabel("2026-12-11", today: "2026-12-08", calendar: calendar).contains("11.12."))
    }

    @Test("Tagesübersicht: alle Einsätze mit Besetzung, unbesetzte erkennbar")
    func overview() throws {
        let plan = try JSONCoding.decoder.decode(DayPlan.self, from: Data("""
            {"day":"2026-12-08","crews":[
             {"id":"01a00000-0000-7000-8000-0000000000c1","name":"Fahrzeugteam 1","stops":[
              {"assignmentId":"01a00000-0000-7000-8000-000000000001","order":1,"startTime":"09:00:00","bauakteId":"01a00000-0000-7000-8000-0000000000b1",
               "title":"Halle Nord","people":[{"id":"\(Self.ben)","name":"Ben Beispiel"}],"resources":[{"id":"01a00000-0000-7000-8000-0000000000d1","name":"Sprinter 2","kind":"vehicle"}],
               "warnings":["Ben Beispiel ist am selben Tag doppelt eingeteilt."]}]}],
             "withoutCrew":[
              {"assignmentId":"01a00000-0000-7000-8000-000000000002","order":0,"startTime":"07:00:00","bauakteId":"01a00000-0000-7000-8000-0000000000b2",
               "title":"Wohnhaus Süd","people":[],"resources":[],"warnings":["Noch niemand eingeteilt."]}]}
            """.utf8))
        let rows = TodayStaffing.overview(plan)
        #expect(rows.map(\.title) == ["Wohnhaus Süd", "Halle Nord"])
        #expect(rows[0].isUnstaffed && rows[0].peopleText == "Niemand eingeteilt" && rows[0].warnings.isEmpty)
        #expect(rows[1].peopleText == "B.\u{00A0}Beispiel" && rows[1].sideText == "Fahrzeugteam 1, Sprinter 2")
        #expect(TodayStaffing.summary(rows) == "2 Einsätze, 1 ohne Besetzung, 1 mit Hinweis")
        #expect(TodayStaffing.summary([]) == "Nichts eingeplant")
    }
}
