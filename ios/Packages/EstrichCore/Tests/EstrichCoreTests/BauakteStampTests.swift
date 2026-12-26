import Foundation
import Testing
@testable import EstrichCore

@Suite("Bauakte: angelegt und zuletzt geändert")
struct BauakteStampTests {
    private let berlin = TimeZone(identifier: "Europe/Berlin")!

    private func bauakte(_ data: [String: JSONValue]) -> Bauakte {
        Bauakte(LocalEntity(type: .bauakte, id: UUID.v7(), data: .object(data), syncState: .synced))
    }

    @Test func textsWithNames() {
        let akte = bauakte(["title": "Garage", "createdAt": "2026-12-18T08:41:00Z", "createdByName": "Anna Admin",
                            "updatedAt": "2026-12-19T07:12:00Z", "updatedByName": "Max Huber"])
        #expect(akte.createdText(timeZone: berlin) == "Angelegt am 18.12.2026 um 09:41 von A.\u{00A0}Admin")
        #expect(akte.updatedText(timeZone: berlin) == "Zuletzt geändert am 19.12.2026 um 08:12 von M.\u{00A0}Huber")
    }

    @Test func originNoteFromInquiry() {
        let note = "Diese Bauakte wurde aus der Anfrage A-2026-0012 vom 02.12.2026 übernommen."
        #expect(bauakte(["title": "Garage", "originNote": .string(note)]).originNote == note)
        #expect(bauakte(["title": "Garage", "originNote": " "]).originNote == nil)
        #expect(bauakte(["title": "Alt"]).originNote == nil, "ältere Server ohne Feld")
    }

    @Test func unknownCreatorAndUnchanged() {
        let akte = bauakte(["title": "Garage", "createdAt": "2026-12-18T08:41:00Z", "updatedAt": "2026-12-18T08:41:00Z"])
        #expect(akte.createdText(timeZone: berlin) == "Angelegt am 18.12.2026 um 09:41")
        #expect(akte.updatedText(timeZone: berlin) == nil, "seit der Anlage nicht geändert")
        #expect(bauakte(["title": "Alt"]).createdText() == nil, "ältere Server ohne Zeitpunkt")
    }
}
