using System;
using System.Collections;
using ReLogic.Graphics;
using Math = System.Math;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Newtonsoft.Json;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;
using MobileJoystick;

public sealed partial class PocketUIBridge {
    internal static bool SourceEditingControls=>SourceInstance!=null&&(SourceInstance.uiPage=="touch-editor"||SourceInstance.uiPage=="interface-editor");
    internal static void SourceWarn(string message,Exception error){SourceInstance?.Logger.Warn(message,error);}
    MobileInventoryLayout layout;
    int selectedSlot=-1,rightPage=1,leftPage;
    readonly List<Tuple<Rectangle,bool>> visibilityTicks=new List<Tuple<Rectangle,bool>>();
    bool inventoryUsed;
    readonly Dictionary<string,Texture2D> sourceInventoryTextures=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
    Dictionary<string,string> sourceStrings=new Dictionary<string,string>();
    DateTime sourceProfileStamp,sourceStringsStamp;
    static readonly MethodInfo sourceSort=typeof(Main).Assembly.GetType("Terraria.UI.ItemSorting")?.GetMethod("SortInventory",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
    void PollSourceInventoryProfile() {
        try {
        var path=Path.Combine(root,"ui-interface.json");
        if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)!=sourceProfileStamp&&new FileInfo(path).Length<=1024*1024) {
            var profile=JsonConvert.DeserializeObject<MobileInterfaceLayoutProfile>(File.ReadAllText(path));profile?.Validate();
            MobileJoystickConfig.Instance.InterfaceLayout=profile;sourceProfileStamp=File.GetLastWriteTimeUtc(path);
        }
        path=Path.Combine(root,"ui-strings.json");
        if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)!=sourceStringsStamp&&new FileInfo(path).Length<=1024*1024) {
            sourceStrings=JsonConvert.DeserializeObject<Dictionary<string,string>>(File.ReadAllText(path))??new Dictionary<string,string>();sourceStringsStamp=File.GetLastWriteTimeUtc(path);
        }
        } catch(JsonException ex){uiError=ex.Message;} catch(ArgumentException ex){uiError=ex.Message;}
    }
    string T(string key) {string value;return sourceStrings.TryGetValue(key,out value)?value:key;}
    Texture2D OriginalTexture(string name)=>SourceLoadTexture("MobileInventory/"+name);
    Texture2D SourceLoadTexture(string name) {
        Texture2D texture;if(sourceInventoryTextures.TryGetValue(name,out texture))return texture;
        var file=Path.Combine(root,"ui-art",name+".rawimg");
        if(!File.Exists(file))return null;
        using(var reader=new BinaryReader(File.OpenRead(file))) {
            if(reader.ReadInt32()!=1)return null;int w=reader.ReadInt32(),h=reader.ReadInt32();
            if(w<=0||h<=0||w>1024||h>1024||reader.BaseStream.Length!=12L+w*h*4L)return null;
            var colors=new Color[w*h];for(int i=0;i<colors.Length;i++)colors[i]=new Color(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
            texture=new Texture2D(Main.instance.GraphicsDevice,w,h);texture.SetData(colors);sourceInventoryTextures[name]=texture;return texture;
        }
    }
    void DisposeSourceInventory() {foreach(var texture in sourceInventoryTextures.Values)texture.Dispose();sourceInventoryTextures.Clear();}
    // MobileInventoryArtwork.DrawSurface / DrawGlyph; default-frame fallback is
    // the upstream fallback when an original recipe material is unavailable.
    void InventorySurface(Rectangle bounds,string material,Color tint) {
        drawingInventoryAreas.Add(bounds);
        string uri;var profile=MobileMenuSystem.InterfaceLayoutDraft??MobileJoystickConfig.Instance.InterfaceLayout;
        if(profile?.InventoryTextures?.TryGetValue(material,out uri)==true&&CustomControlTextures.Draw(Main.spriteBatch,uri,bounds.Center.ToVector2(),new Vector2(bounds.Width,bounds.Height),tint,stretch:true))return;
        var texture=OriginalTexture(material);
        Main.spriteBatch.Draw(texture??(material=="SlotSelected"||material=="SlotFavoriteSelected"||material=="ToolSelected"||material=="TabSelected"?Main.inventoryBack14Texture:Main.inventoryBackTexture),bounds,tint);
    }
    void InventoryGlyph(string name,Rectangle bounds,Color tint,float fit=.82f) {
        if(name=="Category1"||name=="Category3") {var item=new Item();item.SetDefaults(name=="Category1"?Terraria.ID.ItemID.WoodenChair:Terraria.ID.ItemID.RegenerationPotion);CraftItemIcon(item,bounds,tint);return;}
        var texture=OriginalTexture(name);if(texture==null)return;
        float scale=Math.Min(bounds.Width,bounds.Height)*fit/Math.Max(texture.Width,texture.Height);
        Main.spriteBatch.Draw(texture,new Vector2(bounds.Center.X,bounds.Center.Y),null,tint,0,new Vector2(texture.Width,texture.Height)/2,scale,SpriteEffects.None,0);
    }
    bool Hover(Rectangle r) {return r.Contains(Main.mouseX,Main.mouseY);}
    bool Click(Rectangle r) {
        if(sourceInventoryPreview||inventoryUsed||!Hover(r)||!(pointerPressed||Main.mouseLeft&&Main.mouseLeftRelease))return false;
        inventoryUsed=true;Main.LocalPlayer.mouseInterface=true;Main.mouseLeftRelease=false;Main.PlaySound(Terraria.ID.SoundID.MenuTick);return true;
    }
    bool NavigationButton(InventoryElement element,string glyph,string hint,bool active) {
        Rectangle r=element;RecordSourceElement(element,active?"TabSelected":"Slot");if(!DrawElementOverride(element,Color.White*.9f)){InventorySurface(r,active?"TabSelected":"Slot",Color.White*.9f);InventoryGlyph(glyph,r,Color.White,.72f);}
        if(Hover(r))Main.LocalPlayer.mouseInterface=true;return Click(r);
    }
    bool IconButton(InventoryElement element,string icon,string hint,bool active=false,bool enabled=true) {
        Rectangle r=element;string material=active?"ToolSelected":icon=="Favorite"||icon=="Unfavorite"||icon=="Sort"?"Slot":icon.StartsWith("QuickStack",StringComparison.Ordinal)||icon=="Settings"?"SlotPink":"Tool";
        RecordSourceElement(element,material);if(!DrawElementOverride(element,Color.White*.86f)){InventorySurface(r,material,Color.White*.86f);InventoryGlyph(icon,r,enabled?Color.White:Color.White*.3f);}if(enabled&&Main.mouseLeft&&Hover(r))InventorySurface(r,"ToolOutline",Color.White);
        return enabled&&Click(r);
    }
    // DrawPhoneSlot, with 1.3's real ItemSlot callbacks and ChatItem rendering.
    // No arrays, cloned mod items or item mutations cross into the host VM.
    void PhoneSlot(Item[] items,int context,int index,InventoryElement element,bool locked=false) {
        Rectangle r=element;Item item=items[index];bool selected=context==0&&index==selectedSlot;
        var slot=new SourceInventorySlot{Items=items,Context=context,Index=index,Bounds=r,Locked=locked};gestureSlots.Add(slot);
        string material=selected?(item.favorited?"SlotFavoriteSelected":"SlotSelected"):
            context==0&&item.favorited?"SlotFavorite":context==0&&item.type>0?"SlotOccupied":
            context==8||context==10||context>=16&&context<=20?"SlotGreen":context==9||context==11||context==12||context==33?"SlotTeal":context==3||context==4||context==32?"SlotPurple":context==6?"Tool":"Slot";
        bool equipment=context==8||context==9||context==10||context==11||context==12||context>=16&&context<=20||context==33;
        Color tint=locked?Color.White*.22f:selected?Color.White:Color.White*(equipment&&item.type<=0?.4f:.86f);
        RecordSourceElement(element,material);if(!DrawElementOverride(element,tint))InventorySurface(r,material,tint);
        float old=Main.inventoryScale;
        try {
            Main.inventoryScale=r.Width/(float)Main.inventoryBackTexture.Width;
            if(!sourceInventoryPreview&&Hover(r)) {
                Main.LocalPlayer.mouseInterface=true;
                if(!inventoryUsed) {
                    if(pointerPressed&&Main.mouseItem.type<=0&&!Main.mouseRight&&!Main.keyState.IsKeyDown(Keys.LeftShift)&&!Main.keyState.IsKeyDown(Keys.RightShift)&&!Main.keyState.IsKeyDown(Keys.LeftControl)&&!Main.keyState.IsKeyDown(Keys.RightControl)&&!Main.keyState.IsKeyDown(Keys.LeftAlt)&&!Main.keyState.IsKeyDown(Keys.RightAlt)) {
                        ItemSlot.MouseHover(items,Math.Abs(context),index);
                        if(ReferenceEquals(items,Main.LocalPlayer.inventory)&&index<50){selectedSlot=index;Main.LocalPlayer.selectedItem=index;}
                        BeginSourceInventoryDrag(slot);
                    } else if(pointerPressed&&Main.mouseItem.type>0&&!locked)SourceCursorClick(slot);
                    else if(inventoryFinger==null&&!pointerReleased){if(!locked||Main.mouseItem.type<=0)ItemSlot.Handle(items,context,index);else ItemSlot.MouseHover(items,Math.Abs(context),index);}
                    inventoryUsed=true;
                }
            }
            if(item.type>0) {Main.inventoryScale*=.9f;ItemSlot.Draw(Main.spriteBatch,ref item,ItemSlot.Context.ChatItem,new Vector2(r.X+r.Width*.05f,r.Y+r.Height*.05f),locked?Color.Gray:Color.White);}
            else {string placeholder=context==1?"EmptyCoin":context==2?"EmptyAmmo":context==8?(index==0?"EmptyHead":index==1?"EmptyBody":"EmptyLegs"):context==9?(index==10?"EmptyVanityHead":index==11?"EmptyVanityBody":"EmptyVanityLegs"):context==10?"EmptyAccessory":context==11?"EmptyVanityAccessory":context==12||context==33?"EmptyDye":context==16?"EmptyGrapple":context==17?"EmptyMount":context==18?"EmptyMinecart":context==19?"EmptyPet":context==20?"EmptyLightPet":context==6?"Trash":null;if(placeholder!=null)InventoryGlyph(placeholder,r,Color.White*(locked?.12f:.3f),.68f);}
        } finally {Main.inventoryScale=old;}
    }
    static readonly FieldInfo fontCharacters=typeof(DynamicSpriteFont).GetField("_spriteCharacters",BindingFlags.Instance|BindingFlags.NonPublic);
    internal static bool GlyphMetrics(DynamicSpriteFont font,char code,out Rectangle padding,out Rectangle glyph) {
        padding=glyph=Rectangle.Empty;var table=fontCharacters?.GetValue(font) as IDictionary;
        if(table==null||!table.Contains(code))return false;
        var entry=table[code];var type=entry.GetType();padding=(Rectangle)type.GetField("Padding").GetValue(entry);glyph=(Rectangle)type.GetField("Glyph").GetValue(entry);return true;
    }
    void Text(string text,Rectangle r,float size=.8f,Color? color=null) {
        var font=Main.fontMouseText;
        float scale=Math.Min(size*MobileJoystickConfig.Instance.UIFontScale*layout.Scale,(r.Width-4*layout.Scale)/Math.Max(1,font.MeasureString(text).X));
        int top=int.MaxValue,bottom=int.MinValue;
        foreach(char c in text)if(!char.IsWhiteSpace(c)&&GlyphMetrics(font,c,out var padding,out var glyph)){top=Math.Min(top,padding.Y);bottom=Math.Max(bottom,padding.Y+glyph.Height);}
        Vector2 pos=new Vector2(r.Center.X-font.MeasureString(text).X*scale/2,r.Center.Y-(top==int.MaxValue?font.LineSpacing/2f:(top+bottom)/2f)*scale);
        int edge=Math.Max(1,(int)layout.Scale);
        for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++)if(x!=0||y!=0)Main.spriteBatch.DrawString(font,text,pos+new Vector2(x*edge,y*edge),Color.Black,0,Vector2.Zero,scale,SpriteEffects.None,0);
        Main.spriteBatch.DrawString(font,text,pos,color??Color.White,0,Vector2.Zero,scale,SpriteEffects.None,0);
    }
    void DrawSourceBag() {
        var p=Main.LocalPlayer;
        for(int i=0;i<50;i++)PhoneSlot(p.inventory,0,i,layout.Inventory(i));
        Text(T("Coins"),layout.Apply(MobileInterfaceRegion.CoinAmmo,layout.At(572,40,44,20)),.65f);Text(T("Ammo"),layout.Apply(MobileInterfaceRegion.CoinAmmo,layout.At(622,40,44,20)),.65f);
        for(int i=50;i<58;i++)PhoneSlot(p.inventory,i<54?1:2,i,layout.CoinAmmo(i));
        bool hasSelection=selectedSlot>=0&&selectedSlot<50&&p.inventory[selectedSlot].type>0;
        bool favorite=hasSelection&&p.inventory[selectedSlot].favorited;
        if(IconButton(layout.LeftAction(1),favorite?"Unfavorite":"Favorite",T(favorite?"Unfavorite":"Favorite"),false,hasSelection))p.inventory[selectedSlot].favorited=!favorite;
        // 1.4's stack-transfer / builder APIs do not exist in the pinned game.
        // Their source fallback is the real native inventory, preserving mod data.
        if(IconButton(layout.LeftAction(2),"Split",T("SplitStack"),false,hasSelection&&p.inventory[selectedSlot].stack>1))OpenSourceNativeInventory();
        if(IconButton(layout.LeftAction(3),"Settings",T("Settings"))){BeginNativePauseHandoff();Terraria.IngameOptions.Open();uiPage="pause";nativeNeedsPresentation=true;return;}
        if(IconButton(layout.LeftAction(6),"Sort",T("Sort"),false,sourceSort!=null)){sourceSort.Invoke(null,null);Recipe.FindRecipes();}
        if(IconButton(layout.LeftAction(7),MobileJoystickConfig.Instance.QuickStackToNearbyChests?"QuickStackNearby":"QuickStackCurrent",T("QuickStackInventory"))){if(MobileJoystickConfig.Instance.QuickStackToNearbyChests)p.QuickStackAllChests();Recipe.FindRecipes();}
        if(IconButton(layout.LeftAction(8),"InventorySort",T("Tools")))inventoryToolsOpen=!inventoryToolsOpen;
        trashSlot[0]=p.trashItem;PhoneSlot(trashSlot,6,0,layout.Trash);if(!sourceInventoryPreview)p.trashItem=trashSlot[0];DrawSelectedItemAction();
    }
    void Visibility(Rectangle slot,bool hidden,Action toggle) {
        int size=Math.Max(1,slot.Width/3);Rectangle r=new Rectangle(slot.Right-size,slot.Top,size,size);
        visibilityTicks.Add(Tuple.Create(r,hidden));if(Click(r))toggle();
    }
    static void SyncAppearance(){if(Main.netMode==1)NetMessage.SendData(Terraria.ID.MessageID.SyncPlayer,-1,-1,null,Main.myPlayer);}
    void DrawSourceEquipment() {
        var p=Main.LocalPlayer;int rows=Math.Min(8+(Main.expertMode?Math.Max(0,p.extraAccessorySlots):0),Math.Min(p.armor.Length-10,p.dye.Length));
        for(int i=0;i<rows;i++){
            int slot=i;Rectangle functional=layout.Armor(slot,0);
            if(slot>=3&&slot<p.hideVisual.Length)Visibility(functional,p.hideVisual[slot],()=>{p.hideVisual[slot]=!p.hideVisual[slot];SyncAppearance();});
            PhoneSlot(p.armor,slot<3?8:10,slot,layout.Armor(slot,0));PhoneSlot(p.armor,slot<3?9:11,slot+10,layout.Armor(slot,1));PhoneSlot(p.dye,12,slot,layout.Armor(slot,2));
        }
        for(int i=0;i<5;i++){
            int slot=i,context=i==0?19:i==1?20:i==2?18:i==3?17:16;Rectangle r=layout.MiscEquipment(i);
            if(i<2)Visibility(r,p.hideMisc[i],()=>{if(slot==0)p.TogglePet();else p.ToggleLight();SyncAppearance();});
            PhoneSlot(p.miscEquips,context,i,layout.MiscEquipment(i));PhoneSlot(p.miscDyes,33,i,layout.MiscEquipment(i,true));
        }
        // Original loadout footer; 1.3 has no switching API, so keep the
        // original glyph unavailable instead of assigning an unrelated action.
        RecordSourceElement(layout.LoadoutButton,"Loadout");
        if(!DrawElementOverride(layout.LoadoutButton,Color.White*.3f)){InventorySurface(layout.LoadoutButton,"SlotGreen",Color.White*.3f);InventoryGlyph("Loadout",layout.LoadoutButton,new Color(110,255,135)*.3f,.78f);}
        RecordSourceElement(layout.Defense,"Defense");if(!DrawElementOverride(layout.Defense,Color.White))InventoryGlyph("Defense",layout.Defense,Color.White,1);Text(p.statDefense.ToString(),layout.Defense,1.05f);
    }
    string SourceTeamCooldownHint()=>Main.teamCooldown>0?" ("+(Main.teamCooldown/60.0).ToString("0.0")+"s)":"";
    readonly NativeTeamCooldown sourceTeamCooldown = new NativeTeamCooldown();
    void DrawSourcePvp() {
        Main.teamCooldown=sourceTeamCooldown.Refresh(Main.teamCooldown,InventoryUiTick);
        var p=Main.LocalPlayer;Rectangle hostile=layout.PvpToggle;RecordSourceElement(layout.PvpToggle,"Pvp");var pvp=Main.PVPTexture[0];
        var frame=new Rectangle(((p.hostile?2:0)+(Hover(hostile)&&Main.teamCooldown==0?1:0))*pvp.Width/4,p.team*pvp.Height/6,pvp.Width/4-2,pvp.Height/6-1);
        if(!DrawElementOverride(layout.PvpToggle,Color.White))Main.spriteBatch.Draw(pvp,hostile,frame,Color.White);drawingInventoryAreas.Add(hostile);
        if(Hover(hostile))Main.hoverItemName=T("TogglePvP")+SourceTeamCooldownHint();
        if(Click(hostile)&&Main.teamCooldown==0){Main.teamCooldown=sourceTeamCooldown.Begin(Main.teamCooldownLen,InventoryUiTick);p.hostile=!p.hostile;NetMessage.SendData(30 /* pinned Main.DrawPVPIcons packet */,-1,-1,null,Main.myPlayer);}
        for(int i=0;i<6;i++){
            Rectangle r=layout.Team(i);RecordSourceElement(layout.Team(i),"Pvp");var teams=Main.PVPTexture[1];var teamFrame=new Rectangle(i*teams.Width/6,0,teams.Width/6-2,teams.Height);
            if(p.team==i||Hover(r))Main.spriteBatch.Draw(Main.PVPTexture[2],r,Color.White);
            if(!DrawElementOverride(layout.Team(i),Color.White))Main.spriteBatch.Draw(teams,r,teamFrame,Color.White);drawingInventoryAreas.Add(r);
            if(Hover(r))Main.hoverItemName=T("Team")+" "+i+SourceTeamCooldownHint();
            if(!Click(r)||Main.teamCooldown!=0||p.team==i)continue;
            if(!p.TeamChangeAllowed())Main.NewText(Lang.misc[84].Value,255,240,20);
            else{Main.teamCooldown=sourceTeamCooldown.Begin(Main.teamCooldownLen,InventoryUiTick);p.team=i;NetMessage.SendData(Terraria.ID.MessageID.PlayerTeam,-1,-1,null,Main.myPlayer);}
        }
    }
    static Rectangle ActionInset(Rectangle r,int x,int y,int w,int h)=>new Rectangle(r.X+r.Width*x/62,r.Y+r.Height*y/62,Math.Max(1,r.Width*w/62),Math.Max(1,r.Height*h/62));
    void DrawSelectedItemAction() {
        if(selectedSlot<0||selectedSlot>=50)return;var p=Main.LocalPlayer;Item item=p.inventory[selectedSlot];
        bool rightClick=ItemLoader.CanRightClick(item),equip=item.accessory||item.headSlot>=0||item.bodySlot>=0||item.legSlot>=0||item.mountType>=0||(item.shoot>0&&item.shoot<Main.projHook.Length&&Main.projHook[item.shoot]);
        Rectangle r=layout.SelectedAction;RecordSourceElement(layout.SelectedAction,"SlotPurple");InventorySurface(r,"SlotPurple",item.type<=0?Color.White*.3f:Color.White*.86f);DrawElementOverride(layout.SelectedAction,item.type<=0?Color.White*.3f:Color.White);
        Rectangle icon=ActionInset(r,10,4,42,42);float old=Main.inventoryScale;
        try{Main.inventoryScale=icon.Width/(float)Main.inventoryBackTexture.Width;ItemSlot.Draw(Main.spriteBatch,ref item,ItemSlot.Context.ChatItem,new Vector2(icon.X,icon.Y),Color.White);}finally{Main.inventoryScale=old;}
        Text(T(rightClick?"OpenUse":equip?"Equip":"Use"),ActionInset(r,0,42,62,20),rightClick?.65f:.8f);
        if(item.type<=0||!Click(r))return;
        if(rightClick){bool right=Main.mouseRight,release=Main.mouseRightRelease;try{Main.mouseRight=Main.mouseRightRelease=true;ItemSlot.RightClick(p.inventory,0,selectedSlot);}finally{Main.mouseRight=right;Main.mouseRightRelease=release;}Recipe.FindRecipes();}
        else if(equip){ItemSlot.SwapEquip(p.inventory,0,selectedSlot);Recipe.FindRecipes();}
        else{p.selectedItem=selectedSlot;sourceSelectedUse=true;}
    }
    bool DrawSourceInventory() {
        if(!CustomInventory())return true;
        int mx=Main.mouseX,my=Main.mouseY;float oldScale=Main.inventoryScale;Color oldBack=Main.inventoryBack;
        Main.spriteBatch.End();Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise);
        Vector2 sampledPointer=pointer;
        try {
            PublishInventoryOwner(true);ReadInventoryPointer();sampledPointer=pointer;if(pendingTouchPress.HasValue)pointer=pendingTouchPress.Value;
            Main.mouseX=(pointerDown||pointerPressed||pointerReleased)?(int)pointer.X:(int)(mx*Main.UIScale);Main.mouseY=(pointerDown||pointerPressed||pointerReleased)?(int)pointer.Y:(int)(my*Main.UIScale);Main.inventoryBack=Color.White;inventoryUsed=false;
            layout=new MobileInventoryLayout(Main.screenWidth,Main.screenHeight);BeginSourceInventoryGesture();visibilityTicks.Clear();BeginSourceInventoryTools();
            if(NavigationButton(layout.LeftTab(0),"Bag",T("Inventory"),leftPage==0)){if(leftPage==0){Main.playerInventory=false;return true;}leftPage=0;Main.EquipPage=0;}
            if(NavigationButton(layout.LeftTab(1),"House",T("Housing"),leftPage==1)){leftPage=1;Main.EquipPage=0;}
            if(NavigationButton(layout.LeftTab(2),"Pvp","PvP",leftPage==2)){leftPage=2;Main.EquipPage=0;}
            for(int i=0;i<2;i++)if(NavigationButton(layout.RightTab(i),i==0?"Craft":"Equipment",T(i==0?"Crafting":"Equipment"),rightPage==i)){if(i==0&&rightPage==0)ToggleSourceCraftingSize();else rightPage=rightPage==i?-1:i;}
            if(leftPage==0)DrawSourceBag();else if(leftPage==1)DrawSourceHousing();else if(leftPage==2)DrawSourcePvp();if(rightPage==1)DrawSourceEquipment();else if(rightPage==0)DrawSourceCrafting();DrawSourceInventoryTools();FinishSourceInventoryGesture();foreach(var tick in visibilityTicks)InventoryGlyph(tick.Item2?"VisibilityOff":"VisibilityOn",tick.Item1,Color.White,1);
        } finally {visibleInventoryAreas.Clear();visibleInventoryAreas.AddRange(drawingInventoryAreas);pointer=sampledPointer;pendingTouchPress=null;pointerPressed=pointerReleased=false;Main.mouseX=mx;Main.mouseY=my;Main.inventoryScale=oldScale;Main.inventoryBack=oldBack;Main.spriteBatch.End();Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise,null,Main.UIScaleMatrix);}
        return true;
    }
}
