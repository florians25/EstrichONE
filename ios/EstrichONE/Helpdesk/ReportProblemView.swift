import EstrichCore
import PhotosUI
import SwiftUI

/// „Problem melden“ (14, Abschnitt 2): Pflicht ist nur der Titel. Gerät und Benutzer setzt die App; die
/// Diagnosedaten sieht der Benutzer vor dem Senden und kann sie abwählen.
struct ReportProblemView: View {
    var initialCategory: TicketCategory = .other
    /// Ohne Anmeldung (vom Anmeldebildschirm): Name statt Konto, keine Anhänge, sofort senden.
    var withoutSignIn = false
    let onDone: () -> Void

    @Environment(AppModel.self) private var model
    @State private var title = ""
    @State private var details = ""
    @State private var category: TicketCategory = .other
    @State private var blocked = false
    @State private var priority: TicketPriority = .normal
    @State private var includeDiagnostics = true
    @State private var reporterName = ""
    @State private var diagnostics: DiagnosticsReport?
    @State private var pickerItems: [PhotosPickerItem] = []
    @State private var attachments: [Data] = []
    @State private var sending = false
    @State private var error: String?
    @State private var sentNumber: String?
    @State private var queued = false
    @State private var options: HelpdeskOptions?
    @State private var subcategoryId: UUID?

    var body: some View {
        NavigationStack {
            Form {
                if withoutSignIn {
                    Section {
                        FormTextField(title: "Ihr Name", text: $reporterName, prompt: "Vor- und Nachname", identifier: "reporterNameField")
                            .textContentType(.name)
                    } footer: {
                        Text("Die IT sieht Ihren Namen so, wie Sie ihn eingeben.")
                    }
                }
                Section {
                    FormTextField(title: "Was ist passiert?", text: $title, prompt: "Kurz in einem Satz", required: true, dictation: true,
                                  identifier: "ticketTitleField")
                    FormTextField(title: "Beschreibung", text: $details, prompt: "Was haben Sie gerade gemacht?", lines: 3...8, dictation: true,
                                  identifier: "ticketDetailsField")
                    Toggle("Dringend: Arbeiten nicht möglich", isOn: $blocked)
                }
                if !withoutSignIn {
                    // Der Label-Inhalt läuft in einer Sendable-Closure: nur den fertigen Text übergeben.
                    let attachmentText = attachments.isEmpty ? "Bildschirmfoto oder Foto anhängen" : "\(attachments.count) Bilder angehängt"
                    Section {
                        PhotosPicker(selection: $pickerItems, maxSelectionCount: 5, matching: .images) {
                            Label(attachmentText, systemImage: "paperclip")
                        }
                    }
                }
                MoreFields(withoutSignIn ? "Kategorie" : "Kategorie, Priorität") {
                    Section {
                        FieldBox("Kategorie") {
                            FormChoice(values: TicketCategory.allCases, selection: $category, minWidth: 132, identifier: "ticketCategoryChoice") { $0.title }
                        }
                        if let subcategories = options?.subcategories(of: category), !subcategories.isEmpty {
                            FormPicker("Genauer", selection: $subcategoryId) {
                                Text("Keine Angabe").tag(UUID?.none)
                                ForEach(subcategories) { Text($0.name).tag(Optional($0.id)) }
                            }
                            .accessibilityIdentifier("ticketSubcategoryPicker")
                        }
                        if !withoutSignIn {
                            FieldBox("Priorität") {
                                FormChoice(values: TicketPriority.allCases, selection: $priority, identifier: "ticketPriorityChoice") { $0.title }
                            }
                        }
                    }
                }
                Section {
                    Toggle("Technische Informationen mitsenden", isOn: $includeDiagnostics)
                        .accessibilityIdentifier("diagnosticsToggle")
                    if includeDiagnostics, let diagnostics {
                        DisclosureGroup("Anzeigen, was gesendet wird") {
                            ForEach(diagnostics.displayLines, id: \.label) { line in
                                LabeledContent(line.label, value: line.value).font(.footnote)
                            }
                        }
                        .accessibilityIdentifier("diagnosticsDisclosure")
                    }
                } footer: {
                    Text("Nie enthalten: Passwörter, PINs, Inhalte von Bauakten, Notizen, Fotos, Kunden und Adressen.")
                }
                if let error {
                    Text(error).foregroundStyle(Theme.danger).accessibilityIdentifier("ticketError")
                }
            }
            .pageTitle("Problem melden")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: onDone) }
            }
            .saveBar("Senden", disabled: title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, busy: sending, id: "sendTicketButton") { Task { await send() } }
            .alert("Meldung gesendet", isPresented: Binding(get: { sentNumber != nil }, set: { if !$0 { onDone() } })) {
                Button("Fertig", action: onDone)
            } message: {
                Text("Die IT hat Ihre Meldung \(sentNumber ?? "") erhalten.")
            }
            .alert("Meldung gespeichert", isPresented: $queued) {
                Button("Fertig", action: onDone)
            } message: {
                Text("Die Meldung wird gesendet, sobald eine Verbindung besteht. Den Stand sehen Sie unter „Meine Meldungen“.")
            }
            .task {
                category = initialCategory
                diagnostics = await model.diagnostics()
                if !withoutSignIn { options = try? await model.active?.client.helpdeskOptions() }
            }
            .onChange(of: category) { _, _ in subcategoryId = nil }
            .onChange(of: pickerItems) { _, items in
                Task {
                    var images: [Data] = []
                    for item in items {
                        // Verkleinert (3000 px, JPEG) und abseits des Hauptthreads statt in voller Größe neu zu kodieren.
                        if let data = try? await item.loadTransferable(type: Data.self), UIImage(data: data) != nil {
                            images.append(await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value)
                        }
                    }
                    attachments = images
                }
            }
        }
    }

    private func send() async {
        sending = true
        defer { sending = false }
        let ticket = NewTicket(title: title, description: details, category: category, reporterBlocked: blocked,
                               priority: blocked ? .urgent : priority, subcategoryId: withoutSignIn ? nil : subcategoryId)
        do throws(TicketError) {
            if withoutSignIn {
                sentNumber = try await model.reportWithoutSignIn(ticket, reporterName: reporterName, includeDiagnostics: includeDiagnostics)
            } else {
                try await model.report(ticket, includeDiagnostics: includeDiagnostics, attachments: attachments)
                queued = true
            }
        } catch {
            self.error = error.message
        }
    }
}
