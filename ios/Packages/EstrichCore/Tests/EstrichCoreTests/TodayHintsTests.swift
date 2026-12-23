import Foundation
import Testing
@testable import EstrichCore

@Suite("Heute: Hinweise und Begrüßung")
struct TodayHintsTests {
    @Test("Offene Mängel zuerst, dann Wartendes, dann Aufgaben und Benachrichtigungen")
    func order() {
        let hints = TodayHints.make(TodayHintInput(openTasks: 5, openDefects: 2, pendingApprovals: 1, timesheetsWaiting: 3, timesheetsPiecework: true,
                                                   openMaterial: 4, materialSite: "EFH Beispiel", unreadMessages: 7))
        #expect(hints.map(\.kind) == [.tasks, .approvals, .timesheets, .material, .messages])
        #expect(hints[0].tone == .critical)
        #expect(hints[0].detail == "davon 2 offene Mängel")
        #expect(hints[0].value == "5")
        #expect(hints[1].detail == "1 Antrag wartet auf Sie")
        #expect(hints[2].detail == "Zur Akkordpflege übergeben")
        #expect(hints[3].detail == "EFH Beispiel: 4 Positionen offen")
        #expect(hints[4].detail == "7 neue Benachrichtigungen")

        let calm = TodayHints.make(TodayHintInput(openTasks: 2, pendingApprovals: 2, timesheetsWaiting: 1))
        #expect(calm.map(\.kind) == [.approvals, .timesheets, .tasks])
        #expect(calm[1].detail == "Akkord gepflegt, bitte abschließen")
        #expect(calm[2].detail == nil)
    }

    @Test("Ohne Aufgabenmodul keine Aufgabenzeile; nichts geladen: Zahl leer; alles erledigt")
    func empty() {
        #expect(TodayHints.make(TodayHintInput(showsTasks: false)).isEmpty)
        #expect(TodayHints.make(TodayHintInput(tasksLoaded: false)).first?.value == "")
        #expect(TodayHints.make(TodayHintInput(tasksLoaded: false)).first?.detail == nil)
        #expect(TodayHints.make(TodayHintInput()).first?.detail == "Alles erledigt")
        #expect(TodayHints.make(TodayHintInput(openMaterial: 1)).last?.detail == "1 Position offen")
    }

    @Test("Wartende Stundenzettel je Rolle und Abschnitte der Monatsübersicht")
    func timesheets() {
        func item(_ status: TimesheetStatus?) -> TimesheetListItem {
            TimesheetListItem(employeeId: UUID(), employeeName: "Beispiel", timesheetId: status == nil ? nil : UUID(), status: status, statusText: "")
        }
        let items = [item(.draft), item(.piecework), item(.piecework), item(.pieceworkDone), item(.closed), item(nil)]
        #expect(TodayHints.waitingTimesheets(items, pieceworkOnly: true) == 2)
        #expect(TodayHints.waitingTimesheets(items, pieceworkOnly: false) == 1)
        #expect(TimesheetEditing.sections(items, pieceworkFirst: true).map(\.status) == [.piecework, .pieceworkDone, .draft, .closed, nil])
        #expect(TimesheetEditing.sections(items, pieceworkFirst: false).map(\.status) == [.pieceworkDone, .draft, .piecework, .closed, nil])
        #expect(TimesheetEditing.sections(items, pieceworkFirst: false).last?.title == "Ohne Stundenzettel")
        #expect(TimesheetEditing.sections([item(.closed)], pieceworkFirst: false).count == 1)
    }

    @Test("Begrüßung nach Tageszeit mit Vornamen")
    func greeting() {
        #expect(TodayHints.greeting(name: "Markus Huber", hour: 7).salutation == "Guten Morgen,")
        #expect(TodayHints.greeting(name: "Markus Huber", hour: 7).name == "M.\u{00A0}Huber")
        #expect(TodayHints.greeting(name: "Markus Huber", hour: 13).salutation == "Guten Tag,")
        #expect(TodayHints.greeting(name: "Markus Huber", hour: 13).name == "M.\u{00A0}Huber")
        #expect(TodayHints.greeting(name: "Markus Huber", hour: 19).salutation == "Guten Abend,")
        #expect(TodayHints.greeting(name: "Markus Huber", hour: 19).name == "M.\u{00A0}Huber")
        #expect(TodayHints.greeting(name: "", hour: 9).salutation == "Guten Morgen")
        #expect(TodayHints.greeting(name: "", hour: 9).name == nil)
    }
}
