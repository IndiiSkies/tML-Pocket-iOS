import SwiftUI
import Foundation

// Read this project's shipped notices, never the Android web UI license catalog.
struct PocketLicenseDocument: Identifiable {
    let title: String
    let path: String
    var id: String { path }
    var text: String {
        guard let root = Bundle.main.resourceURL else { return "The application resource folder is unavailable." }
        do { return try String(contentsOf: root.appendingPathComponent(path), encoding: .utf8) }
        catch { return "Could not read bundled license \(path): \(error.localizedDescription)" }
    }

    static var bundled: [PocketLicenseDocument] {
        var documents = [PocketLicenseDocument(title: "TMLPocket — GNU GPL version 3", path: "LICENSE")]
        guard let root = Bundle.main.resourceURL else { return documents }
        let folder = root.appendingPathComponent("Assets/Notices")
        let notices = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.isRegularFileKey])) ?? []
        documents += notices.filter { (try? $0.resourceValues(forKeys:[.isRegularFileKey]).isRegularFile) == true }
            .sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
            .map { PocketLicenseDocument(title:$0.deletingPathExtension().lastPathComponent, path:"Assets/Notices/" + $0.lastPathComponent) }
        documents += [
            PocketLicenseDocument(title:"Pocket controls — upstream GPLv3",path:"Assets/PocketControls/UPSTREAM-LICENSE.txt"),
            PocketLicenseDocument(title:"Pixelarticons",path:"Assets/PocketControls/pixelarticons-license.txt")
        ]
        return documents
    }
}

struct PocketLicenseContents: View {
    @Environment(\.launcherText) private var launcherText
    let name: String
    let version: String
    private let documents = PocketLicenseDocument.bundled

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            Text(name).font(.title2.bold())
            Text("iOS · \(version)").foregroundStyle(.secondary)
            Text(launcherText("This iOS port retains the project’s GPLv3 license. The following texts are included with this launcher and remain available without a network connection."))
            Text(launcherText("Project license and bundled notices")).font(.headline)
            ForEach(documents) { document in
                NavigationLink {
                    ScrollView {
                        Text(document.text).font(.system(size:12,design:.monospaced))
                            .textSelection(.enabled).frame(maxWidth:.infinity,alignment:.leading).padding(20)
                    }.navigationTitle(document.title).navigationBarTitleDisplayMode(.inline)
                        .accessibilityIdentifier("about.licenseText")
                } label: {
                    HStack {
                        Text(document.title).multilineTextAlignment(.leading)
                        Spacer()
                        Image(systemName:"chevron.right").font(.caption)
                    }.padding(.vertical,10).contentShape(Rectangle())
                }.accessibilityIdentifier("about.license." + document.path)
                Divider()
            }
        }.accessibilityIdentifier("about.nativeLicenses")
    }
}

// The older library screen can open the same native license content.
@_cdecl("ral_launcher_licenses_create")
public func launcherLicensesCreate() -> UnsafeMutableRawPointer {
    let address = MainActor.assumeIsolated {
        let name=Bundle.main.object(forInfoDictionaryKey:"CFBundleDisplayName") as? String ?? "TMLPocket"
        let version=Bundle.main.object(forInfoDictionaryKey:"CFBundleShortVersionString") as? String ?? ""
        let build=Bundle.main.object(forInfoDictionaryKey:"CFBundleVersion") as? String ?? ""
        let launcherText = LauncherText.cachedSelection()
        let controller=UIHostingController(rootView:NavigationStack {
            ScrollView {PocketLicenseContents(name:name,version:"\(version) / build \(build)").padding(24)}
                .navigationTitle(launcherText("About & licenses")).navigationBarTitleDisplayMode(.inline)
        }.environment(\.launcherText, launcherText))
        return UInt(bitPattern: Unmanaged.passRetained(controller).toOpaque())
    }
    return UnsafeMutableRawPointer(bitPattern: address)!
}
