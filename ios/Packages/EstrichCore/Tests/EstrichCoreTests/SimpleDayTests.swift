import Foundation
import Testing
@testable import EstrichCore

@Suite("Einfache Ansicht: Tag in ganzen Sätzen")
struct SimpleDayTests {
    @Test("Uhrzeit ohne führende Null")
    func times() {
        #expect(SimpleDay.timeText(start: "07:00", end: "13:30") == "Von 7:00 bis 13:30 Uhr")
        #expect(SimpleDay.timeText(start: "10:15:00", end: nil) == "Ab 10:15 Uhr")
        #expect(SimpleDay.timeText(start: nil, end: nil) == "Den ganzen Tag")
    }

    @Test("Vorlesen nennt alle Angaben als Sätze")
    func spoken() {
        let job = SimpleDay.Job(title: "Neubau Musterweg", start: "07:00", end: "13:00", address: "Musterweg 1, 12345 Musterstadt",
                                activity: "Estrich einbauen", colleagues: "mit Ben Beispiel", openTasks: "Randstreifen\nschneiden",
                                notes: "Schlüssel im Büro!", warnings: ["Kein Strom vor Ort"])
        #expect(SimpleDay.spokenText(job) == "Ihre Baustelle: Neubau Musterweg. Von 7:00 bis 13:00 Uhr. Adresse: Musterweg 1, 12345 Musterstadt. "
            + "Arbeit: Estrich einbauen. Sie arbeiten mit Ben Beispiel. Achtung: Kein Strom vor Ort. Noch zu tun: Randstreifen schneiden. "
            + "Hinweis vom Büro: Schlüssel im Büro!")
    }

    @Test("Fehlende Angaben entfallen")
    func minimal() {
        #expect(SimpleDay.spokenText(SimpleDay.Job(title: "Halle", activity: " ", colleagues: "allein eingeteilt", notes: ""))
            == "Ihre Baustelle: Halle. Den ganzen Tag. Sie arbeiten heute allein.")
    }
}
