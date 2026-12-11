import Foundation
let box = PocketPixelRect(x:100,y:100,width:200,height:100)
let safe = PocketPixelRect(x:10,y:10,width:980,height:580)
var editor = PocketInterfaceEditorState(defaultBounds:{_,_,_ in box},safeBounds:{_,_,_ in safe})
var opening = PocketInterfaceProfile()
opening.style = "svg"; opening.inventoryTextures["Slot"] = "original.png"
editor.externalPanels["OriginalMod"] = .init(centerX:100,centerY:150,scale:1)
editor.open(opening)
precondition(editor.bounds("Hotbar",width:1000,height:600) == box)
editor.move("Hotbar",dx:0,dy:-0.125,width:1000,height:600)
let first = editor.resolve("Hotbar",width:1000,height:600).centerY
editor.move("Hotbar",dx:0,dy:-0.125,width:1000,height:600)
precondition(editor.resolve("Hotbar",width:1000,height:600).centerY < first)
editor.restoreHistory(false)
precondition(editor.resolve("Hotbar",width:1000,height:600).centerY == first)
editor.restoreHistory(true)
editor.setScale("Hotbar",scale:4,width:1000,height:600)
precondition(editor.resolve("Hotbar",width:1000,height:600).scale == 2)
editor.move("Hotbar",dx:10000,dy:10000,width:1000,height:600)
let clamped = editor.bounds("Hotbar",width:1000,height:600)
precondition(clamped.right <= safe.right && clamped.bottom <= safe.bottom)
editor.placeElement("Inventory0",cx:-10,cy:1000,scale:5,baseWidth:48,baseHeight:48,width:1000,height:600,safe:safe)
precondition(editor.elementScale("Inventory0") == 2)
editor.restoreDefaults()
precondition(editor.draft!.inventoryElements.isEmpty && editor.draft!.inventoryTextures == opening.inventoryTextures && editor.draft!.style == opening.style)
editor.externalView = true
editor.beginGesture()
editor.externalPanels["OriginalMod"]!.centerX = 400
editor.restoreHistory(false)
precondition(editor.externalPanels["OriginalMod"]!.centerX == 100)
editor.restoreHistory(true)
precondition(editor.externalPanels["OriginalMod"]!.centerX == 400)
var saveCount = 0
let applied = editor.apply {saveCount += 1}
precondition(applied != nil && saveCount == 1)
editor.close {saveCount += 1}
precondition(!editor.isOpen && editor.externalPanels["OriginalMod"]!.centerX == 100 && saveCount == 2)
let encoded = try JSONEncoder().encode(opening)
let decoded = try JSONDecoder().decode(PocketInterfaceProfile.self,from:encoded)
precondition(decoded == opening)
let source = Data(#"{"FormatVersion":1,"Regions":{"Hotbar":{"CenterX":0.2,"CenterY":0.3,"Scale":1.25}}}"#.utf8)
let sourceDecoded = try JSONDecoder().decode(PocketInterfaceProfile.self,from:source)
precondition(sourceDecoded.get("hotbar")!.scale == 1.25)
print("PASS: interface editor fractional drag, viewport clamps, undo/redo, texture preservation, external rollback and source JSON")

editor.open(nil)
var gesture = PocketInterfaceGestures(), pointer = PocketMenuInputState()
let empty = PocketPixelRect(x:0,y:0,width:0,height:0)
let element = PocketInterfacePreviewElement(id:"Inventory0",bounds:box)
func moveElement(_ x:Float,_ y:Float,_ down:Bool) {
    pointer.begin(.init(x:x,y:y,down:down))
    _ = gesture.elements(pointer,editor:&editor,elements:[element],header:empty,footer:empty,width:1000,height:600,scale:2,safe:safe,consumed:false)
    pointer.finish()
}
moveElement(-1,-1,false)
moveElement(150,150,true)
moveElement(155,150,true)
precondition(editor.draft!.inventoryElements.isEmpty && !editor.canUndo)
moveElement(156,150,true)
precondition(editor.draft!.inventoryElements["Inventory0"] != nil && editor.canUndo)
moveElement(160,150,false)
precondition(editor.draft!.inventoryElements["Inventory0"]!.centerX == 0.21)
editor.restoreHistory(false)
precondition(editor.draft!.inventoryElements.isEmpty)
print("PASS: source interface element gesture starts history at the exact movement threshold and commits release position")

let mixed = Data(#"{"Regions":{"Hotbar":{"CenterX":0.2,"CenterY":0.3,"Scale":1},"Life":null,"Mana":"bad","Unknown":{"CenterX":0.5,"CenterY":0.5}}}"#.utf8)
var mixedProfile = try JSONDecoder().decode(PocketInterfaceProfile.self,from:mixed)
mixedProfile.validate()
precondition(mixedProfile.regions.count == 1 && mixedProfile.get("Hotbar") != nil)
print("PASS: malformed individual profile entries do not discard valid source regions")

editor.open(nil)
for _ in 0..<40 { editor.move("Hotbar",dx:0.125,dy:0,width:1000,height:600) }
var undoCount = 0
while editor.canUndo { editor.restoreHistory(false); undoCount += 1 }
precondition(undoCount == 32)
var future = opening; future.formatVersion = 4; future.style = "unsupported"
future.regions["Hotbar"] = .init(centerX:0.5,centerY:0.5,scale:1)
future.validate()
precondition(future.regions.isEmpty && future.style == nil && future.formatVersion == 1)
print("PASS: source interface history cap and incompatible profile reset")
