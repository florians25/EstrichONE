import Foundation
import Testing
@testable import EstrichCore

@Suite("Baustellenbedingungen, Wunschtermin und Schritte der Anlage")
struct SiteConditionsTests {
    private static func schema() throws -> FormSchema {
        let json = try JSONCoding.decoder.decode(JSONValue.self, from: Data("""
            {"key":"bauakte","version":5,"groups":[
             {"key":"bauvorhaben","label":"Bauvorhaben","fields":[
              {"key":"objectType","label":"Objektart","type":"select","list":"objectType","path":"project.objectType","builtin":true},
              {"key":"desiredDate","label":"Wunschtermin","type":"date","path":"project.desiredDate","builtin":true},
              {"key":"plannedStart","label":"Ausführung von","type":"date","path":"plannedStart","builtin":true},
              {"key":"plannedEnd","label":"Ausführung bis","type":"date","path":"plannedEnd","builtin":true},
              {"key":"priority","label":"Priorität","type":"select","list":"priority","path":"project.priority","builtin":true}]},
             {"key":"baustelle","label":"Baustelle","fields":[
              {"key":"buildingAccess","label":"Zugang zum Gebäude","type":"text","path":"project.buildingAccess","builtin":true},
              {"key":"mixingSite","label":"Mischplatz","type":"text","path":"project.mixingSite","builtin":true,"photos":true},
              {"key":"waterOnSite","label":"Wasser vor Ort","type":"boolean","path":"project.waterOnSite","builtin":true},
              {"key":"waterOnSiteLocation","label":"Ort Wasseranschluss","type":"text","path":"project.waterOnSiteLocation","builtin":true,"showIf":"waterOnSite"},
              {"key":"residualSand","label":"Restsand","type":"select","list":"residualSand","path":"project.residualSand","builtin":true}]},
             {"key":"eigene","label":"Eigene Felder","fields":[
              {"key":"kran","label":"Kranstellplatz","type":"text","path":"project.custom.kran"},
              {"key":"anfahrt","label":"Anfahrt","type":"textarea","path":"project.custom.anfahrt"}]}]}
            """.utf8))
        return try #require(FormSchema(json))
    }

    @Test("Ort des Wasseranschlusses nur bei „ja“; bei „nein“ geleert")
    func showIf() throws {
        let schema = try Self.schema()
        let location = try #require(schema.fields.first { $0.key == "waterOnSiteLocation" })
        #expect(location.showIf == "waterOnSite")
        #expect(!schema.isShown(location, in: [:]))
        #expect(schema.isShown(location, in: ["waterOnSite": .bool(true)]))
        let cleared = schema.clearingHidden(["waterOnSite": .bool(false), "waterOnSiteLocation": .string("Außenhahn")])
        #expect(cleared["waterOnSiteLocation"] == .null)
        let kept = schema.clearingHidden(["waterOnSite": .bool(true), "waterOnSiteLocation": .string("Außenhahn")])
        #expect(kept["waterOnSiteLocation"] == .string("Außenhahn"))
    }

    @Test("Schritte der Anlage: Objekt, Bedingungen, Termine ohne Ausführung von/bis, Freitexte zuletzt")
    func creationParts() throws {
        let parts = try Self.schema().creationParts
        #expect(parts.object.map(\.key) == ["bauvorhaben", "eigene"])
        #expect(parts.object.flatMap(\.fields).map(\.key) == ["objectType", "kran"])
        #expect(parts.conditions.map(\.key) == ["buildingAccess", "mixingSite", "waterOnSite", "waterOnSiteLocation", "residualSand"])
        #expect(parts.schedule.map(\.key) == ["desiredDate", "priority"])
        #expect(parts.texts.map(\.key) == ["anfahrt"])
    }

    @Test("Fotos zum Mischplatz unter mixingSitePhotoIds")
    func photoKey() throws {
        let schema = try Self.schema()
        #expect(schema.fields.first { $0.key == "mixingSite" }?.photoKey == "mixingSitePhotoIds")
        #expect(schema.fields.first { $0.key == "buildingAccess" }?.photoKey == nil)
    }

    @Test("Typisiertes Modell behält die neuen Angaben (Sync ohne Schema)")
    func typedProject() throws {
        let photo = UUID()
        let project = BauakteProject(.object([
            "desiredDate": .string("2027-03-15"), "buildingAccess": .string("Über die Garage"), "mixingSite": .string("Hofeinfahrt"),
            "mixingSitePhotoIds": .array([.string(photo.uuidString.lowercased())]), "semiTrailerAccess": .bool(false),
            "waterOnSite": .bool(false), "waterOnSiteLocation": .string("alt"), "powerOnSite": .bool(true),
            "powerOnSiteLocation": .string("Baustromverteiler"), "residualSand": .string("bigPack"),
        ]))
        #expect(project.desiredDate == "2027-03-15")
        #expect(project.mixingSitePhotoIds == [photo])
        let json = project.json
        #expect(json["buildingAccess"]?.string == "Über die Garage")
        #expect(json["semiTrailerAccess"]?.bool == false)
        #expect(json["waterOnSiteLocation"] == .null)
        #expect(json["powerOnSiteLocation"]?.string == "Baustromverteiler")
        #expect(json["residualSand"]?.string == "bigPack")
        #expect(json["mixingSitePhotoIds"]?.array?.count == 1)
    }
}
