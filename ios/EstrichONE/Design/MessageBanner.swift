import EstrichCore
import SwiftUI

/// Meldung oben (Fehler, Warnung, Erfolg, Hinweis). Fehler und Warnungen bleiben als Banner stehen, bis sie
/// geschlossen werden oder die nächste Aktion sie ersetzt; Erfolg und Hinweise erscheinen als schlanke Kapsel über dem
/// Inhalt und blenden nach wenigen Sekunden aus.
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

extension BannerMessage {
    /// Kurzmeldung (Erfolg, Hinweis): schlanke Kapsel über dem Inhalt, blendet selbst aus.
    var isToast: Bool { kind == .success || kind == .info }
}

/// Erhöhte, deckende Fläche für Meldungen (nie auf Glas): hell weiß, dunkel eine Stufe heller als der Hintergrund.
private enum MessageSurface {
    static let fill = Color.dynamic(light: 0xFFFFFF, dark: 0x2C2C2E)
    static let stroke = Color.dynamic(light: 0xDADDE3, dark: 0x3F3F44)
}

/// Kurzmeldung als kompakte Kapsel: Symbol in der Farbe der Art, Text, keine Schaltflächen. Antippen oder nach oben
/// wischen schließt sie; lange Texte und große Schrift brechen um (die Form bleibt dann eine abgerundete Fläche).
struct MessageToastView: View {
    let message: BannerMessage
    var identifier: String = "messageBanner"
    let onClose: () -> Void

    @ScaledMetric(relativeTo: .subheadline) private var height: CGFloat = 44

    var body: some View {
        HStack(spacing: Space.s) {
            Image(systemName: message.symbol)
                .font(.body.weight(.semibold))
                .symbolRenderingMode(.hierarchical)
                .foregroundStyle(message.foreground)
                .accessibilityHidden(true)
            Text(message.text)
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textPrimary)
                .multilineTextAlignment(.leading)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityLabel(message.announcement)
                .accessibilityIdentifier(identifier)
        }
        .padding(.leading, Space.m)
        .padding(.trailing, Space.l)
        .padding(.vertical, Space.s + 2)
        .frame(minHeight: height)
        .background(MessageSurface.fill, in: RoundedRectangle(cornerRadius: height / 2, style: .continuous))
        .overlay {
            RoundedRectangle(cornerRadius: height / 2, style: .continuous).strokeBorder(MessageSurface.stroke, lineWidth: 0.5)
        }
        .shadow(color: .black.opacity(0.14), radius: 18, y: 6)
        .contentShape(RoundedRectangle(cornerRadius: height / 2, style: .continuous))
        .onTapGesture(perform: onClose)
        .gesture(DragGesture(minimumDistance: 12).onEnded { value in
            if value.translation.height < -12 { onClose() }
        })
        .accessibilityElement(children: .combine)
        .accessibilityAction(named: "Meldung schließen", onClose)
        .accessibilityIdentifier("\(identifier)Container")
    }
}

/// Meldung, die stehen bleibt (Fehler, Warnung): deckende Karte mit Symbol, Text, ggf. „Erneut versuchen“ und
/// Schließen. Gleiche Formensprache wie die Kurzmeldung, die Farbe trägt nur das Symbol und eine feine Kante.
struct MessageBannerView: View {
    let message: BannerMessage
    var identifier: String = "messageBanner"
    let onClose: () -> Void

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            Image(systemName: message.symbol)
                .font(.body.weight(.semibold))
                .symbolRenderingMode(.hierarchical)
                .foregroundStyle(message.foreground)
                .padding(.top, 1)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: Space.xs) {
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
                    .padding(.bottom, -Space.s)
                    .accessibilityIdentifier("\(identifier)Retry")
                }
            }
            Button(action: onClose) {
                Image(systemName: "xmark")
                    .font(.caption.weight(.bold))
                    .foregroundStyle(Theme.textSecondary)
                    .frame(width: 26, height: 26)
                    .background(Theme.fill, in: Circle())
                    .frame(width: Size.minTap, height: Size.minTap)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .padding(.vertical, -Space.s - 1)
            .padding(.trailing, -Space.s)
            .accessibilityLabel("Meldung schließen")
            .accessibilityIdentifier("\(identifier)Close")
        }
        .padding(.leading, Space.m + 2)
        .padding(.trailing, Space.m)
        .padding(.vertical, Space.m)
        .background(MessageSurface.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
        .overlay {
            RoundedRectangle(cornerRadius: Radius.m, style: .continuous).strokeBorder(message.foreground.opacity(0.28), lineWidth: 1)
        }
        .shadow(color: .black.opacity(0.08), radius: 12, y: 4)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("\(identifier)Container")
    }
}

/// Zeigt Meldungen unter der Navigationsleiste (innerhalb eines NavigationStack an den Inhalt hängen).
/// Kurzmeldungen (Erfolg, Hinweis) schweben als Kapsel über dem Inhalt: nichts verschiebt sich, sie blenden nach
/// wenigen Sekunden aus (mit VoiceOver länger). Fehler und Warnungen bleiben stehen und rücken den Inhalt über
/// `safeAreaInset` nach unten, damit nichts verdeckt wird. VoiceOver kündigt jede Meldung an; Haptik je nach Art.
struct MessageBannerModifier: ViewModifier {
    @Binding var message: BannerMessage?
    var identifier: String

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.accessibilityVoiceOverEnabled) private var voiceOver
    @Environment(\.shotScene) private var shotScene

    private var transition: AnyTransition {
        reduceMotion ? .opacity : .move(edge: .top).combined(with: .opacity)
    }

    func body(content: Content) -> some View {
        content
            .safeAreaInset(edge: .top, spacing: 0) {
                if let message, !message.isToast {
                    MessageBannerView(message: message, identifier: identifier) { self.message = nil }
                        .padding(.horizontal, Space.l)
                        .padding(.top, Space.s)
                        .padding(.bottom, Space.xs)
                        .frame(maxWidth: 640)
                        .frame(maxWidth: .infinity)
                        .transition(transition)
                        .task(id: message.id) { await present(message) }
                }
            }
            .overlay(alignment: .top) {
                if let message, message.isToast {
                    MessageToastView(message: message, identifier: identifier) { self.message = nil }
                        .padding(.horizontal, Space.xl)
                        .padding(.top, Space.s)
                        .frame(maxWidth: 560)
                        .transition(transition)
                        .task(id: message.id) { await present(message) }
                }
            }
            .animation(reduceMotion ? .easeInOut(duration: 0.2) : .spring(response: 0.38, dampingFraction: 0.82), value: message)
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

    /// Ansage und ggf. Ausblenden; mit VoiceOver bleibt die Kurzmeldung länger stehen, damit die Ansage fertig wird.
    private func present(_ shown: BannerMessage) async {
        AccessibilityNotification.Announcement(shown.announcement).post()
        guard var delay = shown.autoDismissAfter else { return }
        if voiceOver { delay *= 2 }
        // Screenshot-Modus: stehen lassen, bis die Aufnahme fertig ist.
        if shotScene != nil { delay = .seconds(60) }
        try? await Task.sleep(for: delay)
        if message?.id == shown.id { message = nil }
    }
}

extension View {
    /// Meldungen oben: Kurzmeldung als Kapsel (Erfolg, Hinweis), Banner für Fehler und Warnungen.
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

    /// Kurzmeldung (z. B. „Gespeichert“); Fehler über denselben Weg erscheinen als Banner.
    func toast(_ message: Binding<BannerMessage?>) -> some View { messageBanner(message, identifier: "bauakteToast") }
}
