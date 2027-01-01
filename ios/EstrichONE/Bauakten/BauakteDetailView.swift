import EstrichCore
import QuickLook
import SwiftUI

/// Bauakte, das Herzstück: Kopf (Nummer, Status, Titel, Adresse) mit Aktionsleiste (Route, Anrufen, Chat, Foto, Material, Teams),
/// danach nach Vorrang: Wichtigste Angaben (kompakt), Standort (kleine Karte), Hinweise und Zugang, Baustellenbedingungen, Bemerkungen, Fotos und Videos,
/// weitere Hinweise, Kontakte, dann der Rest (Termin, Lexware Office, Bautagebuch und Prüfungen, offene Aufgaben und Mängel,
/// Verlauf). Leere Abschnitte entfallen. Erfasst wird
/// über das Pluszeichen (alle Erfassungen an einer Stelle), der Stand auf dem Gerät steht im Menü. Auf dem iPad stehen dieselben
/// Karten in zwei Spalten. Alles offline aus der lokalen Ablage.
struct BauakteDetailView: View {
    let bauakteId: UUID
    /// Gleich diesen Bereich öffnen (z. B. aus einer Benachrichtigung „Mangel zugewiesen“).
    var initialArea: BauakteArea?
    /// Rechte Spalte neben der Liste der Baustellen (iPad): Die Knöpfe stehen in der blauen Kopfzeile.
    var isSplitRoot = false

    @Environment(AppModel.self) private var model
    /// Module der Suite (zuletzt bekannter Stand; ohne Angabe alles an).
    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }
    @Environment(\.shotScene) private var shotScene
    @Environment(\.openURL) private var openURL
    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.hasPadBar) private var padBar
    @Environment(\.splitState) private var split
    @State private var content: BauakteContent?
    @State private var loaded = false
    /// Aktivierte Status (Statuskonfiguration); `nil`: alle.
    @State private var enabledPhases: Set<String>?
    @State private var schema: FormSchema?
    /// Formular geladen oder nicht verfügbar (älterer Server).
    @State private var schemaTried = false
    @State private var lists = ValueLists([])
    @State private var action: BauakteAction?
    /// Eine der Wichtigsten Angaben schnell ändern (Tippen auf die Zeile).
    @State private var quickField: FormSchema.Field?
    /// Geöffneter Bereich.
    @State private var area: BauakteArea?
    @State private var toast: BannerMessage?
    @State private var cancelling = false
    @State private var cancelReason = ""
    @State private var waivingInspection = false
    @State private var statusError: String?
    @State private var viewing: FileItem?
    @State private var playing: FileItem?
    @State private var pdfURL: URL?
    /// Lexware Office (nur lesend, nur online): Kontakt, Abgleichstand und zugeordnete Belege des verknüpften Kunden.
    @State private var lexware: BauakteLexware?
    /// Rechnungsplan der Bauakte (nur lesend, nur online); eigene Seite über die Zeile im Abschnitt Lexware Office.
    @State private var salesPlan: SalesPlan?
    @State private var showsSalesPlan = false
    @State private var loadingPDF = false
    @State private var pdfMessage: String?
    @State private var showsNavigationTitle = false
    /// Unterhaltung der Baustelle im Chat (aus der zuletzt geladenen Chat-Liste).
    @State private var chatConversation: UUID?
    @State private var chatUnread = 0
    /// Offene Materialpositionen (Zähler am Knopf „Material“).
    @State private var openMaterial = 0
    /// Auswahl, wer angerufen wird (mehrere Nummern).
    @State private var choosingCall = false
    /// Lexware Office als eigenes Blatt.
    @State private var showsLexware = false
    /// Digitales Aufmaß.
    @State private var showsTakeOff = false
    /// Screenshot-Modus: Lexware Office gleich geöffnet, sobald geladen.
    @State private var opensLexware = false
    @State private var appliedInitialArea = false
    /// Verknüpfte Teams-Unterhaltung (nur online und im Chat-Modus „Teams“ bzw. „beides“).
    @State private var teamsLink: TeamsLink?
    /// Gruppenchat mit dem ganzen Bauakten-Team in Teams.
    @State private var teamChat: TeamsChatLink?
    /// Selbst als Beteiligter eingetragen (online geladen) – dann „Austragen“ im Menü.
    @State private var isMember = false
    @State private var joining = false
    /// Blatt „Erfassen“.
    @State private var capturing = false
    /// Zuständige Person und weitere Beteiligte (online geladen).
    @State private var responsibleName: String?
    @State private var memberNames: [String] = []
    /// Stand auf dem Gerät (Symbol in der Navigationsleiste): Daten, Dokumente und Fotos für die Arbeit ohne Netz.
    @State private var availability: OfflineAvailability?
    @State private var showsAvailability = false
    /// Recht zur Planung (`planning.manage`, zuletzt bekannter Stand): „Einplanen“ und „Verschieben“.
    @State private var canPlan = false
    /// Nächster Einsatz der Bauakte aus dem Tagesplan (nur für die Planung, online geladen) und der Plan dieses Tages.
    @State private var nextPlanned: QuickPlan.Planned?
    @State private var nextPlan: DayPlan?
    /// Blatt „Einplanen“ bzw. „Verschieben“.
    @State private var planning: PlanningSheet?
    /// Rechte (zuletzt bekannter Stand) für „Material erfassen“.
    @State private var permissions: Set<String> = []
    /// Blatt „Per E-Mail senden“ (Recht „E-Mails an Kunden senden“, nur online).
    @State private var mailing: CustomerMailTarget?
    /// Materialbedarf: Modul „Bestellungen“ und Recht; in einer stornierten Bauakte nur Ansicht.
    private var material: MaterialAccess {
        MaterialAccess(modules: modules, permissions: permissions, cancelled: content?.bauakte.status == .cancelled)
    }

    private enum PlanningSheet: String, Identifiable {
        case plan, move, staff
        var id: String { rawValue }
    }

    var body: some View {
        Group {
            if let content {
                page(content)
            } else if !loaded {
                SkeletonList()
            } else {
                MissingBauakteView(bauakteId: bauakteId) { await reload() }
            }
        }
        // Bauvorhaben erst in der Leiste, wenn der Kopf weggescrollt ist, sonst stünde es doppelt da.
        .pageTitle(showsNavigationTitle ? (content?.bauakte.title ?? "Bauakte") : "Bauakte")
        .appBarAdd("Erfassen", isActive: content.map { !$0.viewOnly } ?? false) { capturing = true }
        .navigationBarTitleDisplayMode(.inline)
        .padBarPage(isActive: padBar && isSplitRoot, replacesDefaults: true) { listToggle } trailing: {
            if let content { moreMenu(content.bauakte, inPadBar: true) }
        }
        .task(id: model.active?.sync?.revision) { await reload() }
        .task(id: model.active?.sync?.offline.revision) {
            availability = await model.active?.sync?.offline.availability(of: bauakteId)
        }
        .task {
            try? await model.active?.service?.markOpened(bauakteId)
            // Recht „Bauakte bearbeiten“ und Einstellung „Hinweis Erstbegehung fehlt“ einmal frisch laden (danach zwischengespeichert).
            if let store = model.active?.sync?.store {
                _ = await MyPermissions(store: store).load(using: model.active?.client)
                _ = await InspectionHintSetting(store: store).load(using: model.active?.client)
                enabledPhases = await PhaseConfiguration(store: store).cached()
                await reload()
                if !canPlan { await loadPlanned() }
            }
            // Namen für Verfasser und Zuständige; danach neu anzeigen.
            if !(await DirectoryCache.load(model)).isEmpty { await reload() }
        }
        .refreshable {
            model.active?.sync?.forceOfficeSettingsRefresh()
            await model.active?.sync?.run()
            await reload()
        }
    }

    /// Bauakte mit Navigation, Blättern und Ladevorgängen; in Stufen, damit der Übersetzer die Ausdrücke bewältigt.
    private func page(_ content: BauakteContent) -> some View {
        let base = GeometryReader { proxy in layout(content, width: proxy.size.width) }
        let acting = withActions(base, content: content)
        let titled = withToolbar(acting, content: content)
        return withSheets(titled, content: content)
            .task(id: bauakteId) {
                await loadChat()
                await loadTeams()
                await loadMembership()
                await loadPlanned()
            }
            // Eigener Auslöser: Die Module kommen nach dem Start vom Server und können beim ersten Laden noch fehlen.
            .task(id: "\(bauakteId.uuidString)|\(modules.lexwareOn)") { await loadLexware() }
            .alert("Bauakte stornieren?", isPresented: $cancelling) {
                TextField("Grund (Pflicht)", text: $cancelReason)
                    .accessibilityIdentifier("cancelReasonField")
                Button("Stornieren", role: .destructive) { Task { await change(to: .cancelled, reason: cancelReason) } }
                    .disabled(cancelReason.trimmingCharacters(in: .whitespaces).isEmpty)
                Button("Abbrechen", role: .cancel) {}
            } message: {
                Text("Die Bauakte bleibt mit Verlauf erhalten. Löschen ist nur im Büro möglich.")
            }
            .errorBanner($pdfMessage)
            .quickLookPreview($pdfURL)
            .waiveInitialInspectionAlert(isPresented: $waivingInspection, bauakteId: bauakteId) { message in
                toast = message
                Task { await reload() }
            }
            .toast($toast)
    }

    /// Zurück zur Liste bzw. Liste ein- und ausblenden (iPad).
    @ViewBuilder
    private var listToggle: some View {
        if let split {
            let title = !split.fitsBoth ? "Zurück zur Liste" : split.showsList ? "Liste ausblenden" : "Liste einblenden"
            Button { split.setList(split.fitsBoth ? !split.showsList : true) } label: {
                PadBarSymbol(split.fitsBoth && !split.showsList ? "sidebar.left" : "chevron.left")
            }
            .buttonStyle(.plain)
            .accessibilityLabel(title)
            .accessibilityIdentifier("sidebarToggle")
        }
    }

    /// iPad: dieselben Karten in zwei Spalten, sonst untereinander.
    @ViewBuilder
    private func layout(_ content: BauakteContent, width: CGFloat) -> some View {
        Group {
            if #available(iOS 18.0, *), BauakteAction.isPad, width >= SplitColumns.twoColumnBauakte, !typeSize.isAccessibilitySize {
                board(content, width: width)
            } else {
                overview(content)
            }
        }
        .onAppear { applyInitialArea() }
    }

    private func withActions(_ view: some View, content: BauakteContent) -> some View {
        view
            .bauakteActions(content.bauakte, customerName: content.customer?.name, schema: schema, lists: lists, action: $action) { message in
                if let message { toast = .success(message) }
                Task { await reload() }
            }
            .quickFieldEdit($quickField, bauakte: content.bauakte, schema: schema, lists: lists, action: $action) { message in
                if let message { toast = .success(message) }
                Task { await reload() }
            }
    }

    private func withToolbar(_ view: some View, content: BauakteContent) -> some View {
        view
            .navigationDestination(item: $area) { area in
                BauakteAreaView(area: area, content: self.content ?? content, schema: schema, lists: lists) { await reload() }
            }
            .navigationDestination(isPresented: $showsSalesPlan) {
                if let salesPlan { SalesPlanView(plan: salesPlan) }
            }
            .fullScreenCover(item: $viewing) { file in
                PhotoViewer(photos: content.photos.filter(\.isPhoto), selection: file.id) { Task { await reload() } }
            }
            .fullScreenCover(item: $playing) { file in VideoPreview(file: file) }
            .toolbar {
                // Auf dem iPad stehen die Knöpfe in der blauen Kopfzeile.
                if !(padBar && isSplitRoot) { ToolbarItem(placement: .primaryAction) { moreMenu(content.bauakte) } }
            }
    }

    private func withSheets(_ view: some View, content: BauakteContent) -> some View {
        view
            .largeSheet(isPresented: $showsTakeOff) { TakeOffSheetView(bauakte: content.bauakte) }
            .largeSheet(isPresented: $capturing) {
                BauakteCaptureSheet(bauakte: content.bauakte, pick: { startCapture($0) }) { capturing = false }
            }
            .onAppear { if shotScene == "lexware-zuordnen" || shotScene == "bauakte-lexware" { opensLexware = true } }
            .onChange(of: lexware != nil && opensLexware) { _, ready in if ready { showsLexware = true } }
            .largeSheet(isPresented: $showsLexware) {
                if let lexware {
                    LexwareBauakteSheet(bauakteId: bauakteId, bauakte: content.bauakte, data: lexware, plan: salesPlan, reload: { await loadLexware() },
                                        initiallyAssigning: shotScene == "lexware-zuordnen")
                }
            }
            .largeSheet(item: $planning) { which in planningSheet(which, content: content) }
            // Mailfenster im Vollbild: Platz für Empfänger, Text und Anhänge.
            .fullScreenCover(item: $mailing) { target in
                CustomerMailView(bauakteId: bauakteId, attachment: target.attachment) { toast = .success($0) }
            }
    }

    /// Bereich aus der Benachrichtigung einmal öffnen (nur, wenn sein Modul eingeschaltet ist).
    private func applyInitialArea() {
        guard !appliedInitialArea, let initialArea, initialArea.isAvailable(modules) else { return }
        appliedInitialArea = true
        area = initialArea
    }

    // MARK: Übersicht

    /// Reihenfolge nach Vorrang, das Wichtigste ohne Blättern: Kopf mit Adresse, Karte und Schnellzugriffen, Besonderheiten (Storno,
    /// Prüfung, Warnungen), Hinweise und Zugang, Wichtigste Angaben, Bemerkungen, heutiger Einsatz, Baustellenbedingungen, Kontakte,
    /// Fotos und Videos, offene Aufgaben und Mängel, nächster Termin. Unter „Mehr zur Baustelle“ stehen alle Bereiche als Kacheln.
    /// Leere Abschnitte entfallen. Erfasst wird über das Pluszeichen.
    private func overview(_ content: BauakteContent) -> some View {
        ScrollViewReader { proxy in
            List {
                let isToday = nextAppointment(content)?.day == CalendarDay.string(.now)
                head(content, width: 0)
                highlights(content)
                hints(content)
                keyData(content)
                remarks(content)
                if isToday { appointment(content) }
                conditions(content)
                contacts(content)
                media(content)
                openPoints(content)
                if !isToday { appointment(content) }
                closing(content, columns: 3)
            }
            .contentMargins(.top, Space.xxs, for: .scrollContent)
            .scrolledPastHeader($showsNavigationTitle)
            .offlineAvailabilityDetail(availability, isPresented: $showsAvailability)
            .task(id: loaded) { await showScene(proxy) }
        }
    }

    /// Zwei Spalten: links Hinweise, Bemerkungen und Bedingungen, rechts Wichtigste Angaben, Einsatz und Kontakte.
    @available(iOS 18.0, *)
    private func board(_ content: BauakteContent, width: CGFloat) -> some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(alignment: .leading, spacing: Space.l + 2) {
                    CardColumn {
                        head(content, width: width)
                        highlights(content)
                    }
                    HStack(alignment: .top, spacing: Space.l) {
                        CardColumn {
                            hints(content)
                            remarks(content)
                            conditions(content)
                            media(content)
                        }
                        CardColumn {
                            keyData(content)
                            appointment(content)
                            contacts(content)
                            openPoints(content)
                        }
                    }
                    CardColumn { closing(content, columns: 6) }
                }
                .padding(Space.l)
            }
            .background(Theme.canvas)
            .offlineAvailabilityDetail(availability, isPresented: $showsAvailability)
            .accessibilityIdentifier("bauakteBoard")
            .task(id: loaded) { await showScene(proxy) }
        }
    }

    /// Kopf und Schnellzugriffe; `width` 0: schmale Darstellung.
    private func head(_ content: BauakteContent, width: CGFloat) -> some View {
        let isWide = width > 0
        return Section {
            BauakteHeadCard(bauakte: content.bauakte, canEdit: content.canEditBauakte, mapWidth: isWide ? min(330, width * 0.34) : 110) {
                action = .siteAddress
            } status: {
                statusBadge(content)
            } chips: {
                headerChips(content)
            } actions: {
                actionBar(content, isWide: isWide)
            }
            .freeCardRow()
        }
    }

    /// Standort, Bereiche und Rechnungen am Ende der Seite.
    @ViewBuilder
    private func closing(_ content: BauakteContent, columns: Int) -> some View {
        BauakteLocationSection(bauakte: content.bauakte, canEdit: content.canEditBauakte) { await locationFromAddress() }
        more(content, columns: columns)
        if modules.purchasesUploadOn, permissions.contains("purchases.edit") {
            PurchaseUploadSection(bauakteId: bauakteId)
        }
    }

    private func showScene(_ proxy: ScrollViewProxy) async {
        // Screenshot-Modus: Mitte (Fotos und Videos), Baustellenbedingungen, Angelegt und geändert (unter Wichtigste Angaben)
        // bzw. unten (Kontakte, Aufgaben, Verlauf), „bauakte-termin“ der Nächste Termin mit den Knöpfen der Planung.
        guard loaded, let target = shotScene == "bauakte-unten" ? "contactsSection" : shotScene == "bauakte-mitte" ? "media"
            : shotScene == "bauakte-bedingungen" ? "condition-water"
            : shotScene == "bauakte-angelegt" ? "keyData" : shotScene == "bauakte-termin-gross" ? "appointment"
            : shotScene == "bauakte-termin" ? "appointment" : nil else { return }
        try? await Task.sleep(for: .milliseconds(target == "appointment" ? 1500 : 300))
        // Erst bis zum Ziel blättern (die Zeilen entstehen erst dabei), dann mit Überschrift im Bild ausrichten.
        proxy.scrollTo(target, anchor: .top)
        guard target == "siteConditions" || target == "condition-water" || target == "media" || target == "contactsSection" || target == "appointment" else { return }
        try? await Task.sleep(for: .milliseconds(500))
        proxy.scrollTo(target, anchor: target == "siteConditions" ? UnitPoint(x: 0.5, y: 0.2) : target == "roomsRow" || target == "appointment" ? UnitPoint(x: 0.5, y: 0.3)
            : target == "contactsSection" ? .top : .center)
    }

    /// Status als Kennzeichen; mit Recht „Bauakten bearbeiten“ öffnet Antippen die Auswahl.
    @ViewBuilder
    private func statusBadge(_ content: BauakteContent) -> some View {
        let bauakte = content.bauakte
        if content.canEditBauakte {
            statusMenu(bauakte)
        } else {
            statusMenuLabel(bauakte)
                .accessibilityElement(children: .combine)
                .accessibilityLabel("Status: \(bauakte.phase.title)")
                .accessibilityIdentifier("statusBadge")
        }
    }

    /// Wunschtermin und hohe Priorität unter dem Status; ohne beides bleibt der Kopf kurz. Der heutige Einsatz steht in einer eigenen Karte.
    @ViewBuilder
    private func headerChips(_ content: BauakteContent) -> some View {
        let bauakte = content.bauakte
        let priority = bauakte.project.priority.flatMap { $0 == .high || $0 == .urgent ? $0 : nil }
        // Wunschtermin des Kunden, nur wenn erfasst (die Ausführung ergibt sich aus der Planung).
        // Steht der Wunschtermin schon bei den Wichtigsten Angaben, nicht noch einmal im Kopf.
        let desiredInKeyFacts = schema?.keyFields.contains { $0.key == "desiredDate" } ?? false
        let desired = desiredInKeyFacts ? nil : SiteConditions.desiredDateText(bauakte.project)
        if priority != nil || desired != nil {
            ChipFlow(spacing: 6) {
                if let desired {
                    headerChip("Wunschtermin \(desired)", tint: Theme.accent, background: Theme.accentSoft)
                        .accessibilityIdentifier("desiredDateChip")
                }
                if let priority {
                    headerChip("Priorität \(priority.title.lowercased())", tint: Theme.warning, background: Theme.warningSoft)
                }
            }
            .padding(.top, Space.xxs)
            .accessibilityIdentifier("bauakteHeaderChips")
        }
    }

    private func headerChip(_ text: String, tint: Color, background: Color) -> some View {
        Text(text)
            .lineLimit(2)
            .fixedSize(horizontal: false, vertical: true)
            .font(Typo.labelStrong)
            .foregroundStyle(tint)
            .padding(.horizontal, 9)
            .padding(.vertical, 4)
            .background(background, in: RoundedRectangle(cornerRadius: Radius.chip, style: .continuous))
    }

    /// Abschnittsüberschrift mit „Bearbeiten“ rechts; bei sehr großer Schrift untereinander (keine Silbentrennung).
    private var sectionTitleLayout: AnyLayout {
        typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xxs))
                                     : AnyLayout(HStackLayout(alignment: .firstTextBaseline))
    }

    // MARK: Aktionsleiste

    /// Wen man aus der Bauakte anrufen kann: Kunde, Ansprechpartner vor Ort, alle Kontakte mit Nummer.
    private struct CallTarget: Identifiable {
        let id: String
        let title: String
        let subtitle: String
        let url: URL
    }

    private func callTargets(_ content: BauakteContent) -> [CallTarget] {
        var list: [CallTarget] = []
        if let customer = content.customer, let url = ContactLink.phone(customer.phone) {
            list.append(CallTarget(id: "customer", title: customer.name, subtitle: "Kunde", url: url))
        }
        let bauakte = content.bauakte
        if let url = ContactLink.phone(bauakte.siteContactPhone) {
            list.append(CallTarget(id: "site", title: bauakte.siteContactName ?? bauakte.siteContactPhone ?? "", subtitle: "Ansprechpartner vor Ort", url: url))
        }
        for party in content.parties {
            if let url = ContactLink.phone(party.phone ?? party.mobile), !list.contains(where: { $0.url == url }) {
                list.append(CallTarget(id: "party-\(party.id)", title: party.name,
                                       subtitle: [party.role.title, party.company].compactMap { $0 }.joined(separator: ", "), url: url))
            }
        }
        return list
    }

    /// Schnellzugriffe in einer Zeile im Kopf: Route, Anrufen (bei mehreren Nummern mit Auswahl), Chat, Foto, Tagesbericht,
    /// Material und, falls verknüpft, Teams.
    private func actionBar(_ content: BauakteContent, isWide: Bool) -> some View {
        let calls = callTargets(content)
        let route = MapsLink.url(for: content.bauakte)
        let rights = BauakteRights.orUnknown(permissions)
        // Ohne Recht zum Erfassen öffnet der Knopf den Stand.
        let requestsMaterial = !content.viewOnly && material.offersRequest
        let hasChat = model.active?.sync?.chat?.isAvailable == true
        let writesDiary = modules.isOn(AppModules.diary) && rights.writesDiary
        let hasTeams = teamsLink != nil || teamChat != nil
        return HeadActionRow {
            HeadAction(title: "Route", symbol: "location", isFilled: true) {
                if let route { openURL(route) }
            }
            .disabled(route == nil)
            .accessibilityIdentifier("bauakteRouteButton")
            HeadAction(title: "Anrufen", symbol: "phone", tone: .green) {
                if calls.count == 1, let only = calls.first { openURL(only.url) } else { choosingCall = true }
            }
            .disabled(calls.isEmpty)
            .confirmationDialog("Wen möchten Sie anrufen?", isPresented: $choosingCall, titleVisibility: .visible) {
                ForEach(calls) { target in
                    Button("\(target.title) (\(target.subtitle))") { openURL(target.url) }
                }
            }
            .accessibilityIdentifier("bauakteCallButton")
            // Ohne Recht „Chat nutzen“ oder abgeschalteten Chat kein Knopf.
            if hasChat {
                HeadAction(title: "Chat", symbol: "bubble.left", badge: chatUnread) { openChat() }
                    .accessibilityIdentifier("bauakteChatButton")
            }
            if rights.uploadsPhotos {
                HeadAction(title: "Foto", symbol: "camera") { action = .photo }
                    .disabled(content.viewOnly)
                    .accessibilityLabel("Foto aufnehmen")
                    .accessibilityIdentifier("addPhotoButton")
            }
            if writesDiary {
                HeadAction(title: isWide ? "Tagesbericht" : "Bericht", symbol: "square.and.pencil") { action = .diary }
                    .disabled(content.viewOnly)
                    .accessibilityLabel("Tagesbericht")
                    .accessibilityIdentifier("bauakteDiaryButton")
            }
            if material.canSee {
                HeadAction(title: "Material", symbol: "shippingbox", badge: openMaterial) { action = requestsMaterial ? .material : .materialList }
                    .accessibilityLabel((requestsMaterial ? "Material erfassen" : "Material ansehen") + (openMaterial > 0 ? ", \(openMaterial) offen" : ""))
                    .accessibilityIdentifier("bauakteMaterialButton")
            }
            if hasTeams {
                HeadAction(title: "Teams", symbol: "person.2.wave.2") {
                    if let teamsLink { Task { await TeamsOpener.open(teamsLink.targets) } } else if let teamChat { Task { await TeamsOpener.open(teamChat.targets) } }
                }
                .accessibilityLabel("In Microsoft Teams öffnen")
                .accessibilityIdentifier("bauakteTeamsButton")
            }
        }
    }

    /// Chat der Baustelle im Reiter „Chat“ öffnen (ohne bekannte Unterhaltung die Liste).
    private func openChat() {
        ChatNavigation.shared.show(chatConversation)
    }

    // MARK: Heute bzw. nächster Termin

    /// Nächster Termin für die Anzeige: der eigene Einsatz oder, für die Planung, der Einsatz aus dem Tagesplan.
    private struct NextAppointment {
        let day: String
        let start: String?
        let activity: String
        let crewName: String?
        let team: [String]
        let resources: [String]
    }

    private func nextAppointment(_ content: BauakteContent) -> NextAppointment? {
        let mine = content.assignments.first.map {
            NextAppointment(day: $0.day, start: $0.startText, activity: $0.activity, crewName: $0.crewName, team: PersonName.short($0.people.map(\.name)),
                            resources: $0.resources.map(\.name))
        }
        let planned = nextPlanned.map {
            NextAppointment(day: $0.day, start: $0.stop.startText, activity: $0.stop.activity, crewName: $0.crew?.name,
                            team: PersonName.short($0.stop.people.map(\.name)), resources: $0.stop.resources.map(\.name))
        }
        guard let mine else { return planned }
        guard let planned else { return mine }
        return (planned.day, planned.start ?? "") < (mine.day, mine.start ?? "") ? planned : mine
    }

    @ViewBuilder
    private func appointment(_ content: BauakteContent) -> some View {
        let today = CalendarDay.string(.now)
        let plans = canPlan && !content.bauakte.phase.isClosed
        if let next = nextAppointment(content) {
            Section {
                appointmentCard(next, isToday: next.day == today)
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("bauakteAppointment")
                .id("appointment")
                if content.assignments.count > 1 {
                    let later = content.assignments.count - 1
                    Text(later == 1 ? "1 weiterer Termin geplant" : "\(later) weitere Termine geplant")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                }
            } header: {
                appointmentHeader(next.day == today ? "Heute auf der Baustelle" : "Nächster Termin", plans: plans)
            }
        } else if let period = Self.period(content.bauakte) {
            Section {
                appointmentLine("calendar", "Geplant: \(period)", detail: "Ausführungszeitraum").id("appointment")
            } header: {
                appointmentHeader("Nächster Termin", plans: plans)
            }
        } else if plans {
            Section {
                appointmentLine("calendar.badge.clock", "Noch nicht eingeplant").id("appointment")
            } header: {
                appointmentHeader("Nächster Termin", plans: true)
            }
        }
    }

    /// Uhrzeit links in Blau, daneben Tätigkeit, Kolonne mit Namen und Geräte; an anderen Tagen steht der Tag darüber.
    private func appointmentCard(_ next: NextAppointment, isToday: Bool) -> some View {
        let crew = [next.crewName, next.team.isEmpty ? nil : next.team.joined(separator: ", ")].compactMap { $0 }.joined(separator: ": ")
        return VStack(alignment: .leading, spacing: Space.xs) {
            if !isToday {
                Text(TodayGlance.appointmentText(day: next.day, start: nil, detail: nil, today: CalendarDay.string(.now)))
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.accent)
            }
            HStack(alignment: .firstTextBaseline, spacing: Space.l) {
                if let start = next.start {
                    Text(start)
                        .font(.headline.weight(.bold).monospacedDigit())
                        .foregroundStyle(Theme.accent)
                        .accessibilityLabel("ab \(start) Uhr")
                }
                VStack(alignment: .leading, spacing: 3) {
                    Text(next.activity)
                        .font(Typo.headline)
                        .foregroundStyle(Theme.textPrimary)
                    if !crew.isEmpty { Text(crew) }
                    if !next.resources.isEmpty { Text(next.resources.joined(separator: ", ")) }
                }
                .font(Typo.subhead)
                .foregroundStyle(Theme.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
    }

    /// Überschrift zum Termin; für die Planung rechts „Planen“ mit Einplanen, Mitarbeiter und Verschieben.
    private func appointmentHeader(_ title: String, plans: Bool) -> some View {
        sectionTitleLayout {
            Text(title)
            if !typeSize.isAccessibilitySize { Spacer() }
            if plans {
                Menu {
                    Button("Einsatz einplanen", systemImage: "calendar.badge.plus") { planning = .plan }
                        .accessibilityIdentifier("planBauakteButton")
                    Button("Mitarbeiter einplanen", systemImage: "person.badge.plus") { planning = .staff }
                        .accessibilityIdentifier("staffBauakteButton")
                    if nextPlanned != nil {
                        Button("Nächsten Einsatz verschieben", systemImage: "calendar.badge.clock") { planning = .move }
                            .accessibilityIdentifier("moveAssignmentButton")
                    }
                } label: {
                    Label("Planen", systemImage: "calendar")
                        .labelStyle(TightLabelStyle())
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.accent)
                        .frame(minWidth: Size.minTap, minHeight: 32, alignment: .trailing)
                        .contentShape(Rectangle())
                }
                .accessibilityIdentifier("planMenuButton")
            }
        }
    }

    @ViewBuilder
    private func planningSheet(_ which: PlanningSheet, content: BauakteContent) -> some View {
        switch which {
        case .plan:
            QuickPlanSheet(target: QuickPlanSheet.Target(content.bauakte)) { result in
                planning = nil
                if let result { Task { await applyPlan(result.change, confirmation: result.confirmation) } }
            }
        case .staff:
            StaffingQuickSheet(target: QuickPlanSheet.Target(content.bauakte),
                               initialDay: nextPlanned.flatMap { CalendarDay.date($0.day) } ?? .now, title: "Mitarbeiter einplanen") { message in
                planning = nil
                guard let message else { return }
                toast = message
                Task {
                    await reload()
                    await loadPlanned()
                }
            }
        case .move:
            if let nextPlanned, let nextPlan, let date = CalendarDay.date(nextPlanned.day) {
                MoveStopSheet(stop: nextPlanned.stop, crewId: nextPlanned.crew?.id, day: date, plan: nextPlan) { change in
                    planning = nil
                    if let change { Task { await applyPlan(change, confirmation: "Verschoben") } }
                }
            }
        }
    }

    /// Einplanen bzw. Verschieben senden (ohne Verbindung vormerken), danach „Nächster Termin“ neu laden.
    private func applyPlan(_ change: PlanChange, confirmation: String) async {
        let outcome = await QuickPlanRunner.perform(change, confirmation: confirmation, model: model)
        toast = outcome.banner
        guard outcome.sent else { return }
        await reload()
        await loadPlanned(fallback: change.day)
    }

    /// Für die Planung: nächsten Einsatz der Bauakte aus dem Tagesplan laden (online; ohne Verbindung bleibt der letzte Stand).
    private func loadPlanned(fallback: String? = nil) async {
        guard let active = model.active, let store = active.sync?.store else { return }
        let granted = await MyPermissions(store: store).cached()
        canPlan = modules.isOn(AppModules.planning) && granted.contains("planning.manage")
        guard canPlan else {
            nextPlanned = nil
            return
        }
        let today = CalendarDay.string(.now)
        let entries = try? await active.client.backlog()
        let backlog = entries?.first { $0.bauakteId == bauakteId }?.nextAssignment.map { String($0.prefix(10)) }
        let candidates = [content?.assignments.first?.day, backlog, fallback].compactMap { $0 }.filter { $0 >= today }
        guard let day = candidates.min() else {
            // Online ohne Einsatz: nichts geplant. Ohne Verbindung bleibt der letzte Stand stehen.
            if entries != nil { nextPlanned = nil }
            return
        }
        guard let plan = try? await active.client.dayPlan(day) else { return }
        nextPlan = plan
        nextPlanned = QuickPlan.planned(bauakteId, in: plan)
    }

    private func appointmentLine(_ symbol: String, _ text: String, detail: String? = nil, strong: Bool = false) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Image(systemName: symbol)
                .font(.subheadline.weight(SymbolWeight.content))
                .foregroundStyle(Theme.textSecondary)
                .frame(width: 22)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(text)
                    .font(strong ? Typo.subheadStrong : Typo.subhead)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                if let detail {
                    Text(detail)
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
    }

    // MARK: Hinweise zur Baustelle (Freitexte)

    private struct SiteNote: Identifiable {
        let id: String
        let title: String
        let text: String
    }

    /// Weitere Hinweise: Noch zu tun laut Tagesbericht, weitere mehrzeilige Felder des Büros, angeheftete Notizen, Hinweise der
    /// Disposition für heute. Die Bemerkungen stehen im eigenen Abschnitt.
    private func siteNoteItems(_ content: BauakteContent) -> [SiteNote] {
        var list: [SiteNote] = []
        let description = FreeText.clean(content.bauakte.description)
        // „Noch zu tun“ aus dem neuesten Tagesbericht: Übergabe an den nächsten Tag oder Einsatz, ganz oben.
        if let entry = DiaryEntry.latestOpenTasks(content.diary), let open = DiaryJournal.clean(entry.journal.openTasks) {
            let date = CalendarDay.date(entry.day).map { $0.formatted(date: .numeric, time: .omitted) } ?? entry.day
            let author = entry.authorUserId.flatMap { content.names[$0] }.map { PersonName.short($0) }
            list.append(SiteNote(id: "diaryOpenTasks", title: (["Noch zu tun laut Tagesbericht vom \(date)", author].compactMap { $0 }).joined(separator: ", "),
                                 text: open))
        }
        list += ProjectSection.freeTexts(content.bauakte, schema: schema).filter { $0.text != description }.map {
            SiteNote(id: "field-\($0.id)", title: $0.title, text: $0.text)
        }
        list += content.pinnedNotes.compactMap { note in
            FreeText.clean(note.text).map { SiteNote(id: "pin-\(note.id)", title: "Angeheftete Notiz", text: $0) }
        }
        var seen = Set<String>()
        for assignment in content.todayAssignments {
            if let notes = FreeText.clean(assignment.notes), seen.insert(notes).inserted {
                list.append(SiteNote(id: "dispo-\(assignment.id)", title: "Hinweis der Disposition für heute", text: notes))
            }
        }
        return list
    }

    private static let accessKeys: Set<String> = [SiteCondition.Key.buildingAccess.rawValue, SiteCondition.Key.delivery.rawValue]

    private func allConditions(_ content: BauakteContent) -> [OnSiteBoard.ConditionPoint] {
        OnSiteBoard.conditionPoints(lines: SiteConditions.lines(content.bauakte.project, lists: lists), siteNotes: content.bauakte.siteNotesAndAccess)
    }

    /// Zugang zum Gebäude und Anlieferung: stehen oben bei den Hinweisen, sobald sie erfasst sind.
    private func accessPoints(_ content: BauakteContent) -> [OnSiteBoard.ConditionPoint] {
        allConditions(content).filter { Self.accessKeys.contains($0.id) && !$0.missing }
    }

    /// Alle Hinweise in einer hinterlegten Karte: Zugang und Anlieferung, dann „Hinweise und Zugang“ Punkt für Punkt, dann die weiteren. Ohne Text
    /// entfällt der Abschnitt; „Bearbeiten“ öffnet „Hinweise und Zugang“.
    @ViewBuilder
    private func hints(_ content: BauakteContent) -> some View {
        let points = OnSiteBoard.siteNotePoints(content.bauakte.siteNotesAndAccess)
        let notes = siteNoteItems(content)
        let access = accessPoints(content)
        if !points.isEmpty || !notes.isEmpty || !access.isEmpty {
            Section {
                ForEach(access) { point in
                    hintRow(title: point.id == SiteCondition.Key.delivery.rawValue ? "Zufahrt" : "Zugang", text: point.text,
                            edit: content.canEditBauakte ? .sectionConditions : nil)
                        .accessibilityIdentifier("conditionPoint-\(point.id)")
                        .id("condition-\(point.id)")
                }
                ForEach(Array(points.enumerated()), id: \.element.id) { index, point in
                    let parts = Self.titledHint(point.text)
                    hintRow(title: parts.title, text: parts.text, edit: content.canEditBauakte ? .sectionSiteNotes : nil)
                        .accessibilityIdentifier("conditionPoint-\(point.id)")
                        .id(index == 0 ? "siteConditions" : point.id)
                }
                ForEach(notes) { note in
                    hintRow(title: note.title, text: note.text).id(note.id)
                }
            } header: {
                sectionTitleLayout {
                    Text("Hinweise und Zugang")
                    if !typeSize.isAccessibilitySize { Spacer() }
                    if content.canEditBauakte {
                        SectionEditButton(label: "Hinweise und Zugang bearbeiten") { action = .sectionSiteNotes }
                            .accessibilityIdentifier("editSiteNotesButton")
                    }
                }
            }
            .accessibilityIdentifier("siteNotesAccessSection")
        }
    }

    /// „Schlüssel: beim Nachbarn“ als Überschrift mit Text, sonst „Hinweis“.
    private static func titledHint(_ text: String) -> (title: String, text: String) {
        guard let colon = text.firstIndex(of: ":") else { return ("Hinweis", text) }
        let title = text[..<colon].trimmingCharacters(in: .whitespaces)
        let rest = text[text.index(after: colon)...]
        let words = title.split(separator: " ").count
        guard rest.first == " ", (1...3).contains(words), title.count <= 24, title.allSatisfy({ $0.isLetter || $0 == " " || $0 == "-" }) else {
            return ("Hinweis", text)
        }
        return (title, rest.trimmingCharacters(in: .whitespaces))
    }

    /// Ein Hinweis; mit `edit` rechts der kleine Bearbeiten-Knopf.
    private func hintRow(title: String, text: String, edit: BauakteAction? = nil) -> some View {
        HStack(spacing: Space.s) {
            VStack(alignment: .leading, spacing: 0) {
                Text(title).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                FreeTextBlock(title: "", text: text, showsTitle: false, isSecondary: true)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            if let edit {
                ElementEditButton(label: "\(title) bearbeiten", fill: Theme.surface) { action = edit }
                    .padding(.vertical, -Space.s)
            }
        }
        .rowInsets(EdgeInsets(top: 9, leading: 15, bottom: 6, trailing: 15))
        .rowFill(Theme.hint, border: Theme.hintBorder)
    }

    /// Baustellenbedingungen als ruhige Karte unter „Hinweise und Zugang“: Zugang zum Gebäude, Anlieferung, Mischplatz (mit
    /// Fotos), Wasser, Strom, Restsand; Symbol, Bezeichnung und Angabe (`conditionRow`). Ohne Angaben entfällt der Abschnitt (erfassen über
    /// „Weitere Aktionen“). „Bearbeiten“ öffnet nur die Baustellenbedingungen.
    @ViewBuilder
    private func conditions(_ content: BauakteContent) -> some View {
        // Zugang und Anlieferung stehen schon oben bei den Hinweisen.
        let points = allConditions(content).filter { !Self.accessKeys.contains($0.id) || $0.missing }
        let mixing = content.bauakte.project.mixingSitePhotoIds.compactMap { id in content.photos.first { $0.id == id && $0.isPhoto } }
        let hasNotes = !OnSiteBoard.siteNotePoints(content.bauakte.siteNotesAndAccess).isEmpty
        if !points.isEmpty || !mixing.isEmpty {
            Section {
                ForEach(Array(points.enumerated()), id: \.element.id) { index, point in
                    conditionRow(point, photos: point.id == SiteCondition.Key.mixingSite.rawValue ? mixing : [], canEdit: content.canEditBauakte)
                        .rowInsets(EdgeInsets(top: 9, leading: 15, bottom: 9, trailing: 15))
                        .accessibilityIdentifier("conditionPoint-\(point.id)")
                        .id(index == 0 && !hasNotes ? "siteConditions" : "condition-\(point.id)")
                }
                // Mehrere Fotos zum Mischplatz zusätzlich als Vorschau.
                if mixing.count > 1 || (!mixing.isEmpty && !points.contains { $0.id == SiteCondition.Key.mixingSite.rawValue }) {
                    VStack(alignment: .leading, spacing: Space.s) {
                        Label("Fotos zum Mischplatz", systemImage: "photo.on.rectangle")
                            .font(Typo.subhead.weight(.semibold))
                            .foregroundStyle(Theme.textSecondary)
                        PhotoGrid(photos: mixing, minimum: 72) { viewing = $0 }
                    }
                    .accessibilityIdentifier("fieldPhotos")
                    .id(points.isEmpty && !hasNotes ? "siteConditions" : "mixingPhotos")
                }
            } header: {
                sectionTitleLayout {
                    Text("Baustellenbedingungen")
                    if !typeSize.isAccessibilitySize { Spacer() }
                    if content.canEditBauakte {
                        SectionEditButton(label: "Baustellenbedingungen bearbeiten") { action = .sectionConditions }
                            .accessibilityIdentifier("editConditionsButton")
                    }
                }
            }
            .environment(\.defaultMinListRowHeight, 36)
            .accessibilityIdentifier("siteConditionsSection")
        }
    }

    /// Eine Bedingung: farbiges Symbol, Bezeichnung klein, Angabe betont; beim Mischplatz darunter das Foto zum Antippen.
    private func conditionRow(_ point: OnSiteBoard.ConditionPoint, photos: [FileItem], canEdit: Bool) -> some View {
        let key = SiteCondition.Key(rawValue: point.id)
        let isSupply = key == .water || key == .power
        let status = isSupply ? point.available.map { $0 ? "vorhanden" : "nicht vorhanden" } : point.status
        let value = status.map { [$0, point.note].compactMap { $0 }.joined(separator: ", ") } ?? point.text
        let label = switch key {
        case .water: "Wasser"
        case .power: "Strom"
        default: point.label ?? "Hinweis"
        }
        let symbol = switch key {
        case .mixingSite: "mappin.and.ellipse"
        case .residualSand: "mountain.2"
        default: point.symbol ?? "list.bullet"
        }
        return HStack(spacing: Space.m) {
            IconBadge(symbol: symbol, tone: key == .power || key == .residualSand ? .amber : .blue, size: 36)
            // Foto unter der Angabe, damit der Text neben dem Stift die ganze Breite hat.
            VStack(alignment: .leading, spacing: 0) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(label).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                    Text(FreeTextLinks.attributed(value))
                        .font(point.missing ? Typo.subhead : Typo.subheadStrong)
                        .foregroundStyle(point.missing ? Theme.textTertiary : Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                        .textSelection(.enabled)
                }
                .accessibilityElement(children: .combine)
                if let first = photos.first {
                    Button { viewing = first } label: {
                        Text(photos.count == 1 ? "1 Foto" : "\(photos.count) Fotos")
                            .font(Typo.labelStrong)
                            .foregroundStyle(Theme.accent)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.chip, style: .continuous))
                            .frame(minHeight: Size.minTap)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.borderless)
                    .accessibilityLabel("Foto zum Mischplatz ansehen")
                    .accessibilityIdentifier("mixingPhotoButton")
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            if canEdit {
                ElementEditButton(label: "\(label) bearbeiten") { action = .sectionConditions }
            }
        }
    }

    @ViewBuilder
    private func highlights(_ content: BauakteContent) -> some View {
        let bauakte = content.bauakte
        let warnings = Array(Set(content.todayAssignments.flatMap(\.warnings))).sorted()
        // Hinweis nur mit Modul „Erstbegehung“ (Einstellungen › Module) und eingeschalteter Vorgabe des Büros.
        let inspectionMissing = InitialInspectionState.showsMissingHint(bauakte: bauakte, inspections: content.inspections,
                                                                        enabled: content.warnMissingInspection && modules.isOn(AppModules.inspections))
        if content.viewOnly || bauakte.status == .cancelled || bauakte.phase == .review || statusError != nil || !warnings.isEmpty || inspectionMissing {
            Section {
                Group {
                    if content.viewOnly {
                        // Nicht zugeteilt: ruhiger Hinweis, Eintragen schaltet das Bearbeiten frei.
                        Callout(tone: .info, title: "Nur ansehen", message: BauakteViewOnly.banner, symbol: "eye",
                                actionTitle: joining ? nil : BauakteViewOnly.join) { Task { await join() } }
                            .accessibilityIdentifier("viewOnlyBanner")
                    }
                    if bauakte.phase == .cancelled {
                        Callout(tone: .danger, title: "Storniert", message: bauakte.cancellationReason ?? "ohne Angabe eines Grundes", symbol: "xmark.circle.fill")
                    }
                    if bauakte.phase == .declined {
                        Callout(tone: .warning, title: "Angebot abgelehnt", message: "Der Kunde hat das Angebot abgelehnt.", symbol: "hand.thumbsdown")
                    }
                    if bauakte.phase == .review {
                        // Kennzeichen vom Server (z. B. Rechnungen in Lexware Office bezahlt); abgeschlossen wird im Büro.
                        Callout(tone: .warning, title: "Zur Abschlussprüfung", message: bauakte.reviewReason ?? "Bitte prüfen und abschließen.",
                                symbol: "checkmark.seal")
                            .accessibilityIdentifier("reviewBadge")
                    }
                    if let statusError {
                        Callout(tone: .danger, message: statusError)
                    }
                    ForEach(warnings, id: \.self) { warning in
                        Callout(tone: .warning, message: warning)
                    }
                    if inspectionMissing {
                        // Hinweiskarte wie im Büro: am Hinweis direkt als nicht erforderlich vermerken.
                        Callout(tone: .warning, message: InitialInspectionState.missingText, symbol: "checklist",
                                actionTitle: content.canEditBauakte ? InitialInspectionState.waiveButtonTitle : nil) { waivingInspection = true }
                            .accessibilityIdentifier("initialInspectionHint")
                    }
                }
                .freeCardRow()
            }
        }
    }

    // MARK: Basisdaten und Beschreibung

    private func projectItems(_ bauakte: Bauakte) -> [InfoItem] {
        let rows = schema.map { ProjectSection.items(bauakte, schema: $0, lists: lists) } ?? ProjectSection.items(bauakte)
        let items = rows.filter { $0.title != "Geplant" }.map { InfoItem(label: $0.title, value: $0.value, symbol: $0.symbol) }
        return Self.keyDataFirst(items)
    }

    /// Was die Kolonne zuerst braucht: Estrichart, Dicke, Fläche, Termin, danach alles in der Reihenfolge des Formulars.
    static func keyDataFirst(_ items: [InfoItem]) -> [InfoItem] {
        func rank(_ label: String) -> Int {
            let text = label.lowercased()
            if text.contains("estrichart") { return 0 }
            if text == "dicke" || text.contains("nenndicke") || text.contains("estrichdicke") { return 1 }
            if text == "fläche" || text.contains("gesamtfläche") { return 2 }
            if text.contains("termin") { return 3 }
            return 4
        }
        return items.enumerated().sorted { lhs, rhs in
            let (left, right) = (rank(lhs.element.label), rank(rhs.element.label))
            return left != right ? left < right : lhs.offset < rhs.offset
        }.map(\.element)
    }

    /// Wichtigste Angaben: die vom Büro gewählten Felder (Verwaltung › Stammdaten, bis zu zehn) in fester Reihenfolge,
    /// auch ohne Wert; ältere Server ohne Auswahl: Vorgabe. Ohne Schema die ersten Kennwerte.
    private func keyFacts(_ bauakte: Bauakte) -> [InfoItem] {
        // Solange das Formular lädt, nichts zeigen: Ohne Formular stünden dort kurz die gespeicherten Kürzel („ct“).
        guard schemaTried else { return [] }
        guard let schema else { return Array(projectItems(bauakte).prefix(FormSchema.maxKeyFields)) }
        let project = bauakte.projectData
        return shownKeyFields(schema, bauakte).map { field in
            // Ja/Nein mit Feldern „nur bei Ja“ in einer Zeile: „Fußbodenheizung: Ja, Warmwasser-Fußbodenheizung“.
            let details = schema.fields.filter { $0.showIf == field.key && schema.isShown($0, in: project) }
                .compactMap { FormSchema.display($0, FormSchema.value($0, in: project), lists: lists, short: true) }
            let value = FormSchema.display(field, FormSchema.value(field, in: project), lists: lists)
            return InfoItem(label: field.label, value: ([value].compactMap { $0 } + details).joined(separator: ", "), symbol: field.builtinSymbol)
        }
    }

    /// Wichtigste Angaben ohne Felder „nur bei Ja“, deren Ja/Nein-Feld nicht auf „ja“ steht (z. B. Art der Fußbodenheizung). Steht
    /// das Ja/Nein-Feld selbst in den Wichtigsten Angaben, erscheint der Wert dort mit (keine doppelte Zeile).
    private func shownKeyFields(_ schema: FormSchema, _ bauakte: Bauakte) -> [FormSchema.Field] {
        let keys = Set(schema.keyFields.map(\.key))
        return schema.keyFields.filter { field in
            schema.isShown(field, in: bauakte.projectData) && !(field.showIf.map { keys.contains($0) } ?? false)
        }
    }

    /// Feld der Wichtigsten Angabe an dieser Stelle (wie angezeigt, also ohne ausgeblendete Felder „nur bei Ja“).
    private func editableKeyField(at index: Int, of bauakte: Bauakte?) -> FormSchema.Field? {
        guard let schema, let bauakte else { return nil }
        let shown = shownKeyFields(schema, bauakte)
        return index < shown.count ? shown[index] : nil
    }

    /// Je zwei kurze Angaben nebeneinander, lange Werte über die ganze Breite.
    private static func factRows(_ facts: [InfoItem], single: Bool) -> [[Int]] {
        var rows: [[Int]] = []
        var open: Int?
        for index in facts.indices {
            if single || facts[index].value.count > 22 || facts[index].label.count > 24 {
                if let waiting = open { rows.append([waiting]) }
                open = nil
                rows.append([index])
            } else if let waiting = open {
                rows.append([waiting, index])
                open = nil
            } else {
                open = index
            }
        }
        if let open { rows.append([open]) }
        return rows
    }

    /// Eine Angabe: Bezeichnung klein, darunter der Wert. Antippen ändert sie, „Bearbeiten“ in der Überschrift alle zusammen.
    private func factCell(_ item: InfoItem, index: Int, content: BauakteContent) -> some View {
        let field = content.canEditBauakte ? editableKeyField(at: index, of: content.bauakte) : nil
        let value = item.value.isEmpty ? "Keine Angabe" : item.value
        return Button { edit(field) } label: {
            VStack(alignment: .leading, spacing: 1) {
                Text(item.label).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                    .padding(.trailing, field == nil ? 0 : 18)
                Text(value)
                    .font(item.value.isEmpty ? Typo.subhead : Typo.subheadStrong)
                    .foregroundStyle(item.value.isEmpty ? Theme.textTertiary : Theme.textPrimary)
            }
            .multilineTextAlignment(.leading)
            .padding(.horizontal, 15)
            .padding(.vertical, 9)
            .frame(maxWidth: .infinity, minHeight: 55, maxHeight: .infinity, alignment: .leading)
            .overlay(alignment: .topTrailing) { if field != nil { EditMark(size: 22).padding(7) } }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        // Ohne änderbares Feld kein Tippen, aber auch nicht abgeblendet (gut lesbar).
        .allowsHitTesting(field != nil)
        .accessibilityElement(children: .combine)
        .accessibilityHint(field == nil ? "" : "Antippen zum Ändern")
        .accessibilityIdentifier("keyFact-\(index)")
    }

    /// Wichtigste Angaben direkt sichtbar, darunter Räume und „Alle Basisdaten“ (alle Felder als eigener Bereich).
    private func keyData(_ content: BauakteContent) -> some View {
        let facts = keyFacts(content.bauakte)
        let items = projectItems(content.bauakte)
        return Section {
            if facts.isEmpty && items.isEmpty {
                Button("Basisdaten erfassen", systemImage: "pencil") { action = .project }
                    .frame(minHeight: Size.minTap)
                    .disabled(!content.canEditBauakte)
                    .id("keyData")
            } else {
                ForEach(Self.factRows(facts, single: typeSize.isAccessibilitySize), id: \.first) { row in
                    HStack(spacing: 0) {
                        ForEach(row, id: \.self) { index in
                            if index != row.first { Theme.separator.frame(width: 1) }
                            factCell(facts[index], index: index, content: content)
                        }
                    }
                    .fixedSize(horizontal: false, vertical: true)
                    .rowInsets(EdgeInsets())
                    .id(row.first == 0 ? "keyData" : "keyData-\(row.first ?? 0)")
                }
                areaRow(.project, content: content, title: "Alle Basisdaten")
            }
        } header: {
            sectionTitleLayout {
                Text("Wichtigste Angaben")
                if !typeSize.isAccessibilitySize { Spacer() }
                if content.canEditBauakte {
                    SectionEditButton(label: "Wichtigste Angaben bearbeiten") {
                        action = schema?.keyFields.isEmpty == false ? .sectionKeyFacts : .projectObject
                    }
                        .accessibilityIdentifier("editProjectButton")
                }
            }
        } footer: {
            BauakteStampText(bauakte: content.bauakte)
        }
        // Kompakte Zeilen: die Kennwerte stehen ohne Blättern direkt unter dem Kopf.
        .environment(\.defaultMinListRowHeight, 36)
        .accessibilityIdentifier("keyFactsSection")
    }

    /// Bemerkungen (Freitext der Bauakte) direkt unter den Baustellenbedingungen; ohne Text entfällt der Abschnitt
    /// (hinzufügen über „Weitere Aktionen“).
    @ViewBuilder
    private func remarks(_ content: BauakteContent) -> some View {
        let text = FreeText.clean(content.bauakte.description)
        if text != nil || content.bauakte.originNote != nil {
            Section {
                // Fester Hinweis (aus Anfrage übernommen): immer sichtbar, nicht änderbar.
                if let origin = content.bauakte.originNote { OriginNoteRow(text: origin) }
                // Die Überschrift steht schon über dem Abschnitt, in der Karte nur der Text.
                if let text {
                    FreeTextBlock(title: "Bemerkungen", text: text, symbol: "text.bubble", tint: Theme.textSecondary, showsTitle: false)
                        .id("description")
                }
            } header: {
                sectionTitleLayout {
                    Text("Bemerkungen")
                    if !typeSize.isAccessibilitySize { Spacer() }
                    if content.canEditBauakte {
                        SectionEditButton(label: "Bemerkungen bearbeiten") { action = .sectionRemarks }
                            .accessibilityIdentifier("editRemarksButton")
                    }
                }
            }
            .accessibilityIdentifier("remarksSection")
        }
    }

    // MARK: Offene Aufgaben und Mängel

    @ViewBuilder
    private func openPoints(_ content: BauakteContent) -> some View {
        let open = content.openItems.sorted { lhs, rhs in
            if (lhs.kind == .defect) != (rhs.kind == .defect) { return lhs.kind == .defect }
            return (lhs.dueDate ?? "9999") < (rhs.dueDate ?? "9999")
        }
        if modules.anyOn(AppModules.tasks, AppModules.defects) {
            Section {
                if open.isEmpty {
                    Button { select(.work) } label: {
                        HStack(spacing: Space.m) {
                            Image(systemName: "checkmark.circle")
                                .foregroundStyle(Theme.success)
                                .frame(width: 28)
                                .accessibilityHidden(true)
                            Text(content.workItems.isEmpty ? "Keine Aufgaben und Mängel" : "Alles erledigt")
                                .foregroundStyle(Theme.textSecondary)
                                .frame(maxWidth: .infinity, alignment: .leading)
                            Chevron()
                        }
                        .frame(minHeight: Size.minTap)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .id("openPoints")
                } else {
                    ForEach(Array(open.prefix(3).enumerated()), id: \.element.id) { index, item in
                        WorkItemRow(item: item, assigneeName: item.assigneeUserId.flatMap { content.names[$0] }.map { PersonName.short($0) }) {
                            Task { await toggle(item) }
                        }
                        .rowInsets(EdgeInsets(top: 2, leading: 15, bottom: 2, trailing: 15))
                        .id(index == 0 ? "openPoints" : item.id.uuidString)
                    }
                    if open.count > 3 {
                        Button("Alle \(open.count) anzeigen") { select(.work) }
                            .frame(minHeight: Size.minTap)
                    }
                }
            } header: {
                HStack {
                    Text(open.isEmpty ? "Offene Aufgaben und Mängel" : "Offene Aufgaben und Mängel (\(open.count))")
                    Spacer()
                    if content.openDefects > 0 {
                        Text(content.openDefects == 1 ? "1 Mangel" : "\(content.openDefects) Mängel")
                            .font(Typo.metaStrong)
                            .foregroundStyle(Theme.danger)
                            .textCase(nil)
                    }
                }
            }
        }
    }

    // MARK: Fotos und Videos

    /// Fotos und Videos: Vorschauleiste der neuesten zwölf (Tippen öffnet die Vorschau), „Alle anzeigen“ öffnet den Bereich
    /// mit allen Fotos, Videos und Dokumenten, darunter „Foto aufnehmen“. Ohne Fotos und Dokumente entfällt der Abschnitt
    /// (Foto über die Aktionsleiste).
    @ViewBuilder
    private func media(_ content: BauakteContent) -> some View {
        if !content.photos.isEmpty || !content.documents.isEmpty {
            Section {
                if !content.photos.isEmpty {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: Space.s) {
                            ForEach(Array(content.photos.prefix(12).enumerated()), id: \.element.id) { index, file in
                                Button {
                                    if file.isVideo { playing = file } else { viewing = file }
                                } label: {
                                    PhotoThumbnail(file: file, radius: Radius.s, showsCaption: false)
                                        .frame(width: 88, height: 88)
                                }
                                .buttonStyle(.plain)
                                .accessibilityLabel(file.caption ?? (file.isVideo ? "Video" : "Foto"))
                                .accessibilityIdentifier("photoThumb-\(index)")
                            }
                        }
                        .padding(.horizontal, Space.l)
                        .padding(.vertical, Space.s)
                    }
                    .rowInsets(EdgeInsets(top: 4, leading: 1, bottom: 4, trailing: 1))
                    .id(content.viewOnly ? "media" : "photos")
                } else {
                    // Nur Dokumente: der Bereich mit Kurzinfo.
                    areaRow(.media, content: content)
                        .id("media")
                }
                if !content.viewOnly {
                    Button { action = .photo } label: {
                        Label("Foto aufnehmen", systemImage: "camera")
                            .frame(minHeight: Size.minTap)
                    }
                    .accessibilityIdentifier("mediaTakePhotoButton")
                    .id(content.photos.isEmpty ? "mediaTakePhoto" : "media")
                }
            } header: {
                HStack(alignment: .firstTextBaseline) {
                    Text(content.photos.isEmpty ? "Fotos und Videos" : "Fotos und Videos (\(content.photos.count))")
                    Spacer()
                    Button("Alle anzeigen") { select(.media) }
                        .font(Typo.subhead)
                        .textCase(nil)
                        .accessibilityLabel("Alle Fotos, Videos und Dokumente anzeigen")
                        .accessibilityIdentifier("mediaShowAll")
                }
            }
        }
    }

    // MARK: Kontakte

    private struct Fact: Identifiable {
        let id: String
        let symbol: String
        let title: String
        var subtitle: String?
        var tint: Color?
        var phone: URL?
        var mail: URL?
        var tap: (() -> Void)?
    }

    private func factList(_ content: BauakteContent) -> [Fact] {
        let bauakte = content.bauakte
        var list: [Fact] = []
        if let customer = content.customer {
            list.append(Fact(id: "customer", symbol: customer.isCompany ? "building.2" : "person", title: customer.name,
                             subtitle: ["Kunde", customer.customerNumber].compactMap { $0 }.joined(separator: ", "),
                             phone: ContactLink.phone(customer.phone), mail: ContactLink.email(customer.email)))
        } else {
            list.append(Fact(id: "customer", symbol: "person.crop.circle.badge.questionmark", title: "Kein Kunde zugeordnet",
                             subtitle: "Antippen zum Zuordnen", tint: Theme.warning, tap: { area = .contacts }))
        }
        if bauakte.siteContactName != nil || bauakte.siteContactPhone != nil {
            list.append(Fact(id: "site", symbol: "person.badge.shield.checkmark", title: bauakte.siteContactName ?? bauakte.siteContactPhone ?? "",
                             subtitle: "Ansprechpartner vor Ort", phone: ContactLink.phone(bauakte.siteContactPhone)))
        }
        // Bauleitung: auf der Baustelle der häufigste Anruf nach dem Kunden.
        if let manager = content.parties.first(where: { $0.role == .siteManager }) {
            list.append(Fact(id: "manager", symbol: "person.badge.key", title: manager.name,
                             subtitle: [manager.role.title, manager.company].compactMap { $0 }.joined(separator: ", "),
                             phone: ContactLink.phone(manager.phone ?? manager.mobile)))
        }
        // Zuständige Person und Beteiligte (online geladen; ohne Verbindung entfällt die Zeile).
        if let responsibleName {
            let others = memberNames.filter { $0 != responsibleName }
            list.append(Fact(id: "responsible", symbol: "person.crop.circle.badge.checkmark", title: PersonName.short(responsibleName),
                             subtitle: others.isEmpty ? "Zuständig im Betrieb" : "Zuständig, beteiligt: \(PersonName.list(others))"))
        } else if !memberNames.isEmpty {
            list.append(Fact(id: "members", symbol: "person.2", title: PersonName.list(memberNames), subtitle: "Beteiligt im Betrieb"))
        }
        return list
    }

    /// Zeile mit Symbol, Name und Rolle; rechts runde Knöpfe für E-Mail und Anruf.
    @ViewBuilder
    private func factRow(_ fact: Fact) -> some View {
        let row = HStack(spacing: Space.m) {
            VStack(alignment: .leading, spacing: 1) {
                Text(fact.title)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(fact.tint ?? Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                if let subtitle = fact.subtitle {
                    Text(subtitle)
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            if let mail = fact.mail {
                RoundAction(kind: .mail) { openURL(mail) }
                    .accessibilityLabel("E-Mail an \(fact.title)")
                    .accessibilityIdentifier("fact-\(fact.id)-mail")
            }
            if let phone = fact.phone {
                RoundAction(kind: .call) { openURL(phone) }
                .accessibilityLabel("\(fact.title) anrufen")
                .accessibilityIdentifier("fact-\(fact.id)-link")
            }
        }
        .frame(minHeight: Size.minTap)
        .contentShape(Rectangle())
        if let tap = fact.tap {
            Button(action: tap) { row }
                .buttonStyle(.plain)
        } else {
            row
        }
    }

    private func contacts(_ content: BauakteContent) -> some View {
        Section {
            ForEach(Array(factList(content).enumerated()), id: \.element.id) { index, fact in
                factRow(fact).id(index == 0 ? "contactsSection" : "fact-\(fact.id)")
            }
            areaRow(.contacts, content: content, title: content.parties.isEmpty ? "Kontakte verwalten" : "Alle Kontakte")
        } header: {
            sectionTitleLayout {
                Text("Kontakte")
                if !typeSize.isAccessibilitySize { Spacer() }
                if content.canEditBauakte {
                    SectionEditButton(label: "Kontakte bearbeiten") { select(.contacts) }
                        .accessibilityIdentifier("editContactsButton")
                }
            }
        }
    }

    // MARK: Mehr zur Baustelle

    /// Alle Bereiche der Bauakte und das Büro (Lexware Office, Planung, E-Mail) als Kacheln.
    private func more(_ content: BauakteContent, columns: Int) -> some View {
        Section {
            moreTiles(content, columns: columns).freeCardRow()
                .id("areas")
        } header: {
            Text("Mehr zur Baustelle")
        } footer: {
            footer(content)
        }
    }

    private func moreTiles(_ content: BauakteContent, columns: Int) -> some View {
        let plans = canPlan && !content.bauakte.phase.isClosed
        return TileGrid(columns: columns) {
            // „Alle Basisdaten“ steht direkt unter den Wichtigsten Angaben.
            ForEach(BauakteArea.allCases.filter { $0 != .project && $0.isAvailable(modules) }) { item in
                let summary = item.summary(content, projectCount: item == .project ? projectItems(content.bauakte).count : 0)
                ActionTile(title: item.tileTitle, symbol: item.symbol, tone: item.tone, badge: item == .work ? content.openItems.count : 0,
                           isCentered: false) { select(item) }
                    .accessibilityLabel("\(item.title), \(summary.text)")
                    .accessibilityIdentifier("area-\(item.rawValue)")
            }
            if TakeOffSheet.isVisible(modules: modules, permissions: permissions) {
                ActionTile(title: "Aufmaß", symbol: "ruler", tone: .amber) { showsTakeOff = true }
                    .accessibilityIdentifier("takeOffTile")
            }
            if let lexware, lexware.contact != nil || lexware.canAssign == true {
                ActionTile(title: "Lexware Belege", symbol: "doc.text.magnifyingglass", tone: .green) { showsLexware = true }
                    .accessibilityLabel("Lexware Office, \(LexwareBauakteSheet.countText(lexware.vouchers.count))")
                    .accessibilityIdentifier("lexwareEntryRow")
            }
            if plans {
                ActionTile(title: "Einplanen", symbol: "calendar.badge.plus") { planning = .plan }
                    .accessibilityIdentifier("planBauakteTile")
                ActionTile(title: "Mitarbeiter", symbol: "person.badge.plus") { planning = .staff }
                    .accessibilityLabel("Mitarbeiter einplanen")
                    .accessibilityIdentifier("staffBauakteTile")
            }
            if permissions.contains(CustomerMailDraft.permission), !content.viewOnly {
                ActionTile(title: "E-Mail senden", symbol: "envelope") { mailing = CustomerMailTarget(attachment: nil) }
                    .accessibilityIdentifier("customerMailTile")
            }
        }
    }

    /// Zeile zu einem Bereich mit Kurzinfo (man sieht ohne Öffnen, was drin ist); iPad: rechts in der zweiten Spalte.
    private func areaRow(_ item: BauakteArea, content: BauakteContent, title: String? = nil) -> some View {
        let summary = item.summary(content, projectCount: item == .project ? projectItems(content.bauakte).count : 0)
        return Button { select(item) } label: {
            HStack(spacing: Space.m) {
                IconBadge(symbol: item.symbol, size: 36)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(title ?? item.title).foregroundStyle(Theme.textPrimary)
                    Text(summary.text)
                        .font(Typo.subhead)
                        .foregroundStyle(summary.isMissing ? Theme.warning : Theme.textSecondary)
                        .lineLimit(1)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                Chevron()
            }
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier("area-\(item.rawValue)")
    }

    private func footer(_ content: BauakteContent) -> some View {
        // Wann und von wem geändert, steht schon unter den Wichtigsten Angaben.
        Text(content.bauakte.syncState == .synced ? "Auf dem Gerät gespeichert und übertragen" : "Auf dem Gerät gespeichert, Übertragung ausstehend")
    }

    // MARK: Status und Menü

    /// Statusauswahl: alle Phasen in Gruppen (Vor dem Auftrag, Ausführung, Abschluss, Sonderstatus); Storno mit Grund.
    private func statusMenu(_ bauakte: Bauakte) -> some View {
        Menu {
            statusMenuItems(bauakte)
        } label: {
            statusMenuLabel(bauakte)
        }
        .menuStyle(.button)
        .buttonStyle(.borderless)
        .accessibilityLabel("Status: \(bauakte.phase.title). Ändern")
        .accessibilityIdentifier("statusMenu")
    }

    /// Einträge des Statusmenüs; auch für das Statuskennzeichen im Kopf der Ansicht „Vor Ort“.
    @ViewBuilder
    private func statusMenuItems(_ bauakte: Bauakte) -> some View {
        Text("Viele Wechsel macht EstrichONE automatisch.")
        ForEach(BauaktePhaseGroup.allCases, id: \.self) { group in
            Section(group.title) {
                // Nur aktivierte Status (Statuskonfiguration).
                ForEach(BauaktePhase.allCases.filter { $0.group == group && $0 != bauakte.phase && $0 != .cancelled && $0.isEnabled(in: enabledPhases)
                                                       && !(bauakte.phase == .cancelled && $0 == .completed) }, id: \.self) { phase in
                    Button(phase.title, systemImage: phase.symbol) { Task { await change(to: phase) } }
                }
            }
        }
        if bauakte.phase != .cancelled {
            Button("Stornieren …", systemImage: "xmark.circle", role: .destructive) {
                cancelReason = ""
                cancelling = true
            }
            .accessibilityIdentifier("cancelBauakteButton")
        }
    }

    private func statusMenuLabel(_ bauakte: Bauakte) -> some View {
        Text(bauakte.phase.title)
            .font(Typo.labelStrong)
            .lineLimit(1)
            .foregroundStyle(bauakte.phase.tint)
            .padding(.horizontal, 9)
            .padding(.vertical, 5)
            .background(bauakte.phase.softTint, in: RoundedRectangle(cornerRadius: Radius.chip, style: .continuous))
            .frame(minHeight: Size.minTap)
            .contentShape(Rectangle())
    }

    private func moreMenu(_ bauakte: Bauakte, inPadBar: Bool = false) -> some View {
        Menu {
            if content?.viewOnly == true {
                Button(BauakteViewOnly.join, systemImage: "person.badge.plus") { Task { await join() } }
                    .accessibilityIdentifier("joinBauakteButton")
            } else {
            Section {
                Button("Erfassen", systemImage: "plus.circle") { capturing = true }
                    .accessibilityIdentifier("captureMenuItem")
            }
            Section {
                Button("Bauakte als PDF", systemImage: "doc.richtext") { Task { await openPDF(bauakte) } }
                if permissions.contains(CustomerMailDraft.permission) {
                    Button("Per E-Mail senden", systemImage: "envelope") { mailing = CustomerMailTarget(attachment: nil) }
                        .accessibilityIdentifier("customerMailMenuItem")
                }
                if let url = MapsLink.url(for: bauakte) {
                    Button("Route starten", systemImage: "arrow.triangle.turn.up.right.diamond") { openURL(url) }
                }
                // Stammdaten nur mit „Bauakten bearbeiten“ (der Server lehnt sonst ab).
                if content?.canEditBauakte == true {
                Button("Basisdaten bearbeiten", systemImage: "pencil") { action = .project }
                // Leere Abschnitte sind ausgeblendet: hier lassen sie sich zuerst erfassen.
                if FreeText.clean(bauakte.description) == nil {
                    Button("Bemerkungen hinzufügen", systemImage: "text.bubble") { action = .sectionRemarks }
                        .accessibilityIdentifier("addRemarksMenuItem")
                }
                if OnSiteBoard.siteNotePoints(bauakte.siteNotesAndAccess).isEmpty {
                    Button("Hinweise und Zugang erfassen", systemImage: "exclamationmark.bubble") { action = .sectionSiteNotes }
                        .accessibilityIdentifier("addSiteNotesMenuItem")
                }
                if SiteConditions.lines(bauakte.project).isEmpty {
                    Button("Baustellenbedingungen erfassen", systemImage: "exclamationmark.triangle") { action = .sectionConditions }
                        .accessibilityIdentifier("addConditionsMenuItem")
                }
                Button("Baustellenadresse bearbeiten", systemImage: "mappin.and.ellipse") { action = .siteAddress }
                    .accessibilityIdentifier("editSiteAddressMenuItem")
                }
                Button("Verlauf", systemImage: "clock.arrow.circlepath") { show(.notes) }
            }
            }
            if canPlan, !bauakte.phase.isClosed {
                Section {
                    Button("Einplanen", systemImage: "calendar.badge.plus") { planning = .plan }
                        .accessibilityIdentifier("planBauakteMenuItem")
                    Button("Mitarbeiter einplanen", systemImage: "person.badge.plus") { planning = .staff }
                        .accessibilityIdentifier("staffBauakteMenuItem")
                    if nextPlanned != nil {
                        Button("Nächsten Einsatz verschieben", systemImage: "arrow.right.circle") { planning = .move }
                            .accessibilityIdentifier("moveAssignmentMenuItem")
                    }
                }
            }
            if let availability {
                Section {
                    Button("Stand auf dem Gerät: \(availability.title)", systemImage: availability.symbol) { showsAvailability = true }
                        .accessibilityIdentifier("offlineAvailability")
                }
            }
            if let offline = model.active?.sync?.offline, !offline.planned.contains(bauakteId) {
                // Einsätze der nächsten Tage werden von selbst geladen; alle anderen Bauakten auf Wunsch.
                Section {
                    let pinned = offline.pinned.contains(bauakteId)
                    Button(pinned ? "Nicht mehr bereithalten" : "Auf dem Gerät bereithalten",
                           systemImage: pinned ? "arrow.down.circle.fill" : "arrow.down.circle") {
                        Task { await offline.setPinned(bauakteId, !pinned) }
                    }
                    .accessibilityIdentifier("pinOfflineButton")
                }
            }
            if isMember {
                Section {
                    Button(BauakteViewOnly.leave, systemImage: "person.badge.minus", role: .destructive) { Task { await leave() } }
                        .accessibilityIdentifier("leaveBauakteButton")
                }
            }
            if teamsLink != nil || teamChat != nil {
                Section {
                    if let teamsLink {
                        OpenInTeamsButton(targets: teamsLink.targets)
                    }
                    if let teamChat {
                        Button("Chat mit dem Team in Teams", systemImage: "person.3") { Task { await TeamsOpener.open(teamChat.targets) } }
                            .accessibilityIdentifier("teamsTeamChatButton")
                    }
                }
            }
        } label: {
            if loadingPDF {
                ProgressView().tint(.white)
            } else if inPadBar {
                PadBarSymbol(more: ())
            } else {
                Label { Text("Weitere Aktionen") } icon: { Image.moreVertical }
            }
        }
        .buttonStyle(.plain)
        .accessibilityLabel("Weitere Aktionen")
        .accessibilityIdentifier("bauakteMoreMenu")
    }

    /// Angetippte Angabe ändern: auf dem iPhone nur dieses Feld, auf dem iPad alle Wichtigsten Angaben in einem Fenster.
    private func edit(_ field: FormSchema.Field?) {
        guard let field else { return }
        if BauakteAction.isPad { action = .sectionKeyFacts } else { quickField = field }
    }

    /// Aus dem Blatt „Erfassen“: erst schließen, dann Kamera bzw. Formular öffnen.
    private func startCapture(_ item: BauakteAction) {
        capturing = false
        Task {
            try? await Task.sleep(for: .milliseconds(450))
            action = item
        }
    }

    /// „2.–6. Nov.“ bzw. „ab 2. Nov.“
    static func period(_ bauakte: Bauakte) -> String? {
        guard let start = bauakte.plannedStart.flatMap({ CalendarDay.date($0) }) else { return nil }
        let format = Date.FormatStyle.dateTime.day().month(.abbreviated)
        if let end = bauakte.plannedEnd.flatMap({ CalendarDay.date($0) }), end != start {
            return "\(start.formatted(format)) bis \(end.formatted(format))"
        }
        return "ab \(start.formatted(format))"
    }

    // MARK: Laden und Ändern

    private func show(_ target: BauakteArea) {
        area = target
    }

    private func select(_ target: BauakteArea) { area = target }

    /// Unterhaltung der Baustelle aus der zuletzt geladenen Chat-Liste (offline); ohne Treffer öffnet „Chat“ die Liste.
    private func loadChat() async {
        guard let store = model.active?.sync?.store, model.active?.sync?.chat?.isAvailable == true,
              let text = try? await store.meta(ChatListView.cacheKey), let list = ChatConversation.decodeList(Data(text.utf8)) else { return }
        let conversation = list.filter { $0.bauakteId == bauakteId }
            .max { ($0.lastMessageAt ?? .distantPast) < ($1.lastMessageAt ?? .distantPast) }
        chatConversation = conversation?.id
        chatUnread = conversation?.unreadCount ?? 0
    }

    /// Offene Positionen aus dem Stand auf dem Gerät.
    private func loadOpenMaterial() async {
        guard let store = model.active?.sync?.store, material.canSee else { return }
        openMaterial = await ShoppingListService(store: store).lines(bauakteId: bauakteId).filter { !$0.draft && $0.status == .requested }.count
    }

    /// Microsoft Teams: Verknüpfung laden (ohne Verbindung oder Teams-Anbindung bleibt der Knopf weg).
    private func loadTeams() async {
        guard let active = model.active, active.sync?.teams?.available == true else {
            teamsLink = nil
            teamChat = nil
            return
        }
        let teams = try? await active.client.bauakteTeams(bauakteId)
        teamsLink = teams?.link
        teamChat = teams?.teamChat
    }

    private func reload() async {
        if let store = model.active?.sync?.store { permissions = await MyPermissions(store: store).cached() }
        await loadOpenMaterial()
        // Screenshot-Modus: Blatt „Per E-Mail senden“ mit dem Bauakte-PDF als Anhang.
        if shotScene == "bauakte-email", mailing == nil, permissions.contains(CustomerMailDraft.permission) {
            mailing = CustomerMailTarget(attachment: "report:bauakte")
        }
        let fresh = await BauakteContent.load(bauakteId, model: model)
        // Ein vorübergehender Lesefehler (etwa während die Synchronisation schreibt) blendet die geöffnete Bauakte nicht
        // aus: Sonst verschwänden mit ihr die darüber geöffnete Kamera und alle Formulare, die Kamera schlösse sofort.
        if fresh != nil || content == nil {
            content = fresh
        } else if !(await stillExists()) {
            content = nil
        }
        loaded = true
        guard let service = model.active?.service else { return }
        if schema == nil { schema = await service.formSchema(using: model.active?.client) }
        lists = await service.valueLists()
        schemaTried = true
        applyShotScene()
    }

    /// `false` nur, wenn die Bauakte sicher nicht mehr auf dem Gerät ist (gelöscht); bei einem Lesefehler `true`.
    private func stillExists() async -> Bool {
        guard let service = model.active?.service else { return true }
        do {
            return try await service.bauakte(bauakteId) != nil
        } catch {
            return true
        }
    }

    /// Screenshot-Modus: Bereich öffnen, nach unten scrollen oder ein Formular zeigen.
    private func applyShotScene() {
        guard let scene = shotScene, content != nil else { return }
        if let target = BauakteArea.shot(scene), area == nil {
            show(target)
        } else if scene.hasPrefix("aufmass") {
            showsTakeOff = true
        } else if action == nil {
            switch scene {
            case "erstbegehung": action = .inspection
            case "abnahme", "abnahme-pruefen", "abnahme-unterschrift": action = .acceptance
            case "tagebuch-neu", "tagebuch-diktat", "tagebuch-entwurf", "tagebuch-medien", "tagebuch-erweitert", "tagebuch-werte", "tagebuch-wetter": action = .diary
            case "kamera-serie", "kamera-geschoss": action = .photo
            case "messung-neu": action = .measurement
            case "mangel-neu": action = .defect
            case "basisdaten-neu", "basisdaten-heizung": action = .project
            case "basisdaten-bedingungen": action = .projectConditions
            case "basisdaten-beteiligte": action = .projectParties
            case "abschnitt-bemerkungen": action = .sectionRemarks
            case "abschnitt-bedingungen": action = .sectionConditions
            case "abschnitt-adresse": action = .siteAddress
            case "basisdaten-schnell": if quickField == nil, action == nil { edit(schema?.keyFields.first) }
            case "basisdaten-fbh": if quickField == nil { quickField = schema?.fields.first { $0.key == "underfloorHeating" } }
            case "kamera": action = .photo
            case "bauakte-erfassen": capturing = true
            case "bauakte-anforderung", "bauakte-anforderung-suche", "bauakte-anforderung-eingabe", "bauakte-anforderung-zeile", "bauakte-anforderung-verlauf", "bauakte-anforderung-bauarbeiter": action = .material
            case "bauakte-materialliste": action = .materialList
            case "bauakte-einplanen": if planning == nil { planning = .plan }
            case "bauakte-mitarbeiter": if planning == nil { planning = .staff }
            case "foto-vorschau", "foto-kunde":
                if viewing == nil, let photo = content?.photos.first(where: \.isPhoto) { viewing = photo }
            default: break
            }
        }
    }

    private func toggle(_ item: WorkItem) async {
        try? await model.active?.service?.setStatus(item.isDone ? .open : .done, of: item.id)
        model.active?.sync?.localChangeMade()
        await reload()
    }

    /// Status ändern bzw. stornieren – sofort lokal, Übertragung und Konfliktprüfung über die Synchronisation.
    private func change(to phase: BauaktePhase, reason: String? = nil) async {
        do throws(BauakteError) {
            try await model.active?.service?.changePhase(phase, reason: reason, of: bauakteId)
            statusError = nil
            model.active?.sync?.localChangeMade()
            await reload()
        } catch {
            statusError = error.message
        }
    }

    /// Ob man selbst als Beteiligter eingetragen ist (online; ohne Verbindung bleibt „Austragen“ verborgen).
    private func loadMembership() async {
        guard let active = model.active else { return }
        let rows: [JSONValue]? = try? await active.client.get("bauakten/\(bauakteId.uuidString.lowercased())/members")
        isMember = (rows ?? []).contains { $0["userId"]?.string?.lowercased() == active.user.id.uuidString.lowercased() && $0["role"]?.string == "member" }
        let current = (rows ?? []).filter { $0["isActive"]?.bool != false }
        responsibleName = current.first { $0["role"]?.string?.lowercased() == "responsible" }?["displayName"]?.string
        memberNames = current.compactMap { $0["displayName"]?.string }
    }

    /// „Mich als Beteiligten eintragen“: danach darf man die Bauakte bearbeiten (wird protokolliert, die Leitung erfährt es).
    private func join() async {
        guard let active = model.active, let sync = active.sync else { return }
        joining = true
        defer { joining = false }
        do throws(APIError) {
            try await active.client.assignToMe(bauakteId)
            try? await sync.store.setViewOnly(bauakte: bauakteId, false)
            _ = await sync.load(bauakte: bauakteId)
            isMember = true
            toast = "Als Beteiligter eingetragen. Bearbeiten ist freigeschaltet."
            await reload()
        } catch {
            toast = .error(error == .offline ? "Ohne Verbindung nicht möglich. Bitte später erneut versuchen." : error.message)
        }
    }

    /// „Standort aus Adresse übernehmen“ (online): Der Server ermittelt den Standort, danach wird die Bauakte abgeglichen.
    private func locationFromAddress() async -> String? {
        guard let active = model.active, let sync = active.sync else { return nil }
        do throws(APIError) {
            try await active.client.locationFromAddress(bauakteId)
            _ = await sync.load(bauakte: bauakteId)
            await reload()
            return "Standort aus der Adresse übernommen."
        } catch {
            return SiteLocationStatus.message(for: error)
        }
    }

    /// „Als Beteiligter austragen“: Die Bauakte bleibt sichtbar; ohne andere Zuteilung verschwindet sie vom Gerät.
    private func leave() async {
        guard let active = model.active, let sync = active.sync else { return }
        do throws(APIError) {
            try await active.client.leaveBauakte(bauakteId)
            isMember = false
            await sync.run(includeScope: true)
            toast = "Als Beteiligter ausgetragen."
            await reload()
        } catch {
            toast = .error(error == .offline ? "Ohne Verbindung nicht möglich. Bitte später erneut versuchen." : error.message)
        }
    }

    /// Lexware-Daten der Bauakte vom Server. Der Server entscheidet: Ist das Modul aus, fehlt das Recht oder ist der Kunde
    /// nicht verknüpft, kommt kein Kontakt zurück und der Block bleibt aus. Ohne Verbindung ebenso.
    private func loadLexware() async {
        guard let client = model.active?.client else {
            lexware = nil
            return
        }
        lexware = try? await client.bauakteLexware(bauakteId)
        salesPlan = lexware?.contact == nil ? nil : try? await client.salesPlan(bauakteId)
        if shotScene?.hasPrefix("rechnungsplan") == true, salesPlan != nil { showsSalesPlan = true }
    }

    /// Bauakte-PDF vom Server (alle Teile), angezeigt mit QuickLook (Teilen über QuickLook).
    private func openPDF(_ bauakte: Bauakte) async {
        guard let client = model.active?.client else { return }
        loadingPDF = true
        defer { loadingPDF = false }
        do throws(APIError) {
            let data: Data = try await client.get("bauakten/\(bauakte.id.uuidString.lowercased())/report.pdf")
            let folder = FileManager.default.temporaryDirectory.appending(path: "Vorschau", directoryHint: .isDirectory)
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: "Bauakte \(bauakte.number ?? bauakte.title).pdf")
            do {
                try data.write(to: url, options: [.atomic, .completeFileProtection])
                pdfURL = url
            } catch {
                pdfMessage = "Das PDF konnte nicht gespeichert werden."
            }
        } catch {
            pdfMessage = error == .offline
                ? "Das PDF wird auf dem Server erstellt. Bitte mit Verbindung erneut versuchen."
                : (error.status == 404 ? "Die Bauakte ist noch nicht übertragen. Bitte nach der Synchronisation erneut versuchen." : error.message)
        }
    }
}

/// Bauakte liegt nicht auf dem Gerät – meist, weil man ihr nicht zugeteilt ist (offline liegen nur zugeteilte).
/// Alle sehen alle Bauakten: Kopf online anzeigen („Nur ansehen“) und „Mich als Beteiligten eintragen“ anbieten;
/// danach wird sie vollständig geladen und ist bearbeitbar.
struct MissingBauakteView: View {
    let bauakteId: UUID
    let reload: () async -> Void

    @Environment(AppModel.self) private var model
    @State private var working = false
    @State private var message: String?
    @State private var triedLoading = false
    @State private var remote: RemoteBauakte?
    /// Warum sie nicht geladen werden konnte (nicht erreichbar, gelöscht, keine Berechtigung, Serverfehler).
    @State private var problem: ServerProblem?

    var body: some View {
        Group {
            if let remote {
                preview(remote)
            } else if triedLoading, let problem {
                ServerStateView(problem: problem, screen: "Bauakte", onRetry: { await load() })
            } else {
                ContentUnavailableView {
                    Label(triedLoading ? "Bauakte nicht verfügbar" : "Bauakte wird geladen …", systemImage: "folder.badge.questionmark")
                } description: {
                    Text(message ?? (triedLoading
                        ? "Die Bauakte konnte nicht geladen werden."
                        : "Die Bauakte liegt noch nicht auf diesem Gerät."))
                } actions: {
                    if triedLoading {
                        Button {
                            Task { await load() }
                        } label: {
                            Label("Erneut laden", systemImage: "arrow.clockwise")
                        }
                        .estrichButton(.tertiary)
                        .disabled(working)
                    } else {
                        ProgressView()
                    }
                }
            }
        }
        .background(Theme.canvas)
        .task { await load() }
    }

    /// Kopf der Bauakte (online) mit Hinweis „Nur ansehen“ und Eintragen-Knopf.
    private func preview(_ remote: RemoteBauakte) -> some View {
        let bauakte = remote.bauakte
        return List {
            Section {
                VStack(alignment: .leading, spacing: Space.xs) {
                    HStack(spacing: Space.s) {
                        Text(bauakte.number ?? "ohne Nummer")
                            .font(Typo.subhead.monospacedDigit())
                            .foregroundStyle(Theme.textSecondary)
                        Spacer(minLength: Space.s)
                        BauaktePhaseBadge(phase: bauakte.phase)
                    }
                    Text(bauakte.title)
                        .font(Typo.title)
                        .foregroundStyle(Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityAddTraits(.isHeader)
                }
                .padding(.vertical, Space.xs)
                if let address = bauakte.addressLine {
                    Label(address, systemImage: "mappin.and.ellipse")
                }
                if let contact = bauakte.siteContactName ?? bauakte.siteContactPhone {
                    Label(contact, systemImage: "person.badge.shield.checkmark")
                }
            }
            Section {
                Callout(tone: .info, title: "Nur ansehen", message: message ?? BauakteViewOnly.banner, symbol: "eye")
                    .freeCardRow()
                    .accessibilityIdentifier("viewOnlyBanner")
                if bauakte.status != .cancelled {
                    Button {
                        Task { await assignToMe() }
                    } label: {
                        ActionLabel(LocalizedStringKey(BauakteViewOnly.join), systemImage: "person.badge.plus", isBusy: working)
                            .frame(maxWidth: .infinity)
                    }
                    .estrichButton(.primary, size: .regular)
                    .disabled(working)
                    .freeRow()
                    .accessibilityIdentifier("assignToMeButton")
                }
            } footer: {
                Text("Danach wird die Bauakte vollständig geladen.")
            }
        }
        .listStyle(.insetGrouped)
        .pageTitle(bauakte.number ?? "Bauakte")
    }

    private func load() async {
        guard let active = model.active, let sync = active.sync else { return }
        working = true
        defer { working = false }
        // Zuerst versuchen, sie aufs Gerät zu laden (eingeplant oder gerade zugeteilt).
        let outcome = await sync.load(bauakte: bauakteId)
        await reload()
        if outcome == .offline {
            message = "Ohne Verbindung kann die Bauakte nicht geladen werden. Bitte später erneut versuchen."
            problem = ServerProblem.current(APIError.offline)
        } else {
            do throws(APIError) {
                remote = try await active.client.onlineBauakte(bauakteId)
                problem = nil
            } catch {
                // Gelöscht (404), keine Berechtigung, Serverfehler mit Fehlernummer: einheitlicher Zustand.
                problem = ServerProblem.current(error)
            }
        }
        triedLoading = true
    }

    private func assignToMe() async {
        guard let active = model.active, let sync = active.sync else { return }
        working = true
        defer { working = false }
        do throws(APIError) {
            try await active.client.assignToMe(bauakteId)
            try? await sync.store.setViewOnly(bauakte: bauakteId, false)
            _ = await sync.load(bauakte: bauakteId)
            await reload()
        } catch {
            message = error == .offline
                ? "Ohne Verbindung nicht möglich. Bitte später erneut versuchen."
                : error.message
        }
    }
}

/// „Angelegt am … von …“ und „Zuletzt geändert am … von …“ klein und gedämpft (unter „Wichtigste Angaben“ bzw. „Kenndaten“).
struct BauakteStampText: View {
    let bauakte: Bauakte

    var body: some View {
        let lines = [bauakte.createdText(), bauakte.updatedText()].compactMap { $0 }
        if !lines.isEmpty {
            VStack(alignment: .leading, spacing: 2) {
                ForEach(lines, id: \.self) { Text($0) }
            }
            .font(Typo.meta)
            .foregroundStyle(Theme.textSecondary)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
            .accessibilityElement(children: .combine)
            .accessibilityIdentifier("bauakteStamp")
        }
    }
}
