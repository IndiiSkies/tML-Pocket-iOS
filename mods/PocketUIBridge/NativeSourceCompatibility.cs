using System;
using System.Linq;
using Microsoft.Xna.Framework;
namespace System.Runtime.CompilerServices { internal static class IsExternalInit {} }
namespace MobileJoystick {
    // BCL shims only: preserve System.Single arithmetic on the pinned Mono VM.
    internal static class Math {
        public static double Sin(double v)=>System.Math.Sin(v);public static double Cos(double v)=>System.Math.Cos(v);
        public static float Abs(float v)=>System.Math.Abs(v);public static float Min(float a,float b)=>System.Math.Min(a,b);public static int Min(int a,int b)=>System.Math.Min(a,b);
        public static float Max(float a,float b)=>System.Math.Max(a,b);public static int Max(int a,int b)=>System.Math.Max(a,b);
        public static float Clamp(float a,float lo,float hi)=>System.Math.Min(hi,System.Math.Max(lo,a));public static int Clamp(int a,int lo,int hi)=>System.Math.Min(hi,System.Math.Max(lo,a));
    }
    internal static class Enum {
        internal static string[] GetNames(Type t)=>System.Enum.GetNames(t);
        internal static bool IsDefined(Type t,object v)=>System.Enum.IsDefined(t,v);
        internal static bool IsDefined<T>(T value) where T:struct=>System.Enum.IsDefined(typeof(T),value);
        internal static bool TryParse<T>(string s,out T value) where T:struct=>System.Enum.TryParse(s,out value);
        internal static bool TryParse<T>(string s,bool ignoreCase,out T value) where T:struct=>System.Enum.TryParse(s,ignoreCase,out value);
    }
    internal static class LegacyNumbers {internal static bool IsFinite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);}
    internal static class MathF { public const float Tau=6.2831853071795864769f;public static float Sqrt(float f)=>(float)System.Math.Sqrt(f);public static float Abs(float f)=>System.Math.Abs(f);public static float Cos(float f)=>(float)System.Math.Cos(f);public static float Sin(float f)=>(float)System.Math.Sin(f);public static float Pow(float x,float y)=>(float)System.Math.Pow(x,y);public static float Atan2(float y,float x)=>(float)System.Math.Atan2(y,x);public static float Floor(float f)=>(float)System.Math.Floor(f);public static float Round(float f)=>(float)System.Math.Round(f); public static float Ceiling(float f)=>(float)System.Math.Ceiling(f); }
    internal static class LegacyInventoryMain { public static bool InGuideCraftMenu=>Terraria.Main.guideItem.type>0; }
    // These 1.4-only providers are not drawn by the legacy adapter. The real
    // engine continues drawing its chat/resource/mod layers through its On slots.
    internal static class MobileChatLayout {internal static Rectangle DefaultBounds(MobileInterfaceRegion r,int w,int h)=>Rectangle.Empty;}
    internal static class MobilePerformanceHud {internal static Rectangle DefaultBounds(int w,int h)=>Rectangle.Empty;internal static bool Visible=>Terraria.Main.showFrameRate;internal static void Cycle(){Terraria.Main.showFrameRate=!Terraria.Main.showFrameRate;}}
    internal static class MobileResourceLayoutSystem {internal static Rectangle DefaultBounds(MobileInterfaceRegion r,int w,int h)=>Rectangle.Empty;}
    internal static class MobileCalamityUiSystem {internal static Rectangle DifficultyBounds=>Rectangle.Empty;internal static bool Dragging=>false;internal static bool IsMachineSlot(Vector2 p,bool includeEmptyCursorCellSlot=false)=>false;internal static bool OwnsContact(int id)=>false;internal static void ReadInput(System.Collections.Generic.IReadOnlyList<MobileTouchContact> contacts){}}
}

namespace MobileJoystick {
    internal static class MobileMenuSystem {
        internal static bool UsesDirectEditorTouch=>PocketUIBridge.SourceEditingControls;
        internal static bool DrawingEditorHud=>PocketUIBridge.SourceEditingControls;
        internal static bool EditingInterfaceLayout=>PocketUIBridge.SourceInterfaceEditing;
        internal static bool EditingCustomControls=>PocketUIBridge.SourceEditingControls;
        internal static bool DrawingEditorScene=>PocketUIBridge.SourceEditingControls;
        internal static MobileInterfaceLayoutProfile InterfaceLayoutDraft;
        	internal static string ActionLabel(MobileControlAction action) => action switch {
		MobileControlAction.Interact => SourceLocalize("MouseRightClick"),
		MobileControlAction.SwapUseInteract => SourceLocalize("SwapUseInteract"),
		MobileControlAction.SmartCursor => SourceLocalize("SmartCursor"),
		MobileControlAction.SmartInteract => SourceLocalize("SmartInteract"),
		MobileControlAction.AimModeToggle => SourceLocalize("AimMode"),
		MobileControlAction.Jump => SourceLocalize("Jump"),
		MobileControlAction.UseItem => SourceLocalize("UseItem"),
		MobileControlAction.Inventory => SourceLocalize("InventorySlots"),
		MobileControlAction.TargetLockToggle => SourceLocalize("Lock"),
		MobileControlAction.Buff => SourceLocalize("QuickBuff"),
		MobileControlAction.Settings => SourceLocalize("Menu"),
		MobileControlAction.CycleUseProfile => SourceLocalize("CycleUseProfile"),
		MobileControlAction.Heal => SourceLocalize("QuickHeal"),
		MobileControlAction.Grapple => SourceLocalize("Grapple"),
		MobileControlAction.Loadout1 => SourceLocalize("Loadout1"),
		MobileControlAction.Mana => SourceLocalize("QuickMana"),
		MobileControlAction.QuickMount => SourceLocalize("QuickMount"),
		MobileControlAction.Loadout2 => SourceLocalize("Loadout2"),
		MobileControlAction.AutoSelect => SourceLocalize("AutoSelect"),
		MobileControlAction.ZoomIn => SourceLocalize("ZoomIn"),
		MobileControlAction.Loadout3 => SourceLocalize("Loadout3"),
		MobileControlAction.Unbound => SourceLocalize("Unbind"),
		MobileControlAction.ZoomOut => SourceLocalize("ZoomOut"),
		MobileControlAction.SwitchLoadout => SourceLocalize("SwitchLoadout"),
		MobileControlAction.ToggleGameControls => SourceLocalize("ToggleGameControls"),
		MobileControlAction.TogglePointerMode => SourceLocalize("TogglePointerMode"),
		MobileControlAction.PerformanceDisplay => SourceLocalize("PerformanceDisplay"),
		MobileControlAction.ShowKeyboard => SourceLocalize("ShowKeyboard"),
		MobileControlAction.Mount => SourceLocalize("QuickMount"),
		MobileControlAction.QuickPotions => SourceLocalize("QuickPotions"),
		MobileControlAction.Zoom => SourceLocalize("Zoom"),
		MobileControlAction.Map => SourceLocalize("Map"),
		MobileControlAction.MapStyle => SourceLocalize("MapStyle"),
		MobileControlAction.Chat => SourceLocalize("Chat"),
		MobileControlAction.ModKeybind => SourceLocalize("ModKeybind"),
		MobileControlAction.LauncherControl => SourceLocalize("LauncherControl"),
		MobileControlAction.MapAlphaCycle => SourceLocalize("MapAlphaCycle"),
		MobileControlAction.KeyboardKey => SourceLocalize("FullKeyboard"),
		MobileControlAction.RadialMenu => SourceLocalize("RadialMenuAction"),
		_ => action.ToString()
	};

        static string SourceLocalize(string key)=>PocketUIBridge.SourceLocalize(key);
    }
    internal static class MobileControlsSession {internal static SourceLogger Logger=new SourceLogger();}
    internal sealed class SourceLogger {internal void Warn(string message,Exception error=null){PocketUIBridge.SourceWarn(message,error);}}
}
