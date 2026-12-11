import Foundation

extension PocketTouchEditorScene {
    // MobileMenuSystem.DrawCustomProperties and its property-row helpers.
    static func appendProperties(_ control: PocketSourceControl, layout l: PocketTouchEditorLayout, state: PocketTouchEditorPresentation, strings: [String: String], to scene: inout PocketEditorScene, actionIcon: (String, PocketPixelRect) -> [PocketGameplayCommand]) {
        guard state.view == .edit else { return }
        let p = l.customProperty(control: control), s = l.scale
        func t(_ key: String) -> String { strings[key] ?? key }
        func at(_ x: Float, _ y: Float, _ w: Float, _ h: Float) -> PocketPixelRect { l.property(p, x, y, w, h) }
        func label(_ value: String, _ r: PocketPixelRect, _ size: Float, center: Bool = false, color: PocketDrawColor = .white, right: Bool = false) { scene.commands.append(.label(value, r, size, center, color, false, s, .editor, right)) }
        func hit(_ r: PocketPixelRect, _ key: String) { scene.hits.append(.init(bounds: r, action: key)) }
        func surface(_ r: PocketPixelRect, selected: Bool = true) {
            let pressed = !state.input.blocked && state.input.down && !state.input.waitForRelease && !state.input.scrolling && r.contains(state.input.x, state.input.y) && r.contains(state.input.pressX, state.input.pressY)
            scene.commands.append(.gradientNine("MobileMenu/" + (pressed ? "EditorPressed" : selected ? "EditorSelected" : "EditorButton"), r, .white, .init(r: 185, g: 185, b: 215, a: 255), s, 8))
        }
        func bindingLabel(_ action: String, _ mod: String, _ key: String) -> String {
            if action == "KeyboardKey" { return key }
            if action == "ModKeybind" { return state.bindings.first(where: { $0.action == action && $0.key == mod })?.label ?? mod }
            return state.bindings.first(where: { $0.action == action })?.label ?? t(action)
        }
        func arrow(_ r: PocketPixelRect) {
            let inset = max(1, Int(3 * s))
            scene.commands.append(.fill(.init(x: r.right - Int(44 * s), y: r.y + inset, width: max(1, Int((2 * s).rounded(.toNearestOrEven))), height: r.height - inset * 2), .init(r: 66, g: 86, b: 151, a: 255)))
            scene.commands.append(.rotatedFit("MobileMenu/WorldDropdown", Float(r.right) - 22 * s, Float(r.centerY), 20 * s, -.pi / 2, .white))
        }
        func actionRow(_ r: PocketPixelRect, _ text: String, _ action: String, slot: Int = -1) {
            surface(r)
            let size = max(18, Int(28 * s))
            scene.commands += actionIcon(action, .init(x: r.x + Int(10 * s), y: r.centerY - size / 2, width: size, height: size))
            if slot >= 0 { label(String(slot), .init(x: r.x + Int(48 * s), y: r.y, width: Int(40 * s), height: r.height), 0.66) }
            let inset: Float = slot >= 0 ? 88 : 44
            label(text, .init(x: r.x + Int(inset * s), y: r.y, width: r.width - Int((inset + 56) * s), height: r.height), 0.66, right: true)
            arrow(r)
        }
        func delete(_ y: Float) {
            let r = at(10, y, 420, 42); surface(r)
            scene.commands += actionIcon("Trash", .init(x: r.x + Int(14 * s), y: r.centerY - max(20, Int(28 * s)) / 2, width: max(20, Int(28 * s)), height: max(20, Int(28 * s))))
            label(t("DeleteControl"), .init(x: r.x + Int(48 * s), y: r.y, width: r.width - Int(58 * s), height: r.height), 0.68, center: true)
            hit(r, "delete")
        }
        func appearance(_ y: Float) -> Float {
            guard let style = control.appearance else { return y }
            let shape = at(10, y, 207, 42), opacity = at(223, y, 207, 42)
            surface(shape); surface(opacity)
            let title = control.kind == .joystick ? t("StickCapSize") + " " + String(format: "%.0f%%", style.stickKnobSize * 100) : t(style.shape == "CIRCLE" ? "ControlCircle" : "ControlRectangle")
            label(title, shape, 0.65, center: true); label(t("Opacity") + " " + String(format: "%.0f%%", style.opacity * 100), opacity, 0.65, center: true)
            hit(shape, "appearance-shape"); hit(opacity, "appearance-opacity"); return y + 48
        }
        scene.commands.append(.nine("MobileMenu/EditorSelected", p, .init(r: 130, g: 150, b: 120, a: 205), s, 8))
        let sizeRow = at(10, 8, 420, 46); surface(sizeRow)
        label(t("SizeLabel"), at(22, 8, 180, 46), 0.68)
        let track = at(218, 22, 198, 20), rail = PocketPixelRect(x: track.x, y: track.centerY - Int(7 * s), width: track.width, height: Int(14 * s))
        scene.commands.append(.nine("MobileMenu/EditorSliderTrack", rail, .white, s, 6))
        let amount = (control.size - 0.35) / (2 - 0.35), kw = max(1, Int(25 * s)), kh = max(1, Int(32 * s))
        scene.commands.append(.image("MobileMenu/PlayerSliderKnob", .init(x: track.x + Int(amount * Float(track.width)) - kw / 2, y: track.centerY - kh / 2, width: kw, height: kh), .white))
        if let launcher = control.launcher {
            if launcher.type == "button" {
                let r = at(10, 58, 420, 42)
                actionRow(r, launcher.keycode, control.action); hit(r, "binding:-1"); delete(106)
            } else { delete(58) }
        } else if control.kind == .button {
            let row = at(10, 58, 420, 42); surface(row)
            scene.commands += actionIcon("Hand", at(10, 65, 28, 28))
            label(t("MultitouchLabel"), at(54, 58, 220, 42), 0.68)
            let toggle = PocketSettingGeometry.toggle(row, s)
            scene.commands.append(.nine("MobileMenu/EditorButton", .init(x: toggle.off.x, y: toggle.off.y, width: toggle.off.width + toggle.on.width, height: toggle.off.height), .white, s, 8))
            scene.commands.append(.nine("MobileMenu/" + (control.multitouch ? "ToggleOn" : "ToggleOff"), control.multitouch ? toggle.on : toggle.off, .white, s, 8))
            label(t("Off"), toggle.off, 0.65, center: true, color: control.multitouch ? .init(r: 128, g: 128, b: 128, a: 255) : .white)
            label(t("On"), toggle.on, 0.65, center: true, color: control.multitouch ? .white : .init(r: 128, g: 128, b: 128, a: 255))
            hit(toggle.off, "multitouch:0"); hit(toggle.on, "multitouch:1")
            let r = at(10, 106, 420, 42); actionRow(r, bindingLabel(control.action, control.modKeybind, control.keyboardKey), control.action); hit(r, "binding:-1")
            delete(appearance(154))
        } else if control.kind == .joystick {
            let r = at(10, 58, 420, 42); surface(r); label(t("JoystickRole"), at(22, 58, 180, 42), 0.68)
            let role = control.joystickRole == .grapple ? "GrappleAim" : control.joystickRole.rawValue
            label(t(role), at(260, 58, 158, 42), 0.7, center: true); hit(r, "role")
            delete(appearance(106))
        } else {
            for i in 0..<4 {
                let r = at(10, Float(58 + i * 42), 420, 38)
                let action = i < control.radialActions.count ? control.radialActions[i] : "Unbound"
                let mod = i < control.radialModKeybinds.count ? control.radialModKeybinds[i] : ""
                let key = i < control.radialKeyboardKeys.count ? control.radialKeyboardKeys[i] : ""
                actionRow(r, bindingLabel(action, mod, key), action, slot: i + 1); hit(r, "binding:\(i)")
            }
            delete(234)
        }
    }
}
