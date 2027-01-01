import EstrichCore
import SwiftUI
import UIKit

// MARK: Bildschirm bleibt an

/// Hält den Bildschirm an, solange erfasst wird (Kamera, Formulare, Unterschrift, Kundenansicht): Auf der Baustelle
/// soll das Gerät nicht mitten in der Eingabe abdunkeln oder sperren. Mehrere Ansichten können das gleichzeitig
/// verlangen; erst wenn die letzte verschwindet, gilt wieder die Einstellung des Systems.
@MainActor
final class ScreenAwake {
    static let shared = ScreenAwake()
    private var holders = 0

    func begin() {
        holders += 1
        UIApplication.shared.isIdleTimerDisabled = true
    }

    func end() {
        holders = max(0, holders - 1)
        if holders == 0 { UIApplication.shared.isIdleTimerDisabled = false }
    }
}

private struct KeepsScreenAwake: ViewModifier {
    func body(content: Content) -> some View {
        content
            .onAppear { ScreenAwake.shared.begin() }
            .onDisappear { ScreenAwake.shared.end() }
    }
}

extension View {
    /// Bildschirm bleibt an, solange diese Ansicht zu sehen ist.
    func keepsScreenAwake() -> some View {
        modifier(KeepsScreenAwake())
    }
}

// MARK: Entwürfe

/// Sichert die Eingaben eines Formulars laufend als Entwurf (kurz nach der letzten Änderung, beim Verlassen und wenn die
/// App in den Hintergrund geht) und bietet ihn beim nächsten Öffnen wieder an. Nach dem Sichern oder Verwerfen wird der
/// Entwurf entfernt. So geht bei einem Abbruch, einem Anruf oder einem Absturz nichts verloren.
@MainActor
final class DraftKeeper<Value: FieldDraft> {
    private let kind: String
    private var scope: UUID?
    private var store: DraftStore?
    private var isReady = false
    private var finished = false
    private var pending: Task<Void, Never>?
    private var latest: Value?

    init(kind: String) {
        self.kind = kind
    }

    /// Beim Öffnen des Formulars: gespeicherten Entwurf laden. Erst danach werden Änderungen gesichert.
    func restore(scope: UUID?, model: AppModel) async -> (value: Value, savedAt: Date)? {
        self.scope = scope
        defer { isReady = true }
        guard let localStore = model.active?.sync?.store else { return nil }
        let drafts = DraftStore(store: localStore)
        store = drafts
        return await drafts.load(Value.self, kind: kind, scope: scope)
    }

    /// Eingaben haben sich geändert: kurz danach sichern (die Datenbank wird bei jedem Schreiben neu verschlüsselt).
    func changed(_ value: Value) {
        guard isReady, !finished else { return }
        latest = value
        pending?.cancel()
        pending = Task { [weak self] in
            try? await Task.sleep(for: .milliseconds(1200))
            guard !Task.isCancelled else { return }
            await self?.write()
        }
    }

    /// Sofort sichern (Formular verschwindet, App geht in den Hintergrund).
    func flush() {
        guard isReady, !finished, latest != nil else { return }
        pending?.cancel()
        pending = Task { [weak self] in await self?.write() }
    }

    private func write() async {
        guard !finished, let latest, let store else { return }
        if latest.isEmpty {
            await store.discard(kind: kind, scope: scope)
        } else {
            await store.save(latest, kind: kind, scope: scope)
        }
    }

    /// Nach dem Sichern des Formulars oder wenn der Entwurf verworfen wird.
    func finish() async {
        finished = true
        pending?.cancel()
        await store?.discard(kind: kind, scope: scope)
    }

    /// Nach „Verwerfen“ des wiederhergestellten Entwurfs: weiter sichern, was neu eingegeben wird.
    func discardRestored() async {
        pending?.cancel()
        latest = nil
        await store?.discard(kind: kind, scope: scope)
    }
}

private struct DraftAutosave<Value: FieldDraft>: ViewModifier {
    let keeper: DraftKeeper<Value>
    let value: Value
    @Environment(\.scenePhase) private var scenePhase

    func body(content: Content) -> some View {
        content
            .onChange(of: value) { _, new in keeper.changed(new) }
            .onChange(of: scenePhase) { _, phase in
                if phase != .active { keeper.flush() }
            }
            .onDisappear { keeper.flush() }
    }
}

extension View {
    /// Eingaben laufend als Entwurf sichern (siehe `DraftKeeper`).
    func autosavesDraft<Value: FieldDraft>(_ keeper: DraftKeeper<Value>, value: Value) -> some View {
        modifier(DraftAutosave(keeper: keeper, value: value))
    }
}

/// Hinweis über einem Formular: Der Entwurf vom letzten Mal wurde wiederhergestellt, mit „Verwerfen“.
struct DraftRestoredNotice: View {
    let savedAt: Date
    let discard: () -> Void

    var body: some View {
        NoticeLine(tone: .info, text: "Entwurf von \(Self.stamp(savedAt)) wiederhergestellt.", symbol: "arrow.uturn.backward.circle.fill",
                   actionTitle: "Verwerfen", action: discard)
            .listRowInsets(EdgeInsets(top: Space.xs, leading: Space.xs, bottom: Space.xs, trailing: Space.xs))
            .listRowBackground(Color.clear)
            .accessibilityIdentifier("draftRestored")
    }

    /// „heute, 07:42 Uhr“, „gestern, 16:05 Uhr“, sonst „21.11., 16:05 Uhr“.
    static func stamp(_ date: Date, now: Date = .now) -> String {
        let calendar = Calendar.current
        let time = date.formatted(.dateTime.hour(.twoDigits(amPM: .omitted)).minute(.twoDigits)) + " Uhr"
        if calendar.isDate(date, inSameDayAs: now) { return "heute, \(time)" }
        if calendar.isDateInYesterday(date) { return "gestern, \(time)" }
        return date.formatted(.dateTime.day(.twoDigits).month(.twoDigits)) + ", \(time)"
    }
}
