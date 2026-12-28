import EstrichCore
import SwiftUI

/// Abschnitt der Bauakte, der über „Bearbeiten“ allein geändert wird (statt der gesamten Basisdaten).
enum BauakteSection: String, Identifiable, CaseIterable {
    /// Wichtigste Angaben (vom Büro festgelegte Felder).
    case keyFacts
    /// Baustellenbedingungen mit Fotos zum Mischplatz.
    case conditions
    /// Hinweise und Zugang.
    case siteNotes
    /// Bemerkungen.
    case remarks

    var id: String { rawValue }

    var title: String {
        switch self {
        case .keyFacts: "Wichtigste Angaben"
        case .conditions: "Baustellenbedingungen"
        case .siteNotes: "Hinweise und Zugang"
        case .remarks: "Bemerkungen"
        }
    }

    /// Titel des Fensters: auf dem iPhone kurz, damit er zwischen „Abbrechen“ und „Sichern“ ganz lesbar bleibt.
    @MainActor var barTitle: String { self == .conditions && !BauakteAction.isPad ? "Bedingungen" : title }

    /// Freitexte genügt die halbe Höhe; Felder brauchen Platz.
    var isText: Bool { self == .siteNotes || self == .remarks }
}

/// Nur einen Abschnitt der Bauakte bearbeiten (Tippen auf „Bearbeiten“ am Abschnitt): dieselben großen Eingaben wie in
/// „Basisdaten erfassen“, Abbrechen und Sichern oben. Übernommen werden nur die Felder dieses Abschnitts; gespeichert wird
/// über den Abgleich (offline möglich, Konflikte wie bei den Basisdaten).
struct BasicsSectionEditView: View {
    let bauakte: Bauakte
    let section: BauakteSection
    let schema: FormSchema?
    var lists = ValueLists([])
    /// Bestätigung („Bemerkungen gespeichert“) bzw. `nil`, wenn nichts geändert oder abgebrochen.
    let onDone: (String?) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var values: [String: JSONValue] = [:]
    @State private var text = ""
    @State private var loaded = false
    @State private var saving = false
    @State private var error: String?
    @State private var confirmsCancel = false
    @State private var capturingFor: FormSchema.Field?
    @State private var captureStarted = Date.now

    private var guide: BasicsGuide? { schema.map { BasicsGuide(schema: $0) } }

    /// Felder dieses Abschnitts (Freitexte: keine).
    private var fields: [FormSchema.Field] {
        guard let schema, let guide else { return [] }
        switch section {
        case .keyFacts:
            // Felder „nur bei Ja“ stehen direkt bei ihrer Frage (Fußbodenheizung, Art der Fußbodenheizung).
            let keys = Set(schema.keyFields.map(\.key))
            return schema.keyFields.flatMap { field in
                [field] + schema.fields.filter { $0.showIf == field.key && !keys.contains($0.key) }
            }
        case .conditions: return guide.fields(.conditions)
        case .siteNotes, .remarks: return []
        }
    }

    private var baseText: String {
        section == .siteNotes ? (bauakte.siteNotesAndAccess ?? "") : (bauakte.description ?? "")
    }

    private var hasChanges: Bool {
        if section.isText { return FreeText.clean(text) != FreeText.clean(baseText) }
        return BasicsDraft.normalized(merged(into: bauakte.projectData)) != BasicsDraft.normalized(bauakte.projectData)
    }

    var body: some View {
        NavigationStack {
            Group {
                if BauakteAction.isPad {
                    GeometryReader { proxy in
                        if proxy.size.width >= PadEditor.minWidth { padContent } else { form }
                    }
                } else {
                    form
                }
            }
            .errorBanner($error, identifier: "sectionEditError")
            .navigationTitle(section.title)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                // Titel ganz lesbar: bei Bedarf etwas kleiner statt abgeschnitten.
                ToolbarItem(placement: .principal) {
                    Text(section.barTitle)
                        .font(Typo.headline)
                        .lineLimit(1)
                        .minimumScaleFactor(0.7)
                        .accessibilityAddTraits(.isHeader)
                }
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { if hasChanges { confirmsCancel = true } else { onDone(nil) } }
                        .accessibilityIdentifier("sectionEditCancel")
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await save() } }
                        .disabled(saving)
                        .accessibilityIdentifier("sectionEditSave")
                }
            }
            .confirmationDialog("Änderungen verwerfen?", isPresented: $confirmsCancel, titleVisibility: .visible) {
                Button("Änderungen verwerfen", role: .destructive) { onDone(nil) }
                Button("Weiter bearbeiten", role: .cancel) {}
            }
            .fullScreenCover(item: $capturingFor) { field in
                CameraView(bauakte: bauakte, allowsChangingBauakte: false, caption: field.label) { _ in
                    capturingFor = nil
                    Task { await collectPhotos(for: field) }
                }
            }
            .onChange(of: text) { _, newText in
                let limit = section == .siteNotes ? Bauakte.maxSiteNotesLength : Bauakte.maxRemarksLength
                if newText.count > limit { text = String(newText.prefix(limit)) }
            }
            .onAppear {
                guard !loaded else { return }
                loaded = true
                values = bauakte.projectData
                text = baseText
                applyShotScene()
            }
        }
        .fullEditSheet()
        .interactiveDismissDisabled(hasChanges)
    }

    private var form: some View {
        Form {
            if section.isText {
                textSection
            } else if let schema, let guide {
                let shown = fields.filter { schema.isShown($0, in: values) }
                Section {
                    if shown.isEmpty {
                        Text("Für diesen Abschnitt sind im Formular Ihres Betriebs keine Felder vorgesehen.")
                            .foregroundStyle(Theme.textSecondary)
                    }
                    ForEach(shown) { field in
                        BasicsFieldInput(field: field, schema: schema, lists: lists, values: $values,
                                         important: guide.importantKeys.contains(field.key), dictation: guide.offersDictation(field),
                                         bauakteId: bauakte.id, onCamera: field.photoKey == nil ? nil : { capture(field) })
                    }
                } footer: {
                    Text("Wird gleich gespeichert und übertragen, sobald eine Verbindung besteht.")
                }
            }
        }
        .contentMargins(.top, Space.m, for: .scrollContent)
    }

    /// iPad: dieselben Karten wie unter „Bauakte bearbeiten“.
    private var padContent: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Space.l) {
                if section.isText {
                    PadCard(title: nil) {
                        if section == .remarks, let origin = bauakte.originNote { OriginNoteRow(text: origin) }
                        PadTextInput(prompt: section == .siteNotes ? "Zufahrt, Schlüssel, Pumpenstandort, Behinderungen"
                                                                   : "Absprachen, Besonderheiten, Hinweise für Büro und Kolonne",
                                     label: section.title, text: $text, lines: 6...20, dictation: true,
                                     identifier: section == .siteNotes ? "siteNotesField" : "remarksField")
                    }
                } else if let schema {
                    PadCard(title: nil) {
                        PadFieldGrid(fields: fields, schema: schema, lists: lists, values: $values, bauakteId: bauakte.id) { capture($0) }
                    }
                }
                Text("Wird gleich gespeichert und übertragen, sobald eine Verbindung besteht.")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .padding(.horizontal, Space.xs)
            }
            .padding(PadEditor.edge)
        }
        .background(Theme.canvas.ignoresSafeArea())
        .formKeyboard()
    }

    @ViewBuilder
    private var textSection: some View {
        Section {
            if section == .siteNotes {
                FreeTextEditor(title: "Hinweise und Zugang", prompt: "Zufahrt, Schlüssel, Pumpenstandort, Behinderungen", text: $text,
                               minLines: 4, identifier: "siteNotesField")
                DictationRow(text: $text, identifier: "dictateSiteNotes")
            } else {
                if let origin = bauakte.originNote { OriginNoteRow(text: origin) }
                FreeTextEditor(title: "Bemerkungen", prompt: "Absprachen, Besonderheiten, Hinweise für Büro und Kolonne", text: $text,
                               minLines: 4, identifier: "remarksField")
                DictationRow(text: $text, identifier: "dictateRemarks")
            }
        } footer: {
            Text(section == .siteNotes
                 ? "Für alle in der Bauakte und auf Heute farbig hervorgehoben. Übertragen wird, sobald eine Verbindung besteht."
                 : "Für alle in der Bauakte sichtbar. Übertragen wird, sobald eine Verbindung besteht.")
        }
    }

    /// Nur die Felder dieses Abschnitts (und ihre Fotos) in den Stand der Bauakte übernehmen.
    private func merged(into base: [String: JSONValue]) -> [String: JSONValue] {
        var result = base
        for field in fields {
            result = FormSchema.setting(FormSchema.value(field, in: values), for: field, in: result)
            if let key = field.photoKey { result[key] = values[key] ?? result[key] }
        }
        return schema?.clearingHidden(result) ?? result
    }

    /// Screenshot-Modus: Beispielangaben (erfundene Daten).
    private func applyShotScene() {
        guard let shotScene, shotScene.hasPrefix("abschnitt-") else { return }
        switch section {
        case .remarks where text.isEmpty:
            text = "Estrich im OG erst nach Freigabe des Trockenbaus. Kunde wünscht Rückruf am Vortag."
        case .conditions:
            if FormSchema.isEmpty(values["buildingAccess"] ?? .null) {
                values["buildingAccess"] = .string("Über die Garage, Schlüssel beim Nachbarn")
            }
            if FormSchema.isEmpty(values["waterOnSite"] ?? .null) {
                values["waterOnSite"] = .bool(true)
                values["waterOnSiteLocation"] = .string("Außenhahn an der Garage")
            }
        default:
            break
        }
    }

    private func capture(_ field: FormSchema.Field) {
        captureStarted = .now
        capturingFor = field
    }

    /// Fotos, die seit dem Öffnen der Kamera zu dieser Bauakte gespeichert wurden, gehören zum Feld (z. B. Mischplatz).
    private func collectPhotos(for field: FormSchema.Field) async {
        guard let service = model.active?.service, let key = field.photoKey else { return }
        let files = (try? await service.files(of: bauakte.id)) ?? []
        let new = files.filter { $0.isPhoto && ($0.capturedAt ?? .distantPast) >= captureStarted.addingTimeInterval(-1) }.map(\.id)
        guard !new.isEmpty else { return }
        let ids = FieldPhotos.ids(in: values, key: key)
        values = FieldPhotos.setting(Array((ids + new.filter { !ids.contains($0) }).prefix(FieldPhotos.max)), key: key, in: values)
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        guard hasChanges else {
            onDone(nil)
            return
        }
        saving = true
        defer { saving = false }
        do throws(BauakteError) {
            let changed: Bool
            switch section {
            case .siteNotes:
                changed = try await service.updateBasics(of: bauakte, siteNotes: text)
            case .remarks:
                changed = try await service.updateBasics(of: bauakte, siteNotes: bauakte.siteNotesAndAccess, remarks: text)
            case .keyFacts, .conditions:
                let project = merged(into: bauakte.projectData)
                let missing = fields.filter {
                    $0.required && (schema?.isShown($0, in: project) ?? true) && FormSchema.isEmpty(FormSchema.value($0, in: project))
                }
                if !missing.isEmpty {
                    error = "Bitte noch angeben: \(missing.map(\.label).joined(separator: ", "))."
                    return
                }
                changed = try await service.updateBasics(of: bauakte, siteNotes: bauakte.siteNotesAndAccess, project: .object(project))
            }
            if changed { model.active?.sync?.localChangeMade() }
            onDone(changed ? "\(section.title) gespeichert" : nil)
        } catch {
            self.error = error.message
        }
    }
}
