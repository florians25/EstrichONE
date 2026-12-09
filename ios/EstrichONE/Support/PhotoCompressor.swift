import EstrichCore
import Foundation
import ImageIO
import UIKit
import UniformTypeIdentifiers

/// Fotos speicherschonend, aber scharf ablegen (`MediaLimits`, docs/speicher.md): lange Kante höchstens 3000 px,
/// JPEG mit Qualität 0,78, Ausrichtung angewendet, Aufnahmedaten (EXIF mit Aufnahmezeit, GPS, TIFF, IPTC) bleiben
/// erhalten. Kamerafotos (12 MP, rund 3–4 MB) werden so zu rund 1–1,5 MB – noch vor dem Speichern auf dem Gerät und dem
/// Upload. Bereits kleine JPEGs bleiben unverändert (kein zweites Komprimieren). HEIC aus der Mediathek wird zu JPEG
/// (Web, Berichte und PDF überall lesbar; der Server erzeugt aus HEIC nicht zuverlässig Vorschaustufen).
enum PhotoCompressor {
    static var maxPixelLength: Int { MediaLimits.photoMaxEdge }
    static var quality: Double { MediaLimits.photoQuality }

    static func prepare(_ data: Data) -> Data {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil),
              let type = CGImageSourceGetType(source) as String?,
              let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any] else { return data }
        let longEdge = max(properties[kCGImagePropertyPixelWidth] as? Int ?? 0, properties[kCGImagePropertyPixelHeight] as? Int ?? 0)
        let isJPEG = type == UTType.jpeg.identifier
        guard MediaLimits.photoNeedsReencoding(isJPEG: isJPEG, longEdge: longEdge, bytes: data.count) else { return data }

        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceThumbnailMaxPixelSize: MediaLimits.photoTargetEdge(longEdge: longEdge),
        ]
        guard let image = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary) else { return data }
        let output = NSMutableData()
        guard let destination = CGImageDestinationCreateWithData(output as CFMutableData, UTType.jpeg.identifier as CFString, 1, nil) else {
            return data
        }
        var metadata: [CFString: Any] = [kCGImageDestinationLossyCompressionQuality: quality]
        for key in [kCGImagePropertyGPSDictionary, kCGImagePropertyIPTCDictionary] {
            if let value = properties[key] { metadata[key] = value }
        }
        // Aufnahmezeit, Kamera usw. bleiben; die Pixelmaße beschreiben das verkleinerte Bild.
        if var exif = properties[kCGImagePropertyExifDictionary] as? [CFString: Any] {
            exif[kCGImagePropertyExifPixelXDimension] = image.width
            exif[kCGImagePropertyExifPixelYDimension] = image.height
            metadata[kCGImagePropertyExifDictionary] = exif
        }
        // Die Drehung steckt jetzt in den Pixeln.
        var tiff = properties[kCGImagePropertyTIFFDictionary] as? [CFString: Any] ?? [:]
        tiff[kCGImagePropertyTIFFOrientation] = 1
        metadata[kCGImagePropertyTIFFDictionary] = tiff
        metadata[kCGImagePropertyOrientation] = 1
        CGImageDestinationAddImage(destination, image, metadata as CFDictionary)
        guard CGImageDestinationFinalize(destination) else { return data }
        let result = output as Data
        return isJPEG && longEdge <= maxPixelLength && result.count >= data.count ? data : result
    }

    /// Zielgröße beim Verkleinern: Seitenverhältnis bleibt, die lange Kante höchstens `maxEdge`, nie vergrößert.
    static func targetSize(width: CGFloat, height: CGFloat, maxEdge: CGFloat) -> CGSize {
        guard width > 0, height > 0, maxEdge > 0 else { return .zero }
        let scale = min(1, maxEdge / max(width, height))
        return CGSize(width: max(1, (width * scale).rounded()), height: max(1, (height * scale).rounded()))
    }

    /// Bild der Systemkamera oder des Dokumentenscanners früh verkleinert als JPEG (Ausrichtung in den Pixeln). Ein
    /// 48-MP-Foto würde sonst in voller Größe dekodiert und kodiert (rund 200 MB Arbeitsspeicher je Bild); bei mehreren
    /// Bildern beendet das System die App. Läuft auch abseits des Hauptthreads.
    static func jpeg(from image: UIImage, maxPixelLength: Int = MediaLimits.photoMaxEdge, quality: Double = 0.9) -> Data? {
        autoreleasepool {
            let size = targetSize(width: image.size.width * image.scale, height: image.size.height * image.scale,
                                  maxEdge: CGFloat(maxPixelLength))
            guard size.width >= 1, size.height >= 1 else { return nil }
            let format = UIGraphicsImageRendererFormat()
            format.scale = 1
            format.opaque = true
            let rendered = UIGraphicsImageRenderer(size: size, format: format).image { _ in
                image.draw(in: CGRect(origin: .zero, size: size))
            }
            return rendered.jpegData(compressionQuality: quality)
        }
    }

    /// Kleines Vorschaubild direkt aus den Bilddaten, ohne das Bild in voller Größe zu dekodieren.
    static func thumbnail(_ data: Data, maxPixelSize: Int) -> UIImage? {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil) else { return nil }
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceShouldCacheImmediately: true,
            kCGImageSourceThumbnailMaxPixelSize: max(1, maxPixelSize),
        ]
        guard let image = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary) else { return nil }
        return UIImage(cgImage: image)
    }
}
