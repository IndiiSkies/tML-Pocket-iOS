using System;
using MobileJoystick;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;
using Terraria;
using Terraria.GameInput;

namespace MobileJoystick {
    internal static class LegacyClock {
        internal static long Milliseconds=>(long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency);
        internal static TimeSpan GetElapsedTime(long from,long to)=>TimeSpan.FromSeconds((to-from)/(double)System.Diagnostics.Stopwatch.Frequency);
        internal static TimeSpan GetElapsedTime(long from)=>TimeSpan.FromSeconds((System.Diagnostics.Stopwatch.GetTimestamp()-from)/(double)System.Diagnostics.Stopwatch.Frequency);
    }
    internal static class LegacyPlayer {
        internal static bool IsRope(int x,int y)=>WorldGen.InWorld(x,y,2)&&Main.tile[x,y]!=null&&Main.tile[x,y].active()&&Main.tileRope[Main.tile[x,y].type];
        internal static bool IsGrassSeed(int type)=>type==Terraria.ID.ItemID.GrassSeeds||type==Terraria.ID.ItemID.JungleGrassSeeds||type==Terraria.ID.ItemID.MushroomGrassSeeds||type==Terraria.ID.ItemID.CorruptSeeds||type==Terraria.ID.ItemID.HallowedSeeds||type==Terraria.ID.ItemID.CrimsonSeeds;
        internal static void OpenMap(Player player){Main.mapFullscreen=true;Main.resetMapFull=true;}
        // There is no loadout operation in 1.3. Retain its real equipment UI.
        internal static void SwitchLoadout(Player player,int index){Main.playerInventory=true;Main.EquipPage=0;}
    }
    internal static class LegacyNpc {
        internal static bool? CanChat(NPC npc)=>Terraria.ModLoader.NPCLoader.CanChat(npc,npc.townNPC||npc.type==105||npc.type==106||npc.type==123||npc.type==354||npc.type==376||npc.type==453||npc.type==579||npc.type==589);
        internal static void ModifyHoverBoundingBox(NPC npc,ref Rectangle bounds){} // Hook added after 1.3; retain its native bounds.
    }
    internal static partial class MobilePrecisionMagnifier {internal static bool IsLongPress(double start,double now)=>now-start>=.28;}
    internal static class MobileInteractionTarget {
        internal static bool HasAim=>MobileJoystickInput.EnabledThisFrame&&MobileJoystickInput.HasTouchAimPosition&&!Main.gameMenu&&!Main.playerInventory&&!Main.mapFullscreen&&Main.LocalPlayer.talkNPC<0&&!Main.drawingPlayerChat&&!Main.ingameOptionsWindow&&!Main.inFancyUI;
        internal static void Reset(){}
        internal static void CaptureTile(Player player,Point tile){} // Legacy hover/icon fields are consumed directly below.
        internal static Vector2? NativeTapTarget(){
            int index=Main.SmartInteractShowingGenuine||Main.SmartInteractShowingFake?Main.SmartInteractNPC:-1;
            if(index<0&&Main.HoveringOverAnNPC)index=Main.instance.mouseNPC;
            if(index>=0&&index<Main.maxNPCs&&Main.npc[index].active){var npc=Main.npc[index];var bottom=npc.Bottom;return new Rectangle((int)bottom.X-npc.frame.Width/2,(int)bottom.Y-npc.frame.Height,npc.frame.Width,npc.frame.Height).Center.ToVector2();}
            Point tile;if((Main.SmartInteractShowingGenuine||Main.SmartInteractShowingFake)&&Main.SmartInteractX>=0&&Main.SmartInteractY>=0)tile=new Point(Main.SmartInteractX,Main.SmartInteractY);else if(Main.LocalPlayer.showItemIcon)tile=new Point(Player.tileTargetX,Player.tileTargetY);else return null;
            return WorldGen.InWorld(tile.X,tile.Y,10)&&Main.tile[tile.X,tile.Y].active()?new Vector2(tile.X*16+8,tile.Y*16+8):(Vector2?)null;
        }
    }
    internal static class LegacyLockOn {internal static bool ForceUsability;}
    internal static class MobileUiMetrics {internal static float DisplayFontScale=>0.4f;internal static float FontScale=>MobileJoystickConfig.Instance?.UIFontScale??1.18f;}
    internal static class MobileInterfaceSkin {internal static bool DrawPanel(Microsoft.Xna.Framework.Graphics.SpriteBatch batch,Rectangle bounds,Color color,bool selected)=>false;} // Optional source skin provider is not installed; use upstream default artwork.
    internal static class MobileSettingsCatalog {internal static string Text(string key)=>PocketUIBridge.SourceLocalize(key);}
    internal static class MobileInventorySystem {
        internal static bool Enabled=>PocketUIBridge.SourceInventoryEnabled;
        internal static bool Active=>PocketUIBridge.SourceInventoryActive;
        internal static bool AllowsWorldItem=>Active&&Main.mouseItem.type<=0&&!PocketUIBridge.SourceHousingCursorActive;
        internal static bool BlocksWorldUse=>Main.playerInventory&&!Active;
        internal static bool BlocksControl(Vector2 p)=>PocketUIBridge.SourceBlocksInventory(p);
        internal static bool OwnsContact(int id)=>false; // Inventory contacts stay in the separate native inventory connector.
        internal static bool WorldLeftUseHeld=>PocketUIBridge.SourceWorldUse;
        internal static bool WorldRightUseHeld=>false;internal static bool WorldRightUseStarted=>false;internal static bool WorldChestHeld=>false;
        internal static bool WorldUseHeld=>WorldLeftUseHeld;
        internal static Vector2 WorldUsePosition=>new Vector2(Main.mouseX,Main.mouseY);
        internal static bool MinimapVisible=>Main.mapStyle==1;
        internal static bool ConsumeSelectedUse()=>PocketUIBridge.TakeSourceSelectedUse();
        internal static bool ApplyCursorUse(Player player){if(!WorldLeftUseHeld&&!ConsumeSelectedUse())return false;player.controlUseItem=true;player.mouseInterface=false;return true;}
        internal static void OpenedFromControl()=>PocketUIBridge.SourceOpenedInventory();
        internal static bool TryTakeWorldChestPress(out Point point){point=default(Point);return false;} // Legacy chest interaction stays in its native engine UI.
    }
    internal static class MobileChatSystem {
        internal static bool IsOpen=>Main.drawingPlayerChat;
        internal static void Hide(){Main.drawingPlayerChat=false;}
        internal static void Toggle(){Main.drawingPlayerChat=!Main.drawingPlayerChat;PocketUIBridge.SourceRequestUtility("ShowKeyboard");}
        internal static bool OwnsContact(int id)=>false;
        internal static bool BlocksControl(Vector2 p)=>false; // Legacy chat is the engine's SDL/keyboard UI.
        internal static void UpdateInput(){}
    }
    internal static class MobileExternalUiSystem {internal static bool BlocksInventory(Vector2 p)=>false;} // The 1.4 external-layout registry has no legacy provider.
    internal static class MobileControlAvoidance {
        internal static void Update(){}internal static void Clear(){}
        internal static bool Obscures(Rectangle r)=>false;
        internal static bool Obscures(MobileControlStick s)=>MobileInventorySystem.BlocksControl(s.Center);
        internal static bool Obscures(MobileControlButton b)=>MobileInventorySystem.BlocksControl(b.Center);
    }
    internal static class StargazingTouch {internal static bool Active=>false;} // Telescope UI is absent in 1.3.
    internal static class MobileKeyboardButton {internal static bool IsDedicated(MobileControlButton b)=>false;}
    internal static class MobileTextInputSystem {internal static void ShowKeyboard()=>PocketUIBridge.SourceRequestUtility("ShowKeyboard");}
    internal static class MobileNativeInventorySlots {internal static bool Contains(Vector2 p)=>Main.playerInventory&&!MobileInventorySystem.Active;}
    internal static class ImproveGameKeybinds {internal static void OnTouchPress(string key){} } // Optional 1.4 mod integration is unavailable.
    internal static class MobileCalamityMechInput {internal static bool HasActiveMech=>false;internal static void Reset(){}internal static bool ReadInput(IReadOnlyList<MobileTouchContact> contacts)=>false;}
    internal static partial class MobileWorldInteraction {
        // Modern Calamity machine providers are absent in the pinned runtime.
        static int machineFinger=NoContact;static bool machinePressHandled,trackpadDown;
        static bool IsCalamityBatteryMachine(ushort type)=>false;
        static bool UpdateBatteryMachinePress()=>false;
    }
}
public sealed partial class PocketUIBridge {
    internal static bool SourceInterfaceEditing=>SourceInstance?.uiPage=="interface-editor";
    internal static void SourceSaveOptions(MobileJoystickConfig config){
        if(SourceInstance==null)return;
        var values=new Dictionary<string,object>();
        foreach(var field in typeof(MobileJoystickConfig).GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance))if(field.FieldType.IsPrimitive||field.FieldType.IsEnum)values[field.Name]=field.GetValue(config);
        var path=System.IO.Path.Combine(SourceInstance.root,"ui-options.json");System.IO.File.WriteAllText(path+".tmp",Newtonsoft.Json.JsonConvert.SerializeObject(values));if(System.IO.File.Exists(path))System.IO.File.Replace(path+".tmp",path,null);else System.IO.File.Move(path+".tmp",path);
        AppContext.SetSwitch("MobileLauncher.ShowMouseCursor",config.ShowMouseCursor);
        SourceRequestUtility(config.ShowMouseCursor?"PointerTrackpad":"PointerDirect");
    }

    internal static string SourceInputRoot=>SourceInstance?.root;
    internal static string SourceInputSession=>SourceInstance?.uiSession;
    internal static bool SourceInventoryEnabled=>SourceInstance!=null&&SourceInstance.enabled;
    internal static bool SourceInventoryActive=>SourceInstance!=null&&SourceInstance.CustomInventory();
    internal static bool SourceBlocksInventory(Vector2 position)=>SourceInstance!=null&&Main.playerInventory&&SourceInstance.CustomInventory()&&SourceInstance.visibleInventoryAreas.Any(r=>r.Contains(position.ToPoint()));
    internal static void SourceOpenedInventory(){if(SourceInstance!=null)SourceInstance.vanillaInventory=false;}
    internal static void SourceRequestUtility(string action){if(SourceInstance!=null)System.IO.File.WriteAllText(System.IO.Path.Combine(SourceInstance.root,"ui-utility"),SourceInstance.uiSession+"|"+action);}
}
