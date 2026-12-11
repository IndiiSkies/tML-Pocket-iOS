import Foundation
let layout = PocketSelectionLayout(width: 1280, height: 576)
let items = (0..<12).map { "player\($0)" }
var state = PocketSelectionState()
state.reset(screen: "players")
func send(_ x: Float, _ y: Float, _ down: Bool, cancelled: Bool = false) -> PocketSelectionHit? {
    state.sample(.init(x: x, y: y, down: down, cancelled: cancelled), items: items, layout: layout)
}
// Entry consumes an already-held touch and its release (no click-through).
precondition(send(400, 100, true) == nil)
precondition(send(400, 100, false) == nil)
precondition(state.selected == items[0])
let card = layout.card(top: 0, expanded: true), play = layout.play(card)
let x = Float(play.centerX), y = Float(play.centerY)
precondition(send(x, y, true) == nil)
precondition(send(x, y, false) == .init(action: 4, item: items[0]))
state.complete(4)
precondition(state.waitForRelease)
_ = send(-1, -1, false)
// A small movement remains a click; moving beyond the exact source threshold
// starts scrolling and suppresses the action even if released inside the card.
precondition(send(600, 150, true) == nil)
_ = send(600, 142, true)
precondition(!state.dragging)
_ = send(600, 141.5, true)
precondition(state.dragging && state.scroll == 0.5)
precondition(send(600, 141.5, false) == nil)
// Cancellation cannot activate a pressed Play button.
_ = send(x, y, true)
precondition(send(x, y, false, cancelled: true) == nil)
precondition(state.waitForRelease)
_ = send(-1, -1, false)
// Press and release must target the same item/action.
_ = send(x, y, true)
precondition(send(Float(layout.back.centerX), Float(layout.back.centerY), false) == nil)
// Wheel movement uses source design units and clamps to content extents.
_ = state.sample(.init(x: 500, y: 150, down: false, wheel: -120), items: items, layout: layout)
precondition(state.scroll == 48.5)
_ = state.sample(.init(x: 500, y: 150, down: false, wheel: -120000), items: items, layout: layout)
precondition(state.scroll == state.maximumScroll)
_ = state.sample(.init(x: 500, y: 150, down: false, wheel: 120000), items: items, layout: layout)
precondition(state.scroll == 0)
// Favorite and protected destructive actions retain the source early return.
for action in [3, 6] { state.complete(action); precondition(!state.waitForRelease) }
state.complete(5, favoriteProtected: true); precondition(!state.waitForRelease)
state.complete(8, seedUnavailable: true); precondition(!state.waitForRelease)
state.complete(5); precondition(state.waitForRelease)
// Removing the selected record selects the first remaining original record.
state.refresh(items: ["replacement"], layout: layout)
precondition(state.selected == "replacement" && state.scroll == 0)
print("PASS: selection entry, click, drag boundary, cancellation, wheel, action guards and refresh behavior")
