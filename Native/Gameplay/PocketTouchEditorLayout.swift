import Foundation

// EditorScreenAt, EditorAt, PropertyAt, CustomPropertyBounds, picker placement.
struct PocketTouchEditorLayout {
    let width: Int, height: Int
    let scale: Float
    let panel: PocketPixelRect
    init(width: Int, height: Int, editingCustom: Bool, wanted: Float = 1) {
        self.width = width; self.height = height
        scale = PocketPauseSettingsLayout(width: width, height: height, settings: true, wanted: wanted).scale
        panel = .init(x: (width - Int(536 * scale)) / 2, y: Int(14 * scale), width: Int(536 * scale), height: Int((editingCustom ? 126 : 200) * scale))
    }
    func at(_ x: Float, _ y: Float, _ w: Float, _ h: Float) -> PocketPixelRect { property(panel, x, y, w, h) }
    func screenAt(_ x: Float, _ y: Float, _ w: Float, _ h: Float) -> PocketPixelRect {
        .init(x: (width - Int(536 * scale)) / 2 + Int(x * scale), y: Int(14 * scale) + Int(y * scale), width: max(1, Int(w * scale)), height: max(1, Int(h * scale)))
    }
    func property(_ panel: PocketPixelRect, _ x: Float, _ y: Float, _ w: Float, _ h: Float) -> PocketPixelRect {
        .init(x: panel.x + Int(x * scale), y: panel.y + Int(y * scale), width: max(1, Int(w * scale)), height: max(1, Int(h * scale)))
    }
    func centeredPanel(_ w: Float, _ h: Float) -> PocketPixelRect { .init(x: (width - Int(w * scale)) / 2, y: (height - Int(h * scale)) / 2, width: Int(w * scale), height: Int(h * scale)) }
    var actionPicker: PocketPixelRect { centeredPanel(590, 450) }
    var copyPicker: PocketPixelRect { centeredPanel(380, 230) }
    func customProperty(control: PocketSourceControl, controlScale: Float = 1.8) -> PocketPixelRect {
        let w = Int(440 * scale)
        var rows: Int
        if let launcher = control.launcher { rows = launcher.type == "button" ? 156 : 108 }
        else { rows = control.kind == .radialMenu ? 284 : control.kind == .joystick ? 156 : 204 }
        if control.appearance != nil && control.launcher == nil { rows += 48 }
        let h = Int(Float(rows) * scale)
        let radius = control.radius(width: width, height: height, controlScale: controlScale) * (control.kind == .radialMenu ? 2.8 : 1)
        let center = control.center(width: width, height: height, radius: radius)
        let gap = max(4, Int(8 * scale))
        var left = center.x < Float(width) * 0.5 ? Int(center.x + radius + Float(gap)) : Int(center.x - radius - Float(gap) - Float(w))
        left = min(max(gap, width - w - gap), max(gap, left))
        let minimumTop = min(height - h - gap, Int(14 * scale + 244 * scale + Float(gap)))
        let top = min(max(gap, height - h - gap), max(max(gap, minimumTop), Int(center.y - Float(h) * 0.5)))
        return .init(x: left, y: top, width: w, height: h)
    }
}
// The source has four joystick roles and three supported native control kinds.
enum PocketSourceControlKind: String, Codable { case joystick = "Joystick", button = "Button", radialMenu = "RadialMenu" }
enum PocketSourceJoystickRole: String, Codable, CaseIterable { case move = "Move", aim = "Aim", grapple = "Grapple", unbound = "Unbound" }
// Preserve the source's JObject payload, including unknown imported-pack keys.
indirect enum PocketSourceJSON: Codable, Equatable {
    case object([String: Self]), array([Self]), string(String), integer(Int64), number(Double), bool(Bool), null
    init(from decoder: Decoder) throws {
        let c = try decoder.singleValueContainer()
        if c.decodeNil() { self = .null }
        else if let v = try? c.decode(Bool.self) { self = .bool(v) }
        else if let v = try? c.decode(Int64.self) { self = .integer(v) }
        else if let v = try? c.decode(Double.self) { self = .number(v) }
        else if let v = try? c.decode(String.self) { self = .string(v) }
        else if let v = try? c.decode([String: Self].self) { self = .object(v) }
        else { self = .array(try c.decode([Self].self)) }
    }
    func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        switch self {
        case let .object(v): try c.encode(v)
        case let .array(v): try c.encode(v)
        case let .string(v): try c.encode(v)
        case let .integer(v): try c.encode(v)
        case let .number(v): try c.encode(v)
        case let .bool(v): try c.encode(v)
        case .null: try c.encodeNil()
        }
    }
    var float: Float? { switch self { case let .integer(v): return Float(v); case let .number(v): return Float(v); default: return nil } }
    var string: String? { if case let .string(v) = self { return v }; return nil }
}
struct PocketSourceLauncher: Codable, Equatable {
    var data: [String: PocketSourceJSON] = [:]
    enum CodingKeys: String, CodingKey { case data = "Data" }
    func number(_ key: String, _ fallback: Float = 0) -> Float { data[key]?.float ?? fallback }
    func string(_ key: String, _ fallback: String = "") -> String { data[key]?.string ?? fallback }
    var type: String { string("type", "button") }
    var width: Float { number("width", 0.2) }; var height: Float { number("height", 0.2) }; var rotation: Float { number("rotation") }
    var keycode: String { get { string("keycode", "UNKNOWN") } set { data["keycode"] = .string(newValue) } }
    var shape: String { get { string("shape") } set { data["shape"] = .string(newValue) } }
    var opacity: Float { get { number("opacity", 0.35) } set { data["opacity"] = .number(Double(newValue)) } }
    var stickKnobSize: Float { get { number("stickKnobSize", 0.36) } set { data["stickKnobSize"] = .number(Double(newValue)) } }
}
typealias PocketSourceAppearance = PocketSourceLauncher
struct PocketSourceControl: Codable, Equatable, Identifiable {
    var id: String
    var name: String = ""
    var kind: PocketSourceControlKind
    var joystickRole: PocketSourceJoystickRole = .move
    var action = "Unbound", modKeybind = "", keyboardKey = "", textureName = ""
    var customTexture: String?
    var x: Float, y: Float, size: Float = 1
    var multitouch = true
    var radialActions: [String] = []
    var radialModKeybinds: [String] = []
    var radialKeyboardKeys: [String] = []
    var appearance: PocketSourceAppearance?
    var launcher: PocketSourceLauncher?
    enum CodingKeys: String, CodingKey {
        case id = "Id", name = "Name", kind = "Kind", joystickRole = "JoystickRole", action = "Action", modKeybind = "ModKeybind", keyboardKey = "KeyboardKey", textureName = "TextureName", customTexture = "CustomTexture", x = "X", y = "Y", size = "Size", multitouch = "Multitouch", radialActions = "RadialActions", radialModKeybinds = "RadialModKeybinds", radialKeyboardKeys = "RadialKeyboardKeys", appearance = "Appearance", launcher = "Launcher"
    }
    init(id: String, kind: PocketSourceControlKind, x: Float, y: Float) { self.id = id; self.kind = kind; self.x = x; self.y = y }
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = try c.decodeIfPresent(String.self, forKey: .id) ?? ""
        name = try c.decodeIfPresent(String.self, forKey: .name) ?? ""
        if let value = try? c.decode(Int.self, forKey: .kind), (0..<3).contains(value) { kind = [.joystick, .button, .radialMenu][value] }
        else { kind = try c.decode(PocketSourceControlKind.self, forKey: .kind) }
        if let value = try? c.decode(Int.self, forKey: .joystickRole), (0..<4).contains(value) { joystickRole = PocketSourceJoystickRole.allCases[value] }
        else { joystickRole = try c.decodeIfPresent(PocketSourceJoystickRole.self, forKey: .joystickRole) ?? .move }
        func actionValue(_ key: CodingKeys) throws -> String {
            if let n = try? c.decode(Int.self, forKey: key), n >= 0 && n < PocketSourceActions.names.count { return PocketSourceActions.names[n] }
            return try c.decodeIfPresent(String.self, forKey: key) ?? "Unbound"
        }
        action = try actionValue(.action)
        modKeybind = try c.decodeIfPresent(String.self, forKey: .modKeybind) ?? ""
        keyboardKey = try c.decodeIfPresent(String.self, forKey: .keyboardKey) ?? ""
        textureName = try c.decodeIfPresent(String.self, forKey: .textureName) ?? ""
        customTexture = try c.decodeIfPresent(String.self, forKey: .customTexture)
        x = try c.decodeIfPresent(Float.self, forKey: .x) ?? 0; y = try c.decodeIfPresent(Float.self, forKey: .y) ?? 0
        size = try c.decodeIfPresent(Float.self, forKey: .size) ?? 1
        multitouch = try c.decodeIfPresent(Bool.self, forKey: .multitouch) ?? true
        if let values = try? c.decode([Int].self, forKey: .radialActions) { radialActions = values.map { $0 >= 0 && $0 < PocketSourceActions.names.count ? PocketSourceActions.names[$0] : "Unbound" } }
        else { radialActions = try c.decodeIfPresent([String].self, forKey: .radialActions) ?? [] }
        radialModKeybinds = try c.decodeIfPresent([String].self, forKey: .radialModKeybinds) ?? []
        radialKeyboardKeys = try c.decodeIfPresent([String].self, forKey: .radialKeyboardKeys) ?? []
        appearance = try c.decodeIfPresent(PocketSourceAppearance.self, forKey: .appearance)
        launcher = try c.decodeIfPresent(PocketSourceLauncher.self, forKey: .launcher)
    }
    func radius(width: Int, height: Int, controlScale: Float) -> Float {
        if let launcher { return max(launcher.width, launcher.height) * Float(height) * size / 2 }
        let scale = controlScale * min(Float(height) / 1080, Float(width) / 1920)
        return (kind == .joystick ? 66 : 24) * scale * (kind != .joystick && action == "Inventory" ? max(1, size) : size)
    }
    func center(width: Int, height: Int, radius: Float) -> (x: Float, y: Float) {
        if let launcher {
            let w = launcher.width * Float(height) * size, h = launcher.height * Float(height) * size
            let angle = launcher.rotation * (.pi / 180), cosine = abs(cos(angle)), sine = abs(sin(angle))
            let halfX = min(Float(width) * 0.5, (w * cosine + h * sine) * 0.5)
            let halfY = min(Float(height) * 0.5, (h * cosine + w * sine) * 0.5)
            return (min(Float(width) - halfX, max(halfX, x * Float(width) + w * 0.5)), min(Float(height) - halfY, max(halfY, y * Float(height) + h * 0.5)))
        }
        let ix = min(radius, Float(width) * 0.5), iy = min(radius, Float(height) * 0.5)
        return (min(Float(width) - ix, max(ix, x * Float(width))), min(Float(height) - iy, max(iy, y * Float(height))))
    }
}
struct PocketSourcePreset: Codable, Equatable {
    var useMobileLayoutPositions = false
    var name: String
    var controls: [PocketSourceControl]
    enum CodingKeys: String, CodingKey { case useMobileLayoutPositions = "UseMobileLayoutPositions", name = "Name", controls = "Controls" }
}
// Value snapshots preserve both the draft and deferred copies, exactly like
// MobileControlEditorHistory; an edit after Undo drops the redo branch.
struct PocketSourceEditorHistory {
    struct Snapshot {var preset: PocketSourcePreset; var copies: [Int: PocketSourcePreset]}
    private var snapshots: [Snapshot]
    private var cursor = 0
    init(_ preset: PocketSourcePreset) { snapshots = [.init(preset: preset, copies: [:])] }
    var canUndo: Bool { cursor > 0 }; var canRedo: Bool { cursor < snapshots.count - 1 }
    var current: Snapshot { snapshots[cursor] }
    mutating func record(_ preset: PocketSourcePreset, copies: [Int: PocketSourcePreset] = [:]) {
        snapshots.removeSubrange((cursor + 1)..<snapshots.count)
        snapshots.append(.init(preset: preset, copies: copies)); cursor = snapshots.count - 1
    }
    mutating func undo() -> Snapshot { if canUndo { cursor -= 1 }; return current }
    mutating func redo() -> Snapshot { if canRedo { cursor += 1 }; return current }
}

enum PocketSourceActions {
    // MobileControlAction numeric ABI, including legacy removed actions 19/20.
    static let names = ["Jump", "Grapple", "Heal", "Mana", "Buff", "Mount", "SmartInteract", "SmartCursor", "AimModeToggle", "TargetLockToggle", "Interact", "UseItem", "Inventory", "Map", "MapStyle", "Settings", "Chat", "ZoomIn", "ZoomOut", "QuickPotions", "Zoom", "RadialMenu", "Unbound", "SwapUseInteract", "CycleUseProfile", "QuickMount", "AutoSelect", "Loadout1", "Loadout2", "Loadout3", "SwitchLoadout", "ModKeybind", "LauncherControl", "KeyboardKey", "ToggleGameControls", "MapAlphaCycle", "TogglePointerMode", "PerformanceDisplay", "ShowKeyboard"]
}
