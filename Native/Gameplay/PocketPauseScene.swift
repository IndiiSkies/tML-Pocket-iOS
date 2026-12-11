import Foundation

enum PocketMobilePauseAction: String, CaseIterable {
    case resume = "Resume", invite = "Invite", controls = "Controls", settings = "Settings"
    case journey = "Journey", achievements = "Achievements", bestiary = "Bestiary", saveExit = "SaveExit"
    static func create(canInvite: Bool, journey: Bool) -> [Self] {
        var actions: [Self] = [.resume]
        if canInvite { actions.append(.invite) }
        actions += [.controls, .settings]
        if journey { actions.append(.journey) }
        actions += [.achievements, .bestiary, .saveExit]
        return actions
    }
}
// MobileMenuSystem.DrawMenu(Page.Pause) and DrawPause, not a redesigned menu.
enum PocketPauseScene {
    static func draw(width: Int, height: Int, wanted: Float = 1, canInvite: Bool, journey: Bool, labels: [PocketMobilePauseAction: String], pointerX: Float = -1, pointerY: Float = -1, profile: PocketInterfaceRegionLayout? = nil,dimBackground:Bool = true) -> [PocketGameplayCommand] {
        let actions = PocketMobilePauseAction.create(canInvite: canInvite, journey: journey)
        let layout = PocketPauseSettingsLayout(width: width, height: height, settings: false, pauseRows: actions.count, wanted: wanted, profile: profile)
        var result: [PocketGameplayCommand] = []
        if dimBackground {result.append(.fill(.init(x:0,y:0,width:width,height:height),PocketDrawColor.black.multiplied(0.38)))}
        result.append(.nine("MenuChrome/Panel",layout.panel,.white,layout.scale,12))
        for (i, action) in actions.enumerated() {
            let bounds = layout.pauseButton(i)
            let tint = bounds.contains(pointerX, pointerY) ? PocketDrawColor(r: 230, g: 238, b: 255, a: 255) : .white
            result.append(.nine("MenuChrome/PauseButton", bounds, tint, layout.scale, 12))
            result.append(.image("MenuChrome/Pause" + action.rawValue, layout.at(18, Float(20 + i * 60), 44, 40), .white))
            result.append(.label(labels[action] ?? "", layout.at(58, Float(12 + i * 60), 238, 54), 1.06, true, .white, true, layout.scale, .menu))
        }
        return result
    }
}
