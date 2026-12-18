using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MobileJoystick;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json;
using Terraria;
using Terraria.UI;

public sealed partial class PocketUIBridge {
    readonly MobileJoystickSystem sourceControlRenderer=new MobileJoystickSystem();
    string lastControlLayout;
    DateTime lastControlLayoutAt;
    bool sourceInputWasLive;
    long lastMenuUiPoll;
    internal static bool SourceNativeInventoryFallback=>SourceInstance!=null&&Main.playerInventory&&!SourceInstance.CustomInventory();
    internal static bool SourceNativeInputLive=>SourceInstance!=null&&SourceInstance.enabled&&MobileTouchInput.Live;
    public override void PostUpdateInput() {
        if(Main.dedServ||!enabled||uiSession==null)return;
        if(Main.gameMenu) {
            saving=false;
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            if(now-lastMenuUiPoll>=System.Diagnostics.Stopwatch.Frequency/5){lastMenuUiPoll=now;try{PollNativeUi();}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        CaptureInventoryMouse(CustomInventory(),Main.mouseLeft,Main.mouseX,Main.mouseY);
        MobileTouchInput.BeginFrame();
        bool fallbackFrame=SourceNativeInventoryFallback;
        if(fallbackFrame)ProcessSourceFallbackToolbar();
        bool live=MobileTouchInput.Live && !fallbackFrame;
        if(live) {
            if(sourceControls==null)NativeControlsSnapshot();
            if (!UpdateModUiTouch()) UpdateHeroToolbar();
            MobileJoystickInput.Update();
            MobileWorldInteraction.UpdateInput();
            if (MobileJoystickInput.AimOnlyWorld && MobileWorldInteraction.AimPointerHeld)
            {
                var cursor = MobileJoystickInput.AimOnlyCursor;
                HeroMovePointer(cursor.X / System.Math.Max(1, Terraria.GameInput.PlayerInput.RealScreenWidth),
                    cursor.Y / System.Math.Max(1, Terraria.GameInput.PlayerInput.RealScreenHeight), false);
            }
            MobileModKeybinds.Apply();MobileJoystickInput.ApplyGameplayTriggers();
        }else if(sourceInputWasLive){ReleaseModUiTouch();ReleaseHeroToolbar();MobileJoystickInput.Reset();MobileWorldInteraction.Reset();MobileKeyboardBindings.Reset();MobileModKeybinds.Reset();}
        sourceInputWasLive=live;
        try{PublishSourceControlLayout();}catch(IOException){}catch(JsonException){}
    }
    void ProcessSourceFallbackToolbar() {
        // Native inventory keeps SDL mouse input. Only the original bag/settings
        // toolbar retains touch ownership; gameplay controls cannot consume it.
        var layout=MobileJoystickInput.CreateLayout(MobileJoystickConfig.Instance);
        if(Main.mouseLeft&&Main.mouseLeftRelease) {
            var position=new Microsoft.Xna.Framework.Point(Main.mouseX,Main.mouseY);
            foreach(var button in layout.Buttons) {
                if(!button.Bounds.Contains(position))continue;
                if(button.Action==MobileControlAction.Inventory){Main.mouseLeft=Main.mouseLeftRelease=false;Main.playerInventory=false;vanillaInventory=false;PublishInventoryOwner(false);return;}
                if(button.Action==MobileControlAction.Settings){Main.mouseLeft=Main.mouseLeftRelease=false;IngameOptions.Open();return;}
            }
        }
        foreach(var touch in MobileTouchInput.GetState()) {
            if(touch.State!=Microsoft.Xna.Framework.Input.Touch.TouchLocationState.Pressed)continue;
            foreach(var button in layout.Buttons) {
                if(!button.Bounds.Contains(touch.Position.ToPoint()))continue;
                if(MobileJoystickInput.IsTopHudButton(button)){MobileTouchInput.Consume(touch.Id);MobileJoystickInput.ActivateTopHudButton(button.Action);return;}
                if(button.Action==MobileControlAction.Inventory){Main.playerInventory=false;vanillaInventory=false;PublishInventoryOwner(false);return;}
                if(button.Action==MobileControlAction.Settings){IngameOptions.Open();return;}
            }
        }
    }
    void PublishSourceControlLayout() {
        if(sourceControls==null)NativeControlsSnapshot();
        int width=Main.screenWidth,height=Main.screenHeight;
        if(width<16||height<16)return;
        bool active=MobileJoystickInput.ShouldUseControls(MobileJoystickConfig.Instance)&&!Main.hideUI;
        var config=MobileJoystickConfig.Instance;
        var value=MobileJoystickInput.CreateLayout(config);
        var controls=new List<object>();
        if(active) {
            foreach(var stick in value.Sticks)if(!SourceNativeInventoryFallback&&MobileJoystickInput.IsStickAvailable(stick)&&stick.Role!=MobileJoystickRole.Unbound)controls.Add(new{x=stick.Center.X,y=stick.Center.Y,radius=stick.Radius,kind="circle",width=0f,height=0f,rotation=0f,polygon=(object)null,bounds=(object)null});
            foreach(var button in value.Buttons) {
                if(SourceNativeInventoryFallback&&button.Action!=MobileControlAction.Inventory&&button.Action!=MobileControlAction.Settings&&!MobileJoystickInput.IsTopHudButton(button))continue;
                if(!MobileJoystickInput.IsButtonAvailable(button))continue;
                // Default bag/settings belong to the same original hotbar pass.
                if(!Main.playerInventory&&button.Id==null&&(button.Action==MobileControlAction.Inventory||button.Action==MobileControlAction.Settings))continue;
                string kind=MobileJoystickInput.IsTopHudButton(button)?"toolbar":button.Launcher!=null?button.Launcher.String("shape")=="CIRCLE"||button.Launcher.Type=="joystick"||button.Launcher.Type=="radialmenu"?"launcher-circle":button.Launcher.String("shape")=="POLYGON"?"polygon":"launcher-rect":button.Action==MobileControlAction.Inventory||button.Action==MobileControlAction.Chat||button.Action==MobileControlAction.Map||button.Action==MobileControlAction.MapStyle?"rect":"circle";
                controls.Add(new{x=button.Center.X,y=button.Center.Y,radius=button.Radius,kind,width=button.Dimensions.X,height=button.Dimensions.Y,rotation=button.Launcher?.Number("rotation")??0f,polygon=(object)button.Launcher?.Data["polygonPoints"],bounds=(object)SourceRect(button.Bounds)});
            }
            if(!Main.playerInventory&&!MobileJoystickInput.ControlsHidden) {
                var h=MobileJoystickLayout.CreateHotbarLayout(config,width,height);
                foreach(var r in Enumerable.Range(0,10).Select(h.GetSlot).Concat(config.ControlLayout!=MobileControlLayoutMode.Custom?new[]{h.InventoryButton,h.SettingsButton}:new Rectangle[0]))controls.Add(new{x=(float)r.Center.X,y=(float)r.Center.Y,radius=0f,kind="rect",width=(float)r.Width,height=(float)r.Height,rotation=0f,polygon=(object)null,bounds=(object)SourceRect(r)});
            }
        }
        var json=JsonConvert.SerializeObject(new{session=uiSession,width,height,active,world=active&&!Main.drawingPlayerChat&&!config.ShowMouseCursor&&(!Main.playerInventory||CustomInventory()),blocked=CustomInventory()?visibleInventoryAreas.Select(SourceRect).ToArray():new PortraitRect[0],controls});
        if(json==lastControlLayout&&DateTime.UtcNow-lastControlLayoutAt<TimeSpan.FromSeconds(.5))return;
        string final=Path.Combine(root,"ui-control-layout.json"),temporary=final+".tmp";
        File.WriteAllText(temporary,json);if(File.Exists(final))File.Delete(final);File.Move(temporary,final);lastControlLayout=json;lastControlLayoutAt=DateTime.UtcNow;
    }
    bool DrawLiveSourceControls() {
        if(!SourceNativeInputLive||Main.gameMenu||Main.ingameOptionsWindow||Main.inFancyUI)return true;
        if(!sourceControlsArtworkLoaded&&SourceArtworkReady){DefaultControlTextures.Load();sourceControlsArtworkLoaded=true;}
        try {sourceControlRenderer.DrawControls(Main.playerInventory);}
        finally {Main.spriteBatch.End();Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise,null,Main.UIScaleMatrix);}
        return true;
    }
    void SourceAfterDraw(On.Terraria.Main.orig_Draw original,Main main,Microsoft.Xna.Framework.GameTime time) {
        original(main,time);
        if(!SourceNativeInputLive||!MobileJoystickInput.InventoryGameplayControls||SourceNativeInventoryFallback)return;
        if(!sourceControlsArtworkLoaded&&SourceArtworkReady){DefaultControlTextures.Load();sourceControlsArtworkLoaded=true;}
        Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise);
        try{sourceControlRenderer.DrawControls(true);}finally{Main.spriteBatch.End();}
    }
    bool SourceHideCursor=>SourceNativeInputLive&&!Main.gameMenu&&!Terraria.GameInput.PlayerInput.UsingGamepad&&!MobileTouchInput.DragCursorVisible&&(MobileJoystickConfig.Instance.ShowMouseCursor!=true||MobileJoystickInput.AimOnlyWorld);
    void SourceDrawCursor(On.Terraria.Main.orig_DrawCursor original,Vector2 bonus,bool smart){if(!SourceHideCursor)original(bonus,smart);}
    Vector2 SourceDrawCursorBorder(On.Terraria.Main.orig_DrawThickCursor original,bool smart)=>SourceHideCursor?Vector2.Zero:original(smart);
    void SourceOptionsOpened(On.Terraria.IngameOptions.orig_Open original) {
        bool inventory=Main.playerInventory;
        if(enabled&&!Main.gameMenu&&(SourceNativeInputLive||nativeUiOwned))BeginNativePauseHandoff();
        original();
        if(SourceNativeInputLive&&!nativeUiOwned){nativeInventoryBeforePause=inventory;uiPage="pause";nativeNeedsPresentation=true;}
    }
    void SourceKeyboardInput(On.Terraria.Main.orig_DoUpdate_HandleInput original,Main main) {
        if(SourceNativeInputLive)MobileKeyboardBindings.HandleInput(original,main);else original(main);
    }
    void SourceGrappleInput(On.Terraria.Player.orig_QuickGrapple original,Player player) {
        if(SourceNativeInputLive)MobileJoystickInput.AimNativeGrapple(original,player);else original(player);
    }
    void SourceInteractionInput(On.Terraria.Player.orig_LookForTileInteractions original,Player player) {
        if(SourceNativeInputLive)MobileWorldInteraction.LookForInteractions(original,player);else original(player);
    }
}
