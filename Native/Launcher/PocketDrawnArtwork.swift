import Foundation
import CoreGraphics

// The original path recipes are compiled losslessly into vector PDF pages at
// build time. Runtime drawing uses Core Graphics, with no Kotlin/Android runtime.
enum PocketDrawnArtwork {
    struct Index: Decodable { let sizes: [String: [Int]] }
    static func image(named name: String, root: URL, index: Index) -> CGImage? {
        guard !name.hasPrefix("/"), !name.split(separator: "/").contains(".."),
              let size = index.sizes[name], size.count == 2,
              size[0] > 0, size[1] > 0, size[0] <= 4096, size[1] <= 4096,
              let pdf = CGPDFDocument(root.appendingPathComponent(name + ".pdf") as CFURL), let page = pdf.page(at: 1),
              let context = CGContext(data: nil, width: size[0], height: size[1], bitsPerComponent: 8, bytesPerRow: size[0] * 4,
                  space: CGColorSpaceCreateDeviceRGB(),
                  bitmapInfo: CGBitmapInfo.byteOrder32Big.rawValue | CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        context.setAllowsAntialiasing(true); context.setShouldAntialias(true)
        // getDrawingTransform centers smaller PDF pages without upscaling on
        // Core Graphics. SVG-to-PDF uses 72-point units, while recipes use pixels.
        // Map the media box explicitly so a 64px recipe occupies all 64 pixels.
        let box = page.getBoxRect(.mediaBox)
        guard box.width > 0, box.height > 0 else { return nil }
        context.scaleBy(x: CGFloat(size[0]) / box.width, y: CGFloat(size[1]) / box.height)
        context.translateBy(x: -box.minX, y: -box.minY)
        context.drawPDFPage(page)
        return context.makeImage()
    }
}
