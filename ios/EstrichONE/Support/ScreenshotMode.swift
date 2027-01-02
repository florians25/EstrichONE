import EstrichCore
import SwiftUI
import UIKit

/// Name des Bildschirms, den der Screenshot-Modus gerade zeigt (z. B. „bauakte“, „neu-2“); sonst `nil`.
/// Ansichten lesen den Wert, um für die Aufnahme den passenden Zustand herzustellen (Reiter, geöffnete Seite, Blatt).
/// Gesetzt wird er nur in Debug-Builds (`ScreenshotDirector`); in Release-Builds ist er immer `nil`.
private struct ShotSceneKey: EnvironmentKey {
    static let defaultValue: String? = nil
}

extension EnvironmentValues {
    var shotScene: String? {
        get { self[ShotSceneKey.self] }
        set { self[ShotSceneKey.self] = newValue }
    }
}

/// Breite, auf die der Screenshot-Modus die App begrenzt (sonst `nil`). Vollbildfenster liegen über dem begrenzten Bereich und
/// wenden sie deshalb selbst an (`shotWidthFrame()`).
private struct ShotWidthKey: EnvironmentKey {
    static let defaultValue: CGFloat? = nil
}

extension EnvironmentValues {
    var shotWidth: CGFloat? {
        get { self[ShotWidthKey.self] }
        set { self[ShotWidthKey.self] = newValue }
    }
}

/// Aufnahmen für die Prüfung und den App Store (Launch-Argument `-EstrichShots` bzw. `-EstrichAppStore YES`, nur Debug-Builds): ohne Demo-Kennzeichnung,
/// damit die Bilder die App wie im Betrieb zeigen. In Release-Builds immer `false`.
enum ShotOptions {
    static var hidesDemoMarks: Bool {
        #if DEBUG
        UserDefaults.standard.bool(forKey: "EstrichAppStore") || UserDefaults.standard.string(forKey: "EstrichShots") != nil
        #else
        false
        #endif
    }
}

#if DEBUG
/// Automatische Screenshots für die visuelle Prüfung in der CI (ios/scripts/screenshots.sh). Nur in Debug-Builds.
///
/// Start mit dem Launch-Argument `-EstrichShots heute,baustellen,bauakte,…`: Die App startet den Demomodus mit frischen
/// Beispieldaten, wartet auf den ersten Abgleich und zeigt die Bildschirme nacheinander. Je Bildschirm schreibt sie
/// `ready:<name>` in `Documents/shot-state` und wartet, bis das Skript `Documents/shot-next` anlegt (nach den Aufnahmen
/// hell und dunkel). Zum Schluss steht dort `done`.
@MainActor
@Observable
final class ScreenshotDirector {
    let scenes: [String]
    private(set) var current: String?
    /// „…-schmal“: Breite, auf die der Screenshot-Modus die App begrenzt (sonst `nil`).
    private(set) var width: CGFloat?

    /// iPad 13 Zoll quer im geteilten Bildschirm zur Hälfte: noch regulär breit, aber zu schmal für Liste und Inhalt
    /// nebeneinander (`SplitColumns`). Auf dem 11-Zoll-Simulator hochkant (834 pt) passt diese Breite hinein.
    nonisolated static let narrowWidth: CGFloat = 678

    /// Breite des Geräts im Querformat (11 Zoll 1210, 13 Zoll 1376 pt). iPadOS 26 dreht die App im Simulator nicht mehr auf Anfrage;
    /// dann erscheint sie in dieser Breite verkleinert.
    static var landscapeWidth: CGFloat {
        let size = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first?.screen.bounds.size ?? CGSize(width: 834, height: 1194)
        return max(size.width, size.height)
    }

    /// Zerlegt den Namen einer Szene: „…-quer“ im Querformat, „…-schmal“ in der Breite eines geteilten Bildschirms.
    nonisolated static func parse(_ scene: String) -> (base: String, landscape: Bool, narrow: Bool) {
        if scene.hasSuffix("-quer") { return (String(scene.dropLast(5)), true, false) }
        if scene.hasSuffix("-schmal") { return (String(scene.dropLast(7)), false, true) }
        return (scene, false, false)
    }

    private init(scenes: [String]) {
        self.scenes = scenes
    }

    static func fromLaunchArguments() -> ScreenshotDirector? {
        guard let list = UserDefaults.standard.string(forKey: "EstrichShots") else { return nil }
        let scenes = list.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        return scenes.isEmpty ? nil : ScreenshotDirector(scenes: scenes)
    }

    /// Frischer Demomodus: Einstellungen, Daten und Geräteschlüssel der Demo löschen.
    static func resetDemoData() {
        DemoSwitches.shared.reset()
        let suite = "de.estrichone.demo"
        UserDefaults().removePersistentDomain(forName: suite)
        try? FileManager.default.removeItem(at: URL.applicationSupportDirectory.appending(path: "EstrichONE-Demo", directoryHint: .isDirectory))
        try? KeychainSecretStore(service: suite).remove(DeviceKeyFactory.storageKey)
        UserDefaults.standard.removeObject(forKey: "inspectionMode")
    }

    private var folder: URL { URL.documentsDirectory }
    private var stateURL: URL { folder.appending(path: "shot-state") }
    private var nextURL: URL { folder.appending(path: "shot-next") }
    /// Ausrichtung der Oberfläche fürs Skript: simctl nimmt immer das hochkant liegende Bild des Displays auf, das Skript
    /// dreht Querformat-Aufnahmen danach aufrecht (und dreht den Simulator nach, falls er noch hochkant steht).
    private var orientationURL: URL { folder.appending(path: "shot-orientation") }

    /// Zeigt alle Bildschirme nacheinander, sobald Anmeldung und erster Abgleich der Demo fertig sind.
    func run(model: @escaping @MainActor () -> AppModel?) async {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try? FileManager.default.removeItem(at: nextURL)
        // Kalender: feste Uhrzeit wie in der Statusleiste (09:41), sonst hinge der Ausschnitt von der Uhrzeit des Testrechners ab.
        CalendarClock.fixed = Calendar.current.date(bySettingHour: 9, minute: 41, second: 0, of: .now)
        write("starting")
        var waited = 0
        while waited < 600, model()?.active?.sync?.lastOutcome == nil {
            try? await Task.sleep(for: .milliseconds(100))
            waited += 1
        }
        // Keine weiteren Abgleiche während der Aufnahmen: der Stand bleibt ruhig.
        model()?.active?.sync?.stop()
        try? await Task.sleep(for: .milliseconds(800))
        // Vorab geladene Dokumente und Fotos („Auf dem Gerät verfügbar“) abwarten, höchstens ein paar Sekunden.
        var offlineWaited = 0
        while offlineWaited < 60, let offline = model()?.active?.sync?.offline, offline.revision == 0 || offline.isLoading {
            try? await Task.sleep(for: .milliseconds(100))
            offlineWaited += 1
        }
        let heartbeat = Task { await watchStalls() }
        defer { heartbeat.cancel() }
        for scene in scenes {
            longestStall = 0
            // „…-quer“: gleicher Bildschirm im Querformat (iPad; gedreht wird der Simulator vom Skript).
            // „…-schmal“: gleicher Bildschirm in der Breite eines geteilten Bildschirms (iPad).
            let (base, landscape, narrow) = Self.parse(scene)
            requestOrientation(landscape: landscape)
            prepare(base, model: model())
            await applyRole(base, model: model())
            if base == "uebertragung" || base == "sync-warteschlange" { await queueSamples(model: model()) }
            let pad = UIDevice.current.userInterfaceIdiom == .pad
            if landscape, pad { try? await Task.sleep(for: .milliseconds(900)) }
            width = !pad ? nil : narrow ? Self.narrowWidth : landscape && !isLandscape ? Self.landscapeWidth : nil
            current = base
            // iPad: Split-Ansicht lädt Liste und Bauakte nebeneinander, Bereiche und Blätter öffnen sich auf dem
            // CI-Simulator deutlich später (sonst standen noch Platzhalter oder die Übergangsanimation im Bild).
            let padExtra = UIDevice.current.userInterfaceIdiom == .pad ? 1800 : 0
            try? await Task.sleep(for: .milliseconds(Self.settleMilliseconds(narrow ? base : scene) + padExtra))
            writeOrientation()
            write("ready:\(scene)")
            var polls = 0
            while polls < 900 {
                writeOrientation()
                if FileManager.default.fileExists(atPath: nextURL.path()) {
                    try? FileManager.default.removeItem(at: nextURL)
                    break
                }
                try? await Task.sleep(for: .milliseconds(100))
                polls += 1
            }
        }
        current = nil
        width = nil
        write("done")
    }

    /// Längster Stillstand des Hauptthreads im aktuellen Bildschirm in Millisekunden.
    private var longestStall = 0

    /// Meldet sich alle 50 ms; kommt die Meldung zu spät, stand die Oberfläche solange still. Das Skript schreibt den Wert zum Bild.
    private func watchStalls() async {
        let clock = ContinuousClock()
        var last = clock.now
        while !Task.isCancelled {
            try? await Task.sleep(for: .milliseconds(50))
            let now = clock.now
            let gap = last.duration(to: now) - .milliseconds(50)
            last = now
            let milliseconds = Int(gap.components.seconds) * 1000 + Int(gap.components.attoseconds / 1_000_000_000_000_000)
            if milliseconds > longestStall {
                longestStall = milliseconds
                try? Data("\(milliseconds)".utf8).write(to: URL.documentsDirectory.appending(path: "shot-stall"), options: .atomic)
            }
        }
    }

    /// Zustand außerhalb der Ansichten (z. B. Wartung des Servers).
    private func prepare(_ scene: String, model: AppModel?) {
        let sync = model?.active?.sync
        // „update-hinweis“, „update-erforderlich“, „update-neu“: App-Update (Hinweis, Sperre, Neuerungen).
        model?.updates.simulate(scene)
        // „sitzung-beendet“: Passwort nur nach echtem Sitzungsende – mit Grund.
        model?.notice = scene == "sitzung-beendet"
            ? SessionEnd.passwordChanged.message + " Ihre Daten auf diesem Gerät bleiben erhalten."
            : nil
        // „archiv-oeffnen“: Original kommt erst nach der Aufnahme (Ladeanzeige im Bild); „archiv-fehler“: Archivserver weg.
        DemoSwitches.shared.archiveDelay = scene == "archiv-oeffnen" ? .seconds(60) : .milliseconds(1500)
        DemoSwitches.shared.archiveDown = scene == "archiv-fehler"
        if scene.hasPrefix("wartung") {
            sync?.simulateMaintenance("Update auf Version 0.3, voraussichtlich bis 7:30 Uhr.")
        } else {
            sync?.simulateMaintenance(nil)
        }
        // „hinweise“, „hinweis-detail“: Störung, geplante Wartung (übermorgen 22:00–23:30 Uhr) und eine Information.
        // „systemupdate-ankuendigung|-update|-abschluss“: Update-Ablauf (Countdown-Leiste bzw. Wartungsbildschirm).
        // „wartung-offen“: laufende Wartung ohne Sperre der Apps (Hinweis auf „Heute“).
        sync?.simulateNotices(scene.hasPrefix("hinweis") ? Self.demoNotices()
            : scene == "wartung-offen" ? Self.openMaintenance()
            : scene.hasPrefix("systemupdate-") ? Self.updateNotices(String(scene.dropFirst("systemupdate-".count))) : nil)
        // „stoerung“: Backup- und Archivserver ausgefallen, Server seit 12 Minuten nicht erreichbar (Nur Ansicht).
        if scene.hasPrefix("stoerung") {
            let now = Date()
            sync?.simulateHealth(SystemHealth(
                backupTarget: SystemHealth.Target(configured: true, reachable: false, lastSuccessAt: now.addingTimeInterval(-31 * 3600), severity: "critical"),
                archive: SystemHealth.Target(configured: true, reachable: false, lastSuccessAt: now.addingTimeInterval(-9 * 86400), severity: "warning")))
            sync?.simulateOutage(minutes: 12)
        } else {
            sync?.simulateHealth(nil)
            sync?.simulateOutage(minutes: nil)
        }
    }

    /// „…-bauarbeiter“: als Bauarbeiter (Standardrolle „Baustelle“) ohne Bearbeiten, Kunden und Dokumente, mit Chat; danach wieder
    /// die Rechte der Demo (Bauleitung).
    private func applyRole(_ scene: String, model: AppModel?) async {
        let worker = scene.hasSuffix("-bauarbeiter")
        guard worker != DemoSwitches.shared.siteWorker, let store = model?.active?.sync?.store else { return }
        DemoSwitches.shared.siteWorker = worker
        _ = await MyPermissions(store: store).load(using: model?.active?.client)
        // Chat-Reiter und Chat-Knopf richten sich nach „Chat nutzen“ (Status des Servers; Bauarbeiter haben es).
        await model?.active?.sync?.refreshChat()
    }

    /// „uebertragung“, „sync-warteschlange“: ohne Verbindung warten drei Fotos und ein Tagebucheintrag auf dem Gerät.
    private var queuedSamples = false

    private func queueSamples(model: AppModel?) async {
        guard let sync = model?.active?.sync, let service = model?.active?.service else { return }
        if !queuedSamples, let bauakte = ((try? await service.bauakten()) ?? []).first(where: { $0.status == .inProgress }) {
            queuedSamples = true
            for caption in ["Einbau, Bad OG", "Einbau, Flur EG", "Nachher, Küche"] {
                _ = try? await service.addPhoto(UITestSupport.samplePhoto(), to: bauakte.id, capturedAt: .now, caption: caption)
            }
            _ = try? await service.addDiaryEntry(NewDiaryEntry(day: CalendarDay.string(.now), text: "Estrich im EG eingebracht."), to: bauakte.id)
        }
        sync.simulateOutage(minutes: 1)
        await sync.refreshSummary()
    }

    private static func updateNotices(_ scene: String) -> SystemNotices? {
        let (phase, left): (String, Double) = switch scene {
        case "update": ("update", 38)
        case "abschluss": ("finish", 52)
        default: ("announce", 47)
        }
        let now = Date.now
        let json = """
        {"announcements":[],"maintenance":null,"serverTime":null,"update":{"id":"shot-update","phase":"\(phase)","fromVersion":"1.0.15",
         "targetVersion":"1.0.16","startedAt":"\(APIDate.format(now.addingTimeInterval(-90)))","phaseStartedAt":"\(APIDate.format(now.addingTimeInterval(left - 60)))",
         "phaseEndsAt":"\(APIDate.format(now.addingTimeInterval(left)))"}}
        """
        return try? JSONCoding.decoder.decode(SystemNotices.self, from: Data(json.utf8))
    }

    private static func openMaintenance() -> SystemNotices? {
        let json = """
        {"announcements":[],"maintenance":{"active":true,"message":"Umzug des Servers.","startsAt":"\(APIDate.format(Date.now.addingTimeInterval(-600)))",
         "endsAt":"\(APIDate.format(Date.now.addingTimeInterval(3000)))","adminsMayWork":true,"lockApps":false},"serverTime":null}
        """
        return try? JSONCoding.decoder.decode(SystemNotices.self, from: Data(json.utf8))
    }

    private static func demoNotices() -> SystemNotices? {
        let calendar = Calendar.current
        let day = calendar.date(byAdding: .day, value: 2, to: calendar.startOfDay(for: .now)) ?? .now
        let start = calendar.date(bySettingHour: 22, minute: 0, second: 0, of: day) ?? day
        let end = start.addingTimeInterval(90 * 60)
        let json = """
        {"announcements":[
           {"id":"shot-crit","title":"Störung beim E-Mail-Versand","text":"Ausgehende E-Mails werden derzeit verzögert zugestellt. Die Störung wird behoben, Nachrichten gehen nicht verloren.","severity":"critical","startsAt":null,"endsAt":null,"source":"console"},
           {"id":"shot-info","title":"Räume per Foto erfassen","text":"Im Bereich Räume lassen sich Maße aus einem Foto übernehmen.","severity":"info","startsAt":null,"endsAt":"\(APIDate.format(Date.now.addingTimeInterval(5 * 86_400)))","source":"instance"}],
         "maintenance":{"active":false,"message":"Update auf Version 0.3. EstrichONE ist in dieser Zeit nicht erreichbar. Bitte vorher abgleichen.","startsAt":"\(APIDate.format(start))","endsAt":"\(APIDate.format(end))","adminsMayWork":true,"source":"instance"},
         "serverTime":null}
        """
        return try? JSONCoding.decoder.decode(SystemNotices.self, from: Data(json.utf8))
    }

    /// Blätter und Seitenwechsel brauchen etwas länger, bis alles steht.
    private static func settleMilliseconds(_ scene: String) -> Int {
        // Filtermenü der Listen öffnet sich nach dem Laden (ListFilter.swift, `ShotMenuOpener`).
        // Kalender: Blätter (Termin, Neu, Auswahl, Suche) erscheinen nach dem ersten Stand und brauchen ihre Animation.
        if scene.hasPrefix("kalender") {
            let views = ["kalender", "kalender-liste", "kalender-tag", "kalender-tag-gescrollt", "kalender-3tage", "kalender-woche", "kalender-woche-gross", "kalender-monat", "kalender-monat-leer", "kalender-monate"]
            return views.contains(scene) ? 3600 : 5200
        }
        if scene.hasSuffix("-filter") { return 3200 }
        if scene.hasPrefix("postfach") { return scene.hasSuffix("detail") ? 3600 : 3200 }
        // Übertragungszeile erscheint erst nach einem Moment (kurze Übertragungen blenden sie nicht ein).
        if scene == "uebertragung" || scene == "sync-warteschlange" { return 5200 }
        if scene == "abnahme-unterschrift" { return 3800 }
        // Portal lädt online (Baustellen, dann die Baustelle mit Karte).
        if scene.hasPrefix("portal") { return 3600 }
        // Neue Baustelle: Beispieleingaben, freie Kolonne und Karte; „fertig“ legt an und überträgt.
        if scene.hasPrefix("neu-fertig") { return 6600 }
        if scene.hasPrefix("neu-") { return 5200 }
        let sheets = ["hinweis-detail", "bauakte-erfassen", "erstbegehung", "abnahme", "foto-", "tagebuch-", "kamera", "mangel-neu", "messung-neu", "raum", "basisdaten-", "abschnitt-", "kontakt-neu", "dispo-", "abwesenheit-", "tankbeleg", "bauakte-anforderung", "bauakte-materialliste"]
        // Stundenzettel laden online: Liste, dann der Stundenzettel, für „-tag“ zusätzlich das Blatt eines Tages.
        // „-tag-weiter“ blättert im Blatt noch einen Tag weiter, „-bearbeiten“ setzt den Fokus in eine Zelle der Tabelle.
        if scene.hasPrefix("stundenzettel") {
            if scene == "stundenzettel" { return 3200 }
            if scene.hasSuffix("tag-weiter") { return 6600 }
            return scene.hasSuffix("tag") || scene.hasSuffix("bearbeiten") ? 5200 : 4400
        }
        // Akkordpflege lädt alle übergebenen Stundenzettel, danach öffnet sich die Person, der Tag oder die Baustelle.
        if scene.hasPrefix("akkord") { return scene.hasPrefix("akkord-tag") ? 6200 : 5200 }
        // Tagesbericht: Bereich öffnen, dann den Bericht (Fotos und Unterschrift laden nach).
        if scene == "tagebuch-detail" { return 4600 }
        // Bautagebuch: Vorschau mit Verfassern und Miniaturen lädt nach dem Öffnen des Bereichs.
        if scene == "bereich-tagebuch" { return 4400 }
        // Baustellenliste bis zum Knopf „Archiv“ rollen.
        if scene == "baustellen-archiv" { return 3200 }
        // Liste aller Materialanforderungen lädt online.
        if scene.hasPrefix("material-") { return 3600 }
        // Materialbedarf: Artikel, Stand und Beispielzeilen laden nach dem Öffnen (auch im Querformat).
        if scene == "bauakte-anforderung-zeile" || scene == "bauakte-anforderung-verlauf" { return 5600 }
        if scene.hasPrefix("bauakte-anforderung") { return 4200 }
        // Bearbeitung der Bauakte: Akte und Formular laden, dann das Fenster (quer dauert es länger).
        if scene.hasPrefix("basisdaten-"), scene.hasSuffix("-quer") { return 5600 }
        if scene.hasPrefix("bauakte-bearbeiten") { return 5600 }
        if scene.hasSuffix("-quer") { return 3200 }
        if scene.hasPrefix("basisdaten-") || scene.hasPrefix("abschnitt-") { return 4200 }
        // Unterhaltung: Verlauf lädt nach dem Öffnen (sonst stand teils noch die Ladeanzeige im Bild).
        if scene.hasPrefix("chat-verlauf") { return 4200 }
        // Bereiche öffnen sich nach dem Laden der Bauakte per Navigation – die Animation braucht etwas länger.
        if scene.hasPrefix("bereich-") || scene == "protokoll" || scene == "tagesberichte-liste" || scene.hasPrefix("chat") { return 2800 }
        // Bauakte: Inhalt, Formular und Planung laden nacheinander (sonst stand teils noch der Platzhalter im Bild).
        // Blatt „Einplanen“: Kolonnen und Auslastung des Tages laden nach dem Öffnen.
        if scene == "bauakte-einplanen" || scene == "bauakte-mitarbeiter" || scene.hasPrefix("bauakte-termin") { return 4200 }
        // Blatt „Einsatz anlegen“ aus der Disposition: Tag laden, Blatt öffnen, Personen und Kolonnen im Blatt laden.
        if scene == "besetzung-einplanen" { return 4400 }
        // Dasselbe Blatt mit internem Bereich (VERW): zusätzlich die Bereiche laden.
        if scene == "besetzung-verw" { return 5600 }
        // Personen eines Einsatzes bzw. Einsatz einer Person: Tag laden, dann das Blatt.
        if scene.hasPrefix("besetzung-") { return 3600 }
        // Materialanforderung: Artikel und Stand laden nach dem Öffnen.
        if scene.hasPrefix("bauakte-anforderung") || scene == "bauakte-materialliste" { return 4200 }
        // Rechnungsplan: Bauakte, dann Lexware Office und Plan online, dann die Seite.
        if scene.hasPrefix("rechnungsplan") { return 4400 }
        // Beleg zuordnen: Bauakte, Lexware Office, Blatt und Vorschläge laden nacheinander.
        if scene == "lexware-zuordnen" { return 5200 }
        // Aufmaß: Bauakte, Blatt, Liste und Aufmaß laden nacheinander.
        if scene.hasPrefix("aufmass") { return 5600 }
        // Kundenkarte mit Lexware Office: Karte, dann Stand, Verknüpfung und Belege online, dann Blättern zum Abschnitt.
        if scene == "kundenkarte-lexware" { return 4400 }
        // Kundenkarte, dann das Blatt „Anschrift bearbeiten“.
        if scene == "kundenkarte-adresse" { return 3800 }
        // Per E-Mail senden: Bauakte, Rechte, dann Blatt mit Empfängern und Vorlagen vom Server.
        if scene == "bauakte-email" { return 4400 }
        if scene.hasPrefix("bauakte") { return 3000 }
        // Ausgelagerte Akte: Liste, dann Bereich; beim Fehler zusätzlich Wartezeit des Archivs und Banner.
        if scene == "archiv-fehler" { return 5200 }
        if scene.hasPrefix("archiv-") { return 3600 }
        if scene == "kontakt-neu" || scene.hasPrefix("dispo-") { return 3400 }
        // Helpdesk der IT: Ticket bzw. Anleitung öffnen sich nach dem Laden der Liste (Anleitung zusätzlich nach den Stammdaten).
        if scene == "meldung-it" || scene == "meldung-aufnehmen" { return 3400 }
        if scene == "meldung-anleitung" { return 4600 }
        if scene == "anfrage-detail" { return 3800 }
        return sheets.contains { scene.hasPrefix($0) } ? 2800 : 2000
    }

    /// „…-quer“: Querformat bei der Szene anfragen. Auf dem CI-Runner dreht sich der Simulator weder über Tastenkürzel
    /// (Bedienungshilfen-Recht fehlt) noch über XCUIDevice; die Anfrage der App ist der verbleibende Weg.
    private func requestOrientation(landscape: Bool) {
        guard UIDevice.current.userInterfaceIdiom == .pad,
              let scene = UIApplication.shared.connectedScenes.compactMap({ $0 as? UIWindowScene }).first else { return }
        let isLandscape = scene.effectiveGeometry.interfaceOrientation.isLandscape
        guard landscape != isLandscape else { return }
        scene.requestGeometryUpdate(.iOS(interfaceOrientations: landscape ? .landscapeRight : .portrait)) { error in
            print("ScreenshotDirector: Ausrichtung nicht geändert: \(error.localizedDescription)")
        }
    }

    private var isLandscape: Bool {
        UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first?.effectiveGeometry.interfaceOrientation.isLandscape ?? false
    }

    private func writeOrientation() {
        let scene = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first
        let value = switch scene?.effectiveGeometry.interfaceOrientation {
        case .landscapeLeft: "landscapeLeft"
        case .landscapeRight: "landscapeRight"
        case .portraitUpsideDown: "portraitUpsideDown"
        default: "portrait"
        }
        try? Data(value.utf8).write(to: orientationURL, options: .atomic)
    }

    private func write(_ text: String) {
        let temporary = folder.appending(path: "shot-state.tmp")
        do {
            try Data(text.utf8).write(to: temporary)
            try? FileManager.default.removeItem(at: stateURL)
            try FileManager.default.moveItem(at: temporary, to: stateURL)
        } catch {
            print("ScreenshotDirector: \(error)")
        }
    }
}
#endif

/// Screenshot-Modus (nur Debug): App auf die Breite eines geteilten Bildschirms begrenzen, rechts davon eine graue Fläche
/// wie für die zweite App; „…-quer“ ohne Drehung verkleinert in voller Breite. Größenklasse und sicherer Bereich bleiben die des iPad.
struct ShotWidthFrame: ViewModifier {
    let width: CGFloat?

    func body(content: Content) -> some View {
        if let width, width > 1000 {
            // Querformat ohne Drehung: Aufteilung wie auf dem gedrehten iPad (4:3), verkleinert auf die Breite des Bildschirms.
            GeometryReader { proxy in
                content
                    .frame(width: width, height: width * 0.72)
                    .scaleEffect(proxy.size.width / width, anchor: .topLeading)
                    .frame(width: proxy.size.width, height: proxy.size.height, alignment: .topLeading)
            }
            .background(Color(uiColor: .systemGray3).ignoresSafeArea())
        } else if let width {
            content
                .frame(width: width)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(Color(uiColor: .systemGray3).ignoresSafeArea())
        } else {
            content
        }
    }
}

/// Dieselbe Begrenzung für den Inhalt eines Vollbildfensters.
private struct ShotWidthInherited: ViewModifier {
    @Environment(\.shotWidth) private var width

    func body(content: Content) -> some View {
        content.modifier(ShotWidthFrame(width: width))
    }
}

extension View {
    func shotWidthFrame() -> some View { modifier(ShotWidthInherited()) }
}
