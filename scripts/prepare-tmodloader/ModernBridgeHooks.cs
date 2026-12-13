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
        var keys=PrepareHookSurface(game.MainModule,hooks.MainModule,new[]{"*"},new HashSet<string>(),out var rejected);
        // Non-managed/constructor/generic targets remain explicitly guarded.
        // Clear subscribed delegates before mod content is unloaded.
        var unload=game.MainModule.GetType("Terraria.ModLoader.ModLoader").Methods.Single(m=>m.Name=="Unload");
        unload.Body.GetILProcessor().InsertBefore(unload.Body.Instructions[0],Instruction.Create(OpCodes.Call,ImportSlotMethod(game.MainModule,nameof(ManagedHookSlot.ClearAll))));
        Directory.CreateDirectory(output);
        Write(game,Path.Combine(output,"tModLoader.dll"));Write(hooks,Path.Combine(output,"TerrariaHooks.dll"));
        File.WriteAllLines(Path.Combine(output,"managed-hooks.txt"),keys);
        File.WriteAllLines(Path.Combine(output,"unsupported-hooks.txt"),rejected);
        File.Copy(typeof(ManagedHookSlot).Assembly.Location,Path.Combine(output,"LegacyTextureStreaming.dll"));
        Console.WriteLine($"Prepared {keys.Length} modern bridge hooks.");
    }
    public static void ExtendModernHookProfile(string gamePath,string hooksPath,string output)
    {
        if(Directory.Exists(output))throw new IOException("Use a new output directory.");
        using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(gamePath)!);
        var libraries=Path.Combine(Path.GetDirectoryName(gamePath)!,"Libraries");
        if(Directory.Exists(libraries))foreach(var directory in Directory.EnumerateDirectories(libraries,"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(directory);
        using var game=AssemblyDefinition.ReadAssembly(gamePath,new ReaderParameters{AssemblyResolver=resolver});
        using var hooks=AssemblyDefinition.ReadAssembly(hooksPath);
        if(game.Name.Name!="tModLoader"||game.Name.Version.Major!=1||game.Name.Version.Minor!=4)throw new IOException("Expected a prepared modern tModLoader runtime.");
        var existing=game.MainModule.GetTypes().Where(t=>t.Name.StartsWith("<RALHook>",StringComparison.Ordinal)).SelectMany(t=>t.Methods)
            .Where(m=>m.Name=="Initialize"&&m.HasBody).SelectMany(m=>m.Body.Instructions).Where(i=>i.OpCode==OpCodes.Ldstr).Select(i=>(string)i.Operand).ToHashSet(StringComparer.Ordinal);
        if(existing.Count==0)throw new IOException("No existing managed modern hook profile was found.");
        var all=PrepareHookSurface(game.MainModule,hooks.MainModule,new[]{"*"},existing,out var rejected);
        Directory.CreateDirectory(output);Write(game,Path.Combine(output,"tModLoader.dll"));Write(hooks,Path.Combine(output,"TerrariaHooks.dll"));
        File.WriteAllLines(Path.Combine(output,"managed-hooks.txt"),all);File.WriteAllLines(Path.Combine(output,"unsupported-hooks.txt"),rejected);
    }

    internal static string ModernLoggerSource(string gamePath)
    {
        using var game=AssemblyDefinition.ReadAssembly(gamePath);var expected=game.MainModule.AssemblyReferences.Single(r=>r.Name=="log4net").FullName;
        var libraries=Path.Combine(Path.GetDirectoryName(gamePath)!,"Libraries");
        foreach(var file in Directory.EnumerateFiles(libraries,"log4net.dll",SearchOption.AllDirectories).Where(p=>!p.Contains("/ref/",StringComparison.Ordinal))) {
            using var candidate=AssemblyDefinition.ReadAssembly(file);if(candidate.Name.FullName==expected)return file;
        }
        throw new IOException("The selected runtime's log4net dependency is missing: "+expected);
    }
    public static void PrepareModernLogger(string gamePath,string destination)
    {
        using var logger=AssemblyDefinition.ReadAssembly(ModernLoggerSource(gamePath));
        var read=logger.MainModule.GetType("log4net.Util.SystemInfo")?.Methods.SingleOrDefault(m=>m.Name=="GetAppSetting");
        if(read!=null)Rewrite(read,Instruction.Create(OpCodes.Ldnull),Instruction.Create(OpCodes.Ret));
        Write(logger,destination);
    }

}
