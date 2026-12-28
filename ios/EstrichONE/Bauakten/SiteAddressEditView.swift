import CoreLocation
import EstrichCore
import SwiftUI

/// Straße, PLZ und Ort in denselben großen Eingaben wie bei der Anlage einer Bauakte und in „Basisdaten erfassen“.
struct AddressInputs: View {
    @Binding var street: String
    @Binding var postalCode: String
    @Binding var city: String
    /// Präfix der Bezeichner für Oberflächentests (z. B. „siteAddress“ ergibt „siteAddressStreet“).
    let identifier: String

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            BasicsInputLabel(title: "Straße und Hausnummer")
            TextField("z. B. Birkenweg 14", text: $street)
                .textContentType(.fullStreetAddress)
                .basicsTextInput()
                .accessibilityIdentifier("\(identifier)Street")
            HStack(alignment: .top, spacing: Space.s) {
                VStack(alignment: .leading, spacing: Space.s) {
                    BasicsInputLabel(title: "PLZ")
                    TextField("PLZ", text: $postalCode)
                        .keyboardType(.numberPad)
                        .textContentType(.postalCode)
                        .basicsTextInput()
                        .accessibilityIdentifier("\(identifier)PostalCode")
                }
                .frame(maxWidth: 120)
                VStack(alignment: .leading, spacing: Space.s) {
                    BasicsInputLabel(title: "Ort")
                    TextField("Ort", text: $city)
                        .textContentType(.addressCity)
                        .basicsTextInput()
                        .accessibilityIdentifier("\(identifier)City")
                }
            }
        }
        .padding(.vertical, Space.xs)
        .onChange(of: street) { _, value in if value.count > 200 { street = String(value.prefix(200)) } }
        .onChange(of: postalCode) { _, value in if value.count > 10 { postalCode = String(value.prefix(10)) } }
        .onChange(of: city) { _, value in if value.count > 100 { city = String(value.prefix(100)) } }
    }

    /// Leere Eingaben gelten als „keine Angabe“.
    static func clean(_ value: String) -> String? {
        let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }
}

/// Baustellenadresse einer Bauakte bearbeiten (Recht „Bauakten bearbeiten“ wie im Web): Straße, PLZ, Ort und auf Wunsch der
/// aktuelle Standort. Gespeichert wird über den Abgleich (offline möglich, Konflikte wie bei den Basisdaten). Danach ermittelt
/// der Server den Standort aus der Adresse, sofern er nicht von Hand gesetzt wurde.
struct SiteAddressEditView: View {
    let bauakte: Bauakte
    /// Bestätigung bzw. `nil`, wenn nichts geändert oder abgebrochen.
    let onDone: (String?) -> Void

    @Environment(AppModel.self) private var model
    @State private var street = ""
    @State private var postalCode = ""
    @State private var city = ""
    @State private var coordinate: CLLocationCoordinate2D?
    @State private var loaded = false
    @State private var saving = false
    @State private var locating = false
    @State private var locationHint: String?
    @State private var error: String?
    @State private var confirmsCancel = false
    @State private var location = LocationProvider()

    /// Von Hand gesetzter Standort (wie die Anzeige „Von Hand festgelegt“, auch ältere Stände ohne Herkunft): bleibt erhalten.
    private var hasManualLocation: Bool { bauakte.hasLocation && bauakte.locationSource != .address }

    private var hasChanges: Bool {
        AddressInputs.clean(street) != AddressInputs.clean(bauakte.street ?? "")
            || AddressInputs.clean(postalCode) != AddressInputs.clean(bauakte.postalCode ?? "")
            || AddressInputs.clean(city) != AddressInputs.clean(bauakte.city ?? "")
            || coordinate != nil
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    VStack(alignment: .leading, spacing: Space.s) {
                        Button {
                            Task { await useCurrentLocation() }
                        } label: {
                            ActionLabel("Aktuellen Standort übernehmen", systemImage: "location.fill", isBusy: locating)
                        }
                        .estrichButton(.secondary, size: .regular, fullWidth: true)
                        .disabled(locating)
                        .accessibilityIdentifier("siteAddressUseLocation")
                        if let locationHint {
                            Text(locationHint)
                                .font(Typo.meta)
                                .foregroundStyle(Theme.textSecondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    .fullRowSeparator()
                    .padding(.vertical, Space.xs)
                    AddressInputs(street: $street, postalCode: $postalCode, city: $city, identifier: "siteAddress")
                } header: {
                    Text("Adresse der Baustelle")
                } footer: {
                    Text(footer)
                }
            }
            .errorBanner($error, identifier: "siteAddressError")
            .navigationTitle("Adresse")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { if hasChanges { confirmsCancel = true } else { onDone(nil) } }
                        .accessibilityIdentifier("siteAddressCancel")
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await save() } }
                        .disabled(saving)
                        .accessibilityIdentifier("siteAddressSave")
                }
            }
            .confirmationDialog("Änderungen verwerfen?", isPresented: $confirmsCancel, titleVisibility: .visible) {
                Button("Änderungen verwerfen", role: .destructive) { onDone(nil) }
                Button("Weiter bearbeiten", role: .cancel) {}
            }
            .onAppear {
                guard !loaded else { return }
                loaded = true
                street = bauakte.street ?? ""
                postalCode = bauakte.postalCode ?? ""
                city = bauakte.city ?? ""
            }
        }
        .fullEditSheet()
        .interactiveDismissDisabled(hasChanges)
    }

    private var footer: String {
        if coordinate != nil {
            return "Der aktuelle Standort wird als Standort der Baustelle gespeichert. Übertragen wird, sobald eine Verbindung besteht."
        }
        if hasManualLocation {
            return "Der Standort wurde von Hand gesetzt und bleibt erhalten. Übertragen wird, sobald eine Verbindung besteht."
        }
        return "Nach dem Sichern ermittelt der Server den Standort aus der Adresse. Übertragen wird, sobald eine Verbindung besteht."
    }

    private func useCurrentLocation() async {
        locating = true
        defer { locating = false }
        do throws(LocationProvider.Failure) {
            let current = try await location.currentLocation()
            coordinate = current.coordinate
            if let address = await location.address(for: current) {
                street = address.street ?? street
                postalCode = address.postalCode ?? postalCode
                city = address.city ?? city
                locationHint = "Adresse aus dem Standort übernommen. Bitte prüfen."
            } else {
                locationHint = "Standort übernommen. Die Adresse kann ohne Verbindung nicht ermittelt werden."
            }
        } catch .denied {
            locationHint = "Kein Zugriff auf den Standort. Die Adresse kann von Hand eingegeben werden."
        } catch {
            locationHint = "Der Standort konnte nicht bestimmt werden."
        }
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        guard hasChanges else {
            onDone(nil)
            return
        }
        saving = true
        defer { saving = false }
        var changes: [String: JSONValue] = [:]
        let fields: [(String, String, String?)] = [("street", street, bauakte.street), ("postalCode", postalCode, bauakte.postalCode),
                                                   ("city", city, bauakte.city)]
        for (key, value, current) in fields where AddressInputs.clean(value) != AddressInputs.clean(current ?? "") {
            changes[key] = JSONValue(AddressInputs.clean(value))
        }
        if let coordinate {
            changes["latitude"] = .number(coordinate.latitude)
            changes["longitude"] = .number(coordinate.longitude)
        }
        do {
            try await service.update(bauakte.id, changes: changes)
            model.active?.sync?.localChangeMade()
            onDone(coordinate == nil && !hasManualLocation
                   ? "Adresse gespeichert. Der Standort wird aus der Adresse ermittelt."
                   : "Adresse gespeichert")
        } catch {
            self.error = BauakteError.from(error).message
        }
    }
}

/// Anschrift eines Kunden auf der Kundenkarte bearbeiten (Recht „Kunden bearbeiten“ wie im Web). Gesendet werden nur die
/// geänderten Felder über den Abgleich (offline möglich, Konflikte wie beim Bearbeiten des Kunden); den Abgleich mit Lexware
/// Office übernimmt der Server.
struct CustomerAddressEditView: View {
    let contact: Contact
    let onDone: (Bool) -> Void

    @Environment(AppModel.self) private var model
    @State private var street = ""
    @State private var postalCode = ""
    @State private var city = ""
    @State private var loaded = false
    @State private var saving = false
    @State private var error: String?
    @State private var confirmsCancel = false

    private var hasChanges: Bool {
        AddressInputs.clean(street) != AddressInputs.clean(contact.street ?? "")
            || AddressInputs.clean(postalCode) != AddressInputs.clean(contact.postalCode ?? "")
            || AddressInputs.clean(city) != AddressInputs.clean(contact.city ?? "")
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    AddressInputs(street: $street, postalCode: $postalCode, city: $city, identifier: "customerAddress")
                } header: {
                    Text("Anschrift des Kunden")
                } footer: {
                    Text("Übertragen wird, sobald eine Verbindung besteht. Rechnungs- und Lieferanschrift pflegt das Büro.")
                }
            }
            .errorBanner($error, identifier: "customerAddressError")
            .navigationTitle("Anschrift")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { if hasChanges { confirmsCancel = true } else { onDone(false) } }
                        .accessibilityIdentifier("customerAddressCancel")
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await save() } }
                        .disabled(saving)
                        .accessibilityIdentifier("customerAddressSave")
                }
            }
            .confirmationDialog("Änderungen verwerfen?", isPresented: $confirmsCancel, titleVisibility: .visible) {
                Button("Änderungen verwerfen", role: .destructive) { onDone(false) }
                Button("Weiter bearbeiten", role: .cancel) {}
            }
            .onAppear {
                guard !loaded else { return }
                loaded = true
                street = contact.street ?? ""
                postalCode = contact.postalCode ?? ""
                city = contact.city ?? ""
            }
        }
        .fullEditSheet()
        .interactiveDismissDisabled(hasChanges)
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        guard hasChanges else {
            onDone(false)
            return
        }
        saving = true
        defer { saving = false }
        var edit = CustomerEdit(contact)
        edit.street = street
        edit.postalCode = postalCode
        edit.city = city
        do throws(BauakteError) {
            _ = try await service.saveCustomer(edit, id: contact.id)
            model.active?.sync?.localChangeMade()
            onDone(true)
        } catch {
            self.error = error.message
        }
    }
}
