namespace Terraria {
 public struct TileColorCache { public byte Color, WallColor; public bool FullbrightBlock,FullbrightWall,InvisibleBlock,InvisibleWall; }
 public struct Tile { public int Index; public bool active()=>Main.Active[Index]; public bool lava()=>false; public ref ushort type=>ref Main.Types[Index]; public ref byte liquid=>ref Main.Liquids[Index]; public void UseBlockColors(TileColorCache color){} }
 public struct Tilemap { public Tile this[int x,int y]=>new(){Index=x*Main.maxTilesY+y}; }
 public static class Main { public static Tilemap tile; public static int maxTilesX=1300,maxTilesY=50;public static double worldSurface=40;public static bool[] tileSolid=[true,true,true];public static bool[] Active=new bool[65000];public static ushort[] Types=new ushort[65000];public static byte[] Liquids=new byte[65000]; }
 public static class WorldGen { public static volatile bool gen; public static int beachDistance,grassSpread;public static bool tenthAnniversaryWorldGen,growGrassUnderground;
  public static bool InWorld(int x,int y,int fluff)=>x>=fluff&&y>=fluff&&x<Main.maxTilesX-fluff&&y<Main.maxTilesY-fluff;
  public static void SpreadGrass(int i,int j,int dirt=0,int grass=2,bool repeat=true,TileColorCache color=default) { }
  public static int RunGrassProbe(){Array.Clear(Main.Active);Array.Clear(Main.Types);grassSpread=0;for(int x=20;x<1220;x++)Main.Active[x*Main.maxTilesY+20]=true;SpreadGrass(20,20);return Main.Types.Count(t=>t==2);}
 }
}
namespace Terraria.ID { public static class TileID { public static class Sets {public static bool[] CanBeClearedDuringGeneration=[true,true,true];} } }
