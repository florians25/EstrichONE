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

    @Test("Hinweise und Zugang getrennt von den Baustellenbedingungen, nichts doppelt")
    func conditionPoints() {
        let notes = "- Schlüssel beim Nachbarn\n\nSchlüssel beim Nachbarn\n• Pumpe vor der Garage"
        let notePoints = OnSiteBoard.siteNotePoints(notes)
        #expect(notePoints.map(\.text) == ["Schlüssel beim Nachbarn", "Pumpe vor der Garage"])
        #expect(notePoints.allSatisfy { $0.label == nil && !$0.missing })
        #expect(OnSiteBoard.siteNotePoints(nil).isEmpty)

        let lines = [SiteCondition(key: .buildingAccess, label: "Zugang zum Gebäude", value: "Über den Hof"),
                     SiteCondition(key: .delivery, label: "Anlieferung", value: "Pumpe vor der Garage"),
                     SiteCondition(key: .water, label: "Wasser vor Ort", value: SiteConditions.notRecorded)]
        let points = OnSiteBoard.conditionPoints(lines: lines, siteNotes: notes)
        // Die Anlieferung steht wörtlich schon unter Hinweise und Zugang und entfällt hier.
        #expect(points.map(\.text) == ["Über den Hof", "Nicht erfasst"])
        #expect(points.map(\.label) == ["Zugang zum Gebäude", "Wasser vor Ort"])
        #expect(points.map(\.missing) == [false, true])
        #expect(OnSiteBoard.conditionPoints(lines: lines).count == 3)
        #expect(Set((notePoints + points).map(\.id)).count == notePoints.count + points.count)
        #expect(OnSiteBoard.conditionPoints(lines: []).isEmpty)
    }

    @Test("Baustellenbedingungen: Kernaussage und Zusatz getrennt")
    func conditionParts() {
        var project = BauakteProject()
        project.buildingAccess = "Über den Hof"
        project.semiTrailerAccess = true
        project.semiTrailerNote = "Kein 40-Tonner"
        project.waterOnSite = true
        project.waterOnSiteLocation = "Unter dem Carport"
        project.powerOnSite = false
        project.residualSand = "bigPack"
        let rows = OnSiteBoard.conditionPoints(lines: SiteConditions.lines(project))
        #expect(rows.map(\.id) == ["buildingAccess", "delivery", "water", "power", "residualSand"])
        #expect(rows[0].status == nil && rows[0].text == "Über den Hof")
        #expect(rows[1].status == "Sattelzug möglich" && rows[1].note == "Kein 40-Tonner")
        #expect(rows[2...3].map(\.status) == ["Ja", "Nein"])
        #expect(rows[2...3].map(\.note) == ["Unter dem Carport", nil])
        #expect(rows[2...3].map(\.available) == [true, false])
    }
}
