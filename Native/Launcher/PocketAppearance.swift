import SwiftUI
import UIKit
import ImageIO
import AVFoundation
import UniformTypeIdentifiers

// Native ports of settings.tsx, background-tint.ts and animation-store.ts.
enum PocketAppearanceMedia {
    static var directory: URL {
        FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask)[0].appendingPathComponent("LauncherAppearance",isDirectory:true)
    }
    static func url(_ kind:String)->URL { directory.appendingPathComponent(kind == "image" ? "background.jpg" : kind == "video" ? "background.mov" : "loading.img") }
    static func present(_ kind:String)->Bool { FileManager.default.fileExists(atPath:url(kind).path) }
    static func remove(_ kind:String) throws {
        if present(kind) { try FileManager.default.removeItem(at:url(kind)) }
        UserDefaults.standard.removeObject(forKey:"PocketLauncher.mediaName.\(kind)")
        UserDefaults.standard.set(UUID().uuidString,forKey:"PocketLauncher.mediaRevision")
    }
    static func importFile(_ original:URL,kind:String) async throws {
        try await Task.detached(priority:.userInitiated) {
            let scoped=original.startAccessingSecurityScopedResource()
            defer { if scoped { original.stopAccessingSecurityScopedResource() } }
            try FileManager.default.createDirectory(at:directory,withIntermediateDirectories:true)
            let incoming=directory.appendingPathComponent(UUID().uuidString+(kind == "video" ? ".mov" : ".incoming"))
            defer { try? FileManager.default.removeItem(at:incoming) }
            var coordinatedError:NSError?;var copyError:Error?
            NSFileCoordinator().coordinate(readingItemAt:original,options:[],error:&coordinatedError) { source in
                do {
                    let size=try source.resourceValues(forKeys:[.fileSizeKey]).fileSize ?? 0
                    guard size>0,size <= (kind == "video" ? 256*1024*1024 : 20*1024*1024) else { throw MediaError("The selected file is empty or too large (20 MB images/animations; 256 MB video).") }
                    try FileManager.default.copyItem(at:source,to:incoming)
                } catch { copyError=error }
            }
            if let error=copyError ?? coordinatedError { throw error }
            if kind == "video" {
                let asset=AVURLAsset(url:incoming)
                guard try await asset.load(.isPlayable),try await !asset.loadTracks(withMediaType:.video).isEmpty else { throw MediaError("This video format cannot be played by iOS.") }
            } else {
                guard let source=CGImageSourceCreateWithURL(incoming as CFURL,nil) else { throw MediaError("iOS could not decode this image.") }
                if kind == "animation" {
                    let data=try Data(contentsOf:incoming,options:.mappedIfSafe)
                    let bytes=[UInt8](data.prefix(12));let gif=data.starts(with:Data("GIF87a".utf8)) || data.starts(with:Data("GIF89a".utf8))
                    let webp=bytes.count==12 && String(bytes:bytes[0..<4],encoding:.ascii)=="RIFF" && String(bytes:bytes[8..<12],encoding:.ascii)=="WEBP"
                    guard gif || webp,CGImageSourceGetCount(source)<=240,thumbnail(source,0,256) != nil else { throw MediaError("Choose a readable GIF or WebP with at most 240 frames.") }
                } else {
                    guard let image=thumbnail(source,0,2048),let data=UIImage(cgImage:image).pngData() else { throw MediaError("Could not prepare the background image.") }
                    try data.write(to:incoming,options:.atomic)
                }
            }
            let target=url(kind)
            if FileManager.default.fileExists(atPath:target.path) { _ = try FileManager.default.replaceItemAt(target,withItemAt:incoming) }
            else { try FileManager.default.moveItem(at:incoming,to:target) }
            UserDefaults.standard.set(original.lastPathComponent,forKey:"PocketLauncher.mediaName.\(kind)")
            UserDefaults.standard.set(UUID().uuidString,forKey:"PocketLauncher.mediaRevision")
        }.value
    }
    static func thumbnail(_ source:CGImageSource,_ index:Int,_ maximum:Int)->CGImage? {
        CGImageSourceCreateThumbnailAtIndex(source,index,[kCGImageSourceCreateThumbnailFromImageAlways:true,kCGImageSourceCreateThumbnailWithTransform:true,kCGImageSourceThumbnailMaxPixelSize:maximum] as CFDictionary)
    }
    struct MediaError:LocalizedError { let message:String;init(_ message:String){self.message=message};var errorDescription:String?{message} }
}

// UIKit owns playback and its layer lifecycle, including window attachment.
// Repeated references preserve variable frame delays without duplicating pixels.
final class PocketArtworkView:UIView {
    let imageView=UIImageView()
    private var identifier=""
    private var playing=false
    override init(frame:CGRect) {
        super.init(frame:frame)
        imageView.contentMode = .scaleAspectFit
        addSubview(imageView)
    }
    required init?(coder:NSCoder){fatalError("Not supported")}
    func configure(frames:[CGImage],delays:[Double],identifier:String,playing:Bool,pixelated:Bool=false) {
        if self.identifier != identifier {
            self.identifier=identifier
            imageView.stopAnimating()
            let images=frames.map{UIImage(cgImage:$0)}
            imageView.image=images.first
            let total=delays.reduce(0,+),tick=max(0.02,total/12000)
            imageView.animationImages=images.enumerated().flatMap { index,image in
                Array(repeating:image,count:max(1,Int((delays[index]/tick).rounded())))
            }
            imageView.animationDuration=total
            imageView.animationRepeatCount=0
            imageView.layer.magnificationFilter=pixelated ? .nearest:.linear
            imageView.layer.minificationFilter=pixelated ? .nearest:.linear
        }
        self.playing=playing
        updatePlayback()
    }
    private func updatePlayback() {
        if playing && window != nil && (imageView.animationImages?.count ?? 0)>1 {
            if !imageView.isAnimating {imageView.startAnimating()}
        } else {imageView.stopAnimating()}
    }
    override func didMoveToWindow(){super.didMoveToWindow();updatePlayback()}
    override func layoutSubviews(){super.layoutSubviews();imageView.frame=bounds;updatePlayback()}
}

struct PocketAnimatedArtwork:UIViewRepresentable {
    let playing:Bool
    func makeUIView(context:Context)->PocketArtworkView {PocketArtworkView()}
    func updateUIView(_ view:PocketArtworkView,context:Context) {
        let url=PocketAppearanceMedia.url("animation")
        let revision=(try? url.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate)?.timeIntervalSince1970 ?? 0
        if context.coordinator.revision != revision {
            context.coordinator.revision=revision;context.coordinator.frames=[];context.coordinator.delays=[]
            if let source=CGImageSourceCreateWithURL(url as CFURL,nil) {
                for index in 0..<min(240,CGImageSourceGetCount(source)) {
                    guard let image=PocketAppearanceMedia.thumbnail(source,index,256) else { break }
                    let props=CGImageSourceCopyPropertiesAtIndex(source,index,nil) as? [String:Any] ?? [:]
                    let timing=(props[kCGImagePropertyGIFDictionary as String] ?? props["{WebP}"]) as? [String:Any] ?? [:]
                    let delay=(timing["UnclampedDelayTime"] as? Double) ?? (timing["DelayTime"] as? Double) ?? 0.1
                    context.coordinator.frames.append(image);context.coordinator.delays.append(max(0.02,delay))
                }
            }
        }
        view.configure(frames:context.coordinator.frames,delays:context.coordinator.delays,identifier:String(revision),playing:playing)
    }
    func makeCoordinator()->Coordinator { Coordinator() }
    final class Coordinator {var revision:Double = -1;var frames:[CGImage]=[];var delays:[Double]=[]}
    static func dismantleUIView(_ view:PocketArtworkView,coordinator:Coordinator){view.imageView.stopAnimating()}
}

private final class PocketVideoLayer:UIView {
    override class var layerClass:AnyClass {AVPlayerLayer.self}
    var queue:AVQueuePlayer?;var looper:AVPlayerLooper?
    func load(_ url:URL) {let player=AVQueuePlayer();player.isMuted=true;queue=player;looper=AVPlayerLooper(player:player,templateItem:AVPlayerItem(url:url));(layer as? AVPlayerLayer)?.player=player;(layer as? AVPlayerLayer)?.videoGravity = .resizeAspectFill}
}
private struct PocketLoopVideo:UIViewRepresentable {
    let playing:Bool
    func makeUIView(context:Context)->PocketVideoLayer {let v=PocketVideoLayer();v.load(PocketAppearanceMedia.url("video"));return v}
    func updateUIView(_ view:PocketVideoLayer,context:Context) {if playing{view.queue?.play()}else{view.queue?.pause()}}
    static func dismantleUIView(_ view:PocketVideoLayer,coordinator:()){view.queue?.pause();view.looper?.disableLooping();view.queue?.removeAllItems()}
}

// CSS angles are measured clockwise from up; keep their direction independent
// of the viewport aspect ratio (UnitPoint.topLeading/bottomTrailing does not).
struct PocketSourceGradient:View {
    let gradient:Gradient
    let degrees:Double
    var body:some View {
        GeometryReader { bounds in
            let dx = sin(degrees * Double.pi / 180), dy = -cos(degrees * Double.pi / 180)
            let length = abs(bounds.size.width * dx) + abs(bounds.size.height * dy)
            LinearGradient(gradient:gradient,startPoint:UnitPoint(x:0.5-dx*length/max(1,bounds.size.width)/2,y:0.5-dy*length/max(1,bounds.size.height)/2),endPoint:UnitPoint(x:0.5+dx*length/max(1,bounds.size.width)/2,y:0.5+dy*length/max(1,bounds.size.height)/2))
        }
    }
}

struct PocketMediaBackground:View {
    let mode:String;let tint:Color;let playing:Bool;let light:Bool
    @State private var active = UIApplication.shared.applicationState == .active
    @AppStorage("PocketLauncher.mediaRevision") private var revision=""
    var body:some View {
        GeometryReader { bounds in
            ZStack {
                if mode == "diy" {PocketSourceGradient(gradient:Gradient(colors:[Color(UIColor(tint).lighter(0.55)),tint]),degrees:130)}
                else if mode == "custom",let image=UIImage(contentsOfFile:PocketAppearanceMedia.url("image").path) { Image(uiImage:image).resizable().scaledToFill() }
                else if mode == "video",PocketAppearanceMedia.present("video") {PocketLoopVideo(playing:playing && active)}
                // styles.css uses these washes for image/tint backgrounds;
                // interaction-feedback.css leaves native video unobscured.
                if mode == "custom" || mode == "diy" {Color.pocketHex(light ? "#f5f6f3":"#151c19").opacity(light ? 89.0/255:115.0/255)}
            }.frame(width:bounds.size.width,height:bounds.size.height).clipped().id(revision)
        }.allowsHitTesting(false).accessibilityHidden(true)
            .onReceive(NotificationCenter.default.publisher(for:UIApplication.didBecomeActiveNotification)) {_ in active=true}
            .onReceive(NotificationCenter.default.publisher(for:UIApplication.willResignActiveNotification)) {_ in active=false}
    }
}
private extension UIColor {
    func lighter(_ amount:Double)->UIColor {var r:CGFloat=0,g:CGFloat=0,b:CGFloat=0,a:CGFloat=0;getRed(&r,green:&g,blue:&b,alpha:&a);return UIColor(red:r+(1-r)*amount,green:g+(1-g)*amount,blue:b+(1-b)*amount,alpha:a)}
}

// Source palettes/radii are retained; UIKit supplies the native backdrop material.
struct PocketSurface:View {
    let style:String;let fill:Color;let edge:Color;let light:Bool
    var radius:CGFloat=20
    @AppStorage("PocketLauncher.liquidTransparency") private var transparency=20.0
    @AppStorage("PocketLauncher.liquidHighlight") private var highlight=65.0
    @AppStorage("PocketLauncher.liquidBlur") private var blur=18.0
    @AppStorage("PocketLauncher.liquidTint") private var tint="#afd9d3"
    var body:some View {
        ZStack {
            if style == "liquid" {
                if #available(iOS 26.0, *) {Rectangle().fill(.clear).glassEffect(.regular.tint(Color.pocketHex(tint).opacity(0.12)),in:RoundedRectangle(cornerRadius:radius)).opacity(blur/32)}
                else {Rectangle().fill(.ultraThinMaterial).opacity(blur/32)}
            } else if style == "default" {Rectangle().fill(.ultraThinMaterial).opacity(0.75)}
            fill.opacity(style == "tml" ? 1 : style == "liquid" ? (1-transparency/100)*0.8 : 0.65)
            if style == "liquid" {Color.pocketHex(tint).opacity(light ? 0.12 : 0.08);LinearGradient(colors:[.white.opacity(highlight/200),.clear,.clear,edge.opacity(0.15)],startPoint:.topLeading,endPoint:.bottomTrailing)}
        }.clipShape(RoundedRectangle(cornerRadius:radius))
            .allowsHitTesting(false)
            .overlay(RoundedRectangle(cornerRadius:radius).stroke(style == "tml" || style == "liquid" ? edge : .white.opacity(light ? 0.45 : 0.14),lineWidth:style == "tml" ? 2 : 1))
            .allowsHitTesting(false)
    }
}
extension Color {
    static func pocketHex(_ text:String)->Color {let number=UInt32(text.trimmingCharacters(in:CharacterSet(charactersIn:"#")),radix:16) ?? 0xa8bea6;return Color(red:Double((number>>16)&255)/255,green:Double((number>>8)&255)/255,blue:Double(number&255)/255)}
    var pocketHexString:String {let c=UIColor(self);var r:CGFloat=0,g:CGFloat=0,b:CGFloat=0,a:CGFloat=0;c.getRed(&r,green:&g,blue:&b,alpha:&a);return String(format:"#%02x%02x%02x",Int(r*255),Int(g*255),Int(b*255))}
}

// Import a copy. Opening a provider document in place can leave unknown image
// types selected without delivering a completion on iOS 26 (also seen for TMOD).
private struct PocketMediaPicker:UIViewControllerRepresentable {
    let kind:String
    let completion:(Result<URL,Error>?)->Void
    func makeCoordinator()->Coordinator {Coordinator(completion:completion)}
    func makeUIViewController(context:Context)->UIDocumentPickerViewController {
        let types:[UTType] = kind == "video" ? [.movie,.video] : kind == "animation" ? [.gif,UTType(filenameExtension:"webp") ?? .image] : [.image]
        let picker=UIDocumentPickerViewController(forOpeningContentTypes:types,asCopy:true)
        picker.allowsMultipleSelection=false
        picker.delegate=context.coordinator
        return picker
    }
    func updateUIViewController(_ controller:UIDocumentPickerViewController,context:Context) {}
    final class Coordinator:NSObject,UIDocumentPickerDelegate {
        let completion:(Result<URL,Error>?)->Void
        init(completion:@escaping(Result<URL,Error>?)->Void){self.completion=completion}
        func documentPicker(_ controller:UIDocumentPickerViewController,didPickDocumentsAt urls:[URL]) {completion(urls.first.map{.success($0)})}
        func documentPickerWasCancelled(_ controller:UIDocumentPickerViewController){completion(nil)}
    }
}

struct PocketAppearanceSettings:View {
    @Environment(\.launcherText) private var launcherText
    @AppStorage("PocketLauncher.interface") private var style="tml"
    @AppStorage("PocketLauncher.motion") private var motion=true
    @AppStorage("PocketLauncher.background") private var background="none"
    @AppStorage("PocketLauncher.backgroundTint") private var tint="#a8bea6"
    @AppStorage("PocketLauncher.mediaRevision") private var revision=""
    @AppStorage("PocketLauncher.liquidTransparency") private var transparency=20.0
    @AppStorage("PocketLauncher.liquidHighlight") private var highlight=65.0
    @AppStorage("PocketLauncher.liquidBlur") private var blur=18.0
    @AppStorage("PocketLauncher.liquidTint") private var liquidTint="#afd9d3"
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var picker=false
    @State private var kind="image"
    @State private var busy=false
    @State private var error:String?
    @State private var preview=false
    var body:some View {
        VStack(alignment:.leading,spacing:16) {
            Picker(launcherText("Interface style"),selection:$style) {Text("Terraria").tag("tml");Text(launcherText("Glass")).tag("default");Text(launcherText("Liquid glass")).tag("liquid")}.accessibilityIdentifier("appearance.interface")
            if style == "liquid" {
                ColorPicker("Glass tint",selection:Binding(get:{.pocketHex(liquidTint)},set:{liquidTint=$0.pocketHexString}),supportsOpacity:false)
                slider(launcherText("Glass strength"),value:$blur,range:0...32)
                slider(launcherText("Highlight"),value:$highlight,range:0...100)
                slider(launcherText("Transparency"),value:$transparency,range:0...100)
            }
            Divider()
            Picker(launcherText("Background"),selection:$background) {Text(launcherText("Theme default")).tag("none");Text(launcherText("Custom tint")).tag("diy");if PocketAppearanceMedia.present("image"){Text(launcherText("Image")).tag("custom")};if PocketAppearanceMedia.present("video"){Text(launcherText("Video")).tag("video")}}.accessibilityIdentifier("appearance.background")
            if background == "diy" {ColorPicker("Background tint",selection:Binding(get:{.pocketHex(tint)},set:{tint=$0.pocketHexString}),supportsOpacity:false)}
            HStack {Button(launcherText("Choose image")){choose("image")};Button(launcherText("Choose video")){choose("video")}}
            if background == "custom" || background == "video" {Button(launcherText("Remove background"),role:.destructive){do{try PocketAppearanceMedia.remove(background == "video" ? "video":"image");background="none"}catch{self.error=error.localizedDescription}}}
            Divider()
            Text(launcherText("Loading animation")).font(.headline)
            Text(UserDefaults.standard.string(forKey:"PocketLauncher.mediaName.animation") ?? "Original pixel campfire · GIF / WebP supported").font(.caption)
            HStack {Button(launcherText("Choose GIF / WebP")){choose("animation")};if PocketAppearanceMedia.present("animation"){Button(launcherText("Restore campfire")){do{try PocketAppearanceMedia.remove("animation")}catch{self.error=error.localizedDescription}}};Button(launcherText("Preview")){preview=true}}
            if busy {ProgressView("Preparing media…")}
        }.padding(16).disabled(busy).id(revision)
        .sheet(isPresented:$picker) {
            PocketMediaPicker(kind:kind) {result in
                picker=false
                guard let result else{return}
                guard case .success(let url)=result else {if case .failure(let e)=result{error=e.localizedDescription};return}
                let selected=kind;busy=true
                Task {do{try await PocketAppearanceMedia.importFile(url,kind:selected);if selected != "animation" {background=selected == "video" ? "video":"custom"}}catch{self.error=error.localizedDescription};busy=false}
            }
        }
        .alert(launcherText("Appearance"),isPresented:Binding(get:{error != nil},set:{if !$0{error=nil}})){Button(launcherText("OK")){error=nil}}message:{Text(error ?? launcherText(""))}
        .sheet(isPresented:$preview){CampfireSplash(profile:"",message:launcherText("Your selected animation"),motion:motion && !reduceMotion).overlay(alignment:.topTrailing){Button(launcherText("Done")){preview=false}.foregroundStyle(.white).padding(8).background(.black.opacity(0.6),in:Capsule()).padding().accessibilityIdentifier("appearance.preview.done")}}
    }
    private func choose(_ value:String){kind=value;picker=true}
    private func slider(_ label:String,value:Binding<Double>,range:ClosedRange<Double>)->some View {VStack(alignment:.leading){Text("\(label) · \(Int(value.wrappedValue))").font(.caption);Slider(value:value,in:range)}}
}
