import EstrichCore
import MapKit
import SwiftUI

/// Was die Ansicht „Bauakte vor Ort“ auslöst; ausgeführt von `BauakteDetailView` mit den bestehenden Editoren und Bereichen.
enum BauakteOnSiteCommand {
    /// Kamera, Formular oder Editor öffnen (wie aus „Erfassen“).
    case capture(BauakteAction)
    /// Bereich der Bauakte öffnen (Fotos und Dokumente, Bautagebuch, Kontakte …).
    case area(BauakteArea)
    case preview(FileItem)
    /// Eine Kenndate ändern (Stelle in der Liste der Kenndaten).
    case editFact(Int)
    /// Zur vollständigen Bauakte wechseln.
    case allDetails
}

/// iPad-Ansicht der Bauakte: oben der Kopf mit Status, Adresse und den Schnellaktionen wie auf dem iPhone, darunter die Kenndaten
/// über die ganze Breite, dann zwei Spalten (ab 1080 Punkten drei) mit allem, was vor Ort gilt, und unten alle Bereiche
/// der Bauakte mit Kurzinfo. Mit Berechtigung lässt sich jede Angabe direkt über den Stift ändern.
/// Alles aus der lokalen Ablage, also auch ohne Verbindung; Erfasstes läuft über die bestehende Übertragung.
/// Zusammenstellung und Reihenfolge: `OnSiteBoard` (EstrichCore).
struct BauakteOnSiteView: View {
    let content: BauakteContent
    let modules: AppModules
    /// Kenndaten (Wichtigste Angaben der Bauakte wie im Steckbrief).
    let keyFacts: [InfoItem]
    /// Wertelisten des Betriebs (Restsand usw. für die Baustellenbedingungen).
    var lists = ValueLists([])
    /// Inhalt des bestehenden Statusmenüs; `nil`: Status nur anzeigen (nicht berechtigt bzw. nur ansehen).
    let statusMenu: AnyView?
    /// Materialbedarf sichtbar (Modul „Bestellungen“ und Recht).
    let showsMaterial: Bool
    /// Schnellaktionen (Route, Anrufen, Chat, Foto, Material) und Kennzeichen im Kopf, wie auf dem iPhone.
    let actions: AnyView
    let chips: AnyView
    /// Zahl der erfassten Basisdaten (Kurzinfo im Bereich „Basisdaten“).
    let projectCount: Int
    let width: CGFloat
    let perform: (BauakteOnSiteCommand) -> Void

    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.openURL) private var openURL

    private var bauakte: Bauakte { content.bauakte }
    private var today: String { CalendarDay.string(.now) }

    private var input: OnSiteBoard.Input {
        OnSiteBoard.Input(
            today: today,
            tasksOn: modules.anyOn(AppModules.tasks, AppModules.defects),
            openWork: content.openItems.map {
                OnSiteBoard.WorkPoint(id: $0.id.uuidString, title: $0.title, isDefect: $0.kind == .defect, dueDate: $0.dueDate)
            },
            viewOnly: content.viewOnly)
    }

    private var columnCount: Int { OnSiteBoard.boardColumnCount(width: width, largeText: typeSize.isAccessibilitySize) }
    /// Feste Spaltenbreite: mehrzeilige Zeilen werden mit derselben Breite gemessen und gezeichnet.
    private var columnWidth: CGFloat { (width - Space.l * CGFloat(columnCount + 1)) / CGFloat(columnCount) }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Space.l) {
                header
                keyFactsCard
                HStack(alignment: .top, spacing: Space.l) {
                    ForEach(Array(sections.enumerated()), id: \.offset) { _, column in
                        VStack(alignment: .leading, spacing: Space.l) {
                            ForEach(column, id: \.self) { boardSection($0) }
                        }
                        .frame(width: columnWidth, alignment: .topLeading)
                    }
                }
                areasSection
            }
            .padding(Space.l)
        }
        .background(Theme.canvas)
        .accessibilityIdentifier("bauakteOnSite")
    }

    private var sections: [[OnSiteBoard.BoardSection]] {
        OnSiteBoard.boardColumns(infoBlocks, hasMedia: !stripFiles.isEmpty, hasWork: input.tasksOn && !content.viewOnly,
                                 hasCaptured: !captured.isEmpty, count: columnCount)
    }

    @ViewBuilder
    private func boardSection(_ section: OnSiteBoard.BoardSection) -> some View {
        switch section {
        case .media: mediaSection
        case .work: workSection
        case .captured: capturedSection
        default: if let block = OnSiteBoard.InfoBlock(rawValue: section.rawValue) { infoBlock(block) }
        }
    }

    // MARK: Kopf

    private var header: some View {
        // Links Nummer, Bauvorhaben und Adresse, rechts Status und „Alle Details“, darunter die Schnellaktionen.
        let large = typeSize.isAccessibilitySize
        let line = large ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.m)) : AnyLayout(HStackLayout(alignment: .top, spacing: Space.m))
        let trailing = large ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.s)) : AnyLayout(HStackLayout(alignment: .center, spacing: Space.s))
        return Card(spacing: Space.m) {
            line {
                VStack(alignment: .leading, spacing: Space.xs) {
                    HStack(spacing: Space.s) {
                        Text(bauakte.number ?? "Neu, noch ohne Nummer")
                            .font(Typo.subhead.monospacedDigit())
                            .foregroundStyle(Theme.textSecondary)
                        SyncStateBadge(state: bauakte.syncState)
                    }
                    Text(bauakte.title)
                        .font(Typo.title)
                        .foregroundStyle(Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityAddTraits(.isHeader)
                    Label(bauakte.addressLine ?? "Adresse fehlt", systemImage: bauakte.addressLine == nil ? "mappin.slash" : "mappin.and.ellipse")
                        .font(Typo.subhead)
                        .foregroundStyle(bauakte.addressLine == nil ? Theme.warning : Theme.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                    chips
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                trailing {
                    statusBadge
                    Button { perform(.allDetails) } label: {
                        Label("Alle Details", systemImage: "list.bullet.rectangle")
                    }
                    .estrichButton(.secondary, size: .regular)
                    .accessibilityHint("Zeigt die vollständige Bauakte mit allen Bereichen")
                    .accessibilityIdentifier("onSiteAllDetails")
                }
                .fixedSize()
            }
            actions
                .frame(maxWidth: 620)
        }
    }

    // MARK: Kenndaten

    /// Kenndaten über die ganze Breite, drei bis fünf nebeneinander. Mit Berechtigung ändert Antippen die einzelne Angabe,
    /// auch eine noch fehlende; ohne Berechtigung stehen nur erfasste Angaben da.
    @ViewBuilder
    private var keyFactsCard: some View {
        let editable = content.canEditBauakte
        let facts = Array(keyFacts.enumerated()).filter { editable || !$0.element.value.isEmpty }
        let perRow = columnCount == 1 ? 1 : max(2, min(5, Int(width / 215)))
        Card(spacing: Space.m) {
            blockHeader("Wichtigste Angaben", symbol: "square.stack.3d.up", edit: facts.isEmpty ? .project : .sectionKeyFacts)
            if facts.isEmpty {
                Text(bauakte.project.keyFactsText ?? "Noch keine Angaben erfasst.")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
            } else {
                Grid(alignment: .topLeading, horizontalSpacing: Space.l, verticalSpacing: Space.m) {
                    ForEach(Array(stride(from: 0, to: facts.count, by: perRow)), id: \.self) { start in
                        if start > 0 { Divider() }
                        GridRow {
                            ForEach(start..<(start + perRow), id: \.self) { position in
                                if position < facts.count {
                                    factCell(facts[position].element, index: facts[position].offset, editable: editable)
                                } else {
                                    Color.clear.frame(maxWidth: .infinity).frame(height: 0)
                                }
                            }
                        }
                    }
                }
            }
            BauakteStampText(bauakte: bauakte)
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("onSiteKeyFacts")
    }

    private func factCell(_ fact: InfoItem, index: Int, editable: Bool) -> some View {
        Button { perform(.editFact(index)) } label: {
            FactLine(item: fact, mark: editable ? .edit : nil)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .allowsHitTesting(editable)
        .accessibilityHint(editable ? "Antippen zum Ändern" : "")
        .accessibilityIdentifier("onSiteFact-\(index)")
    }

    // MARK: Bereiche

    /// Alle Bereiche der Bauakte mit Kurzinfo, direkt antippbar.
    private var areasSection: some View {
        let areas = BauakteArea.allCases.filter { $0.isAvailable(modules) }
        let perRow = columnCount == 1 ? 1 : width >= 1080 ? 4 : 3
        return VStack(alignment: .leading, spacing: Space.m) {
            columnTitle("Bereiche")
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: Space.m, alignment: .top), count: perRow), spacing: Space.m) {
                ForEach(areas) { area in
                    let summary = area.summary(content, projectCount: area == .project ? projectCount : 0)
                    areaTile(area.title, detail: summary.text.prefix(1).uppercased() + summary.text.dropFirst(), symbol: area.symbol,
                             warns: summary.isMissing, identifier: "onSiteArea-\(area.rawValue)") { perform(.area(area)) }
                }
                if showsMaterial {
                    areaTile("Materialbedarf", detail: "Anforderungen ansehen", symbol: "shippingbox", warns: false, identifier: "onSiteMaterial") {
                        perform(.capture(.materialList))
                    }
                }
            }
        }
    }

    private func areaTile(_ title: String, detail: String, symbol: String, warns: Bool, identifier: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: Space.m) {
                Image(systemName: symbol)
                    .font(.title3)
                    .foregroundStyle(Theme.accent)
                    .frame(width: 28)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(title).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                    Text(detail).font(Typo.meta).foregroundStyle(warns ? Theme.warning : Theme.textSecondary)
                }
                .lineLimit(2)
                .multilineTextAlignment(.leading)
                .frame(maxWidth: .infinity, alignment: .leading)
                Chevron()
            }
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity, minHeight: 68, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(RowButtonStyle())
        .card()
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier(identifier)
    }

    /// Status als farbiges Kennzeichen oben rechts, so hoch wie „Alle Details“; Antippen öffnet das bestehende Statusmenü
    /// (nur mit Berechtigung).
    @ViewBuilder
    private var statusBadge: some View {
        if let statusMenu {
            Menu { statusMenu } label: { statusLabel(changeable: true) }
                .menuStyle(.button)
                .buttonStyle(.plain)
                .accessibilityLabel("Status: \(bauakte.phase.title). Ändern")
                .accessibilityIdentifier("onSiteStatusBadge")
        } else {
            statusLabel(changeable: false)
                .accessibilityElement(children: .ignore)
                .accessibilityLabel("Status: \(bauakte.phase.title)")
                .accessibilityIdentifier("onSiteStatusBadge")
        }
    }

    private func statusLabel(changeable: Bool) -> some View {
        HStack(spacing: 6) {
            Image(systemName: bauakte.phase.symbol)
                .font(.subheadline.weight(.semibold))
                .accessibilityHidden(true)
            Text(bauakte.phase.title)
                .font(Typo.subheadStrong)
                .strikethrough(bauakte.phase == .cancelled)
                .lineLimit(1)
            if changeable {
                Image(systemName: "chevron.up.chevron.down")
                    .font(.caption.weight(.semibold))
                    .accessibilityHidden(true)
            }
        }
        .foregroundStyle(bauakte.phase.tint)
        .padding(.horizontal, Space.m)
        .frame(minHeight: Size.minTap)
        .background(bauakte.phase.softTint, in: Capsule())
        .fixedSize()
        .contentShape(Capsule())
    }

    // MARK: Zur Information

    /// Hinweise und Zugang als eigener Hinweisblock, wie am Telefon.
    private var siteNotePoints: [OnSiteBoard.ConditionPoint] { OnSiteBoard.siteNotePoints(bauakte.siteNotesAndAccess) }
    /// Baustellenbedingungen mit Bezeichnung (ohne das, was schon unter Hinweise und Zugang steht), wie am Telefon.
    private var conditionPoints: [OnSiteBoard.ConditionPoint] {
        OnSiteBoard.conditionPoints(lines: SiteConditions.lines(bauakte.project, lists: lists), siteNotes: bauakte.siteNotesAndAccess)
    }
    private var mixingPhotos: [FileItem] {
        bauakte.project.mixingSitePhotoIds.compactMap { id in content.photos.first { $0.id == id && $0.isPhoto } }
    }
    private var remarks: String? {
        FreeText.clean([bauakte.originNote, FreeText.clean(bauakte.description)].compactMap { $0 }.joined(separator: "\n"))
    }
    private var dispositionNotes: [String] {
        var seen = Set<String>()
        return content.todayAssignments.compactMap { FreeText.clean($0.notes) }.filter { seen.insert($0).inserted }
    }

    private var openTasksEntry: (title: String, text: String)? {
        guard let entry = DiaryEntry.latestOpenTasks(content.diary), let open = DiaryJournal.clean(entry.journal.openTasks) else { return nil }
        let date = CalendarDay.date(entry.day).map { $0.formatted(date: .numeric, time: .omitted) } ?? entry.day
        return ("Noch zu tun laut Tagesbericht vom \(date)", open)
    }


    private var infoBlocks: [OnSiteBoard.InfoBlock] {
        OnSiteBoard.infoBlocks(
            hasSiteContact: bauakte.siteContactName != nil || bauakte.siteContactPhone != nil || content.customer != nil,
            hasHints: !content.pinnedNotes.isEmpty || !dispositionNotes.isEmpty,
            hasKeyFacts: false,
            hasToday: !content.todayAssignments.isEmpty,
            hasOpenTasks: openTasksEntry != nil,
            hasSiteNotes: !siteNotePoints.isEmpty,
            hasConditions: !conditionPoints.isEmpty || !mixingPhotos.isEmpty,
            hasRemarks: remarks != nil)
    }

    @ViewBuilder
    private func infoBlock(_ block: OnSiteBoard.InfoBlock) -> some View {
        switch block {
        case .address:
            // Standort: Adresse und darunter eine kleine Karte (Tippen startet die Route); ohne Kartenpunkt ein Knopf.
            Card(spacing: Space.s) {
                blockHeader("Standort", symbol: "mappin.and.ellipse", edit: .siteAddress)
                VStack(alignment: .leading, spacing: Space.s) {
                    // Straße und Ort je Zeile, damit der Ort nicht getrennt wird.
                    Text(bauakte.addressLine?.replacingOccurrences(of: ", ", with: "\n") ?? "Adresse fehlt")
                        .font(Typo.headline)
                        .foregroundStyle(bauakte.addressLine == nil ? Theme.warning : Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    if let latitude = bauakte.latitude, let longitude = bauakte.longitude {
                        let coordinate = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
                        Map(initialPosition: .region(MKCoordinateRegion(center: coordinate, latitudinalMeters: 500, longitudinalMeters: 500)),
                            interactionModes: []) {
                            Marker(bauakte.title, coordinate: coordinate)
                        }
                        .id("\(latitude),\(longitude)")
                        .frame(maxWidth: .infinity)
                        .frame(height: 170)
                        .clipShape(RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                        .accessibilityLabel("Karte der Baustelle")
                        .accessibilityHint("Startet die Route in Karten")
                        .accessibilityAddTraits(.isButton)
                        .onTapGesture { if let url = MapsLink.url(for: bauakte) { openURL(url) } }
                        .accessibilityIdentifier("onSiteMap")
                    } else if let url = MapsLink.url(for: bauakte) {
                        Button { openURL(url) } label: {
                            Label("Route starten", systemImage: "arrow.triangle.turn.up.right.diamond")
                        }
                        .estrichButton(.secondary, size: .regular, fullWidth: true)
                        .accessibilityIdentifier("onSiteRoute")
                    }
                }
            }
        case .siteNotes:
            ConditionPointsBlock(points: siteNotePoints, title: "Hinweise und Zugang")
                .overlay(alignment: .topTrailing) {
                    if content.canEditBauakte {
                        SectionEditButton(label: "Hinweise und Zugang bearbeiten") { perform(.capture(.sectionSiteNotes)) }
                            .padding(.trailing, Space.m)
                    }
                }
                .accessibilityIdentifier("onSiteSiteNotes")
        case .conditions:
            // Ruhige Karte: Zeilen wie bei den Kenndaten, Fotos zum Mischplatz darunter.
            Card(spacing: Space.s) {
                blockHeader("Baustellenbedingungen", symbol: "list.bullet.rectangle", edit: .sectionConditions)
                ForEach(Array(conditionPoints.enumerated()), id: \.element.id) { index, point in
                    if index > 0 { Divider() }
                    FactLine(point: point)
                        .textSelection(.enabled)
                        .accessibilityIdentifier("conditionPoint-\(point.id)")
                }
                if !mixingPhotos.isEmpty {
                    HStack(spacing: Space.s) {
                        ForEach(mixingPhotos.prefix(4), id: \.id) { file in
                            Button { perform(.preview(file)) } label: {
                                PhotoThumbnail(file: file, radius: Radius.s, showsCaption: false)
                                    .frame(width: 64, height: 64)
                            }
                            .buttonStyle(.plain)
                            .accessibilityLabel(file.caption ?? "Foto zum Mischplatz")
                        }
                    }
                }
            }
            .accessibilityIdentifier("onSiteConditions")
        case .remarks:
            if let remarks {
                Card(spacing: Space.s) {
                    blockHeader("Bemerkungen", symbol: "text.bubble", edit: .sectionRemarks)
                    Text(FreeTextLinks.attributed(remarks))
                        .font(Typo.body)
                        .foregroundStyle(Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .textSelection(.enabled)
                        .tint(Theme.accent)
                }
                .accessibilityIdentifier("onSiteRemarks")
            }
        case .siteContact:
            Card(spacing: Space.s) {
                blockTitle("Ansprechpartner", symbol: "person.badge.shield.checkmark")
                if bauakte.siteContactName != nil || bauakte.siteContactPhone != nil {
                    contactLine(name: bauakte.siteContactName ?? bauakte.siteContactPhone ?? "", role: "Vor Ort", phone: bauakte.siteContactPhone)
                }
                if let customer = content.customer {
                    contactLine(name: customer.name, role: "Kunde", phone: customer.phone)
                }
                // Weitere Beteiligte mit Nummer (Bauleitung, Architekt …); alle stehen im Bereich „Kontakte“.
                ForEach(content.parties.filter { ContactLink.phone($0.phone ?? $0.mobile) != nil }.prefix(3), id: \.id) { party in
                    contactLine(name: party.name, role: [party.role.title, party.company].compactMap { $0 }.joined(separator: ", "),
                                phone: party.phone ?? party.mobile)
                }
            }
        case .hints:
            VStack(alignment: .leading, spacing: Space.s) {
                ForEach(content.pinnedNotes, id: \.id) { note in
                    HintPointsBlock(title: "Angeheftete Notiz", text: note.text, symbol: "pin.fill")
                }
                ForEach(dispositionNotes, id: \.self) { notes in
                    HintPointsBlock(title: "Hinweis der Disposition für heute", text: notes, symbol: "text.bubble")
                }
            }
        case .keyFacts: EmptyView() // eigene Karte über die ganze Breite
        case .today:
            Card(spacing: Space.s) {
                blockTitle("Heutiger Einsatz", symbol: "sun.max")
                ForEach(content.todayAssignments, id: \.id) { assignment in
                    VStack(alignment: .leading, spacing: 2) {
                        Text([assignment.startText.map { "ab \($0) Uhr" }, assignment.activity].compactMap { $0 }.joined(separator: ", "))
                            .font(Typo.subheadStrong.monospacedDigit())
                            .foregroundStyle(Theme.textPrimary)
                            .fixedSize(horizontal: false, vertical: true)
                        let team = PersonName.short(assignment.people.map(\.name))
                        if assignment.crewName != nil || !team.isEmpty {
                            Text([assignment.crewName, team.isEmpty ? nil : team.joined(separator: ", ")].compactMap { $0 }.joined(separator: ": "))
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                        if !assignment.resources.isEmpty {
                            Text(assignment.resources.map(\.name).joined(separator: ", "))
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                        }
                    }
                    .accessibilityElement(children: .combine)
                }
            }
        case .openTasks:
            if let entry = openTasksEntry {
                HintPointsBlock(title: entry.title, text: entry.text, symbol: "checklist", tint: Theme.warning)
            }
        }
    }

    private func contactLine(name: String, role: String, phone: String?) -> some View {
        HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 1) {
                Text(name).font(Typo.body).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
                Text(role).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            if let url = ContactLink.phone(phone) {
                Button { openURL(url) } label: {
                    Image(systemName: "phone.fill")
                        .font(.title3.weight(SymbolWeight.control))
                        .foregroundStyle(Theme.onAccent)
                        .frame(width: Size.tile, height: Size.tile)
                        .background(Theme.accentFill, in: Circle())
                }
                .buttonStyle(TileButtonStyle())
                .accessibilityLabel("\(name) anrufen")
            }
        }
        .frame(minHeight: Size.tile)
    }

    // MARK: Zur Bearbeitung

    private var workSection: some View {
        let todos = OnSiteBoard.todos(input)
        return VStack(alignment: .leading, spacing: 0) {
            blockTitle(todos.isEmpty ? "Aufgaben und Mängel" : "Aufgaben und Mängel (\(todos.count))", symbol: "checklist")
                .padding(.horizontal, Space.l)
                .padding(.top, Space.l)
            if todos.isEmpty {
                Text("Keine offenen Aufgaben oder Mängel.")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
                    .frame(maxWidth: .infinity, minHeight: Size.row, alignment: .leading)
                    .padding(.horizontal, Space.l)
            }
            ForEach(Array(todos.enumerated()), id: \.element.id) { index, todo in
                if index > 0 { InsetDivider() }
                todoRow(todo)
            }
        }
        .card()
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("onSiteTodos")
    }

    private func todoRow(_ todo: OnSiteBoard.Todo) -> some View {
        let tint: Color = switch todo.state {
        case .done: Theme.success
        case .open: Theme.accent
        case .attention: Theme.warning
        }
        let symbol = switch todo.state {
        case .done: "checkmark.circle.fill"
        case .open: "circle"
        case .attention: "exclamationmark.circle.fill"
        }
        return Button { open(todo) } label: {
            HStack(spacing: Space.m) {
                Image(systemName: symbol)
                    .font(.title3)
                    .foregroundStyle(tint)
                    .frame(width: 32)
                    .accessibilityHidden(true)
                // Ohne feste Höhe: Titel und Status wachsen mit, die Zeile wird so hoch wie ihr Inhalt.
                VStack(alignment: .leading, spacing: Space.xs) {
                    Text(todo.title)
                        .font(Typo.body)
                        .foregroundStyle(Theme.textPrimary)
                        .multilineTextAlignment(.leading)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    Text(todo.status)
                        .font(Typo.subhead)
                        .foregroundStyle(todo.state == .attention ? Theme.warning : Theme.textSecondary)
                        .multilineTextAlignment(.leading)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                .layoutPriority(1)
                Chevron()
            }
            // Zeile so hoch wie ihr Inhalt bei der tatsächlichen Spaltenbreite (nicht abschneiden, nicht überlappen).
            .fixedSize(horizontal: false, vertical: true)
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.m)
            .frame(maxWidth: .infinity, minHeight: Size.row, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(RowButtonStyle())
        .accessibilityLabel("\(todo.title), \(todo.status)")
        .accessibilityIdentifier("onSiteTodo-\(todo.id)")
    }

    /// Aufgabe oder Mangel: im bestehenden Bereich „Aufgaben und Mängel“ öffnen.
    private func open(_ todo: OnSiteBoard.Todo) {
        perform(.area(.work))
    }

    // MARK: Zusätzlich erfasst

    private var captured: [OnSiteBoard.Captured] {
        var items: [OnSiteBoard.Captured] = []
        for file in content.photos {
            if let date = file.capturedAt ?? file.createdAt {
                items.append(OnSiteBoard.Captured(id: "file-\(file.id.uuidString)", kind: file.isVideo ? .video : .photo,
                                                  title: file.caption ?? (file.isVideo ? "Video" : "Foto"), date: date))
            }
        }
        for document in content.documents {
            if let date = document.createdAt ?? document.capturedAt {
                items.append(OnSiteBoard.Captured(id: "doc-\(document.id.uuidString)", kind: .document, title: document.displayName, date: date))
            }
        }
        for note in content.notes {
            if let date = note.createdAt, let text = FreeText.clean(note.text) {
                items.append(OnSiteBoard.Captured(id: "note-\(note.id.uuidString)", kind: .note, title: text, date: date))
            }
        }
        for entry in content.diary {
            if let date = entry.createdAt {
                let first = entry.text.split(separator: "\n").first.map(String.init) ?? entry.text
                items.append(OnSiteBoard.Captured(id: "diary-\(entry.id.uuidString)", kind: .diary, title: first.isEmpty ? "Bautagebuch" : first, date: date))
            }
        }
        return OnSiteBoard.capturedToday(items, now: .now)
    }

    /// Heute Erfasstes ohne Fotos und Videos (die stehen in der Vorschauleiste); ohne Einträge entfällt der Abschnitt.
    @ViewBuilder
    private var capturedSection: some View {
        let list = captured
        let files = Dictionary((content.photos + content.documents).map { ($0.id.uuidString, $0) }, uniquingKeysWith: { first, _ in first })
        if !list.isEmpty {
            VStack(alignment: .leading, spacing: Space.m) {
                columnTitle("Zusätzlich erfasst")
                VStack(spacing: 0) {
                    ForEach(Array(list.enumerated()), id: \.element.id) { index, item in
                        if index > 0 { InsetDivider() }
                        capturedRow(item, file: files[String(item.id.split(separator: "-", maxSplits: 1).last ?? "")])
                    }
                }
                .card()
            }
            .accessibilityIdentifier("onSiteCaptured")
        }
    }

    // MARK: Fotos und Videos

    /// Neueste Fotos und Videos (alle Tage) für die Vorschau.
    private var stripFiles: [FileItem] {
        let items = content.photos.map { file in
            OnSiteBoard.Captured(id: file.id.uuidString, kind: file.isVideo ? .video : .photo, title: file.caption ?? "",
                                 date: file.capturedAt ?? file.createdAt ?? .distantPast)
        }
        let byId = Dictionary(content.photos.map { ($0.id.uuidString, $0) }, uniquingKeysWith: { first, _ in first })
        return OnSiteBoard.mediaStrip(items).compactMap { byId[$0.id] }
    }

    /// Neueste Aufnahmen als Raster (Tippen öffnet die Vorschau), „Alle“ öffnet den Bereich, die Kamera nimmt ein Foto auf.
    /// Ohne Fotos und Videos entfällt der Abschnitt (Foto über die Schnellaktionen).
    private var mediaSection: some View {
        let perRow = columnWidth >= 340 ? 4 : 3
        let files = Array(stripFiles.prefix(perRow * 2))
        return Card(spacing: Space.m) {
            HStack(spacing: Space.s) {
                blockTitle("Fotos und Videos (\(content.photos.count))", symbol: "photo.on.rectangle")
                Spacer(minLength: 0)
                Button("Alle") { perform(.area(.media)) }
                    .font(Typo.subheadStrong)
                    .buttonStyle(.borderless)
                    .accessibilityLabel("Alle Fotos, Videos und Dokumente anzeigen")
                    .accessibilityIdentifier("onSiteMediaAll")
            }
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: Space.s), count: perRow), spacing: Space.s) {
                ForEach(Array(files.enumerated()), id: \.element.id) { index, file in
                    Button { perform(.preview(file)) } label: {
                        Color.clear
                            .aspectRatio(1, contentMode: .fit)
                            .overlay { PhotoThumbnail(file: file, radius: Radius.s, showsCaption: false) }
                            .clipShape(RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(file.caption ?? (file.isVideo ? "Video" : "Foto"))
                    .accessibilityIdentifier("onSiteMedia-\(index)")
                }
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("onSiteMedia")
    }

    private func capturedRow(_ item: OnSiteBoard.Captured, file: FileItem?) -> some View {
        Button {
            switch item.kind {
            case .photo, .video: if let file { perform(.preview(file)) }
            case .document: perform(.area(.media))
            case .note: perform(.area(.notes))
            case .diary: perform(.area(.diary))
            }
        } label: {
            HStack(spacing: Space.m) {
                if let file, item.kind == .photo || item.kind == .video {
                    PhotoThumbnail(file: file, radius: Radius.s, showsCaption: false)
                        .frame(width: Size.tile, height: Size.tile)
                        .accessibilityHidden(true)
                } else {
                    Image(systemName: capturedSymbol(item.kind))
                        .font(.title3)
                        .foregroundStyle(Theme.accent)
                        .frame(width: Size.tile, height: Size.tile)
                        .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                        .accessibilityHidden(true)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text(item.title)
                        .font(Typo.body)
                        .foregroundStyle(Theme.textPrimary)
                        .lineLimit(2)
                    Text("\(capturedKind(item.kind)), \(SiteVisitLog.clock(item.date)) Uhr")
                        .font(Typo.meta.monospacedDigit())
                        .foregroundStyle(Theme.textSecondary)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                Chevron()
            }
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.s)
            .frame(minHeight: Size.row)
            .contentShape(Rectangle())
        }
        .buttonStyle(RowButtonStyle())
        .accessibilityElement(children: .combine)
    }

    private func capturedSymbol(_ kind: OnSiteBoard.CapturedKind) -> String {
        switch kind {
        case .photo: "camera"
        case .video: "video"
        case .document: "doc.text"
        case .note: "note.text"
        case .diary: "book"
        }
    }

    private func capturedKind(_ kind: OnSiteBoard.CapturedKind) -> String {
        switch kind {
        case .photo: "Foto"
        case .video: "Video"
        case .document: "Dokument"
        case .note: "Notiz"
        case .diary: "Bautagebuch"
        }
    }

    // MARK: Bausteine

    private func columnTitle(_ text: String) -> some View {
        Text(text)
            .font(Typo.section)
            .foregroundStyle(Theme.textPrimary)
            .accessibilityAddTraits(.isHeader)
            .padding(.horizontal, Space.xs)
    }

    /// Überschrift einer Karte mit Stift rechts (nur mit Recht „Bauakten bearbeiten“).
    private func blockHeader(_ text: String, symbol: String, edit: BauakteAction) -> some View {
        HStack(spacing: Space.s) {
            blockTitle(text, symbol: symbol)
            Spacer(minLength: 0)
            if content.canEditBauakte {
                SectionEditButton(label: "\(text) bearbeiten") { perform(.capture(edit)) }
            }
        }
    }

    private func blockTitle(_ text: String, symbol: String) -> some View {
        Label {
            Text(text)
        } icon: {
            Image(systemName: symbol).foregroundStyle(Theme.accent)
        }
        .font(Typo.subheadStrong)
        .foregroundStyle(Theme.textSecondary)
        .accessibilityAddTraits(.isHeader)
    }
}

/// Arbeitsbeginn bzw. Abschluss im Bautagebuch festhalten (zuerst auf dem Gerät) und die Uhrzeit merken; für „Heute“.
/// Die Ansicht „Bauakte vor Ort“ erfasst keine Zeiten.
enum SiteVisitRecorder {
    /// Gemerkter Besuch (bei Erfolg) und Rückmeldung; ohne Sitzung beides `nil`.
    @MainActor
    static func record(_ proposal: VisitProposal, model: AppModel) async -> (visit: SiteVisit?, banner: BannerMessage?) {
        guard let service = model.active?.service, let store = model.active?.sync?.store else { return (nil, nil) }
        do throws(SiteRecordError) {
            try await service.addDiaryEntry(NewDiaryEntry(day: CalendarDay.string(proposal.time), text: proposal.text), to: proposal.bauakteId)
        } catch {
            return (nil, BannerMessage.error(error.message))
        }
        let visitStore = SiteVisitStore(store: store)
        let visit = proposal.isArrival ? await visitStore.markArrived(proposal.bauakteId, at: proposal.time)
                                       : await visitStore.markFinished(proposal.bauakteId, at: proposal.time)
        model.active?.sync?.localChangeMade()
        return (visit, BannerMessage.success("Im Bautagebuch festgehalten"))
    }
}
