import Foundation

// MobileMenuSystem.ReadPointer / ResetInput / Hit, shared by settings and editors.
struct PocketMenuInputState {
    private(set) var x: Float = -1, y: Float = -1, previousX: Float = -1, previousY: Float = -1
    private(set) var pressX: Float = -1, pressY: Float = -1
    private(set) var down = false, pressed = false, released = false
    private(set) var waitForRelease = true
    private(set) var didClick = false
    var consumed = false, scrolling = false, sliderActive = false, blocked = false
    private var wasDown = false
    mutating func reset() {
        waitForRelease = true; wasDown = false; pressed = false; released = false
        scrolling = false; sliderActive = false
    }
    mutating func begin(_ sample: PocketSelectionInput) {
        consumed = false; didClick = false; x = sample.x; y = sample.y; down = sample.down
        if sample.cancelled || !sample.focused { reset(); down = false; return }
        let justPressed = down && !wasDown
        pressed = justPressed; released = !down && wasDown; wasDown = down
        if waitForRelease { if !down { waitForRelease = false }; pressed = false; released = false }
        if justPressed { pressX = x; pressY = y; scrolling = false }
    }
    mutating func hit(_ r: PocketPixelRect) -> Bool {
        if blocked || consumed || !released || scrolling || sliderActive || !r.contains(x, y) || !r.contains(pressX, pressY) { return false }
        consumed = true; didClick = true; return true
    }
    mutating func finish() { previousX = x; previousY = y; pressed = false; released = false }
}
enum PocketSettingsAction: Equatable {
    case category(Int), change(String, Float), activate(String), back
}
struct PocketSettingsState {
    private(set) var scroll: Float = 0
    private(set) var dropdown: String?
    private(set) var slider: String?
    private var sliderBounds = PocketPixelRect(x: 0, y: 0, width: 1, height: 1)
    private(set) var input = PocketMenuInputState()
    mutating func reset() { scroll = 0; dropdown = nil; slider = nil; input.reset() }
    mutating func sample(_ sample: PocketSelectionInput, items: [PocketSetting], layout l: PocketPauseSettingsLayout) -> [PocketSettingsAction] {
        input.begin(sample)
        defer { if input.released { slider = nil; input.scrolling = false; input.sliderActive = false }; input.finish() }
        if sample.cancelled || !sample.focused { slider = nil; dropdown = nil; return [] }
        if sample.escape { if dropdown != nil { dropdown = nil; return [] }; return [.back] }
        for (slot, category) in PocketSettingsScene.visibleCategories.enumerated() {
            if dropdown == nil && input.hit(l.tab(slot)) { reset(); return [.category(category)] }
        }
        let viewport = l.viewport, maximum = max(0, Float(items.count * 52 - 326))
        if dropdown == nil && slider == nil && viewport.contains(input.x, input.y) {
            scroll -= Float(sample.wheel) / 120 * 40
            if input.down && !input.pressed && viewport.contains(input.pressX, input.pressY) && abs(input.y - input.pressY) > 8 * l.scale { input.scrolling = true }
            if input.scrolling && input.down { scroll -= (input.y - input.previousY) / l.scale }
        }
        scroll = min(maximum, max(0, scroll))
        var actions: [PocketSettingsAction] = []
        func fraction(_ x: Float, _ track: PocketPixelRect) -> Float { min(1, max(0, (x - Float(track.x)) / Float(track.width))) }
        if let slider, input.down, let item = items.first(where: { $0.id == slider }) {
            let value = item.min + (item.max - item.min) * fraction(input.x, sliderBounds)
            if abs(item.value - value) >= 0.0001 { actions.append(.change(item.id, value)) }
        }
        for (index, item) in items.enumerated() {
            let r = l.row(index, scroll: scroll)
            if !r.intersects(viewport) || dropdown != nil || !viewport.contains(input.x, input.y) || !item.available { continue }
            switch item.kind {
            case .toggle:
                let bounds = PocketSettingGeometry.toggle(r, l.scale)
                if input.hit(bounds.off) && abs(item.value) >= 0.0001 { actions.append(.change(item.id, 0)) }
                if input.hit(bounds.on) && abs(item.value - 1) >= 0.0001 { actions.append(.change(item.id, 1)) }
            case .slider:
                let bar = PocketSettingGeometry.track(r, l.scale)
                if !input.consumed && input.pressed && PocketSettingGeometry.sliderHit(r, l.scale).contains(input.x, input.y) {
                    slider = item.id; sliderBounds = bar; input.consumed = true; input.sliderActive = true
                    let value = item.min + (item.max - item.min) * fraction(input.x, bar)
                    if abs(item.value - value) >= 0.0001 { actions.append(.change(item.id, value)) }
                }
            case .choice: if input.hit(PocketSettingGeometry.control(r, l.scale)) { dropdown = item.id }
            case .action: if input.hit(PocketSettingGeometry.control(r, l.scale)) { actions.append(.activate(item.id)) }
            }
        }
        if dropdown == nil && input.hit(l.back) { actions.append(.back) }
        if let item = items.first(where: { $0.id == dropdown }) {
            let panel = PocketSettingGeometry.dropdown(item, l)
            for i in item.choices.indices {
                if input.hit(PocketSettingGeometry.option(i, panel: panel, scale: l.scale)) {
                    if abs(item.value - Float(i)) >= 0.0001 { actions.append(.change(item.id, Float(i))) }
                    dropdown = nil; break
                }
            }
            if !input.consumed && input.released && !panel.contains(input.x, input.y) { dropdown = nil; input.consumed = true }
        }
        return actions
    }
}
