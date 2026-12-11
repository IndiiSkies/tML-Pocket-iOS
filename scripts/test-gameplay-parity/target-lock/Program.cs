using Terraria.GameInput;
using MobileJoystick;
foreach(int width in new[]{393,852,1178,1920,2556})foreach(float ui in new[]{.5f,1f,1.18f,1.75f,3f}){
 int toolbarLeft=width-120,toolbarBottom=34;
 float lifeRight=(width/ui-36+NativeHudMetrics.LifeOffset(width,toolbarLeft,ui))*ui;
 if(lifeRight>toolbarLeft-12+.01f)throw new Exception("Health overlaps toolbar at UI scale "+ui);
 if((30+NativeHudMetrics.ManaOffset(toolbarBottom,ui))*ui<toolbarBottom+14-.01f)throw new Exception("Mana overlaps toolbar at UI scale "+ui);
 int x,y,columns;NativeHudMetrics.BuffGrid(130,1.2f,width,ui,out x,out y,out columns);
 if(columns<1||columns>10||x*ui<130+12-ui-.01f||y<0)throw new Exception("Buff origin/column bounds lost at UI scale "+ui);
}
Console.WriteLine("PASS: HUD pixel/logical conversions keep health and mana clear of toolbar and buffs beside hotbar across 25 viewport/UI-scale combinations");
var bridge=new PocketUIBridge();
foreach(var mode in new[]{InputMode.Keyboard,InputMode.Mouse,InputMode.XBoxGamepad}) {
 PlayerInput.CurrentInputMode=mode;PocketUIBridge.Live=true;LegacyLockOn.ForceUsability=true;Terraria.Main.gameMenu=false;
 bool usable=false;bridge.Update(()=>usable=PlayerInput.UsingGamepad);
 if(!usable||PlayerInput.CurrentInputMode!=mode)throw new Exception("Native target lock lost usability or leaked input mode");
 try{bridge.Update(()=>throw new InvalidOperationException("fixture"));}catch(InvalidOperationException){}
 if(PlayerInput.CurrentInputMode!=mode)throw new Exception("Exception leaked gamepad input mode");
 bool forced=false;bridge.Toggle(off=>{forced=PlayerInput.UsingGamepad&&off;},true);
 if(!forced||PlayerInput.CurrentInputMode!=mode)throw new Exception("Toggle did not share the scoped helper mode");
}
PlayerInput.CurrentInputMode=InputMode.Mouse;
foreach(var state in new[]{(force:false,live:true,menu:false),(force:true,live:false,menu:false),(force:true,live:true,menu:true)}){
 LegacyLockOn.ForceUsability=state.force;PocketUIBridge.Live=state.live;Terraria.Main.gameMenu=state.menu;
 bridge.Update(()=>{if(PlayerInput.UsingGamepad)throw new Exception("Inactive mobile lock changed engine behavior");});
}
Console.WriteLine("PASS: native target-lock update/toggle usability; keyboard/mouse/gamepad restoration including exceptions; inactive/disabled/title behavior unchanged");
namespace Terraria {public static class Main {public static bool gameMenu;}}
namespace Terraria.GameInput {public enum InputMode {Keyboard,Mouse,XBoxGamepad}public static class PlayerInput {public static InputMode CurrentInputMode;public static bool UsingGamepad=>CurrentInputMode==InputMode.XBoxGamepad;}}
namespace MobileJoystick {internal static class LegacyLockOn {internal static bool ForceUsability;}}
namespace On.Terraria.GameInput {public static class LockOnHelper {public delegate void orig_Update();public delegate void orig_Toggle(bool off);}}
public sealed partial class PocketUIBridge {internal static bool Live;internal static bool SourceNativeInputLive=>Live;public void Update(On.Terraria.GameInput.LockOnHelper.orig_Update callback)=>UpdateSourceTargetLock(callback);public void Toggle(On.Terraria.GameInput.LockOnHelper.orig_Toggle callback,bool off)=>ToggleSourceTargetLock(callback,off);}
