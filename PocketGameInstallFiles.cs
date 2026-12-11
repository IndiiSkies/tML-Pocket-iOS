using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace RotatingArtLauncher.Stores;
internal static class GameInstallFiles
{
    internal static string SafePath(string root,string relative) {
        relative=relative.Replace('\\','/');if(relative.Length==0||relative.StartsWith('/')||relative.Split('/').Any(p=>p.Length==0||p is "." or ".."||p.Contains(':')||p.Contains('\0')))throw new IOException("Unsafe installation path.");
        var result=Path.GetFullPath(Path.Combine(root,relative));if(!result.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.Ordinal))throw new IOException("Installation path escapes its folder.");return result;
    }
    internal static string Id(string value)=>Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)))[..20];
    internal static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();}
    internal static async Task Extract(string archive,string directory,CancellationToken ct) {
        using var zip=ZipFile.OpenRead(archive);if(zip.Entries.Count>100000)throw new IOException("Archive contains too many entries.");
        long total=0;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in zip.Entries) {
            ct.ThrowIfCancellationRequested();var name=entry.FullName.Replace('\\','/');bool dir=name.EndsWith('/');if(dir)name=name[..^1];
            var target=SafePath(directory,name);int mode=(entry.ExternalAttributes>>16)&0xF000;
            if(!seen.Add(name)||mode is not (0 or 0x8000 or 0x4000))throw new IOException("Archive has duplicate paths, symbolic links or special files.");
            if(entry.Length<0||entry.Length>8L*1024*1024*1024-total)throw new IOException("Archive exceeds 8 GB.");total+=entry.Length;
            if(dir){Directory.CreateDirectory(target);continue;}Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input=entry.Open();using var output=File.Create(target);var buffer=new byte[65536];long copied=0;int count;
            while((count=await input.ReadAsync(buffer,ct))>0){copied+=count;if(copied>entry.Length)throw new IOException("Archive entry exceeds its declared size.");await output.WriteAsync(buffer.AsMemory(0,count),ct);}if(copied!=entry.Length)throw new IOException("Incomplete ZIP entry.");
        }
    }
    internal static async Task Copy(string source,string target,CancellationToken ct) {
        if(new DirectoryInfo(source).LinkTarget!=null)throw new IOException("Installation folders cannot be symbolic links.");Directory.CreateDirectory(target);
        var existing=Directory.EnumerateFileSystemEntries(target).ToDictionary(Path.GetFileName,p=>p,StringComparer.OrdinalIgnoreCase);
        foreach(var path in Directory.EnumerateFileSystemEntries(source)) {
            ct.ThrowIfCancellationRequested();if(new FileInfo(path).LinkTarget!=null)throw new IOException("Installation contains a symbolic link.");
            string name=Path.GetFileName(path);var destination=Path.Combine(target,name);
            if(Directory.Exists(path))await Copy(path,existing.GetValueOrDefault(name)??destination,ct);
            else {
                // Apple filesystems can retain the first spelling of a path.
                // Remove an overlay using its actual directory entry spelling.
                if(existing.TryGetValue(name,out var prior))File.Delete(prior);
                using var input=File.OpenRead(path);using var output=File.Create(destination);await input.CopyToAsync(output,ct);
            }
            existing[name]=destination;
        }
    }

    internal static void Commit(string staging,string target) {
        var backup=Path.Combine(Path.GetDirectoryName(target)!,".previous-"+Path.GetFileName(target)+"-"+Guid.NewGuid().ToString("N"));bool existed=Directory.Exists(target);
        if(existed&&new DirectoryInfo(target).LinkTarget!=null)throw new IOException("Installation target cannot be a symbolic link.");
        if(existed)Directory.Move(target,backup);
        try{Directory.Move(staging,target);}catch{if(existed)Directory.Move(backup,target);throw;}
        // Keep the prior installation recoverable; only this app's explicit
        // future cleanup action may remove it.
    }
    internal static string Version(string path) {
        using var file=File.OpenRead(path);using var pe=new System.Reflection.PortableExecutable.PEReader(file);
        return System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe).GetAssemblyDefinition().Version.ToString();
    }
}
