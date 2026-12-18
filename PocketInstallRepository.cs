using System.Text.Json.Nodes;
namespace RotatingArtLauncher.Stores;
internal sealed class PocketInstallRepository(string documents,string bundle)
{
    internal string Root=>Path.Combine(documents,"Installations");
    internal string Games=>Path.Combine(documents,"Games");
    const string Metadata=".pocket-install.json";
    internal JsonArray List() {
        var result=new JsonArray();if(!Directory.Exists(Root))return result;
        foreach(var dir in Directory.EnumerateDirectories(Root).Where(d=>!Path.GetFileName(d).StartsWith('.'))) {
            var file=Path.Combine(dir,Metadata);if(!File.Exists(file)||new FileInfo(file).Length>65536)continue;
            var meta=JsonNode.Parse(File.ReadAllText(file))!.AsObject();string kind=meta["kind"]!.GetValue<string>();
            string activeFile=Path.Combine(Games,kind=="terraria"?"Terraria":"tModLoader",Metadata);bool active=false;
            if(File.Exists(activeFile)) {
                var selected=JsonNode.Parse(File.ReadAllText(activeFile));
                active=selected?["id"]?.GetValue<string>()==meta["id"]?.GetValue<string>()&&selected?["preparationId"]?.GetValue<string>()==meta["preparationId"]?.GetValue<string>();
            }
            meta["active"]=active;result.Add((JsonNode)meta);
        }return result;
    }
    internal async Task<string> InstallTerraria(string archive,string branch,string build,Action<string,int> progress,CancellationToken ct) {
        Directory.CreateDirectory(Root);string id=GameInstallFiles.Id("steam/"+branch+"/"+build),stage=Path.Combine(Root,".steam-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
        try {
            await GameInstallFiles.Extract(archive,stage,ct);
            string exe=Path.Combine(stage,"Terraria.exe");if(!File.Exists(exe)||!Directory.Exists(Path.Combine(stage,"Content/Images")))throw new IOException("Steam download is missing the Terraria executable or images.");
            // The download already checks the branch's published manifest IDs and file hashes.
            // Steam branch names and managed assembly versions can use different version numbers.
            string assemblyVersion = GameInstallFiles.Version(exe);
            string version = StoreFiles.ReadPackageVersion(stage) ?? assemblyVersion;
            bool ready=GameInstallFiles.Hash(exe).Equals("bb3bc934282f14c5fb53c1c97565784eaca29a6f97a692b984163a2cb5ab85ba",StringComparison.Ordinal);
            if(ready)PrepareFiles(stage,stage,new[]{"FNA.dll","LegacyTextureStreaming.dll"});
            var meta=new JsonObject{["id"]=id,["kind"]="terraria",["name"]="Terraria "+version,["version"]=version,["source"]="steam",["branch"]=branch,["build"]=build,["steamVerified"]=true,["ready"]=ready,["compatibility"]=ready?"iOS runtime adapter available":"Installed as Terraria content. Standalone iOS execution needs a matching runtime adapter."};
            await File.WriteAllTextAsync(Path.Combine(stage,Metadata),meta.ToJsonString(),ct);ct.ThrowIfCancellationRequested();GameInstallFiles.Commit(stage,Path.Combine(Root,id));progress("Terraria installed. Choose Use to activate this version.",100);return id;
        }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    internal async Task<string> InstallTml(string archive,TmlRelease release,Action<string,int> progress,CancellationToken ct) {
        Directory.CreateDirectory(Root);string id=GameInstallFiles.Id("github/"+release.Version),extract=Path.Combine(Root,".release-"+Guid.NewGuid().ToString("N")),stage=Path.Combine(Root,".tml-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(extract);
        try {
            await GameInstallFiles.Extract(archive,extract,ct);bool legacy=release.Version.StartsWith("0.",StringComparison.Ordinal);
            var candidate=Directory.EnumerateFiles(extract,legacy?"tModLoader.exe":"tModLoader.dll",SearchOption.AllDirectories).Where(p=>!legacy||p.Contains("MacOS",StringComparison.Ordinal)||Path.GetDirectoryName(p)==extract).ToArray();
            if(candidate.Length!=1)throw new IOException("Release must contain one matching macOS/managed tModLoader executable.");
            string contentRoot=Path.GetDirectoryName(candidate[0])!;
            if(legacy&&PortableTmlPreparation.LegacyVersion(candidate[0])!=release.Version)throw new IOException("Release tag does not match the legacy tModLoader version.");
            if(legacy&&GameInstallFiles.Version(candidate[0])!="1.3.5.3")throw new IOException("Legacy release does not contain the expected Terraria engine.");
            if(!legacy&&PocketBridgePackages.LoaderVersion(candidate[0])!=release.Version)throw new IOException("Release tag does not match its tModLoader assembly version.");
            if(legacy) {
                var terraria=Path.Combine(Games,"Terraria");
                RotatingArtLauncher.TModLoaderCompatibility.RequireLegacyContent(terraria);
                Directory.CreateDirectory(stage);
                if(release.Version=="0.11.8.11")PrepareLegacyRuntime(candidate[0],stage);
                else {
                    string fna = Path.Combine(terraria, "FNA.dll");
                    if (!File.Exists(fna)) fna = Path.Combine(contentRoot, "FNA.dll");
                    if (!File.Exists(fna)) throw new IOException("This legacy tModLoader release is missing its macOS FNA.dll.");
                    try {
                        PortableTmlPreparation.PrepareLegacy(candidate[0],fna,stage,Path.Combine(bundle,"Assets/Installation/Portable"),text=>progress(text,90),ct);
                    } catch (InvalidOperationException error) {
                        throw new IOException($"The iOS adapter could not match tModLoader {release.Id}. " +
                            "Use v0.11.8.11 for the verified Terraria 1.3.5.3 runtime.", error);
                    }
                }
                await GameInstallFiles.Copy(Path.Combine(terraria,"Content"),Path.Combine(stage,"Content"),ct);
                if(Directory.Exists(Path.Combine(contentRoot,"Content")))await GameInstallFiles.Copy(Path.Combine(contentRoot,"Content"),Path.Combine(stage,"Content"),ct);
                if(release.Version!="0.11.8.11") {
                    PortableBridge.Prepare(PocketBridgePackages.Select(bundle,"0.11.8.11"),stage,release.Version,Path.Combine(stage,".pocket-PocketUIBridge.tmod"));
                    var hashes=new JsonObject();foreach(string name in new[]{"tModLoader.Legacy.exe","TerrariaHooks.dll","LegacyTextureStreaming.dll",".pocket-PocketUIBridge.tmod"})hashes[name]=GameInstallFiles.Hash(Path.Combine(stage,name));
                    await File.WriteAllTextAsync(Path.Combine(stage,".pocket-bridge-runtime.json"),new JsonObject{["loader"]=release.Version,["portableSchema"]=1,["files"]=hashes}.ToJsonString(),ct);
                }
                await File.WriteAllTextAsync(Path.Combine(stage,".ral-tmodloader"),"tModLoader-"+release.Version+(release.Version=="0.11.8.11"?"-ios-v1":"-ios-v2"),ct);
            } else {
                await GameInstallFiles.Copy(contentRoot,stage,ct);
                if(!legacy) {
                    var terraria=Path.Combine(Games,"Terraria");RotatingArtLauncher.TModLoaderCompatibility.RequireModernContent(terraria);
                    if(release.Version=="2026.3.3.0")PrepareFiles(stage,terraria,null);
                    else {
                        var prepared=stage+".prepared";
                        try {
                            string? preparedFna = null;
                            if (!File.Exists(Path.Combine(terraria, "FNA.dll"))) {
                                PrepareFiles(stage,terraria,new[]{"FNA.dll"});
                                preparedFna = Path.Combine(stage, "FNA.dll");
                            }
                            PortableTmlPreparation.Prepare(stage,terraria,prepared,Path.Combine(bundle,"Assets/Installation/Portable"),text=>progress(text,90),ct,preparedFna);
                            foreach(var file in Directory.EnumerateFiles(prepared))File.Copy(file,Path.Combine(stage,Path.GetFileName(file)),true);
                            string template=PocketBridgePackages.Select(bundle,GameInstallFiles.Version(Path.Combine(stage,"tModLoader.dll")).StartsWith("1.4.3.",StringComparison.Ordinal)?"2022.9.48.2":"2026.3.3.0");
                            PortableBridge.Prepare(template,stage,release.Version,Path.Combine(stage,".pocket-PocketUIBridge.tmod"));
                            var hashes=new JsonObject();foreach(string name in new[]{"tModLoader.dll","TerrariaHooks.dll","LegacyTextureStreaming.dll",".pocket-PocketUIBridge.tmod","log4net.dll"})hashes[name]=GameInstallFiles.Hash(Path.Combine(stage,name));
                            await File.WriteAllTextAsync(Path.Combine(stage,".pocket-bridge-runtime.json"),new JsonObject{["loader"]=release.Version,["portableSchema"]=1,["files"]=hashes,["managedHookSchema"]=1,["hooks"]=new JsonArray(File.ReadAllLines(Path.Combine(stage,"managed-hooks.txt")).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray())}.ToJsonString(),ct);
                            var steamworks=Directory.EnumerateFiles(Path.Combine(stage,"Libraries"),"Steamworks.NET.dll",SearchOption.AllDirectories).FirstOrDefault(p=>p.Replace('\\','/').Contains("/runtimes/osx/",StringComparison.Ordinal));
                            if(steamworks!=null)File.Copy(steamworks,Path.Combine(stage,"Steamworks.NET.dll"),true);
                        } finally {if(Directory.Exists(prepared))Directory.Delete(prepared,true);}
                    }
                    await File.WriteAllTextAsync(Path.Combine(stage,".ral-tmodloader"),release.Version=="2026.3.3.0"?"tModLoader-2026.03.3.0-ios-v1":"tModLoader-"+release.Version+"-ios-v2",ct);
                }
            }
            var meta=new JsonObject{["id"]=id,["kind"]="tml",["name"]="tModLoader "+release.Version,["version"]=release.Version,["source"]="github",["releaseTag"]=release.Id,["archiveSha256"]=GameInstallFiles.Hash(archive),["ready"]=true,["compatibility"]=release.Version=="0.11.8.11"?"Pinned iOS Legacy runtime and PocketUIBridge":"Automatically prepared iOS runtime and PocketUIBridge",["saveFolder"]="tModLoader-"+release.Version};
            meta["preparationId"]=Guid.NewGuid().ToString("N");
            await File.WriteAllTextAsync(Path.Combine(stage,Metadata),meta.ToJsonString(),ct);ct.ThrowIfCancellationRequested();GameInstallFiles.Commit(stage,Path.Combine(Root,id));progress("tModLoader installed. Choose Use to activate this version.",100);return id;
        }finally{if(Directory.Exists(extract))Directory.Delete(extract,true);if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    internal async Task Uninstall(string id,Action<string,int> progress,CancellationToken ct) {
        if(id.Length!=20||!id.All(Uri.IsHexDigit))throw new IOException("Invalid installed version identifier.");
        foreach(string parent in new[]{Root,Games})if(new DirectoryInfo(parent).LinkTarget!=null)throw new IOException("Installation folders cannot be symbolic links.");
        string source=Path.Combine(Root,id);
        if(new DirectoryInfo(source).LinkTarget!=null)throw new IOException("Installation folders cannot be symbolic links.");
        var meta=JsonNode.Parse(File.ReadAllText(Path.Combine(source,Metadata)))!.AsObject();
        string kind=meta["kind"]!.GetValue<string>();
        if(meta["id"]?.GetValue<string>()!=id||kind is not ("tml" or "terraria"))throw new IOException("Invalid installation metadata.");
        // Protect the selected version even when a newer preparation of the same
        // release has replaced its cached installation.
        string active=Path.Combine(Games,kind=="tml"?"tModLoader":"Terraria",Metadata);
        if(File.Exists(active)&&JsonNode.Parse(File.ReadAllText(active))?["id"]?.GetValue<string>()==id)throw new IOException("This version is active. Activate another version before uninstalling it.");
        progress("Uninstalling "+meta["name"]!.GetValue<string>()+"; preserving saves and mods…",-1);
        var targets=new List<string>{source};
        foreach(string parent in new[]{Root,Games}) {
            if(!Directory.Exists(parent))continue;
            foreach(string dir in Directory.EnumerateDirectories(parent,".previous-*")) {
                string record=Path.Combine(dir,Metadata);
                if(File.Exists(record)&&JsonNode.Parse(File.ReadAllText(record))?["id"]?.GetValue<string>()==id)targets.Add(dir);
            }
        }
        var preserved=new List<string>();
        void ValidateTree(string dir) {
            ct.ThrowIfCancellationRequested();
            if(new DirectoryInfo(dir).LinkTarget!=null)throw new IOException("Installation folders cannot be symbolic links.");
            foreach(string path in Directory.EnumerateFileSystemEntries(dir)) {
                if(new FileInfo(path).LinkTarget!=null)throw new IOException("Installation contains a symbolic link; nothing was uninstalled.");
                if(Directory.Exists(path))ValidateTree(path);
            }
        }
        foreach(string dir in targets)ValidateTree(dir);
        foreach(string parent in new[]{Path.Combine(documents,"PreservedGameData"),Path.Combine(documents,"PreservedGameData",id)})
            if(new DirectoryInfo(parent).LinkTarget!=null)throw new IOException("Preserved data folders cannot be symbolic links.");
        // Normal save/mod directories are outside these game installations and
        // are never touched. Preserve any manually placed data inside them too.
        foreach(string dir in targets) {
            string recovery=Path.Combine(documents,"PreservedGameData",id,Guid.NewGuid().ToString("N"));
            async Task Preserve(string folder,string relative) {
                foreach(string path in Directory.EnumerateFileSystemEntries(folder)) {
                    ct.ThrowIfCancellationRequested();string name=Path.GetFileName(path),rel=Path.Combine(relative,name);
                    bool dataFolder=Directory.Exists(path)&&new[]{"Mods","Players","Worlds","ModConfigs"}.Contains(name,StringComparer.OrdinalIgnoreCase);
                    bool saveFile=!Directory.Exists(path)&&(System.Text.RegularExpressions.Regex.IsMatch(name,@"\.(?:plr|wld|tplr|twld)(?:\.bak)*$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)||(name.EndsWith(".tmod",StringComparison.OrdinalIgnoreCase)&&!name.StartsWith(".pocket-",StringComparison.OrdinalIgnoreCase)));
                    if(dataFolder){await GameInstallFiles.Copy(path,Path.Combine(recovery,rel),ct);preserved.Add(recovery);}
                    else if(Directory.Exists(path))await Preserve(path,rel);
                    else if(saveFile){string target=Path.Combine(recovery,rel);Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(path,target);preserved.Add(recovery);}
                }
            }
            await Preserve(dir,"");
        }
        ct.ThrowIfCancellationRequested();
        foreach(string dir in targets)Directory.Delete(dir,true);
        progress("Uninstalled "+meta["name"]!.GetValue<string>()+". Saves and mods were preserved."+(preserved.Count>0?" Data found inside game folders was retained in Documents/PreservedGameData.":""),100);
    }
    internal async Task Activate(string id,Action<string,int> progress,CancellationToken ct) {
        if(id.Length!=20||!id.All(Uri.IsHexDigit))throw new IOException("Invalid installed version identifier.");
        string source=Path.Combine(Root,id);var meta=JsonNode.Parse(File.ReadAllText(Path.Combine(source,Metadata)))!.AsObject();string kind=meta["kind"]!.GetValue<string>();
        if(kind=="tml"&&meta["ready"]?.GetValue<bool>()!=true) {
            progress("Preparing the previously downloaded tML version…",-1);
            var release=await PocketTmlReleases.Get(meta["releaseTag"]!.GetValue<string>(),ct);
            string? originalArchiveHash=meta["archiveSha256"]?.GetValue<string>();
            string archive=Path.Combine(Path.GetTempPath(),"pocket-prepare-existing-"+Guid.NewGuid().ToString("N")+".zip");
            try {
                await Task.Run(()=>System.IO.Compression.ZipFile.CreateFromDirectory(source,archive),ct);ct.ThrowIfCancellationRequested();
                string preparedId=await InstallTml(archive,release,progress,ct);
                if(preparedId!=id)throw new IOException("Prepared version identity changed unexpectedly.");
                meta=JsonNode.Parse(File.ReadAllText(Path.Combine(source,Metadata)))!.AsObject();
                if(originalArchiveHash!=null){meta["migrationPackageSha256"]=meta["archiveSha256"]!.DeepClone();meta["archiveSha256"]=originalArchiveHash;await File.WriteAllTextAsync(Path.Combine(source,Metadata+".pending"),meta.ToJsonString());File.Move(Path.Combine(source,Metadata+".pending"),Path.Combine(source,Metadata),true);}
            } finally {File.Delete(archive);}
        }
        Directory.CreateDirectory(Games);string target=Path.Combine(Games,kind=="terraria"?"Terraria":"tModLoader"),stage=Path.Combine(Games,".activate-"+Guid.NewGuid().ToString("N"));
        try{progress("Activating "+meta["name"]!.GetValue<string>()+"…",-1);await GameInstallFiles.Copy(source,stage,ct);ct.ThrowIfCancellationRequested();GameInstallFiles.Commit(stage,target);progress("Version activated. Previous installation retained in its backup folder.",100);}finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    void PrepareLegacyRuntime(string source,string target) {
        string assets=Path.Combine(bundle,"Assets/Installation/0.11.8.11");
        var manifest=JsonNode.Parse(File.ReadAllBytes(Path.Combine(assets,"runtime.json")))!.AsObject();
        byte[] executable=File.ReadAllBytes(source);
        foreach(var entry in manifest["files"]!.AsArray().OfType<JsonObject>()) {
            byte[] old=entry["kind"]!.GetValue<string>()=="legacy"?executable:[];
            if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(old)).ToLowerInvariant()!=entry["source"]!.GetValue<string>())throw new IOException("Downloaded legacy runtime does not match the verified official release.");
            string patch=GameInstallFiles.SafePath(assets,entry["patch"]!.GetValue<string>());
            if(GameInstallFiles.Hash(patch)!=entry["patchSha256"]!.GetValue<string>())throw new IOException("Legacy preparation patch integrity failed.");
            byte[] output=PocketModernBridgeRuntime.Apply(old,patch,entry["length"]!.GetValue<int>());
            if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(output)).ToLowerInvariant()!=entry["target"]!.GetValue<string>())throw new IOException("Prepared XR runtime integrity failed.");
            File.WriteAllBytes(GameInstallFiles.SafePath(target,entry["file"]!.GetValue<string>()),output);
        }
    }
    void PrepareFiles(string root,string terraria,string[]? only) {
        string assets=Path.Combine(bundle,"Assets/Installation/2026.3.3.0");var manifest=JsonNode.Parse(File.ReadAllBytes(Path.Combine(assets,"runtime.json")))!.AsObject();
        foreach(var entry in manifest["files"]!.AsArray().OfType<JsonObject>()) {
            string name=entry["file"]!.GetValue<string>();if(only!=null&&!only.Contains(name))continue;
            string kind=entry["kind"]!.GetValue<string>(),relative=entry["path"]!.GetValue<string>();byte[] old=kind=="empty"?[]:File.ReadAllBytes(GameInstallFiles.SafePath(kind=="terraria"?terraria:root,relative));
            if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(old)).ToLowerInvariant()!=entry["source"]!.GetValue<string>())throw new IOException($"The {name} source is not supported by this iOS runtime adapter. Keep the downloaded version and select compatible Terraria resources.");
            var patch=GameInstallFiles.SafePath(assets,entry["patch"]!.GetValue<string>());if(GameInstallFiles.Hash(patch)!=entry["patchSha256"]!.GetValue<string>())throw new IOException("Runtime preparation patch integrity failed.");
            var output=PocketModernBridgeRuntime.Apply(old,patch,entry["length"]!.GetValue<int>());
            if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(output)).ToLowerInvariant()!=entry["target"]!.GetValue<string>())throw new IOException("Prepared runtime integrity check failed.");
            File.WriteAllBytes(GameInstallFiles.SafePath(root,name),output);
        }
        if(only==null) {
            var hashes=new JsonObject();foreach(string name in new[]{"tModLoader.dll","TerrariaHooks.dll","LegacyTextureStreaming.dll"})hashes[name]=GameInstallFiles.Hash(Path.Combine(root,name));
            File.WriteAllText(Path.Combine(root,".pocket-bridge-runtime.json"),new JsonObject{["loader"]="2026.3.3.0",["hooks"]=manifest["hooks"]!.DeepClone(),["files"]=hashes}.ToJsonString());
            var steamworks=Directory.EnumerateFiles(Path.Combine(root,"Libraries"),"Steamworks.NET.dll",SearchOption.AllDirectories).FirstOrDefault(p=>p.Replace('\\','/').Contains("/runtimes/osx/",StringComparison.Ordinal));
            if(steamworks!=null)File.Copy(steamworks,Path.Combine(root,"Steamworks.NET.dll"),true);
        }
    }
}
