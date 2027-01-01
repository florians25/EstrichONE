import Testing
@testable import EstrichONE

@Suite("Lexware Office in der Bauakte")
struct LexwareEntryTests {
    @Test("Zeile nennt die Zahl der zugeordneten Belege")
    func countText() {
        #expect(LexwareBauakteSheet.countText(0) == "keine Belege")
        #expect(LexwareBauakteSheet.countText(1) == "1 Beleg")
        #expect(LexwareBauakteSheet.countText(4) == "4 Belege")
    }
}
