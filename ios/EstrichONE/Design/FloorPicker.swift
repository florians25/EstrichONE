import EstrichCore
import SwiftUI

/// Schnellauswahl des Geschosses: alle Geschosse als Kapseln (zuerst die der Bauakte, dann die üblichen), ein Tipp wählt,
/// ein erneuter Tipp hebt die Auswahl auf. Getippt wird ein Geschoss nur im Ausnahmefall über „Weitere …“; ein vorhandener
/// freier Wert erscheint als eigene Kapsel.
struct FloorChips: View {
    let choices: [String]
    @Binding var selection: String
    var allowsOther = true
    var identifier = "floorChips"

    @State private var editingOther = false
    @State private var otherDraft = ""

    private var shown: [String] {
        let current = selection.trimmingCharacters(in: .whitespaces)
        guard !current.isEmpty, !choices.contains(where: { FloorChoice.same($0, current) }) else { return choices }
        return choices + [current]
    }

    var body: some View {
        ChipFlow(spacing: Space.s) {
            ForEach(shown, id: \.self) { floor in
                let selected = FloorChoice.same(selection, floor)
                Button {
                    selection = selected ? "" : floor
                } label: {
                    SelectableChipLabel(title: floor, isSelected: selected)
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(selected ? .isSelected : [])
                .accessibilityIdentifier("floorChip-\(floor)")
            }
            if allowsOther {
                Button {
                    otherDraft = ""
                    editingOther = true
                } label: {
                    SelectableChipLabel(title: "Weitere …", isSelected: false)
                }
                .buttonStyle(.plain)
                .foregroundStyle(Theme.textSecondary)
                .accessibilityIdentifier("floorChipOther")
            }
        }
        .padding(.vertical, Space.xs)
        .sensoryFeedback(.selection, trigger: selection)
        .accessibilityIdentifier(identifier)
        .alert("Weiteres Geschoss", isPresented: $editingOther) {
            TextField("z. B. Zwischengeschoss, Haus B", text: $otherDraft)
            Button("Übernehmen") {
                if let floor = FloorChoice.normalize(otherDraft) { selection = floor }
            }
            Button("Abbrechen", role: .cancel) {}
        } message: {
            Text("Nur nötig, wenn das Geschoss in der Liste fehlt.")
        }
    }
}

/// Räume des gewählten Geschosses als Kapseln; ein Tipp wählt, ein erneuter Tipp hebt auf.
struct RoomChips: View {
    let rooms: [String]
    @Binding var selection: String

    var body: some View {
        ChipFlow(spacing: Space.s) {
            ForEach(rooms, id: \.self) { name in
                let selected = selection.caseInsensitiveCompare(name) == .orderedSame
                Button {
                    selection = selected ? "" : name
                } label: {
                    SelectableChipLabel(title: name, isSelected: selected)
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(selected ? .isSelected : [])
                .accessibilityIdentifier("roomChip-\(name)")
            }
        }
        .padding(.vertical, Space.xs)
        .sensoryFeedback(.selection, trigger: selection)
    }
}

/// Geschosse und Räume einer Bauakte für die Schnellauswahl, dazu die zuletzt gewählte Stelle.
@MainActor
struct FloorContext {
    var choices: [String] = FloorChoice.standard
    var rooms: [Room] = []
    var last: (floor: String, room: String?)?

    func rooms(on floor: String) -> [String] { FloorChoice.rooms(rooms, on: floor) }

    static func load(_ model: AppModel, bauakteId: UUID?, current: String? = nil) async -> FloorContext {
        guard let bauakteId, let service = model.active?.service else { return FloorContext() }
        let project = (try? await service.bauakte(bauakteId))?.project
        let rooms = (try? await service.rooms(of: bauakteId)) ?? []
        var context = FloorContext(choices: FloorChoice.choices(project: project, rooms: rooms, current: current), rooms: rooms)
        if let store = model.active?.sync?.store {
            context.last = await FloorMemory(store: store).last(for: bauakteId)
        }
        return context
    }

    /// Auswahl für die nächste Erfassung in dieser Bauakte merken.
    static func remember(_ model: AppModel, bauakteId: UUID?, floor: String, room: String? = nil) {
        guard let bauakteId, let store = model.active?.sync?.store, FloorChoice.normalize(floor) != nil else { return }
        Task { await FloorMemory(store: store).remember(floor: floor, room: room, for: bauakteId) }
    }
}

/// Geschoss und Raum gemeinsam: erst das Geschoss, darunter die Räume dieses Geschosses (wenn es welche gibt).
struct FloorRoomPicker: View {
    let context: FloorContext
    @Binding var floor: String
    @Binding var room: String

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            FloorChips(choices: context.choices, selection: $floor)
            let rooms = floor.isEmpty ? [] : context.rooms(on: floor)
            if !rooms.isEmpty {
                Text("Raum")
                    .font(Typo.label)
                    .foregroundStyle(Theme.textSecondary)
                RoomChips(rooms: rooms, selection: $room)
            }
        }
        .onChange(of: floor) { oldValue, newValue in
            // Anderes Geschoss: ein Raum des vorigen passt nicht mehr.
            if !oldValue.isEmpty, !room.isEmpty, !context.rooms(on: newValue).contains(where: { $0.caseInsensitiveCompare(room) == .orderedSame }) { room = "" }
        }
    }
}

/// Raum oder Bereich der Fotoserie wählen: Geschoss, Raum, im Ausnahmefall ein freier Bereich.
struct FloorRoomSheet: View {
    let context: FloorContext
    /// Ort als Text („Bad OG“), wie er in der Beschriftung steht.
    @Binding var location: String
    let onDone: () -> Void

    @State private var floor = ""
    @State private var room = ""
    @State private var editingOther = false
    @State private var otherDraft = ""

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    FloorRoomPicker(context: context, floor: $floor, room: $room)
                } header: {
                    Text("Geschoss")
                } footer: {
                    Text("Gilt für alle folgenden Fotos dieser Serie und steht in ihrer Beschriftung.")
                }
                Section {
                    Button("Anderer Bereich …", systemImage: "pencil") {
                        otherDraft = location
                        editingOther = true
                    }
                    if !location.isEmpty {
                        Button("Ohne Raum", systemImage: "xmark", role: .destructive) {
                            location = ""
                            onDone()
                        }
                    }
                }
            }
            .navigationTitle("Raum oder Bereich")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Fertig") {
                        if let value = FloorChoice.location(floor: floor, room: room) { location = value }
                        onDone()
                    }
                    .accessibilityIdentifier("floorSheetDone")
                }
            }
            .alert("Raum oder Bereich", isPresented: $editingOther) {
                TextField("z. B. Bad OG, Flur, Garage", text: $otherDraft)
                    .accessibilityIdentifier("roomField")
                Button("Übernehmen") {
                    location = otherDraft.trimmingCharacters(in: .whitespaces)
                    onDone()
                }
                Button("Abbrechen", role: .cancel) {}
            }
            .onAppear {
                let parts = FloorChoice.split(location, choices: context.choices)
                floor = parts.floor ?? ""
                room = parts.room ?? ""
            }
        }
        .presentationDetents([.medium, .large])
    }
}

/// Formularfeld „Geschosse“ der Basisdaten: mehrere Geschosse mit je einem Tipp (gespeichert wie bisher als Text
/// „KG, EG, OG“). Freie Angaben bleiben erhalten und lassen sich über „Weitere …“ ergänzen.
struct FloorMultiChips: View {
    let title: String
    @Binding var text: String?

    @State private var editingOther = false
    @State private var otherDraft = ""

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            Text(title)
                .font(Typo.label)
                .foregroundStyle(Theme.textSecondary)
            ChipFlow(spacing: Space.s) {
                ForEach(FloorChoice.choices(planned: text, roomFloors: []), id: \.self) { floor in
                    let selected = FloorChoice.parse(text).contains { FloorChoice.same($0, floor) }
                    Button {
                        text = FloorChoice.toggle(floor, in: text)
                    } label: {
                        SelectableChipLabel(title: floor, symbol: selected ? "checkmark" : nil, isSelected: selected)
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(selected ? .isSelected : [])
                    .accessibilityIdentifier("floorsChip-\(floor)")
                }
                Button {
                    otherDraft = ""
                    editingOther = true
                } label: {
                    SelectableChipLabel(title: "Weitere …", isSelected: false)
                }
                .buttonStyle(.plain)
            }
            .sensoryFeedback(.selection, trigger: text)
        }
        .padding(.vertical, Space.xs)
        .accessibilityIdentifier("projectFloorsChips")
        .alert("Weiteres Geschoss", isPresented: $editingOther) {
            TextField("z. B. Zwischengeschoss, Haus B", text: $otherDraft)
            Button("Hinzufügen") {
                if let floor = FloorChoice.normalize(otherDraft), !FloorChoice.parse(text).contains(where: { FloorChoice.same($0, floor) }) {
                    text = FloorChoice.toggle(floor, in: text)
                }
            }
            Button("Abbrechen", role: .cancel) {}
        } message: {
            Text("Nur nötig, wenn das Geschoss in der Liste fehlt.")
        }
    }
}
