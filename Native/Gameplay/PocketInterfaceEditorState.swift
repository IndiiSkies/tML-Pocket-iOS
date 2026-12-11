import Foundation

// MobileInterfaceLayoutProfile's persisted data. Native editor copies have
// value semantics; engine-owned external panels are supplied by the bridge.
struct PocketInterfaceProfile: Codable, Equatable {
    var formatVersion = 1
    var style: String?
    var inventoryTextures: [String:String] = [:]
    var inventoryElements: [String:PocketInterfaceRegionLayout] = [:]
    var inventoryElementTextures: [String:String] = [:]
    var regions: [String:PocketInterfaceRegionLayout] = [:]
    enum CodingKeys: String, CodingKey {
        case formatVersion = "FormatVersion", style = "Style", inventoryTextures = "InventoryTextures"
        case inventoryElements = "InventoryElements", inventoryElementTextures = "InventoryElementTextures", regions = "Regions"
    }
    private struct RegionValue: Decodable {
        let value: PocketInterfaceRegionLayout?
        init(from decoder: Decoder) throws { value = try? PocketInterfaceRegionLayout(from:decoder) }
    }
    init() {}
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        formatVersion = try c.decodeIfPresent(Int.self, forKey: .formatVersion) ?? 1
        style = try c.decodeIfPresent(String.self, forKey: .style)
        inventoryTextures = try c.decodeIfPresent([String:String].self, forKey: .inventoryTextures) ?? [:]
        inventoryElements = try c.decodeIfPresent([String:PocketInterfaceRegionLayout].self, forKey: .inventoryElements) ?? [:]
        inventoryElementTextures = try c.decodeIfPresent([String:String].self, forKey: .inventoryElementTextures) ?? [:]
        regions = (try c.decodeIfPresent([String:RegionValue].self, forKey:.regions) ?? [:]).compactMapValues(\.value)
    }
    static let regionNames = ["Hotbar", "InventoryItems", "CoinAmmo", "InventoryActions", "Equipment", "Crafting", "CalamityDifficulty", "Housing", "Pvp", "Container", "Shop", "Reforge", "StackSplit", "Life", "Mana", "Buffs", "Chat", "Emotes", "Minimap", "InfoDisplays", "TitleSinglePlayer", "TitleMultiplayer", "TitleAchievements", "TitleWorkshop", "TitleSettings", "TitleCredits", "TitleExit", "CharacterSelect", "WorldSelect", "MultiplayerBrowser", "CharacterCreate", "WorldCreate", "PauseMenu", "SettingsMenu", "NpcDialog", "PerformanceHud"]
    func clone() -> Self {
        var result = self; result.formatVersion = 1
        result.regions = [:]
        for (name, entry) in regions { if let canonical = Self.regionNames.first(where: { $0.caseInsensitiveCompare(name) == .orderedSame }), let normalized = entry.normalized { result.regions[canonical] = normalized } }
        result.inventoryElements = inventoryElements.compactMapValues(\.normalized)
        return result
    }
    mutating func validate() {
        if !["calamity", "player", "svg"].contains(style ?? "") { style = nil }
        if formatVersion != 0 && formatVersion != 1 { formatVersion = 1; regions = [:]; return }
        formatVersion = 1; regions = clone().regions
    }
    func get(_ region: String) -> PocketInterfaceRegionLayout? {
        regions.first(where: { $0.key.caseInsensitiveCompare(region) == .orderedSame })?.value.normalized
    }
    mutating func set(_ region: String, _ value: PocketInterfaceRegionLayout?) {
        for key in Array(regions.keys) where key.caseInsensitiveCompare(region) == .orderedSame { regions.removeValue(forKey:key) }
        if let normalized = value?.normalized { regions[region] = normalized }
    }
}
struct PocketExternalPanelState: Codable, Equatable {
    var centerX: Float, centerY: Float, scale: Float
}
// Literal MobileInterfaceLayoutEditor operations. Region bounds, safe viewports
// and external panel changes are engine adapters; no layout is invented here.
struct PocketInterfaceEditorState {
    struct ExternalEdit { let modLayout: PocketInterfaceRegionLayout?; let panels: [String:PocketExternalPanelState] }
    private(set) var draft: PocketInterfaceProfile?
    private(set) var opening: PocketInterfaceProfile?
    var selected = "Hotbar", inventoryView = false, externalView = false
    var selectedExternalUiID: String?
    var renderedRegions: [String:PocketPixelRect] = [:]
    var externalPanels: [String:PocketExternalPanelState] = [:]
    private var externalOpening: ExternalEdit?
    private var undo: [PocketInterfaceProfile] = [], redo: [PocketInterfaceProfile] = []
    private var externalUndo: [ExternalEdit] = [], externalRedo: [ExternalEdit] = []
    private(set) var externalSaveAttempted = false
    var defaultBounds: (String, Int, Int) -> PocketPixelRect
    var safeBounds: (String, Int, Int) -> PocketPixelRect
    init(defaultBounds: @escaping (String,Int,Int) -> PocketPixelRect, safeBounds: @escaping (String,Int,Int) -> PocketPixelRect) { self.defaultBounds = defaultBounds; self.safeBounds = safeBounds }
    var isOpen: Bool { draft != nil }
    var canUndo: Bool { externalView ? !externalUndo.isEmpty : !undo.isEmpty }
    var canRedo: Bool { externalView ? !externalRedo.isEmpty : !redo.isEmpty }
    mutating func open(_ profile: PocketInterfaceProfile?) {
        let value = profile?.clone() ?? .init(); opening = value; draft = value
        selected = "Hotbar"; inventoryView = false; externalView = false; selectedExternalUiID = nil
        undo = []; redo = []; externalUndo = []; externalRedo = []; externalSaveAttempted = false
        externalOpening = captureExternal(); renderedRegions = [:]
    }
    mutating func close(keepExternalChanges: Bool = false, saveExternal: () -> Void = {}) {
        if !keepExternalChanges, let externalOpening {
            restoreExternal(externalOpening, restoreProfile:false)
            if externalSaveAttempted { saveExternal() }
        }
        draft = nil; opening = nil; undo = []; redo = []; externalUndo = []; externalRedo = []
        externalOpening = nil; renderedRegions = [:]
    }
    func resolve(_ region: String, width: Int, height: Int) -> PocketInterfaceRegionLayout {
        let bounds = defaultBounds(region,width,height)
        let entry = draft?.get(region)
        return .init(centerX: entry?.centerX ?? Float(bounds.centerX)/Float(max(1,width)), centerY: entry?.centerY ?? Float(bounds.centerY)/Float(max(1,height)), scale: min(maximumScale(region,width:width,height:height),max(0.5,entry?.scale ?? 1)))
    }
    func maximumScale(_ region: String, width: Int, height: Int) -> Float {
        PocketInterfaceTransform.maximumScale(group:defaultBounds(region,width,height),usable:safeBounds(region,width,height))
    }
    func bounds(_ region: String, width: Int, height: Int) -> PocketPixelRect {
        let defaults = defaultBounds(region,width,height)
        guard draft?.get(region) != nil else { return defaults }
        return PocketInterfaceTransform.apply(resolve(region,width:width,height:height),rectangle:defaults,group:defaults,viewport:.init(x:0,y:0,width:width,height:height),usable:safeBounds(region,width,height))
    }
    mutating func move(_ region: String, dx: Float, dy: Float, width: Int, height: Int, record: Bool = true) {
        if record { pushUndo() }
        var entry = resolve(region,width:width,height:height)
        let defaults = defaultBounds(region,width,height), safe = safeBounds(region,width,height)
        let hw = min(Float(defaults.width)*entry.scale*0.5,Float(safe.width)*0.5), hh = min(Float(defaults.height)*entry.scale*0.5,Float(safe.height)*0.5)
        // Preserve fractional movement; do not feed rounded bounds into drag.
        let cx = clamp(entry.centerX*Float(width),Float(safe.x)+hw,Float(safe.right)-hw)
        let cy = clamp(entry.centerY*Float(height),Float(safe.y)+hh,Float(safe.bottom)-hh)
        entry.centerX = clamp(cx+dx,Float(safe.x)+hw,Float(safe.right)-hw)/Float(max(1,width))
        entry.centerY = clamp(cy+dy,Float(safe.y)+hh,Float(safe.bottom)-hh)/Float(max(1,height))
        draft?.set(region,entry)
    }
    mutating func setScale(_ region: String, scale: Float, width: Int, height: Int, record: Bool = true) {
        if record { pushUndo() }
        var entry = resolve(region,width:width,height:height)
        entry.scale = clamp(scale,0.5,maximumScale(region,width:width,height:height)); draft?.set(region,entry)
        let defaults = defaultBounds(region,width,height), safe = safeBounds(region,width,height), box = bounds(region,width:width,height:height)
        let hw = min(Float(defaults.width)*entry.scale*0.5,Float(safe.width)*0.5), hh = min(Float(defaults.height)*entry.scale*0.5,Float(safe.height)*0.5)
        entry.centerX = clamp(Float(box.centerX),Float(safe.x)+hw,Float(safe.right)-hw)/Float(max(1,width))
        entry.centerY = clamp(Float(box.centerY),Float(safe.y)+hh,Float(safe.bottom)-hh)/Float(max(1,height))
        draft?.set(region,entry)
    }
    mutating func setInventoryTexture(_ key: String, uri: String?) { pushUndo(); draft?.inventoryTextures[key] = uri }
    mutating func setElementTexture(_ id: String, uri: String?) { pushUndo(); draft?.inventoryElementTextures[id] = uri }
    func elementScale(_ id: String) -> Float { draft?.inventoryElements[id]?.scale ?? 1 }
    mutating func placeElement(_ id: String, cx: Float, cy: Float, scale: Float, baseWidth: Float, baseHeight: Float, width: Int, height: Int, safe: PocketPixelRect) {
        let scale = clamp(scale,0.5,2)
        let hw = min(baseWidth*scale/2,Float(safe.width)/2), hh = min(baseHeight*scale/2,Float(safe.height)/2)
        let entry = PocketInterfaceRegionLayout(centerX:clamp(cx,Float(safe.x)+hw,Float(safe.right)-hw)/Float(width),centerY:clamp(cy,Float(safe.y)+hh,Float(safe.bottom)-hh)/Float(height),scale:scale)
        draft?.inventoryElements[id] = entry
    }
    mutating func resetElement(_ id: String) { guard draft?.inventoryElements[id] != nil else { return }; pushUndo(); draft?.inventoryElements.removeValue(forKey:id) }
    mutating func resetSelected() { pushUndo(); draft?.set(selected,nil) }
    mutating func restoreDefaults() {
        pushUndo(); var profile = PocketInterfaceProfile(); profile.style = draft?.style
        profile.inventoryTextures = draft?.inventoryTextures ?? [:]; profile.inventoryElementTextures = draft?.inventoryElementTextures ?? [:]
        restoreBase(profile)
    }
    mutating func beginGesture() { if externalView { externalUndo.append(captureExternal()); if externalUndo.count > 32 { externalUndo.removeFirst() }; externalRedo = [] } else { pushUndo() } }
    mutating func restoreHistory(_ forward: Bool) {
        guard forward ? canRedo : canUndo else { return }
        if externalView {
            let current = captureExternal()
            if forward { let next = externalRedo.removeLast(); externalUndo.append(current); restoreExternal(next) }
            else { let next = externalUndo.removeLast(); externalRedo.append(current); restoreExternal(next) }
        } else if let current = draft {
            if forward { let next = redo.removeLast(); undo.append(current); restoreBase(next) }
            else { let next = undo.removeLast(); redo.append(current); restoreBase(next) }
        }
    }
    mutating func apply(saveExternal: () -> Void) -> PocketInterfaceProfile? {
        draft?.validate(); externalSaveAttempted = true; saveExternal(); return draft
    }
    private func captureExternal() -> ExternalEdit { .init(modLayout:draft?.get("CalamityDifficulty"),panels:externalPanels) }
    private mutating func restoreExternal(_ edit: ExternalEdit, restoreProfile: Bool = true) {
        for key in externalPanels.keys { if let value = edit.panels.first(where:{$0.key.caseInsensitiveCompare(key) == .orderedSame})?.value { externalPanels[key] = value } }
        if restoreProfile { draft?.set("CalamityDifficulty",edit.modLayout) }
    }
    private mutating func restoreBase(_ profile: PocketInterfaceProfile) { var profile = profile; profile.set("CalamityDifficulty",draft?.get("CalamityDifficulty")); draft = profile }
    private mutating func pushUndo() { guard let draft else { return }; undo.append(draft); if undo.count > 32 { undo.removeFirst() }; redo = [] }
    private func clamp(_ value: Float, _ low: Float, _ high: Float) -> Float { min(high,max(low,value)) }
}
