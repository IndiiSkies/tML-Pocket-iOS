import Foundation

struct PocketRawImage {
    let width: Int
    let height: Int
    let pixels: Data
    init?(data: Data) {
        guard data.count >= 12 else { return nil }
        func word(_ offset: Int) -> Int {
            Int(data[offset]) | Int(data[offset + 1]) << 8 | Int(data[offset + 2]) << 16 | Int(data[offset + 3]) << 24
        }
        let width = word(4), height = word(8)
        guard word(0) == 1, width > 0, height > 0, width <= 4096, height <= 4096,
              data.count == 12 + width * height * 4 else { return nil }
        self.width = width; self.height = height; pixels = Data(data.dropFirst(12))
    }
}
