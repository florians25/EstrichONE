import XCTest

/// Dreht den Simulator für die Screenshots im Querformat (ios/scripts/rotate-simulator.sh). `simctl` kann ein Gerät
/// nicht drehen, und Tastenkürzel an das Simulator-Fenster erreichen es auf dem CI-Runner nicht (fehlendes
/// Bedienungshilfen-Recht). Über XCUIDevice dreht XCTest das Gerät selbst; die Ausrichtung bleibt nach dem Test bestehen.
///
/// Läuft nur mit `TEST_RUNNER_ESTRICH_ORIENTATION=landscape|portrait`, sonst wird der Test übersprungen.
final class DeviceOrientationUITests: XCTestCase {
    @MainActor
    func testSetOrientation() throws {
        let wanted = ProcessInfo.processInfo.environment["ESTRICH_ORIENTATION"]
        try XCTSkipUnless(wanted == "landscape" || wanted == "portrait", "Nur für die Screenshot-Aufnahmen der CI.")
        let target: UIDeviceOrientation = wanted == "landscape" ? .landscapeLeft : .portrait
        XCUIDevice.shared.orientation = target
        // Der Simulator braucht einen Moment für die Drehung; danach muss sie anliegen.
        let deadline = Date().addingTimeInterval(10)
        while XCUIDevice.shared.orientation != target, Date() < deadline {
            RunLoop.current.run(until: Date().addingTimeInterval(0.25))
        }
        XCTAssertEqual(XCUIDevice.shared.orientation, target)
        RunLoop.current.run(until: Date().addingTimeInterval(1))
    }
}
