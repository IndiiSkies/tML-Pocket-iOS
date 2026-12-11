import UIKit

// No Android runtime dependencies. Generated PNG/rawimg files retain their exact
// pixels; Core Graphics consumes rawimg as premultiplied RGBA, without multiplying twice.
@MainActor
final class PocketTexturePack {
    static let shared = PocketTexturePack()
    private let manifest: PocketTextureManifest?
    private var images: [String: CGImage] = [:]
    private var missing: Set<String> = []
    private let roots: [URL]
    private let drawingRoot: URL
    private let drawingIndex: PocketDrawnArtwork.Index?
    init() {
        let bundle = Bundle.main.bundleURL.appendingPathComponent("Assets/AndroidMobileControls")
        drawingRoot = Bundle.main.bundleURL.appendingPathComponent("Assets/PocketDrawings")
        drawingIndex = try? JSONDecoder().decode(PocketDrawnArtwork.Index.self, from: Data(contentsOf: drawingRoot.appendingPathComponent("index.json")))
        let documents = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask).first!
        roots = [documents.appendingPathComponent("mobile-controls"),
                 documents.appendingPathComponent("tModLoader-1.3/mobile-controls"), bundle]
        manifest = try? JSONDecoder().decode(PocketTextureManifest.self, from: Data(contentsOf: bundle.appendingPathComponent("manifest.json")))
    }
    func recipeImage(named name: String) -> CGImage? {
        let key = "recipe:" + name
        if let cached = images[key] { return cached }
        guard let index = drawingIndex, let image = PocketDrawnArtwork.image(named: name, root: drawingRoot, index: index) else { return nil }
        images[key] = image; return image
    }
    func draw(_ name: String, center: CGPoint, size: CGFloat, context: CGContext) -> Bool {
        guard let entry = manifest?.entry(named: name), let image = image(entry.file),
              let target = entry.drawingRect(center: center, size: size, imageSize: CGSize(width: image.width, height: image.height)) else { return false }
        let cropped: CGImage
        if let source = entry.source {
            guard let part = image.cropping(to: CGRect(x: source[0], y: source[1], width: source[2], height: source[3])) else { return false }
            cropped = part
        } else { cropped = image }
        context.saveGState(); defer { context.restoreGState() }
        context.interpolationQuality = .none
        context.translateBy(x: target.minX, y: target.maxY); context.scaleBy(x: 1, y: -1)
        context.draw(cropped, in: CGRect(origin: .zero, size: target.size))
        return true
    }
    private func image(_ file: String) -> CGImage? {
        if let cached = images[file] { return cached }
        if missing.contains(file) { return nil }
        guard !file.hasPrefix("/"), !file.split(separator: "/").contains("..") else { return nil }
        for root in roots {
            let png = root.appendingPathComponent(file)
            if let image = UIImage(contentsOfFile: png.path)?.cgImage { images[file] = image; return image }
            let raw = png.deletingPathExtension().appendingPathExtension("rawimg")
            if let bytes = try? Data(contentsOf: raw), let decoded = PocketRawImage(data: bytes),
               let provider = CGDataProvider(data: decoded.pixels as CFData),
               let image = CGImage(width: decoded.width, height: decoded.height, bitsPerComponent: 8, bitsPerPixel: 32,
                    bytesPerRow: decoded.width * 4, space: CGColorSpaceCreateDeviceRGB(),
                    bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedLast.rawValue),
                    provider: provider, decode: nil, shouldInterpolate: false, intent: .defaultIntent) {
                images[file] = image; return image
            }
        }
        if let index = drawingIndex,
           let image = PocketDrawnArtwork.image(named: (file as NSString).deletingPathExtension, root: drawingRoot, index: index) {
            images[file] = image; return image
        }
        missing.insert(file)
        return nil
    }
}
