import AVFoundation
import UniformTypeIdentifiers
import AVKit
import SwiftUI

/// Ton beim Abspielen von Videos wie in der Fotos-App: Kategorie „Wiedergabe“ (Film), damit der Ton auch bei
/// eingeschaltetem Stummschalter läuft und nicht von einer vorherigen Aufnahme (Diktat, Kamera) stumm bleibt.
/// Nach dem Schließen gilt wieder die vorherige Einstellung, andere Apps (Musik) dürfen weiterspielen.
@MainActor
enum VideoAudio {
    private static var users = 0
    private static var previous: (category: AVAudioSession.Category, mode: AVAudioSession.Mode, options: AVAudioSession.CategoryOptions)?

    /// Vor dem Abspielen aufrufen; jeder Aufruf braucht ein passendes `end()`.
    static func begin() {
        users += 1
        guard users == 1 else { return }
        let session = AVAudioSession.sharedInstance()
        previous = (session.category, session.mode, session.categoryOptions)
        do {
            try session.setCategory(.playback, mode: .moviePlayback, options: [])
            try session.setActive(true)
        } catch {
            // Ohne Wiedergabe-Sitzung spielt das Video mit der Standardeinstellung weiter.
        }
    }

    /// Nach dem Schließen des Videos: Sitzung freigeben und die vorherige Kategorie wiederherstellen.
    static func end() {
        guard users > 0 else { return }
        users -= 1
        guard users == 0 else { return }
        let session = AVAudioSession.sharedInstance()
        try? session.setActive(false, options: .notifyOthersOnDeactivation)
        if let previous {
            // Eine liegen gebliebene Aufnahme-Kategorie (Diktat) nicht zurückholen: sonst bliebe die App stumm.
            if previous.category == .record {
                try? session.setCategory(.soloAmbient, mode: .default, options: [])
            } else {
                try? session.setCategory(previous.category, mode: previous.mode, options: previous.options)
            }
        }
        previous = nil
    }
}

/// Video mit Ton (AVPlayer, nicht stumm); setzt die Audio-Sitzung für die Dauer der Anzeige.
struct SoundVideoPlayer: View {
    let url: URL

    @State private var player: AVPlayer?

    var body: some View {
        VideoPlayer(player: player)
            .onAppear {
                VideoAudio.begin()
                let player = AVPlayer(url: url)
                player.isMuted = false
                player.volume = 1
                self.player = player
                player.play()
            }
            .onDisappear {
                player?.pause()
                player = nil
                VideoAudio.end()
            }
    }
}

/// Für QuickLook-Vorschauen beliebiger Dateien: ist die angezeigte Datei ein Video, läuft der Ton wie in der Fotos-App.
private struct VideoAudioForPreview: ViewModifier {
    let url: URL?
    @State private var active = false

    func body(content: Content) -> some View {
        content
            .onChange(of: url) { _, new in update(isVideo: new.map(Self.isVideo) ?? false) }
            .onDisappear { update(isVideo: false) }
    }

    private func update(isVideo: Bool) {
        if isVideo, !active {
            active = true
            VideoAudio.begin()
        } else if !isVideo, active {
            active = false
            VideoAudio.end()
        }
    }

    static func isVideo(_ url: URL) -> Bool {
        UTType(filenameExtension: url.pathExtension)?.conforms(to: .movie) ?? false
    }
}

extension View {
    /// Ton für Videos in einer QuickLook-Vorschau (`quickLookPreview`).
    func videoAudio(for url: URL?) -> some View {
        modifier(VideoAudioForPreview(url: url))
    }
}
