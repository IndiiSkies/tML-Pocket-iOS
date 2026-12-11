import Foundation

// MobileMenuSystem's draft operations and history. Persistence is an injected
// transaction: a failed Apply retains the draft and every original preset.
struct PocketTouchEditorState {
    var presets: [PocketSourcePreset]
    let defaults: [PocketSourcePreset]
    var presentation = PocketTouchEditorPresentation()
    private(set) var draft: PocketSourcePreset?
    private(set) var defaultPreview:PocketSourcePreset?
    private(set) var committedMode:Int
    var overviewPreset:PocketSourcePreset {defaultPreview ?? presets[presentation.selectedPreset]}
    private var history: PocketSourceEditorHistory?
    private(set) var copies: [Int: PocketSourcePreset] = [:]
    private(set) var selectedID: String?
    private var startX: Float = 0, startY: Float = 0, controlX: Float = 0, controlY: Float = 0
    private var dragging = false, sizing = false, gestureChanged = false
    var keyboardNames: [String] = []
    var launcherInputName: (String) -> String? = { _ in nil }
    var controlScale: Float = 1.8
    var validate: (inout PocketSourcePreset) -> Void
    init(presets: [PocketSourcePreset], defaults: [PocketSourcePreset], active: Int, mode: Int, validate: @escaping (inout PocketSourcePreset) -> Void) {
        precondition(presets.count == 4 && defaults.count == 4)
        self.presets = presets; self.defaults = defaults; self.validate = validate;self.committedMode=mode
        presentation.selectedPreset = min(3, max(0, active)); presentation.tab = min(2, max(0, mode))
        presentation.input.begin(.init(x:-1,y:-1,down:false));presentation.input.finish()
    }
    var selectedIndex: Int? { draft?.controls.firstIndex(where: { $0.id == selectedID }) }
    var selected: PocketSourceControl? { guard let i = selectedIndex else { return nil }; return draft?.controls[i] }
    mutating func synchronize() {
        presentation.selected = selected
        presentation.canUndo = history?.canUndo ?? false; presentation.canRedo = history?.canRedo ?? false
        presentation.presetName = draft?.name ?? overviewPreset.name
        presentation.presets = presets.map(\.name)
    }
    mutating func beginEdit(resolveMobileCenters: (PocketSourceControl) -> (Float, Float)? = { _ in nil }) {
        var value = overviewPreset
        if value.useMobileLayoutPositions {
            for i in value.controls.indices {
                if let center = resolveMobileCenters(value.controls[i]), center.0 != 0 || center.1 != 0 { value.controls[i].x = center.0; value.controls[i].y = center.1 }
            }
            value.useMobileLayoutPositions = false
        }
        draft = value; history = .init(value); copies = [:]; selectedID = nil
        presentation.selectedRadialSlot = -1; presentation.addKind = nil; presentation.presetPicker = false; presentation.view = .edit
        synchronize()
    }
    mutating func discard() {
        draft = nil; history = nil; copies = [:]; selectedID = nil
        presentation.selectedRadialSlot = -1; presentation.addKind = nil; presentation.view = .overview
        dragging = false; sizing = false; gestureChanged = false; synchronize()
    }
    mutating func record() {
        guard var value = draft else { return }
        validate(&value); draft = value; history?.record(value, copies: copies); synchronize()
    }
    mutating func changeSelected(_ change: (inout PocketSourceControl) -> Void, record: Bool = true) {
        guard let index = selectedIndex else { return }; change(&draft!.controls[index])
        if record { self.record() }; synchronize()
    }
    mutating func restoreHistory(_ redo: Bool) {
        guard var history else { return }
        let snapshot = redo ? history.redo() : history.undo()
        self.history = history; draft = snapshot.preset; copies = snapshot.copies
        if selected == nil { selectedID = nil }; synchronize()
    }
    @discardableResult mutating func apply(save: ([PocketSourcePreset], Int, Int) -> Bool) -> Bool {
        guard var value = draft else { return false }; validate(&value)
        var next = presets
        for (index, copy) in copies where next.indices.contains(index) { next[index] = copy }
        next[presentation.selectedPreset] = value
        guard save(next, presentation.selectedPreset, 2) else { return false }
        presets = next; committedMode=2;defaultPreview=nil;discard(); return true
    }
    mutating func openCustomOverview() {
        discard();presentation.tab=2;defaultPreview=nil
        func mobile(_ p:PocketSourcePreset)->Bool{p.controls.contains{$0.launcher==nil}}
        if committedMode != 2 && !mobile(presets[presentation.selectedPreset]) {
            if let i=presets.firstIndex(where:mobile){presentation.selectedPreset=i}else{defaultPreview=defaults[presentation.selectedPreset]}
        }
        synchronize()
    }
    mutating func dispatch(_ command: String) {
        let parts = command.split(separator: ":", omittingEmptySubsequences: false).map(String.init)
        let number = parts.count > 1 ? Int(parts[1]) : nil
        switch parts[0] {
        case "background": presentation.background.toggle()
        case "hud": presentation.hud.toggle()
        case "tab": if let number {if number==2{openCustomOverview()}else{presentation.tab=number;committedMode=number;defaultPreview=nil}}
        case "custom": openCustomOverview()
        case "edit": beginEdit()
        case "discard": discard()
        case "undo": restoreHistory(false)
        case "redo": restoreHistory(true)
        case "presets": presentation.presetPicker.toggle()
        case "preset": if let number, presets.indices.contains(number) { presentation.selectedPreset = number; presentation.presetPicker = false;defaultPreview=nil }
        case "copy":
            if let number, presets.indices.contains(number) {
                if number != presentation.selectedPreset, var copy = draft { copy.name = presets[number].name; copies[number] = copy; record() }
                presentation.view = .edit
            } else { presentation.view = .copyPicker }
        case "picker-back": presentation.selectedRadialSlot = -1; presentation.view = .edit
        case "add": presentation.addKind = PocketSourceControlKind(rawValue: parts[1]); selectedID = nil; presentation.selectedRadialSlot = -1; dragging = false; sizing = false; gestureChanged = false
        case "delete": if let index = selectedIndex { draft!.controls.remove(at: index); selectedID = nil; record() }
        case "role": changeSelected { control in
            let roles = PocketSourceJoystickRole.allCases, index = roles.firstIndex(of: control.joystickRole)!
            control.joystickRole = roles[(index + 1) % roles.count]
        }
        case "multitouch": if let number, selected?.multitouch != (number == 1) { changeSelected { $0.multitouch = number == 1 } }
        case "appearance-shape": changeSelected { control in
            guard var style = control.appearance else { return }
            if control.kind == .joystick { style.stickKnobSize = style.stickKnobSize >= 0.9 ? 0.2 : min(1, style.stickKnobSize + 0.1) }
            else { style.shape = style.shape == "CIRCLE" ? "RECTANGLE" : "CIRCLE" }
            control.customTexture = nil; control.appearance = style
        }
        case "appearance-opacity": changeSelected { control in
            guard var style = control.appearance else { return }
            style.opacity = style.opacity >= 0.99 ? 0 : min(1, style.opacity + 0.1)
            control.customTexture = nil; control.appearance = style
        }
        case "defaults": if let name = draft?.name { draft = defaults[presentation.selectedPreset]; draft!.name = name; selectedID = nil; presentation.selectedRadialSlot = -1; presentation.addKind = nil; record() }
        case "binding":
            let slot = number ?? -1
            presentation.selectedRadialSlot = slot; presentation.bindingCategory = 0; presentation.bindingPage = 0
            if let selected {
                let binding = editorBinding(selected, slot: slot)
                presentation.activeBindingAction = binding.action; presentation.activeBindingKey = binding.key
                if binding.action == "KeyboardKey" {
                    presentation.bindingCategory = 2
                    presentation.bindingPage = max(0, keyboardNames.firstIndex(of: binding.key) ?? -1) / 24
                } else if binding.action == "ModKeybind" { presentation.bindingCategory = 1 }
            }
            presentation.view = .actionPicker
        case "category": if let number, presentation.bindingCategory != number { presentation.bindingCategory = number; presentation.bindingPage = 0 }
        case "previous": presentation.bindingPage = max(0, presentation.bindingPage - 1)
        case "next": presentation.bindingPage = min(max(0, (presentation.bindings.count + 23) / 24 - 1), presentation.bindingPage + 1)
        default: break // Apply, Back and loaded binding tables are handled by the caller.
        }
        synchronize()
    }
    // Original EditorBinding, including launcher-import prefixes. The legacy
    // launcher keyboard table is supplied by its input adapter, not guessed.
    func editorBinding(_ control: PocketSourceControl, slot: Int) -> (action: String, key: String) {
        if let launcher = control.launcher {
            let code = launcher.keycode
            if code.hasPrefix("ACTION_") {
                let name = String(code.dropFirst(7))
                if PocketSourceActions.names.contains(name) { return (name, "") }
            }
            if code.hasPrefix("TRIGGER_") { return ("ModKeybind", String(code.dropFirst(8))) }
            if code.hasPrefix("NATIVE_KEYBOARD_") { return ("KeyboardKey", String(code.dropFirst(16))) }
            if code.hasPrefix("KEYBOARD_"), let name = launcherInputName(code) { return ("KeyboardKey", name) }
            return code == "UNKNOWN" ? ("Unbound", "") : ("LauncherControl", code)
        }
        let action = slot < 0 ? control.action : control.radialActions.indices.contains(slot) ? control.radialActions[slot] : "Unbound"
        if action == "KeyboardKey" { return (action, slot < 0 ? control.keyboardKey : control.radialKeyboardKeys.indices.contains(slot) ? control.radialKeyboardKeys[slot] : "") }
        if action == "ModKeybind" { return (action, slot < 0 ? control.modKeybind : control.radialModKeybinds.indices.contains(slot) ? control.radialModKeybinds[slot] : "") }
        return (action, "")
    }
    mutating func setBinding(_ binding: PocketSourceBinding, texture: String) {
        let slot = presentation.selectedRadialSlot
        changeSelected { control in
            if control.launcher != nil {
                control.launcher!.keycode = binding.action == "Unbound" ? "UNKNOWN" : binding.action == "KeyboardKey" ? "NATIVE_KEYBOARD_" + binding.key : binding.action == "ModKeybind" ? "TRIGGER_" + binding.key : "ACTION_" + binding.action
            } else if slot >= 0 {
                while control.radialActions.count < 4 { control.radialActions.append("Unbound") }
                while control.radialModKeybinds.count < 4 { control.radialModKeybinds.append("") }
                while control.radialKeyboardKeys.count < 4 { control.radialKeyboardKeys.append("") }
                control.radialActions[slot] = binding.action
                control.radialModKeybinds[slot] = binding.action == "ModKeybind" ? binding.key : ""
                control.radialKeyboardKeys[slot] = binding.action == "KeyboardKey" ? binding.key : ""
            } else {
                control.action = binding.action; control.modKeybind = binding.action == "ModKeybind" ? binding.key : ""
                control.keyboardKey = binding.action == "KeyboardKey" ? binding.key : ""; control.textureName = texture
            }
        }
        presentation.selectedRadialSlot = -1; presentation.view = .edit; synchronize()
    }
    mutating func constrain(_ control: inout PocketSourceControl, width: Int, height: Int) {
        if let launcher = control.launcher {
            control.x = min(max(0, 1 - launcher.width * Float(height) * control.size / Float(width)), max(0, control.x))
            control.y = min(max(0, 1 - launcher.height * control.size), max(0, control.y)); return
        }
        let radius = control.radius(width: width, height: height, controlScale: controlScale)
        let center = control.center(width: width, height: height, radius: radius)
        control.x = center.x / Float(max(1, width)); control.y = center.y / Float(max(1, height))
    }
    mutating func beginSample(_ sample: PocketSelectionInput) { presentation.input.begin(sample) }
    mutating func finishSample() { presentation.input.finish() }
    // UpdateCustomEditorGestures; caller excludes toolbar/property/modal hits.
    mutating func gesture(_ sample: PocketSelectionInput, layout l: PocketTouchEditorLayout, inputBlocked: Bool, contains: (PocketSourceControl, Float, Float) -> Bool) {
        defer { synchronize() }
        if sample.cancelled || !sample.focused { dragging = false; sizing = false; gestureChanged = false; return }
        if presentation.view != .edit || draft == nil { return }
        let input = presentation.input
        if let control = selected {
            let p = l.customProperty(control: control, controlScale: controlScale), track = l.property(p, 218, 22, 198, 20)
            if !sizing && input.pressed && !input.consumed && track.contains(input.pressX, input.pressY) { sizing = true; gestureChanged = false; presentation.input.consumed = true }
            if sizing {
                if input.down || input.released {
                    let amount = min(1, max(0, (input.x - Float(track.x)) / max(1, Float(track.width))))
                    let size: Float = 0.35 + (2 - 0.35) * amount
                    if abs(control.size - size) > 0.001, let index = selectedIndex {
                        var control = draft!.controls[index]; control.size = size; constrain(&control, width: l.width, height: l.height); draft!.controls[index] = control; gestureChanged = true
                    }
                }
                presentation.input.consumed = true
                if input.released || !input.down { if gestureChanged { record() }; sizing = false; gestureChanged = false }
                return
            }
        }
        let addPanel = l.screenAt(0, 136, 536, 60)
        let outsideProperty = selected.map { !l.customProperty(control: $0, controlScale: controlScale).contains(input.pressX, input.pressY) } ?? true
        if input.pressed && !input.consumed && !inputBlocked && !l.panel.contains(input.pressX, input.pressY) && !addPanel.contains(input.pressX, input.pressY) && outsideProperty {
            if let control = draft!.controls.reversed().first(where: { contains($0, input.pressX, input.pressY) }) {
                presentation.addKind = nil; selectedID = control.id
                startX = input.x; startY = input.y; controlX = control.x; controlY = control.y; gestureChanged = false; dragging = true; presentation.input.consumed = true
            } else {
                selectedID = nil
                if let kind = presentation.addKind {
                    var control = PocketSourceControl(id: "control-" + UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased(), kind: kind, x: min(1, max(0, input.x / Float(max(1, l.width)))), y: min(1, max(0, input.y / Float(max(1, l.height)))))
                    control.textureName = kind == .radialMenu ? "DirectionalArrowsOriginal" : "ItemButtonFrame"
                    if kind == .radialMenu { control.radialActions = [String](repeating: "Unbound", count: 4) }
                    if kind == .joystick {
                        let used = Set(draft!.controls.filter { $0.kind == .joystick }.map(\.joystickRole))
                        control.joystickRole = PocketSourceJoystickRole.allCases.first { !used.contains($0) } ?? .unbound
                        control.textureName = control.joystickRole == .move ? "JoystickKnob" : "AttackAimUse"
                    }
                    constrain(&control, width: l.width, height: l.height); draft!.controls.append(control); selectedID = control.id; presentation.addKind = nil
                    startX = input.x; startY = input.y; controlX = control.x; controlY = control.y; gestureChanged = true; dragging = true; presentation.input.consumed = true
                }
            }
        }
        guard dragging, let index = selectedIndex else { return }
        if input.down {
            let dx = input.x - startX, dy = input.y - startY
            if gestureChanged || dx * dx + dy * dy > 36 * l.scale * l.scale {
                var control = draft!.controls[index]
                control.x = min(1, max(0, controlX + dx / Float(max(1, l.width)))); control.y = min(1, max(0, controlY + dy / Float(max(1, l.height))))
                constrain(&control, width: l.width, height: l.height); draft!.controls[index] = control; gestureChanged = true
            }
            presentation.input.consumed = true
        }
        if input.released || !input.down { if gestureChanged { record() }; dragging = false; gestureChanged = false }
    }
}
