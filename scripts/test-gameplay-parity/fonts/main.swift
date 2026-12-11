import Foundation
struct Fixture: Decodable { let name: String; let text: String; let x: Float; let y: Float }
let fixtures = try JSONDecoder().decode([Fixture].self, from: Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[1])))
var fonts: [String: PocketBitmapFont] = [:]
for fixture in fixtures {
    if fonts[fixture.name] == nil {
        let path = URL(fileURLWithPath: CommandLine.arguments[2]).appendingPathComponent(fixture.name + "/font.index")
        fonts[fixture.name] = try PocketBitmapFont(data: Data(contentsOf: path, options: .mappedIfSafe))
    }
    let actual = fonts[fixture.name]!.measure(fixture.text)
    precondition(actual.x.bitPattern == fixture.x.bitPattern && actual.y.bitPattern == fixture.y.bitPattern, "Original ReLogic font measurement differs for \(fixture.name) \(fixture.text.debugDescription): \(actual) vs \(fixture.x),\(fixture.y)")
}
print("PASS: \(fixtures.count) native bitmap-font measurements match original ReLogic, including CJK, spacing, newlines and fallback")
