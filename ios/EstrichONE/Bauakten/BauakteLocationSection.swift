import EstrichCore
import MapKit
import SwiftUI

/// Standort der Baustelle in der Übersicht: Herkunft des Standorts und
/// Hinweise zur automatischen Ermittlung aus der Baustellenadresse. „Standort aus Adresse übernehmen“ fragt den Server
/// (online) und gleicht danach ab.
struct BauakteLocationSection: View {
    let bauakte: Bauakte
    let canEdit: Bool
    /// Nach erfolgreicher Übernahme: abgleichen und neu laden; liefert die Meldung für den Hinweisbalken.
    let fromAddress: () async -> String?

    @State private var working = false
    @State private var message: String?

    var body: some View {
        let status = SiteLocationStatus(bauakte, canEdit: canEdit)
        // Die Karte steht im Kopf der Bauakte; hier nur, was zum Standort noch zu tun ist.
        if status.hint != nil || (!bauakte.hasLocation && status.text != nil) {
            Section {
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

/// Kleine Karte im Kopf der Bauakte; Antippen öffnet die Karten-App mit der Route. Ohne Kartenpunkt entfällt sie.
struct BauakteMapTile: View {
    let bauakte: Bauakte
    var width: CGFloat = 112
    var height: CGFloat = 112
    @Environment(\.openURL) private var openURL

    var body: some View {
        if let latitude = bauakte.latitude, let longitude = bauakte.longitude {
            let coordinate = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
            let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
            Button { if let url = MapsLink.url(for: bauakte) { openURL(url) } } label: {
                VStack(spacing: Space.xs) {
                    Map(initialPosition: .region(MKCoordinateRegion(center: coordinate, latitudinalMeters: 500, longitudinalMeters: 500)),
                        interactionModes: []) {
                        Marker("", coordinate: coordinate).tint(Theme.accentFill)
                    }
                    .id("\(latitude),\(longitude)")
                    .allowsHitTesting(false)
                    .frame(width: width, height: height)
                    .clipShape(shape)
                    .overlay(shape.strokeBorder(Theme.separator, lineWidth: 1))
                    Text("Karten öffnen")
                        .font(Typo.metaStrong)
                        .foregroundStyle(Theme.accent)
                        .lineLimit(1)
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Karte der Baustelle")
            .accessibilityHint("Öffnet die Route in Karten")
            .accessibilityIdentifier("bauakteLocationMap")
        }
    }
}
