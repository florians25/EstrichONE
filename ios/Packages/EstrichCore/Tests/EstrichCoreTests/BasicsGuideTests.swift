import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
import Testing
@testable import EstrichCore

@Suite("Basisdaten erfassen (geführt)")
struct BasicsGuideTests {
    /// Schema wie ab Werk (gekürzt), erfundene Werte.
    private static func schema(keyFields: String = #"["screedType","nominalThicknessMm","totalArea","underfloorHeating","desiredDate"]"#) throws -> FormSchema {
        let json = try JSONCoding.decoder.decode(JSONValue.self, from: Data("""
            {"key":"bauakte","version":7,"keyFields":\(keyFields),"groups":[
             {"key":"bauvorhaben","label":"Bauvorhaben","fields":[
              {"key":"objectType","label":"Objektart","type":"select","list":"objectType","path":"project.objectType"},
              {"key":"totalArea","label":"Gesamtfläche","type":"number","unit":"m²","path":"project.totalArea"},
              {"key":"floors","label":"Geschosse","type":"text","path":"project.floors"},
              {"key":"plannedStart","label":"Ausführung von","type":"date","path":"plannedStart"},
              {"key":"desiredDate","label":"Wunschtermin","type":"date","path":"project.desiredDate"},
              {"key":"priority","label":"Priorität","type":"select","list":"priority","path":"project.priority"}]},
             {"key":"estrich","label":"Estrich","fields":[
              {"key":"screedType","label":"Estrichart","type":"select","list":"screedType","path":"project.screedType","required":true},
              {"key":"nominalThicknessMm","label":"Nenndicke","type":"integer","unit":"mm","path":"project.nominalThicknessMm"},
              {"key":"underfloorHeating","label":"Fußbodenheizung","type":"boolean","path":"project.underfloorHeating"}]},
             {"key":"baustelle","label":"Baustelle","fields":[
              {"key":"buildingAccess","label":"Zugang zum Gebäude","type":"text","path":"project.buildingAccess"},
              {"key":"mixingSite","label":"Mischplatz","type":"text","path":"project.mixingSite","photos":true},
              {"key":"waterOnSite","label":"Wasser vor Ort","type":"boolean","path":"project.waterOnSite"},
              {"key":"waterOnSiteLocation","label":"Wo?","type":"text","path":"project.waterOnSiteLocation","showIf":"waterOnSite"},
              {"key":"residualSand","label":"Restsand","type":"select","list":"residualSand","path":"project.residualSand"}]},
             {"key":"eigene","label":"Eigene Angaben","fields":[
              {"key":"fliesen","label":"Fliesenleger","type":"text","path":"project.custom.fliesen"},
              {"key":"notizen","label":"Notizen Kolonne","type":"textarea","path":"project.custom.notizen"}]}]}
            """.utf8))
        return try #require(FormSchema(json))
    }

    @Test("Schritte in der Reihenfolge von Web und Anlage, Felder je Schritt")
    func steps() throws {
        let guide = BasicsGuide(schema: try Self.schema())
        #expect(BasicsStep.allCases.map(\.title) == ["Objekt und Estrich", "Baustellenbedingungen", "Termine", "Beteiligte", "Freitexte"])
        #expect(guide.fields(.object).map(\.key) == ["objectType", "totalArea", "floors", "screedType", "nominalThicknessMm", "underfloorHeating", "fliesen"])
        #expect(guide.fields(.conditions).map(\.key) == ["buildingAccess", "mixingSite", "waterOnSite", "waterOnSiteLocation", "residualSand"])
        #expect(guide.fields(.schedule).map(\.key) == ["desiredDate", "priority"])
        #expect(guide.fields(.parties).isEmpty)
        #expect(guide.fields(.texts).map(\.key) == ["notizen"])
        // Ausführung von/bis ergibt sich aus der Planung und erscheint in keinem Schritt.
        #expect(guide.step(containing: "plannedStart") == nil)
        #expect(guide.step(containing: "residualSand") == .conditions)
        #expect(guide.step(containing: "desiredDate") == .schedule)
        #expect(BasicsStep.object.next == .conditions)
        #expect(BasicsStep.texts.next == nil)
        #expect(BasicsStep.object.previous == nil)
        #expect(BasicsStep.parties.number == 4)
    }

    @Test("Markierung: fehlende Pflicht- und wichtige Angaben je Schritt, ausgeblendete zählen nicht")
    func completeness() throws {
        let guide = BasicsGuide(schema: try Self.schema())
        var values: [String: JSONValue] = ["totalArea": .number(142.5), "waterOnSite": .bool(false)]
        let object = guide.state(.object, values: values)
        #expect(object.missingRequired == ["Estrichart"])
        #expect(object.missingImportant == ["Nenndicke", "Fußbodenheizung"])
        #expect(object.isMarked)
        #expect(object.openText == "Noch offen: Estrichart, Nenndicke, Fußbodenheizung")
        #expect(object.filled == 1)
        #expect(object.total == 7)
        // „Wo?“ zum Wasser nur bei „ja“: bei „nein“ weder angeboten noch offen.
        let conditions = guide.state(.conditions, values: values)
        #expect(conditions.total == 4)
        #expect(!conditions.isMarked)
        #expect(guide.state(.schedule, values: values).missingImportant == ["Wunschtermin"])
        #expect(!guide.state(.parties, values: values).isMarked)
        #expect(guide.firstOpenStep(values: values) == .object)
        #expect(guide.firstStepMissingRequired(values: values) == .object)

        values["screedType"] = .string("ct")
        values["nominalThicknessMm"] = .number(65)
        values["underfloorHeating"] = .bool(true)
        values["desiredDate"] = .string("2027-03-15")
        #expect(!guide.state(.object, values: values).isMarked)
        #expect(guide.firstOpenStep(values: values) == .object)
        #expect(guide.firstStepMissingRequired(values: values) == nil)
        // Leerer Text zählt als nicht erfasst.
        values["screedType"] = .string("  ")
        #expect(guide.state(.object, values: values).missingRequired == ["Estrichart"])
    }

    @Test("Wichtig sind die Wichtigsten Angaben, die das Büro gewählt hat")
    func importantFollowsOffice() throws {
        let guide = BasicsGuide(schema: try Self.schema(keyFields: #"["totalArea"]"#))
        #expect(guide.importantKeys == ["totalArea"])
        #expect(guide.state(.object, values: [:]).missingImportant == ["Gesamtfläche"])
        #expect(guide.firstOpenStep(values: ["screedType": .string("ct"), "totalArea": .number(80)]) == .object)
    }

    @Test("Eingabe je Feld: Kacheln für kurze Listen und Ja/Nein, Plus und Minus für Zahlen, Diktat bei Texten vor Ort")
    func inputs() throws {
        let schema = try Self.schema()
        let guide = BasicsGuide(schema: schema)
        let lists = ValueLists([
            ValueListItem(list: "residualSand", key: "container", label: "Container"),
            ValueListItem(list: "residualSand", key: "bigPack", label: "BigPack"),
            ValueListItem(list: "residualSand", key: "staysOnSite", label: "Bleibt vor Ort"),
        ] + (1...8).map { ValueListItem(list: "screedType", key: "s\($0)", label: "Estrich \($0)") })
        func field(_ key: String) throws -> FormSchema.Field { try #require(schema.fields.first { $0.key == key }) }
        #expect(BasicsGuide.input(for: try field("residualSand"), lists: lists) == .tiles)
        #expect(BasicsGuide.input(for: try field("screedType"), lists: lists) == .list)
        #expect(BasicsGuide.input(for: try field("underfloorHeating"), lists: lists) == .yesNo)
        #expect(BasicsGuide.input(for: try field("nominalThicknessMm"), lists: lists) == .stepper)
        #expect(BasicsGuide.input(for: try field("floors"), lists: lists) == .floors)
        #expect(BasicsGuide.input(for: try field("desiredDate"), lists: lists) == .date)
        #expect(BasicsGuide.input(for: try field("notizen"), lists: lists) == .longText)
        #expect(guide.offersDictation(try field("buildingAccess")))
        #expect(guide.offersDictation(try field("notizen")))
        #expect(!guide.offersDictation(try field("fliesen")))
        // Lange Werte (z. B. Produktnamen) als Zeilen untereinander statt abgeschnitten in schmalen Kacheln.
        #expect(!BasicsGuide.tilesAsRows(["Container", "BigPack", "Bleibt vor Ort"]))
        #expect(BasicsGuide.tilesAsRows(["Keine", "Trockenbausystem Dünnschicht 14 mm"]))

        let thickness = try field("nominalThicknessMm")
        #expect(BasicsGuide.stepSize(thickness) == 5)
        #expect(BasicsGuide.stepped(nil, by: 1, field: thickness) == 5)
        #expect(BasicsGuide.stepped(63, by: 1, field: thickness) == 65)
        #expect(BasicsGuide.stepped(63, by: -1, field: thickness) == 60)
        #expect(BasicsGuide.stepped(0, by: -1, field: thickness) == 0)
        let area = try field("totalArea")
        #expect(BasicsGuide.stepSize(area) == 1)
        #expect(BasicsGuide.stepped(142.5, by: 1, field: area) == 143)
        #expect(BasicsGuide.stepped(142.5, by: -1, field: area) == 142)
    }

    @Test("Entwurf: leer ohne Änderung, Rückweg auf den alten Wert ist keine Änderung, Speichern und Laden")
    func draft() async throws {
        let base: [String: JSONValue] = ["screedType": .string("ct"), "custom": .object(["fliesen": .string("Fa. Beispiel")])]
        var draft = BasicsDraft(values: base, siteNotes: "Schlüssel beim Nachbarn", remarks: "", step: .conditions,
                                baseValues: base, baseSiteNotes: "Schlüssel beim Nachbarn", baseRemarks: "")
        #expect(draft.isEmpty)
        #expect(draft.currentStep == .conditions)
        // Ein Feld gesetzt und wieder geleert: gleich wie vorher.
        draft.values["residualSand"] = .null
        draft.siteNotes = "Schlüssel beim Nachbarn "
        #expect(!draft.hasChanges)
        draft.values["residualSand"] = .string("bigPack")
        draft.values["custom"] = .object(["fliesen": .string("Fa. Muster")])
        draft.remarks = "Pumpe am Straßenrand"
        #expect(draft.hasChanges)
        #expect(draft.changedKeys == ["custom.fliesen", "residualSand"])

        let directory = FileManager.default.temporaryDirectory.appending(path: "basics-\(UUID().uuidString)")
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: SymmetricKey(size: .bits256),
                                                               migrations: LocalStore.schema))
        let drafts = DraftStore(store: store)
        let scope = UUID()
        await drafts.save(draft, kind: DraftKind.basics, scope: scope)
        let loaded = try #require(await drafts.load(BasicsDraft.self, kind: DraftKind.basics, scope: scope))
        #expect(loaded.value == draft)
        #expect(loaded.value.currentStep == .conditions)
        await drafts.discard(kind: DraftKind.basics, scope: scope)
        #expect(await drafts.load(BasicsDraft.self, kind: DraftKind.basics, scope: scope)?.value == nil)
    }

    @Test("Breite Ansicht: kurze Eingaben paarweise, Felder „nur bei Ja“ neben ihrer Frage, keine leeren Plätze vor breiten Eingaben")
    func rows() throws {
        let schema = try Self.schema()
        let guide = BasicsGuide(schema: schema)
        let lists = ValueLists([
            ValueListItem(list: "residualSand", key: "container", label: "Container"),
            ValueListItem(list: "residualSand", key: "bigPack", label: "BigPack"),
            ValueListItem(list: "residualSand", key: "staysOnSite", label: "Bleibt vor Ort"),
        ] + (1...8).map { ValueListItem(list: "screedType", key: "s\($0)", label: "Estrich \($0)") })
        func keys(_ names: [String], _ values: [String: JSONValue] = [:]) throws -> [[String]] {
            let fields = try names.map { name in try #require(schema.fields.first { $0.key == name }) }
            return guide.rows(fields, values: values, lists: lists).map { $0.map(\.key) }
        }
        let conditions = guide.fields(.conditions).map(\.key)
        #expect(try keys(conditions, ["waterOnSite": .bool(true)])
            == [["buildingAccess"], ["mixingSite"], ["waterOnSite", "waterOnSiteLocation"], ["residualSand"]])
        #expect(try keys(conditions) == [["buildingAccess"], ["mixingSite"], ["waterOnSite"], ["residualSand"]])
        // Vor den Geschossen (ganze Breite) rückt die Nenndicke auf.
        #expect(try keys(["screedType", "floors", "nominalThicknessMm"]) == [["screedType", "nominalThicknessMm"], ["floors"]])
        // Eine Frage mit Zusatzfeld bleibt mit ihm zusammen.
        #expect(try keys(["nominalThicknessMm", "waterOnSite", "waterOnSiteLocation"], ["waterOnSite": .bool(true)])
            == [["nominalThicknessMm"], ["waterOnSite", "waterOnSiteLocation"]])
        #expect(try keys([]).isEmpty)
    }
}
