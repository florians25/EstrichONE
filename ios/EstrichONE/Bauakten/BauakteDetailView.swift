import EstrichCore
import QuickLook
import SwiftUI

/// Bauakte, das Herzstück: Kopf (Nummer, Status, Titel, Adresse) mit Aktionsleiste (Route, Anrufen, Chat, Foto, Material, Teams),
/// danach nach Vorrang: Wichtigste Angaben (kompakt), Standort (kleine Karte), Hinweise und Zugang, Baustellenbedingungen, Bemerkungen, Fotos und Videos,
/// weitere Hinweise, Kontakte, dann der Rest (Termin, Lexware Office, Bautagebuch und Prüfungen, offene Aufgaben und Mängel,
/// Verlauf). Leere Abschnitte entfallen. Erfasst wird
/// über „Erfassen“ unten rechts (alle Erfassungen an einer Stelle); daneben zeigt ein Symbol den Stand auf dem Gerät. Nichts
/// verdeckt Inhalt. Breite Darstellung (iPad quer): Übersicht links, gewählter Bereich rechts. Alles offline aus der
/// lokalen Ablage.
struct BauakteDetailView: View {
    let bauakteId: UUID
    /// Gleich diesen Bereich öffnen (z. B. aus einer Benachrichtigung „Mangel zugewiesen“).
    var initialArea: BauakteArea?

    @Environment(AppModel.self) private var model
    /// Module der Suite (zuletzt bekannter Stand; ohne Angabe alles an).
    private var modules: AppModules { model.active?.sync?.modules ?? .allOn }
    @Environment(\.shotScene) private var shotScene
    @Environment(\.openURL) private var openURL
    @Environment(\.dynamicTypeSize) private var typeSize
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
    /// Schmale Darstellung: geöffneter Bereich.
    @State private var area: BauakteArea?
    /// Breite Darstellung: Bereich in der rechten Spalte.
    @State private var wideArea: BauakteArea = .media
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
    /// Rechte (zuletzt bekannter Stand) für „Material anfordern“.
    @State private var permissions: Set<String> = []
    /// Blatt „Per E-Mail senden“ (Recht „E-Mails an Kunden senden“, nur online).
    @State private var mailing: CustomerMailTarget?
    /// iPad quer und breite Fenster: „Bauakte vor Ort“ statt der vollständigen Bauakte (Wahl bleibt gemerkt).
    @SwiftUI.AppStorage("bauakte.vorOrt") private var prefersOnSite = true
    /// Breite Darstellung aktiv (für den Umschalter „Vor Ort“ in der Leiste).
    @State private var isWide = false

    /// „Bauakte vor Ort“ zeigen? Im Screenshot-Modus nur in der Szene „bauakte-vor-ort“, damit die übrigen Szenen gleich bleiben.
    private var showsOnSite: Bool {
        // Nur auf dem iPad; das iPhone quer behält die bisherige Bauakte.
        guard UIDevice.current.userInterfaceIdiom == .pad else { return false }
        if let shotScene { return shotScene == "bauakte-vor-ort" }
        return prefersOnSite
    }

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
                GeometryReader { proxy in
                    let onSite = proxy.size.width >= SplitColumns.onSiteContent && showsOnSite
                    if onSite || proxy.size.width >= SplitColumns.twoColumnContent {
                        Group {
                            if onSite {
                                // Tablet vor Ort: Schnellaktionen, Information, Aufgaben und Mängel; „Alle Details“ führt zurück.
                                BauakteOnSiteView(content: content, modules: modules, keyFacts: keyFacts(content.bauakte), lists: lists,
                                                  statusMenu: content.canEditBauakte ? AnyView(statusMenuItems(content.bauakte)) : nil,
                                                  showsMaterial: material.canSee,
                                                  actions: AnyView(actionBar(content)),
                                                  chips: AnyView(headerChips(content)),
                                                  projectCount: projectItems(content.bauakte).count,
                                                  width: proxy.size.width) { self.onSite($0) }
                            } else {
                                HStack(spacing: 0) {
                                    overview(content, wide: true)
                                        .frame(width: min(460, proxy.size.width * 0.46))
                                    BauakteAreaView(area: wideArea, content: content, schema: schema, lists: lists, embedded: true) { await reload() }
                                        .id(wideArea)
                                }
                            }
                        }
                        .onAppear { applyInitialArea(wide: !onSite) }
                    } else {
                        overview(content, wide: false)
                            .onAppear { applyInitialArea(wide: false) }
                    }
                }
                .onGeometryChange(for: Bool.self) { $0.size.width >= SplitColumns.onSiteContent } action: { isWide = $0 }
                // Unten rechts über dem Inhalt; die Listen lassen sich darüber hinaus blättern, nichts bleibt verdeckt.
                .safeAreaInset(edge: .bottom, alignment: .trailing, spacing: 0) {
                    if !content.viewOnly {
                        CaptureFloatingButton(expanded: isWide || !showsNavigationTitle) { capturing = true }
                    }
                }
                .bauakteActions(content.bauakte, customerName: content.customer?.name, schema: schema, lists: lists, action: $action) { message in
                    if let message { toast = .success(message) }
                    Task { await reload() }
                }
                .largeSheet(item: $quickField) { field in
                    if let schema {
                        QuickFieldEditView(bauakte: content.bauakte, schema: schema, field: field, lists: lists) { step in
                            quickField = nil
                            // Erst das Blatt schließen, dann die geführte Erfassung im passenden Schritt öffnen.
                            Task {
                                try? await Task.sleep(for: .milliseconds(450))
                                action = .basics(step)
                            }
                        } onDone: { message in
                            quickField = nil
                            if let message { toast = .success(message) }
                            Task { await reload() }
                        }
                    }
                }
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
                    // Stand auf dem Gerät als Symbol, „…“ enthält PDF, Bearbeiten, Verlauf und Teams.
                    // „Erfassen“ schwebt unten rechts (CaptureFloatingButton), wie in der Android-App.
                    if let availability {
                        ToolbarItem(placement: .primaryAction) { OfflineAvailabilityButton(availability: availability, showsDetail: $showsAvailability) }
                    }
                    ToolbarItem(placement: .primaryAction) { moreMenu(content.bauakte) }
                    // Breite Darstellung mit vollständiger Bauakte: zurück zur Ansicht „Vor Ort“.
                    if isWide && !showsOnSite {
                        ToolbarItem(placement: .primaryAction) {
                            Button { prefersOnSite = true } label: { Label("Vor Ort", systemImage: "square.grid.3x1.below.line.grid.1x2") }
                                .accessibilityHint("Route, Anrufen, Tagesbericht und offene Punkte auf einen Blick")
                                .accessibilityIdentifier("bauakteOnSiteToggle")
                        }
                    }
                }
                .largeSheet(isPresented: $capturing) {
                    BauakteCaptureSheet(bauakte: content.bauakte, pick: { startCapture($0) }) { capturing = false }
                }
                .largeSheet(item: $planning) { which in planningSheet(which, content: content) }
                // Mailfenster im Vollbild: Platz für Empfänger, Text und Anhänge.
                .fullScreenCover(item: $mailing) { target in
                    CustomerMailView(bauakteId: bauakteId, attachment: target.attachment) { toast = .success($0) }
                }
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
            } else if !loaded {
                SkeletonList()
            } else {
                MissingBauakteView(bauakteId: bauakteId) { await reload() }
            }
        }
        // Bauvorhaben erst in der Leiste, wenn der Kopf weggescrollt ist, sonst stünde es doppelt da.
        .pageTitle(showsNavigationTitle ? (content?.bauakte.title ?? "Bauakte") : "Bauakte")
        .navigationBarTitleDisplayMode(.inline)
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

    /// Bereich aus der Benachrichtigung einmal öffnen (nur, wenn sein Modul eingeschaltet ist).
    private func applyInitialArea(wide: Bool) {
        guard !appliedInitialArea, let initialArea, initialArea.isAvailable(modules) else { return }
        appliedInitialArea = true
        if wide { wideArea = initialArea } else { area = initialArea }
    }

    // MARK: Übersicht

    /// Reihenfolge nach Vorrang: 1. Kopf mit Adresse und Aktionsleiste, 2. Wichtigste Angaben (Bezeichnung links, Wert rechts),
    /// Hinweise (Storno, Prüfung, Warnungen), 3. Standort (kleine Karte), 4. Hinweise und Zugang (Hinweisblock in Warnfarbe),
    /// 5. Baustellenbedingungen (Bezeichnung über der Angabe), 6. Bemerkungen, 7. Fotos und Videos (Vorschauleiste), danach weitere Hinweise, Kontakte und der Rest: heute bzw. nächster Termin, Lexware Office, Bautagebuch und
    /// Prüfungen, offene Aufgaben und Mängel, Materialbedarf, Verlauf, Eingangsbelege. Leere Abschnitte entfallen. Erfasst wird über „Erfassen“ unten rechts.
    private func overview(_ content: BauakteContent, wide: Bool) -> some View {
        ScrollViewReader { proxy in
            List {
                Section {
                    header(content)
                    actionBar(content)
                        .listRowInsets(EdgeInsets(top: Space.xs, leading: Space.l, bottom: Space.m, trailing: Space.l))
                }
                // Direkt unter dem Kopf die Kennwerte, dann vor Ort: Standort, was auf der Baustelle gilt, Bemerkungen, Bilder.
                keyData(content, wide: wide)
                highlights(content)
                BauakteLocationSection(bauakte: content.bauakte, canEdit: content.canEditBauakte) { await locationFromAddress() }
                siteNotesAndAccess(content)
                conditions(content)
                remarks(content)
                media(content, wide: wide)
                siteNotes(content)
                contacts(content, wide: wide)
                appointment(content)
                // Lexware Office nur als Zeile; die Angaben stehen in einem eigenen Blatt.
                if let lexware, lexware.contact != nil || lexware.canAssign == true {
                    LexwareBauakteEntry(bauakteId: bauakteId, data: lexware, plan: salesPlan, reload: { await loadLexware() },
                                        initiallyOpen: shotScene == "lexware-zuordnen", initiallyAssigning: shotScene == "lexware-zuordnen")
                }
                records(content, wide: wide)
                openPoints(content, wide: wide)
                // Materialbedarf kompakt (offene Zeilen); „Material anfordern“ öffnet die Vollbild-Ansicht.
                if modules.isOn(AppModules.orders) {
                    MaterialSummarySection(bauakte: content.bauakte, access: material, request: { action = .material }, showAll: { action = .materialList })
                }
                history(content, wide: wide)
                if modules.purchasesUploadOn, permissions.contains("purchases.edit") {
                    PurchaseUploadSection(bauakteId: bauakteId)
                }
            }
            .listStyle(.insetGrouped)
            .contentMargins(.top, Space.m, for: .scrollContent)
            .listSectionSpacing(.compact)
            .scrolledPastHeader($showsNavigationTitle)
            .offlineAvailabilityDetail(availability, isPresented: $showsAvailability)
            .task(id: loaded) {
                // Screenshot-Modus: Mitte (Fotos und Videos), Baustellenbedingungen, Angelegt und geändert (unter Wichtigste Angaben)
                // bzw. unten (Kontakte, Aufgaben, Verlauf), „bauakte-termin“ der Nächste Termin mit den Knöpfen der Planung.
                guard loaded, let target = shotScene == "bauakte-unten" ? "contactsSection" : shotScene == "bauakte-mitte" ? "media"
                    : shotScene == "bauakte-material" ? "materialSection" : shotScene == "bauakte-bedingungen" ? "condition-water"
                    : shotScene == "bauakte-angelegt" ? "roomsRow" : shotScene == "bauakte-termin-gross" ? "planButtons"
                    : shotScene == "bauakte-termin" ? "appointment" : nil else { return }
                // Der Materialbedarf erscheint erst nach dem Laden der Rechte.
                try? await Task.sleep(for: .milliseconds(target == "materialSection" || target == "appointment" || target == "planButtons" ? 1500 : 300))
                // Erst bis zum Ziel blättern (die Zeilen entstehen erst dabei), dann mit Überschrift im Bild ausrichten.
                proxy.scrollTo(target, anchor: .top)
                guard target == "siteConditions" || target == "condition-water" || target == "media" || target == "contactsSection" || target == "roomsRow" || target == "appointment" || target == "planButtons" else { return }
                try? await Task.sleep(for: .milliseconds(500))
                proxy.scrollTo(target, anchor: target == "siteConditions" ? UnitPoint(x: 0.5, y: 0.2) : target == "roomsRow" || target == "appointment" ? UnitPoint(x: 0.5, y: 0.3)
                    : target == "planButtons" ? UnitPoint(x: 0.5, y: 0.7) : target == "contactsSection" ? .top : .center)
            }
        }
    }

    /// Kopf: Nummer mit Status (Menü zum Ändern), Bauvorhaben, Adresse in einer Zeile, Tagesbezug und Priorität.
    private func header(_ content: BauakteContent) -> some View {
        let bauakte = content.bauakte
        return VStack(alignment: .leading, spacing: Space.xs) {
            // Sehr große Schrift: Status in eigener Zeile, damit er nicht abgeschnitten wird.
            let large = typeSize.isAccessibilitySize
            let layout = large ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xs))
                               : AnyLayout(HStackLayout(alignment: .center, spacing: Space.s))
            // Nummer links, Status als farbiges Kennzeichen rechtsbündig in derselben Zeile (Antippen ändert ihn, falls berechtigt).
            layout {
                HStack(spacing: Space.s) {
                    Text(bauakte.number ?? "Neu, noch ohne Nummer")
                        .font(Typo.subhead.monospacedDigit())
                        .foregroundStyle(Theme.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("bauakteNumber")
                    SyncStateBadge(state: bauakte.syncState)
                }
                if !large { Spacer(minLength: Space.s) }
                // Ohne Recht „Bauakten bearbeiten“ (Bauarbeiter): nur Anzeige, ohne Pfeil und nicht antippbar.
                if content.canEditBauakte {
                    statusMenu(bauakte)
                } else {
                    statusMenuLabel(bauakte, editable: false)
                        .accessibilityElement(children: .combine)
                        .accessibilityLabel("Status: \(bauakte.phase.title)")
                        .accessibilityIdentifier("statusBadge")
                }
            }
            Text(bauakte.title)
                .font(Typo.section)
                .foregroundStyle(Theme.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier("bauakteTitle")
            HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                Label {
                    Text(bauakte.addressLine ?? "Adresse fehlt")
                        .lineLimit(2)
                } icon: {
                    Image(systemName: bauakte.addressLine == nil ? "mappin.slash" : "mappin.and.ellipse")
                }
                .labelStyle(TightLabelStyle())
                .font(Typo.subhead)
                .foregroundStyle(bauakte.addressLine == nil ? Theme.warning : Theme.textSecondary)
                .accessibilityIdentifier("bauakteAddress")
                // Baustellenadresse bearbeiten (Recht „Bauakten bearbeiten“); eigene Schaltfläche, damit nur sie auslöst.
                if content.canEditBauakte {
                    Spacer(minLength: 0)
                    Button(bauakte.addressLine == nil ? "Ergänzen" : "Bearbeiten") { action = .siteAddress }
                        .font(Typo.subhead)
                        .buttonStyle(.borderless)
                        .accessibilityLabel(bauakte.addressLine == nil ? "Baustellenadresse ergänzen" : "Baustellenadresse bearbeiten")
                        .accessibilityIdentifier("editSiteAddressButton")
                }
            }
            headerChips(content)
        }
        .padding(.vertical, Space.xs)
    }

    /// Tagesbezug, Wunschtermin und Priorität als Kennzeichen unter der Adresse.
    @ViewBuilder
    private func headerChips(_ content: BauakteContent) -> some View {
        let bauakte = content.bauakte
        let today = !content.todayAssignments.isEmpty
        let priority = bauakte.project.priority.flatMap { $0 == .high || $0 == .urgent ? $0 : nil }
        // Wunschtermin des Kunden, nur wenn erfasst (die Ausführung ergibt sich aus der Planung).
        // Steht der Wunschtermin schon bei den Wichtigsten Angaben, nicht noch einmal im Kopf.
        let desiredInKeyFacts = schema?.keyFields.contains { $0.key == "desiredDate" } ?? false
        let desired = desiredInKeyFacts ? nil : SiteConditions.desiredDateText(bauakte.project)
        if today || priority != nil || desired != nil {
            ChipFlow(spacing: 6) {
                if today { headerChip("Heute im Einsatz", symbol: "sun.max.fill", tint: Theme.accent, background: Theme.accentSoft) }
                if let desired {
                    headerChip("Wunschtermin \(desired)", symbol: "calendar.badge.clock", tint: Theme.accent, background: Theme.accentSoft)
                        .accessibilityIdentifier("desiredDateChip")
                }
                if let priority {
                    headerChip("Priorität \(priority.title.lowercased())", symbol: "flag.fill", tint: Theme.warning, background: Theme.warningSoft)
                }
            }
            .padding(.top, Space.xxs)
            .accessibilityIdentifier("bauakteHeaderChips")
        }
    }

    private func headerChip(_ text: String, symbol: String, tint: Color, background: Color) -> some View {
        HStack(spacing: 5) {
            Image(systemName: symbol).imageScale(.small).accessibilityHidden(true)
            Text(text).lineLimit(2).fixedSize(horizontal: false, vertical: true)
        }
        .font(Typo.labelStrong)
        .foregroundStyle(tint)
        .padding(.horizontal, 9)
        .padding(.vertical, 3)
        .frame(minHeight: 26)
        .background(background, in: Capsule())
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

    /// Waagrechte Leiste mit beschrifteten Symbolknöpfen: Route, Anrufen (mit Auswahl), Chat, Foto, Teams (falls verknüpft).
    private func actionBar(_ content: BauakteContent) -> some View {
        let calls = callTargets(content)
        let route = MapsLink.url(for: content.bauakte)
        let chatOn = model.active?.sync?.chat?.isAvailable == true
        let teams = teamsLink != nil || teamChat != nil
        let requestsMaterial = !content.viewOnly && material.offersRequest
        let count = 2 + (chatOn ? 1 : 0) + (teams ? 1 : 0) + (requestsMaterial ? 1 : 0)
        let columns = typeSize.isAccessibilitySize ? 2 : (count <= 5 ? count : 3)
        // Oben groß das Häufigste, darunter die übrigen Aktionen als Kacheln.
        let main = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(spacing: Space.s)) : AnyLayout(HStackLayout(spacing: Space.s))
        return VStack(spacing: Space.m) {
        main {
            Button { action = .photo } label: {
                // Schmale Spalte auf dem iPad: „Foto“ statt einer abgeschnittenen Beschriftung.
                Label { Text(UIDevice.current.userInterfaceIdiom == .pad ? "Foto" : "Foto aufnehmen").lineLimit(1).minimumScaleFactor(0.8) }
                    icon: { Image(systemName: "camera.fill") }
            }
                .accessibilityLabel("Foto aufnehmen")
                .estrichButton(.primary, size: .regular, fullWidth: true)
                .disabled(content.viewOnly)
                .accessibilityIdentifier("addPhotoButton")
            if content.canEditBauakte {
                Button { action = .project } label: { Label("Bearbeiten", systemImage: "pencil") }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .accessibilityLabel("Basisdaten bearbeiten")
                    .accessibilityIdentifier("editBauakteButton")
            }
        }
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: Space.s), count: columns), spacing: Space.s) {
            Button { if let route { openURL(route) } } label: { Label("Route", systemImage: "arrow.triangle.turn.up.right.diamond.fill") }
                .buttonStyle(ActionTileStyle(rank: .primary))
                .disabled(route == nil)
                .accessibilityIdentifier("bauakteRouteButton")
            if calls.count == 1, let only = calls.first {
                Button { openURL(only.url) } label: { Label("Anrufen", systemImage: "phone.fill") }
                    .buttonStyle(ActionTileStyle())
                    .accessibilityLabel("\(only.title) anrufen")
                    .accessibilityIdentifier("bauakteCallButton")
            } else {
                Menu {
                    ForEach(calls) { target in
                        Button { openURL(target.url) } label: {
                            Label {
                                Text(target.title)
                                Text(target.subtitle)
                            } icon: {
                                Image(systemName: "phone")
                            }
                        }
                    }
                } label: {
                    Label("Anrufen", systemImage: "phone.fill")
                }
                .menuStyle(.button)
                .buttonStyle(ActionTileStyle())
                .disabled(calls.isEmpty)
                .accessibilityIdentifier("bauakteCallButton")
            }
            // Ohne Recht „Chat nutzen“ (Bauarbeiter) oder abgeschalteten Chat kein Knopf.
            if chatOn {
                Button { openChat() } label: { Label("Chat", systemImage: "bubble.left.and.bubble.right.fill") }
                    .buttonStyle(ActionTileStyle())
                    .accessibilityLabel("Chat der Baustelle")
                    .accessibilityIdentifier("bauakteChatButton")
            }
            if requestsMaterial {
                Button { action = .material } label: { Label("Material", systemImage: "shippingbox.fill") }
                    .buttonStyle(ActionTileStyle())
                    .accessibilityLabel("Material anfordern")
                    .accessibilityIdentifier("bauakteMaterialButton")
            }
            if teams {
                Button {
                    if let teamsLink { Task { await TeamsOpener.open(teamsLink.targets) } } else if let teamChat { Task { await TeamsOpener.open(teamChat.targets) } }
                } label: { Label("Teams", systemImage: "person.2.wave.2.fill") }
                    .buttonStyle(ActionTileStyle())
                    .accessibilityLabel("In Microsoft Teams öffnen")
                    .accessibilityIdentifier("bauakteTeamsButton")
            }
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
                VStack(alignment: .leading, spacing: Space.s) {
                    HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                        Text(TodayGlance.appointmentText(day: next.day, start: next.start.map { "ab \($0)" }, detail: nil, today: today))
                            .font(Typo.headline.monospacedDigit())
                            .foregroundStyle(next.day == today ? Theme.accent : Theme.textPrimary)
                        Spacer(minLength: 0)
                    }
                    appointmentLine("hammer", next.activity, strong: true)
                    if next.crewName != nil || !next.team.isEmpty {
                        appointmentLine("person.3", next.crewName ?? next.team.joined(separator: ", "),
                                        detail: next.crewName == nil || next.team.isEmpty ? nil : next.team.joined(separator: ", "))
                    }
                    if !next.resources.isEmpty {
                        appointmentLine("truck.box", next.resources.joined(separator: ", "))
                    }
                }
                .padding(.vertical, Space.xs)
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("bauakteAppointment")
                .modifier(NavyRow())
                .id("appointment")
                if content.assignments.count > 1 {
                    let later = content.assignments.count - 1
                    Text(later == 1 ? "1 weiterer Termin geplant" : "\(later) weitere Termine geplant")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                }
                if plans { planButtons(moving: nextPlanned != nil) }
            } header: {
                Text(next.day == today ? "Heute auf der Baustelle" : "Nächster Termin")
            }
        } else if let period = Self.period(content.bauakte) {
            Section("Nächster Termin") {
                appointmentLine("calendar", "Geplant: \(period)", detail: "Ausführungszeitraum")
                    .padding(.vertical, Space.xxs)
                if plans { planButtons(moving: false) }
            }
        } else if plans {
            Section("Nächster Termin") {
                appointmentLine("calendar.badge.clock", "Noch nicht eingeplant")
                    .padding(.vertical, Space.xxs)
                planButtons(moving: false)
            }
        }
    }

    /// Für die Planung: „Einplanen“ und, wenn schon ein Einsatz steht, „Verschieben“ des nächsten Einsatzes.
    private func planButtons(moving: Bool) -> some View {
        ActionButtonRow {
            Button { planning = .plan } label: { Label("Einplanen", systemImage: "calendar.badge.plus") }
                .accessibilityLabel("Einsatz einplanen")
                .accessibilityIdentifier("planBauakteButton")
            Button { planning = .staff } label: { Label("Mitarbeiter", systemImage: "person.badge.plus") }
                .accessibilityLabel("Mitarbeiter einplanen")
                .accessibilityIdentifier("staffBauakteButton")
            if moving {
                Button { planning = .move } label: { Label("Verschieben", systemImage: "calendar.badge.clock") }
                    .accessibilityLabel("Nächsten Einsatz verschieben")
                    .accessibilityIdentifier("moveAssignmentButton")
            }
        }
        .padding(.vertical, Space.xxs)
        .id("planButtons")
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
        let symbol: String
        var tint: Color = Theme.accent
    }

    /// Weitere Hinweise nach Fotos und Videos: Noch zu tun laut Tagesbericht, weitere mehrzeilige Felder des Büros,
    /// angeheftete Notizen, Hinweise der Disposition für heute. „Hinweise und Zugang“ steht bei den Baustellenbedingungen,
    /// die Bemerkungen stehen im eigenen Abschnitt.
    private func siteNoteItems(_ content: BauakteContent) -> [SiteNote] {
        var list: [SiteNote] = []
        let description = FreeText.clean(content.bauakte.description)
        // „Noch zu tun“ aus dem neuesten Tagesbericht: Übergabe an den nächsten Tag oder Einsatz, ganz oben.
        if let entry = DiaryEntry.latestOpenTasks(content.diary), let open = DiaryJournal.clean(entry.journal.openTasks) {
            let date = CalendarDay.date(entry.day).map { $0.formatted(date: .numeric, time: .omitted) } ?? entry.day
            let author = entry.authorUserId.flatMap { content.names[$0] }.map { PersonName.short($0) }
            list.append(SiteNote(id: "diaryOpenTasks", title: (["Noch zu tun laut Tagesbericht vom \(date)", author].compactMap { $0 }).joined(separator: ", "),
                                 text: open, symbol: "checklist", tint: Theme.warning))
        }
        list += ProjectSection.freeTexts(content.bauakte, schema: schema).filter { $0.text != description }.map {
            SiteNote(id: "field-\($0.id)", title: $0.title, text: $0.text, symbol: $0.symbol)
        }
        list += content.pinnedNotes.compactMap { note in
            FreeText.clean(note.text).map { SiteNote(id: "pin-\(note.id)", title: "Angeheftete Notiz", text: $0, symbol: "pin.fill") }
        }
        var seen = Set<String>()
        for assignment in content.todayAssignments {
            if let notes = FreeText.clean(assignment.notes), seen.insert(notes).inserted {
                list.append(SiteNote(id: "dispo-\(assignment.id)", title: "Hinweis der Disposition für heute", text: notes, symbol: "text.bubble"))
            }
        }
        return list
    }

    @ViewBuilder
    private func siteNotes(_ content: BauakteContent) -> some View {
        let notes = siteNoteItems(content)
        if !notes.isEmpty {
            Section {
                ForEach(notes) { note in
                    FreeTextBlock(title: note.title, text: note.text, symbol: note.symbol, tint: note.tint)
                        .id(note.id)
                }
            } header: {
                Text("Hinweise")
            }
            .accessibilityIdentifier("siteNotesSection")
        }
    }

    // MARK: Hinweise und Zugang, Baustellenbedingungen

    /// „Hinweise und Zugang“ als eigener Hinweisblock in Warnfarbe direkt unter dem Standort (Punkt für Punkt). Ohne Text
    /// entfällt der Abschnitt; „Bearbeiten“ öffnet nur diesen Abschnitt.
    @ViewBuilder
    private func siteNotesAndAccess(_ content: BauakteContent) -> some View {
        let points = OnSiteBoard.siteNotePoints(content.bauakte.siteNotesAndAccess)
        if !points.isEmpty {
            Section {
                ConditionPointsBlock(points: points, filled: false)
                    .padding(.vertical, Space.xs)
                    .listRowBackground(Theme.warningSoft)
                    .id("siteConditions")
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

    /// Baustellenbedingungen als ruhige Karte unter „Hinweise und Zugang“: Zugang zum Gebäude, Anlieferung, Mischplatz (mit
    /// Fotos), Wasser, Strom, Restsand; Zeilen wie bei den Wichtigsten Angaben (`FactLine`). Ohne Angaben entfällt der Abschnitt (erfassen über
    /// „Weitere Aktionen“). „Bearbeiten“ öffnet nur die Baustellenbedingungen.
    @ViewBuilder
    private func conditions(_ content: BauakteContent) -> some View {
        let points = OnSiteBoard.conditionPoints(lines: SiteConditions.lines(content.bauakte.project, lists: lists),
                                                 siteNotes: content.bauakte.siteNotesAndAccess)
        let mixing = content.bauakte.project.mixingSitePhotoIds.compactMap { id in content.photos.first { $0.id == id && $0.isPhoto } }
        let hasNotes = !OnSiteBoard.siteNotePoints(content.bauakte.siteNotesAndAccess).isEmpty
        if !points.isEmpty || !mixing.isEmpty {
            Section {
                ForEach(Array(points.enumerated()), id: \.element.id) { index, point in
                    // Gleiche Zeile wie bei den Wichtigsten Angaben.
                    FactLine(point: point, onEdit: content.canEditBauakte ? { action = .sectionConditions } : nil)
                        .textSelection(.enabled)
                        .frame(minHeight: 36)
                        .listRowInsets(EdgeInsets(top: Space.xs, leading: Space.l, bottom: Space.xs, trailing: Space.l))
                        .accessibilityIdentifier("conditionPoint-\(point.id)")
                        .id(index == 0 && !hasNotes ? "siteConditions" : "condition-\(point.id)")
                }
                if !mixing.isEmpty {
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

    /// Wichtigste Angaben direkt sichtbar, darunter Räume und „Alle Basisdaten“ (alle Felder als eigener Bereich).
    private func keyData(_ content: BauakteContent, wide: Bool) -> some View {
        let facts = keyFacts(content.bauakte)
        let items = projectItems(content.bauakte)
        return Section {
            if facts.isEmpty && items.isEmpty {
                Button("Basisdaten erfassen", systemImage: "pencil") { action = .project }
                    .frame(minHeight: Size.minTap)
                    .disabled(!content.canEditBauakte)
                    .id("keyData")
            } else {
                ForEach(Array(facts.enumerated()), id: \.element.id) { index, item in
                    let field = content.canEditBauakte ? editableKeyField(at: index, of: content.bauakte) : nil
                    Button {
                        edit(field)
                    } label: {
                        // Antippen ändert die Angabe (Stift rechts), der Stift in der Überschrift alle zusammen.
                        FactLine(item: item, mark: field == nil ? nil : .edit)
                            .frame(minHeight: 36)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .listRowInsets(EdgeInsets(top: Space.xs, leading: Space.l, bottom: Space.xs, trailing: Space.l))
                    // Ohne änderbares Feld kein Tippen, aber auch nicht abgeblendet (gut lesbar).
                    .allowsHitTesting(field != nil)
                    .accessibilityHint(field == nil ? "" : "Antippen zum Ändern")
                    .accessibilityIdentifier("keyFact-\(index)")
                    .id(index == 0 ? "keyData" : item.id)
                }
            }
            factAreaRow(.rooms, content: content, wide: wide)
                .id("roomsRow")
            if !items.isEmpty {
                factAreaRow(.project, content: content, wide: wide, title: "Alle Basisdaten")
                    .accessibilityIdentifier("allKeyDataButton")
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
    private func openPoints(_ content: BauakteContent, wide: Bool) -> some View {
        let open = content.openItems.sorted { lhs, rhs in
            if (lhs.kind == .defect) != (rhs.kind == .defect) { return lhs.kind == .defect }
            return (lhs.dueDate ?? "9999") < (rhs.dueDate ?? "9999")
        }
        if modules.anyOn(AppModules.tasks, AppModules.defects) {
            Section {
                if open.isEmpty {
                    Button { select(.work, wide: wide) } label: {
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
                        .listRowInsets(EdgeInsets(top: 0, leading: Space.xs, bottom: 0, trailing: Space.l))
                        .id(index == 0 ? "openPoints" : item.id.uuidString)
                    }
                    if open.count > 3 {
                        Button("Alle \(open.count) anzeigen") { select(.work, wide: wide) }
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
    private func media(_ content: BauakteContent, wide: Bool) -> some View {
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
                    .listRowInsets(EdgeInsets())
                    .id(content.viewOnly ? "media" : "photos")
                } else {
                    // Nur Dokumente: der Bereich mit Kurzinfo.
                    areaRow(.media, content: content, wide: wide)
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
                    Button("Alle anzeigen") { select(.media, wide: wide) }
                        .font(Typo.subhead)
                        .textCase(nil)
                        .accessibilityLabel("Alle Fotos, Videos und Dokumente anzeigen")
                        .accessibilityIdentifier("mediaShowAll")
                }
            }
        }
    }

    // MARK: Bautagebuch und Prüfungen

    /// Bautagebuch, Erstbegehung, Abnahme und Messungen (nur eingeschaltete Module).
    @ViewBuilder
    private func records(_ content: BauakteContent, wide: Bool) -> some View {
        let areas = [BauakteArea.diary, .initialInspection, .protocols].filter { $0.isAvailable(modules) }
        if !areas.isEmpty {
            Section {
                ForEach(areas) { item in areaRow(item, content: content, wide: wide) }
            } header: {
                Text("Bautagebuch und Prüfungen")
            }
        }
    }

    // MARK: Kontakte

    private struct Fact: Identifiable {
        let id: String
        let symbol: String
        let title: String
        var subtitle: String?
        var tint: Color = Theme.textSecondary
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
            Image(systemName: fact.symbol)
                .foregroundStyle(fact.tint)
                .frame(width: 28)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text(fact.title)
                    .foregroundStyle(Theme.textPrimary)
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

    private func contacts(_ content: BauakteContent, wide: Bool) -> some View {
        Section {
            ForEach(Array(factList(content).enumerated()), id: \.element.id) { index, fact in
                factRow(fact).id(index == 0 ? "contactsSection" : "fact-\(fact.id)")
            }
            areaRow(.contacts, content: content, wide: wide, title: content.parties.isEmpty ? "Kontakte verwalten" : "Alle Kontakte")
        } header: {
            Text("Kontakte")
        }
    }

    // MARK: Verlauf

    private func history(_ content: BauakteContent, wide: Bool) -> some View {
        Section {
            areaRow(.notes, content: content, wide: wide)
                .id("areas")
        } header: {
            Text("Verlauf")
        } footer: {
            footer(content)
        }
    }

    /// Bereich als Zeile der Wichtigsten Angaben: gleicher Aufbau wie die Angaben darüber, rechts der Pfeil.
    private func factAreaRow(_ item: BauakteArea, content: BauakteContent, wide: Bool, title: String? = nil) -> some View {
        let summary = item.summary(content, projectCount: item == .project ? projectItems(content.bauakte).count : 0)
        return Button { select(item, wide: wide) } label: {
            FactLine(label: title ?? item.title, value: summary.text.prefix(1).uppercased() + summary.text.dropFirst(), symbol: item.symbol,
                     missing: summary.isMissing, mark: .open)
                .frame(minHeight: 36)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .listRowInsets(EdgeInsets(top: Space.xs, leading: Space.l, bottom: Space.xs, trailing: Space.l))
        .listRowBackground(wide && wideArea == item ? Theme.accentSoft : nil)
        .accessibilityIdentifier("area-\(item.rawValue)")
    }

    /// Zeile zu einem Bereich mit Kurzinfo (man sieht ohne Öffnen, was drin ist); iPad: rechts in der zweiten Spalte.
    private func areaRow(_ item: BauakteArea, content: BauakteContent, wide: Bool, title: String? = nil) -> some View {
        let summary = item.summary(content, projectCount: item == .project ? projectItems(content.bauakte).count : 0)
        let selected = wide && wideArea == item
        return Button { select(item, wide: wide) } label: {
            HStack(spacing: Space.m) {
                Image(systemName: item.symbol)
                    .foregroundStyle(Theme.accent)
                    .frame(width: 28)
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
        .listRowBackground(selected ? Theme.accentSoft : nil)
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

    private func statusMenuLabel(_ bauakte: Bauakte, editable: Bool = true) -> some View {
        HStack(spacing: 5) {
            Image(systemName: bauakte.phase.symbol)
                .font(.footnote.weight(.semibold))
                .accessibilityHidden(true)
            Text(bauakte.phase.title)
                .font(Typo.subheadStrong)
                .lineLimit(1)
            if editable {
                Image(systemName: "chevron.up.chevron.down")
                    .font(.caption2.weight(.semibold))
            }
        }
        .foregroundStyle(bauakte.phase.tint)
        .padding(.horizontal, Space.m)
        .padding(.vertical, 5)
        .background(bauakte.phase.softTint, in: Capsule())
        .frame(minHeight: Size.minTap)
        .contentShape(Rectangle())
    }

    private func moreMenu(_ bauakte: Bauakte) -> some View {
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
                ProgressView()
            } else {
                Label("Weitere Aktionen", systemImage: "ellipsis.circle")
            }
        }
        .accessibilityIdentifier("bauakteMoreMenu")
    }

    // MARK: Bauakte vor Ort

    /// Angetippte Angabe ändern: auf dem iPhone nur dieses Feld, auf dem iPad alle Wichtigsten Angaben in einem Fenster.
    private func edit(_ field: FormSchema.Field?) {
        guard let field else { return }
        if BauakteAction.isPad { action = .sectionKeyFacts } else { quickField = field }
    }

    /// Befehle der Ansicht „Bauakte vor Ort“ mit den bestehenden Editoren, Bereichen und Blättern ausführen.
    private func onSite(_ command: BauakteOnSiteCommand) {
        switch command {
        case .capture(let item): action = item
        case .area(let target): area = target
        case .preview(let file):
            if file.isVideo { playing = file } else { viewing = file }
        case .editFact(let index): edit(editableKeyField(at: index, of: self.content?.bauakte))
        case .allDetails: prefersOnSite = false
        }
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
        wideArea = target
    }

    private func select(_ target: BauakteArea, wide: Bool) {
        if wide { wideArea = target } else { area = target }
    }

    /// Unterhaltung der Baustelle aus der zuletzt geladenen Chat-Liste (offline); ohne Treffer öffnet „Chat“ die Liste.
    private func loadChat() async {
        guard let store = model.active?.sync?.store, model.active?.sync?.chat?.isAvailable == true,
              let text = try? await store.meta(ChatListView.cacheKey), let list = ChatConversation.decodeList(Data(text.utf8)) else { return }
        chatConversation = list.filter { $0.bauakteId == bauakteId }
            .max { ($0.lastMessageAt ?? .distantPast) < ($1.lastMessageAt ?? .distantPast) }?.id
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
            case "bauakte-anforderung", "bauakte-anforderung-suche", "bauakte-anforderung-zeile", "bauakte-anforderung-verlauf", "bauakte-anforderung-bauarbeiter": action = .material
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
                    .listRowBackground(Color.clear)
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
