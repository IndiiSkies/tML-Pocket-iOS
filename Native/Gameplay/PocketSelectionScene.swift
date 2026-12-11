import Foundation

struct PocketDrawColor: Codable, Equatable, Hashable {
    var r: UInt8; var g: UInt8; var b: UInt8; var a: UInt8
    static let white = Self(r: 255, g: 255, b: 255, a: 255)
    static let black = Self(r: 0, g: 0, b: 0, a: 255)
    func multiplied(_ fraction: Float) -> Self {
        func channel(_ c: UInt8) -> UInt8 { UInt8(min(255, max(0, Int(Float(c) * fraction)))) }
        return .init(r: channel(r), g: channel(g), b: channel(b), a: channel(a))
    }
}
enum PocketGameFont: String { case body = "Mouse_Text", display = "Death_Text" }
enum PocketLabelStyle { case selection, menu, editor }
enum PocketGameplayCommand {
    case nine(String, PocketPixelRect, PocketDrawColor, Float, Int)
    case gradientNine(String, PocketPixelRect, PocketDrawColor, PocketDrawColor, Float, Int)
    case menuNine(String, PocketPixelRect, PocketDrawColor, Float, Int)
    case rotatedFit(String, Float, Float, Float, Float, PocketDrawColor)
    case sprite(String, Float, Float, Float, Float, Float, PocketDrawColor)
    case fit(String, PocketPixelRect, PocketDrawColor)
    case image(String, PocketPixelRect, PocketDrawColor)
    case fill(PocketPixelRect, PocketDrawColor)
    case label(String, PocketPixelRect, Float, Bool, PocketDrawColor, Bool, Float, PocketLabelStyle = .selection, Bool = false)
    case pushClip(PocketPixelRect)
    case engineRegion(PocketPixelRect)
    case popClip
}
struct PocketSelectionEntry: Codable {
    let id: String; let name: String; let favorite: Bool
    let life: Int; let mana: Int; let difficulty: String; let difficultyColor: PocketDrawColor
    let extra: String; let worldSize: String
    // The bridge supplies the engine-rendered character frame or real world
    // icon; the native view never invents replacement artwork or save metadata.
    let previewAsset: String
}
struct PocketSelectionStrings {
    let selectPlayer: String; let selectWorld: String; let back: String; let new: String
    let play: String; let host: String; let empty: String
}
// DrawSelection, DrawCard, DrawCharacterResources, Info, Button and Icon from
// MobileSelectionSystem.cs. Explicit commands retain the original draw order.
enum PocketSelectionScene {
    static func draw(layout l: PocketSelectionLayout, state: PocketSelectionState, items: [PocketSelectionEntry], strings: PocketSelectionStrings, hostFrame: [PocketGameplayCommand] = []) -> [PocketGameplayCommand] {
        var draw: [PocketGameplayCommand] = []
        func nine(_ key: String, _ rect: PocketPixelRect) {
            let corner = ["MultiplayerTitle", "MultiplayerPanel", "MultiplayerButton", "SelectionSelected", "SelectionNormal", "PreviewFrame"].contains(key) ? 20 : 8
            draw.append(.nine("MenuChrome/" + key, rect, .white, l.scale, corner))
        }
        func label(_ text: String, _ rect: PocketPixelRect, _ size: Float, center: Bool = true, color: PocketDrawColor = .white, display: Bool = false) {
            draw.append(.label(text, rect, size, center, color, display, l.scale))
        }
        func icon(_ key: String, _ rect: PocketPixelRect, _ color: PocketDrawColor = .white) {
            draw.append(.fit("MenuChrome/" + key, rect, color))
        }
        func inset(_ r: PocketPixelRect, _ padding: Float) -> PocketPixelRect {
            .init(x: r.x + Int(padding), y: r.y + Int(padding), width: max(1, r.width - Int(2 * padding)), height: max(1, r.height - Int(2 * padding)))
        }
        func button(_ text: String, _ bounds: PocketPixelRect, _ size: Float, _ key: String) {
            nine("MultiplayerButton", bounds)
            let image = PocketPixelRect(x: bounds.x + Int(9 * l.scale), y: bounds.y + Int(10 * l.scale), width: Int(26 * l.scale), height: Int(26 * l.scale))
            if key == "Back" { draw.append(.image("MenuChrome/Back", image, .white)) }
            else { icon(key, image) }
            let textRect = PocketPixelRect(x: bounds.x + Int(30 * l.scale), y: bounds.y, width: bounds.width - Int(35 * l.scale), height: bounds.height)
            label(text, textRect, size, display: true)
        }
        func info(_ text: String, _ bounds: PocketPixelRect, _ color: PocketDrawColor = .white) {
            nine("Stat", bounds); label(text, bounds, 0.95, color: color)
        }
        if l.multiplayer { draw += hostFrame }
        else {
            nine("MultiplayerPanel", l.panel); nine("MultiplayerTitle", l.title)
            label(l.world ? strings.selectWorld : strings.selectPlayer, l.title, 1.5, display: true)
        }
        button(strings.back, l.back, 1.2, "Back"); button(strings.new, l.new, 1.2, "MobileAdd")
        draw.append(.fill(l.canvas.at(367, 474, 546, 2), .init(r: 12, g: 20, b: 42, a: 150)))
        draw.append(.pushClip(l.list))
        var top = -state.scroll
        for item in items {
            let expanded = state.selected == item.id
            let card = l.card(top: top, expanded: expanded)
            top += Float(l.cardHeight(expanded: expanded) + 5)
            if !card.intersects(l.list) { continue }
            nine(expanded ? "SelectionSelected" : "SelectionNormal", card)
            let picture = l.cardAt(card, 8, 8, 76, l.world ? 70 : 76)
            if !l.world { nine("PreviewFrame", picture) }
            if item.previewAsset.hasPrefix("BridgePreview/") { draw.append(.engineRegion(picture)) }
            else if l.world { draw.append(.fit(item.previewAsset, picture, .white)) }
            else { draw.append(.image(item.previewAsset, picture, .white)) }
            label(item.name, l.cardAt(card, 96, 9, 385, 30), 1.25, center: false, display: true)
            // Inactive favorites receive both the header's .5 tint and Icon's
            // .45 tint in the source, including the intermediate byte rounding.
            let star = item.favorite ? PocketDrawColor.white : PocketDrawColor.white.multiplied(0.5).multiplied(0.45)
            icon("MobileFavorite", l.cardAt(card, 489, 9, 22, 22), star)
            draw.append(.fill(l.cardAt(card, 86, 40, 430, 2), .init(r: 63, g: 91, b: 100, a: 255)))
            if !l.world {
                let bounds = l.cardAt(card, 96, 51, 194, 26)
                nine("Stat", bounds)
                let size = max(1, Int(17 * l.scale))
                let heart = PocketPixelRect(x: bounds.x + Int(10 * l.scale), y: bounds.centerY - size / 2, width: size, height: size)
                let mana = PocketPixelRect(x: bounds.x + Int(103 * l.scale), y: bounds.centerY - size / 2, width: size, height: size)
                icon("Heart", heart); icon("Mana", mana)
                label("\(item.life) HP", .init(x: heart.right + Int(4 * l.scale), y: bounds.y, width: max(1, mana.x - heart.right - Int(7 * l.scale)), height: bounds.height), 0.95, center: false)
                label("\(item.mana) MP", .init(x: mana.right + Int(4 * l.scale), y: bounds.y, width: max(1, bounds.right - mana.right - Int(6 * l.scale)), height: bounds.height), 0.95, center: false)
                info(item.difficulty, l.cardAt(card, 296, 51, 110, 26), item.difficultyColor)
                info(item.extra, l.cardAt(card, 413, 51, 98, 26))
            } else {
                info(item.difficulty, l.cardAt(card, 88, 49, 110, 26), item.difficultyColor)
                info(item.worldSize, l.cardAt(card, 205, 49, 137, 26))
                info(item.extra, l.cardAt(card, 349, 49, 162, 26))
            }
            if !expanded { continue }
            let actions = ["MobileDelete", "MobileFavorite", "MobileRename", "WorldSeed"]
            for index in 0..<(l.world ? 4 : 3) {
                let r = l.action(card, index: index)
                nine("MultiplayerButton", r)
                var color = index == 0 && item.favorite ? PocketDrawColor.white.multiplied(0.3) : .white
                if index == 1 && !item.favorite { color = color.multiplied(0.45) }
                icon(actions[index], inset(r, 5 * l.scale), color)
            }
            button(l.multiplayer ? strings.host : strings.play, l.play(card), 1.15, "MobilePlay")
        }
        if items.isEmpty { label(strings.empty, l.list, 1) }
        draw.append(.popClip)
        if state.maximumScroll > 0 {
            let height = max(12, Int(Float(l.list.height) * (Float(l.list.height) / l.scale) / (Float(l.list.height) / l.scale + state.maximumScroll)))
            let r = PocketPixelRect(x: l.list.right + 3, y: l.list.y + Int(Float(l.list.height - height) * state.scroll / state.maximumScroll), width: max(2, Int(3 * l.scale)), height: height)
            draw.append(.fill(r, .init(r: 119, g: 136, b: 153, a: 255)))
        }
        return draw
    }
}
