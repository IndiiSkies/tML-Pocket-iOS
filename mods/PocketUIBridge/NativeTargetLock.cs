using System;
using Terraria;
using Terraria.GameInput;
using MobileJoystick;

public sealed partial class PocketUIBridge {
    // Legacy LockOnHelper.Update immediately disables lock-on outside gamepad
    // mode. Modern ForceUsability bypasses that check. Scope the legacy mode to
    // the helper alone and restore it even if the engine/mod callback throws.
    static void SourceLockScope(Action action) {
        if(!LegacyLockOn.ForceUsability||!SourceNativeInputLive||Main.gameMenu){action();return;}
        var previous=PlayerInput.CurrentInputMode;
        try{PlayerInput.CurrentInputMode=InputMode.XBoxGamepad;action();}
        finally{PlayerInput.CurrentInputMode=previous;}
    }
    void UpdateSourceTargetLock(On.Terraria.GameInput.LockOnHelper.orig_Update original)=>SourceLockScope(()=>original());
    void ToggleSourceTargetLock(On.Terraria.GameInput.LockOnHelper.orig_Toggle original,bool forceOff)=>SourceLockScope(()=>original(forceOff));
}
