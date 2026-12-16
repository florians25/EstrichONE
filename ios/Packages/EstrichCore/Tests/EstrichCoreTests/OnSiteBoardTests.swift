import Foundation
import Testing
@testable import EstrichCore

@Suite("Bauakte vor Ort: Arbeitsschritte, offene Punkte, Spalten")
struct OnSiteBoardTests {
    @Test("Knöpfe oben: Status, Tagesbericht, Abschluss ohne Uhrzeit; alte Vermerke zu Ankunft und Abschluss sind kein Tagesbericht")
    func steps() {
        let open = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", statusTitle: "In Ausführung"))
        #expect(open.map(\.kind) == [.status, .report, .finish])
        #expect(open.allSatisfy { $0.state == .open })
        #expect(open.map(\.title) == ["Status", "Tagesbericht", "Einsatz abschließen"])
        #expect(open[0].detail == "In Ausführung")

        let visitOnly = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", todayDiaryTexts: ["Angekommen um 07:42 Uhr."]))
        #expect(visitOnly[1].state == .open)

        let done = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", statusTitle: "Trocknung", finished: true,
                                                       todayDiaryTexts: ["Estrich im EG eingebracht."]))
        #expect(done[1].state == .done)
        #expect(done[2].state == .done)
        #expect(done[2].detail == "Heute abgeschlossen")
        #expect(done.allSatisfy { !$0.detail.contains("Uhr") })

        let noDiary = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", diaryOn: false))
        #expect(noDiary.map(\.kind) == [.status, .finish])

        let viewOnly = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", statusTitle: "Geplant", viewOnly: true))
        #expect(viewOnly.map(\.kind) == [.status])
    }

    @Test("Zur Bearbeitung: Offenes zuerst, Mängel vor Aufgaben nach Fälligkeit, Erledigtes am Ende")
    func todos() {
        let input = OnSiteBoard.Input(
            today: "2026-12-15", todayDiaryTexts: ["Estrich eingebracht."], stage: .drying, initialInspection: .open,
            acceptances: 0, measurements: 0,
            openWork: [OnSiteBoard.WorkPoint(id: "a", title: "Randstreifen kürzen", isDefect: false, dueDate: "2026-12-20"),
                       OnSiteBoard.WorkPoint(id: "b", title: "Riss im Flur", isDefect: true, dueDate: "2026-12-10"),
                       OnSiteBoard.WorkPoint(id: "c", title: "Fenster abkleben", isDefect: false, dueDate: "2026-12-16")])
        let todos = OnSiteBoard.todos(input)
        #expect(todos.map(\.id) == ["initialInspection", "measurement", "acceptance", "work-b", "work-c", "work-a", "report"])
        #expect(todos[0].state == .attention)
        #expect(todos[3].status == "Mangel, überfällig seit 10.12.")
        #expect(todos[3].state == .attention)
        #expect(todos[4].status == "Aufgabe, fällig am 16.12.")
        #expect(todos[4].state == .open)
        #expect(todos.last?.status == "Erfasst")
        #expect(OnSiteBoard.openCount(todos) == 6)
    }

    @Test("Zur Bearbeitung: Module aus, vor der Ausführung, nur ansehen")
    func todosFiltered() {
        let before = OnSiteBoard.todos(OnSiteBoard.Input(today: "2026-12-15", stage: .before, initialInspection: .planned))
        #expect(before.map(\.id) == ["report", "initialInspection"])
        #expect(before[1].state == .open)
        #expect(before[1].status == "Geplant")

        let off = OnSiteBoard.todos(OnSiteBoard.Input(today: "2026-12-15", diaryOn: false, inspectionsOn: false, acceptanceOn: false, tasksOn: false,
                                                      initialInspection: .open,
                                                      openWork: [OnSiteBoard.WorkPoint(id: "x", title: "", isDefect: true)]))
        #expect(off.isEmpty)

        let accepted = OnSiteBoard.todos(OnSiteBoard.Input(today: "2026-12-15", stage: .execution, initialInspection: .done, acceptances: 1))
        #expect(accepted.map(\.id) == ["report", "acceptance"])
        #expect(accepted[1].state == .done)

        #expect(OnSiteBoard.todos(OnSiteBoard.Input(today: "2026-12-15", viewOnly: true)).isEmpty)
    }

    @Test("Spalte Zur Information und Kacheln Dokumentieren")
    func columns() {
        #expect(OnSiteBoard.infoBlocks(hasSiteContact: false, hasHints: false, hasKeyFacts: false, hasToday: false, hasOpenTasks: false) == [.address])
        #expect(OnSiteBoard.infoBlocks(hasSiteContact: true, hasHints: true, hasKeyFacts: true, hasToday: true, hasOpenTasks: true)
            == [.address, .keyFacts, .siteContact, .hints, .today, .openTasks])
        let all = OnSiteBoard.infoBlocks(hasSiteContact: true, hasHints: true, hasKeyFacts: true, hasToday: true, hasOpenTasks: true)
        let split = OnSiteBoard.infoColumns(all)
        #expect(split.place == [.address, .siteContact, .today])
        #expect(split.site == [.keyFacts, .hints, .openTasks])
        #expect(OnSiteBoard.infoColumns([.address]).site.isEmpty)
        #expect(OnSiteBoard.tiles(acceptanceOn: true, chatOn: true, viewOnly: false) == [.photo, .video, .note, .signature, .document, .chat])
        #expect(OnSiteBoard.tiles(acceptanceOn: false, chatOn: false, viewOnly: false) == [.photo, .video, .note, .document])
        #expect(OnSiteBoard.tiles(acceptanceOn: true, chatOn: true, viewOnly: true) == [.chat])
    }

    @Test("Zusätzlich erfasst: nur heute, neueste zuerst, begrenzt")
    func captured() {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        let now = calendar.date(from: DateComponents(year: 2026, month: 12, day: 15, hour: 12))!
        let items = [
            OnSiteBoard.Captured(id: "1", kind: .photo, title: "Foto", date: now.addingTimeInterval(-3600)),
            OnSiteBoard.Captured(id: "2", kind: .note, title: "Notiz", date: now.addingTimeInterval(-60)),
            OnSiteBoard.Captured(id: "3", kind: .document, title: "Lieferschein", date: now.addingTimeInterval(-86_400)),
        ]
        let today = OnSiteBoard.capturedToday(items, now: now, calendar: calendar)
        #expect(today.map(\.id) == ["2", "1"])
        #expect(OnSiteBoard.capturedToday(items, now: now, calendar: calendar, limit: 1).map(\.id) == ["2"])
    }
}
