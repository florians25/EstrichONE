import ImageIO
import Testing
import UIKit
@testable import EstrichONE

@Suite("Fotos speicherschonend")
struct PhotoCompressorTests {
    private func image(width: Int, height: Int) -> UIImage {
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1
        return UIGraphicsImageRenderer(size: CGSize(width: width, height: height), format: format).image { context in
            for index in 0..<40 {
                UIColor(hue: CGFloat(index) / 40, saturation: 0.6, brightness: 0.8, alpha: 1).setFill()
                context.fill(CGRect(x: index * width / 40, y: 0, width: width / 40, height: height))
            }
        }
    }

    private func longEdge(_ data: Data) -> Int {
        let source = CGImageSourceCreateWithData(data as CFData, nil)!
        let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as! [CFString: Any]
        return max(properties[kCGImagePropertyPixelWidth] as! Int, properties[kCGImagePropertyPixelHeight] as! Int)
    }

    @Test("Große Bilder auf 3000 px, PNG/HEIC zu JPEG; kleine JPEGs bleiben unverändert")
    func limits() throws {
        let big = try #require(image(width: 6000, height: 3000).pngData())
        let prepared = PhotoCompressor.prepare(big)
        #expect(longEdge(prepared) == 3000)
        #expect(longEdge(prepared) == PhotoCompressor.maxPixelLength)
        #expect(prepared.starts(with: [0xFF, 0xD8]))

        let small = try #require(image(width: 1200, height: 900).jpegData(compressionQuality: 0.85))
        #expect(PhotoCompressor.prepare(small) == small)
    }

    @Test("Kamerafoto 12 MP: auf 3000 px verkleinert, Aufnahmezeit und GPS bleiben erhalten")
    func keepsCaptureMetadata() throws {
        let cgImage = try #require(image(width: 4032, height: 3024).cgImage)
        let output = NSMutableData()
        let destination = try #require(CGImageDestinationCreateWithData(output as CFMutableData, "public.jpeg" as CFString, 1, nil))
        let metadata: [CFString: Any] = [
            kCGImageDestinationLossyCompressionQuality: 0.85,
            kCGImagePropertyExifDictionary: [kCGImagePropertyExifDateTimeOriginal: "2026:11:20 07:15:00"] as [CFString: Any],
            kCGImagePropertyGPSDictionary: [kCGImagePropertyGPSLatitude: 48.5, kCGImagePropertyGPSLatitudeRef: "N",
                                            kCGImagePropertyGPSLongitude: 12.1, kCGImagePropertyGPSLongitudeRef: "E"] as [CFString: Any],
        ]
        CGImageDestinationAddImage(destination, cgImage, metadata as CFDictionary)
        #expect(CGImageDestinationFinalize(destination))

        let prepared = PhotoCompressor.prepare(output as Data)
        #expect(longEdge(prepared) == 3000)
        let source = try #require(CGImageSourceCreateWithData(prepared as CFData, nil))
        let properties = try #require(CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any])
        let exif = properties[kCGImagePropertyExifDictionary] as? [CFString: Any]
        #expect(exif?[kCGImagePropertyExifDateTimeOriginal] as? String == "2026:11:20 07:15:00")
        #expect(exif?[kCGImagePropertyExifPixelXDimension] as? Int == 3000)
        let gps = properties[kCGImagePropertyGPSDictionary] as? [CFString: Any]
        #expect((gps?[kCGImagePropertyGPSLatitude] as? Double).map { abs($0 - 48.5) < 0.001 } == true)
    }

    @Test("Zielgröße: Seitenverhältnis bleibt, nie vergrößert")
    func targetSize() {
        #expect(PhotoCompressor.targetSize(width: 8064, height: 6048, maxEdge: 3000) == CGSize(width: 3000, height: 2250))
        #expect(PhotoCompressor.targetSize(width: 6048, height: 8064, maxEdge: 3000) == CGSize(width: 2250, height: 3000))
        #expect(PhotoCompressor.targetSize(width: 1200, height: 900, maxEdge: 3000) == CGSize(width: 1200, height: 900))
        #expect(PhotoCompressor.targetSize(width: 0, height: 900, maxEdge: 3000) == .zero)
    }

    @Test("Kamerabild: früh auf 3000 px verkleinert, als JPEG, Ausrichtung in den Pixeln")
    func cameraImage() throws {
        let big = image(width: 6000, height: 4000)
        let jpeg = try #require(PhotoCompressor.jpeg(from: big))
        #expect(jpeg.starts(with: [0xFF, 0xD8]))
        #expect(longEdge(jpeg) == 3000)

        // Hochformat aus dem Kamerasensor: Pixel quer, Ausrichtung „rechts“; das Ergebnis steht aufrecht.
        let cgImage = try #require(image(width: 400, height: 200).cgImage)
        let rotated = UIImage(cgImage: cgImage, scale: 1, orientation: .right)
        let upright = try #require(PhotoCompressor.jpeg(from: rotated))
        let source = try #require(CGImageSourceCreateWithData(upright as CFData, nil))
        let properties = try #require(CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any])
        #expect(properties[kCGImagePropertyPixelWidth] as? Int == 200)
        #expect(properties[kCGImagePropertyPixelHeight] as? Int == 400)

        let small = try #require(PhotoCompressor.jpeg(from: image(width: 800, height: 600)))
        #expect(longEdge(small) == 800)
    }

    @Test("Vorschaubild ohne Dekodieren in voller Größe")
    func thumbnail() throws {
        let data = try #require(image(width: 4032, height: 3024).jpegData(compressionQuality: 0.8))
        let thumb = try #require(PhotoCompressor.thumbnail(data, maxPixelSize: 160))
        #expect(max(thumb.size.width * thumb.scale, thumb.size.height * thumb.scale) == 160)
        #expect(PhotoCompressor.thumbnail(Data([0, 1, 2]), maxPixelSize: 160) == nil)
    }
}
