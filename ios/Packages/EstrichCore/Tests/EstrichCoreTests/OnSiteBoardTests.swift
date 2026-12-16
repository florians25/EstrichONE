import Foundation
import Testing
@testable import EstrichCore

@Suite("Bauakte vor Ort: Knöpfe, Aufgaben und Mängel, Spalten")
struct OnSiteBoardTests {
    @Test("Schnellaktionen: Route, Anrufen, Tagesbericht; fehlende ausgeblendet; ohne Zeiterfassung; alte Vermerke sind kein Tagesbericht")
    func steps() {
        let all = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", hasRoute: true, callNames: ["Max Muster"]))
        #expect(all.map(\.kind) == [.route, .call, .report])
        #expect(all.map(\.title) == ["Route starten", "Ansprechpartner anrufen", "Tagesbericht"])
        #expect(all[1].detail == "Max Muster")
        #expect(all[2].state == .open)
        #expect(all.allSatisfy { !$0.detail.contains("Uhr") })

        let several = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", hasRoute: true, callNames: ["Max Muster", "Erika Beispiel"]))
        #expect(several[1].detail == "2 Kontakte zur Auswahl")

        // Ohne Adresse und ohne Telefonnummer: nur der Tagesbericht.
        #expect(OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15")).map(\.kind) == [.report])

        let visitOnly = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", todayDiaryTexts: ["Angekommen um 07:42 Uhr."]))
        #expect(visitOnly[0].state == .open)

        let done = OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", todayDiaryTexts: ["Estrich im EG eingebracht."]))
        #expect(done[0].state == .done)
        #expect(done[0].detail == "Heute erfasst")

        #expect(OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", hasRoute: true, diaryOn: false)).map(\.kind) == [.route])
        #expect(OnSiteBoard.steps(OnSiteBoard.Input(today: "2026-12-15", hasRoute: true, callNames: ["Max Muster"], viewOnly: true)).map(\.kind) == [.route, .call])
    }

    @Test("Zur Bearbeitung: nur Aufgaben und Mängel, Mängel zuerst nach Fälligkeit, keine Ablaufschritte")
    func todos() {
        let input = OnSiteBoard.Input(
            today: "2026-12-15", todayDiaryTexts: [],
            openWork: [OnSiteBoard.WorkPoint(id: "a", title: "Randstreifen kürzen", isDefect: false, dueDate: "2026-12-20"),
                       OnSiteBoard.WorkPoint(id: "b", title: "Riss im Flur", isDefect: true, dueDate: "2026-12-10"),
                       OnSiteBoard.WorkPoint(id: "c", title: "Fenster abkleben", isDefect: false, dueDate: "2026-12-14"),
                       OnSiteBoard.WorkPoint(id: "d", title: "", isDefect: false)])
        let todos = OnSiteBoard.todos(input)
        #expect(todos.map(\.id) == ["b", "c", "a", "d"])
        #expect(todos[0].status == "Mangel, überfällig seit 10.12.")
        #expect(todos[0].state == .attention)
        #expect(todos[1].status == "Aufgabe, überfällig seit 14.12.")
        #expect(todos[1].state == .attention)
        #expect(todos[2].status == "Aufgabe, fällig am 20.12.")
        #expect(todos[2].state == .open)
        #expect(todos[3].title == "Aufgabe")
        #expect(todos[3].status == "Aufgabe")

        #expect(OnSiteBoard.todos(OnSiteBoard.Input(today: "2026-12-15")).isEmpty)
        #expect(OnSiteBoard.todos(OnSiteBoard.Input(today: "2026-12-15", tasksOn: false, openWork: input.openWork)).isEmpty)
        #expect(OnSiteBoard.todos(OnSiteBoard.Input(today: "2026-12-15", openWork: input.openWork, viewOnly: true)).isEmpty)
    }

    @Test("Spalte Zur Information: Reihenfolge und Aufteilung in zwei Spalten")
    func columns() {
        #expect(OnSiteBoard.infoBlocks(hasSiteContact: false, hasHints: false, hasKeyFacts: false, hasToday: false, hasOpenTasks: false) == [.address])
        let all = OnSiteBoard.infoBlocks(hasSiteContact: true, hasHints: true, hasKeyFacts: true, hasToday: true, hasOpenTasks: true)
        #expect(all == [.address, .keyFacts, .siteContact, .hints, .today, .openTasks])
        let split = OnSiteBoard.infoColumns(all)
        #expect(split.place == [.address, .siteContact, .today])
        #expect(split.site == [.keyFacts, .hints, .openTasks])
        #expect(OnSiteBoard.infoColumns([.address]).site.isEmpty)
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
