import Foundation
import CoreGraphics
import zlib

// Cached assets come from the imported PC game's DynamicSpriteFont exporter;
// recipes are the launcher's original touch-drawings.json assets. No APK lookup.
final class PocketGameplayAssets {
    let fontRoot: URL
    let artworkRoot: URL
    let artworkIndex: PocketDrawnArtwork.Index
    let gameTexture: (String) throws -> CGImage
    init(fontRoot: URL, artworkRoot: URL, gameTexture: @escaping (String) throws -> CGImage) throws {
        self.fontRoot = fontRoot; self.artworkRoot = artworkRoot; self.gameTexture = gameTexture
        artworkIndex = try JSONDecoder().decode(PocketDrawnArtwork.Index.self, from: Data(contentsOf: artworkRoot.appendingPathComponent("index.json")))
    }
    func makeRenderer() throws -> PocketGameplayRenderer {
        var fonts: [PocketGameFont: PocketBitmapFont] = [:]
        for kind in [PocketGameFont.body, .display] {
            fonts[kind] = try PocketBitmapFont(data: Data(contentsOf: fontRoot.appendingPathComponent(kind.rawValue + "/font.index"), options: .mappedIfSafe))
        }
        return PocketGameplayRenderer(fonts: fonts) { [self] asset in
            if asset.hasPrefix(PocketInventoryPNG.prefix) { return try PocketInventoryPNG.image(asset) }
            if asset.hasPrefix("Fonts/") {
                // Only renderer-generated font paths reach this branch. Reject
                // arbitrary relative paths before reading the imported cache.
                let components = String(asset.dropFirst(6)).split(separator: "/").map(String.init)
                guard components.count == 2, PocketGameFont(rawValue: components[0]) != nil,
                      let page = Int(components[1]), page >= 0, page < 1024 else { throw PocketGameplayRenderError.missingTexture(asset) }
                let rawURL = fontRoot.appendingPathComponent("\(components[0])/\(components[1]).rawimg")
                let packedURL = rawURL.appendingPathExtension("zlib")
                let data: Data
                if FileManager.default.fileExists(atPath: packedURL.path) {
                    let packed = try Data(contentsOf: packedURL, options: .mappedIfSafe)
                    guard packed.count >= 5 else { throw PocketGameplayRenderError.corruptTexture(asset) }
                    let length = Int(packed[0]) | Int(packed[1]) << 8 | Int(packed[2]) << 16 | Int(packed[3]) << 24
                    guard length >= 12, length <= 64 * 1024 * 1024 + 12 else { throw PocketGameplayRenderError.corruptTexture(asset) }
                    var output = Data(count: length), written = uLongf(length)
                    let code = output.withUnsafeMutableBytes { dst in
                        packed.withUnsafeBytes { src in
                            uncompress(dst.bindMemory(to: Bytef.self).baseAddress!, &written, src.bindMemory(to: Bytef.self).baseAddress!.advanced(by: 4), uLong(packed.count - 4))
                        }
                    }
                    guard code == Z_OK, written == length else { throw PocketGameplayRenderError.corruptTexture(asset) }
                    data = output
                } else { data = try Data(contentsOf: rawURL, options: .mappedIfSafe) }
                guard let raw = PocketRawImage(data: data), let provider = CGDataProvider(data: raw.pixels as CFData),
                      let image = CGImage(width: raw.width, height: raw.height, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: raw.width * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGBitmapInfo(rawValue: CGBitmapInfo.byteOrder32Big.rawValue | CGImageAlphaInfo.premultipliedLast.rawValue), provider: provider, decode: nil, shouldInterpolate: true, intent: .defaultIntent) else { throw PocketGameplayRenderError.corruptTexture(asset) }
                return image
            }
            if artworkIndex.sizes[asset] != nil {
                guard let image = PocketDrawnArtwork.image(named: asset, root: artworkRoot, index: artworkIndex) else { throw PocketGameplayRenderError.corruptTexture(asset) }
                return image
            }
            return try gameTexture(asset)
        }
    }
}
