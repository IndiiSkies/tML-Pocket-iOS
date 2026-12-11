using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.UI.ResourceSets;
using MobileJoystick;
[assembly:System.Runtime.Versioning.TargetFramework(".NETCoreApp,Version=v8.0")]
namespace PocketUIBridge {public sealed class PocketBridgeEntry : Terraria.ModLoader.Mod {}}
public sealed partial class PocketUIBridgeSystem {
    void DrawModernFancyLife(On_FancyClassicPlayerResourcesDisplaySet.orig_DrawLifeBar original,FancyClassicPlayerResourcesDisplaySet self,SpriteBatch batch) {
        if(!SourceReserveToolbar){original(self,batch);return;}
        DrawSourceHudPlaced(()=>original(self,batch),MobileInterfaceRegion.Life,new Vector2(SourceLifeOffset(Main.screenWidth,SourceToolbarBounds(Main.screenWidth,Main.screenHeight)),0));
    }
    void DrawModernFancyMana(On_FancyClassicPlayerResourcesDisplaySet.orig_DrawManaBar original,FancyClassicPlayerResourcesDisplaySet self,SpriteBatch batch) {
        if(!SourceReserveToolbar){original(self,batch);return;}
        var toolbar=SourceToolbarBounds(Main.screenWidth,Main.screenHeight);
        DrawSourceHudPlaced(()=>original(self,batch),MobileInterfaceRegion.Mana,new Vector2(0,NativeHudMetrics.ManaOffset(toolbar.Bottom,Main.UIScale)));
    }
}
