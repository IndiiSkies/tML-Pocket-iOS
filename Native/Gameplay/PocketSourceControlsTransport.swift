import Foundation

struct PocketSourceControlsSnapshot: Decodable {
    let format: Int, mode: Int, active: Int
    let presets: [PocketSourcePreset], defaults: [PocketSourcePreset]
    struct ModBinding:Decodable {let key:String,label:String}
    let keyboardNames: [String]
    let keyboardLabels:[String:String]?
    let launcherInputs:[String:String]?
    let controlScale:Float?
    let modBindings:[ModBinding]?
    let mobileCenters:[[String:[Float]]]?
    let defaultMobileCenters:[[String:[Float]]]?
    let textures: [String: String], labels: [String: String]
    var valid: Bool { format == 1 && (0...2).contains(mode) && (0..<4).contains(active) && presets.count == 4 && defaults.count == 4 && presets.allSatisfy { $0.controls.count <= 256 } }
}
struct PocketSourceControlsDocument: Codable {
    var format = 1
    let mode: Int, active: Int
    let presets: [PocketSourcePreset]
}
struct PocketSourceControlsCommit: Encodable { let session: String; let document: PocketSourceControlsDocument }
struct PocketSourceEditorIcon:Encodable {let action:String;let rect,row:PocketPixelRect;let texture:String;let centerX:Float,centerY:Float,size:Float}
struct PocketSourceEditorPreview: Encodable {
    let icons:[PocketSourceEditorIcon]
    let session: String
    let width: Int, height: Int, mode: Int
    let scale: Float, x: Float, y: Float, pressX: Float, pressY: Float
    let down: Bool, blocked: Bool, editing: Bool, background: Bool, hud: Bool
    let selected: String?
    let preset: PocketSourcePreset
    let panel: PocketPixelRect
}
enum PocketSourceEditorBindings {
    // MobileMenuSystem.BindingActions, in its original order.
    static let basic: [String] = ["Interact", "SwapUseInteract", "SmartCursor", "SmartInteract", "AimModeToggle", "Jump", "UseItem", "Inventory", "TargetLockToggle", "Buff", "Settings", "CycleUseProfile", "Heal", "Grapple", "Loadout1", "Mana", "QuickMount", "Loadout2", "AutoSelect", "ZoomIn", "Loadout3", "Unbound", "ZoomOut", "SwitchLoadout", "ToggleGameControls", "TogglePointerMode", "PerformanceDisplay", "ShowKeyboard"]
}
