import Foundation
struct GeometryFixture: Decodable {let name: String; let rect: PocketPixelRect; let scale: Float}
struct SliceFixture: Decodable {let w: Int;let h: Int;let scale: Float;let corner: Int;let destination: PocketPixelRect;let parts: [PocketNineSlicePart]}
struct ProfileFixture: Decodable {let cx: Float;let cy: Float;let scale: Float;let rectangle: PocketPixelRect;let group: PocketPixelRect;let viewport: PocketPixelRect;let usable: PocketPixelRect;let actual: PocketPixelRect}
struct Fixtures: Decodable {let profiles: [ProfileFixture];let geometry: [GeometryFixture];let slices: [SliceFixture]}
let data = try Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[1]))
let fixtures = try JSONDecoder().decode(Fixtures.self, from: data)
for fixture in fixtures.geometry {
    let p = fixture.name.split(separator: "/").map(String.init)
    let w = Int(p[1])!, h = Int(p[2])!
    let rect: PocketPixelRect, scale: Float
    if p[0] == "select" {
        let l = PocketSelectionLayout(width: w, height: h, multiplayer: p[4] == "True", world: p[3] == "True")
        scale = l.scale
        switch p[5] {
        case "panel": rect = l.panel
        case "title": rect = l.title
        case "list": rect = l.list
        case "back": rect = l.back
        case "new": rect = l.new
        case "card":
            let c = l.card(top: Float(p[7])!, expanded: p[6] == "True")
            if p.count == 8 { rect = c }
            else if p[8] == "play" { rect = l.play(c) }
            else { rect = l.action(c, index: Int(p[9])!) }
        default: fatalError(fixture.name)
        }
    } else if p[0] == "multi" {
        let l = PocketMultiplayerLayout(width: w, height: h); scale = l.scale
        switch p[3] {
        case "panel": rect = l.panel
        case "title": rect = l.title
        case "join": rect = l.joinTab
        case "host": rect = l.hostTab
        case "localRow": rect = l.localRow
        case "localStatus": rect = l.localStatus
        case "status": rect = l.status
        case "back": rect = l.back
        case "add": rect = l.add
        case "hint": rect = l.hint
        case "formPanel": rect = l.formPanel
        case "formTitle": rect = l.formTitle
        case "formBack": rect = l.formBack
        case "formJoin": rect = l.formJoin
        case "hostPanel": rect = l.hostPanel
        case "hostTitle": rect = l.hostTitle
        case "summary": rect = l.worldSummary
        case "slider": rect = l.slider
        case "hostBack": rect = l.hostBack
        case "hostStart": rect = l.hostStart
        case "field": rect = l.field(Int(p[4])!)
        case "option": rect = l.hostOption(Int(p[4])!)
        case "toggle": rect = l.toggle(l.hostOption(Int(p[4])!), on: p[5] == "True")
        case "remoteHeader": rect = l.remoteHeader(localExpanded: p[4] == "True")
        case "remoteStatus": rect = l.remoteStatus(localExpanded: p[4] == "True")
        default: fatalError(fixture.name)
        }
    } else if p[0] == "inventory" {
        let l = PocketInventoryLayout(width: w, height: h, edgePadding: Int(p[4])!, guideCraft: p[3] == "True")
        scale = l.scale
        switch p[5] {
        case "safe": rect = l.safeViewport
        case "left": rect = l.leftArea
        case "slot": rect = l.inventory(Int(p[6])!).bounds
        case "housing": rect = l.housing(Int(p[6])!).bounds
        case "container": rect = l.container(Int(p[6])!).bounds
        case "hit": rect = l.containerHit(Int(p[6])!)
        case "recipe": rect = l.recipe(Int(p[6])!).bounds
        case "shop": rect = l.shopSlot(Int(p[6])!).bounds
        case "coin": rect = l.coinAmmo(Int(p[6])!).bounds
        case "gear": rect = l.gear(Int(p[6])!, Int(p[7])!).bounds
        case "region": rect = l.regionBounds(p[6])
        default: fatalError(fixture.name)
        }
    } else {
        let l = PocketPauseSettingsLayout(width: w, height: h, settings: p[4] == "True", pauseRows: Int(p[5])!, wanted: Float(p[3])!)
        scale = l.scale
        switch p[6] {
        case "panel": rect = l.panel
        case "title": rect = l.title
        case "viewport": rect = l.viewport
        case "back": rect = l.back
        case "pause": rect = l.pauseButton(Int(p[7])!)
        case "row": rect = l.row(Int(p[7])!, scroll: 31.25)
        case "tab": rect = l.tab(Int(p[7])!)
        default: fatalError(fixture.name)
        }
    }
    precondition(rect == fixture.rect, "Reference geometry mismatch \(fixture.name): \(rect) vs \(fixture.rect)")
    precondition(scale.bitPattern == fixture.scale.bitPattern, "Reference Single arithmetic mismatch: \(fixture.name)")
}
for fixture in fixtures.slices {
    let actual = PocketMobileMenuFrame.parts(sourceWidth: fixture.w, sourceHeight: fixture.h, destination: fixture.destination, scale: fixture.scale, corner: fixture.corner)
    precondition(actual == fixture.parts, "Original nine-slice mismatch: \(fixture)")
}
print("PASS: \(fixtures.geometry.count) source-generated rectangles/scales and \(fixtures.slices.count) original nine-slice cases match exactly")

for p in fixtures.profiles {
    let result = PocketInterfaceTransform.apply(.init(centerX: p.cx, centerY: p.cy, scale: p.scale), rectangle: p.rectangle, group: p.group, viewport: p.viewport, usable: p.usable)
    precondition(result == p.actual, "Saved profile transform mismatch: \(p)")
}
print("PASS: \(fixtures.profiles.count) original saved-profile transforms match exactly")
