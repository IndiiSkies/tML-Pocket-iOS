#if canImport(UIKit)
import UIKit

struct PocketSourceHit:Decodable {
    struct Vertex:Decodable {let x:Float,y:Float}
    let x:Float,y:Float,radius:Float,width:Float,height:Float,rotation:Float
    let kind:String
    let polygon:[Vertex]?
    let bounds:PocketPixelRect?
    var valid:Bool {[x,y,radius,width,height,rotation].allSatisfy(\.isFinite) && radius>=0 && width>=0 && height>=0 && (polygon?.count ?? 0)<=128 && (polygon?.allSatisfy{$0.x.isFinite && $0.y.isFinite} ?? true)}
    func contains(_ px:Float,_ py:Float)->Bool {
        if kind=="rect" || kind=="toolbar" {return bounds?.contains(px,py) ?? false}
        let dx=px-x,dy=py-y
        if kind=="circle" {return dx*dx+dy*dy<=radius*radius}
        guard width>0,height>0 else{return false}
        let angle = -rotation * Float.pi / 180,co=cos(angle),si=sin(angle)
        let lx=dx*co-dy*si,ly=dx*si+dy*co,ux=lx/width+0.5,uy=ly/height+0.5
        guard ux>=0,uy>=0,ux<=1,uy<=1 else{return false}
        if kind=="launcher-circle" {let r=min(width,height)/2;return lx*lx+ly*ly<=r*r}
        if kind=="polygon",let polygon,polygon.count>=3 {
            var inside=false,j=polygon.count-1
            for i in polygon.indices {let a=polygon[i],b=polygon[j];if (a.y>uy) != (b.y>uy) && ux<(b.x-a.x)*(uy-a.y)/(b.y-a.y)+a.x {inside.toggle()};j=i}
            return inside
        }
        return true
    }
}
struct PocketSourceHitLayout:Decodable {
    let session:String,width:Int,height:Int,active:Bool,world:Bool,controls:[PocketSourceHit],blocked:[PocketPixelRect]
    var valid:Bool {(16...8192).contains(width) && (16...8192).contains(height) && controls.count<=512 && controls.allSatisfy(\.valid)}
}
@MainActor
final class PocketSourceTouchView:UIView {
    let root:URL,session:String,events:PocketPanelEvents
    private var timer:Timer?
    private var layout:PocketSourceHitLayout?
    private var contacts:[UITouch:Int]=[:]
    private var identifier=0
    private let connection=UUID().uuidString.replacingOccurrences(of:"-",with:"").lowercased()
    private var sequence:Int64=0
    private var ready=false,stopped=false,polling=false
    private var transport:PocketSourceTransport!
    private var layoutModified=Date.distantPast
    private var layoutData:Data?
    init(payload:PocketGameplayPayload,events:PocketPanelEvents)throws {
        self.root=URL(fileURLWithPath:payload.bridgeRoot);self.events=events
        session=try PocketGameplayTransport(root:root).session
        super.init(frame:.zero);try PocketGameplayRecipeExport.prepare(artworkRoot:URL(fileURLWithPath:payload.artworkRoot),bridgeRoot:root);isOpaque=false;backgroundColor = .clear;isMultipleTouchEnabled=true
        transport=PocketSourceTransport(root:root,session:session,connection:connection)
        timer=Timer.scheduledTimer(withTimeInterval:1.0/60,repeats:true){[weak self] _ in MainActor.assumeIsolated{self?.refresh()}}
        refresh()
    }
    required init?(coder:NSCoder){fatalError("Use payload")}
    func stop() {
        guard !stopped else{return};stopped=true;cancelAll();timer?.invalidate();timer=nil
        transport.close()
    }
    private struct CraftSearch: Codable { let session:String; let id:String; let text:String; let title:String }
    private var craftSearchID:String?
    private func presentCraftSearch(_ data:Data?) throws {
        guard let data else{return}
        let request=try JSONDecoder().decode(CraftSearch.self,from:data)
        guard request.session==session,request.id != craftSearchID,window != nil else{return}
        var responder:UIResponder?=self
        while responder != nil && !(responder is UIViewController){responder=responder?.next}
        guard let controller=responder as? UIViewController,controller.presentedViewController==nil else{return}
        craftSearchID=request.id
        let alert=UIAlertController(title:request.title,message:nil,preferredStyle:.alert)
        alert.addTextField{field in field.text=request.text;field.placeholder=request.title;field.autocapitalizationType = .none;field.autocorrectionType = .no}
        func finish(_ cancelled:Bool) {
            let packet:[String:Any]=["session":request.session,"id":request.id,"text":String((alert.textFields?.first?.text ?? "").prefix(128)),"cancelled":cancelled]
            do {self.transport.writeCraftResult(try JSONSerialization.data(withJSONObject:packet))}catch{NSLog("Pocket crafting search: %@",String(describing:error))}
        }
        alert.addAction(UIAlertAction(title:"Cancel",style:.cancel){_ in finish(true)})
        alert.addAction(UIAlertAction(title:request.title,style:.default){_ in finish(false)})
        controller.present(alert,animated:true)
    }
    private func unavailable() {
        cancelAll();layout=nil;layoutData=nil;transport.revoke()
        if ready {ready=false;_ = events.send("source-unavailable")}
    }
    private func refresh() {
        guard !stopped,!polling else{return}
        polling=true
        transport.poll { [weak self] snapshot in
            DispatchQueue.main.async {
                guard let self,!self.stopped else{return}
                self.polling=false
                guard let snapshot,abs(snapshot.modified.timeIntervalSinceNow)<2 else {self.unavailable();return}
                do {
                    if self.layoutData != snapshot.layout {
                        let value=try JSONDecoder().decode(PocketSourceHitLayout.self,from:snapshot.layout)
                        guard value.session==self.session,value.valid else {self.unavailable();return}
                        if !value.active {self.cancelAll()}
                        self.layout=value;self.layoutData=snapshot.layout
                    }
                    self.layoutModified=snapshot.modified
                    self.transport.renew { [weak self] live in
                        DispatchQueue.main.async {
                            guard let self,!self.stopped else{return}
                            if !live {self.unavailable();return}
                            if !self.ready {self.ready=true;_ = self.events.send("source-ready")}
                        }
                    }
                    try self.presentCraftSearch(snapshot.craftSearch)
                } catch {self.unavailable()}
            }
        }
    }
    override func point(inside point:CGPoint,with event:UIEvent?)->Bool {
        if let touches=event?.allTouches,!touches.isEmpty,touches.allSatisfy({$0.type != .direct && $0.type != .stylus}){return false}
        guard ready,abs(layoutModified.timeIntervalSinceNow)<2,let layout,layout.active,bounds.width>0,bounds.height>0 else{return false}
        let x=Float(point.x/bounds.width)*Float(layout.width),y=Float(point.y/bounds.height)*Float(layout.height)
        if layout.controls.contains(where: { $0.kind == "toolbar" && $0.contains(x, y) }) { return true }
        if layout.blocked.contains(where:{$0.contains(x,y)}) {return false}
        return layout.world || layout.controls.contains{$0.contains(x,y)}
    }
    private func send(_ id:Int,_ phase:String,_ point:CGPoint) {
        guard bounds.width>0,bounds.height>0 else{return}
        sequence=max(sequence+1,Int64(Date().timeIntervalSince1970*1_000_000))
        let x=Float(point.x/bounds.width),y=Float(point.y/bounds.height)
        guard x.isFinite,y.isFinite else{return}
        let packet="\(session)|\(connection)|\(sequence)|\(id)|\(phase)|\(x)|\(y)"
        transport.send(packet,sequence:sequence,move:phase=="move",contact:id)
    }
    private func cancelAll(){for (touch,id) in contacts {send(id,"cancel",touch.location(in:self))};contacts.removeAll()}
    override func touchesBegan(_ touches:Set<UITouch>,with event:UIEvent?) {
        for touch in touches.sorted(by:{$0.timestamp<$1.timestamp}) where contacts.count<16 {
            guard touch.type == .direct || touch.type == .stylus,point(inside:touch.location(in:self),with:event) else{continue}
            identifier+=1;contacts[touch]=identifier;send(identifier,"down",touch.location(in:self))
        }
    }
    override func touchesMoved(_ touches:Set<UITouch>,with event:UIEvent?){for touch in touches {if let id=contacts[touch]{send(id,"move",touch.location(in:self))}}}
    override func touchesEnded(_ touches:Set<UITouch>,with event:UIEvent?){for touch in touches{if let id=contacts.removeValue(forKey:touch){send(id,"up",touch.location(in:self))}}}
    override func touchesCancelled(_ touches:Set<UITouch>,with event:UIEvent?){for touch in touches{if let id=contacts.removeValue(forKey:touch){send(id,"cancel",touch.location(in:self))}}}
    override func didMoveToWindow(){super.didMoveToWindow();if window==nil{cancelAll()}}
}
@MainActor
final class PocketSourceControlsController:UIViewController {
    let events:PocketPanelEvents
    private let payload:PocketGameplayPayload
    private var touchView:PocketSourceTouchView?
    init(payload:PocketGameplayPayload,events:PocketPanelEvents){self.payload=payload;self.events=events;super.init(nibName:nil,bundle:nil)}
    required init?(coder:NSCoder){fatalError("Use payload")}
    override func loadView(){do{let surface=try PocketSourceTouchView(payload:payload,events:events);view=surface;touchView=surface}catch{view=UIView();view.isUserInteractionEnabled=false;_ = events.send("source-unavailable")}}
    func disconnect(){touchView?.stop();events.callback=nil;events.context=nil}
}
#endif
