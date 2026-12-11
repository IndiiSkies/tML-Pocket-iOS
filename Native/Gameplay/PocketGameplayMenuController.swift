#if canImport(UIKit)
import UIKit
import UniformTypeIdentifiers
import SwiftUI

@MainActor
final class PocketGameplayMenuController: UIViewController {
    let payload: PocketGameplayPayload
    let events: PocketPanelEvents
    private var canvas: PocketGameplayCanvas?
    private var transport: PocketGameplayTransport?
    private var timer: Timer?
    private var snapshot: PocketGameplaySnapshot?
    private var strings: [String: String] = [:]
    private var page = "pause", category = 0
    private var selection = PocketSelectionState()
    private var selectionGeneration: String?
    private var portraitPacket: PocketSelectionPortraitLayout?
    private var portraitRevision: Int64 = 0
    private var culture = "en-US"
    private var interfaceProfile = PocketInterfaceProfile()
    private var interfaceSession:PocketSourceInterfaceSession?
    private var touchEditor: PocketTouchEditorState?
    private var editorCommit: (sequence:Int64, document:PocketSourceControlsDocument, applying:Bool)?
    private var settings = PocketSettingsState()
    private var pauseInput = PocketMenuInputState()
    private var pending: [String: (sequence: Int64, value: Float)] = [:]
    private var lastTransition: Int64 = 0
    private var lastErrorSequence: Int64 = -1
    private var started = Date()
    private var lastSnapshotAt = Date()
    private var failed = false, ready = false, escapeHeld = false
    private var pointerX: Float = -1, pointerY: Float = -1
    init(payload: PocketGameplayPayload, events: PocketPanelEvents) {
        self.payload = payload; self.events = events; self.page = payload.initialPage == "selection" ? "selection" : payload.initialPage == "controls" ? "touch-editor":"pause"
        super.init(nibName: nil, bundle: nil)
    }
    required init?(coder: NSCoder) { fatalError("Use init(payload:events:)") }
    deinit { timer?.invalidate(); transport?.release() }
    override var canBecomeFirstResponder: Bool { true }
    override func viewDidAppear(_ animated: Bool) { super.viewDidAppear(animated); becomeFirstResponder() }
    override func viewWillDisappear(_ animated: Bool) { transport?.release(); super.viewWillDisappear(animated) }
    private func text(_ key: String) -> String { strings[key] ?? key }
    override func viewDidLoad() {
        super.viewDidLoad(); view.backgroundColor = .clear
        do {
            let root = URL(fileURLWithPath: payload.stringsRoot)
            strings = try JSONDecoder().decode([String: String].self, from: Data(contentsOf: root.appendingPathComponent("en-US.json")))
            transport = try PocketGameplayTransport(root: URL(fileURLWithPath: payload.bridgeRoot))
            let profileURL = URL(fileURLWithPath: payload.bridgeRoot).appendingPathComponent("ui-interface.json")
            if let size = try? profileURL.resourceValues(forKeys:[.fileSizeKey]).fileSize, size <= 1024*1024,
               let data = try? Data(contentsOf:profileURL), let profile = try? JSONDecoder().decode(PocketInterfaceProfile.self,from:data) { interfaceProfile = profile.clone() }
            try JSONEncoder().encode(strings).write(to: transport!.root.appendingPathComponent("ui-strings.json"),options:.atomic)
            let assets = try PocketGameplayAssets(fontRoot: URL(fileURLWithPath: payload.fontRoot), artworkRoot: URL(fileURLWithPath: payload.artworkRoot)) { throw PocketGameplayRenderError.missingTexture($0) }
            let canvas = PocketGameplayCanvas(renderer: try assets.makeRenderer())
            canvas.scene = { [weak self] width, height in self?.draw(width: width, height: height) ?? [] }
            canvas.pointer = { [weak self] input in self?.sample(input) }
            canvas.renderFailed = { [weak self] error in self?.fail(error) }
            canvas.frame = view.bounds; canvas.autoresizingMask = [.flexibleWidth, .flexibleHeight]
            view.addSubview(canvas); self.canvas = canvas
            try PocketGameplayRecipeExport.prepare(artworkRoot: URL(fileURLWithPath: payload.artworkRoot), bridgeRoot: transport!.root)
            try transport!.heartbeat()
            if page == "selection" {
                try PocketGameplayRecipeExport.prepare(artworkRoot: URL(fileURLWithPath: payload.artworkRoot), bridgeRoot: transport!.root)
                lastTransition = try transport!.send("selection-present")
            } else {lastTransition = try transport!.send("pause");if page=="touch-editor"{lastTransition=try transport!.send("controls")}}
            timer = Timer.scheduledTimer(withTimeInterval: page == "selection" ? 1.0 / 60 : 0.1, repeats: true) { [weak self] _ in
                MainActor.assumeIsolated { self?.refresh() }
            }
            refresh()
        } catch { fail(error) }
    }
    private func fail(_ error: Error) {
        guard !failed else { return }; failed = true; timer?.invalidate(); transport?.release()
        NSLog("Pocket gameplay UI unavailable: %@", String(describing: error))
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            let alert = UIAlertController(title: "Game UI error", message: "The game UI request could not be completed.\n\nReason: " + String(describing: error) + "\nBridge: " + self.payload.bridgeRoot + "\n\nDismiss this message to return to the game’s native menu.", preferredStyle: .alert)
            alert.addAction(UIAlertAction(title: "OK", style: .default) { [weak self] _ in _ = self?.events.send("native-unavailable") })
            self.present(alert, animated: true)
        }
    }
    private func refresh() {
        guard let transport, !failed else { return }
        do {
            try transport.heartbeat()
            let next = try transport.snapshot()
            if next.acknowledged >= lastTransition && ["game", "fancy", "exit", "native"].contains(next.page) {
                transport.release(); timer?.invalidate(); _ = events.send("native-dismiss"); return
            }
            if !ready && next.acknowledged >= lastTransition && next.paused == true { ready = true; _ = events.send("native-ready") }
            if let error = next.error, next.acknowledged != lastErrorSequence {
                NSLog("PocketUIBridge: %@", error)
                if presentedViewController == nil {
                    lastErrorSequence = next.acknowledged
                    let alert = UIAlertController(title: "Game action failed", message: error, preferredStyle: .alert)
                    alert.addAction(UIAlertAction(title: "OK", style: .default))
                    present(alert, animated: true)
                }
            }
            if let nextCulture = next.culture, nextCulture != culture {
                let language = nextCulture.hasPrefix("zh") ? "zh-Hans" : "en-US"
                if let localized = try? JSONDecoder().decode([String:String].self, from: Data(contentsOf: URL(fileURLWithPath: payload.stringsRoot).appendingPathComponent(language + ".json"))) { strings = localized; culture = nextCulture; try JSONEncoder().encode(strings).write(to:transport.root.appendingPathComponent("ui-strings.json"),options:.atomic) }
            }
            if next.selectionId != selectionGeneration {
                selectionGeneration = next.selectionId; selection.reset(screen: next.selectionId ?? ""); portraitPacket = nil
            }
            pending = pending.filter { $0.value.sequence > next.acknowledged }
            snapshot = next; lastSnapshotAt = Date()
            // Upstream samples released pointers every frame. UIKit only emits
            // touch edges, so feed idle frames too; otherwise reset/complete's
            // waitForRelease consumes the first tap on each selector.
            if page == "selection" && canvas?.hasActivePointer != true {
                _ = selection.sample(.init(x:pointerX,y:pointerY,down:false),items:next.entries?.map(\.id) ?? [],layout:selectionLayout())
            }
            if let scale=next.fontScale,scale.isFinite,(0.9...1.4).contains(scale){canvas?.renderer.fontScale=scale}
            try refreshSourceInterface(next)
            if next.page == "touch-editor", let source = next.controls, source.valid {
                if touchEditor == nil {
                    let keys = Set(source.keyboardNames)
                    touchEditor = .init(presets:source.presets,defaults:source.defaults,active:source.active,mode:source.mode) { preset in
                        PocketCustomControlValidation.validate(&preset,keyboardNames:keys,launcherSupported:{ _ in true },validateLauncher:{ _ in })
                    }
                    touchEditor?.keyboardNames = source.keyboardNames
                    touchEditor?.launcherInputName = {source.launcherInputs?[$0]}
                    synchronizeEditorBindings()
                }
                touchEditor?.controlScale = source.controlScale ?? 1.8
                if let commit = editorCommit, next.acknowledged >= commit.sequence {
                    if next.error == nil {
                        if commit.applying { _ = touchEditor?.apply { _,_,_ in true } }
                        touchEditor?.presets = source.presets
                    }
                    editorCommit = nil
                }
                try publishEditorPreview()
            }
            if next.acknowledged >= lastTransition && (page != next.page || category != next.category) {
                page = next.page; category = next.category; settings.reset(); pauseInput.reset()
                // A page changes on release; clear entry gating without letting
                // the release activate an unrelated control on the new page.
                _ = settings.sample(.init(x: -1, y: -1, down: false), items: items, layout: layout())
                pauseInput.begin(.init(x: -1, y: -1, down: false)); pauseInput.finish()
            }
            canvas?.invalidateScene()
        } catch {
            // The game's atomic snapshot rename may momentarily hide the file.
            // Give a newly opened panel time to receive its first main-thread ack.
            if Date().timeIntervalSince(started) > 3 && snapshot == nil { fail(error) }
            else if snapshot != nil && Date().timeIntervalSince(lastSnapshotAt) > 3 { fail(error) }
        }
    }
    override func pressesBegan(_ presses: Set<UIPress>, with event: UIPressesEvent?) {
        if presses.contains(where: { $0.key?.keyCode == .keyboardEscape }) {
            if !escapeHeld {
                escapeHeld = true
                if page == "settings" || page == "selection" || page == "touch-editor" || page == "interface-editor" { sample(.init(x: pointerX, y: pointerY, down: false, escape: true)) }
                else { do { lastTransition = try transport?.send("resume") ?? lastTransition } catch { fail(error) } }
                canvas?.invalidateScene()
            }
        } else { super.pressesBegan(presses, with: event) }
    }
    override func pressesEnded(_ presses: Set<UIPress>, with event: UIPressesEvent?) {
        if presses.contains(where: { $0.key?.keyCode == .keyboardEscape }) { escapeHeld = false }
        else { super.pressesEnded(presses, with: event) }
    }
    override func pressesCancelled(_ presses: Set<UIPress>, with event: UIPressesEvent?) { escapeHeld = false; super.pressesCancelled(presses, with: event) }
    private var items: [PocketSetting] {
        (snapshot?.items ?? []).map { original in
            var item = original
            item.label = text(item.id)
            item.display = strings[item.display] ?? item.display
            item.choices = item.choices.map { strings[$0] ?? $0 }
            if let update = pending[item.id] { item.value = update.value
                if item.kind == .slider { item.display = (item.id == "Parallax" || item.percentage == false) ? String(format: "%.0f", item.value) : String(format: "%.0f%%", item.value * 100) }
            }
            return item
        }
    }
    private func layout() -> PocketPauseSettingsLayout {
        let size = canvas?.pixelSize ?? (1, 1)
        return .init(width: size.0, height: size.1, settings: page == "settings", wanted: snapshot?.wanted ?? 1, profile: interfaceProfile.get(page == "settings" ? "SettingsMenu" : "PauseMenu"))
    }
    private func selectionLayout() -> PocketSelectionLayout {
        let size = canvas?.pixelSize ?? (1, 1)
        return .init(width: size.0, height: size.1, world: snapshot?.selectionWorld ?? false, profile: interfaceProfile.get(snapshot?.selectionWorld == true ? "WorldSelect" : "CharacterSelect"))
    }
    private func selectionCommands() -> [PocketGameplayCommand] {
        guard let transport, let generation = snapshot?.selectionId else { return [] }
        let l = selectionLayout(), entries = snapshot?.entries ?? []
        selection.refresh(items: entries.map(\.id), layout: l)
        var regions: [PocketSelectionPortrait] = [], top = -selection.scroll
        for item in entries {
            let expanded = selection.selected == item.id, card = l.card(top: top, expanded: selection.selected == item.id)
            top += Float(l.cardHeight(expanded: expanded) + 5)
            if card.intersects(l.list) { regions.append(.init(id: item.id, card: card, picture: l.cardAt(card, 8, 8, 76, l.world ? 70 : 76), selected: expanded)) }
        }
        let size = canvas?.pixelSize ?? (1, 1)
        let candidate = PocketSelectionPortraitLayout(session: transport.session, selectionId: generation, revision: portraitRevision, width: size.0, height: size.1, scale: l.scale, clip: l.list, portraits: regions)
        if candidate != portraitPacket {
            portraitRevision += 1
            let packet = PocketSelectionPortraitLayout(session: transport.session, selectionId: generation, revision: portraitRevision, width: size.0, height: size.1, scale: l.scale, clip: l.list, portraits: regions)
            do { try JSONEncoder().encode(packet).write(to: transport.root.appendingPathComponent("ui-portraits.json"), options: .atomic); portraitPacket = packet }
            catch { fail(error); return [] }
        }
        return PocketSelectionScene.draw(layout: l, state: selection, items: entries, strings: .init(selectPlayer: text("SelectPlayer"), selectWorld: text("SelectWorld"), back: text("Back"), new: text("New"), play: text("Play"), host: text("Host"), empty: text("CreateASaveToStart")))
    }
    private func draw(width: Int, height: Int) -> [PocketGameplayCommand] {
        if page == "interface-editor" {return interfaceCommands(width:width,height:height)}
        if page == "touch-editor" { return editorScene().commands }
        if page == "selection" { return selectionCommands() }
        if page == "settings" {
            let key = category == 0 ? "Settings" : category == 1 ? "Interface" : category == 2 ? "Video" : category == 3 ? "AudioHeading" : category == 4 ? "Controls" : category == 5 ? "Touch" : "Mod"
            return PocketSettingsScene.draw(layout: layout(), width: width, height: height, category: category, items: items, scroll: settings.scroll, dropdown: settings.dropdown, strings: .init(heading: text(key), back: text("Back"), savedWhenYouReturn: text("SavedWhenYouReturn"), off: text("Off"), on: text("On")), pointerX: pointerX, pointerY: pointerY)
        }
        return PocketPauseScene.draw(width: width, height: height, wanted: snapshot?.wanted ?? 1, canInvite: false, journey: false, labels: [.resume: text("Resume"), .controls: text("GameControls"), .settings: text("Settings"), .achievements: text("Achievements"), .bestiary: text("Bestiary"), .saveExit: text("SaveExit")], pointerX: pointerX, pointerY: pointerY, profile: interfaceProfile.get("PauseMenu"))
    }
    private func sample(_ sample: PocketSelectionInput) {
        pointerX = sample.x; pointerY = sample.y
        guard let transport, !failed else { return }
        do {
            if page == "interface-editor" {try sampleInterface(sample)}
            else if page == "touch-editor" { try sampleEditor(sample) }
            else if page == "selection" {
                let entries = snapshot?.entries ?? []
                if let hit = selection.sample(sample, items: entries.map(\.id), layout: selectionLayout()) {
                    try transport.send("tick")
                    if hit.action != 3 { lastTransition = try transport.send("selection", key: hit.item ?? "", value: Float(hit.action)) }
                    selection.complete(hit.action, favoriteProtected: entries.first(where: { $0.id == hit.item })?.favorite == true)
                }
            } else if page == "settings" {
                let actions = settings.sample(sample, items: items, layout: layout())
                if settings.input.didClick { try transport.send("tick") }
                for action in actions {
                    switch action {
                    case let .category(value): lastTransition = try transport.send("settings", category: value)
                    case let .change(key, value): pending[key] = (try transport.send("change", category: category, key: key, value: value), value)
                    case .back: lastTransition = try transport.send("back", category: category)
                    case let .activate(key):
                        if key=="InterfaceLayoutEditor" {try openSourceInterface()}
                        else if key=="TouchControls" {touchEditor=nil;lastTransition=try transport.send("controls")}
                    }
                }
            } else {
                pauseInput.begin(sample); defer { pauseInput.finish() }
                let l = layout(), actions = PocketMobilePauseAction.create(canInvite: false, journey: false)
                for (index, action) in actions.enumerated() {
                    if !pauseInput.hit(l.pauseButton(index)) { continue }
                    try transport.send("tick")
                    if action == .bestiary { lastTransition = try transport.send("bestiary") }
                    else if action == .controls { touchEditor = nil; lastTransition = try transport.send("controls") }
                    else if action == .settings { lastTransition = try transport.send("settings", category: 0) }
                    else {
                        let command = action == .saveExit ? "save-exit" : action.rawValue.lowercased()
                        if ["resume", "achievements", "save-exit"].contains(command) { lastTransition = try transport.send(command) }
                        else { _ = events.send(command) }
                    }
                    break
                }
            }
        } catch { fail(error) }
    }
    private func editorLayout() -> PocketTouchEditorLayout {
        let size = canvas?.pixelSize ?? (1,1), p = touchEditor?.presentation
        return .init(width:size.0,height:size.1,editingCustom:p?.tab == 2 && p?.view != .overview,wanted:snapshot?.wanted ?? 1)
    }
    private func synchronizeEditorBindings() {
        guard var editor = touchEditor, let source = snapshot?.controls else { return }
        switch editor.presentation.bindingCategory {
        case 2: editor.presentation.bindings = source.keyboardNames.map { .init(action:"KeyboardKey",key:$0,label:source.keyboardLabels?[$0] ?? $0,icon:nil) }
        case 1: editor.presentation.bindings = (source.modBindings ?? []).map{.init(action:"ModKeybind",key:$0.key,label:$0.label,icon:nil)}
        default: editor.presentation.bindings = PocketSourceEditorBindings.basic.map { .init(action:$0,key:"",label:source.labels[$0] ?? text($0),icon:source.textures[$0]) }
        }
        editor.synchronize(); touchEditor = editor
    }
    private var sourceEditorIcons:[PocketSourceEditorIcon]=[]
    private func editorScene() -> PocketEditorScene {
        sourceEditorIcons=[]
        guard let editor = touchEditor else { return .init() }
        var icons:[(String,PocketPixelRect)]=[]
        let iconScale=editorLayout().scale
        let scene=PocketTouchEditorScene.draw(layout:editorLayout(),state:editor.presentation,strings:strings,preview:[]) { [weak self] action,r in
            guard let key = self?.snapshot?.controls?.textures[action], !key.isEmpty else { return [] }
            if action != "Trash" && action != "Hand" {icons.append((action,r));let pad=Int(ceil(2*iconScale));return [.engineRegion(.init(x:r.x-pad,y:r.y-pad,width:r.width+pad*2,height:r.height+pad*2))]}
            return [.fit("MobileControls/" + key,r,.white)]
        }
        for (action,r) in icons {
            if let surface=scene.commands.reversed().compactMap({command -> (String,PocketPixelRect)? in if case let .gradientNine(key,row,_,_,_,_)=command,row.contains(Float(r.centerX),Float(r.centerY)){return(key,row)};return nil}).first {let scale=editorLayout().scale,picker=editor.presentation.view == .actionPicker;sourceEditorIcons.append(.init(action:action,rect:r,row:surface.1,texture:surface.0,centerX:Float(surface.1.x)+(picker ? 20:24)*scale,centerY:Float(surface.1.centerY),size:(picker ? 27:28)*scale))}
        }
        return scene
    }
    private func publishEditorPreview() throws {
        guard let transport,let editor = touchEditor else { return }
        let l = editorLayout(), p = editor.presentation
        guard l.width >= 16, l.height >= 16 else { return }
        let preset = editor.draft ?? editor.overviewPreset
        let input = p.input
        _ = editorScene()
        let packet = PocketSourceEditorPreview(icons:sourceEditorIcons,session:transport.session,width:l.width,height:l.height,mode:p.tab,scale:l.scale,x:input.x,y:input.y,pressX:input.pressX,pressY:input.pressY,down:input.down,blocked:p.view == .actionPicker || p.view == .copyPicker || p.presetPicker,editing:p.view != .overview,background:p.background,hud:p.hud,selected:editor.selectedID,preset:preset,panel:l.panel)
        try JSONEncoder().encode(packet).write(to:transport.root.appendingPathComponent("ui-editor-preview.json"),options:.atomic)
    }
    private func saveSourceControls(_ presets:[PocketSourcePreset],active:Int,mode:Int) throws {
        guard let transport, editorCommit == nil else { return }
        let document = PocketSourceControlsDocument(mode:mode,active:active,presets:presets)
        let data = try JSONEncoder().encode(PocketSourceControlsCommit(session:transport.session,document:document))
        guard data.count <= 1024*1024 else { throw PocketGameplayTransportError.invalidRequest }
        try data.write(to:transport.root.appendingPathComponent("ui-controls.pending.json"),options:.atomic)
        editorCommit = (try transport.send("controls-apply"), document, touchEditor?.draft != nil)
    }
    private func sampleEditor(_ sample:PocketSelectionInput) throws {
        guard editorCommit == nil, var editor = touchEditor, let transport else { return }
        editor.beginSample(sample)
        let l = editorLayout()
        let scene = editorScene()
        let action = scene.hits.first(where:{ editor.presentation.input.hit($0.bounds) })?.action
        let modal = editor.presentation.view == .actionPicker || editor.presentation.view == .copyPicker || editor.presentation.presetPicker
        let controlScale = editor.controlScale
        editor.gesture(sample,layout:l,inputBlocked:modal) { control,x,y in
            let radius = control.radius(width:l.width,height:l.height,controlScale:controlScale)
            let center = control.center(width:l.width,height:l.height,radius:radius)
            return (x-center.x)*(x-center.x)+(y-center.y)*(y-center.y) <= radius*radius
        }
        if sample.escape {
            if editor.presentation.view == .actionPicker || editor.presentation.view == .copyPicker { editor.dispatch("picker-back") }
            else if editor.presentation.view == .edit { editor.discard() }
            else { lastTransition = try transport.send("back") }
        } else if let action {
            try transport.send("tick")
            if action == "apply" {
                touchEditor = editor
                var candidate:([PocketSourcePreset],Int,Int)?
                _ = editor.apply { candidate = ($0,$1,$2); return false }
                if let candidate { try saveSourceControls(candidate.0,active:candidate.1,mode:candidate.2) }
            } else if action == "back" { lastTransition = try transport.send("back") }
            else if action.hasPrefix("binding:"), editor.presentation.view == .actionPicker, let index = Int(action.dropFirst(8)), editor.presentation.bindings.indices.contains(index) {
                let binding = editor.presentation.bindings[index]
                editor.setBinding(binding,texture:snapshot?.controls?.textures[binding.action] ?? "ItemButtonFrame")
            } else {
                if action == "edit" {
                    let source=snapshot?.controls,index=editor.presentation.selectedPreset
                    editor.beginEdit {control in
                        if let centers=source?.mobileCenters,centers.indices.contains(index),let c=centers[index][control.id],c.count==2{return(c[0],c[1])}
                        if let source,source.defaults.indices.contains(index),let reference=source.defaults[index].controls.first(where:{$0.kind==control.kind && (control.kind == .joystick ? $0.joystickRole==control.joystickRole:$0.action==control.action)}),let centers=source.defaultMobileCenters,centers.indices.contains(index),let c=centers[index][reference.id],c.count==2{return(c[0],c[1])}
                        return nil
                    }
                }else{editor.dispatch(action)}
                if action == "tab:0" || action == "tab:1" {
                    touchEditor = editor
                    try saveSourceControls(editor.presets,active:editor.presentation.selectedPreset,mode:editor.presentation.tab)
                }
            }
        }
        if action==nil && editor.presentation.presetPicker && editor.presentation.input.released && !editor.presentation.input.consumed {editor.presentation.presetPicker=false;editor.presentation.input.consumed=true}
        editor.finishSample();touchEditor = editor;synchronizeEditorBindings();try publishEditorPreview()
    }

    private func openSourceInterface() throws {
        let session=PocketSourceInterfaceSession(profile:interfaceProfile)
        session.presentation.textureKeys=(try? JSONDecoder().decode([String].self,from:Data(contentsOf:URL(fileURLWithPath:payload.artworkRoot).appendingPathComponent("inventory-materials.json")))) ?? []
        interfaceSession=session
        try publishInterfacePreview()
        lastTransition=try transport?.send("interface-editor") ?? lastTransition
    }
    private func publishInterfacePreview() throws {
        guard let session=interfaceSession,let transport,let profile=session.editor.draft else{return}
        let size=canvas?.pixelSize ?? (1,1)
        let packet=PocketSourceInterfacePreview(session:transport.session,page:session.presentation.page,width:size.0,height:size.1,inventory:session.editor.inventoryView,external:session.editor.externalView,pause:session.presentation.pause,background:session.presentation.background,profile:profile)
        try JSONEncoder().encode(packet).write(to:transport.root.appendingPathComponent("ui-interface-preview.json"),options:.atomic)
    }
    private func refreshSourceInterface(_ next:PocketGameplaySnapshot)throws {
        guard let session=interfaceSession,let transport else{return}
        if let sequence=session.commit,next.acknowledged>=sequence {
            if next.error==nil {interfaceProfile=session.editor.draft ?? interfaceProfile;session.editor.close(keepExternalChanges:true);interfaceSession=nil;return}
            session.commit=nil
        }
        let url=transport.root.appendingPathComponent("ui-interface-elements.json")
        let size=canvas?.pixelSize ?? (1,1)
        if let values=try? url.resourceValues(forKeys:[.fileSizeKey,.contentModificationDateKey]),let count=values.fileSize,count<=256*1024,let date=values.contentModificationDate,abs(date.timeIntervalSinceNow)<2,let data=try? Data(contentsOf:url),let geometry=try? JSONDecoder().decode(PocketSourceInterfaceGeometry.self,from:data),geometry.session==transport.session,geometry.width==size.0,geometry.height==size.1,geometry.elements.count<=256,Set(geometry.elements.map(\.id)).count==geometry.elements.count {
            session.refreshGeometry(geometry)
        }
        try publishInterfacePreview()
    }
    private func interfaceCommands(width:Int,height:Int)->[PocketGameplayCommand] {
        guard let session=interfaceSession,session.geometry?.width==width,session.geometry?.height==height else{return []}
        var commands:[PocketGameplayCommand]=[]
        if session.presentation.pause && !session.editor.inventoryView && !session.editor.externalView {
            commands=PocketPauseScene.draw(width:width,height:height,wanted:snapshot?.wanted ?? 1,canInvite:false,journey:false,labels:[.resume:text("Resume"),.controls:text("GameControls"),.settings:text("Settings"),.achievements:text("Achievements"),.bestiary:text("Bestiary"),.saveExit:text("SaveExit")],profile:session.editor.draft?.get("PauseMenu"),dimBackground:false)
        }
        commands += PocketInterfaceEditorScene.draw(width:width,height:height,wanted:snapshot?.wanted ?? 1,editor:session.editor,state:session.presentation,strings:strings).commands
        return commands
    }
    private func sampleInterface(_ sample:PocketSelectionInput)throws {
        guard let session=interfaceSession,let transport,session.commit==nil else{return}
        let size=canvas?.pixelSize ?? (1,1)
        let scene=PocketInterfaceEditorScene.draw(width:size.0,height:size.1,wanted:snapshot?.wanted ?? 1,editor:session.editor,state:session.presentation,strings:strings)
        if let action=session.sample(sample,scene:scene,width:size.0,height:size.1) {
            switch action {
            case "discard":session.editor.close();interfaceSession=nil;lastTransition=try transport.send("interface-cancel")
            case "apply":
                if let profile=session.editor.apply(saveExternal:{}) {try JSONEncoder().encode(PocketSourceInterfaceCommit(session:transport.session,profile:profile)).write(to:transport.root.appendingPathComponent("ui-interface.pending.json"),options:.atomic);session.commit=try transport.send("interface-apply")}
            case "choose-png":
                let picker=UIDocumentPickerViewController(forOpeningContentTypes:[.png],asCopy:true);picker.delegate=self;present(picker,animated:true)
            default:break
            }
        }
        try publishInterfacePreview()
    }

}
extension PocketGameplayMenuController:UIDocumentPickerDelegate {
    func documentPicker(_ controller:UIDocumentPickerViewController,didPickDocumentsAt urls:[URL]) {
        guard let session=interfaceSession,let url=urls.first else{return}
        do {
            let scoped=url.startAccessingSecurityScopedResource();defer{if scoped{url.stopAccessingSecurityScopedResource()}}
            let file=try FileHandle(forReadingFrom:url);defer{try? file.close()}
            let data=try file.read(upToCount:128*1024+1) ?? Data()
            guard PocketInventoryPNG.valid(data) else{throw PocketGameplayRenderError.corruptTexture("inventory PNG")}
            let uri=PocketInventoryPNG.prefix+data.base64EncodedString();_ = try PocketInventoryPNG.image(uri)
            if let id=session.presentation.textureElement {session.editor.setElementTexture(id,uri:uri)}
            else if session.presentation.textureKeys.indices.contains(session.presentation.textureIndex) {session.editor.setInventoryTexture(session.presentation.textureKeys[session.presentation.textureIndex],uri:uri)}
            session.presentation.textureError=false;try publishInterfacePreview()
        } catch {session.presentation.textureError=true}
        canvas?.invalidateScene()
    }
}
struct PocketGameplayMenuHost: UIViewControllerRepresentable {
    let payload: PocketGameplayPayload
    let events: PocketPanelEvents
    func makeUIViewController(context: Context) -> PocketGameplayMenuController { .init(payload: payload, events: events) }
    func updateUIViewController(_ controller: PocketGameplayMenuController, context: Context) {}
}
#endif
