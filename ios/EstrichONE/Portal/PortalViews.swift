import EstrichCore
import MapKit
import PhotosUI
import SwiftUI
import UIKit
import UniformTypeIdentifiers

/// Subunternehmerportal in der App (docs/subunternehmerportal.md): Für ein Portalkonto ersetzt es die Reiter. Nur freigegebene
/// Baustellen mit Karte, Ansprechpartnern, Hinweisen, Terminen, Plänen und Dokumenten, dazu Foto-Upload und Rückmeldung.
/// Alles wird online geladen; Freigabe, Zeitraum und Bereiche prüft der Server bei jeder Anfrage.
struct PortalRootView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var path: [PortalSite] = []
    @State private var profile: PortalProfile?
    @State private var sites: [PortalSite] = []
    @State private var loading = true
    @State private var errorText: String?
    @State private var confirmSignOut = false

    var body: some View {
        NavigationStack(path: $path) {
            List {
                if let profile {
                    Section {
                        DetailRow(profile.subcontractorName, subtitle: "Subunternehmerportal von \(profile.companyName)", symbol: "person.badge.key")
                    }
                }
                Section {
                    if loading && sites.isEmpty {
                        ProgressView().frame(maxWidth: .infinity)
                    } else if sites.isEmpty {
                        EmptyStateView(symbol: "building.2", title: "Keine Baustelle freigegeben",
                                       message: "Zurzeit ist keine Baustelle für Sie freigegeben. Bei Fragen wenden Sie sich an Ihren Ansprechpartner im Büro.")
                    }
                    ForEach(sites) { site in
                        NavigationLink(value: site) {
                            DetailRow(site.heading, subtitle: subtitle(site), symbol: "building.2")
                        }
                        .accessibilityIdentifier("portalSite")
                    }
                } header: {
                    Text("Meine Baustellen")
                }
                if let errorText {
                    Section { StatusMessage(kind: .error, text: errorText) }
                }
            }
            .listStyle(.insetGrouped)
            .navigationTitle("Meine Baustellen")
            .navigationDestination(for: PortalSite.self) { site in PortalSiteView(site: site) }
            .toolbar {
                ToolbarItem(placement: .topBarTrailing) {
                    Menu {
                        if let name = model.active?.user.displayName { Text(name) }
                        Button { Task { await load() } } label: { Label("Aktualisieren", systemImage: "arrow.clockwise") }
                        Button(role: .destructive) { confirmSignOut = true } label: {
                            Label("Abmelden", systemImage: "rectangle.portrait.and.arrow.right")
                        }
                    } label: {
                        Image(systemName: "person.crop.circle")
                            .accessibilityLabel("Konto")
                    }
                    .accessibilityIdentifier("portalAccountMenu")
                }
            }
            .refreshable { await load() }
            .task { await load() }
            .confirmationDialog("Abmelden?", isPresented: $confirmSignOut, titleVisibility: .visible) {
                Button("Abmelden", role: .destructive) { Task { await model.signOut() } }
            } message: {
                Text("Abmelden beendet die Sitzung auf diesem Gerät.")
            }
        }
    }

    private func subtitle(_ site: PortalSite) -> String {
        var lines = [site.address.isEmpty ? "Adresse folgt" : site.address, "Freigabe: \(site.period)"]
        if let next = site.nextAppointment { lines.append("Nächster Termin: \(next.text), \(next.title)") }
        return lines.joined(separator: "\n")
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            profile = try await client.portalProfile()
            sites = try await client.portalSites()
            errorText = nil
            // Screenshot-Modus: gleich die erste Baustelle zeigen.
            if shotScene == "portal-baustelle", path.isEmpty, let first = sites.first { path = [first] }
        } catch {
            errorText = error.message
        }
        loading = false
    }
}

/// Eine freigegebene Baustelle.
struct PortalSiteView: View {
    let site: PortalSite
    @Environment(AppModel.self) private var model
    @State private var detail: PortalSiteDetail?
    @State private var errorText: String?
    @State private var previewURL: URL?
    @State private var pickerItems: [PhotosPickerItem] = []
    @State private var showCamera = false
    @State private var showDocumentPicker = false
    @State private var uploading = false
    @State private var toast: BannerMessage?
    @State private var message = ""
    @State private var sending = false

    private var current: PortalSite { detail?.site ?? site }

    var body: some View {
        List {
            overview
            if let detail {
                if current.areas.info, detail.info != nil || detail.siteNotes != nil {
                    Section("Infos und Hinweise") {
                        if let info = detail.info { Text(info).font(Typo.body) }
                        if let notes = detail.siteNotes {
                            VStack(alignment: .leading, spacing: Space.xs) {
                                Text("Hinweise und Zugang").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                                Text(notes).font(Typo.body)
                            }
                        }
                    }
                }
                if current.areas.appointments {
                    Section("Termine") {
                        if detail.appointments.isEmpty { Text("Noch keine Termine eingetragen.").foregroundStyle(Theme.textSecondary) }
                        ForEach(detail.appointments) { appointment in
                            DetailRow(appointment.title, subtitle: [appointment.text, appointment.note].compactMap { $0 }.joined(separator: "\n"),
                                      symbol: "calendar", tint: appointment.isUpcoming(today: Portal.today()) ? Theme.accent : Theme.textTertiary)
                        }
                    }
                }
                if current.areas.plans { files("Pläne", detail.plans, empty: "Keine Pläne vorhanden.") }
                if current.areas.documents { files("Dokumente", detail.documents, empty: "Keine Dokumente freigegeben.") }
                if current.areas.photos, !detail.photos.isEmpty { photos("Fotos", detail.photos) }
                if current.areas.upload || !detail.uploads.isEmpty { uploads(detail.uploads) }
                if current.areas.messages { messages(detail.messages) }
            } else if errorText == nil {
                Section { ProgressView().frame(maxWidth: .infinity) }
            }
            if let errorText {
                Section { StatusMessage(kind: .error, text: errorText) }
            }
        }
        .listStyle(.insetGrouped)
        .navigationTitle(current.heading)
        .navigationBarTitleDisplayMode(.inline)
        .refreshable { await load() }
        .task { await load() }
        .quickLookPreview($previewURL)
        .onChange(of: pickerItems) { _, items in
            guard !items.isEmpty else { return }
            Task { await uploadPicked(items) }
        }
        .sheet(isPresented: $showCamera) {
            PortalCamera { image in
                showCamera = false
                if let image, let data = image.jpegData(compressionQuality: 0.85) {
                    Task { await upload([(data, "Foto.jpg", "image/jpeg", "photo")]) }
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

    // MARK: Abschnitte

    @ViewBuilder private var overview: some View {
        Section {
            if let latitude = current.latitude, let longitude = current.longitude {
                let coordinate = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
                Map(initialPosition: .region(MKCoordinateRegion(center: coordinate, latitudinalMeters: 600, longitudinalMeters: 600))) {
                    Marker(current.title, coordinate: coordinate)
                }
                .frame(height: 200)
                .listRowInsets(EdgeInsets())
                .accessibilityLabel("Karte der Baustelle")
            }
            DetailRow(current.address.isEmpty ? "Adresse folgt" : current.address, subtitle: "Freigabe: \(current.period)", symbol: "mappin.and.ellipse") {
                if current.latitude != nil || !current.address.isEmpty {
                    Button { openRoute() } label: { Image(systemName: "car.fill").accessibilityLabel("Route") }
                        .buttonStyle(.borderless)
                }
            }
            if let detail {
                ForEach(detail.contacts, id: \.self) { contact in
                    DetailRow(contact.name, subtitle: contact.role, symbol: "person") {
                        if let phone = contact.phone, let url = URL(string: "tel:\(phone.filter { !$0.isWhitespace })") {
                            Link(destination: url) { Image(systemName: "phone.fill").accessibilityLabel("Anrufen") }
                                .buttonStyle(.borderless)
                        }
                    }
                }
            }
        } header: {
            Text("Baustelle")
        }
        if current.areas.upload {
            Section {
                HStack(spacing: Space.s) {
                    Button { showCamera = true } label: { Label("Foto aufnehmen", systemImage: "camera") }
                        .estrichButton(.primary)
                        .disabled(uploading || !UIImagePickerController.isSourceTypeAvailable(.camera))
                    PhotosPicker(selection: $pickerItems, maxSelectionCount: 20, matching: .images) {
                        Label("Fotos", systemImage: "photo.on.rectangle")
                    }
                    .estrichButton(.secondary)
                    .disabled(uploading)
                }
                Button { showDocumentPicker = true } label: { Label("Dokument hochladen", systemImage: "doc.badge.plus") }
                    .disabled(uploading)
                if uploading { ProgressView("Wird hochgeladen …") }
            } footer: {
                Text("Fotos und Dokumente gehen an das Büro und erscheinen in der Bauakte.")
            }
        }
    }

    private func files(_ title: String, _ list: [PortalFile], empty: String) -> some View {
        Section(title) {
            if list.isEmpty { Text(empty).foregroundStyle(Theme.textSecondary) }
            ForEach(list) { file in
                Button { Task { await open(file) } } label: {
                    DetailRow(file.name, subtitle: fileSubtitle(file), symbol: file.contentType == "application/pdf" ? "doc.richtext" : "doc")
                }
                .buttonStyle(.plain)
            }
        }
    }

    private func photos(_ title: String, _ list: [PortalFile]) -> some View {
        Section(title) {
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 96), spacing: Space.s)], spacing: Space.s) {
                ForEach(list) { photo in
                    Button { Task { await open(photo) } } label: {
                        PortalThumbnail(site: current.id, file: photo)
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.vertical, Space.xs)
        }
    }

    private func uploads(_ list: [PortalFile]) -> some View {
        Section("Meine Uploads") {
            if list.isEmpty { Text("Noch nichts hochgeladen.").foregroundStyle(Theme.textSecondary) }
            ForEach(list) { file in
                Button { Task { await open(file) } } label: {
                    DetailRow(file.name, subtitle: fileSubtitle(file), symbol: file.isPhoto ? "camera" : "doc")
                }
                .buttonStyle(.plain)
            }
        }
    }

    private func messages(_ list: [PortalMessage]) -> some View {
        Section {
            ForEach(list.reversed()) { item in
                VStack(alignment: .leading, spacing: Space.xs) {
                    Text(item.fromOffice ? "\(item.authorName) (Büro)" : item.authorName).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    Text(item.text).font(Typo.body)
                    Text(item.createdAt.formatted(date: .abbreviated, time: .shortened)).font(Typo.meta).foregroundStyle(Theme.textTertiary)
                }
            }
            TextField("Rückmeldung an das Büro", text: $message, axis: .vertical)
                .lineLimit(2...6)
                .accessibilityIdentifier("portalMessageField")
            Button { Task { await send() } } label: { Label("Senden", systemImage: "paperplane") }
                .disabled(message.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || sending)
        } header: {
            Text("Nachrichten")
        } footer: {
            Text("Zum Beispiel: fertig, Behinderung, Rückfrage. Das Büro wird benachrichtigt.")
        }
    }

    private func fileSubtitle(_ file: PortalFile) -> String {
        let size = ByteCountFormatter.string(fromByteCount: file.sizeBytes, countStyle: .file)
        return [file.folder, "\(size), \(file.createdAt.formatted(date: .numeric, time: .omitted))"].compactMap { $0 }.joined(separator: "\n")
    }

    // MARK: Aktionen

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            detail = try await client.portalSite(site.id)
            errorText = nil
        } catch {
            errorText = error.status == 404 ? "Diese Baustelle ist nicht (mehr) für Sie freigegeben." : error.message
        }
    }

    private func open(_ file: PortalFile) async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            let data = try await client.portalFile(site: current.id, file: file.id)
            let folder = FileManager.default.temporaryDirectory.appending(path: "Portal", directoryHint: .isDirectory)
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: file.name.replacingOccurrences(of: "/", with: "_"))
            try? data.write(to: url, options: .atomic)
            previewURL = url
        } catch {
            errorText = error.message
        }
    }

    private func openRoute() {
        let item: MKMapItem
        if let latitude = current.latitude, let longitude = current.longitude {
            item = MKMapItem(placemark: MKPlacemark(coordinate: CLLocationCoordinate2D(latitude: latitude, longitude: longitude)))
        } else if let url = URL(string: "maps://?daddr=\(current.address.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? "")") {
            UIApplication.shared.open(url)
            return
        } else {
            return
        }
        item.name = current.title
        item.openInMaps(launchOptions: [MKLaunchOptionsDirectionsModeKey: MKLaunchOptionsDirectionsModeDriving])
    }

    private func uploadPicked(_ items: [PhotosPickerItem]) async {
        var files: [(Data, String, String, String)] = []
        for (index, item) in items.enumerated() {
            guard let data = try? await item.loadTransferable(type: Data.self), let image = UIImage(data: data),
                  let jpeg = image.jpegData(compressionQuality: 0.85) else { continue }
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
            files.append((data, url.lastPathComponent, type, "document"))
        }
        await upload(files)
    }

    private func upload(_ files: [(Data, String, String, String)]) async {
        guard let client = model.active?.client, !files.isEmpty else { return }
        uploading = true
        var failed: [String] = []
        for (data, name, type, kind) in files {
            do throws(APIError) {
                _ = try await client.portalUpload(site: current.id, data: data, name: name, contentType: type, kind: kind)
            } catch {
                failed.append("\(name): \(error.message)")
            }
        }
        uploading = false
        let done = files.count - failed.count
        if done > 0 { toast = .success(done == 1 ? "Hochgeladen. Das Büro wird benachrichtigt." : "\(done) Dateien hochgeladen.") }
        errorText = failed.isEmpty ? nil : failed.joined(separator: "\n")
        await load()
    }

    private func send() async {
        guard let client = model.active?.client else { return }
        sending = true
        do throws(APIError) {
            _ = try await client.portalMessage(site: current.id, text: message)
            message = ""
            toast = .success("Nachricht gesendet")
            await load()
        } catch {
            errorText = error.message
        }
        sending = false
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
        .frame(width: 96, height: 96)
        .clipShape(RoundedRectangle(cornerRadius: 8))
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
