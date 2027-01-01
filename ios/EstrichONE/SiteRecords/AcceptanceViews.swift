import EstrichCore
import SwiftUI

/// Abnahmeprotokoll erfassen (VOB/B § 12) in zwei Schritten: zuerst die Angaben (Ergebnis, Teilnehmer, Leistung, Mängel
/// mit Frist, Fotos, Notizen), dann die Zusammenfassung, die auch der Kunde sieht und in der beide Seiten unterschreiben
/// (`AcceptanceReviewView`). Funktioniert offline; die Übertragung übernimmt die Synchronisation. Die Eingaben samt
/// Unterschriften werden laufend als Entwurf gesichert. Fehlt die Unterschrift des Auftraggebers, kann er später über
/// einen Freigabelink zustimmen.
struct NewAcceptanceView: View {
    let bauakte: Bauakte
    var customerName: String?
    let onDone: () -> Void

    @Environment(AppModel.self) private var model
    @State private var clientName = ""
    @State private var contractorName = ""
    @State private var location = ""
    @State private var scope = ""
    @State private var result: AcceptanceResult?
    @State private var defects: [AcceptanceDefect] = []
    @State private var notes = ""
    @State private var photoIds: [UUID] = []
    @State private var capturing = false
    @State private var captureStarted = Date.now
    @State private var clientSignature: Data?
    @State private var contractorSignature: Data?
    @State private var signing: Side?
    @State private var error: String?
    @State private var saving = false
    @State private var prefilled = false
    @State private var started = false
    @State private var reviewing = false
    @State private var keeper = DraftKeeper<AcceptanceDraft>(kind: DraftKind.acceptance)
    @State private var restoredAt: Date?
    @Environment(\.shotScene) private var shotScene

    private var input: NewAcceptance {
        NewAcceptance(location: location, clientName: clientName, contractorName: contractorName, scope: scope, result: result,
                      notes: notes, photoFileIds: photoIds, defects: defects,
                      clientSignature: clientSignature, contractorSignature: contractorSignature)
    }

    private var draft: AcceptanceDraft {
        AcceptanceDraft(clientName: clientName, contractorName: contractorName, location: location, scope: scope, result: result?.rawValue,
                        notes: notes, defects: defects.map { .init(title: $0.title, dueDate: $0.dueDate) }, photoIds: photoIds,
                        clientSignature: clientSignature, contractorSignature: contractorSignature)
    }

    private enum Side: String, Identifiable {
        case client, contractor
        var id: String { rawValue }
        var title: String { self == .client ? "Unterschrift Auftraggeber" : "Unterschrift Auftragnehmer" }
    }

    var body: some View {
        NavigationStack {
            Form {
                if let error, !reviewing {
                    Section {
                        Label(error, systemImage: "exclamationmark.triangle.fill").foregroundStyle(Theme.danger)
                            .accessibilityIdentifier("acceptanceError")
                    }
                }
                if let restoredAt {
                    DraftRestoredNotice(savedAt: restoredAt) { discardDraft() }
                }
                Section {
                    VStack(alignment: .leading, spacing: Space.xs) {
                        Text(bauakte.title).font(Typo.title).foregroundStyle(Theme.textPrimary)
                        Text([bauakte.number, bauakte.addressLine].compactMap { $0 }.joined(separator: ", "))
                            .font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    }
                    .listRowBackground(Color.clear)
                    .listRowInsets(EdgeInsets(top: Space.s, leading: Space.xs, bottom: Space.s, trailing: Space.xs))
                }
                Section {
                    HStack(spacing: Space.s) {
                        ChoiceButton(title: "Abgenommen", symbol: "checkmark.seal.fill", isSelected: result == .accepted, tone: .success) {
                            result = .accepted
                        }
                        ChoiceButton(title: "Mit Vorbehalt", symbol: "exclamationmark.triangle.fill", isSelected: result == .acceptedWithReservations,
                                     tone: .warning) {
                            result = .acceptedWithReservations
                        }
                        ChoiceButton(title: "Verweigert", symbol: "xmark.octagon.fill", isSelected: result == .refused, tone: .danger) {
                            result = .refused
                        }
                    }
                    .listRowInsets(EdgeInsets(top: Space.s, leading: Space.s, bottom: Space.s, trailing: Space.s))
                    .accessibilityIdentifier("acceptanceResultPicker")
                } header: {
                    Text("Ergebnis")
                } footer: {
                    if result == .acceptedWithReservations || result == .refused {
                        Text("Jeder Eintrag wird als Aufgabe mit Frist angelegt.")
                    }
                }
                // Beschriftung bleibt sichtbar, auch wenn die Felder vorausgefüllt sind.
                Section("Teilnehmer und Ort") {
                    LabeledField("Auftraggeber") {
                        TextField("Name", text: $clientName)
                            .textContentType(.name)
                            .accessibilityIdentifier("acceptanceClientField")
                    }
                    LabeledField("Auftragnehmer") {
                        TextField("Name, Firma", text: $contractorName)
                            .accessibilityIdentifier("acceptanceContractorField")
                    }
                    LabeledField("Ort") {
                        TextField("Adresse der Baustelle", text: $location)
                    }
                }
                Section("Abgenommene Leistung") {
                    TextField("z. B. Zementestrich CT-C25-F4, EG und OG", text: $scope, axis: .vertical)
                        .lineLimit(2...6)
                        .accessibilityIdentifier("acceptanceScopeField")
                }
                defectSection
                Section {
                    Button {
                        captureStarted = .now
                        capturing = true
                    } label: {
                        Label(photoIds.isEmpty ? "Fotos aufnehmen" : "\(photoIds.count) \(photoIds.count == 1 ? "Foto" : "Fotos"), weitere aufnehmen", systemImage: "camera")
                    }
                } header: {
                    Text("Fotos")
                }
                Section("Notizen") {
                    TextField("Absprachen, Restarbeiten, Besonderheiten", text: $notes, axis: .vertical)
                        .lineLimit(3...12)
                        .accessibilityIdentifier("acceptanceNotesField")
                    DictationRow(text: $notes)
                }
                Section {
                    signatureRow(.client, data: clientSignature)
                    signatureRow(.contractor, data: contractorSignature)
                } header: {
                    Text("Unterschriften")
                } footer: {
                    Text("Unterschrieben wird im nächsten Schritt.")
                }
            }
            .pageTitle("Abnahme")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: onDone) }
            }
            .safeAreaInset(edge: .bottom) {
                Button {
                    error = nil
                    reviewing = true
                } label: {
                    ActionLabel("Weiter zur Zusammenfassung", systemImage: "doc.text.magnifyingglass", isBusy: false)
                }
                .primaryActionStyle()
                .accessibilityIdentifier("saveAcceptanceButton")
                .padding(.horizontal, Space.l)
                .padding(.top, Space.m)
                .padding(.bottom, Space.s)
                .background(Theme.surface.ignoresSafeArea(edges: .bottom))
            }
            .fullScreenCover(isPresented: $capturing) {
                CameraView(bauakte: bauakte, allowsChangingBauakte: false, caption: "Abnahme") { _ in
                    capturing = false
                    Task { await collectPhotos() }
                }
            }
            .largeSheet(item: $signing) { side in
                SignatureView(title: side.title) { png in
                    signing = nil
                    if let png {
                        if side == .client { clientSignature = png } else { contractorSignature = png }
                    }
                }
            }
            .fullScreenCover(isPresented: $reviewing) {
                AcceptanceReviewView(review: AcceptanceReview(input, bauakteTitle: bauakte.title, bauakteNumber: bauakte.number),
                                     clientName: $clientName, clientSignature: $clientSignature, contractorSignature: $contractorSignature,
                                     isSaving: saving, error: error, onBack: { reviewing = false }) {
                    Task { await save() }
                }
            }
            .onAppear(perform: prefill)
            .task {
                // Nur beim ersten Erscheinen: Nach der Kamera oder der Zusammenfassung (Vollbild) erscheint das Formular
                // erneut, der Entwurf überschriebe dann die eben aufgenommenen Fotos.
                guard !started else { return }
                started = true
                await restoreDraft()
            }
            .autosavesDraft(keeper, value: draft)
            .keepsScreenAwake()
        }
    }

    /// Unterbrochene Abnahme fortsetzen: Angaben, Mängel, Fotos und schon geleistete Unterschriften.
    private func restoreDraft() async {
        let stored = await keeper.restore(scope: bauakte.id, model: model)
        #if DEBUG
        if let shotScene {
            if shotScene.hasPrefix("abnahme-") {
                // Screenshot-Modus: ausgefülltes Protokoll in der Zusammenfassung.
                result = .acceptedWithReservations
                scope = "Zementestrich CT-C25-F4, 65 mm, Erdgeschoss und Obergeschoss"
                defects = [AcceptanceDefect(title: "Fuge im Bad nacharbeiten", dueDate: CalendarDay.string(Date.now.addingTimeInterval(14 * 86_400)))]
                notes = "Restarbeiten am Türdurchgang Küche bis Freitag."
                reviewing = true
            }
            return
        }
        #endif
        guard let stored, !stored.value.isEmpty else { return }
        let value = stored.value
        clientName = value.clientName
        contractorName = value.contractorName
        location = value.location
        scope = value.scope
        result = value.result.flatMap(AcceptanceResult.init(rawValue:))
        notes = value.notes
        defects = value.defects.map { AcceptanceDefect(title: $0.title, dueDate: $0.dueDate) }
        photoIds = value.photoIds
        clientSignature = value.clientSignature
        contractorSignature = value.contractorSignature
        restoredAt = stored.savedAt
    }

    private func discardDraft() {
        prefilled = false
        prefill()
        scope = ""
        result = nil
        notes = ""
        defects = []
        photoIds = []
        clientSignature = nil
        contractorSignature = nil
        restoredAt = nil
        Task { await keeper.discardRestored() }
    }

    private var defectSection: some View {
        Section {
            ForEach($defects) { $defect in
                VStack(alignment: .leading, spacing: 6) {
                    TextField("Mangel, z. B. Fuge Bad nacharbeiten", text: $defect.title)
                        .accessibilityIdentifier("acceptanceDefectField")
                    DatePicker("Frist", selection: dueDateBinding($defect), displayedComponents: .date)
                        .font(.subheadline)
                }
            }
            .onDelete { defects.remove(atOffsets: $0) }
            Button {
                let due = Calendar.current.date(byAdding: .day, value: 14, to: .now) ?? .now
                defects.append(AcceptanceDefect(title: "", dueDate: CalendarDay.string(due)))
            } label: {
                Label("Mangel hinzufügen", systemImage: "plus")
            }
            .accessibilityIdentifier("addAcceptanceDefectButton")
        } header: {
            Text("Mängel (\(defects.filter { !$0.title.trimmingCharacters(in: .whitespaces).isEmpty }.count))")
        } footer: {
            Text("Jeder Mangel wird als Aufgabe mit Frist in der Bauakte angelegt.")
        }
    }

    private func dueDateBinding(_ defect: Binding<AcceptanceDefect>) -> Binding<Date> {
        Binding {
            defect.wrappedValue.dueDate.flatMap { CalendarDay.date($0) } ?? .now
        } set: { date in
            defect.wrappedValue.dueDate = CalendarDay.string(date)
        }
    }

    private func signatureRow(_ side: Side, data: Data?) -> some View {
        Button { signing = side } label: {
            HStack(spacing: Space.m) {
                IconBadge(symbol: data == nil ? "signature" : "checkmark.seal.fill", tint: data == nil ? Theme.accent : Theme.success,
                          background: (data == nil ? Theme.accent : Theme.success).opacity(0.12))
                VStack(alignment: .leading, spacing: 2) {
                    Text(side == .client ? "Auftraggeber" : "Auftragnehmer").font(Typo.body).foregroundStyle(Theme.textPrimary)
                    Text(data == nil ? "Noch nicht unterschrieben" : "Unterschrieben").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
                Spacer()
                if let data, let image = UIImage(data: data) {
                    Image(uiImage: image).resizable().scaledToFit().frame(height: 38)
                        .padding(4)
                        .background(Color.white, in: RoundedRectangle(cornerRadius: Radius.xs))
                } else {
                    Text("Unterschreiben").font(Typo.subheadStrong).foregroundStyle(Theme.accent)
                }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier(side == .client ? "signClientButton" : "signContractorButton")
    }

    private func prefill() {
        guard !prefilled else { return }
        prefilled = true
        clientName = customerName ?? ""
        contractorName = model.active?.user.displayName ?? ""
        location = bauakte.addressLine ?? ""
    }

    private func collectPhotos() async {
        guard let service = model.active?.service else { return }
        let files = (try? await service.files(of: bauakte.id)) ?? []
        let new = files.filter { $0.isPhoto && ($0.capturedAt ?? .distantPast) >= captureStarted.addingTimeInterval(-1) }.map(\.id)
        photoIds = Array(Set(photoIds + new))
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        saving = true
        defer { saving = false }
        do throws(AcceptanceError) {
            try await service.addAcceptance(input, to: bauakte.id)
            model.active?.sync?.localChangeMade()
            await keeper.finish()
            reviewing = false
            onDone()
        } catch {
            self.error = error.message
        }
    }
}

/// Zeile in der Bauakte: Ergebnis mit Symbol, Stand des Protokolls, Mängel, Datum und Übertragungszustand.
struct AcceptanceRow: View {
    let acceptance: Acceptance

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            IconBadge(symbol: "signature", tint: acceptance.result.tint, background: acceptance.result.soft)
            VStack(alignment: .leading, spacing: 3) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    Text("Abnahme").font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                    AcceptanceResultChip(result: acceptance.result)
                    Spacer(minLength: Space.s)
                    SyncStateBadge(state: acceptance.syncState)
                }
                Text(acceptance.syncState == .synced ? acceptance.state.title : "Wird übertragen")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
                if !acceptance.defectWorkItemIds.isEmpty {
                    let count = acceptance.defectWorkItemIds.count
                    Label("\(count) \(count == 1 ? "Mangel" : "Mängel") mit Frist", systemImage: "exclamationmark.triangle.fill")
                        .labelStyle(TightLabelStyle())
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.warning)
                }
                if let date = acceptance.performedAt {
                    Text(date.formatted(.dateTime.day().month(.abbreviated).year().hour().minute()))
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                }
            }
        }
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .combine)
    }
}

extension AcceptanceResult {
    var tint: Color {
        switch self {
        case .accepted: Theme.success
        case .acceptedWithReservations: Theme.warning
        case .refused: Theme.danger
        }
    }

    var soft: Color {
        switch self {
        case .accepted: Theme.successSoft
        case .acceptedWithReservations: Theme.warningSoft
        case .refused: Theme.dangerSoft
        }
    }
}

struct AcceptanceResultChip: View {
    let result: AcceptanceResult

    var body: some View {
        Chip(text: result.title, tone: result == .accepted ? .success : result == .refused ? .danger : .warning)
    }
}

/// Protokoll ansehen: Angaben, Mängel, Unterschriften, PDF (nach Abschluss) und Freigabelink für den Kunden.
struct AcceptanceDetailView: View {
    let acceptanceId: UUID
    let bauakteId: UUID

    @Environment(AppModel.self) private var model
    @State private var acceptance: Acceptance?
    @State private var defects: [WorkItem] = []
    @State private var pdf: FileItem?
    @State private var previewing: FileItem?
    @State private var email = ""
    @State private var link: AcceptanceLink?
    @State private var linkError: String?
    @State private var requesting = false
    @State private var sharing: SharedFile?
    @State private var mail: MailSheet.Draft?
    @State private var preparing = false
    @State private var shareError: String?
    @State private var bauakteTitle = ""
    @State private var customerEmail: String?

    private struct SharedFile: Identifiable {
        let id = UUID()
        let url: URL
    }

    var body: some View {
        List {
            if let acceptance {
                Section {
                    LabeledContent("Ergebnis") { AcceptanceResultChip(result: acceptance.result) }
                    LabeledContent("Stand", value: acceptance.syncState == .synced ? acceptance.state.title : "Noch nicht übertragen")
                        .accessibilityIdentifier("acceptanceState")
                    if let date = acceptance.performedAt {
                        LabeledContent("Durchgeführt", value: date.shortStamp)
                    }
                    if let location = acceptance.location { LabeledContent("Ort", value: location) }
                }
                Section("Teilnehmer") {
                    LabeledContent("Auftraggeber", value: acceptance.clientName ?? "nicht angegeben")
                    LabeledContent("Auftragnehmer", value: acceptance.contractorName ?? "nicht angegeben")
                }
                if let scope = acceptance.scope {
                    Section("Abgenommene Leistung") { Text(scope.compactText ?? "") }
                }
                if !defects.isEmpty {
                    Section("Mängel") {
                        ForEach(defects) { item in
                            WorkItemRow(item: item, showsBauakte: nil) {}
                        }
                    }
                }
                if let notes = acceptance.notes {
                    Section("Notizen") { Text(notes.compactText ?? "") }
                }
                Section("Unterschriften") {
                    signature("Auftraggeber", acceptance.hasClientSignature)
                    signature("Auftragnehmer", acceptance.hasContractorSignature)
                    if let name = acceptance.customerDecisionName {
                        LabeledContent("Online freigegeben von", value: name)
                    }
                }
                if let pdf {
                    Section {
                        Button { previewing = pdf } label: { Label("Protokoll (PDF) ansehen", systemImage: "doc.richtext") }
                            .accessibilityIdentifier("acceptancePdfButton")
                        Button { Task { await share(pdf) } } label: { Label("Protokoll teilen", systemImage: "square.and.arrow.up") }
                            .disabled(preparing)
                            .accessibilityIdentifier("acceptanceShareButton")
                        if MailSheet.isAvailable {
                            Button { Task { await sendMail(pdf) } } label: {
                                Label(customerEmail == nil ? "Per E-Mail senden" : "Per E-Mail an den Kunden senden", systemImage: "envelope")
                            }
                            .disabled(preparing)
                            .accessibilityIdentifier("acceptanceMailButton")
                        }
                        if let shareError {
                            Label(shareError, systemImage: "exclamationmark.triangle").foregroundStyle(Theme.danger)
                        }
                    } header: {
                        Text("Protokoll als PDF")
                    } footer: {
                        Text("Das PDF liegt auch in den Dokumenten der Bauakte.")
                    }
                } else if acceptance.state != .completed || acceptance.syncState != .synced {
                    Section("Protokoll als PDF") {
                        Text(acceptance.syncState != .synced
                             ? "Das PDF entsteht, sobald das Protokoll übertragen ist. Es liegt bis dahin sicher auf dem Gerät."
                             : "Das PDF entsteht, sobald beide Seiten unterschrieben haben oder der Kunde online freigegeben hat.")
                            .foregroundStyle(Theme.textSecondary)
                    }
                }
                if acceptance.state != .completed, !acceptance.hasClientSignature {
                    customerLinkSection(acceptance)
                }
            } else {
                ProgressView()
            }
        }
        .pageTitle("Abnahmeprotokoll")
        .navigationBarTitleDisplayMode(.inline)
        .filePreview($previewing)
        .largeSheet(item: $sharing) { file in ActivitySheet(items: [file.url]) }
        .largeSheet(item: $mail) { draft in
            MailSheet(draft: draft) { mail = nil }.ignoresSafeArea()
        }
        .task(id: model.active?.sync?.revision) { await reload() }
    }

    /// Kopie des PDF für den Teilen-Dialog (vom Gerät, sonst vom Server geladen).
    private func temporaryCopy(_ file: FileItem) async -> URL? {
        preparing = true
        defer { preparing = false }
        do throws(FilePreview.Failure) {
            shareError = nil
            return try await FilePreview.temporaryCopy(of: file, using: model)
        } catch {
            shareError = "Das PDF konnte nicht geladen werden. Bitte Verbindung prüfen und erneut versuchen."
            return nil
        }
    }

    private func share(_ file: FileItem) async {
        if let url = await temporaryCopy(file) { sharing = SharedFile(url: url) }
    }

    private func sendMail(_ file: FileItem) async {
        guard let url = await temporaryCopy(file), let data = try? Data(contentsOf: url) else { return }
        let title = bauakteTitle.isEmpty ? "Abnahmeprotokoll" : "Abnahmeprotokoll \(bauakteTitle)"
        mail = MailSheet.Draft(recipients: [acceptance?.customerEmail ?? customerEmail].compactMap { $0 }, subject: title,
                               body: "Guten Tag,\n\nanbei erhalten Sie das Abnahmeprotokoll zu Ihrem Bauvorhaben.\n\nMit freundlichen Grüßen",
                               attachment: data, attachmentName: "\(title).pdf", mimeType: "application/pdf")
    }

    private func signature(_ title: String, _ present: Bool) -> some View {
        LabeledContent(title) {
            Label(present ? "Unterschrieben" : "Fehlt", systemImage: present ? "checkmark.seal.fill" : "minus.circle")
                .foregroundStyle(present ? Theme.success : Theme.textSecondary)
        }
    }

    @ViewBuilder
    private func customerLinkSection(_ acceptance: Acceptance) -> some View {
        Section {
            if acceptance.syncState != .synced {
                Text("Der Freigabelink kann erstellt werden, sobald das Protokoll übertragen ist.").foregroundStyle(Theme.textSecondary)
            } else {
                TextField("E-Mail des Kunden (optional)", text: $email)
                    .keyboardType(.emailAddress).textContentType(.emailAddress).textInputAutocapitalization(.never)
                    .accessibilityIdentifier("customerLinkEmailField")
                Button {
                    Task { await requestLink(acceptance.id) }
                } label: {
                    Label(email.isEmpty ? "Freigabelink erstellen" : "Freigabelink per E-Mail senden", systemImage: "link")
                }
                .disabled(requesting)
                .accessibilityIdentifier("customerLinkButton")
                if let link {
                    VStack(alignment: .leading, spacing: 6) {
                        Text(link.emailed ? "Link an \(email) gesendet." : "Link erstellt. Bitte an den Kunden weitergeben.")
                            .font(.subheadline.weight(.semibold))
                        Text(link.url).font(.caption.monospaced()).textSelection(.enabled)
                        Text("Gültig bis \(link.expiresAt.shortStamp)")
                            .font(.caption).foregroundStyle(Theme.textSecondary)
                        if let url = URL(string: link.url) {
                            ShareLink(item: url) { Label("Teilen", systemImage: "square.and.arrow.up") }
                        }
                    }
                    .accessibilityIdentifier("customerLinkResult")
                }
                if let linkError {
                    Label(linkError, systemImage: "exclamationmark.triangle").foregroundStyle(Theme.danger)
                }
            }
        } header: {
            Text("Freigabe durch den Kunden")
        } footer: {
            Text("Der Link ist befristet und ohne Anmeldung nutzbar.")
        }
    }

    private func reload() async {
        guard let service = model.active?.service else { return }
        acceptance = try? await service.acceptance(acceptanceId)
        let items = (try? await service.workItems(of: bauakteId)) ?? []
        defects = items.filter { acceptance?.defectWorkItemIds.contains($0.id) == true }
        if let pdfId = acceptance?.pdfFileId {
            pdf = ((try? await service.files(of: bauakteId)) ?? []).first { $0.id == pdfId }
        }
        if let bauakte = try? await service.bauakte(bauakteId) {
            bauakteTitle = bauakte.title
            if let customerId = bauakte.customerId { customerEmail = (try? await service.contact(customerId))?.email }
        }
    }

    private func requestLink(_ id: UUID) async {
        guard let client = model.active?.client else { return }
        requesting = true
        defer { requesting = false }
        do throws(APIError) {
            link = try await client.customerLink(for: id, email: email)
            linkError = nil
            await model.active?.sync?.run()
        } catch {
            linkError = error.message
        }
    }
}
