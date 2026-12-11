using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Terraria;

// Compatibility adapter for MobileSettingsCatalog. UI geometry/gestures stay in
// Swift; this allowlist reads/writes the real pinned game's settings on its thread.
public sealed partial class PocketUIBridge
{
    sealed class NativeSetting
    {
        public string id, label, kind, display;
        public float value, min, max;
        public string[] choices = new string[0];
        public bool available,source;
        public bool percentage=true;
        [JsonIgnore] public Func<float> Read;
        [JsonIgnore] public Action<float> Write;
    }
    sealed class NativeRequest
    {
        public int version, category;
        public string session, action, key;
        public long sequence;
        public float value;
    }
    string uiSession, uiPage = "pause", uiError;
    int uiCategory;
    long uiSequence, nativeUiExpires;
    bool uiDirty,uiSourceDirty, nativeUiOwned, nativeInventoryBeforePause, nativeReturnFromFancy, nativeNeedsPresentation;
    void LoadNativeUi()
    {
        string path = Path.Combine(root, "ui-session");
        if (File.Exists(path)) {
            string value = File.ReadAllText(path);
            Guid parsed;
            if (Guid.TryParseExact(value, "N", out parsed)) uiSession = value;
        }
        if (enabled && uiSession != null) SubscribeNativeUi();
    }
    void OpenNativeBestiary()
    {
        // Probe the loaded game, not the launcher channel or a version cutoff.
        var game = typeof(Main).Assembly;
        string runtime = game.FullName;
        foreach (string name in new[]{"versionNumber", "versionNumber2"}) {
            var field = typeof(Main).GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);
            if (field?.GetValue(null) is string value && !string.IsNullOrEmpty(value)) { runtime = value + " (" + game.FullName + ")"; break; }
        }
        const BindingFlags flags = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
        var open = game.GetType("Terraria.UI.IngameFancyUI")?.GetMethod("OpenBestiary", flags, null, Type.EmptyTypes, null)
            ?? typeof(Main).GetMethod("OpenBestiary", flags, null, Type.EmptyTypes, null);
        object[] arguments = null;
        if (open == null) {
            var stateMember = SettingMember(typeof(Main), "BestiaryUI");
            var state = stateMember == null ? null : ReadMember(stateMember);
            if (state != null) {
                open = game.GetType("Terraria.UI.IngameFancyUI")?.GetMethods(flags).FirstOrDefault(method => method.Name == "OpenUIState" && method.GetParameters().Length == 1 && method.GetParameters()[0].ParameterType.IsInstanceOfType(state));
                if (open != null) arguments = new[]{state};
            }
        }
        if (open == null) {
            uiError = "Bestiary could not be opened.\n\nRunning game: " + runtime +
                "\nReason: this game does not expose a supported Bestiary API. PocketUIBridge checked OpenBestiary() and Main.BestiaryUI with IngameFancyUI.OpenUIState()." +
                "\n\nAvailability depends on the loaded game/runtime, not the launcher version. This launcher supports multiple runtimes. Your current game remains open; choose Resume to continue.";
            return;
        }
        if (!SaveNativeSettings()) return;
        try {
            open.Invoke(null, arguments);
            Main.playerInventory = false; Main.ingameOptionsWindow = false;
            uiPage = "fancy"; nativeReturnFromFancy = true; nativeUiOwned = false;
        } catch (Exception error) {
            var reason = error is TargetInvocationException && error.InnerException != null ? error.InnerException : error;
            uiError = "Bestiary failed to open.\n\nRunning game: " + runtime + "\nAPI: " + open.DeclaringType.FullName + "." + open.Name +
                "()\nReason: " + reason.GetType().Name + ": " + reason.Message + "\n\nReturn to the pause menu and retry, or resume your game.";
        }
    }
    static MemberInfo SettingMember(Type type, string name)
    {
        if (type == null) return null;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        return (MemberInfo)type.GetField(name, flags) ?? type.GetProperty(name, flags);
    }
    static object ReadMember(MemberInfo member)
    {
        FieldInfo field = member as FieldInfo;
        return field != null ? field.GetValue(null) : ((PropertyInfo)member).GetValue(null, null);
    }
    static void WriteMember(MemberInfo member, float value)
    {
        FieldInfo field = member as FieldInfo;
        Type type = field != null ? field.FieldType : ((PropertyInfo)member).PropertyType;
        object converted = type == typeof(bool) ? (object)(value > .5f) : type.IsEnum ? Enum.ToObject(type, (int)value) : type == typeof(int) ? (object)(int)value : Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        if (field != null) field.SetValue(null, converted); else ((PropertyInfo)member).SetValue(null, converted, null);
    }
    NativeSetting Bound(string key, string kind, string typeName, string read, float min = 0, float max = 1, string[] choices = null, string write = null)
    {
        Type type = typeof(Main).Assembly.GetType(typeName);
        MemberInfo getter = SettingMember(type, read), setter = SettingMember(type, write ?? read);
        FieldInfo field = setter as FieldInfo; PropertyInfo property = setter as PropertyInfo;
        bool writable = field != null ? !field.IsInitOnly && !field.IsLiteral : property != null && property.GetSetMethod(true) != null;
        var item = new NativeSetting { id = key, label = key, kind = kind, min = min, max = max, choices = choices ?? new string[0], available = getter != null && writable };
        if (item.available) {
            item.Read = () => Convert.ToSingle(ReadMember(getter), CultureInfo.InvariantCulture);
            item.Write = value => {
                WriteMember(setter, value);
                if (key == "Parallax") Main.caveParallax = 1f - Main.bgScroll / 500f;
            };
            try { item.value = item.Read(); } catch { item.available = false; }
        }
        item.display = kind == "Slider" ? (key == "Parallax" ? item.value.ToString("0", CultureInfo.InvariantCulture) : (item.value * 100).ToString("0", CultureInfo.InvariantCulture) + "%") : "EditEllipsis";
        return item;
    }
    NativeSetting Missing(string key, string kind = "Action", float min = 0, float max = 1, string[] choices = null)
    { return new NativeSetting { id = key, label = key, kind = kind, min = min, max = max, choices = choices ?? new string[0], display = "[not implemented]", available = false }; }
    NativeSetting NativeAction(string key)=>new NativeSetting{id=key,label=key,kind="Action",display="EditEllipsis",available=true};
    NativeSetting SourceSetting(string key,string kind,string field,float min=0,float max=1,string[] choices=null,bool percentage=true) {
        var config=MobileJoystick.MobileJoystickConfig.Instance;
        var member=typeof(MobileJoystick.MobileJoystickConfig).GetField(field,BindingFlags.Public|BindingFlags.Instance);
        if(member==null)return Missing(key,kind,min,max,choices);
        var item=new NativeSetting{id=key,label=key,kind=kind,min=min,max=max,choices=choices??new string[0],available=true,source=true,percentage=percentage};
        item.Read=()=>Convert.ToSingle(member.GetValue(config),CultureInfo.InvariantCulture);
        item.value=item.Read();
        item.Write=value=>{
            if(field=="ControlScale")value=(float)Math.Round(value*20)/20;
            if(field=="AimReticleSize"||field=="AimCrosshairSize")value=(float)Math.Round(value/2)*2;
            object converted=member.FieldType.IsEnum?System.Enum.ToObject(member.FieldType,(int)value):member.FieldType==typeof(bool)?(object)(value>.5f):member.FieldType==typeof(int)?(object)(int)value:(object)value;
            member.SetValue(config,converted);
        };
        item.display=kind=="Slider"?(item.value*(percentage?100:1)).ToString("0",CultureInfo.InvariantCulture)+(percentage?"%":""):"EditEllipsis";
        return item;
    }
    NativeSetting SourceLanguageSetting() {
        // GameCulture.FromLegacyId is the pinned API equivalent of upstream's
        // CultureName enum. Keep the same nine cultures and source ordering.
        var assembly=typeof(Main).Assembly;var culture=assembly.GetType("Terraria.Localization.GameCulture");var manager=assembly.GetType("Terraria.Localization.LanguageManager");var language=assembly.GetType("Terraria.Localization.Language");
        var from=culture?.GetMethod("FromLegacyId",new[]{typeof(int)});var instance=manager?.GetField("Instance",BindingFlags.Public|BindingFlags.Static)?.GetValue(null) ?? manager?.GetProperty("Instance",BindingFlags.Public|BindingFlags.Static)?.GetValue(null,null);var set=manager?.GetMethod("SetLanguage",new[]{typeof(int)});var active=culture?.GetProperty("IsActive");
        if(from==null||instance==null||set==null||active==null)return Missing("GameLanguage","Choice");
        string[] names={"English","German","Italian","French","Spanish","Russian","Chinese","Portuguese","Polish"};
        var text=language?.GetMethod("GetTextValue",new[]{typeof(string)});
        var item=new NativeSetting{id="GameLanguage",label="GameLanguage",kind="Choice",available=true,min=0,max=8,choices=names.Select(n=>(string)(text?.Invoke(null,new object[]{"Language."+n})??n)).ToArray(),display="EditEllipsis"};
        item.Read=()=>{for(int i=0;i<9;i++)if((bool)active.GetValue(from.Invoke(null,new object[]{i+1}),null))return i;return 0;};
        item.Write=v=>set.Invoke(instance,new object[]{(int)v+1});item.value=item.Read();return item;
    }
    List<NativeSetting> NativeSettings(int category)
    {
        var list = new List<NativeSetting>();
        Action<string,string> toggle = (key,field) => list.Add(Bound(key,"Toggle","Terraria.Main",field));
        Action<string,string,float,float> slider = (key,field,min,max) => list.Add(Bound(key,"Slider","Terraria.Main",field,min,max));
        Action<string,string,string[]> choice = (key,field,choices) => list.Add(Bound(key,"Choice","Terraria.Main",field,0,choices.Length-1,choices));
        switch(category) {
        case 0:
            toggle("Autosave","autoSave"); toggle("AutopauseWithInventory","autoPause"); toggle("EnableMap","mapEnabled");
            toggle("Autofire","SettingsEnabled_AutoReuseAllItems"); toggle("ReverseArmorSetKey","ReversedUpDownArmorSetBonuses");
            list.Add(Missing("SmartDoors","Choice",0,1,new[]{"Off","AllInputs"})); list.Add(Missing("HoverControl","Choice",0,1,new[]{"Hold","Toggle"}));
            list.Add(Missing("ModConfigurationAllMods")); list.Add(Missing("KeyBindings")); break;
        case 1:
            list.Add(SourceLanguageSetting()); list.Add(NativeAction("InterfaceLayoutEditor"));
            list.Add(Bound("UIScale","Slider","Terraria.Main","UIScaleWanted",.5f,2f,null,"UIScale"));
            list.Add(SourceSetting("UIFontSize","Slider","UIFontScale",.9f,1.4f)); slider("GameZoom","GameZoomTarget",1,2); slider("MinimapScale","MapScale",.5f,1);
            toggle("ItemNames","showItemText"); list.Add(Bound("HighlightNewItems","Toggle","Terraria.UI.ItemSlot+Options","HighlightNewItems"));
            toggle("OpaqueTooltips","SettingsEnabled_OpaqueBoxBehindTooltips"); list.Add(Missing("HealthAndManaStyle"));
            choice("InvasionProgress","invasionProgressMode",new[]{Lang.menu[124].Value,Lang.menu[125].Value,Lang.menu[126].Value});
            toggle("PlacementPreview","placementPreview"); toggle("BuildingGrid","MouseShowBuildingGrid");
            list.Add(Missing("BossBarStyle"));list.Add(Missing("NativeMinimapBorder"));list.Add(Missing("BossHealthText","Toggle"));break;
        case 2:
            list.Add(Bound("LightingMode","Choice","Terraria.Lighting","lightMode",0,3,new[]{"White","Retro","Trippy","Color"}));
            toggle("Background","BackgroundEnabled"); list.Add(Bound("BloodAndGore","Toggle","Terraria.GameContent.ChildSafety","Disabled"));
            choice("Quality","qaStyle",new[]{"Auto","Low","Medium","High"}); slider("Parallax","bgScroll",0,100);
            toggle("HeatDistortion","UseHeatDistortion");toggle("StormEffects","UseStormEffects");toggle("WindSway","SettingsEnabled_TilesSwayInWind");
            choice("Waves","WaveQuality",new[]{"Off","Low","Medium","High"});list.Add(Missing("Fullscreen","Toggle"));list.Add(Missing("ResolutionClickToCycle"));
            choice("FrameSkip","FrameSkipMode",new[]{Lang.menu[247].Value,Lang.menu[248].Value,Lang.menu[249].Value});break;
        case 3: slider("Music","musicVolume",0,1);slider("Sound","soundVolume",0,1);slider("Ambient","ambientVolume",0,1);break;
        case 4:
            list.Add(Missing("LauncherControlPacks"));toggle("PlacementPreview","placementPreview");toggle("ToggleSmartCursor","cSmartCursorModeIsToggleAndNotHold");
            list.Add(Bound("SmartBlockPlacement","Toggle","Terraria.Player+SmartCursorSettings","SmartBlocksEnabled"));
            list.Add(Bound("SmartAxeAfterPickaxe","Toggle","Terraria.Player+SmartCursorSettings","SmartAxeAfterPickaxe"));
            list.Add(SourceSetting("LeftStickUpToJump","Toggle","JoystickUpJumps"));list.Add(Missing("KeyBindings"));list.Add(Missing("CursorAndBorderColors"));
            list.Add(Bound("TargetLockMode","Choice","Terraria.GameInput.LockOnHelper","UseMode",0,2,new[]{Lang.menu[232].Value,Lang.menu[233].Value,Lang.menu[234].Value}));break;
        case 5:
            list.Add(NativeAction("TouchControls"));list.Add(Missing("LauncherControlPacks"));
            foreach(var pair in new[]{new[]{"TouchInput","EnableTouchInput"},new[]{"SingleTapLeftClick","SingleTapLeftClick"},new[]{"MouseTouchSimulation","EnableMouseFallback"},new[]{"ShowMouseCursor","ShowMouseCursor"},new[]{"PinchZoom","EnablePinchZoom"}})list.Add(SourceSetting(pair[0],"Toggle",pair[1]));
            list.Add(SourceSetting("HotbarOrientation","Choice","HotbarOrientation",0,1,new[]{"Vertical","Horizontal"}));list.Add(SourceSetting("HideGameControls","Toggle","HideGameControls"));
            foreach(var spec in new[]{new object[]{"ControlSize",.6f,1.8f},new object[]{"ControlOpacity",.35f,1f},new object[]{"StickDeadzone",.05f,.55f},new object[]{"CursorSensitivity",.25f,3f},new object[]{"CursorOpacity",.4f,1f},new object[]{"ReticleSize",12f,80f},new object[]{"CrosshairSize",12f,80f},new object[]{"AimDistance",160f,720f},new object[]{"EdgePadding",0f,96f}})list.Add(SourceSetting((string)spec[0],"Slider",(string)spec[0]=="ControlSize"?"ControlScale":(string)spec[0]=="ControlOpacity"?"Opacity":(string)spec[0]=="StickDeadzone"?"JoystickDeadzone":(string)spec[0]=="ReticleSize"?"AimReticleSize":(string)spec[0]=="CrosshairSize"?"AimCrosshairSize":(string)spec[0],(float)spec[1],(float)spec[2],percentage:Array.IndexOf(new[]{"ReticleSize","CrosshairSize","AimDistance","EdgePadding"},(string)spec[0])<0));break;
        case 7:
            list.Add(Missing("ModConfigurationAllMods"));list.Add(SourceSetting("TopShortcuts","Toggle","ShowTopButtons"));list.Add(SourceSetting("ControlSize","Slider","ControlScale",.6f,1.8f));list.Add(SourceSetting("Opacity","Slider","Opacity",.35f,1));break;
        }
        return list;
    }
    bool SaveNativeSettings()
    {
        if (!uiDirty&&!uiSourceDirty) return true;
        try {
            if(uiSourceDirty)MobileJoystick.MobileJoystickConfig.Instance.SaveFromMobileMenu();
            var saved = typeof(Main).GetMethod("SaveSettings",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static,null,Type.EmptyTypes,null);
            if (saved == null) throw new IOException("SaveSettings is unavailable.");
            object result = saved.Invoke(null,null);
            if (result is bool && !(bool)result) throw new IOException("Terraria could not save settings.");
            var input = typeof(Main).Assembly.GetType("Terraria.GameInput.PlayerInput");
            var saveInput = input.GetMethod("Save",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static,null,Type.EmptyTypes,null);
            if (saveInput != null) { result = saveInput.Invoke(null,null);if(result is bool && !(bool)result)throw new IOException("Could not save input settings."); }
            uiDirty=uiSourceDirty=false;return true;
        } catch(Exception ex) {uiError=ex.GetBaseException().Message;return false;}
    }
    void RestoreNativeAfterFancy()
    {
        if(!nativeReturnFromFancy || Main.gameMenu)return;
        nativeReturnFromFancy=false;
        nativeInventoryBeforePause=Main.playerInventory;
        BeginNativePauseHandoff();IngameOptions.Open();Main.playerInventory=false;Main.ingameOptionsWindow=true;
        uiPage="pause";nativeNeedsPresentation=true;
    }
    void PollNativeUi()
    {
        if (!enabled || uiSession == null) return;
        // Legacy UpdateUI does not run on the title screen. This poll also runs
        // from PostUpdateInput, so a completed save cannot lock the next world.
        if(Main.gameMenu)saving=false;
        PrepareNativeSelection();
        string lease=Path.Combine(root,"ui-lease");
        nativeUiOwned=File.Exists(lease) && File.GetLastWriteTimeUtc(lease)>DateTime.UtcNow.AddSeconds(-2) && File.GetLastWriteTimeUtc(lease)<DateTime.UtcNow.AddSeconds(2) && new FileInfo(lease).Length==32 && File.ReadAllText(lease)==uiSession;
        nativeUiExpires = nativeUiOwned ? System.Diagnostics.Stopwatch.GetTimestamp() + 2 * System.Diagnostics.Stopwatch.Frequency : 0;
        string queue=Path.Combine(root,"ui-requests");
        if(Directory.Exists(queue))foreach(string path in Directory.GetFiles(queue,"*.json").OrderBy(p=>p,StringComparer.Ordinal).Take(64)) {
            try {
                if(new FileInfo(path).Length>4096)continue;
                var request=JsonConvert.DeserializeObject<NativeRequest>(File.ReadAllText(path));
                if(request==null || request.version!=2 || request.session!=uiSession || request.sequence<=uiSequence || request.sequence<=0)continue;
                uiSequence=request.sequence;uiError=null;
                switch(request.action) {
                case "interface-editor":if(!Main.gameMenu){NativeControlsSnapshot();uiPage="interface-editor";}break;
                case "interface-cancel":if(uiPage=="interface-editor")uiPage="settings";break;
                case "interface-apply":if(uiPage=="interface-editor"&&CommitSourceInterface())uiPage="settings";else uiError="Interface layout could not be saved";break;
                case "controls": if(!Main.gameMenu){NativeControlsSnapshot();uiPage="touch-editor";}break;
                case "controls-apply":if(uiPage=="touch-editor"&&!CommitNativeControls(request.session))uiError="Controls could not be saved";break;
                case "native":nativePauseHandoffUntil=0;uiPage="native";nativeNeedsPresentation=false;nativeUiOwned=false;break;
                case "selection":ExecuteNativeSelection(request);break;
                case "selection-present":if(IsNativeSelection)uiPage="game";break;
                case "tick": Main.PlaySound(Terraria.ID.SoundID.MenuTick);break;
                case "pause":
                    if(Main.gameMenu)break;
                    if(!Main.ingameOptionsWindow){
                        nativeInventoryBeforePause=Main.playerInventory;
                        string text=Main.npcChatText;bool editingChest=Main.editChest;
                        BeginNativePauseHandoff();IngameOptions.Open();Main.playerInventory=nativeInventoryBeforePause;Main.npcChatText=text;Main.editChest=editingChest;
                    }
                    uiPage="pause";nativeNeedsPresentation=false;break;
                case "resume":
                    if(!Main.gameMenu && SaveNativeSettings()){nativePauseHandoffUntil=0;IngameOptions.Close();Main.playerInventory=nativeInventoryBeforePause;uiPage="game";nativeUiOwned=false;}
                    break;
                case "bestiary":if(!Main.gameMenu)OpenNativeBestiary();else uiError="Bestiary requires an active world. Load a world and try again.";break;
                case "achievements":
                    if(!Main.gameMenu && SaveNativeSettings()){Main.playerInventory=false;Main.ingameOptionsWindow=false;Terraria.UI.IngameFancyUI.OpenAchievements();uiPage="fancy";nativeReturnFromFancy=true;nativeUiOwned=false;}
                    break;
                case "save-exit":
                    if(!Main.gameMenu && !saving && SaveNativeSettings()){saving=true;Main.playerInventory=false;Main.ingameOptionsWindow=false;WorldGen.SaveAndQuit();uiPage="exit";nativeUiOwned=false;}
                    break;
                case "settings":
                    if(Array.IndexOf(new[]{0,1,2,3,4,5,7},request.category)<0)break;
                    uiCategory=request.category;uiPage="settings";break;
                case "change":
                    if(uiPage!="settings" || request.category!=uiCategory || float.IsNaN(request.value)||float.IsInfinity(request.value))break;
                    var item=NativeSettings(uiCategory).FirstOrDefault(x=>x.id==request.key);
                    if(item==null || !item.available || item.Write==null || request.value<item.min || request.value>item.max)break;
                    if((item.kind=="Toggle" || item.kind=="Choice") && request.value!=(int)request.value)break;
                    if(Math.Abs(item.value-request.value)<.0001f)break;
                    item.Write(request.value);if(item.source)uiSourceDirty=true;else uiDirty=true;break;
                case "back":if(SaveNativeSettings())uiPage="pause";break;
                }
            }catch(Exception ex){uiError=ex.GetBaseException().Message;}
            finally {File.Delete(path);}
        }
        var entries=IsNativeSelection?NativeSelectionEntries():new List<NativeSelectionEntry>();
        string nativePage=Main.gameMenu?(IsNativeSelection&&!selectionFallback?"selection":"native"):uiPage;
        var snapshot=new {version=2,session=uiSession,acknowledged=uiSequence,page=nativePage,category=uiCategory,
            selectionId=selectionGeneration.ToString(CultureInfo.InvariantCulture),selectionWorld=selectionOwner is Terraria.GameContent.UI.States.UIWorldSelect,entries=entries,
            culture=Terraria.Localization.Language.ActiveCulture.CultureInfo.Name,fontScale=MobileJoystick.MobileJoystickConfig.Instance.UIFontScale,
            controls=uiPage=="touch-editor"?NativeControlsSnapshot():null,
            wanted=Main.UIScaleWanted,world=!Main.gameMenu,paused=Main.ingameOptionsWindow,present=nativeNeedsPresentation,error=uiError,items=uiPage=="settings"?NativeSettings(uiCategory):new List<NativeSetting>()};
        string temporary=Path.Combine(root,"ui-state.tmp"),destination=Path.Combine(root,"ui-state.json");
        File.WriteAllText(temporary,JsonConvert.SerializeObject(snapshot));
        if(File.Exists(destination))File.Delete(destination);File.Move(temporary,destination);
    }
}
