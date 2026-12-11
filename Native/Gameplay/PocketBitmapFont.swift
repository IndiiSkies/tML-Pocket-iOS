import Foundation

// Compact, memory-mapped export of the game's DynamicSpriteFont pages/metrics.
// This never substitutes UIFont or changes the game's font-loading path.
struct PocketBitmapGlyph: Equatable {
    let page: Int; let glyph: PocketPixelRect; let padding: PocketPixelRect
    let left: Float; let width: Float; let right: Float
}
struct PocketTextSize: Codable, Equatable {let x: Float; let y: Float}
struct PocketGlyphQuad: Equatable {
    let glyph: PocketBitmapGlyph; let x: Float; let y: Float; let scale: Float
}
struct PocketBitmapFont {
    private let data: Data
    let spacing: Float; let lineSpacing: Int; let fallback: UInt16; let pages: Int; let count: Int
    init(data: Data) throws {
        guard data.count >= 20 else { throw CocoaError(.fileReadCorruptFile) }
        func u16(_ p: Int) -> UInt16 { UInt16(data[p]) | UInt16(data[p + 1]) << 8 }
        func u32(_ p: Int) -> UInt32 { UInt32(u16(p)) | UInt32(u16(p + 2)) << 16 }
        guard u32(0) == 0x31464250 else { throw CocoaError(.fileReadCorruptFile) }
        let n = Int(u32(16)), p = Int(u16(14)), lines = Int(u32(8))
        let space = Float(bitPattern: u32(4))
        guard n > 0, n <= 65536, p > 0, p <= 1024, lines > 0, lines <= 4096,
              space.isFinite, data.count == 20 + n * 32 else { throw CocoaError(.fileReadCorruptFile) }
        var previous = -1
        for i in 0..<n {
            let start = 20 + i * 32, code = Int(u16(start))
            guard code > previous, Int(u16(start + 2)) < p else { throw CocoaError(.fileReadCorruptFile) }
            for offset in [20, 24, 28] {
                guard Float(bitPattern: u32(start + offset)).isFinite else { throw CocoaError(.fileReadCorruptFile) }
            }
            previous = code
        }
        self.data = data; spacing = space; lineSpacing = lines; fallback = u16(12); pages = p; count = n
    }
    private func u16(_ p: Int) -> UInt16 { UInt16(data[p]) | UInt16(data[p + 1]) << 8 }
    private func s16(_ p: Int) -> Int { Int(Int16(bitPattern: u16(p))) }
    private func f32(_ p: Int) -> Float { Float(bitPattern: UInt32(u16(p)) | UInt32(u16(p + 2)) << 16) }
    func glyph(_ code: UInt16, useFallback: Bool = true) -> PocketBitmapGlyph? {
        var low = 0, high = count - 1
        while low <= high {
            let middle = (low + high) / 2, start = 20 + middle * 32, candidate = u16(start)
            if candidate < code { low = middle + 1 }
            else if candidate > code { high = middle - 1 }
            else {
                return .init(page: Int(u16(start + 2)),
                    glyph: .init(x: s16(start + 4), y: s16(start + 6), width: s16(start + 8), height: s16(start + 10)),
                    padding: .init(x: s16(start + 12), y: s16(start + 14), width: s16(start + 16), height: s16(start + 18)),
                    left: f32(start + 20), width: f32(start + 24), right: f32(start + 28))
            }
        }
        return useFallback && code != fallback ? glyph(fallback, useFallback: false) : nil
    }
    // ReLogic DynamicSpriteFont.MeasureString uses UTF-16 code units, including
    // fallback for each unsupported surrogate; do not iterate Swift graphemes.
    func measure(_ text: String) -> PocketTextSize {
        if text.isEmpty { return .init(x: 0, y: 0) }
        var x: Float = 0, y = Float(lineSpacing), widest: Float = 0, lines = 0, previousRight: Float = 0, first = true
        for code in text.utf16 {
            if code == 13 { continue }
            if code == 10 {
                widest = max(x + max(previousRight, 0), widest)
                previousRight = 0; x = 0; y = Float(lineSpacing); first = true; lines += 1
                continue
            }
            guard let g = glyph(code) else { continue }
            let left = first ? max(g.left, 0) : g.left
            if !first { x += spacing + previousRight }
            x += left + g.width
            previousRight = g.right; y = max(y, Float(g.padding.height)); first = false
        }
        x += max(previousRight, 0); y += Float(lines * lineSpacing)
        return .init(x: max(x, widest), y: y)
    }
    func quads(_ text: String, x originX: Float, y originY: Float, scale: Float) -> [PocketGlyphQuad] {
        var x = originX, y = originY, first = true
        var quads: [PocketGlyphQuad] = []
        for code in text.utf16 {
            if code == 13 { continue }
            if code == 10 { x = originX; y += Float(lineSpacing) * scale; first = true; continue }
            guard let g = glyph(code) else { continue }
            let left = first ? max(g.left, 0) : g.left
            if !first { x += spacing * scale }
            x += left * scale
            quads.append(.init(glyph: g, x: x + Float(g.padding.x) * scale, y: y + Float(g.padding.y) * scale, scale: scale))
            x += (g.width + g.right) * scale; first = false
        }
        return quads
    }
    func label(_ text: String, in rect: PocketPixelRect, size: Float, layoutScale: Float, center: Bool = true, display: Bool = false, fontScale: Float = 1.18, style: PocketLabelStyle = .selection, right: Bool = false) -> [PocketGlyphQuad] {
        let adjusted: Float
        if style != .selection {
            let scaled = size * fontScale
            let faceScaled = display ? scaled * 0.4 : scaled
            adjusted = style == .editor ? faceScaled * 1.45 : faceScaled
        } else { adjusted = (display ? size * 0.4 : size) * fontScale }
        let measured = measure(text)
        let scale = min(adjusted * layoutScale, (Float(rect.width) - (style != .selection ? 10 : 6) * layoutScale) / max(1, measured.x))
        var top = Int.max, bottom = Int.min, lineTop = 0
        for code in text.utf16 {
            if style != .selection && code == 10 { lineTop += lineSpacing; continue }
            if Self.isWhitespace(code) { continue }
            if let g = glyph(code, useFallback: false) {
                top = min(top, lineTop + g.padding.y); bottom = max(bottom, lineTop + g.padding.y + g.glyph.height)
            }
        }
        let middle = top == Int.max ? (style != .selection ? measured.y : Float(lineSpacing)) / 2 : Float(top + bottom) / 2
        var x = right ? Float(rect.right) - measured.x * scale : center ? Float(rect.centerX) - measured.x * scale / 2 : Float(rect.x)
        var y = Float(rect.centerY) - middle * scale
        if style != .selection { x = x.rounded(.toNearestOrEven); y = y.rounded(.toNearestOrEven) }
        return quads(text, x: x, y: y, scale: scale)
    }
    private static func isWhitespace(_ c: UInt16) -> Bool {
        (9...13).contains(c) || [32,133,160,5760,8232,8233,8239,8287,12288].contains(c) || (8192...8202).contains(c)
    }
}
