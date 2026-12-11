import Foundation

// MobileRadialControl.Select: same 0.8-radius dead zone and cardinal tie rule.
enum PocketRadialGesture {
    static func slot(x: Double, y: Double, radius: Double) -> Int32 {
        guard x.isFinite, y.isFinite, radius.isFinite, radius > 0,
              x * x + y * y >= radius * radius * 0.64 else { return -1 }
        return abs(y) >= abs(x) ? (y < 0 ? 0 : 2) : (x > 0 ? 1 : 3)
    }
}
@_cdecl("ral_potion_radial_select")
public func potionRadialSelect(_ x: Double, _ y: Double, _ radius: Double) -> Int32 {
    // Up=Heal, Right=Mana, Down=Buff, Left/center=cancel.
    let slot = PocketRadialGesture.slot(x: x, y: y, radius: radius)
    return slot >= 0 && slot < 3 ? slot + 1 : 0
}
