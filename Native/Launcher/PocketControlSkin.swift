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

    private func artwork(_ name: String, in rect: CGRect, context: CGContext) {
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
        if controlID == "Move stick" || controlID == "Aim stick" {
            artwork("pad", in: face, context: context)
            let knob = CGRect(x: face.midX - side / 4 + direction.x * side * 0.23,
                              y: face.midY - side / 4 + direction.y * side * 0.23,
                              width: side / 2, height: side / 2)
            artwork(controlID == "Move stick" ? "knob" : "aim-only-knob", in: knob, context: context)
            return
        }
        let skin: (String, String?)
        switch controlID {
        case "Jump": skin = ("ocean", "jump")
        case "Use": skin = ("navy", "use")
        case "Interact": skin = ("navy", "interact")
        case "Aim mode": skin = ("ocean", "aim-mode")
        case "Inventory": skin = ("", "satchel")
        case "Pause": skin = ("", "settings")
        case "Heal": skin = ("navy", "heal")
        case "Map": skin = ("", "map")
        case "custom:grapple": skin = ("pine", "hook")
        case "custom:mount": skin = ("pine", "mount")
        case "custom:smart-cursor": skin = ("ocean", "smart-on")
        default: skin = ("navy", nil)
        }
        if pressed { artwork("pressed", in: face, context: context) }
        else if !skin.0.isEmpty { artwork(skin.0, in: face, context: context) }
        if let glyph = skin.1 {
            let scale: CGFloat = skin.0.isEmpty ? 0.8 : 0.675
            artwork(glyph, in: face.insetBy(dx: side * (1 - scale) / 2, dy: side * (1 - scale) / 2), context: context)
        } else {
            let style = NSMutableParagraphStyle(); style.alignment = .center
            let font = UIFont.systemFont(ofSize: max(8, min(15, side * 0.2)), weight: .semibold)
            let attributes: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: UIColor.white, .paragraphStyle: style]
            let text = label as NSString
            let box = face.insetBy(dx: side * 0.12, dy: side * 0.15)
            let size = text.boundingRect(with: box.size, options: [.usesLineFragmentOrigin], attributes: attributes, context: nil).size
            text.draw(in: CGRect(x: box.minX, y: face.midY - size.height / 2, width: box.width, height: size.height), withAttributes: attributes)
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
        let active = pressed != 0
        guard skin.direction != point || skin.pressed != active else { return }
        skin.direction = point; skin.pressed = active; skin.setNeedsDisplay()
    }
}
