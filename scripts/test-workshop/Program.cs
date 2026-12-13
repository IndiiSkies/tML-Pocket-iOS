using RotatingArtLauncher.Workshop;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SteamKit2.Internal;
static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
static void Reject(Action action,string why){try{action();}catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException){return;}throw new Exception(why);}
if(args.Length==2&&args[0]=="--inspect-mods") {var state=new PocketModSelection().List(args[1]);foreach(var m in state.Mods)Console.WriteLine($"{m.Name}: {m.Title}, enabled={m.Enabled}, error={m.Error}");Check(state.Error==null&&state.Mods.All(m=>m.Error==null),"Installed metadata failed");return;}
var root=Path.Combine(Path.GetTempPath(),"pocket-workshop-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
try {
 ResourceTests.Run(root);
 InputDefaults.Run(root);
 if(args.Contains("--resources-live"))await ResourceTests.Live(root);
 var ranked=PocketWorkshopTitleSearch.Rank(new[]{"Calamity Mod","Recipe Browser Extra","Recipe Browser","Recipe-Browser","Recipe Browser"},"recipe browser",s=>s).ToArray();
 Check(ranked.SequenceEqual(new[]{"Recipe Browser","Recipe Browser","Recipe-Browser","Recipe Browser Extra","Calamity Mod"}),"Upstream title search relevance/tie order");
 Check(PocketWorkshopTitleSearch.Rank(new[]{"Other","Ｒｅｃｉｐｅ Browser"},"recipe browser",s=>s).First()=="Ｒｅｃｉｐｅ Browser","NFKC title matching");
 Check(PocketLegacyMirror.Name("sgkoi:RecipeBrowser")=="RecipeBrowser","Mirror ID");
 foreach(var invalid in new[]{"../escape","sgkoi:Foo/Bar","sgkoi:","https://evil.test"})Reject(()=>PocketLegacyMirror.Name(invalid),"Unsafe mirror name accepted");
 Check(PocketLegacyMirror.Allowed(new Uri("https://mirror.sgkoi.dev/t1/download/RecipeBrowser"))&&!PocketLegacyMirror.Allowed(new Uri("https://mirror.sgkoi.dev.evil.test/t1/"))&&!PocketLegacyMirror.Allowed(new Uri("http://mirror.sgkoi.dev/t1/")),"Mirror source boundary");
 var mapped=PocketLegacyMirror.MapItem(System.Text.Json.Nodes.JsonNode.Parse("{\"name\":\"RecipeBrowser\",\"display_name\":\"Recipe Browser\",\"version\":\"0.8.9.1\",\"modloader\":\"0.11.8.3\",\"mod_references\":[],\"downloads\":42,\"available\":true,\"file_size\":503153}")!.AsObject());
 var sparse=PocketLegacyMirror.MapItem(System.Text.Json.Nodes.JsonNode.Parse("{\"name\":\"UnknownLegacy\",\"version\":null,\"modloader\":null}")!.AsObject());Check(sparse["keyValues"]!["modloaderversion"]!.GetValue<string>()==""&&!sparse["available"]!.GetValue<bool>(),"Sparse archive metadata breaks native decoder");
 Check(mapped["id"]!.GetValue<string>()=="sgkoi:RecipeBrowser"&&mapped["loaderVersion"]!.GetValue<string>()=="0.11.8.3","Mirror item mapping");
 foreach(var path in new[]{"../escape","/absolute","a//b","C:/drive","a/./b","a/../b","a\0b"})Reject(()=>WorkshopService.WorkshopArchivePath(path),"Unsafe path accepted: "+path);
 Check(WorkshopService.WorkshopArchivePath("2026.6\\Test.tmod")=="2026.6/Test.tmod","Slash normalization");
 var q=WorkshopService.BuildQueryRequest(new WorkshopQuery(1281930,"popular",2,21,"calamity","New Content","1.4.4","English"));
 Check(q.query_type==11&&q.page==2&&q.requiredtags.Contains("English")&&q.requiredtags.Contains("1.4.4"),"Source query mapping");
 Reject(()=>WorkshopService.BuildQueryRequest(new WorkshopQuery(1281930,"invalid",1,21)),"Invalid sort accepted");
 Reject(()=>WorkshopService.BuildQueryRequest(new WorkshopQuery(1281930,"popular",0,21)),"Invalid page accepted");
 Check(PocketWorkshopInstaller.Compatible("0.11.8.10","0.11.8.11")&&!PocketWorkshopInstaller.Compatible("2026.6.2.0","0.11.8.11"),"Legacy compatibility");
 Check(PocketWorkshopInstaller.Compatible("2026.6.1.0","2026.6.2.0")&&!PocketWorkshopInstaller.Compatible("2026.7.1.0","2026.6.2.0"),"Modern compatibility");
 Check(PocketWorkshopInstaller.Compatible("2025.9.3.0","2026.3.3.0"),"Older 1.4.4 build rejected across year/month");
 Check(!PocketWorkshopInstaller.Compatible("2022.9.47.30","2026.3.3.0")&&!PocketWorkshopInstaller.Compatible("2026.7.3.0","2026.3.3.0"),"Wrong family/newer build accepted");
 Check(WorkshopService.CompatibleModVersion("2025.9.3.0:1.2;2026.7.3.0:2.0",null,null,"2026.3.3.0")==new Version(1,2),"Update check diverged from package compatibility");
 byte[] Mod(string loader,string name="TestMod") {
  using var p=new MemoryStream();using(var w=new BinaryWriter(p,Encoding.UTF8,true)){w.Write(name);w.Write("1.0");w.Write(1);w.Write("Info");w.Write(1);w.Write(1);w.Write((byte)0);}
  var payload=p.ToArray();using var f=new MemoryStream();using(var w=new BinaryWriter(f,Encoding.UTF8,true)){w.Write("TMOD"u8);w.Write(loader);w.Write(SHA1.HashData(payload));w.Write(new byte[256]);w.Write(payload.Length);w.Write(payload);}return f.ToArray();
 }

 byte[] SelectionMod(string name,string[] deps,bool compressed=false) {
  using var info=new MemoryStream();using(var w=new BinaryWriter(info,Encoding.UTF8,true)){w.Write("includePDB");w.Write("displayName");w.Write("Title "+name);w.Write("modReferences");foreach(var dep in deps)w.Write(dep);w.Write("");w.Write("");}
  byte[] plain=info.ToArray(),packed=plain;
  if(compressed){using var data=new MemoryStream();using(var z=new DeflateStream(data,CompressionLevel.SmallestSize,true))z.Write(plain);packed=data.ToArray();}
  using var payload=new MemoryStream();using(var w=new BinaryWriter(payload,Encoding.UTF8,true)){w.Write(name);w.Write("1.0");w.Write(1);w.Write("Info");w.Write(plain.Length);w.Write(packed.Length);w.Write(packed);}
  byte[] bytes=payload.ToArray();using var file=new MemoryStream();using(var w=new BinaryWriter(file,Encoding.UTF8,true)){w.Write("TMOD"u8);w.Write("0.11.8.11");w.Write(SHA1.HashData(bytes));w.Write(new byte[256]);w.Write(bytes.Length);w.Write(bytes);}return file.ToArray();
 }
 var downloads=Path.Combine(root,"AutoEnabled");Directory.CreateDirectory(downloads);File.WriteAllText(Path.Combine(downloads,"enabled.json"),"[\"PreviouslyEnabled\"]");
 string source=Path.Combine(root,"Dependency.tmod");File.WriteAllBytes(source,SelectionMod("Dependency",[]));
 PocketWorkshopInstaller.InstallDownloaded(source,downloads,"0.11.8.11","Dependency",default);
 var auto=new PocketModSelection();Check(auto.List(downloads).Mods.Single().Enabled,"Downloaded mod was not enabled");
 Check(File.ReadAllText(Path.Combine(downloads,"enabled.json")).Contains("PreviouslyEnabled"),"Existing selection was lost");
 auto.SetEnabled(downloads,"Dependency.tmod",false);PocketWorkshopInstaller.InstallDownloaded(source,downloads,"0.11.8.11","Dependency",default);
 Check(auto.List(downloads).Mods.Single().Enabled,"Downloading a disabled mod did not enable it");
 File.WriteAllBytes(source,SelectionMod("NeedsDependency",["Dependency"]));PocketWorkshopInstaller.InstallDownloaded(source,downloads,"0.11.8.11","NeedsDependency",default);
 Check(auto.List(downloads).Mods.All(m=>m.Enabled),"Downloaded dependency chain not enabled");
 File.WriteAllBytes(Path.Combine(downloads,"PocketUIBridge.tmod"),SelectionMod("PocketUIBridge",[]));
 File.WriteAllBytes(source,SelectionMod("LocalOnly",["Dependency"]));PocketWorkshopInstaller.InstallImported(source,downloads,"0.11.8.11",default);
 Check(auto.List(downloads).Mods.Single(m=>m.Name=="LocalOnly").Enabled,"Local import was not enabled");
 Check(File.ReadAllText(Path.Combine(downloads,"enabled.json")).Contains("PocketUIBridge"),"Local import did not preserve required bridge enabling");
 auto.SetEnabled(downloads,"LocalOnly.tmod",false);PocketWorkshopInstaller.InstallImported(source,downloads,"0.11.8.11",default);
 Check(auto.List(downloads).Mods.Single(m=>m.Name=="LocalOnly").Enabled,"Re-import did not enable disabled mod");
 Check(File.ReadAllText(Path.Combine(downloads,"enabled.json")).Contains("PreviouslyEnabled"),"Local import lost previous selection");
 Console.WriteLine("PASS downloaded mods default enabled, existing selection preserved, dependency enabling and re-download; local imports enable with dependencies and preserve PocketUIBridge");
 var selections=Path.Combine(root,"SelectionMods");Directory.CreateDirectory(selections);var store=new PocketModSelection();
 void Add(string file,string name,string[] deps,bool packed=false)=>File.WriteAllBytes(Path.Combine(selections,file),SelectionMod(name,deps,packed));
 Add("arbitrary-file.tmod","Parent",["Dependency@1.0"],true);Add("dependency.tmod","Dependency",[]);Add("bridge.tmod","PocketUIBridge",[]);
 var enabledFile=Path.Combine(selections,"enabled.json");
 Check(!store.List(selections).Mods.Single(m=>m.Name=="Parent").Enabled,"Missing enabled.json should mean disabled");
 File.WriteAllText(enabledFile,"[\"UninstalledKeep\",\"PocketUIBridge\"]");
 var changes=store.SetEnabled(selections,"arbitrary-file.tmod",true);Check(changes.Contains("Parent")&&changes.Contains("Dependency"),"Required dependency was not enabled");
 Check(System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(enabledFile))!.AsArray().Any(n=>n!.GetValue<string>()=="Parent"),"Filename used instead of internal mod name");
 Check(store.List(selections).Mods.Single(m=>m.Name=="Parent").Title=="Title Parent","Compressed metadata title");
 store.SetEnabled(selections,"dependency.tmod",false);Check(!store.List(selections).Mods.Any(m=>(m.Name=="Parent"||m.Name=="Dependency")&&m.Enabled),"Dependent not disabled");
 Check(File.ReadAllText(enabledFile).Contains("UninstalledKeep")&&File.ReadAllText(enabledFile).Contains("PocketUIBridge"),"Unrelated selection or bridge lost");
 string selectionBefore=File.ReadAllText(enabledFile);
 Reject(()=>store.SetEnabled(selections,"bridge.tmod",false),"Bridge disabled");
 Add("missing.tmod","Missing",["Absent"]);Reject(()=>store.SetEnabled(selections,"missing.tmod",true),"Missing dependency accepted");
 Add("old.tmod","NeedsNewer",["Dependency@2.0"]);Reject(()=>store.SetEnabled(selections,"old.tmod",true),"Old dependency accepted");
 Add("cycleA.tmod","CycleA",["CycleB"]);Add("cycleB.tmod","CycleB",["CycleA"]);Reject(()=>store.SetEnabled(selections,"cycleA.tmod",true),"Cycle accepted");
 Check(File.ReadAllText(enabledFile)==selectionBefore,"Rejected toggle changed enabled.json");
 Add("duplicate.tmod","Parent",[]);Reject(()=>store.SetEnabled(selections,"arbitrary-file.tmod",true),"Duplicate identity accepted");
 File.WriteAllText(enabledFile,"broken json");Reject(()=>store.SetEnabled(selections,"dependency.tmod",true),"Malformed selection overwritten");Check(File.ReadAllText(enabledFile)=="broken json","Malformed selection was changed");
 Console.WriteLine("PASS: installed-mod internal IDs, compressed Info, persistence, dependencies, cascade, cycles, duplicates, protected patches and invalid JSON preservation");
 string package=Path.Combine(root,"sample.tmod");File.WriteAllBytes(package,Mod("0.11.8.11"));
 var meta=PocketWorkshopInstaller.Read(package);Check(meta.Name=="TestMod","Metadata identity");
 string archive=Path.Combine(root,"workshop.zip");using(var z=ZipFile.Open(archive,ZipArchiveMode.Create))foreach(var branch in new[]{"0.11.8.11","2026.6.2.0"}){using var s=z.CreateEntry(branch+"/TestMod.tmod").Open();s.Write(Mod(branch));}
 string mods=Path.Combine(root,"Mods");PocketWorkshopInstaller.Install(archive,mods,"0.11.8.11","TestMod",default);Check(PocketWorkshopInstaller.Read(Path.Combine(mods,"TestMod.tmod")).Loader=="0.11.8.11","Selected wrong loader branch");
 string regression=Path.Combine(root,"cross-month.zip");using(var z=ZipFile.Open(regression,ZipArchiveMode.Create))foreach(var build in new[]{"2022.9.47.30","2025.7.3.1","2025.9.3.0","2026.7.3.0"}){using var f=z.CreateEntry(build+"/TestMod.tmod").Open();f.Write(Mod(build));}
 var selectedOld=PocketWorkshopInstaller.Install(regression,Path.Combine(root,"ModernMods"),"2026.3.3.0","TestMod",default);
 Check(selectedOld.Loader=="2025.9.3.0","Did not select newest compatible older package");
 string newer=Path.Combine(root,"newer.tmod");File.WriteAllBytes(newer,Mod("2026.7.3.0"));Reject(()=>PocketWorkshopInstaller.Install(newer,Path.Combine(root,"ModernMods"),"2026.3.3.0",null,default),"Newer-only package forced onto older runtime");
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
 if(args.Contains("--mirror-live")) {
  using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(120));
  var page=await PocketLegacyMirror.QueryAsync("","popular",1,"",timeout.Token);Check(page["items"]!.AsArray().Count>0,"Empty legacy front page");Console.WriteLine("PASS: live 1.3 archive empty search/all-time catalog");
  var details=await PocketLegacyMirror.DetailsAsync("sgkoi:RecipeBrowser",timeout.Token);Check(details["loaderVersion"]!.GetValue<string>().StartsWith("0.11."),"Not a legacy package");
  var installed=await PocketLegacyMirror.InstallTreeAsync("sgkoi:RecipeBrowser",Path.Combine(root,"MirrorMods"),"0.11.8.11",Path.Combine(root,"MirrorCache"),true,(_,_)=>{},timeout.Token);
  Check(PocketWorkshopInstaller.Read(Path.Combine(root,"MirrorMods","RecipeBrowser.tmod")).Name=="RecipeBrowser","Legacy mirror install failed");Console.WriteLine("PASS: actual 1.3 RecipeBrowser download, hash/identity and installation for loader 0.11.8.11");
  var second=await PocketLegacyMirror.QueryAsync("","updated",2,"Client",timeout.Token);Check(second["page"]!.GetValue<int>()==2&&second["items"]!.AsArray().Count>0,"Mirror pagination/side filter");
  await PocketLegacyMirror.InstallTreeAsync("sgkoi:RecipeBrowserToMagicStorage",Path.Combine(root,"MirrorMods"),"0.11.8.11",Path.Combine(root,"MirrorCache"),true,(_,_)=>{},timeout.Token);
  Check(File.Exists(Path.Combine(root,"MirrorMods","MagicStorage.tmod"))&&File.Exists(Path.Combine(root,"MirrorMods","RecipeBrowserToMagicStorage.tmod")),"Mirror dependencies missing");Console.WriteLine("PASS: live mirror page 2/side filter and dependency download/install");
 }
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
