import Foundation
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers
let root = URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
let artRoot = root.appendingPathComponent("Assets/PocketDrawings")
let fontRoot = root.appendingPathComponent(CommandLine.arguments.contains("--compressed") ? ".artifacts/native-gameplay-fonts" : ".artifacts/gameplay-fonts")
let assets = try PocketGameplayAssets(fontRoot: fontRoot, artworkRoot: artRoot) { name in
    throw PocketGameplayRenderError.missingTexture(name)
}
let renderer = try assets.makeRenderer()
let width = 2400, height = 1080
let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGBitmapInfo.byteOrder32Big.rawValue | CGImageAlphaInfo.premultipliedLast.rawValue)!
let mode = CommandLine.arguments.contains("--editor") ? "editor" : CommandLine.arguments.contains("--settings") ? "settings" : "pause"
let commands: [PocketGameplayCommand]
if mode == "editor" {
    let strings = try JSONDecoder().decode([String: String].self, from: Data(contentsOf: root.appendingPathComponent("Assets/PocketGameplayStrings/en-US.json")))
    var state = PocketTouchEditorPresentation(); state.presetName = "Default layout"; state.presets = (1...4).map { "Custom \($0)" }
    commands = PocketTouchEditorScene.draw(layout: .init(width: width, height: height, editingCustom: false), state: state, strings: strings, preview: [], actionIcon: { _, _ in [] }).commands
} else if mode == "settings" {
    commands = PocketSettingsScene.draw(layout: .init(width: width, height: height, settings: true), width: width, height: height, category: 3, items: [PocketSetting(id: "Music", label: "Music", kind: .slider, value: 0.8, min: 0, max: 1, display: "80%", choices: [], available: true), PocketSetting(id: "Sound", label: "Sound", kind: .slider, value: 0.7, min: 0, max: 1, display: "70%", choices: [], available: true), PocketSetting(id: "Ambient", label: "Ambient", kind: .slider, value: 0.6, min: 0, max: 1, display: "60%", choices: [], available: true)], scroll: 0, dropdown: nil, strings: .init(heading: "Audio", back: "Back", savedWhenYouReturn: "Saved when you return", off: "Off", on: "On"))
} else {
    commands = PocketPauseScene.draw(width: width, height: height, canInvite: false, journey: false, labels: [.resume: "Resume", .controls: "Game controls", .settings: "Settings", .achievements: "Achievements", .bestiary: "Bestiary", .saveExit: "Save & exit"])
}
try renderer.render(commands, width: width, height: height, in: context)
let output = root.appendingPathComponent(".artifacts/launcher-validation/source-\(mode)-native.png")
let writer = CGImageDestinationCreateWithURL(output as CFURL, UTType.png.identifier as CFString, 1, nil)!
CGImageDestinationAddImage(writer, context.makeImage()!, nil); precondition(CGImageDestinationFinalize(writer))
print("Rendered original \(mode) draw commands with original bitmap fonts: \(output.path)")
