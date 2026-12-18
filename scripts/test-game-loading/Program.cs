using Mono.Cecil;
using RotatingArtLauncher;
var root=Path.Combine(Path.GetTempPath(),"pocket-runtime-switch-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
try {
 void Write(string name,string family) {
  using var image=AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name,new Version(1,0,0,0)),name,ModuleKind.Dll);var module=image.MainModule;
  var type=new TypeDefinition(name=="tModLoader"?"Terraria":"ReLogic.Content",name=="tModLoader"?"Main":family,TypeAttributes.Public|TypeAttributes.Class,module.TypeSystem.Object);module.Types.Add(type);
  if(name=="tModLoader") {
   var reference=new AssemblyNameReference("ReLogic",new Version(1,0,0,0));module.AssemblyReferences.Add(reference);
   type.Fields.Add(new FieldDefinition("Assets",FieldAttributes.Public|FieldAttributes.Static,new TypeReference("ReLogic.Content",family,module,reference)));
  }
  image.Write(Path.Combine(root,name+".dll"));
 }
 void Family(string name){Write("FNA",name);Write("ReLogic",name);Write("tModLoader",name);}
 Family("Legacy");var legacy=new GameLoadContext(root,false,null,true);legacy.PreloadGameDependencies();var old=legacy.LoadSessionAssembly(Path.Combine(root,"tModLoader.dll"));
 if(old.GetType("Terraria.Main")!.GetField("Assets")!.FieldType.Name!="Legacy")throw new Exception("Legacy fixture not bound: "+old.GetType("Terraria.Main")!.GetField("Assets")!.FieldType.AssemblyQualifiedName);
 Family("Modern");var modern=new GameLoadContext(root,false,null,true);modern.PreloadGameDependencies();var current=modern.LoadSessionAssembly(Path.Combine(root,"tModLoader.dll"));
 if(current.GetType("Terraria.Main")!.GetField("Assets")!.FieldType.Name!="Modern")throw new Exception("New engine reused legacy dependency");
 if(old.Location==current.Location||Path.GetDirectoryName(current.Location)!=root||old.GetType("Terraria.Main")!.GetField("Assets")!.FieldType.Name!="Legacy")throw new Exception("Session image was overwritten or moved away from its resource directory");

#if RAL_CORECLR_HOST
 // A modern AnyCPU binding must use normal loading, never Legacy PE adaptation.
 Write("Steamworks.NET","ModernSteamworks");
 var steam = modern.ResolveBundledDependency(modern,new System.Reflection.AssemblyName("Steamworks.NET"));
 if(steam?.GetType("ReLogic.Content.ModernSteamworks")==null)throw new Exception("Modern Steamworks rejected by Legacy adapter");
 // The frozen Legacy route must retain its strict validation of the expected image.
 File.Copy(Path.Combine(root,"tModLoader.dll"),Path.Combine(root,"tModLoader.Legacy.exe"));
 var legacySteam = new GameLoadContext(root,false,null,true,Path.Combine(root,"tModLoader.Legacy.exe"));
 try {legacySteam.ResolveBundledDependency(legacySteam,new System.Reflection.AssemblyName("Steamworks.NET"));throw new Exception("Legacy accepted unexpected Steamworks format");}
 catch(BadImageFormatException){}
 Console.WriteLine("PASS modern Steamworks uses normal loading; Legacy PE validation remains enforced");
#endif
 File.AppendAllText(current.Location,"tamper");try{new GameLoadContext(root,false,null,true).LoadSessionAssembly(Path.Combine(root,"tModLoader.dll"));throw new Exception("Modified image cache accepted");}catch(IOException){}
 var source=Path.Combine(root,"tModLoader.dll");var overlay=Path.Combine(root,".pocket-il-test.dll");File.Copy(source,overlay);
 var marker=Path.Combine(root,".pocket-il-hooks.json");File.WriteAllText(marker,new System.Text.Json.Nodes.JsonObject {["files"]=new System.Text.Json.Nodes.JsonObject {["tModLoader.dll"]=new System.Text.Json.Nodes.JsonObject {["overlay"]=Path.GetFileName(overlay),["source"]=GameIlOverlay.Hash(source),["hash"]=GameIlOverlay.Hash(overlay)}}}.ToJsonString());
 if(GameIlOverlay.Select(source)!=overlay)throw new Exception("Verified IL overlay not selected");
 File.AppendAllText(overlay,"tamper");try{GameIlOverlay.Select(source);throw new Exception("Corrupt IL overlay accepted");}catch(IOException){}
 File.Copy(source,overlay,true);var original=File.ReadAllBytes(source);File.AppendAllText(source,"changed runtime");try{GameIlOverlay.Select(source);throw new Exception("Stale IL overlay accepted");}catch(IOException){}File.WriteAllBytes(source,original);File.Delete(marker);
 Console.WriteLine("PASS verified overlay selection; corrupt overlays and changed source runtimes rejected");
 Terraria.ModLoader.Core.AssemblyResolving.Init();
 try{System.Reflection.Assembly.Load("PocketMissing");throw new Exception("Resolver fixture was not installed");}catch(Exception e)when(e.Message.Contains("Desktop resolver")||e.InnerException?.Message.Contains("Desktop resolver")==true){}
 int retained=0;ResolveEventHandler other=(_,args)=>{if(args.Name.StartsWith("PocketMissing",StringComparison.Ordinal))retained++;return null;};AppDomain.CurrentDomain.AssemblyResolve+=other;
 try {
  modern.ConfigureGameResolver(typeof(Terraria.ModLoader.Core.AssemblyResolving).Assembly);
  Terraria.ModLoader.Core.AssemblyResolving.Init();
  try{System.Reflection.Assembly.Load("PocketMissing");throw new Exception("Missing fixture unexpectedly loaded");}catch(FileNotFoundException){}
  if(retained!=1)throw new Exception("Unrelated assembly resolver was removed");
 }finally{AppDomain.CurrentDomain.AssemblyResolve-=other;}
 Console.WriteLine("PASS same-version assembly identities switch at the same installation paths; legacy session stays intact and new engine binds its own API");
 Console.WriteLine("PASS desktop resolver cleanup and suppression preserve unrelated handlers; modified image caches are rejected");
}finally{Directory.Delete(root,true);}
