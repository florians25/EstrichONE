import EstrichCore
import AVKit
import QuickLook
import SwiftUI

/// Zeile eines Dokuments: Art als Symbol, Titel, Art, Datum, Größe, Übertragungszustand. Archivierte Dokumente tragen
/// ein kleines Archiv-Symbol; beim Öffnen steht „Wird aus dem Archiv geladen …“ in der Zeile.
struct DocumentRow: View {
    let file: FileItem
    var isLoading = false
    /// Von Hand offline verfügbar gemacht.
    var isKeptOffline = false

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: file.category?.symbol ?? (file.isPDF ? "doc.richtext" : "doc"))
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(Theme.accent)
                .frame(width: 34, height: 40)
                .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: 7, style: .continuous))
                .overlay(alignment: .bottomTrailing) {
                    if file.isArchived { ArchiveBadge().offset(x: 5, y: 5) }
                }
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(file.displayName)
                    .font(.body.weight(.medium))
                    .foregroundStyle(.primary)
                    .lineLimit(2)
                Text(details)
                    .font(.caption)
                    .foregroundStyle(Theme.textSecondary)
                    .lineLimit(1)
                if isLoading, file.isArchived {
                    Text(ArchivedFiles.loadingText)
                        .font(.caption)
                        .foregroundStyle(Theme.accent)
                        .accessibilityIdentifier("archiveLoading")
                } else if let archived = ArchivedFiles.detail(for: file) {
                    Label(isKeptOffline ? "Im Archiv, offline verfügbar" : archived, systemImage: "archivebox")
                        .font(.caption)
                        .foregroundStyle(Theme.textSecondary)
                        .labelStyle(.titleAndIcon)
                }
                SyncStateBadge(state: file.syncState)
            }
            Spacer(minLength: 4)
            if isLoading {
                ProgressView()
            } else {
                Image(systemName: "eye")
                    .font(.footnote.weight(.semibold))
                    .foregroundStyle(.tertiary)
                    .accessibilityHidden(true)
            }
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
        .accessibilityHint("Öffnet die Vorschau")
    }

    private var details: String {
        var parts: [String] = []
        if let category = file.category { parts.append(category.title) }
        if let date = file.capturedAt ?? file.createdAt { parts.append(date.formatted(date: .abbreviated, time: .omitted)) }
        if file.sizeBytes > 0 { parts.append(ByteCountFormatter.string(fromByteCount: file.sizeBytes, countStyle: .file)) }
        return parts.joined(separator: ", ")
    }
}

/// Kleines Archiv-Symbol für Kacheln und Zeilen archivierter Dateien (Original liegt auf dem Archivserver).
struct ArchiveBadge: View {
    var body: some View {
        Image(systemName: "archivebox.fill")
            .font(.caption2.weight(.semibold))
            .foregroundStyle(Theme.textSecondary)
            .padding(4)
            .background(.regularMaterial, in: Circle())
            .accessibilityLabel(ArchivedFiles.badgeLabel)
            .accessibilityIdentifier("archiveBadge")
    }
}

/// Vorschau von Dateien (PDF, Bilder) mit QuickLook. Der Inhalt kommt aus der verschlüsselten Ablage des Geräts
/// oder vom Server; für die Vorschau entsteht eine geschützte temporäre Kopie, die beim Schließen gelöscht wird.
@MainActor
enum FilePreview {
    enum Failure: Error {
        /// Weder auf dem Gerät noch auf dem Server (noch nicht übertragen).
        case notAvailable
        /// Auf dem Server, aber das Laden ist fehlgeschlagen (keine Verbindung, Archivserver nicht erreichbar, abgemeldet).
        case downloadFailed(APIError)
    }

    static func temporaryCopy(of file: FileItem, using model: AppModel) async throws(Failure) -> URL {
        guard let active = model.active, let service = active.service else { throw .notAvailable }
        var content = service.localContent(of: file.id)
        if content == nil, file.isStoredOnServer {
            do throws(APIError) {
                let downloaded: Data = try await active.client.get("files/\(file.id.uuidString.lowercased())/content")
                content = downloaded
            } catch {
                throw .downloadFailed(error)
            }
        }
        guard let content, let url = temporaryCopy(of: content, id: file.id, name: file.displayName, pathExtension: file.shareExtension) else {
            throw .notAvailable
        }
        return url
    }

    /// Geschützte Kopie bereits geladener Daten (auch für Dateien außerhalb der Bauakte); `nil`, wenn das Schreiben scheitert.
    static func temporaryCopy(of content: Data, id: UUID, name: String, pathExtension: String) -> URL? {
        let folder = FileManager.default.temporaryDirectory
            .appending(path: "Vorschau", directoryHint: .isDirectory)
            .appending(path: id.uuidString, directoryHint: .isDirectory)
        let safe = String(name.map { "/:\\".contains($0) ? "_" : $0 }.prefix(80))
        let url = folder.appending(path: "\(safe).\(pathExtension)")
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try content.write(to: url, options: [.atomic, .completeFileProtection])
        } catch {
            return nil
        }
        return url
    }

    /// Entfernt alle temporären Vorschaukopien.
    static func removeCopies() {
        try? FileManager.default.removeItem(at: FileManager.default.temporaryDirectory.appending(path: "Vorschau", directoryHint: .isDirectory))
    }
}

/// Öffnet Dateien per QuickLook: `preview(file)` lädt und zeigt. Archivierte Dateien holt der Server erst vom
/// Archivserver, dabei steht unten „Wird aus dem Archiv geladen …“. Fehler erscheinen als Meldung oben im Banner,
/// mit „Erneut versuchen“, wenn es gleich noch einmal gelingen kann (z. B. Archivserver kurz nicht erreichbar).
struct FilePreviewModifier: ViewModifier {
    @Binding var file: FileItem?
    @Environment(AppModel.self) private var model
    @State private var url: URL?
    @State private var loading: FileItem?
    @State private var banner: BannerMessage?

    func body(content: Content) -> some View {
        content
            .quickLookPreview($url)
            .videoAudio(for: url)
            .task(id: file?.id) {
                guard let file else { return }
                banner = nil
                loading = file
                defer { loading = nil }
                do throws(FilePreview.Failure) {
                    url = try await FilePreview.temporaryCopy(of: file, using: model)
                } catch {
                    banner = Self.message(for: error, file: file) { self.file = file }
                    self.file = nil
                }
            }
            .onChange(of: url) { _, new in
                if new == nil {
                    file = nil
                    FilePreview.removeCopies()
                }
            }
            .overlay(alignment: .bottom) {
                if let loading, loading.isArchived {
                    ArchiveLoadingIndicator()
                }
            }
            .messageBanner($banner, identifier: "previewBanner")
    }

    /// Meldung zum Fehler beim Öffnen; `retry` öffnet dieselbe Datei erneut.
    static func message(for failure: FilePreview.Failure, file: FileItem, retry: @escaping @MainActor () -> Void) -> BannerMessage {
        switch failure {
        case .notAvailable:
            .error("Die Datei ist auf diesem Gerät nicht vorhanden und noch nicht auf dem Server. Bitte nach der Übertragung erneut versuchen.")
        case let .downloadFailed(error):
            BannerMessage(ArchivedFiles.feedback(for: error, file: file), retry: retry)
        }
    }
}

/// Ladeanzeige beim Öffnen einer archivierten Datei.
struct ArchiveLoadingIndicator: View {
    var body: some View {
        HStack(spacing: Space.s) {
            ProgressView()
            Text(ArchivedFiles.loadingText).font(.subheadline.weight(.medium))
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.m)
        .background(.regularMaterial, in: Capsule())
        .padding(.bottom, Space.xl)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("archiveLoadingIndicator")
    }
}

extension View {
    func filePreview(_ file: Binding<FileItem?>) -> some View {
        modifier(FilePreviewModifier(file: file))
    }
}

/// Dokumentart und Titel eines Dokuments ändern.
struct EditDocumentView: View {
    let file: FileItem
    let onDone: () -> Void

    @Environment(AppModel.self) private var model
    @State private var title = ""
    @State private var category: DocumentCategory = .other

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    FormTextField(title: "Titel", text: $title, prompt: "Titel des Dokuments", required: true, identifier: "documentTitleField")
                    FieldBox("Dokumentart") {
                        FormChoice(values: DocumentCategory.allCases, selection: $category, minWidth: 132, identifier: "documentCategoryChoice") { $0.title }
                    }
                }
            }
            .pageTitle("Dokument")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: onDone) }
            }
            .saveBar(disabled: title.trimmingCharacters(in: .whitespaces).isEmpty, id: "saveDocumentViews") { Task { await save() } }
            .onAppear {
                title = file.displayName
                category = file.category ?? .other
            }
        }
        .fullEditSheet()
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        if title != file.displayName { try? await service.setCaption(title, of: file.id) }
        if category != file.category { try? await service.setCategory(category, of: file.id) }
        model.active?.sync?.localChangeMade()
        onDone()
    }
}

/// Video abspielen (AVPlayer mit Ton, auch bei Stummschalter wie in der Fotos-App): eigene Aufnahme aus der verschlüsselten Ablage oder vom Server geladen.
struct VideoPreview: View {
    let file: FileItem

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    /// Entschlüsselte Kopie mit Videoendung – zum Abspielen und Teilen (WhatsApp, Mail, AirDrop …).
    @State private var url: URL?
    @State private var failure: String?

    var body: some View {
        NavigationStack {
            ZStack {
                Color.black.ignoresSafeArea()
                if let url {
                    SoundVideoPlayer(url: url)
                        .accessibilityIdentifier("videoPlayer")
                } else if let failure {
                    Text(failure)
                        .foregroundStyle(.white).multilineTextAlignment(.center).padding()
                        .accessibilityIdentifier("videoFailure")
                } else {
                    ProgressView(ArchivedFiles.loadingMessage(for: file, fallback: "Video wird geladen …")).tint(.white).foregroundStyle(.white)
                }
            }
            .navigationTitle(file.displayName)
            .navigationBarTitleDisplayMode(.inline)
            .toolbarBackground(.black, for: .navigationBar)
            .toolbarColorScheme(.dark, for: .navigationBar)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) { Button("Fertig") { dismiss() } }
                ToolbarItem(placement: .topBarLeading) {
                    if let url {
                        ShareLink(item: url, preview: SharePreview(file.displayName, image: Image(systemName: "video"))) {
                            Label("Video teilen", systemImage: "square.and.arrow.up")
                        }
                        .tint(.white)
                        .accessibilityIdentifier("shareVideoButton")
                    }
                }
            }
        }
        .task {
            do throws(FilePreview.Failure) {
                let url = try await FilePreview.temporaryCopy(of: file, using: model)
                self.url = url
            } catch {
                switch error {
                case .notAvailable:
                    failure = "Das Video ist auf diesem Gerät nicht vorhanden und noch nicht auf dem Server."
                case let .downloadFailed(apiError):
                    failure = ArchivedFiles.feedback(for: apiError, file: file).text
                }
            }
        }
        .onDisappear {
            FilePreview.removeCopies()
        }
    }
}
