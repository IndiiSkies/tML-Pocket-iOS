import UIKit

// Artwork adapted from Khuraie/tML-Pocket-iOS at 95b4588 (see Assets/PocketControls notices).
// Native decoration only. The host owns touch routing, bindings and layout.
@MainActor
final class PocketControlSkin: UIView {
    static let viewTag = 0x504353
    private static var pages: [String: CGPDFPage] = [:]
    var controlID = ""
    var label = ""
    var direction = CGPoint.zero
    var pressed = false
    var aimAndUse = true
    var smartCursor = false
    var hasHeldItem: Bool?
    private var radial: PocketRadialOverlay?
    func updateRadial() {
        guard controlID == "custom:quick-potions", pressed else { radial?.removeFromSuperview(); radial = nil; return }
        let side = min(bounds.width, bounds.height) * 2.7
        if radial == nil { radial = PocketRadialOverlay(frame: .zero); addSubview(radial!) }
        radial!.frame = CGRect(x: bounds.midX - side / 2, y: bounds.midY - side / 2, width: side, height: side)
        radial!.selected = PocketRadialGesture.slot(x: direction.x, y: direction.y, radius: Double(min(bounds.width, bounds.height) / 2))
    }

    override init(frame: CGRect) {
        super.init(frame: frame)
        backgroundColor = .clear
        isOpaque = false
        isUserInteractionEnabled = false
        isAccessibilityElement = false
        autoresizingMask = [.flexibleWidth, .flexibleHeight]
        tag = Self.viewTag
        contentMode = .redraw
    }
    required init?(coder: NSCoder) { fatalError("Not supported") }

    private static let textureAliases = ["pad": "JoystickPad", "knob": "JoystickKnob", "aim-knob": "AttackAimUse", "aim-only-knob": "AttackAimOnly",
            "navy": "PhonePurpleCircle", "ocean": "PhoneTealCircle", "pine": "PhoneGreenCircle", "pressed": "PhonePressedCircle",
            "jump": "PhoneJumpGlyph", "use": "PhoneUseGlyph", "interact": "PhoneInteractGlyph", "aim-mode": "PhoneAimModeGlyph",
            "aim": "PhoneAimCross", "satchel": "BackpackIcon", "settings": "Settings", "map": "Map", "hook": "PhoneEmptyGrappleGlyph",
            "mount": "PhoneMountGlyph", "chat": "Chat", "minimap": "MapStyle", "keyboard": "KeyboardGlyph",
            "quick-potions": "QuickPotions", "heal-glyph": "Heal", "mana-glyph": "Mana", "buff-glyph": "Buff", "smart": "PhoneSmartCursorGlyph", "smart-on": "PhoneSmartCursorOnGlyph", "magnify": "PhoneZoomInGlyph", "reduce": "PhoneZoomOutGlyph"]

    private func artwork(_ name: String, in rect: CGRect, context: CGContext) {
        // Prefer the original texture whenever its generated source is available.
        if let alias = Self.textureAliases[name] {
            if PocketTexturePack.shared.draw(alias, center: CGPoint(x: rect.midX, y: rect.midY), size: min(rect.width, rect.height), context: context) { return }
            if let image = PocketTexturePack.shared.recipeImage(named: "MobileControls/" + alias) {
                context.saveGState()
                context.translateBy(x: rect.minX, y: rect.maxY); context.scaleBy(x: 1, y: -1)
                context.draw(image, in: CGRect(origin: .zero, size: rect.size))
                context.restoreGState(); return
            }
        }
        if name == "smart-on" {
            // The exact selected-state texture is unavailable until original assets are supplied.
            artwork("smart", in: rect, context: context); return
        }
        if name == "pad" {
            // Android's base is a filled, translucent disc, not a hollow ring.
            context.setFillColor(UIColor(white: 0.34, alpha: 0.76).cgColor)
            context.fillEllipse(in: rect.insetBy(dx: 0.5, dy: 0.5))
            context.setStrokeColor(UIColor(white: 0.68, alpha: 0.35).cgColor)
            context.setLineWidth(max(0.5, rect.width / 160))
            context.strokeEllipse(in: rect.insetBy(dx: 0.5, dy: 0.5))
            return
        }
        let page: CGPDFPage
        if let cached = Self.pages[name] { page = cached }
        else {
            let url = Bundle.main.bundleURL.appendingPathComponent("Assets/PocketControls/\(name).pdf")
            guard let document = CGPDFDocument(url as CFURL), let loaded = document.page(at: 1) else { return }
            page = loaded
            Self.pages[name] = page
        }
        context.saveGState()
        context.translateBy(x: rect.minX, y: rect.maxY)
        context.scaleBy(x: 1, y: -1)
        let local = CGRect(origin: .zero, size: rect.size)
        context.concatenate(page.getDrawingTransform(.mediaBox, rect: local, rotate: 0, preserveAspectRatio: true))
        context.drawPDFPage(page)
        context.restoreGState()
    }

    override func draw(_ rect: CGRect) {
        guard let context = UIGraphicsGetCurrentContext() else { return }
        let side = min(bounds.width, bounds.height)
        let face = CGRect(x: bounds.midX - side / 2, y: bounds.midY - side / 2, width: side, height: side)
        for layer in PocketControlLayers.layers(for: controlID, pressed: pressed, aimAndUse: aimAndUse, smartCursor: smartCursor, hasHeldItem: hasHeldItem) {
            let size = side * layer.scale
            let dx = layer.followsStick ? direction.x * side * 0.23 : 0
            let dy = layer.followsStick ? direction.y * side * 0.23 : 0
            let target = CGRect(x: face.midX - size / 2 + dx, y: face.midY - size / 2 + dy, width: size, height: size)
            if layer.name != "$label" {
                artwork(layer.name, in: target, context: context)
                continue
            }
            let style = NSMutableParagraphStyle(); style.alignment = .center
            let font = UIFont.systemFont(ofSize: max(8, min(15, side * 0.2)), weight: .semibold)
            let attributes: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: UIColor.white, .paragraphStyle: style]
            let text = label as NSString
            let box = face.insetBy(dx: side * 0.12, dy: side * 0.15)
            let textSize = text.boundingRect(with: box.size, options: [.usesLineFragmentOrigin], attributes: attributes, context: nil).size
            text.draw(in: CGRect(x: box.minX, y: face.midY - textSize.height / 2, width: box.width, height: textSize.height), withAttributes: attributes)
        }
    }
}

@_cdecl("ral_control_skin_apply")
public func controlSkinApply(_ pointer: UnsafeMutableRawPointer, _ id: UnsafePointer<CChar>, _ text: UnsafePointer<CChar>) {
    MainActor.assumeIsolated {
        let host = Unmanaged<UIView>.fromOpaque(pointer).takeUnretainedValue()
        let skin: PocketControlSkin
        if let existing = host.viewWithTag(PocketControlSkin.viewTag) as? PocketControlSkin { skin = existing }
        else { skin = PocketControlSkin(frame: host.bounds); host.insertSubview(skin, at: 0) }
        skin.controlID = String(cString: id)
        skin.label = String(cString: text)
        skin.frame = host.bounds
        skin.setNeedsDisplay()
    }
}

@_cdecl("ral_control_skin_state")
public func controlSkinState(_ pointer: UnsafeMutableRawPointer, _ x: Double, _ y: Double, _ pressed: Int32) {
    MainActor.assumeIsolated {
        let host = Unmanaged<UIView>.fromOpaque(pointer).takeUnretainedValue()
        guard let skin = host.viewWithTag(PocketControlSkin.viewTag) as? PocketControlSkin else { return }
        let point = CGPoint(x: x, y: y)
        let active = pressed & 1 != 0
        let aimAndUse = pressed & 2 != 0
        let smartCursor = pressed & 4 != 0
        let hasHeldItem: Bool? = pressed & 16 != 0 ? pressed & 8 != 0 : nil
        guard skin.smartCursor != smartCursor || skin.hasHeldItem != hasHeldItem || skin.direction != point || skin.pressed != active || skin.aimAndUse != aimAndUse else { return }
        skin.smartCursor = smartCursor; skin.hasHeldItem = hasHeldItem; skin.direction = point; skin.pressed = active; skin.aimAndUse = aimAndUse; skin.updateRadial(); skin.setNeedsDisplay()
    }
}
