using System.Security.Cryptography;
using System.Text.Json.Nodes;
namespace RotatingArtLauncher;

// Run before assemblies enter either VM. Legacy binaries are never rewritten.
internal static class PocketModernManagedHooks
{
    private static readonly string[] Files=["tModLoader.dll","TerrariaHooks.dll","LegacyTextureStreaming.dll","log4net.dll"];
    private static string Hash(string path){using var input=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();}
    private static void Safe(string path){if(new FileInfo(path).LinkTarget!=null)throw new IOException("Managed hook runtime files cannot be symbolic links.");}
    internal static void Prepare(string assembly)
    {
        if(TModLoaderCompatibility.IsLegacy(assembly))return;
        string root=Path.GetDirectoryName(assembly)!,marker=Path.Combine(root,".pocket-bridge-runtime.json"),transaction=Path.Combine(root,".pocket-managed-hooks-upgrade");
        if(!File.Exists(marker))throw new IOException("Modern managed hooks require a verified prepared runtime.");
        Safe(marker);if(new DirectoryInfo(transaction).LinkTarget!=null)throw new IOException("Managed hook staging cannot be a symbolic link.");
        string plan=Path.Combine(transaction,"commit.json");
        Safe(plan);if(File.Exists(plan)){Commit(root,transaction,marker);return;}
        var data=JsonNode.Parse(File.ReadAllText(marker))!.AsObject();
        foreach(var name in Files){string file=Path.Combine(root,name);Safe(file);if(!File.Exists(file)||(name!="log4net.dll"||data["files"]?[name]!=null)&&!Hash(file).Equals(data["files"]?[name]?.ToString(),StringComparison.OrdinalIgnoreCase))throw new IOException("Modern runtime integrity check failed: "+name);}
        if(data["managedHookSchema"]?.GetValue<int>()==1&&data["files"]?["log4net.dll"]!=null)return;
        if(Directory.Exists(transaction))Directory.Delete(transaction,true);
        Directory.CreateDirectory(transaction);
        try {
            string output=Path.Combine(transaction,"output");PortableTmlPreparation.ExtendModernHooks(root,output);
            var sources=new JsonObject();foreach(var name in Files){sources[name]=Hash(Path.Combine(root,name));data["files"]![name]=Hash(Path.Combine(output,name));}
            data["hooks"]=new JsonArray(File.ReadAllLines(Path.Combine(output,"managed-hooks.txt")).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());data["managedHookSchema"]=1;
            File.WriteAllText(Path.Combine(transaction,"marker.json"),data.ToJsonString());
            File.WriteAllText(plan,new JsonObject{["source"]=sources,["target"]=data["files"]!.DeepClone(),["markerHash"]=Hash(Path.Combine(transaction,"marker.json"))}.ToJsonString());
            Commit(root,transaction,marker);
        }catch{if(!File.Exists(plan)&&Directory.Exists(transaction))Directory.Delete(transaction,true);throw;}
    }
    private static void Commit(string root,string transaction,string marker)
    {
        var plan=JsonNode.Parse(File.ReadAllText(Path.Combine(transaction,"commit.json")))!;
        string preparedMarker=Path.Combine(transaction,"marker.json");Safe(preparedMarker);
        if(Hash(preparedMarker)!=plan["markerHash"]?.ToString())throw new IOException("Managed hook migration journal is corrupt.");
        // Validate all files before replacing any; retries accept either exact generation.
        foreach(var name in Files){string target=Path.Combine(root,name),source=Path.Combine(transaction,"output",name);Safe(target);Safe(source);string actual=Hash(target);if(Hash(source)!=plan["target"]![name]!.ToString()||(actual!=plan["source"]![name]!.ToString()&&actual!=plan["target"]![name]!.ToString()))throw new IOException("Managed hook upgrade integrity check failed: "+name);}
        foreach(var name in Files){string target=Path.Combine(root,name);string old=Hash(target);if(old==plan["target"]![name]!.ToString())continue;
            string backup=Path.Combine(root,".pocket-bridge-backup",name+"."+old);if(new DirectoryInfo(Path.GetDirectoryName(backup)!).LinkTarget!=null)throw new IOException("Managed hook backup cannot be a symbolic link.");Directory.CreateDirectory(Path.GetDirectoryName(backup)!);Safe(backup);if(!File.Exists(backup))File.Copy(target,backup);
            string incoming=target+".managed-incoming";Safe(incoming);File.Copy(Path.Combine(transaction,"output",name),incoming,true);File.Move(incoming,target,true);
        }
        foreach(var name in new[]{"managed-hooks.txt","unsupported-hooks.txt"}){Safe(Path.Combine(root,name));File.Copy(Path.Combine(transaction,"output",name),Path.Combine(root,name),true);}
        File.Copy(preparedMarker,marker+".managed-incoming",true);File.Move(marker+".managed-incoming",marker,true);Directory.Delete(transaction,true);
    }
}
