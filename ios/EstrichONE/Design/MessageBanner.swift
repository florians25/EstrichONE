import EstrichCore
import SwiftUI

/// Meldung für das Banner oben (Fehler, Warnung, Erfolg, Hinweis). Fehler und Warnungen bleiben stehen, bis sie
/// geschlossen werden oder die nächste Aktion sie ersetzt; Erfolg und Hinweise blenden nach wenigen Sekunden aus.
/// Aus einem Text-Literal entsteht eine Erfolgsmeldung (`toast = "Gespeichert"`).
struct BannerMessage: Equatable, Identifiable, ExpressibleByStringLiteral, ExpressibleByStringInterpolation {
    typealias Kind = Feedback.Kind

    let id: String
    let kind: Kind
    let text: String
    /// „Erneut versuchen“ (z. B. Anmeldung ohne Verbindung); nur bei Fehlern und Warnungen.
    var retry: (@MainActor () -> Void)?

    /// `id` gleich lassen, wenn dieselbe Meldung erneut gesetzt wird (sonst neue Ansage und Animation).
    init(kind: Kind, text: String, id: String? = nil, retry: (@MainActor () -> Void)? = nil) {
        self.id = id ?? UUID().uuidString
        self.kind = kind
        self.text = text
        self.retry = retry
    }

    init(stringLiteral value: String) {
        self.init(kind: .success, text: value)
    }

    init(stringInterpolation: DefaultStringInterpolation) {
        self.init(kind: .success, text: String(stringInterpolation: stringInterpolation))
    }

    /// Rückmeldung aus EstrichCore (z. B. `Feedback.signIn(error)`); „Erneut versuchen“ nur, wenn sinnvoll.
    init(_ feedback: Feedback, id: String? = nil, retry: (@MainActor () -> Void)? = nil) {
        self.init(kind: feedback.kind, text: feedback.text, id: id, retry: feedback.retryable ? retry : nil)
    }

    static func error(_ text: String, retry: (@MainActor () -> Void)? = nil) -> BannerMessage { .init(kind: .error, text: text, retry: retry) }
    static func warning(_ text: String) -> BannerMessage { .init(kind: .warning, text: text) }
    static func success(_ text: String) -> BannerMessage { .init(kind: .success, text: text) }
    static func info(_ text: String) -> BannerMessage { .init(kind: .info, text: text) }

    static func == (lhs: BannerMessage, rhs: BannerMessage) -> Bool { lhs.id == rhs.id }

    /// Nach dieser Zeit ausblenden; `nil` = stehen lassen bis zum Schließen.
    var autoDismissAfter: Duration? {
        Feedback.autoDismissSeconds(for: kind).map { .seconds($0) }
    }

    var symbol: String {
        switch kind {
        case .error: "exclamationmark.octagon.fill"
        case .warning: "exclamationmark.triangle.fill"
        case .success: "checkmark.circle.fill"
        case .info: "info.circle.fill"
        }
    }

    var foreground: Color {
        switch kind {
        case .error: Theme.danger
        case .warning: Theme.warning
        case .success: Theme.success
        case .info: Theme.accent
        }
    }

    var background: Color {
        switch kind {
        case .error: Theme.dangerSoft
        case .warning: Theme.warningSoft
        case .success: Theme.successSoft
        case .info: Theme.accentSoft
        }
    }

    /// Ansage für VoiceOver: Art der Meldung vorweg.
    var announcement: String {
        switch kind {
        case .error: "Fehler: \(text)"
        case .warning: "Warnung: \(text)"
        case .success, .info: text
        }
    }
}

/// Banner oben: Symbol, Text, ggf. „Erneut versuchen“ und Schließen. Deckend (nie auf Glas), große Schrift bricht um.
struct MessageBannerView: View {
    let message: BannerMessage
    var identifier: String = "messageBanner"
    let onClose: () -> Void

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            Image(systemName: message.symbol)
                .font(.title3)
                .foregroundStyle(message.foreground)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: Space.s) {
                Text(message.text)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .accessibilityLabel(message.announcement)
                    .accessibilityIdentifier(identifier)
                if let retry = message.retry {
                    Button("Erneut versuchen") {
                        onClose()
                        retry()
                    }
                    .font(Typo.subheadStrong)
                    .tint(Theme.accent)
                    .frame(minHeight: Size.minTap)
                    .accessibilityIdentifier("\(identifier)Retry")
                }
            }
            Button(action: onClose) {
                Image(systemName: "xmark")
                    .font(.footnote.weight(.bold))
                    .foregroundStyle(Theme.textSecondary)
                    .frame(width: Size.minTap, height: Size.minTap)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .padding(.top, -Space.m)
            .padding(.trailing, -Space.s)
            .accessibilityLabel("Meldung schließen")
            .accessibilityIdentifier("\(identifier)Close")
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.m)
        .background(message.background, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
        .overlay {
            RoundedRectangle(cornerRadius: Radius.m, style: .continuous).strokeBorder(message.foreground.opacity(0.35), lineWidth: 1)
        }
        .shadow(color: .black.opacity(0.10), radius: 10, y: 3)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("\(identifier)Container")
    }
}

/// Zeigt eine Meldung oben unter der Navigationsleiste (innerhalb eines NavigationStack an den Inhalt hängen).
/// Über `safeAreaInset` rückt der Inhalt nach unten statt verdeckt zu werden; Tastatur und untere Knöpfe verdecken das
/// Banner nie. VoiceOver kündigt die Meldung an; Haptik je nach Art.
struct MessageBannerModifier: ViewModifier {
    @Binding var message: BannerMessage?
    var identifier: String

    func body(content: Content) -> some View {
        content
            .safeAreaInset(edge: .top, spacing: 0) {
                if let message {
                    MessageBannerView(message: message, identifier: identifier) { self.message = nil }
                        .padding(.horizontal, Space.l)
                        .padding(.top, Space.s)
                        .padding(.bottom, Space.xs)
                        .frame(maxWidth: 640)
                        .frame(maxWidth: .infinity)
                        .transition(.move(edge: .top).combined(with: .opacity))
                        .task(id: message.id) {
                            AccessibilityNotification.Announcement(message.announcement).post()
                            guard let delay = message.autoDismissAfter else { return }
                            try? await Task.sleep(for: delay)
                            if self.message?.id == message.id { self.message = nil }
                        }
                }
            }
            .animation(.spring(response: 0.35, dampingFraction: 0.85), value: message)
            .sensoryFeedback(trigger: message) { (_: BannerMessage?, new: BannerMessage?) -> SensoryFeedback? in
                guard let kind = new?.kind else { return nil }
                switch kind {
                case .error: return .error
                case .warning: return .warning
                case .success: return .success
                case .info: return nil
                }
            }
    }
}

extension View {
    /// Meldungsbanner oben (gemeinsame Komponente für Fehler, Warnungen und Erfolg).
    func messageBanner(_ message: Binding<BannerMessage?>, identifier: String = "messageBanner") -> some View {
        modifier(MessageBannerModifier(message: message, identifier: identifier))
    }

    /// Fehlertext als Banner oben (für Formulare mit `errorMessage: String?`); Schließen setzt den Text zurück.
    func errorBanner(_ text: Binding<String?>, identifier: String = "messageBanner", retry: (@MainActor () -> Void)? = nil) -> some View {
        messageBanner(Binding(
            get: { text.wrappedValue.map { BannerMessage(kind: .error, text: $0, id: "error:\($0)", retry: retry) } },
            set: { if $0 == nil { text.wrappedValue = nil } }
        ), identifier: identifier)
    }

    /// Bisherige Kurzmeldung: jetzt dasselbe Banner oben.
    func toast(_ message: Binding<BannerMessage?>) -> some View { messageBanner(message, identifier: "bauakteToast") }
}
