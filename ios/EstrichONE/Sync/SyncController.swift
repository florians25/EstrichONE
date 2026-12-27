import EstrichCore
import Foundation
import Observation
import UIKit

/// Steuert die Synchronisation des angemeldeten Benutzers (15, Abschnitt 1): beim Anmelden und App-Start,
/// 2 Sekunden nach jeder lokalen Änderung, regelmäßig im Vordergrund und nach Fehlern mit wachsendem Abstand.
@MainActor
@Observable
final class SyncController {
    let store: LocalStore
    let files: FileVault
    /// Kleine Vorschauen, verschlüsselt mit Größenlimit (Raster und Listen auch offline).
    let thumbs: ThumbnailDiskCache
    /// Vorab geladene Dokumente und Fotos der heutigen und kommenden Einsätze („Auf dem Gerät verfügbar“).
    let offline: OfflineCenter
    private let engine: SyncEngine
    private let storageRoot: URL
    private let client: AuthorizedClient

    private(set) var summary: SyncSummary?
    private(set) var isRunning = false
    private(set) var lastOutcome: SyncOutcome?
    /// Störung auf dem Server (5xx), an der die letzten Abgleiche gescheitert sind, und wie viele hintereinander.
    private(set) var serverFailure: ServerProblem?
    private(set) var serverFailures = 0
    /// Wird nach jedem Lauf erhöht, damit Ansichten ihre Daten neu laden.
    private(set) var revision = 0
    /// Hinweise des Betreibers (Ankündigungen, Wartung); zuletzt abgerufener Stand.
    private(set) var notices: SystemNotices?

    /// Laufendes Update (Ankündigung mit Countdown, Update, Abschluss) – deploy/README.md „Update-Ablauf“.
    private(set) var update: UpdateMaintenance?
    /// Server während des Updates nicht erreichbar (Container werden getauscht): Wartungsbildschirm wartet weiter.
    private(set) var updateOffline = false
    private var updateSynced: String?
    private var updateBlocked = false
    private var noticeLoop: Task<Void, Never>?

    /// Zustand von Backup- und Archivserver (rote/gelbe Hinweise), zuletzt abgerufener Stand.
    private(set) var health: SystemHealth?
    /// Chat-Modul: aktiv und erlaubt, ungelesene Nachrichten (`nil`, solange unbekannt).
    private(set) var chat: ChatStatus?
    /// Microsoft Teams: Chat-Modus und Team „Baustellen“ (`nil` = Server ohne Teams-Anbindung oder unbekannt).
    private(set) var teams: TeamsStatus?
    /// Module der Suite (Systemeinstellungen › Module): abgeschaltete blendet die App aus. Offline gilt der letzte Stand.
    private(set) var modules: AppModules = .allOn
    /// „Nur Ansicht“ nach 5 Minuten ohne Server (Erfassen und Ändern gesperrt).
    private(set) var isReadOnly = false
    /// Zeitpunkt der letzten Serverantwort, die Übersteuerung „auf eigene Gefahr“ und ob der Server gerade fehlt.
    private(set) var connection = ReadOnlyPolicy()

    /// Was noch nicht beim Server ist, nach Art gezählt („3 Fotos warten auf Übertragung“).
    private(set) var transfer = TransferQueue()

    /// Fortschritt laufender Uploads (Bytes und Anzahl Dateien), solange etwas hochgeladen wird.
    private(set) var uploadProgress: (sent: Int64, total: Int64, files: Int)?

    private var debounce: Task<Void, Never>?
    private var loop: Task<Void, Never>?
    private var progressPoll: Task<Void, Never>?
    private var clock: Task<Void, Never>?
    /// Während eines Laufs kam eine lokale Änderung dazu: direkt danach noch einmal synchronisieren.
    private var rerunRequested = false
    private var consecutiveFailures = 0
    private var inMaintenance = false

    init(account: UnlockedAccount, client: AuthorizedClient, storage: AppStorage) throws {
        let directory = storage.userDirectory(account.user.id)
        store = try LocalStore.open(url: directory.appending(path: "data.sealed"), account: account)
        files = FileVault(directory: directory.appending(path: "files"), key: account.dataKey)
        thumbs = ThumbnailDiskCache(directory: directory.appending(path: "thumbs"), key: account.dataKey)
        storageRoot = storage.root
        engine = SyncEngine(store: store, transport: APISyncTransport(client: client), files: files)
        offline = OfflineCenter(store: store, client: client, service: BauakteService(store: store, files: files, userId: account.user.id))
        self.client = client
        // Reste abgebrochener Aufnahmen und Vorschauen (älter als ein Tag) entfernen – gespeicherte Fotos liegen nie dort.
        Task.detached(priority: .background) {
            _ = TemporaryFiles.clean(FileManager.default.temporaryDirectory, olderThan: Date.now.addingTimeInterval(-86_400))
        }
        let store = store
        Task { [weak self] in
            // Letzte Serververbindung aus der vorigen Sitzung: „Nur Ansicht“ auch nach einem Neustart ohne Netz.
            if let text = try? await store.meta(Self.lastContactKey), let date = APIDate.parse(text) {
                self?.restoreLastContact(date)
            }
            _ = try? await self?.offline.service.cachedDirectory()
            let modules = await ModuleSettingsStore(store: store).cached()
            self?.applyModules(modules)
        }
    }

    private static let lastContactKey = "last_server_contact"

    private func restoreLastContact(_ date: Date) {
        if connection.lastContact == nil { connection.lastContact = date }
    }

    var isOffline: Bool { lastOutcome == .offline }

    /// Wartung sperrt die App, wenn dort „Apps sperren“ eingeschaltet ist (nur Nicht-Administratoren bekommen 503 `MAINTENANCE`);
    /// die Outbox bleibt erhalten.
    var isMaintenanceLocked: Bool {
        AppLockRule.maintenanceLocks(rejected: isRejectedByMaintenance, notices: notices, now: .now)
    }

    /// Der Server weist die App wegen Wartung ab (gesperrt oder mit den Daten auf dem Gerät weiter nutzbar).
    var isRejectedByMaintenance: Bool {
        if case .maintenance = lastOutcome { return true }
        return false
    }

    /// Geplantes Ende der laufenden Wartung (aus den Systemhinweisen).
    var maintenanceEnd: Date? { notices?.maintenance.flatMap { $0.active ? $0.end : nil } }

    /// Rote/gelbe Hinweise zu Backup- und Archivserver, die jetzt gelten.
    var healthBanners: [HealthBanner] { health?.banners() ?? [] }

    /// „Trotzdem offline arbeiten (auf eigene Gefahr)“ – gilt bis zum nächsten erfolgreichen Abgleich.
    func overrideReadOnly() {
        connection.overridden = true
        DiagnosticsLog.shared.record("READ_ONLY_OVERRIDDEN")
        Task { await evaluateConnection() }
    }

    /// Übersteuerung zurücknehmen: wieder „Nur Ansicht“, solange der Server fehlt.
    func endReadOnlyOverride() {
        connection.overridden = false
        Task { await evaluateConnection() }
    }

    /// Lesemodus neu bewerten (alle 15 Sekunden und nach jedem Lauf) und an die lokale Datenhaltung weitergeben.
    func evaluateConnection(now: Date = .now) async {
        let readOnly = connection.isReadOnly(at: now)
        if readOnly != isReadOnly {
            isReadOnly = readOnly
            if readOnly {
                DiagnosticsLog.shared.record("READ_ONLY_ON")
            } else {
                DiagnosticsLog.shared.record("READ_ONLY_OFF")
            }
        }
        await store.setReadOnly(readOnly)
    }

    private func applyModules(_ fresh: AppModules) {
        if fresh != modules { modules = fresh }
    }

    /// Modulzustand vom Server (mit jeder Synchronisation); ohne Verbindung bleibt der zwischengespeicherte Stand.
    func refreshModules() async {
        applyModules(await ModuleSettingsStore(store: store).load(using: client))
    }

    /// Einstellungen des Büros, die die App auswertet („Hinweis Erstbegehung fehlt“) und eigene Rechte: mit der
    /// Synchronisation höchstens jede Minute, nach der Rückkehr in den Vordergrund sofort. Offline bleibt der letzte Stand.
    func refreshOfficeSettings() async {
        if let last = officeSettingsFetchedAt, Date.now.timeIntervalSince(last) < 60 { return }
        officeSettingsFetchedAt = .now
        _ = await InspectionHintSetting(store: store).load(using: client)
        _ = await MyPermissions(store: store).load(using: client)
        // Verzeichnis: Namen ohne Verbindung und Kurzformen („F. Scheibel“), die im Betrieb eindeutig sind.
        if let people = try? await client.directoryUsers() { try? await offline.service.saveDirectory(people) }
    }

    /// Beim nächsten Lauf Einstellungen und Rechte sicher neu laden (z. B. nach der Rückkehr in den Vordergrund).
    func forceOfficeSettingsRefresh() {
        officeSettingsFetchedAt = nil
    }

    private var officeSettingsFetchedAt: Date?

    /// Chat-Status neu laden (Modul an/aus, ungelesen).
    func refreshChat() async {
        if let fresh = try? await client.chatStatus() {
            chat = fresh
            PushCenter.shared.setChatUnread(conversations: fresh.isAvailable ? fresh.unreadConversations : 0)
        }
        if let fresh = await client.teamsStatus() { teams = fresh }
    }

    /// Server in Wartung: Synchronisation pausiert, Arbeiten auf dem Gerät geht weiter.
    var maintenanceMessage: String? {
        if case let .maintenance(message) = lastOutcome {
            return message ?? notices?.maintenance?.message ?? "Der Server wird gewartet."
        }
        return nil
    }

    /// Hinweise neu laden (Start, Vordergrund, mit jeder Synchronisation). Ohne Verbindung bleibt der letzte Stand.
    func refreshNotices() async {
        if simulatingNotices { return }
        var fresh = try? await client.systemNotices()
        // Während eines Updates lässt sich das Zugriffstoken nicht erneuern: Hinweise dann ohne Anmeldung lesen.
        if fresh == nil { fresh = try? await client.systemNoticesAnonymously() }
        if let fresh {
            notices = fresh
            updateOffline = false
            applyUpdate(fresh.activeUpdate)
        } else {
            // API wird gerade getauscht: Der Stand des Updates liegt neben der API, die Sperre bleibt.
            if let state = try? await client.updateStatus() { applyUpdate(state) }
            if update != nil { updateOffline = true }
        }
        // Backup-/Archivstatus höchstens alle 5 Minuten (der Server speichert ihn zwischen), sofort nach dem Wiederverbinden.
        let reconnected = healthFetchedWhileUnreachable && !connection.unreachable
        if let last = healthFetchedAt, Date.now.timeIntervalSince(last) < 270, !reconnected { return }
        do throws(APIError) {
            health = try await client.systemHealth()
            healthFetchedAt = .now
            healthFetchedWhileUnreachable = false
        } catch {
            // Ohne Verbindung bleibt der letzte Stand.
            healthFetchedWhileUnreachable = true
        }
    }

    /// Beim nächsten Lauf den Backup-/Archivstatus sicher neu laden (z. B. nach einer Änderung im Demomodus).
    func forceHealthRefresh() {
        healthFetchedAt = nil
    }

    private var healthFetchedAt: Date?
    private var healthFetchedWhileUnreachable = false

    /// Screenshot-Modus gibt Hinweise vor: dann nicht vom Server überschreiben.
    private var simulatingNotices: Bool {
        #if DEBUG
        realNotices != nil
        #else
        false
        #endif
    }

    /// Update-Ablauf nachführen: In der Ankündigung sofort abgleichen; nach der Freigabe einmal abgleichen – der Server
    /// meldet dann „Sitzung beim Update beendet“, die App führt zur Anmeldung (Daten bleiben auf dem Gerät).
    private func applyUpdate(_ state: UpdateMaintenance?) {
        let previous = update
        update = state
        if let state {
            if UpdatePresentation.screen(state, now: .now).page { updateBlocked = true }
            if state.phase == "announce", updateSynced != state.id {
                updateSynced = state.id
                Task { await run() }
            }
        } else if previous != nil, updateBlocked {
            updateBlocked = false
            Task { await run() }
        }
    }

    func start() {
        loop?.cancel()
        startClock()
        // Systemhinweise und Update-Ablauf: alle 30 s, während eines Updates alle 5 s (Countdown, Freigabe).
        noticeLoop?.cancel()
        noticeLoop = Task { [weak self] in
            while !Task.isCancelled {
                let fast = self?.update != nil
                try? await Task.sleep(for: .seconds(fast ? 5 : 30))
                await self?.refreshNotices()
                await self?.checkMaintenanceStart()
            }
        }
        loop = Task { [weak self] in
            // Jeder Lauf mit Sichtbarkeitsliste: Rechteentzug und neu sichtbare Bauakten (z. B. eingeplant) sofort.
            await self?.run()
            while !Task.isCancelled {
                let delay = self?.nextDelay ?? 120
                try? await Task.sleep(for: .seconds(delay))
                await self?.run()
            }
        }
    }

    /// Eine Wartung hat begonnen: einmal sofort abgleichen, damit die App gleich im richtigen Zustand ist (statt erst nach 2 Minuten).
    private func checkMaintenanceStart() async {
        guard let window = notices?.maintenance, window.active, window.startsAt != maintenanceChecked else { return }
        maintenanceChecked = window.startsAt
        if !isRejectedByMaintenance { await run() }
    }

    private var maintenanceChecked: String?

    func stop() {
        noticeLoop?.cancel()
        noticeLoop = nil
        loop?.cancel()
        debounce?.cancel()
        clock?.cancel()
        loop = nil
        debounce = nil
        clock = nil
    }

    /// Uhr für „Nur Ansicht“: Die 5 Minuten laufen auch ohne neuen Abgleich ab.
    private func startClock() {
        clock?.cancel()
        clock = Task { [weak self] in
            while !Task.isCancelled {
                await self?.evaluateConnection()
                try? await Task.sleep(for: .seconds(15))
            }
        }
    }

    /// Nach einer lokalen Änderung: entprellt synchronisieren.
    func localChangeMade() {
        revision += 1
        Task { await refreshSummary() }
        debounce?.cancel()
        debounce = Task { [weak self] in
            try? await Task.sleep(for: .seconds(2))
            guard !Task.isCancelled else { return }
            await self?.run()
        }
    }

    /// Ausstehende Änderungen sofort übertragen und auf das Ergebnis warten, etwa bevor ein Ausdruck vom Server geholt wird, der die
    /// eben erfassten Zeilen enthalten soll (Materialliste). Ein laufender Abgleich wird abgewartet (höchstens 30 Sekunden).
    @discardableResult
    func pushNow() async -> SyncOutcome? {
        debounce?.cancel()
        debounce = nil
        var waited = 0
        while isRunning, waited < 150 {
            try? await Task.sleep(for: .milliseconds(200))
            waited += 1
        }
        await run(includeScope: false)
        return lastOutcome
    }

    func run(includeScope: Bool = true) async {
        if isRunning {
            rerunRequested = true
            return
        }
        isRunning = true
        startProgressPolling()
        var outcome = await engine.synchronize(includeScope: includeScope)
        while rerunRequested, outcome == .completed {
            rerunRequested = false
            outcome = await engine.synchronize(includeScope: false)
        }
        rerunRequested = false
        progressPoll?.cancel()
        // Erst die Hinweise, dann der Zustand: Ob die Wartung die App sperrt, steht im Hinweis.
        let rejected = if case .maintenance = outcome { true } else { false }
        if rejected { await refreshNotices() }
        let failure = await engine.serverFailure
        serverFailure = failure.flatMap { ServerProblem.systemFailure($0, requestId: RecentServerFailure.shared.last?.requestId) }
        serverFailures = serverFailure == nil ? 0 : serverFailures + 1
        lastOutcome = outcome
        // Nur Codes und Zahlen ins Diagnoseprotokoll (14, Abschnitt 3).
        switch outcome {
        case .completed: DiagnosticsLog.shared.record("SYNC_COMPLETED")
        case .offline: DiagnosticsLog.shared.record("SYNC_OFFLINE")
        case .retryLater: DiagnosticsLog.shared.record("SYNC_RETRY_LATER")
        case .maintenance: DiagnosticsLog.shared.record("SYNC_MAINTENANCE")
        case let .failed(error):
            DiagnosticsLog.shared.record("SYNC_FAILED", ["attempt": consecutiveFailures + 1])
            DiagnosticsLog.shared.recordError(code: error.code ?? "SYNC_FAILED")
        }
        // Wartung ist kein Fehler: kein wachsender Abstand und keine Fehlermeldungen, nur ruhiges Nachfragen.
        if case .maintenance = outcome {
            consecutiveFailures = 0
            inMaintenance = true
        } else {
            inMaintenance = false
            consecutiveFailures = outcome == .completed ? 0 : consecutiveFailures + 1
        }
        connection.record(outcome, at: .now)
        if let contact = connection.lastContact, !connection.unreachable {
            try? await store.setMeta(Self.lastContactKey, APIDate.format(contact))
        }
        await evaluateConnection()
        await refreshSummary()
        if !rejected { await refreshNotices() }
        if !rejected, outcome != .offline {
            await refreshChat()
            await refreshModules()
            await refreshOfficeSettings()
        }
        revision += 1
        isRunning = false
    }

    func refreshSummary() async {
        summary = try? await store.summary()
        await refreshUploadProgress()
    }

    /// Eine Bauakte sofort vollständig vom Server laden (z. B. nach „Mir zuweisen“ oder wenn sie noch fehlt).
    func load(bauakte id: UUID) async -> SyncOutcome {
        let outcome = await engine.load(bauakte: id)
        revision += 1
        return outcome
    }

    /// Abgelehnte Operation erneut senden (z. B. nach Klärung im Büro oder „Mir zuweisen“).
    func retry(_ operation: OutboxOperation) async {
        try? await store.retryRejected(operation)
        localChangeMade()
    }

    /// Fehlgeschlagene Uploads erneut versuchen.
    func retryUploads() async {
        _ = try? await store.retryFailedUploads()
        localChangeMade()
    }

    /// Beim Wechsel in den Hintergrund: noch laufende Übertragungen (z. B. Fotos) mit der Hintergrundzeit des
    /// Systems abschließen, statt sie bis zum nächsten Öffnen liegen zu lassen.
    func runInBackground() {
        guard summary.map({ !$0.isSettled }) ?? true else { return }
        let application = UIApplication.shared
        let task = BackgroundTask()
        task.identifier = application.beginBackgroundTask(withName: "EstrichONE-Synchronisation") {
            MainActor.assumeIsolated { task.end() }
        }
        Task {
            await run(includeScope: false)
            task.end()
        }
    }

    private func startProgressPolling() {
        progressPoll?.cancel()
        progressPoll = Task { [weak self] in
            while !Task.isCancelled {
                await self?.refreshUploadProgress()
                try? await Task.sleep(for: .seconds(1))
            }
        }
    }

    private func refreshUploadProgress() async {
        let uploads = (try? await store.uploads()) ?? []
        let queue = TransferQueue(uploads: uploads, operations: (try? await store.operations()) ?? [])
        if queue != transfer { transfer = queue }
        let active = uploads.filter { $0.state == .waiting || $0.state == .uploading }
        uploadProgress = active.isEmpty ? nil
            : (active.reduce(0) { $0 + $1.uploadedBytes }, active.reduce(0) { $0 + $1.size }, active.count)
    }

    #if DEBUG
    /// Screenshot-Modus: Wartung des Servers vortäuschen (`nil` beendet sie wieder).
    func simulateMaintenance(_ message: String?) {
        if let message {
            lastOutcome = .maintenance(message: message)
        } else if case .maintenance = lastOutcome {
            lastOutcome = .completed
        }
    }

    /// Screenshot-Modus: Server seit `minutes` Minuten nicht erreichbar (`nil` = verbunden).
    func simulateOutage(minutes: Double?) {
        if let minutes {
            connection = ReadOnlyPolicy(lastContact: Date.now.addingTimeInterval(-minutes * 60), unreachable: true)
            lastOutcome = .offline
        } else {
            connection = ReadOnlyPolicy(lastContact: .now)
            if lastOutcome == .offline { lastOutcome = .completed }
        }
        Task { await evaluateConnection() }
    }

    /// Screenshot-Modus: Systemhinweise vorgeben (`nil` stellt die vom Server wieder her).
    func simulateNotices(_ value: SystemNotices?) {
        if let value {
            if realNotices == nil { realNotices = .some(notices) }
            notices = value
            update = value.activeUpdate
        } else if let real = realNotices {
            notices = real
            update = real?.activeUpdate
            realNotices = nil
        }
    }

    private var realNotices: SystemNotices??

    /// Screenshot-Modus: Zustand der Sicherung vorgeben.
    func simulateHealth(_ value: SystemHealth?) {
        health = value
    }
    #endif

    /// Demomodus: Der Server ist seit über 5 Minuten weg (Vorführung von „Nur Ansicht“, ohne 5 Minuten zu warten).
    func backdateLastContact(minutes: Double) {
        connection.lastContact = Date.now.addingTimeInterval(-minutes * 60)
        Task { await evaluateConnection() }
    }

    /// 2 Minuten im Normalfall; nach Fehlern 1 s, 2 s, 4 s … bis 15 Minuten, mit Zufallsanteil.
    private var nextDelay: Double {
        // Wartung: alle 30 Sekunden nachfragen, damit die Sperre nach dem Ende zügig fällt.
        if inMaintenance { return 30 }
        guard consecutiveFailures > 0 else { return 120 }
        let base = min(900, pow(2, Double(consecutiveFailures - 1)))
        let delay = base + Double.random(in: 0...(base / 2))
        // Ohne Verbindung höchstens 30 Sekunden: „Nur Ansicht“ endet bald nach der Rückkehr des Servers.
        return connection.unreachable ? min(delay, 30) : delay
    }
}

/// Hintergrundzeit des Systems; wird genau einmal beendet.
@MainActor
private final class BackgroundTask {
    var identifier = UIBackgroundTaskIdentifier.invalid

    func end() {
        guard identifier != .invalid else { return }
        UIApplication.shared.endBackgroundTask(identifier)
        identifier = .invalid
    }
}

// MARK: Speicher (Mehr › Gerät, Server und App)

extension SyncController {
    /// Ordner, die EstrichONE außerhalb der Daten belegt: temporäre Dateien und der Zwischenspeicher des Systems.
    nonisolated static var scratchDirectories: [URL] { [FileManager.default.temporaryDirectory, URL.cachesDirectory] }

    /// Belegt durch EstrichONE und wie viel davon noch nicht hochgeladen ist (Berechnung im Hintergrund).
    func storageUsage() async -> StorageUsage {
        let root = storageRoot, thumbs = thumbs, scratchDirectories = Self.scratchDirectories
        let pending = (try? await store.pendingUploadBytes()) ?? 0
        let uploaded = ((try? await store.uploadedCopies()) ?? []).reduce(Int64(0)) { $0 + $1.size }
        return await Task.detached(priority: .utility) {
            let scratch = scratchDirectories.reduce(Int64(0)) { $0 + DirectorySize.bytes(at: $1) }
            let total = DirectorySize.bytes(at: root) + scratch
            return StorageUsage(total: total, pendingUpload: pending, releasable: uploaded + thumbs.size + scratch)
        }.value
    }

    /// „Cache leeren“: bereits hochgeladene Fotos und Videos, Vorschauen und temporäre Dateien entfernen. Noch nicht
    /// hochgeladene Daten bleiben immer (sie liegen verschlüsselt in der Ablage und stehen nicht auf „hochgeladen“).
    func clearCache(thumbnails: ThumbnailLoader?) async {
        _ = try? await engine.releaseUploadedCopies()
        await offline.clear()
        if let thumbnails { await thumbnails.clear() } else { thumbs.clear() }
        let scratchDirectories = Self.scratchDirectories
        await Task.detached(priority: .utility) {
            // Kurz vorher Angelegtes (z. B. ein Video, das gerade verkleinert wird) bleibt.
            let cutoff = Date.now.addingTimeInterval(-60)
            for directory in scratchDirectories { TemporaryFiles.clean(directory, olderThan: cutoff) }
        }.value
        URLCache.shared.removeAllCachedResponses()
        DiagnosticsLog.shared.record("CACHE_CLEARED")
        revision += 1
    }
}
