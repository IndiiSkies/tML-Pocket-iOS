import Foundation

struct PocketInventoryElement: Equatable {
    let id: String
    let bounds: PocketPixelRect
}
// Direct MobileInventoryLayout translation. Game/config inputs are explicit so
// the native view and PocketUIBridge use the same snapshot for a whole frame.
struct PocketInventoryLayout {
    let width: Int, height: Int, sideInset: Int, topInset: Int
    let scale: Float
    var horizontalHotbar: Bool
    var regions: [String: PocketInterfaceRegionLayout]
    var elements: [String: PocketInterfaceRegionLayout]
    init(width: Int, height: Int, edgePadding: Int = 18, controlScale: Float = 1.8, guideCraft: Bool = false, wanted: Float = 1, horizontalHotbar: Bool = false, regions: [String: PocketInterfaceRegionLayout] = [:], elements: [String: PocketInterfaceRegionLayout] = [:]) {
        self.width = width; self.height = height; self.horizontalHotbar = horizontalHotbar
        self.regions = regions; self.elements = elements
        let screenScale = min(Float(width) / 1280, Float(height) / 576)
        sideInset = Int((Float(max(18, edgePadding < 0 ? 18 : edgePadding)) * screenScale).rounded(.up))
        topInset = max(2, Int(4 * screenScale))
        let widthLimit = Float(max(1, width - 2 * sideInset)) / (670 + 8 + 560)
        let controls = controlScale * min(Float(height) / 1080, Float(width) / 1920)
        let heightLimit = max(1, Float(height - 2 * topInset) - 244 * controls) / (guideCraft ? 400 : 360)
        scale = min(PocketMobileUiScale.pixels(width: width, height: height, wanted: wanted), min(widthLimit, heightLimit))
    }
    var viewport: PocketPixelRect { .init(x: 0, y: 0, width: width, height: height) }
    var safeViewport: PocketPixelRect { .init(x: sideInset, y: topInset, width: max(1, width - 2 * sideInset), height: max(1, height - 2 * topInset)) }
    func at(_ x: Float, _ y: Float, _ w: Float = 48, _ h: Float = 48) -> PocketPixelRect {
        .init(x: sideInset + Int((x * scale).rounded(.toNearestOrEven)), y: topInset + Int((y * scale).rounded(.toNearestOrEven)), width: max(1, Int((w * scale).rounded(.toNearestOrEven))), height: max(1, Int((h * scale).rounded(.toNearestOrEven))))
    }
    func right(_ x: Float, _ y: Float, _ w: Float = 48, _ h: Float = 48) -> PocketPixelRect { at(Float(width - 2 * sideInset) / scale - x - w, y, w, h) }
    func element(_ id: String, _ inherited: PocketPixelRect) -> PocketInventoryElement {
        .init(id: id, bounds: PocketInterfaceTransform.apply(elements[id], rectangle: inherited, group: inherited, viewport: viewport, usable: safeViewport))
    }
    func regionBounds(_ region: String) -> PocketPixelRect {
        switch region {
        case "InventoryItems": return at(54, 4, 498, 248)
        case "CoinAmmo": return at(572, 60, 94, 194)
        case "InventoryActions": return .init(x: sideInset, y: topInset, width: safeViewport.width, height: max(1, Int((355 * scale).rounded(.toNearestOrEven))))
        case "Equipment": return right(0, 0, 460, 355)
        case "Housing": return at(54, 4, 498, 342)
        case "Pvp": return at(62, 28, 246, 104)
        case "Container": return right(0, 0, 552, 304)
        case "Shop": return right(0, 0, 452, 322)
        case "Reforge": return right(0, 0, 374, 186)
        case "StackSplit": return at(104, 200, 258, 60)
        case "Crafting": return right(0, 0, 460, 400)
        default: return viewport
        }
    }
    func apply(_ region: String, _ rectangle: PocketPixelRect) -> PocketPixelRect {
        PocketInterfaceTransform.apply(regions[region], rectangle: rectangle, group: regionBounds(region), viewport: viewport, usable: safeViewport)
    }
    func within(_ region: String, _ x: Float, _ y: Float, _ w: Float = 48, _ h: Float = 48) -> PocketPixelRect { apply(region, at(x, y, w, h)) }
    func withinRight(_ region: String, _ x: Float, _ y: Float, _ w: Float = 48, _ h: Float = 48) -> PocketPixelRect { apply(region, right(x, y, w, h)) }
    func inventoryDefault(_ slot: Int) -> PocketPixelRect { at(Float(54 + slot / 5 * 50), Float(4 + slot % 5 * 50)) }
    func inventory(_ slot: Int) -> PocketInventoryElement {
        let bounds = horizontalHotbar ? at(Float(54 + slot % 10 * 50), Float(4 + slot / 10 * 50)) : inventoryDefault(slot)
        return element("Inventory\(slot)", apply("InventoryItems", bounds))
    }
    func coinAmmo(_ slot: Int) -> PocketInventoryElement { element("CoinAmmo\(slot)", within("CoinAmmo", Float(572 + (slot >= 54 ? 50 : 0)), Float(60 + (slot - 50) % 4 * 50), 44, 44)) }
    func gear(_ column: Int, _ row: Int) -> PocketInventoryElement { element("Gear\(column)_\(row)", withinRight("Equipment", Float(54 + (7 - column) * 50), Float(4 + row * 50))) }
    func armor(_ slot: Int, _ kind: Int) -> PocketInventoryElement { gear((slot < 3 || slot >= 8 ? 5 : 2) + 2 - kind, slot < 3 ? slot : slot >= 8 ? slot - 5 : slot - 3) }
    func miscEquipment(_ slot: Int, dye: Bool = false) -> PocketInventoryElement { gear(dye ? 0 : 1, slot) }
    func leftTab(_ index: Int) -> PocketInventoryElement { element("LeftTab\(index)", apply("InventoryActions", at(0, Float(50 * index), 50, 50))) }
    func rightTab(_ index: Int) -> PocketInventoryElement { element("RightTab\(index)", apply("InventoryActions", right(0, Float(50 * index), 50, 50))) }
    func equipmentButton(_ id: String, _ x: Float) -> PocketInventoryElement { element(id, withinRight("Equipment", x, 260, 44, 44)) }
    var modEquipmentButton: PocketInventoryElement { equipmentButton("ModEquipment", 380) }
    var loadoutButton: PocketInventoryElement { equipmentButton("Loadout", 330) }
    var defense: PocketInventoryElement { equipmentButton("Defense", 280) }
    func craftAt(_ x: Float, _ y: Float, _ w: Float = 48, _ h: Float = 48) -> PocketPixelRect { withinRight("Crafting", x, y, w, h) }
    func recipe(_ index: Int) -> PocketInventoryElement { element("Recipe\(index)", craftAt(Float(54 + index / 5 * 50), Float(4 + index % 5 * 50))) }
    var craftAction: PocketInventoryElement { element("CraftAction", craftAt(4, 260, 62, 62)) }
    func craftFilter(_ expanded: Bool) -> PocketInventoryElement { element("CraftFilter", craftAt(expanded ? 380 : 130, 260, 44, 44)) }
    func craftSearch(_ expanded: Bool) -> PocketInventoryElement { element("CraftSearch", craftAt(expanded ? 330 : 80, 260, 44, 44)) }
    func craftClearSearch(_ expanded: Bool) -> PocketInventoryElement { element("CraftClearSearch", craftAt(expanded ? 76 : 176, 260, 44, 44)) }
    func craftCategory(_ index: Int, expanded: Bool) -> PocketInventoryElement { element("CraftCategory\(index)", craftAt(Float((expanded ? 404 : 154) - index % 3 * 50), Float(54 + index / 3 * 50), 46, 46)) }
    func craftCategoryPanel(_ expanded: Bool) -> PocketPixelRect { craftAt(expanded ? 300 : 50, 50, 154, 204) }
    var guideClose: PocketInventoryElement { element("GuideClose", apply("Crafting", right(0, 0, 50, 50))) }
    var guideMode: PocketInventoryElement { element("GuideMode", craftAt(76, 354, 218, 36)) }
    var craftPrevious: PocketInventoryElement { element("CraftPrevious", craftAt(380, 312, 44, 32)) }
    var craftNext: PocketInventoryElement { element("CraftNext", craftAt(230, 312, 44, 32)) }
    func container(_ slot: Int) -> PocketInventoryElement { element("Container\(slot)", withinRight("Container", Float(54 + (9 - slot % 10) * 50), Float(36 + slot / 10 * 50))) }
    func rightActionDefault(_ index: Int) -> PocketPixelRect { right(Float(4 + index * 50), 260, 44, 44) }
    func rightAction(_ index: Int) -> PocketPixelRect { apply("InventoryActions", rightActionDefault(index)) }
    func containerAction(_ index: Int) -> PocketInventoryElement { element("ContainerAction\(index)", apply("Container", rightActionDefault(index + 1))) }
    var containerOption: PocketInventoryElement { element("ContainerOption", withinRight("Container", 354, 260, 90, 44)) }
    var containerClose: PocketInventoryElement { element("ContainerClose", apply("Container", rightActionDefault(0))) }
    func containerHit(_ slot: Int) -> PocketPixelRect {
        if elements["Container\(slot)"] != nil { return container(slot).bounds }
        let column = slot % 10, row = slot / 10
        let a = right(Float(54 + (9 - column) * 50), Float(35 + row * 50), 49, 1)
        let b = right(Float(4 + (9 - column) * 50), Float(85 + row * 50), 49, 1)
        return apply("Container", .init(x: a.x, y: a.y, width: b.x - a.x, height: b.y - a.y))
    }
    var shopClose: PocketInventoryElement { element("ShopClose", apply("Shop", right(0, 0, 50, 50))) }
    func shopSlot(_ slot: Int) -> PocketInventoryElement { element("ShopSlot\(slot)", withinRight("Shop", Float(54 + slot % 8 * 50), Float(4 + slot / 8 * 50))) }
    var shopBuy: PocketInventoryElement { element("ShopBuy", withinRight("Shop", 4, 260, 62, 62)) }
    var shopSell: PocketInventoryElement { element("ShopSell", within("InventoryActions", 8, 260, 62, 62)) }
    func leftActionDefault(_ index: Int) -> PocketPixelRect { at(Float(26 + index * 52), 260, 44, 44) }
    func leftAction(_ index: Int) -> PocketInventoryElement { element("LeftAction\(index)", apply("InventoryActions", leftActionDefault(index))) }
    var trash: PocketInventoryElement { element("Trash", within("InventoryActions", 512, 260, 44, 44)) }
    var selectedAction: PocketInventoryElement { element("SelectedAction", within("InventoryActions", 8, 260, 62, 62)) }
    func infoToggle(_ index: Int, count: Int, page: Bool = false) -> PocketInventoryElement {
        let step = min(30, 400 / Float(max(1, count)))
        return element(page ? "InfoNext" : "InfoToggle\(index)", withinRight("InventoryActions", 54 + Float(count - 1 - index) * step, 314, step - 2, 28))
    }
    var inventoryTools: PocketPixelRect { apply("InventoryActions", at(404, 204, 156, 52)) }
    func inventoryTool(_ index: Int) -> PocketInventoryElement { element("InventoryTool\(index)", within("InventoryActions", Float(408 + index * 50), 208, 44, 44)) }
    func housing(_ cell: Int) -> PocketInventoryElement { element("Housing\(cell)", apply("Housing", inventoryDefault(cell))) }
    var housingPrevious: PocketInventoryElement { element("HousingPrevious", apply("Housing", leftActionDefault(2))) }
    var housingNext: PocketInventoryElement { element("HousingNext", apply("Housing", leftActionDefault(4))) }
    var pvpToggle: PocketInventoryElement { element("PvpToggle", within("Pvp", 62, 28, 54, 60)) }
    func team(_ index: Int) -> PocketInventoryElement { element("Team\(index)", within("Pvp", Float(148 + index % 3 * 56), Float(28 + index / 3 * 56))) }
    var reforgeSlot: PocketInventoryElement { element("ReforgeSlot", withinRight("Reforge", 90, 62, 62, 62)) }
    var reforgeAction: PocketInventoryElement { element("ReforgeAction", withinRight("Reforge", 192, 62, 128, 62)) }
    var reforgeClose: PocketInventoryElement { element("ReforgeClose", apply("Reforge", right(0, 0, 50, 50))) }
    var splitInput: PocketInventoryElement { element("SplitInput", within("StackSplit", 108, 208, 44, 44)) }
    var splitOutput: PocketInventoryElement { element("SplitOutput", within("StackSplit", 314, 208, 44, 44)) }
    var splitTrack: PocketInventoryElement { element("SplitTrack", within("StackSplit", 162, 225, 142, 12)) }
    var leftArea: PocketPixelRect { at(0, 0, 670, 355) }
    func rightArea(container: Bool) -> PocketPixelRect { right(0, 0, container ? 560 : 460, 355) }
    func itemDetails(anchor: PocketPixelRect, desiredWidth: Float, desiredHeight: Float) -> PocketPixelRect {
        let padding = max(1, Int(6 * scale)), left = sideInset + padding, right = width - sideInset - padding
        let w = max(1, min(Int(min(desiredWidth, 360 * scale)), right - left))
        let h = max(1, min(Int(desiredHeight), min(height - padding * 2, Int(340 * scale))))
        let x = anchor.centerX < width / 2 ? anchor.right + padding : anchor.x - padding - w
        let y = min(max(padding, height - padding - h), max(padding, anchor.y))
        return .init(x: min(max(left, right - w), max(left, x)), y: y, width: w, height: h)
    }
}
