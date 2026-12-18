using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace RotatingArtLauncher.Stores;
internal sealed record TmlRelease(string Id,string Name,bool Preview,string Url,long Size,string Digest,string Version,bool Supported,string? TerrariaVersion = null);
internal static class PocketTmlReleases
{
    internal static readonly HttpClient Http=new(new SocketsHttpHandler{AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(20)}){Timeout=TimeSpan.FromMinutes(30)};
    internal static bool Supported(string version)=>true;
    internal static string Normalize(string tag)=>Version.TryParse(tag.TrimStart('v'),out var version)?version.ToString():throw new IOException("Invalid tML release tag.");
    internal static TmlRelease? Parse(JsonObject item) {
        string tag=item["tag_name"]?.GetValue<string>()??"";if(!Regex.IsMatch(tag,@"\Av?\d+(?:\.\d+){2,3}\z"))return null;
        var assets=item["assets"]?.AsArray();var asset=assets?.OfType<JsonObject>().FirstOrDefault(a=>a["name"]?.GetValue<string>()=="tModLoader.zip")??assets?.OfType<JsonObject>().FirstOrDefault(a=>a["name"]?.GetValue<string>()?.StartsWith("tModLoader.Mac.",StringComparison.Ordinal)==true&&a["name"]!.GetValue<string>().EndsWith(".zip",StringComparison.Ordinal));
        if(asset==null)return null;string url=asset["browser_download_url"]!.GetValue<string>();var uri=new Uri(url);
        if(uri.Scheme!="https"||uri.Host!="github.com"||!uri.AbsolutePath.StartsWith("/tModLoader/tModLoader/releases/download/",StringComparison.Ordinal))throw new IOException("Unexpected GitHub release asset URL.");
        string version = Normalize(tag), name = item["name"]?.GetValue<string>() ?? tag;
        var engine = Regex.Match(name, @"\A(1\.\d+\.\d+(?:\.\d+)?)-(?:refs/heads/|legacy\b)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        string? terrariaVersion = engine.Success ? engine.Groups[1].Value : version switch
        {
            "2022.9.47.57" or "2022.9.48.2" => "1.4.3",
            _ when version.StartsWith("0.11.", StringComparison.Ordinal) => "1.3.5.3",
            _ => null
        };
        return new(tag,name,item["prerelease"]?.GetValue<bool>()??false,url,asset["size"]!.GetValue<long>(),asset["digest"]?.GetValue<string>()??"",version,Supported(version),terrariaVersion);
    }
    internal static async Task<JsonNode> Json(string url,CancellationToken ct) {
        using var request=new HttpRequestMessage(HttpMethod.Get,url);request.Headers.UserAgent.ParseAdd("tModLoader-Preview-iOS/0.1.27");request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(response.StatusCode==HttpStatusCode.Forbidden||response.StatusCode==HttpStatusCode.TooManyRequests)throw new IOException("GitHub rate limit reached. Wait and retry.");response.EnsureSuccessStatusCode();
        using var input=await response.Content.ReadAsStreamAsync(ct);using var output=new MemoryStream();var buffer=new byte[16384];int count;
        while((count=await input.ReadAsync(buffer,ct))>0){if(output.Length+count>4*1024*1024)throw new IOException("GitHub catalog exceeds 4 MB.");output.Write(buffer,0,count);}return JsonNode.Parse(output.ToArray())??throw new IOException("Empty GitHub response.");
    }
    internal static async Task<TmlRelease[]> List(int page,CancellationToken ct) {
        if(page<1||page>100)throw new IOException("Invalid release page.");var items=(await Json($"https://api.github.com/repos/tModLoader/tModLoader/releases?per_page=30&page={page}",ct)).AsArray();return items.OfType<JsonObject>().Select(Parse).Where(r=>r!=null).Cast<TmlRelease>().ToArray();
    }
    internal static async Task<TmlRelease> Get(string tag,CancellationToken ct) {
        _=Normalize(tag);return Parse((await Json("https://api.github.com/repos/tModLoader/tModLoader/releases/tags/"+Uri.EscapeDataString(tag),ct)).AsObject())??throw new IOException("Release has no suitable ZIP.");
    }
    internal static async Task Download(TmlRelease release,string file,Action<string,int> progress,CancellationToken ct) {
        if(release.Size<1||release.Size>1024L*1024*1024)throw new IOException("Release asset exceeds 1 GB.");
        Uri url=new(release.Url);HttpResponseMessage? response=null;
        try {
            for(int redirect=0;redirect<8;redirect++) {
                if(url.Scheme!="https"||url.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))throw new IOException("Unexpected release redirect host.");
                using var request=new HttpRequestMessage(HttpMethod.Get,url);request.Headers.UserAgent.ParseAdd("tModLoader-Preview-iOS/0.1.27");response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
                if((int)response.StatusCode is >=300 and <400){url=new Uri(url,response.Headers.Location??throw new IOException("Missing redirect URL."));response.Dispose();response=null;continue;}break;
            }
            if(response==null)throw new IOException("Too many GitHub redirects.");response.EnsureSuccessStatusCode();
            using var input=await response.Content.ReadAsStreamAsync(ct);using var output=File.Create(file);var buffer=new byte[65536];long received=0;int count;
            while((count=await input.ReadAsync(buffer,ct))>0){received+=count;if(received>release.Size)throw new IOException("Release asset exceeds its declared size.");await output.WriteAsync(buffer.AsMemory(0,count),ct);progress($"GitHub: {received/1048576d:F1}/{release.Size/1048576d:F1} MB",(int)(received*85/release.Size));}
            if(received!=release.Size)throw new IOException("Incomplete GitHub release download.");
        } finally {response?.Dispose();}
        if(release.Digest.StartsWith("sha256:",StringComparison.Ordinal)&&!GameInstallFiles.Hash(file).Equals(release.Digest[7..],StringComparison.OrdinalIgnoreCase))throw new IOException("GitHub release SHA-256 verification failed.");
    }
}
