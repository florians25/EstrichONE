import Foundation
import Testing
@testable import EstrichCore

@Suite("Kurzform von Personennamen")
struct PersonNameTests {
    private func plain(_ text: String) -> String { text.replacingOccurrences(of: "\u{00A0}", with: " ") }

    @Test("Regel wie im Web und auf Android", arguments: [
        ("Florian Scheibel", "F. Scheibel"), ("  Florian   Scheibel ", "F. Scheibel"), ("Karl-Heinz Müller", "K.-H. Müller"),
        ("Anna Maria Huber-Lang", "A. Huber-Lang"), ("Anna von der Heide", "A. von der Heide"), ("Dr. Eva Berg", "E. Berg"),
        ("Scheibel, Florian", "F. Scheibel"), ("Max Huber (Leitung)", "M. Huber (Leitung)"), ("özlem Kaya", "Ö. Kaya"),
        ("F. Scheibel", "F. Scheibel"), ("Lager", "Lager"), ("", ""),
    ])
    func rule(full: String, expected: String) {
        #expect(plain(PersonName.short(full)) == expected)
    }

    @Test("Gleiche Kurzformen in einer Liste stehen ausgeschrieben")
    func duplicates() {
        #expect(plain(PersonName.list(["Max Huber", "Maria Huber", "Lukas Brandl"])) == "Max Huber, Maria Huber, L. Brandl")
        #expect(plain(PersonName.list(["Max Huber", "Lukas Brandl"])) == "M. Huber, L. Brandl")
    }
}
