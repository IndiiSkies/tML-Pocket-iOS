using RotatingArtLauncher;
static void Check(bool pass,string message){if(!pass)throw new Exception(message);}
var keys=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase){["Left Ctrl"]=224,["Left Shift"]=225,["Left Alt"]=226,["Left GUI"]=227,["R"]=21,["1"]=30,["F12"]=69,["Escape"]=41,["Tab"]=43,["Left"]=80,["Mouse Right"]=-3,["="]=46};
int Parse(string name)=>keys.GetValueOrDefault(name);
Check(Hotkey.Parse("R",Parse).SequenceEqual(new[]{21}),"plain R must not require or emit modifiers");
Check(Hotkey.Parse("1",Parse).SequenceEqual(new[]{30}),"number keys must work alone");
Check(Hotkey.Parse("Ctrl+Shift+R",Parse).SequenceEqual(new[]{224,225,21}),"modifier chord not preserved");
Check(Hotkey.Parse("Command+F12",Parse).SequenceEqual(new[]{227,69}),"special key alias failed");
Check(Hotkey.Parse("Ctrl+Ctrl+R",Parse).SequenceEqual(new[]{224,21}),"duplicate key emitted");
Check(Hotkey.Parse("Mouse Right",Parse).SequenceEqual(new[]{-3}),"mouse button lost");
Check(Hotkey.Parse("Plus",Parse).SequenceEqual(new[]{225,46}),"Plus must emit Shift and equals");
foreach(var invalid in new[]{"", "Ctrl++R", "Unknown"}){try{Hotkey.Parse(invalid,Parse);throw new Exception("invalid binding accepted");}catch(FormatException){}}
var item=new ControlPlacement{Id="custom:test",Label="Dash",Binding="Ctrl+R",X=.8,Y=.7,Custom=true};
var restored=CustomControls.Read(CustomControls.Write(new[]{item})).Single();Check(restored==item,"saved custom keybind did not round-trip");
restored.Hidden=true;Check(CustomControls.Read(CustomControls.Write(new[]{restored})).Single().Hidden,"removal did not persist");
Check(CustomControls.Read("{bad").Count==0,"damaged controls file crashed loading");
Check(CustomControls.PocketLayout("{bad").Count == 19, "damaged Pocket layout must recover safe defaults");
Check(CustomControls.Read("[{\"Id\":\"a\",\"X\":-1,\"Y\":2},{\"Id\":\"a\",\"Binding\":null}]").Count==1,"duplicate IDs were not resolved");
foreach(var bounds in new[]{(414d,896d),(896d,414d),(1024d,768d)}){
 var c=CustomControls.Center(item,20,30,bounds.Item1-40,bounds.Item2-60,56,56);
 var n=CustomControls.Normalize(c.X,c.Y,20,30,bounds.Item1-40,bounds.Item2-60,56,56);
 Check(Math.Abs(n.X-item.X)<1e-10&&Math.Abs(n.Y-item.Y)<1e-10,"normalized position did not round-trip");
 Check(c.X>=48&&c.X<=bounds.Item1-48&&c.Y>=58&&c.Y<=bounds.Item2-58,"control escaped safe area");
}
Console.WriteLine("PASS: hotkey chords, special keys, invalid input, persistence, removal and rotation-safe placement");

Check(CustomControls.StorageKey("Original controls") == "CustomControls", "original storage key changed");
Check(CustomControls.StorageKey("Pocket controls") != CustomControls.StorageKey("Original controls"), "layouts must have independent storage");
var pocket = CustomControls.PocketDefaults();
Check(pocket.Count == 19 && pocket.Select(x => x.Id).Distinct().Count() == pocket.Count, "Pocket defaults incomplete or duplicate");
Check(pocket.Where(x => x.Custom).All(x => (x.Binding.Length > 0 || x.Action is "ShowKeyboard" or "EditControls")), "Pocket custom buttons need real bindings or supported native actions");
Check(pocket.All(x => x.UseArtwork), "Pocket skin should be enabled by default");
var styled = pocket[0] with { UseArtwork = false, Width = .2, Height = .3, Shape = "RECTANGLE", Opacity = .7, Background = "112233", Foreground = "ABCDEF" };
Check(CustomControls.Read(CustomControls.Write([styled])).Single() == styled, "Pocket appearance did not round-trip");
var repaired = CustomControls.Read("[{\"Id\":\"a\",\"Width\":99,\"Height\":-2,\"Opacity\":2,\"Background\":\"invalid\",\"Foreground\":null,\"Shape\":\"bad\"}]").Single();
Check(repaired.Width == .6 && repaired.Height == 0 && repaired.Opacity == 1 && repaired.Background == "2A2A2A" && repaired.Foreground == "FFFFFF" && repaired.Shape == "CIRCLE", "invalid appearance was not normalized");
Console.WriteLine("PASS: independent Original/Pocket layouts, Pocket defaults and appearance persistence/validation");

var oldLayout = pocket.Take(13).Select(x => x with { X = .123, Binding = x.Binding }).ToList();
var migrated = CustomControls.PocketLayout(CustomControls.Write(oldLayout));
Check(migrated.Count == 19 && migrated[0].X == .123, "new actions must not reset old positions");
var hiddenKeyboard = migrated.Single(x => x.Action == "ShowKeyboard"); hiddenKeyboard.Hidden = true;
Check(CustomControls.PocketLayout(CustomControls.Write(migrated)).Count == 19 && CustomControls.PocketLayout(CustomControls.Write(migrated)).Single(x => x.Action == "ShowKeyboard").Hidden, "migration must preserve hidden controls");
Check(PocketControlActions.All.Select(x => x.Id).Distinct().Count() == PocketControlActions.All.Length, "duplicate action IDs");
Check(!PocketControlActions.All.Single(x => x.Id == "Loadout1").Supported, "1.3 must not expose loadout hooks");
Console.WriteLine("PASS: additive layout migration, native actions and unsupported-action gating");

if (args.Length > 0)
{
    var defaults = CustomControls.PocketDefaults();
    var presets = Enumerable.Range(0, 4).Select(_ => defaults.Select(x => x with { }).ToList()).ToList();
    var payload = new PocketEditorPayload(defaults, CustomControls.PocketDefaults(true),
        CustomControls.PocketDefaults(), PocketControlActions.All, presets, 1);
    File.WriteAllText(args[0], System.Text.Json.JsonSerializer.Serialize(payload, CustomControlsJsonContext.Default.PocketEditorPayload));
}

var oldDefaults = CustomControls.PocketDefaults(legacyGeometry: true);
var oldPause = oldDefaults.Single(x => x.Id == "Pause");
oldPause.Hidden = true; oldPause.Binding = "P";
var migratedToolbar = CustomControls.PocketLayout(CustomControls.Write(oldDefaults));
var pauseNow = migratedToolbar.Single(x => x.Id == "Pause");
Check(pauseNow.Y > oldPause.Y && pauseNow.Hidden && pauseNow.Binding == "P", "default pause migration must preserve visibility and binding");
oldPause.X += .02;
var customPause = CustomControls.PocketLayout(CustomControls.Write(oldDefaults)).Single(x => x.Id == "Pause");
Check(customPause.X == oldPause.X && customPause.Y == oldPause.Y, "user-positioned pause control must not migrate");
Console.WriteLine("PASS: default toolbar coordinates migrate while customized positions, bindings and hidden choices survive");

var profileDirectory = Path.Combine(Path.GetTempPath(), "ral-controls-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(profileDirectory);
try
{
    var assemblyPath = Path.Combine(profileDirectory, "Terraria.exe");
    File.WriteAllText(assemblyPath, "");
    var profile = InputProfile.Load(new GameEntry("test", assemblyPath));
    var savedPresets = Enumerable.Range(1, 4).ToDictionary(
        index => CustomControls.PocketPresetKey(index),
        index => CustomControls.Write([new ControlPlacement { Id = "slot-" + index, Label = "Slot " + index }]),
        StringComparer.Ordinal);
    savedPresets["PocketCustomPreset"] = "3";
    profile.SaveMany(savedPresets);
    var reopened = InputProfile.Load(new GameEntry("test", assemblyPath));
    Check(CustomControls.ActivePocketPreset(reopened) == 3, "active custom preset did not persist");
    for (var index = 1; index <= 4; index++)
        Check(CustomControls.PocketStored(reopened, index).Contains("slot-" + index, StringComparison.Ordinal),
            "custom preset " + index + " did not persist independently");
    Console.WriteLine("PASS: four independent custom presets and active slot survive profile reload");
}
finally { Directory.Delete(profileDirectory, recursive: true); }

