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

/// Kopf der Bauakte: Nummer, Bauvorhaben, Adresse in einer Zeile, darunter Status und „Karten öffnen“; rechts bündig bis zum Rand
/// die Karte. Antippen der Karte öffnet die Route, Antippen der Adresse ändert sie (nur mit Recht).
struct BauakteHeadCard<Status: View, Chips: View, Actions: View>: View {
    let bauakte: Bauakte
    let canEdit: Bool
    let mapWidth: CGFloat
    let editAddress: () -> Void
    @ViewBuilder let status: () -> Status
    /// Wunschtermin und Priorität, falls angegeben.
    @ViewBuilder let chips: () -> Chips
    /// Schnellzugriffe in einer Zeile unter der Adresse (`HeadActionRow`).
    @ViewBuilder let actions: () -> Actions

    @Environment(\.openURL) private var openURL
    @Environment(\.dynamicTypeSize) private var typeSize

    private var showsMap: Bool { bauakte.hasLocation && !typeSize.isAccessibilitySize }

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.l, style: .continuous)
        VStack(spacing: 0) {
            texts
                .padding(.vertical, 12)
                .padding(.horizontal, 15)
                .padding(.trailing, showsMap ? mapWidth : 0)
                .frame(maxWidth: .infinity, minHeight: 118, alignment: .leading)
                .overlay(alignment: .trailing) { if showsMap { map.frame(width: mapWidth).clipped() } }
            Theme.separator.frame(height: 1)
            actions()
        }
        .background(Theme.surface)
        .clipShape(shape)
        .overlay(shape.strokeBorder(Theme.separator, lineWidth: 1).allowsHitTesting(false))
    }

    private var texts: some View {
        VStack(alignment: .leading, spacing: 3) {
            HStack(spacing: Space.s) {
                Text(bauakte.number ?? "Neu, noch ohne Nummer")
                    .font(Typo.meta.monospacedDigit())
                    .foregroundStyle(Theme.textSecondary)
                    .accessibilityIdentifier("bauakteNumber")
                SyncStateBadge(state: bauakte.syncState)
            }
            title
            address
            HStack(spacing: Space.m) {
                status()
                if let url = MapsLink.url(for: bauakte) {
                    Button { openURL(url) } label: {
                        Label("Karten öffnen", systemImage: "arrow.up.right.square")
                            .labelStyle(TightLabelStyle())
                            .font(Typo.metaStrong)
                            .foregroundStyle(Theme.accent)
                            .lineLimit(1)
                            .frame(minHeight: Size.minTap)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.borderless)
                    .accessibilityHint("Öffnet die Route in Karten")
                    .accessibilityIdentifier("bauakteOpenMaps")
                }
            }
            .fixedSize(horizontal: false, vertical: true)
            .padding(.bottom, -Space.s)
            chips()
        }
    }

    /// Passt der Name nicht in eine Zeile, zuerst etwas kleiner, dann mehrzeilig.
    private var title: some View {
        ViewThatFits(in: .horizontal) {
            Text(bauakte.title).font(.title3.weight(.bold)).lineLimit(1)
            Text(bauakte.title).font(.headline.weight(.bold)).lineLimit(1)
            Text(bauakte.title).font(.headline.weight(.bold)).fixedSize(horizontal: false, vertical: true)
        }
        .foregroundStyle(Theme.textPrimary)
        .accessibilityAddTraits(.isHeader)
        .accessibilityIdentifier("bauakteTitle")
    }

    private var address: some View {
        Button(action: editAddress) {
            let line = bauakte.addressLine ?? "Adresse ergänzen"
            HStack(spacing: Space.s) {
                ViewThatFits(in: .horizontal) {
                    Text(line).lineLimit(1)
                    // Zu lang für eine Zeile: Straße und Ort untereinander, der Ort wird nicht getrennt.
                    Text(line.replacingOccurrences(of: ", ", with: "\n")).fixedSize(horizontal: false, vertical: true)
                }
                if canEdit { EditMark(size: 22) }
            }
            .font(Typo.meta)
            .multilineTextAlignment(.leading)
            .foregroundStyle(bauakte.addressLine == nil ? Theme.warning : Theme.textSecondary)
            .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .allowsHitTesting(canEdit)
        .accessibilityHint(canEdit ? "Baustellenadresse bearbeiten" : "")
        .accessibilityIdentifier("bauakteAddress")
    }

    @ViewBuilder
    private var map: some View {
        if let latitude = bauakte.latitude, let longitude = bauakte.longitude {
            let point = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
            Button { if let url = MapsLink.url(for: bauakte) { openURL(url) } } label: {
                Map(initialPosition: .region(MKCoordinateRegion(center: point, latitudinalMeters: 500, longitudinalMeters: 500)),
                    interactionModes: []) {
                    Marker("", coordinate: point).tint(Theme.accentFill)
                }
                .mapStyle(.standard(pointsOfInterest: .excludingAll))
                .id("\(latitude),\(longitude)")
                .allowsHitTesting(false)
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Karte der Baustelle")
            .accessibilityHint("Öffnet die Route in Karten")
            .accessibilityIdentifier("bauakteLocationMap")
        }
    }
}
