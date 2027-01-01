import EstrichCore
import SwiftUI

/// Ein geöffnetes Aufmaß: Änderungen gelten sofort auf dem Bildschirm und gehen nach kurzer Pause an den Server, der rechnet. Es läuft
/// immer nur ein Speichern; was währenddessen erfasst wird, folgt im nächsten.
@MainActor
@Observable
final class TakeOffStore: Identifiable {
    enum State: Equatable {
        case saved, pending, saving
        case failed(String)
    }

    let id: UUID
    private(set) var sheet: TakeOffSheet
    private(set) var state = State.saved
    private let client: AuthorizedClient
    private var changes = 0
    private var timer: Task<Void, Never>?
    private var running: Task<Void, Never>?

    init(_ sheet: TakeOffSheet, client: AuthorizedClient) {
        id = sheet.id
        self.sheet = sheet
        self.client = client
    }

    var isDirty: Bool { state != .saved }
    var isFinal: Bool { sheet.status == .final }

    private(set) var hasConflict = false

    var stateText: String {
        switch state {
        case .saved: "Gespeichert"
        case .pending, .saving: "Wird gespeichert …"
        case .failed: "Nicht gespeichert"
        }
    }

    func change(_ edit: (inout TakeOffSheet) -> Void) {
        guard !isFinal else { return }
        edit(&sheet)
        changes += 1
        state = .pending
        timer?.cancel()
        timer = Task { [weak self] in
            try? await Task.sleep(for: .milliseconds(500))
            guard !Task.isCancelled else { return }
            await self?.save()
        }
    }

    func area(_ id: UUID) -> TakeOffArea? { sheet.areas.first { $0.id == id } }

    func changeArea(_ id: UUID, _ edit: (inout TakeOffArea) -> Void) {
        change { sheet in
            guard let index = sheet.areas.firstIndex(where: { $0.id == id }) else { return }
            edit(&sheet.areas[index])
        }
    }

    /// Sofort speichern, falls etwas offen ist. `true`, wenn danach alles auf dem Server steht.
    @discardableResult
    func save() async -> Bool {
        timer?.cancel()
        while let running { await running.value }
        guard isDirty else { return true }
        let task = Task {
            await send()
            running = nil
        }
        running = task
        await task.value
        return state == .saved
    }

    private func send() async {
        while true {
            let sent = changes
            state = .saving
            do throws(APIError) {
                let answer = try await client.saveTakeOff(sheet)
                if changes == sent {
                    sheet = answer
                    state = .saved
                    return
                }
                // Während des Speicherns weiter erfasst: Ergebnis und Version übernehmen, die eigenen Angaben behalten.
                var merged = answer
                merged.title = sheet.title
                merged.measuredOn = sheet.measuredOn
                merged.basis = sheet.basis
                merged.note = sheet.note
                merged.areas = sheet.areas
                sheet = merged
            } catch {
                hasConflict = error.code == "VERSION_CONFLICT"
                state = .failed(error.code == "VERSION_CONFLICT"
                    ? "Das Aufmaß wurde inzwischen an anderer Stelle geändert. Bitte neu laden; die letzte Eingabe danach wiederholen." : error.message)
                return
            }
        }
    }

    /// Stand des Servers holen; nicht gespeicherte Eingaben gehen dabei verloren.
    func reload() async -> String? {
        do throws(APIError) {
            sheet = try await client.takeOff(id)
            hasConflict = false
            state = .saved
            return nil
        } catch {
            return error.message
        }
    }

    enum Action {
        case finalize, reopen, applyToRooms

        var done: String {
            switch self {
            case .finalize: "Aufmaß abgeschlossen"
            case .reopen: "Aufmaß wieder geöffnet"
            case .applyToRooms: "Räume der Bauakte aktualisiert"
            }
        }
    }

    /// Meldung bei einem Fehler, sonst `nil`.
    func perform(_ action: Action) async -> String? {
        guard await save() else { return "Bitte zuerst die Eingaben speichern." }
        do throws(APIError) {
            switch action {
            case .finalize: sheet = try await client.finalizeTakeOff(id)
            case .reopen: sheet = try await client.reopenTakeOff(id)
            case .applyToRooms: sheet = try await client.applyTakeOffToRooms(id)
            }
            return nil
        } catch {
            return error.message
        }
    }

    func pdf() async throws(APIError) -> Data { try await client.takeOffPDF(id) }
}

/// Fenster „Aufmaß“ der Bauakte: Liste, neues Aufmaß und Bearbeitung.
struct TakeOffSheetView: View {
    let bauakte: Bauakte

    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @Environment(\.shotScene) private var shotScene
    @State private var items: [TakeOffSummary]?
    @State private var message: String?
    @State private var store: TakeOffStore?
    @State private var isOpen = false
    @State private var creating = false
    @State private var asksDiscard = false
    @State private var permissions: Set<String> = []

    private var canEdit: Bool { permissions.contains(TakeOffSheet.editPermission) && !bauakte.phase.isClosed }

    var body: some View {
        NavigationStack {
            list
                .pageTitle("Aufmaß")
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) { Button("Schließen") { Task { await close() } } }
                }
                .navigationDestination(isPresented: $isOpen) {
                    if let store {
                        TakeOffEditor(store: store, bauakte: bauakte, canEdit: canEdit, permissions: permissions) {
                            isOpen = false
                            self.store = nil
                            Task { await load() }
                        }
                    }
                }
        }
        .interactiveDismissDisabled(store?.isDirty == true)
        .largeSheet(isPresented: $creating) {
            TakeOffCreateView(bauakte: bauakte) { sheet in
                creating = false
                if let sheet { open(sheet) }
            }
        }
        .confirmationDialog("Nicht gespeicherte Eingaben verwerfen?", isPresented: $asksDiscard, titleVisibility: .visible) {
            Button("Verwerfen und schließen", role: .destructive) { dismiss() }
            Button("Weiter bearbeiten", role: .cancel) {}
        } message: {
            Text("Das Aufmaß konnte nicht vollständig gespeichert werden.")
        }
        .task {
            if let store = model.active?.sync?.store { permissions = await MyPermissions(store: store).load(using: model.active?.client) }
            await load()
            if let first = items?.first, shotScene == "aufmass" || shotScene == "aufmass-flaeche" || shotScene == "aufmass-zeile" { await open(first.id) }
            if shotScene == "aufmass-neu" { creating = true }
        }
        .onChange(of: isOpen) { _, open in
            // Zurück zur Liste: Rest speichern, dann die Zahlen der Liste erneuern.
            if !open { Task { _ = await store?.save(); await load() } }
        }
    }

    private var list: some View {
        List {
            if let message {
                Section { NoticeLine(tone: .warning, text: message, symbol: "wifi.slash", actionTitle: "Erneut") { Task { await load() } } }
            }
            if let items {
                if items.isEmpty {
                    Section {
                        EmptyStateView(symbol: "ruler", title: "Noch kein Aufmaß",
                                       message: "Flächen, Aussparungen, Fugen und Randdämmstreifen vor Ort erfassen. Gerechnet wird nach ATV DIN 18353.")
                    }
                } else {
                    Section { ForEach(items) { item in row(item) } }
                }
                if canEdit {
                    Button { creating = true } label: { Label("Neues Aufmaß", systemImage: "plus") }
                        .primaryActionStyle()
                        .accessibilityIdentifier("takeOffNew")
                }
            } else if message == nil {
                ProgressView().frame(maxWidth: .infinity, minHeight: 120).freeRow()
            }
        }
        .refreshable { await load() }
        .accessibilityIdentifier("takeOffList")
    }

    private func row(_ item: TakeOffSummary) -> some View {
        Button { Task { await open(item.id) } } label: {
            HStack(spacing: Space.m) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(item.title).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary)
                    Text(item.detail).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    Text("\(TakeOffText.number(item.net)) m², \(TakeOffText.number(item.volume)) m³")
                        .font(Typo.subheadStrong.monospacedDigit())
                        .foregroundStyle(Theme.accent)
                }
                .multilineTextAlignment(.leading)
                .frame(maxWidth: .infinity, alignment: .leading)
                TakeOffStatusMark(status: item.status)
                Chevron()
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityIdentifier("takeOff-\(item.number)")
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            items = try await client.takeOffs(of: bauakte.id)
            message = nil
        } catch {
            message = error == .offline ? "Das Aufmaß braucht eine Verbindung zum Server." : error.message
        }
    }

    private func open(_ sheet: TakeOffSheet) {
        guard let client = model.active?.client else { return }
        store = TakeOffStore(sheet, client: client)
        isOpen = true
    }

    private func open(_ id: UUID) async {
        // Ein Aufmaß mit offenen Eingaben nicht durch den Stand des Servers ersetzen.
        if let store, store.isDirty {
            guard store.id != id else { isOpen = true; return }
            guard await store.save() else { message = "\(store.sheet.title) ist noch nicht gespeichert."; return }
        }
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            open(try await client.takeOff(id))
        } catch {
            message = error.message
        }
    }

    private func close() async {
        if let store, !(await store.save()) { asksDiscard = true } else { dismiss() }
    }
}

/// „Entwurf“ oder „Abgeschlossen“.
struct TakeOffStatusMark: View {
    let status: TakeOffStatus

    var body: some View {
        let tone: Tone = status == .final ? .green : .blue
        Text(status.title)
            .font(Typo.labelStrong)
            .foregroundStyle(tone.ink)
            .padding(.horizontal, Space.s)
            .padding(.vertical, 4)
            .background(tone.soft, in: RoundedRectangle(cornerRadius: Radius.chip, style: .continuous))
            .fixedSize()
    }
}

/// Neues Aufmaß: Bezeichnung, Grundlage und auf Wunsch gleich die Räume der Bauakte.
private struct TakeOffCreateView: View {
    let bauakte: Bauakte
    let onDone: (TakeOffSheet?) -> Void

    @Environment(AppModel.self) private var model
    @State private var id = UUID.v7()
    @State private var title = ""
    @State private var basis = TakeOffBasis.site
    @State private var roomCount = 0
    @State private var takesRooms = true
    @State private var isBusy = false
    @State private var message: String?

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    FormTextField(title: "Bezeichnung", text: $title, prompt: "z. B. Erdgeschoss", dictation: true,
                                  hint: "Leer: fortlaufend nummeriert.", identifier: "takeOffTitle")
                    FieldBox("Gemessen nach") {
                        FormChoice(values: TakeOffBasis.allCases, selection: $basis, identifier: "takeOffBasis") { $0.title }
                    }
                    if roomCount > 0 {
                        FieldBox("Räume der Bauakte übernehmen", hint: "Geschoss, Name, Fläche und Dicke stehen dann schon im Aufmaß.") {
                            FormChoice(values: [true, false], selection: $takesRooms, identifier: "takeOffRooms") {
                                $0 ? (roomCount == 1 ? "Ja, 1 Raum" : "Ja, \(roomCount) Räume") : "Nein"
                            }
                        }
                    }
                }
                if let message { Text(message).foregroundStyle(Theme.danger) }
            }
            .pageTitle("Neues Aufmaß")
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { onDone(nil) } } }
            .saveBar("Anlegen", busy: isBusy, id: "takeOffCreate") { Task { await create() } }
            .task { roomCount = ((try? await model.active?.service?.rooms(of: bauakte.id)) ?? []).count }
        }
    }

    private func create() async {
        guard let client = model.active?.client else { return }
        isBusy = true
        defer { isBusy = false }
        let name = title.trimmingCharacters(in: .whitespacesAndNewlines)
        do throws(APIError) {
            onDone(try await client.createTakeOff(in: bauakte.id, id: id, title: name.isEmpty ? nil : name, basis: basis,
                                                  fromRooms: takesRooms && roomCount > 0))
        } catch {
            message = error.message
        }
    }
}
