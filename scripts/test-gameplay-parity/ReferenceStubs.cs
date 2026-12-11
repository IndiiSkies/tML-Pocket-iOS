namespace Microsoft.Xna.Framework {
 public readonly record struct Point(int X,int Y);
 public readonly record struct Rectangle(int X,int Y,int Width,int Height) {
 public int Left=>X;public int Top=>Y;public int Right=>X+Width;public int Bottom=>Y+Height;public Point Center=>new(X+Width/2,Y+Height/2);
 public bool Contains(Point p)=>p.X>=X&&p.Y>=Y&&p.X<Right&&p.Y<Bottom;
 public static Rectangle Empty=>new();
 public static Rectangle Union(Rectangle a,Rectangle b)=>new(System.Math.Min(a.X,b.X),System.Math.Min(a.Y,b.Y),System.Math.Max(a.Right,b.Right)-System.Math.Min(a.X,b.X),System.Math.Max(a.Bottom,b.Bottom)-System.Math.Min(a.Y,b.Y));
 }
 public readonly record struct Color(int R,int G,int B,int A=255){public static Color White=>new(255,255,255);public static Color Lerp(Color a,Color b,float f)=>new((int)(a.R+(b.R-a.R)*f),(int)(a.G+(b.G-a.G)*f),(int)(a.B+(b.B-a.B)*f),(int)(a.A+(b.A-a.A)*f));public static Color operator*(Color a,float f)=>new((int)(a.R*f),(int)(a.G*f),(int)(a.B*f),(int)(a.A*f));}
 public static class MathHelper {public static float Clamp(float f,float lo,float hi)=>System.Math.Clamp(f,lo,hi);}
}
namespace Microsoft.Xna.Framework.Graphics {
 public sealed record Texture2D(int Width,int Height);
 public sealed class SpriteBatch {
 public List<(Microsoft.Xna.Framework.Rectangle Source,Microsoft.Xna.Framework.Rectangle Destination)> Parts=new();
 public void Draw(Texture2D t,Microsoft.Xna.Framework.Rectangle destination,Microsoft.Xna.Framework.Rectangle source,Microsoft.Xna.Framework.Color tint)=>Parts.Add((source,destination));
 public void Draw(Texture2D t,Microsoft.Xna.Framework.Rectangle destination,Microsoft.Xna.Framework.Color tint)=>Parts.Add((new(0,0,t.Width,t.Height),destination));
 }
}
namespace Terraria {public static class Main {public static float UIScaleWanted=1;public static bool InGuideCraftMenu;}}
namespace Terraria.GameContent {public static class TextureAssets{public static MobileJoystick.TextureRef MagicPixel=new();}}
namespace MobileJoystick {
 internal enum MobileInterfaceRegion {Hotbar,InventoryItems,CoinAmmo,InventoryActions,Equipment,Crafting,CalamityDifficulty,Housing,Pvp,Container,Shop,Reforge,StackSplit,Life,Mana,Buffs,Chat,Emotes,Minimap,InfoDisplays,PerformanceHud,CharacterSelect,WorldSelect,MultiplayerBrowser,CharacterCreate,WorldCreate,PauseMenu,SettingsMenu,NpcDialog}
 internal sealed class MobileInterfaceLayoutProfile {
 public Dictionary<string,object> InventoryElements=>null;public bool Has(MobileInterfaceRegion r)=>false;public object Get(MobileInterfaceRegion r)=>null;
 public static Microsoft.Xna.Framework.Rectangle Transform(object p,Microsoft.Xna.Framework.Rectangle a,Microsoft.Xna.Framework.Rectangle b,Microsoft.Xna.Framework.Rectangle c)=>a;
 public static Microsoft.Xna.Framework.Rectangle Transform(object p,Microsoft.Xna.Framework.Rectangle a,Microsoft.Xna.Framework.Rectangle b,Microsoft.Xna.Framework.Rectangle c,Microsoft.Xna.Framework.Rectangle d)=>a;
 }
 internal static class MobileTitleEditor {public static MobileInterfaceLayoutProfile Draft=>null;}
 internal static class MobileMenuSystem {public static MobileInterfaceLayoutProfile InterfaceLayoutDraft=>null;}
 internal sealed class MobileJoystickConfig {public static MobileJoystickConfig Instance=>null;public MobileInterfaceLayoutProfile InterfaceLayout=>null;public float UIFontScale=>1.18f;public int EdgePadding=>18;public MobileHotbarOrientation HotbarOrientation=>MobileHotbarOrientation.Vertical;}
 internal enum MobileHotbarOrientation {Vertical,Horizontal}
 internal static class MobileJoystickLayout {public static float GetControlScale(MobileJoystickConfig c,int w,int h)=>1.8f*System.Math.Min(h/1080f,w/1920f);public static Microsoft.Xna.Framework.Rectangle DefaultMinimapBounds(MobileJoystickConfig c,int w,int h)=>new();}
 internal static class MobileChatLayout {public static Microsoft.Xna.Framework.Rectangle DefaultBounds(MobileInterfaceRegion r,int w,int h)=>new();}
 internal static class MobilePerformanceHud {public static Microsoft.Xna.Framework.Rectangle DefaultBounds(int w,int h)=>new();}
 internal static class MobileResourceLayoutSystem {public static Microsoft.Xna.Framework.Rectangle DefaultBounds(MobileInterfaceRegion r,int w,int h)=>new();}
 internal static class MobileCalamityUiSystem {public static Microsoft.Xna.Framework.Rectangle DifficultyBounds=>new();}
 public sealed class TextureRef {public Microsoft.Xna.Framework.Graphics.Texture2D Value=>new(64,64);}
 internal static class UiTextureAssets {public static TextureRef Request(string name)=>new();}
 internal static class MobileInterfaceSkin {public static bool DrawPanel(Microsoft.Xna.Framework.Graphics.SpriteBatch b,Microsoft.Xna.Framework.Rectangle r,Microsoft.Xna.Framework.Color tint,bool gradient)=>false;}
}
