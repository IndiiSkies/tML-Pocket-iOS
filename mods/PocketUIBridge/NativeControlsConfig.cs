using System;
namespace MobileJoystick {
    internal enum MobileHotbarOrientation { Vertical,Horizontal }
    internal enum MobileControlLayoutMode {Simple,Advanced,Custom}
    internal sealed class MobileJoystickConfig {
        internal static MobileJoystickConfig Instance=new MobileJoystickConfig();
        internal const MobileControlLayoutMode DefaultControlLayout=MobileControlLayoutMode.Advanced;
        public MobileControlLayoutMode ControlLayout=DefaultControlLayout;
        public System.Collections.Generic.List<MobileCustomPreset> CustomPresets;
        public int ActiveCustomPresetIndex;
        public bool ShowTopButtons=true;
        public bool ShowMouseCursor;
        internal void SaveFromMobileMenu()=>PocketUIBridge.SourceSaveOptions(this);
        public float Opacity=.78f;
        public bool EnableMobileControls=true;
        public bool UseMobileInventory=true;
        public bool EnableTouchInput=true;
        public bool EnableMouseFallback=true;
        public bool SingleTapLeftClick;
        public bool EnablePinchZoom=true;
        public bool HideGameControls=false;
        public bool QuickStackToNearbyChests=true;
        public bool JoystickUpJumps=true;
        public bool UseMobileMinimap=true;
        public float UIFontScale=1.18f;
        public float JoystickDeadzone=0.25f;
        public int AimDistance=440;
        public float CursorSensitivity=1f;
        public float CursorOpacity=1f;
        public float AimReticleSize=28f;
        public float AimCrosshairSize=36f;
        public float LeftStickOffsetX,LeftStickOffsetY,RightStickOffsetX,RightStickOffsetY;
        public MobileInterfaceLayoutProfile InterfaceLayout; public int EdgePadding=18;public float ControlScale=1.8f;
        public MobileHotbarOrientation HotbarOrientation;
	internal void Apply()
	{
		AppContext.SetSwitch("MobileLauncher.ShowMouseCursor", ShowMouseCursor);
		EdgePadding = Math.Clamp(EdgePadding, 0, 96);
		CursorSensitivity = Math.Clamp(CursorSensitivity, .25f, 3f);
		CursorOpacity = Math.Clamp(CursorOpacity, .4f, 1f);
		AimReticleSize = Math.Clamp(AimReticleSize, 12f, 80f);
		AimCrosshairSize = Math.Clamp(AimCrosshairSize, 12f, 80f);
		EnableMobileControls = true;
		UseMobileInventory = true;
		UseMobileMinimap = true;
		if (ControlScale > 1.8f) {
			ControlScale = 1.8f;
		}

		if (ControlScale < 0.6f) {
			ControlScale = 0.6f;
		}

		UIFontScale = Math.Clamp(UIFontScale, 0.9f, 1.4f);

		LeftStickOffsetX = Math.Clamp(LeftStickOffsetX, -800f, 800f);
		LeftStickOffsetY = Math.Clamp(LeftStickOffsetY, -800f, 800f);
		RightStickOffsetX = Math.Clamp(RightStickOffsetX, -800f, 800f);
		RightStickOffsetY = Math.Clamp(RightStickOffsetY, -800f, 800f);

		Instance = this;
		InterfaceLayout?.Validate();
		MobileCustomControls.EnsureInitialized(this);
	}
    }
}
