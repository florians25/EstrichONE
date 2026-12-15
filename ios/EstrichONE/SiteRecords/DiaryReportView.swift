import EstrichCore
import QuickLook
import SwiftUI

/// Bautagebuch-Bericht oder Behinderungsprotokoll als PDF vom Server: ein Tag, ein Zeitraum oder die ganze Bauakte, die
/// Elemente wählbar (z. B. nur Personal und Leistungen, ohne Fotos). Das PDF öffnet sich in der Vorschau mit Teilen und
/// Drucken; auf Wunsch legt der Server es zusätzlich in der Bauakte ab.
struct DiaryReportView: View {
    let bauakte: Bauakte
    let onDone: () -> Void

    enum Kind: String, CaseIterable, Identifiable {
        case diary = "tagebuch"
        case hindrances = "behinderungen"
        var id: String { rawValue }
        var title: String { self == .diary ? "Bautagebuch" : "Behinderungsprotokoll" }
    }

    enum Scope: String, CaseIterable, Identifiable {
        case day, range, all
        var id: String { rawValue }
        var title: String {
            switch self {
            case .day: "Ein Tag"
            case .range: "Zeitraum"
            case .all: "Ganze Bauakte"
            }
        }
    }

    struct Part: Identifiable {
        let key: String
        let title: String
        var id: String { key }
    }

    /// Elemente wie beim Server (`parts`) und im Web; Materialeingang und Wetter mit geringer Priorität zuletzt.
    static let parts: [Part] = [
        Part(key: "text", title: "Was wurde gemacht, noch zu tun, Anmerkungen"), Part(key: "values", title: "Kurzfragen und Baustellenwerte"),
        Part(key: "photos", title: "Fotos und Videos"),
        Part(key: "worktime", title: "Arbeitszeit und Kolonne (frühere Einträge)"),
        Part(key: "staff", title: "Personal vor Ort (frühere Einträge)"), Part(key: "equipment", title: "Geräte und Fahrzeuge (frühere Einträge)"),
        Part(key: "work", title: "Ausgeführte Leistungen (frühere Einträge)"),
        Part(key: "hindrances", title: "Behinderungen und Bedenken (frühere Einträge)"),
        Part(key: "incidents", title: "Besondere Vorkommnisse (frühere Einträge)"),
        Part(key: "instructions", title: "Anordnungen des Auftraggebers (frühere Einträge)"), Part(key: "visitors", title: "Besucher (frühere Einträge)"),
        Part(key: "signature", title: "Unterschrift Bauleiter"), Part(key: "summary", title: "Übersicht mit Summen"),
        Part(key: "deliveries", title: "Materialeingang (kompakt)"),
        Part(key: "weather", title: "Wetter (kompakt in einer Zeile)"),
    ]
    static var allKeys: Set<String> { Set(parts.map { $0.key }) }
    static let staffAndWork: Set<String> = ["worktime", "staff", "work", "summary"]
    static let textsOnly: Set<String> = ["text", "values", "summary"]

    @Environment(AppModel.self) private var model
    @State private var kind = Kind.diary
    @State private var scope = Scope.day
    @State private var from = Date.now
    @State private var to = Date.now
    @State private var selected = DiaryReportView.allKeys
    @State private var pagePerDay = false
    @State private var store = false
    @State private var loading = false
    @State private var message: String?
    @State private var pdfURL: URL?

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    Picker("Bericht", selection: $kind) {
                        ForEach(Kind.allCases) { Text($0.title).tag($0) }
                    }
                    .pickerStyle(.segmented)
                    .accessibilityIdentifier("diaryReportKind")
                    Picker("Umfang", selection: $scope) {
                        ForEach(Scope.allCases) { Text($0.title).tag($0) }
                    }
                    .pickerStyle(.segmented)
                    if scope != .all {
                        DatePicker(scope == .day ? "Tag" : "Von", selection: $from, in: ...Date.now, displayedComponents: .date)
                    }
                    if scope == .range {
                        DatePicker("Bis", selection: $to, in: from...Date.now, displayedComponents: .date)
                    }
                } footer: {
                    Text(kind == .hindrances
                         ? "Alle Tage mit Behinderungen oder Bedenken als Tabelle, mit Hinweis auf § 6 VOB/B und Feldern für die Unterschriften."
                         : "Wie das Bautagebuch der Bauakte, mit Briefkopf. Mehrere Tage mit Übersicht und Summen.")
                }
                if kind == .diary {
                    Section {
                        ChipFlow(spacing: Space.s) {
                            presetChip("Alles", parts: Self.allKeys)
                            presetChip("Nur Texte und Kurzfragen", parts: Self.textsOnly)
                            presetChip("Nur Personal und Leistungen", parts: Self.staffAndWork)
                            presetChip("Ohne Fotos", parts: Self.allKeys.subtracting(["photos"]))
                        }
                        .padding(.vertical, Space.xs)
                        ForEach(Self.parts) { part in
                            Toggle(part.title, isOn: Binding { selected.contains(part.key) } set: { on in
                                if on { selected.insert(part.key) } else { selected.remove(part.key) }
                            })
                        }
                    } header: {
                        Text("Elemente")
                    }
                }
                Section {
                    if kind == .diary { Toggle("Jeden Tag auf neuer Seite", isOn: $pagePerDay) }
                    Toggle("In der Bauakte ablegen", isOn: $store)
                } footer: {
                    Text("Abgelegte Berichte stehen in der Bauakte unter Protokolle, Ordner Bautagebuch.")
                }
                if let message {
                    Section { Text(message).foregroundStyle(Theme.danger) }
                }
            }
            .navigationTitle("Bautagebuch drucken")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Schließen", action: onDone) }
                ToolbarItem(placement: .confirmationAction) {
                    if loading {
                        ProgressView()
                    } else {
                        Button("PDF erstellen") { Task { await create() } }
                            .disabled(kind == .diary && selected.isEmpty)
                            .accessibilityIdentifier("diaryReportCreate")
                    }
                }
            }
            .quickLookPreview($pdfURL)
        }
    }

    private func presetChip(_ title: String, parts: Set<String>) -> some View {
        Button {
            selected = parts
        } label: {
            SelectableChipLabel(title: title, symbol: nil, isSelected: selected == parts)
        }
        .buttonStyle(.plain)
    }

    private var query: [URLQueryItem] {
        var items: [URLQueryItem] = []
        if kind == .hindrances { items.append(URLQueryItem(name: "kind", value: kind.rawValue)) }
        if scope != .all {
            items.append(URLQueryItem(name: "from", value: CalendarDay.string(from)))
            items.append(URLQueryItem(name: "to", value: CalendarDay.string(scope == .day ? from : to)))
        }
        if kind == .diary, selected.count < Self.parts.count {
            items.append(URLQueryItem(name: "parts", value: Self.parts.map { $0.key }.filter { selected.contains($0) }.joined(separator: ",")))
        }
        if kind == .diary, pagePerDay { items.append(URLQueryItem(name: "pagePerDay", value: "true")) }
        if store { items.append(URLQueryItem(name: "store", value: "true")) }
        return items
    }

    private func create() async {
        guard let client = model.active?.client else { return }
        loading = true
        message = nil
        defer { loading = false }
        do throws(APIError) {
            let data: Data = try await client.get("bauakten/\(bauakte.id.uuidString.lowercased())/diary/report.pdf", query: query)
            let folder = FileManager.default.temporaryDirectory.appending(path: "Vorschau", directoryHint: .isDirectory)
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let url = folder.appending(path: "\(kind.title) \(bauakte.number ?? bauakte.title).pdf")
            do {
                try data.write(to: url, options: [.atomic, .completeFileProtection])
                pdfURL = url
            } catch {
                message = "Das PDF konnte nicht gespeichert werden."
            }
        } catch {
            message = error == .offline
                ? "Der Bericht wird auf dem Server erstellt. Bitte mit Verbindung erneut versuchen; erfasste Einträge werden vorher übertragen."
                : (error.status == 404 ? "Die Bauakte oder die Einträge sind noch nicht übertragen. Bitte nach der Synchronisation erneut versuchen." : error.message)
        }
    }
}
