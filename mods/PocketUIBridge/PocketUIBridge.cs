using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;

// Runs in the game's VM. Never reflect inventory into the launcher's VM.
public sealed partial class PocketUIBridge : Mod
{
    bool enabled, vanillaInventory, saving;
    string root;
    long lastPoll;
    long sequence;
    Vector4 hotbarBounds, insets;
    readonly Item[] trashSlot = new Item[1];
    public override void Load()
    {
        if (Main.dedServ) return;
        root = Path.Combine(Main.SavePath, "PocketUIBridge");
        Directory.CreateDirectory(root);
        enabled = File.Exists(Path.Combine(root, "enabled"));
        LoadNativeUi();SourceInstance=this;
    }
    public override void Unload() { ReleaseModUiTouch(); ReleaseHeroToolbar(); UnsubscribeNativeUi(); DisposeSourceInventory();SourceInstance=null; }
    public override void UpdateUI(GameTime gameTime)
    {
        if (Main.dedServ || root == null) return;
        if (!Main.playerInventory) {vanillaInventory = false;if(housingCursor){housingCursor=false;Main.instance.mouseNPC=-1;}}
        if (Main.gameMenu) saving = false;
        // UpdateUI runs before the focus/pause early return; native menu commands
        // must remain live while the game is paused. Both game VMs use this API.
        long now = Stopwatch.GetTimestamp();
        if (now - lastPoll < Stopwatch.Frequency / 5) return;
        lastPoll = now;
        try
        {
            PollNativeUi();
            PublishSourceControlLayout();
            PollSourceInventoryProfile();
            MobileJoystick.CustomControlTextures.Cleanup();
            PublishInventoryOwner(CustomInventory());
            string insetPath = Path.Combine(root, "insets");
            if (File.Exists(insetPath) && new FileInfo(insetPath).Length <= 256)
            {
                string[] values = File.ReadAllText(insetPath).Split('|');
                float[] parsed = new float[4];
                bool valid = values.Length == 4;
                for (int i = 0; valid && i < 4; i++)
                    valid = float.TryParse(values[i], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed[i]) &&
                        !float.IsNaN(parsed[i]) && !float.IsInfinity(parsed[i]) && parsed[i] >= 0 && parsed[i] <= 0.3f;
                if (valid) insets = new Vector4(parsed[0], parsed[1], parsed[2], parsed[3]);
            }
            string path = Path.Combine(root, "command");
            if (File.Exists(path) && new FileInfo(path).Length <= 128)
            {
                string[] fields = File.ReadAllText(path).Split('|');
                long next;
                int slot;
                if (fields.Length == 4 && fields[0] == "1" && long.TryParse(fields[1], out next) && next > sequence)
                {
                    sequence = next;
                    if (!Main.gameMenu && Main.LocalPlayer != null)
                    {
                        if (fields[2] == "select" && int.TryParse(fields[3], out slot) && slot >= 0 && slot < 10)
                            Main.LocalPlayer.selectedItem = slot;
                        else if (fields[2] == "achievements" && fields[3] == "1")
                        {
                            Main.playerInventory = false; Main.ingameOptionsWindow = false;
                            IngameFancyUI.OpenAchievements();
                        }
                        else if (fields[2] == "save-exit" && fields[3] == "1" && !saving)
                        {
                            if (!SaveNativeSettings()) return;
                            saving = true; Main.playerInventory = false; Main.ingameOptionsWindow = false;
                            WorldGen.SaveAndQuit();
                        }
                        else if (fields[2] == "inventory" && (fields[3] == "0" || fields[3] == "1"))
                            Main.playerInventory = fields[3] == "1";
                    }
                }
            }
            string state = "1|" + (Main.gameMenu ? "menu" : "world") + "|" +
                (Main.playerInventory ? "1" : "0") + "|" + Main.LocalPlayer.selectedItem.ToString(CultureInfo.InvariantCulture) + "|" +
                hotbarBounds.X.ToString("R", CultureInfo.InvariantCulture) + "|" + hotbarBounds.Y.ToString("R", CultureInfo.InvariantCulture) + "|" +
                hotbarBounds.Z.ToString("R", CultureInfo.InvariantCulture) + "|" + hotbarBounds.W.ToString("R", CultureInfo.InvariantCulture) + "|" + (Main.SmartCursorEnabled ? "1" : "0") + "|" +
                (Main.LocalPlayer.inventory[Main.LocalPlayer.selectedItem].type > 0 ? "1" : "0");
            File.WriteAllText(Path.Combine(root, "state.tmp"), state);
            string destination = Path.Combine(root, "state");
            // Single game-thread writer; native readers tolerate an absent snapshot.
            if (File.Exists(destination)) File.Delete(destination);
            File.Move(Path.Combine(root, "state.tmp"), destination);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    bool CanDraw()
    {
        return enabled && !Main.gameMenu && !Main.ingameOptionsWindow && !Main.hideUI && Main.LocalPlayer != null && !Main.LocalPlayer.dead;
    }
    bool CustomInventory()
    {
        // Keep complete engine UI for containers, shops and NPC services.
        return CanDraw() && Main.playerInventory && !vanillaInventory &&
            Main.LocalPlayer.chest == -1 && Main.npcShop == 0 && !Main.InGuideCraftMenu && Main.npcChatText == "" && !Main.ingameOptionsWindow;
    }
    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        if(enabled&&SourceEditingControls&&nativeUiOwned&&Stopwatch.GetTimestamp()<nativeUiExpires) {
            // Original MobileMenuSystem.ModifyInterfaceLayers ordering: retain
            // the engine's HUD fallback but remove the options early-exit layers.
            layers.RemoveAll(layer=>layer.Name=="Vanilla: Ingame Options"||layer.Name=="Vanilla: Interface Logic 3"||layer.Name=="Vanilla: Settings Button"||layer.Name=="Vanilla: Builder Accessories Bar"||layer.Name=="Vanilla: Cursor"||layer.Name=="Vanilla: Radial Hotbars"||layer.Name=="Vanilla: Hotbar"||layer.Name=="Vanilla: Inventory");
            if(uiPage=="interface-editor"&&interfacePreview?.inventory==true)layers.RemoveAll(layer=>layer.Name=="Vanilla: Resource Bars"||layer.Name=="Vanilla: Map / Minimap"||layer.Name=="Vanilla: Info Accessories Bar"||layer.Name=="Vanilla: NPC / Sign Dialog");
            if(uiPage=="touch-editor"&&editorPreview?.hud==false||uiPage=="interface-editor"&&interfacePreview?.pause==true&&!interfacePreview.inventory&&!interfacePreview.external)layers.Clear();
            bool background=uiPage=="touch-editor"?editorPreview?.background??true:interfacePreview?.background??true;
            if(!background)layers.Insert(0,new LegacyGameInterfaceLayer("PocketUIBridge: Source editor background",()=>{Main.spriteBatch.Draw(Main.magicPixel,new Rectangle(0,0,Main.screenWidth,Main.screenHeight),new Color(29,33,41));return true;},InterfaceScaleType.None));
            layers.Add(new LegacyGameInterfaceLayer("PocketUIBridge: Source editor preview",()=>{DrawEditorPreview();DrawSourceInterfacePreview();return true;},InterfaceScaleType.None));return;
        }
        if (!CanDraw()) return;
        if(SourceNativeInputLive&&Main.playerInventory&&!CustomInventory()) {
            // Prepared interface layers run for the paused legacy inventory too.
            // Claim toolbar input before vanilla slots, then draw it above them.
            layers.Insert(0,new LegacyGameInterfaceLayer("PocketUIBridge: Native inventory toolbar input",()=>{MobileJoystick.MobileTouchInput.BeginFrame();ProcessSourceFallbackToolbar();return true;},InterfaceScaleType.None));
            layers.Add(new LegacyGameInterfaceLayer("PocketUIBridge: Native inventory toolbar",DrawLiveSourceControls,InterfaceScaleType.None));
        }
        if(SourceNativeInputLive&&!Main.playerInventory)layers.Add(new LegacyGameInterfaceLayer("PocketUIBridge: Original source controls",DrawLiveSourceControls,InterfaceScaleType.None));
        int hotbar = layers.FindIndex(layer => layer.Name == "Vanilla: Hotbar");
        if (hotbar >= 0 && !Main.playerInventory)
            layers[hotbar] = new LegacyGameInterfaceLayer("PocketUIBridge: Hotbar", DrawHotbar, InterfaceScaleType.UI);
        if (CustomInventory())
        {
            // MobileInventorySystem.ModifyInterfaceLayers: inventory hides the
            // minimap/resource HUD and the native settings/info-accessory layers.
            foreach (var layer in layers)
                if (layer.Name == "Vanilla: Map / Minimap" || layer.Name == "Vanilla: Resource Bars" || layer.Name == "Vanilla: Settings Button" || layer.Name == "Vanilla: Info Accessories Bar") layer.Active = false;
        }
        int inventory = layers.FindIndex(layer => layer.Name == "Vanilla: Inventory");
        if (inventory >= 0 && CustomInventory())
            layers[inventory] = new LegacyGameInterfaceLayer("PocketUIBridge: Inventory", DrawSourceInventory, InterfaceScaleType.UI);
    }
    bool DrawHotbar()
    {
        if(!CanDraw()||Main.playerInventory||Main.mapFullscreen)return true;
        float old=Main.inventoryScale;
        Main.spriteBatch.End();Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise);
        try{DrawSourceHotbarLayout(Main.screenWidth,Main.screenHeight,false);}
        finally{Main.inventoryScale=old;Main.spriteBatch.End();Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise,null,Main.UIScaleMatrix);}
        return true;
    }
    void DrawSourceHotbarLayout(int width,int height,bool editing) {
        var player=Main.LocalPlayer;if(!player.active||player.dead||player.ghost)return;
        var config=MobileJoystick.MobileJoystickConfig.Instance;
        var h=MobileJoystick.MobileJoystickLayout.CreateHotbarLayout(config,width,height);
        var all=Rectangle.Union(Rectangle.Union(h.InventoryButton,h.SettingsButton),Rectangle.Union(h.GetSlot(0),h.GetSlot(9)));
        if(!editing)hotbarBounds=new Vector4(all.X/(float)width,all.Y/(float)height,all.Width/(float)width,all.Height/(float)height);
        inventoryUsed=false;
        if(config.ControlLayout!=MobileJoystick.MobileControlLayoutMode.Custom) {
            foreach(var button in new[]{h.InventoryButton,h.SettingsButton}) {
                bool backpack=button==h.InventoryButton;
                MobileJoystick.NativeControlTheme.Legacy(Main.spriteBatch,backpack?"BackpackIcon":"Settings",button.Center.ToVector2(),button.Width*.8f,Color.White*config.Opacity);
                if(!editing&&Click(button)){if(backpack)Main.playerInventory=!Main.playerInventory;else {BeginNativePauseHandoff();Terraria.IngameOptions.Open();uiPage="pause";nativeNeedsPresentation=true;}}
            }
        }
        for(int i=0;i<10;i++) {
            var slot=h.GetSlot(i);var item=player.inventory[i];bool selected=player.selectedItem==i;
            string material=selected?(item.favorited?"SlotFavoriteSelected":"SlotSelected"):item.favorited?"SlotFavorite":item.type<=0?"Slot":"SlotOccupied";
            InventorySurface(slot,material,selected?Color.White:Color.White*.86f);
            if(item.type>0){float previous=Main.inventoryScale;try{Main.inventoryScale=slot.Width/52f*.9f;ItemSlot.Draw(Main.spriteBatch,ref item,ItemSlot.Context.ChatItem,new Vector2(slot.X+slot.Width*.05f,slot.Y+slot.Height*.05f),Color.White);}finally{Main.inventoryScale=previous;}}
            if(editing||!Hover(slot))continue;
            player.mouseInterface=true;ItemSlot.MouseHover(player.inventory,0,i);
            if(Main.mouseRight&&Main.mouseRightRelease&&item.type>0){ItemSlot.RightClick(player.inventory,0,i);Recipe.FindRecipes();Main.mouseRightRelease=false;}
            if(Main.mouseLeft&&Main.mouseLeftRelease){if(Main.mouseItem.type<=0)player.selectedItem=i;else{ItemSlot.LeftClick(player.inventory,0,i);Recipe.FindRecipes();}Main.mouseLeftRelease=false;}
        }
    }
}
