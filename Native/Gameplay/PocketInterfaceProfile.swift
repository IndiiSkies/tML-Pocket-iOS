import Foundation

// MobileInterfaceLayoutProfile.Transform / Normalize / MaximumScaleFor.
// All arithmetic intentionally remains Float (System.Single).
struct PocketInterfaceRegionLayout: Codable, Equatable {
    var centerX: Float
    var centerY: Float
    var scale: Float
    init(centerX: Float, centerY: Float, scale: Float) { self.centerX = centerX; self.centerY = centerY; self.scale = scale }
    private enum Keys: String, CodingKey { case centerX, centerY, scale, CenterX, CenterY, Scale }
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: Keys.self)
        centerX = try c.decodeIfPresent(Float.self, forKey:.CenterX) ?? c.decodeIfPresent(Float.self,forKey:.centerX) ?? .nan
        centerY = try c.decodeIfPresent(Float.self, forKey:.CenterY) ?? c.decodeIfPresent(Float.self,forKey:.centerY) ?? .nan
        scale = try c.decodeIfPresent(Float.self, forKey:.Scale) ?? c.decodeIfPresent(Float.self,forKey:.scale) ?? 1
    }
    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy:Keys.self)
        try c.encode(centerX,forKey:.CenterX); try c.encode(centerY,forKey:.CenterY); try c.encode(scale,forKey:.Scale)
    }
    var isFinite: Bool { centerX.isFinite && centerY.isFinite && scale.isFinite }
    var normalized: Self? {
        guard isFinite else { return nil }
        return .init(centerX: min(1, max(0, centerX)), centerY: min(1, max(0, centerY)), scale: min(2, max(0.5, scale)))
    }
}
enum PocketInterfaceTransform {
    static func maximumScale(group: PocketPixelRect, usable: PocketPixelRect) -> Float {
        guard group.width > 0 && group.height > 0 else { return 2 }
        return min(2, max(0.5, min(Float(usable.width) / Float(group.width), Float(usable.height) / Float(group.height))))
    }
    static func apply(_ entry: PocketInterfaceRegionLayout?, rectangle: PocketPixelRect, group: PocketPixelRect, viewport: PocketPixelRect, usable: PocketPixelRect? = nil) -> PocketPixelRect {
        guard let entry, entry.isFinite else { return rectangle }
        let usable = usable ?? viewport
        let scale = min(maximumScale(group: group, usable: usable), max(0.5, entry.scale))
        var cx = min(1, max(0, entry.centerX)) * Float(viewport.width) + Float(viewport.x)
        var cy = min(1, max(0, entry.centerY)) * Float(viewport.height) + Float(viewport.y)
        let halfWidth = min(Float(group.width) * scale * 0.5, Float(usable.width) * 0.5)
        let halfHeight = min(Float(group.height) * scale * 0.5, Float(usable.height) * 0.5)
        cx = min(Float(usable.right) - halfWidth, max(Float(usable.x) + halfWidth, cx))
        cy = min(Float(usable.bottom) - halfHeight, max(Float(usable.y) + halfHeight, cy))
        let x = cx + Float(rectangle.x - group.centerX) * scale
        let y = cy + Float(rectangle.y - group.centerY) * scale
        return .init(x: Int(x.rounded(.toNearestOrEven)), y: Int(y.rounded(.toNearestOrEven)), width: max(1, Int((Float(rectangle.width) * scale).rounded(.toNearestOrEven))), height: max(1, Int((Float(rectangle.height) * scale).rounded(.toNearestOrEven))))
    }
}
