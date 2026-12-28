import EstrichCore
import PhotosUI
import SwiftUI
import UniformTypeIdentifiers

/// Fotos und Videos im Bautagebuch-Eintrag: mit der Kamera aufnehmen (Foto oder Video, höchstens 2 Minuten) oder aus der
/// Mediathek wählen. Jede Aufnahme wird sofort wie die Fotos der Bauakte auf dem Gerät gesichert und im Hintergrund
/// übertragen, auch ohne Verbindung (Fotos auf 3000 px, Videos auf 720p verkleinert). Der Eintrag verknüpft sie nur;
/// Entfernen löst die Verknüpfung, die Aufnahme bleibt in der Bauakte.
struct DiaryMediaSection: View {
    let bauakteId: UUID
    @Binding var attached: [UUID]
    @Binding var error: String?
    /// Überschrift aus Stammdaten › Tagesbericht.
    var title = "Fotos und Videos"

    @Environment(AppModel.self) private var model
    @State private var files: [UUID: FileItem] = [:]
    @State private var pickerItems: [PhotosPickerItem] = []
    @State private var capturing = false
    @State private var busy = 0

    private var videoCount: Int { attached.filter { files[$0]?.isVideo == true }.count }
    private var photoCount: Int { attached.count - videoCount }

    var body: some View {
        Section {
            if !attached.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: Space.s) {
                        ForEach(attached, id: \.self) { id in
                            if let file = files[id] {
                                AttachedDiaryMedia(file: file) { attached.removeAll { $0 == id } }
                            }
                        }
                    }
                    .padding(.vertical, Space.xs)
                }
                .accessibilityIdentifier("diaryMediaPreview")
            }
            if busy > 0 {
                HStack(spacing: Space.s) {
                    ProgressView()
                    Text("Aufnahme wird gesichert, Videos werden für die Übertragung verkleinert.")
                        .font(Typo.meta).foregroundStyle(Theme.textSecondary)
                }
            }
            if DiaryCameraView.isAvailable {
                Button { capturing = true } label: { Label("Foto oder Video aufnehmen", systemImage: "camera") }
                    .accessibilityIdentifier("diaryCameraButton")
                    // Die Kamera hängt an genau einer Zeile: Modifier am Section würden je Zeile wiederholt, mehrere
                    // Kameras gleichzeitig öffnen und sofort wieder schließen.
                    .fullScreenCover(isPresented: $capturing) {
                        DiaryCameraView { result in
                            capturing = false
                            guard let result else { return }
                            Task { await store(result) }
                        }
                        .ignoresSafeArea()
                    }
            }
            PhotosPicker(selection: $pickerItems, maxSelectionCount: 10, matching: .any(of: [.images, .videos])) {
                Label("Aus der Mediathek wählen", systemImage: "photo.on.rectangle")
            }
            .accessibilityIdentifier("diaryPickerButton")
            // Laden und Übernahme aus der Mediathek ebenfalls nur an einer Zeile (sonst mehrfach ausgeführt).
            .task(id: attached) { await loadFiles() }
            .onChange(of: pickerItems) { _, items in
                guard !items.isEmpty else { return }
                Task { await importPicked(items) }
            }
        } header: {
            Text(title)
        } footer: {
            Text("Videos höchstens 2 Minuten, sie werden vor dem Sichern verkleinert. Die Übertragung läuft im Hintergrund, auch ohne Verbindung.")
        }
    }

    private func loadFiles() async {
        guard let service = model.active?.service, !attached.isEmpty else { return }
        let all = (try? await service.files(of: bauakteId)) ?? []
        files = Dictionary(all.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
    }

    private func importPicked(_ items: [PhotosPickerItem]) async {
        pickerItems = []
        for item in items {
            if item.supportedContentTypes.contains(where: { $0.conforms(to: .movie) }) {
                guard let movie = try? await item.loadTransferable(type: PickedMovie.self) else {
                    error = "Ein Video konnte nicht aus der Mediathek geladen werden."
                    continue
                }
                await store(.movie(movie.url), imported: true)
            } else if let data = try? await item.loadTransferable(type: Data.self), UIImage(data: data) != nil {
                await store(.photo(data), imported: true)
            } else {
                error = "Ein Foto konnte nicht aus der Mediathek geladen werden."
            }
        }
    }

    private func store(_ media: DiaryCameraView.Captured, imported: Bool = false) async {
        guard let service = model.active?.service else { return }
        busy += 1
        defer { busy -= 1 }
        do {
            switch media {
            case .photo(let data):
                guard photoCount < NewDiaryEntry.maxPhotos else { throw SiteRecordError.tooManyMedia }
                let prepared = await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value
                let id = try await service.addPhoto(prepared, to: bauakteId, capturedAt: (imported ? PhotoOrigin(data).date : nil) ?? .now, caption: Self.caption)
                attached.append(id)
            case .movie(let url):
                defer { try? FileManager.default.removeItem(at: url) }
                guard videoCount < NewDiaryEntry.maxVideos else { throw SiteRecordError.tooManyMedia }
                guard let small = await VideoCompressor.compress(url) else {
                    error = "Das Video konnte nicht verarbeitet werden."
                    return
                }
                defer { try? FileManager.default.removeItem(at: small.url) }
                let data = try await Task.detached { try Data(contentsOf: small.url) }.value
                let id = try await service.addVideo(data, to: bauakteId, capturedAt: (imported ? small.recordedAt : nil) ?? .now, contentType: "video/mp4",
                                                    caption: Self.caption, durationSeconds: small.duration)
                attached.append(id)
            }
            model.active?.sync?.localChangeMade()
        } catch let problem as SiteRecordError {
            error = problem.message
        } catch is ReadOnlyModeError {
            error = ReadOnlyModeError.message
        } catch {
            self.error = "Die Aufnahme konnte nicht gesichert werden. Bitte freien Speicher prüfen."
        }
    }

    /// Beschriftung der Aufnahmen aus dem Bautagebuch (in der Bauakte und im Bericht erkennbar).
    static let caption = "Bautagebuch"
}

/// Vorschau einer verknüpften Aufnahme mit Länge (Videos) und Schaltfläche zum Entfernen.
private struct AttachedDiaryMedia: View {
    let file: FileItem
    let onRemove: () -> Void

    var body: some View {
        PhotoThumbnail(file: file, showsCaption: false)
            .frame(width: 84, height: 84)
            .overlay(alignment: .bottomTrailing) { DurationBadge(seconds: file.durationSeconds) }
            .overlay(alignment: .topLeading) {
                Button(action: onRemove) {
                    Image(systemName: "xmark.circle.fill")
                        .font(.title3)
                        .foregroundStyle(.white, .black.opacity(0.55))
                        .padding(2)
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Aus dem Eintrag entfernen")
            }
    }
}

/// Länge eines Videos als „m:ss“ auf der Miniatur.
struct DurationBadge: View {
    let seconds: Int?

    var body: some View {
        if let text = Self.text(seconds) {
            Text(text)
                .font(.caption2.weight(.semibold).monospacedDigit())
                .foregroundStyle(.white)
                .padding(.horizontal, 5)
                .padding(.vertical, 1)
                .background(.black.opacity(0.6), in: RoundedRectangle(cornerRadius: 4, style: .continuous))
                .padding(4)
                .accessibilityLabel("Länge \(text)")
        }
    }

    static func text(_ seconds: Int?) -> String? {
        guard let seconds, seconds > 0 else { return nil }
        let hours = seconds / 3600, minutes = (seconds % 3600) / 60, rest = seconds % 60
        return hours > 0 ? String(format: "%d:%02d:%02d", hours, minutes, rest) : String(format: "%d:%02d", minutes, rest)
    }
}

/// Miniaturen der verknüpften Fotos und Videos in der Tagebuchzeile; Tippen öffnet die Großansicht bzw. das Video.
struct DiaryMediaStrip: View {
    let files: [FileItem]
    var onOpen: ((FileItem) -> Void)?

    var body: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: Space.xs) {
                ForEach(files) { file in
                    Button { onOpen?(file) } label: {
                        PhotoThumbnail(file: file, showsCaption: false)
                            .frame(width: 64, height: 64)
                            .overlay(alignment: .bottomTrailing) { DurationBadge(seconds: file.durationSeconds) }
                    }
                    .buttonStyle(.plain)
                    .disabled(onOpen == nil)
                    .accessibilityLabel(file.isVideo ? "Video öffnen" : "Foto öffnen")
                }
            }
        }
        .accessibilityIdentifier("diaryMediaStrip")
    }
}

/// Systemkamera für Foto und Video (Umschalter in der Kamera); Videos höchstens 2 Minuten.
struct DiaryCameraView: UIViewControllerRepresentable {
    enum Captured {
        case photo(Data)
        case movie(URL)
    }

    /// Aus: nur Fotos (z. B. Fotos zum Mischplatz bei der Anlage einer Bauakte).
    var allowsVideo = true
    let onFinish: @MainActor (Captured?) -> Void

    static var isAvailable: Bool { UIImagePickerController.isSourceTypeAvailable(.camera) }

    func makeUIViewController(context: Context) -> UIImagePickerController {
        let picker = UIImagePickerController()
        picker.sourceType = .camera
        let available = UIImagePickerController.availableMediaTypes(for: .camera) ?? []
        picker.mediaTypes = (allowsVideo ? [UTType.image.identifier, UTType.movie.identifier] : [UTType.image.identifier]).filter(available.contains)
        picker.videoMaximumDuration = VideoCompressor.maxDuration
        // Aufnahme in Kameraqualität; gesichert wird die verkleinerte Fassung (VideoCompressor).
        picker.videoQuality = .typeHigh
        picker.delegate = context.coordinator
        return picker
    }

    func updateUIViewController(_ picker: UIImagePickerController, context: Context) {}

    func makeCoordinator() -> Coordinator { Coordinator(onFinish: onFinish) }

    final class Coordinator: NSObject, UIImagePickerControllerDelegate, UINavigationControllerDelegate, @unchecked Sendable {
        private let onFinish: @MainActor (Captured?) -> Void

        init(onFinish: @escaping @MainActor (Captured?) -> Void) {
            self.onFinish = onFinish
        }

        nonisolated func imagePickerController(_ picker: UIImagePickerController,
                                               didFinishPickingMediaWithInfo info: [UIImagePickerController.InfoKey: Any]) {
            var result: Captured?
            if let recorded = info[.mediaURL] as? URL {
                // Die Systemdatei wird nach der Rückgabe gelöscht, daher in den eigenen temporären Ordner verschieben.
                let copy = FileManager.default.temporaryDirectory.appending(path: "Aufnahme-\(UUID().uuidString).\(recorded.pathExtension)")
                if (try? FileManager.default.moveItem(at: recorded, to: copy)) != nil { result = .movie(copy) }
            } else if let image = info[.originalImage] as? UIImage, let data = PhotoCompressor.jpeg(from: image) {
                // Sofort auf höchstens 3000 px: ein 48-MP-Foto in voller Größe zu kodieren kostet Hunderte MB.
                result = .photo(data)
            }
            let captured = result
            MainActor.assumeIsolated { self.onFinish(captured) }
        }

        nonisolated func imagePickerControllerDidCancel(_ picker: UIImagePickerController) {
            MainActor.assumeIsolated { self.onFinish(nil) }
        }
    }
}
