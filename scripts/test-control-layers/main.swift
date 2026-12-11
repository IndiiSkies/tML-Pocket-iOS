import Foundation
func check(_ value: Bool, _ message: String) { if !value { fatalError(message) } }
func names(_ id: String, _ pressed: Bool = false, _ aim: Bool = true) -> [String] {
    PocketControlLayers.layers(for: id, pressed: pressed, aimAndUse: aim).map(\.name)
}
check(names("Move stick") == ["pad", "knob"], "Move needs independent pad and thumb")
check(names("Aim stick") == ["pad", "aim-knob"], "Aim+use thumb missing")
check(names("Aim stick", false, false) == ["pad", "aim-only-knob"], "Aim-only thumb did not switch")
check(names("Aim stick", true) == ["pad", "aim-knob"], "Press must preserve stick layers")
check(names("Aim mode", false, false) == ["ocean", "aim"], "Aim-only toggle glyph did not switch")
check(names("Aim mode") == ["ocean", "aim-mode"], "Aim+use toggle glyph missing")
check(names("Jump", true) == ["pressed", "jump"], "Pressed base must preserve the action glyph")
check(names("Inventory") == ["satchel"], "Do not add a circle behind standalone art")
check(names("custom:smart-cursor") == ["ocean", "smart"], "Do not claim smart cursor is enabled without state readback")
let layers = PocketControlLayers.layers(for: "Aim stick", pressed: false, aimAndUse: true)
check(layers[0].scale == 1 && !layers[0].followsStick && layers[1].scale == 0.5 && layers[1].followsStick, "Only the thumb should move")
print("PASS: independent layers, conditional aim modes, press composition and joystick motion")

check(names("Heal") == ["navy", "heal-glyph"], "Potion background was drawn twice")
check(names("custom:mana", true) == ["pressed", "mana-glyph"], "Mana must retain its glyph over the pressed base")
check(PocketControlLayers.layers(for: "Heal", pressed: false, aimAndUse: true).last?.scale == 1, "Prealigned potion glyph should not shrink twice")
print("PASS: potion sprite backgrounds split from conditional bases")

precondition(PocketControlLayers.layers(for: "custom:smart-cursor", pressed: false, aimAndUse: true, smartCursor: true).last?.name == "smart-on")
precondition(PocketControlLayers.layers(for: "Aim stick", pressed: false, aimAndUse: true, hasHeldItem: false).last?.name == "aim-only-knob")
precondition(PocketControlLayers.layers(for: "Aim stick", pressed: false, aimAndUse: true, hasHeldItem: true).last?.name == "aim-knob")
print("PASS: bridge-sourced smart cursor and held-item conditional layers")
