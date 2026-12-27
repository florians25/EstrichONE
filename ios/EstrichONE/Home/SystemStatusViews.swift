import EstrichCore
import SwiftUI

/// Leiste oben auf allen Hauptseiten: rot bei Ausfall des Backup-Servers, gelb beim Archivserver (nur wenn eingerichtet),
/// darunter „Nur Ansicht“ nach 5 Minuten ohne Server. Ruhig, aber nicht zu übersehen; ohne Störung unsichtbar.
struct SystemStatusStrip: View {
    let sync: SyncController
    /// Dringende Systemhinweise (Störung, Wartung in Kürze) auf allen Reitern außer „Heute“ (dort als Karten).
    var showsNotices = true
    /// Öffnet die Störungsseite.
    var openOutage: (() -> Void)?
    @State private var confirmsOverride = false
    @State private var dismissals = NoticeDismissals.shared
    @State private var detail: NoticeItem?

    /// Nur Dringendes, das nicht ausgeblendet wurde; bei einer Sperre liegt die Sperrseite darüber.
    private var urgentNotices: [NoticeItem] {
        guard showsNotices else { return [] }
        return NoticePresentation.items(sync.notices, now: .now)
            .filter { NoticePresentation.showsInStrip($0, now: .now) && (!$0.isDismissible || !dismissals.keys.contains($0.id)) }
    }

    var body: some View {
        let banners = sync.healthBanners
        let longOffline = sync.connection.isLongOffline(at: .now)
        let notices = urgentNotices
        // Server gerade weg oder gestört (vor „Nur Ansicht“ nach 5 Minuten): Gespeichertes bleibt nutzbar, erneut versuchen.
        let problem = sync.isReadOnly || longOffline || sync.isRejectedByMaintenance ? nil : sync.serverFailure ?? ServerProblem.current(sync.lastOutcome)
        if !banners.isEmpty || sync.isReadOnly || longOffline || !notices.isEmpty || problem != nil {
            VStack(spacing: 0) {
                ForEach(notices) { item in
                    StripRow(tone: item.tone == .error ? .danger : .warning, symbol: item.symbol,
                             text: [item.title, item.relative].filter { !$0.isEmpty }.joined(separator: ", "),
                             actionTitle: "Details") { detail = item }
                        .accessibilityIdentifier("noticeStrip-\(item.kind.rawValue)")
                }
                ForEach(banners) { banner in
                    StripRow(tone: banner.level == .critical ? .danger : .warning,
                             symbol: banner.level == .critical ? "exclamationmark.octagon.fill" : "exclamationmark.triangle.fill",
                             text: banner.text)
                        .accessibilityIdentifier(banner.level == .critical ? "backupBanner" : "archiveBanner")
                }
                if let problem {
                    StripRow(tone: problem.kind == .serverError ? .danger : .neutral, symbol: ServerStateView.symbol(problem.kind),
                             text: "\(problem.title). Gespeichertes bleibt nutzbar.", actionTitle: openOutage == nil ? "Erneut versuchen" : "Details") {
                        if let openOutage { openOutage() } else { Task { await sync.run() } }
                    }
                    .accessibilityIdentifier("serverProblemStrip")
                }
                if sync.isReadOnly || longOffline {
                    TimelineView(.periodic(from: .now, by: 30)) { context in
                        readOnlyRow(now: context.date)
                    }
                }
            }
            // Farbe der ersten Zeile hinter der Statusleiste.
            .background(alignment: .top) {
                (notices.first.map { $0.tone == .error ? Theme.dangerSoft : Theme.warningSoft }
                    ?? banners.first.map { $0.level == .critical ? Theme.dangerSoft : Theme.warningSoft } ?? Theme.fill)
                    .ignoresSafeArea(edges: .top)
            }
            .readOnlyOverrideDialog(isPresented: $confirmsOverride, sync: sync)
            .sheet(item: $detail) { item in
                NoticeDetailSheet(item: item) { dismissals.dismiss(item.id) }
            }
        }
    }

    @ViewBuilder
    private func readOnlyRow(now: Date) -> some View {
        let since = OfflineDuration.text(since: sync.connection.lastContact, now: now)
        if sync.isReadOnly {
            StripRow(tone: .neutral, symbol: "eye", text: "Nur Ansicht. Seit \(since) keine Verbindung zum Server, Erfassen und Ändern sind gesperrt.",
                     actionTitle: "Trotzdem arbeiten") { confirmsOverride = true }
                .accessibilityIdentifier("readOnlyBanner")
        } else {
            StripRow(tone: .neutral, symbol: "wifi.exclamationmark", text: "Offline auf eigene Gefahr. Seit \(since) keine Verbindung.",
                     actionTitle: "Nur Ansicht") { sync.endReadOnlyOverride() }
                .accessibilityIdentifier("readOnlyOverriddenBanner")
        }
    }
}

/// Störungsseite der App: was los ist, was nutzbar bleibt, Fehlernummer und automatischer Neuversuch. Öffnet sich über „Details“ in
/// der Leiste und einmal von selbst, wenn der Server wiederholt mit einem Fehler antwortet; schließt sich, sobald er wieder liefert.
struct ServerOutageSheet: ViewModifier {
    let sync: SyncController?
    @Binding var isPresented: Bool

    private var problem: ServerProblem? {
        guard let sync, !sync.isRejectedByMaintenance else { return nil }
        return sync.serverFailure ?? ServerProblem.current(sync.lastOutcome)
    }

    func body(content: Content) -> some View {
        content
            .onChange(of: sync?.serverFailures ?? 0) { _, failures in
                if ServerProblem.opensPage(failures: failures) { isPresented = true }
            }
            .onChange(of: problem == nil) { _, solved in
                if solved { isPresented = false }
            }
            .sheet(isPresented: $isPresented) {
                if let problem, let sync {
                    ServerStateView(problem: problem, screen: "Abgleich", onRetry: { await sync.run() })
                        .safeAreaInset(edge: .bottom) {
                            Button("Offline weiterarbeiten") { isPresented = false }
                                .estrichButton(.secondary, size: .regular, fullWidth: true)
                                .frame(maxWidth: 440)
                                .padding(.horizontal, Space.l)
                                .padding(.vertical, Space.s)
                                .frame(maxWidth: .infinity)
                                .background(Theme.canvas)
                                .accessibilityIdentifier("outageContinue")
                        }
                }
            }
    }
}

/// „Trotzdem offline arbeiten (auf eigene Gefahr)“ mit Bestätigung.
extension View {
    func readOnlyOverrideDialog(isPresented: Binding<Bool>, sync: SyncController?) -> some View {
        confirmationDialog("Trotzdem offline arbeiten?", isPresented: isPresented, titleVisibility: .visible) {
            Button("Auf eigene Gefahr offline arbeiten", role: .destructive) { sync?.overrideReadOnly() }
                .accessibilityIdentifier("confirmReadOnlyOverride")
            Button("Abbrechen", role: .cancel) {}
        } message: {
            Text("Der Server ist seit über 5 Minuten nicht erreichbar. Neue Fotos und Änderungen bleiben nur auf diesem Gerät, bis die Verbindung wiederhergestellt ist. Geht das Gerät verloren oder wird die App gelöscht, sind diese Daten verloren. Andere sehen Ihre Änderungen erst danach.")
        }
    }
}

/// „12 Min.“, „2 Std. 5 Min.“
enum OfflineDuration {
    static func text(since: Date?, now: Date) -> String {
        guard let since else { return "einigen Minuten" }
        let minutes = max(1, Int(now.timeIntervalSince(since) / 60))
        if minutes < 60 { return "\(minutes) Min." }
        let hours = minutes / 60
        if hours >= 48 { return "\(hours / 24) Tagen" }
        return minutes % 60 == 0 ? "\(hours) Std." : "\(hours) Std. \(minutes % 60) Min."
    }
}

/// Eine Zeile der Statusleiste: volle Breite, getönte Fläche, feine Trennlinie unten.
struct StripRow: View {
    let tone: Callout.Tone
    let symbol: String
    let text: String
    var actionTitle: String?
    var action: (() -> Void)?

    var body: some View {
        HStack(alignment: .center, spacing: Space.s) {
            Image(systemName: symbol)
                .font(.footnote.weight(.semibold))
                .foregroundStyle(tone.foreground)
                .accessibilityHidden(true)
            Text(text)
                .font(.footnote.weight(tone == .danger ? .semibold : .regular))
                .foregroundStyle(Theme.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
            if let actionTitle, let action {
                // Sichtbar eine kleine Kapsel, getroffen wird eine Fläche von mindestens 44 pt (Handschuhe).
                Button(action: action) {
                    Text(actionTitle)
                        .font(.footnote.weight(.semibold))
                        .foregroundStyle(Theme.accent)
                        .padding(.horizontal, Space.s + 2)
                        .padding(.vertical, 5)
                        .background(Theme.surface, in: Capsule())
                        .fixedSize()
                        .frame(minWidth: Size.minTap, minHeight: Size.minTap)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .padding(.vertical, -Space.s)
            }
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity)
        .background(tone == .neutral ? Theme.fill : tone.background)
        .overlay(alignment: .bottom) { Rectangle().fill(Theme.separator).frame(height: 0.5) }
        .accessibilityElement(children: .combine)
    }
}

/// Sperre in einem eigenen Fenster über der App: verdeckt auch offene Blätter und die Kamera, Eingaben darunter bleiben stehen.
/// Update des Servers sperrt immer, Wartung nach dem Schalter „Apps sperren“ (``AppLockRule``).
struct SystemLockHost: View {
    @Environment(AppModel.self) private var model
    @State private var presenter = SystemLockPresenter()

    var body: some View {
        // Alle Zustände hier lesen, damit jede Änderung sofort wirkt; der Takt läuft nur während eines Updates (Ende der Ankündigung).
        let sync = model.screen == .home ? model.active?.sync : nil
        let update = sync?.update
        let maintenance = sync?.isMaintenanceLocked ?? false
        TimelineView(.animation(minimumInterval: 1, paused: update == nil)) { _ in
            let lock: SystemLock? = AppLockRule.updateLocks(update, now: .now) ? .update : maintenance ? .maintenance : nil
            Color.clear
                .onChange(of: lock, initial: true) { _, lock in presenter.show(lock, sync: sync, model: model) }
        }
        .onDisappear { presenter.show(nil, sync: nil, model: model) }
        .accessibilityHidden(true)
    }
}

enum SystemLock {
    case update, maintenance
}

@MainActor
final class SystemLockPresenter {
    private var window: UIWindow?
    private var shown: SystemLock?

    func show(_ lock: SystemLock?, sync: SyncController?, model: AppModel) {
        guard lock != shown else { return }
        shown = lock
        guard let lock, let sync else {
            window?.isHidden = true
            window = nil
            shown = nil
            return
        }
        guard let scene = UIApplication.shared.connectedScenes.compactMap({ $0 as? UIWindowScene }).first else {
            shown = nil
            return
        }
        // Tastatur schließen: Sie läge sonst über der Sperre.
        for window in scene.windows { window.endEditing(true) }
        let window = window ?? UIWindow(windowScene: scene)
        window.windowLevel = .normal + 1
        window.rootViewController = UIHostingController(rootView: SystemLockView(lock: lock, sync: sync).environment(model))
        window.isHidden = false
        self.window = window
    }
}

private struct SystemLockView: View {
    let lock: SystemLock
    let sync: SyncController

    var body: some View {
        switch lock {
        case .update: UpdateMaintenanceScreen(sync: sync)
        case .maintenance: MaintenanceLockView(sync: sync)
        }
    }
}

/// Wartung sperrt die App für alle außer Administratoren: Titel, Text, geplantes Ende und der Stand auf dem Gerät.
/// Nichts geht verloren – die Outbox bleibt, und nach dem Ende gibt sich die App selbst wieder frei.
struct MaintenanceLockView: View {
    let sync: SyncController
    @Environment(AppModel.self) private var model
    @State private var checking = false
    @State private var checkedAt = Date.now

    var body: some View {
        ZStack {
            Theme.canvas.ignoresSafeArea()
            ScrollView {
                VStack(spacing: Space.l) {
                    IconBadge(symbol: "wrench.and.screwdriver.fill", tint: Theme.warning, background: Theme.warningSoft, size: 56)
                        .padding(.top, Space.xxl)
                    VStack(spacing: Space.s) {
                        Text("Wartungsarbeiten")
                            .font(Typo.title)
                            .foregroundStyle(Theme.textPrimary)
                        Text(sync.maintenanceMessage ?? "EstrichONE wird gerade gewartet.")
                            .font(Typo.body)
                            .foregroundStyle(Theme.textSecondary)
                            .multilineTextAlignment(.center)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    VStack(spacing: 0) {
                        if sync.maintenanceEnd != nil {
                            row("Voraussichtlich bis", value: endText, symbol: "clock")
                            InsetDivider()
                        }
                        row("Auf diesem Gerät", value: pendingText, symbol: "lock.shield")
                        InsetDivider()
                        row("Zuletzt geprüft", value: checkedAt.shortTime + " Uhr", symbol: "arrow.clockwise")
                    }
                    .background(Theme.surface, in: RoundedRectangle(cornerRadius: Radius.l, style: .continuous))

                    Button {
                        Task { await check() }
                    } label: {
                        if checking { ProgressView() } else { Label("Erneut prüfen", systemImage: "arrow.clockwise") }
                    }
                    .estrichButton(.secondary)
                    .disabled(checking)
                    .accessibilityIdentifier("maintenanceRetry")

                    Text("Die App gibt sich nach der Wartung automatisch wieder frei. Ihre Daten bleiben verschlüsselt auf dem Gerät und werden danach übertragen.")
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .multilineTextAlignment(.center)
                        .fixedSize(horizontal: false, vertical: true)
                    if model.isDemo {
                        Button("Wartung beenden (Demo)") {
                            DemoSwitches.shared.maintenance = false
                            Task { await check() }
                        }
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.accent)
                    }
                }
                .padding(.horizontal, Space.l)
                .padding(.bottom, Space.xxl)
                .frame(maxWidth: 440)
                .frame(maxWidth: .infinity)
            }
        }
        .accessibilityIdentifier("maintenanceLock")
        // Kurz nach dem geplanten Ende selbst nachfragen (zusätzlich zum Abgleich alle 30 Sekunden).
        .task(id: sync.maintenanceEnd) {
            guard let end = sync.maintenanceEnd, end > .now else { return }
            try? await Task.sleep(for: .seconds(end.timeIntervalSinceNow + 5))
            await check()
        }
        .onChange(of: sync.revision) { _, _ in checkedAt = .now }
    }

    private var endText: String {
        guard let end = sync.maintenanceEnd else { return "unbekannt" }
        let time = end.shortTime + " Uhr"
        return Calendar.current.isDateInToday(end) ? time : end.formatted(.dateTime.weekday(.abbreviated).day().month(.abbreviated)) + ", " + time
    }

    private var pendingText: String {
        guard let summary = sync.summary else { return "Alles gesichert" }
        let count = summary.pendingOperations + summary.pendingUploads
        switch count {
        case 0: return "Alles übertragen"
        case 1: return "1 Änderung wartet sicher"
        default: return "\(count) Änderungen warten sicher"
        }
    }

    private func row(_ title: String, value: String, symbol: String) -> some View {
        HStack(spacing: Space.m) {
            Image(systemName: symbol)
                .font(.subheadline.weight(.medium))
                .foregroundStyle(Theme.textSecondary)
                .frame(width: 20)
                .accessibilityHidden(true)
            Text(title)
                .font(Typo.subhead)
                .foregroundStyle(Theme.textSecondary)
            Spacer(minLength: Space.s)
            Text(value)
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textPrimary)
                .multilineTextAlignment(.trailing)
        }
        .padding(.horizontal, Space.l)
        .frame(minHeight: 46)
        .accessibilityElement(children: .combine)
    }

    private func check() async {
        checking = true
        await sync.run()
        checkedAt = .now
        checking = false
    }
}
