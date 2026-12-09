import UIKit

private let cOrientationCallback: TmlIosOrientationCallback = { landscape in
    let apply: () -> Void = {
        AppDelegate.orientationLock = (landscape != 0) ? .landscape : .allButUpsideDown
    }
    if Thread.isMainThread {
        apply()
    } else {
        DispatchQueue.main.async(execute: apply)
    }
}

@main
final class AppDelegate: UIResponder, UIApplicationDelegate {
    static var orientationLock: UIInterfaceOrientationMask = .allButUpsideDown
    var window: UIWindow?

    func application(
        _ application: UIApplication,
        didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]? = nil
    ) -> Bool {
        tml_ios_set_orientation_callback(cOrientationCallback)
        let win = UIWindow(frame: UIScreen.main.bounds)
        let uiIndex = Bundle.main.resourceURL?.appendingPathComponent("ui/index.html")
        if let uiIndex = uiIndex, FileManager.default.fileExists(atPath: uiIndex.path) {
            win.rootViewController = WebLauncherViewController()
        } else {
            let nav = UINavigationController(rootViewController: LauncherViewController())
            nav.navigationBar.prefersLargeTitles = false
            win.rootViewController = nav
        }
        win.makeKeyAndVisible()
        self.window = win
        return true
    }

    func application(
        _ application: UIApplication,
        supportedInterfaceOrientationsFor window: UIWindow?
    ) -> UIInterfaceOrientationMask {
        return AppDelegate.orientationLock
    }
}
