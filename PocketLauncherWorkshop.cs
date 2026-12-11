using System.Text.Json;
using System.Text.Json.Nodes;
using RotatingArtLauncher.Workshop;
namespace RotatingArtLauncher;

internal sealed partial class PocketLauncherViewController
{
    private JsonObject workshop=new(){["items"]=new JsonArray(),["total"]=0,["loading"]=false,["downloading"]=false,["message"]="",["error"]=""};
    private CancellationTokenSource? workshopQuery,workshopDownload;
    private int workshopGeneration;
    private string WorkshopLoader => selected is null||!TModLoaderCompatibility.IsPrepared(selected.AssemblyPath)?"":PocketBridgePackages.LoaderVersion(selected.AssemblyPath);
    private void ResetWorkshop()
    {
        workshopGeneration++;workshopQuery?.Cancel();workshopDownload?.Cancel();
        workshop=new(){["items"]=new JsonArray(),["total"]=0,["loading"]=false,["downloading"]=false,["message"]="",["error"]=""};
    }
    private static string WorkshopError(Exception error) {
        try { File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"workshop-diagnostics.log"),DateTime.UtcNow.ToString("O")+"\n"+error+"\n"); } catch(IOException) { }
        return error is OperationCanceledException?"Request cancelled or Steam connection lost. Retry when online.":error.Message;
    }
    private async void QueryWorkshop(string json,string? id=null)
    {
        workshopQuery?.Cancel();var request=new CancellationTokenSource(TimeSpan.FromSeconds(90));workshopQuery=request;
        int generation=++workshopGeneration;workshop["loading"]=true;workshop["error"]="";
        bool append=false;Publish();
        try {
            var options=JsonNode.Parse(json) as JsonObject??new JsonObject();int page=options["page"]?.GetValue<int>()??1;append=page>1;
            if(id==null&&!append){workshop["items"]=new JsonArray();workshop["total"]=0;workshop["page"]=0;Publish();}
            bool mirror=id?.StartsWith(PocketLegacyMirror.Prefix,StringComparison.Ordinal)??(options["source"]?.GetValue<string>()??(selected!=null&&TModLoaderCompatibility.IsLegacy(selected.AssemblyPath)?"sgkoi":"steam"))=="sgkoi";
            if(!mirror&&id!=null&&!ulong.TryParse(id,out _))throw new IOException("Invalid Workshop item ID.");
            var result=mirror
                ? id!=null?await PocketLegacyMirror.DetailsAsync(id,request.Token):await PocketLegacyMirror.QueryAsync(options["search"]?.GetValue<string>()??"",options["sort"]?.GetValue<string>()??"popular",page,options["side"]?.GetValue<string>()??"",request.Token)
                : await PocketWorkshopConnection.Run((client,ct)=>id!=null?
                    WorkshopService.DetailsAsync(client,1281930,ulong.Parse(id),ct):
                    WorkshopService.QueryAsync(client,new WorkshopQuery(1281930,options["sort"]?.GetValue<string>()??"popular",(uint)page,21,
                        options["search"]?.GetValue<string>(),options["category"]?.GetValue<string>(),options["version"]?.GetValue<string>(),options["language"]?.GetValue<string>(),(uint)(options["days"]?.GetValue<int>()??90)),ct),request.Token);
            if(generation!=workshopGeneration)return;
            if(id!=null)workshop["detail"]=result;
            else {
                if(append) {var entries=workshop["items"]!.AsArray();var existing=entries.Select(i=>i!["id"]!.GetValue<string>()).ToHashSet();foreach(var item in result["items"]!.AsArray())if(existing.Add(item!["id"]!.GetValue<string>()))entries.Add(item.DeepClone());}
                else workshop["items"]=result["items"]!.DeepClone();
                workshop["items"]=new JsonArray(PocketWorkshopTitleSearch.Rank(workshop["items"]!.AsArray(),options["search"]?.GetValue<string>()??"",item=>item!["title"]!.GetValue<string>()).Select(n=>n!.DeepClone()).ToArray());
                workshop["total"]=result["total"]!.DeepClone();workshop["page"]=page;
            }
        }catch(Exception ex){if(generation==workshopGeneration)workshop["error"]=WorkshopError(ex);}
        finally{if(generation==workshopGeneration){workshop["loading"]=false;Publish();}if(ReferenceEquals(workshopQuery,request))workshopQuery=null;request.Dispose();}
    }
    private static string? WorkshopTag(JsonObject detail,string name)=>detail["keyValues"]?.AsObject().FirstOrDefault(p=>p.Key.Equals(name,StringComparison.OrdinalIgnoreCase)).Value?.GetValue<string>();
    private async void DownloadWorkshop(string id,bool dependencies)
    {
        if(workshopDownload!=null||selected==null||!TModLoaderCompatibility.IsPrepared(selected.AssemblyPath))return;
        var game=selected;string loader="";
        var request=new CancellationTokenSource(TimeSpan.FromMinutes(20));workshopDownload=request;
        workshop["downloading"]=true;workshop["error"]="";workshop["message"]=id.StartsWith(PocketLegacyMirror.Prefix,StringComparison.Ordinal)?"Connecting to SGKoi archive…":"Connecting to Steam…";workshop["progress"]=-1;Publish();
        var cache=Path.Combine(Path.GetTempPath(),"pocket-workshop-"+Guid.NewGuid().ToString("N"));
        long lastProgress=0;
        var progress=new Progress<(string Text,int Percent)>(p=>{if(ReferenceEquals(workshopDownload,request)){
            long now=Environment.TickCount64;if(p.Percent!=100&&now-lastProgress<150)return;lastProgress=now;
            workshop["message"]=p.Text;workshop["progress"]=p.Percent;Publish();}});
        try {
            loader=WorkshopLoader;Directory.CreateDirectory(cache);
            if(id.StartsWith(PocketLegacyMirror.Prefix,StringComparison.Ordinal)) {
                var legacy=await PocketLegacyMirror.InstallTreeAsync(id,Path.Combine(TModLoaderCompatibility.SaveDirectory(game.AssemblyPath),"Mods"),loader,cache,dependencies,(text,percent)=>((IProgress<(string,int)>)progress).Report((text,percent)),request.Token);
                workshop["message"]="Installed "+string.Join(", ",legacy)+". Enable mods in the launcher's Installed tab.";workshop["progress"]=100;return;
            }
            if(!ulong.TryParse(id,out var itemId)||itemId==0)throw new IOException("Invalid Workshop item ID.");
            var installed=await PocketWorkshopConnection.Run(async(client,ct)=>{
                var completed=new List<string>();var seen=new HashSet<ulong>();
                async Task Install(ulong current,int depth) {
                    if(!seen.Add(current))return;if(seen.Count>100||depth>20)throw new IOException("Workshop dependency graph exceeds the supported limit.");
                    var detail=await WorkshopService.DetailsAsync(client,1281930,current,ct);
                    if(dependencies) {
                        foreach(var dep in detail["dependencyIds"]!.AsArray())await Install(ulong.Parse(dep!.GetValue<string>()),depth+1);
                        foreach(var raw in (WorkshopTag(detail,"modreferences")??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)) {
                            var name=raw.Split('@')[0];if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"\A[\p{L}\p{Nl}_][\p{L}\p{Nl}\p{M}\p{Nd}\p{Pc}]{0,127}\z"))throw new IOException("Invalid dependency name in Workshop metadata.");if(File.Exists(Path.Combine(TModLoaderCompatibility.SaveDirectory(game.AssemblyPath),"Mods",name+".tmod")))continue;
                            var found=await WorkshopService.FindModAsync(client,name,ct)??throw new IOException($"Required mod '{name}' was not found on Workshop. Import it manually.");await Install(found.publishedfileid,depth+1);
                        }
                    }
                    var payload=await WorkshopService.DownloadAsync(client,1281930,current,cache,(text,percent)=>((IProgress<(string,int)>)progress).Report((text,percent)),ct);
                    string file=payload["file"]!.GetValue<string>();
                    var mod=await Task.Run(()=>PocketWorkshopInstaller.Install(file,Path.Combine(TModLoaderCompatibility.SaveDirectory(game.AssemblyPath),"Mods"),loader,WorkshopTag(detail,"name"),ct),ct);
                    completed.Add(mod.Name+" v"+mod.Version);Directory.Delete(payload["directory"]!.GetValue<string>(),true);
                }
                await Install(itemId,0);return completed;
            },request.Token);
            workshop["message"]="Installed "+string.Join(", ",installed)+". Enable mods in the launcher's Installed tab.";workshop["progress"]=100;
        }catch(Exception ex){workshop["error"]=WorkshopError(ex);workshop["message"]="Download did not complete. Already installed dependencies remain available.";}
        finally{try{Directory.Delete(cache,true);}catch(IOException){}workshop["downloading"]=false;workshopDownload=null;request.Dispose();Publish();}
    }
}
