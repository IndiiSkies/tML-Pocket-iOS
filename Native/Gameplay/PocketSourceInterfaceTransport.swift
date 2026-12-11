import Foundation
struct PocketSourceInterfaceElement: Codable,Equatable {let id:String,material:String;let bounds:PocketPixelRect}
struct PocketSourceInterfaceGeometry: Decodable {
    let session:String
    let width:Int,height:Int
    let elements:[PocketSourceInterfaceElement]
    let defaults:[String:PocketPixelRect],safe:[String:PocketPixelRect]
}
struct PocketSourceInterfacePreview: Encodable {
    let session:String,page:String
    let width:Int,height:Int
    let inventory:Bool,external:Bool,pause:Bool,background:Bool
    let profile:PocketInterfaceProfile
}
struct PocketSourceInterfaceCommit: Encodable {let session:String;let profile:PocketInterfaceProfile}
final class PocketSourceInterfaceSession {
    var geometry:PocketSourceInterfaceGeometry?
    var editor:PocketInterfaceEditorState
    var presentation=PocketInterfaceEditorPresentation()
    var gestures=PocketInterfaceGestures()
    var scaleDragging=false,toolbarPressed=false,toolbarDragging=false
    var grabX:Float=0,grabY:Float=0
    var baseElement:PocketSourceInterfaceElement?
    var baseElementScale:Float=1
    var commit:Int64?
    init(profile:PocketInterfaceProfile) {
        editor = .init(defaultBounds:{_,_,_ in .init(x:0,y:0,width:0,height:0)},safeBounds:{_,w,h in .init(x:0,y:0,width:w,height:h)})
        editor.defaultBounds = { [weak self] key,w,h in
            if key=="PauseMenu" {let l=PocketPauseSettingsLayout(width:w,height:h,settings:false);let a=l.panel,b=l.title;return .init(x:min(a.x,b.x),y:min(a.y,b.y),width:max(a.right,b.right)-min(a.x,b.x),height:max(a.bottom,b.bottom)-min(a.y,b.y))}
            return self?.geometry?.defaults[key] ?? .init(x:0,y:0,width:0,height:0)
        }
        editor.safeBounds = { [weak self] key,w,h in self?.geometry?.safe[key] ?? .init(x:0,y:0,width:w,height:h) }
        editor.open(profile)
        presentation.input.begin(.init(x:-1,y:-1,down:false));presentation.input.finish()
    }
    var choices:[String] {
        if editor.externalView {return []}
        if editor.inventoryView {return presentation.groups ? (presentation.page == "Pvp" ? ["Equipment","InventoryActions","Pvp"]:["InventoryItems","CoinAmmo","Equipment","InventoryActions"]):[]}
        return presentation.pause ? ["PauseMenu"]:["Hotbar"]
    }
    func refreshGeometry(_ value:PocketSourceInterfaceGeometry) {
        geometry=value;presentation.elements=value.elements
        if !presentation.elements.contains(where:{$0.id==presentation.selectedElement}) {presentation.selectedElement=presentation.elements.first?.id}
        gestures.selectedElementID=presentation.selectedElement
        editor.renderedRegions=Dictionary(uniqueKeysWithValues:choices.map{($0,editor.defaultBounds($0,value.width,value.height))})
    }
}
extension PocketSourceInterfaceSession {
    // Original toolbar/slider/region gesture ordering. Return only operations
    // that require the native document picker or a game-thread transaction.
    func sample(_ sample:PocketSelectionInput,scene:PocketInterfaceEditorScene,width:Int,height:Int)->String? {
        presentation.input.begin(sample)
        defer{presentation.input.finish()}
        if sample.cancelled || !sample.focused {gestures.reset();scaleDragging=false;toolbarPressed=false;toolbarDragging=false;return nil}
        if sample.escape {if presentation.texturesOpen{presentation.texturesOpen=false}else if presentation.pagesOpen{presentation.pagesOpen=false}else{return "discard"};return nil}
        let s=scene.scale
        if !presentation.texturesOpen && !presentation.pagesOpen {
            if presentation.input.pressed && scene.toggle.contains(sample.x,sample.y) {toolbarPressed=true;toolbarDragging=false;grabX=Float(scene.toggle.centerX)-sample.x;grabY=Float(scene.toggle.centerY)-sample.y}
            if toolbarPressed {
                presentation.input.consumed=true
                let dx=sample.x-presentation.input.pressX,dy=sample.y-presentation.input.pressY,threshold=max(5,8*s)
                if dx*dx+dy*dy>=threshold*threshold {toolbarDragging=true}
                if toolbarDragging && (sample.down || presentation.input.released) {
                    let inset=max(4,Int(18*1.8*min(Float(height)/1080,Float(width)/1920)*0.5)),top=max(inset,Int(8*s))
                    let cx=min(Float(width-top)-Float(scene.toggle.width)/2,max(Float(top)+Float(scene.toggle.width)/2,sample.x+grabX)),cy=min(Float(height-top)-Float(scene.toggle.height)/2,max(Float(top)+Float(scene.toggle.height)/2,sample.y+grabY))
                    var y=cy
                    let bounds=PocketPixelRect(x:Int(cx)-scene.toggle.width/2,y:Int(y)-scene.toggle.height/2,width:scene.toggle.width,height:scene.toggle.height)
                    if !presentation.hidden && bounds.intersects(scene.dock){y=Float(max(top,scene.dock.y-scene.toggle.height))+Float(scene.toggle.height)/2}
                    presentation.toolbarCenter=(cx/Float(width),y/Float(height))
                }
                if presentation.input.released && !toolbarDragging && scene.toggle.contains(sample.x,sample.y){presentation.hidden.toggle()}
                if !sample.down || presentation.input.released{toolbarPressed=false;toolbarDragging=false}
                return nil
            }
            let hit=PocketPixelRect(x:scene.slider.x-Int(12*s),y:scene.slider.y-Int(18*s),width:scene.slider.width+Int(24*s),height:scene.slider.height+Int(36*s))
            if !presentation.hidden && !editor.externalView && presentation.input.pressed && hit.contains(sample.x,sample.y) {
                scaleDragging=true;editor.beginGesture();baseElement=presentation.elements.first{$0.id==presentation.selectedElement};baseElementScale=editor.elementScale(presentation.selectedElement ?? "");presentation.input.consumed=true
            }
            if scaleDragging && sample.down {
                let maximum:Float=editor.inventoryView && !presentation.groups ? 2:editor.maximumScale(editor.selected,width:width,height:height)
                let value:Float=0.5+(maximum-0.5)*min(1,max(0,(sample.x-Float(scene.slider.x))/Float(max(1,scene.slider.width))))
                if editor.inventoryView && !presentation.groups,let e=baseElement {
                    let original=baseElementScale
                    editor.placeElement(e.id,cx:Float(e.bounds.centerX),cy:Float(e.bounds.centerY),scale:value,baseWidth:Float(e.bounds.width)/original,baseHeight:Float(e.bounds.height)/original,width:width,height:height,safe:editor.safeBounds("InventoryItems",width,height))
                } else {editor.setScale(editor.selected,scale:value,width:width,height:height,record:false)}
                presentation.input.consumed=true
            }
            if !sample.down || presentation.input.released {scaleDragging=false}
        }
        if let action=scene.hits.first(where:{presentation.input.hit($0.bounds)})?.action {
            let parts=action.split(separator:":",maxSplits:1).map(String.init)
            switch parts[0] {
            case "outside","inside":editor.inventoryView=action=="inside";editor.externalView=false;presentation.pause=false;editor.selected=editor.inventoryView ? presentation.page:"Hotbar";presentation.groups=false;presentation.selectedElement=nil
            case "external":editor.externalView=true;presentation.pause=false
            case "background":presentation.background.toggle()
            case "pause":presentation.pause.toggle();editor.selected=presentation.pause ? "PauseMenu":"Hotbar"
            case "groups":presentation.groups.toggle();gestures.reset();editor.selected=presentation.page
            case "pages":presentation.pagesOpen=true
            case "page":presentation.page=parts[1];editor.selected=parts[1];presentation.selectedElement=nil;presentation.pagesOpen=false
            case "pages-back":presentation.pagesOpen=false
            case "textures":presentation.textureElement=presentation.groups ? nil:presentation.selectedElement;presentation.textureError=false;presentation.texturesOpen=true
            case "texture-back":presentation.texturesOpen=false
            case "texture":presentation.textureIndex=Int(parts[1]) ?? 0;presentation.textureError=false
            case "texture-page":presentation.textureIndex=max(0,(presentation.textureIndex/18+(Int(parts[1]) ?? 0))*18);presentation.textureError=false
            case "reset-png":if let id=presentation.textureElement {editor.setElementTexture(id,uri:nil)}else if presentation.textureKeys.indices.contains(presentation.textureIndex){editor.setInventoryTexture(presentation.textureKeys[presentation.textureIndex],uri:nil)};presentation.textureError=false
            case "choose-png":return action
            case "undo":editor.restoreHistory(false)
            case "redo":editor.restoreHistory(true)
            case "next-region":if let i=choices.firstIndex(of:editor.selected), !choices.isEmpty{editor.selected=choices[(i+1)%choices.count]}
            case "reset":if editor.externalView{break};if editor.inventoryView && !presentation.groups,let id=presentation.selectedElement{editor.resetElement(id)}else{editor.resetSelected()}
            case "defaults":if !editor.externalView{editor.restoreDefaults()}
            case "apply","discard":return action
            default:break
            }
        }
        if !presentation.texturesOpen && !presentation.pagesOpen && !editor.externalView {
            if editor.inventoryView && !presentation.groups {
                _ = gestures.elements(presentation.input,editor:&editor,elements:presentation.elements.map{.init(id:$0.id,bounds:$0.bounds)},header:scene.toggle,footer:scene.dock,width:width,height:height,scale:s,safe:editor.safeBounds("InventoryItems",width,height),consumed:presentation.input.consumed)
                presentation.selectedElement=gestures.selectedElementID
            } else {_ = gestures.regions(presentation.input,editor:&editor,choices:choices,header:scene.toggle,footer:scene.dock,width:width,height:height,scale:s,consumed:presentation.input.consumed)}
        }
        return nil
    }
}
