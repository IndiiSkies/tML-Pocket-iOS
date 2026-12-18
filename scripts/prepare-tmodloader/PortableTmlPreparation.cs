using System.IO.Compression;
using System.Text.Json.Nodes;
using Mono.Cecil;
using Mono.Cecil.Cil;

// The exact same managed preparation runs in the desktop tool and iOS interpreter.
// No downloaded game assembly is loaded or executed while it is being prepared.
public static class PortableTmlPreparation
{
    static readonly string[] AnchorMethods = ["Terraria.Program::StartupSequenceTml", "Terraria.ModLoader.Engine.InstallVerifier::.cctor", "Terraria.Social.SocialAPI::Initialize", "Terraria.Main::LoadSettings", "Terraria.ModLoader.Core.MemoryTracking::Finish", "Terraria.Main::DrawToMap", "Terraria.Main::checkMap", "Terraria.ModLoader.Core.TmodFile::CacheFiles", "Terraria.Main::LoadContent", "Terraria.Main::UpdateAudio", "Terraria.Main::GetInputText", "Terraria.Main::QuitGame", "Terraria.Main::PostSocialInitialize", "Terraria.ModLoader.Engine.GLCallLocker::Init", "Terraria.ModLoader.Engine.GLCallLocker::InvokeAsync", "Terraria.ModLoader.Mod::LoadSound"];
    public static void ExportAnchors(string source,string output) {
        using var game=AssemblyDefinition.ReadAssembly(source);var rows=new JsonObject();
        foreach(var method in game.MainModule.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody))
            if(AnchorMethods.Contains(method.DeclaringType.FullName+"::"+method.Name)||method.DeclaringType.FullName.Contains("RawImgReader/<FromStream>")&&method.Name=="MoveNext") {
                var items=new JsonArray();foreach(var i in method.Body.Instructions)items.Add((JsonNode)new JsonObject{["offset"]=i.Offset,["key"]=DesktopPatches.InstructionKey(i)});rows[method.FullName]=items;
            }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);using var file=File.Create(output);using var zip=new GZipStream(file,CompressionLevel.SmallestSize);using var writer=new StreamWriter(zip);writer.Write(rows.ToJsonString());
    }
    public static string LegacyVersion(string path) {
        using var game=AssemblyDefinition.ReadAssembly(path);var ctor=game.MainModule.GetType("Terraria.ModLoader.ModLoader")?.Methods.Single(m=>m.Name==".cctor")??throw new IOException("Legacy loader identity is missing.");
        var store=ctor.Body.Instructions.Single(i=>i.OpCode==OpCodes.Stsfld&&i.Operand is FieldReference f&&f.Name=="version");var create=store.Previous;
        if(create.Operand is not MethodReference method||method.DeclaringType.FullName!="System.Version"||method.Parameters.Count!=4)throw new IOException("Legacy loader version initializer is not recognized.");
        int Read(Instruction i)=>i.OpCode.Code switch {Code.Ldc_I4_0=>0,Code.Ldc_I4_1=>1,Code.Ldc_I4_2=>2,Code.Ldc_I4_3=>3,Code.Ldc_I4_4=>4,Code.Ldc_I4_5=>5,Code.Ldc_I4_6=>6,Code.Ldc_I4_7=>7,Code.Ldc_I4_8=>8,Code.Ldc_I4=> (int)i.Operand,Code.Ldc_I4_S=>(sbyte)i.Operand,_=>throw new IOException("Legacy loader version is not a constant.")};
        return new Version(Read(create.Previous.Previous.Previous.Previous),Read(create.Previous.Previous.Previous),Read(create.Previous.Previous),Read(create.Previous)).ToString();
    }
    public static void PrepareLegacy(string source,string fna,string output,string assets,Action<string> progress,CancellationToken ct) {
        ct.ThrowIfCancellationRequested();Directory.CreateDirectory(output);progress("Preparing the selected legacy tML runtime and managed hooks…");
        using(DesktopPatches.PortableScope(source,Path.Combine(assets,"legacy-anchors.json.gz")))DesktopPatches.PortableLegacy(source,fna,output);
        CanonicalizeHelper(output);
        ct.ThrowIfCancellationRequested();
    }
    public static void Prepare(string source,string terraria,string output,string assets,Action<string> progress,CancellationToken ct,string? preparedFna = null) {
        Directory.CreateDirectory(output);ct.ThrowIfCancellationRequested();
        string game=Path.Combine(source,"tModLoader.dll"),libraries=Path.Combine(source,"Libraries");
        string Find(string name) {
            var paths=Directory.EnumerateFiles(libraries,name,SearchOption.AllDirectories).Where(p=>!p.Replace('\\','/').Contains("/runtimes/",StringComparison.Ordinal)).OrderBy(p=>p.Length).ToArray();
            return paths.FirstOrDefault()??throw new IOException("Release is missing "+name);
        }
        string fna = preparedFna ?? Path.Combine(terraria, "FNA.dll");
        progress("Inspecting selected tML assemblies and locating iOS patch targets…");
        bool old143;using(var probe=AssemblyDefinition.ReadAssembly(game))old143=probe.MainModule.GetType("Terraria.MonoLaunch")==null||!probe.MainModule.GetType("Terraria.Program").Methods.Any(m=>m.Name=="StartupSequenceTml");
        using(DesktopPatches.PortableScope(game,Path.Combine(assets,old143?"143-anchors.json.gz":"modern-anchors.json.gz"))) {
            ct.ThrowIfCancellationRequested();
            (old143 ? (Action<string,string,string,string,string>)DesktopPatches.Apply143 : DesktopPatches.Apply)(game,Find("ReLogic.dll"),fna,Find("MonoMod.RuntimeDetour.dll"),output);
        }
        ct.ThrowIfCancellationRequested();progress("Preparing managed UI hooks for the selected release…");
        var hooked=output+".hooks";
        try {
            DesktopPatches.PrepareModernBridgeHooks(Path.Combine(output,"tModLoader.dll"),Find("TerrariaHooks.dll"),Path.Combine(assets,old143?"modern-hooks.txt":"modern-hud-hooks.txt"),hooked,source);
            foreach(var file in Directory.EnumerateFiles(hooked))File.Copy(file,Path.Combine(output,Path.GetFileName(file)),true);
        } finally {if(Directory.Exists(hooked))Directory.Delete(hooked,true);}
        CanonicalizeHelper(output,source);ct.ThrowIfCancellationRequested();
    }
    public static void ExtendModernHooks(string root,string output)
    {
        DesktopPatches.ExtendModernHookProfile(Path.Combine(root,"tModLoader.dll"),Path.Combine(root,"TerrariaHooks.dll"),output);
        File.Copy(Path.Combine(root,"LegacyTextureStreaming.dll"),Path.Combine(output,"LegacyTextureStreaming.dll"));
        CanonicalizeHelper(output,root);
        DesktopPatches.PrepareModernLogger(Path.Combine(root,"tModLoader.dll"),Path.Combine(output,"log4net.dll"));
    }
    static void CanonicalizeHelper(string root,string? dependencies=null) {
        string host=typeof(LegacyTextureStreaming.RawTextureLoader).Assembly.GetName().Name!;
        if(host=="LegacyTextureStreaming")return;
        // The host preparation helper has a distinct identity so it cannot take
        // the place of the frozen legacy game's runtime helper in Mono.
        // Prepared game files receive their own canonical helper identity.
        using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(root);
        if(dependencies!=null&&Directory.Exists(Path.Combine(dependencies,"Libraries")))foreach(var directory in Directory.EnumerateDirectories(Path.Combine(dependencies,"Libraries"),"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(directory);
        foreach(var file in Directory.EnumerateFiles(root).Where(p=>p.EndsWith(".dll",StringComparison.Ordinal)||p.EndsWith(".exe",StringComparison.Ordinal)).ToArray()) {
            using var assembly=AssemblyDefinition.ReadAssembly(file,new ReaderParameters{InMemory=true,AssemblyResolver=resolver});bool changed=false;string target=file;
            if(assembly.Name.Name==host){assembly.Name.Name="LegacyTextureStreaming";assembly.MainModule.Name="LegacyTextureStreaming.dll";target=Path.Combine(root,"LegacyTextureStreaming.dll");changed=true;}
            foreach(var reference in assembly.MainModule.AssemblyReferences.Where(r=>r.Name==host)){reference.Name="LegacyTextureStreaming";changed=true;}
            if(changed){var temporary=target+".canonical";assembly.Write(temporary,new WriterParameters{DeterministicMvid=true});File.Move(temporary,target,true);}
        }
        File.Delete(Path.Combine(root,host+".dll"));
    }
}

internal static partial class DesktopPatches
{
    [ThreadStatic] static Dictionary<string,(Instruction[] Instructions,string[] Keys,JsonArray Reference)>? portableOffsets;
    internal static string InstructionKey(Instruction i) {
        string op=i.OpCode.Name.EndsWith(".s",StringComparison.Ordinal)?i.OpCode.Name[..^2]:i.OpCode.Name;
        string operand=i.Operand switch {
            MethodReference m=>m.FullName,FieldReference f=>f.FullName,TypeReference t=>t.FullName,
            Instruction=>"branch",Instruction[]=>"switch",VariableDefinition v=>"local:"+v.Index,
            ParameterDefinition p=>"arg:"+p.Index,_=>Convert.ToString(i.Operand,System.Globalization.CultureInfo.InvariantCulture)??""};
        return op+"|"+operand;
    }
    internal static IDisposable PortableScope(string game,string anchors) {
        using var input=File.OpenRead(anchors);using var zip=new GZipStream(input,CompressionMode.Decompress);using var reader=new StreamReader(zip);var reference=JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        // Store immutable instruction signatures before any rewrite changes a body.
        using var assembly=AssemblyDefinition.ReadAssembly(game);
        portableOffsets=new();foreach(var method in assembly.MainModule.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody))if(reference[method.FullName] is JsonArray rows)portableOffsets[method.FullName]=(Array.Empty<Instruction>(),method.Body.Instructions.Select(InstructionKey).ToArray(),rows);
        return new PortableCleanup();
    }
    sealed class PortableCleanup:IDisposable {public void Dispose()=>portableOffsets=null;}
    static Instruction Locate(MethodDefinition method,int offset) {
        if(portableOffsets==null)return method.Body.Instructions.Single(i=>i.Offset==offset);
        if(!portableOffsets.TryGetValue(method.FullName,out var cache))throw new IOException("No structural preparation recipe for "+method.FullName);
        if(cache.Instructions.Length==0){cache.Instructions=method.Body.Instructions.ToArray();portableOffsets[method.FullName]=cache;}
        var rows=cache.Reference;int index=Enumerable.Range(0,rows.Count).Single(i=>rows[i]!["offset"]!.GetValue<int>()==offset);
        var keys=rows.Select(r=>r!["key"]!.GetValue<string>()).ToArray();
        if(keys.SequenceEqual(cache.Keys))return cache.Instructions[index];
        // Match context on both sides rather than applying the old byte offset to
        // an unrelated release. Equal best matches are rejected, never guessed.
        var candidates=new List<(int Index,int Score)>();
        for(int j=0;j<cache.Keys.Length;j++)if(cache.Keys[j]==keys[index]) {
            int score=0;for(int d=-16;d<=16;d++)if(index+d>=0&&index+d<keys.Length&&j+d>=0&&j+d<cache.Keys.Length&&keys[index+d]==cache.Keys[j+d])score+=Math.Abs(d)<4?3:1;
            candidates.Add((j,score));
        }
        var ranked=candidates.OrderByDescending(x=>x.Score).ToArray();
        if(ranked.Length==0||ranked[0].Score<12||ranked.Length>1&&ranked[0].Score==ranked[1].Score)throw new IOException($"Cannot unambiguously adapt {method.FullName} at reference IL_{offset:x4}. The selected release changed this startup/API path.");
        return cache.Instructions[ranked[0].Index];
    }
    static IEnumerable<Instruction> Between(MethodDefinition method,int start,int end) {
        var first=Locate(method,start);var stop=Locate(method,end);var rows=new List<Instruction>();
        for(var i=first;i!=stop;i=i.Next??throw new IOException("Invalid preparation instruction range."))rows.Add(i);
        return rows;
    }
}
