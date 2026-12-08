import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
import Testing
@testable import EstrichCore

@Suite("Geschosse: Schnellauswahl, Reihenfolge, Formularfeld, Räume, letzte Auswahl")
struct FloorChoiceTests {
    @Test("Schreibweisen werden vereinheitlicht: eg, 1.og, Erdgeschoss, Keller; Unbekanntes bleibt")
    func normalize() {
        #expect(FloorChoice.normalize(" eg ") == "EG")
        #expect(FloorChoice.normalize("1.og") == "1. OG")
        #expect(FloorChoice.normalize("2 . OG") == "2. OG")
        #expect(FloorChoice.normalize("Erdgeschoss") == "EG")
        #expect(FloorChoice.normalize("Keller") == "KG")
        #expect(FloorChoice.normalize("TG") == "Tiefgarage")
        #expect(FloorChoice.normalize("spitzboden") == "Spitzboden")
        #expect(FloorChoice.normalize("  Haus   B ") == "Haus B")
        #expect(FloorChoice.normalize("   ") == nil)
    }

    @Test("Reihenfolge des Baus: Tiefgarage, KG, EG, Garage, OG, 1. OG, 2. OG, DG, Spitzboden, Außenbereich, Unbekanntes, ohne Angabe")
    func rank() {
        let input: [String?] = ["DG", nil, "Haus B", "Außenbereich", "2. OG", "EG", "OG", "1. OG", "Spitzboden", "KG", "Tiefgarage", "Garage"]
        let sorted = input.sorted { FloorChoice.rank($0) < FloorChoice.rank($1) }
        #expect(sorted == ["Tiefgarage", "KG", "EG", "Garage", "OG", "1. OG", "2. OG", "DG", "Spitzboden", "Außenbereich", "Haus B", nil])
        #expect(RoomFloor.rank("3. OG") < RoomFloor.rank("DG"))
    }

    @Test("Formularfeld Geschosse: Listen und Bereiche wie „EG bis 3. OG“ werden zerlegt")
    func parse() {
        #expect(FloorChoice.parse("KG, EG, OG") == ["KG", "EG", "OG"])
        #expect(FloorChoice.parse("eg/og und dg") == ["EG", "OG", "DG"])
        #expect(FloorChoice.parse("EG bis 3. OG") == ["EG", "1. OG", "2. OG", "3. OG"])
        #expect(FloorChoice.parse("EG; eg") == ["EG"])
        #expect(FloorChoice.parse(nil).isEmpty)
    }

    @Test("Auswahl: Geschosse der Bauakte zuerst (sortiert), dann die übliche Liste, freie Werte bleiben")
    func choices() {
        let choices = FloorChoice.choices(planned: "EG, OG", roomFloors: ["KG", "og", nil], current: "Haus B")
        #expect(choices == ["KG", "EG", "OG", "Haus B", "1. OG", "2. OG", "3. OG", "DG", "Spitzboden", "Tiefgarage", "Garage", "Außenbereich"])
        #expect(FloorChoice.choices(planned: nil, roomFloors: []) == FloorChoice.standard)
        var project = BauakteProject()
        project.floors = "DG, EG"
        #expect(Array(FloorChoice.choices(project: project, rooms: []).prefix(2)) == ["EG", "DG"])
    }

    @Test("Mehrfachauswahl im Feld Geschosse: hinzufügen und entfernen, sortiert")
    func toggle() {
        #expect(FloorChoice.toggle("KG", in: "EG") == "KG, EG")
        #expect(FloorChoice.toggle("og", in: "EG, OG") == "EG")
        #expect(FloorChoice.toggle("EG", in: "EG") == nil)
    }

    @Test("Räume eines Geschosses und Ort „Bad OG“ hin und zurück")
    func roomsAndLocation() {
        let rooms: [(name: String, floor: String?)] = [("Bad", "OG"), ("Küche", "EG"), ("Flur", "og"), ("Bad", "OG"), ("Keller", nil)]
        #expect(FloorChoice.rooms(rooms, on: "OG") == ["Bad", "Flur"])
        #expect(FloorChoice.rooms(rooms, on: nil).isEmpty)
        #expect(FloorChoice.location(floor: "OG", room: "Bad") == "Bad OG")
        #expect(FloorChoice.location(floor: "og", room: "Bad OG") == "Bad OG")
        #expect(FloorChoice.location(floor: "EG", room: " ") == "EG")
        #expect(FloorChoice.location(floor: nil, room: "Flur") == "Flur")
        #expect(FloorChoice.location(floor: nil, room: nil) == nil)
        #expect(FloorChoice.titled(" Riss an der Tür ", floor: "OG", room: "Bad") == "Bad OG: Riss an der Tür")
        #expect(FloorChoice.titled("Bad OG: Riss", floor: "OG", room: "Bad") == "Bad OG: Riss")
        #expect(FloorChoice.titled("Riss", floor: "", room: "") == "Riss")
        let choices = FloorChoice.standard
        let upper = FloorChoice.split("Bad 1. OG", choices: choices)
        #expect(upper.floor == "1. OG")
        #expect(upper.room == "Bad")
        let ground = FloorChoice.split("eg", choices: choices)
        #expect(ground.floor == "EG")
        #expect(ground.room == nil)
        let other = FloorChoice.split("Abstellraum", choices: choices)
        #expect(other.floor == nil)
        #expect(other.room == "Abstellraum")
        let garage = FloorChoice.split("Garage", choices: choices)
        #expect(garage.floor == "Garage")
        #expect(garage.room == nil)
    }

    @Test("Letzte Auswahl je Bauakte wird gemerkt, auch nach einem Neustart, und kann gelöscht werden")
    func memory() async throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "floor-\(UUID().uuidString)")
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: SymmetricKey(size: .bits256),
                                                               migrations: LocalStore.schema))
        let memory = FloorMemory(store: store)
        let first = UUID(), second = UUID()
        let empty = await memory.last(for: first)
        #expect(empty?.floor == nil)
        await memory.remember(floor: "og", room: "Bad", for: first)
        await memory.remember(floor: "EG", for: second)
        let restored = await FloorMemory(store: store).last(for: first)
        #expect(restored?.floor == "OG")
        #expect(restored?.room == "Bad")
        let other = await memory.last(for: second)
        #expect(other?.floor == "EG")
        #expect(other?.room == nil)
        await memory.remember(floor: nil, for: first)
        let cleared = await memory.last(for: first)
        #expect(cleared?.floor == nil)
    }
}
