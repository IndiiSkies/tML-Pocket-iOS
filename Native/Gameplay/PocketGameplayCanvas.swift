#if canImport(UIKit)
import UIKit
import SwiftUI

// UIKit is only the pixel surface and touch transport. Scene layout, text,
// scrolling and actions stay in the translated gameplay systems.
final class PocketGameplayCanvas: UIView {
    let renderer: PocketGameplayRenderer
    var scene: ((Int, Int) -> [PocketGameplayCommand])? { didSet { invalidateScene() } }
    var pointer: ((PocketSelectionInput) -> Void)?
    var renderFailed: ((Error) -> Void)?
    private weak var primary: UITouch?
    var hasActivePointer: Bool {primary != nil && primary?.phase != .ended && primary?.phase != .cancelled}
    private var frameImage: UIImage?
    private var lastSize = CGSize.zero
    init(renderer: PocketGameplayRenderer) {
        self.renderer = renderer
        super.init(frame: .zero)
        isOpaque = false; backgroundColor = .clear; isMultipleTouchEnabled = true
        contentMode = .redraw
    }
    required init?(coder: NSCoder) { fatalError("Use init(renderer:)") }
    var pixelSize: (Int, Int) { (max(1, Int((bounds.width * contentScaleFactor).rounded())), max(1, Int((bounds.height * contentScaleFactor).rounded()))) }
    func invalidateScene() { frameImage = nil; setNeedsDisplay() }
    override func layoutSubviews() {
        super.layoutSubviews()
        if bounds.size != lastSize { lastSize = bounds.size; invalidateScene() }
    }
    override func draw(_ rect: CGRect) {
        if frameImage == nil, let scene {
            let (width, height) = pixelSize
            guard let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGBitmapInfo.byteOrder32Big.rawValue | CGImageAlphaInfo.premultipliedLast.rawValue) else { return }
            do {
                try renderer.render(scene(width, height), width: width, height: height, in: context)
                if let image = context.makeImage() { frameImage = UIImage(cgImage: image, scale: contentScaleFactor, orientation: .up) }
            } catch { renderFailed?(error); return }
        }
        frameImage?.draw(in: bounds)
    }
    private func sample(_ touch: UITouch, down: Bool, cancelled: Bool = false) {
        let p = touch.location(in: self)
        pointer?(.init(x: Float(p.x * contentScaleFactor), y: Float(p.y * contentScaleFactor), down: down, cancelled: cancelled))
        invalidateScene()
    }
    override func touchesBegan(_ touches: Set<UITouch>, with event: UIEvent?) {
        if !hasActivePointer {primary=nil}
        guard primary == nil, let touch = touches.min(by: { $0.timestamp < $1.timestamp }) else { return }
        primary = touch; sample(touch, down: true)
    }
    override func touchesMoved(_ touches: Set<UITouch>, with event: UIEvent?) {
        guard let primary, touches.contains(primary) else { return }; sample(primary, down: true)
    }
    override func touchesEnded(_ touches: Set<UITouch>, with event: UIEvent?) {
        guard let primary, touches.contains(primary) else { return }; sample(primary, down: false); self.primary = nil
    }
    override func touchesCancelled(_ touches: Set<UITouch>, with event: UIEvent?) {
        guard let primary, touches.contains(primary) else { return }; sample(primary, down: false, cancelled: true); self.primary = nil
    }
    override func didMoveToWindow() {
        super.didMoveToWindow()
        if window == nil {
            if let primary { sample(primary, down: false, cancelled: true) }; primary = nil
            pointer?(.init(x: -1, y: -1, down: false, focused: false))
        } else {
            contentScaleFactor = window?.screen.scale ?? UIScreen.main.scale
            pointer?(.init(x: -1, y: -1, down: false))
        }
        invalidateScene()
    }
}

// SwiftUI wrapper preserves the original physical-pixel viewport; it never
// introduces safe-area offsets or SwiftUI button/stack layout.
struct PocketGameplaySurface: UIViewRepresentable {
    let renderer: PocketGameplayRenderer
    let scene: (Int, Int) -> [PocketGameplayCommand]
    let pointer: (PocketSelectionInput) -> Void
    let renderFailed: (Error) -> Void
    func makeUIView(context: Context) -> PocketGameplayCanvas { PocketGameplayCanvas(renderer: renderer) }
    func updateUIView(_ view: PocketGameplayCanvas, context: Context) {
        view.pointer = pointer; view.renderFailed = renderFailed; view.scene = scene
    }
}
#endif
