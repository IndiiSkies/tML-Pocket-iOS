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
    var settings: [LauncherSetting] = []
    var busy = false
    var launching = false
    var message = ""
    var jitAvailable = false
    var jitEnabled = false
    var runtime = "JITless"
    var runtimeModes = ["JITless"]
    var discordPresence = "Unavailable"
    var runtimeNote = ""
    var modsError = ""
    var mods: [LauncherMod] = []
    var name = "tModLoader Preview"
    var version = ""
    var store = "{}"
    var workshop = "{}"
    var workshopLoader = ""
    var dataLocation = ""
}

struct LauncherMod: Codable, Identifiable {
    let id: String
    let name: String
    let bytes: Int64
    let internalName: String
    let version: String
    let enabled: Bool
    let locked: Bool
    let error: String?
    let dependencies: [String]
}

