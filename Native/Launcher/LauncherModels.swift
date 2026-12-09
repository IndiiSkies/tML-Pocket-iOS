import Foundation

struct LauncherGame: Codable, Identifiable {
    let id: String
    let title: String
    let folder: String
    let prepared: Bool
    let legacy: Bool
    let terraria: Bool
}

struct LauncherSetting: Codable, Identifiable {
    let id: String
    let title: String
    let group: String
    let value: String
    let options: [String]
}

struct LauncherSnapshot: Codable {
    var games: [LauncherGame] = []
    var selectedID = ""
    var bundledPreviewID = ""
    var settings: [LauncherSetting] = []
    var busy = false
    var launching = false
    var message = ""
    var jitAvailable = false
    var jitEnabled = false
    var runtime = "JITless"
    var name = "tModLoader Preview"
    var version = ""
    var dataLocation = ""
}

