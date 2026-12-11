using System.Text.Json;
using RotatingArtLauncher;
var root = Path.Combine(Path.GetTempPath(), "pocket-bridge-check-" + Guid.NewGuid());
try
{
    var mods = Path.Combine(root, "Mods"); Directory.CreateDirectory(mods);
    var enabled = Path.Combine(mods, "enabled.json");
    File.WriteAllText(enabled, "[\"CalamityMod\",\"ExampleMod\"]");
    File.WriteAllText(Path.Combine(mods, "User.tmod"), "preserve");
    PocketGameBridge.PrepareDirectory(root, [1, 2, 3], true);
    var names = JsonDocument.Parse(File.ReadAllText(enabled)).RootElement.EnumerateArray().Select(x => x.GetString()).ToArray();
    if (!names.SequenceEqual(new[] { "CalamityMod", "ExampleMod", "PocketUIBridge" })) throw new Exception("Lost enabled mods");
    if (!File.Exists(Path.Combine(root, "PocketUIBridge", "enabled"))) throw new Exception("Pocket UI disabled");
    // A user disabling our mod must not be undone on the next launch/update.
    File.WriteAllText(enabled, "[\"CalamityMod\"]");
    File.WriteAllText(Path.Combine(root, "PocketUIBridge", "command"), "stale");
    PocketGameBridge.PrepareDirectory(root, [4, 5], false);
    if (File.ReadAllText(enabled) != "[\"CalamityMod\"]" || File.ReadAllText(Path.Combine(mods, "User.tmod")) != "preserve") throw new Exception("Changed user mods");
    if (File.Exists(Path.Combine(root, "PocketUIBridge", "enabled")) || File.Exists(Path.Combine(root, "PocketUIBridge", "command"))) throw new Exception("Stale bridge session");
    File.Delete(Path.Combine(mods, "PocketUIBridge.tmod")); File.WriteAllText(enabled, "invalid");
    try { PocketGameBridge.PrepareDirectory(root, [9], true); throw new Exception("Accepted malformed enabled.json"); } catch (JsonException) { }
    if (File.Exists(Path.Combine(mods, "PocketUIBridge.tmod"))) throw new Exception("Partial install before validation");
    var state = Path.Combine(root, "PocketUIBridge", "state");
    File.WriteAllText(state, "1|world|0|0|0.1|0.1|0.2|0.5|0|1");
    if (!PocketGameBridge.SendMenuCommand(state, "save-exit")) throw new Exception("Save/exit command rejected");
    var command = File.ReadAllText(Path.Combine(root, "PocketUIBridge", "command")).Split('|');
    if (command.Length != 4 || command[0] != "1" || command[2] != "save-exit" || command[3] != "1") throw new Exception("Invalid save/exit wire command");
    if (!PocketGameBridge.SendMenuCommand(state, "achievements") || PocketGameBridge.SendMenuCommand(state, "arbitrary")) throw new Exception("Menu command allowlist broken");
    File.SetLastWriteTimeUtc(state, DateTime.UtcNow.AddSeconds(-5));
    if (PocketGameBridge.SendMenuCommand(state, "save-exit")) throw new Exception("Stale bridge accepted");
    File.WriteAllText(state, "1|menu|0|0|0|0|0|0");
    if (PocketGameBridge.SendMenuCommand(state, "save-exit")) throw new Exception("Save attempted from title menu");
    Console.WriteLine("PASS: save/exit and achievements protocol, stale-state rejection and menu guard");
    Console.WriteLine("PASS: bridge install, update, disabled choice, session cleanup, malformed settings and existing mod preservation");
}
finally { Directory.Delete(root, true); }
