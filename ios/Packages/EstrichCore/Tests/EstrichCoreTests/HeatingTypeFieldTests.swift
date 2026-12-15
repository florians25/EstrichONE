import Foundation
import Testing
@testable import EstrichCore

@Suite("Art der Fußbodenheizung")
struct HeatingTypeFieldTests {
    private static func schema() throws -> FormSchema {
        let json = try JSONCoding.decoder.decode(JSONValue.self, from: Data("""
            {"key":"bauakte","version":8,"groups":[{"key":"estrich","label":"Estrich","fields":[
              {"key":"underfloorHeating","label":"Fußbodenheizung","type":"boolean","path":"project.underfloorHeating"},
              {"key":"heatingType","label":"Art der Fußbodenheizung","type":"select","list":"heatingType","path":"project.heatingType","showIf":"underfloorHeating"},
              {"key":"waterOnSite","label":"Wasser vor Ort","type":"boolean","path":"project.waterOnSite"},
              {"key":"waterOnSiteLocation","label":"Ort Wasseranschluss","type":"text","path":"project.waterOnSiteLocation","showIf":"waterOnSite"}]}]}
            """.utf8))
        return try #require(FormSchema(json))
    }

    @Test("Nur bei Fußbodenheizung „ja“ sichtbar; bei „nein“ bleibt die Art gespeichert, der Ort des Wasseranschlusses nicht")
    func showIf() throws {
        let schema = try Self.schema()
        let type = try #require(schema.fields.first { $0.key == "heatingType" })
        #expect(schema.fields.prefix(2).map(\.key) == ["underfloorHeating", "heatingType"])
        #expect(!schema.isShown(type, in: [:]))
        #expect(!schema.isShown(type, in: ["underfloorHeating": .bool(false)]))
        #expect(schema.isShown(type, in: ["underfloorHeating": .bool(true)]))
        let cleaned = schema.clearingHidden(["underfloorHeating": .bool(false), "heatingType": .string("water"),
                                             "waterOnSite": .bool(false), "waterOnSiteLocation": .string("Außenhahn")])
        #expect(cleaned["heatingType"] == JSONValue.string("water"))
        #expect(cleaned["waterOnSiteLocation"] == JSONValue.null)
    }
}
