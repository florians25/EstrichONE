import Foundation
import Testing
@testable import EstrichCore

@Suite("Baustellenbedingungen")
struct SiteConditionsTests {
    private func texts(_ project: BauakteProject, lists: ValueLists? = nil) -> [String] {
        SiteConditions.lines(project, lists: lists).map { "\($0.label): \($0.value)" }
    }

    @Test("Alle Angaben in fester Reihenfolge wie Server und Web")
    func allLines() {
        var project = BauakteProject()
        project.buildingAccess = " Schlüssel beim Nachbarn "
        project.semiTrailerAccess = false
        project.semiTrailerNote = "Zufahrt nur bis 7,5 t"
        project.mixingSite = "Hofeinfahrt links"
        project.waterOnSite = true
        project.waterOnSiteLocation = "Außenhahn Garage"
        project.powerOnSite = true
        project.powerOnSiteLocation = "Baustromverteiler Einfahrt"
        project.residualSand = "bigPack"
        project.desiredDate = "2027-03-15"
        #expect(texts(project) == [
            "Zugang zum Gebäude: Schlüssel beim Nachbarn", "Anlieferung: Kein Sattelzug, Zufahrt nur bis 7,5 t", "Mischplatz: Hofeinfahrt links",
            "Wasser vor Ort: Ja, Außenhahn Garage", "Strom vor Ort: Ja, Baustromverteiler Einfahrt", "Restsand: BigPack",
        ])
        #expect(SiteConditions.desiredDateText(project) == "15.03.2027")
        #expect(SiteConditions.lines(project).filter { SiteConditions.crewKeys.contains($0.key) }.map(\.label)
            == ["Zugang zum Gebäude", "Wasser vor Ort", "Strom vor Ort", "Restsand"])
    }

    @Test("Übersicht der Bauakte zeigt alle Bedingungen, fehlende als „Nicht erfasst“")
    func allLinesWithMissing() {
        var project = BauakteProject()
        #expect(SiteConditions.allLines(project).map(\.key) == SiteCondition.Key.allCases)
        #expect(SiteConditions.allLines(project).allSatisfy { $0.value == SiteConditions.notRecorded })
        project.waterOnSite = true
        project.waterOnSiteLocation = "Außenhahn Garage"
        #expect(SiteConditions.allLines(project).map(\.value) == [
            "Nicht erfasst", "Nicht erfasst", "Nicht erfasst", "Ja, Außenhahn Garage", "Nicht erfasst", "Nicht erfasst"
        ])
    }

    @Test("Werteliste, Fotos ohne Text und „nicht erfasst“ nur, wenn sonst etwas erfasst ist")
    func missingAndLists() {
        var project = BauakteProject()
        project.semiTrailerAccess = true
        project.mixingSitePhotoIds = [UUID(), UUID()]
        project.residualSand = "silo"
        let lists = ValueLists([ValueListItem(list: "residualSand", key: "silo", label: "Silo")])
        #expect(texts(project, lists: lists) == [
            "Anlieferung: Sattelzug möglich", "Mischplatz: 2 Fotos", "Wasser vor Ort: Nicht erfasst", "Strom vor Ort: Nicht erfasst", "Restsand: Silo",
        ])

        var power = BauakteProject()
        power.powerOnSite = false
        #expect(texts(power) == ["Wasser vor Ort: Nicht erfasst", "Strom vor Ort: Nein"])

        var empty = BauakteProject()
        empty.screedType = .ct
        #expect(texts(empty).isEmpty)
        #expect(SiteConditions.desiredDateText(empty) == nil)
    }
}
