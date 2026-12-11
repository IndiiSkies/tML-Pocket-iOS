"""Compile pinned Android inventory methods through the existing iOS bridge ABI.
Only the 1.4.4 template imports these methods; legacy/1.4.3 inputs are untouched.
"""
import hashlib,json,re
from pathlib import Path
ROOT=Path(__file__).resolve().parent.parent
SOURCE=ROOT/'mods/PocketUIBridge/Modern/Source'
def read(name):
 data=(SOURCE/(name+'.cs')).read_bytes();manifest=json.loads((SOURCE/'sources.json').read_text())
 if hashlib.sha256(data).hexdigest()!=manifest['files'][name+'.cs']['sha256']:raise ValueError('Upstream source integrity: '+name)
 return data.decode()
def method(text,name):
 match=re.search(r'(?m)^\s*(?:(?:private|internal|public)\s+)?(?:static\s+)?[^\n;=]*\b'+name+r'\([^\n]*\)\s*\{',text)
 if not match:raise ValueError('Missing original method '+name)
 start=match.start();opening=text.index('{',match.start());depth=0
 tokens=re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|@?"(?:""|\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|[{}]')
 for token in tokens.finditer(text,opening):
  if token[0]=='{':depth+=1
  elif token[0]=='}':
   depth-=1
   if depth==0:return text[start:token.end()]
 raise ValueError('Unclosed original method '+name)
def replace_method(text,name,body):return text.replace(method(text,name),body)
def adapt(text,name):
 if name=='NativeGameplaySettings.cs':
  marker='wanted=Main.UIScaleWanted,world=!Main.gameMenu'
  if marker not in text:raise ValueError('Modern diagnostic snapshot anchor changed')
  text=text.replace(marker,'modernInventory=Main.gameMenu?null:new{screen=new[]{Main.screenWidth,Main.screenHeight},ui=Main.UIScale,rawMouse=new[]{Microsoft.Xna.Framework.Input.Mouse.GetState().X,Microsoft.Xna.Framework.Input.Mouse.GetState().Y},gameMouse=new[]{Main.mouseX,Main.mouseY},pointer=new[]{pointer.X,pointer.Y},finger=inventoryFinger,loadout=Main.LocalPlayer.CurrentLoadoutIndex,blockSwap=BuilderToggle.BlockSwap.CurrentState,equipmentPage=equipmentPage,inventory=Main.playerInventory,leftPage=leftPage,rightPage=rightPage,recipes=craftingRecipes.Count},'+marker)
  return text.replace('blockSwap=BuilderToggle.', 'blockSwap=Terraria.ModLoader.BuilderToggle.')
 if name=='NativeLiveControls.cs':
  old='CaptureInventoryMouse(CustomInventory(),Main.mouseLeft,Main.mouseX,Main.mouseY);'
  if old not in text:raise ValueError('Modern inventory mouse capture anchor changed')
  return text.replace(old,'CaptureModernInventoryMouse();')
 if name=='NativeInventorySource.cs':
  text=replace_method(text,'DrawSourceEquipment','    void DrawSourceEquipment()=>DrawModernSourceEquipment();')
  text=text.replace('PublishInventoryOwner(true);ReadInventoryPointer();','Terraria.GameInput.PlayerInput.SetZoom_Unscaled();PublishInventoryOwner(true);ReadInventoryPointer();')
  text=text.replace('pointerPressed=pointerReleased=false;Main.mouseX=mx;', 'pointerPressed=pointerReleased=false;Terraria.GameInput.PlayerInput.SetZoom_UI();Main.mouseX=mx;')
  return text
 if name=='NativeInventoryTools.cs':return replace_method(text,'DrawSourceInventoryTools','    void DrawSourceInventoryTools(){DrawModernSourceInventoryTools(true);DrawHeldInventoryHint();}')
 return text
def generate(stage):
 parts=[]
 for name,methods in {'MobileInventoryArtwork':['DrawLoadoutButton','InventoryButtonSurface','InventoryFrame'], 'MobileInventoryPages':['VisibleModSlots','DrawEquipment','DrawArmorRow','DrawModEquipment'], 'MobileInventoryTools':['DrawInventoryTools','DrawInventoryBuilderToggle','DrawHeldInventoryHint'],'MobileInventorySystem':['Tooltip']}.items():
  parts.extend(method(read(name),m) for m in methods)
 body='\n'.join(parts)
 body=body.replace('DrawEquipment()', 'DrawModernSourceEquipment()').replace('DrawInventoryTools(bool fresh)','DrawModernSourceInventoryTools(bool fresh)')
 body=body.replace('new InventoryGestureSlot(items, context, itemIndex, r, !enabled)','new SourceInventorySlot{Items=items,Context=context,Index=itemIndex,Bounds=r,Locked=!enabled}').replace('dragSource is InventoryGestureSlot source','dragSource is SourceInventorySlot source')
 body=body.replace('touchInput','(inventoryFinger != null)').replace('!UseNativeInventoryClick','true').replace('BeginInventoryDrag(', 'BeginSourceInventoryDrag(')
 # Same inventory gesture and source material/profile adapter used by legacy.
 body=body.replace('RecordHitArea(bounds);','drawingInventoryAreas.Add(bounds);')
 body=re.sub(r'\bused\b','inventoryUsed',body)
 body=re.sub(r'(?<!\w)Slot\(', 'PhoneSlot(',body)
 header='''using System;
using Math = System.Math;
using System.IO;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Default;
using Terraria.UI;
using ReLogic.Graphics;
using MobileJoystick;
public sealed partial class PocketUIBridgeSystem {
    void CaptureModernInventoryMouse(){
        var mouse=Microsoft.Xna.Framework.Input.Mouse.GetState();
        CaptureInventoryMouse(CustomInventory(),mouse.LeftButton==Microsoft.Xna.Framework.Input.ButtonState.Pressed,mouse.X,mouse.Y);
    }
    int equipmentPage;
    bool toolsBlockFrame;
    string heldHint;
    Rectangle heldHintBounds;
    ulong heldHintExpires;
    string QuickStackGlyph=>MobileJoystickConfig.Instance.QuickStackToNearbyChests?"QuickStackNearby":"QuickStackCurrent";
    static void SetSlotScale(Rectangle r)=>Main.inventoryScale=r.Width/(float)TextureAssets.InventoryBack.Value.Width;
    bool DrawElement(InventoryElement element,Color tint,string material){RecordSourceElement(element,material);return DrawElementOverride(element,tint);}
    static MobileInterfaceLayoutProfile TextureProfile=>(Main.ingameOptionsWindow?MobileMenuSystem.InterfaceLayoutDraft:null)??MobileJoystickConfig.Instance?.InterfaceLayout;
    static bool DrawMaterialOverride(SpriteBatch batch,string key,Rectangle bounds,Color tint,float fit=1f)=>key!=null&&TextureProfile?.InventoryTextures?.TryGetValue(key,out var png)==true&&CustomControlTextures.Draw(batch,png,bounds.Center.ToVector2(),bounds.Size()*fit,tint,stretch:fit==1f);
'''
 output=stage/'ModernInventory.cs';output.write_text(header+body+'\n}\n')
 native=stage/'MobileInventoryNative.cs';native.write_text(read('MobileInventoryNative'))
 drawing=read('MobileItemDrawing').replace('using MonoMod.RuntimeDetour;','')
 # iOS uses managed hooks; do not introduce the Android native SpriteBatch detour.
 drawing=drawing.replace(method(drawing,'HookBatchBegin'),'')
 # tML eagerly inspects method RVAs and rejects .NET UnsafeAccessor externs.
 # Cached reflection addresses the same source fields without native detours.
 accessor=re.compile(r'\[UnsafeAccessor\(UnsafeAccessorKind\.(StaticField|Field), Name = "([^"]+)"\)\]\s*private static extern ref (\w+) (\w+)\((\w+) (\w+)\);')
 def field(match):
  kind,name,typ,method_name,owner,arg=match.groups()
  flags='System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.'+('Static' if kind=='StaticField' else 'Instance')
  return 'private static readonly System.Reflection.FieldInfo '+method_name+'Field=typeof('+owner+').GetField("'+name+'",'+flags+')??throw new MissingFieldException("'+owner+'::'+name+'");\n private static '+typ+' '+method_name+'('+owner+' '+arg+')=>('+typ+')'+method_name+'Field.GetValue('+('null' if kind=='StaticField' else arg)+');'
 drawing,count=accessor.subn(field,drawing)
 if count!=9:raise ValueError('Original item drawing accessors changed: '+str(count))
 drawing=re.sub(r'UiMatrix\(null\) = ([^;]+);',r'UiMatrixField.SetValue(null, \1);',drawing)
 renderer=stage/'MobileItemDrawing.cs';renderer.write_text(drawing)
 return [output,native,renderer]
