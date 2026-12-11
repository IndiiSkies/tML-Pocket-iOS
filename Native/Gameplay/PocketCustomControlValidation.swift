import Foundation

// MobileCustomControls.Validate. Input tables and launcher validation come from
// the platform/game adapter; no game-version-dependent key names are guessed.
enum PocketCustomControlValidation {
    static func validate(_ preset: inout PocketSourcePreset, keyboardNames: Set<String>, launcherSupported: (PocketSourceLauncher) -> Bool, validateLauncher: (inout PocketSourceLauncher) throws -> Void, newID: () -> String = { "control-" + UUID().uuidString.replacingOccurrences(of:"-",with:"").lowercased() }) {
        if preset.name.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty { preset.name = "Custom 1" }
        preset.name = preset.name.trimmingCharacters(in:.whitespacesAndNewlines)
        var ids = Set<String>(), valid: [PocketSourceControl] = []
        func clampFinite(_ value: Float, _ minimum: Float, _ maximum: Float, _ fallback: Float) -> Float { value.isFinite ? min(maximum,max(minimum,value)) : fallback }
        for var control in preset.controls {
            if let launcher = control.launcher, !launcherSupported(launcher) { continue }
            if control.kind == .button && !PocketSourceActions.names.contains(control.action) { continue }
            if control.id.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty || !ids.insert(control.id).inserted { control.id = newID() }
            control.x = clampFinite(control.x,0,1,0.5); control.y = clampFinite(control.y,0,1,0.5); control.size = clampFinite(control.size,0.35,2,1)
            if !keyboardNames.contains(control.keyboardKey) { control.keyboardKey = "" }
            if control.action == "KeyboardKey" && control.keyboardKey.isEmpty { control.action = "Unbound" }
            if var appearance = control.appearance {
                do { try validateLauncher(&appearance); control.appearance = appearance } catch { control.appearance = nil }
            }
            if var launcher = control.launcher {
                do { try validateLauncher(&launcher); control.launcher = launcher } catch { continue }
            }
            if control.kind == .radialMenu {
                control.radialActions = Array(control.radialActions.prefix(4)).map { PocketSourceActions.names.contains($0) && $0 != "QuickPotions" && $0 != "Zoom" ? $0 : "Unbound" }
                control.radialModKeybinds = Array(control.radialModKeybinds.prefix(4))
                control.radialKeyboardKeys = Array(control.radialKeyboardKeys.prefix(4)).map { keyboardNames.contains($0) ? $0 : "" }
                while control.radialActions.count < 4 { control.radialActions.append("Unbound") }
                while control.radialModKeybinds.count < 4 { control.radialModKeybinds.append("") }
                while control.radialKeyboardKeys.count < 4 { control.radialKeyboardKeys.append("") }
                for slot in 0..<4 where control.radialActions[slot] == "KeyboardKey" && control.radialKeyboardKeys[slot].isEmpty { control.radialActions[slot] = "Unbound" }
            } else { control.radialActions = [] }
            valid.append(control)
        }
        preset.controls = valid
    }
}
