import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
import Testing
@testable import EstrichCore

@Suite("Module der Suite")
struct AppModulesTests {
    @Test("liest den Zustand vom Server; Kernmodule und unbekannte Schlüssel sind an")
    func decodes() throws {
        let json = """
        {"version":3,"modules":[
          {"key":"bauakten","area":"core","title":"Bauakten","description":"","enabled":true,"core":true,"requires":[],"requiredBy":[]},
          {"key":"staff","area":"hr","title":"Personal","description":"","enabled":false,"core":false,"requires":[],"requiredBy":["absence"]},
          {"key":"absence","area":"hr","title":"Urlaub und Abwesenheit","description":"","enabled":false,"core":false,"requires":["staff"],"requiredBy":[]},
          {"key":"tasks","area":"site","title":"Aufgaben","description":"","enabled":false,"core":false,"requires":[],"requiredBy":[]},
          {"key":"defects","area":"site","title":"Mängel","description":"","enabled":true,"core":false,"requires":[],"requiredBy":[]}
        ]}
        """
        let modules = try AppModules.decode(Data(json.utf8))
        #expect(modules.isOn("bauakten"))
        #expect(!modules.isOn(AppModules.absence))
        #expect(!modules.isOn(AppModules.staff))
        #expect(modules.isOn(AppModules.planning), "unbekannt bzw. älterer Server: eingeschaltet")
        #expect(modules.anyOn(AppModules.tasks, AppModules.defects), "Mängel noch an")
        #expect(!modules.anyOn(AppModules.tasks, AppModules.absence))
        #expect(AppModules.allOn.isOn(AppModules.helpdesk))
    }

    @Test("Erstbegehung ausgeschaltet: Modul aus, neues Modul Trocknung und Belegreife wird gelesen")
    func inspectionsAndDrying() throws {
        let json = """
        {"version":4,"modules":[
          {"key":"inspections","area":"site","title":"Erstbegehung","description":"","enabled":false,"core":false,"requires":[],"requiredBy":[]},
          {"key":"dryingPhases","area":"site","title":"Trocknung und Belegreife","description":"","enabled":true,"core":false,"requires":[],"requiredBy":[]}
        ]}
        """
        let modules = try AppModules.decode(Data(json.utf8))
        #expect(!modules.isOn(AppModules.inspections))
        #expect(modules.isOn("dryingPhases"))
        #expect(AppModules.allOn.isOn(AppModules.inspections), "älterer Server: Erstbegehung an")
    }

    @Test("Lexware Office: nur an, wenn der Server es meldet; Vorgabe für neue Kunden")
    func lexware() throws {
        #expect(!AppModules.allOn.lexwareOn, "älterer Server ohne das Modul: aus")
        #expect(!AppModules.allOn.lexwareSyncDefault)
        func decode(enabled: Bool, extra: String) throws -> AppModules {
            let module = "{\"key\":\"lexware\",\"area\":\"office\",\"title\":\"Lexware Office\",\"description\":\"\",\"enabled\":\(enabled),\"core\":false,\"requires\":[],\"requiredBy\":[]}"
            return try AppModules.decode(Data("{\"version\":1,\(extra)\"modules\":[\(module)]}".utf8))
        }
        let on = try decode(enabled: true, extra: "\"lexwareSyncDefault\":true,")
        #expect(on.lexwareOn)
        #expect(on.lexwareSyncDefault)
        let onWithoutDefault = try decode(enabled: true, extra: "\"lexwareSyncDefault\":false,")
        #expect(onWithoutDefault.lexwareOn)
        #expect(!onWithoutDefault.lexwareSyncDefault)
        let off = try decode(enabled: false, extra: "\"lexwareSyncDefault\":true,")
        #expect(!off.lexwareOn)
        #expect(!off.lexwareSyncDefault, "Modul aus: keine Vorgabe")
        let legacy = try decode(enabled: true, extra: "")
        #expect(legacy.lexwareOn)
        #expect(!legacy.lexwareSyncDefault, "Feld fehlt: keine Vorgabe")
        // Der Stand übersteht das Zwischenspeichern für den Offline-Betrieb.
        let restored = try JSONDecoder().decode(AppModules.self, from: try JSONEncoder().encode(on))
        #expect(restored == on)
        #expect(restored.lexwareSyncDefault)
    }

    @Test("ohne Verbindung gilt der zuletzt gespeicherte Stand, ohne Stand alles an")
    func cachesOffline() async throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "modules-\(UUID().uuidString)")
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: SymmetricKey(size: .bits256),
                                                                migrations: LocalStore.schema))
        let settings = ModuleSettingsStore(store: store)
        #expect(await settings.cached() == .allOn)
        #expect(await settings.load(using: nil) == .allOn)

        let off = AppModules(states: [AppModules.planning: false, AppModules.machines: false])
        let text = try #require(String(data: try JSONEncoder().encode(off), encoding: .utf8))
        try await store.setMeta(ModuleSettingsStore.metaKey, text)
        let cached = await settings.load(using: nil)
        #expect(!cached.isOn(AppModules.planning))
        #expect(cached.isOn(AppModules.materials))
    }
}
