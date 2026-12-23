import Foundation

/// Wetter von heute für die Startseite (vom Server; Quelle Deutscher Wetterdienst).
public struct WeatherToday: Codable, Equatable, Sendable {
    public let condition: String
    public let text: String
    public let temperature: Int
    public let low: Int?
    public let high: Int?
    public let rainChance: Int?
    public let place: String?
    public let source: String?

    public init(condition: String, text: String, temperature: Int, low: Int? = nil, high: Int? = nil, rainChance: Int? = nil, place: String? = nil,
                source: String? = nil) {
        self.condition = condition
        self.text = text
        self.temperature = temperature
        self.low = low
        self.high = high
        self.rainChance = rainChance
        self.place = place
        self.source = source
    }

    public var symbol: String {
        switch condition {
        case "sunny": "sun.max.fill"
        case "partlyCloudy": "cloud.sun.fill"
        case "fog": "cloud.fog.fill"
        case "rain": "cloud.rain.fill"
        case "snow": "cloud.snow.fill"
        case "thunderstorm": "cloud.bolt.rain.fill"
        case "wind": "wind"
        default: "cloud.fill"
        }
    }

    /// „4 °C“
    public var temperatureText: String { "\(temperature)\u{00A0}°C" }

    /// „1 bis 6 °C, Regen 70 %“; ohne Angaben `nil`. Regen erst ab 20 %.
    public var detailText: String? {
        var parts: [String] = []
        if let low, let high { parts.append(low == high ? "\(low)\u{00A0}°C" : "\(low) bis \(high)\u{00A0}°C") }
        if let rainChance, rainChance >= 20 { parts.append("Regen \(rainChance)\u{00A0}%") }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }
}

extension AuthorizedClient {
    /// Wetter an der Baustelle, ohne Angabe am Lager. `nil`: ausgeschaltet, ohne Standort, ohne Verbindung oder älterer Server.
    public func weatherToday(bauakteId: UUID?) async -> WeatherToday? {
        let query = bauakteId.map { [URLQueryItem(name: "bauakteId", value: $0.key)] } ?? []
        return try? await get("weather/today", query: query)
    }
}
