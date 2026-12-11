using Microsoft.Xna.Framework;
namespace Terraria {
 public class Item {public int type,stack=1,prefix;public Item Clone()=>(Item)MemberwiseClone();}
 public class Player {public Item[] inventory=Enumerable.Range(0,58).Select(_=>new Item()).ToArray();public int itemAnimation,itemTime,selectedItem;public bool dead,noItems,CCed,controlUseItem,mouseInterface;}
 public static class Main {public static int screenWidth=1000,screenHeight=600,cursorOverride;public static bool mouseLeft,mouseLeftRelease;public static Player LocalPlayer=new();public static Item mouseItem=new();public static Microsoft.Xna.Framework.Graphics.SpriteBatch spriteBatch;public static float inventoryScale;}
 public static class Recipe {public static int Calls;public static void FindRecipes(){Calls++;}}
}
namespace Terraria.ModLoader {public abstract class ModPlayer {protected Terraria.Player player=Terraria.Main.LocalPlayer;public virtual void SetControls(){}}}
namespace Terraria.UI {
 public static class ItemSlot {
  public static List<string> Calls=new();public static Func<int,Terraria.Item,int> Accept=(_,_)=>0;
  public static int PickItemMovementAction(Terraria.Item[] items,int context,int index,Terraria.Item item){Calls.Add("check:"+context+":"+index);return Accept(context,item);}
  public static void LeftClick(Terraria.Item[] items,int context,int index){Calls.Add("click:"+context+":"+index);(Terraria.Main.mouseItem,items[index])=(items[index],Terraria.Main.mouseItem);}
  public static class Context {public const int ChatItem=14;}
  public static void Draw(Microsoft.Xna.Framework.Graphics.SpriteBatch b,ref Terraria.Item i,int c,Vector2 p,Color color){}
 }
}
public sealed partial class PocketUIBridge {
 string root,uiSession="0123456789abcdef0123456789abcdef";int selectedSlot=-1;
 sealed class Layout {public float Scale=1;public Rectangle At(float x,float y)=>new((int)x,(int)y,48,48);}
 Layout layout=new();
 public PocketUIBridge(string root){this.root=root;SourceInstance=this;Directory.CreateDirectory(Path.Combine(root,"ui-inventory-input"));}
 public void Queue(long sequence,string phase,float x,float y,string finger="1",string session=null){File.WriteAllText(Path.Combine(root,"ui-inventory-input",sequence.ToString("D20")+".txt"),$"{session??uiSession}|{sequence}|{finger}|{phase}|{x.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{y.ToString(System.Globalization.CultureInfo.InvariantCulture)}|1");}
 public void Read()=>ReadInventoryPointer();
 public void Mouse(bool down,float x,float y,bool active=true)=>CaptureInventoryMouse(active,down,x,y);
 public (bool down,bool pressed,bool released,float x,float y,string finger) State=>(pointerDown,pointerPressed,pointerReleased,pointer.X,pointer.Y,inventoryFinger);
 public Vector2? CapturedPress=>pendingTouchPress;
 public void Close()=>PublishInventoryOwner(false);
 public bool Dragging=>dragSource.HasValue;
 public void Begin(Terraria.Item[] items,int context,int index){pointer=new Vector2(100,100);BeginSourceInventoryDrag(new(){Items=items,Context=context,Index=index,Bounds=new(80,80,48,48)});}
 public void Validate()=>BeginSourceInventoryGesture();
 public void Transfer(Terraria.Item[] target,int context,int index,bool locked=false){CommitSourceInventoryDrag(new(){Items=target,Context=context,Index=index,Bounds=new(200,200,48,48),Locked=locked});}
 public void Distance(float x,float y)=>UpdateSourceDragDistance(new Vector2(x,y));
 public bool IsDragging=>dragging;
}

namespace MobileJoystick { static class MobileJoystickPlayer { internal static void SetControls(Terraria.Player p){} } }
public sealed partial class PocketUIBridge { internal static bool SourceNativeInputLive=>false; }
