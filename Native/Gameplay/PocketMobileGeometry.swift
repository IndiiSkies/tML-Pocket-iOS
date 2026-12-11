import Foundation

// Literal translations of the reference MobileSelectionLayout,
// MobileMenuPanelGeometry, MobileMenuLayout, MobileUiScale and MobileMenuFrame.
// Preserve Single arithmetic, integer truncation and banker's rounding.
struct PocketPixelRect: Codable, Equatable {
    var x: Int; var y: Int; var width: Int; var height: Int
    var right: Int { x + width }; var bottom: Int { y + height }
    var centerX: Int { x + width / 2 }; var centerY: Int { y + height / 2 }
    func contains(_ px: Float, _ py: Float) -> Bool {
        let ix = Int(px), iy = Int(py)
        return ix >= x && iy >= y && ix < right && iy < bottom
    }
    func intersects(_ r: Self) -> Bool { r.x < right && x < r.right && r.y < bottom && y < r.bottom }
}
struct PocketMenuCanvas {
    let scale: Float; let x: Float; let y: Float
    init(width: Int, height: Int) {
        scale = min(Float(width) / 1280, Float(height) / 576)
        x = (Float(width) - 1280 * scale) / 2
        y = (Float(height) - 576 * scale) / 2
    }
    init(scale: Float, x: Float, y: Float) { self.scale = scale; self.x = x; self.y = y }
    func at(_ left: Float, _ top: Float, _ width: Float, _ height: Float) -> PocketPixelRect {
        .init(x: Int(x + left * scale), y: Int(y + top * scale), width: max(1, Int(width * scale)), height: max(1, Int(height * scale)))
    }
}
struct PocketSelectionLayout {
    let canvas: PocketMenuCanvas; let multiplayer: Bool; let world: Bool
    init(width: Int, height: Int, multiplayer: Bool = false, world: Bool = false, canvas: PocketMenuCanvas? = nil, profile: PocketInterfaceRegionLayout? = nil) {
        self.canvas = canvas ?? PocketMobilePanelGeometry.canvas(multiplayer ? "MultiplayerBrowser" : world ? "WorldSelect" : "CharacterSelect", width: width, height: height, profile: profile)
        self.multiplayer = multiplayer; self.world = world
    }
    var scale: Float { canvas.scale }
    var panel: PocketPixelRect { canvas.at(366, 54, 548, 488) }
    var title: PocketPixelRect { canvas.at(486, 24, 308, 44) }
    var list: PocketPixelRect { canvas.at(379, multiplayer ? 140 : 76, 522, multiplayer ? 333 : 397) }
    var back: PocketPixelRect { canvas.at(379, 484, 184, 46) }
    var new: PocketPixelRect { canvas.at(715, 484, 186, 46) }
    func cardHeight(expanded: Bool) -> Int { world ? (expanded ? 140 : 84) : (expanded ? 150 : 92) }
    func card(top: Float, expanded: Bool) -> PocketPixelRect {
        canvas.at(379, (multiplayer ? 140 : 76) + top, 522, Float(cardHeight(expanded: expanded)))
    }
    func cardAt(_ card: PocketPixelRect, _ left: Float, _ top: Float, _ width: Float, _ height: Float) -> PocketPixelRect {
        .init(x: card.x + Int(left * scale), y: card.y + Int(top * scale), width: max(1, Int(width * scale)), height: max(1, Int(height * scale)))
    }
    func action(_ card: PocketPixelRect, index: Int) -> PocketPixelRect { cardAt(card, Float(10 + index * 52), world ? 84 : 92, 46, 46) }
    func play(_ card: PocketPixelRect) -> PocketPixelRect { cardAt(card, 326, world ? 84 : 92, 186, 46) }
}
enum PocketMobileUiScale {
    static func pixels(width: Int, height: Int, wanted: Float = 1) -> Float {
        let value = min(2, max(0.5, wanted))
        let upperRange = max(0, value - 1.5)
        let adjustment: Float = 1 + (value - 1) * (value < 1 ? 0.30 : 0.15) + 0.20 * upperRange
        return min(Float(width) / 1440, Float(height) / 720) * adjustment
    }
}
struct PocketPauseSettingsLayout {
    private(set) var scale: Float; private(set) var panel: PocketPixelRect; let settings: Bool
    init(width: Int, height: Int, settings: Bool, pauseRows: Int = 6, wanted: Float = 1, editing: Bool = false, profile: PocketInterfaceRegionLayout? = nil) {
        self.settings = settings
        let fit = min(Float(width) / 560, Float(height) / 560)
        scale = min(PocketMobileUiScale.pixels(width: width, height: height, wanted: wanted), fit)
        let w = Int(Float(settings ? 536 : 336) * scale)
        let h = Int(Float(settings ? 480 : 20 + 60 * min(8, max(6, pauseRows))) * scale)
        panel = .init(x: (width - w) / 2, y: (height - h) / 2 + (settings ? Int(10 * scale) : 0), width: w, height: h)
        if !editing, let profile, profile.isFinite {
            let title = self.title
            let group = PocketPixelRect(x:min(panel.x,title.x),y:min(panel.y,title.y),width:max(panel.right,title.right)-min(panel.x,title.x),height:max(panel.bottom,title.bottom)-min(panel.y,title.y))
            let placed = PocketInterfaceTransform.apply(profile,rectangle:panel,group:group,viewport:.init(x:0,y:0,width:width,height:height))
            scale *= Float(placed.width)/Float(max(1,panel.width)); panel = placed
        }
    }
    func at(_ x: Float, _ y: Float, _ width: Float, _ height: Float) -> PocketPixelRect {
        .init(x: panel.x + Int(x * scale), y: panel.y + Int(y * scale), width: max(1, Int(width * scale)), height: max(1, Int(height * scale)))
    }
    var title: PocketPixelRect { at(settings ? 113 : 34, -28, settings ? 310 : 260, 44) }
    func tab(_ index: Int) -> PocketPixelRect { at(Float(20 + index * 62), 24, 62, 46) }
    var viewport: PocketPixelRect { at(12, 84, 512, 326) }
    func row(_ index: Int, scroll: Float) -> PocketPixelRect { at(12, 84 + Float(index * 52) - scroll, 502, 46) }
    var back: PocketPixelRect { at(12, 426, 174, 42) }
    func pauseButton(_ index: Int) -> PocketPixelRect { at(12, Float(12 + index * 60), 312, 54) }
}
struct PocketNineSlicePart: Codable, Equatable { let source: PocketPixelRect; let destination: PocketPixelRect }
enum PocketMobileMenuFrame {
    static func parts(sourceWidth: Int, sourceHeight: Int, destination: PocketPixelRect, scale: Float, corner: Int) -> [PocketNineSlicePart] {
        let sourceX = min(corner, sourceWidth / 2), sourceY = min(corner, sourceHeight / 2)
        let edgeX = min(max(1, Int((Float(sourceX) * scale).rounded(.toNearestOrEven))), destination.width / 2)
        let edgeY = min(max(1, Int((Float(sourceY) * scale).rounded(.toNearestOrEven))), destination.height / 2)
        let sx = [0, sourceX, sourceWidth - sourceX, sourceWidth]
        let sy = [0, sourceY, sourceHeight - sourceY, sourceHeight]
        let dx = [destination.x, destination.x + edgeX, destination.right - edgeX, destination.right]
        let dy = [destination.y, destination.y + edgeY, destination.bottom - edgeY, destination.bottom]
        var result: [PocketNineSlicePart] = []
        for y in 0..<3 { for x in 0..<3 {
            if dx[x + 1] <= dx[x] || dy[y + 1] <= dy[y] || sx[x + 1] <= sx[x] || sy[y + 1] <= sy[y] { continue }
            result.append(.init(source: .init(x: sx[x], y: sy[y], width: sx[x + 1] - sx[x], height: sy[y + 1] - sy[y]), destination: .init(x: dx[x], y: dy[y], width: dx[x + 1] - dx[x], height: dy[y + 1] - dy[y])))
        } }
        return result
    }
}

// MobileMenuSystem.Nine is intentionally different from MobileMenuFrame:
// one shared corner extent, truncation rather than Round, and no zero-source
// filtering. Keeping the two algorithms distinct preserves the source output.
enum PocketMobileMenuNine {
    static func parts(sourceWidth: Int, sourceHeight: Int, destination r: PocketPixelRect, scale: Float, corner: Int) -> [PocketNineSlicePart] {
        let src = min(corner, min(sourceWidth, sourceHeight) / 2)
        let b = min(max(1, Int(Float(src) * scale)), min(r.width, r.height) / 2)
        let sx = [0, src, sourceWidth - src, sourceWidth], sy = [0, src, sourceHeight - src, sourceHeight]
        let dx = [r.x, r.x + b, r.right - b, r.right], dy = [r.y, r.y + b, r.bottom - b, r.bottom]
        var result: [PocketNineSlicePart] = []
        for y in 0..<3 { for x in 0..<3 {
            if dx[x + 1] > dx[x] && dy[y + 1] > dy[y] {
                result.append(.init(source: .init(x: sx[x], y: sy[y], width: sx[x + 1] - sx[x], height: sy[y + 1] - sy[y]), destination: .init(x: dx[x], y: dy[y], width: dx[x + 1] - dx[x], height: dy[y + 1] - dy[y])))
            }
        } }
        return result
    }
}

// MobileMenuPanelGeometry.Design/DefaultBounds/Canvas.
enum PocketMobilePanelGeometry {
    static func design(_ region: String) -> PocketPixelRect {
        switch region {
        case "CharacterSelect", "WorldSelect": return .init(x: 366, y: 24, width: 548, height: 518)
        case "MultiplayerBrowser": return .init(x: 366, y: 24, width: 548, height: 548)
        case "CharacterCreate": return .init(x: 366, y: 146, width: 548, height: 348)
        case "WorldCreate": return .init(x: 366, y: 110, width: 548, height: 398)
        case "PauseMenu": return .init(x: 472, y: 70, width: 336, height: 408)
        case "SettingsMenu": return .init(x: 372, y: 30, width: 536, height: 508)
        case "NpcDialog": return .init(x: 365, y: 136, width: 550, height: 184)
        default: return .init(x: 0, y: 0, width: 0, height: 0)
        }
    }
    static func defaults(_ region: String, width: Int, height: Int) -> PocketPixelRect {
        let r = design(region), s = min(Float(width) / 1280, Float(height) / 576)
        return .init(x: Int((Float(width) - 1280 * s) / 2 + Float(r.x) * s), y: Int((Float(height) - 576 * s) / 2 + Float(r.y) * s), width: max(1, Int(Float(r.width) * s)), height: max(1, Int(Float(r.height) * s)))
    }
    static func canvas(_ region: String, width: Int, height: Int, profile: PocketInterfaceRegionLayout? = nil) -> PocketMenuCanvas {
        guard let profile, profile.isFinite else { return .init(width: width, height: height) }
        let bounds = defaults(region, width: width, height: height), design = design(region)
        let view = PocketPixelRect(x: 0, y: 0, width: width, height: height)
        let edited = PocketInterfaceTransform.apply(profile, rectangle: bounds, group: bounds, viewport: view)
        let scale = Float(edited.width) / Float(design.width)
        return .init(scale: scale, x: Float(edited.x) - Float(design.x) * scale, y: Float(edited.y) - Float(design.y) * scale)
    }
}
struct PocketMultiplayerLayout {
    let canvas: PocketMenuCanvas
    var scale: Float { canvas.scale }
    init(width: Int, height: Int, profile: PocketInterfaceRegionLayout? = nil) { canvas = PocketMobilePanelGeometry.canvas("MultiplayerBrowser", width: width, height: height, profile: profile) }
    func at(_ x: Float, _ y: Float, _ w: Float, _ h: Float) -> PocketPixelRect { canvas.at(x, y, w, h) }
    var panel: PocketPixelRect { at(366, 54, 548, 488) }
    var title: PocketPixelRect { at(486, 24, 308, 44) }
    var joinTab: PocketPixelRect { at(466, 76, 174, 46) }
    var hostTab: PocketPixelRect { at(640, 76, 174, 46) }
    var localRow: PocketPixelRect { at(369, 142, 542, 44) }
    var localStatus: PocketPixelRect { at(379, 186, 522, 60) }
    func remoteHeader(localExpanded: Bool) -> PocketPixelRect { at(369, localExpanded ? 246 : 186, 542, 44) }
    func remoteStatus(localExpanded: Bool) -> PocketPixelRect { at(379, localExpanded ? 290 : 230, 522, 58) }
    var status: PocketPixelRect { at(379, 350, 522, 120) }
    var back: PocketPixelRect { at(379, 484, 184, 46) }
    var add: PocketPixelRect { at(715, 484, 186, 46) }
    var hint: PocketPixelRect { at(366, 545, 548, 26) }
    var formPanel: PocketPixelRect { at(366, 175, 548, 303) }
    var formTitle: PocketPixelRect { at(456, 146, 368, 44) }
    func field(_ index: Int) -> PocketPixelRect { at(379, Float(199 + index * 52), 522, 46) }
    var formBack: PocketPixelRect { at(379, 420, 184, 46) }
    var formJoin: PocketPixelRect { at(715, 420, 186, 46) }
    var hostPanel: PocketPixelRect { at(366, 123, 548, 396) }
    var hostTitle: PocketPixelRect { at(486, 95, 308, 44) }
    var worldSummary: PocketPixelRect { at(379, 145, 522, 72) }
    func hostOption(_ index: Int) -> PocketPixelRect { at(379, Float(235 + index * 52), 522, 48) }
    var slider: PocketPixelRect { at(696, 251, 188, 18) }
    var hostBack: PocketPixelRect { at(379, 460, 184, 46) }
    var hostStart: PocketPixelRect { at(715, 460, 186, 46) }
    func toggle(_ row: PocketPixelRect, on: Bool) -> PocketPixelRect { .init(x: row.right - Int((on ? 80 : 150) * scale), y: row.y + Int(6 * scale), width: Int(70 * scale), height: Int(36 * scale)) }
    func endpointArea(localExpanded: Bool) -> PocketPixelRect { at(379, localExpanded ? 348 : 288, 522, localExpanded ? 122 : 182) }
    func endpoint(_ index: Int, localExpanded: Bool, scroll: Float) -> PocketPixelRect { at(379, Float((localExpanded ? 348 : 288) + index * 44) - scroll, 522, 42) }
}
