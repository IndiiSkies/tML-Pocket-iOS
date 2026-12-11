using System;
using Math=System.Math;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using MobileJoystick;

// MobileResourceLayoutSystem classic-resource path, adapted to the prepared
// legacy Main draw hooks. The engine still draws health, mana, buff art/hover.
public sealed partial class PocketUIBridge {
    bool drawingSourceBuffs;
    Point sourceBuffOrigin;
    int sourceBuffColumns;
    bool SourceHudEnabled=>(MobileJoystickInput.EnabledThisFrame||SourceEditingControls)&&!Main.gameMenu;
    bool SourceReserveToolbar=>SourceHudEnabled&&!MobileJoystickInput.ControlsHidden;
    Rectangle SourceToolbarBounds(int width,int height) {
        var config=MobileJoystickConfig.Instance;var bounds=MobileJoystickLayout.GetToolbarButton(config,0,width,height);
        foreach(var button in MobileJoystickLayout.CreateControlsLayout(config,width,height).Buttons)
            if((button.Action==MobileControlAction.Chat||button.Action==MobileControlAction.Map||button.Action==MobileControlAction.MapStyle||button.Action==MobileControlAction.PerformanceDisplay)&&button.Bounds.Top<height/4)bounds=Rectangle.Union(bounds,button.Bounds);
        return bounds;
    }
    float SourceLifeOffset(int width,Rectangle toolbar)=>NativeHudMetrics.LifeOffset(width,toolbar.Left,Main.UIScale);
    void SourceBuffGrid(int width,int height,out Point origin,out int columns) {
        var bar=MobileJoystickLayout.CreateHotbarLayout(MobileJoystickConfig.Instance,width,height);
        int x,y;NativeHudMetrics.BuffGrid(bar.GetSlot(9).Right,bar.Scale,width,Main.UIScale,out x,out y,out columns);origin=new Point(x,y);
    }
    Rectangle SourceHudBounds(MobileInterfaceRegion region,int width,int height) {
        float ui=Main.UIScale;Rectangle toolbar=SourceToolbarBounds(width,height);
        if(region==MobileInterfaceRegion.Buffs){Point origin;int columns;SourceBuffGrid(width,height,out origin,out columns);int slots=Math.Max(1,Array.FindLastIndex(Main.LocalPlayer.buffType,type=>type>0)+1);return SourceHudPixels(origin.X,origin.Y,Math.Min(slots,columns)*38,((slots+columns-1)/columns)*50,ui);}
        if(region==MobileInterfaceRegion.Life)return SourceHudPixels(width/ui-310+SourceLifeOffset(width,toolbar),4,274,82,ui);
        return SourceHudPixels(width/ui-55,(toolbar.Bottom+14f)/ui-18,54,300,ui);
    }
    static Rectangle SourceHudPixels(float x,float y,float width,float height,float ui)=>new Rectangle((int)Math.Round(x*ui),(int)Math.Round(y*ui),Math.Max(1,(int)Math.Round(width*ui)),Math.Max(1,(int)Math.Round(height*ui)));
    void DrawSourceHudPlaced(Action draw,MobileInterfaceRegion region,Vector2 offset) {
        float scale=1;var profile=MobileMenuSystem.InterfaceLayoutDraft??MobileJoystickConfig.Instance.InterfaceLayout;
        if(profile?.Has(region)==true){int w=Main.screenWidth,h=Main.screenHeight;var source=SourceHudBounds(region,w,h);var safe=new MobileInventoryLayout(w,h).SafeViewport;var placed=MobileInterfaceLayoutProfile.Transform(profile.Get(region),source,source,new Rectangle(0,0,w,h),safe);scale=placed.Width/(float)source.Width;offset=offset*scale+(placed.TopLeft()-source.TopLeft()*scale)/Main.UIScale;}
        if(scale==1&&offset==Vector2.Zero){draw();return;}
        int mx=Main.mouseX,my=Main.mouseY;var batch=Main.spriteBatch;
        batch.End();batch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.PointClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise,null,Matrix.CreateScale(scale)*Matrix.CreateTranslation(offset.X,offset.Y,0)*Main.UIScaleMatrix);
        var mouse=(new Vector2(mx,my)-offset)/scale;Main.mouseX=(int)mouse.X;Main.mouseY=(int)mouse.Y;
        try{draw();}finally{Main.mouseX=mx;Main.mouseY=my;batch.End();batch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullCounterClockwise,null,Main.UIScaleMatrix);}
    }
    void DrawSourceLife(On.Terraria.Main.orig_DrawInterface_Resources_Life original){if(!SourceReserveToolbar){original();return;}DrawSourceHudPlaced(()=>original(),MobileInterfaceRegion.Life,new Vector2(SourceLifeOffset(Main.screenWidth,SourceToolbarBounds(Main.screenWidth,Main.screenHeight)),0));}
    void DrawSourceMana(On.Terraria.Main.orig_DrawInterface_Resources_Mana original){if(!SourceReserveToolbar){original();return;}var toolbar=SourceToolbarBounds(Main.screenWidth,Main.screenHeight);DrawSourceHudPlaced(()=>original(),MobileInterfaceRegion.Mana,new Vector2(0,NativeHudMetrics.ManaOffset(toolbar.Bottom,Main.UIScale)));}
    void DrawSourceBuffs(On.Terraria.Main.orig_DrawInterface_Resources_Buffs original,Main main){if(!SourceHudEnabled){original(main);return;}SourceBuffGrid(Main.screenWidth,Main.screenHeight,out sourceBuffOrigin,out sourceBuffColumns);drawingSourceBuffs=true;try{DrawSourceHudPlaced(()=>original(main),MobileInterfaceRegion.Buffs,Vector2.Zero);}finally{drawingSourceBuffs=false;}}
    int DrawSourceBuffIcon(On.Terraria.Main.orig_DrawBuffIcon original,int text,int slot,int type,int x,int y){if(drawingSourceBuffs){x=sourceBuffOrigin.X+slot%sourceBuffColumns*38;y=sourceBuffOrigin.Y+slot/sourceBuffColumns*50;}return original(text,slot,type,x,y);}
}
