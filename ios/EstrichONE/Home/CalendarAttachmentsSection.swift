import EstrichCore
import QuickLook
import SwiftUI

/// Anhänge eines Termins in der Detailansicht (höchstens drei). Die Terminliste kennt nur die Anzahl, die Dateien kommen aus
/// dem Termin selbst. Antippen lädt die Datei und öffnet die Vorschau; dort lässt sie sich sichern oder teilen.
/// Weitere Dokumente gehören in die Bauakte.
struct CalendarAttachmentsSection: View {
    let eventId: UUID
    @Environment(AppModel.self) private var model
    @State private var attachments: [CalendarAttachment] = []
    @State private var loaded = false
    @State private var opening: UUID?
    @State private var previewURL: URL?
    @State private var failure: String?

    var body: some View {
        Section {
            if attachments.isEmpty {
                if loaded {
                    Label("Anhänge sind nur mit Verbindung verfügbar.", systemImage: "wifi.slash")
                        .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                } else {
                    ProgressView().frame(maxWidth: .infinity)
                }
            }
            ForEach(attachments) { attachment in
                Button {
                    Task { await open(attachment) }
                } label: {
                    HStack(spacing: Space.m) {
                        Image(systemName: Self.symbol(for: attachment.contentType))
                            .foregroundStyle(Theme.accent).frame(width: 24)
                        VStack(alignment: .leading, spacing: Space.xxs) {
                            Text(attachment.fileName).foregroundStyle(Theme.textPrimary).lineLimit(2)
                            Text(attachment.sizeText).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        }
                        Spacer(minLength: Space.s)
                        if opening == attachment.id {
                            ProgressView()
                        } else {
                            Image(systemName: "arrow.down.circle").foregroundStyle(Theme.textSecondary)
                        }
                    }
                }
                .disabled(opening != nil)
                .accessibilityLabel("\(attachment.fileName), \(attachment.sizeText), öffnen")
                .accessibilityIdentifier("calendarAttachment")
            }
            if let failure {
                Text(failure).font(Typo.meta).foregroundStyle(Theme.danger)
            }
        } header: {
            Text("Anhänge")
        } footer: {
            if !attachments.isEmpty { Text("Antippen öffnet die Datei. In der Vorschau lässt sie sich sichern oder teilen.") }
        }
        .task(id: eventId) { await load() }
        .quickLookPreview($previewURL)
    }

    private func load() async {
        let agenda = model.active?.sync.map { CalendarAgenda(store: $0.store) }
        let detail = await agenda?.detail(eventId, using: model.active?.client)
        attachments = CalendarSelection.attachments(detail?.attachments)
        loaded = true
    }

    /// Datei laden, als geschützte temporäre Kopie ablegen und mit QuickLook zeigen.
    private func open(_ attachment: CalendarAttachment) async {
        guard let client = model.active?.client else { return }
        opening = attachment.id
        failure = nil
        defer { opening = nil }
        do throws(APIError) {
            let data: Data = try await client.get(attachment.contentPath)
            let folder = FileManager.default.temporaryDirectory
                .appending(path: "Vorschau", directoryHint: .isDirectory)
                .appending(path: attachment.id.uuidString, directoryHint: .isDirectory)
            let name = String(attachment.fileName.map { "/:\\".contains($0) ? "_" : $0 }.prefix(120))
            let url = folder.appending(path: name.isEmpty ? "Anhang" : name)
            do {
                try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
                try data.write(to: url, options: [.atomic, .completeFileProtection])
                previewURL = url
            } catch {
                failure = "Die Datei konnte auf dem Gerät nicht abgelegt werden."
            }
        } catch {
            failure = error == .offline ? "Keine Verbindung. Die Datei lässt sich nur mit Verbindung öffnen."
                : (error.serverMessage ?? error.message)
        }
    }

    static func symbol(for contentType: String) -> String {
        if contentType.hasPrefix("image/") { return "photo" }
        if contentType == "application/pdf" { return "doc.richtext" }
        if contentType.contains("spreadsheet") || contentType.contains("excel") || contentType == "text/csv" { return "tablecells" }
        return "doc"
    }
}
