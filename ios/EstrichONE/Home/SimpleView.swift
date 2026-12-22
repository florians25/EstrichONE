import AVFoundation
import EstrichCore
import Observation
import SwiftUI

/// „Einfache Ansicht“ (Mehr, je Person): auf „Heute“ nur das, was auf der Baustelle zählt, mit klaren, ausgeschriebenen Knöpfen, Vorlesen und „Büro anrufen“. Alle Funktionen bleiben über die Reiter erreichbar.
/// Die Schriftgröße richtet sich wie überall nach den Einstellungen des Geräts. Gemerkt auf dem Gerät; auf Poolgeräten entscheidet jede Person selbst.
@MainActor
@Observable
final class SimpleMode {
    static let shared = SimpleMode()

    private static let usersKey = "simpleViewUsers"
    private static let answeredKey = "simpleViewAnswered"
    private static let phoneKey = "officePhone"

    private var users: Set<String>
    private var answered: Set<String>
    /// Telefonnummer des Betriebs für „Büro anrufen“, damit der Knopf auch ohne Netz da ist.
    private(set) var officePhone: String?

    private init() {
        let defaults = UserDefaults.standard
        users = Set(defaults.stringArray(forKey: Self.usersKey) ?? [])
        answered = Set(defaults.stringArray(forKey: Self.answeredKey) ?? [])
        officePhone = defaults.string(forKey: Self.phoneKey)
    }

    func isOn(_ user: UUID?) -> Bool {
        guard let user else { return false }
        return users.contains(user.uuidString)
    }

    /// Einmalige Frage auf „Heute“ noch offen?
    func isUnanswered(_ user: UUID?) -> Bool {
        guard let user else { return false }
        return !users.contains(user.uuidString) && !answered.contains(user.uuidString)
    }

    func set(_ on: Bool, for user: UUID?) {
        guard let user else { return }
        if on { users.insert(user.uuidString) } else { users.remove(user.uuidString) }
        UserDefaults.standard.set(users.sorted(), forKey: Self.usersKey)
        answer(user)
    }

    func answer(_ user: UUID?) {
        guard let user else { return }
        answered.insert(user.uuidString)
        UserDefaults.standard.set(answered.sorted(), forKey: Self.answeredKey)
    }

    /// Nummer vom Server übernehmen; im Demomodus nur anzeigen, nicht merken.
    func updateOfficePhone(_ phone: String?, remember: Bool) {
        let value = phone?.trimmingCharacters(in: .whitespacesAndNewlines)
        officePhone = value?.isEmpty == false ? value : nil
        guard remember else { return }
        UserDefaults.standard.set(officePhone, forKey: Self.phoneKey)
    }
}

/// Liest den Einsatz mit der deutschen Stimme des Geräts vor (ohne Internet).
@MainActor
@Observable
final class ReadAloud: NSObject {
    private(set) var isSpeaking = false
    @ObservationIgnored private var synthesizer: AVSpeechSynthesizer?

    func toggle(_ text: String) {
        if isSpeaking { stop() } else { start(text) }
    }

    func stop() {
        guard isSpeaking else { return }
        synthesizer?.stopSpeaking(at: .immediate)
        finished()
    }

    private func start(_ text: String) {
        let session = AVAudioSession.sharedInstance()
        // Auch bei stummgeschaltetem Gerät hörbar; Musik wird nur leiser.
        try? session.setCategory(.playback, mode: .spokenAudio, options: .duckOthers)
        try? session.setActive(true)
        let utterance = AVSpeechUtterance(string: text)
        utterance.voice = AVSpeechSynthesisVoice(language: "de-DE")
        utterance.rate = AVSpeechUtteranceDefaultSpeechRate * 0.9
        isSpeaking = true
        // Erst beim ersten Antippen anlegen (die Sprachausgabe zu laden kostet Zeit).
        let voice = synthesizer ?? AVSpeechSynthesizer()
        voice.delegate = self
        synthesizer = voice
        voice.speak(utterance)
    }

    private func finished() {
        isSpeaking = false
        try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
    }
}

extension ReadAloud: AVSpeechSynthesizerDelegate {
    nonisolated func speechSynthesizer(_ synthesizer: AVSpeechSynthesizer, didFinish utterance: AVSpeechUtterance) {
        Task { @MainActor in self.finished() }
    }
}

/// Großer Knopf über die ganze Breite: Symbol links, ganze Wörter statt Kürzel.
struct BigButton: View {
    let title: String
    let symbol: String
    var prominent = false
    let action: () -> Void

    var body: some View {
        if prominent {
            Button(action: action) { label }.buttonStyle(.borderedProminent)
        } else {
            Button(action: action) { label }.buttonStyle(.bordered)
        }
    }

    private var label: some View {
        HStack(spacing: Space.m) {
            Image(systemName: symbol)
                .font(.body)
                .frame(width: 28)
                .accessibilityHidden(true)
            Text(title)
                .font(.body.weight(.medium))
                .multilineTextAlignment(.leading)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .frame(minHeight: 36)
    }
}

/// Einmalige Frage auf „Heute“, ob die einfache Ansicht gewünscht ist; danach nur noch unter „Mehr“.
struct SimpleViewOffer: View {
    let accept: () -> Void
    let decline: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Space.m) {
            Text("Auf Heute nur das Wichtigste anzeigen?")
                .font(.headline)
            Text("Die einfache Ansicht zeigt Ihren Einsatz mit klaren Knöpfen. Sie können jederzeit unter Mehr wechseln.")
                .font(.subheadline)
                .foregroundStyle(.secondary)
            BigButton(title: "Ja, einschalten", symbol: "hand.tap", prominent: true, action: accept)
                .accessibilityIdentifier("simpleViewAccept")
            Button("Nein, so lassen", action: decline)
                .buttonStyle(.borderless)
                .frame(maxWidth: .infinity, minHeight: 44)
                .accessibilityIdentifier("simpleViewDecline")
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(.vertical, Space.xs)
    }
}

/// Der laufende bzw. nächste Einsatz in ganzen Sätzen, als zwei Listenzeilen: zuerst Zeit, Ort und Arbeit mit den Knöpfen für
/// den Weg (ohne Blättern sichtbar), dann „Noch zu tun“ mit den Knöpfen für die Arbeit auf der Baustelle.
struct SimpleJobRows: View {
    let job: TodayJob
    /// Bauakte liegt auf dem Gerät (sonst nur Öffnen, das lädt sie nach).
    var canCapture = true
    /// Kacheln mit Recht und Modul: bestimmt, ob Foto, Tagesbericht und Material erscheinen.
    let allowed: [StartTile]
    var openTasks: String?
    let reader: ReadAloud
    let perform: (TodayJobAction) -> Void

    private var facts: SimpleDay.Job {
        SimpleDay.Job(title: job.title, start: job.startText, end: job.endText, address: job.address, activity: job.activity,
                      colleagues: job.colleagues, openTasks: openTasks, notes: job.notes, warnings: job.warnings)
    }

    @ViewBuilder
    var body: some View {
        way
            .listRowSeparator(.hidden)
        work
            .listRowSeparator(.hidden)
            .id("simple-work")
    }

    private var way: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            Text(SimpleDay.timeText(start: job.startText, end: job.endText))
                .font(.headline)
                .foregroundStyle(Color.accentColor)
            Text(job.title)
                .font(.title3.bold())
                .accessibilityAddTraits(.isHeader)
            if let address = job.address { Text(address) }
            Text(job.activity)
            if let colleagues = SimpleDay.colleaguesText(job.colleagues) { Text(colleagues) }
            ForEach(job.warnings, id: \.self) { note("Achtung", text: $0, tint: Theme.warning) }
            VStack(spacing: Space.s) {
                if job.route != nil {
                    BigButton(title: "Zur Baustelle fahren", symbol: "arrow.triangle.turn.up.right.diamond.fill", prominent: true) { perform(.route) }
                        .accessibilityIdentifier("simpleRoute")
                }
                if job.phone != nil {
                    BigButton(title: job.contactName.map { "\($0) anrufen" } ?? "Baustelle anrufen", symbol: "phone.fill") { perform(.call) }
                        .accessibilityIdentifier("simpleCall")
                }
                BigButton(title: reader.isSpeaking ? "Vorlesen beenden" : "Vorlesen",
                          symbol: reader.isSpeaking ? "stop.fill" : "speaker.wave.2.fill") { reader.toggle(SimpleDay.spokenText(facts)) }
                    .accessibilityIdentifier("simpleRead")
            }
            .padding(.top, Space.xs)
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(.top, Space.xs)
    }

    private var work: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            if let openTasks { note("Noch zu tun", text: openTasks, tint: Theme.warning) }
            if let notes = job.notes?.compactText { note("Hinweis vom Büro", text: notes, tint: Theme.textSecondary) }
            VStack(spacing: Space.s) {
                if canCapture, allowed.contains(.photo) {
                    BigButton(title: "Foto machen", symbol: "camera.fill") { perform(.photo) }
                        .accessibilityIdentifier("simplePhoto")
                }
                if canCapture, allowed.contains(.diary) {
                    BigButton(title: "Tagesbericht schreiben", symbol: "book.fill") { perform(.diary) }
                        .accessibilityIdentifier("simpleDiary")
                }
                if canCapture, allowed.contains(.material) {
                    BigButton(title: "Material anfordern", symbol: "shippingbox.fill") { perform(.material) }
                        .accessibilityIdentifier("simpleMaterial")
                }
                BigButton(title: "Alles zur Baustelle ansehen", symbol: "folder.fill") { perform(.open) }
                    .accessibilityIdentifier("simpleOpen")
            }
            .padding(.top, Space.xs)
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(.bottom, Space.xs)
    }

    private func note(_ title: String, text: String, tint: Color) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title).font(.subheadline.weight(.semibold)).foregroundStyle(tint)
            Text(text)
        }
        .padding(.top, Space.xs)
        .accessibilityElement(children: .combine)
    }
}
