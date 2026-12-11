import Foundation

enum PocketSettingKind: String, Codable { case toggle = "Toggle", slider = "Slider", choice = "Choice", action = "Action" }
struct PocketSetting: Codable {
    let id: String
    var label: String
    let kind: PocketSettingKind
    var value: Float
    let min: Float
    let max: Float
    var display: String
    var choices: [String]
    var percentage:Bool? = nil
    let available: Bool
}
struct PocketSettingsStrings {
    let heading: String; let back: String; let savedWhenYouReturn: String; let off: String; let on: String
}
// Geometry shared verbatim by DrawSetting and its hit routing.
enum PocketSettingGeometry {
    static func control(_ row: PocketPixelRect, _ s: Float) -> PocketPixelRect { .init(x: row.right - Int(208 * s), y: row.y + Int(7 * s), width: Int(197 * s), height: row.height - Int(14 * s)) }
    static func toggle(_ row: PocketPixelRect, _ s: Float) -> (off: PocketPixelRect, on: PocketPixelRect) {
        let w = max(2, Int(130 * s)), h = max(2, Int(34 * s)), right = row.right - Int(7 * s)
        let off = PocketPixelRect(x: right - w, y: row.centerY - h / 2, width: w / 2, height: h)
        return (off, .init(x: off.right, y: off.y, width: w - off.width, height: h))
    }
    static func track(_ row: PocketPixelRect, _ s: Float) -> PocketPixelRect { .init(x: row.x + Int(305 * s), y: row.centerY - max(2, Int(7 * s)), width: max(1, Int(178 * s)), height: max(4, Int(14 * s))) }
    static func sliderHit(_ row: PocketPixelRect, _ s: Float) -> PocketPixelRect {
        let bar = track(row, s)
        return .init(x: bar.x - Int(12 * s), y: row.y, width: bar.width + Int(24 * s), height: row.height)
    }
    static func dropdown(_ item: PocketSetting, _ l: PocketPauseSettingsLayout) -> PocketPixelRect {
        let h = item.choices.count * 44 + 64
        return l.at(113, Float((480 - h) / 2), 310, Float(h))
    }
    static func option(_ index: Int, panel: PocketPixelRect, scale s: Float) -> PocketPixelRect {
        .init(x: panel.x + Int(10 * s), y: panel.y + Int(Float(50 + index * 44) * s), width: panel.width - Int(20 * s), height: Int(38 * s))
    }
}
// Literal MobileMenuSystem.DrawSettings/DrawSetting/DrawDropdown rendering.
enum PocketSettingsScene {
    static let visibleCategories = [0, 1, 2, 3, 4, 5, 7]
    static func draw(layout l: PocketPauseSettingsLayout, width: Int, height: Int, category: Int, items: [PocketSetting], scroll: Float, dropdown: String?, strings: PocketSettingsStrings, pointerX: Float = -1, pointerY: Float = -1) -> [PocketGameplayCommand] {
        let s = l.scale
        var result: [PocketGameplayCommand] = [.fill(.init(x: 0, y: 0, width: width, height: height), PocketDrawColor.black.multiplied(0.38)), .nine("MenuChrome/Panel", l.panel, .white, s, 12)]
        func nine(_ key: String, _ r: PocketPixelRect, _ tint: PocketDrawColor = .white, _ border: Int = 12) { result.append(.menuNine("MenuChrome/" + key, r, tint, s, border)) }
        func label(_ text: String, _ r: PocketPixelRect, _ size: Float, _ center: Bool = false, _ tint: PocketDrawColor = .white, _ display: Bool = false) { result.append(.label(text, r, size, center, tint, display, s, .menu)) }
        func button(_ text: String, _ r: PocketPixelRect, _ size: Float = 0.9) {
            nine("Button", r, r.contains(pointerX, pointerY) ? .init(r: 230, g: 238, b: 255, a: 255) : .white)
            label(text, r, size, true)
        }
        nine("Title", l.title, .white, 20); label(strings.heading, l.title, 1, true, .white, true)
        let active = category == 8 ? 7 : (category == 9 || category == 10) ? 4 : category
        for (slot, cat) in visibleCategories.enumerated() {
            let r = l.tab(slot), selected = active == cat
            result.append(.nine("MenuChrome/" + (selected ? "SelectionSelected" : "Button"), r, .white, s, 8))
            let size = Int(Float(min(r.width, r.height)) * 0.64)
            result.append(.image("MenuChrome/Tab\(cat)", .init(x: r.centerX - size / 2, y: r.centerY - size / 2, width: size, height: size), selected ? .white : PocketDrawColor.white.multiplied(0.78)))
        }
        result.append(.pushClip(l.viewport))
        for (index, item) in items.enumerated() {
            let r = l.row(index, scroll: scroll)
            if !r.intersects(l.viewport) { continue }
            nine("CreationRow", r)
            label(item.label, .init(x: r.x + Int(11 * s), y: r.y, width: Int((item.kind == .slider ? 210 : 265) * s), height: r.height), 0.9)
            let control = PocketSettingGeometry.control(r, s)
            switch item.kind {
            case .toggle:
                let on = item.value > 0.5, bounds = PocketSettingGeometry.toggle(r, s), inset = max(1, Int(4 * s))
                result.append(.nine("MenuChrome/Button", .init(x: bounds.off.x, y: bounds.off.y + inset, width: bounds.off.width + bounds.on.width, height: max(1, bounds.off.height - 2 * inset)), .init(r: 90, g: 99, b: 125, a: 255), s, 8))
                result.append(.nine("MenuChrome/" + (on ? "SwitchOn" : "Button"), on ? bounds.on : bounds.off, on ? .white : .init(r: 165, g: 174, b: 190, a: 255), s, 8))
                label(strings.off, bounds.off, 0.7, true, on ? .init(r: 192, g: 192, b: 192, a: 255) : .white)
                label(strings.on, bounds.on, 0.7, true, on ? .white : .init(r: 192, g: 192, b: 192, a: 255))
            case .slider:
                let bar = PocketSettingGeometry.track(r, s), fraction = min(1, max(0, (item.value - item.min) / (item.max - item.min)))
                result.append(.fill(bar, .init(r: 8, g: 11, b: 20, a: 255)))
                let inset = max(1, Int(2 * s))
                result.append(.fill(.init(x: bar.x + inset, y: bar.y + inset, width: max(1, bar.width - inset * 2), height: max(1, bar.height - inset * 2)), .init(r: 52, g: 56, b: 68, a: 255)))
                let kw = max(1, Int(25 * s)), kh = max(1, Int(32 * s)), x = bar.x + Int(fraction * Float(bar.width))
                result.append(.image("MenuChrome/PlayerSliderKnob", .init(x: x - kw / 2, y: bar.centerY - kh / 2, width: kw, height: kh), .white))
                label(item.display, .init(x: r.x + Int(225 * s), y: r.y, width: Int(68 * s), height: r.height), 0.8, true)
            case .choice:
                if !item.choices.isEmpty { label(item.choices[min(item.choices.count - 1, max(0, Int(item.value)))], .init(x: control.x, y: control.y, width: control.width - Int(35 * s), height: control.height), 0.7, true) }
                let inset = max(1, Int(3 * s))
                result.append(.fill(.init(x: r.right - Int(44 * s), y: r.y + inset, width: max(1, Int((2 * s).rounded(.toNearestOrEven))), height: r.height - inset * 2), .init(r: 66, g: 86, b: 151, a: 255)))
                result.append(.image("MenuChrome/WorldDropdown", .init(x: r.right - Int(37 * s), y: r.centerY - Int(9 * s), width: Int(24 * s), height: Int(18 * s)), .white))
            case .action: button(item.display, control, 0.68)
            }
        }
        result.append(.popClip)
        let maximum = max(0, Float(items.count * 52 - 326))
        if maximum > 0 {
            let track = l.at(521, 84, 4, 326)
            result.append(.fill(track, PocketDrawColor.black.multiplied(0.5)))
            let thumb = max(Int(25 * s), Int(Float(track.height) * 326 / Float(items.count * 52)))
            result.append(.fill(.init(x: track.x, y: track.y + Int(Float(track.height - thumb) * scroll / maximum), width: track.width, height: thumb), .init(r: 115, g: 171, b: 170, a: 255)))
        }
        button(strings.back, l.back)
        result.append(.image("MenuChrome/Back", l.at(22, 438, 25, 21), .white))
        label(strings.savedWhenYouReturn, l.at(315, 430, 200, 36), 0.65, true, .init(r: 180, g: 203, b: 205, a: 255))
        if let item = items.first(where: { $0.id == dropdown }) {
            result.append(.fill(l.panel, PocketDrawColor.black.multiplied(0.6)))
            let panel = PocketSettingGeometry.dropdown(item, l)
            nine("CreationPopup", panel, .white, 12)
            label(item.label, .init(x: panel.x + 8, y: panel.y + 4, width: panel.width - 16, height: Int(46 * s)), 0.8, true)
            for (i, text) in item.choices.enumerated() {
                let r = PocketSettingGeometry.option(i, panel: panel, scale: s)
                nine(Int(item.value) == i ? "CreationOptionSelected" : "CreationOption", r, .white, 8)
                label(text, r, 0.8, true)
            }
        }
        return result
    }
}
