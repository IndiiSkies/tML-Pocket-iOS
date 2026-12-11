using System.Reflection;
using System.Runtime.Loader;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text.Json;
using RotatingArtLauncher;
if(args.Length!=3)throw new ArgumentException("Usage: <prepared modern game> <official modern reference> <checkout/bundle>");
string prepared=Path.GetFullPath(args[0]),reference=Path.GetFullPath(args[1]),bundle=Path.GetFullPath(args[2]);
string temp=Path.Combine(Path.GetTempPath(),"pocket-modern-bridge-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
try {
 foreach(var name in new[]{"tModLoader.dll","LegacyTextureStreaming.dll"})File.Copy(Path.Combine(prepared,name),Path.Combine(temp,name));
 var hooksSource=Path.Combine(temp,"Libraries/TerrariaHooks/0.0.0.0");Directory.CreateDirectory(hooksSource);File.Copy(Path.Combine(reference,"Libraries/TerrariaHooks/0.0.0.0/TerrariaHooks.dll"),Path.Combine(hooksSource,"TerrariaHooks.dll"));
 if(File.Exists(Path.Combine(prepared,".pocket-bridge-runtime.json"))) {
  File.Copy(Path.Combine(prepared,".pocket-bridge-runtime.json"),Path.Combine(temp,".pocket-bridge-runtime.json"));
  File.Copy(Path.Combine(prepared,"TerrariaHooks.dll"),Path.Combine(temp,"TerrariaHooks.dll"));
 }
 string gamePath=Path.Combine(temp,"tModLoader.dll");
 if(PocketBridgePackages.LoaderVersion(gamePath)!="2026.3.3.0")throw new Exception("Detected Terraria assembly version instead of loader build");
 string package=PocketBridgePackages.Select(bundle,"2026.3.3.0");
 var originalGame=File.ReadAllBytes(gamePath);var helperPath=Path.Combine(temp,"LegacyTextureStreaming.dll");var originalHelper=File.ReadAllBytes(helperPath);
 File.WriteAllBytes(helperPath,new byte[]{1,2,3});
 try{PocketModernBridgeRuntime.Prepare(gamePath,bundle,"2026.3.3.0");throw new Exception("Unrecognized runtime accepted");}catch(IOException){}
 if(!originalGame.AsSpan().SequenceEqual(File.ReadAllBytes(gamePath))||Directory.GetFiles(temp).Any(p=>Path.GetFileName(p).Contains(".dll.pocket-bridge-",StringComparison.Ordinal)))throw new Exception("Validation failure modified runtime or left staged files");
 File.WriteAllBytes(helperPath,originalHelper);
 PocketModernBridgeRuntime.Prepare(gamePath,bundle,"2026.3.3.0");
 using var manifest=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(bundle,"Assets/Bridge/2026.3.3.0/hud-runtime.json")));
 foreach(var file in manifest.RootElement.GetProperty("files").EnumerateArray()) {
  string path=Path.Combine(temp,file.GetProperty("file").GetString()!);string hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
  string wanted=file.GetProperty("target").GetString()!;
  if(File.Exists(Path.Combine(temp,".pocket-bridge-runtime.json"))) {using var preparedMarker=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(temp,".pocket-bridge-runtime.json")));wanted=preparedMarker.RootElement.GetProperty("files").GetProperty(file.GetProperty("file").GetString()!).GetString()!;}
  if(hash!=wanted)throw new Exception("Runtime upgrade output mismatch");
 }
 PocketModernBridgeRuntime.Prepare(gamePath,bundle,"2026.3.3.0"); // idempotence
 var paths=new Dictionary<string,string>();
 foreach(var path in Directory.EnumerateFiles(Path.Combine(reference,"Libraries"),"*.dll",SearchOption.AllDirectories).OrderBy(p=>p.Length))paths.TryAdd(Path.GetFileNameWithoutExtension(path),path);
 foreach(var name in new[]{"tModLoader","TerrariaHooks","LegacyTextureStreaming"})paths[name]=Path.Combine(temp,name+".dll");
 var context=new GameContext(paths);var game=context.LoadFromAssemblyPath(gamePath);
 var hooks=context.LoadFromAssemblyPath(paths["TerrariaHooks"]);
 // Check the generated managed hooks actually subscribe on this runtime,
 // without desktop native detours or launching a world.
 game.GetType("<RALPreparedHooks>")!.GetMethod("Register",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,null);
 int count=0;
 foreach(var entry in manifest.RootElement.GetProperty("hooks").EnumerateArray()) {
  string[] key=entry.GetString()!.Split("::");var evt=hooks.GetType(key[0])!.GetEvent(key[1])!;var type=evt.EventHandlerType!;var invoke=type.GetMethod("Invoke")!;
  var parameters=invoke.GetParameters().Select(p=>Expression.Parameter(p.ParameterType)).ToArray();
  var callback=Expression.Lambda(type,invoke.ReturnType==typeof(void)?Expression.Empty():Expression.Default(invoke.ReturnType),parameters).Compile();
  evt.AddEventHandler(null,callback);evt.RemoveEventHandler(null,callback);count++;
 }
 // Use this loader's own TMOD reader and assembly filename rules.
 var fileType=game.GetType("Terraria.ModLoader.Core.TmodFile")!;
 var tmod=Activator.CreateInstance(fileType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object?[]{package,null,null},null)!;
 using((IDisposable)fileType.GetMethod("Open")!.Invoke(tmod,null)!) {
  if(!fileType.GetMethod("HasFile")!.Invoke(tmod,new object[]{"PocketUIBridge.dll"})!.Equals(true))throw new Exception("Modern assembly entry missing");
  var bytes=(byte[])game.GetType("Terraria.ModLoader.Core.AssemblyManager")!.GetMethod("GetModAssembly",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.Invoke(null,new[]{tmod})!;
  var bridge=context.LoadFromStream(new MemoryStream(bytes));var types=bridge.GetTypes();
  if(types.Count(t=>t.BaseType?.FullName=="Terraria.ModLoader.Mod"&&t.Namespace=="PocketUIBridge")!=1||types.Single(t=>t.Name=="PocketUIBridgeSystem").BaseType?.Name!="ModSystem")throw new Exception("Modern lifecycle adapters missing");
  if(types.Single(t=>t.Name=="PocketInventoryPlayer").BaseType?.Name!="ModPlayer")throw new Exception("Player input adapter missing");
  types.Single(t=>t.Name=="PocketUIBridgeSystem").GetMethod("SourceWarn",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object?[]{"HUD fallback logger compatibility test",null});
 }
 Console.WriteLine($"PASS: actual modern loader version, package/hash/assembly reader, ModSystem/ModPlayer types, {count} real managed hook subscriptions, verified runtime upgrade and retry");
 context.Unload();
} finally {Directory.Delete(temp,true);}
sealed class GameContext(Dictionary<string,string> paths):AssemblyLoadContext(true) {
 protected override Assembly? Load(AssemblyName name) {
  if(paths.TryGetValue(name.Name!,out var path))return LoadFromAssemblyPath(path);
  return null;
 }
}
