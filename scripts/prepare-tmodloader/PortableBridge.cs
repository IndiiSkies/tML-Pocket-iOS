using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;

public static partial class PortableBridge
{
    sealed class BridgeResolver:DefaultAssemblyResolver {
        internal BridgeResolver(string root) {
            var legacy=Path.Combine(root,"tModLoader.Legacy.exe");
            if(File.Exists(legacy))RegisterAssembly(AssemblyDefinition.ReadAssembly(legacy,new ReaderParameters{AssemblyResolver=this}));
        }
    }
    public static void Prepare(string template,string root,string loader,string output) {
        var (name,version,entries)=ReadPackage(template);
        using var resolver=new BridgeResolver(root);resolver.AddSearchDirectory(root);
var libraries=Path.Combine(root,"Libraries");
        if(Directory.Exists(libraries))foreach(var dir in Directory.EnumerateDirectories(libraries,"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(dir);
        using var assembly=AssemblyDefinition.ReadAssembly(new MemoryStream(entries[entries.ContainsKey("PocketUIBridge.dll")?"PocketUIBridge.dll":"PocketUIBridge.All.dll"]),new ReaderParameters{AssemblyResolver=resolver});
        var failures=new List<string>();
        foreach(var reference in assembly.MainModule.GetMemberReferences()) {
            string? scope=(reference.DeclaringType.Scope as AssemblyNameReference)?.Name;
            if(scope is not ("tModLoader" or "Terraria" or "TerrariaHooks"))continue;
            if(reference is MethodReference arrayMethod&&arrayMethod.DeclaringType is ArrayType array&&
                (arrayMethod.Name=="Get"&&arrayMethod.Parameters.Count==array.Rank&&arrayMethod.ReturnType.FullName==array.ElementType.FullName||arrayMethod.Name=="Set"&&arrayMethod.Parameters.Count==array.Rank+1||arrayMethod.Name=="Address"&&arrayMethod.Parameters.Count==array.Rank||arrayMethod.Name==".ctor"))continue; // CLR-synthesized multidimensional array members have no metadata definition.
            try {
                bool found=reference switch{MethodReference m=>m.Resolve()!=null,FieldReference f=>f.Resolve()!=null,_=>true};
                if(!found)failures.Add(reference.FullName);
            } catch(AssemblyResolutionException){failures.Add(reference.FullName);}catch(ResolutionException){failures.Add(reference.FullName);}
        }
        if(failures.Count>0)throw new IOException("PocketUIBridge API adaptation requires additional fallbacks for this release: "+string.Join("; ",failures.Distinct().Take(8)));
        // Preserve the source bridge's IL. Only compatible assembly references and
        // build metadata are rebound after verifying the actual target members.
        foreach(var reference in assembly.MainModule.AssemblyReferences.Where(r=>r.Name is "tModLoader" or "Terraria" or "TerrariaHooks")) {
            using var target=AssemblyDefinition.ReadAssembly(Path.Combine(root,reference.Name=="Terraria"?"tModLoader.Legacy.exe":reference.Name+".dll"));reference.Version=target.Name.Version;
        }
        using(var dll=new MemoryStream()){assembly.Write(dll,new WriterParameters{DeterministicMvid=true});entries[entries.ContainsKey("PocketUIBridge.dll")?"PocketUIBridge.dll":"PocketUIBridge.All.dll"]=dll.ToArray();}
        using(var info=new MemoryStream()){using(var writer=new BinaryWriter(info,Encoding.UTF8,true)) {
            writer.Write("version");writer.Write(version);writer.Write("displayName");writer.Write("Pocket UI Bridge");writer.Write("buildVersion");writer.Write(loader);writer.Write("side");writer.Write((byte)1);writer.Write("");
        }entries["Info"]=info.ToArray();}
        WritePackage(name,version,entries,loader,output);
    }
    static (string Name,string Version,Dictionary<string,byte[]> Entries) ReadPackage(string template) {
        using var reader=new BinaryReader(File.OpenRead(template),Encoding.UTF8);
        if(!reader.ReadBytes(4).AsSpan().SequenceEqual("TMOD"u8))throw new IOException("Invalid bundled bridge.");
        _=reader.ReadString();var hash=reader.ReadBytes(20);reader.ReadBytes(256);int length=reader.ReadInt32();
        if(length<1||length>8*1024*1024)throw new IOException("Invalid bridge payload size.");var payload=reader.ReadBytes(length);
        if(payload.Length!=length||!SHA1.HashData(payload).AsSpan().SequenceEqual(hash))throw new IOException("Bridge template integrity failed.");
        using var source=new BinaryReader(new MemoryStream(payload),Encoding.UTF8);string name=source.ReadString(),version=source.ReadString();int count=source.ReadInt32();
        var table=new List<(string Name,int Length,int Compressed)>();for(int i=0;i<count;i++)table.Add((source.ReadString(),source.ReadInt32(),source.ReadInt32()));
        var entries=new Dictionary<string,byte[]>();foreach(var item in table){if(item.Length!=item.Compressed)throw new IOException("Expected uncompressed bundled bridge template.");entries[item.Name]=source.ReadBytes(item.Length);}
        return (name,version,entries);
    }
    static void WritePackage(string name,string version,Dictionary<string,byte[]> entries,string loader,string output) {
        using var body=new MemoryStream();using(var writer=new BinaryWriter(body,Encoding.UTF8,true)) {
            writer.Write(name);writer.Write(version);writer.Write(entries.Count);foreach(var e in entries){writer.Write(e.Key);writer.Write(e.Value.Length);writer.Write(e.Value.Length);}foreach(var e in entries)writer.Write(e.Value);
        }
        var bytes=body.ToArray();using var result=new BinaryWriter(File.Create(output),Encoding.UTF8);result.Write("TMOD"u8);result.Write(loader);result.Write(SHA1.HashData(bytes));result.Write(new byte[256]);result.Write(bytes.Length);result.Write(bytes);
    }
}
