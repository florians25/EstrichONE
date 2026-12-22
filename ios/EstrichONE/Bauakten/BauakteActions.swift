import EstrichCore
import SwiftUI

/// Was zu einer Bauakte erfasst bzw. bearbeitet wird – von der Übersicht, den Bereichen und dem Kopf aus gleich.
enum BauakteAction: String, Identifiable {
    case photo, video, scan, diary, defect, task, note, inspection, acceptance, measurement, material, project
    /// Basisdaten erfassen, gleich im Schritt des angetippten Blocks (Objekt, Bedingungen, Termine, Beteiligte, Freitexte).
    case projectObject, projectConditions, projectSchedule, projectParties, projectTexts
    /// Nur einen Abschnitt der Bauakte bearbeiten („Bearbeiten“ am Abschnitt): Wichtigste Angaben, Baustellenbedingungen,
    /// Hinweise und Zugang, Bemerkungen.
    case sectionKeyFacts, sectionConditions, sectionSiteNotes, sectionRemarks
    /// Baustellenadresse (Straße, PLZ, Ort, auf Wunsch der aktuelle Standort) bearbeiten.
    case siteAddress
    /// Materialbedarf ansehen (aus „Alle anzeigen“): wie `material`, aber ohne sofort geöffnete Tastatur.
    case materialList

    var id: String { rawValue }

    /// Schritt der geführten Basisdaten; `project` beginnt beim ersten Schritt mit Lücken.
    var basicsStep: BasicsStep? {
        switch self {
        case .projectObject: .object
        case .projectConditions: .conditions
        case .projectSchedule: .schedule
        case .projectParties: .parties
        case .projectTexts: .texts
        default: nil
        }
    }

    /// Basisdaten erfassen im angegebenen Schritt.
    static func basics(_ step: BasicsStep) -> BauakteAction {
        switch step {
        case .object: .projectObject
        case .conditions: .projectConditions
        case .schedule: .projectSchedule
        case .parties: .projectParties
        case .texts: .projectTexts
        }
    }

    /// Abschnitt, der allein bearbeitet wird.
    var section: BauakteSection? {
        switch self {
        case .sectionKeyFacts: .keyFacts
        case .sectionConditions: .conditions
        case .sectionSiteNotes: .siteNotes
        case .sectionRemarks: .remarks
        default: nil
        }
    }

    /// Kamera, Scanner und Materialbedarf erscheinen bildschirmfüllend, alles andere als Blatt.
    var isFullScreen: Bool {
        self == .photo || self == .scan || self == .material || self == .materialList
            // iPad: „Basisdaten erfassen“ bildschirmfüllend, damit Schrittliste und Schritt nebeneinander Platz haben.
            || (isBasics && Self.isPad)
    }

    /// Nur aus der Oberfläche (Hauptthread) gelesen.
    private static var isPad: Bool { MainActor.assumeIsolated { UIDevice.current.userInterfaceIdiom == .pad } }

    /// Geführte Erfassung der Basisdaten (gesamt oder ab einem Schritt).
    var isBasics: Bool { self == .project || basicsStep != nil }

    var title: String {
        switch self {
        case .photo: "Foto aufnehmen"
        case .video: "Video aufnehmen"
        case .scan: "Dokument scannen"
        case .diary: "Tagesbericht"
        case .defect: "Mangel melden"
        case .task: "Aufgabe anlegen"
        case .note: "Notiz schreiben"
        case .inspection: "Erstbegehung"
        case .acceptance: "Abnahme mit Unterschrift"
        case .measurement: "CM-Messung"
        case .material: "Material anfordern"
        case .materialList: "Materialbedarf"
        case .project: "Basisdaten erfassen"
        case .projectObject, .projectConditions, .projectSchedule, .projectParties, .projectTexts: "Basisdaten erfassen"
        case .sectionKeyFacts, .sectionConditions, .sectionSiteNotes, .sectionRemarks: section?.title ?? ""
        case .siteAddress: "Baustellenadresse"
        }
    }

    /// Kurze Erläuterung im Blatt „Erfassen“.
    var subtitle: String {
        switch self {
        case .photo: "Serie mit Beschriftung"
        case .video: "Kurze Aufnahme"
        case .scan: "Lieferschein, Plan, Aufmaß"
        case .diary: "Was gemacht wurde, mit Fotos"
        case .defect: "Mit Frist und Foto"
        case .task: "Für Sie oder andere"
        case .note: "Für alle in der Bauakte"
        case .inspection: "Prüfpunkte vor Ort"
        case .acceptance: "Kunde unterschreibt vor Ort"
        case .measurement: "Belegreife prüfen"
        case .material, .materialList: "Materialbedarf der Baustelle"
        case .project: "Schritt für Schritt wie die Erstbegehung"
        case .projectObject, .projectConditions, .projectSchedule, .projectParties, .projectTexts: basicsStep?.title ?? ""
        case .sectionKeyFacts, .sectionConditions, .sectionSiteNotes, .sectionRemarks: "Nur diesen Abschnitt bearbeiten"
        case .siteAddress: "Straße, PLZ und Ort"
        }
    }

    /// Bezeichner für Oberflächentests (ältere Bezeichner bleiben gültig).
    var captureIdentifier: String {
        switch self {
        case .photo: "capturePhoto"
        case .video: "captureVideo"
        case .scan: "scanDocumentButton"
        case .diary: "addDiaryButton"
        case .defect: "addDefectButton"
        default: "add-\(rawValue)"
        }
    }

    var symbol: String {
        switch self {
        case .photo: "camera"
        case .video: "video"
        case .scan: "doc.viewfinder"
        case .diary: "book"
        case .defect: "exclamationmark.triangle"
        case .task: "checklist.unchecked"
        case .note: "square.and.pencil"
        case .inspection: "checklist"
        case .acceptance: "signature"
        case .measurement: "drop"
        case .material, .materialList: "shippingbox"
        case .project, .projectObject, .projectConditions, .projectSchedule, .projectParties, .projectTexts: "pencil"
        case .sectionKeyFacts, .sectionConditions, .sectionSiteNotes, .sectionRemarks: "pencil"
        case .siteAddress: "mappin.and.ellipse"
        }
    }
}

/// Öffnet die Erfassung zu einer Bauakte (Kamera, Scanner, Formulare) und meldet eine kurze Bestätigung zurück.
struct BauakteActionHost: ViewModifier {
    let bauakte: Bauakte
    var customerName: String?
    var schema: FormSchema?
    var lists = ValueLists([])
    @Binding var action: BauakteAction?
    /// Bestätigung („Foto gespeichert“) bzw. `nil`, wenn abgebrochen.
    let done: (String?) -> Void

    func body(content: Content) -> some View {
        content
            .fullScreenCover(item: Binding(get: { action?.isFullScreen == true ? action : nil }, set: { action = $0 })) { current in
                switch current {
                case .material:
                    MaterialRequestScreen(bauakte: bauakte, focusEntry: true) { finish(nil) }
                case .materialList:
                    MaterialRequestScreen(bauakte: bauakte, focusEntry: false) { finish(nil) }
                case .project, .projectObject, .projectConditions, .projectSchedule, .projectParties, .projectTexts:
                    form(current)
                case .scan:
                    ScanFlowView(bauakte: bauakte) { saved in
                        action = nil
                        done(saved ? "Dokument gespeichert. Es wird übertragen, sobald eine Verbindung besteht." : nil)
                    }
                default:
                    CameraView(bauakte: bauakte) { count in
                        action = nil
                        done(count == 0 ? nil : (count == 1 ? "Foto gespeichert. Es wird übertragen, sobald eine Verbindung besteht."
                                                            : "\(count) Fotos gespeichert. Sie werden übertragen, sobald eine Verbindung besteht."))
                    }
                }
            }
            .sheet(item: Binding(get: { action?.isFullScreen == false ? action : nil }, set: { action = $0 })) { current in
                form(current)
                    .fullEditSheet()
            }
    }

    @ViewBuilder
    private func form(_ current: BauakteAction) -> some View {
        switch current {
        case .diary: NewDiaryEntryView(bauakteId: bauakte.id) { finish("Eintrag gespeichert") }
        case .defect: NewWorkItemView(bauakteId: bauakte.id, initialKind: .defect) { finish(nil) }
        case .task: NewWorkItemView(bauakteId: bauakte.id, initialKind: .task) { finish(nil) }
        case .note: NewNoteView(bauakteId: bauakte.id) { finish(nil) }
        case .inspection: InspectionEntryView(bauakte: bauakte) { finish(nil) }
        case .acceptance: NewAcceptanceView(bauakte: bauakte, customerName: customerName) { finish(nil) }
        case .measurement: NewCmMeasurementView(bauakteId: bauakte.id) { finish(nil) }
        case .video: VideoCaptureView(bauakte: bauakte) { saved in finish(saved ? "Video gespeichert" : nil) }
        case .project, .projectObject, .projectConditions, .projectSchedule, .projectParties, .projectTexts:
            // Geführt wie die Erstbegehung; ältere Server ohne Formular-Schema: das bisherige Formular.
            if let schema {
                BasicsGuideView(bauakte: bauakte, schema: schema, lists: lists, start: current.basicsStep) { saved in
                    finish(saved ? "Basisdaten gespeichert" : nil)
                }
            } else {
                EditProjectView(bauakte: bauakte, schema: schema, lists: lists) { finish(nil) }
            }
        case .sectionKeyFacts, .sectionConditions, .sectionSiteNotes, .sectionRemarks:
            // Nur dieser Abschnitt; Felder ohne Formular-Schema (ältere Server): das bisherige Formular.
            if let section = current.section, section.isText || schema != nil {
                BasicsSectionEditView(bauakte: bauakte, section: section, schema: schema, lists: lists) { message in finish(message) }
            } else {
                EditProjectView(bauakte: bauakte, schema: schema, lists: lists) { finish(nil) }
            }
        case .siteAddress:
            SiteAddressEditView(bauakte: bauakte) { message in finish(message) }
        case .photo, .scan, .material, .materialList: EmptyView()
        }
    }

    private func finish(_ message: String?) {
        action = nil
        done(message)
    }
}

extension View {
    func bauakteActions(_ bauakte: Bauakte, customerName: String? = nil, schema: FormSchema? = nil, lists: ValueLists = ValueLists([]),
                        action: Binding<BauakteAction?>, done: @escaping (String?) -> Void) -> some View {
        modifier(BauakteActionHost(bauakte: bauakte, customerName: customerName, schema: schema, lists: lists, action: action, done: done))
    }
}

/// Schwebende Schaltfläche „Erfassen“ unten rechts in der Bauakte (wie in der Android-App): oben mit Text,
/// nach dem Blättern nur das Pluszeichen.
struct CaptureFloatingButton: View {
    let expanded: Bool
    let action: () -> Void

    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        Button(action: action) {
            HStack(spacing: Space.s) {
                Image(systemName: "plus")
                    .font(.title3.weight(.semibold))
                if expanded {
                    Text("Erfassen")
                        .font(Typo.headline)
                        .lineLimit(1)
                }
            }
            .foregroundStyle(Theme.onAccent)
            .padding(.horizontal, expanded ? Space.l : 0)
            .frame(minWidth: Size.row, minHeight: Size.row)
            .background(Theme.accentFill, in: Capsule())
            .shadow(color: .black.opacity(0.25), radius: 8, y: 3)
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .animation(reduceMotion ? nil : .easeInOut(duration: 0.2), value: expanded)
        .padding(.trailing, Space.l)
        .padding(.vertical, Space.m)
        .accessibilityLabel("Erfassen")
        .accessibilityHint("Foto, Video, Dokument, Bautagebuch, Mangel, Aufgabe, Notiz und Prüfungen")
        .accessibilityIdentifier("captureMenuButton")
    }
}

/// „Erfassen“ in der Bauakte: das Häufigste zuerst (Tagesbericht, Foto, Video, Notiz, Abnahme mit Unterschrift, Dokument
/// scannen), alles Übrige unter „Weitere“. Große Zeilen mit Text. Gleich auf Telefon und Tablet; abgeschaltete Module
/// (Systemeinstellungen, Module) erscheinen nicht.
struct BauakteCaptureSheet: View {
    let bauakte: Bauakte
    let pick: (BauakteAction) -> Void
    let cancel: () -> Void

    @Environment(AppModel.self) private var model
    @State private var permissions: Set<String> = []

    var body: some View {
        let modules = model.active?.sync?.modules ?? .allOn
        let material = MaterialAccess(modules: modules, permissions: permissions, cancelled: bauakte.status == .cancelled)
        // Nur anbieten, was die Rolle darf (Bauarbeiter: Tagesbericht, Fotos, Material).
        let rights = BauakteRights.orUnknown(permissions)
        NavigationStack {
            List {
                Section {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(bauakte.title)
                            .font(Typo.headline)
                            .foregroundStyle(Theme.textPrimary)
                            .fixedSize(horizontal: false, vertical: true)
                        if let line = [bauakte.number, bauakte.addressLine].compactMap({ $0 }).joined(separator: ", ").nonEmpty {
                            Text(line)
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    .padding(.vertical, Space.xxs)
                    .accessibilityElement(children: .combine)
                } footer: {
                    Text("Wird auch ohne Verbindung gespeichert.")
                }
                Section("Häufig") {
                    if modules.isOn(AppModules.diary), rights.writesDiary { row(.diary) }
                    if rights.uploadsPhotos {
                        row(.photo)
                        row(.video)
                    }
                    if rights.writesNotes { row(.note) }
                    if modules.isOn(AppModules.acceptance), rights.writesInspections { row(.acceptance) }
                    if rights.uploadsPhotos, rights.seesDocuments { row(.scan) }
                }
                let work = rights.editsWork && modules.anyOn(AppModules.defects, AppModules.tasks)
                let inspections = rights.writesInspections && modules.isOn(AppModules.inspections)
                if work || inspections || material.offersRequest {
                    Section("Weitere") {
                        if rights.editsWork, modules.isOn(AppModules.defects) { row(.defect) }
                        if rights.editsWork, modules.isOn(AppModules.tasks) { row(.task) }
                        if inspections {
                            row(.inspection)
                            row(.measurement)
                        }
                        if material.offersRequest { row(.material) }
                    }
                }
            }
            .listStyle(.insetGrouped)
            .listSectionSpacing(.compact)
            .navigationTitle("Erfassen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: cancel) } }
            .task { permissions = await MaterialPermissions.load(model) }
        }
        .fullEditSheet()
        .presentationDragIndicator(.visible)
        .accessibilityIdentifier("bauakteCaptureSheet")
    }

    private func row(_ action: BauakteAction) -> some View {
        Button { pick(action) } label: {
            Label {
                VStack(alignment: .leading, spacing: 1) {
                    Text(action.title).foregroundStyle(Theme.textPrimary)
                    Text(action.subtitle).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                }
            } icon: {
                Image(systemName: action.symbol).foregroundStyle(Theme.accent)
            }
            .frame(maxWidth: .infinity, minHeight: Size.row, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier(action.captureIdentifier)
    }
}

private extension String {
    var nonEmpty: String? { isEmpty ? nil : self }
}
