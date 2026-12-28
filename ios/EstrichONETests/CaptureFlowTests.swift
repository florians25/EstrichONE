import Testing
import CoreGraphics
import Foundation
import EstrichCore
@testable import EstrichONE

@Suite("Erfassen nach der Anlage und Kamera")
struct CaptureFlowTests {
    @Test("„Gleich danach“ startet in jedem Anlageweg dasselbe für die neue Bauakte")
    func followUpAfterCreation() {
        #expect(NewBauakteView.Next.open.followUp == .open)
        #expect(NewBauakteView.Next.photograph.followUp == .photo)
        #expect(NewBauakteView.Next.inspect.followUp == .inspection)
    }

    @Test("Fotos aus der Mediathek behalten Aufnahmezeit und Zeitzone; Zukunft und Unlesbares gelten nicht")
    func photoOrigin() {
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        #expect(PhotoOrigin.date("2026:06:01 09:30:00", offset: "+02:00", now: now) == Date(timeIntervalSince1970: 1_780_299_000))
        #expect(PhotoOrigin.date("2026:06:01 09:30:00", offset: nil, now: now) != nil)
        #expect(PhotoOrigin.date("2099:06:01 09:30:00", offset: "+02:00", now: now) == nil)
        #expect(PhotoOrigin.date("0000:00:00 00:00:00", offset: nil, now: now) == nil)
        #expect(PhotoOrigin(Data()).date == nil)
    }

    @Test("Material anfordern: nur mit Modul Bestellungen und Recht, im Vollbild")
    func materialRequestEntry() {
        let on = AppModules.allOn
        let off = AppModules(states: [AppModules.orders: false])
        #expect(SiteTask.material.title == "Material anfordern")
        #expect(SiteTask.material.isAvailable(modules: on, permissions: ["materials.request"]))
        #expect(SiteTask.material.isAvailable(modules: on, permissions: ["materials.manage"]))
        #expect(!SiteTask.material.isAvailable(modules: on, permissions: ["materials.read"]))
        #expect(!SiteTask.material.isAvailable(modules: off, permissions: ["materials.request"]))
        #expect(!SiteTask.diary.isAvailable(modules: AppModules(states: [AppModules.diary: false]), permissions: []))
        #expect(BauakteAction.material.isFullScreen)
        #expect(BauakteAction.material.title == "Material anfordern")
        #expect(BauakteAction.material.captureIdentifier == "add-material")
        #expect(ShotRoute.tab(for: "bauakte-anforderung") == .bauakten)
        #expect(ShotRoute.tab(for: "archiv-oeffnen") == .bauakten)
    }

    @Test("Reiter: Chat direkt erreichbar, Erfassen nur noch in der Bauakte")
    @MainActor
    func tabsAndCaptureInBauakte() {
        #expect(ShotRoute.tab(for: "chat") == .chat)
        #expect(ShotRoute.tab(for: "chat-verlauf") == .chat)
        #expect(ShotRoute.tab(for: "bauakte-erfassen") == .bauakten)
        #expect(ShotRoute.tab(for: "bauakte-einplanen") == .bauakten)
        #expect(ShotRoute.tab(for: "heute-unten") == .today)
        #expect(ShotRoute.tab(for: "mehr") == .more)
        // Bezeichner der Einträge im Blatt „Erfassen“ (Oberflächentests).
        #expect(BauakteAction.diary.captureIdentifier == "addDiaryButton")
        #expect(BauakteAction.scan.captureIdentifier == "scanDocumentButton")
        #expect(BauakteAction.note.captureIdentifier == "add-note")
        #expect(BauakteAction.measurement.captureIdentifier == "add-measurement")
        #expect(!BauakteAction.photo.subtitle.isEmpty)
    }

    @Test("„Fertig“ wartet, bis alle ausgelösten Fotos gespeichert sind, und schließt genau einmal")
    func closeWaitsForPendingShots() {
        var shots = PendingShots()
        var closes: [Bool] = []
        closes.append(shots.takeClose())

        shots.shutterPressed()
        shots.shutterPressed()
        shots.requestClose()
        #expect(shots.isClosing)
        closes.append(shots.takeClose())

        shots.shotSettled()
        closes.append(shots.takeClose())
        shots.shotSettled()
        closes.append(shots.takeClose())
        closes.append(shots.takeClose())
        #expect(closes == [false, false, false, true, false])
    }

    @Test("Ohne Fotos unterwegs schließt die Kamera sofort; hängt eine Aufnahme, nach Ablauf der Wartezeit")
    func closeImmediatelyOrAfterTimeout() {
        var idle = PendingShots()
        idle.requestClose()
        let idleCloses = idle.takeClose()
        #expect(idleCloses)

        var stuck = PendingShots()
        var closes: [Bool] = []
        stuck.shutterPressed()
        stuck.forceClose()
        closes.append(stuck.takeClose())
        stuck.requestClose()
        closes.append(stuck.takeClose())
        stuck.forceClose()
        closes.append(stuck.takeClose())
        #expect(closes == [false, false, true])
        stuck.shotSettled()
        #expect(stuck.count == 0)
    }
}

@Suite("Videos stärker komprimiert")
struct VideoCompressorTests {
    @Test("Höchstens 720p im Hoch- und Querformat, Seitenverhältnis bleibt, nie vergrößert, gerade Pixelzahlen")
    func targetSize() {
        #expect(VideoCompressor.targetSize(for: CGSize(width: 1920, height: 1080)) == CGSize(width: 1280, height: 720))
        #expect(VideoCompressor.targetSize(for: CGSize(width: 3840, height: 2160)) == CGSize(width: 1280, height: 720))
        #expect(VideoCompressor.targetSize(for: CGSize(width: 1080, height: 1920)) == CGSize(width: 720, height: 1280))
        #expect(VideoCompressor.targetSize(for: CGSize(width: 1440, height: 1080)) == CGSize(width: 960, height: 720))
        #expect(VideoCompressor.targetSize(for: CGSize(width: 640, height: 480)) == CGSize(width: 640, height: 480))
        #expect(VideoCompressor.targetSize(for: CGSize(width: 1281, height: 721)) == CGSize(width: 1280, height: 720))
    }

    @Test("Rechnerisch etwa 15 MB je Minute (2 Mbit/s Video, 64 kbit/s Ton)")
    func bytesPerMinute() {
        #expect(VideoCompressor.bytesPerMinute == 15_480_000)
    }
}
