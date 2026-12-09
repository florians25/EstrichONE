import EstrichCore
import PhotosUI
import SwiftUI

/// Fotos zu einem Feld der Basisdaten (z. B. Mischplatz) bei der Anlage: ausgewählt und vorgemerkt, gespeichert werden sie
/// nach dem Anlegen mit der Bauakte (offline möglich). Vorschau mit Entfernen.
struct FieldPhotoDrafts: View {
    let title: String
    @Binding var photos: [Data]
    @State private var picked: [PhotosPickerItem] = []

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
            let addTitle = photos.isEmpty ? "Fotos zum \(title) hinzufügen" : "Weitere Fotos hinzufügen"
            PhotosPicker(selection: $picked, maxSelectionCount: max(1, FieldPhotos.max - photos.count), matching: .images) {
                Label(addTitle, systemImage: "photo.badge.plus")
            }
            .disabled(photos.count >= FieldPhotos.max)
            .accessibilityIdentifier("fieldPhotosAdd")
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
            let addTitle = "Fotos zum \(field.label) hinzufügen"
            let isSaving = saving
            PhotosPicker(selection: $picked, maxSelectionCount: max(1, FieldPhotos.max - ids.count), matching: .images) {
                HStack {
                    Label(addTitle, systemImage: "photo.badge.plus")
                    if isSaving {
                        Spacer()
                        ProgressView()
                    }
                }
            }
            .disabled(saving || ids.count >= FieldPhotos.max)
            .accessibilityIdentifier("fieldPhotosAdd")
        }
        .task(id: ids) { await load() }
        .onChange(of: picked) { _, items in
            guard !items.isEmpty else { return }
            Task { await add(items) }
        }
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
