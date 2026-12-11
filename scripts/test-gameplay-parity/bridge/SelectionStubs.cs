using Terraria.IO;
using Terraria.UI;
using Terraria.GameContent.UI.Elements;
namespace Microsoft.Xna.Framework {public readonly record struct Vector2(float X,float Y){public static Vector2 Zero=>new();}}
namespace Terraria.Localization {
 public sealed class GameCulture {public System.Globalization.CultureInfo CultureInfo=>System.Globalization.CultureInfo.GetCultureInfo("en-US");}
 public static class Language {public static GameCulture ActiveCulture=new();public static string GetTextValue(string key)=>key;}
}
namespace Terraria {public sealed class Player {public int statLifeMax=100,statManaMax=20;public byte difficulty;}}
namespace Terraria.IO {
 public class FileData {public string Name="fixture";public bool IsFavorite;}
 public sealed class PlayerFileData:FileData {public Terraria.Player Player=new();public TimeSpan GetPlayTime()=>TimeSpan.FromSeconds(42);}
 public sealed class WorldFileData:FileData {public bool IsExpertMode;public DateTime CreationTime=new(2026,12,10);public string WorldSizeName="Small";public ulong WorldGeneratorVersion=1;}
}
namespace Terraria.UI {
 public class UIElement {public List<UIElement> Elements=new();}
 public class UIState:UIElement {}
 public class UserInterface {public UIState CurrentState;public void SetState(UIState value){CurrentState=value;}}
 public class UIMouseEvent {public UIElement Target;public UIMouseEvent(UIElement target,Microsoft.Xna.Framework.Vector2 pointer){Target=target;}}
 public class SnapPoint {public string Name;}
}
namespace Terraria.GameContent.UI.Elements {
 public sealed class UIList:UIElement {public List<UIElement> _items=new();}
 public sealed class UIImageButton:UIElement {public string PointName="Favorite";public bool GetSnapPoint(out SnapPoint point){point=new(){Name=PointName};return true;}}
 public sealed class UICharacterListItem:UIElement {
  PlayerFileData _data;
  public int Plays,Deletes,Favorites;public bool FavoriteSender;
  public UICharacterListItem(PlayerFileData data){_data=data;Elements.Add(new UIImageButton());}
  void PlayGame(UIMouseEvent e,UIElement target){Plays++;}
  void DeleteButtonClick(UIMouseEvent e,UIElement target){Deletes++;}
  void FavoriteButtonClick(UIMouseEvent e,UIElement target){FavoriteSender=target is UIImageButton;Favorites++;_data.IsFavorite=!_data.IsFavorite;}
 }
 public sealed class UIWorldListItem:UIElement {
  WorldFileData _data;
  public int Seeds,Plays,Deletes;
  public UIWorldListItem(WorldFileData data){_data=data;Elements.Add(new UIImageButton());}
  void PlayGame(UIMouseEvent e,UIElement target){Plays++;}
  void DeleteButtonClick(UIMouseEvent e,UIElement target){Deletes++;}
  void SeedButtonClick(UIMouseEvent e,UIElement target){Seeds++;}
 }
}
namespace Terraria.GameContent.UI.States {
 public sealed class UICharacterSelect:UIState {
  UIList _playerList=new();public static List<UIElement> FixtureItems=new();public int NewClicks,BackClicks;
  public UICharacterSelect(){_playerList._items=FixtureItems;}
  void NewCharacterClick(UIMouseEvent e,UIElement target){NewClicks++;}
  void GoBackClick(UIMouseEvent e,UIElement target){BackClicks++;}
 }
 public sealed class UIWorldSelect:UIState {
  UIList _worldList=new();public static List<UIElement> FixtureItems=new();public int NewClicks,BackClicks;
  public UIWorldSelect(){_worldList._items=FixtureItems;}
  void NewWorldClick(UIMouseEvent e,UIElement target){NewClicks++;}
  void GoBackClick(UIMouseEvent e,UIElement target){BackClicks++;}
 }
}
