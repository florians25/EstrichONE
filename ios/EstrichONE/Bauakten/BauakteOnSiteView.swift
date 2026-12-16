import EstrichCore
import SwiftUI

/// Was die Ansicht „Bauakte vor Ort“ auslöst; ausgeführt von `BauakteDetailView` mit den bestehenden Editoren und Bereichen.
enum BauakteOnSiteCommand {
    /// Kamera, Formular oder Editor öffnen (wie aus „Erfassen“).
    case capture(BauakteAction)
    /// Blatt „Erfassen“ mit allen Erfassungen (Mangel, Aufgabe, Prüfungen, Material).
    case captureSheet
    /// Bereich der Bauakte öffnen (Fotos und Dokumente, Bautagebuch, Kontakte …).
    case area(BauakteArea)
    /// Einsatz abschließen (ohne Uhrzeit), auf Wunsch mit Tagesbericht.
    case finish
    case chat
    case preview(FileItem)
    /// Zur vollständigen Bauakte wechseln.
    case allDetails
}

/// Tablet-Ansicht „Bauakte vor Ort“ (iPad quer und breite Fenster): oben große runde Knöpfe für Status, Tagesbericht und
/// Einsatz abschließen (keine Zeiterfassung), darunter drei Spalten „Zur Information“ (nur lesen, Kenndaten direkt nach der
/// Adresse), „Zur Bearbeitung“ (offene Punkte) und „Dokumentieren“ (große Kacheln), unter den ersten beiden „Zusätzlich
/// erfasst“. Für die Bedienung mit Handschuhen: große Trefferflächen.
/// Alles aus der lokalen Ablage, also auch ohne Verbindung; Erfasstes läuft über die bestehende Übertragung.
/// Zusammenstellung und Reihenfolge: `OnSiteBoard` (EstrichCore).
struct BauakteOnSiteView: View {
    let content: BauakteContent
    let modules: AppModules
    /// Kenndaten (Wichtigste Angaben der Bauakte wie im Steckbrief).
    let keyFacts: [InfoItem]
    /// Einsatz heute abgeschlossen (auf dem Gerät gemerkt).
    let finished: Bool
    /// Inhalt des bestehenden Statusmenüs; `nil`: Status nur anzeigen (nicht berechtigt bzw. nur ansehen).
    let statusMenu: AnyView?
    let chatOn: Bool
    /// Materialbedarf sichtbar (Modul „Bestellungen“ und Recht).
    let showsMaterial: Bool
    let width: CGFloat
    let perform: (BauakteOnSiteCommand) -> Void

    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.openURL) private var openURL
    @ScaledMetric(relativeTo: .title2) private var stepSize: CGFloat = 64
    @ScaledMetric(relativeTo: .title3) private var tileHeight: CGFloat = 112

    private var bauakte: Bauakte { content.bauakte }
    private var today: String { CalendarDay.string(.now) }

    private var input: OnSiteBoard.Input {
        let todayDiary = content.diary.filter { $0.day == today }.map(\.text)
        return OnSiteBoard.Input(
            today: today,
            statusTitle: bauakte.phase.title,
            finished: finished,
            todayDiaryTexts: todayDiary,
            stage: OnSiteBoard.Stage(bauakte.status),
            diaryOn: modules.isOn(AppModules.diary),
            inspectionsOn: modules.isOn(AppModules.inspections),
            acceptanceOn: modules.isOn(AppModules.acceptance),
            tasksOn: modules.anyOn(AppModules.tasks, AppModules.defects),
            initialInspection: content.initialInspection.status,
            acceptances: content.acceptances.count,
            measurements: content.measurements.count,
            openWork: content.openItems.map {
                OnSiteBoard.WorkPoint(id: $0.id.uuidString, title: $0.title, isDefect: $0.kind == .defect, dueDate: $0.dueDate)
            },
            viewOnly: content.viewOnly)
    }

    /// Drei Spalten nebeneinander; bei sehr großer Schrift oder wenig Breite untereinander.
    private var threeColumns: Bool { width >= 760 && !typeSize.isAccessibilitySize }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Space.xl) {
                header
                stepsRow
                if threeColumns {
                    // Feste Spaltenbreiten: mehrzeilige Zeilen werden mit derselben Breite gemessen und gezeichnet.
                    let column = (width - Space.l * 4) / 3
                    // Links „Zur Information“ über zwei Spalten (alles Wichtige ohne Blättern), rechts Bearbeiten und Dokumentieren.
                    HStack(alignment: .top, spacing: Space.l) {
                        VStack(alignment: .leading, spacing: Space.xl) {
                            infoSection(column: column)
                            capturedSection
                        }
                        .frame(width: column * 2 + Space.l, alignment: .topLeading)
                        VStack(alignment: .leading, spacing: Space.xl) {
                            workColumn
                            documentColumn
                        }
                        .frame(width: column, alignment: .topLeading)
                    }
                } else {
                    infoColumn
                    workColumn
                    documentColumn
                    capturedSection
                }
            }
            .padding(Space.l)
        }
        .background(Theme.canvas)
        .accessibilityIdentifier("bauakteOnSite")
    }

    // MARK: Kopf

    private var header: some View {
        HStack(alignment: .top, spacing: Space.m) {
            VStack(alignment: .leading, spacing: Space.xxs) {
                HStack(spacing: Space.s) {
                    if let number = bauakte.number {
                        Text(number)
                            .font(Typo.subhead.monospacedDigit())
                            .foregroundStyle(Theme.textSecondary)
                    }
                    BauaktePhaseBadge(phase: bauakte.phase)
                        .accessibilityIdentifier("onSiteStatusBadge")
                }
                Text(bauakte.title)
                    .font(Typo.title)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityAddTraits(.isHeader)
            }
            Spacer(minLength: Space.s)
            Button { perform(.allDetails) } label: {
                Label("Alle Details", systemImage: "list.bullet.rectangle")
            }
            .estrichButton(.secondary, size: .regular)
            .accessibilityHint("Zeigt die vollständige Bauakte mit allen Bereichen")
            .accessibilityIdentifier("onSiteAllDetails")
        }
    }

    // MARK: Arbeitsschritte

    private var stepsRow: some View {
        let steps = OnSiteBoard.steps(input)
        let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.m))
                                                  : AnyLayout(HStackLayout(alignment: .top, spacing: Space.xl))
        return layout {
            ForEach(steps) { step in
                if step.kind == .status {
                    statusStep(step)
                } else {
                    Button { run(step.kind) } label: { stepLabel(step) }
                        .buttonStyle(TileButtonStyle())
                        .accessibilityElement(children: .ignore)
                        .accessibilityLabel("\(step.title), \(step.state == .done ? "erledigt" : "offen"), \(step.detail)")
                        .accessibilityAddTraits(.isButton)
                        .accessibilityIdentifier("onSiteStep-\(step.kind.rawValue)")
                }
            }
            Spacer(minLength: 0)
        }
        .padding(Space.l)
        .card()
    }

    private func stepLabel(_ step: OnSiteBoard.Step) -> some View {
        let done = step.state == .done
        return HStack(spacing: Space.m) {
            ZStack {
                Circle().fill(done ? Theme.success : Theme.accentFill)
                Image(systemName: done ? "checkmark" : symbol(step.kind))
                    .font(.system(size: stepSize * 0.4, weight: .semibold))
                    .foregroundStyle(Theme.onAccent)
            }
            .frame(width: stepSize, height: stepSize)
            VStack(alignment: .leading, spacing: 2) {
                Text(step.title)
                    .font(Typo.headline)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                Text(step.detail)
                    .font(Typo.subhead.monospacedDigit())
                    .foregroundStyle(done ? Theme.success : Theme.textSecondary)
            }
        }
        .frame(minHeight: Size.row)
        .contentShape(Rectangle())
    }

    /// Status als großer farbiger Knopf; Antippen öffnet das bestehende Statusmenü (nur mit Berechtigung).
    @ViewBuilder
    private func statusStep(_ step: OnSiteBoard.Step) -> some View {
        let phase = bauakte.phase
        let label = HStack(spacing: Space.m) {
            ZStack {
                Circle().fill(phase.softTint)
                Circle().strokeBorder(phase.tint, lineWidth: 2)
                Image(systemName: phase.symbol)
                    .font(.system(size: stepSize * 0.4, weight: .semibold))
                    .foregroundStyle(phase.tint)
            }
            .frame(width: stepSize, height: stepSize)
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: Space.xs) {
                    Text(step.title)
                        .font(Typo.headline)
                        .foregroundStyle(Theme.textPrimary)
                    if statusMenu != nil {
                        Image(systemName: "chevron.up.chevron.down")
                            .font(.caption.weight(.semibold))
                            .foregroundStyle(Theme.textSecondary)
                            .accessibilityHidden(true)
                    }
                }
                Text(step.detail)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(phase.tint)
                    .strikethrough(phase == .cancelled)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .frame(minHeight: Size.row)
        .contentShape(Rectangle())
        if let statusMenu {
            Menu { statusMenu } label: { label }
                .menuStyle(.button)
                .buttonStyle(TileButtonStyle())
                .accessibilityElement(children: .ignore)
                .accessibilityLabel("Status: \(step.detail). Ändern")
                .accessibilityAddTraits(.isButton)
                .accessibilityIdentifier("onSiteStep-status")
        } else {
            label
                .accessibilityElement(children: .ignore)
                .accessibilityLabel("Status: \(step.detail)")
                .accessibilityIdentifier("onSiteStep-status")
        }
    }

    private func symbol(_ kind: OnSiteBoard.StepKind) -> String {
        switch kind {
        case .status: bauakte.phase.symbol
        case .report: "book.fill"
        case .finish: "flag.checkered"
        }
    }

    private func run(_ kind: OnSiteBoard.StepKind) {
        switch kind {
        case .status: break
        case .report: perform(.capture(.diary))
        case .finish: perform(.finish)
        }
    }

    // MARK: Zur Information

    private var siteNotes: String? { FreeText.clean(bauakte.siteNotesAndAccess) }
    private var dispositionNotes: [String] {
        var seen = Set<String>()
        return content.todayAssignments.compactMap { FreeText.clean($0.notes) }.filter { seen.insert($0).inserted }
    }

    private var openTasksEntry: (title: String, text: String)? {
        guard let entry = DiaryEntry.latestOpenTasks(content.diary), let open = DiaryJournal.clean(entry.journal.openTasks) else { return nil }
        let date = CalendarDay.date(entry.day).map { $0.formatted(date: .numeric, time: .omitted) } ?? entry.day
        return ("Noch zu tun laut Tagesbericht vom \(date)", open)
    }

    private var shownFacts: [InfoItem] { keyFacts.filter { !$0.value.isEmpty } }

    private var infoBlocks: [OnSiteBoard.InfoBlock] {
        OnSiteBoard.infoBlocks(
            hasSiteContact: bauakte.siteContactName != nil || bauakte.siteContactPhone != nil || content.customer != nil,
            hasHints: siteNotes != nil || !content.pinnedNotes.isEmpty || !dispositionNotes.isEmpty,
            hasKeyFacts: !shownFacts.isEmpty || bauakte.project.keyFactsText != nil,
            hasToday: !content.todayAssignments.isEmpty,
            hasOpenTasks: openTasksEntry != nil)
    }

    /// Breit: „Zur Information“ in zwei Spalten, links der Ort (Adresse, Ansprechpartner, heutiger Einsatz), rechts die
    /// Baustelle (Kenndaten, Hinweise und Zugang, Noch zu tun).
    private func infoSection(column: CGFloat) -> some View {
        let split = OnSiteBoard.infoColumns(infoBlocks)
        return VStack(alignment: .leading, spacing: Space.m) {
            columnTitle("Zur Information")
            HStack(alignment: .top, spacing: Space.l) {
                VStack(alignment: .leading, spacing: Space.m) {
                    ForEach(split.place, id: \.self) { infoBlock($0) }
                }
                .frame(width: column, alignment: .topLeading)
                VStack(alignment: .leading, spacing: Space.m) {
                    ForEach(split.site, id: \.self) { infoBlock($0) }
                }
                .frame(width: column, alignment: .topLeading)
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("onSiteInfo")
    }

    private var infoColumn: some View {
        let blocks = infoBlocks
        return VStack(alignment: .leading, spacing: Space.m) {
            columnTitle("Zur Information")
            ForEach(blocks, id: \.self) { block in
                infoBlock(block)
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("onSiteInfo")
    }

    @ViewBuilder
    private func infoBlock(_ block: OnSiteBoard.InfoBlock) -> some View {
        switch block {
        case .address:
            Card(spacing: Space.s) {
                blockTitle("Adresse", symbol: "mappin.and.ellipse")
                Text(bauakte.addressLine ?? "Adresse fehlt")
                    .font(Typo.headline)
                    .foregroundStyle(bauakte.addressLine == nil ? Theme.warning : Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                if let route = MapsLink.url(for: bauakte) {
                    Button { openURL(route) } label: { Label("Route und Karte", systemImage: "map") }
                        .estrichButton(.secondary, size: .regular, fullWidth: true)
                        .accessibilityIdentifier("onSiteMap")
                }
            }
        case .siteContact:
            Card(spacing: Space.s) {
                blockTitle("Ansprechpartner vor Ort", symbol: "person.badge.shield.checkmark")
                if bauakte.siteContactName != nil || bauakte.siteContactPhone != nil {
                    contactLine(name: bauakte.siteContactName ?? bauakte.siteContactPhone ?? "", role: "Vor Ort", phone: bauakte.siteContactPhone)
                }
                if let customer = content.customer {
                    contactLine(name: customer.name, role: "Kunde", phone: customer.phone)
                }
            }
        case .hints:
            VStack(alignment: .leading, spacing: Space.s) {
                if let siteNotes {
                    HintPointsBlock(title: "Hinweise und Zugang", text: siteNotes, symbol: "exclamationmark.triangle", tint: Theme.warning)
                }
                ForEach(content.pinnedNotes, id: \.id) { note in
                    HintPointsBlock(title: "Angeheftete Notiz", text: note.text, symbol: "pin.fill")
                }
                ForEach(dispositionNotes, id: \.self) { notes in
                    HintPointsBlock(title: "Hinweis der Disposition für heute", text: notes, symbol: "text.bubble")
                }
            }
        case .keyFacts:
            // Kenndaten kompakt zweispaltig (Bezeichnung, Wert), direkt nach der Adresse.
            Card(spacing: Space.s) {
                blockTitle("Kenndaten", symbol: "square.stack.3d.up")
                if shownFacts.isEmpty, let facts = bauakte.project.keyFactsText {
                    Text(facts).font(Typo.subhead).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
                }
                if typeSize.isAccessibilitySize {
                    ForEach(shownFacts) { item in
                        VStack(alignment: .leading, spacing: 1) {
                            Text(item.label).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                            Text(item.value).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary).fixedSize(horizontal: false, vertical: true)
                        }
                        .accessibilityElement(children: .combine)
                    }
                } else if !shownFacts.isEmpty {
                    // Bezeichnung links, Wert rechts groß in ruhigen Zeilen.
                    Grid(alignment: .topLeading, horizontalSpacing: Space.m, verticalSpacing: Space.s) {
                        ForEach(shownFacts) { item in
                            GridRow {
                                Text(item.label)
                                    .font(Typo.subhead)
                                    .foregroundStyle(Theme.textSecondary)
                                    .fixedSize(horizontal: false, vertical: true)
                                Text(item.value)
                                    .font(Typo.headline)
                                    .foregroundStyle(Theme.textPrimary)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                    .fixedSize(horizontal: false, vertical: true)
                            }
                        }
                    }
                }
            }
            .accessibilityIdentifier("onSiteKeyFacts")
        case .today:
            Card(spacing: Space.s) {
                blockTitle("Heutiger Einsatz", symbol: "sun.max")
                ForEach(content.todayAssignments, id: \.id) { assignment in
                    VStack(alignment: .leading, spacing: 2) {
                        Text([assignment.startText.map { "ab \($0) Uhr" }, assignment.activity].compactMap { $0 }.joined(separator: ", "))
                            .font(Typo.subheadStrong.monospacedDigit())
                            .foregroundStyle(Theme.textPrimary)
                            .fixedSize(horizontal: false, vertical: true)
                        let team = assignment.people.map(\.name)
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

    private var workColumn: some View {
        let todos = OnSiteBoard.todos(input)
        let open = OnSiteBoard.openCount(todos)
        return VStack(alignment: .leading, spacing: Space.m) {
            columnTitle(open == 0 ? "Zur Bearbeitung" : "Zur Bearbeitung (\(open))")
            VStack(spacing: 0) {
                if todos.isEmpty {
                    Text("Nichts offen.")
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
            .accessibilityIdentifier("onSiteTodos")
            // Weniger ist mehr: Materialbedarf direkt, alle übrigen Bereiche gesammelt unter „Alle Details“.
            VStack(spacing: 0) {
                if showsMaterial {
                    navigationRow("Materialbedarf", symbol: "shippingbox", identifier: "onSiteMaterial") { perform(.capture(.materialList)) }
                    InsetDivider()
                }
                navigationRow("Alle Bereiche der Bauakte", symbol: "list.bullet.rectangle", identifier: "onSiteAllAreas") { perform(.allDetails) }
            }
            .card()
        }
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

    private func open(_ todo: OnSiteBoard.Todo) {
        let done = todo.state == .done
        switch todo.kind {
        case .report: perform(done ? .area(.diary) : .capture(.diary))
        case .initialInspection: perform(.capture(.inspection))
        case .measurement: perform(done ? .area(.protocols) : .capture(.measurement))
        case .acceptance: perform(done ? .area(.protocols) : .capture(.acceptance))
        case .work: perform(.area(.work))
        }
    }

    private func navigationRow(_ title: String, symbol: String, identifier: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: Space.m) {
                Image(systemName: symbol)
                    .foregroundStyle(Theme.accent)
                    .frame(width: 32)
                    .accessibilityHidden(true)
                Text(title)
                    .font(Typo.body)
                    .foregroundStyle(Theme.textPrimary)
                    .multilineTextAlignment(.leading)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .layoutPriority(1)
                Chevron()
            }
            .fixedSize(horizontal: false, vertical: true)
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.m)
            .frame(maxWidth: .infinity, minHeight: Size.row, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(RowButtonStyle())
        .accessibilityIdentifier(identifier)
    }

    // MARK: Dokumentieren

    private var documentColumn: some View {
        let tiles = OnSiteBoard.tiles(acceptanceOn: modules.isOn(AppModules.acceptance), chatOn: chatOn, viewOnly: content.viewOnly)
        let columns = Array(repeating: GridItem(.flexible(), spacing: Space.m), count: typeSize.isAccessibilitySize ? 1 : 2)
        return VStack(alignment: .leading, spacing: Space.m) {
            columnTitle("Dokumentieren")
            LazyVGrid(columns: columns, spacing: Space.m) {
                ForEach(tiles, id: \.self) { tile in
                    Button { run(tile) } label: { tileLabel(tile) }
                        .buttonStyle(TileButtonStyle())
                        .accessibilityLabel(tileHint(tile))
                        .accessibilityIdentifier("onSiteTile-\(tile.rawValue)")
                }
            }
            if !content.viewOnly {
                Button { perform(.captureSheet) } label: {
                    Label("Weitere Erfassungen", systemImage: "plus.circle")
                }
                .estrichButton(.secondary, size: .regular, fullWidth: true)
                .accessibilityHint("Mangel, Aufgabe, Prüfungen und Material")
                .accessibilityIdentifier("onSiteMoreCapture")
            }
        }
    }

    private func tileLabel(_ tile: OnSiteBoard.Tile) -> some View {
        VStack(spacing: Space.s) {
            Image(systemName: tileSymbol(tile))
                .font(.system(size: 30, weight: .regular))
                .foregroundStyle(Theme.accent)
                .accessibilityHidden(true)
            Text(tile.title)
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.textPrimary)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
        }
        .padding(Space.s)
        .frame(maxWidth: .infinity, minHeight: tileHeight)
        .card(radius: Radius.l)
        .contentShape(Rectangle())
    }

    private func tileSymbol(_ tile: OnSiteBoard.Tile) -> String {
        switch tile {
        case .photo: "camera.fill"
        case .video: "video.fill"
        case .note: "square.and.pencil"
        case .signature: "signature"
        case .document: "doc.viewfinder"
        case .chat: "bubble.left.and.bubble.right.fill"
        }
    }

    private func tileHint(_ tile: OnSiteBoard.Tile) -> String {
        switch tile {
        case .photo: "Foto aufnehmen"
        case .video: "Video aufnehmen"
        case .note: "Notiz schreiben"
        case .signature: "Abnahme mit Unterschrift"
        case .document: "Dokument scannen oder hochladen"
        case .chat: "Nachricht im Chat der Baustelle"
        }
    }

    private func run(_ tile: OnSiteBoard.Tile) {
        switch tile {
        case .photo: perform(.capture(.photo))
        case .video: perform(.capture(.video))
        case .note: perform(.capture(.note))
        case .signature: perform(.capture(.acceptance))
        case .document: perform(.capture(.scan))
        case .chat: perform(.chat)
        }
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

    private var capturedSection: some View {
        let list = captured
        let files = Dictionary((content.photos + content.documents).map { ($0.id.uuidString, $0) }, uniquingKeysWith: { first, _ in first })
        return VStack(alignment: .leading, spacing: Space.m) {
            columnTitle("Zusätzlich erfasst")
            VStack(spacing: 0) {
                if list.isEmpty {
                    Text("Heute noch nichts erfasst.")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                        .frame(maxWidth: .infinity, minHeight: Size.row, alignment: .leading)
                        .padding(.horizontal, Space.l)
                }
                ForEach(Array(list.enumerated()), id: \.element.id) { index, item in
                    if index > 0 { InsetDivider() }
                    capturedRow(item, file: files[String(item.id.split(separator: "-", maxSplits: 1).last ?? "")])
                }
            }
            .card()
        }
        .accessibilityIdentifier("onSiteCaptured")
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
