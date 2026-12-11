import Foundation
import CoreGraphics
let manifest = try JSONDecoder().decode(PocketTextureManifest.self, from: Data(contentsOf: URL(fileURLWithPath: "Assets/AndroidMobileControls/manifest.json")))
precondition(manifest.formatVersion == 1 && manifest.textures.count == 78)
for (alias, id) in manifest.mappings { precondition(manifest.entry(named: alias)?.file == manifest.textures[id]?.file) }
let entry = PocketTextureManifest.Entry(file: "test.png", source: [10, 20, 40, 20], offset: [0.1, -0.2], scale: 0.5)
precondition(entry.drawingRect(center: CGPoint(x: 100, y: 100), size: 80, imageSize: CGSize(width: 100, height: 100)) == CGRect(x: 88, y: 74, width: 40, height: 20))
precondition(entry.drawingRect(center: .zero, size: 80, imageSize: CGSize(width: 20, height: 20)) == nil)
print("PASS: all 78 Android texture entries, aliases, exact crop/offset/scale geometry and invalid crop rejection")

let rgba = Data([1,0,0,0, 1,0,0,0, 1,0,0,0, 128,64,0,128])
let raw = PocketRawImage(data: rgba)!
precondition(raw.width == 1 && raw.height == 1 && Array(raw.pixels) == [128,64,0,128])
precondition(PocketRawImage(data: Data(rgba.dropLast())) == nil)
precondition(PocketRawImage(data: Data(repeating: 0, count: 12)) == nil)
print("PASS: premultiplied rawimg bytes preserved and malformed/truncated images rejected")
precondition(potionRadialSelect(0, -8, 10) == 1)
precondition(potionRadialSelect(8, 0, 10) == 2)
precondition(potionRadialSelect(0, 8, 10) == 3)
precondition(potionRadialSelect(-8, 0, 10) == 0)
precondition(potionRadialSelect(0, -7.9, 10) == 0)
precondition(potionRadialSelect(.nan, 0, 10) == 0)
print("PASS: native potion radial dead zone, cardinal selection and cancellation")
