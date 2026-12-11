import Foundation
import CoreGraphics

// Matches DefaultControlTextures.TryDraw: crop first, fit the longest side,
// then apply the manifest's control-relative offset and scale.
struct PocketTextureManifest: Decodable {
    struct Entry: Decodable {
        let file: String
        let source: [Int]?
        let offset: [Double]?
        let scale: Double?
        func drawingRect(center: CGPoint, size: CGFloat, imageSize: CGSize) -> CGRect? {
            let crop: CGRect
            if let source = source {
                guard source.count == 4, source[0] >= 0, source[1] >= 0, source[2] > 0, source[3] > 0 else { return nil }
                crop = CGRect(x: source[0], y: source[1], width: source[2], height: source[3])
            } else { crop = CGRect(origin: .zero, size: imageSize) }
            guard CGRect(origin: .zero, size: imageSize).contains(crop), size > 0 else { return nil }
            let multiplier = CGFloat(scale ?? 1)
            guard multiplier.isFinite, multiplier > 0, offset == nil || offset?.count == 2 else { return nil }
            let dx = CGFloat(offset?.first ?? 0), dy = CGFloat(offset?.last ?? 0)
            guard dx.isFinite, dy.isFinite else { return nil }
            let factor = size * multiplier / max(crop.width, crop.height)
            let width = crop.width * factor, height = crop.height * factor
            return CGRect(x: center.x + dx * size - width / 2, y: center.y + dy * size - height / 2, width: width, height: height)
        }
    }
    let formatVersion: Int
    let textures: [String: Entry]
    let mappings: [String: String]
    func entry(named name: String) -> Entry? { textures[name] ?? mappings[name].flatMap { textures[$0] } }
}
