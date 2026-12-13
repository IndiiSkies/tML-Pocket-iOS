using System.Reflection;
using System.Runtime.Loader;
using System.Linq.Expressions;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using Mono.Cecil;
using RotatingArtLauncher;
if(args.Length==3&&args[0]=="--inspect") {
 foreach(var p in args.Skip(1)){using var a=AssemblyDefinition.ReadAssembly(p);Console.WriteLine(p);foreach(var m in a.MainModule.GetMemberReferences().OfType<MethodReference>().Where(m=>m.Name=="get_Logger"))Console.WriteLine(m.FullName+" / "+m.ReturnType.Scope);foreach(var t in a.MainModule.GetTypes().Where(t=>t.Name=="AssemblyRedirects"||t.Name.Contains("LoadContext")))foreach(var m in t.Methods.Where(m=>m.Name==".cctor"||m.Name=="Load"))foreach(var instruction in m.Body.Instructions)Console.WriteLine(instruction);
 var mod=a.MainModule.GetType("Terraria.ModLoader.Mod");if(mod!=null)foreach(var m in mod.Methods.Where(m=>m.Name=="get_Logger"))Console.WriteLine(m.FullName+" / "+m.ReturnType.Scope);}return;
}
if(args.Length!=1)throw new Exception("Pass a prepared modern runtime directory.");
var root=Path.GetFullPath(args[0]);var temp=Path.Combine(Path.GetTempPath(),"modern-hooks-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
try {
 foreach(var name in new[]{"tModLoader.dll","TerrariaHooks.dll","LegacyTextureStreaming.dll","log4net.dll",".pocket-bridge-runtime.json"})File.Copy(Path.Combine(root,name),Path.Combine(temp,name));
 Directory.CreateSymbolicLink(Path.Combine(temp,"Libraries"),Path.Combine(root,"Libraries"));
 foreach(var name in new[]{"managed-hooks.txt","unsupported-hooks.txt"})if(File.Exists(Path.Combine(root,name)))File.Copy(Path.Combine(root,name),Path.Combine(temp,name));
 var gameFile=Path.Combine(temp,"tModLoader.dll");
 var names=new[]{"tModLoader.dll","TerrariaHooks.dll","LegacyTextureStreaming.dll","log4net.dll"};var originals=names.ToDictionary(n=>n,n=>File.ReadAllBytes(Path.Combine(temp,n)));var originalMarker=File.ReadAllText(Path.Combine(temp,".pocket-bridge-runtime.json"));
 PocketModernManagedHooks.Prepare(Path.Combine(temp,"tModLoader.Legacy.exe"));
 File.WriteAllBytes(Path.Combine(temp,"LegacyTextureStreaming.dll"),new byte[]{1,2,3});try{PocketModernManagedHooks.Prepare(gameFile);throw new Exception("Tampered runtime accepted");}catch(IOException){}
 if(!originals["tModLoader.dll"].AsSpan().SequenceEqual(File.ReadAllBytes(gameFile)))throw new Exception("Failed verification changed game");File.WriteAllBytes(Path.Combine(temp,"LegacyTextureStreaming.dll"),originals["LegacyTextureStreaming.dll"]);
 PocketModernManagedHooks.Prepare(gameFile);
 // Recreate a checkpoint after the first committed file, before marker replacement.
 var tx=Path.Combine(temp,".pocket-managed-hooks-upgrade");var output=Path.Combine(tx,"output");Directory.CreateDirectory(output);var targetHashes=new JsonObject();var sourceHashes=new JsonObject();
 string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
 foreach(var n in names){File.Copy(Path.Combine(temp,n),Path.Combine(output,n));targetHashes[n]=Hash(File.ReadAllBytes(Path.Combine(output,n)));sourceHashes[n]=Hash(originals[n]);if(n!="tModLoader.dll")File.WriteAllBytes(Path.Combine(temp,n),originals[n]);}
 foreach(var n in new[]{"managed-hooks.txt","unsupported-hooks.txt"})File.Copy(Path.Combine(temp,n),Path.Combine(output,n));
 File.Copy(Path.Combine(temp,".pocket-bridge-runtime.json"),Path.Combine(tx,"marker.json"));File.WriteAllText(Path.Combine(temp,".pocket-bridge-runtime.json"),originalMarker);
 File.WriteAllText(Path.Combine(tx,"commit.json"),new JsonObject{["source"]=sourceHashes,["target"]=targetHashes,["markerHash"]=Hash(File.ReadAllBytes(Path.Combine(tx,"marker.json")))}.ToJsonString());
 PocketModernManagedHooks.Prepare(gameFile);if(Directory.Exists(tx))throw new Exception("Interrupted migration not completed");

 var first=SHA256.HashData(File.ReadAllBytes(gameFile));PocketModernManagedHooks.Prepare(gameFile);if(!first.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(gameFile))))throw new Exception("Not idempotent");
 var data=JsonNode.Parse(File.ReadAllText(Path.Combine(temp,".pocket-bridge-runtime.json")))!;var keys=data["hooks"]!.AsArray().Select(n=>n!.ToString()).ToArray();
 if(keys.Length<1000||!keys.Contains("Terraria.On_Player::ChatColor"))throw new Exception("Incomplete managed hook surface");
 var paths=new Dictionary<string,string>();foreach(var p in Directory.EnumerateFiles(Path.Combine(root,"Libraries"),"*.dll",SearchOption.AllDirectories).Where(p=>!p.Contains("/ref/",StringComparison.Ordinal)).OrderBy(p=>p.Length))paths.TryAdd(Path.GetFileNameWithoutExtension(p),p);
 foreach(var file in Directory.EnumerateFiles(Path.Combine(root,"Libraries"),"Steamworks.NET.dll",SearchOption.AllDirectories).Where(p=>p.Contains("/runtimes/osx/",StringComparison.Ordinal)))paths["Steamworks.NET"]=file;
 foreach(var file in Directory.EnumerateFiles(root,"*.dll"))paths[Path.GetFileNameWithoutExtension(file)]=file;
 foreach(var name in new[]{"tModLoader","TerrariaHooks","LegacyTextureStreaming","log4net"})paths[name]=Path.Combine(temp,name+".dll");
 var context=new Context(paths);var game=context.LoadFromAssemblyPath(gameFile);var hooks=context.LoadFromAssemblyPath(paths["TerrariaHooks"]);
 using(var meta=AssemblyDefinition.ReadAssembly(gameFile))foreach(var t in meta.MainModule.Types.Where(t=>t.Name.StartsWith("<RALPreparedHooks")))game.GetType(t.FullName)!.GetMethod("Register",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,null);
 GameSharedDependencies.Bind(game);
 if(game.GetType("Terraria.ModLoader.Core.AssemblyManager+AssemblyRedirects")?.GetField("_redirects",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)?.GetValue(null) is System.Collections.IDictionary map) {
  var loggerType=game.GetType("Terraria.ModLoader.Mod")!.GetProperty("Logger")!.PropertyType;
  if(!ReferenceEquals(map["log4net"],loggerType.Assembly))throw new Exception("Mod logger was not bound to the actual game API type");
 }else Console.WriteLine("Older loader has no redirect map; existing resolver preserved");
 int subscriptions=0;
 foreach(var key in keys) {
  var pair=key.Split("::");var evt=hooks.GetType(pair[0])!.GetEvent(pair[1])!;var signature=evt.EventHandlerType!.GetMethod("Invoke")!;
  var method=new System.Reflection.Emit.DynamicMethod("Probe",signature.ReturnType,signature.GetParameters().Select(p=>p.ParameterType).ToArray(),typeof(Counter).Module,true);
  var il=method.GetILGenerator();if(signature.ReturnType!=typeof(void)) {if(signature.ReturnType.IsByRef||signature.ReturnType.IsPointer){il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4_0);il.Emit(System.Reflection.Emit.OpCodes.Conv_U);}else{var local=il.DeclareLocal(signature.ReturnType);il.Emit(System.Reflection.Emit.OpCodes.Ldloca,local);il.Emit(System.Reflection.Emit.OpCodes.Initobj,signature.ReturnType);il.Emit(System.Reflection.Emit.OpCodes.Ldloc,local);}}il.Emit(System.Reflection.Emit.OpCodes.Ret);
  var callback=method.CreateDelegate(evt.EventHandlerType);
  evt.AddEventHandler(null,callback);evt.RemoveEventHandler(null,callback);subscriptions++;
 }
 var hero=hooks.GetType("Terraria.On_Player")!.GetEvent("ChatColor")!;var invoke=hero.EventHandlerType!.GetMethod("Invoke")!;
 var ps=invoke.GetParameters().Select(p=>Expression.Parameter(p.ParameterType)).ToArray();
 var call=Expression.Call(typeof(Counter).GetMethod("Hit")!);var body=Expression.Block(call,Expression.Default(invoke.ReturnType));var handler=Expression.Lambda(hero.EventHandlerType,body,ps).Compile();hero.AddEventHandler(null,handler);
 var player=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(game.GetType("Terraria.Player")!);game.GetType("Terraria.Player")!.GetMethod("ChatColor",BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(player,null);
 if(Counter.Count!=1)throw new Exception("Player.ChatColor did not execute managed hook");
 var chained=Expression.Lambda(hero.EventHandlerType,Expression.Block(call,Expression.Invoke(ps[0],ps.Skip(1))),ps).Compile();hero.AddEventHandler(null,chained);
 game.GetType("Terraria.Player")!.GetMethod("ChatColor",BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(player,null);
 if(Counter.Count!=3)throw new Exception("Multiple mod hooks did not chain through orig");hero.RemoveEventHandler(null,chained);hero.RemoveEventHandler(null,handler);
 var helper=context.LoadFromAssemblyPath(paths["LegacyTextureStreaming"]);var slot=helper.GetType("LegacyTextureStreaming.ManagedHookSlot")!.GetMethod("For")!.Invoke(null,new object[]{"Terraria.On_Player::ChatColor"})!;
 if(slot.GetType().GetProperty("Current")!.GetValue(slot)!=null)throw new Exception("Removing hooks did not restore original path");

 Console.WriteLine($"PASS {subscriptions} real managed hook subscriptions, ChatColor invocation, migration, integrity and idempotence");
 using var metadata=AssemblyDefinition.ReadAssembly(gameFile);var logger=metadata.MainModule.GetType("Terraria.ModLoader.Mod").Methods.FirstOrDefault(m=>m.Name=="get_Logger");Console.WriteLine("Runtime Logger: "+logger?.FullName+" / "+logger?.ReturnType.Scope);
 context.Unload();
}finally{Directory.Delete(temp,true);}
public static class Counter{public static int Count;public static void Hit()=>Count++;}
sealed class Context(Dictionary<string,string> paths):AssemblyLoadContext(true){protected override Assembly? Load(AssemblyName name){if(!paths.TryGetValue(name.Name!,out var p))return null;if(name.Name=="Steamworks.NET"){var bytes=File.ReadAllBytes(p);int offset=BitConverter.ToInt32(bytes,0x3c)+4;if(BitConverter.ToUInt16(bytes,offset)==0x8664){bytes[offset]=0x64;bytes[offset+1]=0xaa;return LoadFromStream(new MemoryStream(bytes));}}return LoadFromAssemblyPath(p);}}
namespace RotatingArtLauncher{internal static class TModLoaderCompatibility{internal static bool IsLegacy(string path)=>Path.GetFileName(path)=="tModLoader.Legacy.exe";}}
