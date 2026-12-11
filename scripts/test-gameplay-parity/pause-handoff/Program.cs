using System.Diagnostics;
new PocketUIBridge().Test();
public sealed partial class PocketUIBridge {
 bool enabled=true,nativeUiOwned,SourceNativeInputLive=true,nativeInventoryBeforePause,nativeNeedsPresentation;long nativeUiExpires;string uiPage="game";
 void DrawEditorPreview(){}void DrawSourceInterfacePreview(){}
 public void Test() {
  Terraria.Main.playerInventory=true;
  int originalDraws=0;
  SourceOptionsOpened(()=>{
   Terraria.Main.ingameOptionsWindow=true;
   DrawNativeOptions((m,b)=>originalDraws++,new Terraria.Main(),new Microsoft.Xna.Framework.Graphics.SpriteBatch());
  });
  if(originalDraws!=0||!nativeInventoryBeforePause||uiPage!="pause"||!nativeNeedsPresentation||!Terraria.Main.LocalPlayer.mouseInterface)throw new Exception("Actual open/draw hooks leaked the first options frame");
  long before=Stopwatch.GetTimestamp();BeginNativePauseHandoff();long first=Stopwatch.GetTimestamp();
  if(!OwnsNativePauseAt(first)||nativeUiOwned)throw new Exception("First options frame leaked before native acknowledgement");
  long expiry=nativePauseHandoffUntil;
  if(expiry<before+2*Stopwatch.Frequency||OwnsNativePauseAt(expiry))throw new Exception("Missing presenter has no bounded fallback");
  nativeUiOwned=true;nativeUiExpires=expiry+Stopwatch.Frequency;
  if(!OwnsNativePauseAt(expiry)||OwnsNativePauseAt(nativeUiExpires))throw new Exception("Acknowledged lease takeover/expiry failed");
  nativeUiOwned=false;nativePauseHandoffUntil=0;
  DrawNativeOptions((m,b)=>originalDraws++,new Terraria.Main(),new Microsoft.Xna.Framework.Graphics.SpriteBatch());
  if(originalDraws!=1)throw new Exception("Actual draw hook did not restore Terraria fallback");
  if(OwnsNativePauseAt(first))throw new Exception("Explicit native fallback still hidden");
  BeginNativePauseHandoff();uiPage="native";nativeUiOwned=true;nativeUiExpires=long.MaxValue;
  if(OwnsNativePauseAt(Stopwatch.GetTimestamp()))throw new Exception("Explicit native page was hidden during handoff");
  uiPage="pause";nativeUiOwned=false;enabled=false;
  if(OwnsNativePauseAt(Stopwatch.GetTimestamp()))throw new Exception("Disabled bridge suppresses options");
  enabled=true;Terraria.Main.gameMenu=true;
  if(OwnsNativePauseAt(Stopwatch.GetTimestamp()))throw new Exception("Title menu suppressed");
  Terraria.Main.gameMenu=false;Terraria.Main.ingameOptionsWindow=false;
  if(OwnsNativePauseAt(Stopwatch.GetTimestamp()))throw new Exception("Closed options retained ownership");
  Console.WriteLine("PASS shared pause handoff: first frame hidden before acknowledgement; lease takeover, missing-presenter timeout, explicit fallback, disabled bridge, title and resume");
 }
}
namespace Terraria {public class Main {public static bool gameMenu,ingameOptionsWindow,playerInventory;public static Player LocalPlayer=new();}public class Player{public bool mouseInterface,controlUseItem=true,controlUseTile=true;}}
namespace Microsoft.Xna.Framework.Graphics {public class SpriteBatch{}}
namespace On.Terraria {public static class IngameOptions {public delegate void orig_Open();public delegate void orig_Draw(global::Terraria.Main main,Microsoft.Xna.Framework.Graphics.SpriteBatch batch);}}
