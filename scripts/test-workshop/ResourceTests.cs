using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using RotatingArtLauncher.Workshop;

static class ResourceTests
{
    static void Check(bool test,string why){if(!test)throw new Exception(why);}
    static void Reject(Action action,string why){try{action();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or System.Text.Json.JsonException){return;}throw new Exception(why);}
    internal static void Run(string root) {
        foreach(var assembly in new[]{".artifacts/auto-preparation/legacy-prepared/tModLoader.Legacy.exe",".artifacts/auto-preparation/143-prepared3/tModLoader.dll",".artifacts/bridge-modern/reference/tModLoader.dll"}) {
            if(!File.Exists(assembly))continue;
            var format=PocketWorkshopResources.WorldFormatVersion(assembly);
            Check(format is >0,"Actual game world-version constant missing: "+assembly);
            Console.WriteLine("PASS actual world-version metadata: "+assembly+" = "+format);
        }
        var packQuery=WorkshopService.BuildQueryRequest(new(105600,"popular",1,21,Category:"@terraria-packs"));
        var worldQuery=WorkshopService.BuildQueryRequest(new(105600,"subscriptions",2,21,Category:"@terraria-worlds",Days:0));
        Check(packQuery.requiredtags.Contains("Music")&&!packQuery.requiredtags.Any(t=>t.EndsWith("Worlds"))&&!packQuery.match_all_tags,"Resource pack union category");
        Check(worldQuery.requiredtags.Contains("Adventure Worlds")&&!worldQuery.requiredtags.Contains("Music")&&worldQuery.page==2,"World union category/paging");
        string data=Path.Combine(root,"ResourcesData");Directory.CreateDirectory(data);File.WriteAllText(Path.Combine(data,"unrelated.txt"),"preserve");
        string Archive(params (string Name,byte[] Bytes)[] entries) {
            string p=Path.Combine(root,Guid.NewGuid()+".zip");using var zip=ZipFile.Open(p,ZipArchiveMode.Create);
            foreach(var e in entries){using var stream=zip.CreateEntry(e.Name).Open();stream.Write(e.Bytes);}return p;
        }
        byte[] Text(string value)=>Encoding.UTF8.GetBytes(value);
        var world=BitConverter.GetBytes(194).Concat(new byte[32]).ToArray();
        string pack=Archive(("workshop.json",Text("{\"ContentType\":\"ResourcePack\"}")),("pack.json",Text("{\"Name\":\"Test\"}")),("Content/Images/Test.png",new byte[]{1,2,3}));
        string installed=PocketWorkshopResources.Install(pack,data,"123","Unsafe / Title","packs",279,default);
        string packRoot=Path.Combine(data,"ResourcePacks",installed);Check(File.Exists(Path.Combine(packRoot,"Content/Images/Test.png")),"Resource pack structure lost");
        File.WriteAllText(Path.Combine(packRoot,"stale.txt"),"old");PocketWorkshopResources.Install(pack,data,"123","Unsafe / Title","packs",279,default);
        Check(!File.Exists(Path.Combine(packRoot,"stale.txt")),"Pack replacement kept stale files");
        string World(bool side=true,int version=194)=>Archive(("nested/workshop.json",Text("{\"ContentType\":\"World\"}")),("nested/world.wld",BitConverter.GetBytes(version).Concat(new byte[32]).ToArray()),(side?"nested/world.twld":"nested/icon.png",new byte[]{5,6}));
        string worldFile=PocketWorkshopResources.Install(World(),data,"456","Example","worlds",194,default);
        string target=Path.Combine(data,"Worlds",worldFile);Check(File.ReadAllBytes(target).SequenceEqual(world)&&File.Exists(Path.ChangeExtension(target,".twld")),"World/sidecar install");
        PocketWorkshopResources.Install(World(false),data,"456","Example","worlds",194,default);Check(!File.Exists(Path.ChangeExtension(target,".twld")),"Stale mod sidecar retained");
        Reject(()=>PocketWorkshopResources.Install(World(true,279),data,"456","Example","worlds",194,default),"New-format world accepted on old game");Check(File.ReadAllBytes(target).SequenceEqual(world),"Rejected world changed existing save");
        Reject(()=>PocketWorkshopResources.Install(pack,data,"123","Wrong","worlds",279,default),"Pack accepted as world");
        Reject(()=>PocketWorkshopResources.Install(Archive(("world.wld",world)),data,"123","No manifest","worlds",279,default),"Missing manifest accepted");
        Reject(()=>PocketWorkshopResources.Install(Archive(("workshop.json",Text("{\"ContentType\":\"ResourcePack\"}"))),data,"123","No pack","packs",279,default),"Missing pack.json accepted");
        foreach(var bad in new[]{"../escape","/absolute","a/../../escape","C:/drive","a//b"})Reject(()=>PocketWorkshopResources.Install(Archive((bad,new byte[]{1})),data,"123","Unsafe","packs",279,default),"Unsafe archive path accepted");
        Reject(()=>PocketWorkshopResources.Install(Archive(("one",new byte[]{1}),("ONE",new byte[]{2})),data,"123","Duplicate","packs",279,default),"Duplicate paths accepted");
        string symlinkArchive=Archive(("link",Text("../escape")));using(var z=ZipFile.Open(symlinkArchive,ZipArchiveMode.Update))z.Entries[0].ExternalAttributes=unchecked((int)0xA1FF0000);
        Reject(()=>PocketWorkshopResources.Install(symlinkArchive,data,"123","Link","packs",279,default),"Archive symlink accepted");
        string external=Path.Combine(root,"External");Directory.CreateDirectory(external);string link=Path.Combine(data,"Worlds","Linked [789].wld");File.CreateSymbolicLink(link,Path.Combine(external,"victim.wld"));
        Reject(()=>PocketWorkshopResources.Install(World(),data,"789","Linked","worlds",279,default),"World target symlink accepted");
        string linkedData=Path.Combine(root,"LinkedData");Directory.CreateDirectory(linkedData);Directory.CreateSymbolicLink(Path.Combine(linkedData,"Worlds"),external);
        Reject(()=>PocketWorkshopResources.Install(World(),linkedData,"456","Example","worlds",194,default),"Worlds folder symlink accepted");
        Reject(()=>PocketWorkshopResources.Install(Archive(("workshop.json",Text("{\"ContentType\":\"World\"}")),("a.wld",world),("b.wld",world)),data,"456","Example","worlds",194,default),"Multiple world files accepted");
        using(var cancel=new CancellationTokenSource()){cancel.Cancel();try{PocketWorkshopResources.Install(pack,data,"123","Unsafe / Title","packs",279,cancel.Token);throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}}
        Check(File.Exists(Path.Combine(packRoot,"pack.json"))&&File.ReadAllText(Path.Combine(data,"unrelated.txt"))=="preserve","Cancelled/rejected install changed existing content");
        Check(!Directory.GetDirectories(data,".workshop-stage-*").Any(),"Staging directories leaked");
        Console.WriteLine("PASS: resource/world category unions, pack replacement, world/sidecar pairing, old-version rejection, unsafe/duplicate/link archives, cancellation and existing-save preservation");
    }
    internal static async Task Live(string root) {
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await PocketWorkshopConnection.Run(async(client,ct)=>{
            foreach(var kind in new[]{"packs","worlds"}) {
                var result=await WorkshopService.QueryAsync(client,new(105600,"subscriptions",1,3,Category:kind=="packs"?"@terraria-packs":"@terraria-worlds",Days:0),ct);
                Check(result["items"]!.AsArray().Count>0,"Empty live Terraria "+kind+" catalog");
                // Pick the smallest of three real items, keeping the test download bounded.
                var details=new List<JsonObject>();foreach(var item in result["items"]!.AsArray())details.Add(await WorkshopService.DetailsAsync(client,105600,ulong.Parse(item!["id"]!.GetValue<string>()),ct));
                var detail=details.OrderBy(d=>d["fileSize"]!.GetValue<ulong>()).First();ulong id=ulong.Parse(detail["id"]!.GetValue<string>());
                Console.WriteLine("Live "+kind+": "+detail["title"]+" · "+id);
                var payload=await WorkshopService.DownloadAsync(client,105600,id,root,(_,_)=>{},ct);
                string name=PocketWorkshopResources.Install(payload["file"]!.GetValue<string>(),Path.Combine(root,"LiveResources"),id.ToString(),detail["title"]!.GetValue<string>(),kind,null,ct);
                Console.WriteLine("PASS live "+kind+" catalog/details/CDN/install: "+name);
            }
            return true;
        },timeout.Token);
    }
}
