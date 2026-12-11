import Foundation
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers
let root = URL(fileURLWithPath: "Assets/PocketDrawings")
let index = try JSONDecoder().decode(PocketDrawnArtwork.Index.self, from: Data(contentsOf: root.appendingPathComponent("index.json")))
precondition(index.sizes.count == 338)
for name in index.sizes.keys {
    guard let image = PocketDrawnArtwork.image(named: name, root: root, index: index) else { fatalError("Cannot render " + name) }
    precondition(image.width == index.sizes[name]![0] && image.height == index.sizes[name]![1])
}
let manifest = try JSONDecoder().decode(PocketTextureManifest.self, from: Data(contentsOf: URL(fileURLWithPath: "Assets/AndroidMobileControls/manifest.json")))
for entry in manifest.textures.values {
    let name = (entry.file as NSString).deletingPathExtension
    precondition(index.sizes[name] != nil, "Missing texture recipe: " + name)
}
// Dimensions alone missed a 72pt/96px mismatch: verify that the border reaches
// the actual recipe canvas instead of being centered at 75% with an 8px inset.
let panel = PocketDrawnArtwork.image(named: "MenuChrome/Panel", root: root, index: index)!
let panelBytes = panel.dataProvider!.data!
let panelPixels = CFDataGetBytePtr(panelBytes)!
precondition(panelPixels[(panel.height / 2) * panel.bytesPerRow + 3] > 200, "Original panel artwork was shrunk inside its recipe canvas")
if CommandLine.arguments.count > 1 {
 let names = ["JoystickPad", "JoystickKnob", "AttackAimUse", "PhonePurpleCircle", "PhonePressedCircle", "PhoneJumpGlyph", "Heal", "Mana", "Buff", "QuickPotions"]
 let context = CGContext(data: nil, width: names.count * 106, height: 128, bitsPerComponent: 8, bytesPerRow: names.count * 106 * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
 for (i,name) in names.enumerated() {
  let image = PocketDrawnArtwork.image(named: "MobileControls/" + name, root: root, index: index)!
  context.draw(image, in: CGRect(x: i * 106, y: 12, width: 104, height: 104))
 }
 let target = CGImageDestinationCreateWithURL(URL(fileURLWithPath: CommandLine.arguments[1]) as CFURL, UTType.png.identifier as CFString, 1, nil)!
 CGImageDestinationAddImage(target, context.makeImage()!, nil); precondition(CGImageDestinationFinalize(target))
}
print("PASS: all 338 native drawings render at source dimensions; all 78 texture entries have recipe artwork")
