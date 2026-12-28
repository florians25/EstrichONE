import CoreLocation
import Foundation
import ImageIO

/// Aufnahmezeit und Ort aus den Bilddaten (EXIF). Fotos aus der Mediathek stehen damit am Tag ihrer Aufnahme im Zeitstrahl.
struct PhotoOrigin {
    let date: Date?
    let location: CLLocation?

    init(_ data: Data) {
        let properties = CGImageSourceCreateWithData(data as CFData, nil)
            .flatMap { CGImageSourceCopyPropertiesAtIndex($0, 0, nil) as? [CFString: Any] } ?? [:]
        let exif = properties[kCGImagePropertyExifDictionary] as? [CFString: Any] ?? [:]
        date = (exif[kCGImagePropertyExifDateTimeOriginal] as? String)
            .flatMap { Self.date($0, offset: exif[kCGImagePropertyExifOffsetTimeOriginal] as? String) }
        let gps = properties[kCGImagePropertyGPSDictionary] as? [CFString: Any] ?? [:]
        if let latitude = gps[kCGImagePropertyGPSLatitude] as? Double, let longitude = gps[kCGImagePropertyGPSLongitude] as? Double {
            location = CLLocation(latitude: gps[kCGImagePropertyGPSLatitudeRef] as? String == "S" ? -latitude : latitude,
                                  longitude: gps[kCGImagePropertyGPSLongitudeRef] as? String == "W" ? -longitude : longitude)
        } else {
            location = nil
        }
    }

    /// „2026:12:28 09:41:00“, mit Zeitzone der Kamera („+01:00“), sonst der des Geräts. Zeiten in der Zukunft (falsch
    /// gestellte Kamera) gelten nicht.
    static func date(_ text: String, offset: String?, now: Date = .now) -> Date? {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = offset == nil ? "yyyy:MM:dd HH:mm:ss" : "yyyy:MM:dd HH:mm:ssxxx"
        guard let date = formatter.date(from: text + (offset ?? "")), date <= now else { return nil }
        return date
    }
}
