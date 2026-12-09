@preconcurrency import AVFoundation
import UIKit

/// Serienaufnahme mit AVCaptureSession (07, Abschnitt 3): ohne Rückfrage nach jedem Foto, JPEG mit EXIF
/// (docs/sync-protokoll.md, Abschnitt 6: Qualität 0,85).
final class CameraSession: NSObject, @unchecked Sendable, AVCapturePhotoCaptureDelegate {
    let session = AVCaptureSession()
    private let output = AVCapturePhotoOutput()
    private let queue = DispatchQueue(label: "de.estrichone.camera")
    private var configured = false
    /// Ergebnis jeder Auslösung in Aufnahmereihenfolge: JPEG, oder `nil`, wenn die Aufnahme fehlgeschlagen ist (damit
    /// die Kamera weiß, dass nichts mehr unterwegs ist).
    let photos: AsyncStream<Data?>
    private let continuation: AsyncStream<Data?>.Continuation

    override init() {
        (photos, continuation) = AsyncStream.makeStream(of: Data?.self)
        super.init()
    }

    static var isAvailable: Bool { AVCaptureDevice.default(for: .video) != nil }

    static func requestAccess() async -> Bool {
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .authorized: true
        case .notDetermined: await AVCaptureDevice.requestAccess(for: .video)
        default: false
        }
    }

    func start() {
        queue.async { [self] in
            if !configured {
                configure()
            }
            if !session.isRunning { session.startRunning() }
        }
    }

    func stop() {
        queue.async { [self] in
            if session.isRunning { session.stopRunning() }
        }
    }

    func capture() {
        queue.async { [self] in
            // Ohne aktive Videoverbindung (Kamera von einer anderen App belegt, iPad in Split View, Eingang nicht
            // hinzugefügt, Sitzung unterbrochen) wirft `capturePhoto` eine Objective-C-Ausnahme und beendet die App.
            guard session.isRunning, !session.isInterrupted, let connection = output.connection(with: .video),
                  connection.isEnabled, connection.isActive else {
                continuation.yield(nil)
                return
            }
            output.capturePhoto(with: makeSettings(), delegate: self)
        }
    }

    /// JPEG mit Qualität 0,85, wenn das Gerät es anbietet; sonst das Standardformat (der PhotoCompressor macht daraus
    /// JPEG). Ein nicht angebotenes Format oder ein nicht unterstützter Blitzmodus führte zu einer Ausnahme.
    private func makeSettings() -> AVCapturePhotoSettings {
        let settings = output.availablePhotoCodecTypes.contains(.jpeg)
            ? AVCapturePhotoSettings(format: [
                AVVideoCodecKey: AVVideoCodecType.jpeg,
                AVVideoCompressionPropertiesKey: [AVVideoQualityKey: 0.85],
            ])
            : AVCapturePhotoSettings()
        let flash: AVCaptureDevice.FlashMode = output.supportedFlashModes.contains(.auto) ? .auto : .off
        if output.supportedFlashModes.contains(flash) { settings.flashMode = flash }
        if settings.photoQualityPrioritization.rawValue > output.maxPhotoQualityPrioritization.rawValue {
            settings.photoQualityPrioritization = output.maxPhotoQualityPrioritization
        }
        return settings
    }

    private func configure() {
        session.beginConfiguration()
        if session.canSetSessionPreset(.photo) { session.sessionPreset = .photo }
        if let device = AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: .back),
           let input = try? AVCaptureDeviceInput(device: device), session.canAddInput(input) {
            session.addInput(input)
        }
        if session.canAddOutput(output) {
            session.addOutput(output)
            output.maxPhotoQualityPrioritization = .balanced
        }
        session.commitConfiguration()
        configured = true
    }

    func photoOutput(_ output: AVCapturePhotoOutput, didFinishProcessingPhoto photo: AVCapturePhoto, error: Error?) {
        // Läuft auf einer Warteschlange von AVFoundation: nur die threadsichere Fortsetzung des Streams verwenden.
        guard error == nil, let data = photo.fileDataRepresentation() else {
            continuation.yield(nil)
            return
        }
        continuation.yield(data)
    }
}
