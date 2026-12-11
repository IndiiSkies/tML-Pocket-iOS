import Foundation
var control = PocketSourceControl(id: "move", kind: .joystick, x: 0.2, y: 0.8)
control.appearance = .init(data: ["type": .string("joystick"), "stickKnobSize": .number(0.36), "newPackField": .object(["color": .integer(-16711936), "points": .array([.number(0.25), .number(0.75)])])])
control.customTexture = "pack/original.png"
let presets = (1...4).map { PocketSourcePreset(name: "Custom \($0)", controls: [control]) }
var state = PocketTouchEditorState(presets: presets, defaults: presets, active: 0, mode: 2, validate: { _ in })
let layout = PocketTouchEditorLayout(width: 2400, height: 1080, editingCustom: true)
state.beginEdit()
func sample(_ x: Float, _ y: Float, _ down: Bool) {
    let input = PocketSelectionInput(x: x, y: y, down: down)
    state.beginSample(input)
    state.gesture(input, layout: layout, inputBlocked: false) { control, x, y in
        let radius = control.radius(width: layout.width, height: layout.height, controlScale: 1.8)
        let center = control.center(width: layout.width, height: layout.height, radius: radius)
        let dx = x - center.x, dy = y - center.y
        return dx * dx + dy * dy <= radius * radius
    }
    state.finishSample()
}
sample(-1, -1, false)
sample(480, 864, true)
precondition(state.selected?.id == "move")
sample(489, 864, true)
precondition(state.selected?.x == 0.2) // strict > 6*scale threshold
sample(510, 864, true)
sample(510, 864, false)
precondition(state.presentation.canUndo && state.selected!.x > 0.2)
let moved = state.selected!.x
state.restoreHistory(false)
precondition(state.selected!.x == 0.2 && state.presentation.canRedo)
state.restoreHistory(true)
precondition(state.selected!.x == moved)
state.dispatch("appearance-shape")
precondition(state.selected!.appearance!.stickKnobSize > 0.36 && state.selected!.customTexture == nil)
precondition(state.selected!.appearance!.data["newPackField"] == control.appearance!.data["newPackField"])
state.dispatch("copy:1")
precondition(state.copies[1]!.name == "Custom 2" && state.copies[1]!.controls[0].x == moved)
let draft = state.draft, originals = state.presets
precondition(!state.apply { _, _, _ in false })
precondition(state.draft == draft && state.presets == originals && state.presentation.view == .edit)
precondition(state.apply { values, active, mode in values[1].name == "Custom 2" && active == 0 && mode == 2 })
precondition(state.draft == nil && state.presentation.view == .overview && state.presets[1].controls[0].x == moved)
let data = try JSONEncoder().encode(state.presets)
let roundTrip = try JSONDecoder().decode([PocketSourcePreset].self, from: data)
precondition(roundTrip == state.presets)
let legacy = Data(#"{"Id":"old","Kind":1,"JoystickRole":0,"Action":22,"Name":null,"X":0.3,"Y":0.4,"Size":1,"Multitouch":true}"#.utf8)
let decoded = try JSONDecoder().decode(PocketSourceControl.self, from: legacy)
precondition(decoded.kind == .button && decoded.action == "Unbound" && decoded.name.isEmpty)
var history = PocketSourceEditorHistory(presets[0])
history.record(presets[1]); _ = history.undo(); history.record(presets[2]); precondition(!history.canRedo)
print("PASS: source editor drag threshold, draft history, copied presets, failed-Apply rollback and imported metadata/numeric-enum round trip")

state.beginEdit()
sample(-1, -1, false)
sample(moved * 2400, 864, true)
sample(moved * 2400, 864, false)
state.keyboardNames = (0..<60).map { "Key\($0)" }
state.changeSelected { $0.action = "KeyboardKey"; $0.keyboardKey = "Key49" }
state.dispatch("binding:-1")
precondition(state.presentation.bindingCategory == 2 && state.presentation.bindingPage == 2)
state.dispatch("picker-back")
state.changeSelected { $0.action = "ModKeybind"; $0.modKeybind = "OriginalMod/Toggle" }
state.dispatch("binding:-1")
precondition(state.presentation.bindingCategory == 1 && state.presentation.activeBindingKey == "OriginalMod/Toggle")
var launcherControl = control
launcherControl.launcher = .init(data:["keycode":.string("NATIVE_KEYBOARD_Escape")])
precondition(state.editorBinding(launcherControl, slot:-1).key == "Escape")
print("PASS: source binding picker restores keyboard page, mod category and imported launcher prefixes")

var invalidControl = PocketSourceControl(id:"duplicate",kind:.radialMenu,x:.nan,y:2)
invalidControl.size = .infinity
invalidControl.radialActions = ["KeyboardKey", "QuickPotions", "Zoom", "Jump", "Grapple"]
invalidControl.radialKeyboardKeys = ["Missing"]
var invalidPreset = PocketSourcePreset(name:"  ",controls:[invalidControl,invalidControl])
PocketCustomControlValidation.validate(&invalidPreset,keyboardNames:["Escape"],launcherSupported:{_ in true},validateLauncher:{_ in},newID:{"regenerated"})
precondition(invalidPreset.name == "Custom 1" && invalidPreset.controls.count == 2)
precondition(invalidPreset.controls[0].x == 0.5 && invalidPreset.controls[0].y == 1 && invalidPreset.controls[0].size == 1)
precondition(invalidPreset.controls[1].id == "regenerated")
precondition(invalidPreset.controls[0].radialActions == ["Unbound","Unbound","Unbound","Jump"])
print("PASS: source custom-control finite bounds, duplicate IDs, keyboard validation and radial ABI validation")

var overview=PocketTouchEditorState(presets:presets,defaults:presets,active:0,mode:1,validate:{_ in})
precondition(!overview.presentation.input.waitForRelease)
overview.dispatch("tab:2")
precondition(overview.committedMode==1 && overview.draft==nil)
overview.dispatch("preset:1")
precondition(overview.committedMode==1 && overview.presentation.selectedPreset==1)
overview.beginEdit();overview.discard()
precondition(overview.committedMode==1)
var imported=control
imported.launcher = .init(data:["type":.string("joystick"),"name":.string("Imported")])
let imports=(1...4).map{PocketSourcePreset(name:"Imported \($0)",controls:[imported])}
var importedOverview=PocketTouchEditorState(presets:imports,defaults:presets,active:0,mode:1,validate:{_ in})
importedOverview.openCustomOverview()
precondition(importedOverview.defaultPreview != nil && importedOverview.presets==imports)
importedOverview.beginEdit()
precondition(importedOverview.draft==presets[0] && importedOverview.committedMode==1)
print("PASS: editor entry accepts the first tap; Custom overview/preset/discard preserve the active layout and imported-only presets use the original default preview")
