import Foundation
import Testing
@testable import EstrichCore

@Suite("Hilfen beim Anlegen einer Baustelle")
struct SiteSetupTests {
    private static let schema = FormSchema(key: "bauakte", version: 1, groups: [
        FormSchema.Group(key: "estrich", label: "Estrich", fields: [
            field("totalArea", .number), field("desiredDate", .date), field("projectType", .select), field("screedType", .select), field("baseLeveling", .select),
            field("construction", .select), field("nominalThicknessMm", .integer), field("strengthClass", .select), field("underfloorHeating", .boolean),
            field("heatingType", .select), field("insulation", .text), field("insulationThicknessMm", .integer),
        ]),
    ])
    private static let lists = ValueLists([
        ValueListItem(list: "screedType", key: "ct", label: "Zementestrich (CT)", short: "CT", sortOrder: 0),
        ValueListItem(list: "screedType", key: "caf", label: "Calciumsulfat-Fließestrich (CAF)", short: "CAF", sortOrder: 1),
        ValueListItem(list: "baseLeveling", key: "cement", label: "Zementärer Ausgleich", sortOrder: 2),
        ValueListItem(list: "construction", key: "heated", label: "Heizestrich", sortOrder: 3),
        ValueListItem(list: "construction", key: "floating", label: "Schwimmend", sortOrder: 4),
        ValueListItem(list: "strengthClass", key: "C25-F4", label: "C25-F4", sortOrder: 5),
        ValueListItem(list: "strengthClass", key: "C30-F5", label: "C30-F5", sortOrder: 6),
        ValueListItem(list: "heatingType", key: "water", label: "Warmwasser", sortOrder: 7),
        ValueListItem(list: "insulation", key: "eps", label: "EPS 035 DEO", sortOrder: 8),
    ])

    private static func field(_ key: String, _ type: FormSchema.FieldType) -> FormSchema.Field {
        FormSchema.Field(key: key, label: key, type: type, list: type == .select ? key : nil, path: "project.\(key)")
    }

    @Test("Menge und Materialvorschlag")
    func materials() {
        var project: [String: JSONValue] = ["totalArea": .number(142.5), "nominalThicknessMm": 65, "screedType": "ct", "underfloorHeating": true, "construction": "heated",
                                            "insulation": "EPS 035 DEO", "insulationThicknessMm": 40]
        #expect(SiteSetup.volumeText(project) == "Ungefähr 9,3 m³ Estrich")
        let lines = SiteSetup.materials(project, lists: Self.lists, neededBy: "2027-01-11")
        #expect(lines.map(\.description) == ["Estrichsand", "Zement", "EPS 035 DEO, 40 mm", "Randdämmstreifen", "PE-Folie", "Estrichzusatz für Heizestrich", "Fugenprofil"])
        #expect(lines.map(\.quantity) == [16.5, 112, 150, 143, 157, 1, 4])
        #expect(lines.allSatisfy { $0.draft && $0.neededBy == "2027-01-11" })
        project["screedType"] = "caf"
        #expect(SiteSetup.materials(project, lists: Self.lists).first?.description == "Calciumsulfat-Fließestrich (CAF)")
        #expect(SiteSetup.materials([:], lists: Self.lists).isEmpty && SiteSetup.volumeText(["totalArea": 10]) == nil)
    }

    @Test("Übersicht: Aufbau und Fläche in einem Satz")
    func summary() {
        let project: [String: JSONValue] = ["totalArea": .number(142.5), "nominalThicknessMm": 65, "screedType": "ct", "strengthClass": "C25-F4", "floors": "EG, OG", "underfloorHeating": true]
        #expect(SiteSetup.buildUpText(project, lists: Self.lists) == "Heizestrich CT-C25-F4, 65 mm")
        #expect(SiteSetup.areaText(project) == "142,5 m², EG und OG")
        #expect(SiteSetup.areaText(["floors": "KG, EG, OG"]) == "KG, EG und OG")
        #expect(SiteSetup.buildUpText([:], lists: Self.lists) == nil && SiteSetup.areaText([:]) == nil)
        #expect(SiteSetup.buildUpText(["baseLeveling": "cement"], lists: Self.lists) == "Zementärer Ausgleich")
        #expect(SiteSetup.buildUpText(["strengthClass": "CA-C25-F4", "screedType": "caf", "construction": "heated"], lists: Self.lists) == "Heizestrich CA-C25-F4")
    }

    @Test("Ähnliche Baustelle: Aufbau ja, Termine, Fläche und Ortsangaben nein")
    func copied() {
        let source: [String: JSONValue] = ["screedType": "ct", "totalArea": 100, "desiredDate": "2026-01-01", "buildingAccess": "Hof", "mixingSitePhotoIds": .array(["x"]),
                                           "custom": .object(["fliesen": true])]
        #expect(Set(SiteSetup.copied(from: source).keys) == ["screedType", "custom"])
    }

    @Test("Freie Kolonne: die eigene zuerst, nur besetzte ohne Einsatz")
    func freeCrew() throws {
        let plan = try JSONCoding.decoder.decode(DayPlan.self, from: Data("""
            {"day":"2027-01-11","crews":[
             {"id":"01a00000-0000-7000-8000-0000000000c1","name":"A","members":[{"id":"01a00000-0000-7000-8000-0000000000d1","name":"X","absenceNote":"Urlaub"}],"stops":[]},
             {"id":"01a00000-0000-7000-8000-0000000000c2","name":"B","members":[{"id":"01a00000-0000-7000-8000-0000000000d2","name":"Y"}],"stops":[]},
             {"id":"01a00000-0000-7000-8000-0000000000c3","name":"C","isMine":true,"members":[{"id":"01a00000-0000-7000-8000-0000000000d3","name":"Z"}],"stops":[]}]}
            """.utf8))
        #expect(SiteSetup.freeCrew(in: plan)?.name == "C")
        let busy = try JSONCoding.decoder.decode(DayPlan.self, from: Data(#"{"day":"2027-01-11"}"#.utf8))
        #expect(SiteSetup.freeCrew(in: busy) == nil)
    }

    @Test("Anlieferung: Auswahl und eigener Hinweis")
    func delivery() {
        let rigid = SiteDelivery.rigid.set(in: ["semiTrailerNote": "Zufahrt eng"])
        #expect(rigid["semiTrailerAccess"] == .bool(false) && rigid["semiTrailerNote"] == .string("Nur Solofahrzeug, Zufahrt eng"))
        #expect(SiteDelivery(rigid) == .rigid)
        let van = SiteDelivery.van.set(in: rigid)
        #expect(van["semiTrailerNote"] == .string("Nur Transporter, Zufahrt eng") && SiteDelivery(van) == .van)
        #expect(SiteDelivery.semiTrailer.set(in: van)["semiTrailerNote"] == .string("Zufahrt eng"))
        #expect(SiteDelivery([:]) == nil)
    }

    @Test("Anfrage: Fläche, Estrichart nach Bezeichnung und Wunschtermin in die Felder der Bauakte")
    func inquiry() throws {
        let inquiry = try JSONCoding.decoder.decode(Inquiry.self, from: Data("""
            {"id":"01a00000-0000-7000-8000-0000000000e1","source":"web","inquiryStatus":"open","calledAt":"2027-01-02T08:00:00Z",
             "areaSquareMeters":120,"screedType":"zementestrich (ct)","desiredStart":"2027-03-01","awaitingReply":false}
            """.utf8))
        let project = SiteSetup.project(from: inquiry, schema: Self.schema, lists: Self.lists)
        #expect(project == ["totalArea": 120, "screedType": "ct", "desiredDate": "2027-03-01"])
    }
}
