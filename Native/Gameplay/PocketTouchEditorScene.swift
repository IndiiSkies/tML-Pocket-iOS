import Foundation

enum PocketSourceEditorView { case overview, edit, actionPicker, copyPicker }
struct PocketEditorHit { let bounds: PocketPixelRect; let action: String }
struct PocketEditorScene { var commands: [PocketGameplayCommand] = []; var hits: [PocketEditorHit] = [] }
struct PocketSourceBinding { let action: String; let key: String; let label: String; let icon: String? }
struct PocketTouchEditorPresentation {
    var tab = 2
    var view = PocketSourceEditorView.overview
    var background = true, hud = true, presetPicker = false, canUndo = false, canRedo = false
    var presetName = "", selectedPreset = 0
    var presets: [String] = []
    var selected: PocketSourceControl?
    var selectedRadialSlot = -1
    var addKind: PocketSourceControlKind?
    var bindingCategory = 0, bindingPage = 0
    var bindings: [PocketSourceBinding] = []
    var activeBindingAction = "Unbound", activeBindingKey = ""
    var input = PocketMenuInputState()
}
// DrawTouchEditor and its toolbar/picker helpers. Controls and item sprites are
// supplied by the source control renderer; no synthetic preview is substituted.
enum PocketTouchEditorScene {
    static func draw(layout l: PocketTouchEditorLayout, state: PocketTouchEditorPresentation, strings: [String: String], preview: [PocketGameplayCommand], actionIcon: (String, PocketPixelRect) -> [PocketGameplayCommand]) -> PocketEditorScene {
        var scene = PocketEditorScene()
        let s = l.scale, editing = state.tab == 2 && state.view != .overview
        let blocked = state.view == .actionPicker || state.view == .copyPicker || state.presetPicker
        func t(_ key: String) -> String { strings[key] ?? key }
        func pressed(_ r: PocketPixelRect) -> Bool {
            !blocked && !state.input.blocked && state.input.down && !state.input.waitForRelease && !state.input.scrolling && r.contains(state.input.pressX, state.input.pressY) && r.contains(state.input.x, state.input.y)
        }
        func hit(_ r: PocketPixelRect, _ action: String, enabled: Bool = true) { if enabled { scene.hits.append(.init(bounds: r, action: action)) } }
        func label(_ value: String, _ r: PocketPixelRect, _ size: Float, center: Bool = false, display: Bool = false, color: PocketDrawColor = .white, right: Bool = false) {
            scene.commands.append(.label(value, r, size, center, color, display, s, .editor, right))
        }
        func image(_ key: String, _ r: PocketPixelRect, _ tint: PocketDrawColor = .white) { scene.commands.append(.image("MobileMenu/" + key, r, tint)) }
        func panel(_ r: PocketPixelRect) { scene.commands.append(.nine("MobileMenu/EditorSelected", r, .init(r: 130, g: 150, b: 120, a: 205), s, 8)) }
        func surface(_ r: PocketPixelRect, selected: Bool = false, enabled: Bool = true, material: String? = nil) {
            let key = enabled && pressed(r) ? "EditorPressed" : material ?? (selected ? "EditorSelected" : "EditorButton")
            scene.commands.append(.gradientNine("MobileMenu/" + key, r, enabled ? .white : PocketDrawColor.white.multiplied(0.5), PocketDrawColor(r: 185, g: 185, b: 215, a: 255).multiplied(enabled ? 1 : 0.5), s, 8))
        }
        func tool(_ r: PocketPixelRect, enabled: Bool = true) { scene.commands.append(.nine("MobileMenu/" + (enabled && pressed(r) ? "EditorPressed" : "EditorToolButton"), r, .white, s, 8)) }
        func footer(_ r: PocketPixelRect, _ icon: String, _ key: String, _ action: String) {
            surface(r); let size = max(20, Int(28 * s))
            let ir = PocketPixelRect(x: r.x + Int(10 * s), y: r.centerY - size / 2, width: size, height: size)
            image(icon, ir); label(t(key), .init(x: ir.right, y: r.y, width: r.right - ir.right - Int(8 * s), height: r.height), 0.76, center: true, display: true)
            hit(r, action)
        }
        func divider(_ r: PocketPixelRect) {
            let inset = max(1, Int(3 * s))
            scene.commands.append(.fill(.init(x: r.right - Int(44 * s), y: r.y + inset, width: max(1, Int((2 * s).rounded(.toNearestOrEven))), height: r.height - inset * 2), .init(r: 66, g: 86, b: 151, a: 255)))
            // Source rotates WorldDropdown by -Pi/2 around its center. Its
            // proportions come from the resolved source texture at max-size 20*s.
            scene.commands.append(.rotatedFit("MobileMenu/WorldDropdown", Float(r.right) - 22 * s, Float(r.centerY), 20 * s, -.pi / 2, .white))
        }
        panel(l.panel)
        let background = l.at(-120, 10, 114, 44), hud = l.at(-120, 60, 114, 44)
        surface(background, selected: state.background); label(t("Background"), background, 0.64, center: true); hit(background, "background")
        surface(hud, selected: state.hud); label(t("Interface"), hud, 0.64, center: true); hit(hud, "hud")
        if !editing {
            for (index, item) in [("EditorSimple", "Simple"), ("EditorAdvanced", "Advanced"), ("EditorCustom", "Custom")].enumerated() {
                let r = l.at(Float(10 + index * 172), 10, 172, 44), active = state.tab == index
                surface(r, selected: active)
                let size = max(20, Int(30 * s)), ir = PocketPixelRect(x: r.x + Int(8 * s), y: r.centerY - size / 2, width: size, height: size)
                image(item.0, ir, active ? .white : PocketDrawColor.white.multiplied(0.65))
                label(t(item.1), .init(x: ir.right, y: r.y, width: r.right - ir.right - Int(5 * s), height: r.height), 0.75, center: true, display: true)
                hit(r, "tab:\(index)")
            }
        } else {
            let copy = l.at(10, 10, 52, 44), title = l.at(70, 10, 340, 44), undo = l.at(420, 10, 48, 44), redo = l.at(474, 10, 52, 44)
            tool(copy); image("EditorCopy", .init(x: copy.centerX - Int(15 * s), y: copy.centerY - Int(15 * s), width: Int(30 * s), height: Int(30 * s))); hit(copy, "copy")
            surface(title); image("WorldName", .init(x: title.x + Int(10 * s), y: title.centerY - Int(15 * s), width: Int(30 * s), height: Int(30 * s)))
            label(state.presetName, .init(x: title.x + Int(45 * s), y: title.y, width: title.width - Int(50 * s), height: title.height), 0.82, center: true, display: true)
            for (r, key, enabled) in [(undo, "EditorUndo", state.canUndo), (redo, "EditorRedo", state.canRedo)] {
                tool(r, enabled: enabled); image(key, .init(x: r.centerX - Int(14 * s), y: r.centerY - Int(14 * s), width: Int(28 * s), height: Int(28 * s)), PocketDrawColor.white.multiplied(enabled ? 1 : 0.45))
                hit(r, key == "EditorUndo" ? "undo" : "redo", enabled: enabled)
            }
            footer(l.at(10, 66, 184, 48), "EditorDiscard", "Discard", "discard")
            let defaults = l.at(201, 66, 134, 48); surface(defaults, selected: pressed(defaults)); label(t("Defaults"), defaults, 0.68, center: true); hit(defaults, "defaults")
            footer(l.at(342, 66, 184, 48), "EditorApply", "Apply", "apply")
        }
        if state.tab == 2 {
            if state.view == .overview {
                let preset = l.at(62, 66, 230, 44), edit = l.at(300, 66, 166, 44)
                surface(preset); label(state.presetName, .init(x: preset.x, y: preset.y, width: preset.width - Int(30 * s), height: preset.height), 0.76, center: true, display: true); divider(preset); hit(preset, "presets")
                tool(edit); let size = max(20, Int(27 * s)), ir = PocketPixelRect(x: edit.x + Int(12 * s), y: edit.centerY - size / 2, width: size, height: size)
                image("EditorGear", ir); label(t("Edit"), .init(x: ir.right, y: edit.y, width: edit.right - ir.right, height: edit.height), 0.76, center: true, display: true); hit(edit, "edit")
                scene.commands += preview
                footer(l.at(10, 145, 166, 44), "Back", "Back", "back")
                footer(l.at(360, 145, 166, 44), "EditorMove", "Move", "edit")
                label(t("TryTheseControlsAndMoveThemWhereTheyFeelComfortableOrEditYourOwnCustomLayout"), l.screenAt(-80, 206, 696, 58), 0.7, center: true)
                if state.presetPicker {
                    scene.hits.removeAll()
                    for (i, name) in state.presets.prefix(4).enumerated() {
                        let r = l.at(62, Float(112 + i * 38), 230, 36)
                        surface(r, selected: i == state.selectedPreset); label(name, r, 0.72, center: true); hit(r, "preset:\(i)")
                    }
                }
            } else {
                panel(l.screenAt(0, 136, 536, 60))
                for (i, item) in [("EditorJoystick", "Joystick", PocketSourceControlKind.joystick), ("EditorPlainButton", "Button", .button), ("EditorRadial", "RadialMenu", .radialMenu)].enumerated() {
                    let r = l.screenAt(Float(10 + i * 172), 145, 172, 44), size = max(20, Int(28 * s))
                    surface(r, selected: state.addKind == item.2)
                    image(item.0, .init(x: r.x + Int(8 * s), y: r.centerY - size / 2, width: size, height: size))
                    label(t(item.1), .init(x: r.x + Int(42 * s), y: r.y, width: r.width - Int(46 * s), height: r.height), 0.68, center: true)
                    hit(r, "add:\(item.2.rawValue)")
                }
                let instruction = state.addKind == .joystick ? "TapAnywhereToAddANewJoystick" : state.addKind == .button ? "TapAnywhereToAddANewButton" : state.addKind == .radialMenu ? "TapAnywhereToAddANewRadialMenu" : "TapAnyControlToEditItOrHoldAndDragToMoveIt"
                label(t(instruction), l.screenAt(-80, 202, 696, 38), 0.7, center: true)
                scene.commands += preview
                // Property rows are drawn by the source property renderer below.
                if let control = state.selected { appendProperties(control, layout: l, state: state, strings: strings, to: &scene, actionIcon: actionIcon) }
            }
        } else {
            label(t(state.tab == 0 ? "UseTwoSticksToMoveAndAimWithSeparateShortcutButtons" : "UseTwoSticksToMoveAndAimSuitableForAdvancedPlay"), l.at(24, 66, 488, 48), 0.72, center: true, color: .init(r: 220, g: 228, b: 246, a: 255))
            scene.commands += preview
            footer(l.at(10, 145, 166, 44), "Back", "Back", "back"); footer(l.at(360, 145, 166, 44), "EditorMove", "Move", "custom")
        }
        if state.view == .actionPicker {
            scene.hits.removeAll()
            let p = l.actionPicker
            scene.commands.append(.fill(.init(x: 0, y: 0, width: l.width, height: l.height), PocketDrawColor.black.multiplied(0.28))); panel(p)
            label(t("ChooseAction"), l.property(p, 8, 4, 574, 38), 0.82, center: true, display: true)
            for (i, key) in ["BasicActions", "ModKeybinds", "FullKeyboard"].enumerated() {
                let r = l.property(p, Float(8 + i * 191), 43, 184, 35); surface(r, selected: state.bindingCategory == i); label(t(key), r, 0.66, center: true); hit(r, "category:\(i)")
            }
            let pages = max(1, (state.bindings.count + 23) / 24), page = min(pages - 1, max(0, state.bindingPage)), offset = page * 24
            if state.bindingCategory == 1 && state.bindings.isEmpty { label(t("NoModKeybindsAreLoaded"), l.property(p, 10, 110, 570, 60), 0.75, center: true) }
            for (i, binding) in state.bindings.dropFirst(offset).prefix(24).enumerated() {
                let r = l.property(p, Float(8 + i % 3 * 191), Float(83 + i / 3 * 40), 184, 36)
                let active = binding.action == state.activeBindingAction && binding.key == state.activeBindingKey
                let material = binding.action == "Grapple" || binding.action == "QuickMount" ? "EditorActionGreen" : binding.action == "Unbound" ? "EditorActionUnbound" : i % 3 == 0 ? "EditorSelected" : "EditorActionTeal"
                surface(r, material: active || pressed(r) ? "EditorPressed" : material)
                if binding.action == "KeyboardKey" { label(binding.label, r, 0.67, center: true) }
                else {
                    let size = max(17, Int(27 * s))
                    scene.commands += actionIcon(binding.action, .init(x: r.x + Int(7 * s), y: r.centerY - size / 2, width: size, height: size))
                    label(binding.label, .init(x: r.x + Int(38 * s), y: r.y, width: r.width - Int(48 * s), height: r.height), 0.64, right: true)
                }
                hit(r, "binding:\(offset + i)")
            }
            if pages > 1 {
                let previous = l.property(p, 268, 405, 84, 34), next = l.property(p, 498, 405, 84, 34)
                surface(previous, selected: pressed(previous)); surface(next, selected: pressed(next))
                label("<", previous, 0.7, center: true, color: page == 0 ? .init(r: 128, g: 128, b: 128, a: 255) : .white)
                label(">", next, 0.7, center: true, color: page == pages - 1 ? .init(r: 128, g: 128, b: 128, a: 255) : .white)
                label("\(page + 1) / \(pages)", l.property(p, 354, 405, 142, 34), 0.7, center: true)
                hit(previous, "previous"); hit(next, "next")
            }
            footer(l.property(p, 8, 405, 130, 34), "Back", "Back", "picker-back")
        } else if state.view == .copyPicker {
            scene.hits.removeAll()
            let p = l.copyPicker
            scene.commands.append(.fill(.init(x: 0, y: 0, width: l.width, height: l.height), PocketDrawColor.black.multiplied(0.28)))
            scene.commands.append(.menuNine("MobileMenu/Panel", p, .white, s, 12))
            label(t("CopyToPreset"), l.property(p, 8, 4, 364, 38), 0.82, center: true, display: true)
            for (i, name) in state.presets.prefix(4).enumerated() {
                let r = l.property(p, Float(10 + i % 2 * 181), Float(48 + i / 2 * 60), 174, 52)
                surface(r, selected: i == state.selectedPreset)
                image("WorldName", .init(x: r.x + Int(8 * s), y: r.centerY - Int(14 * s), width: Int(28 * s), height: Int(28 * s)))
                label(name, .init(x: r.x + Int(40 * s), y: r.y, width: r.width - Int(44 * s), height: r.height), 0.68, center: true); hit(r, "copy:\(i)")
            }
            footer(l.property(p, 125, 176, 130, 36), "Back", "Cancel", "picker-back")
        }
        return scene
    }
}
