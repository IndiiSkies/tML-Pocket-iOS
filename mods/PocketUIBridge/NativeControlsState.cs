using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using MobileJoystick;

public sealed partial class PocketUIBridge {
    sealed class SourceControlsDocument {
        public int format=1,mode=1,active;
        public List<MobileCustomPreset> presets;
    }
    SourceControlsDocument sourceControls;

    internal static string SourceLocalize(string key)=>SourceInstance==null?key:SourceInstance.T(key);
    object NativeControlsSnapshot() {
        PollSourceInventoryProfile();
        var config=MobileJoystickConfig.Instance;
        if(sourceControls==null) {
            var options=Path.Combine(root,"ui-options.json");
            if(File.Exists(options)&&new FileInfo(options).Length<=64*1024){try{
                var restored=new MobileJoystickConfig();JsonConvert.PopulateObject(File.ReadAllText(options),restored);
                var fields=typeof(MobileJoystickConfig).GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance).Where(f=>f.FieldType.IsPrimitive||f.FieldType.IsEnum).ToArray();
                if(fields.Where(f=>f.FieldType==typeof(float)).Any(f=>!MobileJoystick.LegacyNumbers.IsFinite((float)f.GetValue(restored))))throw new JsonException("Non-finite source options");
                foreach(var field in fields)field.SetValue(config,field.GetValue(restored));
            }catch(JsonException ex){uiError=ex.Message;}}

            string path=Path.Combine(root,"ui-controls.json");
            if(File.Exists(path)&&new FileInfo(path).Length<=1024*1024) {
                try {sourceControls=JsonConvert.DeserializeObject<SourceControlsDocument>(File.ReadAllText(path));}
                catch(JsonException ex){uiError=ex.Message;}
            }
            if(sourceControls==null||sourceControls.format!=1)sourceControls=new SourceControlsDocument();
            config.ControlLayout=(MobileControlLayoutMode)System.Math.Max(0,System.Math.Min(2,sourceControls.mode));
            config.ActiveCustomPresetIndex=sourceControls.active;config.CustomPresets=sourceControls.presets;
            config.Apply();
            sourceControls.presets=config.CustomPresets;sourceControls.active=config.ActiveCustomPresetIndex;
        }
        var defaults=MobileCustomControls.CreateDefaults(config);
        return new {labels=System.Enum.GetValues(typeof(MobileControlAction)).Cast<MobileControlAction>().ToDictionary(a=>a.ToString(),a=>MobileMenuSystem.ActionLabel(a)),textures=System.Enum.GetValues(typeof(MobileControlAction)).Cast<MobileControlAction>().ToDictionary(a=>a.ToString(),a=>MobileJoystickLayout.GetDefaultTexture(a)),controlScale=config.ControlScale,launcherInputs=config.CustomPresets.SelectMany(p=>p.Controls).Where(c=>c.Launcher!=null).SelectMany(c=>LauncherControlBindings.ControlKeys(c.Launcher.Data)).Distinct().Where(k=>LauncherControlBindings.InputName(k)!=null).ToDictionary(k=>k,k=>LauncherControlBindings.InputName(k)),format=1,mode=(int)config.ControlLayout,active=config.ActiveCustomPresetIndex,presets=config.CustomPresets,defaults=defaults,keyboardNames=MobileKeyboardBindings.Names,keyboardLabels=MobileKeyboardBindings.Names.ToDictionary(k=>k,k=>MobileKeyboardBindings.Label(k)),modBindings=SourceLegacyModBindings().Select(k=>new{key=k,label=k}).ToArray(),mobileCenters=config.CustomPresets.Select(p=>SourcePresetCenters(config,p)).ToArray(),defaultMobileCenters=defaults.Select(p=>SourcePresetCenters(config,p)).ToArray()};
    }
    static string[] SourceLegacyModBindings() {
        // 1.3 ModHotKey.uniqueName is "Mod: Name" rather than 1.4's "Mod/Name".
        var type=typeof(Terraria.Main).Assembly.GetType("Terraria.ModLoader.HotKeyLoader");
        var field=type?.GetField("modHotKeys",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
        var keys=field?.GetValue(null) as System.Collections.IDictionary;
        return keys==null?new string[0]:keys.Keys.Cast<string>().OrderBy(k=>k,StringComparer.Ordinal).ToArray();
    }
    static Dictionary<string,float[]> SourcePresetCenters(MobileJoystickConfig config,MobileCustomPreset preset) {
        int w=Terraria.Main.screenWidth,h=Terraria.Main.screenHeight;
        var result=new Dictionary<string,float[]>();if(w<1||h<1)return result;
        var layout=MobileJoystickLayout.CreateControlsLayout(config,w,h,preset);
        foreach(var c in preset.Controls){var center=c.Kind==MobileCustomControlKind.Joystick?layout.Sticks.FirstOrDefault(v=>v.Role==c.JoystickRole).Center:layout.Buttons.FirstOrDefault(v=>v.Action==c.Action).Center;if(center!=Microsoft.Xna.Framework.Vector2.Zero)result[c.Id]=new[]{center.X/w,center.Y/h};}return result;
    }
    bool CommitNativeControls(string expectedSession) {
        if(expectedSession!=uiSession)return false;
        var path=Path.Combine(root,"ui-controls.pending.json");
        if(!File.Exists(path)||new FileInfo(path).Length>1024*1024)return false;
        var candidate=JsonConvert.DeserializeObject<SourceControlsCommit>(File.ReadAllText(path));
        if(candidate==null||candidate.session!=uiSession||candidate.document==null||candidate.document.format!=1||candidate.document.mode<0||candidate.document.mode>2||candidate.document.active<0||candidate.document.active>=4||candidate.document.presets==null||candidate.document.presets.Count!=4)return false;
        foreach(var preset in candidate.document.presets){if(preset==null)return false;MobileCustomControls.Validate(preset);}
        string final=Path.Combine(root,"ui-controls.json"),pending=final+".tmp";
        File.WriteAllText(pending,JsonConvert.SerializeObject(candidate.document));
        // File.Replace is atomic on the pinned Mono runtime and retains the old
        // configuration if persistence fails, like the original Apply path.
        if(File.Exists(final))File.Replace(pending,final,null);else File.Move(pending,final);
        var config=MobileJoystickConfig.Instance;sourceControls=candidate.document;
        config.ControlLayout=(MobileControlLayoutMode)sourceControls.mode;config.ActiveCustomPresetIndex=sourceControls.active;config.CustomPresets=sourceControls.presets;
        File.Delete(path);return true;
    }
    sealed class SourceControlsCommit {public string session;public SourceControlsDocument document;}
}
