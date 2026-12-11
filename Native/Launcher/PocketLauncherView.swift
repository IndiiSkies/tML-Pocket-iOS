import SwiftUI

private extension Color {
    init(hex: UInt32) {
        self.init(red: Double((hex >> 16) & 255) / 255, green: Double((hex >> 8) & 255) / 255, blue: Double(hex & 255) / 255)
    }
}

// Values mirror reference/pocket-launcher/ui/launcher/src/styles/tml-theme.css.
private struct PocketPalette {
    let light: Bool
    var bg: Color { Color(hex: light ? 0xe4ecf8 : 0x131b37) }
    var surface: Color { Color(hex: light ? 0xf6f9ff : 0x212b4f) }
    var nav: Color { Color(hex: light ? 0xeef4fd : 0x171f3e) }
    var text: Color { Color(hex: light ? 0x1d2a47 : 0xe9edff) }
    var muted: Color { Color(hex: light ? 0x53648a : 0xbec9ee) }
    var line: Color { Color(hex: light ? 0xb7c5df : 0x465889) }
    var edge: Color { Color(hex: light ? 0x8b9bb6 : 0x090e21) }
    var control: Color { Color(hex: light ? 0xe3ebf9 : 0x354881) }
    var accent: Color { Color(hex: light ? 0x4369a6 : 0xa9c6ff) }
    var launch: Color { Color(hex: light ? 0xa8c4ed : 0x495eab) }
}

private enum Destination: String, CaseIterable {
    case home = "Home", games = "Games", mods = "Mods", controls = "Controls", settings = "Settings"
    var icon: String {
        switch self {
        case .home: return "line.3.horizontal"
        case .games: return "gamecontroller"
        case .mods: return "rectangle.split.1x2"
        case .controls: return "slider.horizontal.3"
        case .settings: return "gearshape"
        }
    }
}

struct PocketLauncherView: View {
    @ObservedObject var model: LauncherModel
    @Environment(\.colorScheme) private var scheme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @AppStorage("PocketLauncher.theme") private var theme = "System"
    @AppStorage("PocketLauncher.motion") private var motion = true
    @State private var page: Destination = .home
    @State private var homeTab = "Dashboard"
    @State private var gameTab = "Terraria"
    @State private var modTab = "Installed"
    @State private var settingTab = "Appearance"
    @State private var query = ""
    @State private var sheet: String?
    @State private var binding: LauncherSetting?
    @State private var bindingText = ""
    @Namespace private var navigation

    private var palette: PocketPalette { PocketPalette(light: theme == "Light" || (theme == "System" && scheme == .light)) }
    private var workshopState: PocketWorkshopState { (try? JSONDecoder().decode(PocketWorkshopState.self, from: Data(model.state.workshop.utf8))) ?? PocketWorkshopState() }
    private var selected: LauncherGame? { model.selected }
    private var hasTerraria: Bool { model.state.games.contains(where: { !$0.prepared && $0.terraria }) }
    private var readyCount: Int {
        (hasTerraria ? 1 : 0) +
        (model.state.games.contains(where: { $0.prepared }) ? 1 : 0) + 1
    }
    private var settingsTabs: [String] { ["Appearance", "Game & runtime", "Rendering", "Touch & input", "Patches", "Storage & downloads", "About"] }

    var body: some View {
        GeometryReader { size in
            let portrait = size.size.width <= 480
            ZStack {
                background
                VStack(spacing: 0) {
                    HStack(spacing: 0) {
                        if !portrait { navigationBar(portrait: false).frame(width: 76) }
                        VStack(spacing: 0) {
                            header(inlineTabs: !portrait)
                            if portrait { tabs }
                            ScrollView {
                                pageContent(wide: size.size.width > 640)
                                    .padding(.horizontal, portrait ? 12 : 20)
                                    .padding(.vertical, 10)
                                    .frame(maxWidth: 1280)
                                    .frame(maxWidth: .infinity, alignment: .topLeading)
                            }
                            .id(page)
                            if page == .home { launchDock(portrait: portrait) }
                        }
                    }
                    if portrait { navigationBar(portrait: true) }
                }
                if model.state.launching {
                    CampfireSplash(profile: selected?.title ?? "tModLoader preview", message: model.state.message, motion: motion)
                        .transition(.opacity)
                } else if model.state.busy {
                    palette.bg.opacity(0.75).ignoresSafeArea()
                    VStack(spacing: 14) {
                        ProgressView().tint(palette.accent)
                        Text(model.state.message.isEmpty ? "Please wait…" : model.state.message)
                            .font(.callout)
                    }.padding(28).background(palette.surface, in: RoundedRectangle(cornerRadius: 6))
                        .accessibilityAddTraits(.updatesFrequently)
                }
            }
            .foregroundStyle(palette.text)
            .font(.system(size: 13))
            .tint(palette.accent)
            .animation(motion && !reduceMotion ? .easeInOut(duration: 0.2) : nil, value: page)
            .animation(motion && !reduceMotion ? .easeInOut(duration: 0.2) : nil, value: model.state.launching)
        }
        .preferredColorScheme(model.state.launching ? .dark : theme == "System" ? nil : theme == "Light" ? .light : .dark)
        .sheet(isPresented: Binding(get: { sheet != nil }, set: { if !$0 { sheet = nil } })) { sheetContent }
        .alert("Edit \(binding?.title ?? "binding")", isPresented: Binding(get: { binding != nil }, set: { if !$0 { binding = nil } })) {
            TextField("Key name or mouse button", text: $bindingText)
                .textInputAutocapitalization(.never).autocorrectionDisabled()
            Button("Cancel", role: .cancel) { binding = nil }
            Button("Save") {
                if let setting = binding { model.send("setting", id: setting.id, value: bindingText) }
                binding = nil
            }
        } message: {
            Text(binding?.id == "RenderScale" ? "Enter 0.5–3.0 pixels per point." : "Use an SDL key name such as Space or Mouse Left. Clear to unassign.")
        }
        .alert("Launcher", isPresented: Binding(get: { model.error != nil }, set: { if !$0 { model.error = nil } })) {
            Button("OK") { model.error = nil }
        } message: { Text(model.error ?? "") }
    }

    private var background: some View {
        ZStack {
            LinearGradient(colors: [palette.bg, palette.bg, palette.control.opacity(0.45)], startPoint: .topLeading, endPoint: .bottomTrailing)
            Canvas { context, size in
                let stars: [(CGFloat, CGFloat, CGFloat)] = [(17,31,2),(85,104,2),(163,49,2),(132,12,1),(42,79,1),(170,115,1)]
                for x in stride(from: CGFloat(0), to: size.width, by: 188) {
                    for y in stride(from: CGFloat(0), to: size.height, by: 132) {
                        for (dx,dy,w) in stars {
                            context.fill(Path(CGRect(x: x+dx, y: y+dy, width: w, height: w)), with: .color(palette.accent.opacity(0.26)))
                        }
                    }
                }
            }.accessibilityHidden(true)
        }.ignoresSafeArea()
    }

    private func navigationBar(portrait: Bool) -> some View {
        Group {
            if portrait {
                HStack(spacing: 3) { ForEach(Destination.allCases, id: \.self) { destination in navigationItem(destination) } }
                    .padding(.horizontal, 8).padding(.vertical, 6)
            } else {
                VStack(spacing: 8) {
                    asset("pocket-launcher.png").frame(width: 34, height: 34).padding(.bottom, 16).padding(.top, 16)
                    ForEach(Destination.allCases, id: \.self) { destination in navigationItem(destination) }
                    Spacer(minLength: 8)
                }.padding(.horizontal, 8)
            }
        }.background(palette.nav)
    }

    private func navigationItem(_ destination: Destination) -> some View {
        Button {
            page = destination
            query = ""
        } label: {
            VStack(spacing: 5) {
                asset("nav-\(destination.rawValue.lowercased()).png").renderingMode(.template).frame(width: 21, height: 21)
                Text(destination.rawValue).font(.system(size: 11, weight: .medium)).lineLimit(1)
            }
            .frame(maxWidth: .infinity).frame(minHeight: 54)
            .background {
                if page == destination {
                    RoundedRectangle(cornerRadius: 6).fill(palette.control)
                        .overlay(RoundedRectangle(cornerRadius: 6).stroke(palette.accent, lineWidth: 1))
                        .matchedGeometryEffect(id: "navigation", in: navigation)
                }
            }
            .contentShape(Rectangle())
        }.buttonStyle(.plain)
            .accessibilityIdentifier("nav.\(destination.rawValue.lowercased())")
            .accessibilityAddTraits(page == destination ? [.isSelected] : [])
    }

    private func header(inlineTabs: Bool) -> some View {
        HStack(spacing: 12) {
            Text(page == .controls ? "Control management" : page.rawValue).font(.system(size: 19, weight: .bold))
            if page == .home { asset("wordmark.png").scaledToFit().frame(width: inlineTabs ? 174 : 100, height: 28).accessibilityLabel("tML Pocket") }
            if inlineTabs && page != .controls { tabs } else { Spacer(minLength: 0) }
            if page == .mods {
                Button { model.send("importMods") } label: { Label("Import", systemImage: "square.and.arrow.down") }
                    .disabled(selected?.prepared != true || model.state.busy)
                    .accessibilityIdentifier("mods.import")
            }
            Button { sheet = "Help" } label: { Image(systemName: "info.circle").font(.system(size: 19)) }
                .frame(width: 44, height: 44).accessibilityLabel("Page help")
            Button { sheet = "Downloads" } label: {
                VStack(spacing: 3) {
                    Image(systemName: "arrow.down.to.line").font(.system(size: 19))
                    if workshopState.downloading == true { Text("Active").font(.system(size: 7)) }
                }.frame(width: 66, height: 44)
            }.accessibilityLabel("Downloads").accessibilityIdentifier("launcher.downloads")
        }.padding(.horizontal, 20).frame(minHeight: 48)
            .overlay(alignment: .bottom) { palette.edge.frame(height: 1) }
    }

    @ViewBuilder private var tabs: some View {
        switch page {
        case .home: tabStrip(["Dashboard", "Profile overview"], selection: $homeTab, trailing: "Updates")
        case .games: tabStrip(["Terraria", "tModLoader"], selection: $gameTab)
        case .mods: tabStrip(["Installed", "Download", "Mod packs"], selection: $modTab)
        case .settings: tabStrip(settingsTabs, selection: $settingTab)
        case .controls: EmptyView()
        }
    }

    private func tabStrip(_ items: [String], selection: Binding<String>, trailing: String? = nil) -> some View {
        HStack(spacing: 0) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 20) {
                    ForEach(items, id: \.self) { item in
                        Button { selection.wrappedValue = item } label: {
                            Text(item).font(.system(size: 13, weight: selection.wrappedValue == item ? .semibold : .regular))
                                .foregroundStyle(selection.wrappedValue == item ? palette.accent : palette.muted)
                                .padding(.vertical, 14)
                                .overlay(alignment: .bottom) {
                                    if selection.wrappedValue == item { palette.accent.frame(height: 2) }
                                }
                        }.buttonStyle(.plain).accessibilityAddTraits(selection.wrappedValue == item ? [.isSelected] : [])
                    }
                }.padding(.horizontal, 20)
            }
            if let trailing {
                Text("\(trailing)\n[not implemented]").font(.system(size: 9)).foregroundStyle(palette.muted)
                    .padding(.trailing, 12).fixedSize(horizontal: true, vertical: false)
            }
        }.overlay(alignment: .bottom) { palette.line.opacity(0.5).frame(height: 1) }
    }

    @ViewBuilder private func pageContent(wide: Bool) -> some View {
        switch page {
        case .home:
            if homeTab == "Profile overview" { overview } else { dashboard(wide: wide) }
        case .games: gamesPage(wide: wide)
        case .mods: modsPage
        case .controls: controlsPage
        case .settings: settingsPage
        }
    }

    private func dashboard(wide: Bool) -> some View {
        let columns = Array(repeating: GridItem(.flexible(), spacing: 12, alignment: .top), count: wide ? 2 : 1)
        return LazyVGrid(columns: columns, alignment: .leading, spacing: 16) {
            panel {
                VStack(spacing: 0) {
                    ZStack(alignment: .bottomLeading) {
                        GeometryReader { cover in
                            asset("forest.webp").scaledToFill()
                                .frame(width: cover.size.width, height: cover.size.height).clipped()
                        }.frame(height: wide ? 180 : 140)
                        LinearGradient(colors: [.clear, .black.opacity(0.85)], startPoint: .top, endPoint: .bottom)
                        HStack(alignment: .bottom) {
                            VStack(alignment: .leading, spacing: 4) {
                                Text("Game setup").font(.system(size: 12))
                                Text("tModLoader").font(.system(size: 34, weight: .semibold)).tracking(-1.2)
                            }
                            Spacer()
                            Text("\(readyCount) / 3 ready")
                                .font(.system(size: 11)).padding(6).background(.black.opacity(0.6), in: RoundedRectangle(cornerRadius: 4))
                        }.foregroundStyle(.white).padding(16)
                    }.frame(height: wide ? 180 : 140)
                    setupRow("Terraria", detail: hasTerraria ? "Installed game folder" : "Download from Steam or import your game", image: "terraria.png", ready: hasTerraria) { page = .games; gameTab = "Terraria" }
                    setupRow("tModLoader", detail: model.state.games.first(where: { $0.prepared })?.title ?? "Import a prepared game folder", image: "tmodloader.png", ready: model.state.games.contains(where: { $0.prepared })) { page = .games; gameTab = "tModLoader" }
                    setupRow("Runtime", detail: model.state.jitAvailable ? "\(model.state.runtime) · JIT \(model.state.jitEnabled ? "enabled" : "disabled")" : model.state.runtime, symbol: "cpu", ready: true) { page = .settings; settingTab = "Game & runtime" }
                }
            }
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Text("Shortcuts").font(.system(size: 14, weight: .semibold))
                    Spacer()
                    Text("Customize [not implemented]").font(.system(size: 10)).foregroundStyle(palette.muted)
                }.frame(minHeight: 28)
                LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())], spacing: 8) {
                    tool("Mod management", detail: "Import local mod files", icon: "puzzlepiece.extension") { page = .mods; modTab = "Installed" }
                    tool("Get mods", detail: "Browse Steam Workshop", icon: "arrow.down.to.line") { page = .mods; modTab = "Download" }
                    tool("Control management", detail: "Bindings & input", icon: "slider.horizontal.3") { page = .controls }
                    tool("Game directory", detail: "Resources & saves", icon: "folder") { page = .settings; settingTab = "Storage & downloads" }
                }
            }
        }
    }

    private var overview: some View {
        panel {
            VStack(alignment: .leading, spacing: 18) {
                HStack {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("Configuration overview").font(.headline)
                        Text(selected?.title ?? "No game version installed").foregroundStyle(palette.muted)
                    }
                    Spacer()
                    Button("Manage ›") { page = .games }
                }
                HStack(spacing: 24) {
                    VStack(alignment: .leading, spacing: 8) { Text("\(model.state.mods.count)"); Text("Installed mod files").foregroundStyle(palette.muted) }
                    Button { page = .controls } label: { VStack(spacing: 8) { Image(systemName: "slider.horizontal.3"); Text("Control management") } }
                    Button { sheet = "Downloads" } label: { VStack(alignment: .leading, spacing: 8) { Text("\((workshopState.downloading == true ? 1 : 0) + (PocketStoreState.read(model).working == true ? 1 : 0)) active"); Text("Download tasks").foregroundStyle(palette.muted) } }
                }.font(.system(size: 12))
            }.padding(20)
        }
    }

    private func gamesPage(wide: Bool) -> some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack {
                Text(gameTab == "Terraria" ? "Terraria game management" : "tModLoader versions").font(.headline)
                Spacer()
                Button { model.send("refresh") } label: { Image(systemName: "arrow.clockwise") }.frame(width: 44, height: 44).accessibilityLabel("Refresh library")
                action("Import folder", icon: "plus", type: "importFolder").disabled(PocketStoreState.read(model).working == true)
            }
            PocketStorePanel(model:model,kind:gameTab=="Terraria" ? "terraria":"tml").id(gameTab)
            HStack {
                Text("Imported games").font(.headline)
                Spacer()
                Text("\(model.state.games.count) installed").foregroundStyle(palette.muted)
            }
            if model.state.games.isEmpty {
                empty("No imported games", icon: "gamecontroller", detail: "Import a folder containing the executable and its content.")
            } else {
                panel {
                    VStack(spacing: 0) {
                        ForEach(model.state.games) { game in
                            HStack(spacing: 12) {
                                asset(game.prepared ? "tmodloader.png" : "terraria.png").frame(width: 42, height: 42)
                                VStack(alignment: .leading, spacing: 4) {
                                    Text(game.title).font(.system(size: 14, weight: .semibold))
                                    Text(game.folder).font(.system(size: 11)).foregroundStyle(palette.muted)
                                }
                                Spacer(minLength: 8)
                                Button { model.send("select", id: game.id) } label: {
                                    Label(game.id == model.state.selectedID ? "Selected" : "Use", systemImage: game.id == model.state.selectedID ? "checkmark.circle.fill" : "circle")
                                }.accessibilityIdentifier("game.select.\(game.id)")
                            }.padding(16)
                            Divider().overlay(palette.line)
                        }
                    }
                }
            }
        }
    }

    private var modsPage: some View {
        VStack(alignment: .leading, spacing: 16) {
            if modTab == "Installed" {
                HStack { Text("Mods").font(.headline); Spacer(); Text("Resources [not implemented]").font(.caption).foregroundStyle(palette.muted) }
                panel {
                    HStack { Image(systemName: "magnifyingglass"); TextField("Search installed mods", text: $query).autocorrectionDisabled() }.padding(16)
                }
                Text("Changes save immediately for the next mod load. Required mods enable together; disabling a requirement also disables its dependent mods.").font(.caption).foregroundStyle(palette.muted)
                if !model.state.modsError.isEmpty { Text(model.state.modsError).foregroundStyle(.red).textSelection(.enabled) }
                if model.state.mods.isEmpty {
                    empty("No local mod files", icon: "puzzlepiece.extension", detail: "Import .tmod files or copy them into the selected game's Mods folder. Use the switches below to enable installed mods.")
                } else {
                    panel {
                        VStack(spacing: 0) {
                            ForEach(model.state.mods.filter { query.isEmpty || $0.name.localizedCaseInsensitiveContains(query) || $0.internalName.localizedCaseInsensitiveContains(query) || $0.id.localizedCaseInsensitiveContains(query) }) { mod in
                                HStack {
                                    Image(systemName: "puzzlepiece.extension").foregroundStyle(palette.accent)
                                    VStack(alignment: .leading, spacing: 4) {
                                        Text(mod.name).fontWeight(.medium)
                                        Text(mod.internalName + (mod.version.isEmpty ? "" : " · v" + mod.version)).font(.caption).foregroundStyle(palette.muted)
                                    }
                                    Spacer()
                                    if mod.locked { Text("Launcher patch").font(.caption).foregroundStyle(palette.muted) }
                                    Toggle("Enabled",isOn:Binding(get:{mod.enabled},set:{model.send("setModEnabled",id:mod.id,value:$0 ? "on":"off")}))
                                        .labelsHidden().disabled(model.state.busy || mod.locked || mod.error != nil || !model.state.modsError.isEmpty)
                                        .accessibilityLabel("Enable " + mod.name).accessibilityIdentifier("mods.enabled.\(mod.id)")
                                    Text(ByteCountFormatter.string(fromByteCount: mod.bytes, countStyle: .file)).font(.caption).foregroundStyle(palette.muted)
                                }.padding(16)
                                if let error=mod.error { Text(error).font(.caption).foregroundStyle(.red).padding(.horizontal,16).padding(.bottom,8) }
                                if !mod.dependencies.isEmpty { Text("Requires: " + mod.dependencies.joined(separator:", ")).font(.caption).foregroundStyle(palette.muted).padding(.horizontal,16).padding(.bottom,8) }
                                Divider().overlay(palette.line)
                            }
                        }
                    }
                }
                action("Import mod files", icon: "square.and.arrow.down", type: "importMods", enabled: selected?.prepared == true)
                if selected?.prepared != true { Text("Select a prepared tModLoader game first.").foregroundStyle(palette.muted) }
                action("Open game to manage mods", icon: "play.fill", type: "launch", enabled: selected?.prepared == true)
                panel {
                    VStack(spacing: 0) {
                        supported("Enable & disable mods", detail: "Use the switches above. Configuration options remain in the game's Mods menu.")
                        supported("Remove mod files", detail: "Use Files in the game's Mods folder")
                        supported("Required dependencies", detail: "Installed requirements enable together. Missing or outdated requirements show an error.")
                    }
                }
            } else if modTab == "Download" {
                PocketWorkshopView(model: model)
            } else {
                panel { supported("Mod packs", detail: "Available in the existing game's Mods → Mod Packs menu.") }
                action("Open game for mod packs", icon: "play.fill", type: "launch", enabled: selected?.prepared == true)
                panel { unavailable("Launcher pack manager", detail: "Importing and applying packs without opening the game") }
            }
        }
    }

    private var controlsPage: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack { Text("Control layouts").font(.headline); Spacer(); Text("Import / export [not implemented]").font(.caption).foregroundStyle(palette.muted) }
            gameSelector
            panel {
                VStack(alignment: .leading, spacing: 12) {
                    Label("Current game controls", systemImage: "gamecontroller").font(.headline)
                    Text(selected?.title ?? "Select an imported game to edit its bindings.").foregroundStyle(palette.muted)
                    Text("Choose Original controls or Pocket controls below. Each keeps its own layout. Drag controls to move; tap Pocket controls for appearance, size and key mapping. Hold empty space to add a button.").font(.caption).foregroundStyle(palette.muted)
                    action("Edit control layout", icon: "slider.horizontal.3", type: "editControls", enabled: selected != nil)
                }.padding(16)
            }
            if selected?.legacy == true { runtimeControls }
            settingsGroup("input")
            settingsGroup("touch")
            settingsGroup("controller")
            panel { VStack(spacing: 0) {
                unavailable("Control-pack library", detail: "Save, apply, copy and delete layouts")
                supported("Control artwork", detail: "Existing native sticks, buttons and editable hotkeys")
                unavailable("Live item / target artwork", detail: "Held-item sprites, interaction targets and smart-cursor state readback")
                unavailable("Pocket radial menus & game-patch actions", detail: "Radial menus, target lock, custom polygons and game HUD editing")
                unavailable("PE control texture packs", detail: "Additional artwork packs")
            } }
        }
    }

    @ViewBuilder private var settingsPage: some View {
        VStack(alignment: .leading, spacing: 18) {
            switch settingTab {
            case "Appearance":
                Text("Appearance").font(.headline)
                panel {
                    VStack(spacing: 0) {
                        HStack {
                            settingCopy("Theme", "Launcher appearance")
                            Picker("Theme", selection: $theme) { ForEach(["System", "Light", "Dark"], id: \.self) { Text($0) } }.labelsHidden()
                        }.padding(16)
                        Divider().overlay(palette.line)
                        HStack { settingCopy("Interface", "tModLoader"); Text("Default / Liquid [not implemented]").font(.caption).foregroundStyle(palette.muted) }.padding(16)
                        Divider().overlay(palette.line)
                        Toggle(isOn: $motion) { settingCopy("Animations", "Respect Reduce Motion") }.padding(16)
                        supported("Launcher orientation", detail: "Follows the device in portrait and landscape")
                        unavailable("Language", detail: "Translations")
                        unavailable("Background", detail: "Custom image / video")
                        supported("Loading animation", detail: "Original animated campfire; respects Reduce Motion")
                        unavailable("Custom loading animation", detail: "Import your own GIF / WebP")
                        unavailable("Quick tools", detail: "Customize the dashboard")
                    }
                }
            case "Game & runtime":
                gameSelector
                runtimeControls
                panel {
                    VStack(spacing: 0) {
                        unavailable("CPU scheduling", detail: "Performance-core preference")
                        unavailable("Launch arguments", detail: "Custom parameters")
                        unavailable("Discord presence", detail: "Rich presence")
                        supported("Memory allocation", detail: "Existing automatic JIT memory budget; iOS manages JITless memory")
                        unavailable("Custom memory limits", detail: "Manual process-budget setting")
                    }
                }
                settingsGroup("runtime")
            case "Rendering":
                gameSelector
                settingsGroup("rendering")
                panel { VStack(spacing: 0) {
                    unavailable("Renderer plugins", detail: "External graphics backends")
                    unavailable("GLES offscreen optimization", detail: "Experimental discard targets")
                } }
            case "Touch & input": gameSelector; settingsGroup("input"); settingsGroup("touch"); settingsGroup("controller")
            case "Patches":
                panel {
                    VStack(spacing: 0) {
                        supported("Built-in compatibility", detail: "Supplied with the existing prepared game; no separate installation")
                        supported("XR streaming", detail: "Original image and font streaming")
                        supported("Managed hooks & IL fallback", detail: "Existing supported On hooks and warning-only IL subscriptions")
                        supported("Terrain and HDR support", detail: "Approved terrain fix and HDR path in the prepared Preview runtime")
                        unavailable("Optional patch packages", detail: "Importing and toggling additional patch packages in the launcher")
                    }
                }
            case "Storage & downloads":
                panel {
                    VStack(alignment: .leading, spacing: 12) {
                        Text("Game directory").font(.headline)
                        Text(model.state.dataLocation).font(.system(size: 12)).textSelection(.enabled)
                        Text("Open Files → On My iPhone/iPad → \(model.state.name). Saves and mods remain in their existing locations.").font(.caption).foregroundStyle(palette.muted)
                        action("Import game folder", icon: "folder.badge.plus", type: "importFolder")
                        action("Refresh library", icon: "arrow.clockwise", type: "refresh")
                    }.padding(16)
                }
                panel { VStack(spacing: 0) {
                    supported("Game files, players & worlds", detail: "Available in Files → On My iPhone/iPad → \(model.state.name)")
                    unavailable("Storage usage & cleanup", detail: "Cache management")
                    unavailable("Download settings", detail: "Queue, concurrency and speed limits")
                    HStack {
                        settingCopy("Diagnostics", "Read and share the game's existing log files")
                        action("View logs", icon: "doc.text", type: "logs", enabled: selected != nil)
                    }.padding(16)
                } }
            default:
                panel {
                    VStack(spacing: 14) {
                        asset("pocket-launcher.png").frame(width: 72, height: 72)
                        Text(model.state.name).font(.title2.bold())
                        Text(model.state.version).foregroundStyle(palette.muted)
                        Text("Pocket launcher interface · SwiftUI\nRotatingartLauncher runtime").multilineTextAlignment(.center)
                        action("About & licenses", icon: "info.circle", type: "about")
                        Text("Check for updates [not implemented]").font(.caption).foregroundStyle(palette.muted)
                    }.padding(24).frame(maxWidth: .infinity)
                }
            }
        }
    }

    private var gameSelector: some View {
        HStack {
            Text("Game").font(.headline)
            Spacer()
            if model.state.games.isEmpty { Text("Import a game first").foregroundStyle(palette.muted) }
            else {
                Picker("Game", selection: Binding(get: { model.state.selectedID }, set: { model.send("select", id: $0) })) {
                    ForEach(model.state.games) { Text($0.title + " · " + $0.folder).tag($0.id) }
                }.labelsHidden()
            }
        }
    }

    private var runtimeControls: some View {
        panel {
            VStack(alignment: .leading, spacing: 0) {
                HStack {
                    settingCopy("Game runtime", model.state.jitEnabled ? "JIT enabled" : model.state.runtime == "JIT" ? "JIT selected · waiting for device/helper" : "JITless selected")
                    Picker("Runtime", selection: Binding(get: { model.state.runtime }, set: { model.send("runtime", value: $0) })) {
                        ForEach(model.state.runtimeModes, id: \.self) { Text($0).tag($0) }
                    }.labelsHidden().disabled(selected?.legacy != true).accessibilityIdentifier("runtime.mode")
                }.padding(16)
                Text(model.state.runtimeNote).font(.caption).foregroundStyle(palette.muted).padding(.horizontal, 16).padding(.bottom, 16)
            }
        }
    }

    @ViewBuilder private func settingsGroup(_ group: String) -> some View {
        let entries = model.state.settings.filter { $0.group == group }
        if !entries.isEmpty {
            Text(["input": "Input", "touch": "Touch bindings", "controller": "Controller shortcuts", "rendering": "Game rendering", "runtime": "Performance" ][group] ?? group).font(.headline)
            panel {
                VStack(spacing: 0) {
                    ForEach(entries) { setting in
                        HStack(spacing: 12) {
                            settingCopy(setting.title, "Saved for the selected game")
                            if setting.options.isEmpty {
                                Button(setting.value.isEmpty ? "Unassigned" : setting.value) { bindingText = setting.value; binding = setting }
                                    .frame(minHeight: 44)
                            } else {
                                Picker(setting.title, selection: Binding(get: { setting.value }, set: { value in
                                    if value == "Custom…" { bindingText = "1"; binding = setting }
                                    else { model.send("setting", id: setting.id, value: value) }
                                })) {
                                    ForEach(setting.options, id: \.self) { Text($0).tag($0) }
                                    if !setting.options.contains(setting.value) { Text(setting.value).tag(setting.value) }
                                }.labelsHidden()
                            }
                        }.padding(.horizontal, 16).padding(.vertical, 6)
                            .accessibilityIdentifier("setting.\(setting.id)")
                        if setting.id != entries.last?.id { Divider().overlay(palette.line) }
                    }
                }
            }
        }
    }

    private func launchDock(portrait: Bool) -> some View {
        HStack(spacing: 12) {
            if !portrait {
                Button { page = .games; gameTab = "Terraria" } label: {
                    HStack(spacing: 10) {
                        asset("terraria.png").frame(width: 32, height: 32)
                        VStack(alignment: .leading, spacing: 4) {
                            Text("Terraria assets").font(.system(size: 12, weight: .semibold))
                            Text("Imported game folders").font(.system(size: 10)).foregroundStyle(palette.muted)
                        }
                        Image(systemName: "chevron.right").font(.caption)
                    }
                }.buttonStyle(.plain)
                Spacer(minLength: 12)
            }
            Button { sheet = "Select game" } label: {
                HStack(spacing: 10) {
                    asset("tmodloader.png").frame(width: 36, height: 36)
                    VStack(alignment: .leading, spacing: 3) {
                        Text(selected?.folder ?? "Not installed").font(.system(size: 10)).foregroundStyle(palette.muted).lineLimit(1)
                        Text(selected?.title ?? "Select version").font(.system(size: 13, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.65)
                    }
                    Spacer(minLength: 4)
                    Image(systemName: "chevron.right").font(.caption)
                }.padding(10).frame(minHeight: 58)
                    .background(palette.control, in: RoundedRectangle(cornerRadius: 6))
                    .overlay(RoundedRectangle(cornerRadius: 6).stroke(palette.edge, lineWidth: 2))
            }.buttonStyle(.plain).frame(maxWidth: portrait ? .infinity : 220).accessibilityIdentifier("launch.selectGame")
            Button {
                if selected == nil { model.send("importFolder") }
                else { model.send("launch") }
            } label: {
                Label(selected == nil ? "Prepare" : "Launch", systemImage: selected == nil ? "plus" : "play.fill")
                    .font(.system(size: 17, weight: .bold))
                    .frame(maxWidth: .infinity).frame(height: 58)
                    .background(LinearGradient(colors: [palette.launch, palette.control], startPoint: .top, endPoint: .bottom), in: RoundedRectangle(cornerRadius: 6))
                    .overlay(RoundedRectangle(cornerRadius: 6).stroke(palette.edge, lineWidth: 2))
            }.buttonStyle(.plain).frame(maxWidth: portrait ? 150 : 180).disabled(model.state.busy).accessibilityIdentifier("launch.play")
        }.padding(.horizontal, portrait ? 16 : 24).padding(.vertical, 12).background(palette.nav)
    }

    @ViewBuilder private var sheetContent: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    switch sheet {
                    case "Select game": gameSelector
                    case "Downloads":
                        PocketStoreProgress(model:model)
                        Text(workshopState.message?.isEmpty == false ? workshopState.message! : "No active mod downloads.")
                        if let error = workshopState.error, !error.isEmpty { Text(error).foregroundStyle(.red).textSelection(.enabled) }
                        if workshopState.downloading == true {
                            if let percent = workshopState.progress, percent >= 0 { ProgressView(value: Double(percent), total: 100) } else { ProgressView() }
                            Button("Cancel download", role: .cancel) { model.send("workshopCancel") }
                        }
                        Button("Browse mods") { sheet = nil; page = .mods; modTab = "Download" }
                    case "Help":
                        Text("Import a prepared game folder in Games, select it in the launch dock, then Launch. Import .tmod files in Mods. Input and display settings are saved per game.")
                        Text("Features labeled [not implemented] have no backend action.")
                    default:
                        Text("[not implemented]").font(.headline)
                        Text(sheet == "Downloads" ? "Store downloads, release downloads and Workshop tasks are not connected." : "Launcher announcements are not connected.")
                    }
                }.padding(24)
            }.background(palette.bg).foregroundStyle(palette.text)
                .navigationTitle(sheet ?? "Launcher").navigationBarTitleDisplayMode(.inline)
                .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Done") { sheet = nil } } }
        }.tint(palette.accent).preferredColorScheme(palette.light ? .light : .dark)
    }

    private func panel<Content: View>(@ViewBuilder _ content: () -> Content) -> some View {
        content().frame(maxWidth: .infinity, alignment: .leading)
            .background(palette.surface)
            .clipShape(RoundedRectangle(cornerRadius: 6))
            .overlay(RoundedRectangle(cornerRadius: 6).stroke(palette.edge, lineWidth: 2))
            .shadow(color: palette.edge.opacity(0.4), radius: 0, x: 0, y: 2)
    }

    private func editionAction(_ title: String, icon: String, tint: Color) -> some View {
        HStack(spacing: 14) {
            Image(systemName: icon).font(.system(size: 23))
            VStack(alignment: .leading, spacing: 6) {
                Text(title).font(.system(size: 17))
                Text("[not implemented]").font(.system(size: 11)).foregroundStyle(palette.muted)
            }
            Spacer(minLength: 0)
        }.padding(18).frame(maxWidth: .infinity, minHeight: 100)
            .background(tint, in: RoundedRectangle(cornerRadius: 8))
            .overlay(RoundedRectangle(cornerRadius: 8).stroke(palette.control, lineWidth: 6))
    }

    private func setupRow(_ title: String, detail: String, image: String? = nil, symbol: String = "", ready: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 12) {
                Group { if let image { asset(image) } else { Image(systemName: symbol).font(.system(size: 21)) } }.frame(width: 34, height: 34)
                VStack(alignment: .leading, spacing: 4) { Text(title).font(.system(size: 13, weight: .semibold)); Text(detail).font(.system(size: 11)).foregroundStyle(palette.muted) }
                Spacer()
                Image(systemName: ready ? "checkmark" : "chevron.right").foregroundStyle(palette.accent)
            }.padding(.horizontal, 12).frame(minHeight: 62).contentShape(Rectangle())
        }.buttonStyle(.plain).overlay(alignment: .top) { palette.line.opacity(0.6).frame(height: 1) }
    }

    private func tool(_ title: String, detail: String, icon: String, available: Bool = true, action: @escaping () -> Void = {}) -> some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 12) {
                if icon == "puzzlepiece.extension" || icon == "slider.horizontal.3" {
                    asset(icon == "puzzlepiece.extension" ? "nav-mods.png" : "nav-controls.png").renderingMode(.template)
                        .frame(width: 23, height: 23).foregroundStyle(palette.accent)
                } else { Image(systemName: icon).font(.system(size: 23)).foregroundStyle(palette.accent) }
                VStack(alignment: .leading, spacing: 4) {
                    Text(title).font(.system(size: 13, weight: .semibold))
                    Text(detail).font(.system(size: 11)).foregroundStyle(palette.muted)
                }
                Spacer(minLength: 0)
            }.padding(16).frame(maxWidth: .infinity, minHeight: 112, alignment: .topLeading)
                .background(palette.control, in: RoundedRectangle(cornerRadius: 6))
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(palette.edge, lineWidth: 2))
        }.buttonStyle(.plain).disabled(!available)
    }

    private func unavailable(_ title: String, detail: String) -> some View {
        HStack(alignment: .center, spacing: 12) {
            settingCopy(title, detail)
            Spacer(minLength: 0)
            Text("[not implemented]").font(.system(size: 10)).foregroundStyle(palette.muted).fixedSize(horizontal: false, vertical: true)
        }.padding(16).overlay(alignment: .bottom) { palette.line.opacity(0.5).frame(height: 1) }
    }

    private func supported(_ title: String, detail: String) -> some View {
        HStack(spacing: 12) {
            settingCopy(title, detail)
            Image(systemName: "checkmark").foregroundStyle(palette.accent).accessibilityLabel("Available")
        }.padding(16).overlay(alignment: .bottom) { palette.line.opacity(0.5).frame(height: 1) }
    }

    private func settingCopy(_ title: String, _ detail: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.system(size: 13, weight: .medium))
            Text(detail).font(.system(size: 11)).foregroundStyle(palette.muted)
        }.frame(maxWidth: .infinity, alignment: .leading)
    }

    private func empty(_ title: String, icon: String, detail: String) -> some View {
        panel {
            VStack(spacing: 12) {
                Image(systemName: icon).font(.system(size: 32)).foregroundStyle(palette.accent)
                Text(title).font(.headline).multilineTextAlignment(.center)
                Text(detail).font(.system(size: 12)).foregroundStyle(palette.muted).multilineTextAlignment(.center)
            }.padding(32).frame(maxWidth: .infinity)
        }
    }

    private func action(_ title: String, icon: String, type: String, enabled: Bool = true) -> some View {
        Button { model.send(type) } label: {
            Label(title, systemImage: icon).font(.system(size: 12, weight: .medium))
                .padding(.horizontal, 12).frame(minHeight: 44)
                .background(palette.control, in: RoundedRectangle(cornerRadius: 6))
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(palette.line, lineWidth: 1))
        }.buttonStyle(.plain).disabled(!enabled || model.state.busy)
    }

    private func asset(_ name: String) -> Image {
        if let image = UIImage(named: "Assets/PocketLauncher/" + name) {
            return Image(uiImage: image).resizable()
        }
        return Image(systemName: "gamecontroller").resizable()
    }
}

private struct PocketSteamStatus: Decodable {
    var phase: String?; var message: String?; var account: String?; var owned: Bool?; var canReconnect: Bool?; var diagnostics: String?
}
private struct PocketStoreDepot: Decodable {let id: UInt32;let manifest:String}
private struct PocketStoreBranch: Decodable, Identifiable {let id:String;let name:String;let description:String;let build:String;let depots:[PocketStoreDepot]}
private struct PocketStoreRelease: Decodable, Identifiable {let id:String;let name:String;let version:String;let preview:Bool;let size:Int64;let supported:Bool}
private struct PocketStoreInstall: Decodable, Identifiable {let id:String;let kind:String;let name:String;let version:String;let ready:Bool;let compatibility:String;let active:Bool}
private struct PocketStoreState: Decodable {
    var steam:PocketSteamStatus?;var branches:[PocketStoreBranch]?;var releases:[PocketStoreRelease]?;var installed:[PocketStoreInstall]?
    var working:Bool?;var loading:Bool?;var message:String?;var error:String?;var progress:Int?;var releasePage:Int?;var moreReleases:Bool?
    @MainActor static func read(_ model:LauncherModel)->PocketStoreState {(try? JSONDecoder().decode(Self.self,from:Data(model.state.store.utf8))) ?? Self()}
}
@MainActor private struct PocketStoreProgress: View {
    @ObservedObject var model:LauncherModel
    var state:PocketStoreState { .read(model) }
    var body:some View {
        VStack(alignment:.leading,spacing:10) {
            if let message=state.message,!message.isEmpty {Text(message).font(.callout)}
            if let error=state.error,!error.isEmpty {Text(error).foregroundStyle(.red).textSelection(.enabled)}
            if state.working==true {
                if let progress=state.progress,progress>=0 {ProgressView(value:Double(progress),total:100)}else {ProgressView()}
                Button("Cancel game installation",role:.cancel){model.send("storeCancel")}.accessibilityIdentifier("store.cancel")
            }
        }
    }
}
@MainActor private struct PocketStorePanel: View {
    @ObservedObject var model:LauncherModel
    let kind:String
    @State private var username=""
    @State private var password=""
    @State private var guardCode=""
    @State private var remember=false
    @State private var branch="public"
    @State private var manifestOverrides=""
    @State private var releaseTag="v2026.03.3.0"
    @State private var uninstallID=""
    @State private var uninstallName=""
    @State private var confirmUninstall=false
    var state:PocketStoreState {.read(model)}
    var steam:PocketSteamStatus {state.steam ?? PocketSteamStatus()}
    var phase:String {steam.phase ?? "signedOut"}
    var working:Bool {state.working==true}
    var body:some View {
        VStack(alignment:.leading,spacing:16) {
            PocketStoreProgress(model:model)
            Text("Installed versions").font(.headline)
            let installed=(state.installed ?? []).filter{$0.kind==kind}
            if installed.isEmpty {Text("No downloaded versions yet.").foregroundStyle(.secondary)}
            ForEach(installed){item in
                HStack(alignment:.top) {
                    VStack(alignment:.leading,spacing:4){Text(item.name).fontWeight(.semibold);Text(item.compatibility).font(.caption).foregroundStyle(.secondary)}
                    Spacer()
                    Button(item.active ? "Active":(item.ready || kind != "tml") ? "Use":"Prepare & use"){model.send("storeActivate",id:item.id)}.disabled(working||item.active).accessibilityIdentifier("store.activate.\(item.id)")
                    Button("Uninstall",role:.destructive){uninstallID=item.id;uninstallName=item.name;confirmUninstall=true}.disabled(working||item.active).accessibilityIdentifier("store.uninstall.\(item.id)")
                }.padding(.vertical,6)
            }
            Text("Versions install separately. Activating a version keeps the previous game folder as a recoverable backup. Saves and mods stay in their data folders; downloaded tML versions use separate save folders.").font(.caption).foregroundStyle(.secondary)
            Divider()
            if kind=="terraria" {steamSection}else {releaseSection}
        }.padding(16).background(.thinMaterial,in:RoundedRectangle(cornerRadius:12))
        .confirmationDialog("Uninstall \(uninstallName)?",isPresented:$confirmUninstall,titleVisibility:.visible) {
            Button("Uninstall",role:.destructive){model.send("storeUninstall",id:uninstallID)}
            Button("Cancel",role:.cancel){}
        } message: {Text("Removes this version’s game files and installation backups. Saves and mods are kept. The active version cannot be uninstalled.")}
        .onChange(of:phase){value in if value=="ready"&&(state.branches ?? []).isEmpty{model.send("storeBranches")}}
        .onAppear { if kind=="tml"&&(state.releases ?? []).isEmpty {model.send("storeReleases",id:"1")}else if phase=="ready"&&(state.branches ?? []).isEmpty {model.send("storeBranches")} }
    }
    @ViewBuilder var steamSection:some View {
        Text("Steam · Terraria").font(.title3.bold())
        Text(steam.message ?? "Sign in to download Terraria from your Steam library.").foregroundStyle(.secondary)
        if phase=="signedOut"||phase=="error"||phase=="disconnected" {
            TextField("Steam account name",text:$username).textContentType(.username).textInputAutocapitalization(.never).autocorrectionDisabled().textFieldStyle(.roundedBorder).accessibilityIdentifier("store.steam.username")
            SecureField("Steam password",text:$password).textContentType(.password).textFieldStyle(.roundedBorder).privacySensitive().accessibilityIdentifier("store.steam.password")
            Toggle("Remember this account in iOS Keychain",isOn:$remember)
            HStack {
                Button("Sign in to Steam") {
                    let data=try? JSONSerialization.data(withJSONObject:["username":username,"password":password,"remember":remember]);password=""
                    if let data=data,let json=String(data:data,encoding:.utf8){model.send("storeLogin",value:json)}
                }.disabled(username.isEmpty||password.isEmpty).accessibilityIdentifier("store.steam.login")
                if steam.canReconnect==true {Button("Reconnect"){model.send("storeReconnect")}}
            }
        } else if phase=="email"||phase=="device" {
            TextField("Steam Guard code",text:$guardCode).textContentType(.oneTimeCode).textInputAutocapitalization(.characters).autocorrectionDisabled().textFieldStyle(.roundedBorder).accessibilityIdentifier("store.steam.guard")
            Button("Submit code"){model.send("storeGuard",value:guardCode);guardCode=""}.accessibilityIdentifier("store.steam.submitGuard")
        } else if phase=="ready" {
            HStack{Text(steam.account ?? "Signed in");Spacer();Button("Sign out"){model.send("storeLogout")}.disabled(working)}
            if steam.owned==true {
                HStack{Text("Terraria version / Steam branch").font(.headline);Spacer();Button("Refresh versions"){model.send("storeBranches")}.disabled(state.loading==true)}
                if !(state.branches ?? []).isEmpty {
                    Picker("Version",selection:$branch){ForEach(state.branches ?? []){item in Text(item.name+" · build "+item.build).tag(item.id)}}.pickerStyle(.menu).accessibilityIdentifier("store.steam.version")
                    if let selected=(state.branches ?? []).first(where:{$0.id==branch}) {
                        if !selected.description.isEmpty {Text(selected.description).font(.caption)}
                        DisclosureGroup("Advanced: exact depot manifests") {
                            Text("Steam publishes branches, not a complete history of every patch. For an older owned build, enter a JSON object mapping these depot IDs to manifest IDs. Steam must authorize each manifest.").font(.caption)
                            ForEach(selected.depots,id:\.id){depot in Text("Depot \(depot.id): \(depot.manifest)").font(.caption.monospaced()).textSelection(.enabled)}
                            TextField("{\"105603\":\"manifest ID\"}",text:$manifestOverrides,axis:.vertical).textInputAutocapitalization(.never).autocorrectionDisabled().textFieldStyle(.roundedBorder)
                        }
                        Button("Download Terraria"){model.send("storeInstallSteam",id:branch,value:manifestOverrides)}.disabled(working).buttonStyle(.borderedProminent).accessibilityIdentifier("store.steam.download")
                    }
                }
                Text("Downloads use the macOS depots, verify every file, and require Terraria ownership. Historical manifests may be unavailable or denied by Steam.").font(.caption).foregroundStyle(.secondary)
            }
        } else {ProgressView();Button("Cancel sign-in"){model.send("storeLogout")}}
        if let diagnostics=steam.diagnostics,!diagnostics.isEmpty {DisclosureGroup("Connection diagnostics"){Text(diagnostics).font(.caption.monospaced()).textSelection(.enabled)}}
    }
    @ViewBuilder var releaseSection:some View {
        HStack{Text("tModLoader · GitHub releases").font(.title3.bold());Spacer();Button("Refresh releases"){model.send("storeReleases",id:"1")}.disabled(state.loading==true).accessibilityIdentifier("store.tml.refresh")}
        Text("tML includes its own Terraria engine; the installed PC game supplies assets. Releases are prepared automatically on this device, including compatible PocketUIBridge hooks. Patch targets and bridge APIs are checked before activation.").font(.caption).foregroundStyle(.secondary)
        HStack{TextField("Release tag, e.g. v2026.03.3.0",text:$releaseTag).textInputAutocapitalization(.never).autocorrectionDisabled().textFieldStyle(.roundedBorder);Button("Download tag"){model.send("storeInstallTml",id:releaseTag)}.disabled(working||releaseTag.isEmpty)}
        if state.loading==true{ProgressView()}
        ForEach(state.releases ?? []){release in
            HStack {
                VStack(alignment:.leading,spacing:4){Text(release.name).fontWeight(.medium);Text((release.preview ? "Preview · ":"")+(release.supported ? "Automatic iOS preparation":"Legacy runtime preparation")+" · "+ByteCountFormatter.string(fromByteCount:release.size,countStyle:.file)).font(.caption).foregroundStyle(.secondary)}
                Spacer();Button("Download"){model.send("storeInstallTml",id:release.id)}.disabled(working).accessibilityIdentifier("store.tml.download.\(release.id)")
            }.padding(.vertical,6)
        }
        HStack{Button("Previous"){model.send("storeReleases",id:String(max(1,(state.releasePage ?? 1)-1)))}.disabled((state.releasePage ?? 1)<=1||state.loading==true);Text("Page \(state.releasePage ?? 1)");Button("Next"){model.send("storeReleases",id:String((state.releasePage ?? 1)+1))}.disabled(state.moreReleases==false||state.loading==true)}
    }
}
