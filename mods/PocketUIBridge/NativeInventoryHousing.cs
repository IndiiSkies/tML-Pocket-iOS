using System;
using Math = System.Math;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using MobileJoystick;

public sealed partial class PocketUIBridge {
    int housingPage,housingNpc=-1;bool housingCursor;
    internal static bool SourceHousingCursorActive=>SourceInstance!=null&&SourceInstance.leftPage==1&&SourceInstance.housingCursor;
    // MobileInventoryPages.HousingHeads / DrawHousing / HandleHousingRoomPress.
    // Legacy equivalents: Main.instance.mouseNPC and NPC.TypeToHeadIndex replace the
    // 1.4 mouseNPCIndex/type and TownNPCProfiles APIs; assignment stays native.
    void DrawSourceHousing() {
        var heads=new List<Tuple<int,int>>{Tuple.Create(-1,0)};
        var types=new HashSet<int>();var drawnHeads=new HashSet<int>();
        for(int i=0;i<Main.maxNPCs;i++) {
            var npc=Main.npc[i];if(!npc.active||!npc.townNPC||types.Contains(npc.type))continue;
            int head=NPC.TypeToHeadIndex(npc.type);if(head<=0||head>=Main.npcHeadTexture.Length||!drawnHeads.Add(head))continue;
            types.Add(npc.type);heads.Add(Tuple.Create(i,head));
        }
        int pages=Math.Max(1,(heads.Count+49)/50);housingPage=Math.Max(0,Math.Min(housingPage,pages-1));
        for(int cell=0;cell<50&&housingPage*50+cell<heads.Count;cell++) {
            var entry=heads[housingPage*50+cell];var element=layout.Housing(cell);Rectangle r=element;
            string material=housingCursor&&housingNpc==entry.Item1?"SlotSelected":"Slot";
            RecordSourceElement(element,material);if(!DrawElementOverride(element,Color.White*.86f))InventorySurface(r,material,Color.White*.86f);
            Texture2D head=Main.npcHeadTexture[entry.Item2];if(head!=null){float scale=Math.Min(1f,36f/Math.Max(head.Width,head.Height))*(r.Width/48f);Main.spriteBatch.Draw(head,r.Center.ToVector2(),null,Color.White,0,new Vector2(head.Width,head.Height)/2,scale,SpriteEffects.None,0);}
            if(Hover(r)){Main.LocalPlayer.mouseInterface=true;Main.hoverItemName=entry.Item1<0?Lang.inter[8].Value:Main.npc[entry.Item1].FullName;}
            if(Main.mouseItem.type<=0&&Click(r)){housingNpc=entry.Item1;housingCursor=true;Main.instance.mouseNPC=entry.Item2;}
        }
        if(pages>1){if(HousingTextButton(layout.HousingPrevious,"<"))housingPage=Math.Max(0,housingPage-1);Text((housingPage+1)+"/"+pages,layout.Apply(MobileInterfaceRegion.Housing,layout.LeftActionDefault(3)),.65f);if(HousingTextButton(layout.HousingNext,">"))housingPage=Math.Min(pages-1,housingPage+1);}
        Text(T("SelectAHeadThenClickARoom"),layout.Within(MobileInterfaceRegion.Housing,58,314,490,32),.7f);
        if(!housingCursor||sourceInventoryPreview||inventoryUsed||!pointerPressed||Main.mouseItem.type>0||drawingInventoryAreas.Exists(r=>r.Contains(pointer.ToPoint())))return;
        inventoryUsed=true;Main.LocalPlayer.mouseInterface=true;
        Point tile=MobileWorldInteraction.ToWorld(pointer).ToTileCoordinates();if(!WorldGen.InWorld(tile.X,tile.Y,1))return;
        int index=housingNpc;if(index>=0&&(index>=Main.maxNPCs||!Main.npc[index].active)){Main.instance.mouseNPC=-1;housingCursor=false;return;}
        if(!WorldGen.MoveTownNPC(tile.X,tile.Y,index))return;
        if(index<0)Main.NewText(Lang.inter[39].Value,255,240,20);else{Main.instance.mouseNPC=-1;housingCursor=false;WorldGen.moveRoom(tile.X,tile.Y,index);Main.PlaySound(Terraria.ID.SoundID.MenuTick);}
    }
    bool HousingTextButton(InventoryElement element,string text){Rectangle r=element;RecordSourceElement(element,"Tool");if(!DrawElementOverride(element,Color.White))InventorySurface(r,"Tool",Color.White);Text(text,r);return Click(r);}
    void OpenSourceNativeInventory() {
        vanillaInventory=true;PublishInventoryOwner(false);
        MobileJoystickInput.Reset();MobileWorldInteraction.Reset();
        sourceInputWasLive=false;
    }
}
