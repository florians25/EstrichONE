import EstrichCore
import SwiftUI

/// Einheitlicher Zustand, wenn der Server gerade nicht liefert (gleich im Web und unter Android): Symbol, Titel, was
/// passiert ist, ob Gespeichertes nutzbar bleibt. Mit `onRetry` versucht die Ansicht es selbst erneut (Countdown) und bietet
/// „Erneut versuchen“; bei Serverfehlern die Fehlernummer mit „Fehlernummer kopieren“. „Zurück“ schließt die Seite,
/// „Erneut anmelden“ ruft `onSignIn`. Für jede Seite, die online lädt.
struct ServerStateView: View {
    let problem: ServerProblem
    /// Name des Bildschirms für die kopierten Details (keine Inhalte).
    var screen = ""
    var onRetry: (() async -> Void)?
    var onSignIn: (() -> Void)?

    @Environment(\.dismiss) private var dismiss
    @State private var copied = false
    @State private var attempt = 0
    @State private var left = ServerProblem.autoRetrySeconds(attempt: 0)
    @State private var retrying = false

    private var autoRetry: Bool { problem.retryable && onRetry != nil }

    var body: some View {
        ScrollView {
            VStack(spacing: Space.l) {
                IconBadge(symbol: Self.symbol(problem.kind), tint: tint, background: background, size: 56)
                    .padding(.top, Space.xxl)
                VStack(spacing: Space.s) {
                    Text(problem.title)
                        .font(Typo.title)
                        .foregroundStyle(Theme.textPrimary)
                        .multilineTextAlignment(.center)
                        .accessibilityAddTraits(.isHeader)
                    Text(problem.text)
                        .font(Typo.body)
                        .foregroundStyle(Theme.textPrimary)
                        .multilineTextAlignment(.center)
                        .fixedSize(horizontal: false, vertical: true)
                    Text(problem.hint)
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .multilineTextAlignment(.center)
                        .fixedSize(horizontal: false, vertical: true)
                    if let number = problem.shortRequestId {
                        Text("Fehlernummer: \(number)")
                            .font(Typo.meta.monospaced())
                            .foregroundStyle(Theme.textSecondary)
                            .multilineTextAlignment(.center)
                            .textSelection(.enabled)
                            .accessibilityIdentifier("serverStateNumber")
                    }
                }
                VStack(spacing: Space.s) {
                    if problem.actions.contains(.retry), onRetry != nil {
                        Button {
                            Task { await retry() }
                        } label: {
                            if retrying { ProgressView() } else { Label("Erneut versuchen", systemImage: "arrow.clockwise") }
                        }
                        .estrichButton(.primary, size: .regular, fullWidth: true)
                        .disabled(retrying)
                        .accessibilityIdentifier("serverStateRetry")
                    }
                    if problem.actions.contains(.signIn), let onSignIn {
                        Button(action: onSignIn) {
                            Label("Erneut anmelden", systemImage: "person.crop.circle")
                        }
                        .estrichButton(.primary, size: .regular, fullWidth: true)
                        .accessibilityIdentifier("serverStateSignIn")
                    }
                    if problem.actions.contains(.back) {
                        Button {
                            dismiss()
                        } label: {
                            Label("Zurück", systemImage: "chevron.backward")
                        }
                        .estrichButton(.secondary, size: .regular, fullWidth: true)
                        .accessibilityIdentifier("serverStateBack")
                    }
                    if problem.actions.contains(.copyDetails) {
                        Button {
                            UIPasteboard.general.string = problem.details(screen: screen)
                            copied = true
                        } label: {
                            Label(copied ? "Fehlernummer kopiert" : "Fehlernummer kopieren", systemImage: "doc.on.doc")
                        }
                        .estrichButton(.tertiary)
                        .accessibilityIdentifier("serverStateCopy")
                    }
                }
                if autoRetry {
                    Text("Automatischer Neuversuch in \(left) s")
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .monospacedDigit()
                }
            }
            .padding(.horizontal, Space.l)
            .padding(.bottom, Space.xxl)
            .frame(maxWidth: 440)
            .frame(maxWidth: .infinity)
        }
        .background(Theme.canvas)
        .accessibilityIdentifier("serverState")
        // Selbst erneut versuchen: erst nach 15, danach alle 30 Sekunden.
        .task(id: problem) {
            guard autoRetry else { return }
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(1))
                if Task.isCancelled { return }
                left -= 1
                if left <= 0 {
                    attempt += 1
                    await retry()
                }
            }
        }
    }

    private func retry() async {
        guard let onRetry, !retrying else { return }
        retrying = true
        left = ServerProblem.autoRetrySeconds(attempt: attempt)
        await onRetry()
        retrying = false
    }

    private var tint: Color {
        switch problem.kind {
        case .serverError: Theme.danger
        case .maintenance, .update, .timeout, .sessionExpired: Theme.warning
        default: Theme.textSecondary
        }
    }

    private var background: Color {
        switch problem.kind {
        case .serverError: Theme.dangerSoft
        case .maintenance, .update, .timeout, .sessionExpired: Theme.warningSoft
        default: Theme.fill
        }
    }

    static func symbol(_ kind: ServerProblem.Kind) -> String {
        switch kind {
        case .offline: "wifi.slash"
        case .unreachable: "icloud.slash"
        case .timeout: "clock.badge.exclamationmark"
        case .maintenance: "wrench.and.screwdriver.fill"
        case .update: "arrow.triangle.2.circlepath"
        case .serverError: "exclamationmark.octagon"
        case .sessionExpired: "lock"
        case .forbidden: "hand.raised"
        case .notFound: "magnifyingglass"
        }
    }
}

extension ServerProblem {
    /// Zustand zu einem Fehler mit Fehlernummer und Zeitüberschreitung des letzten Aufrufs.
    static func current(_ error: APIError) -> ServerProblem? {
        of(error, recent: RecentServerFailure.shared)
    }

    /// Zustand für die Leiste oben aus dem letzten Abgleich: nicht erreichbar oder Serverfehler (Wartung hat eine eigene Seite).
    static func current(_ outcome: SyncOutcome?) -> ServerProblem? {
        switch outcome {
        case .offline: current(APIError.offline)
        case let .failed(error): current(error).flatMap { $0.keepsLocalDataUsable ? $0 : nil }
        default: nil
        }
    }
}

#Preview("Serverfehler") {
    ServerStateView(problem: .serverError(status: 500, requestId: "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"),
                    screen: "Bauakte", onRetry: {})
}

#Preview("Nicht erreichbar") {
    ServerStateView(problem: .unreachable(), onRetry: {})
}

#Preview("Gelöscht") {
    ServerStateView(problem: .notFound())
}
