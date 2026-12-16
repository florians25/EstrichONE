import EstrichCore
import QuickLook
import SwiftUI

/// iPad: Tagesberichte der Bauakte als klare Liste mit Spalten (Datum, Erfasst von, Fotos und Videos, Noch zu tun, Status),
/// neuester Bericht oben. Antippen klappt den Bericht direkt darunter auf: Was wurde gemacht, Noch zu tun, Anmerkungen,
/// Kurzfragen mit Antworten, Fotos als Vorschaubilder und das PDF des Tages. Kein Wetter, keine Arbeitszeiten.
/// Bei sehr großer Schrift stehen die Angaben untereinander statt in Spalten. Logik: `DiaryReportList` (EstrichCore).
struct DiaryReportTable: View {
    let content: BauakteContent
    /// Screenshot-Modus: den neuesten Bericht aufgeklappt zeigen.
    var expandsNewest = false
    let onOpenMedia: (FileItem) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.dynamicTypeSize) private var typeSize
    @State private var questions: [DiaryForm.Question] = []
    @State private var expanded: UUID?
    @State private var pdfURL: URL?
    @State private var loadingPDF: String?
    @State private var pdfMessage: String?

    private var rows: [DiaryReportList.Row] { DiaryReportList.rows(content.diary, names: names, questions: questions) }

    /// Namen aus dem Verzeichnis, dazu der eigene (falls das Verzeichnis noch nicht geladen ist).
    private var names: [UUID: String] {
        var all = content.names
        if let user = model.active?.user, all[user.id] == nil { all[user.id] = user.displayName }
        return all
    }
    /// Sehr große Schrift: Angaben untereinander.
    private var stacked: Bool { typeSize.isAccessibilitySize }

    var body: some View {
        Section {
            columnHeader
                .task(id: content.bauakte.id) { await load() }
                .quickLookPreview($pdfURL)
            ForEach(rows) { row in
                Button { toggle(row.id) } label: { line(row) }
                    .buttonStyle(.plain)
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(spoken(row))
                    .accessibilityHint(expanded == row.id ? "Bericht zuklappen" : "Bericht aufklappen")
                    .accessibilityAddTraits(.isButton)
                    .accessibilityIdentifier("diaryReportRow")
                if expanded == row.id {
                    detail(row)
                        .listRowBackground(Theme.fill)
                }
            }
        } header: {
            Text(rows.count == 1 ? "1 Tagesbericht" : "\(rows.count) Tagesberichte")
        }
    }

    // MARK: Zeilen

    /// Spaltenköpfe (bei sehr großer Schrift ein kurzer Hinweis).
    @ViewBuilder
    private var columnHeader: some View {
        if stacked {
            Text("Neuester Bericht oben. Antippen zeigt den Bericht.")
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
        } else {
            HStack(spacing: Space.m) {
                Text("Datum").frame(maxWidth: .infinity, alignment: .leading)
                Text("Erfasst von").frame(maxWidth: .infinity, alignment: .leading)
                Text("Fotos und Videos").frame(width: Column.media, alignment: .leading)
                Text("Noch zu tun").frame(width: Column.open, alignment: .leading)
                Text("Status").frame(width: Column.status, alignment: .leading)
                Color.clear.frame(width: Column.chevron, height: 1)
            }
            .font(Typo.metaStrong)
            .foregroundStyle(Theme.textSecondary)
            .accessibilityHidden(true)
        }
    }

    private enum Column {
        static let media: CGFloat = 132
        static let open: CGFloat = 96
        static let status: CGFloat = 196
        static let chevron: CGFloat = 16
    }

    @ViewBuilder
    private func line(_ row: DiaryReportList.Row) -> some View {
        let open = expanded == row.id
        Group {
            if stacked {
                HStack(alignment: .top, spacing: Space.m) {
                    VStack(alignment: .leading, spacing: Space.xs) {
                        Text(Self.dayText(row.day)).font(Typo.bodyStrong)
                        Text("Erfasst von \(row.author)").font(Typo.subhead)
                        Text("Fotos und Videos: \(row.mediaText)").font(Typo.subhead)
                        Text("Noch zu tun: \(row.openTasksText)").font(Typo.subhead)
                        statusChip(row.status)
                    }
                    Spacer(minLength: 0)
                    chevron(open)
                }
            } else {
                HStack(spacing: Space.m) {
                    Text(Self.dayText(row.day))
                        .font(Typo.bodyStrong)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    Text(row.author)
                        .font(Typo.body)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    Label(row.mediaText, systemImage: "photo.on.rectangle")
                        .labelStyle(.titleAndIcon)
                        .font(Typo.subhead)
                        .foregroundStyle(row.photoCount + row.videoCount > 0 ? Theme.textPrimary : Theme.textSecondary)
                        .frame(width: Column.media, alignment: .leading)
                    Text(row.openTasksText)
                        .font(row.hasOpenTasks ? Typo.subheadStrong : Typo.subhead)
                        .foregroundStyle(row.hasOpenTasks ? Theme.warning : Theme.textSecondary)
                        .frame(width: Column.open, alignment: .leading)
                    statusChip(row.status)
                        .frame(width: Column.status, alignment: .leading)
                    chevron(open)
                        .frame(width: Column.chevron)
                }
                .fixedSize(horizontal: false, vertical: true)
            }
        }
        .foregroundStyle(Theme.textPrimary)
        .frame(minHeight: Size.row)
        .contentShape(Rectangle())
    }

    private func chevron(_ open: Bool) -> some View {
        Image(systemName: open ? "chevron.up" : "chevron.down")
            .font(Typo.metaStrong)
            .foregroundStyle(Theme.textTertiary)
            .accessibilityHidden(true)
    }

    private func statusChip(_ status: DiaryReportList.Status) -> some View {
        switch status {
        case .problem: Chip(text: status.title, symbol: "exclamationmark.triangle.fill", tone: .danger)
        case .waiting: Chip(text: status.title, symbol: "icloud.and.arrow.up", tone: .warning)
        case .signed: Chip(text: status.title, symbol: "signature", tone: .success)
        case .transferred: Chip(text: status.title, symbol: "checkmark.icloud", tone: .neutral)
        }
    }

    // MARK: Aufgeklappter Bericht

    private func detail(_ row: DiaryReportList.Row) -> some View {
        VStack(alignment: .leading, spacing: Space.l) {
            block("Was wurde gemacht?", row.done ?? "Keine Angabe", empty: row.done == nil)
            if let open = row.openTasks {
                block("Noch zu tun", open, tint: Theme.warning)
            }
            if let remarks = row.remarks {
                block("Anmerkungen", remarks)
            }
            if !row.answers.isEmpty {
                VStack(alignment: .leading, spacing: Space.s) {
                    heading("Kurzfragen")
                    ForEach(row.answers) { answer in
                        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                            Text(answer.question)
                                .font(Typo.body)
                                .frame(maxWidth: .infinity, alignment: .leading)
                            Text(answer.answer)
                                .font(Typo.bodyStrong)
                                .multilineTextAlignment(.trailing)
                        }
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityElement(children: .combine)
                    }
                }
            }
            let media = files(row)
            if !media.isEmpty {
                VStack(alignment: .leading, spacing: Space.s) {
                    heading("Fotos und Videos")
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: Space.s) {
                            ForEach(media) { file in
                                Button { onOpenMedia(file) } label: {
                                    PhotoThumbnail(file: file, showsCaption: false)
                                        .frame(width: 96, height: 96)
                                        .overlay(alignment: .bottomTrailing) { DurationBadge(seconds: file.durationSeconds) }
                                }
                                .buttonStyle(.plain)
                                .accessibilityLabel(file.isVideo ? "Video öffnen" : "Foto öffnen")
                            }
                        }
                    }
                }
            }
            pdfButton(row)
        }
        .padding(.vertical, Space.s)
        .accessibilityIdentifier("diaryReportDetail")
    }

    private func heading(_ text: String) -> some View {
        Text(text)
            .font(Typo.subheadStrong)
            .foregroundStyle(Theme.textSecondary)
            .accessibilityAddTraits(.isHeader)
    }

    private func block(_ title: String, _ text: String, tint: Color = Theme.textPrimary, empty: Bool = false) -> some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            heading(title)
            Text(text)
                .font(Typo.body)
                .foregroundStyle(empty ? Theme.textSecondary : tint)
                .fixedSize(horizontal: false, vertical: true)
                .textSelection(.enabled)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .combine)
    }

    /// PDF des Tages vom Server (wie „Bericht drucken oder teilen“, nur für diesen Tag); ohne Verbindung ein Hinweis.
    @ViewBuilder
    private func pdfButton(_ row: DiaryReportList.Row) -> some View {
        if model.active?.client != nil {
            VStack(alignment: .leading, spacing: Space.xs) {
                Button {
                    Task { await openPDF(day: row.day) }
                } label: {
                    HStack(spacing: Space.s) {
                        if loadingPDF == row.day { ProgressView() } else { Image(systemName: "doc.richtext") }
                        Text("PDF dieses Tages")
                    }
                }
                .buttonStyle(EstrichButtonStyle(rank: .secondary))
                .disabled(loadingPDF != nil)
                .accessibilityIdentifier("diaryReportPDF")
                if let pdfMessage {
                    Text(pdfMessage)
                        .font(Typo.meta)
                        .foregroundStyle(Theme.danger)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
    }

    // MARK: Daten

    private func files(_ row: DiaryReportList.Row) -> [FileItem] {
        let byId = Dictionary(content.photos.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        return row.mediaIds.compactMap { byId[$0] }
    }

    private func toggle(_ id: UUID) {
        pdfMessage = nil
        withAnimation(.snappy) { expanded = expanded == id ? nil : id }
    }

    private func load() async {
        if let service = model.active?.service {
            questions = await service.diaryForm(objectType: content.bauakte.project.objectType?.rawValue, using: model.active?.client).questions
        }
        if expandsNewest, expanded == nil { expanded = rows.first?.id }
    }

    private func openPDF(day: String) async {
        guard let client = model.active?.client else { return }
        loadingPDF = day
        pdfMessage = nil
        defer { loadingPDF = nil }
        let query = [URLQueryItem(name: "from", value: day), URLQueryItem(name: "to", value: day)]
        do throws(APIError) {
            let data: Data = try await client.get("bauakten/\(content.bauakte.id.uuidString.lowercased())/diary/report.pdf", query: query)
            let folder = FileManager.default.temporaryDirectory.appending(path: "Vorschau", directoryHint: .isDirectory)
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: "Tagesbericht \(day) \(content.bauakte.number ?? content.bauakte.title).pdf")
            do {
                try data.write(to: url, options: [.atomic, .completeFileProtection])
                pdfURL = url
            } catch {
                pdfMessage = "Das PDF konnte nicht gespeichert werden."
            }
        } catch {
            pdfMessage = error == .offline
                ? "Das PDF erstellt der Server. Bitte mit Verbindung erneut versuchen."
                : (error.status == 404 ? "Der Bericht ist noch nicht übertragen. Bitte nach der Synchronisation erneut versuchen." : error.message)
        }
    }

    // MARK: Texte

    /// „Heute“, „Gestern“, sonst „Fr., 11.12.2026“.
    static func dayText(_ day: String) -> String {
        guard let date = CalendarDay.date(day) else { return day }
        if Calendar.current.isDateInToday(date) { return "Heute" }
        if Calendar.current.isDateInYesterday(date) { return "Gestern" }
        return date.formatted(.dateTime.weekday(.abbreviated).day(.twoDigits).month(.twoDigits).year())
    }

    private func spoken(_ row: DiaryReportList.Row) -> String {
        let date = CalendarDay.date(row.day).map { $0.formatted(date: .complete, time: .omitted) } ?? row.day
        return "Tagesbericht vom \(date), erfasst von \(row.author), Fotos und Videos: \(row.mediaText), "
            + "noch zu tun: \(row.openTasksText), Status: \(row.status.title)"
    }
}
