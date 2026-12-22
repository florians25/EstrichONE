import EstrichCore
import MapKit
import SwiftUI

/// Standort der Baustelle in der Übersicht: Karte mit Markierung (Tippen startet die Route), Herkunft des Standorts und
/// Hinweise zur automatischen Ermittlung aus der Baustellenadresse. „Standort aus Adresse übernehmen“ fragt den Server
/// (online) und gleicht danach ab.
struct BauakteLocationSection: View {
    let bauakte: Bauakte
    let canEdit: Bool
    /// Nach erfolgreicher Übernahme: abgleichen und neu laden; liefert die Meldung für den Hinweisbalken.
    let fromAddress: () async -> String?

    @Environment(\.openURL) private var openURL
    @State private var working = false
    @State private var message: String?

    var body: some View {
        let status = SiteLocationStatus(bauakte, canEdit: canEdit)
        if bauakte.hasLocation || status.hint != nil || status.text != nil {
            Section {
                if let latitude = bauakte.latitude, let longitude = bauakte.longitude {
                    let coordinate = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
                    Map(initialPosition: .region(MKCoordinateRegion(center: coordinate, latitudinalMeters: 600, longitudinalMeters: 600)),
                        interactionModes: []) {
                        Marker(bauakte.title, coordinate: coordinate)
                    }
                    .id("\(latitude),\(longitude)")
                    .frame(height: 110)
                    .listRowInsets(EdgeInsets())
                    .accessibilityLabel("Karte der Baustelle")
                    .accessibilityHint("Startet die Route in Karten")
                    .accessibilityAddTraits(.isButton)
                    .onTapGesture { if let url = MapsLink.url(for: bauakte) { openURL(url) } }
                    .accessibilityIdentifier("bauakteLocationMap")
                }
                if !bauakte.hasLocation, let text = status.text {
                    Label(text, systemImage: "clock")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                        .accessibilityIdentifier("bauakteLocationText")
                }
                if let hint = status.hint {
                    Label(hint, systemImage: status.severity == .warning ? "exclamationmark.triangle" : "info.circle")
                        .font(Typo.subhead)
                        .foregroundStyle(status.severity == .warning ? Theme.warning : Theme.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("bauakteLocationHint")
                }
                if let action = status.action {
                    Button {
                        Task {
                            working = true
                            message = await fromAddress()
                            working = false
                        }
                    } label: {
                        HStack {
                            Text(action).font(Typo.subhead)
                            if working {
                                Spacer()
                                ProgressView()
                            }
                        }
                    }
                    .disabled(working)
                    .accessibilityIdentifier("bauakteLocationFromAddress")
                }
                if let message {
                    Text(message)
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                }
            } header: {
                // Herkunft neben der Überschrift statt in einer eigenen Zeile.
                HStack(alignment: .firstTextBaseline) {
                    Text("Standort")
                    Spacer()
                    if bauakte.hasLocation, let text = status.text {
                        Text(text)
                            .font(Typo.meta)
                            .foregroundStyle(Theme.textSecondary)
                            .textCase(nil)
                            .accessibilityIdentifier("bauakteLocationText")
                    }
                }
            }
        }
    }
}
