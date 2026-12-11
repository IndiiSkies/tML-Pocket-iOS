using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
new PocketUIBridgeSystem().Test();
if(args.Length>=1){
 void Fields(string file,string type,params string[] wanted){
  using var stream=File.OpenRead(file);using var pe=new PEReader(stream);var md=pe.GetMetadataReader();
  var td=md.TypeDefinitions.Select(md.GetTypeDefinition).Single(t=>md.GetString(t.Namespace)+"."+md.GetString(t.Name)==type);
  var names=td.GetFields().Select(f=>md.GetString(md.GetFieldDefinition(f).Name)).ToHashSet();
  foreach(string name in wanted)if(!names.Contains(name))throw new Exception("Runtime accessor field missing: "+type+"::"+name);
 }
 string game=Path.GetFullPath(args[0]);Fields(Path.Combine(game,"tModLoader.dll"),"Terraria.Main","_uiScaleMatrix");
 Fields(Path.Combine(game,"tModLoader.dll"),"Terraria.ModLoader.Default.ModAccessorySlotPlayer","exAccessorySlot","exDyesAccessory","exHideAccessory");
 Fields(Path.Combine(game,"tModLoader.dll"),"Terraria.ModLoader.AccessorySlotLoader","slotDrawLoopCounter");
 string fna=File.Exists(Path.Combine(game,"FNA.dll"))?Path.Combine(game,"FNA.dll"):Directory.EnumerateFiles(Path.Combine(game,"Libraries"),"FNA.dll",SearchOption.AllDirectories).First();
 Fields(fna,"Microsoft.Xna.Framework.Graphics.SpriteBatch","beginCalled","sortMode","blendState","samplerState","depthStencilState","rasterizerState","customEffect","transformMatrix");
 Console.WriteLine("PASS real runtime metadata: original Android mod-slot and SpriteBatch field accessors exist");
}
if(args.Length>=2){
 using var stream=File.OpenRead(args[1]);using var pe=new PEReader(stream);var md=pe.GetMetadataReader();
 var td=md.TypeDefinitions.Select(md.GetTypeDefinition).Single(t=>md.GetString(t.Namespace)=="MobileJoystick"&&md.GetString(t.Name)=="MobileItemDrawing");
 foreach(var handle in td.GetMethods()){
  var m=md.GetMethodDefinition(handle);
  if(m.RelativeVirtualAddress==0)throw new Exception("tML eager JIT would reject MobileItemDrawing::"+md.GetString(m.Name));
 }
 Console.WriteLine("PASS compiled SpriteBatch adapter: every rendering/accessor method has a managed RVA for tML eager JIT");
}
public partial class PocketUIBridgeSystem {
    bool CustomInventory()=>true;
    (bool active,bool down,float x,float y) captured;
    void CaptureInventoryMouse(bool active,bool down,float x,float y)=>captured=(active,down,x,y);
    Layout layout=new();int equipmentPage;bool inventoryUsed,pointerPressed=true;bool hovered=true,click;object clickTarget;
    List<int> rows=new();List<int> modPage;Color glyph;string hint;
    void DrawArmorRow(int slot)=>rows.Add(slot);
    void DrawModEquipment(List<int> slots,AccessorySlotLoader loader,ModAccessorySlotPlayer p)=>modPage=slots;
    bool DrawElement(object element,Color color,string name)=>false;
    void InventoryGlyph(string name,object bounds,Color color,float fit=0){if(name=="Loadout")glyph=color;}
    void InventoryButtonSurface(object bounds,string material,Color color,bool enabled=true){}
    void Tooltip(object bounds,string text)=>hint=text;
    void Text(string text,object bounds,float scale){}
    bool Click(object bounds){bool result=click&&ReferenceEquals(bounds,clickTarget??layout.LoadoutButton);if(result)click=false;return result;}
    bool Hover(object bounds)=>hovered;
    string T(string key)=>key;
    bool IconButton(object bounds,string icon,string hint,bool active)=>Click(bounds);
    void Visibility(object bounds,bool hidden,Action toggle){}
    void SyncAppearance(){}
    void PhoneSlot(object slots,int context,int index,object rect){}
    void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    public void Test(){
        Microsoft.Xna.Framework.Input.Mouse.State=new(){X=1030,Y=221,LeftButton=Microsoft.Xna.Framework.Input.ButtonState.Pressed};
        CaptureModernInventoryMouse();
        Check(captured==(true,true,1030f,221f),"Modern inventory must use raw pixel mouse coordinates like Android, before Terraria UI scale conversion");
        var p=Main.LocalPlayer;
        for(int index=0;index<3;index++){
            p.CurrentLoadoutIndex=index;DrawLoadoutButton();
            Check(p.CurrentLoadoutIndex==index,"Drawing changed loadout");
            Check(glyph==new[]{new Color(110,255,135),new Color(120,185,255),new Color(255,145,210)}[index],"Loadout source tint");
            Check(hint.EndsWith(" "+(index+1)),"Loadout tooltip index");
            click=true;DrawLoadoutButton();Check(p.CurrentLoadoutIndex==(index+1)%3,"Loadout does not cycle through actual game API");
        }
        rows.Clear();p.Demon=true;p.Master=true;DrawModernSourceEquipment();Check(rows.SequenceEqual(Enumerable.Range(0,10)),"Modern special accessory rows missing");
        var loader=LoaderManager.Get<AccessorySlotLoader>();p.Slots.SlotCount=21;loader.Hidden.Add(1);loader.Hidden.Add(2);loader.Disabled.Add(3);
        var visible=VisibleModSlots(p.Slots,loader);Check(visible.Count==18&&!visible.Contains(1)&&!visible.Contains(2)&&!visible.Contains(3),"Mod slots ignored source visibility/usability");
        equipmentPage=99;DrawModernSourceEquipment();Check(equipmentPage==2&&modPage.SequenceEqual(visible),"Mod slot page/clamp mismatch");
        clickTarget=layout.ModEquipmentButton;click=true;DrawModernSourceEquipment();Check(equipmentPage==0,"Mod pages do not wrap to normal equipment");
        var toggle=new BuilderToggle();
        pointerPressed=true;inventoryUsed=false;DrawInventoryBuilderToggle(toggle,new(),"BlockSwapOff","BlockSwap");Check(toggle.CurrentState==1&&!Main.mouseLeftRelease&&inventoryUsed,"Builder toggle did not use source callback");
        inventoryUsed=false;toggle.Allow=false;DrawInventoryBuilderToggle(toggle,new(),"BlockSwapOff","BlockSwap");Check(toggle.CurrentState==1,"Builder callback veto ignored");
        toggle.Allow=true;toggle.Enabled=false;inventoryUsed=false;DrawInventoryBuilderToggle(toggle,new(),"Ruler","Ruler");Check(toggle.CurrentState==1&&!inventoryUsed,"Unavailable toggle changed");
        toggle.Enabled=true;pointerPressed=false;DrawInventoryBuilderToggle(toggle,new(),"Ruler","Ruler");Check(toggle.CurrentState==1,"Toggle changed without fresh press");
        Console.WriteLine("PASS actual generated Android methods: loadout colors/tooltip/cycle, modern accessory rows, mod-slot visibility/page/clamp/wrap, BuilderToggle callback/veto/availability/press guards");
    }
}
public record struct Color(int R,int G,int B){public static Color White=>new(255,255,255);public static Color operator*(Color c,float f)=>c;}
public class Rectangle{}
public class InventoryElement:Rectangle{}
public class Layout{public InventoryElement LoadoutButton=new(),Defense=new(),ModEquipmentButton=new();public InventoryElement MiscEquipment(int n,bool dye=false)=>new();}
public class Player{
 public int CurrentLoadoutIndex,statDefense;public object[] Loadouts=new object[3];public bool[] hideMisc=new bool[2];public bool unlockedSuperCart,enabledSuperCart,Demon,Master;public object miscEquips,miscDyes;
 public ModAccessorySlotPlayer Slots=new();public T GetModPlayer<T>() where T:ModAccessorySlotPlayer=>(T)Slots;
 public void TrySwitchingLoadout(int i)=>CurrentLoadoutIndex=i;public bool CanDemonHeartAccessoryBeShown()=>Demon;public bool CanMasterModeAccessoryBeShown()=>Master;public void TogglePet(){}public void ToggleLight(){}
}
public class ModAccessorySlotPlayer{public int SlotCount;}
public class AccessorySlotLoader{public HashSet<int> Hidden=new(),Disabled=new();public bool IsHidden(int i)=>Hidden.Contains(i);public bool ModdedIsItemSlotUnlockedAndUsable(int i,Player p)=>!Disabled.Contains(i);public bool ModdedCanSlotBeShown(int i)=>false;}
public static class LoaderManager{static AccessorySlotLoader loader=new();public static T Get<T>()=>(T)(object)loader;}
public static class Main{public static Player LocalPlayer=new();public static bool mouseLeftRelease=true;}
public struct SoundStyle{}
public static class SoundID{public static SoundStyle MenuTick;}
public static class SoundEngine{public static void PlaySound(SoundStyle? style){}}
public class BuilderToggle{public bool Enabled=true,Allow=true;public int CurrentState,NumberOfStates=2;public bool Active()=>Enabled;public bool OnLeftClick(ref SoundStyle? sound)=>Allow;}

namespace Microsoft.Xna.Framework.Input {
 public enum ButtonState {Released,Pressed}
 public struct MouseState {public int X,Y;public ButtonState LeftButton;}
 public static class Mouse {public static MouseState State;public static MouseState GetState()=>State;}
}
