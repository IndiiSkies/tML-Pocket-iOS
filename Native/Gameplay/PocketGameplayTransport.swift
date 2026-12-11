import Foundation

struct PocketGameplayPayload: Decodable {
    let initialPage: String?
    let kind: String; let bridgeRoot: String; let fontRoot: String; let artworkRoot: String; let stringsRoot: String
}
struct PocketGameplaySnapshot: Decodable {
    var fontScale:Float? = nil
    var controls: PocketSourceControlsSnapshot? = nil
    let version: Int; let session: String; let acknowledged: Int64; let page: String
    let selectionId: String?; let selectionWorld: Bool?; let entries: [PocketSelectionEntry]?; let culture: String?; let present: Bool?
    let category: Int; let wanted: Float; let world: Bool; let paused: Bool?; let error: String?; let items: [PocketSetting]
}
struct PocketGameplayRequest: Codable {
    let version: Int; let session: String; let sequence: Int64; let action: String
    let category: Int; let key: String; let value: Float
}
enum PocketGameplayTransportError: Error { case invalidSession, staleSnapshot, invalidSnapshot, queueFull, invalidRequest }
final class PocketGameplayTransport {
    let root: URL
    let session: String
    private var sequence: Int64 = 0
    init(root: URL) throws {
        self.root = root
        let session = try String(contentsOf: root.appendingPathComponent("ui-session"), encoding: .utf8)
        guard session.count == 32, session.utf8.allSatisfy({ (48...57).contains($0) || (97...102).contains($0) }) else { throw PocketGameplayTransportError.invalidSession }
        self.session = session
    }
    func heartbeat() throws {
        try Data(session.utf8).write(to: root.appendingPathComponent("ui-lease"), options: .atomic)
    }
    func release() {
        let lease = root.appendingPathComponent("ui-lease")
        if (try? String(contentsOf: lease, encoding: .utf8)) == session { try? FileManager.default.removeItem(at: lease) }
    }
    func snapshot(now: Date = Date()) throws -> PocketGameplaySnapshot {
        let url = root.appendingPathComponent("ui-state.json")
        let properties = try url.resourceValues(forKeys: [.contentModificationDateKey, .fileSizeKey])
        guard let modified = properties.contentModificationDate, now.timeIntervalSince(modified) < 2,
              modified.timeIntervalSince(now) < 2 else { throw PocketGameplayTransportError.staleSnapshot }
        guard let count = properties.fileSize, count > 0, count <= 2 * 1024 * 1024 else { throw PocketGameplayTransportError.invalidSnapshot }
        let data = try Data(contentsOf: url)
        guard data.count <= 2 * 1024 * 1024 else { throw PocketGameplayTransportError.invalidSnapshot }
        let value = try JSONDecoder().decode(PocketGameplaySnapshot.self, from: data)
        guard value.version == 2, value.session == session, value.acknowledged >= 0,
              ["pause", "settings", "game", "fancy", "exit", "native", "touch-editor", "interface-editor", "selection"].contains(value.page), value.wanted.isFinite,
              value.items.count <= 256, Set(value.items.map(\.id)).count == value.items.count else { throw PocketGameplayTransportError.invalidSnapshot }
        if let entries = value.entries {
            guard entries.count <= 1024, Set(entries.map(\.id)).count == entries.count,
                  entries.allSatisfy({ $0.id.utf8.count <= 128 && $0.name.utf8.count <= 4096 && $0.previewAsset == "BridgePreview/" + $0.id && $0.difficulty.utf8.count <= 4096 && $0.extra.utf8.count <= 4096 && $0.worldSize.utf8.count <= 4096 }) else { throw PocketGameplayTransportError.invalidSnapshot }
        }
        for item in value.items {
            guard item.value.isFinite, item.min.isFinite, item.max.isFinite, item.min <= item.max,
                  item.label.utf8.count <= 4096, item.id.utf8.count <= 128, item.choices.count <= 256 else { throw PocketGameplayTransportError.invalidSnapshot }
            if item.kind == .slider && item.min == item.max { throw PocketGameplayTransportError.invalidSnapshot }
        }
        return value
    }
    @discardableResult func send(_ action: String, category: Int = 0, key: String = "", value: Float = 0) throws -> Int64 {
        guard ["pause", "settings", "change", "back", "resume", "achievements", "bestiary", "save-exit", "tick", "native", "touch-editor", "interface-editor", "selection", "selection-present", "controls", "controls-apply", "interface-editor", "interface-apply", "interface-cancel"].contains(action), value.isFinite, key.utf8.count <= 128 else { throw PocketGameplayTransportError.invalidRequest }
        let queue = root.appendingPathComponent("ui-requests", isDirectory: true)
        try FileManager.default.createDirectory(at: queue, withIntermediateDirectories: true)
        guard try FileManager.default.contentsOfDirectory(atPath: queue.path).count < 64 else { throw PocketGameplayTransportError.queueFull }
        // Same ordering on both VMs; no DateTime epoch conversion is required.
        sequence = max(sequence + 1, Int64(Date().timeIntervalSince1970 * 1_000_000))
        let request = PocketGameplayRequest(version: 2, session: session, sequence: sequence, action: action, category: category, key: key, value: value)
        let data = try JSONEncoder().encode(request)
        guard data.count <= 4096 else { throw PocketGameplayTransportError.invalidRequest }
        try data.write(to: queue.appendingPathComponent(String(format: "%020lld.json", sequence)), options: .atomic)
        return sequence
    }
}
