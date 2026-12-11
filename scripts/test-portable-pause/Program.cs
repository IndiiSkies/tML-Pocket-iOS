using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;
using RotatingArtLauncher;
string repo=Directory.GetCurrentDirectory();
using var archive=ZipFile.OpenRead(Path.Combine(repo,"dist/tModLoader-Preview-0.1.27-48-hud-controls-safe-area.ipa"));
foreach(var (folder,asset) in new[]{("legacy-prepared","PocketUIBridge.tmod"),("143-prepared3","143/PocketUIBridge.tmod"),("stable-prepared2","2026.3.3.0/PocketUIBridge.tmod")}) {
 string temp=Path.Combine(Path.GetTempPath(),"pocket-pause-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
 try {
  var source=Path.Combine(repo,".artifacts/auto-preparation",folder);
  foreach(var file in Directory.EnumerateFiles(source).Where(p=>p.EndsWith(".dll")||p.EndsWith(".exe")))File.Copy(file,Path.Combine(temp,Path.GetFileName(file)));
  if(Directory.Exists(Path.Combine(source,"Libraries")))Directory.CreateSymbolicLink(Path.Combine(temp,"Libraries"),Path.GetFullPath(Path.Combine(source,"Libraries")));
  string game=Path.Combine(temp,folder=="legacy-prepared"?"tModLoader.Legacy.exe":"tModLoader.dll");
  if(folder=="legacy-prepared")File.WriteAllText(Path.Combine(temp,".ral-tmodloader"),"tModLoader-"+PortableTmlPreparation.LegacyVersion(game)+"-ios-v2");
  string loader=PocketBridgePackages.LoaderVersion(game);
  var oldTemplate=Path.Combine(temp,"old.tmod");archive.Entries.Single(e=>e.FullName.EndsWith("Assets/Bridge/"+asset)).ExtractToFile(oldTemplate);
  string original=Path.Combine(temp,".pocket-PocketUIBridge.tmod");PortableBridge.Prepare(oldTemplate,temp,loader,original);
  string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
  var hashes=new[]{Path.GetFileName(game),"TerrariaHooks.dll","LegacyTextureStreaming.dll",".pocket-PocketUIBridge.tmod"}.ToDictionary(n=>n,n=>Hash(Path.Combine(temp,n)));
  File.WriteAllText(Path.Combine(temp,".pocket-bridge-runtime.json"),JsonSerializer.Serialize(new{loader,portableSchema=1,files=hashes}));
  string upgraded=PocketBridgePackages.Select(repo,loader,game);
  if(upgraded==original)throw new Exception("Old private bridge not refreshed");
  foreach(var file in hashes)if(Hash(Path.Combine(temp,file.Key))!=file.Value)throw new Exception("Existing runtime/private bridge changed");
  byte[] Dll(string path) {
   using var r=new BinaryReader(File.OpenRead(path));r.ReadBytes(4);r.ReadString();r.ReadBytes(276);var payload=r.ReadBytes(r.ReadInt32());using var p=new BinaryReader(new MemoryStream(payload));p.ReadString();p.ReadString();int count=p.ReadInt32();var files=new List<(string,int)>();for(int i=0;i<count;i++){string n=p.ReadString();int length=p.ReadInt32();if(length!=p.ReadInt32())throw new Exception("Compressed fixture");files.Add((n,length));}foreach(var(n,size)in files){var bytes=p.ReadBytes(size);if(n.EndsWith(".dll"))return bytes;}throw new Exception("No assembly");
  }
  using var before=AssemblyDefinition.ReadAssembly(new MemoryStream(Dll(original)));using var after=AssemblyDefinition.ReadAssembly(new MemoryStream(Dll(upgraded)));
  var a=before.MainModule.Types.Single(t=>t.Methods.Any(m=>m.Name=="DrawNativeOptions"));var b=after.MainModule.Types.Single(t=>t.FullName==a.FullName);
  if(!b.Methods.Any(m=>m.Name=="OwnsNativePauseAt")||!b.Fields.Any(f=>f.Name=="nativePauseHandoffUntil"))throw new Exception("Pause connector missing");
  string Body(TypeDefinition type,string name)=>string.Join("\n",type.Methods.Single(m=>m.Name==name).Body.Instructions.Select(i=>i.OpCode.Code+":"+i.Operand));
  foreach(var method in new[]{"DrawSourceInventory","DrawSourcePvp","DrawSourceCrafting"})if(Body(a,method)!=Body(b,method))throw new Exception("Unrelated UI changed: "+method);
  var paths=new Dictionary<string,string>();
  foreach(var file in Directory.EnumerateFiles(temp,"*.dll"))paths.TryAdd(Path.GetFileNameWithoutExtension(file),file);
  if(Directory.Exists(Path.Combine(temp,"Libraries")))foreach(var file in Directory.EnumerateFiles(Path.Combine(temp,"Libraries"),"*.dll",SearchOption.AllDirectories).OrderBy(p=>p.Length))paths.TryAdd(Path.GetFileNameWithoutExtension(file),file);
  paths[AssemblyName.GetAssemblyName(game).Name!]=game;
  var context=new PauseContext(paths);
  try {
   var compiled=context.LoadFromStream(new MemoryStream(Dll(upgraded)));
   var type=compiled.GetType(a.FullName,true)!;
   foreach(var name in new[]{"BeginNativePauseHandoff","OwnsNativePauseAt","DrawNativeOptions","SourceOptionsOpened","PollNativeUi"})RuntimeHelpers.PrepareMethod(type.GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.MethodHandle);
  } finally {context.Unload();}
  var stamp=DateTime.UtcNow.AddDays(-1);File.SetLastWriteTimeUtc(upgraded,stamp);PocketBridgePackages.Select(repo,loader,game);if(File.GetLastWriteTimeUtc(upgraded)!=stamp)throw new Exception("Cache retry rewrote package");
  File.AppendAllText(upgraded,"damaged");PocketBridgePackages.Select(repo,loader,game);using var repaired=AssemblyDefinition.ReadAssembly(new MemoryStream(Dll(upgraded)));
  Console.WriteLine($"PASS cached {loader}: pause connector refresh/JIT, original runtime/UI retained, cache reuse and corrupt-cache regeneration");
 } finally {Directory.Delete(temp,true);}
}
namespace RotatingArtLauncher {internal static class TModLoaderCompatibility {internal const string ProfileFile=".ral-tmodloader";internal static bool IsLegacy(string path)=>Path.GetFileName(path)=="tModLoader.Legacy.exe";}}

sealed class PauseContext(Dictionary<string,string> paths):AssemblyLoadContext(true) {
 protected override Assembly? Load(AssemblyName name)=>paths.TryGetValue(name.Name!,out var path)?LoadFromAssemblyPath(path):null;
}
