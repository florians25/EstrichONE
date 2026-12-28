@preconcurrency import AVFoundation
import UIKit

/// Drehung von Kamerabild und Foto (Apple `RotationCoordinator`): Auf dem iPhone ist die App auf das Hochformat festgelegt,
/// das Gerät wird aber auch quer gehalten; auf dem iPad dreht sich die Oberfläche mit.
@MainActor
final class CameraRotation {
    private var coordinator: AVCaptureDevice.RotationCoordinator?
    private var observation: NSKeyValueObservation?
    private weak var layer: AVCaptureVideoPreviewLayer?

    /// Winkel für das nächste Foto.
    var captureAngle: CGFloat? { coordinator?.videoRotationAngleForHorizonLevelCapture }

    func attach(to layer: AVCaptureVideoPreviewLayer) {
        guard coordinator == nil, let device = CameraSession.device else { return }
        let coordinator = AVCaptureDevice.RotationCoordinator(device: device, previewLayer: layer)
        self.coordinator = coordinator
        self.layer = layer
        observation = coordinator.observe(\.videoRotationAngleForHorizonLevelPreview, options: [.initial, .new]) { [weak self] _, _ in
            Task { @MainActor [weak self] in self?.apply() }
        }
    }

    func apply() {
        guard let layer, let angle = coordinator?.videoRotationAngleForHorizonLevelPreview, let connection = layer.connection,
              connection.isVideoRotationAngleSupported(angle), connection.videoRotationAngle != angle else { return }
        connection.videoRotationAngle = angle
    }
}

/// Serienaufnahme mit AVCaptureSession (07, Abschnitt 3): ohne Rückfrage nach jedem Foto, JPEG mit EXIF
/// (docs/sync-protokoll.md, Abschnitt 6: Qualität 0,85).
final class CameraSession: NSObject, @unchecked Sendable, AVCapturePhotoCaptureDelegate {
    let session = AVCaptureSession()
    private let output = AVCapturePhotoOutput()
    private let queue = DispatchQueue(label: "de.estrichone.camera")
    private var configured = false
    /// Alle weiteren Werte nur auf `queue`.
    private var continuation: AsyncStream<Data?>.Continuation?
    private var isWanted = false
    private var restarts = 0

    override init() {
        super.init()
        // Fehler der Sitzung (z. B. Mediendienste des Systems neu gestartet): Das Kamerabild bliebe sonst stehen.
        NotificationCenter.default.addObserver(self, selector: #selector(sessionFailed), name: Notification.Name("AVCaptureSessionRuntimeErrorNotification"), object: session)
    }

    deinit { NotificationCenter.default.removeObserver(self) }

    @objc private func sessionFailed(_ notification: Notification) {
        queue.async { [self] in
            guard isWanted, restarts < 3, !session.isRunning else { return }
            restarts += 1
            session.startRunning()
        }
    }

    static var device: AVCaptureDevice? { AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: .back) }

    static var isAvailable: Bool { AVCaptureDevice.default(for: .video) != nil }

    static func requestAccess() async -> Bool {
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .authorized: true
        case .notDetermined: await AVCaptureDevice.requestAccess(for: .video)
        default: false
        }
    }

    /// Startet die Kamera und wartet, bis sie läuft (vorher ginge eine Auslösung verloren). Liefert das Ergebnis jeder
    /// Auslösung in Aufnahmereihenfolge: JPEG, oder `nil`, wenn die Aufnahme fehlgeschlagen ist (damit die Kamera weiß,
    /// dass nichts mehr unterwegs ist). Jeder Start hat einen eigenen Strom: Ein beendeter nimmt keine Fotos mehr an.
    func start() async -> AsyncStream<Data?> {
        let (stream, continuation) = AsyncStream.makeStream(of: Data?.self)
        await withCheckedContinuation { (started: CheckedContinuation<Void, Never>) in
            queue.async { [self] in
                self.continuation?.finish()
                self.continuation = continuation
                isWanted = true
                restarts = 0
                if !configured { configure() }
                if !session.isRunning { session.startRunning() }
                started.resume()
            }
        }
        return stream
    }

    func stop() {
        queue.async { [self] in
            isWanted = false
            if session.isRunning { session.stopRunning() }
        }
    }

    /// `angle`: Drehung des Geräts, damit quer aufgenommene Fotos nicht auf der Seite liegen.
    func capture(angle: CGFloat?) {
        queue.async { [self] in
            // Ohne aktive Videoverbindung (Kamera von einer anderen App belegt, iPad in Split View, Eingang nicht
            // hinzugefügt, Sitzung unterbrochen) wirft `capturePhoto` eine Objective-C-Ausnahme und beendet die App.
            guard session.isRunning, !session.isInterrupted, let connection = output.connection(with: .video),
                  connection.isEnabled, connection.isActive else {
                continuation?.yield(nil)
                return
            }
            if let angle, connection.isVideoRotationAngleSupported(angle) { connection.videoRotationAngle = angle }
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
        if let device = Self.device,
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
        // Läuft auf einer Warteschlange von AVFoundation.
        let data = error == nil ? photo.fileDataRepresentation() : nil
        queue.async { [self] in _ = continuation?.yield(data) }
    }
}
