import SwiftUI
import UIKit

public typealias LauncherCallback = @convention(c) (UnsafePointer<CChar>?, UnsafeMutableRawPointer?) -> Void

@MainActor
final class LauncherModel: ObservableObject {
    @Published var state = LauncherSnapshot()
    @Published var error: String?
    @Published var interfaceOrientation: UIInterfaceOrientation = .unknown
    @Published var invertedPortrait = false
    var callback: LauncherCallback?
    var context: UnsafeMutableRawPointer?
    var selected: LauncherGame? { state.games.first { $0.id == state.selectedID } }

    func send(_ type: String, id: String = "", value: String = "") {
        guard !state.busy, let callback else { return }
        do {
            let data = try JSONSerialization.data(withJSONObject: ["type": type, "id": id, "value": value])
            guard let json = String(data: data, encoding: .utf8) else { return }
            json.withCString { callback($0, context) }
        } catch { self.error = error.localizedDescription }
    }

    func update(_ json: String) {
        do { state = try JSONDecoder().decode(LauncherSnapshot.self, from: Data(json.utf8)) }
        catch { self.error = "Couldn’t read launcher state: \(error.localizedDescription)" }
    }
}

@MainActor
final class PocketHostingController: UIHostingController<PocketLocalizedLauncher> {
    let model: LauncherModel
    private var appearanceObserver:NSObjectProtocol?
    private var orientationObserver:NSObjectProtocol?
    init(callback: LauncherCallback?, context: UnsafeMutableRawPointer?) {
        let model = LauncherModel()
        model.callback = callback
        model.context = context
        self.model = model
        super.init(rootView: PocketLocalizedLauncher(model: model))
        view.backgroundColor = .clear
        appearanceObserver=NotificationCenter.default.addObserver(forName:UserDefaults.didChangeNotification,object:nil,queue:.main) { [weak self] _ in
            Task { @MainActor in self?.applyAppearance() }
        }
        UIDevice.current.beginGeneratingDeviceOrientationNotifications()
        orientationObserver=NotificationCenter.default.addObserver(forName:UIDevice.orientationDidChangeNotification,object:nil,queue:.main) { [weak self] _ in
            Task { @MainActor in self?.updateOrientation() }
        }
        applyAppearance()
    }
    private func applyAppearance() {
        let mode=UserDefaults.standard.string(forKey:"PocketLauncher.theme") ?? "System"
        let style:UIUserInterfaceStyle = mode == "Dark" ? .dark : mode == "Light" ? .light : .unspecified
        overrideUserInterfaceStyle=style
        parent?.overrideUserInterfaceStyle=style
    }
    deinit {
        if let appearanceObserver {NotificationCenter.default.removeObserver(appearanceObserver)}
        if let orientationObserver {NotificationCenter.default.removeObserver(orientationObserver)}
    }
    override var supportedInterfaceOrientations: UIInterfaceOrientationMask { .all }
    func updateOrientation() {
        let sceneOrientation = view.window?.windowScene?.interfaceOrientation ?? .unknown
        if !model.state.launching && UIDevice.current.orientation == .portraitUpsideDown && sceneOrientation.isLandscape {
            view.window?.windowScene?.requestGeometryUpdate(.iOS(interfaceOrientations: .portrait))
            return
        }
        // Notched iPhones exclude native upside-down scene rotation. Rotate
        // the launcher window, including native menus. Reset it before gameplay.
        let inverted = !model.state.launching && sceneOrientation == .portrait && UIDevice.current.orientation == .portraitUpsideDown
        if model.invertedPortrait != inverted {model.invertedPortrait = inverted}
        let transform = inverted ? CGAffineTransform(rotationAngle: .pi) : .identity
        if view.window?.transform != transform {
            view.window?.transform = transform
            view.setNeedsLayout()
        }
        let orientation: UIInterfaceOrientation = inverted ? .portraitUpsideDown : sceneOrientation
        if model.interfaceOrientation != orientation { model.interfaceOrientation = orientation }
    }
    override func viewDidAppear(_ animated: Bool) {
        super.viewDidAppear(animated)
        updateOrientation()
        applyAppearance()
    }
    override func viewWillTransition(to size: CGSize, with coordinator: UIViewControllerTransitionCoordinator) {
        view.window?.transform = .identity
        super.viewWillTransition(to: size, with: coordinator)
        coordinator.animate(alongsideTransition: nil) { [weak self] _ in self?.updateOrientation() }
    }
    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("Not supported") }
}

// The .NET owner calls all exports on UIKit's main thread. Ownership of the
// retained UIViewController transfers to its managed UIViewController wrapper.
@_cdecl("ral_launcher_create")
public func launcherCreate(_ callback: LauncherCallback?, _ context: UnsafeMutableRawPointer?) -> UnsafeMutableRawPointer {
    let address = MainActor.assumeIsolated {
        UInt(bitPattern: Unmanaged.passRetained(PocketHostingController(callback: callback, context: context)).toOpaque())
    }
    return UnsafeMutableRawPointer(bitPattern: address)!
}

@_cdecl("ral_launcher_update")
public func launcherUpdate(_ pointer: UnsafeMutableRawPointer, _ json: UnsafePointer<CChar>) {
    MainActor.assumeIsolated {
        let controller = Unmanaged<PocketHostingController>.fromOpaque(pointer).takeUnretainedValue()
        controller.model.update(String(cString: json))
        controller.updateOrientation()
    }
}

@_cdecl("ral_launcher_disconnect")
public func launcherDisconnect(_ pointer: UnsafeMutableRawPointer) {
    MainActor.assumeIsolated {
        let controller = Unmanaged<PocketHostingController>.fromOpaque(pointer).takeUnretainedValue()
        controller.view.window?.transform = .identity
        controller.model.callback = nil
        controller.model.context = nil
    }
}
