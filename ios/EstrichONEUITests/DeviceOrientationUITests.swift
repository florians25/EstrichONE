import XCTest

/// Dreht den Simulator für die Screenshots im Querformat (ios/scripts/rotate-simulator.sh). `simctl` kann ein Gerät
/// nicht drehen, und Tastenkürzel an das Simulator-Fenster erreichen es auf dem CI-Runner nicht (fehlendes
/// Bedienungshilfen-Recht). Über XCUIDevice dreht XCTest das Gerät selbst. Nach dem Ende des Tests stellt XCTest die
/// Ausrichtung zurück; mit `ESTRICH_HOLD_FILE` bleibt der Test daher aktiv (und das Gerät gedreht), bis diese Datei
/// existiert, längstens 30 Minuten.
///
/// Läuft nur mit `TEST_RUNNER_ESTRICH_ORIENTATION=landscape|portrait`, sonst wird der Test übersprungen.
final class DeviceOrientationUITests: XCTestCase {
    @MainActor
    func testSetOrientation() throws {
        let environment = ProcessInfo.processInfo.environment
        let wanted = environment["ESTRICH_ORIENTATION"]
        try XCTSkipUnless(wanted == "landscape" || wanted == "portrait", "Nur für die Screenshot-Aufnahmen der CI.")
        let target: UIDeviceOrientation = wanted == "landscape" ? .landscapeLeft : .portrait
        let springboard = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        print("ESTRICH-ORIENTATION-BEFORE \(springboard.frame.size)")
        XCUIDevice.shared.orientation = target
        // Der Simulator braucht einen Moment für die Drehung; danach muss sie anliegen.
        let deadline = Date().addingTimeInterval(10)
        while XCUIDevice.shared.orientation != target, Date() < deadline {
            RunLoop.current.run(until: Date().addingTimeInterval(0.25))
        }
        XCTAssertEqual(XCUIDevice.shared.orientation, target)
        RunLoop.current.run(until: Date().addingTimeInterval(1))
        // Diagnose im CI-Protokoll: Breite und Höhe der Oberfläche nach der Drehung.
        print("ESTRICH-ORIENTATION-SET \(wanted ?? "") \(springboard.frame.size)")
        guard let hold = environment["ESTRICH_HOLD_FILE"], !hold.isEmpty else { return }
        let end = Date().addingTimeInterval(30 * 60)
        while !FileManager.default.fileExists(atPath: hold), Date() < end {
            if XCUIDevice.shared.orientation != target { XCUIDevice.shared.orientation = target }
            RunLoop.current.run(until: Date().addingTimeInterval(1))
        }
        print("ESTRICH-ORIENTATION-RELEASED")
    }
}
