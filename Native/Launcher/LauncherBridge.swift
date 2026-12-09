import SwiftUI
import UIKit

public typealias LauncherCallback = @convention(c) (UnsafePointer<CChar>?, UnsafeMutableRawPointer?) -> Void

@MainActor
final class LauncherModel: ObservableObject {
    @Published var state = LauncherSnapshot()
    @Published var error: String?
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
final class PocketHostingController: UIHostingController<PocketLauncherView> {
    let model: LauncherModel
    init(callback: LauncherCallback?, context: UnsafeMutableRawPointer?) {
        let model = LauncherModel()
        model.callback = callback
        model.context = context
        self.model = model
        super.init(rootView: PocketLauncherView(model: model))
        view.backgroundColor = .clear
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
    }
}

@_cdecl("ral_launcher_disconnect")
public func launcherDisconnect(_ pointer: UnsafeMutableRawPointer) {
    MainActor.assumeIsolated {
        let controller = Unmanaged<PocketHostingController>.fromOpaque(pointer).takeUnretainedValue()
        controller.model.callback = nil
        controller.model.context = nil
    }
}
