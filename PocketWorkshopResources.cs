// Terraria Workshop installation ported from Android WorkshopContentInstaller.kt.
// GPL-3.0; see Assets/Notices/MobileLauncher.Workshop.txt.
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace RotatingArtLauncher.Workshop;

internal static class PocketWorkshopResources
{
    internal static int? WorldFormatVersion(string assembly) {
        using var file=File.OpenRead(assembly);using var pe=new System.Reflection.PortableExecutable.PEReader(file);
        var metadata=System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        foreach(var type in metadata.TypeDefinitions) {
            var definition=metadata.GetTypeDefinition(type);
            if(metadata.GetString(definition.Namespace)!="Terraria"||metadata.GetString(definition.Name)!="Main")continue;
            foreach(var field in definition.GetFields()) {
                var f=metadata.GetFieldDefinition(field);if(metadata.GetString(f.Name)!="curRelease")continue;
                var handle=f.GetDefaultValue();if(handle.IsNil)return null;
                var constant=metadata.GetConstant(handle);return metadata.GetBlobReader(constant.Value).ReadInt32();
            }
        }
        return null;
    }
    const long Limit=1024L*1024*1024;
    internal static string Install(string payload,string userData,string id,string title,string kind,int? maximumWorldVersion,CancellationToken ct)
    {
        if(!Regex.IsMatch(id,@"\A[0-9]{1,20}\z")||kind is not ("packs" or "worlds"))throw new IOException("Invalid Terraria Workshop item or resource type.");
        if(new FileInfo(payload).Length is <1 or >Limit)throw new IOException("Workshop content is empty or exceeds 1 GB.");
        SafeDirectory(userData);
        string stage=Path.Combine(userData,".workshop-stage-"+Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(stage);ct.ThrowIfCancellationRequested();
            using(var input=File.OpenRead(payload)) {
                if(input.ReadByte()!=0x50||input.ReadByte()!=0x4b)throw new IOException("Terraria Workshop content must include a workshop.json type manifest in its archive.");
            }
            Extract(payload,stage,ct);
            string manifest=Path.Combine(stage,"workshop.json");
            if(!File.Exists(manifest)||new FileInfo(manifest).Length>64*1024)throw new IOException("Workshop item is missing a valid workshop.json type manifest.");
            using var json=JsonDocument.Parse(File.ReadAllBytes(manifest));
            string type=json.RootElement.TryGetProperty("ContentType",out var t)?t.GetString()??"":"";
            if(type!=(kind=="packs"?"ResourcePack":"World"))throw new IOException($"Workshop content type '{type}' does not match the selected {(kind=="packs"?"resource pack":"world")} category.");
            string name=SafeName(title)+" ["+id+"]";
            string root=Path.Combine(userData,kind=="packs"?"ResourcePacks":"Worlds");SafeDirectory(root);
            if(kind=="packs") {
                string pack=Path.Combine(stage,"pack.json");
                if(!File.Exists(pack)||new FileInfo(pack).Length>1024*1024)throw new IOException("Resource pack is missing a valid pack.json.");
                using var info=JsonDocument.Parse(File.ReadAllBytes(pack));
                if(info.RootElement.ValueKind!=JsonValueKind.Object)throw new IOException("Invalid resource pack metadata.");
                ct.ThrowIfCancellationRequested();CommitDirectory(stage,Path.Combine(root,name));
                return name;
            }
            var worlds=Directory.GetFiles(stage).Where(p=>Path.GetExtension(p).Equals(".wld",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(worlds.Length!=1)throw new IOException("World Workshop items must contain exactly one .wld file.");
            using(var r=new BinaryReader(File.OpenRead(worlds[0]))) {
                if(r.BaseStream.Length<4)throw new IOException("World file is incomplete.");
                int version=r.ReadInt32();
                if(version<1)throw new IOException("Invalid Terraria world file version.");
                if(maximumWorldVersion.HasValue&&version>maximumWorldVersion.Value)throw new IOException($"This world uses Terraria world format {version}; the selected game supports up to {maximumWorldVersion.Value}. Select a newer game version to install this world.");
            }
            string stem=Path.GetFileNameWithoutExtension(worlds[0]);
            var companion=Directory.GetFiles(stage).SingleOrDefault(p=>Path.GetFileName(p).Equals(stem+".twld",StringComparison.OrdinalIgnoreCase));
            ct.ThrowIfCancellationRequested();CommitWorld([worlds[0],companion],[Path.Combine(root,name+".wld"),Path.Combine(root,name+".twld")],ct);
            return name+".wld";
        } finally {if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    internal static string SafeName(string value) {
        string name=Regex.Replace(value,@"[\x00-\x1f<>:""/\\|?*]","_").Trim().Trim('.');
        if(name.Length>100)name=name[..100];
        return string.IsNullOrWhiteSpace(name)?"Workshop Item":name;
    }
    internal static void SafeDirectory(string path) {
        // The caller supplies the trusted app data directory, then its fixed
        // Worlds/ResourcePacks child. System ancestors (e.g. /var) may be links.
        RejectLink(path);
        if(File.Exists(path))throw new IOException("Workshop destination must be a directory.");
        Directory.CreateDirectory(path);
    }
    static void RejectLink(string path) {
        if(new FileInfo(path).LinkTarget!=null||new DirectoryInfo(path).LinkTarget!=null)throw new IOException("Workshop installation targets cannot be symbolic links.");
    }
    static void Extract(string payload,string stage,CancellationToken ct) {
        using var zip=ZipFile.OpenRead(payload);
        if(zip.Entries.Count is <1 or >20000)throw new IOException("Invalid Workshop archive entry count.");
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
        foreach(var entry in zip.Entries) {
            ct.ThrowIfCancellationRequested();bool directory=entry.FullName.EndsWith('/')||entry.FullName.EndsWith('\\');
            string path=WorkshopService.WorkshopArchivePath(directory?entry.FullName[..^1]:entry.FullName);
            if(!seen.Add(path)||((entry.ExternalAttributes>>16)&0xf000)==0xa000)throw new IOException("Workshop archive contains duplicate paths or symbolic links.");
            string target=Path.Combine(stage,path.Replace('/',Path.DirectorySeparatorChar));
            if(directory){Directory.CreateDirectory(target);continue;}
            if(entry.Length<0||entry.Length>Limit||total>Limit-entry.Length)throw new IOException("Expanded Workshop content exceeds 1 GB.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input=entry.Open();using var output=new FileStream(target,FileMode.CreateNew);
            byte[] buffer=new byte[32768];long written=0;int count;
            while((count=input.Read(buffer))>0) {
                ct.ThrowIfCancellationRequested();written+=count;total+=count;
                if(written>entry.Length||total>Limit)throw new IOException("Workshop entry exceeds its declared size.");
                output.Write(buffer,0,count);
            }
            if(written!=entry.Length)throw new IOException("Workshop entry length mismatch.");
        }
        var roots=Directory.GetFileSystemEntries(stage);
        if(roots.Length==1&&Directory.Exists(roots[0])) {
            foreach(var child in Directory.GetFileSystemEntries(roots[0])) {
                string target=Path.Combine(stage,Path.GetFileName(child));
                if(Directory.Exists(child))Directory.Move(child,target);else File.Move(child,target);
            }
            Directory.Delete(roots[0]);
        }
    }
    static void CommitDirectory(string stage,string target) {
        RejectLink(target);if(File.Exists(target))throw new IOException("Resource pack destination is occupied by a file.");
        string backup=target+".backup-"+Guid.NewGuid().ToString("N");bool moved=false;
        try {
            if(Directory.Exists(target)){Directory.Move(target,backup);moved=true;}
            try {Directory.Move(stage,target);}catch {if(moved)Directory.Move(backup,target);throw;}
        } finally {if(Directory.Exists(target)&&Directory.Exists(backup))Directory.Delete(backup,true);}
    }
    static void CommitWorld(string?[] sources,string[] targets,CancellationToken ct) {
        foreach(var target in targets){RejectLink(target);if(Directory.Exists(target))throw new IOException("World destination is occupied by a directory.");}
        string token=Guid.NewGuid().ToString("N");var incoming=targets.Select(t=>t+".incoming-"+token).ToArray();var backups=targets.Select(t=>t+".backup-"+token).ToArray();
        var backed=new List<int>();var installed=new List<int>();bool committed=false;
        try {
            for(int i=0;i<sources.Length;i++)if(sources[i]!=null){ct.ThrowIfCancellationRequested();File.Copy(sources[i]!,incoming[i]);}
            ct.ThrowIfCancellationRequested();
            for(int i=0;i<targets.Length;i++) {
                if(File.Exists(targets[i])){File.Move(targets[i],backups[i]);backed.Add(i);}
                if(sources[i]!=null){File.Move(incoming[i],targets[i]);installed.Add(i);}
            }
            committed=true;
        } finally {
            foreach(var file in incoming)File.Delete(file);
            if(committed){foreach(var file in backups)File.Delete(file);}
            else {foreach(int i in installed)File.Delete(targets[i]);foreach(int i in backed)File.Move(backups[i],targets[i]);}
        }
    }
}
