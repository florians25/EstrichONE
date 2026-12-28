import Testing
import SwiftUI
@testable import EstrichONE

@Suite("iPad: Liste und Inhalt nebeneinander, ohne verdeckte Inhalte")
struct SplitColumnsTests {
    @Test("Querformat und breite Fenster: Liste und Inhalt bleiben nebeneinander")
    func wideKeepsBothColumns() {
        // iPad 11 Zoll quer (1194 pt), iPad 13 Zoll hochkant (1032 pt) und quer (1366 pt).
        // Links steht zusätzlich die Navigationsleiste (88 pt).
        for width: CGFloat in [1194 - 88, 1032 - 88, 1366 - 88] {
            #expect(SplitColumns.fitsSideBySide(width: width))
            #expect(SplitColumns.visibility(width: width, hasSelection: true) == .all)
            #expect(SplitColumns.visibility(width: width, hasSelection: false) == .all)
        }
    }

    @Test("Hochkant und geteilter Bildschirm: nach der Auswahl nur der Inhalt, ohne Auswahl die Liste")
    func narrowShowsDetailAfterSelection() {
        // iPad 11 Zoll hochkant (834 pt), iPad mini hochkant (744 pt), 13 Zoll quer zur Hälfte geteilt (678 pt).
        for width: CGFloat in [834 - 88, 744 - 88, SplitColumns.listWidth + SplitColumns.minimumDetailWidth - 1, ScreenshotDirector.narrowWidth] {
            #expect(!SplitColumns.fitsSideBySide(width: width))
            #expect(SplitColumns.visibility(width: width, hasSelection: true) == .detailOnly)
            #expect(SplitColumns.visibility(width: width, hasSelection: false) == .all)
        }
    }

    @Test("iPad 13 Zoll quer: breitere Liste, der Inhalt behält Platz für zwei Spalten")
    func largeLandscape() {
        #expect(SplitColumns.listWidth(for: 1194 - 88) == SplitColumns.listWidth)
        #expect(SplitColumns.listWidth(for: 1366 - 88) == SplitColumns.wideListWidth)
        #expect(1366 - 88 - SplitColumns.listWidth(for: 1366 - 88) >= SplitColumns.twoColumnContent)
        // 11 Zoll quer neben der Liste: eine gut lesbare Spalte statt zwei gequetschter.
        #expect(1194 - 88 - SplitColumns.listWidth(for: 1194 - 88) < SplitColumns.twoColumnContent)
    }

    @Test("Noch nicht gemessen: beide Spalten, nichts wird vorab ausgeblendet")
    func unknownWidth() {
        #expect(SplitColumns.fitsSideBySide(width: 0))
        #expect(SplitColumns.visibility(width: 0, hasSelection: true) == .all)
        #expect(SplitColumns.fitsSideBySide(width: SplitColumns.listWidth + SplitColumns.minimumDetailWidth))
    }

    @Test("Screenshot-Szenen: Querformat, geteilter Bildschirm und Liste neben dem Inhalt")
    func shotScenes() {
        let landscape = ScreenshotDirector.parse("bauakte-quer")
        #expect(landscape.base == "bauakte" && landscape.landscape && !landscape.narrow)
        let narrow = ScreenshotDirector.parse("stundenzettel-detail-schmal")
        #expect(narrow.base == "stundenzettel-detail" && !narrow.landscape && narrow.narrow)
        let list = ScreenshotDirector.parse("bauakte-liste")
        #expect(list.base == "bauakte-liste" && !list.landscape && !list.narrow)
        #expect(ShotRoute.tab(for: "bauakte-liste") == .bauakten)
        #expect(ShotRoute.tab(for: "kunden-liste") == .customers)
        #expect(ShotRoute.tab(for: "disposition") == .more)
        #expect(ShotRoute.tab(for: "woche") == .more)
        #expect(ShotRoute.tab(for: "chat-verlauf") == .chat)
    }

    @Test("iPad: Kalender, Planung und Anfragen sind eigene Bereiche der Navigationsleiste")
    func padAreas() {
        #expect(ShotRoute.padTab(for: "kalender-woche") == .calendar)
        #expect(ShotRoute.padTab(for: "disposition") == .planning)
        #expect(ShotRoute.padTab(for: "besetzung-einplanen") == .planning)
        #expect(ShotRoute.padTab(for: "anfrage-detail") == .inquiries)
        #expect(ShotRoute.padTab(for: "bauakte") == .bauakten)
        #expect(ShotRoute.padTab(for: "mehr") == .more)
    }
}
