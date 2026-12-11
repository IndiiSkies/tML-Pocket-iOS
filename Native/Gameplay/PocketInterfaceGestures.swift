import Foundation

struct PocketInterfacePreviewElement {
    let id: String
    let bounds: PocketPixelRect
}
// UpdateInterfaceRegionGesture / UpdateInventoryElementGesture. Input ordering
// is the original toolbar-first ordering; callers pass consumed/header/footer.
struct PocketInterfaceGestures {
    private var dragging = false, sizing = false, changed = false
    private var startX: Float = 0, startY: Float = 0, centerX: Float = 0, centerY: Float = 0
    private var originalScale: Float = 1, baseWidth: Float = 0, baseHeight: Float = 0
    var selectedElementID: String?
    static func resizeHandle(_ r: PocketPixelRect, scale: Float) -> PocketPixelRect {
        let size = max(1,min(min(r.width,r.height)/3,max(12,Int(24*scale))))
        return .init(x:r.right-size,y:r.bottom-size,width:size,height:size)
    }
    mutating func reset() { dragging = false; sizing = false; changed = false }
    @discardableResult mutating func regions(_ input: PocketMenuInputState, editor: inout PocketInterfaceEditorState, choices: [String], header: PocketPixelRect, footer: PocketPixelRect, width: Int, height: Int, scale: Float, consumed: Bool) -> Bool {
        var used = consumed
        if input.pressed && !used {
            if header.contains(input.pressX,input.pressY) || footer.contains(input.pressX,input.pressY) { return used }
            // Stable OrderByDescending: selected first, then original order.
            let ordered = choices.filter{$0 == editor.selected} + choices.filter{$0 != editor.selected}
            for region in ordered {
                let r = editor.bounds(region,width:width,height:height)
                guard r.contains(input.pressX,input.pressY) else { continue }
                editor.selected = region; startX = input.x; startY = input.y
                originalScale = editor.resolve(region,width:width,height:height).scale
                sizing = Self.resizeHandle(r,scale:scale).contains(input.pressX,input.pressY); dragging = !sizing
                editor.beginGesture(); used = true; break
            }
        }
        if input.down && dragging {
            editor.move(editor.selected,dx:input.x-startX,dy:input.y-startY,width:width,height:height,record:false)
            startX = input.x; startY = input.y; used = true
        }
        if input.down && sizing {
            let defaults = editor.defaultBounds(editor.selected,width,height)
            editor.setScale(editor.selected,scale:originalScale+(input.x-startX)/max(48,Float(defaults.width)),width:width,height:height,record:false)
            used = true
        }
        if input.released || !input.down { reset() }
        return used
    }
    @discardableResult mutating func elements(_ input: PocketMenuInputState, editor: inout PocketInterfaceEditorState, elements: [PocketInterfacePreviewElement], header: PocketPixelRect, footer: PocketPixelRect, width: Int, height: Int, scale: Float, safe: PocketPixelRect, consumed: Bool) -> Bool {
        var used = consumed
        let selected = elements.first{$0.id == selectedElementID}
        if input.pressed && !used && !header.contains(input.pressX,input.pressY) && !footer.contains(input.pressX,input.pressY) {
            for fallback in elements.reversed() {
                let element = selected?.bounds.contains(input.pressX,input.pressY) == true ? selected! : fallback
                guard element.bounds.contains(input.pressX,input.pressY) else { continue }
                sizing = selectedElementID == element.id && Self.resizeHandle(element.bounds,scale:scale).contains(input.pressX,input.pressY)
                dragging = !sizing; changed = false; selectedElementID = element.id
                startX = input.pressX; startY = input.pressY
                centerX = Float(element.bounds.centerX); centerY = Float(element.bounds.centerY)
                originalScale = editor.elementScale(element.id)
                baseWidth = Float(element.bounds.width)/originalScale; baseHeight = Float(element.bounds.height)/originalScale
                used = true; break
            }
        }
        if (input.down || input.released) && (dragging || sizing), let id = selectedElementID {
            let dx = input.x-startX, dy = input.y-startY, threshold = max(2,scale*3)
            if !changed && dx*dx+dy*dy >= threshold*threshold { editor.beginGesture(); changed = true }
            if changed {
                let newScale = sizing ? originalScale+2*(dx*baseWidth+dy*baseHeight)/max(1,baseWidth*baseWidth+baseHeight*baseHeight) : originalScale
                editor.placeElement(id,cx:dragging ? centerX+dx : centerX,cy:dragging ? centerY+dy : centerY,scale:newScale,baseWidth:baseWidth,baseHeight:baseHeight,width:width,height:height,safe:safe)
            }
            used = true
        }
        if !input.down || input.released { dragging = false; sizing = false }
        return used
    }
}
