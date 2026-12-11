import Foundation
import CoreGraphics
import ImageIO

enum PocketGameplayRenderError: Error {
    case missingTexture(String), missingFont(String), corruptTexture(String), invalidClipStack
}
// Native Core Graphics executor for the original SpriteBatch drawing primitives.
// No automatic layout, capInsets, system text, synthesized icons or silent art fallback.
final class PocketGameplayRenderer {
    typealias TextureLoader = (String) throws -> CGImage
    var fontScale:Float = 1.18
    let fonts: [PocketGameFont: PocketBitmapFont]
    private let load: TextureLoader
    private struct Key: Hashable { let asset: String; let tint: PocketDrawColor }
    private struct Cached {let image: CGImage;var access: UInt64}
    private var cache: [Key: Cached] = [:]
    private var access: UInt64 = 0
    private var cost = 0
    private let limit = 32 * 1024 * 1024
    init(fonts: [PocketGameFont: PocketBitmapFont], textures: @escaping TextureLoader) { self.fonts = fonts; load = textures }
    private func image(_ asset: String, tint: PocketDrawColor) throws -> CGImage {
        let key = Key(asset: asset, tint: tint); access &+= 1
        if var cached = cache[key] { cached.access = access; cache[key] = cached; return cached.image }
        let original = try load(asset)
        let image: CGImage
        if tint == .white { image = original }
        else {
            let width = original.width, height = original.height
            guard width > 0, height > 0, width <= 4096, height <= 4096 else { throw PocketGameplayRenderError.corruptTexture(asset) }
            var pixels = [UInt8](repeating: 0, count: width * height * 4)
            let pixelCount = pixels.count
            try pixels.withUnsafeMutableBytes { buffer in
                guard let context = CGContext(data: buffer.baseAddress, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGBitmapInfo.byteOrder32Big.rawValue | CGImageAlphaInfo.premultipliedLast.rawValue) else { throw PocketGameplayRenderError.corruptTexture(asset) }
                context.draw(original, in: CGRect(x: 0, y: 0, width: width, height: height))
                for i in stride(from: 0, to: pixelCount, by: 4) {
                    buffer[i] = UInt8(Int(buffer[i]) * Int(tint.r) / 255)
                    buffer[i + 1] = UInt8(Int(buffer[i + 1]) * Int(tint.g) / 255)
                    buffer[i + 2] = UInt8(Int(buffer[i + 2]) * Int(tint.b) / 255)
                    buffer[i + 3] = UInt8(Int(buffer[i + 3]) * Int(tint.a) / 255)
                }
            }
            let data = Data(pixels)
            guard let provider = CGDataProvider(data: data as CFData), let result = CGImage(width: width, height: height, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: width * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGBitmapInfo(rawValue: CGBitmapInfo.byteOrder32Big.rawValue | CGImageAlphaInfo.premultipliedLast.rawValue), provider: provider, decode: nil, shouldInterpolate: true, intent: .defaultIntent) else { throw PocketGameplayRenderError.corruptTexture(asset) }
            image = result
        }
        let bytes = image.width * image.height * 4
        while cost + bytes > limit, let oldest = cache.min(by: { $0.value.access < $1.value.access }) {
            cost -= oldest.value.image.width * oldest.value.image.height * 4; cache.removeValue(forKey: oldest.key)
        }
        cache[key] = .init(image: image, access: access); cost += bytes
        return image
    }
    private func cg(_ r: PocketPixelRect) -> CGRect { CGRect(x: r.x, y: r.y, width: r.width, height: r.height) }
    private func draw(_ image: CGImage, source: PocketPixelRect? = nil, x: Float, y: Float, width: Float, height: Float, in context: CGContext) {
        guard width > 0, height > 0 else { return }
        let s = source ?? .init(x: 0, y: 0, width: image.width, height: image.height)
        guard s.width > 0, s.height > 0 else { return }
        let sx = width / Float(s.width), sy = height / Float(s.height)
        context.saveGState()
        context.clip(to: CGRect(x: CGFloat(x), y: CGFloat(y), width: CGFloat(width), height: CGFloat(height)))
        context.translateBy(x: CGFloat(x - Float(s.x) * sx), y: CGFloat(y + Float(image.height - s.y) * sy))
        context.scaleBy(x: CGFloat(sx), y: CGFloat(-sy))
        context.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
        context.restoreGState()
    }
    func render(_ commands: [PocketGameplayCommand], width: Int, height: Int, in context: CGContext) throws {
        context.saveGState(); defer { context.restoreGState() }
        context.translateBy(x: 0, y: CGFloat(height)); context.scaleBy(x: 1, y: -1)
        context.setBlendMode(.normal); context.interpolationQuality = .low
        var clips = 0
        defer { for _ in 0..<clips { context.restoreGState() } }
        for command in commands {
            switch command {
            case let .nine(asset, rect, tint, scale, corner):
                let texture = try image(asset, tint: tint)
                for part in PocketMobileMenuFrame.parts(sourceWidth: texture.width, sourceHeight: texture.height, destination: rect, scale: scale, corner: corner) {
                    draw(texture, source: part.source, x: Float(part.destination.x), y: Float(part.destination.y), width: Float(part.destination.width), height: Float(part.destination.height), in: context)
                }
            case let .gradientNine(asset, rect, tint, bottom, scale, corner):
                let original = try image(asset, tint: .white)
                for part in PocketMobileMenuFrame.parts(sourceWidth: original.width, sourceHeight: original.height, destination: rect, scale: scale, corner: corner) {
                    for row in part.destination.y..<part.destination.bottom {
                        let sourceRow = part.source.y + (row - part.destination.y) * part.source.height / part.destination.height
                        let fraction = Float(row - rect.y) / Float(max(1, rect.height - 1))
                        func channel(_ a: UInt8, _ b: UInt8) -> UInt8 { UInt8(max(0, min(255, Int(Float(a) + Float(Int(b) - Int(a)) * fraction)))) }
                        let shade = PocketDrawColor(r: channel(tint.r, bottom.r), g: channel(tint.g, bottom.g), b: channel(tint.b, bottom.b), a: channel(tint.a, bottom.a))
                        let texture = try image(asset, tint: shade)
                        draw(texture, source: .init(x: part.source.x, y: sourceRow, width: part.source.width, height: 1), x: Float(part.destination.x), y: Float(row), width: Float(part.destination.width), height: 1, in: context)
                    }
                }
            case let .menuNine(asset, rect, tint, scale, corner):
                let texture = try image(asset, tint: tint)
                for part in PocketMobileMenuNine.parts(sourceWidth: texture.width, sourceHeight: texture.height, destination: rect, scale: scale, corner: corner) {
                    draw(texture, source: part.source, x: Float(part.destination.x), y: Float(part.destination.y), width: Float(part.destination.width), height: Float(part.destination.height), in: context)
                }
            case let .rotatedFit(asset, cx, cy, size, angle, tint):
                let texture = try image(asset, tint: tint)
                let factor = size / Float(max(texture.width, texture.height))
                let width = Float(texture.width) * factor, height = Float(texture.height) * factor
                context.saveGState(); context.translateBy(x: CGFloat(cx), y: CGFloat(cy)); context.rotate(by: CGFloat(angle))
                draw(texture, x: -width / 2, y: -height / 2, width: width, height: height, in: context)
                context.restoreGState()
            case let .sprite(asset, cx, cy, width, height, angle, tint):
                let texture = try image(asset, tint: tint)
                context.saveGState(); context.translateBy(x: CGFloat(cx), y: CGFloat(cy)); context.rotate(by: CGFloat(angle))
                draw(texture, x: -width / 2, y: -height / 2, width: width, height: height, in: context)
                context.restoreGState()
            case let .image(asset, rect, tint):
                let texture = try image(asset, tint: tint)
                draw(texture, x: Float(rect.x), y: Float(rect.y), width: Float(rect.width), height: Float(rect.height), in: context)
            case let .fit(asset, rect, tint):
                let texture = try image(asset, tint: tint)
                let fit = min(Float(rect.width) / Float(texture.width), Float(rect.height) / Float(texture.height))
                let w = Float(texture.width) * fit, h = Float(texture.height) * fit
                draw(texture, x: Float(rect.centerX) - w / 2, y: Float(rect.centerY) - h / 2, width: w, height: h, in: context)
            case let .engineRegion(rect):
                context.clear(cg(rect))
            case let .fill(rect, color):
                // SpriteBatch's Color bytes are already premultiplied by tint.
                let alpha = CGFloat(color.a)
                context.setFillColor(red: alpha == 0 ? 0 : min(1, CGFloat(color.r) / alpha), green: alpha == 0 ? 0 : min(1, CGFloat(color.g) / alpha), blue: alpha == 0 ? 0 : min(1, CGFloat(color.b) / alpha), alpha: alpha / 255)
                context.fill(cg(rect))
            case let .label(text, rect, size, center, color, display, scale, style, right):
                let kind: PocketGameFont = display ? .display : .body
                guard let font = fonts[kind] else { throw PocketGameplayRenderError.missingFont(kind.rawValue) }
                let quads = font.label(text, in: rect, size: size, layoutScale: scale, center: center, display: display, fontScale:fontScale, style: style, right: right)
                // Selection uses Utils.DrawBorderStringFourWay; MobileMenuSystem
                // has its own eight-neighbour, scale-dependent outline.
                var outlines: [(Float, Float, PocketDrawColor)] = []
                if style == .selection { outlines = [(-2, 0, .black), (2, 0, .black), (0, -2, .black), (0, 2, .black)] }
                else {
                    let border = Float(max(1, Int(scale.rounded(.toNearestOrEven))))
                    for y in -1...1 { for x in -1...1 where x != 0 || y != 0 { outlines.append((Float(x) * border, Float(y) * border, .black)) } }
                }
                outlines.append((0, 0, color))
                for (dx, dy, tint) in outlines {
                    for q in quads where q.glyph.glyph.width > 0 && q.glyph.glyph.height > 0 {
                        let texture = try image("Fonts/\(kind.rawValue)/\(q.glyph.page)", tint: tint)
                        draw(texture, source: q.glyph.glyph, x: q.x + dx, y: q.y + dy, width: Float(q.glyph.glyph.width) * q.scale, height: Float(q.glyph.glyph.height) * q.scale, in: context)
                    }
                }
            case let .pushClip(rect): context.saveGState(); context.clip(to: cg(rect)); clips += 1
            case .popClip:
                guard clips > 0 else { throw PocketGameplayRenderError.invalidClipStack }
                context.restoreGState(); clips -= 1
            }
        }
        guard clips == 0 else { throw PocketGameplayRenderError.invalidClipStack }
    }
}
