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
    /// Zur vollständigen Bauakte wechseln.
    case allDetails
}

/// Tablet-Ansicht „Bauakte vor Ort“ (iPad quer und breite Fenster): im Kopf oben rechts der Status als farbiges Kennzeichen
/// (Antippen ändert ihn, falls berechtigt) vor „Alle Details“, darunter drei Schnellaktionen „Route starten“, „Ansprechpartner
/// anrufen“ und „Tagesbericht“ (dasselbe einfache Formular wie auf dem Telefon); Erfassen über „Erfassen“ oben in der Leiste.
/// Darunter „Zur Information“ (nur lesen; links Kenndaten, Hinweise und Zugang sowie Baustellenbedingungen, rechts Standort,
/// Bemerkungen, Ansprechpartner und weitere Hinweise), rechts daneben oben „Fotos und Videos“ als Vorschauleiste und „Zur Bearbeitung“ (nur Aufgaben
/// und Mängel), unter der Information „Zusätzlich erfasst“ (nur wenn heute etwas dazukam). Für die Bedienung mit
/// Handschuhen: große Trefferflächen.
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
    let width: CGFloat
    let perform: (BauakteOnSiteCommand) -> Void

    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.openURL) private var openURL
    @ScaledMetric(relativeTo: .title2) private var stepSize: CGFloat = 64

    private var bauakte: Bauakte { content.bauakte }
    private var today: String { CalendarDay.string(.now) }

    private struct CallTarget: Identifiable {
        let name: String
        let role: String
        let url: URL
        var id: URL { url }
    }

    /// Wen man von hier aus anrufen kann: Ansprechpartner vor Ort und Kunde (jede Nummer nur einmal).
    private var callTargets: [CallTarget] {
        var list: [CallTarget] = []
        if let url = ContactLink.phone(bauakte.siteContactPhone) {
            list.append(CallTarget(name: bauakte.siteContactName ?? bauakte.siteContactPhone ?? "", role: "Vor Ort", url: url))
        }
        if let customer = content.customer, let url = ContactLink.phone(customer.phone), !list.contains(where: { $0.url == url }) {
            list.append(CallTarget(name: customer.name, role: "Kunde", url: url))
        }
        return list
    }

    private var input: OnSiteBoard.Input {
        let todayDiary = content.diary.filter { $0.day == today }.map(\.text)
        return OnSiteBoard.Input(
            today: today,
            hasRoute: MapsLink.url(for: bauakte) != nil,
            callNames: callTargets.map(\.name),
            todayDiaryTexts: todayDiary,
            diaryOn: modules.isOn(AppModules.diary),
            tasksOn: modules.anyOn(AppModules.tasks, AppModules.defects),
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
                    // Links „Zur Information“ über zwei Spalten (alles Wichtige ohne Blättern), rechts Aufgaben und Mängel.
                    HStack(alignment: .top, spacing: Space.l) {
                        VStack(alignment: .leading, spacing: Space.xl) {
                            infoSection(column: column)
                            capturedSection
                        }
                        .frame(width: column * 2 + Space.l, alignment: .topLeading)
                        // Rechts oben die Fotos und Videos, darunter Aufgaben und Mängel.
                        VStack(alignment: .leading, spacing: Space.xl) {
                            mediaSection
                            workColumn
                        }
                        .frame(width: column, alignment: .topLeading)
                    }
                } else {
                    mediaSection
                    infoColumn
                    workColumn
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
        // Links Nummer und Bauvorhaben, oben rechts der Status vor „Alle Details“ (bei sehr großer Schrift untereinander).
        let trailing = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .trailing, spacing: Space.s))
                                                    : AnyLayout(HStackLayout(alignment: .center, spacing: Space.m))
        return HStack(alignment: .top, spacing: Space.m) {
            VStack(alignment: .leading, spacing: Space.xxs) {
                if let number = bauakte.number {
                    Text(number)
                        .font(Typo.subhead.monospacedDigit())
                        .foregroundStyle(Theme.textSecondary)
                }
                Text(bauakte.title)
                    .font(Typo.title)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityAddTraits(.isHeader)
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
    }

    /// Status als farbiges Kennzeichen oben rechts; Antippen öffnet das bestehende Statusmenü (nur mit Berechtigung).
    @ViewBuilder
    private var statusBadge: some View {
        if let statusMenu {
            Menu { statusMenu } label: {
                HStack(spacing: Space.xxs) {
                    BauaktePhaseBadge(phase: bauakte.phase)
                    Image(systemName: "chevron.down")
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(bauakte.phase.tint)
                        .accessibilityHidden(true)
                }
                .frame(minHeight: Size.tile)
                .contentShape(Rectangle())
            }
            .menuStyle(.button)
            .buttonStyle(.plain)
            .accessibilityLabel("Status: \(bauakte.phase.title). Ändern")
            .accessibilityIdentifier("onSiteStatusBadge")
        } else {
            BauaktePhaseBadge(phase: bauakte.phase)
                .accessibilityLabel("Status: \(bauakte.phase.title)")
                .accessibilityIdentifier("onSiteStatusBadge")
        }
    }

    // MARK: Schnellaktionen

    @ViewBuilder
    private var stepsRow: some View {
        let steps = OnSiteBoard.steps(input)
        let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.m))
                                                  : AnyLayout(HStackLayout(alignment: .top, spacing: Space.xl))
        if !steps.isEmpty {
            layout {
                ForEach(steps) { step in
                    if step.kind == .call, callTargets.count > 1 {
                        // Mehrere Ansprechpartner: Auswahl mit Name und Rolle.
                        Menu {
                            ForEach(callTargets) { target in
                                Button { openURL(target.url) } label: {
                                    Label {
                                        Text(target.name)
                                        Text(target.role)
                                    } icon: {
                                        Image(systemName: "phone")
                                    }
                                }
                            }
                        } label: { stepLabel(step) }
                            .menuStyle(.button)
                            .buttonStyle(TileButtonStyle())
                            .accessibilityElement(children: .ignore)
                            .accessibilityLabel("\(step.title), \(step.detail)")
                            .accessibilityAddTraits(.isButton)
                            .accessibilityIdentifier("onSiteStep-call")
                    } else {
                        Button { run(step.kind) } label: { stepLabel(step) }
                            .buttonStyle(TileButtonStyle())
                            .accessibilityElement(children: .ignore)
                            .accessibilityLabel(step.kind == .report
                                ? "\(step.title), \(step.state == .done ? "erledigt" : "offen"), \(step.detail)"
                                : "\(step.title), \(step.detail)")
                            .accessibilityAddTraits(.isButton)
                            .accessibilityIdentifier("onSiteStep-\(step.kind.rawValue)")
                    }
                }
                Spacer(minLength: 0)
            }
            .padding(Space.l)
            .card()
        }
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
                    .lineLimit(2)
            }
        }
        .frame(minHeight: Size.row)
        .contentShape(Rectangle())
    }

    private func symbol(_ kind: OnSiteBoard.StepKind) -> String {
        switch kind {
        case .route: "arrow.triangle.turn.up.right.diamond.fill"
        case .call: "phone.fill"
        case .report: "book.fill"
        }
    }

    private func run(_ kind: OnSiteBoard.StepKind) {
        switch kind {
        case .route: if let url = MapsLink.url(for: bauakte) { openURL(url) }
        case .call: if let only = callTargets.first { openURL(only.url) }
        case .report: perform(.capture(.diary))
        }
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
    private var remarks: String? { FreeText.clean(bauakte.description) }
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
            hasHints: !content.pinnedNotes.isEmpty || !dispositionNotes.isEmpty,
            hasKeyFacts: !shownFacts.isEmpty || bauakte.project.keyFactsText != nil,
            hasToday: !content.todayAssignments.isEmpty,
            hasOpenTasks: openTasksEntry != nil,
            hasSiteNotes: !siteNotePoints.isEmpty,
            hasConditions: !conditionPoints.isEmpty || !mixingPhotos.isEmpty,
            hasRemarks: remarks != nil)
    }

    /// Breit: „Zur Information“ in zwei Spalten, links Kenndaten, Hinweise und Zugang sowie Baustellenbedingungen, rechts
    /// Standort, Bemerkungen, Ansprechpartner, weitere Hinweise, heutiger Einsatz und Noch zu tun.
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
            // Standort: Adresse und darunter eine kleine Karte (Tippen startet die Route; „Route starten“ steht oben als Schnellaktion).
            Card(spacing: Space.s) {
                blockTitle("Standort", symbol: "mappin.and.ellipse")
                VStack(alignment: .leading, spacing: Space.s) {
                    Text(bauakte.addressLine ?? "Adresse fehlt")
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
                        .frame(height: 84)
                        .clipShape(RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                        .accessibilityLabel("Karte der Baustelle")
                        .accessibilityHint("Startet die Route in Karten")
                        .accessibilityAddTraits(.isButton)
                        .onTapGesture { if let url = MapsLink.url(for: bauakte) { openURL(url) } }
                        .accessibilityIdentifier("onSiteMap")
                    }
                }
            }
        case .siteNotes:
            ConditionPointsBlock(points: siteNotePoints, title: "Hinweise und Zugang")
                .accessibilityIdentifier("onSiteSiteNotes")
        case .conditions:
            // Ruhige Karte wie die Kenndaten: Bezeichnung links, Wert rechts; Fotos zum Mischplatz darunter.
            Card(spacing: Space.s) {
                blockTitle("Baustellenbedingungen", symbol: "list.bullet.rectangle")
                if typeSize.isAccessibilitySize {
                    ForEach(conditionPoints) { point in
                        SiteConditionRow(point: point, labelWidth: nil)
                    }
                } else if !conditionPoints.isEmpty {
                    Grid(alignment: .topLeading, horizontalSpacing: Space.m, verticalSpacing: Space.s) {
                        ForEach(conditionPoints) { point in
                            GridRow {
                                Text(point.label ?? "Hinweis")
                                    .font(Typo.subhead)
                                    .foregroundStyle(Theme.textSecondary)
                                    .fixedSize(horizontal: false, vertical: true)
                                Text(FreeTextLinks.attributed(point.text))
                                    .font(point.missing ? Typo.subhead : Typo.headline)
                                    .foregroundStyle(point.missing ? Theme.textTertiary : Theme.textPrimary)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                    .fixedSize(horizontal: false, vertical: true)
                                    .textSelection(.enabled)
                                    .tint(Theme.accent)
                            }
                        }
                    }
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
                    blockTitle("Bemerkungen", symbol: "text.bubble")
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
                ForEach(content.pinnedNotes, id: \.id) { note in
                    HintPointsBlock(title: "Angeheftete Notiz", text: note.text, symbol: "pin.fill")
                }
                ForEach(dispositionNotes, id: \.self) { notes in
                    HintPointsBlock(title: "Hinweis der Disposition für heute", text: notes, symbol: "text.bubble")
                }
            }
        case .keyFacts:
            // Kenndaten kompakt zweispaltig (Bezeichnung, Wert).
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
        return VStack(alignment: .leading, spacing: Space.m) {
            columnTitle(todos.isEmpty ? "Zur Bearbeitung" : "Zur Bearbeitung (\(todos.count))")
            VStack(spacing: 0) {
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

    /// Aufgabe oder Mangel: im bestehenden Bereich „Aufgaben und Mängel“ öffnen.
    private func open(_ todo: OnSiteBoard.Todo) {
        perform(.area(.work))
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

    @ViewBuilder
    private var mediaButtons: some View {
        if !content.viewOnly {
            Button { perform(.capture(.photo)) } label: {
                Label("Foto aufnehmen", systemImage: "camera")
            }
            .estrichButton(.secondary, size: .regular, fullWidth: true)
            .accessibilityIdentifier("onSiteTakePhoto")
        }
        Button { perform(.area(.media)) } label: {
            Label("Alle anzeigen", systemImage: "square.grid.2x2")
        }
        .estrichButton(.secondary, size: .regular, fullWidth: true)
        .accessibilityLabel("Alle Fotos, Videos und Dokumente anzeigen")
        .accessibilityIdentifier("onSiteMediaAll")
    }

    /// Neueste Fotos und Videos (alle Tage) für die Vorschauleiste.
    private var stripFiles: [FileItem] {
        let items = content.photos.map { file in
            OnSiteBoard.Captured(id: file.id.uuidString, kind: file.isVideo ? .video : .photo, title: file.caption ?? "",
                                 date: file.capturedAt ?? file.createdAt ?? .distantPast)
        }
        let byId = Dictionary(content.photos.map { ($0.id.uuidString, $0) }, uniquingKeysWith: { first, _ in first })
        return OnSiteBoard.mediaStrip(items).compactMap { byId[$0.id] }
    }

    /// „Fotos und Videos“ weit oben: Vorschauleiste (Tippen öffnet die Vorschau), „Alle anzeigen“ öffnet den Bereich,
    /// „Foto aufnehmen“ die Kamera. Ohne Fotos und Videos entfällt der Abschnitt (Foto über „Erfassen“).
    @ViewBuilder
    private var mediaSection: some View {
        let files = stripFiles
        if !files.isEmpty {
            VStack(alignment: .leading, spacing: Space.m) {
                columnTitle("Fotos und Videos")
                VStack(alignment: .leading, spacing: Space.s) {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: Space.s) {
                            ForEach(Array(files.enumerated()), id: \.element.id) { index, file in
                                Button { perform(.preview(file)) } label: {
                                    PhotoThumbnail(file: file, radius: Radius.s, showsCaption: false)
                                        .frame(width: 88, height: 88)
                                }
                                .buttonStyle(.plain)
                                .accessibilityLabel(file.caption ?? (file.isVideo ? "Video" : "Foto"))
                                .accessibilityIdentifier("onSiteMedia-\(index)")
                            }
                        }
                        .padding(.horizontal, Space.m)
                    }
                    // Unter der Leiste: Foto aufnehmen und Alle anzeigen (Bereich mit allen Fotos, Videos und Dokumenten).
                    ViewThatFits(in: .horizontal) {
                        HStack(spacing: Space.s) { mediaButtons }
                        VStack(spacing: Space.s) { mediaButtons }
                    }
                    .padding(.horizontal, Space.m)
                }
                .padding(.vertical, Space.m)
                .card()
            }
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier("onSiteMedia")
        }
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
