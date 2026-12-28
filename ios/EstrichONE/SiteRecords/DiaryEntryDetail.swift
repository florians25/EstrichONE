import EstrichCore
import PhotosUI
import QuickLook
import SwiftUI

/// iPhone: Tagesbericht als Zeile mit aussagekräftiger Vorschau (Tätigkeit, Verfasser, Personen und Stunden, Fotos).
/// Antippen öffnet den ganzen Bericht (``DiaryEntryDetailView``).
struct DiaryPreviewRow: View {
    let entry: DiaryEntry
    var authorName: String?
    var media: [FileItem] = []

    /// Mehrzeiliges „Noch zu tun“ in der Vorschau als eine Zeile (sonst endet die Kürzung auf „verlegen.…“).
    static func oneLine(_ text: String) -> String {
        text.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.joined(separator: " ")
    }

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            VStack(alignment: .leading, spacing: Space.xs) {
                HStack(spacing: Space.s) {
                    Text(authorName ?? DiaryReportList.unknownAuthor)
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.textSecondary)
                        .lineLimit(1)
                    if entry.hasHindrance {
                        Chip(text: "Behinderung", symbol: "exclamationmark.triangle.fill", tone: .warning)
                    }
                    Spacer(minLength: 0)
                    SyncStateBadge(state: entry.syncState)
                }
                Text(DiaryDetail.activity(entry) ?? "Ohne Text")
                    .font(Typo.body)
                    .foregroundStyle(DiaryDetail.activity(entry) == nil ? Theme.textSecondary : Theme.textPrimary)
                    .lineLimit(3)
                    .fixedSize(horizontal: false, vertical: true)
                if let facts = DiaryDetail.previewFacts(entry) {
                    Label(facts, systemImage: "person.2")
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .labelStyle(TightLabelStyle())
                }
                if let open = DiaryJournal.clean(entry.journal.openTasks) {
                    Text("Noch zu tun: \(Self.oneLine(FreeText.withoutBullets(open)))")
                        .font(Typo.meta)
                        .foregroundStyle(Theme.warning)
                        .lineLimit(2)
                }
            }
            if let first = media.first(where: \.isPhoto) ?? media.first {
                PhotoThumbnail(file: first, showsCaption: false)
                    .frame(width: 56, height: 56)
                    .clipShape(RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                    .overlay(alignment: .bottomTrailing) {
                        if media.count > 1 {
                            Text("+\(media.count - 1)")
                                .font(Typo.labelStrong)
                                .padding(.horizontal, 4)
                                .background(.black.opacity(0.55), in: Capsule())
                                .foregroundStyle(.white)
                                .padding(2)
                        }
                    }
                    .accessibilityHidden(true)
            }
        }
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("diaryPreviewRow")
    }
}

/// Filter der Tagesberichte (Verfasser, Zeitraum) als kompaktes Menü über der Liste.
struct DiaryFilterBar: View {
    @Binding var filter: DiaryDetail.Filter
    let authors: [DiaryDetail.Author]
    let myId: UUID?
    let count: Int
    let total: Int

    var body: some View {
        HStack(spacing: Space.s) {
            Menu {
                Picker("Verfasser", selection: $filter.author) {
                    Text("Alle Verfasser").tag(UUID?.none)
                    if let myId { Text("Meine Berichte").tag(UUID?.some(myId)) }
                    ForEach(authors.filter { $0.id != myId }) { author in
                        Text(author.name).tag(UUID?.some(author.id))
                    }
                }
                Picker("Zeitraum", selection: $filter.period) {
                    ForEach(DiaryDetail.Period.allCases) { Text($0.title).tag($0) }
                }
                if filter.isActive {
                    Button("Filter zurücksetzen", systemImage: "xmark.circle") { filter = DiaryDetail.Filter() }
                }
            } label: {
                Label(title, systemImage: filter.isActive ? "line.3.horizontal.decrease.circle.fill" : "line.3.horizontal.decrease.circle")
                    .font(Typo.subheadStrong)
                    .frame(minHeight: Size.minTap)
            }
            .accessibilityIdentifier("diaryFilter")
            Spacer()
            Text(filter.isActive ? "\(count) von \(total)" : (total == 1 ? "1 Bericht" : "\(total) Berichte"))
                .font(Typo.meta.monospacedDigit())
                .foregroundStyle(Theme.textSecondary)
        }
    }

    private var title: String {
        var parts: [String] = []
        if let author = filter.author { parts.append(author == myId ? "Meine" : (authors.first { $0.id == author }?.name ?? "Verfasser")) }
        if filter.period != .all { parts.append(filter.period.title) }
        return parts.isEmpty ? "Alle Berichte" : parts.joined(separator: ", ")
    }
}

/// Ganzer Tagesbericht: alle Angaben, Kurzfragen, Fotos und Videos (Vollbild, Videos mit Ton), Unterschrift; dezent Wetter und
/// Materialeingang. Aktionen im Rahmen der Rechte: eigenen Bericht am selben Tag bearbeiten, Fotos und Notiz ergänzen, PDF teilen.
struct DiaryEntryDetailView: View {
    let entryId: UUID
    let bauakte: Bauakte
    let names: [UUID: String]
    let reload: () async -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var entry: DiaryEntry?
    @State private var files: [FileItem] = []
    @State private var questions: [DiaryForm.Question] = []
    @State private var abilities = DiaryDetail.Abilities(edit: false, amend: false)
    @State private var signature: UIImage?
    @State private var viewing: FileItem?
    @State private var playing: FileItem?
    @State private var pdfURL: URL?
    @State private var loadingPDF = false
    @State private var editing = false
    @State private var amending = false
    @State private var toast: BannerMessage?

    var body: some View {
        List {
            if let entry {
                content(entry)
            } else {
                ProgressView().frame(maxWidth: .infinity)
            }
        }
        .pageTitle(entry.map { DiaryReportTable.dayText($0.day) } ?? "Tagesbericht")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar { toolbar }
        .task(id: model.active?.sync?.revision ?? 0) { await load() }
        .fullScreenCover(item: $viewing) { file in
            PhotoViewer(photos: media.filter(\.isPhoto), selection: file.id) { Task { await load() } }
        }
        .fullScreenCover(item: $playing) { file in VideoPreview(file: file) }
        .largeSheet(isPresented: $editing) {
            if let entry {
                DiaryEntryEditSheet(entry: entry) { changes in
                    await save(changes, message: "Bericht gespeichert.")
                }
            }
        }
        .largeSheet(isPresented: $amending) {
            if let entry {
                DiaryAmendSheet(entry: entry, bauakteId: bauakte.id) { note, photos in
                    await amend(entry, note: note, photos: photos)
                }
            }
        }
        .quickLookPreview($pdfURL)
        .toast($toast)
    }

    @ToolbarContentBuilder
    private var toolbar: some ToolbarContent {
        ToolbarItem(placement: .topBarTrailing) {
            Menu {
                if abilities.edit {
                    Button("Bericht bearbeiten", systemImage: "pencil") { editing = true }
                }
                if abilities.amend {
                    Button("Fotos oder Notiz ergänzen", systemImage: "plus.rectangle.on.rectangle") { amending = true }
                }
                Button("Als PDF teilen", systemImage: "square.and.arrow.up") { Task { await openPDF() } }
                    .disabled(loadingPDF || model.active?.client == nil)
            } label: {
                if loadingPDF { ProgressView() } else { Label("Aktionen", systemImage: "ellipsis.circle") }
            }
            .accessibilityIdentifier("diaryDetailActions")
        }
    }

    @ViewBuilder
    private func content(_ entry: DiaryEntry) -> some View {
        Section {
            VStack(alignment: .leading, spacing: Space.xs) {
                Text(DiaryRow.dayTitle(entry.day)).font(Typo.section)
                let author = entry.authorUserId.flatMap { names[$0] } ?? DiaryReportList.unknownAuthor
                let created = entry.createdAt.map { ", erfasst \($0.formatted(.dateTime.day(.twoDigits).month(.twoDigits).hour().minute()))" } ?? ""
                Text("\(author)\(created)").font(Typo.meta).foregroundStyle(Theme.textSecondary)
                HStack(spacing: Space.s) {
                    if entry.hasHindrance {
                        Chip(text: entry.journal.hindranceNotice ? "Behinderungsanzeige" : "Behinderung", symbol: "exclamationmark.triangle.fill",
                             tone: .warning)
                    }
                    SyncStateBadge(state: entry.syncState)
                }
            }
            .padding(.vertical, Space.xs)
            if let weather = DiaryDetail.weatherText(entry) {
                Label(weather, systemImage: entry.weather?.symbol ?? "cloud.sun")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
        }
        let blocks = DiaryDetail.blocks(entry)
        if blocks.isEmpty {
            Section { Text("Keine Angaben").foregroundStyle(Theme.textSecondary) }
        }
        ForEach(blocks) { block in
            Section(block.title) {
                Text(block.text)
                    .font(Typo.body)
                    .foregroundStyle(block.isWarning && block.key != "openTasks" ? Theme.warning : Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                    .textSelection(.enabled)
            }
        }
        let answers = DiaryReportList.answers(entry.journal.values, questions: questions)
        if !answers.isEmpty {
            Section("Kurzfragen und Werte") {
                ForEach(answers) { answer in
                    LabeledContent(answer.question, value: answer.answer)
                }
            }
        }
        if !media.isEmpty {
            Section(DiaryReportList.mediaText(photos: media.filter(\.isPhoto).count, videos: media.filter(\.isVideo).count)) {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 96), spacing: Space.xs)], spacing: Space.xs) {
                    ForEach(media) { file in
                        Button { if file.isVideo { playing = file } else { viewing = file } } label: {
                            PhotoThumbnail(file: file, showsCaption: false)
                                .overlay(alignment: .bottomTrailing) { DurationBadge(seconds: file.durationSeconds) }
                                .overlay { if file.isVideo { Image(systemName: "play.circle.fill").font(.title).foregroundStyle(.white) } }
                        }
                        .buttonStyle(.plain)
                        .accessibilityLabel(file.isVideo ? "Video abspielen" : "Foto im Vollbild")
                    }
                }
                .padding(.vertical, Space.xs)
                .accessibilityIdentifier("diaryDetailMedia")
            }
        }
        if let deliveries = DiaryDetail.deliveriesText(entry) {
            Section("Materialeingang") {
                Text(deliveries).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
        }
        if entry.hasSignature {
            Section("Unterschrift") {
                VStack(alignment: .leading, spacing: Space.xs) {
                    if let signature {
                        Image(uiImage: signature)
                            .resizable()
                            .scaledToFit()
                            .frame(maxHeight: 120)
                            .accessibilityLabel("Unterschrift")
                    }
                    Text(entry.signedByName ?? "Bauleitung").font(Typo.meta).foregroundStyle(Theme.textSecondary)
                }
            }
        }
        if abilities.amend {
            Section {
                Button { amending = true } label: { Label("Fotos oder Notiz ergänzen", systemImage: "plus.rectangle.on.rectangle") }
                    .accessibilityIdentifier("diaryAmend")
                if abilities.edit {
                    Button { editing = true } label: { Label("Bericht bearbeiten", systemImage: "pencil") }
                        .accessibilityIdentifier("diaryEdit")
                }
            } footer: {
                Text(abilities.edit ? "Ihren Bericht können Sie heute noch ändern. Danach lässt er sich ergänzen."
                                    : "Ergänzungen stehen mit Datum und Uhrzeit unter Anmerkungen.")
            }
        }
    }

    private var media: [FileItem] {
        guard let entry else { return [] }
        let byId = Dictionary(files.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        return (entry.photoFileIds + entry.videoFileIds).compactMap { byId[$0] }
    }

    // MARK: Laden und Speichern

    private func load() async {
        guard let service = model.active?.service else { return }
        entry = ((try? await service.diary(of: bauakte.id)) ?? []).first { $0.id == entryId }
        files = ((try? await service.files(of: bauakte.id)) ?? []).filter { $0.isPhoto || $0.isVideo }
        questions = await service.diaryForm(objectType: bauakte.project.objectType?.rawValue, using: model.active?.client).questions
        if let store = model.active?.sync?.store, let entry {
            let granted = BauakteRights.orUnknown(await MyPermissions(store: store).cached())
            abilities = DiaryDetail.abilities(entry, userId: service.userId, canWriteDiary: granted.writesDiary,
                                              canEditAll: granted.permissions.contains("bauakten.edit_all"), today: CalendarDay.string(.now))
        }
        if let entry, entry.hasSignature, signature == nil, entry.syncState == .synced, let client = model.active?.client {
            let path = "bauakten/\(bauakte.id.uuidString.lowercased())/diary/\(entry.id.uuidString.lowercased())/signature.png"
            if let data: Data = try? await client.get(path) { signature = UIImage(data: data) }
        }
    }

    private func save(_ changes: [String: JSONValue], message: String) async -> Bool {
        guard let service = model.active?.service, let entry else { return false }
        do throws(SiteRecordError) {
            try await service.updateDiaryEntry(entry.id, changes: changes)
        } catch {
            toast = .error(error.message)
            return false
        }
        model.active?.sync?.localChangeMade()
        await load()
        await reload()
        toast = .success(message)
        return true
    }

    private func amend(_ entry: DiaryEntry, note: String, photos: [UUID]) async -> Bool {
        guard let service = model.active?.service else { return false }
        do throws(SiteRecordError) {
            try await service.amendDiaryEntry(entry, note: note, photoFileIds: photos)
        } catch {
            toast = .error(error == .textRequired ? "Bitte eine Notiz schreiben oder ein Foto wählen." : error.message)
            return false
        }
        model.active?.sync?.localChangeMade()
        await load()
        await reload()
        toast = .success("Bericht ergänzt.")
        return true
    }

    /// PDF des Tages vom Server zum Teilen und Drucken; ohne Verbindung ein Hinweis.
    private func openPDF() async {
        guard let client = model.active?.client, let entry else { return }
        loadingPDF = true
        defer { loadingPDF = false }
        _ = await model.active?.sync?.pushNow()
        let query = [URLQueryItem(name: "from", value: entry.day), URLQueryItem(name: "to", value: entry.day)]
        do throws(APIError) {
            let data: Data = try await client.get("bauakten/\(bauakte.id.uuidString.lowercased())/diary/report.pdf", query: query)
            let folder = FileManager.default.temporaryDirectory.appending(path: "Tagesbericht-\(UUID().uuidString)", directoryHint: .isDirectory)
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: "Tagesbericht \(entry.day) \(bauakte.number ?? bauakte.title).pdf")
            try? data.write(to: url, options: [.atomic, .completeFileProtection])
            pdfURL = url
        } catch {
            toast = .warning(error == .offline ? "Das PDF erstellt der Server. Bitte mit Verbindung erneut versuchen."
                             : (error.status == 404 ? "Der Bericht ist noch nicht übertragen. Bitte nach der Synchronisation erneut versuchen." : error.message))
        }
    }
}

/// Eigenen Bericht am selben Tag ändern (Büro und Bauleitung jederzeit): Text, Noch zu tun, Behinderungen, Anmerkungen.
struct DiaryEntryEditSheet: View {
    let entry: DiaryEntry
    let save: ([String: JSONValue]) async -> Bool

    @Environment(\.dismiss) private var dismiss
    @State private var text = ""
    @State private var openTasks = ""
    @State private var hindrances = ""
    @State private var remarks = ""
    @State private var saving = false

    var body: some View {
        NavigationStack {
            Form {
                Section("Was wurde gemacht?") {
                    TextField("Tätigkeit", text: $text, axis: .vertical).lineLimit(4...12).accessibilityIdentifier("diaryEditText")
                    DictationRow(text: $text)
                }
                Section("Noch zu tun") { TextField("Für den nächsten Einsatz", text: $openTasks, axis: .vertical).lineLimit(2...8) }
                Section("Behinderungen") { TextField("Optional", text: $hindrances, axis: .vertical).lineLimit(2...8) }
                Section("Anmerkungen") { TextField("Optional", text: $remarks, axis: .vertical).lineLimit(2...8) }
            }
            .navigationTitle("Bericht bearbeiten")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Speichern") {
                        Task {
                            saving = true
                            defer { saving = false }
                            if changes.isEmpty {
                                dismiss()
                                return
                            }
                            if await save(changes) { dismiss() }
                        }
                    }
                    .disabled(saving)
                    .accessibilityIdentifier("diaryEditSave")
                }
            }
            .onAppear {
                text = entry.text
                openTasks = entry.journal.openTasks ?? ""
                hindrances = entry.journal.hindrances ?? ""
                remarks = entry.journal.remarks ?? ""
            }
        }
    }

    /// Nur geänderte Felder (feldweise Übertragung).
    private var changes: [String: JSONValue] {
        var result: [String: JSONValue] = [:]
        func compare(_ key: String, _ new: String, _ old: String?) {
            let cleaned = DiaryJournal.clean(new)
            if cleaned != DiaryJournal.clean(old) { result[key] = key == "text" ? .string(cleaned ?? "") : JSONValue(cleaned) }
        }
        compare("text", text, entry.text)
        compare("openTasks", openTasks, entry.journal.openTasks)
        compare("hindrances", hindrances, entry.journal.hindrances)
        compare("remarks", remarks, entry.journal.remarks)
        return result
    }
}

/// Nachtrag zu einem Bericht: Fotos (Kamera oder Mediathek) und eine kurze Notiz; die Notiz steht mit Zeitpunkt unter Anmerkungen.
struct DiaryAmendSheet: View {
    let entry: DiaryEntry
    let bauakteId: UUID
    let save: (String, [UUID]) async -> Bool

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @State private var note = ""
    @State private var photos: [Data] = []
    @State private var cameraTarget: String?
    @State private var saving = false

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    TextField("Was ist nachzutragen?", text: $note, axis: .vertical)
                        .lineLimit(3...8)
                        .accessibilityIdentifier("diaryAmendNote")
                    DictationRow(text: $note)
                } header: {
                    Text("Notiz")
                } footer: {
                    Text("Wird mit Datum und Uhrzeit unter Anmerkungen angefügt.")
                }
                Section("Fotos") {
                    FieldPhotoDrafts(title: "Tagesbericht", photos: $photos, onCamera: { cameraTarget = "diary" })
                }
            }
            .modifier(FieldPhotoCamera(target: $cameraTarget) { _, data in photos.append(data) })
            .navigationTitle("Bericht ergänzen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Ergänzen") { Task { await submit() } }
                        .disabled(saving || (DiaryJournal.clean(note) == nil && photos.isEmpty))
                        .accessibilityIdentifier("diaryAmendSave")
                }
            }
        }
    }

    private func submit() async {
        guard let service = model.active?.service else { return }
        saving = true
        defer { saving = false }
        var ids: [UUID] = []
        for data in photos {
            if let id = try? await service.addPhoto(data, to: bauakteId, capturedAt: .now, caption: "Tagesbericht \(entry.day)") { ids.append(id) }
        }
        if await save(note, ids) { dismiss() }
    }
}
