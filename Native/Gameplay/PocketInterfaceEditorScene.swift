import Foundation

struct PocketInterfaceEditorPresentation {
    var hidden = false, background = true, pause = false, groups = false, pagesOpen = false, texturesOpen = false, textureError = false
    var page = "InventoryItems", textureIndex = 0
    var textureElement: String?
    var toolbarCenter: (Float,Float)?
    var elements: [PocketSourceInterfaceElement] = []
    var textureKeys: [String] = []
    var selectedElement: String?
    var input = PocketMenuInputState()
    static let pages = ["InventoryItems","CoinAmmo","Equipment","InventoryActions","Crafting","Housing","Pvp"]
    var editingElements: Bool { !groups }
    static func elementName(_ e:PocketSourceInterfaceElement,_ strings:[String:String],materials:[String])->String {
        func t(_ k:String)->String{strings[k] ?? k}
        let id=e.id,prefix=String(id.prefix{!$0.isNumber}),suffix=String(id.dropFirst(prefix.count))
        if let index=Int(suffix),let key=["Inventory":"InventoryElementSlot","CoinAmmo":"CoinsAndAmmo","Recipe":"CraftingArea","Container":"LayoutContainer","ShopSlot":"LayoutShop","Housing":"LayoutHousing","Team":"Team"][prefix]{return t(key)+" "+String(prefix=="CoinAmmo" ? index-49:index+1)}
        if id.hasPrefix("Gear"){return t("InvArtEquipment")+" "+id.dropFirst(4).replacingOccurrences(of:"_",with:"·")}
        let actions=["ShopClose":"Close","ContainerClose":"Close","ReforgeClose":"Close","ShopBuy":"Buy","ShopSell":"Sell","SelectedAction":"OpenUse","ReforgeAction":"LayoutReforge","ReforgeSlot":"LayoutReforge","Trash":"InvArtTrash","CraftClearSearch":"InventoryClearSearch","HousingPrevious":"InventoryPreviousPage","CraftPrevious":"InventoryPreviousPage","HousingNext":"InventoryNextPage","CraftNext":"InventoryNextPage","SplitInput":"InventorySplitInput","SplitOutput":"InventorySplitOutput"]
        if let key=actions[id]{return t(key)}
        return materials.contains(e.material) ? t("InvArt"+e.material):id
    }
    static func regionKey(_ region:String) -> String {
        ["Hotbar":"Hotbar","InventoryItems":"ItemGrid","CoinAmmo":"CoinsAndAmmo","InventoryActions":"InventoryControls","Equipment":"EquipmentAndLoadouts","Crafting":"CraftingArea"][region] ?? "Layout"+region
    }
}
struct PocketInterfaceEditorScene {
    var commands:[PocketGameplayCommand] = [], hits:[PocketEditorHit] = []
    var dock = PocketPixelRect(x:0,y:0,width:0,height:0), toggle = PocketPixelRect(x:0,y:0,width:0,height:0), slider = PocketPixelRect(x:0,y:0,width:0,height:0)
    var scale:Float = 1
    static func draw(width:Int,height:Int,wanted:Float,editor:PocketInterfaceEditorState,state:PocketInterfaceEditorPresentation,strings:[String:String]) -> Self {
        var result = Self()
        let s = min(PocketPauseSettingsLayout(width:width,height:height,settings:true,wanted:wanted).scale,Float(width)/900)
        result.scale = s
        func t(_ key:String)->String {strings[key] ?? key}
        func label(_ value:String,_ r:PocketPixelRect,_ size:Float,_ color:PocketDrawColor = .white,display:Bool = false) {result.commands.append(.label(value,r,size,true,color,display,s,.menu))}
        func surface(_ r:PocketPixelRect,_ active:Bool = false,_ enabled:Bool = true) {
            let p = state.input
            let pressed = p.down && !p.waitForRelease && !p.blocked && r.contains(p.x,p.y) && r.contains(p.pressX,p.pressY)
            result.commands.append(.gradientNine("MobileMenu/"+(pressed && enabled ? "EditorPressed" : active ? "EditorSelected":"EditorButton"),r,enabled ? .white:.white.multiplied(0.5),PocketDrawColor(r:185,g:185,b:215,a:255).multiplied(enabled ? 1:0.5),s,8))
        }
        func button(_ r:PocketPixelRect,_ value:String,_ action:String,_ active:Bool = false,_ enabled:Bool = true,_ size:Float = 0.62) {
            surface(r,active,enabled);label(value,r,size,enabled ? .white:.init(r:128,g:128,b:128,a:255),display:true)
            if enabled {result.hits.append(.init(bounds:r,action:action))}
        }
        func region(_ name:String,_ r:PocketPixelRect,_ selected:Bool) {
            guard r.width>0 && r.height>0 else {return}
            let color = selected ? PocketDrawColor(r:255,g:219,b:106,a:255):PocketDrawColor(r:117,g:205,b:228,a:255),edge=max(2,Int(3*s))
            for b in [PocketPixelRect(x:r.x,y:r.y,width:r.width,height:edge),.init(x:r.x,y:r.bottom-edge,width:r.width,height:edge),.init(x:r.x,y:r.y,width:edge,height:r.height),.init(x:r.right-edge,y:r.y,width:edge,height:r.height)] {result.commands.append(.fill(b,color))}
            if selected {let h=PocketInterfaceGestures.resizeHandle(r,scale:s);result.commands.append(.fill(h,.white));result.commands.append(.fill(.init(x:h.x+h.width/3,y:h.y+h.width/3,width:h.width/3,height:h.width/3),color))}
            label(name,.init(x:r.x,y:r.y-Int(25*s),width:max(r.width,Int(100*s)),height:Int(24*s)),0.62,color)
        }
        if state.texturesOpen {
            let keys=state.textureKeys
            guard !keys.isEmpty else {return result}
            let index=min(keys.count-1,max(0,state.textureIndex)),key=keys[index],unit=max(1,Int(min(62*s,min(Float(width)/7,Float(height)/5.7)))),left=(width-6*unit)/2,top=(height-5*unit)/2
            result.commands += [.fill(.init(x:0,y:0,width:width,height:height),.black.multiplied(0.65)),.fill(.init(x:left-unit/5,y:top-unit/5,width:6*unit+2*(unit/5),height:5*unit+2*(unit/5)),.init(r:28,g:34,b:43,a:255))]
            func b(_ x:Int,_ y:Int,_ span:Int,_ title:String,_ command:String,_ enabled:Bool = true){button(.init(x:left+x*unit+2,y:top+y*unit+2,width:span*unit-4,height:unit-4),title,command,false,enabled,0.63)}
            if let id=state.textureElement {
                let e=state.elements.first{$0.id==id}
                label(state.textureError ? t("InventoryPngLimits"):(e.map{PocketInterfaceEditorPresentation.elementName($0,strings,materials:state.textureKeys)} ?? id),.init(x:left,y:top,width:6*unit,height:unit),0.75)
                result.commands.append(.fit(editor.draft?.inventoryElementTextures[id] ?? ("MobileInventory/"+(e?.material ?? "Slot")),.init(x:left+2*unit,y:top+unit+unit/2,width:2*unit,height:2*unit),.white))
            } else {
                let page=index/18,pages=(keys.count+17)/18
                label(t(state.textureError ? "InventoryPngLimits":"InvArt"+key),.init(x:left,y:top,width:3*unit,height:unit),0.66)
                b(3,0,1,"‹","texture-page:-1",page>0);label("\(page+1)/\(pages)",.init(x:left+4*unit,y:top,width:unit,height:unit),0.55);b(5,0,1,"›","texture-page:1",page+1<pages)
                for cell in 0..<18 where page*18+cell<keys.count {
                    let i=page*18+cell,r=PocketPixelRect(x:left+cell%6*unit+2,y:top+(1+cell/6)*unit+2,width:unit-4,height:unit-4)
                    surface(r,i==index);result.commands.append(.fit(editor.draft?.inventoryTextures[keys[i]] ?? ("MobileInventory/"+keys[i]),r,.white));result.hits.append(.init(bounds:r,action:"texture:\(i)"))
                }
            }
            b(0,4,2,t("ChooseInventoryPng"),"choose-png")
            b(2,4,2,t("ResetInventoryPng"),"reset-png",state.textureElement.map{editor.draft?.inventoryElementTextures[$0] != nil} ?? (editor.draft?.inventoryTextures[key] != nil))
            b(4,4,2,t("Back"),"texture-back");return result
        }
        if state.pagesOpen {
            let pages=PocketInterfaceEditorPresentation.pages,rows=(pages.count+1)/2,total=rows+2,h=max(1,min(Int(48*s),height/(total+1))),w=min(width/2-4,Int(200*s)),x=width/2-w,y=(height-total*h)/2
            result.commands.append(.fill(.init(x:0,y:0,width:width,height:height),.black.multiplied(0.65)))
            result.commands.append(.nine("MobileMenu/EditorSelected",.init(x:x-4,y:y-4,width:2*w+8,height:total*h+8),.init(r:130,g:150,b:120,a:205),s,8))
            label(t("InventoryElementPage"),.init(x:x,y:y,width:w*2,height:h),0.75)
            for (i,page) in pages.enumerated(){button(.init(x:x+i%2*w+2,y:y+(1+i/2)*h+2,width:w-4,height:h-4),t(PocketInterfaceEditorPresentation.regionKey(page)),"page:"+page,page==state.page,true,0.64)}
            button(.init(x:x+w/2,y:y+(total-1)*h+2,width:w,height:h-4),t("Back"),"pages-back");return result
        }
        let dw=min(Int(900*s),width-Int(20*s)),dh=Int(112*s)
        let dock=PocketPixelRect(x:(width-dw)/2,y:height-dh-Int(8*s),width:dw,height:dh)
        result.dock=state.hidden ? .init(x:0,y:0,width:0,height:0):dock
        let inset=max(4,Int(18*1.8*min(Float(height)/1080,Float(width)/1920)*0.5)),safeTop=max(inset,Int(8*s)),bw=max(1,Int(132*s)),bh=max(1,Int(40*s))
        let center=state.toolbarCenter ?? (0.5,Float(safeTop+bh/2)/Float(height))
        var toggle=PocketPixelRect(x:Int(min(Float(width-safeTop-bw),max(Float(safeTop),center.0*Float(width)-Float(bw)/2))),y:Int(min(Float(height-safeTop-bh),max(Float(safeTop),center.1*Float(height)-Float(bh)/2))),width:bw,height:bh)
        if !state.hidden && toggle.intersects(dock){toggle.y=max(safeTop,dock.y-bh)}
        result.toggle=toggle
        if editor.externalView {label(t("OpenModPanelForLayoutPreview"),.init(x:0,y:height/3,width:width,height:Int(42*s)),0.8,.init(r:225,g:230,b:240,a:255))}
        else if editor.inventoryView && !state.groups {
            if let e=state.elements.first(where:{$0.id==state.selectedElement}) ?? state.elements.first {region(PocketInterfaceEditorPresentation.elementName(e,strings,materials:state.textureKeys),e.bounds,true)}
        } else {
            for name in ["Hotbar","PauseMenu","InventoryItems","CoinAmmo","Equipment","InventoryActions","Crafting","Housing","Pvp"] where editor.renderedRegions[name] != nil {region(t(PocketInterfaceEditorPresentation.regionKey(name)),editor.bounds(name,width:width,height:height),editor.selected==name)}
        }
        if !state.hidden {
            result.commands.append(.nine("MobileMenu/EditorSelected",dock,.init(r:188,g:198,b:215,a:238),s,10))
            let left=dock.x+Int(8*s),right=dock.x+Int(408*s),y1=dock.y+Int(8*s),y2=dock.y+Int(62*s)
            func r(_ x:Float,_ y:Int,_ w:Float,_ h:Float = 40)->PocketPixelRect{.init(x:left+Int(x*s),y:y,width:Int(w*s),height:Int(h*s))}
            button(r(0,y1,76),t("OutsideInventory"),"outside",!editor.inventoryView && !editor.externalView)
            button(r(79,y1,76),t("InsideInventory"),"inside",editor.inventoryView && !editor.externalView)
            button(r(158,y1,76),t("ModUI"),"external",editor.externalView)
            button(r(237,y1,76),t("Background"),"background",state.background)
            for (i,enabled) in [editor.canUndo,editor.canRedo].enumerated() {
                let b=r(Float(320+i*44),y1,38);surface(b,false,enabled)
                result.commands.append(.rotatedFit("MobileMenu/Back",Float(b.centerX),Float(b.centerY),20*s,i==0 ? 0:Float.pi,enabled ? .white:.init(r:192,g:192,b:192,a:255)))
                if enabled {result.hits.append(.init(bounds:b,action:i==0 ? "undo":"redo"))}
            }
            if editor.inventoryView && !editor.externalView {
                button(r(0,y2,98),t(state.groups ? "InventoryEditGroups":"InventoryEditElements")+" ⇄","groups")
                button(r(104,y2,143),t(PocketInterfaceEditorPresentation.regionKey(state.page))+" ›","pages")
                button(r(253,y2,140),t(state.groups ? "InventoryArtwork":"InventoryElementTexture"),"textures",false,state.groups || state.selectedElement != nil)
            } else {
                button(r(0,y2,154),t(editor.externalView ? "ModUI":"LayoutPauseMenu"),"pause",state.pause,!editor.externalView)
                label(editor.externalView ? t("NoEditableModUi"):t(PocketInterfaceEditorPresentation.regionKey(editor.selected))+"  ›",r(160,y2,230),0.54,display:true)
                result.hits.append(.init(bounds:r(160,y2,230),action:"next-region"))
            }
            func footer(_ x:Float,_ w:Float,_ key:String,_ icon:String,_ action:String){let b=PocketPixelRect(x:right+Int(x*s),y:y1,width:Int(w*s),height:Int(40*s));surface(b);let size=max(20,Int(28*s)),ir=PocketPixelRect(x:b.x+Int(10*s),y:b.centerY-size/2,width:size,height:size);result.commands.append(.image("MobileMenu/"+icon,ir,.white));label(t(key),.init(x:ir.right,y:b.y,width:b.right-ir.right-Int(8*s),height:b.height),0.76,display:true);result.hits.append(.init(bounds:b,action:action))}
            footer(0,92,editor.inventoryView && !state.groups ? "ResetInventoryElement":"ResetRegion","Back","reset");footer(98,100,"Defaults","Back","defaults");footer(204,84,"Discard","EditorDiscard","discard");footer(294,84,"Apply","EditorApply","apply")
            let element=state.elements.first{$0.id==state.selectedElement},canScale=editor.externalView ? false:editor.inventoryView && !state.groups ? element != nil:!editor.renderedRegions.isEmpty
            let maximum:Float=editor.inventoryView && !state.groups || editor.externalView ? 2:editor.maximumScale(editor.selected,width:width,height:height)
            let value=editor.inventoryView && !state.groups ? editor.elementScale(state.selectedElement ?? ""):editor.resolve(editor.selected,width:width,height:height).scale
            let slider=PocketPixelRect(x:right+Int(58*s),y:y2+Int(14*s),width:Int(180*s),height:Int(12*s));result.slider=slider
            label(t("Size"),.init(x:right,y:y2,width:Int(54*s),height:Int(40*s)),0.68)
            result.commands.append(.fill(slider,PocketDrawColor(r:55,g:65,b:78,a:255).multiplied(canScale ? 1:0.45)))
            let knobX=slider.x+Int((value-0.5)/max(0.001,maximum-0.5)*Float(slider.width))
            result.commands.append(.image("MobileMenu/PlayerSliderKnob",.init(x:knobX-Int(10*s),y:slider.centerY-Int(13*s),width:Int(20*s),height:Int(26*s)),canScale ? .white:.init(r:192,g:192,b:192,a:255)))
            label(canScale ? String(format:"%.2f×",value):t("MoveOnly"),.init(x:slider.right+Int(4*s),y:y2,width:Int(54*s),height:Int(40*s)),0.56)
            if editor.inventoryView && !state.groups,let element {label(PocketInterfaceEditorPresentation.elementName(element,strings,materials:state.textureKeys),.init(x:slider.right+Int(64*s),y:y2,width:dock.right-slider.right-Int(72*s),height:Int(40*s)),0.62)}
        }
        button(toggle,t(state.hidden ? "ShowLayoutToolbar":"HideLayoutToolbar"),"toolbar",false,true,0.66)
        return result
    }
}
