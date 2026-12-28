import Foundation
import Testing
@testable import EstrichCore

@Suite("Mitarbeiter einplanen")
struct StaffingQuickPlanTests {
    static var calendar: Calendar {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.firstWeekday = 2
        return calendar
    }

    @Test("Tage ab Freitag: Wochenende übersprungen bzw. mitgezählt, höchstens zehn Tage")
    func days() throws {
        let friday = try #require(CalendarDay.date("2026-12-11", calendar: Self.calendar))
        #expect(StaffingQuickPlan.days(from: friday, count: 3, skipWeekends: true, calendar: Self.calendar) == ["2026-12-11", "2026-12-14", "2026-12-15"])
        #expect(StaffingQuickPlan.days(from: friday, count: 3, skipWeekends: false, calendar: Self.calendar) == ["2026-12-11", "2026-12-12", "2026-12-13"])
        #expect(StaffingQuickPlan.days(from: friday, count: 0, skipWeekends: true, calendar: Self.calendar) == ["2026-12-11"])
        #expect(StaffingQuickPlan.days(from: friday, count: 40, skipWeekends: true, calendar: Self.calendar).count == StaffingQuickPlan.maxDays)
    }

    @Test("Vorhandener Einsatz der Baustelle: nur neue Personen ergänzen; alle schon da: keine Änderung")
    func existing() throws {
        let day = try DailyStaffingTests.day()
        let efh = UUID(uuidString: DailyStaffingTests.efh)!
        let jonas = StaffingDay.Person(id: DailyStaffingTests.jonas, name: "Jonas Wirth")
        let max = StaffingDay.Person(id: DailyStaffingTests.max, name: "Max Huber")
        let change = StaffingQuickPlan.change(bauakteId: efh, title: "EFH Schneider", day: day.day, staffing: day, people: [jonas, max],
                                              activity: "Estrich einbringen", startTime: "07:00:00", endTime: nil)
        guard case let .staff(changeDay, assignments, text)? = change else {
            Issue.record("Erwartet: Besetzung ergänzen")
            return
        }
        #expect(changeDay == "2026-12-09" && assignments.count == 1 && assignments[0].id == efh)
        #expect(assignments[0].userIds == [DailyStaffingTests.max, DailyStaffingTests.lukas, DailyStaffingTests.jonas])
        #expect(text.hasPrefix("J.\u{00A0}Wirth bei EFH Schneider einteilen"))
        #expect(StaffingQuickPlan.change(bauakteId: efh, title: "EFH Schneider", day: day.day, staffing: day, people: [max],
                                         activity: "", startTime: nil, endTime: nil) == nil)
        #expect(StaffingQuickPlan.change(bauakteId: efh, title: "EFH Schneider", day: day.day, staffing: day, people: [],
                                         activity: "", startTime: nil, endTime: nil) == nil)
    }

    @Test("Ohne Einsatz am Tag: neuer Einsatz ohne Kolonne mit Besetzung (upsert mit staffUserIds)")
    func new() throws {
        let site = UUID(uuidString: "01a00000-0000-7000-8000-000000000099")!
        let id = UUID(uuidString: "01a00000-0000-7000-8000-0000000000f1")!
        let people = [StaffingDay.Person(id: DailyStaffingTests.jonas, name: "Jonas Wirth"), StaffingDay.Person(id: DailyStaffingTests.emre, name: "Emre Kaya")]
        let change = try #require(StaffingQuickPlan.change(bauakteId: site, title: "Anbau Weber", day: "2026-12-10", staffing: nil, people: people,
                                                           activity: "  ", startTime: "07:30:00", endTime: "12:00:00", newId: id))
        #expect(change.day == "2026-12-10")
        #expect(change.summary.hasPrefix("J.\u{00A0}Wirth und E.\u{00A0}Kaya bei Anbau Weber einplanen"))
        let operation = try #require(change.batchOperations?.first)
        #expect(operation["op"] == JSONValue.string("upsert") && operation["id"] == JSONValue(id))
        let assignment = try #require(operation["assignment"])
        #expect(assignment["crewId"] == JSONValue.null && assignment["activity"] == JSONValue.string("Estrich einbringen"))
        #expect(assignment["startTime"] == JSONValue.string("07:30:00") && assignment["endTime"] == JSONValue.string("12:00:00"))
        #expect(assignment["staffUserIds"] == JSONValue.array([JSONValue(DailyStaffingTests.jonas), JSONValue(DailyStaffingTests.emre)]))
        // Vorgemerkt und wieder gelesen: dieselbe Änderung.
        let stored = try JSONCoding.decoder.decode(PlanChange.self, from: JSONCoding.encoder.encode(change))
        #expect(stored == change)
    }

    @Test("Einsatz für eine Kolonne, auch ohne Personen; früher Vorgemerktes ohne Kolonne bleibt lesbar")
    func crewAndEmpty() throws {
        let site = UUID(uuidString: "01a00000-0000-7000-8000-000000000099")!
        let crew = UUID(uuidString: DailyStaffingTests.huber)!
        let change = try #require(StaffingQuickPlan.change(bauakteId: site, title: "Anbau Weber", day: "2026-12-10", staffing: nil, people: [],
                                                           activity: "", startTime: nil, endTime: nil, crewId: crew, allowsEmpty: true))
        #expect(change.summary.hasPrefix("Anbau Weber einplanen"))
        let assignment = try #require(change.batchOperations?.first?["assignment"])
        #expect(assignment["crewId"] == JSONValue(crew) && assignment["staffUserIds"] == JSONValue.array([]))
        // Besteht der Einsatz schon, ist ohne Personen nichts zu tun.
        let day = try DailyStaffingTests.day()
        #expect(StaffingQuickPlan.change(bauakteId: UUID(uuidString: DailyStaffingTests.efh)!, title: "EFH", day: day.day, staffing: day, people: [],
                                         activity: "", startTime: nil, endTime: nil, allowsEmpty: true) == nil)
        #expect(StaffingQuickPlan.confirmation(people: 0, days: 1) == "Einsatz ohne Besetzung angelegt")
        #expect(StaffingQuickPlan.confirmation(people: 0, days: 2) == "2 Einsätze ohne Besetzung angelegt")
        // Ältere Warteschlange: ohne Feld crewId.
        let old = #"{"staffNew":{"id":"\#(site.uuidString)","bauakteId":"\#(site.uuidString)","title":"Anbau Weber","day":"2026-12-10","activity":"Estrich","userIds":[],"text":"alt"}}"#
        let decoded = try JSONCoding.decoder.decode(PlanChange.self, from: Data(old.utf8))
        guard case let .staffNew(_, _, _, _, _, _, _, _, text, crewId) = decoded else {
            Issue.record("Erwartet: neuer Einsatz")
            return
        }
        #expect(text == "alt" && crewId == nil)
    }

    @Test("Hinweise: abwesend, Termin, schon bei einer anderen Baustelle; Texte für Personen und Bestätigung")
    func hints() throws {
        let day = try DailyStaffingTests.day()
        let single = UUID(uuidString: DailyStaffingTests.single)!
        let people = [StaffingDay.Person(id: DailyStaffingTests.tobias, name: "Tobias Lang"), StaffingDay.Person(id: DailyStaffingTests.lukas, name: "Lukas Brandl"),
                      StaffingDay.Person(id: DailyStaffingTests.jonas, name: "Jonas Wirth")]
        let hints = StaffingQuickPlan.hints(for: people, bauakteId: single, in: day)
        #expect(hints.count == 3)
        #expect(hints[0].contains("Tobias Lang ist an diesem Tag abwesend"))
        #expect(hints[1].contains("EFH Schneider") && hints[2].contains("Halle Gewerbering"))
        #expect(StaffingQuickPlan.peopleText(people) == "3 Personen")
        #expect(StaffingQuickPlan.confirmation(people: 2, days: 3) == "2 Personen für 3 Tage eingeplant")
        #expect(StaffingQuickPlan.confirmation(people: 1, days: 1) == "1 Person eingeplant")
    }
}
