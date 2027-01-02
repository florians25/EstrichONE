import EstrichCore
import SwiftUI

/// Inhalt eines Bereichs der Bauakte als eigene Seite (iPhone) bzw. rechte Spalte (iPad): Listen mit Leerzuständen,
/// Hinzufügen oben rechts, Wischen und Kontextmenüs für die häufigsten Handgriffe.
struct BauakteAreaView: View {
    let area: BauakteArea
    let content: BauakteContent
    var schema: FormSchema?
    var lists = ValueLists([])
    /// In der breiten Darstellung neben der Übersicht (ohne eigenen Seitentitel).
    var embedded = false
    let reload: () async -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.openURL) private var openURL
    @Environment(\.shotScene) private var shotScene
    @Environment(\.horizontalSizeClass) private var sizeClass
    /// Fotos, Videos und Dokumente: gleich die Dokumente zeigen.
    var showsDocuments = false
    @State private var action: BauakteAction?
    /// Basisdaten: einzelnes Feld, das über den Stift an seiner Zeile geändert wird.
    @State private var quickField: FormSchema.Field?
    @State private var toast: BannerMessage?
    @State private var viewing: FileItem?
    @State private var playing: FileItem?
    @State private var previewing: FileItem?
    @State private var editingDocument: FileItem?
    @State private var showsDone = false
    @State private var choosingCustomer = false
    @State private var showsHistory = false
    @State private var editingRoom: RoomEditing?
    /// Screenshot-Modus „protokoll“: Protokoll der Erstbegehung geöffnet.
    @State private var openedInspection: UUID?
    @State private var deletingRoom: Room?
    @State private var editingParty: PartyEditing?
    @State private var removingParty: BauakteParty?
    @State private var waivingInspection = false
    /// Datei, die gerade „Offline verfügbar gemacht“ wird.
    @State private var keepingOffline: UUID?
    /// Blatt „Per E-Mail senden“ für ein Dokument bzw. Protokoll (nur online, Recht „E-Mails an Kunden senden“).
    @State private var mailing: CustomerMailTarget?
    @State private var canMail = false
    /// Rechte des Benutzers: „Hinzufügen“ nur anbieten, was die Rolle darf.
    @State private var permissions: Set<String> = []
    /// Bautagebuch-Bericht bzw. Behinderungsprotokoll drucken oder teilen.
    @State private var printingDiary = false
    @State private var mediaKind: MediaKind = .photos
    @State private var appliedKind = false
    @State private var diarySearch = ""
    /// Bautagebuch (iPhone): Filter nach Verfasser und Zeitraum.
    @State private var diaryFilter = DiaryDetail.Filter()
    /// Screenshot-Modus „tagebuch-detail“: neuester Bericht geöffnet.
    @State private var openedDiary: UUID?

    private enum MediaKind { case photos, videos, documents }

    private var bauakte: Bauakte { content.bauakte }
    private var offlineCenter: OfflineCenter? { model.active?.sync?.offline }

    /// „Offline verfügbar machen“: Original laden (bei archivierten Dateien vom Archivserver) und auf dem Gerät ablegen.
    private func keepOffline(_ file: FileItem) async {
        guard let offlineCenter, keepingOffline == nil else { return }
        keepingOffline = file.id
        defer { keepingOffline = nil }
        do throws(APIError) {
            try await offlineCenter.makeAvailable(file)
            toast = .success(ArchivedFiles.madeAvailableOffline)
        } catch {
            toast = BannerMessage(ArchivedFiles.feedback(for: error, file: file)) { Task { await keepOffline(file) } }
        }
    }

    var body: some View {
        List {
            if embedded {
                Text(area.title)
                    .font(Typo.title)
                    .freeRow()
                    .rowInsets(EdgeInsets(top: Space.s, leading: Space.xs, bottom: 0, trailing: 0))
                    .accessibilityAddTraits(.isHeader)
            }
            switch area {
            case .media: media
            case .work: work
            case .diary: diary
            case .rooms: rooms
            case .initialInspection: initialInspection
            case .protocols: protocols
            case .project: project
            case .contacts: contacts
            case .notes: notes
            }
        }
        .listStyle(.insetGrouped)
        .listSectionSpacing(.compact)
        .modifier(AreaTitle(title: area.title, embedded: embedded))
        .appBarAdd(floatsAdd && canAdd ? addOptions : [])
        .toolbar {
            if !floatsAdd, canAdd { ToolbarItem(placement: .primaryAction) { addMenu } }
        }
        .onAppear { if showsDocuments, !appliedKind { appliedKind = true; mediaKind = .documents } }
        .task { permissions = await MaterialPermissions.load(model) }
        .quickFieldEdit($quickField, bauakte: bauakte, schema: schema, lists: lists, action: $action) { message in
            if let message { toast = .success(message) }
            Task { await reload() }
        }
        .bauakteActions(bauakte, customerName: content.customer?.name, schema: schema, lists: lists, action: $action) { message in
            if let message { toast = .success(message) }
            Task { await reload() }
        }
        .fullScreenCover(item: $viewing) { file in
            PhotoViewer(photos: content.photos.filter(\.isPhoto), selection: file.id) { Task { await reload() } }
        }
        .fullScreenCover(item: $playing) { file in VideoPreview(file: file) }
        .navigationDestination(item: $openedDiary) { id in
            DiaryEntryDetailView(entryId: id, bauakte: bauakte, names: content.names, reload: reload)
        }
        .largeSheet(item: $editingDocument) { file in
            EditDocumentView(file: file) { editingDocument = nil }
        }
        .largeSheet(isPresented: $printingDiary) {
            DiaryReportView(bauakte: bauakte) { printingDiary = false }
        }
        .largeSheet(isPresented: $choosingCustomer) {
            CustomerPickerView(onSelect: { contact in
                choosingCustomer = false
                Task { await assign(contact) }
            })
        }
        .largeSheet(item: $editingParty) { editing in
            PartyEditView(bauakteId: bauakte.id, party: editing.party) { message in
                editingParty = nil
                if let message { toast = .success(message) }
                Task { await reload() }
            }
        }
        .confirmationDialog("Kontakt entfernen?", isPresented: Binding { removingParty != nil } set: { if !$0 { removingParty = nil } },
                            titleVisibility: .visible, presenting: removingParty) { party in
            Button("„\(party.name)“ entfernen", role: .destructive) { Task { await remove(party) } }
        } message: { _ in
            Text("Der Kontakt wird aus dieser Bauakte entfernt. Im Kundenstamm bleibt er erhalten.")
        }
        .largeSheet(item: $editingRoom) { editing in
            RoomEditView(bauakteId: bauakte.id, room: editing.room, defaults: RoomInput(defaults: bauakte.project), floors: floorChoices) { message in
                editingRoom = nil
                if let message { toast = .success(message) }
                Task { await reload() }
            }
        }
        .confirmationDialog("Raum löschen?", isPresented: Binding { deletingRoom != nil } set: { if !$0 { deletingRoom = nil } },
                            titleVisibility: .visible, presenting: deletingRoom) { room in
            Button("„\(room.name)“ löschen", role: .destructive) { Task { await delete(room) } }
        } message: { _ in
            Text("Der Raum wird aus der Bauakte entfernt, auch für das Büro.")
        }
        .navigationDestination(isPresented: $showsHistory) { HistoryView(bauakteId: bauakte.id) }
        .navigationDestination(item: $openedInspection) { id in
            if let inspection = content.inspections.first(where: { $0.id == id }) {
                InspectionProtocolView(inspection: inspection, bauakte: bauakte,
                                       performerName: inspection.performedByUserId.flatMap { content.names[$0] })
            }
        }
        .filePreview($previewing)
        .waiveInitialInspectionAlert(isPresented: $waivingInspection, bauakteId: bauakte.id) { message in
            toast = message
            Task { await reload() }
        }
        .fullScreenCover(item: $mailing) { target in
            CustomerMailView(bauakteId: bauakte.id, attachment: target.attachment) { toast = .success($0) }
        }
        .toast($toast)
        .task {
            if let store = model.active?.sync?.store {
                canMail = await MyPermissions(store: store).cached().contains(CustomerMailDraft.permission)
            }
        }
        .task {
            // Screenshot-Modus „raum“: einen Raum zum Bearbeiten öffnen; „protokoll“: Protokoll der Erstbegehung.
            if shotScene == "raum", area == .rooms, editingRoom == nil, let room = content.rooms.first(where: { $0.notes != nil }) ?? content.rooms.first {
                try? await Task.sleep(for: .milliseconds(400))
                editingRoom = RoomEditing(room: room)
            }
            // „archiv-oeffnen“: archiviertes Dokument öffnen (Ladeanzeige); „archiv-fehler“: Archivserver nicht erreichbar.
            if shotScene == "archiv-oeffnen" || shotScene == "archiv-fehler", area == .media, previewing == nil,
               let archived = content.documents.first(where: \.isArchived) {
                try? await Task.sleep(for: .milliseconds(400))
                previewing = archived
            }
            if shotScene == "kontakt-neu", area == .contacts, editingParty == nil {
                try? await Task.sleep(for: .milliseconds(400))
                editingParty = PartyEditing()
            }
            if shotScene == "tagebuch-detail", area == .diary, openedDiary == nil,
               let newest = content.diary.first(where: { !$0.photoFileIds.isEmpty }) ?? content.diary.first {
                try? await Task.sleep(for: .milliseconds(400))
                openedDiary = newest.id
            }
            if shotScene == "tagebuch-bericht", area == .diary, !printingDiary {
                try? await Task.sleep(for: .milliseconds(400))
                printingDiary = true
            }
            if shotScene == "protokoll", area == .initialInspection, openedInspection == nil, let inspection = content.latestInitialInspection {
                try? await Task.sleep(for: .milliseconds(400))
                openedInspection = inspection.id
            }
        }
        .refreshable {
            await model.active?.sync?.run()
            await reload()
        }
    }

    // MARK: Hinzufügen

    /// Eigene Seite: am Pluszeichen der Navigation. Neben der Bauakte (iPad) und beim Bearbeiten der Basisdaten in der Leiste.
    private var floatsAdd: Bool { !embedded && area != .project }

    /// Wie im Blatt „Erfassen“ der Bauakte; Räume, Kontakte und Basisdaten sind Stammdaten.
    private var canAdd: Bool {
        guard !content.viewOnly else { return false }
        let rights = BauakteRights.orUnknown(permissions)
        return switch area {
        case .media: rights.uploadsPhotos
        case .work: rights.editsWork
        case .diary: rights.writesDiary
        case .initialInspection, .protocols: rights.writesInspections
        case .rooms, .project, .contacts: content.canEditBauakte
        case .notes: rights.writesNotes
        }
    }

    private func addLabel(_ title: String) -> some View {
        Label(title, systemImage: "plus")
    }

    private func option(_ item: BauakteAction, _ symbol: String) -> AppBarAdd.Option {
        AppBarAdd.Option(title: item.title, symbol: symbol) { action = item }
    }

    private var addOptions: [AppBarAdd.Option] {
        switch area {
        case .media: [option(.photo, "camera"), option(.video, "video"), option(.scan, "doc.viewfinder")]
        case .work: [option(.defect, "exclamationmark.triangle"), option(.task, "checklist.unchecked")]
        case .diary: [AppBarAdd.Option(title: "Neuer Tagesbericht", symbol: "square.and.pencil") { action = .diary }]
        case .rooms: [AppBarAdd.Option(title: "Raum hinzufügen", symbol: "plus") { editingRoom = RoomEditing() }]
        case .initialInspection: [option(.inspection, "checklist")]
        case .protocols: [option(.acceptance, "signature"), option(.measurement, "drop")]
        case .project: []
        case .contacts: [AppBarAdd.Option(title: "Kontakt hinzufügen", symbol: "person.badge.plus") { editingParty = PartyEditing() },
                         AppBarAdd.Option(title: content.customer == nil ? "Kunde zuordnen" : "Kunde ändern", symbol: "person.crop.circle.badge.plus") { choosingCustomer = true }]
        case .notes: [AppBarAdd.Option(title: "Neue Notiz", symbol: "note.text") { action = .note }]
        }
    }

    @ViewBuilder
    private var addMenu: some View {
        switch area {
        case .media:
            Menu {
                Button(BauakteAction.photo.title, systemImage: "camera") { action = .photo }
                Button(BauakteAction.video.title, systemImage: "video") { action = .video }
                Button(BauakteAction.scan.title, systemImage: "doc.viewfinder") { action = .scan }
            } label: { addLabel("Hinzufügen") }
        case .work:
            Menu {
                Button(BauakteAction.defect.title, systemImage: "exclamationmark.triangle") { action = .defect }
                Button(BauakteAction.task.title, systemImage: "checklist.unchecked") { action = .task }
            } label: { addLabel("Hinzufügen") }
        case .diary:
            Button { action = .diary } label: { addLabel("Neuer Tagesbericht") }
        case .rooms:
            Button { editingRoom = RoomEditing() } label: { addLabel("Raum hinzufügen") }
                .accessibilityIdentifier("addRoomButton")
        case .initialInspection:
            Button { action = .inspection } label: { addLabel(BauakteAction.inspection.title) }
                .accessibilityIdentifier("addInspectionButton")
        case .protocols:
            Menu {
                Button(BauakteAction.acceptance.title, systemImage: "signature") { action = .acceptance }
                    .accessibilityIdentifier("addAcceptanceButton")
                Button(BauakteAction.measurement.title, systemImage: "drop") { action = .measurement }
            } label: { addLabel("Hinzufügen") }
        case .project:
            Button("Bearbeiten") { action = .editAll }
                .accessibilityIdentifier("editProjectButton")
        case .contacts:
            Menu {
                Button("Kontakt hinzufügen", systemImage: "person.badge.plus") { editingParty = PartyEditing() }
                    .accessibilityIdentifier("addPartyButton")
                Button(content.customer == nil ? "Kunde zuordnen" : "Kunde ändern", systemImage: "person.crop.circle.badge.plus") {
                    choosingCustomer = true
                }
            } label: { addLabel("Hinzufügen") }
        case .notes:
            Button { action = .note } label: { addLabel("Neue Notiz") }
        }
    }

    // MARK: Fotos und Dokumente

    @ViewBuilder
    private var media: some View {
        let photos = content.photos.filter(\.isPhoto)
        let videos = content.photos.filter(\.isVideo)
        Section {
            SegmentPicker("Anzeigen", selection: $mediaKind) {
                Text(photos.isEmpty ? "Fotos" : "Fotos \(photos.count)").tag(MediaKind.photos)
                Text(videos.isEmpty ? "Videos" : "Videos \(videos.count)").tag(MediaKind.videos)
                Text(content.documents.isEmpty ? "Dokumente" : "Dokumente \(content.documents.count)").tag(MediaKind.documents)
            }
            .accessibilityIdentifier("mediaKind")
        }
        .freeCardRow()
        switch mediaKind {
        case .photos:
            if photos.isEmpty {
                Section {
                    EmptyStateView(symbol: "camera", title: "Noch keine Fotos",
                                   message: "Fotos dokumentieren den Stand vor Ort, z. B. Randdämmung, Heizung und Untergrund.",
                                   actionTitle: "Foto aufnehmen", actionSymbol: "camera") { action = .photo }
                }
            }
            mediaDays(photos)
        case .videos:
            if videos.isEmpty {
                Section {
                    EmptyStateView(symbol: "video", title: "Noch keine Videos", message: "Kurze Videos zeigen Zufahrt, Zustand und Abläufe.",
                                   actionTitle: "Video aufnehmen", actionSymbol: "video") { action = .video }
                }
            }
            mediaDays(videos)
        case .documents:
            documents
        }
    }

    /// Aufnahmen nach Tagen, neueste zuerst, drei je Zeile.
    private func mediaDays(_ files: [FileItem]) -> some View {
        let days = Dictionary(grouping: files) { ($0.capturedAt ?? $0.createdAt).map { CalendarDay.string($0) } ?? "" }.sorted { $0.key > $1.key }
        return ForEach(days, id: \.key) { day, items in
            Section(day.isEmpty ? "Ohne Datum" : DiaryRow.dayTitle(day)) {
                PhotoGrid(photos: items.sorted { ($0.capturedAt ?? $0.createdAt ?? .distantPast) > ($1.capturedAt ?? $1.createdAt ?? .distantPast) },
                          spacing: Space.s) { file in
                    if file.isVideo { playing = file } else { viewing = file }
                }
                .freeCardRow()
            }
        }
    }

    private var documents: some View {
        Section {
            if content.documents.isEmpty {
                EmptyStateView(symbol: "doc.viewfinder", title: "Noch keine Dokumente",
                               message: "Lieferscheine, Pläne oder Abnahmen scannen. Sie werden als durchsuchbares PDF gespeichert.",
                               actionTitle: "Dokument scannen", actionSymbol: "doc.viewfinder") { action = .scan }
            }
            ForEach(content.documents) { document in
                let keptOffline = offlineCenter?.isManual(document.id) == true
                Button { previewing = document } label: {
                    DocumentRow(file: document, isLoading: previewing?.id == document.id || keepingOffline == document.id,
                                isKeptOffline: keptOffline)
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("document-\(document.displayName)")
                .contextMenu {
                    Button("Ansehen", systemImage: "eye") { previewing = document }
                    Button("Titel und Art ändern", systemImage: "pencil") { editingDocument = document }
                    if canMail {
                        Button("Per E-Mail senden", systemImage: "envelope") {
                            mailing = CustomerMailTarget(attachment: "file:\(document.id.uuidString.lowercased())")
                        }
                    }
                    // Archivierte Dateien werden nicht automatisch für unterwegs geladen, auf Wunsch aber einzeln.
                    if document.isArchived, offlineCenter != nil {
                        if keptOffline {
                            Button(ArchivedFiles.removeOffline, systemImage: "icloud.slash") {
                                Task { await offlineCenter?.removeManual(document.id) }
                            }
                        } else {
                            Button(ArchivedFiles.makeAvailableOffline, systemImage: "arrow.down.circle") {
                                Task { await keepOffline(document) }
                            }
                        }
                    }
                }
                .swipeActions {
                    Button { editingDocument = document } label: { Label("Bearbeiten", systemImage: "pencil") }
                        .tint(Theme.accentFill)
                }
            }
        }
    }

    // MARK: Aufgaben und Mängel

    @ViewBuilder
    private var work: some View {
        let shown = content.workItems.filter { showsDone ? $0.isDone : !$0.isDone }
        Section {
            SegmentPicker("Anzeigen", selection: $showsDone) {
                Text("Offen (\(content.openItems.count))").tag(false)
                Text("Erledigt (\(content.workItems.count - content.openItems.count))").tag(true)
            }
            .freeRow()
            .rowInsets(EdgeInsets())
        }
        if shown.isEmpty {
            Section {
                EmptyStateView(symbol: showsDone ? "checkmark.circle" : "checklist",
                               title: showsDone ? "Noch nichts erledigt" : "Keine offenen Punkte",
                               message: showsDone ? nil : "Mängel und Aufgaben mit Frist und Zuständigem erscheinen hier.",
                               actionTitle: showsDone ? nil : "Mangel melden", actionSymbol: "exclamationmark.triangle") { action = .defect }
            }
        }
        let defects = shown.filter { $0.kind == .defect }
        let tasks = shown.filter { $0.kind != .defect }
        if !defects.isEmpty {
            Section("Mängel (\(defects.count))") { workRows(defects) }
        }
        if !tasks.isEmpty {
            Section("Aufgaben (\(tasks.count))") { workRows(tasks) }
        }
    }

    private func workRows(_ items: [WorkItem]) -> some View {
        ForEach(items) { item in
            WorkItemRow(item: item, assigneeName: item.assigneeUserId.flatMap { content.names[$0] }.map { PersonName.short($0) }) {
                Task { await toggle(item) }
            }
            .swipeActions(edge: .leading, allowsFullSwipe: true) {
                Button { Task { await toggle(item) } } label: {
                    Label(item.isDone ? "Wieder öffnen" : "Erledigt", systemImage: item.isDone ? "arrow.uturn.backward" : "checkmark")
                }
                .tint(item.isDone ? Theme.textSecondary : Theme.success)
            }
        }
    }

    // MARK: Bautagebuch

    @ViewBuilder
    private var diary: some View {
        if content.diary.isEmpty {
            Section {
                EmptyStateView(symbol: "book", title: "Noch kein Eintrag",
                               message: "Was ist heute passiert? Mit Textbausteinen in wenigen Sekunden erfasst.",
                               actionTitle: "Ersten Eintrag schreiben", actionSymbol: "square.and.pencil") { action = .diary }
            }
        }
        // iPad: Tagesberichte als Liste mit Spalten, Antippen klappt den Bericht auf (DiaryReportTable).
        if UIDevice.current.userInterfaceIdiom == .pad, sizeClass == .regular, !content.diary.isEmpty {
            DiaryReportTable(content: content, expandsNewest: shotScene == "tagesberichte-liste") { file in
                if file.isVideo { playing = file } else { viewing = file }
            }
        } else if !content.diary.isEmpty {
            // iPhone: Vorschau je Bericht, Antippen zeigt den ganzen Bericht. Filter nach Verfasser und Zeitraum.
            let shown = searchedDiary
            Section {
                PageSearchField(text: $diarySearch, prompt: "In Berichten suchen")
                DiaryFilterBar(filter: $diaryFilter, authors: DiaryDetail.authors(content.diary, names: content.names),
                               myId: model.active?.service?.userId, count: shown.count, total: content.diary.count)
                    .padding(.horizontal, Space.xs)
            }
            .freeCardRow()
            if shown.isEmpty {
                Section {
                    Text("Kein Bericht gefunden.").foregroundStyle(Theme.textSecondary)
                    Button("Filter zurücksetzen") {
                        diaryFilter = DiaryDetail.Filter()
                        diarySearch = ""
                    }
                }
            }
            ForEach(Self.diaryMonths(shown)) { group in
                Section(CalendarDay.date("\(group.day)-01")?.formatted(.dateTime.month(.wide).year()) ?? group.day) {
                    ForEach(group.entries) { entry in
                        let linked = Set(entry.photoFileIds + entry.videoFileIds)
                        NavigationLink {
                            DiaryEntryDetailView(entryId: entry.id, bauakte: bauakte, names: content.names, reload: reload)
                        } label: {
                            DiaryPreviewRow(entry: entry, authorName: entry.authorUserId.flatMap { content.names[$0] }.map { PersonName.short($0) },
                                            media: content.photos.filter { linked.contains($0.id) })
                        }
                    }
                }
            }
        }
        if !content.diary.isEmpty {
            Section {
                Button { printingDiary = true } label: { ActionLabel("Bericht drucken oder teilen", systemImage: "printer") }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .freeCardRow()
                    .accessibilityIdentifier("diaryReportButton")
            } footer: {
                Text("Für einen Tag, einen Zeitraum oder die ganze Bauakte, auch nur Personal und Leistungen oder als Behinderungsprotokoll.")
            }
        }
    }

    /// Gefilterte Berichte, in denen alle Suchwörter vorkommen.
    private var searchedDiary: [DiaryEntry] {
        let entries = diaryFilter.apply(content.diary)
        let words = diarySearch.lowercased().split(separator: " ")
        guard !words.isEmpty else { return entries }
        return entries.filter { entry in
            let text = ([DiaryRow.dayTitle(entry.day), entry.authorUserId.flatMap { content.names[$0] } ?? ""] + DiaryDetail.blocks(entry).map(\.text))
                .joined(separator: " ").lowercased()
            return words.allSatisfy { text.contains($0) }
        }
    }

    /// Berichte je Monat („2027-01“), in der Reihenfolge der Liste.
    static func diaryMonths(_ entries: [DiaryEntry]) -> [DiaryDay] {
        Dictionary(grouping: entries) { String($0.day.prefix(7)) }.sorted { $0.key > $1.key }.map { DiaryDay(day: $0.key, entries: $0.value) }
    }

    /// Berichte eines Monats.
    struct DiaryDay: Identifiable {
        let day: String
        let entries: [DiaryEntry]
        var id: String { day }
    }

    // MARK: Räume und Flächen

    @ViewBuilder
    private var rooms: some View {
        if content.rooms.isEmpty {
            Section {
                EmptyStateView(symbol: "square.split.2x2", title: "Noch keine Räume",
                               message: "Räume mit Fläche, Estrichdicke und Heizung erfassen. Die Summen werden automatisch berechnet.",
                               actionTitle: "Raum hinzufügen", actionSymbol: "plus") { editingRoom = RoomEditing() }
            }
        } else {
            Section {
                RoomTotalsView(rooms: content.rooms)
                    .freeCardRow()
            } footer: {
                if let planned = bauakte.project.totalArea {
                    Text(Self.areaComparison(planned: planned, measured: RoomTotals(content.rooms).area))
                }
            }
            ForEach(roomFloors) { group in
                Section {
                    ForEach(group.rooms) { room in
                        roomRow(room)
                    }
                } header: {
                    HStack {
                        Text(group.name)
                        Spacer()
                        Text("\(RoomTotals(group.rooms).area.formatted(.number.precision(.fractionLength(0...1)))) m²").monospacedDigit().foregroundStyle(Theme.accent)
                    }
                }
            }
        }
    }

    private func roomRow(_ room: Room) -> some View {
        Button { editingRoom = RoomEditing(room: room) } label: { RoomRow(room: room) }
            .buttonStyle(.plain)
            .accessibilityIdentifier("room-\(room.name)")
            .swipeActions(edge: .leading, allowsFullSwipe: true) {
                if let next = room.status.next {
                    Button { Task { await setStatus(next, of: room) } } label: { Label(next.title, systemImage: next.symbol) }
                        .tint(next == .ready ? Theme.success : Theme.accentFill)
                }
            }
            .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                Button(role: .destructive) { deletingRoom = room } label: { Label("Löschen", systemImage: "trash") }
            }
            .contextMenu {
                Button("Bearbeiten", systemImage: "pencil") { editingRoom = RoomEditing(room: room) }
                Picker("Stand", selection: Binding { room.status } set: { status in Task { await setStatus(status, of: room) } }) {
                    ForEach(RoomStatus.allCases) { status in Label(status.title, systemImage: status.symbol).tag(status) }
                }
                Button("Löschen", systemImage: "trash", role: .destructive) { deletingRoom = room }
            }
    }

    /// Fläche der Räume gegen die Fläche aus den Basisdaten – fällt eine Lücke auf, steht sie da.
    static func areaComparison(planned: Double, measured: Double) -> String {
        func m2(_ value: Double) -> String { "\(value.formatted(.number.precision(.fractionLength(0...1)))) m²" }
        let gap = planned - measured
        if abs(gap) < 0.05 { return "Passt zur Fläche aus den Basisdaten (\(m2(planned)))." }
        return gap > 0 ? "Laut Basisdaten \(m2(planned)), in den Räumen fehlen noch \(m2(gap))."
                       : "In den Räumen \(m2(-gap)) mehr als in den Basisdaten (\(m2(planned)))."
    }

    /// Räume je Geschoss in Bauabfolge.
    private var roomFloors: [RoomFloorGroup] {
        var groups: [RoomFloorGroup] = []
        for room in content.rooms {
            let name = room.floor?.compactText ?? "Ohne Geschoss"
            if let index = groups.firstIndex(where: { $0.name == name }) {
                groups[index].rooms.append(room)
            } else {
                groups.append(RoomFloorGroup(name: name, rooms: [room]))
            }
        }
        return groups
    }

    /// Geschosse zur Auswahl: die der Bauakte (Basisdaten „KG, EG, OG“ und Räume) zuerst, dahinter die üblichen.
    private var floorChoices: [String] {
        FloorChoice.choices(project: bauakte.project, rooms: content.rooms)
    }

    // MARK: Erstbegehung

    /// Wie der Reiter „Erstbegehung“ der Dokumentation im Büro: Status und Termin, Durchführen bzw. Vermerk,
    /// alle Protokolle (mit PDF in der Protokollansicht), Fotos und abgelegte Protokoll-PDFs.
    @ViewBuilder
    private var initialInspection: some View {
        let overview = content.initialInspection
        let photos = content.photos.filter { overview.photoIds.contains($0.id) }
        let documents = content.initialInspectionDocuments
        Section {
            LabeledContent("Status") {
                Chip(text: overview.status.title, tone: overview.status.chipTone)
                    .accessibilityIdentifier("initialInspectionStatus")
            }
            LabeledContent("Termin", value: overview.appointment.map(InitialInspectionOverview.appointmentText) ?? "nicht geplant")
                .accessibilityIdentifier("initialInspectionAppointment")
            if let latest = overview.protocols.first {
                LabeledContent("Durchgeführt", value: [latest.performedAt?.formatted(date: .numeric, time: .shortened),
                                                      latest.performedByUserId.flatMap { content.names[$0] }.map { PersonName.short($0) }]
                    .compactMap { $0 }.joined(separator: ", "))
            }
            switch overview.status {
            case .waived:
                InitialInspectionWaiverRow(bauakte: bauakte, undo: content.canEditBauakte ? resumeAction : nil)
            case .open, .planned:
                Button { action = .inspection } label: { Label("Erstbegehung durchführen", systemImage: "checklist") }
                    .font(Typo.subheadStrong)
                    .accessibilityIdentifier("startInitialInspectionButton")
                if content.canEditBauakte {
                    Button { waivingInspection = true } label: {
                        Label(InitialInspectionState.waiveButtonTitle, systemImage: "xmark.circle")
                    }
                    .accessibilityIdentifier("waiveInitialInspectionButton")
                }
            case .done:
                if let latest = overview.protocols.first {
                    Button { openedInspection = latest.id } label: { Label("Protokoll ansehen", systemImage: "doc.richtext") }
                        .accessibilityIdentifier("openInitialProtocolButton")
                }
            }
        } header: {
            Text("Erstbegehung")
        } footer: {
            if overview.status == .open {
                Text("Termine plant das Büro.")
            }
        }
        if !overview.protocols.isEmpty {
            Section {
                ForEach(overview.protocols) { inspection in
                    NavigationLink {
                        InspectionProtocolView(inspection: inspection, bauakte: bauakte,
                                               performerName: inspection.performedByUserId.flatMap { content.names[$0] })
                    } label: {
                        InspectionRow(inspection: inspection, performerName: inspection.performedByUserId.flatMap { content.names[$0] }.map { PersonName.short($0) })
                    }
                    .accessibilityIdentifier("inspectionProtocolLink")
                }
            } header: {
                Text("Protokolle (\(overview.protocols.count))")
            }
        }
        if !photos.isEmpty || !documents.isEmpty {
            Section {
                if !photos.isEmpty {
                    PhotoGrid(photos: photos) { file in
                        if file.isVideo { playing = file } else { viewing = file }
                    }
                    .rowInsets(EdgeInsets(top: Space.m, leading: Space.m, bottom: Space.m, trailing: Space.m))
                }
                ForEach(documents) { document in
                    Button { previewing = document } label: {
                        DocumentRow(file: document, isLoading: previewing?.id == document.id)
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("initialDocument-\(document.displayName)")
                }
            } header: {
                Text("Fotos und Dokumente (\(photos.count + documents.count))")
            }
        }
    }

    // MARK: Abnahme und Messungen

    @ViewBuilder
    private var protocols: some View {
        Section {
            if content.acceptances.isEmpty {
                EmptyStateView(symbol: "signature", title: "Noch keine Abnahme",
                               message: "Abnahmeprotokoll mit Mängeln, Fotos und Unterschriften, auch ohne Verbindung.",
                               actionTitle: "Abnahme erfassen", actionSymbol: "signature") { action = .acceptance }
            }
            ForEach(content.acceptances) { acceptance in
                NavigationLink {
                    AcceptanceDetailView(acceptanceId: acceptance.id, bauakteId: bauakte.id)
                } label: {
                    AcceptanceRow(acceptance: acceptance)
                }
                .accessibilityIdentifier("acceptanceLink")
                .contextMenu {
                    if canMail, let pdf = acceptance.pdfFileId {
                        Button("Per E-Mail senden", systemImage: "envelope") {
                            mailing = CustomerMailTarget(attachment: "file:\(pdf.uuidString.lowercased())")
                        }
                    }
                }
            }
        } header: {
            Text("Abnahme")
        }
        Section {
            if content.measurements.isEmpty {
                Button { action = .measurement } label: { Label("CM-Messung erfassen", systemImage: "drop") }
            }
            ForEach(content.measurements) { inspection in
                InspectionRow(inspection: inspection, performerName: inspection.performedByUserId.flatMap { content.names[$0] }.map { PersonName.short($0) })
            }
        } header: {
            Text("CM-Messungen")
        } footer: {
            Text("Grenzwerte nach den gängigen Merkblättern.")
        }
    }

    // MARK: Basisdaten

    @ViewBuilder
    private var project: some View {
        if let description = FreeText.clean(bauakte.description) {
            Section {
                HStack(alignment: .top, spacing: Space.s) {
                    FreeTextBlock(title: "Bemerkungen", text: description, symbol: "doc.text")
                        .frame(maxWidth: .infinity, alignment: .leading)
                    if content.canEditBauakte {
                        ElementEditButton(label: "Bemerkungen bearbeiten") { action = .sectionRemarks }
                    }
                }
            }
        }
        // Der geplante Zeitraum steht als erste Zeile in den Basisdaten.
        ProjectSection(bauakte: bauakte, schema: schema, lists: lists, photos: content.photos.filter(\.isPhoto), onPhoto: { viewing = $0 },
                       editField: content.canEditBauakte ? { quickField = $0 } : nil) {
            action = .editAll
        }
        SiteConditionsSection(bauakte: bauakte, lists: lists, photos: content.photos.filter(\.isPhoto), canEdit: content.canEditBauakte,
                              onPhoto: { viewing = $0 }, editField: { key in
                                  if let field = schema?.conditionField(key) { quickField = field } else { action = .sectionConditions }
                              }) { action = .editAllConditions }
    }

    // MARK: Kontakte

    @ViewBuilder
    private var contacts: some View {
        Section {
            if let customer = content.customer {
                NavigationLink {
                    CustomerCardView(contactId: customer.id)
                } label: {
                    CustomerSummary(contact: customer, showsActions: false)
                }
                contactActions(phone: customer.phone, email: customer.email, address: customer.addressLine)
                if let notes = customer.notes, !FreeText.points(notes).isEmpty {
                    HintPointsBlock(title: "Notiz zum Kunden", text: notes, symbol: "note.text")
                        .rowInsets(EdgeInsets(top: Space.s, leading: Space.s, bottom: Space.s, trailing: Space.s))
                }
            } else {
                EmptyStateView(symbol: "person.crop.circle.badge.plus", title: "Kein Kunde zugeordnet",
                               message: "Der Kunde wird mit der Bauakte übertragen und im Büro verknüpft.",
                               actionTitle: content.canEditBauakte ? "Kunde zuordnen" : nil, actionSymbol: "person.crop.circle.badge.plus") { choosingCustomer = true }
                    .accessibilityIdentifier("assignCustomerButton")
            }
        } header: {
            Text("Kunde")
        }
        Section {
            if bauakte.siteContactName == nil, bauakte.siteContactPhone == nil {
                Text("Kein Ansprechpartner vor Ort hinterlegt. Die Angabe pflegt das Büro.")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
            } else {
                DetailRow(bauakte.siteContactName ?? "Ansprechpartner vor Ort", subtitle: bauakte.siteContactPhone,
                          symbol: "person.badge.shield.checkmark") {
                    if let url = ContactLink.phone(bauakte.siteContactPhone) {
                        Link(destination: url) { Label("Anrufen", systemImage: "phone.fill") }
                            .buttonStyle(IconButtonStyle())
                    }
                }
            }
            // Hinweise und Zugang der Baustelle (z. B. Wasser, Strom, Mischplatz) beim Ansprechpartner vor Ort, je Zeile ein Punkt.
            if let notes = bauakte.siteNotesAndAccess, !FreeText.points(notes).isEmpty {
                HintPointsBlock(title: "Hinweise und Zugang", text: notes, symbol: "info.circle")
                    .rowInsets(EdgeInsets(top: Space.s, leading: Space.s, bottom: Space.s, trailing: Space.s))
            }
        } header: {
            Text("Vor Ort")
        }
        partySections
        Section {
            DetailRow(bauakte.addressLine ?? "Adresse fehlt", subtitle: bauakte.hasLocation ? "Standort gespeichert" : nil,
                      symbol: "mappin.and.ellipse", titleColor: bauakte.addressLine == nil ? Theme.warning : Theme.textPrimary) {
                if let url = MapsLink.url(for: bauakte) {
                    Link(destination: url) { Label("Route starten", systemImage: "arrow.triangle.turn.up.right.diamond.fill") }
                        .buttonStyle(IconButtonStyle())
                        .accessibilityIdentifier("navigateButton")
                }
            }
        } header: {
            Text("Baustelle")
        }
    }

    private func contactActions(phone: String?, email: String?, address: String?) -> some View {
        ActionButtonRow {
            if let url = ContactLink.phone(phone) {
                Button { openURL(url) } label: { Label("Anrufen", systemImage: "phone.fill") }
                    .accessibilityIdentifier("callCustomerButton")
            }
            if let url = ContactLink.email(email) {
                Button { openURL(url) } label: { Label("E-Mail", systemImage: "envelope.fill") }
            }
            if let url = MapsLink.url(address: address) {
                Button { openURL(url) } label: { Label("Route", systemImage: "car.fill") }
            }
        }
        .rowInsets(EdgeInsets(top: Space.s, leading: Space.s, bottom: Space.s, trailing: Space.s))
    }

    // MARK: Notizen und Verlauf

    @ViewBuilder
    private var notes: some View {
        Section {
            if content.notes.isEmpty {
                EmptyStateView(symbol: "note.text", title: "Noch keine Notizen",
                               message: "Hinweise wie Schlüsselübergabe oder Absprachen mit dem Kunden. Für alle Beteiligten der Bauakte sichtbar.",
                               actionTitle: "Notiz schreiben", actionSymbol: "square.and.pencil") { action = .note }
            }
            ForEach(content.notes) { note in
                NoteRow(note: note, authorName: note.authorUserId.flatMap { content.names[$0] }.map { PersonName.short($0) })
            }
        } header: {
            Text("Notizen (\(content.notes.count))")
        }
        Section {
            Button { showsHistory = true } label: {
                DetailRow("Änderungsverlauf", subtitle: "Wer hat was wann geändert", symbol: "clock.arrow.circlepath") { Chevron() }
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("historyLink")
        }
    }

    // MARK: Ändern

    private var resumeAction: () -> Void {
        { Task { await resumeInitialInspection() } }
    }

    /// Vermerk „Erstbegehung nicht erforderlich“ aufheben (offline möglich).
    private func resumeInitialInspection() async {
        do throws(BauakteError) {
            try await model.active?.service?.resumeInitialInspection(of: bauakte.id)
            model.active?.sync?.localChangeMade()
            toast = "Vermerk aufgehoben. Die Erstbegehung ist wieder offen."
        } catch {
            toast = .error(error.message)
        }
        await reload()
    }

    private func toggle(_ item: WorkItem) async {
        try? await model.active?.service?.setStatus(item.isDone ? .open : .done, of: item.id)
        model.active?.sync?.localChangeMade()
        await reload()
    }

    private func setStatus(_ status: RoomStatus, of room: Room) async {
        var input = RoomInput(room)
        input.status = status
        do throws(RoomError) {
            try await model.active?.service?.updateRoom(room, to: input)
            model.active?.sync?.localChangeMade()
            toast = "\(room.name): \(status.title)"
        } catch {
            toast = .error(error.message)
        }
        await reload()
    }

    private func delete(_ room: Room) async {
        do throws(RoomError) {
            try await model.active?.service?.deleteRoom(room.id)
            model.active?.sync?.localChangeMade()
            toast = "Raum gelöscht"
        } catch {
            toast = .error(error.message)
        }
        deletingRoom = nil
        await reload()
    }

    // MARK: Kontakte der Bauakte

    /// Hauptkontakt zuerst, dann nach Rolle gruppiert (Bauherr, Ansprechpartner vor Ort, Bauleiter, Architekt …).
    @ViewBuilder
    private var partySections: some View {
        let parties = content.parties
        if parties.isEmpty {
            Section {
                EmptyStateView(symbol: "person.2", title: "Noch keine Kontakte",
                               message: "Bauleiter, Architekt und Ansprechpartner vor Ort mit Telefonnummer und Anschrift.",
                               actionTitle: content.canEditBauakte ? "Kontakt hinzufügen" : nil, actionSymbol: "person.badge.plus") { editingParty = PartyEditing() }
            } header: {
                Text("Kontakte")
            }
        } else {
            let groups = PartyRole.allCases.compactMap { role -> (PartyRole, [BauakteParty])? in
                let members = parties.filter { $0.role == role && !$0.isPrimary }
                return members.isEmpty ? nil : (role, members)
            }
            if let primary = parties.first(where: \.isPrimary) {
                Section {
                    partyCard(primary)
                } header: {
                    Text("Hauptkontakt")
                }
            }
            ForEach(groups, id: \.0) { role, members in
                Section {
                    ForEach(members) { partyCard($0) }
                } header: {
                    Text(members.count == 1 ? role.title : "\(role.title) (\(members.count))")
                }
            }
            if content.canEditBauakte {
                Section {
                    Button { editingParty = PartyEditing() } label: { Label("Kontakt hinzufügen", systemImage: "person.badge.plus") }
                }
            }
        }
    }

    private func partyCard(_ party: BauakteParty) -> some View {
        PartyCard(party: party, canEdit: content.canEditBauakte,
                  onEdit: { editingParty = PartyEditing(party: party) },
                  onRole: { role in Task { await change(party) { $0.role = role } } },
                  onPrimary: { Task { await change(party) { $0.isPrimary = true } } },
                  onRemove: { removingParty = party })
    }

    private func change(_ party: BauakteParty, _ update: (inout PartyEdit) -> Void) async {
        guard let service = model.active?.service, let entity = try? await service.store.entity(.bauakteParty, party.id) else { return }
        var edit = PartyEdit(entity)
        update(&edit)
        do throws(BauakteError) {
            try await service.saveParty(edit, id: party.id, bauakteId: bauakte.id)
            model.active?.sync?.localChangeMade()
            toast = edit.isPrimary && !party.isPrimary ? "\(party.name) ist Hauptkontakt" : "\(party.name): \(edit.role.title)"
        } catch {
            toast = .error(error.message)
        }
        await reload()
    }

    private func remove(_ party: BauakteParty) async {
        do throws(BauakteError) {
            try await model.active?.service?.deleteParty(party.id)
            model.active?.sync?.localChangeMade()
            toast = "Kontakt entfernt"
        } catch {
            toast = .error(error.message)
        }
        removingParty = nil
        await reload()
    }

    private func assign(_ contact: Contact) async {
        try? await model.active?.service?.assignCustomer(contact.id, to: bauakte.id)
        model.active?.sync?.localChangeMade()
        await reload()
    }
}

/// Räume eines Geschosses.
private struct RoomFloorGroup: Identifiable {
    let name: String
    var rooms: [Room]
    var id: String { name }
}

/// Raum im Bearbeitungsblatt: neu (ohne Raum) oder vorhanden.
private struct RoomEditing: Identifiable {
    let id = UUID()
    var room: Room?
}

/// Seitentitel nur, wenn der Bereich eine eigene Seite ist.
private struct AreaTitle: ViewModifier {
    let title: String
    let embedded: Bool

    func body(content: Content) -> some View {
        if embedded {
            content
        } else {
            content.pageTitle(title).navigationBarTitleDisplayMode(.inline)
        }
    }
}

private extension InitialInspectionOverview.Status {
    /// Farbe des Status wie im Büro: offen (Warnung), geplant (Akzent), durchgeführt (Erfolg), nicht erforderlich (neutral).
    var chipTone: Chip.Tone {
        switch self {
        case .open: .warning
        case .planned: .accent
        case .done: .success
        case .waived: .neutral
        }
    }
}
