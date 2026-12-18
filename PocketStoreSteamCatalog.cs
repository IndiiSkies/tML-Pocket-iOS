using System.Text.Json.Nodes;
using SteamKit2;
namespace RotatingArtLauncher.Stores;
internal sealed partial class SteamSession
{
    internal async Task<JsonArray> VersionsAsync(CancellationToken ct)
    {
        await VerifyOwnershipAsync(ct);SteamClient client;
        lock(sync){client=connection!.Client;}
        return await ReadVersionsAsync(client,ct);
    }
    internal static async Task<JsonArray> ReadVersionsAsync(SteamClient client,CancellationToken ct)
    {
        var apps=client.GetHandler<SteamApps>()!;
        var access=await apps.PICSGetAccessTokens(Terraria,null).ToTask().WaitAsync(ct);
        var response=await apps.PICSGetProductInfo(new SteamApps.PICSRequest(Terraria,access.AppTokens.GetValueOrDefault(Terraria)),null).ToTask().WaitAsync(ct);
        var app=response.Results.SelectMany(r=>r.Apps).First(x=>x.Key==Terraria).Value.KeyValues;
        return Branches(app);
    }
    internal static JsonArray Branches(KeyValue app)
    {
        var result=new JsonArray();
        foreach(var branch in app["depots"]["branches"].Children.OrderBy(b=>b.Name=="public"?"":b.Name,StringComparer.Ordinal)) {
            if (string.IsNullOrEmpty(branch.Name) || branch["pwdrequired"].Value == "1") continue;
            var depots=new JsonArray();
            foreach (var depot in BranchDepots(app, branch.Name))
                depots.Add(new JsonObject { ["id"] = depot.Id, ["manifest"] = depot.Manifest.ToString() });
            if(depots.Count==0)continue;
            result.Add((JsonNode)new JsonObject{["id"]=branch.Name,["name"]=branch.Name=="public"?"Latest public release":branch.Name,["description"]=branch["description"].Value??"",["build"]=branch["buildid"].Value??"",["depots"]=depots});
        }
        return result;
    }

    internal static IEnumerable<(uint Id, ulong Manifest, string[] Platforms)> BranchDepots(KeyValue app, string branch)
    {
        foreach (var depot in app["depots"].Children)
        {
            if (!uint.TryParse(depot.Name, out var id) ||
                !ulong.TryParse(depot["manifests"][branch]["gid"].Value, out var manifest) || manifest == 0)
                continue;
            var platforms = (depot["config"]["oslist"].Value ?? "").Split(',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (platforms.Length == 0 || platforms.Any(p => p is "macos" or "linux" or "windows"))
                yield return (id, manifest, platforms);
        }
    }
}
