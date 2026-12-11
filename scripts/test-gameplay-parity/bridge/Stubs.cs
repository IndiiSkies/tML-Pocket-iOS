namespace Terraria {
 public static class Main {
  public static bool gameMenu=false,autoSave=true,autoPause=false,mapEnabled=true,ingameOptionsWindow,playerInventory,editChest;
  public static string npcChatText="";
  public static Terraria.UI.UIState BestiaryUI;
  public static int menuMode; public static Terraria.UI.UserInterface MenuUI=new();
  public static float UIScaleWanted=1,musicVolume=.8f,soundVolume=.7f,ambientVolume=.6f,caveParallax=1;
  public static int bgScroll,SaveCalls;
  public static float UIScale {get=>UIScaleWanted;set=>UIScaleWanted=value;}
  public static int Sounds;public static void PlaySound(int id){Sounds++;}
  public static bool SaveSettings(){SaveCalls++;return SaveSucceeds;}
  public static bool SaveSucceeds=true;
 }
 public static class IngameOptions { public static void Open(){Main.ingameOptionsWindow=true;Main.playerInventory=false;}public static void Close(){Main.ingameOptionsWindow=false;} }
 public static class WorldGen {public static int Saves;public static void SaveAndQuit(){Saves++;}}
 public sealed class Text {public string Value="fixture";}
 public static class Lang {public static Text[] menu=Enumerable.Range(0,300).Select(_=>new Text()).ToArray();}
}
namespace Terraria.GameInput {public static class PlayerInput {public static bool Save()=>true;}}
public sealed partial class PocketUIBridge {
 object portraitLayout; bool nativePortraitsReady, portraitSurfaceActive; System.DateTime portraitLayoutTime;
 string root; bool enabled, saving;
 public PocketUIBridge(string path){root=path;enabled=true;LoadNativeUi();}
 void SubscribeNativeUi() {}
 public void FancyClosed()=>RestoreNativeAfterFancy();
 public void Tick()=>PollNativeUi();
}

namespace Terraria.UI {public static class IngameFancyUI {public static bool ThrowBestiary; public static int BestiaryOpens; public static void OpenUIState(UIState state){if(ThrowBestiary)throw new InvalidOperationException("fixture bestiary failure");BestiaryOpens++;} public static void OpenAchievements(){}}}

namespace Terraria.ID {public static class SoundID {public const int MenuTick=12;}}

public sealed partial class PocketUIBridge { object NativeControlsSnapshot()=>null; bool CommitNativeControls(string session)=>false; bool CommitSourceInterface()=>false; }
