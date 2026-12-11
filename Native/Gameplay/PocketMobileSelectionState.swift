import Foundation

// PostUpdateInput / RefreshItems / Hit from MobileSelectionSystem.cs. No UIKit
// controls decide selection or scrolling; they only supply pointer samples.
struct PocketSelectionHit: Equatable {
    let action: Int; let item: String?
    static let none = Self(action: -1, item: nil)
}
struct PocketSelectionInput {
    var x: Float; var y: Float; var down: Bool
    var cancelled = false; var focused = true; var editing = false
    var wheel = 0; var escape = false
}
struct PocketSelectionState {
    private(set) var selected: String?
    private(set) var scroll: Float = 0
    private(set) var maximumScroll: Float = 0
    private(set) var dragging = false
    private(set) var waitForRelease = true
    private var down = false
    private var originX: Float = 0, originY: Float = 0, lastY: Float = 0
    private var press = PocketSelectionHit.none
    private var wheel = 0, escapeDown = false
    private var screen: String?
    mutating func reset(screen: String) {
        self.screen = screen; selected = nil; scroll = 0; cancelPress()
    }
    mutating func refresh(items: [String], layout: PocketSelectionLayout) {
        if let current = selected, !items.contains(current) { selected = nil }
        if selected == nil { selected = items.first }
        let total = items.reduce(0) { $0 + layout.cardHeight(expanded: $1 == selected) } + max(0, items.count - 1) * 5
        maximumScroll = max(0, Float(total) - Float(layout.list.height) / layout.scale)
        scroll = min(maximumScroll, max(0, scroll))
    }
    mutating func cancelPress() { down = false; dragging = false; press = .none; waitForRelease = true }
    func hit(x: Float, y: Float, items: [String], layout: PocketSelectionLayout, nativeView: Bool = false, nativeBounds: PocketPixelRect? = nil, joinTab: PocketPixelRect? = nil) -> PocketSelectionHit {
        if nativeBounds?.contains(x, y) == true || nativeView { return .none }
        if let joinTab, joinTab.contains(x, y) { return .init(action: 9, item: nil) }
        if layout.back.contains(x, y) { return .init(action: 0, item: nil) }
        if layout.new.contains(x, y) { return .init(action: 1, item: nil) }
        if !layout.list.contains(x, y) { return .none }
        var top = -scroll
        for item in items {
            let expanded = selected == item
            let card = layout.card(top: top, expanded: expanded)
            top += Float(layout.cardHeight(expanded: expanded) + 5)
            if !card.contains(x, y) { continue }
            if expanded {
                if layout.play(card).contains(x, y) { return .init(action: 4, item: item) }
                for index in 0..<(layout.world ? 4 : 3) {
                    if layout.action(card, index: index).contains(x, y) { return .init(action: 5 + index, item: item) }
                }
            }
            return .init(action: 3, item: item)
        }
        return .none
    }
    // Execute's early-return cases deliberately do not set waitForRelease.
    mutating func complete(_ action: Int, favoriteProtected: Bool = false, seedUnavailable: Bool = false) {
        if action == 3 || action == 6 || action == 5 && favoriteProtected || action == 8 && seedUnavailable { return }
        cancelPress()
    }
    mutating func sample(_ input: PocketSelectionInput, items: [String], layout: PocketSelectionLayout, nativeView: Bool = false, nativeBounds: PocketPixelRect? = nil, joinTab: PocketPixelRect? = nil) -> PocketSelectionHit? {
        refresh(items: items, layout: layout)
        if !input.focused || input.editing { cancelPress(); return nil }
        if input.escape && !escapeDown && !nativeView { escapeDown = input.escape; return .init(action: 0, item: nil) }
        escapeDown = input.escape
        let previous = down
        down = input.down
        let delta = input.wheel - wheel; wheel = input.wheel
        if waitForRelease { if !down { waitForRelease = false }; return nil }
        if input.cancelled { cancelPress(); return nil }
        if !nativeView && layout.list.contains(input.x, input.y) && delta != 0 {
            scroll = min(maximumScroll, max(0, scroll - Float(delta) / 120 * 48))
        }
        if down && !previous {
            originX = input.x; originY = input.y; lastY = input.y; dragging = false
            press = hit(x: input.x, y: input.y, items: items, layout: layout, nativeView: nativeView, nativeBounds: nativeBounds, joinTab: joinTab)
        }
        if down && !nativeView && layout.list.contains(originX, originY) {
            let dx = originX - input.x, dy = originY - input.y
            if dx * dx + dy * dy > 64 * layout.scale * layout.scale { dragging = true }
            if dragging { scroll = min(maximumScroll, max(0, scroll + (lastY - input.y) / layout.scale)) }
        }
        lastY = input.y
        if !down && previous {
            let released = hit(x: input.x, y: input.y, items: items, layout: layout, nativeView: nativeView, nativeBounds: nativeBounds, joinTab: joinTab)
            let execute = !dragging && press.action >= 0 && released == press
            press = .none; dragging = false
            if execute {
                if released.action == 3 {
                    selected = selected == released.item ? nil : released.item
                    refresh(items: items, layout: layout)
                }
                return released
            }
        }
        return nil
    }
}
