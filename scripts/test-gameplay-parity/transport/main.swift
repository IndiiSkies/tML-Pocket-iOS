import Foundation
let root = FileManager.default.temporaryDirectory.appendingPathComponent("pocket-native-transport-" + UUID().uuidString)
try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
defer { try? FileManager.default.removeItem(at: root) }
let session = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
try session.write(to: root.appendingPathComponent("ui-session"), atomically: true, encoding: .utf8)
let client = try PocketGameplayTransport(root: root)
let first = try client.send("settings", category: 3)
let next = try client.send("change", category: 3, key: "Music", value: 0.25)
precondition(next > first)
let files = try FileManager.default.contentsOfDirectory(at: root.appendingPathComponent("ui-requests"), includingPropertiesForKeys: nil).sorted { $0.lastPathComponent < $1.lastPathComponent }
precondition(files.count == 2)
let request = try JSONDecoder().decode(PocketGameplayRequest.self, from: Data(contentsOf: files[1]))
precondition(request.session == session && request.key == "Music" && request.value == 0.25 && request.sequence == next)
let snapshotURL = root.appendingPathComponent("ui-state.json")
func write(_ override: [String: Any] = [:]) throws {
    var snapshot: [String: Any] = ["version": 2, "session": session, "acknowledged": next, "page": "settings", "category": 3, "wanted": 1.0, "world": true, "items": [["id": "Music", "label": "Music", "kind": "Slider", "value": 0.25, "min": 0, "max": 1, "display": "25%", "choices": [], "available": true]]]
    snapshot.merge(override) { _, replacement in replacement }
    try JSONSerialization.data(withJSONObject: snapshot).write(to: snapshotURL, options: .atomic)
}
try write()
let snapshot = try client.snapshot()
precondition(snapshot.acknowledged == next && snapshot.items[0].value == 0.25)
let bestiarySequence = try client.send("bestiary")
let bestiaryRequests = try FileManager.default.contentsOfDirectory(at:root.appendingPathComponent("ui-requests"),includingPropertiesForKeys:nil)
let bestiaryRequest = try bestiaryRequests.map { try JSONDecoder().decode(PocketGameplayRequest.self,from:Data(contentsOf:$0)) }.first { $0.sequence == bestiarySequence }
precondition(bestiaryRequest?.action == "bestiary", "Bestiary must reach the bridge instead of failing in the native transport")
do { _ = try client.send("arbitrary"); fatalError("Accepted unknown action") } catch PocketGameplayTransportError.invalidRequest {}
do { _ = try client.send("change", value: .infinity); fatalError("Accepted non-finite input") } catch PocketGameplayTransportError.invalidRequest {}
try write(["session": "stale"])
do { _ = try client.snapshot(); fatalError("Accepted a stale session") } catch PocketGameplayTransportError.invalidSnapshot {}
try write(["version": 3])
do { _ = try client.snapshot(); fatalError("Accepted a future protocol") } catch PocketGameplayTransportError.invalidSnapshot {}
try write()
try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -10)], ofItemAtPath: snapshotURL.path)
do { _ = try client.snapshot(); fatalError("Accepted an old snapshot") } catch PocketGameplayTransportError.staleSnapshot {}
try client.heartbeat()
let lease = try String(contentsOf: root.appendingPathComponent("ui-lease"), encoding: .utf8)
precondition(lease == session)
client.release()
precondition(!FileManager.default.fileExists(atPath: root.appendingPathComponent("ui-lease").path))
try "other-session".write(to: root.appendingPathComponent("ui-lease"), atomically: true, encoding: .utf8)
client.release()
precondition(FileManager.default.fileExists(atPath: root.appendingPathComponent("ui-lease").path))
let entry: [String:Any] = ["id":"1:1", "name":"Original player", "favorite":false, "life":100, "mana":20, "difficulty":"Classic", "difficultyColor":["r":255,"g":255,"b":255,"a":255], "extra":"01:00", "worldSize":"", "previewAsset":"BridgePreview/1:1"]
try write(["page":"selection", "selectionId":"1", "selectionWorld":false, "entries":[entry], "culture":"zh-Hans"])
let selectionSnapshot = try client.snapshot()
precondition(selectionSnapshot.entries?.first?.name == "Original player")
try write(["entries":[entry,entry]])
do { _ = try client.snapshot(); fatalError("Accepted duplicate selection identifiers") } catch PocketGameplayTransportError.invalidSnapshot {}
var invalid = entry; invalid["previewAsset"] = "../../arbitrary"
try write(["entries":[invalid]])
do { _ = try client.snapshot(); fatalError("Accepted non-engine preview path") } catch PocketGameplayTransportError.invalidSnapshot {}
_ = try client.send("selection", key:"1:1", value:4)
_ = try client.send("selection-present")
print("PASS: native request ordering, session isolation, acknowledgements, malformed/stale snapshot and request rejection")
