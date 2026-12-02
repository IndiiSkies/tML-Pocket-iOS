import UIKit
import UniformTypeIdentifiers

private weak var gActiveLauncher: LauncherViewController?

private let cLogCallback: TmlIosLogCallback = { priority, msgPtr in
    guard let msgPtr = msgPtr else { return }
    let text = String(cString: msgPtr)
    let prefix = priority >= 6 ? "[ERR] " : ""
    DispatchQueue.main.async {
        gActiveLauncher?.appendLog(prefix + text)
    }
}

private let cStatusCallback: TmlIosStatusCallback = { titlePtr, detailPtr, progress in
    let title = titlePtr.map { String(cString: $0) } ?? ""
    let detail = detailPtr.map { String(cString: $0) } ?? ""
    let update: () -> Void = {
        gActiveLauncher?.updateStartupOverlay(title: title, detail: detail, progress: Int(progress))
    }
    if Thread.isMainThread {
        update()
    } else {
        DispatchQueue.main.async(execute: update)
    }
}

private let cHideStatusCallback: TmlIosHideStatusCallback = {
    let hide: () -> Void = {
        gActiveLauncher?.hideStartupOverlay()
    }
    if Thread.isMainThread {
        hide()
    } else {
        DispatchQueue.main.async(execute: hide)
    }
}

private let cToastCallback: TmlIosToastCallback = { msgPtr, _ in
    guard let msgPtr = msgPtr else { return }
    let text = String(cString: msgPtr)
    DispatchQueue.main.async {
        gActiveLauncher?.appendLog("[Toast] " + text)
    }
}

final class LauncherViewController: UIViewController, UIDocumentPickerDelegate {
    private enum ImportKind {
        case tmodloader
        case terrariaContent
    }

    private let scrollView = UIScrollView()
    private let stackView = UIStackView()

    private let jitBadge = UILabel()
    private let infoLabel = UILabel()
    private let modeControl = UISegmentedControl(items: ["RyuJIT (Fast)", "Interpreter (No JIT)"])
    private let wxControl = UISegmentedControl(items: ["W^X: RWX (0)", "W^X: Dual-Map (1)"])
    private let filesStatusLabel = UILabel()

    private let selfTestButton = UIButton(type: .system)
    private let importTmlButton = UIButton(type: .system)
    private let importContentButton = UIButton(type: .system)
    private let launchButton = UIButton(type: .system)
    private let logTextView = UITextView()

    private var startupOverlay: UIView?
    private var startupTitleLabel: UILabel?
    private var startupDetailLabel: UILabel?

    private var activeImport: ImportKind?
    private var logLines: [String] = []
    private var busy = false

    private var docsDir: URL {
        FileManager.default.urls(for: .documentDirectory, in: .userDomainMask)[0]
    }

    private var cacheDir: URL {
        FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0]
    }

    private var tmlDir: URL { docsDir.appendingPathComponent("games/tmodloader", isDirectory: true) }
    private var terrariaDir: URL { docsDir.appendingPathComponent("games/terraria", isDirectory: true) }

    override func viewDidLoad() {
        super.viewDidLoad()
        title = "tML Pocket iOS (PoC)"
        view.backgroundColor = .systemGroupedBackground

        navigationItem.rightBarButtonItems = [
            UIBarButtonItem(barButtonSystemItem: .action, target: self, action: #selector(shareLogs)),
            UIBarButtonItem(barButtonSystemItem: .refresh, target: self, action: #selector(refreshDiagnostics))
        ]

        gActiveLauncher = self
        tml_ios_set_callbacks(cLogCallback, cStatusCallback, cHideStatusCallback, cToastCallback)

        // Ensure Documents/games directories exist so they appear in the Apple Files app immediately.
        let fm = FileManager.default
        try? fm.createDirectory(at: tmlDir, withIntermediateDirectories: true)
        try? fm.createDirectory(at: terrariaDir.appendingPathComponent("Content", isDirectory: true), withIntermediateDirectories: true)
        try? fm.createDirectory(at: docsDir.appendingPathComponent("userdata", isDirectory: true), withIntermediateDirectories: true)

        buildUI()
        refreshDiagnostics()

        NotificationCenter.default.addObserver(
            self,
            selector: #selector(refreshDiagnostics),
            name: UIApplication.didBecomeActiveNotification,
            object: nil
        )
    }

    private func buildUI() {
        scrollView.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(scrollView)
        NSLayoutConstraint.activate([
            scrollView.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor),
            scrollView.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            scrollView.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            scrollView.bottomAnchor.constraint(equalTo: view.bottomAnchor)
        ])

        stackView.axis = .vertical
        stackView.spacing = 12
        stackView.translatesAutoresizingMaskIntoConstraints = false
        scrollView.addSubview(stackView)
        NSLayoutConstraint.activate([
            stackView.topAnchor.constraint(equalTo: scrollView.topAnchor, constant: 16),
            stackView.leadingAnchor.constraint(equalTo: scrollView.leadingAnchor, constant: 16),
            stackView.trailingAnchor.constraint(equalTo: scrollView.trailingAnchor, constant: -16),
            stackView.bottomAnchor.constraint(equalTo: scrollView.bottomAnchor, constant: -24),
            stackView.widthAnchor.constraint(equalTo: scrollView.widthAnchor, constant: -32)
        ])

        // 1. Diagnostics Card
        jitBadge.font = .boldSystemFont(ofSize: 15)
        jitBadge.textAlignment = .center
        jitBadge.layer.cornerRadius = 8
        jitBadge.layer.masksToBounds = true
        jitBadge.heightAnchor.constraint(equalToConstant: 36).isActive = true

        infoLabel.font = .monospacedSystemFont(ofSize: 12, weight: .regular)
        infoLabel.numberOfLines = 0
        infoLabel.textColor = .secondaryLabel

        modeControl.selectedSegmentIndex = 0
        wxControl.selectedSegmentIndex = 0

        stackView.addArrangedSubview(makeCard(title: "1. Device & Runtime Diagnostics", views: [
            jitBadge,
            infoLabel,
            modeControl,
            wxControl
        ]))

        // 2. Self-Test Card
        configureButton(selfTestButton, title: "Run Runtime & Metal Self-Test", color: .systemBlue)
        selfTestButton.addTarget(self, action: #selector(runSelfTest), for: .touchUpInside)

        let selfTestHint = UILabel()
        selfTestHint.text = "Tests CoreCLR 11, JIT, C bridge, MonoMod ARM64 hooks, SDL3/SDL2-compat, FNA3D Metal, and FAudio. No Terraria files required."
        selfTestHint.font = .systemFont(ofSize: 12)
        selfTestHint.textColor = .secondaryLabel
        selfTestHint.numberOfLines = 0

        stackView.addArrangedSubview(makeCard(title: "2. Vertical-Slice Verification", views: [
            selfTestHint,
            selfTestButton
        ]))

        // 3. Game Files & Launch Card
        filesStatusLabel.font = .monospacedSystemFont(ofSize: 12, weight: .regular)
        filesStatusLabel.numberOfLines = 0

        let filesHint = UILabel()
        filesHint.text = "Import ZIPs below or drop files via Apple Files app -> On My iPhone -> tML Pocket -> games/."
        filesHint.font = .systemFont(ofSize: 12)
        filesHint.textColor = .secondaryLabel
        filesHint.numberOfLines = 0

        configureButton(importTmlButton, title: "Import tModLoader .zip", color: .secondarySystemFill, titleColor: .label)
        importTmlButton.addTarget(self, action: #selector(importTmlTapped), for: .touchUpInside)

        configureButton(importContentButton, title: "Import Terraria Content .zip", color: .secondarySystemFill, titleColor: .label)
        importContentButton.addTarget(self, action: #selector(importContentTapped), for: .touchUpInside)

        configureButton(launchButton, title: "Launch tModLoader", color: .systemGreen)
        launchButton.addTarget(self, action: #selector(launchGameTapped), for: .touchUpInside)

        let importRow = UIStackView(arrangedSubviews: [importTmlButton, importContentButton])
        importRow.axis = .horizontal
        importRow.distribution = .fillEqually
        importRow.spacing = 8

        stackView.addArrangedSubview(makeCard(title: "3. Game Packages & Launch", views: [
            filesStatusLabel,
            filesHint,
            importRow,
            launchButton
        ]))

        // 4. Live Log Panel
        logTextView.font = .monospacedSystemFont(ofSize: 11, weight: .regular)
        logTextView.isEditable = false
        logTextView.backgroundColor = .black
        logTextView.textColor = .systemGreen
        logTextView.layer.cornerRadius = 8
        logTextView.heightAnchor.constraint(equalToConstant: 240).isActive = true

        let copyBtn = UIButton(type: .system)
        configureButton(copyBtn, title: "Copy Logs to Clipboard", color: .secondarySystemFill, titleColor: .label)
        copyBtn.addTarget(self, action: #selector(copyLogs), for: .touchUpInside)

        stackView.addArrangedSubview(makeCard(title: "4. Live Diagnostics Log", views: [
            logTextView,
            copyBtn
        ]))
    }

    private func makeCard(title: String, views: [UIView]) -> UIView {
        let card = UIView()
        card.backgroundColor = .secondarySystemGroupedBackground
        card.layer.cornerRadius = 12

        let inner = UIStackView()
        inner.axis = .vertical
        inner.spacing = 10
        inner.translatesAutoresizingMaskIntoConstraints = false

        let header = UILabel()
        header.text = title
        header.font = .boldSystemFont(ofSize: 15)
        inner.addArrangedSubview(header)
        views.forEach { inner.addArrangedSubview($0) }

        card.addSubview(inner)
        NSLayoutConstraint.activate([
            inner.topAnchor.constraint(equalTo: card.topAnchor, constant: 12),
            inner.leadingAnchor.constraint(equalTo: card.leadingAnchor, constant: 12),
            inner.trailingAnchor.constraint(equalTo: card.trailingAnchor, constant: -12),
            inner.bottomAnchor.constraint(equalTo: card.bottomAnchor, constant: -12)
        ])
        return card
    }

    private func configureButton(_ button: UIButton, title: String, color: UIColor, titleColor: UIColor = .white) {
        button.setTitle(title, for: .normal)
        button.setTitleColor(titleColor, for: .normal)
        button.titleLabel?.font = .boldSystemFont(ofSize: 14)
        button.backgroundColor = color
        button.layer.cornerRadius = 8
        button.heightAnchor.constraint(equalToConstant: 42).isActive = true
    }

    @objc private func refreshDiagnostics() {
        let jit = tml_ios_is_jit_enabled() != 0
        if jit {
            jitBadge.text = "JIT: ACTIVE (CS_DEBUGGED)"
            jitBadge.backgroundColor = UIColor.systemGreen.withAlphaComponent(0.2)
            jitBadge.textColor = .systemGreen
            modeControl.selectedSegmentIndex = 0
        } else {
            jitBadge.text = "JIT: INACTIVE — attach StikDebug / StikJIT"
            jitBadge.backgroundColor = UIColor.systemOrange.withAlphaComponent(0.2)
            jitBadge.textColor = .systemOrange
        }

        let availBytes = tml_ios_available_memory_bytes()
        let physBytes = tml_ios_physical_memory_bytes()
        let availGB = Double(availBytes) / (1024.0 * 1024.0 * 1024.0)
        let physGB = Double(physBytes) / (1024.0 * 1024.0 * 1024.0)
        let screen = UIScreen.main.nativeBounds.size

        infoLabel.text = String(
            format: "Device: %@ (iOS %@)\nDisplay: %.0fx%.0f px\nRAM Budget: %.2f GB available / %.2f GB physical\nBundle: %@",
            UIDevice.current.model,
            UIDevice.current.systemVersion,
            max(screen.width, screen.height),
            min(screen.width, screen.height),
            availGB,
            physGB,
            Bundle.main.bundleURL.lastPathComponent
        )

        let tmlDll = findTmlAssembly()
        let contentDir = findTerrariaContent()
        let tmlState = tmlDll.map { "READY (\($0.lastPathComponent))" } ?? "MISSING (games/tmodloader/tModLoader.dll)"
        let contentState = contentDir != nil ? "READY (Content/Images found)" : "MISSING (games/terraria/Content/Images)"
        filesStatusLabel.text = "tModLoader: \(tmlState)\nTerraria Content: \(contentState)"

        launchButton.isEnabled = !busy && tmlDll != nil && contentDir != nil
        launchButton.alpha = launchButton.isEnabled ? 1.0 : 0.45
    }

    private func findTmlAssembly() -> URL? {
        let fm = FileManager.default
        let direct = tmlDir.appendingPathComponent("tModLoader.dll")
        if fm.fileExists(atPath: direct.path) { return direct }
        if let items = try? fm.contentsOfDirectory(at: tmlDir, includingPropertiesForKeys: nil) {
            for item in items {
                let nested = item.appendingPathComponent("tModLoader.dll")
                if fm.fileExists(atPath: nested.path) { return nested }
            }
        }
        return nil
    }

    private func findTerrariaContent() -> URL? {
        let fm = FileManager.default
        let candidates = [
            terrariaDir.appendingPathComponent("Content", isDirectory: true),
            terrariaDir
        ]
        for candidate in candidates {
            let images = candidate.appendingPathComponent("Images", isDirectory: true)
            var isDir: ObjCBool = false
            if fm.fileExists(atPath: images.path, isDirectory: &isDir), isDir.boolValue {
                return candidate
            }
        }
        if let items = try? fm.contentsOfDirectory(at: terrariaDir, includingPropertiesForKeys: nil) {
            for item in items {
                for sub in [item, item.appendingPathComponent("Content", isDirectory: true)] {
                    let images = sub.appendingPathComponent("Images", isDirectory: true)
                    var isDir: ObjCBool = false
                    if fm.fileExists(atPath: images.path, isDirectory: &isDir), isDir.boolValue {
                        return sub
                    }
                }
            }
        }
        return nil
    }

    private func applyRuntimeToggles() -> Int32 {
        let interpMode: Int32 = modeControl.selectedSegmentIndex == 0 ? 0 : 3
        let wxValue = wxControl.selectedSegmentIndex == 0 ? "0" : "1"
        setenv("DOTNET_EnableWriteXorExecute", wxValue, 1)
        appendLog("[Launcher] Config: interpMode=\(interpMode), DOTNET_EnableWriteXorExecute=\(wxValue), jit=\(tml_ios_is_jit_enabled())")
        return interpMode
    }

    @objc private func runSelfTest() {
        guard !busy else { return }
        busy = true
        selfTestButton.isEnabled = false
        launchButton.isEnabled = false

        let interpMode = applyRuntimeToggles()
        let bundlePath = Bundle.main.bundlePath
        let docsPath = docsDir.path
        let cachePath = cacheDir.path

        appendLog("[Launcher] Starting Runtime & Metal Self-Test on main thread...")
        // Run after current UI tick so log text updates visibly before CoreCLR init.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) {
            let rc = tml_ios_run_selftest(bundlePath, docsPath, cachePath, interpMode)
            if rc == 0 {
                self.appendLog("[Launcher] Self-Test exited 0 (SUCCESS).")
            } else {
                let err = String(cString: tml_ios_last_error())
                self.appendLog("[Launcher] Self-Test exited \(rc). \(err)")
            }
            self.busy = false
            self.selfTestButton.isEnabled = true
            self.refreshDiagnostics()
        }
    }

    @objc private func launchGameTapped() {
        guard !busy, let tmlDll = findTmlAssembly(), let contentDir = findTerrariaContent() else { return }
        busy = true
        selfTestButton.isEnabled = false
        launchButton.isEnabled = false

        let interpMode = applyRuntimeToggles()
        let bundlePath = Bundle.main.bundlePath
        let docsPath = docsDir.path
        let cachePath = cacheDir.path

        updateStartupOverlay(title: "Launching tModLoader", detail: "Initializing CoreCLR & Metal...", progress: -1)
        appendLog("[Launcher] Launching \(tmlDll.path) with Content=\(contentDir.path)")

        DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) {
            let rc = tml_ios_launch_game(
                bundlePath,
                docsPath,
                cachePath,
                tmlDll.path,
                contentDir.path,
                interpMode
            )
            self.hideStartupOverlay()
            let err = String(cString: tml_ios_last_error())
            self.appendLog("[Launcher] Game process exited with code \(rc). \(err)")
            self.busy = false
            self.selfTestButton.isEnabled = true
            self.refreshDiagnostics()
        }
    }

    @objc private func importTmlTapped() {
        presentZipPicker(for: .tmodloader)
    }

    @objc private func importContentTapped() {
        presentZipPicker(for: .terrariaContent)
    }

    private func presentZipPicker(for kind: ImportKind) {
        activeImport = kind
        let picker = UIDocumentPickerViewController(forOpeningContentTypes: [UTType.zip], asCopy: true)
        picker.delegate = self
        picker.allowsMultipleSelection = false
        present(picker, animated: true)
    }

    func documentPicker(_ controller: UIDocumentPickerViewController, didPickDocumentsAt urls: [URL]) {
        guard let url = urls.first, let kind = activeImport else { return }
        let dest = (kind == .tmodloader) ? tmlDir : terrariaDir
        let label = (kind == .tmodloader) ? "tModLoader" : "Terraria Content"

        busy = true
        refreshDiagnostics()
        appendLog("[Import] Extracting \(url.lastPathComponent) -> \(dest.path)...")
        updateStartupOverlay(title: "Importing \(label)", detail: "Extracting archive...", progress: 0)

        DispatchQueue.global(qos: .userInitiated).async {
            do {
                let fm = FileManager.default
                if fm.fileExists(atPath: dest.path) {
                    try fm.removeItem(at: dest)
                }
                try fm.createDirectory(at: dest, withIntermediateDirectories: true)
                try ZipExtractor.extract(zipURL: url, to: dest) { done, total in
                    let pct = total > 0 ? (done * 100) / total : 0
                    DispatchQueue.main.async {
                        self.updateStartupOverlay(title: "Importing \(label)", detail: "\(done) / \(total) files", progress: pct)
                    }
                }
                DispatchQueue.main.async {
                    self.hideStartupOverlay()
                    self.appendLog("[Import] \(label) extraction complete.")
                    self.busy = false
                    self.refreshDiagnostics()
                }
            } catch {
                DispatchQueue.main.async {
                    self.hideStartupOverlay()
                    self.appendLog("[ERR] Import failed: \(error.localizedDescription)")
                    self.busy = false
                    self.refreshDiagnostics()
                }
            }
        }
    }

    func appendLog(_ line: String) {
        logLines.append(line)
        if logLines.count > 400 {
            logLines.removeFirst(logLines.count - 400)
        }
        logTextView.text = logLines.joined(separator: "\n")
        if !logTextView.text.isEmpty {
            let range = NSRange(location: max(0, logTextView.text.count - 1), length: 1)
            logTextView.scrollRangeToVisible(range)
        }
    }

    func updateStartupOverlay(title: String, detail: String, progress: Int) {
        if startupOverlay == nil {
            let overlay = UIView(frame: view.bounds)
            overlay.autoresizingMask = [.flexibleWidth, .flexibleHeight]
            overlay.backgroundColor = UIColor.black.withAlphaComponent(0.82)

            let spinner = UIActivityIndicatorView(style: .large)
            spinner.color = .white
            spinner.startAnimating()

            let tLabel = UILabel()
            tLabel.textColor = .white
            tLabel.font = .boldSystemFont(ofSize: 18)
            tLabel.textAlignment = .center

            let dLabel = UILabel()
            dLabel.textColor = .lightGray
            dLabel.font = .systemFont(ofSize: 14)
            dLabel.textAlignment = .center
            dLabel.numberOfLines = 0

            let box = UIStackView(arrangedSubviews: [spinner, tLabel, dLabel])
            box.axis = .vertical
            box.spacing = 12
            box.alignment = .center
            box.translatesAutoresizingMaskIntoConstraints = false
            overlay.addSubview(box)
            NSLayoutConstraint.activate([
                box.centerXAnchor.constraint(equalTo: overlay.centerXAnchor),
                box.centerYAnchor.constraint(equalTo: overlay.centerYAnchor),
                box.leadingAnchor.constraint(greaterThanOrEqualTo: overlay.leadingAnchor, constant: 24),
                box.trailingAnchor.constraint(lessThanOrEqualTo: overlay.trailingAnchor, constant: -24)
            ])

            view.addSubview(overlay)
            startupOverlay = overlay
            startupTitleLabel = tLabel
            startupDetailLabel = dLabel
        }

        startupTitleLabel?.text = title
        startupDetailLabel?.text = progress >= 0 ? "\(detail) (\(progress)%)" : detail
    }

    func hideStartupOverlay() {
        startupOverlay?.removeFromSuperview()
        startupOverlay = nil
        startupTitleLabel = nil
        startupDetailLabel = nil
    }

    @objc private func copyLogs() {
        UIPasteboard.general.string = fullLogReport()
        appendLog("[Launcher] Copied diagnostic log to clipboard.")
    }

    @objc private func shareLogs() {
        let report = fullLogReport()
        let ac = UIActivityViewController(activityItems: [report], applicationActivities: nil)
        ac.popoverPresentationController?.barButtonItem = navigationItem.rightBarButtonItems?.first
        present(ac, animated: true)
    }

    private func fullLogReport() -> String {
        var out = (infoLabel.text ?? "") + "\n" + (jitBadge.text ?? "") + "\n\n--- LOG ---\n"
        out += logLines.joined(separator: "\n")
        let runtimeLog = docsDir.appendingPathComponent("userdata/dotnet-runtime.log")
        if let fileText = try? String(contentsOf: runtimeLog, encoding: .utf8), !fileText.isEmpty {
            let tail = fileText.suffix(12000)
            out += "\n\n--- dotnet-runtime.log (tail) ---\n" + tail
        }
        return out
    }
}
