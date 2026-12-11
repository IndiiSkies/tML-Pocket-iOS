using System.Text.Json;
using RotatingArtLauncher;
var root = Path.Combine(Path.GetTempPath(), "pocket-bridge-check-" + Guid.NewGuid());
try
{
    var checkout=Directory.GetCurrentDirectory();
    if(File.Exists(Path.Combine(checkout,"Assets/Bridge/packages.json"))) {
        var actual=PocketBridgePackages.Select(checkout,"0.11.8.11");
        if(Path.GetFileName(actual)!="PocketUIBridge.tmod")throw new Exception("Bundled bridge selection failed");
    }
    var packageRoot=Path.Combine(root,"bundle","Assets","Bridge");Directory.CreateDirectory(packageRoot);
    string fixture=Path.Combine(packageRoot,"legacy.tmod");
    using(var writer=new BinaryWriter(File.Create(fixture))){writer.Write("TMOD"u8);writer.Write("0.11.8.11");}
    string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(fixture)));
    File.WriteAllText(Path.Combine(packageRoot,"packages.json"), "{\"packages\":[{\"file\":\"legacy.tmod\",\"builtWith\":\"0.11.8.11\",\"loaderVersions\":[\"0.11.8.11\"],\"sha256\":\""+hash+"\"}]}");
    var bundle=Path.Combine(root,"bundle");
    if(PocketBridgePackages.Select(bundle,"0.11.8.11")!=fixture)throw new Exception("Wrong package");
    foreach(string unsupported in new[]{"0.11.8.10","2026.3.3.0","2026.6.2.0"}) {
        try{PocketBridgePackages.Select(bundle,unsupported);throw new Exception("Cross-version bridge accepted");}catch(PocketBridgeUnavailableException e){if(!e.Message.Contains(unsupported))throw;}
    }
    var catalogPath=Path.Combine(packageRoot,"packages.json");
    var catalog=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(catalogPath))!;
    var modernFixture=Path.Combine(packageRoot,"modern.tmod");
    using(var writer=new BinaryWriter(File.Create(modernFixture))){writer.Write("TMOD"u8);writer.Write("2026.3.3.0");}
    var modernHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(modernFixture)));
    catalog["packages"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject{["file"]="modern.tmod",["builtWith"]="2026.3.3.0",["loaderVersions"]=new System.Text.Json.Nodes.JsonArray("2026.3.3.0"),["sha256"]=modernHash});
    File.WriteAllText(catalogPath,catalog.ToJsonString());
    if(PocketBridgePackages.Select(bundle,"2026.3.3.0")!=modernFixture||PocketBridgePackages.Select(bundle,"0.11.8.11")!=fixture)throw new Exception("Loader selected another version's bridge");
    File.AppendAllText(fixture,"tamper");
    try{PocketBridgePackages.Select(bundle,"0.11.8.11");throw new Exception("Tampered bridge accepted");}catch(IOException){}
    var legacyAssembly=Path.Combine(root,"tModLoader.Legacy.exe");File.WriteAllText(Path.Combine(root,".ral-tmodloader"),"tModLoader-0.11.8.11-ios-v1");
    if(PocketBridgePackages.LoaderVersion(legacyAssembly)!="0.11.8.11")throw new Exception("Legacy loader detection");
    var self=typeof(PocketGameBridge).Assembly.Location;
    if(PocketBridgePackages.LoaderVersion(self)!="2026.9.9.0")throw new Exception("Assembly loader detection");
    Foundation.NSBundle.Root=bundle;
    PocketGameBridge.Prepare(self,new InputProfile());
    try { PocketGameBridge.Prepare(self,new InputProfile {Style="Pocket controls"});throw new Exception("Missing bridge silently accepted"); } catch(PocketBridgeUnavailableException) {}
    var incompatibleMods=Path.Combine(Path.GetDirectoryName(self)!,"save","Mods");Directory.CreateDirectory(incompatibleMods);
    try {
        File.WriteAllText(Path.Combine(incompatibleMods,"PocketUIBridge.tmod"),"preserve");File.WriteAllText(Path.Combine(incompatibleMods,"enabled.json"),"[\"PocketUIBridge\"]");
        try {PocketGameBridge.Prepare(self,new InputProfile());throw new Exception("Enabled incompatible bridge accepted");}catch(PocketBridgeUnavailableException){}
        if(File.ReadAllText(Path.Combine(incompatibleMods,"PocketUIBridge.tmod"))!="preserve")throw new Exception("Unsupported bridge was overwritten");
    } finally {Directory.Delete(Path.GetDirectoryName(incompatibleMods)!,true);}
    Console.WriteLine("PASS: loader detection, exact compatible bridge selection, unsupported versions and package integrity");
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
    PocketGameBridge.PrepareDirectory(root, [4, 5], true);
    names = JsonDocument.Parse(File.ReadAllText(enabled)).RootElement.EnumerateArray().Select(x => x.GetString()).ToArray();
    if (!names.SequenceEqual(new[] { "CalamityMod", "PocketUIBridge" })) throw new Exception("Required bridge did not recover after tML disabled it");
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
