using System.Security.Cryptography;
using RotatingArtLauncher;
if(args is ["--extend-modern-hooks",var root,var destination]) {PortableTmlPreparation.ExtendModernHooks(root,destination);return 0;}
if (args is ["--automatic-legacy",var legacyInput,var legacyFna,var legacyDestination,var legacyAssets]) {PortableTmlPreparation.PrepareLegacy(legacyInput,legacyFna,legacyDestination,legacyAssets,Console.WriteLine,default);return 0;}
if (args is ["--adapt-bridge",var template,var bridgeRoot,var bridgeLoader,var bridgeFile]) {PortableBridge.Prepare(template,bridgeRoot,bridgeLoader,bridgeFile);return 0;}
if (args is ["--export-anchors", var reference, var anchors]) { PortableTmlPreparation.ExportAnchors(reference,anchors);return 0; }
if (args is ["--automatic", var autoSource,var autoTerraria,var autoOutput,var autoAssets]) { PortableTmlPreparation.Prepare(autoSource,autoTerraria,autoOutput,autoAssets,Console.WriteLine,default);return 0; }

if (args is ["--modern-bridge-hooks", var modernGame, var modernHooks, var modernManifest, var modernOutput])
{
    DesktopPatches.PrepareModernBridgeHooks(modernGame,modernHooks,modernManifest,modernOutput);
    return 0;
}

if (args is ["--legacy-hdr", var hdrSource, var hdrDependencies, var hdrOutput])
{
    DesktopPatches.PrepareLegacyHdr(hdrSource,hdrDependencies,hdrOutput);
    return 0;
}

if (args is ["--legacy-isolate-buffers", var isolationSource, var isolationDependencies, var isolationOutput])
{
    DesktopPatches.PrepareLegacyBufferIsolation(isolationSource, isolationDependencies, isolationOutput);
    return 0;
}

if (args is ["--legacy-zip-read", var zipSource, var zipOutput])
{
    DesktopPatches.PrepareLegacyZipRead(zipSource, zipOutput);
    return 0;
}

if (args is ["--legacy-probe", var probeSource, var probeOutput])
{
    DesktopPatches.PrepareLegacyProbe(probeSource, probeOutput);
    return 0;
}

if (args is ["--legacy-tile-buffers", var tileSource, var tileFna, var tileOutput])
{
    DesktopPatches.PrepareLegacyTileBuffers(tileSource, tileFna, tileOutput);
    return 0;
}

if (args is ["--legacy-skip-il", var ilSource, var ilOutput])
{
    DesktopPatches.PrepareLegacyIlHookFallback(ilSource, ilOutput);
    return 0;
}

if (args is ["--legacy-memory", var memorySource, var memoryOutput])
{
    DesktopPatches.PrepareLegacyMemory(memorySource, memoryOutput);
    return 0;
}

if (args is ["--legacy-display", var displaySource, var displayOutput])
{
    DesktopPatches.PrepareLegacyDisplay(displaySource, displayOutput);
    return 0;
}

if (args is ["--legacy-extend-hooks", var existingGame, var existingHooks, var requiredHooks, var hookOutputDirectory])
{
    DesktopPatches.ExtendLegacyHookProfile(existingGame, existingHooks, requiredHooks, hookOutputDirectory);
    return 0;
}

if (args is ["--legacy-menu", var menuSource, var menuOutput])
{
    DesktopPatches.PrepareLegacyMenu(menuSource, menuOutput);
    return 0;
}

if (args is ["--calamity-legacy-no-hooks", var modSource, var modOutput])
{
    LegacyCalamityPatch.Apply(modSource, modOutput);
    return 0;
}

if (args is ["--calamity-legacy-skip-il-hooks", var calamitySource, var calamityOutput])
{
    LegacyCalamityPatch.Apply(calamitySource, calamityOutput, keepOnHooks: true);
    return 0;
}

if (args is ["--calamity-legacy-skip-il-hooks", var mobileSource, var mobileOutput, "--optimize-boss-effects"])
{
    LegacyCalamityPatch.Apply(mobileSource, mobileOutput, keepOnHooks: true, optimizeBossEffects: true);
    return 0;
}

if (args is ["--dbzcalamity-legacy", var dbzSource, var dbzOutput])
{
    DesktopPatches.PrepareLegacyDbzCalamity(dbzSource, dbzOutput);
    return 0;
}

if (args is ["--fargo-legacy", var fargoSource, var fargoOutput])
{
    DesktopPatches.PrepareLegacyFargo(fargoSource, fargoOutput);
    return 0;
}

if (args is ["--legacy", var legacySource, var terrariaResources, var legacyOutput])
{
    DesktopPatches.PrepareLegacy(legacySource, terrariaResources, legacyOutput);
    return 0;
}

if (args is ["--legacy", var hookSource, var hookTerraria, var hookOutput, "--on-hooks", var hookManifest])
{
    DesktopPatches.PrepareLegacy(hookSource, hookTerraria, hookOutput, File.ReadAllLines(hookManifest));
    return 0;
}

if (args is ["--legacy", var profileSource, var profileTerraria, var profileOutput, "--on-hooks", var profileManifest, "--profile-setup"])
{
    DesktopPatches.PrepareLegacy(profileSource, profileTerraria, profileOutput, File.ReadAllLines(profileManifest), profileSetup: true);
    return 0;
}

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: PrepareTModLoader <Steam tModLoader folder> <Terraria Contents/Resources> <new output folder>");
    Console.Error.WriteLine("       PrepareTModLoader --legacy <v0.11.8.11 Contents/MacOS> <Terraria Contents/Resources> <new output folder> [--on-hooks <manifest> [--profile-setup]]");
    Console.Error.WriteLine("       PrepareTModLoader --legacy-extend-hooks <prepared game> <TerrariaHooks.dll> <manifest or *> <new output folder>");
    Console.Error.WriteLine("       PrepareTModLoader --calamity-legacy-no-hooks <original CalamityMod.tmod> <new CalamityMod.tmod>");
    Console.Error.WriteLine("       PrepareTModLoader --calamity-legacy-skip-il-hooks <original CalamityMod.tmod> <new CalamityMod.tmod> [--optimize-boss-effects]");
    Console.Error.WriteLine("       PrepareTModLoader --fargo-legacy <original Fargowiltas.tmod> <new Fargowiltas.tmod>");
    Console.Error.WriteLine("       PrepareTModLoader --dbzcalamity-legacy <original dbzcalamity.tmod> <new dbzcalamity.tmod>");
    return 2;
}

var source = Path.GetFullPath(args[0]);
var vanilla = Path.GetFullPath(args[1]);
var output = Path.GetFullPath(args[2]);
var game = Path.Combine(source, "tModLoader.dll");
var fna = Path.Combine(vanilla, "FNA.dll");
var reLogic = Path.Combine(source, "Libraries", "ReLogic", "1.0.0", "ReLogic.dll");

var detours = Path.Combine(source, "Libraries", "monomod.runtimedetour", "25.3.2",
    "lib", "net8.0", "MonoMod.RuntimeDetour.dll");
CheckHash(detours, "B6B2F83C9555727A5985B5B9B97D464AEA68CC9C71FB0F869E0482F2E3FDCE8A");
CheckHash(game, "6B5A2C6AC52B056FA8803622E371CFB57C3B94E3527888445CAE12C8A63274D8");
CheckHash(fna, "46D201F59CE6C3827414B2C2C5141C218ACABDA605B02E564D73CA2EFB2A3171");
CheckHash(reLogic, "EA9F9F246C368B5C7FC32974ED86FA42172E52E80AE6D8C7B6B28CDB226F653E");
if (!TModLoaderCompatibility.IsSupportedTerraria(Path.Combine(vanilla, "Terraria.exe")) ||
    !Directory.Exists(Path.Combine(vanilla, "Content")))
    throw new InvalidOperationException("The original Steam macOS Terraria 1.4.5.6 resources are required.");

if (Path.GetRelativePath(source, output).Split(Path.DirectorySeparatorChar)[0] != ".." ||
    Path.GetRelativePath(vanilla, output).Split(Path.DirectorySeparatorChar)[0] != "..")
    throw new InvalidOperationException("Use an output folder outside both Steam installations.");

if (Directory.Exists(output) || File.Exists(output))
    throw new IOException($"The output already exists: {output}");

var staging = output + "." + Guid.NewGuid().ToString("N") + ".partial";
Directory.CreateDirectory(staging);
try
{
    CopyTree(Path.Combine(source, "Content"), Path.Combine(staging, "Content"));
    CopyTree(Path.Combine(source, "Libraries"), Path.Combine(staging, "Libraries"));
    // Menus reference Steamworks value types even in offline mode.
    File.Copy(Path.Combine(source, "Libraries", "steamworks.net.anycpu", "2025.162.4", "runtimes", "osx",
        "lib", "net8.0", "Steamworks.NET.dll"), Path.Combine(staging, "Steamworks.NET.dll"));
    DesktopPatches.Apply(game, reLogic, fna, detours, staging);
    var bridgeOutput=staging+".bridge-hooks";
    try {
        var bridgeManifest=Path.Combine(AppContext.BaseDirectory,"modern-bridge-hooks.txt");
        DesktopPatches.PrepareModernBridgeHooks(Path.Combine(staging,"tModLoader.dll"),Path.Combine(source,"Libraries/TerrariaHooks/0.0.0.0/TerrariaHooks.dll"),bridgeManifest,bridgeOutput);
        foreach(var file in Directory.EnumerateFiles(bridgeOutput))File.Copy(file,Path.Combine(staging,Path.GetFileName(file)),true);
        var entries=new Dictionary<string,string>();
        foreach(var name in new[]{"tModLoader.dll","TerrariaHooks.dll","LegacyTextureStreaming.dll"})entries[name]=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(staging,name)))).ToLowerInvariant();
        File.WriteAllText(Path.Combine(staging,".pocket-bridge-runtime.json"),System.Text.Json.JsonSerializer.Serialize(new{loader="2026.3.3.0",hooks=File.ReadAllLines(bridgeManifest),files=entries}));
    } finally {if(Directory.Exists(bridgeOutput))Directory.Delete(bridgeOutput,true);}

    File.WriteAllText(Path.Combine(staging, TModLoaderCompatibility.ProfileFile), TModLoaderCompatibility.Profile);
    Directory.Move(staging, output);
}
finally
{
    if (Directory.Exists(staging))
        Directory.Delete(staging, recursive: true);
}
Console.WriteLine($"Prepared {output}");
return 0;

static void CheckHash(string file, string expected)
{
    using var stream = File.OpenRead(file);
    if (Convert.ToHexString(SHA256.HashData(stream)) != expected)
        throw new InvalidOperationException($"Unsupported binary version: {file}");
}

static void CopyTree(string source, string target)
{
    Directory.CreateDirectory(target);
    foreach (var file in Directory.EnumerateFiles(source))
        File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
    foreach (var directory in Directory.EnumerateDirectories(source))
    {
        var name = Path.GetFileName(directory);
        if (name is "Native" or "runtimes" or "BuildHost-netcore" or "BuildHost-net472")
            continue;
        CopyTree(directory, Path.Combine(target, name));
    }
}
