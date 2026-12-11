"""Use pinned Android HUD drawing with managed iOS hooks; older builders do not import this."""
import hashlib,json,re
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
SOURCE=ROOT/'mods/PocketUIBridge/Modern/Source'
def adapt(text,name):
 if name=='NativeInventorySource.cs':
  text=text.replace('SourceInstance?.Logger.Warn(message,error);','System.Console.WriteLine("[PocketUIBridge] "+message+(error==null?"":" "+error));')
  # UIKit supplies normalized safe insets. Feed their physical size through
  # Android's existing edge-padding argument instead of moving individual UI.
  text=text.replace('layout=new MobileInventoryLayout(Main.screenWidth,Main.screenHeight);',
   'float viewportScale=Math.Min(Main.screenWidth/1280f,Main.screenHeight/576f);int nativeEdgePadding=Math.Max(MobileJoystickConfig.Instance.EdgePadding,(int)Math.Ceiling(Math.Max(insets.X,insets.Z)*Main.screenWidth/Math.Max(.001f,viewportScale)));layout=new MobileInventoryLayout(Main.screenWidth,Main.screenHeight,nativeEdgePadding);')
 if name=='NativeSourceCompatibility.cs':
  text=re.sub(r'    internal static class MobileResourceLayoutSystem \{[^\n]*\}\n','',text)
 if name=='NativeGameplayHooks.cs':
  text=re.sub(r'(?m)^.*On\.Terraria\.Main\.(?:DrawInterface_Resources_Life|DrawInterface_Resources_Mana|DrawInterface_Resources_Buffs|DrawBuffIcon) [+-]=.*\n','',text)
 if name=='NativeGameplaySettings.cs':
  text=text.replace('modernInventory=Main.gameMenu?null:new{','hud=Main.gameMenu?null:MobileJoystick.MobileResourceLayoutSystem.DebugState,modernInventory=Main.gameMenu?null:new{team=Main.LocalPlayer.team,teamCooldown=Main.teamCooldown,hostile=Main.LocalPlayer.hostile,lockRequested=MobileJoystick.MobileJoystickInput.TargetLockEnabled,lockEnabled=Terraria.GameInput.LockOnHelper.Enabled,lockForced=Terraria.GameInput.LockOnHelper.ForceUsability,lockTarget=Terraria.GameInput.LockOnHelper.AimedTarget?.whoAmI??-1,life=Main.LocalPlayer.statLife,mana=Main.LocalPlayer.statMana,buffs=Main.LocalPlayer.buffType,')
 return text
def generate(stage,method):
 name='MobileResourceLayoutSystem.cs';data=(SOURCE/name).read_bytes();manifest=json.loads((SOURCE/'sources.json').read_text())
 if hashlib.sha256(data).hexdigest()!=manifest['files'][name]['sha256']:raise ValueError('Android HUD source drift')
 text=data.decode().replace('using MonoMod.Cil;','').replace(': MobileSystem',': ModSystem')
 # Managed On hooks are supported. Use Android's documented grouped-bars
 # fallback when its optional horizontal-bar IL boundary hooks cannot run.
 text=text.replace(method(text,'FindHorizontalBars'),'')
 text=re.sub(r'(?m)^.*IL_HorizontalBarsPlayerResourcesDisplaySet\.Draw [+-]=.*\n','',text)
 text=text.replace('On_HorizontalBarsPlayerResourcesDisplaySet.Draw += DrawBars;','On_HorizontalBarsPlayerResourcesDisplaySet.Draw += DrawBars;\n        horizontalHookAvailable=false;\n        MobileControlsSession.Logger.Warn("Horizontal resource bars will move as a group with Life.");')
 # Native interface editor derives its HUD regions directly from DefaultBounds;
 # the Android menu's transient hit-region recorder has no consumer on iOS.
 text=re.sub(r'\t\tif \(MobileMenuSystem.DrawingEditorHud && Main.CanShowInfoAccs && MobileInventorySystem.HasVisibleWorldInfo\)\n\t\t\tMobileMenuSystem.RecordHudRegion\([^\n]+\n','',text)
 text=re.sub(r'(?m)^.*MobileMenuSystem.RecordHudRegion\([^\n]+\n','',text)
 text=text.replace('private static bool drawingHudBuffs;','''private static bool drawingHudBuffs;
    internal static object DebugState => new {
        width=PlayerInput.RealScreenWidth,height=PlayerInput.RealScreenHeight,ui=Main.UIScale,
        style=Main.ResourceSetsManager?.ActiveSet?.GetType().Name,
        toolbar=Toolbar(PlayerInput.RealScreenWidth,PlayerInput.RealScreenHeight),
        life=DefaultBounds(MobileInterfaceRegion.Life,PlayerInput.RealScreenWidth,PlayerInput.RealScreenHeight),
        mana=DefaultBounds(MobileInterfaceRegion.Mana,PlayerInput.RealScreenWidth,PlayerInput.RealScreenHeight),
        buffs=DefaultBounds(MobileInterfaceRegion.Buffs,PlayerInput.RealScreenWidth,PlayerInput.RealScreenHeight)
    };''')
 text=re.sub(r'(?<![\w.])On_(FancyClassicPlayerResourcesDisplaySet|ClassicPlayerResourcesDisplaySet|HorizontalBarsPlayerResourcesDisplaySet)\.',r'Terraria.GameContent.UI.ResourceSets.On_\1.',text)
 text=re.sub(r'(?<![\w.])On_Main\.', 'Terraria.On_Main.',text)
 out=stage/name;out.write_text(text);return out
