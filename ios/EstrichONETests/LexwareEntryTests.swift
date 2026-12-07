import Testing
@testable import EstrichONE

@Suite("Lexware Office in der Bauakte")
struct LexwareEntryTests {
    @Test("Zeile nennt die Zahl der zugeordneten Belege")
    func countText() {
        #expect(LexwareBauakteEntry.countText(0) == "keine Belege")
        #expect(LexwareBauakteEntry.countText(1) == "1 Beleg")
        #expect(LexwareBauakteEntry.countText(4) == "4 Belege")
    }
}
