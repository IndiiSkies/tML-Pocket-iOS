using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;
namespace RotatingArtLauncher.Workshop;

internal sealed record InstalledMod(string File,string Name,string Title,long Bytes,string Version,string Loader,bool Enabled,bool Locked,string? Error,string[] Dependencies);
internal sealed record ModSelectionState(InstalledMod[] Mods,string? Error);

// Reference ModRepository selection semantics, using TMOD internal names rather
// than filenames. It never loads a mod assembly or starts a game.
internal sealed class PocketModSelection
{
    readonly Dictionary<string,(long Size,long Stamp,WorkshopMod Metadata)> cache=new();
    internal static bool Protected(string name)=>new[]{"PocketUIBridge","MobileJoystick"}.Contains(name,StringComparer.OrdinalIgnoreCase);
    static void Safe(string path) {if(File.Exists(path)&&new FileInfo(path).LinkTarget!=null||Directory.Exists(path)&&new DirectoryInfo(path).LinkTarget!=null)throw new IOException("Mod configuration cannot use symbolic links.");}
    internal static HashSet<string> Enabled(string root) {
        string file=Path.Combine(root,"enabled.json");Safe(file);if(!File.Exists(file))return new(StringComparer.Ordinal);
        if(new FileInfo(file).Length>1024*1024)throw new InvalidDataException("enabled.json exceeds 1 MB.");
        try {
            var values=JsonNode.Parse(File.ReadAllText(file)) as JsonArray??throw new InvalidDataException("enabled.json must contain an array of mod names.");
            if(values.Count>4096)throw new InvalidDataException("enabled.json contains too many entries.");
            return values.Select(v=>v?.GetValue<string>()??throw new InvalidDataException("enabled.json contains a null entry.")).ToHashSet(StringComparer.Ordinal);
        }catch(Exception e) when(e is System.Text.Json.JsonException or InvalidOperationException){throw new InvalidDataException("Could not read enabled.json. Its contents were preserved. "+e.Message,e);}
    }
    internal ModSelectionState List(string root,bool refresh=false) {
        try {
            Safe(root);if(!Directory.Exists(root))return new([],null);
            HashSet<string> enabled;string? error=null;try{enabled=Enabled(root);}catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException){enabled=[];error=e.Message;}
            var mods=new List<InstalledMod>();
            foreach(string file in Directory.EnumerateFiles(root).Where(p=>Path.GetExtension(p).Equals(".tmod",StringComparison.OrdinalIgnoreCase)).OrderBy(Path.GetFileName,StringComparer.OrdinalIgnoreCase)) {
                var f=new FileInfo(file);
                try {
                    Safe(file);WorkshopMod meta;
                    if(!refresh&&cache.TryGetValue(file,out var old)&&old.Size==f.Length&&old.Stamp==f.LastWriteTimeUtc.Ticks)meta=old.Metadata;
                    else {meta=PocketWorkshopInstaller.Read(file,verifyHash:false,metadata:true);cache[file]=(f.Length,f.LastWriteTimeUtc.Ticks,meta);}
                    mods.Add(new(f.Name,meta.Name,meta.Title,f.Length,meta.Version,meta.Loader,enabled.Contains(meta.Name)||Protected(meta.Name),Protected(meta.Name),null,meta.Dependencies));
                }catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException){cache.Remove(file);mods.Add(new(f.Name,Path.GetFileNameWithoutExtension(f.Name),f.Name,f.Length,"","",false,false,e.Message,[]));}
            }
            var duplicates=mods.Where(m=>m.Error==null).GroupBy(m=>m.Name).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
            return new(mods.Select(m=>duplicates.Contains(m.Name)?m with {Error="Multiple files declare this mod name. Keep one copy before changing its selection."}:m).ToArray(),error);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException){return new([],e.Message);}
    }
    internal string[] SetEnabled(string root,string file,bool value) {
        var state=List(root,refresh:true);if(state.Error!=null)throw new IOException(state.Error);
        var target=state.Mods.SingleOrDefault(m=>m.File==file)??throw new IOException("That installed mod is no longer available.");
        if(target.Error!=null)throw new IOException(target.Error);if(target.Locked)throw new IOException("This launcher patch must remain enabled.");
        var mods=state.Mods.Where(m=>m.Error==null).ToDictionary(m=>m.Name);
        var previous=Enabled(root);var next=new HashSet<string>(previous,StringComparer.Ordinal);
        foreach(var m in mods.Values.Where(m=>m.Locked))next.Add(m.Name);
        static (string Name,Version? Minimum) Reference(string text) {
            var parts=text.Split('@',StringSplitOptions.TrimEntries);if(parts.Length>2||parts[0].Length==0)throw new InvalidDataException("Invalid mod dependency: "+text);
            Version? minimum=null;if(parts.Length==2&&!Version.TryParse(parts[1],out minimum))throw new InvalidDataException("Invalid dependency version: "+text);return(parts[0],minimum);
        }
        if(value) {
            var visiting=new HashSet<string>();var validated=new HashSet<string>();
            void Enable(string name) {
                if(validated.Contains(name))return;if(!visiting.Add(name))throw new IOException("Circular mod dependency: "+name);
                if(!mods.TryGetValue(name,out var mod))throw new IOException("Missing or unreadable required mod: "+name+". Download it before enabling this mod.");
                foreach(var raw in mod.Dependencies) {
                    var dep=Reference(raw);if(!mods.TryGetValue(dep.Name,out var local))throw new IOException($"{mod.Title} requires {raw}. Download that dependency first.");
                    if(dep.Minimum!=null&&Version.Parse(local.Version)<dep.Minimum)throw new IOException($"{mod.Title} requires {raw}; installed version is {local.Version}.");Enable(dep.Name);
                }
                visiting.Remove(name);validated.Add(name);next.Add(name);
            }
            Enable(target.Name);
        } else {
            var removed=new HashSet<string>{target.Name};bool changed;
            do {changed=false;foreach(var mod in mods.Values.Where(m=>next.Contains(m.Name)))if(mod.Dependencies.Any(r=>removed.Contains(Reference(r).Name)))changed|=removed.Add(mod.Name);}while(changed);
            if(removed.Any(n=>mods.TryGetValue(n,out var m)&&m.Locked))throw new IOException("This mod is required by a launcher patch and must remain enabled.");
            next.ExceptWith(removed);
        }
        string path=Path.Combine(root,"enabled.json");Safe(path);string expected=File.Exists(path)?File.ReadAllText(path):"";
        // Re-read after scanning, and preserve entries for mods not currently installed.
        if(!previous.SetEquals(Enabled(root)))throw new IOException("Mod selection changed while editing. Retry with the latest list.");
        string incoming=Path.Combine(root,".enabled-"+Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var output=new FileStream(incoming,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                using(var writer=new Utf8JsonWriter(output,new(){Indented=true})) {writer.WriteStartArray();foreach(var name in next.Order(StringComparer.Ordinal))writer.WriteStringValue(name);writer.WriteEndArray();writer.Flush();}
                output.Flush(true);
            }
            Safe(path);if((File.Exists(path)?File.ReadAllText(path):"")!=expected)throw new IOException("Mod selection changed while saving. Retry.");
            File.Move(incoming,path,true);
        }finally{File.Delete(incoming);}
        return previous.SymmetricDifference(next);
    }
}
internal static class ModSelectionSets {
    internal static string[] SymmetricDifference(this HashSet<string> first,HashSet<string> second) {var changed=new HashSet<string>(first);changed.SymmetricExceptWith(second);return changed.Order(StringComparer.Ordinal).ToArray();}
}
