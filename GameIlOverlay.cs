using System.Security.Cryptography;
using System.Text.Json.Nodes;
namespace RotatingArtLauncher;
internal static class GameIlOverlay
{
    internal static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    internal static string Select(string file)
    {
        string root=Path.GetDirectoryName(file)!,name=Path.GetFileName(file),marker=Path.Combine(root,".pocket-il-hooks.json");
        if(new FileInfo(marker).LinkTarget!=null)throw new IOException("IL hook manifest cannot be a symbolic link.");
        if(!File.Exists(marker))return file;var data=JsonNode.Parse(File.ReadAllText(marker))!;var entry=data["files"]?[name];if(entry==null)return file;
        string overlay=entry["overlay"]!.ToString();if(Path.GetFileName(overlay)!=overlay||!overlay.StartsWith(".pocket-il-",StringComparison.Ordinal))throw new IOException("Invalid IL hook overlay path.");
        var source=entry["source"]?.ToString();if(source!=null&&(!File.Exists(file)||Hash(file)!=source))throw new IOException("IL hook overlay belongs to a different runtime; prepare it again.");
        var target=Path.Combine(root,overlay);if(new FileInfo(target).LinkTarget!=null||!File.Exists(target)||Hash(target)!=entry["hash"]?.ToString())throw new IOException("IL hook overlay integrity check failed: "+name);
        return target;
    }
}

// Cache preparation separately from loading: avoid rebuilding Cecil's object graph
// when a mod first touches a dependency in an already memory-heavy live world.
internal static class GamePreparedImages
{
    private static readonly object Gate=new();
    internal static string Select(string source,string runtime,Func<byte[],byte[]> prepare,string preparationVersion="1")
    {
        lock(Gate) {
            if(new FileInfo(source).LinkTarget!=null)throw new IOException("IL preparation sources cannot be symbolic links.");
            string input=GameIlOverlay.Hash(source),root=Path.GetDirectoryName(source)!,name=Path.GetFileName(source);
            string key=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("1|"+preparationVersion+"|"+runtime.ToLowerInvariant()+"|"+input))).ToLowerInvariant();
            string marker=Path.Combine(root,".pocket-il-cache-"+key+"-"+name+".json");
            if(new FileInfo(marker).LinkTarget!=null)throw new IOException("IL cache records cannot be symbolic links.");
            if(File.Exists(marker)) {
                if(new FileInfo(marker).Length>4096)throw new IOException("Oversized IL cache record.");
                var data=JsonNode.Parse(File.ReadAllText(marker))!;var file=data["image"]?.ToString()??"";
                if(Path.GetFileName(file)!=file||!file.StartsWith(".pocket-il-image-",StringComparison.Ordinal))throw new IOException("Invalid prepared IL cache path.");
                var image=Path.Combine(root,file);
                if(new FileInfo(image).LinkTarget!=null||!File.Exists(image)||GameIlOverlay.Hash(image)!=data["hash"]?.ToString())throw new IOException("Prepared IL cache integrity check failed: "+name);
                return image;
            }
            Console.WriteLine("RAL: preparing managed IL dispatch for "+Path.GetFileNameWithoutExtension(name));
            var bytes=prepare(File.ReadAllBytes(source));string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            string target=Path.Combine(root,".pocket-il-image-"+hash+"-"+name);
            if(new FileInfo(target).LinkTarget!=null)throw new IOException("IL images cannot be symbolic links.");
            if(!File.Exists(target))Atomic(target,bytes);
            if(GameIlOverlay.Hash(target)!=hash)throw new IOException("Prepared IL image integrity check failed.");
            var record=new JsonObject{["image"]=Path.GetFileName(target),["hash"]=hash};
            Atomic(marker,System.Text.Encoding.UTF8.GetBytes(record.ToJsonString()));
            Console.WriteLine("RAL: prepared managed IL dispatch for "+Path.GetFileNameWithoutExtension(name));return target;
        }
    }
    internal static byte[] PrepareMod(string root, string runtime, string preparationVersion, byte[] source, Func<byte[], byte[]> prepare)
    {
        // The cache is disposable. If storage is unavailable or a record is
        // corrupt, prepare from the original mod bytes as on a cold launch.
        var version = System.Text.Encoding.UTF8.GetBytes($"{runtime}|{preparationVersion}|{Convert.ToHexString(SHA256.HashData(source))}");
        string key = Convert.ToHexString(SHA256.HashData(version)).ToLowerInvariant();
        string path = Path.Combine(root, ".pocket-il-mod-" + key + ".bin");
        lock (Gate)
        {
            try
            {
                var record = new FileInfo(path);
                if (record.LinkTarget is null && record.Exists && record.Length is > 32 and <= 128 * 1024 * 1024)
                {
                    using var stream = File.OpenRead(path);
                    var expected = new byte[32];
                    stream.ReadExactly(expected);
                    var cached = new byte[checked((int)stream.Length - expected.Length)];
                    stream.ReadExactly(cached);
                    if (SHA256.HashData(cached).AsSpan().SequenceEqual(expected))
                        return cached;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            var prepared = prepare(source);
            if (prepared.Length <= 128 * 1024 * 1024 - 32)
            {
                string temp = path + ".pending-" + Guid.NewGuid().ToString("N");
                try
                {
                    if (new FileInfo(path).LinkTarget is not null) return prepared;
                    using (var output = new FileStream(temp, FileMode.CreateNew))
                    {
                        output.Write(SHA256.HashData(prepared));
                        output.Write(prepared);
                    }
                    File.Move(temp, path, true);
                    const long budget = 256L * 1024 * 1024;
                    long retained = prepared.Length + 32L;
                    foreach (var old in new DirectoryInfo(root).EnumerateFiles(".pocket-il-mod-*.bin")
                                 .Where(file => file.FullName != path && file.LinkTarget is null)
                                 .OrderByDescending(file => file.LastWriteTimeUtc))
                    {
                        retained += old.Length;
                        if (retained > budget) old.Delete();
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                finally
                {
                    try { File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return prepared;
        }
    }

    private static void Atomic(string target,byte[] bytes)
    {
        string temp=target+".pending-"+Guid.NewGuid().ToString("N");
        try{File.WriteAllBytes(temp,bytes);File.Move(temp,target,true);}finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static void WarmCompilerLibraries(string assembly,Func<byte[],byte[]> prepare,string preparationVersion="1")
    {
        string root=Path.GetDirectoryName(assembly)!,libraries=Path.Combine(root,"Libraries");if(!Directory.Exists(libraries))return;
        string runtime=GameIlOverlay.Hash(GameIlOverlay.Select(assembly));bool prepared=false;
        foreach(var source in Directory.EnumerateFiles(libraries,"Microsoft.CodeAnalysis*.dll",SearchOption.AllDirectories)
            .Where(p=>!p.EndsWith(".resources.dll",StringComparison.OrdinalIgnoreCase)&&!Path.GetRelativePath(libraries,p).Split(Path.DirectorySeparatorChar).Any(v=>v is "Native" or "runtimes" or "BuildHost-netcore" or "BuildHost-net472")))
            _=Select(source,runtime,bytes=>{prepared=true;return prepare(bytes);},preparationVersion);
        // This runs before the game/texture heaps exist, never on an interaction frame.
        if(prepared){GC.Collect(GC.MaxGeneration,GCCollectionMode.Forced,true,true);GC.WaitForPendingFinalizers();}
    }
}
