import Foundation

struct PocketControlLayer: Equatable {
    let name: String
    var scale: CGFloat = 1
    var followsStick = false
}

// Layer selection is shared by previews and gameplay. Only real host state is
// passed here; held-item/target sprites are not inferred from button presses.
enum PocketControlLayers {
    static func layers(for id: String, pressed: Bool, aimAndUse: Bool, smartCursor: Bool = false, hasHeldItem: Bool? = nil) -> [PocketControlLayer] {
        if id == "Move stick" || id == "Aim stick" {
            return [PocketControlLayer(name: "pad"),
                    PocketControlLayer(name: id == "Move stick" ? "knob" : aimAndUse && (hasHeldItem ?? true) ? "aim-knob" : "aim-only-knob", scale: 0.5, followsStick: true)]
        }
        let skin: (String, String)
        switch id {
        case "Jump": skin = ("ocean", "jump")
        case "Use": skin = ("navy", "use")
        case "Interact": skin = ("navy", "interact")
        case "Aim mode": skin = ("ocean", aimAndUse ? "aim-mode" : "aim")
        case "Inventory": skin = ("", "satchel")
        case "Pause": skin = ("", "settings")
        case "custom:quick-potions": skin = ("ocean", "quick-potions")
        case "Heal": skin = ("navy", "heal-glyph")
        case "Map": skin = ("", "map")
        case "custom:grapple": skin = ("pine", "hook")
        case "custom:mana": skin = ("navy", "mana-glyph")
        case "custom:buff": skin = ("navy", "buff-glyph")
        case "custom:chat": skin = ("ocean", "chat")
        case "custom:minimap": skin = ("ocean", "minimap")
        case "custom:keyboard": skin = ("ocean", "keyboard")
        case "custom:editor": skin = ("ocean", "interact")
        case "custom:auto-select": skin = ("ocean", "smart")
        case "custom:zoom-in": skin = ("ocean", "magnify")
        case "custom:zoom-out": skin = ("ocean", "reduce")
        case "custom:unbound": skin = ("navy", "$label")
        case "custom:mount": skin = ("pine", "mount")
        // PocketUIBridge supplies the actual game-owned toggle state.
        case "custom:smart-cursor": skin = ("ocean", smartCursor ? "smart-on" : "smart")
        default: skin = ("navy", "$label")
        }
        var layers: [PocketControlLayer] = []
        if pressed { layers.append(PocketControlLayer(name: "pressed")) }
        else if !skin.0.isEmpty { layers.append(PocketControlLayer(name: skin.0)) }
        let glyphScale: CGFloat = ["Heal", "custom:mana", "custom:buff", "custom:quick-potions"].contains(id) ? 1 : skin.0.isEmpty ? 0.8 : 0.675
        layers.append(PocketControlLayer(name: skin.1, scale: glyphScale))
        return layers
    }
}
