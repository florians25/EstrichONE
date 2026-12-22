import Foundation
import Testing
@testable import EstrichCore

@Suite("Interne Bereiche (VERW)")
struct InternalPlanningTests {
    static let vera = UUID(uuidString: "01a20000-0000-7000-8000-0000000000a1")!
    static let verw = UUID(uuidString: "01a20000-0000-7000-8000-000000000001")!

    static let slotJSON = """
    {"id":"01a20000-0000-7000-8000-0000000000b1","areaId":"01a20000-0000-7000-8000-000000000001","areaCode":"VERW","areaName":"Verwaltung",
     "areaColor":"#5C6BC0","day":"2026-12-09","startTime":null,"endTime":null,
     "people":[{"id":"01a20000-0000-7000-8000-0000000000a1","name":"Vera Verwaltung"}],"notes":null,"warnings":[],"conflicts":[],"version":1}
    """

    @Test("Eintrag lesen: ganztags bzw. mit Uhrzeit, Bezeichnung mit Kürzel")
    func slot() throws {
        var slot = try JSONCoding.decoder.decode(InternalSlot.self, from: Data(Self.slotJSON.utf8))
        #expect(slot.label == "VERW Verwaltung")
        #expect(slot.timeText == "ganztags")
        #expect(slot.contains(Self.vera))
        slot.startTime = "08:00:00"
        slot.endTime = "12:30:00"
        #expect(slot.timeText == "08:00 bis 12:30")
    }

    @Test("Tagesbesetzung: Person auf VERW gilt als eingeteilt, bleibt in der Liste und gibt einen Hinweis bei einer Baustelle")
    func staffing() throws {
        let json = """
        {"day":"2026-12-09","holiday":null,"overview":{"assignments":[],"absent":[],"free":[],"internal":[\(Self.slotJSON)]}}
        """
        let wire = try JSONCoding.decoder.decode(TodayPlanWire.self, from: Data(json.utf8))
        let day = try #require(wire.staffingDay)
        #expect(day.internalSlots.count == 1)
        #expect(DailyStaffing.people(day).map(\.name) == ["Vera Verwaltung"])
        let status = DailyStaffing.status(of: Self.vera, in: day)
        #expect(status.kind == .assigned)
        #expect(status.text == "Eingeteilt: VERW")
        let vera = StaffingDay.Person(id: Self.vera, name: "Vera Verwaltung")
        #expect(StaffingQuickPlan.hints(for: [vera], bauakteId: UUID(), in: day) == ["Vera Verwaltung ist für VERW eingeplant (ganztags)."])
        #expect(StaffingQuickPlan.hints(for: [vera], bauakteId: nil, areaId: Self.verw, in: day).isEmpty)
        // Gespeicherter Stand (Offline) behält die Einträge; ältere Stände ohne Feld lesen sich weiter.
        let stored = try JSONCoding.decoder.decode(StaffingDay.self, from: JSONCoding.encoder.encode(day))
        #expect(stored == day)
        let old = try JSONCoding.decoder.decode(StaffingDay.self, from: Data(#"{"day":"2026-12-09","jobs":[],"absent":[],"free":[]}"#.utf8))
        #expect(old.internalSlots.isEmpty)
    }

    @Test("Meine Planung: eigene interne Einträge je Tag; ältere Server ohne Feld")
    func mine() throws {
        let json = """
        {"from":"2026-12-09","to":"2026-12-15","assignments":[],"internal":[\(Self.slotJSON)]}
        """
        let range = try JSONCoding.decoder.decode(PlanningRange.self, from: Data(json.utf8))
        let snapshot = MyPlanning.Snapshot(range: range, loadedAt: .now, isCurrent: true)
        #expect(snapshot.internalSlots(on: "2026-12-09").map(\.areaCode) == ["VERW"])
        #expect(snapshot.internalSlots(on: "2026-12-10").isEmpty)
        let old = try JSONCoding.decoder.decode(PlanningRange.self, from: Data(#"{"from":"2026-12-09","to":"2026-12-15","assignments":[]}"#.utf8))
        #expect(old.internalSlots == nil)
        #expect(StaffingQuickPlan.internalConfirmation(people: [StaffingDay.Person(id: Self.vera, name: "Vera Verwaltung")], area: "VERW", days: 3)
                == "V.\u{00A0}Verwaltung für 3 Tage auf VERW eingeplant")
    }
}
