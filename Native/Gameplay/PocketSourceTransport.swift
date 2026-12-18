import Foundation

// One ordered file channel shared by every engine version. UIKit never waits
// for file metadata, directory enumeration or atomic file replacement.
final class PocketSourceTransport: @unchecked Sendable {
    struct Snapshot: @unchecked Sendable {
        let layout: Data
        let modified: Date
        let craftSearch: Data?
    }
    private let queue = DispatchQueue(label: "PocketSourceTransport", qos: .userInitiated)
    private let root: URL
    private let session: String
    private let connection: String
    private var closed = false
    private var queueReady = false
    private var cachedSnapshot:Snapshot?
    private var renewed = Date.distantPast
    private struct Packet: Sendable {let text:String;let sequence:Int64;let move:Bool;let contact:Int}
    private let packetLock=NSLock()
    private var packets:[Packet]=[]
    private var draining=false
    init(root: URL, session: String, connection: String) {
        self.root = root; self.session = session; self.connection = connection
    }
    func poll(_ completion: @escaping @Sendable (Snapshot?) -> Void) {
        queue.async {
            guard !self.closed else { self.cachedSnapshot=nil;completion(nil); return }
            do {
                let sessionURL=self.root.appendingPathComponent("ui-session")
                guard try sessionURL.resourceValues(forKeys:[.fileSizeKey]).fileSize==32,
                      try String(contentsOf:sessionURL,encoding:.utf8)==self.session else {
                    self.cachedSnapshot=nil;completion(nil);return
                }
            } catch {self.cachedSnapshot=nil;completion(nil);return}
            do {
                let url = self.root.appendingPathComponent("ui-control-layout.json")
                let properties = try url.resourceValues(forKeys: [.fileSizeKey, .contentModificationDateKey])
                guard let size = properties.fileSize, size <= 1024 * 1024,
                      let date = properties.contentModificationDate, abs(date.timeIntervalSinceNow) < 2 else { self.cachedSnapshot=nil;completion(nil); return }
                let data = try Data(contentsOf: url)
                guard data.count <= 1024 * 1024 else { self.cachedSnapshot=nil;completion(nil); return }
                let search = self.root.appendingPathComponent("ui-craft-search.json")
                var craft: Data?
                if let size = try? search.resourceValues(forKeys: [.fileSizeKey]).fileSize, size <= 8192 {
                    let bytes = try Data(contentsOf: search)
                    if bytes.count <= 8192 { craft = bytes }
                }
                let value=Snapshot(layout:data,modified:date,craftSearch:craft)
                self.cachedSnapshot=value;completion(value)
            } catch {
                // Older peers replace layouts with delete+move. A reader can
                // observe that brief gap; retain only an unexpired snapshot,
                // after independently validating the current session above.
                if let value=self.cachedSnapshot,abs(value.modified.timeIntervalSinceNow)<2 {completion(value)}
                else {self.cachedSnapshot=nil;completion(nil)}
            }
        }
    }
    func renew(_ completion: @escaping @Sendable (Bool) -> Void) {
        queue.async {
            guard !self.closed else { completion(false); return }
            // The peer accepts a two-second lease. Four heartbeats per second
            // leave ample expiry margin without 120 atomic writes every second.
            if Date().timeIntervalSince(self.renewed) < 0.25 { completion(true); return }
            do {
                guard try String(contentsOf:self.root.appendingPathComponent("ui-session"),encoding:.utf8)==self.session else {completion(false);return}
                try Data((self.session + "|" + self.connection).utf8).write(to: self.root.appendingPathComponent("ui-touch-lease"), options: .atomic)
                try Data(self.session.utf8).write(to: self.root.appendingPathComponent("ui-touch-ready"), options: .atomic)
                self.renewed = Date(); completion(true)
            } catch { completion(false) }
        }
    }
    private func removeOwnedLease() {
        let lease=root.appendingPathComponent("ui-touch-lease")
        if (try? String(contentsOf:lease,encoding:.utf8)) == session+"|"+connection {
            try? FileManager.default.removeItem(at:lease)
            let ready=root.appendingPathComponent("ui-touch-ready")
            if (try? String(contentsOf:ready,encoding:.utf8)) == session {try? FileManager.default.removeItem(at:ready)}
        }
        renewed = .distantPast
    }
    func revoke() { queue.async { self.cachedSnapshot=nil;self.removeOwnedLease() } }
    func close() { queue.async { self.closed = true; self.removeOwnedLease() } }
    func send(_ packet:String,sequence:Int64,move:Bool,contact:Int=0) {
        packetLock.lock();defer{packetLock.unlock()}
        // Intermediate positions may coalesce; press/release/cancel edges never
        // do. Append the latest position to preserve global sequence ordering.
        if move,let index=packets.lastIndex(where:{$0.contact==contact}),packets[index].move {packets.remove(at:index)}
        guard packets.count < (move ? 192:256) else{return}
        packets.append(Packet(text:packet,sequence:sequence,move:move,contact:contact))
        if !draining {draining=true;queue.async {self.drain()}}
    }
    private func drain() {
        for _ in 0..<32 {
            packetLock.lock()
            if closed {packets.removeAll()}
            guard !packets.isEmpty else {draining=false;packetLock.unlock();return}
            let packet=packets.removeFirst();packetLock.unlock()
            do {
                let path=root.appendingPathComponent("ui-touch-input",isDirectory:true)
                if !queueReady {try FileManager.default.createDirectory(at:path,withIntermediateDirectories:true);queueReady=true}
                let count=try FileManager.default.contentsOfDirectory(atPath:path.path).count
                guard count < (packet.move ? 192:256) else{continue}
                try Data(packet.text.utf8).write(to:path.appendingPathComponent(String(format:"%020lld.txt",packet.sequence)),options:.atomic)
            } catch {NSLog("Pocket native touch: %@",String(describing:error))}
        }
        queue.async {self.drain()}
    }
    func writeCraftResult(_ data: Data) {
        queue.async {
            guard !self.closed else { return }
            do { try data.write(to: self.root.appendingPathComponent("ui-craft-search-result.json"), options: .atomic) }
            catch { NSLog("Pocket crafting search: %@", String(describing: error)) }
        }
    }
}
