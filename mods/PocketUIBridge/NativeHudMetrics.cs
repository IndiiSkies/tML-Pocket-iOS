using System;
// Pixel/logical conversions from MobileResourceLayoutSystem. Keeping these
// independent of graphics lets the pinned adapter exercise scale boundaries.
internal static class NativeHudMetrics {
    internal static float LifeOffset(int width,int toolbarLeft,float ui)=>Math.Min(0f,20f-(width-toolbarLeft+12f)/ui);
    internal static float ManaOffset(int toolbarBottom,float ui)=>Math.Max(0f,(toolbarBottom+14f)/ui-30f);
    internal static void BuffGrid(int hotbarRight,float hotbarScale,int width,float ui,out int x,out int y,out int columns){x=(int)((hotbarRight+10f*hotbarScale)/ui);y=(int)(6f*hotbarScale/ui);columns=Math.Max(1,Math.Min(10,((int)(width*.6f/ui)-x)/38));}
}
