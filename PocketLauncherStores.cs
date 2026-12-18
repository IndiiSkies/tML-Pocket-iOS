using System.Text.Json.Nodes;
using RotatingArtLauncher.Stores;
namespace RotatingArtLauncher;
internal sealed partial class PocketLauncherViewController
{
    readonly SteamSession steamStore=new();
    readonly JsonObject store=new(){["branches"]=new JsonArray(),["releases"]=new JsonArray(),["installed"]=new JsonArray(),["working"]=false,["loading"]=false,["message"]="",["error"]="",["progress"]=-1,["releasePage"]=1};
    readonly Dictionary<string,TmlRelease> releases=new(StringComparer.Ordinal);
    Foundation.NSObject? storeForegroundObserver;
    CancellationTokenSource? storeTransfer;bool rememberSteam;string savedSteamToken="";
    PocketInstallRepository Repository=>new(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Foundation.NSBundle.MainBundle.BundlePath);
    void InitStores() {storeForegroundObserver=Foundation.NSNotificationCenter.DefaultCenter.AddObserver(UIKit.UIApplication.WillEnterForegroundNotification,_=>{steamStore.Resume();Publish();});try{var credentials=PocketSteamCredentials.Read();if(credentials!=null){rememberSteam=true;steamStore.Begin(credentials);}}catch(Exception e){store["error"]=e.Message;}}
    string StoreSnapshot() {
        var status=steamStore.Snapshot();store["steam"]=status;store["installed"]=Repository.List();
        if(rememberSteam&&status["phase"]?.GetValue<string>()=="ready") {
            var credentials=steamStore.Snapshot(true)["credentials"]?.AsObject();var token=credentials?["refreshToken"]?.GetValue<string>()??"";
            if(credentials!=null&&token!=savedSteamToken){try{PocketSteamCredentials.Write(credentials);savedSteamToken=token;}catch(Exception e){store["error"]=e.Message;}}
        }
        return store.ToJsonString();
    }
    void HandleStore(string type,string id,string value) {
        switch(type) {
            case "storeLogin":
                var args=JsonNode.Parse(value)!.AsObject();rememberSteam=args["remember"]?.GetValue<bool>()??false;
                savedSteamToken="";if(!rememberSteam)PocketSteamCredentials.Delete();steamStore.Begin(args);Publish();break;
            case "storeGuard":steamStore.SubmitCode(value);Publish();break;
            case "storeReconnect":steamStore.Reconnect();Publish();break;
            case "storeLogout":if(storeTransfer!=null)throw new IOException("Cancel the active download before signing out.");steamStore.Logout();PocketSteamCredentials.Delete();savedSteamToken="";store["branches"]=new JsonArray();Publish();break;
            case "storeCancel":storeTransfer?.Cancel();break;
            case "storeBranches":_ = StoreCatalog(async ct=>store["branches"]=await steamStore.VersionsAsync(ct));break;
            case "storeReleases":_ = StoreCatalog(async ct=>{
                int page=int.TryParse(id,out var p)?p:1;var rows=await PocketTmlReleases.List(page,ct);var array=new JsonArray();
                if(page==1)foreach(var tag in new[]{"v2026.03.3.0","v0.11.8.11"}){var pinned=await PocketTmlReleases.Get(tag,ct);releases[pinned.Id]=pinned;array.Add((JsonNode)ReleaseRow(pinned));}
                foreach(var release in rows){releases[release.Id]=release;if(!array.OfType<JsonObject>().Any(r=>r["id"]!.GetValue<string>()==release.Id))array.Add((JsonNode)ReleaseRow(release));}store["releases"]=array;store["releasePage"]=page;store["moreReleases"]=rows.Length>0;
            });break;
            case "storeInstallSteam":_ = StoreJob(async(ct,progress)=>{
                var branches=await steamStore.VersionsAsync(ct);var branch=branches.OfType<JsonObject>().SingleOrDefault(b=>b["id"]!.GetValue<string>()==id)??throw new IOException("The selected Steam branch is no longer available. Refresh versions.");
                var manifests=branch["depots"]!.AsArray().OfType<JsonObject>().ToDictionary(d=>d["id"]!.GetValue<uint>(),d=>ulong.Parse(d["manifest"]!.GetValue<string>()));
                if(!string.IsNullOrWhiteSpace(value))throw new IOException("Select a Terraria version from the Steam list.");
                var temp=Path.Combine(Path.GetTempPath(),"pocket-steam-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
                try{var archive=await steamStore.DownloadAsync(temp,progress,ct,null,id,manifests);await Repository.InstallTerraria(archive,id,branch["build"]!.GetValue<string>()+"-"+GameInstallFiles.Id(string.Join(',',manifests.OrderBy(p=>p.Key))),progress,ct);}finally{Directory.Delete(temp,true);}
            });break;
            case "storeInstallTml":_ = StoreJob(async(ct,progress)=>{
                var release=await PocketTmlReleases.Get(id,ct);
                var terraria = Path.Combine(Repository.Games, "Terraria");
                if (release.Version.StartsWith("0.", StringComparison.Ordinal))
                    TModLoaderCompatibility.RequireLegacyContent(terraria);
                else
                    TModLoaderCompatibility.RequireModernContent(terraria);
                string archive=Path.Combine(Path.GetTempPath(),"pocket-release-"+Guid.NewGuid().ToString("N")+".zip");
                try{await PocketTmlReleases.Download(release,archive,progress,ct);await Repository.InstallTml(archive,release,progress,ct);}finally{File.Delete(archive);}
            });break;
            case "storeUninstall":_ = StoreJob((ct,progress)=>Repository.Uninstall(id,progress,ct));break;
            case "storeActivate":_ = StoreJob((ct,progress)=>Repository.Activate(id,progress,ct),id);break;
        }
    }
    static JsonObject ReleaseRow(TmlRelease r)=>new(){["id"]=r.Id,["name"]=r.Name,["version"]=r.Version,["preview"]=r.Preview,["size"]=r.Size,["supported"]=r.Supported,["terrariaVersion"]=r.TerrariaVersion};
    async Task StoreCatalog(Func<CancellationToken,Task> action) {
        if(store["loading"]!.GetValue<bool>())return;store["loading"]=true;store["error"]="";Publish();
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try{await action(timeout.Token);}catch(Exception e){store["error"]=e.Message;}finally{store["loading"]=false;Publish();}
    }
    async Task StoreJob(Func<CancellationToken,Action<string,int>,Task> action,string? selectId=null) {
        if(storeTransfer!=null){store["error"]="Another game installation is active.";Publish();return;}
        var transfer=new CancellationTokenSource(TimeSpan.FromHours(2));storeTransfer=transfer;store["working"]=true;store["error"]="";store["message"]="Preparing download…";store["progress"]=-1;Publish();
        long lastProgress=0;
        var progress=new Progress<(string,int)>(p=>{if(Environment.TickCount64-lastProgress<250&&p.Item2!=100)return;lastProgress=Environment.TickCount64;store["message"]=p.Item1;store["progress"]=p.Item2;Publish();});
        try{await Task.Run(()=>action(transfer.Token,(text,percent)=>((IProgress<(string,int)>)progress).Report((text,percent))));Reload();
            if(selectId!=null) {
                var active=games.FirstOrDefault(game=> {var file=Path.Combine(Path.GetDirectoryName(game.AssemblyPath)!,".pocket-install.json");return File.Exists(file)&&JsonNode.Parse(File.ReadAllText(file))?["id"]?.GetValue<string>()==selectId;});
                if(active!=null){selected=active;Foundation.NSUserDefaults.StandardUserDefaults.SetString(active.AssemblyPath,"PocketLauncher.selectedGame");}
            }}
        catch(Exception e){Console.Error.WriteLine("Game installation failed: "+e);store["error"]=e is OperationCanceledException?"Installation cancelled. Existing installations and saves were preserved.":e.Message;}
        finally{storeTransfer=null;transfer.Dispose();store["working"]=false;Publish();}
    }
}
