import SwiftUI
import UIKit

public typealias PocketPanelCallback = @convention(c) (UnsafePointer<CChar>?, UnsafeMutableRawPointer?) -> Int32

struct PocketEditorControl: Codable, Identifiable, Equatable {
    var Id: String
    var Label: String
    var Binding: String
    var Action: String
    var ShowWhenInventory: Bool
    var X: Double
    var Y: Double
    var Hidden: Bool
    var Custom: Bool
    var UseArtwork: Bool
    var Width: Double
    var Height: Double
    var Shape: String
    var Opacity: Double
    var Background: String
    var Foreground: String
    var id: String { Id }
}
struct PocketEditorAction: Codable, Identifiable {
    let Id: String; let Label: String; let Binding: String; let Artwork: String; let Supported: Bool; let Detail: String
    var id: String { Id }
}
struct PocketEditorPayload: Codable {
    let Controls: [PocketEditorControl]
    let Simple: [PocketEditorControl]
    let Advanced: [PocketEditorControl]
    let Actions: [PocketEditorAction]
    let Presets: [[PocketEditorControl]]
    let ActivePreset: Int
}
struct PocketEditorDocument: Codable {
    let Presets: [[PocketEditorControl]]
    let ActivePreset: Int
}

@MainActor
final class PocketPanelEvents: ObservableObject {
    var callback: PocketPanelCallback?
    var context: UnsafeMutableRawPointer?
    func send(_ value: String) -> Bool { value.withCString { callback?($0, context) == 1 } }
}

@MainActor
final class PocketEditorModel: ObservableObject {
    let payload: PocketEditorPayload
    let events: PocketPanelEvents
    @Published var controls: [PocketEditorControl]
    @Published var selection: String?
    @Published var mode = "Custom 1"
    @Published var presets: [[PocketEditorControl]]
    @Published var activePreset: Int
    @Published var browser: String?
    @Published var properties = false
    @Published var error = ""
    @Published var moving = true
    @Published var showHUD = false
    @Published var undo: [[PocketEditorControl]] = []
    @Published var redo: [[PocketEditorControl]] = []
    private var gesturing = false
    init(payload: PocketEditorPayload, events: PocketPanelEvents) {
        self.payload = payload; self.events = events
        presets = payload.Presets.count == 4 ? payload.Presets : [payload.Controls, payload.Advanced, payload.Advanced, payload.Advanced]
        activePreset = min(4, max(1, payload.ActivePreset))
        controls = presets[activePreset - 1]
        mode = "Custom \(activePreset)"
    }
    var selected: PocketEditorControl? { controls.first { $0.Id == selection } }
    func checkpoint() { undo.append(controls); if undo.count > 80 { undo.removeFirst() }; redo.removeAll() }
    func begin() { if !gesturing { checkpoint(); gesturing = true } }
    func end() { gesturing = false }
    func change(_ edit: (inout PocketEditorControl) -> Void, history: Bool = true) {
        guard let index = controls.firstIndex(where: { $0.Id == selection }) else { return }
        if history { checkpoint() }; edit(&controls[index])
    }
    func preset(_ name: String) {
        guard name == "Simple" || name == "Advanced" else { return }
        if mode.hasPrefix("Custom") { presets[activePreset - 1] = controls }
        checkpoint(); mode = name; selection = nil; properties = false; browser = nil
        controls = name == "Simple" ? payload.Simple : payload.Advanced
    }
    func selectCustom(_ index: Int) {
        guard (1...4).contains(index) else { return }
        if mode.hasPrefix("Custom") { presets[activePreset - 1] = controls }
        checkpoint(); activePreset = index; controls = presets[index - 1]
        mode = "Custom \(index)"; selection = nil; properties = false; browser = nil
    }
    func copyTemplate(to index: Int) {
        guard (1...4).contains(index), mode == "Simple" || mode == "Advanced" else { return }
        checkpoint(); presets[index - 1] = controls; activePreset = index
        controls = presets[index - 1]; mode = "Custom \(index)"
        selection = nil; properties = false; browser = nil
    }
    var canApply: Bool { mode.hasPrefix("Custom") }
    func reset() {
        checkpoint()
        controls = mode == "Simple" ? payload.Simple : payload.Advanced
        if mode.hasPrefix("Custom") { controls = payload.Advanced }
        selection = nil
    }
    func undoEdit() { guard let last = undo.popLast() else { return }; redo.append(controls); controls = last; selection = nil }
    func redoEdit() { guard let last = redo.popLast() else { return }; undo.append(controls); controls = last; selection = nil }
    func visualID(_ control: PocketEditorControl) -> String {
        payload.Actions.first(where: { $0.Id == control.Action })?.Artwork ?? control.Id
    }
    func choose(_ action: PocketEditorAction) {
        guard action.Supported else { return }
        if let selected, ["Move stick", "Aim stick"].contains(selected.Id) { return }
        if selected == nil { add() }
        change { $0.Action = action.Id; $0.Binding = action.Binding; $0.Label = action.Label }
        browser = nil
    }
    func add() {
        checkpoint()
        var control = payload.Advanced.first(where: { $0.Id == "Jump" })!
        control.Id = "custom:" + UUID().uuidString; control.Label = "Unbound"; control.Binding = ""; control.Action = "Unbound"
        control.Custom = true; control.Hidden = false; control.X = 0.5; control.Y = 0.5; control.ShowWhenInventory = false
        controls.append(control); selection = control.Id
    }
    func duplicate() {
        guard var control = selected else { return }
        checkpoint()
        if control.Action.isEmpty { control.Action = payload.Actions.first(where: { $0.Artwork == control.Id })?.Id ?? "" }
        control.Id = "custom:" + UUID().uuidString; control.Custom = true
        control.X = min(1, control.X + 0.05); control.Y = min(1, control.Y + 0.05)
        controls.append(control); selection = control.Id
    }
    func save() {
        guard canApply else { return }
        do {
            presets[activePreset - 1] = controls
            let document = PocketEditorDocument(Presets: presets, ActivePreset: activePreset)
            let json = try JSONEncoder().encode(document)
            if !events.send("save|" + String(decoding: json, as: UTF8.self)) { error = "Could not save. Check key names and try again." }
        } catch { self.error = error.localizedDescription }
    }
}

@MainActor
private struct PocketRecipeImage: View {
    let name: String
    var frame = false
    var body: some View {
        if let image = PocketTexturePack.shared.recipeImage(named: name) {
            if frame {
                Image(decorative: image, scale: 1).resizable(capInsets: EdgeInsets(top: 8, leading: 8, bottom: 8, trailing: 8), resizingMode: .stretch).interpolation(.none)
            } else { Image(decorative: image, scale: 1).resizable().interpolation(.none).scaledToFit() }
        }
    }
}

private struct PocketPanelStyle: ViewModifier {
    func body(content: Content) -> some View {
        content.padding(10)
            .background(PocketRecipeImage(name: "MenuChrome/Panel", frame: true))
            .shadow(color: .black.opacity(0.3), radius: 2, y: 2)
    }
}
private struct PocketMenuButton: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.padding(.horizontal, 7).padding(.vertical, 4).frame(minHeight: 26)
            .background(PocketRecipeImage(name: configuration.isPressed ? "MenuChrome/SelectionSelected" : "MenuChrome/PauseButton", frame: true))
    }
}

private struct PocketFieldStyle: ViewModifier {
    func body(content: Content) -> some View {
        content.textFieldStyle(.plain).foregroundColor(.white).padding(8)
            .background(Color(red: 0.10, green: 0.14, blue: 0.25))
            .overlay(RoundedRectangle(cornerRadius: 2).stroke(.black.opacity(0.7), lineWidth: 2))
    }
}
private struct PocketBinaryToggle: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View {
        HStack {
            configuration.label
            Spacer(minLength: 6)
            HStack(spacing: 2) {
                Button("Off") { configuration.isOn = false }.foregroundColor(configuration.isOn ? .white.opacity(0.6) : .orange)
                Button("On") { configuration.isOn = true }.foregroundColor(configuration.isOn ? .green : .white.opacity(0.6))
            }.font(.system(size: 11))
        }
    }
}

private struct PocketActionIcon: UIViewRepresentable {
    let id: String
    let label: String
    func makeUIView(context: Context) -> PocketControlSkin { PocketControlSkin(frame: .zero) }
    func updateUIView(_ view: PocketControlSkin, context: Context) { view.controlID = id; view.label = label; view.setNeedsDisplay() }
}

private final class PocketEditorFaceView: UIView {
    var control: PocketEditorControl?
    var visualID = ""
    override func layoutSubviews() {
        super.layoutSubviews()
        guard let control else { return }
        if control.UseArtwork {
            backgroundColor = .clear; layer.borderWidth = 0; layer.cornerRadius = 0
            let skin: PocketControlSkin
            if let found = viewWithTag(PocketControlSkin.viewTag) as? PocketControlSkin { skin = found }
            else { skin = PocketControlSkin(frame: bounds); addSubview(skin) }
            skin.frame = bounds; skin.controlID = visualID; skin.label = control.Label; skin.setNeedsDisplay()
        } else {
            viewWithTag(PocketControlSkin.viewTag)?.removeFromSuperview()
            backgroundColor = UIColor(hex: control.Background).withAlphaComponent(control.Opacity)
            layer.borderColor = UIColor.white.withAlphaComponent(0.5).cgColor; layer.borderWidth = 1.5
            layer.cornerRadius = control.Shape == "RECTANGLE" ? 8 : min(bounds.width, bounds.height) / 2
        }
    }
}
private struct PocketEditorFace: UIViewRepresentable {
    let control: PocketEditorControl
    let visualID: String
    func makeUIView(context: Context) -> PocketEditorFaceView { let view = PocketEditorFaceView(); view.isUserInteractionEnabled = false; return view }
    func updateUIView(_ view: PocketEditorFaceView, context: Context) { view.control = control; view.visualID = visualID; view.setNeedsLayout() }
}
private extension UIColor {
    convenience init(hex: String) {
        let rgb = UInt32(hex, radix: 16) ?? 0xFFFFFF
        self.init(red: CGFloat((rgb >> 16) & 255) / 255, green: CGFloat((rgb >> 8) & 255) / 255, blue: CGFloat(rgb & 255) / 255, alpha: 1)
    }
}

struct PocketNativeEditor: View {
    @Environment(\.launcherText) private var launcherText
    @StateObject var model: PocketEditorModel
    @State private var origins: [String: CGPoint] = [:]
    @State private var inspector = true
    @State private var restore = false
    private let font = Font.custom("ChalkboardSE-Regular", size: 12)
    var body: some View {
        GeometryReader { geo in
            let inset = geo.safeAreaInsets
            let area = CGRect(x: inset.leading, y: inset.top, width: geo.size.width - inset.leading - inset.trailing, height: geo.size.height - inset.top - inset.bottom)
            ZStack(alignment: .top) {
                (model.showHUD ? Color.clear : Color(red: 0.035, green: 0.05, blue: 0.1).opacity(0.82))
                    .contentShape(Rectangle()).onTapGesture { model.selection = nil; inspector = false }
                ForEach(model.controls.filter { !$0.Hidden }) { control in
                    let size = controlSize(control, area: area)
                    let center = CGPoint(x: area.minX + size.width / 2 + control.X * max(0, area.width - size.width), y: area.minY + size.height / 2 + control.Y * max(0, area.height - size.height))
                    PocketEditorFace(control: control, visualID: model.visualID(control))
                        .overlay { if !control.UseArtwork { Text(control.Label).font(.system(size: 10)).foregroundColor(.white).minimumScaleFactor(0.5) } }
                        .frame(width: size.width, height: size.height)
                        .overlay { if model.selection == control.Id { RoundedRectangle(cornerRadius: 4).stroke(.yellow, style: StrokeStyle(lineWidth: 2, dash: [4, 3])).padding(-3) } }
                        .contentShape(Rectangle())
                        .onTapGesture { model.selection = control.Id; inspector = true }
                        .gesture(DragGesture(minimumDistance: 3).onChanged { value in
                            guard model.moving else { return }
                            if origins[control.Id] == nil { model.begin(); origins[control.Id] = center }
                            model.selection = control.Id
                            let origin = origins[control.Id]!
                            model.change({ item in
                                item.X = min(1, max(0, (origin.x + value.translation.width - area.minX - size.width / 2) / max(1, area.width - size.width)))
                                item.Y = min(1, max(0, (origin.y + value.translation.height - area.minY - size.height / 2) / max(1, area.height - size.height)))
                            }, history: false)
                        }.onEnded { _ in origins[control.Id] = nil; model.end(); inspector = true })
                        .position(center)
                        .accessibilityElement(children: .ignore)
                        .accessibilityLabel(control.Label + " control")
                        .accessibilityAddTraits(.isButton)
                        .accessibilityAction { model.selection = control.Id; inspector = true }
                }
                VStack(spacing: 8) {
                    toolbar.frame(maxWidth: 400)
                    if let selected = model.selected, inspector { HStack { selectionPanel(selected).frame(maxWidth: 280); Spacer(minLength: 0) } }
                    if !model.error.isEmpty { Text(model.error).foregroundColor(.yellow).modifier(PocketPanelStyle()) }
                    Spacer(minLength: 0)
                }.padding(.top, inset.top + 8).padding(.horizontal, max(12, inset.leading))
                if model.browser != nil { actionBrowser.frame(width: min(430, max(280, geo.size.width - 80)), height: min(350, max(250, geo.size.height - 40))).frame(maxHeight: .infinity) }
                if model.properties, let selected = model.selected { properties(selected).frame(width: min(360, geo.size.width - 40), height: min(350, geo.size.height - 30)).frame(maxHeight: .infinity) }
                if restore { restorePanel.frame(width: min(380, geo.size.width - 40), height: min(300, geo.size.height - 30)).frame(maxHeight: .infinity) }
            }
        }
        .font(font).foregroundColor(.white).buttonStyle(PocketMenuButton()).toggleStyle(PocketBinaryToggle()).tint(Color(red: 0.8, green: 0.82, blue: 0.9))
        .ignoresSafeArea(.keyboard).preferredColorScheme(.dark)
    }
    private func controlSize(_ control: PocketEditorControl, area: CGRect) -> CGSize {
        let unit = min(area.width, area.height)
        return CGSize(width: min(300, max(32, control.Width * unit)), height: min(300, max(32, control.Height * unit)))
    }
    private var toolbar: some View {
        VStack(spacing: 7) {
            HStack(spacing: 5) {
                ForEach(["Simple", "Advanced"], id: \.self) { name in
                    Button { model.preset(name) } label: { Text(name).foregroundColor(model.mode == name ? .yellow : .white).frame(maxWidth: .infinity) }
                }
            }
            HStack(spacing: 4) {
                ForEach(1...4, id: \.self) { index in
                    Button { model.selectCustom(index) } label: {
                        Text("Custom \(index)").font(.system(size: 11, weight: .semibold))
                            .foregroundColor(model.mode == "Custom \(index)" ? .yellow : .white).frame(maxWidth: .infinity)
                    }
                }
            }
            HStack(spacing: 5) {
                Text(launcherText("Default layout")).frame(maxWidth: .infinity)
                Button { model.undoEdit() } label: { Image(systemName: "arrow.uturn.backward") }.disabled(model.undo.isEmpty).accessibilityLabel(launcherText("Undo layout change"))
                Button { model.redoEdit() } label: { Image(systemName: "arrow.uturn.forward") }.disabled(model.redo.isEmpty).accessibilityLabel(launcherText("Redo layout change"))
            }
            HStack(spacing: 5) {
                Button(launcherText("Discard")) { _ = model.events.send("cancel") }
                Button(launcherText("Defaults")) { model.reset() }
                Menu {
                    ForEach(1...4, id: \.self) { index in
                        Button("Custom \\(index)") { model.copyTemplate(to: index) }
                    }
                } label: { Text(launcherText("Copy to Custom…")) }
                    .disabled(model.mode != "Simple" && model.mode != "Advanced")
                Button(launcherText("Apply")) { model.save() }.foregroundColor(.green).disabled(!model.canApply)
                Button { model.moving.toggle() } label: { Label(model.moving ? "Move" : "Select", systemImage: "arrow.up.and.down.and.arrow.left.and.right") }
            }
            HStack(spacing: 5) {
                Button(launcherText("+ Button")) { model.add(); inspector = true; model.browser = "Basic actions" }
                Button(launcherText("Restore")) { restore = true }
                Button(model.showHUD ? "Dim background" : "Background") { model.showHUD.toggle() }
                Button(launcherText("Interface editor [not implemented]")) { }.disabled(true).font(.system(size: 9))
            }
            Text(launcherText("Drag to move • Tap to select • Changes stay private until Apply")).font(.system(size: 11)).foregroundColor(.white.opacity(0.75))
        }.modifier(PocketPanelStyle())
    }
    private func selectionPanel(_ selected: PocketEditorControl) -> some View {
        VStack(spacing: 6) {
            HStack { Text(selected.Label); Spacer(); Button { inspector = false } label: { Image(systemName: "xmark") } }
            HStack {
                Text(launcherText("Size"))
                Slider(value: number(\.Width, fallback: 0.1, paired: true), in: 0.04...0.45, onEditingChanged: { if $0 { model.begin() } else { model.end() } })
            }
            Toggle(launcherText("Show when inventory is open"), isOn: boolean(\.ShowWhenInventory)).font(.system(size: 12))
            if !["Move stick", "Aim stick"].contains(selected.Id) { Button { model.browser = "Basic actions" } label: { HStack { Text(launcherText("Choose action")); Spacer(); Text(selected.Binding.isEmpty ? selected.Action.isEmpty ? "Unbound" : selected.Action : selected.Binding); Image(systemName: "chevron.right") } } }
            HStack {
                Button(launcherText("Delete control")) { model.change { $0.Hidden = true }; model.selection = nil }
                Button(launcherText("Duplicate")) { model.duplicate() }.disabled(!selected.Custom && ["Move stick", "Aim stick"].contains(selected.Id))
                Button(launcherText("More properties")) { model.properties = true }
            }.font(.system(size: 11))
        }.modifier(PocketPanelStyle())
    }
    private var actionBrowser: some View {
        VStack(spacing: 8) {
            Text(launcherText("Choose action")).font(.custom("ChalkboardSE-Regular", size: 18))
            HStack { ForEach(["Basic actions", "Mod keybinds", "Full keyboard"], id: \.self) { tab in Button(tab) { model.browser = tab }.foregroundColor(model.browser == tab ? .yellow : .white) } }
            ScrollView {
                if model.browser == "Basic actions" {
                    LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 5), count: 3), spacing: 5) {
                        ForEach(model.payload.Actions) { action in
                            Button { model.choose(action) } label: {
                                HStack(spacing: 4) {
                                    PocketActionIcon(id: action.Artwork, label: action.Label).frame(width: 22, height: 22).opacity(action.Supported ? 1 : 0.4)
                                    Text(action.Label + (action.Supported ? "" : "\n[not implemented]")).font(.system(size: 11)).frame(maxWidth: .infinity, alignment: .leading)
                                }
                            }.disabled(!action.Supported).help(action.Detail)
                        }
                    }
                } else if model.browser == "Mod keybinds" {
                    VStack(spacing: 16) {
                        Text(launcherText("Mod keybind registry [not implemented]"))
                        Text(launcherText("If a mod already has a key assigned in the game, choose that key under Full keyboard.")).font(.system(size: 13)).foregroundColor(.white.opacity(0.75))
                    }.padding()
                } else {
                    LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 5), count: 6), spacing: 5) {
                        ForEach(keyboardKeys, id: \.self) { key in
                            Button(key) { model.change { $0.Action = ""; $0.Binding = key; $0.Label = key }; model.browser = nil }.font(.system(size: 11))
                        }
                    }
                }
            }
            HStack { Button(launcherText("Back")) { model.browser = nil }; Spacer(); Text(launcherText("Radial menu / extra joystick / touchpad [not implemented]")).font(.system(size: 10)).foregroundColor(.white.opacity(0.65)) }
        }.modifier(PocketPanelStyle())
    }
    private var keyboardKeys: [String] {
        var keys = Array("ABCDEFGHIJKLMNOPQRSTUVWXYZ").map { String($0) }
        keys += (0...9).map { String($0) }
        keys += (1...12).map { "F\($0)" }
        keys += ["Space", "Escape", "Return", "Tab", "Backspace", "Left Shift", "Left Ctrl", "Left Alt", "Up", "Down", "Left", "Right", "Mouse Left", "Mouse Right", "Mouse Middle", "=", "-"]
        return keys
    }
    private func properties(_ selected: PocketEditorControl) -> some View {
        VStack(spacing: 8) {
            HStack { Text(launcherText("More properties")).font(.custom("ChalkboardSE-Regular", size: 18)); Spacer(); Button(launcherText("Back")) { model.properties = false } }
            ScrollView {
                VStack(alignment: .leading, spacing: 10) {
                    TextField(launcherText("Label"), text: text(\.Label)).modifier(PocketFieldStyle()).accessibilityLabel(launcherText("Control label"))
                    if !["Move stick", "Aim stick"].contains(selected.Id) { TextField(launcherText("Key or chord (Ctrl+R)"), text: text(\.Binding)).modifier(PocketFieldStyle()).autocorrectionDisabled().textInputAutocapitalization(.never).accessibilityLabel(launcherText("Control key binding")) }
                    Toggle(launcherText("Pocket skin"), isOn: boolean(\.UseArtwork))
                    Text(launcherText("Width")); Slider(value: number(\.Width, fallback: 0.1), in: 0.04...0.6, onEditingChanged: gesture)
                    Text(launcherText("Height")); Slider(value: number(\.Height, fallback: 0.1), in: 0.04...0.6, onEditingChanged: gesture)
                    if !selected.UseArtwork {
                        Picker(launcherText("Shape"), selection: text(\.Shape)) { Text(launcherText("Circle")).tag("CIRCLE"); Text(launcherText("Rectangle")).tag("RECTANGLE") }.pickerStyle(.segmented)
                        Text(launcherText("Background opacity")); Slider(value: number(\.Opacity, fallback: 0.35), in: 0.05...1, onEditingChanged: gesture)
                        TextField(launcherText("Background hex RGB"), text: text(\.Background)).modifier(PocketFieldStyle()).autocorrectionDisabled().accessibilityLabel(launcherText("Background hex RGB"))
                        TextField(launcherText("Text hex RGB"), text: text(\.Foreground)).modifier(PocketFieldStyle()).autocorrectionDisabled().accessibilityLabel(launcherText("Text hex RGB"))
                    }
                    Text(launcherText("Custom PNG textures / polygons [not implemented]")).font(.system(size: 11)).foregroundColor(.white.opacity(0.65))
                }
            }
        }.modifier(PocketPanelStyle())
    }
    private var restorePanel: some View {
        VStack {
            HStack { Text(launcherText("Restore controls")); Spacer(); Button(launcherText("Back")) { restore = false } }
            ScrollView { ForEach(model.controls.filter(\.Hidden)) { control in Button(control.Label) { model.selection = control.Id; model.change { $0.Hidden = false }; restore = false; inspector = true } } }
        }.modifier(PocketPanelStyle())
    }
    private func gesture(_ active: Bool) { if active { model.begin() } else { model.end() } }
    private func boolean(_ key: WritableKeyPath<PocketEditorControl, Bool>) -> Binding<Bool> { Binding(get: { model.selected?[keyPath: key] ?? false }, set: { value in model.change { $0[keyPath: key] = value } }) }
    private func text(_ key: WritableKeyPath<PocketEditorControl, String>) -> Binding<String> { Binding(get: { model.selected?[keyPath: key] ?? "" }, set: { value in model.change { $0[keyPath: key] = value } }) }
    private func number(_ key: WritableKeyPath<PocketEditorControl, Double>, fallback: Double, paired: Bool = false) -> Binding<Double> {
        Binding(get: { model.selected?[keyPath: key] ?? fallback }, set: { value in model.change({ item in
            let previous = item[keyPath: key]
            item[keyPath: key] = value
            if paired { item.Height = min(0.6, max(0.04, item.Height * value / max(0.001, previous))) }
        }, history: false) })
    }
}

struct PocketNativePause: View {
    @State private var saving = false
    @ObservedObject var events: PocketPanelEvents
    var body: some View {
        VStack(spacing: 7) {
            row("Resume", symbol: "PauseResume", action: "resume")
            row("Game controls", symbol: "PauseControls", action: "controls")
            row("Settings", symbol: "PauseSettings", action: "settings")
            row("Achievements", symbol: "PauseAchievements", action: "achievements")
            row("Bestiary", symbol: "PauseBestiary", action: nil)
            row("Save & exit", symbol: "PauseSaveExit", action: "save-exit")
        }.frame(width: 240).modifier(PocketPanelStyle())
            .frame(maxWidth: .infinity, maxHeight: .infinity).background(.black.opacity(0.5))
            .font(.custom("ChalkboardSE-Regular", size: 15)).foregroundColor(.white).buttonStyle(PocketMenuButton())
    }
    private func row(_ title: String, symbol: String, action: String?) -> some View {
        Button { if let action, events.send(action), action == "save-exit" { saving = true } } label: {
            HStack { PocketRecipeImage(name: "MenuChrome/" + symbol).frame(width: 22, height: 22); Text(saving && action == "save-exit" ? "Saving…" : title); Spacer(); if action == nil { Text("[not implemented]").font(.system(size: 8)) } }
        }.disabled(action == nil || saving)
    }
}

@MainActor
final class PocketNativePanelController: UIViewController {
    let events: PocketPanelEvents
    private let content: AnyView
    private var hosting: UIHostingController<AnyView>?
    init(editor json: String?, callback: PocketPanelCallback?, context: UnsafeMutableRawPointer?) {
        let events = PocketPanelEvents(); events.callback = callback; events.context = context; self.events = events
        if let json, let payload = try? JSONDecoder().decode(PocketGameplayPayload.self, from: Data(json.utf8)), payload.kind == "gameplay" {
            content = AnyView(PocketGameplayMenuHost(payload: payload, events: events).ignoresSafeArea())
        } else if let json, let payload = try? JSONDecoder().decode(PocketEditorPayload.self, from: Data(json.utf8)) {
            content = AnyView(PocketNativeEditor(model: PocketEditorModel(payload: payload, events: events))
                .environment(\.launcherText, LauncherText.cachedSelection()))
        } else if json == nil { content = AnyView(PocketNativePause(events: events)) }
        else { content = AnyView(VStack { Text("Could not read control layout"); Button("Close") { _ = events.send("cancel") } }) }
        super.init(nibName: nil, bundle: nil)
    }
    required init?(coder: NSCoder) { fatalError("Not supported") }
    override func viewDidLoad() {
        super.viewDidLoad(); view.backgroundColor = .clear
        let host = UIHostingController(rootView: content); host.view.backgroundColor = .clear
        addChild(host); view.addSubview(host.view); host.view.frame = view.bounds; host.view.autoresizingMask = [.flexibleWidth, .flexibleHeight]; host.didMove(toParent: self); hosting = host
    }
}

@_cdecl("ral_pocket_panel_create")
public func pocketPanelCreate(_ json: UnsafePointer<CChar>?, _ callback: PocketPanelCallback?, _ context: UnsafeMutableRawPointer?) -> UnsafeMutableRawPointer {
    let address = MainActor.assumeIsolated {
        let text=json.map { String(cString:$0) }
        let controller:UIViewController
        if let text,let payload=try? JSONDecoder().decode(PocketGameplayPayload.self,from:Data(text.utf8)),payload.kind=="live-controls" {
            let events=PocketPanelEvents();events.callback=callback;events.context=context
            controller=PocketSourceControlsController(payload:payload,events:events)
        }else{controller=PocketNativePanelController(editor:text,callback:callback,context:context)}
        return UInt(bitPattern:Unmanaged.passRetained(controller).toOpaque())
    }
    return UnsafeMutableRawPointer(bitPattern: address)!
}
@_cdecl("ral_pocket_panel_disconnect")
public func pocketPanelDisconnect(_ pointer: UnsafeMutableRawPointer) {
    MainActor.assumeIsolated {
        let controller=Unmanaged<UIViewController>.fromOpaque(pointer).takeUnretainedValue()
        if let source=controller as? PocketSourceControlsController {source.disconnect()}
        if let panel=controller as? PocketNativePanelController {panel.events.callback=nil;panel.events.context=nil}
    }
}
