import Foundation
final class Box<T>: @unchecked Sendable {
    private let lock=NSLock()
    private var storage:T
    init(_ value:T){storage=value}
    var value:T {get {lock.lock();defer{lock.unlock()};return storage} set {lock.lock();defer{lock.unlock()};storage=newValue}}
}
let root=FileManager.default.temporaryDirectory.appendingPathComponent("pocket-source-"+UUID().uuidString)
try FileManager.default.createDirectory(at:root,withIntermediateDirectories:true)
defer {try? FileManager.default.removeItem(at:root)}
let session=String(repeating:"a",count:32), connection=String(repeating:"b",count:32)
try Data(session.utf8).write(to:root.appendingPathComponent("ui-session"))
let layout=root.appendingPathComponent("ui-control-layout.json")
try Data("{}".utf8).write(to:layout)
let worker=PocketSourceTransport(root:root,session:session,connection:connection)
func poll()->PocketSourceTransport.Snapshot? {
    let done=DispatchSemaphore(value:0);let result=Box<PocketSourceTransport.Snapshot?>(nil)
    worker.poll { value in precondition(!Thread.isMainThread);result.value=value;done.signal() }
    precondition(done.wait(timeout:.now()+3) == .success);return result.value
}
func renew()->Bool {
    let done=DispatchSemaphore(value:0);let result=Box(false)
    worker.renew {value in precondition(!Thread.isMainThread);result.value=value;done.signal()}
    precondition(done.wait(timeout:.now()+3) == .success);return result.value
}
precondition(poll()?.layout==Data("{}".utf8));precondition(renew())
// A legacy delete+move publication gap must not cancel a current touch.
try FileManager.default.removeItem(at:layout);precondition(poll()?.layout==Data("{}".utf8))
try Data("{}".utf8).write(to:layout)
let lease=root.appendingPathComponent("ui-touch-lease")
let text=try String(contentsOf:lease,encoding:.utf8);precondition(text==session+"|"+connection)
let first=try lease.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate
precondition(renew());let second=try lease.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate;precondition(second==first)
worker.send("press",sequence:1,move:false);worker.send("move",sequence:2,move:true);worker.send("release",sequence:3,move:false);_ = poll()
let packets=try FileManager.default.contentsOfDirectory(at:root.appendingPathComponent("ui-touch-input"),includingPropertiesForKeys:nil).sorted{$0.lastPathComponent<$1.lastPathComponent}
let values=try packets.map{try String(contentsOf:$0,encoding:.utf8)}
precondition(values==["press","move","release"])
// Hold the worker to reproduce a slow filesystem. New positions coalesce while
// both fingers' edges retain global sequence order.
let entered=DispatchSemaphore(value:0),release=DispatchSemaphore(value:0)
worker.poll {_ in entered.signal();_ = release.wait(timeout:.now()+3)}
precondition(entered.wait(timeout:.now()+3) == .success)
worker.send("down-a",sequence:4,move:false,contact:1)
worker.send("down-b",sequence:5,move:false,contact:2)
worker.send("old-a",sequence:6,move:true,contact:1)
worker.send("move-b",sequence:7,move:true,contact:2)
worker.send("older-a",sequence:8,move:true,contact:1)
worker.send("up-b",sequence:9,move:false,contact:2)
worker.send("move-a",sequence:10,move:true,contact:1)
worker.send("up-a",sequence:11,move:false,contact:1)
release.signal();_ = poll()
let coalesced=try FileManager.default.contentsOfDirectory(at:root.appendingPathComponent("ui-touch-input"),includingPropertiesForKeys:nil).filter{$0.lastPathComponent>"00000000000000000003.txt"}.sorted{$0.lastPathComponent<$1.lastPathComponent}
let coalescedValues=try coalesced.map{try String(contentsOf:$0,encoding:.utf8)}
precondition(coalescedValues==["down-a","down-b","move-b","up-b","move-a","up-a"])
try FileManager.default.setAttributes([.modificationDate:Date().addingTimeInterval(-3)],ofItemAtPath:layout.path);precondition(poll()==nil)
try Data(String(repeating:"c",count:32).utf8).write(to:root.appendingPathComponent("ui-session"));precondition(poll()==nil)
// Closing an old connection must not remove a newer peer's lease.
try Data((session+"|"+String(repeating:"d",count:32)).utf8).write(to:lease)
worker.close();_ = poll();precondition(FileManager.default.fileExists(atPath:lease.path));precondition(FileManager.default.fileExists(atPath:root.appendingPathComponent("ui-touch-ready").path));precondition(!renew())
print("PASS background source transport: snapshots, session/expiry, ordered fast taps, bounded heartbeat, ownership-safe close")
