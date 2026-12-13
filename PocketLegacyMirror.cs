using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace RotatingArtLauncher.Workshop;

// SGKoi's public T1 archive API, as used by /t1/app.js. All transfers remain
// HTTPS on this explicitly selected mirror; no mod-provided download URL is used.
internal static class PocketLegacyMirror
{
    internal const string Prefix="sgkoi:";
    const string Origin="https://mirror.sgkoi.dev";
    const long Limit=1024L*1024*1024;
    static readonly HttpClient http=new(new SocketsHttpHandler { AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(15),AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate }) {Timeout=TimeSpan.FromSeconds(30)};
    internal static string Name(string id) {
        string name=id.StartsWith(Prefix,StringComparison.Ordinal)?id[Prefix.Length..]:id;
        if(!Regex.IsMatch(name,@"\A[\p{L}\p{Nl}_][\p{L}\p{Nl}\p{M}\p{Nd}\p{Pc}]{0,127}\z"))throw new InvalidDataException("Invalid legacy mirror mod name.");return name;
    }
    internal static bool Allowed(Uri uri)=>uri.Scheme=="https"&&uri.IsDefaultPort&&uri.Host.Equals("mirror.sgkoi.dev",StringComparison.OrdinalIgnoreCase)&&uri.UserInfo.Length==0;
    static async Task<HttpResponseMessage> GetAsync(Uri uri,CancellationToken ct) {
        for(int i=0;i<6;i++) {
            if(!Allowed(uri))throw new IOException("The archive redirected to an unsupported download source.");
            var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode is >=300 and <400) {
                var location=response.Headers.Location;response.Dispose();if(location==null)throw new IOException("Archive redirect has no destination.");uri=new Uri(uri,location);continue;
            }
            if(!response.IsSuccessStatusCode){int status=(int)response.StatusCode;response.Dispose();throw new IOException($"SGKoi archive request failed: HTTP {status}. Retry or choose another source.");}
            return response;
        }
        throw new IOException("The archive exceeded the redirect limit.");
    }
    internal static JsonObject MapItem(JsonObject raw) {
        string name=Name(raw["name"]!.GetValue<string>());var refs=raw["mod_references"]?.AsArray()??new JsonArray();
        var deps=new JsonArray();foreach(var entry in refs){var dep=entry!.GetValue<string>().Split('@')[0];deps.Add(JsonValue.Create(Prefix+Name(dep)));}
        return new JsonObject {
            ["id"]=Prefix+name,["source"]="sgkoi",["title"]=raw["display_name"]?.GetValue<string>()??name,
            ["description"]=raw["descriptions"]?.GetValue<string>()??"No description was saved.",
            ["previewUrl"]=raw["has_icon"]?.GetValue<bool>()==true?Origin+"/t1/icon/"+Uri.EscapeDataString(name):"",
            ["subscriptions"]=raw["downloads"]?.DeepClone()??JsonValue.Create(0),["tags"]=new JsonArray(JsonValue.Create("Terraria 1.3"),JsonValue.Create(raw["side"]?.GetValue<string>()??"Both")),
            ["keyValues"]=new JsonObject { ["name"]=name,["version"]=raw["version"]?.GetValue<string>()??"",["modloaderversion"]=raw["modloader"]?.GetValue<string>()??"",["modreferences"]=string.Join(",",refs.Select(r=>r!.GetValue<string>())) },
            ["dependencyIds"]=deps,["available"]=raw["available"]?.DeepClone()??JsonValue.Create(false),
            ["modVersion"]=raw["version"]?.DeepClone(),["loaderVersion"]=raw["modloader"]?.DeepClone(),["fileSize"]=raw["file_size"]?.DeepClone()??JsonValue.Create(0)
        };
    }
    internal static async Task<JsonObject> QueryAsync(string search,string sort,int page,string side,CancellationToken ct) {
        if(search.Length>200||page<1||page>10000)throw new ArgumentException("Invalid archive search or page.");
        if(sort is not ("name" or "popular" or "updated"))throw new ArgumentException("Unsupported archive sort.");
        if(side is not ("" or "Both" or "Client" or "Server" or "NoSync"))throw new ArgumentException("Unsupported archive side filter.");
        var uri=new Uri(Origin+"/api/t1/mods?name="+Uri.EscapeDataString(search.Trim())+"&sort="+sort+"&side="+side+"&page="+(page-1));
        using var response=await GetAsync(uri,ct);const int maximum=8*1024*1024;
        if(response.Content.Headers.ContentLength>maximum)throw new InvalidDataException("Archive response exceeds 8 MB.");
        using var body=new MemoryStream();using(var input=await response.Content.ReadAsStreamAsync(ct)) {
            byte[] buffer=new byte[65536];int count;while((count=await input.ReadAsync(buffer,ct))>0){if(body.Length+count>maximum)throw new InvalidDataException("Archive response exceeds 8 MB.");body.Write(buffer,0,count);}
        }
        var raw=JsonNode.Parse(body.ToArray(),documentOptions:new(){MaxDepth=32})!.AsObject();var items=raw["items"]!.AsArray();
        if(items.Count>100)throw new InvalidDataException("Archive returned too many entries.");
        return new JsonObject { ["items"]=new JsonArray(items.Select(i=>(JsonNode)MapItem(i!.AsObject())).ToArray()),["total"]=raw["total"]!.DeepClone(),["page"]=raw["page"]!.GetValue<int>()+1,["pageCount"]=raw["page_count"]!.DeepClone() };
    }
    internal static async Task<JsonObject> DetailsAsync(string id,CancellationToken ct) {
        string name=Name(id);int page=1,pages=1;
        do {
            var result=await QueryAsync(name,"name",page,"",ct);pages=result["pageCount"]!.GetValue<int>();
            var found=result["items"]!.AsArray().FirstOrDefault(i=>i!["keyValues"]!["name"]!.GetValue<string>().Equals(name,StringComparison.OrdinalIgnoreCase));
            if(found!=null)return found.DeepClone().AsObject();
        }while(++page<=pages&&page<=20);
        throw new IOException($"Legacy mod '{name}' was not found in the SGKoi archive.");
    }
    internal static async Task<string> DownloadAsync(JsonObject detail,string cache,Action<string,int> progress,CancellationToken ct) {
        string name=Name(detail["id"]!.GetValue<string>());
        if(detail["available"]?.GetValue<bool>()!=true)throw new IOException($"The archive has metadata for {name}, but its .tmod file is unavailable.");
        long expected=detail["fileSize"]!.GetValue<long>();if(expected<1||expected>Limit)throw new InvalidDataException("Archive package size is invalid or exceeds 1 GB.");
        Directory.CreateDirectory(cache);string file=Path.Combine(cache,Guid.NewGuid().ToString("N")+".tmod");bool complete=false;
        try {
            using var response=await GetAsync(new Uri(Origin+"/t1/download/"+Uri.EscapeDataString(name)),ct);
            if(response.Content.Headers.ContentLength is long length&&length!=expected)throw new InvalidDataException("Archive package length differs from its catalog entry.");
            using(var input=await response.Content.ReadAsStreamAsync(ct))using(var output=File.Create(file)) {
                byte[] buffer=new byte[65536];long received=0;int count;
                while((count=await input.ReadAsync(buffer,ct))>0) {
                    received+=count;if(received>expected)throw new InvalidDataException("Archive package exceeds its declared size.");await output.WriteAsync(buffer.AsMemory(0,count),ct);
                    progress($"Downloading {name} · {received/1000000.0:0.00}/{expected/1000000.0:0.00} MB",(int)(received*90/expected));
                }
                if(received!=expected)throw new InvalidDataException("Archive download is incomplete.");
            }
            var mod=await Task.Run(()=>PocketWorkshopInstaller.Read(file),ct);
            if(mod.Name!=name||mod.Version!=detail["modVersion"]!.GetValue<string>())throw new InvalidDataException("Archive package identity/version differs from its catalog entry.");
            complete=true;return file;
        }finally{if(!complete)File.Delete(file);}
    }
    internal static async Task<List<string>> InstallTreeAsync(string id,string mods,string loader,string cache,bool dependencies,Action<string,int> progress,CancellationToken ct) {
        var completed=new List<string>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        async Task Install(string current,int depth,Version? minimum=null) {
            string name=Name(current);if(!seen.Add(name))return;
            if(depth>20||seen.Count>100)throw new IOException("Archive dependency graph exceeds the supported limit.");
            var detail=await DetailsAsync(name,ct);string built=detail["loaderVersion"]?.GetValue<string>()??"unknown";
            if(!PocketWorkshopInstaller.Compatible(built,loader))throw new IOException($"{name} targets tModLoader {built}; selected loader is {loader}. Choose a compatible game or another source.");
            if(minimum!=null&&(!Version.TryParse(detail["modVersion"]?.GetValue<string>(),out var available)||available<minimum))throw new IOException($"Archive version of {name} is older than required v{minimum}.");
            if(depth>0&&File.Exists(Path.Combine(mods,name+".tmod"))) {
                try {var installed=PocketWorkshopInstaller.Read(Path.Combine(mods,name+".tmod"));if(installed.Name==name&&PocketWorkshopInstaller.Compatible(installed.Loader,loader)&&(minimum==null||Version.Parse(installed.Version)>=minimum))return;}catch(Exception e) when(e is IOException or InvalidDataException){}
            }
            if(dependencies)foreach(var raw in (detail["keyValues"]!["modreferences"]?.GetValue<string>()??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)) {
                var pieces=raw.Split('@');Version? required=null;if(pieces.Length>2||pieces.Length==2&&!Version.TryParse(pieces[1],out required))throw new InvalidDataException("Invalid archive dependency version.");await Install(Name(pieces[0]),depth+1,required);
            }
            var file=await DownloadAsync(detail,cache,progress,ct);
            var mod=await Task.Run(()=>PocketWorkshopInstaller.InstallDownloaded(file,mods,loader,name,ct),ct);File.Delete(file);completed.Add(mod.Name+" v"+mod.Version);
        }
        await Install(id,0);return completed;
    }
}
