@preconcurrency import AVFoundation
import EstrichCore
import PhotosUI
import SwiftUI

/// Fotos zu einem Feld der Basisdaten (z. B. Mischplatz) bei der Anlage: direkt mit der Kamera aufgenommen oder aus der
/// Mediathek gewählt und vorgemerkt, gespeichert werden sie nach dem Anlegen mit der Bauakte (offline möglich, über die
/// Warteschlange der Fotos). Vorschau mit Entfernen.
struct FieldPhotoDrafts: View {
    let title: String
    @Binding var photos: [Data]
    /// „Foto aufnehmen“: Die Kamera öffnet die Liste (``FieldPhotoCamera``), nicht diese Zeile; ohne Kamera `nil`.
    var onCamera: (() -> Void)?
    @State private var picked: [PhotosPickerItem] = []
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            if !photos.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: Space.s) {
                        ForEach(Array(photos.enumerated()), id: \.offset) { index, data in
                            ZStack(alignment: .topTrailing) {
                                DraftPhotoThumbnail(data: data)
                                    .frame(width: 88, height: 66)
                                .clipShape(RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                                Button {
                                    photos.remove(at: index)
                                } label: {
                                    Image(systemName: "xmark.circle.fill")
                                        .font(.title3)
                                        .foregroundStyle(.white, .black.opacity(0.55))
                                }
                                .buttonStyle(.plain)
                                .padding(2)
                                .accessibilityLabel("Foto \(index + 1) entfernen")
                            }
                        }
                    }
                }
            }
            // Zwei eigene Schaltflächen (umrandet): In einer Listenzeile löst so nur die angetippte aus, nicht beide.
            // Nebeneinander nur in breiter Darstellung. Kein ViewThatFits: Es legt beide Varianten an, zwei Auswahlfelder der
            // Mediathek am selben Zustand schlossen auf dem iPhone das Anlageblatt.
            let layout = sizeClass == .regular && !typeSize.isAccessibilitySize
                ? AnyLayout(HStackLayout(spacing: Space.s)) : AnyLayout(VStackLayout(alignment: .leading, spacing: Space.s))
            layout { addButtons }
                .disabled(photos.count >= FieldPhotos.max)
            if !photos.isEmpty {
                Text(photos.count == 1 ? "1 Foto wird mit der Bauakte gespeichert." : "\(photos.count) Fotos werden mit der Bauakte gespeichert.")
                    .font(.footnote)
                    .foregroundStyle(Theme.textSecondary)
            }
        }
        .onChange(of: picked) { _, items in
            guard !items.isEmpty else { return }
            Task {
                for item in items {
                    guard let data = try? await item.loadTransferable(type: Data.self), UIImage(data: data) != nil else { continue }
                    let prepared = await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value
                    if photos.count < FieldPhotos.max { photos.append(prepared) }
                }
                picked = []
            }
        }
    }

    @ViewBuilder
    private var addButtons: some View {
        // Simulator ohne Kamera: nur für Bildschirmfotos sichtbar, damit die Aufnahme dort zu sehen ist.
        if let onCamera, DiaryCameraView.isAvailable || shotScene != nil {
            Button { onCamera() } label: {
                Label("Foto aufnehmen", systemImage: "camera")
            }
            .buttonStyle(.bordered)
            .accessibilityIdentifier("fieldPhotosCamera")
        }
        // Titel vorher bestimmen: Die Beschriftung des Auswahlfelds ist eine Sendable-Closure.
        let libraryTitle = photos.isEmpty ? "Aus der Mediathek" : "Weitere aus der Mediathek"
        PhotosPicker(selection: $picked, maxSelectionCount: max(1, FieldPhotos.max - photos.count), matching: .images) {
            Label(libraryTitle, systemImage: "photo.on.rectangle")
        }
        .buttonStyle(.bordered)
        .accessibilityLabel("Fotos zum \(title) aus der Mediathek wählen")
        .accessibilityIdentifier("fieldPhotosAdd")
    }

}

/// Kamera für Fotos zu einem Feld (Mischplatz) bei der Anlage. Hängt an der Liste, nicht an einer Zeile: Blätter und
/// Hinweise in Listenzeilen öffneten bzw. schlossen sich je Zeile oder setzten das Anlageblatt zurück.
/// Nur, wenn eine Kamera vorhanden ist; ohne Zugriff ein Hinweis mit Weg zu den Einstellungen statt der Kamera.
struct FieldPhotoCamera: ViewModifier {
    /// Feld (Schlüssel der Fotos), für das gerade aufgenommen wird.
    @Binding var target: String?
    let add: @MainActor (String, Data) -> Void
    @State private var capturing: String?
    @State private var denied = false
    @Environment(\.openURL) private var openURL

    func body(content: Content) -> some View {
        content
            .onChange(of: target) { _, key in
                guard let key else { return }
                target = nil
                guard DiaryCameraView.isAvailable else { return }
                switch AVCaptureDevice.authorizationStatus(for: .video) {
                case .denied, .restricted: denied = true
                default: capturing = key
                }
            }
            .fullScreenCover(isPresented: Binding(get: { capturing != nil }, set: { if !$0 { capturing = nil } })) {
                DiaryCameraView(allowsVideo: false) { result in
                    let key = capturing
                    capturing = nil
                    guard let key, case .photo(let data)? = result else { return }
                    Task {
                        let prepared = await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value
                        add(key, prepared)
                    }
                }
                .ignoresSafeArea()
            }
            .alert("Kein Zugriff auf die Kamera", isPresented: $denied) {
                Button("Einstellungen öffnen") {
                    if let url = URL(string: UIApplication.openSettingsURLString) { openURL(url) }
                }
                Button("Abbrechen", role: .cancel) {}
            } message: {
                Text("Bitte den Zugriff auf die Kamera in den Einstellungen erlauben. Fotos aus der Mediathek lassen sich weiterhin wählen.")
            }
    }
}

/// Vorschau eines vorgemerkten Fotos: einmal klein dekodiert statt bei jedem Neuzeichnen in voller Größe (bis zu 20 Fotos
/// mit 3000 px kosteten sonst mehrere hundert MB Arbeitsspeicher).
private struct DraftPhotoThumbnail: View {
    let data: Data
    @State private var image: UIImage?

    var body: some View {
        ZStack {
            if let image {
                Image(uiImage: image).resizable().scaledToFill()
            } else {
                Theme.fill
            }
        }
        .task(id: data) {
            let source = data
            image = await Task.detached(priority: .userInitiated) { PhotoCompressor.thumbnail(source, maxPixelSize: 264) }.value
        }
    }
}

/// Fotos zu einem Feld der Basisdaten einer bestehenden Bauakte: Vorschau, Hinzufügen (sofort gespeichert) und Lösen vom Feld
/// (das Foto bleibt unter „Fotos“). Die Datei-IDs stehen in `project.<feld>PhotoIds`.
struct FieldPhotosEditor: View {
    let bauakteId: UUID
    let field: FormSchema.Field
    @Binding var values: [String: JSONValue]
    /// Breite Ansicht (iPad): Kamera und Mediathek als zwei gleich große Knöpfe nebeneinander.
    var isWide = false
    var onCamera: (() -> Void)?
    @Environment(AppModel.self) private var model
    @State private var files: [FileItem] = []
    @State private var picked: [PhotosPickerItem] = []
    @State private var saving = false

    private var key: String { field.photoKey ?? "\(field.key)PhotoIds" }
    private var ids: [UUID] { FieldPhotos.ids(in: values, key: key) }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            let shown = ids.compactMap { id in files.first { $0.id == id } }
            if !shown.isEmpty {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 80), spacing: 4)], spacing: 4) {
                    ForEach(shown) { file in
                        PhotoThumbnail(file: file, showsCaption: false)
                            .contextMenu {
                                Button("Vom \(field.label) lösen", systemImage: "minus.circle", role: .destructive) {
                                    values = FieldPhotos.setting(ids.filter { $0 != file.id }, key: key, in: values)
                                }
                            }
                    }
                }
            }
            if isWide {
                HStack(spacing: Space.s) {
                    if let onCamera {
                        Button(action: onCamera) { Label("Foto aufnehmen", systemImage: "camera") }
                            .estrichButton(.secondary, size: .regular, fullWidth: true)
                            .accessibilityIdentifier("basicsCamera-\(field.key)")
                    }
                    picker(title: saving ? "Wird gespeichert" : "Aus der Mediathek")
                        .estrichButton(.secondary, size: .regular, fullWidth: true)
                }
            } else {
                picker(title: "Fotos zum \(field.label) hinzufügen")
            }
        }
        .task(id: ids) { await load() }
        .onChange(of: picked) { _, items in
            guard !items.isEmpty else { return }
            Task { await add(items) }
        }
    }

    private func picker(title: String) -> some View {
        let isSaving = saving && !isWide
        return PhotosPicker(selection: $picked, maxSelectionCount: max(1, FieldPhotos.max - ids.count), matching: .images) {
            HStack {
                Label(title, systemImage: "photo.badge.plus")
                if isSaving {
                    Spacer()
                    ProgressView()
                }
            }
        }
        .disabled(saving || ids.count >= FieldPhotos.max)
        .accessibilityIdentifier("fieldPhotosAdd")
    }

    private func load() async {
        files = ((try? await model.active?.service?.files(of: bauakteId)) ?? []).filter(\.isPhoto)
    }

    private func add(_ items: [PhotosPickerItem]) async {
        guard let service = model.active?.service else { return }
        saving = true
        defer { saving = false; picked = [] }
        var added: [UUID] = []
        for item in items {
            guard let data = try? await item.loadTransferable(type: Data.self), UIImage(data: data) != nil else { continue }
            let prepared = await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value
            if let id = try? await service.addPhoto(prepared, to: bauakteId, capturedAt: .now, caption: field.label) { added.append(id) }
        }
        guard !added.isEmpty else { return }
        model.active?.sync?.localChangeMade()
        values = FieldPhotos.setting(Array((ids + added).prefix(FieldPhotos.max)), key: key, in: values)
        await load()
    }
}

/// Foto-IDs eines Feldes in `project` lesen und setzen.
enum FieldPhotos {
    /// Höchstzahl wie auf dem Server.
    static let max = 20

    static func ids(in values: [String: JSONValue], key: String) -> [UUID] {
        (values[key]?.array ?? []).compactMap { $0.string.flatMap(UUID.init(uuidString:)) }
    }

    static func setting(_ ids: [UUID], key: String, in values: [String: JSONValue]) -> [String: JSONValue] {
        var result = values
        result[key] = ids.isEmpty ? .null : .array(ids.map { .string($0.uuidString.lowercased()) })
        return result
    }
}
