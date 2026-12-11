import UIKit

@MainActor
final class PocketRadialOverlay: UIView {
    var selected: Int32 = -1 { didSet { setNeedsDisplay() } }
    override init(frame: CGRect) {
        super.init(frame: frame); backgroundColor = .clear; isUserInteractionEnabled = false
        isOpaque = false; accessibilityElementsHidden = true
    }
    required init?(coder: NSCoder) { fatalError("Not supported") }
    override func draw(_ rect: CGRect) {
        guard let context = UIGraphicsGetCurrentContext() else { return }
        let center = CGPoint(x: bounds.midX, y: bounds.midY)
        let radius = bounds.width / 2
        context.setFillColor(UIColor(red: 0.08, green: 0.12, blue: 0.25, alpha: 0.88).cgColor)
        context.fillEllipse(in: bounds.insetBy(dx: 1, dy: 1))
        for (slot, label) in ["Heal", "Mana", "Buff"].enumerated() {
            let angle = CGFloat(slot) * .pi / 2 - .pi / 2
            let point = CGPoint(x: center.x + cos(angle) * radius * 0.65, y: center.y + sin(angle) * radius * 0.65)
            let size = radius * 0.6
            let face = CGRect(x: point.x - size / 2, y: point.y - size / 2, width: size, height: size)
            let texture = selected == Int32(slot) ? "PhoneYellowCircle" : "PhonePurpleCircle"
            if !PocketTexturePack.shared.draw(texture, center: point, size: size, context: context) {
                context.setFillColor((selected == Int32(slot) ? UIColor.systemYellow : UIColor(red: 0.27, green: 0.3, blue: 0.56, alpha: 1)).cgColor)
                context.fillEllipse(in: face)
            }
            let style = NSMutableParagraphStyle(); style.alignment = .center
            let font = UIFont.systemFont(ofSize: max(9, size * 0.22), weight: .semibold)
            (label as NSString).draw(in: CGRect(x: face.minX, y: point.y - font.lineHeight / 2, width: size, height: font.lineHeight),
                withAttributes: [.font: font, .foregroundColor: UIColor.white, .paragraphStyle: style])
        }
    }
}
