using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace RotatingArtLauncher.Workshop;

// TMOD validation and multi-branch selection follow upstream TmodReader and
// WorkshopContentInstaller. No downloaded assemblies are loaded by the launcher.
internal sealed record WorkshopMod(string Name,string Version,string Loader) { internal string Title {get;init;} = Name; internal string[] Dependencies {get;init;} = []; }
internal static class PocketWorkshopInstaller
{
    internal static WorkshopMod InstallDownloaded(string payload,string mods,string loader,string? expectedName,CancellationToken ct)
        => InstallEnabled(payload,mods,loader,expectedName,ct,"Downloaded");
    internal static WorkshopMod InstallImported(string payload,string mods,string loader,CancellationToken ct)
        => InstallEnabled(payload,mods,loader,null,ct,"Imported");
    private static WorkshopMod InstallEnabled(string payload,string mods,string loader,string? expectedName,CancellationToken ct,string operation) {
        var mod=Install(payload,mods,loader,expectedName,ct);
        try{new PocketModSelection().SetEnabled(mods,mod.Name+".tmod",true);}
        catch(Exception error) when(error is IOException or InvalidDataException){throw new IOException($"{operation} {mod.Name}, but it could not be enabled: {error.Message}",error);}
        return mod;
    }
    const long Limit=1024L*1024*1024;
    internal static WorkshopMod Read(string file,bool verifyHash=true,bool metadata=false)
    {
        using var input=File.OpenRead(file);using var r=new BinaryReader(input,Encoding.UTF8);
        string Text(){int size=r.Read7BitEncodedInt();if(size<0||size>1024*1024||size>input.Length-input.Position)throw new InvalidDataException("Invalid TMOD string.");var b=r.ReadBytes(size);return new UTF8Encoding(false,true).GetString(b);}
        if(!r.ReadBytes(4).AsSpan().SequenceEqual("TMOD"u8))throw new InvalidDataException("Downloaded file is not a TMOD package.");
        var loader=Text();var hash=r.ReadBytes(20);if(r.ReadBytes(256).Length!=256)throw new InvalidDataException("Incomplete TMOD header.");
        int length=r.ReadInt32();long start=input.Position;
        if(length<0||length!=input.Length-start||input.Length>Limit)throw new InvalidDataException("TMOD length does not match its header.");
        var name=Text();var version=Text();
        if(!Regex.IsMatch(name,@"\A[\p{L}\p{Nl}_][\p{L}\p{Nl}\p{M}\p{Nd}\p{Pc}]{0,127}\z")||!System.Version.TryParse(version,out _)||!System.Version.TryParse(loader,out _))throw new InvalidDataException("Invalid TMOD identity/version.");
        int count=r.ReadInt32();if(count<1||count>100000)throw new InvalidDataException("Invalid TMOD file table.");
        long packed=0;bool info=false;long infoOffset=0;int infoSize=0,infoPacked=0;var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<count;i++) {
            var path=WorkshopService.WorkshopArchivePath(Text());int size=r.ReadInt32(),compressed=r.ReadInt32();
            if(size<0||compressed<0||!paths.Add(path))throw new InvalidDataException("Invalid TMOD entry.");
            packed=checked(packed+compressed);if(packed>length)throw new InvalidDataException("Invalid TMOD entry lengths.");if(path=="Info"){if(info)throw new InvalidDataException("Duplicate TMOD Info entry.");info=true;infoOffset=packed-compressed;infoSize=size;infoPacked=compressed;}
        }
        if(!info||input.Position+packed!=input.Length)throw new InvalidDataException("Incomplete TMOD payload.");
        long dataStart=input.Position;
        input.Position=start;
        if(verifyHash&&!CryptographicOperations.FixedTimeEquals(hash,SHA1.HashData(input)))throw new InvalidDataException("TMOD SHA-1 integrity check failed.");
        var result=new WorkshopMod(name,version,loader);
        if(!metadata)return result;
        if(infoSize>1024*1024||infoPacked>1024*1024)throw new InvalidDataException("TMOD metadata exceeds 1 MB.");
        input.Position=dataStart+infoOffset;byte[] bytes=r.ReadBytes(infoPacked);
        if(bytes.Length!=infoPacked)throw new InvalidDataException("Incomplete TMOD metadata.");
        if(infoPacked!=infoSize) {
            using var compressedInfo=new MemoryStream(bytes);using var inflater=new DeflateStream(compressedInfo,CompressionMode.Decompress);using var decoded=new MemoryStream();
            var buffer=new byte[8192];int readCount;while((readCount=inflater.Read(buffer))>0){if(decoded.Length+readCount>infoSize)throw new InvalidDataException("TMOD metadata expands beyond its declared size.");decoded.Write(buffer,0,readCount);}bytes=decoded.ToArray();
        }
        if(bytes.Length!=infoSize)throw new InvalidDataException("TMOD metadata length mismatch.");
        using var infoStream=new MemoryStream(bytes);using var reader=new BinaryReader(infoStream,Encoding.UTF8);
        string InfoText(){int size=reader.Read7BitEncodedInt();if(size<0||size>infoStream.Length-infoStream.Position)throw new InvalidDataException("Invalid TMOD metadata string.");return new UTF8Encoding(false,true).GetString(reader.ReadBytes(size));}
        var deps=new List<string>();string title=name;
        while(true) {
            string tag=InfoText();if(tag.Length==0)break;
            switch(tag) {
                case "displayName":title=InfoText();break;
                case "author":case "description":case "version":case "homepage":case "eacPath":case "buildVersion":case "modSource":InfoText();break;
                case "side":reader.ReadByte();break;
                case "dllReferences":case "modReferences":case "weakReferences":case "sortBefore":case "sortAfter":
                    int entries=0;string entry;while((entry=InfoText()).Length>0){if(++entries>4096)throw new InvalidDataException("TMOD reference list exceeds its limit.");if(tag=="modReferences")deps.Add(entry);}break;
                case "noCompile":case "!playableOnPreview":case "translationMod":case "!hideCode":case "!hideResources":case "includeSource":case "includePDB":break;
                default:throw new InvalidDataException("Unsupported TMOD metadata field: "+tag);
            }
        }
        return result with {Title=title,Dependencies=deps.ToArray()};
    }
    internal static bool Compatible(string candidate,string active)
    {
        if(!Version.TryParse(candidate,out var c)||!Version.TryParse(active,out var a))return false;
        // Android WorkshopContentInstaller.sameLoaderBranch: separate Terraria
        // 1.3, 1.4.3 and 1.4.4 streams, allowing older loader builds.
        static int Stream(Version v)=>v<new Version(0,12)?1:v<new Version(2022,10)?2:v<new Version(2023,3,85)?0:3;
        return Stream(a)!=0&&Stream(c)==Stream(a)&&c<=a;
    }
    internal static WorkshopMod Install(string payload,string mods,string loader,string? expectedName,CancellationToken ct)
    {
        string stage=Path.Combine(Path.GetDirectoryName(payload)!,"unpacked");
        var candidates=new List<(WorkshopMod Mod,string File)>();
        using(var f=File.OpenRead(payload)) {
            if(f.ReadByte()==0x50&&f.ReadByte()==0x4b) {
                Directory.CreateDirectory(stage);using var zip=ZipFile.OpenRead(payload);
                if(zip.Entries.Count>20000)throw new InvalidDataException("Workshop archive has too many entries.");
                long total=0;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in zip.Entries) {
                    ct.ThrowIfCancellationRequested();var raw=entry.FullName.Replace('\\','/');bool directory=raw.EndsWith('/');var path=WorkshopService.WorkshopArchivePath(directory?raw[..^1]:raw);
                    if(!seen.Add(path)||(entry.ExternalAttributes>>16&0xF000)==0xA000)throw new InvalidDataException("Workshop archive has duplicate paths or links.");
                    if(entry.Length<0||entry.Length>Limit-total)throw new InvalidDataException("Workshop archive exceeds 1 GB.");total+=entry.Length;
                    if(directory||!path.EndsWith(".tmod",StringComparison.OrdinalIgnoreCase))continue;
                    // Extract only TMODs under generated filenames, never archive-controlled paths.
                    string target=Path.Combine(stage,Guid.NewGuid().ToString("N")+".tmod");
                    using(var input=entry.Open())using(var output=File.Create(target)) {
                        var buffer=new byte[65536];long written=0;int count;
                        while((count=input.Read(buffer))>0){ct.ThrowIfCancellationRequested();written+=count;if(written>entry.Length)throw new InvalidDataException("Invalid archive length.");output.Write(buffer,0,count);}
                        if(written!=entry.Length)throw new InvalidDataException("Incomplete archive entry.");
                    }
                    candidates.Add((Read(target),target));
                }
            } else candidates.Add((Read(payload),payload));
        }
        if(candidates.Count==0||candidates.Select(c=>c.Mod.Name).Distinct().Count()!=1)throw new InvalidDataException("Workshop item must contain one mod, possibly in multiple loader versions.");
        var selected=candidates.Where(c=>Compatible(c.Mod.Loader,loader)).OrderByDescending(c=>Version.Parse(c.Mod.Loader)).ThenByDescending(c=>Version.Parse(c.Mod.Version)).FirstOrDefault();
        if(selected.Mod==null)throw new InvalidDataException($"No compatible mod package for tModLoader {loader}. Available: {string.Join(", ",candidates.Select(c=>c.Mod.Loader).Distinct())}. The launcher is installing into the selected runtime shown above, not the version filter. Select an installed tModLoader version at least as new as the package, or import an older mod release for this runtime.");
        if(expectedName!=null&&selected.Mod.Name!=expectedName)throw new InvalidDataException("Downloaded mod identity does not match Workshop metadata.");
        if(new[]{"MobileJoystick","PocketUIBridge"}.Contains(selected.Mod.Name,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("This mod is supplied by the launcher and cannot be replaced here.");
        Directory.CreateDirectory(mods);if(new DirectoryInfo(mods).LinkTarget!=null)throw new IOException("Mods directory cannot be a symbolic link.");
        string targetFile=Path.Combine(mods,selected.Mod.Name+".tmod"),incoming=Path.Combine(mods,".workshop-"+Guid.NewGuid().ToString("N"));
        if(File.Exists(targetFile)&&new FileInfo(targetFile).LinkTarget!=null)throw new IOException("Mod target cannot be a symbolic link.");
        try{File.Copy(selected.File,incoming);ct.ThrowIfCancellationRequested();File.Move(incoming,targetFile,true);}finally{File.Delete(incoming);}
        return selected.Mod;
    }
}
