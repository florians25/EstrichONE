import XCTest

/// Kalender: Öffnen bei heute, Ansicht wechseln, freies Feld antippen (Platzhalter und kurzes Anlegen), Wischen zum nächsten
/// Tag und Termin durch langes Drücken verschieben (mit „Rückgängig“). Gegen den Testserver im App-Prozess.
final class CalendarUITests: XCTestCase {
    /// Persönliches Gerät einrichten, anmelden und den Kalender unter „Mehr“ öffnen.
    @MainActor
    private func launchCalendar() -> XCUIApplication {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchEnvironment = ["ESTRICHONE_UITEST": "1", "ESTRICHONE_UITEST_KEEP": "0"]
        app.launch()
        XCTAssertTrue(app.element("welcomeTitle").waitForExistence(timeout: 20))
        app.tap("enterAddressButton")
        app.type("estrichone.example.com", into: "serverAddressField")
        app.tap("checkConnectionButton")
        app.tap("useServerButton")
        app.tap("kindPersonal")
        app.tap("deviceKindContinue")
        app.type("m.huber", into: "loginField")
        app.type("Richtig-2026", into: "passwordField")
        app.tap("signInButton")
        app.dismissSavePasswordPrompt()
        XCTAssertTrue(app.element("todayDate").waitForExistence(timeout: 20))
        app.terminate()
        app.launchEnvironment["ESTRICHONE_UITEST_KEEP"] = "1"
        app.launch()
        XCTAssertTrue(app.element("todayDate").waitForExistence(timeout: 20))
        app.tapElement(app.tabBars.buttons["Mehr"].firstMatch, "Reiter Mehr")
        app.tapElement(app.reveal("calendarRow"), "Kalender")
        XCTAssertTrue(app.element("calendarTitle").waitForExistence(timeout: 15))
        return app
    }

    /// Demomodus ohne Server (Beispieltermine, Kalender freigeschaltet) und den Kalender unter „Mehr“ öffnen.
    @MainActor
    private func launchDemoCalendar() -> XCUIApplication {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchEnvironment = ["ESTRICHONE_UITEST": "1", "ESTRICHONE_UITEST_KEEP": "0"]
        app.launch()
        XCTAssertTrue(app.element("welcomeTitle").waitForExistence(timeout: 20))
        app.tap("tryDemoButton")
        XCTAssertTrue(app.element("demoBanner").waitForExistence(timeout: 30), app.debugDescription)
        XCTAssertTrue(app.element("todayDate").waitForExistence(timeout: 20))
        app.tapElement(app.tabBars.buttons["Mehr"].firstMatch, "Reiter Mehr")
        app.tapElement(app.reveal("calendarRow"), "Kalender")
        XCTAssertTrue(app.element("calendarTitle").waitForExistence(timeout: 15), app.debugDescription)
        return app
    }

    /// Ansicht über das Menü wählen (Liste, Tag, 3 Tage, Monat; am iPad zusätzlich Woche).
    @MainActor
    private func choose(_ mode: String, in app: XCUIApplication) {
        app.tap("calendarModeMenu")
        app.tapElement(app.buttons[mode].firstMatch, mode)
    }

    /// Erstes sichtbares Element, dessen Bezeichnung so beginnt.
    @MainActor
    private func hittable(_ prefix: String, in app: XCUIApplication, timeout: TimeInterval = 10) -> Bool {
        let match = app.descendants(matching: .any).matching(NSPredicate(format: "label BEGINSWITH %@", prefix))
        let deadline = Date.now.addingTimeInterval(timeout)
        while Date.now < deadline {
            if match.allElementsBoundByIndex.contains(where: { $0.exists && $0.isHittable }) { return true }
            RunLoop.current.run(until: Date.now.addingTimeInterval(0.25))
        }
        return false
    }

    /// Tag und 3 Tage scrollen senkrecht: nach oben wischen bewegt das Raster, bis die späten Stunden sichtbar sind; langes
    /// Drücken (Anlegen) und Verschieben dürfen das Scrollen nicht blockieren.
    @MainActor
    private func assertScrollsToLateHours(_ mode: String, in app: XCUIApplication) {
        choose(mode, in: app)
        let grid = app.element("calendarTimeGrid")
        XCTAssertTrue(grid.waitForExistence(timeout: 15))
        // Zuerst ganz nach oben (unabhängig von der Uhrzeit beim Testlauf), dann nach unten scrollen.
        grid.swipeDown()
        grid.swipeDown()
        let noon = app.staticTexts["12:00"].firstMatch
        XCTAssertTrue(noon.waitForExistence(timeout: 5), app.debugDescription)
        let before = noon.frame.minY
        grid.swipeUp()
        let deadline = Date.now.addingTimeInterval(5)
        while noon.frame.minY > before - 80, Date.now < deadline { RunLoop.current.run(until: Date.now.addingTimeInterval(0.25)) }
        XCTAssertLessThan(noon.frame.minY, before - 80, "Raster scrollt nicht (\(mode)): \(app.debugDescription)")
        let late = app.staticTexts["23:00"].firstMatch
        for _ in 0 ..< 6 where !late.isHittable { grid.swipeUp() }
        XCTAssertTrue(app.waitUntilHittable(late, timeout: 5), "23 Uhr nicht erreicht (\(mode)): \(app.debugDescription)")
        // Kein Entwurf und kein Detail durch das Wischen.
        XCTAssertFalse(app.element("calendarPlaceholder").exists)
    }

    @MainActor
    func testDayViewScrollsToLateHours() {
        let app = launchDemoCalendar()
        assertScrollsToLateHours("Tag", in: app)
        assertScrollsToLateHours("3 Tage", in: app)
    }

    @MainActor
    func testPhoneHasNoWeekView() {
        let app = launchDemoCalendar()
        guard UIDevice.current.userInterfaceIdiom == .phone else { return }
        app.tap("calendarModeMenu")
        XCTAssertTrue(app.buttons["Liste"].firstMatch.waitForExistence(timeout: 5))
        XCTAssertFalse(app.buttons["Woche"].firstMatch.exists, app.debugDescription)
    }

    @MainActor
    func testOpensAtTodayInAgenda() {
        let app = launchCalendar()
        choose("Liste", in: app)
        XCTAssertTrue(app.element("calendarTodayRow").waitForExistence(timeout: 15), app.debugDescription)
        // „Heute“ springt zurück, auch nach dem Blättern in der Übersicht.
        app.element("calendarAgendaList").swipeUp()
        app.element("calendarAgendaList").swipeUp()
        app.tap("calendarToday")
        XCTAssertTrue(app.waitUntilHittable(app.element("calendarTodayRow"), timeout: 10), app.debugDescription)
    }

    @MainActor
    func testTapEmptySlotShowsPlaceholderAndQuickCreate() {
        let app = launchCalendar()
        choose("Tag", in: app)
        let grid = app.element("calendarTimeGrid")
        XCTAssertTrue(grid.waitForExistence(timeout: 15))
        grid.coordinate(withNormalizedOffset: CGVector(dx: 0.6, dy: 0.55)).tap()
        XCTAssertTrue(app.element("calendarPlaceholder").waitForExistence(timeout: 5), app.debugDescription)
        let title = app.element("calendarQuickTitle")
        XCTAssertTrue(title.waitForExistence(timeout: 5))
        title.tap()
        title.typeText("Aufmaß Testobjekt")
        app.tap("calendarQuickSave")
        XCTAssertTrue(app.wait(for: app.element("calendarPlaceholder"), "exists == false", timeout: 5))
        XCTAssertTrue(app.text(containing: "Aufmaß Testobjekt").waitForExistence(timeout: 10), app.debugDescription)
    }

    @MainActor
    func testSwipeMovesToNextDay() {
        let app = launchCalendar()
        choose("Tag", in: app)
        let grid = app.element("calendarTimeGrid")
        XCTAssertTrue(grid.waitForExistence(timeout: 15))
        XCTAssertTrue(hittable("Heute,", in: app), app.debugDescription)
        grid.swipeLeft()
        XCTAssertTrue(hittable("Morgen,", in: app), app.debugDescription)
        app.tap("calendarToday")
        XCTAssertTrue(hittable("Heute,", in: app), app.debugDescription)
    }

    @MainActor
    func testLongPressDragMovesEventWithUndo() {
        let app = launchCalendar()
        choose("Tag", in: app)
        let grid = app.element("calendarTimeGrid")
        XCTAssertTrue(grid.waitForExistence(timeout: 15))
        // Eigenen Termin anlegen (sicher verschiebbar), dann eine Stunde nach unten ziehen.
        grid.coordinate(withNormalizedOffset: CGVector(dx: 0.6, dy: 0.3)).tap()
        let title = app.element("calendarQuickTitle")
        XCTAssertTrue(title.waitForExistence(timeout: 5))
        title.tap()
        title.typeText("Verschiebetest")
        app.tap("calendarQuickSave")
        let block = app.descendants(matching: .any).matching(identifier: "calendarEventBlock")
            .matching(NSPredicate(format: "label BEGINSWITH %@", "Verschiebetest")).firstMatch
        XCTAssertTrue(block.waitForExistence(timeout: 10), app.debugDescription)
        // Nach dem Übertragen lässt er sich ziehen; bis dahin erneut versuchen.
        let undo = app.element("calendarUndoBar")
        for _ in 0 ..< 4 where !undo.exists {
            let start = block.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.3))
            start.press(forDuration: 0.6, thenDragTo: start.withOffset(CGVector(dx: 0, dy: 80)))
            _ = undo.waitForExistence(timeout: 4)
        }
        XCTAssertTrue(undo.exists, app.debugDescription)
        app.tap("calendarUndoButton")
        XCTAssertTrue(app.wait(for: undo, "exists == false", timeout: 5))
    }
}
