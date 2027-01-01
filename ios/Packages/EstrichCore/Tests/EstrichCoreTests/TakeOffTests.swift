import Foundation
import Testing
@testable import EstrichCore

@Suite("Digitales Aufmaß")
struct TakeOffTests {
    @Test("Länge und Breite werden zum Rechenansatz und wieder zurück")
    func size() {
        var input = TakeOffLineInput(kind: .area)
        #expect(input.mode == .size)
        #expect(input.missing != nil)
        input.length = "4,20"
        #expect(input.expression.isEmpty)
        input.width = " 3.85 "
        #expect(input.missing == nil)
        #expect(input.line == TakeOffLine(kind: .area, expression: "4,20 * 3.85"))
        let again = TakeOffLineInput(input.line)
        #expect(again.mode == .size && again.length == "4,20" && again.width == "3.85")
    }

    @Test("Fertiges Maß, Rechenansatz, Stückzahl und Zuordnung einer Unterbrechung")
    func modes() {
        #expect(TakeOffLineInput(TakeOffLine(kind: .area, expression: "24,5")).mode == .total)
        #expect(TakeOffLineInput(TakeOffLine(kind: .area, expression: "(4,2 + 1) * 3")).mode == .formula)
        #expect(TakeOffLineInput(TakeOffLine(kind: .edgeStrip, count: 2, expression: "4,2 * 2")).mode == .formula)
        let pieces = TakeOffLineInput(kind: .measuringPoint)
        #expect(pieces.missing == nil && pieces.expression == "1" && pieces.modes == [.total, .formula])
        var line = TakeOffLineInput(kind: .area)
        line.kind = .interruption
        line.total = "1,2"
        line.count = "2"
        #expect(line.mode == .total)
        #expect(line.line == TakeOffLine(kind: .interruption, count: 2, expression: "1,2", target: .edgeStrip))
        #expect(line.line.formulaText == "2 mal (1,2)")
        line.count = "zwei"
        #expect(line.missing == "Bitte die Anzahl eingeben.")
    }

    @Test("Ergebniszeile: übermessen, abgezogen, unvollständig")
    func results() {
        let opening = TakeOffLine(kind: .opening, expression: "0,9 * 0,8")
        let deducted = TakeOffText.result(opening, TakeOffLineResult(quantity: 0.72, deducted: true, workingLength: 3.4))
        #expect(deducted.value == "-0,72 m²" && deducted.remark == "Abzug, Anarbeiten 3,40 m")
        let small = TakeOffText.result(opening, TakeOffLineResult(quantity: 0.08, deducted: false))
        #expect(small.value == "0,00 m²" && small.remark == "0,08 m² übermessen")
        #expect(TakeOffText.result(opening, TakeOffLineResult(problem: "Der Rechenansatz fehlt.")).isProblem)
        #expect(TakeOffText.result(TakeOffLine(kind: .step, expression: "4"), TakeOffLineResult(quantity: 4)).value == "4 Stück")
        #expect(TakeOffLineInput.thicknessPoints("62; 65 70, 0, 900") == [62, 65, 70])
    }

    @Test("Antwort des Servers lesen, sichtbar nur mit Modul und Recht")
    func decode() throws {
        let json = #"""
        {"id":"0193a1b2-0000-7000-8000-000000000001","bauakteId":"0193a1b2-0000-7000-8000-000000000002","number":1,"title":"Aufmaß 1","measuredOn":"2027-01-04",
         "basis":"site","status":"draft","note":null,"rules":{"normId":null,"standard":"ATV DIN 18353","edition":"2023-09","openingLimit":0.1,"interruptionLimit":1},
         "areas":[{"id":"0193a1b2-0000-7000-8000-000000000003","roomId":null,"floor":"EG","name":"Bad","screedType":"CT","thicknessMillimeters":65,"heated":true,
          "thicknessPoints":[62,66],"lines":[{"kind":"area","text":null,"count":1,"expression":"4*3","target":null,"perimeter":null}],"note":null}],
         "result":{"areas":[{"id":"0193a1b2-0000-7000-8000-000000000003","lines":[{"quantity":12,"deducted":null,"workingLength":null,"problem":null}],"gross":12,
          "deduction":0,"net":12,"averageThickness":64,"minThickness":62,"maxThickness":66,"volume":0.768}],"gross":12,"deduction":0,"overmeasured":0,"net":12,
          "volume":0.77,"workingLength":0,"totals":[{"kind":"edgeStrip","unit":"m","quantity":14}],"screeds":[],"hasProblems":false},
         "finalizedAt":null,"fileId":null,"version":7}
        """#
        let sheet = try JSONDecoder().decode(TakeOffSheet.self, from: Data(json.utf8))
        #expect(sheet.areas[0].title == "EG, Bad")
        #expect(sheet.areas[0].detail(sheet.result(of: sheet.areas[0].id)) == "CT, im Mittel 64 mm, Heizestrich")
        #expect(sheet.result.figures.map(\.label) == ["Fläche", "Volumen", "Abgezogen", "Übermessen", "Randdämmstreifen"])
        #expect(sheet.rules.text.hasPrefix("Gerechnet nach ATV DIN 18353:2023-09."))
        let rights: Set<String> = [TakeOffSheet.readPermission]
        #expect(!TakeOffSheet.isVisible(modules: .allOn, permissions: rights))
        #expect(TakeOffSheet.isVisible(modules: AppModules(states: ["measurements": true]), permissions: rights))
        #expect(!TakeOffSheet.isVisible(modules: AppModules(states: ["measurements": true]), permissions: []))
    }
}
