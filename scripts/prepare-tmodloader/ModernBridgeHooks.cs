using LegacyTextureStreaming;
using Mono.Cecil;
using Mono.Cecil.Cil;
internal static partial class DesktopPatches
{
    public static void PrepareModernBridgeHooks(string gamePath,string hooksPath,string manifest,string output,string? dependencyRoot=null)
    {
        if(Directory.Exists(output))throw new IOException("Use a new output directory.");
        using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(gamePath)!);
        var libraries=Path.Combine(Path.GetDirectoryName(gamePath)!,"Libraries");
        if(Directory.Exists(libraries))foreach(var directory in Directory.EnumerateDirectories(libraries,"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(directory);
        if(dependencyRoot!=null)foreach(var directory in Directory.EnumerateDirectories(Path.Combine(dependencyRoot,"Libraries"),"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(directory);
        using var game=AssemblyDefinition.ReadAssembly(gamePath,new ReaderParameters{AssemblyResolver=resolver});
        using var hooks=AssemblyDefinition.ReadAssembly(hooksPath);
        foreach(var type in hooks.MainModule.Types.Where(t=>t.Namespace.StartsWith("On.",StringComparison.Ordinal))) {type.Namespace=type.Namespace[3..];type.Name="On_"+type.Name;}
        var version=game.CustomAttributes.Single(a=>a.AttributeType.Name=="AssemblyInformationalVersionAttribute").ConstructorArguments[0].Value.ToString()!;
        if(game.Name.Name!="tModLoader"||!version.Contains("+",StringComparison.Ordinal))throw new InvalidDataException("Expected supported 2026.03.3.0 game.");
        var keys=PrepareHookSurface(game.MainModule,hooks.MainModule,File.ReadAllLines(manifest),new HashSet<string>(),out var rejected);
        if(rejected.Length>0)throw new InvalidDataException(string.Join("\n",rejected));
        // Clear subscribed delegates before mod content is unloaded.
        var unload=game.MainModule.GetType("Terraria.ModLoader.ModLoader").Methods.Single(m=>m.Name=="Unload");
        unload.Body.GetILProcessor().InsertBefore(unload.Body.Instructions[0],Instruction.Create(OpCodes.Call,ImportSlotMethod(game.MainModule,nameof(ManagedHookSlot.ClearAll))));
        Directory.CreateDirectory(output);
        Write(game,Path.Combine(output,"tModLoader.dll"));Write(hooks,Path.Combine(output,"TerrariaHooks.dll"));
        File.WriteAllLines(Path.Combine(output,"managed-hooks.txt"),keys);
        File.Copy(typeof(ManagedHookSlot).Assembly.Location,Path.Combine(output,"LegacyTextureStreaming.dll"));
        Console.WriteLine($"Prepared {keys.Length} modern bridge hooks.");
    }
}
