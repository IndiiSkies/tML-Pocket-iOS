using Microsoft.Xna.Framework;
using Terraria;
using MobileJoystick;

public sealed partial class PocketUIBridge {
    bool inventoryToolsOpen,toolsOpenAtFrameStart;
    void BeginSourceInventoryTools() {
        toolsOpenAtFrameStart=inventoryToolsOpen;if(!inventoryToolsOpen)return;
        inventoryUsed=true;bool inside=layout.InventoryTools.Contains(pointer.ToPoint());
        for(int i=0;!inside&&i<3;i++)inside=layout.InventoryTool(i).Bounds.Contains(pointer.ToPoint());
        if(pointerPressed&&(!inside||layout.LeftAction(8).Bounds.Contains(pointer.ToPoint())))inventoryToolsOpen=false;
    }
    // MobileInventoryTools.DrawInventoryTools, with the legacy ruler state.
    // 1.3 has no BuilderToggle/BlockSwap implementation: retain the source's
    // disabled-button presentation rather than mapping it to a different action.
    void DrawSourceInventoryTools() {
        if(!inventoryToolsOpen)return;
        inventoryUsed=!toolsOpenAtFrameStart;InventorySurface(layout.InventoryTools,"Tool",Color.White);
        var p=Main.LocalPlayer;var ruler=layout.InventoryTool(0);
        bool enabled=p.rulerLine;var tint=Color.White*(!enabled?.3f:p.builderAccStatus[0]==0?1f:.55f);
        RecordSourceElement(ruler,"Ruler");if(!DrawElementOverride(ruler,tint)){InventorySurface(ruler,"Tool",Color.White*(enabled?.86f:.3f));InventoryGlyph("Ruler",ruler,tint);}
        if(enabled&&Click(ruler)){p.builderAccStatus[0]=(p.builderAccStatus[0]+1)%2;Main.PlaySound(Terraria.ID.SoundID.MenuTick);}
        IconButton(layout.InventoryTool(1),"BlockSwapOff",T("BlockSwap"),false,false);
        var config=MobileJoystickConfig.Instance;
        if(IconButton(layout.InventoryTool(2),config.QuickStackToNearbyChests?"QuickStackNearby":"QuickStackCurrent",T("QuickStackInventory"))){bool previous=config.QuickStackToNearbyChests;config.QuickStackToNearbyChests=!previous;uiSourceDirty=true;if(!SaveNativeSettings())config.QuickStackToNearbyChests=previous;}
    }
}
