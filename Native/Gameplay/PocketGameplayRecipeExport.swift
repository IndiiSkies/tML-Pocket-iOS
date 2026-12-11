import Foundation
import CoreGraphics

// Original UI materials shared with the game-side item renderer. Their bytes
// come from the same Core Graphics recipes as
// the native UI; no screen capture, GPU readback or synthesized portrait is used.
enum PocketGameplayRecipeExport {
    static func prepare(artworkRoot: URL, bridgeRoot: URL) throws {
        let index = try JSONDecoder().decode(PocketDrawnArtwork.Index.self, from: Data(contentsOf: artworkRoot.appendingPathComponent("index.json")))
        let manifest = artworkRoot.appendingPathComponent("AndroidMobileControls.json")
        if FileManager.default.fileExists(atPath:manifest.path) { try Data(contentsOf:manifest).write(to:bridgeRoot.appendingPathComponent("ui-control-textures.json"),options:.atomic) }
        let marker = bridgeRoot.appendingPathComponent("ui-art/version")
        let revision = "f21114e6cfa11675da9bc08a52a02c5839c9bc219be9642ba918a4c44c48c5d2-rgba-v1"
        if (try? String(contentsOf:marker,encoding:.utf8)) == revision { return }
        for name in index.sizes.keys.sorted() {
            guard let image = PocketDrawnArtwork.image(named: name, root: artworkRoot, index: index), image.bitsPerComponent == 8, image.bitsPerPixel == 32, image.bytesPerRow == image.width * 4,
                  let bytes = image.dataProvider?.data else { throw PocketGameplayRenderError.corruptTexture(name) }
            var data = Data()
            for word in [UInt32(1), UInt32(image.width), UInt32(image.height)] {
                data.append(UInt8(truncatingIfNeeded: word)); data.append(UInt8(truncatingIfNeeded: word >> 8)); data.append(UInt8(truncatingIfNeeded: word >> 16)); data.append(UInt8(truncatingIfNeeded: word >> 24))
            }
            data.append(bytes as Data)
            let file = bridgeRoot.appendingPathComponent("ui-art/" + name + ".rawimg")
            try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: file, options: .atomic)
        }
        try Data(revision.utf8).write(to:marker,options:.atomic)
    }
}
struct PocketSelectionPortrait: Codable, Equatable {
    let id: String; let card: PocketPixelRect; let picture: PocketPixelRect; let selected: Bool
}
struct PocketSelectionPortraitLayout: Codable, Equatable {
    let session: String; let selectionId: String; let revision: Int64
    let width: Int; let height: Int; let scale: Float; let clip: PocketPixelRect; let portraits: [PocketSelectionPortrait]
}
