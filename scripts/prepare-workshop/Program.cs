using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;
// SteamKit2 3.5.0 unconditionally asks Process.StartTime, unavailable on iOS.
// The value seeds job IDs. Use this client's creation time; keep its uniqueness
// counter, protocol, callbacks and all Workshop behavior unchanged.
var source=Path.GetFullPath(args[0]);var output=Path.GetFullPath(args[1]);
using var assembly=AssemblyDefinition.ReadAssembly(source);
if(assembly.Name.Name!="SteamKit2"||assembly.Name.Version!=new Version(3,5,0,0))throw new Exception("Expected SteamKit2 3.5.0");
var type=assembly.MainModule.Types.Single(t=>t.FullName=="SteamKit2.SteamClient");
var targets=type.Methods.Where(m=>m.IsConstructor&&m.HasBody).SelectMany(m=>m.Body.Instructions.Select(i=>(m,i)))
 .Where(p=>p.i.Operand is MethodReference r&&r.DeclaringType.FullName=="System.Diagnostics.Process"&&r.Name=="get_StartTime").ToArray();
if(targets.Length!=1)throw new Exception("SteamKit process clock call changed; review the iOS adaptation.");
var (method,call)=targets.Single();var il=method.Body.GetILProcessor();
call.OpCode=OpCodes.Pop;call.Operand=null;
il.InsertAfter(call,il.Create(OpCodes.Call,assembly.MainModule.ImportReference(typeof(DateTime).GetProperty(nameof(DateTime.UtcNow))!.GetMethod!)));
Directory.CreateDirectory(Path.GetDirectoryName(output)!);assembly.Write(output);
using var check=AssemblyDefinition.ReadAssembly(output);
if(check.MainModule.Types.Single(t=>t.FullName=="SteamKit2.SteamClient").Methods.Where(m=>m.IsConstructor&&m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i=>i.Operand is MethodReference r&&r.DeclaringType.FullName=="System.Diagnostics.Process"&&r.Name=="get_StartTime"))throw new Exception("Process clock probe remains");
Console.WriteLine("Prepared SteamKit iOS client clock; source SHA-256 "+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))));
