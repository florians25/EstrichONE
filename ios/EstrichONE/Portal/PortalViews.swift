import EstrichCore
import MapKit
import PhotosUI
import SwiftUI
import UIKit
import UniformTypeIdentifiers

/// Subunternehmerportal in der App (docs/subunternehmerportal.md): Für ein Portalkonto ersetzt es die Reiter. Begrüßung, Karten der
/// freigegebenen Baustellen mit dezenten Kennzeichen (neue Dateien, neue Antworten, Ablauf), je Baustelle Übersicht, Pläne und
/// Dokumente, Fotos, Termine und Nachrichten. Alles wird online geladen; Freigabe, Zeitraum und Bereiche prüft der Server.
struct PortalRootView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var path: [PortalSite] = []
    @State private var profile: PortalProfile?
    @State private var logo: UIImage?
    @State private var sites: [PortalSite] = []
    @State private var loading = true
    @State private var errorText: String?
    @State private var confirmSignOut = false
    @State private var query = ""
    @State private var filter = Filter.all
    @State private var calendarURL: URL?
    @State private var push = PushCenter.shared

    enum Filter: String, CaseIterable, Identifiable {
        case all = "Alle"
        case news = "Neuigkeiten"
        case week = "7 Tage"
        var id: String { rawValue }
    }

    var body: some View {
        NavigationStack(path: $path) {
            ScrollView {
                LazyVStack(alignment: .leading, spacing: Space.l) {
                    header
                    if sites.count > 1 {
                        Picker("Filter", selection: $filter) {
                            ForEach(Filter.allCases) { Text($0.rawValue).tag($0) }
                        }
                        .pickerStyle(.segmented)
                        .accessibilityIdentifier("portalFilter")
                    }
                    if loading && sites.isEmpty {
                        ProgressView().frame(maxWidth: .infinity).padding(.top, Space.xl)
                    } else if sites.isEmpty {
                        EmptyStateView(symbol: "building.2", title: "Zurzeit keine Baustelle freigegeben",
                                       message: "Sobald das Büro Ihnen eine Baustelle freigibt, erscheint sie hier. Bei Fragen wenden Sie sich an Ihren Ansprechpartner.")
                    } else if visible.isEmpty {
                        EmptyStateView(symbol: "magnifyingglass", title: "Keine passende Baustelle", message: "Bitte passen Sie Suche oder Filter an.")
                    }
                    ForEach(visible) { site in
                        NavigationLink(value: site) { PortalSiteCard(site: site) }
                            .buttonStyle(.plain)
                            .accessibilityIdentifier("portalSite")
                    }
                    if let errorText { StatusMessage(kind: .error, text: errorText) }
                }
                .padding(.horizontal, Space.l)
                .padding(.bottom, Space.xl)
                .frame(maxWidth: Size.readableWidth)
                .frame(maxWidth: .infinity)
            }
            .background(Theme.canvas)
            .pageTitle("Meine Baustellen")
            .navigationBarTitleDisplayMode(.inline)
            .searchable(text: $query, placement: .navigationBarDrawer(displayMode: .always), prompt: "Baustelle, Ort oder Nummer")
            .navigationDestination(for: PortalSite.self) { site in PortalSiteView(site: site, startTab: startTab) }
            .toolbar {
                ToolbarItem(placement: .topBarLeading) { brand }
                ToolbarItem(placement: .topBarTrailing) { accountMenu }
            }
            .refreshable { await load() }
            .task(id: shotScene) { await load() }
            .task { push.refreshPermission() }
            // APNs-Token beim Server anmelden (Pushnachrichten bei neuer Freigabe, neuen Dokumenten und Antworten).
            // Je Token und angemeldeter Person: nach Anmeldung oder Benutzerwechsel erneut beim Server melden.
            .task(id: "\(push.token ?? "")|\(model.active?.user.id.uuidString ?? "")") { await push.upload(model: model) }
            // Pushnachricht angetippt: Baustelle öffnen.
            .task(id: push.pendingRoute) { openPending() }
            .onChange(of: sites) { _, _ in openPending() }
            .quickLookPreview($calendarURL)
            .confirmationDialog("Abmelden?", isPresented: $confirmSignOut, titleVisibility: .visible) {
                Button("Abmelden", role: .destructive) { Task { await model.signOut() } }
            } message: {
                Text("Abmelden beendet die Sitzung auf diesem Gerät.")
            }
        }
    }

    // MARK: Kopf

    private var brand: some View {
        HStack(spacing: Space.s) {
            if let logo {
                Image(uiImage: logo).resizable().scaledToFit().frame(maxWidth: 96, maxHeight: 28)
                    .accessibilityLabel("Logo \(profile?.companyName ?? "")")
            } else {
                Image(systemName: "building.2.crop.circle.fill").font(.title3).foregroundStyle(Theme.accent).accessibilityHidden(true)
            }
            if let company = profile?.companyName {
                Text(company).font(Typo.subheadStrong).lineLimit(1)
            }
        }
    }

    private var header: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            Text(Portal.greeting(profile?.displayName ?? model.active?.user.displayName ?? "", hour: Calendar.current.component(.hour, from: Date())))
                .font(Typo.title)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier("portalGreeting")
            if let profile {
                Text(sites.count == 1 ? "\(profile.subcontractorName): 1 freigegebene Baustelle von \(profile.companyName)."
                     : "\(profile.subcontractorName): \(sites.count) freigegebene Baustellen von \(profile.companyName).")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
            }
        }
        .padding(.top, Space.m)
    }

    private var accountMenu: some View {
        Menu {
            if let name = model.active?.user.displayName { Text(name) }
            Button { Task { await openCalendar() } } label: { Label("Alle Termine in den Kalender", systemImage: "calendar.badge.plus") }
                .disabled(sites.isEmpty)
            if push.permission == .notDetermined {
                Button { push.requestPermission() } label: { Label("Mitteilungen einschalten", systemImage: "bell.badge") }
            }
            Button { Task { await load() } } label: { Label("Aktualisieren", systemImage: "arrow.clockwise") }
            Button(role: .destructive) { confirmSignOut = true } label: {
                Label("Abmelden", systemImage: "rectangle.portrait.and.arrow.right")
            }
        } label: {
            Image(systemName: "person.crop.circle").accessibilityLabel("Konto")
        }
        .accessibilityIdentifier("portalAccountMenu")
    }

    private var visible: [PortalSite] {
        let today = Portal.today()
        let week = Portal.today(Date().addingTimeInterval(7 * 86_400))
        return sites.filter { site in
            let q = query.trimmingCharacters(in: .whitespaces)
            let text = [site.number, site.title, site.address].compactMap { $0 }.joined(separator: " ")
            guard q.isEmpty || text.localizedCaseInsensitiveContains(q) else { return false }
            switch filter {
            case .all: return true
            case .news: return !site.badges.isEmpty
            case .week: return site.nextAppointment.map { $0.date <= week && $0.isUpcoming(today: today) } ?? false
            }
        }
    }

    private var startTab: PortalSiteView.Tab {
        switch shotScene ?? "" {
        case "portal-dokumente": .documents
        case "portal-termine": .appointments
        case "portal-nachrichten": .messages
        default: .overview
        }
    }

    // MARK: Aktionen

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            let loaded = try await client.portalProfile()
            profile = loaded
            sites = try await client.portalSites()
            errorText = nil
            if loaded.hasLogo == true, logo == nil, let data: Data = try? await client.get("company/logo") { logo = UIImage(data: data) }
            // Screenshot-Modus: gleich die erste Baustelle zeigen.
            if shotScene?.hasPrefix("portal-") == true, path.isEmpty, let first = sites.first { path = [first] }
        } catch {
            errorText = error.message
        }
        loading = false
    }

    private func openPending() {
        guard case let .bauakte(id) = push.pendingRoute, let site = sites.first(where: { $0.id == id }) else { return }
        push.pendingRoute = nil
        path = [site]
    }

    private func openCalendar() async {
        guard let client = model.active?.client else { return }
        if let data = try? await client.portalCalendar() { calendarURL = PortalFiles.store(data, name: "Termine.ics") }
    }
}

/// Karte einer Baustelle: Titel, Adresse, Zeitraum, nächster Termin, dezente Kennzeichen.
struct PortalSiteCard: View {
    let site: PortalSite

    var body: some View {
        VStack(alignment: .leading, spacing: Space.m) {
            HStack(alignment: .top, spacing: Space.m) {
                Image(systemName: "building.2.fill")
                    .font(.title3)
                    .foregroundStyle(Theme.accent)
                    .frame(width: 44, height: 44)
                    .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: Space.xxs) {
                    if let number = site.number { Text(number).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
                    Text(site.title).font(Typo.headline).foregroundStyle(Theme.textPrimary).multilineTextAlignment(.leading)
                    Text(site.address.isEmpty ? "Adresse folgt" : site.address).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                Spacer(minLength: 0)
                Image(systemName: "chevron.right").font(.footnote.weight(.semibold)).foregroundStyle(Theme.textTertiary).accessibilityHidden(true)
            }
            VStack(alignment: .leading, spacing: Space.s) {
                PortalFact(symbol: "calendar.badge.clock", label: "Freigabe", value: site.period)
                PortalFact(symbol: "calendar", label: "Nächster Termin",
                           value: site.nextAppointment.map { "\($0.text): \($0.title)" } ?? "Kein Termin geplant")
            }
            if !site.badges.isEmpty {
                PortalBadges(badges: site.badges)
            }
        }
        .padding(Space.l)
        .background(Theme.surface, in: RoundedRectangle(cornerRadius: Radius.xl, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: Radius.xl, style: .continuous).stroke(Theme.separator, lineWidth: 0.5))
        .accessibilityElement(children: .combine)
    }
}

/// Beschriftete Angabe mit Symbol.
struct PortalFact: View {
    let symbol: String
    let label: String
    let value: String
    var tint: Color = Theme.textSecondary

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Image(systemName: symbol).font(.footnote).foregroundStyle(tint).frame(width: 18).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 0) {
                Text(label).font(Typo.label).foregroundStyle(Theme.textSecondary)
                Text(value).font(Typo.subhead).foregroundStyle(Theme.textPrimary)
            }
        }
    }
}

/// Kennzeichen als kleine Kapseln (Information, Antwort, Warnung).
struct PortalBadges: View {
    let badges: [PortalBadge]

    var body: some View {
        FlowLayout(spacing: Space.s) {
            ForEach(badges, id: \.self) { badge in
                Label(badge.text, systemImage: symbol(badge.kind))
                    .font(Typo.labelStrong)
                    .foregroundStyle(color(badge.kind))
                    .padding(.horizontal, Space.s)
                    .padding(.vertical, Space.xs)
                    .background(background(badge.kind), in: Capsule())
            }
        }
    }

    private func symbol(_ kind: PortalBadge.Kind) -> String {
        switch kind {
        case .files: "doc.badge.plus"
        case .messages: "bubble.left.fill"
        case .expiry: "clock.badge.exclamationmark"
        }
    }

    private func color(_ kind: PortalBadge.Kind) -> Color { kind == .expiry ? Theme.warning : Theme.accent }

    private func background(_ kind: PortalBadge.Kind) -> Color { kind == .expiry ? Theme.warningSoft : Theme.accentSoft }
}

/// Dateien aus dem Portal für Quick Look und Teilen zwischenspeichern.
enum PortalFiles {
    static func store(_ data: Data, name: String) -> URL? {
        let folder = FileManager.default.temporaryDirectory.appending(path: "Portal", directoryHint: .isDirectory)
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let url = folder.appending(path: name.replacingOccurrences(of: "/", with: "_"))
        do {
            try data.write(to: url, options: .atomic)
            return url
        } catch {
            return nil
        }
    }
}

/// Eine freigegebene Baustelle: Kopf mit Adresse, Zeitraum und Ansprechpartnern, darunter Reiter.
struct PortalSiteView: View {
    enum Tab: String, CaseIterable, Identifiable {
        case overview = "Übersicht"
        case documents = "Dokumente"
        case photos = "Fotos"
        case appointments = "Termine"
        case messages = "Nachrichten"
        var id: String { rawValue }
    }

    let site: PortalSite
    var startTab: Tab = .overview
    @Environment(AppModel.self) private var model
    @State private var tab: Tab = .overview
    @State private var detail: PortalSiteDetail?
    @State private var errorText: String?
    @State private var previewURL: URL?
    @State private var opening: UUID?
    @State private var pickerItems: [PhotosPickerItem] = []
    @State private var showCamera = false
    @State private var showDocumentPicker = false
    @State private var progress: (done: Int, total: Int)?
    @State private var toast: BannerMessage?
    @State private var message = ""
    @State private var sending = false
    @State private var query = ""
    @State private var gallery: GalleryStart?
    @State private var started = false

    struct GalleryStart: Identifiable {
        let index: Int
        var id: Int { index }
    }

    private var current: PortalSite { detail?.site ?? site }

    private var tabs: [Tab] {
        var result: [Tab] = [.overview]
        if current.areas.plans || current.areas.documents || detail?.uploads.contains(where: { !$0.isPhoto }) == true { result.append(.documents) }
        if current.areas.photos || current.areas.upload { result.append(.photos) }
        if current.areas.appointments { result.append(.appointments) }
        if current.areas.messages { result.append(.messages) }
        return result
    }

    var body: some View {
        List {
            Section { siteHeader }
            if detail != nil {
                switch tab {
                case .overview: overview
                case .documents: documents
                case .photos: photos
                case .appointments: appointments
                case .messages: messages
                }
            } else if errorText == nil {
                Section { ProgressView().frame(maxWidth: .infinity) }
            }
            if let errorText {
                Section { StatusMessage(kind: .error, text: errorText) }
            }
        }
        .listStyle(.insetGrouped)
        .safeAreaInset(edge: .top, spacing: 0) {
            if tabs.count > 1 {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: Space.s) {
                        ForEach(tabs) { item in
                            Button { withAnimation(.snappy) { tab = item } } label: {
                                Text(label(item))
                                    .font(Typo.subheadStrong)
                                    .foregroundStyle(tab == item ? Theme.onAccent : Theme.textPrimary)
                                    .padding(.horizontal, Space.m)
                                    .frame(minHeight: 36)
                                    .background(tab == item ? Theme.accentFill : Theme.fill, in: Capsule())
                            }
                            .buttonStyle(.plain)
                            .accessibilityAddTraits(tab == item ? .isSelected : [])
                        }
                    }
                    .padding(.horizontal, Space.l)
                    .padding(.vertical, Space.s)
                }
                .background(.bar)
                .accessibilityIdentifier("portalTabs")
            }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if tab == .messages, current.areas.messages { composer }
        }
        .pageTitle(current.title)
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                if current.areas.upload { uploadMenu }
            }
        }
        .searchable(text: $query, placement: .navigationBarDrawer(displayMode: .automatic), prompt: "Pläne und Dokumente suchen")
        .refreshable { await load() }
        .task {
            if !started {
                started = true
                tab = startTab
            }
            await load()
        }
        .quickLookPreview($previewURL)
        .videoAudio(for: previewURL)
        .fullScreenCover(item: $gallery) { start in
            PortalGallery(site: current.id, photos: detail?.allPhotos ?? [], start: start.index)
        }
        .onChange(of: pickerItems) { _, items in
            guard !items.isEmpty else { return }
            Task { await uploadPicked(items) }
        }
        .onChange(of: query) { _, value in if !value.isEmpty, tab != .documents, tabs.contains(.documents) { tab = .documents } }
        // Kamera im Vollbild wie überall in der App (auf dem iPad nicht als Blatt).
        .fullScreenCover(isPresented: $showCamera) {
            PortalCamera { image in
                showCamera = false
                guard let image else { return }
                Task {
                    // Verkleinert und abseits des Hauptthreads (ein 48-MP-Foto in voller Größe kostet Hunderte MB).
                    if let data = await Task.detached(priority: .userInitiated, operation: { PhotoCompressor.jpeg(from: image, quality: 0.85) }).value {
                        await upload([(data, "Foto.jpg", "image/jpeg", "photo")])
                    }
                }
            }
            .ignoresSafeArea()
        }
        .fileImporter(isPresented: $showDocumentPicker, allowedContentTypes: [.pdf, .image, .data], allowsMultipleSelection: true) { result in
            guard case let .success(urls) = result else { return }
            Task { await uploadDocuments(urls) }
        }
        .toast($toast)
    }

    private func label(_ tab: Tab) -> String {
        switch tab {
        case .documents:
            let count = detail?.allDocuments.filter(\.isNewSinceVisit).count ?? 0
            return count > 0 ? "\(tab.rawValue) (\(count))" : tab.rawValue
        case .messages:
            let count = current.unreadMessages ?? 0
            return count > 0 ? "\(tab.rawValue) (\(count))" : tab.rawValue
        default:
            return tab.rawValue
        }
    }

    // MARK: Kopf

    @ViewBuilder private var siteHeader: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            if let number = current.number { Text(number).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
            Text(current.title).font(Typo.title).accessibilityAddTraits(.isHeader)
            Text(current.address.isEmpty ? "Adresse folgt" : current.address).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            PortalFact(symbol: current.endsInDays != nil ? "clock.badge.exclamationmark" : "calendar.badge.clock", label: "Freigabe",
                       value: periodText, tint: current.endsInDays != nil ? Theme.warning : Theme.textSecondary)
            if current.latitude != nil || !current.address.isEmpty {
                Button { openRoute() } label: { Label("Route", systemImage: "car.fill") }
                    .estrichButton(.secondary)
                    .accessibilityIdentifier("portalRoute")
            }
        }
        .padding(.vertical, Space.xs)
        if let detail {
            ForEach(detail.contacts, id: \.self) { contact in
                DetailRow(contact.name, subtitle: contact.role, symbol: "person.crop.circle") {
                    HStack(spacing: Space.m) {
                        if let phone = contact.phone, let url = URL(string: "tel:\(phone.filter { !$0.isWhitespace })") {
                            Link(destination: url) { Image(systemName: "phone.fill").accessibilityLabel("\(contact.name) anrufen") }
                                .buttonStyle(.borderless)
                        }
                        if let email = contact.email, let url = URL(string: "mailto:\(email)") {
                            Link(destination: url) { Image(systemName: "envelope.fill").accessibilityLabel("E-Mail an \(contact.name)") }
                                .buttonStyle(.borderless)
                        }
                    }
                }
            }
        }
    }

    private var periodText: String {
        guard let days = current.endsInDays else { return current.period }
        let ends = days == 0 ? "endet heute" : days == 1 ? "endet morgen" : "endet in \(days) Tagen"
        return "\(current.period), \(ends)"
    }

    private var uploadMenu: some View {
        Menu {
            Button { showCamera = true } label: { Label("Foto aufnehmen", systemImage: "camera") }
                .disabled(!UIImagePickerController.isSourceTypeAvailable(.camera))
            PhotosPicker(selection: $pickerItems, maxSelectionCount: 20, matching: .images) {
                Label("Fotos auswählen", systemImage: "photo.on.rectangle")
            }
            Button { showDocumentPicker = true } label: { Label("Dokumente auswählen", systemImage: "doc.badge.plus") }
        } label: {
            Label("Hochladen", systemImage: "square.and.arrow.up")
        }
        .disabled(progress != nil)
        .accessibilityIdentifier("portalUpload")
    }

    // MARK: Übersicht

    @ViewBuilder private var overview: some View {
        if let detail {
            if let progress {
                Section { ProgressView(value: Double(progress.done), total: Double(max(progress.total, 1))) { Text("Hochladen \(progress.done) von \(progress.total)") } }
            }
            if current.areas.info, let info = detail.info {
                Section("Hinweis vom Büro") { Text(info).font(Typo.body) }
            }
            if current.areas.info, let notes = detail.siteNotes {
                Section("Hinweise und Zugang") { Text(notes).font(Typo.body) }
            }
            let news = detail.allDocuments.filter(\.isNewSinceVisit) + detail.allPhotos.filter(\.isNewSinceVisit)
            if !news.isEmpty {
                Section("Neu seit Ihrem letzten Besuch") {
                    ForEach(news) { file in fileRow(file) }
                }
            }
            if current.areas.appointments {
                let upcoming = detail.appointments.filter { $0.isUpcoming(today: Portal.today()) }.prefix(3)
                Section {
                    if upcoming.isEmpty { Text("Kein Termin geplant.").foregroundStyle(Theme.textSecondary) }
                    ForEach(Array(upcoming)) { appointment in
                        DetailRow(appointment.title, subtitle: appointment.text, symbol: "calendar")
                    }
                } header: {
                    Text("Nächste Termine")
                }
            }
            if let latitude = current.latitude, let longitude = current.longitude {
                Section("Lage") {
                    let coordinate = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
                    Map(initialPosition: .region(MKCoordinateRegion(center: coordinate, latitudinalMeters: 600, longitudinalMeters: 600))) {
                        Marker(current.title, coordinate: coordinate)
                    }
                    .frame(height: 200)
                    .listRowInsets(EdgeInsets())
                    .accessibilityLabel("Karte der Baustelle")
                    .onTapGesture { openRoute() }
                }
            }
        }
    }

    // MARK: Pläne und Dokumente

    @ViewBuilder private var documents: some View {
        let files = (detail?.allDocuments ?? []).filter { Portal.matches($0, query) }
        let groups = Portal.groupFiles(files)
        if groups.isEmpty {
            Section {
                EmptyStateView(symbol: query.isEmpty ? "doc" : "magnifyingglass", title: query.isEmpty ? "Keine Pläne und Dokumente" : "Keine passende Datei",
                               message: query.isEmpty ? "Das Büro hat für diese Baustelle noch nichts freigegeben." : "Bitte passen Sie die Suche an.")
            }
        }
        ForEach(groups) { group in
            Section(group.name) {
                ForEach(group.files) { file in fileRow(file) }
            }
        }
    }

    private func fileRow(_ file: PortalFile) -> some View {
        Button { Task { await open(file) } } label: {
            HStack(spacing: Space.m) {
                Image(systemName: file.isPhoto ? "photo" : file.isPDF ? "doc.richtext" : "doc")
                    .font(.title3)
                    .foregroundStyle(Theme.accent)
                    .frame(width: 32)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: Space.xxs) {
                    Text(file.name).font(Typo.body).foregroundStyle(Theme.textPrimary).lineLimit(2)
                    Text(fileSubtitle(file)).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                }
                Spacer(minLength: 0)
                if opening == file.id {
                    ProgressView()
                } else if file.isNewSinceVisit {
                    Text("Neu").font(Typo.labelStrong).foregroundStyle(Theme.accent)
                        .padding(.horizontal, Space.s).padding(.vertical, Space.xxs)
                        .background(Theme.accentSoft, in: Capsule())
                }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityHint("Öffnet die Vorschau. Dort lässt sich die Datei teilen oder sichern.")
    }

    // MARK: Fotos

    @ViewBuilder private var photos: some View {
        let list = detail?.allPhotos ?? []
        Section {
            if list.isEmpty {
                EmptyStateView(symbol: "photo.on.rectangle", title: "Noch keine Fotos",
                               message: current.areas.upload ? "Über „Hochladen“ senden Sie Fotos an das Büro." : "Für diese Baustelle sind keine Fotos freigegeben.")
            } else {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 104), spacing: Space.s)], spacing: Space.s) {
                    ForEach(Array(list.enumerated()), id: \.element.id) { index, photo in
                        Button { gallery = GalleryStart(index: index) } label: {
                            PortalThumbnail(site: current.id, file: photo)
                                .overlay(alignment: .topTrailing) {
                                    if photo.isNewSinceVisit {
                                        Circle().fill(Theme.accent).frame(width: 10, height: 10).padding(Space.xs).accessibilityLabel("Neu")
                                    }
                                }
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.vertical, Space.xs)
            }
        } footer: {
            if !list.isEmpty { Text("Tippen öffnet die Galerie.") }
        }
    }

    // MARK: Termine

    @ViewBuilder private var appointments: some View {
        let list = detail?.appointments ?? []
        let today = Portal.today()
        if list.isEmpty {
            Section { EmptyStateView(symbol: "calendar", title: "Keine Termine", message: "Das Büro hat noch keine Termine eingetragen.") }
        } else {
            let days = Dictionary(grouping: list, by: \.date)
            ForEach(days.keys.sorted(), id: \.self) { day in
                Section(Portal.agendaDay(day, today: today)) {
                    ForEach(days[day] ?? []) { appointment in
                        VStack(alignment: .leading, spacing: Space.xxs) {
                            Text(appointment.title).font(Typo.bodyStrong)
                            Text(Portal.appointmentTime(appointment)).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                            if let note = appointment.note { Text(note).font(Typo.subhead) }
                        }
                        .opacity(appointment.isUpcoming(today: today) ? 1 : 0.55)
                    }
                }
            }
            Section {
                Button { Task { await openCalendar() } } label: { Label("In den Kalender übernehmen", systemImage: "calendar.badge.plus") }
                    .accessibilityIdentifier("portalCalendar")
            } footer: {
                Text("Öffnet die Termine als Kalenderdatei.")
            }
        }
    }

    // MARK: Nachrichten

    @ViewBuilder private var messages: some View {
        let list = detail?.messages ?? []
        Section {
            if list.isEmpty {
                Text("Noch keine Nachrichten. Schreiben Sie dem Büro, zum Beispiel: fertig, Behinderung oder Rückfrage.")
                    .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            }
            ForEach(list) { item in
                PortalBubble(message: item)
                    .listRowSeparator(.hidden)
                    .listRowBackground(Color.clear)
            }
        }
    }

    private var composer: some View {
        HStack(alignment: .bottom, spacing: Space.s) {
            TextField("Nachricht an das Büro", text: $message, axis: .vertical)
                .lineLimit(1...5)
                .padding(.horizontal, Space.m)
                .padding(.vertical, Space.s)
                .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.l, style: .continuous))
                .accessibilityIdentifier("portalMessageField")
            Button { Task { await send() } } label: {
                Image(systemName: "arrow.up.circle.fill").font(.system(size: 34)).accessibilityLabel("Senden")
            }
            .disabled(message.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || sending)
            .accessibilityIdentifier("portalSend")
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.s)
        .background(.bar)
    }

    private func fileSubtitle(_ file: PortalFile) -> String {
        let size = ByteCountFormatter.string(fromByteCount: file.sizeBytes, countStyle: .file)
        return [file.own ? "Von Ihnen hochgeladen" : nil, size, file.createdAt.formatted(date: .numeric, time: .omitted)].compactMap { $0 }.joined(separator: ", ")
    }

    // MARK: Aktionen

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            detail = try await client.portalSite(site.id)
            errorText = nil
            if !tabs.contains(tab) { tab = .overview }
        } catch {
            errorText = error.status == 404 ? "Diese Baustelle ist nicht (mehr) für Sie freigegeben." : error.message
        }
    }

    private func open(_ file: PortalFile) async {
        if file.isPhoto, let index = detail?.allPhotos.firstIndex(where: { $0.id == file.id }) {
            gallery = GalleryStart(index: index)
            return
        }
        guard let client = model.active?.client else { return }
        opening = file.id
        defer { opening = nil }
        do throws(APIError) {
            let data = try await client.portalFile(site: current.id, file: file.id)
            previewURL = PortalFiles.store(data, name: file.name)
        } catch {
            errorText = error.message
        }
    }

    private func openCalendar() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            let data = try await client.portalCalendar(site: current.id)
            previewURL = PortalFiles.store(data, name: "\(current.title).ics")
        } catch {
            errorText = error.message
        }
    }

    private func openRoute() {
        if let latitude = current.latitude, let longitude = current.longitude {
            let item = MKMapItem(placemark: MKPlacemark(coordinate: CLLocationCoordinate2D(latitude: latitude, longitude: longitude)))
            item.name = current.title
            item.openInMaps(launchOptions: [MKLaunchOptionsDirectionsModeKey: MKLaunchOptionsDirectionsModeDriving])
        } else if let url = URL(string: "maps://?daddr=\(current.address.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? "")") {
            UIApplication.shared.open(url)
        }
    }

    private func uploadPicked(_ items: [PhotosPickerItem]) async {
        var files: [(Data, String, String, String)] = []
        for (index, item) in items.enumerated() {
            guard let data = try? await item.loadTransferable(type: Data.self), UIImage(data: data) != nil else { continue }
            // Bis zu 20 Fotos: einzeln verkleinern (3000 px, JPEG) statt in voller Größe zu dekodieren und zu kodieren.
            let jpeg = await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value
            files.append((jpeg, "Foto \(index + 1).jpg", "image/jpeg", "photo"))
        }
        pickerItems = []
        await upload(files)
    }

    private func uploadDocuments(_ urls: [URL]) async {
        var files: [(Data, String, String, String)] = []
        for url in urls {
            let access = url.startAccessingSecurityScopedResource()
            defer { if access { url.stopAccessingSecurityScopedResource() } }
            guard let data = try? Data(contentsOf: url) else { continue }
            let type = UTType(filenameExtension: url.pathExtension)?.preferredMIMEType ?? "application/octet-stream"
            let kind = type.hasPrefix("image/") && type != "image/heic" ? "photo" : "document"
            files.append((data, url.lastPathComponent, type, kind))
        }
        await upload(files)
    }

    private func upload(_ files: [(Data, String, String, String)]) async {
        guard let client = model.active?.client, !files.isEmpty else { return }
        progress = (0, files.count)
        var failed: [String] = []
        for (index, (data, name, type, kind)) in files.enumerated() {
            do throws(APIError) {
                _ = try await client.portalUpload(site: current.id, data: data, name: name, contentType: type, kind: kind)
            } catch {
                failed.append("\(name): \(error.message)")
            }
            progress = (index + 1, files.count)
        }
        progress = nil
        let done = files.count - failed.count
        if done > 0 { toast = .success(done == 1 ? "Hochgeladen. Das Büro wird benachrichtigt." : "\(done) Dateien hochgeladen. Das Büro wird benachrichtigt.") }
        errorText = failed.isEmpty ? nil : failed.joined(separator: "\n")
        await load()
    }

    private func send() async {
        guard let client = model.active?.client else { return }
        sending = true
        do throws(APIError) {
            _ = try await client.portalMessage(site: current.id, text: message)
            message = ""
            toast = .success("Nachricht gesendet. Das Büro wird benachrichtigt.")
            await load()
        } catch {
            errorText = error.message
        }
        sending = false
    }
}

/// Nachricht als Sprechblase: eigene rechts, Büro links; Zeitstempel und bei eigenen der Lesestatus.
struct PortalBubble: View {
    let message: PortalMessage

    private var own: Bool { !message.fromOffice }

    var body: some View {
        HStack {
            if own { Spacer(minLength: Space.xxl) }
            VStack(alignment: own ? .trailing : .leading, spacing: Space.xxs) {
                if !own { Text("\(message.authorName), Büro").font(Typo.labelStrong).foregroundStyle(Theme.textSecondary) }
                Text(message.text).font(Typo.body).foregroundStyle(Theme.textPrimary).multilineTextAlignment(.leading)
                HStack(spacing: Space.xs) {
                    Text(message.createdAt.formatted(date: Calendar.current.isDateInToday(message.createdAt) ? .omitted : .numeric, time: .shortened))
                    if own {
                        Image(systemName: message.readAt == nil ? "checkmark" : "checkmark.circle.fill").accessibilityHidden(true)
                        Text(message.status)
                    }
                }
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
            }
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.s)
            .background(own ? Theme.accentSoft : Theme.surface, in: RoundedRectangle(cornerRadius: Radius.l, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: Radius.l, style: .continuous).stroke(Theme.separator, lineWidth: own ? 0 : 0.5))
            if !own { Spacer(minLength: Space.xxl) }
        }
        .accessibilityElement(children: .combine)
    }
}

/// Galerie im Vollbild: Wischen blättert, Teilen über das System.
struct PortalGallery: View {
    let site: UUID
    let photos: [PortalFile]
    @Environment(\.dismiss) private var dismiss
    @State private var index: Int
    @State private var shareItem: URL?

    init(site: UUID, photos: [PortalFile], start: Int) {
        self.site = site
        self.photos = photos
        _index = State(initialValue: start)
    }

    var body: some View {
        NavigationStack {
            TabView(selection: $index) {
                ForEach(Array(photos.enumerated()), id: \.element.id) { offset, photo in
                    PortalPhotoPage(site: site, file: photo).tag(offset)
                }
            }
            .tabViewStyle(.page(indexDisplayMode: photos.count > 1 && photos.count <= 20 ? .always : .never))
            .background(Color.black.ignoresSafeArea())
            .navigationTitle(photos.isEmpty ? "Fotos" : "\(index + 1) von \(photos.count)")
            .navigationBarTitleDisplayMode(.inline)
            .toolbarBackground(.visible, for: .navigationBar)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Schließen") { dismiss() } }
                ToolbarItem(placement: .primaryAction) {
                    Button { Task { await share() } } label: { Image(systemName: "square.and.arrow.up").accessibilityLabel("Teilen") }
                }
            }
            .safeAreaInset(edge: .bottom) {
                if photos.indices.contains(index), let caption = photos[index].caption {
                    Text(caption).font(Typo.subhead).foregroundStyle(.white).padding(Space.m)
                }
            }
            .sheet(item: Binding(get: { shareItem.map(ShareURL.init) }, set: { shareItem = $0?.url })) { item in
                ActivitySheet(items: [item.url])
            }
        }
    }

    struct ShareURL: Identifiable {
        let url: URL
        var id: URL { url }
    }

    @Environment(AppModel.self) private var model

    private func share() async {
        guard photos.indices.contains(index), let client = model.active?.client else { return }
        let photo = photos[index]
        if let data = try? await client.portalFile(site: site, file: photo.id) { shareItem = PortalFiles.store(data, name: photo.name) }
    }
}

/// Ein Foto der Galerie (Anzeigegröße), mit Zoom per Doppeltippen.
struct PortalPhotoPage: View {
    let site: UUID
    let file: PortalFile
    @Environment(AppModel.self) private var model
    @State private var image: UIImage?
    @State private var zoomed = false

    var body: some View {
        ZStack {
            if let image {
                Image(uiImage: image).resizable().scaledToFit()
                    .scaleEffect(zoomed ? 2 : 1)
                    .onTapGesture(count: 2) { withAnimation { zoomed.toggle() } }
                    .accessibilityLabel(file.caption ?? file.name)
            } else {
                ProgressView().tint(.white)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .task(id: file.id) {
            guard let client = model.active?.client else { return }
            if let data = try? await client.portalFile(site: site, file: file.id, variant: file.hasPreview ? "display" : nil) {
                image = UIImage(data: data)
            }
        }
    }
}

/// Vorschaubild eines Fotos (über die angemeldete Sitzung geladen).
struct PortalThumbnail: View {
    let site: UUID
    let file: PortalFile
    @Environment(AppModel.self) private var model
    @State private var image: UIImage?

    var body: some View {
        ZStack {
            Theme.fill
            if let image {
                Image(uiImage: image).resizable().scaledToFill()
            } else {
                Image(systemName: "photo").foregroundStyle(Theme.textTertiary)
            }
        }
        .frame(minWidth: 104, minHeight: 104)
        .aspectRatio(1, contentMode: .fit)
        .clipShape(RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
        .accessibilityLabel(file.caption ?? file.name)
        .task(id: file.id) {
            guard let client = model.active?.client else { return }
            if let data = try? await client.portalFile(site: site, file: file.id, variant: file.hasPreview ? "thumb" : nil) {
                image = UIImage(data: data)
            }
        }
    }
}

/// Kamera des Geräts für ein einzelnes Foto.
struct PortalCamera: UIViewControllerRepresentable {
    let done: @MainActor (UIImage?) -> Void

    func makeUIViewController(context: Context) -> UIImagePickerController {
        let picker = UIImagePickerController()
        picker.sourceType = UIImagePickerController.isSourceTypeAvailable(.camera) ? .camera : .photoLibrary
        picker.delegate = context.coordinator
        return picker
    }

    func updateUIViewController(_ uiViewController: UIImagePickerController, context: Context) {}

    func makeCoordinator() -> Coordinator { Coordinator(done: done) }

    /// Die Kamera ruft auf dem Hauptthread zurück.
    final class Coordinator: NSObject, UIImagePickerControllerDelegate, UINavigationControllerDelegate, @unchecked Sendable {
        private let done: @MainActor (UIImage?) -> Void

        init(done: @escaping @MainActor (UIImage?) -> Void) {
            self.done = done
        }

        nonisolated func imagePickerController(_ picker: UIImagePickerController,
                                               didFinishPickingMediaWithInfo info: [UIImagePickerController.InfoKey: Any]) {
            let image = info[.originalImage] as? UIImage
            MainActor.assumeIsolated { self.done(image) }
        }

        nonisolated func imagePickerControllerDidCancel(_ picker: UIImagePickerController) {
            MainActor.assumeIsolated { self.done(nil) }
        }
    }
}
