import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
import Testing
@testable import EstrichCore

@Suite("Wichtigste Angaben und Bemerkungen")
struct KeyFieldsTests {
    private static func schema(keyFields: String?) throws -> FormSchema {
        let extra = keyFields.map { ",\"keyFields\":\($0)" } ?? ""
        let json = try JSONCoding.decoder.decode(JSONValue.self, from: Data("""
            {"key":"bauakte","version":4,"groups":[
             {"key":"bauvorhaben","label":"Bauvorhaben","fields":[
              {"key":"objectType","label":"Objektart","type":"select","list":"objectType","path":"project.objectType","builtin":true},
              {"key":"totalArea","label":"Gesamtfläche","type":"number","unit":"m²","path":"project.totalArea","builtin":true},
              {"key":"plannedStart","label":"Ausführung von","type":"date","path":"plannedStart","builtin":true},
              {"key":"desiredDate","label":"Wunschtermin","type":"date","path":"project.desiredDate","builtin":true}]},
             {"key":"estrich","label":"Estrich","fields":[
              {"key":"screedType","label":"Estrichart","type":"select","list":"screedType","path":"project.screedType","builtin":true},
              {"key":"nominalThicknessMm","label":"Nenndicke","type":"integer","unit":"mm","path":"project.nominalThicknessMm","builtin":true},
              {"key":"notizen","label":"Notizen","type":"textarea","path":"project.custom.notizen"}]}]\(extra)}
            """.utf8))
        return try #require(FormSchema(json))
    }

    @Test("Auswahl des Büros in ihrer Reihenfolge, ohne Freitexte, unbekannte und doppelte Felder")
    func configured() throws {
        let schema = try Self.schema(keyFields: #"["totalArea","notizen","gibtEsNicht","screedType","totalArea"]"#)
        #expect(schema.keyFields.map(\.key) == ["totalArea", "screedType"])
        #expect(try Self.schema(keyFields: "[]").keyFields.isEmpty)
    }

    @Test("Ältere Server ohne Auswahl: Vorgabe mit Projektart und Estrichdaten")
    func fallback() throws {
        let schema = try Self.schema(keyFields: nil)
        #expect(schema.configuredKeyFields == nil)
        #expect(FormSchema.defaultKeyFields.count <= FormSchema.maxKeyFields)
        #expect(FormSchema.defaultKeyFields.first == "projectType")
        #expect(schema.keyFields.map(\.key) == ["screedType", "nominalThicknessMm", "totalArea", "desiredDate"])
        let many = try Self.schema(keyFields: #"["objectType","totalArea","plannedStart","screedType","nominalThicknessMm"]"#)
        #expect(many.keyFields.count == 5)
    }

    @Test("Ausgleich Bodenplatte steht neben der Estrichart und geht unverändert an den Server")
    func baseLeveling() {
        #expect(FormSchema.defaultKeyFields.contains("baseLeveling"))
        let project = BauakteProject(.object(["screedType": .string("ct"), "baseLeveling": .string("eps075")]))
        #expect(project.screedType == .ct)
        #expect(project.baseLeveling == "eps075")
        #expect(project.json["baseLeveling"]?.string == "eps075")
        #expect(project.json["screedType"]?.string == "ct")
    }

    @Test("Bemerkungen werden mit den Basisdaten gespeichert, leer löscht sie, nil lässt sie stehen")
    func remarks() async throws {
        let server = SimulatedSyncServer()
        let directory = FileManager.default.temporaryDirectory.appending(path: "bemerkungen-\(UUID().uuidString)")
        let key = SymmetricKey(size: .bits256)
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: key, migrations: LocalStore.schema))
        let files = FileVault(directory: directory.appending(path: "files"), key: key)
        let service = BauakteService(store: store, files: files, userId: UUID.v7())
        let engine = SyncEngine(store: store, transport: server, files: files)

        let id = try await service.create(NewBauakte(title: "EFH Bemerkungen"))
        _ = await engine.synchronize()
        var bauakte = try #require(try await service.bauakte(id))
        #expect(try await service.updateBasics(of: bauakte, siteNotes: nil, remarks: "  Estrich erst nach Freigabe einbringen.  "))
        _ = await engine.synchronize()
        bauakte = try #require(try await service.bauakte(id))
        #expect(bauakte.description == "Estrich erst nach Freigabe einbringen.")
        #expect(server.entity(id)?["description"]?.string == "Estrich erst nach Freigabe einbringen.")

        #expect(try await service.updateBasics(of: bauakte, siteNotes: nil, remarks: nil) == false)
        #expect(try await service.updateBasics(of: bauakte, siteNotes: nil, remarks: "   "))
        _ = await engine.synchronize()
        #expect(try await service.bauakte(id)?.description == nil)
    }
}
