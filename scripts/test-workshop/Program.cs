using RotatingArtLauncher.Workshop;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SteamKit2.Internal;
static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
static void Reject(Action action,string why){try{action();}catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException){return;}throw new Exception(why);}
var root=Path.Combine(Path.GetTempPath(),"pocket-workshop-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
try {
 var ranked=PocketWorkshopTitleSearch.Rank(new[]{"Calamity Mod","Recipe Browser Extra","Recipe Browser","Recipe-Browser","Recipe Browser"},"recipe browser",s=>s).ToArray();
 Check(ranked.SequenceEqual(new[]{"Recipe Browser","Recipe Browser","Recipe-Browser","Recipe Browser Extra","Calamity Mod"}),"Upstream title search relevance/tie order");
 Check(PocketWorkshopTitleSearch.Rank(new[]{"Other","Ｒｅｃｉｐｅ Browser"},"recipe browser",s=>s).First()=="Ｒｅｃｉｐｅ Browser","NFKC title matching");
 foreach(var path in new[]{"../escape","/absolute","a//b","C:/drive","a/./b","a/../b","a\0b"})Reject(()=>WorkshopService.WorkshopArchivePath(path),"Unsafe path accepted: "+path);
 Check(WorkshopService.WorkshopArchivePath("2026.6\\Test.tmod")=="2026.6/Test.tmod","Slash normalization");
 var q=WorkshopService.BuildQueryRequest(new WorkshopQuery(1281930,"popular",2,21,"calamity","New Content","1.4.4","English"));
 Check(q.query_type==11&&q.page==2&&q.requiredtags.Contains("English")&&q.requiredtags.Contains("1.4.4"),"Source query mapping");
 Reject(()=>WorkshopService.BuildQueryRequest(new WorkshopQuery(1281930,"invalid",1,21)),"Invalid sort accepted");
 Reject(()=>WorkshopService.BuildQueryRequest(new WorkshopQuery(1281930,"popular",0,21)),"Invalid page accepted");
 Check(PocketWorkshopInstaller.Compatible("0.11.8.10","0.11.8.11")&&!PocketWorkshopInstaller.Compatible("2026.6.2.0","0.11.8.11"),"Legacy compatibility");
 Check(PocketWorkshopInstaller.Compatible("2026.6.1.0","2026.6.2.0")&&!PocketWorkshopInstaller.Compatible("2026.7.1.0","2026.6.2.0"),"Modern compatibility");
 byte[] Mod(string loader,string name="TestMod") {
  using var p=new MemoryStream();using(var w=new BinaryWriter(p,Encoding.UTF8,true)){w.Write(name);w.Write("1.0");w.Write(1);w.Write("Info");w.Write(1);w.Write(1);w.Write((byte)0);}
  var payload=p.ToArray();using var f=new MemoryStream();using(var w=new BinaryWriter(f,Encoding.UTF8,true)){w.Write("TMOD"u8);w.Write(loader);w.Write(SHA1.HashData(payload));w.Write(new byte[256]);w.Write(payload.Length);w.Write(payload);}return f.ToArray();
 }
 string package=Path.Combine(root,"sample.tmod");File.WriteAllBytes(package,Mod("0.11.8.11"));
 var meta=PocketWorkshopInstaller.Read(package);Check(meta.Name=="TestMod","Metadata identity");
 string archive=Path.Combine(root,"workshop.zip");using(var z=ZipFile.Open(archive,ZipArchiveMode.Create))foreach(var branch in new[]{"0.11.8.11","2026.6.2.0"}){using var s=z.CreateEntry(branch+"/TestMod.tmod").Open();s.Write(Mod(branch));}
 string mods=Path.Combine(root,"Mods");PocketWorkshopInstaller.Install(archive,mods,"0.11.8.11","TestMod",default);Check(PocketWorkshopInstaller.Read(Path.Combine(mods,"TestMod.tmod")).Loader=="0.11.8.11","Selected wrong loader branch");
 var before=File.ReadAllBytes(Path.Combine(mods,"TestMod.tmod"));
 Reject(()=>PocketWorkshopInstaller.Install(package,mods,"0.11.8.11","OtherMod",default),"Identity mismatch accepted");
 Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(mods,"TestMod.tmod"))),"Rejected install changed existing mod");
 using(var cancel=new CancellationTokenSource()){cancel.Cancel();try{PocketWorkshopInstaller.Install(archive,mods,"0.11.8.11",null,cancel.Token);throw new Exception("Cancelled install succeeded");}catch(OperationCanceledException){} }
 Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(mods,"TestMod.tmod"))),"Cancelled install changed existing mod");
 Reject(()=>PocketWorkshopInstaller.Install(package,mods,"2026.6.2.0",null,default),"Incompatible mod installed");
 var corrupt=File.ReadAllBytes(package);corrupt[^1]^=1;File.WriteAllBytes(package,corrupt);Reject(()=>PocketWorkshopInstaller.Read(package),"Corrupt hash accepted");
 using(var z=ZipFile.Open(Path.Combine(root,"evil.zip"),ZipArchiveMode.Create)){using var s=z.CreateEntry("../TestMod.tmod").Open();s.Write(Mod("0.11.8.11"));}
 Reject(()=>PocketWorkshopInstaller.Install(Path.Combine(root,"evil.zip"),mods,"0.11.8.11",null,default),"ZIP traversal accepted");
 Console.WriteLine("PASS: source filters, paths, TMOD hash/identity, legacy/modern selection and atomic installation");
 if(args.Contains("--live")) {
  using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(90));
  var result=await PocketWorkshopConnection.Run((c,ct)=>WorkshopService.QueryAsync(c,new WorkshopQuery(1281930,"popular",1,3),ct),timeout.Token);
  Check(result["items"]!.AsArray().Count>0,"Live catalog empty");Console.WriteLine("PASS: live anonymous Steam catalog");
  var filtered=await PocketWorkshopConnection.Run((c,ct)=>WorkshopService.QueryAsync(c,new WorkshopQuery(1281930,"updated",2,3,"Recipe Browser",null,"1.4.4","English"),ct),timeout.Token);
  Check(filtered["items"]!.AsArray().Count>0,"Live filtered page empty");Console.WriteLine("PASS: live search, version/language filters and page 2");
  string id=result["items"]![0]!["id"]!.GetValue<string>();
  await PocketWorkshopConnection.Run(async(c,ct)=>{var d=await WorkshopService.DetailsAsync(c,1281930,ulong.Parse(id),ct);Console.WriteLine("PASS: live item details: "+d["title"]);
   if(args.Contains("--download")){var file=await WorkshopService.DownloadAsync(c,1281930,ulong.Parse(id),root,(_,_)=>{},ct);Console.WriteLine("PASS: live CDN download: "+file["downloadedBytes"]);
    var payload=file["file"]!.GetValue<string>();string loader;
    using(var input=File.OpenRead(payload)) { if(input.ReadByte()==0x50&&input.ReadByte()==0x4b) {
      using var zip=ZipFile.OpenRead(payload);var entry=zip.Entries.First(e=>e.FullName.EndsWith(".tmod"));string probe=Path.Combine(root,"probe.tmod");entry.ExtractToFile(probe,true);loader=PocketWorkshopInstaller.Read(probe).Loader;
    } else loader=PocketWorkshopInstaller.Read(payload).Loader; }
    var mod=PocketWorkshopInstaller.Install(payload,Path.Combine(root,"LiveMods"),loader,d["keyValues"]?["name"]?.GetValue<string>(),ct);
    Console.WriteLine("PASS: downloaded package validated and installed to temporary test folder: "+mod.Name+" / "+mod.Loader);
}
   return true;},timeout.Token);
 }
}finally{Directory.Delete(root,true);}
