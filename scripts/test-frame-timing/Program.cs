using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Reflection;
static byte[] Fixture(string name) {
 using var a=AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name,new Version(1,0)),name,ModuleKind.Dll);
 var module=a.MainModule;var type=new TypeDefinition("Terraria","Main",Mono.Cecil.TypeAttributes.Public|Mono.Cecil.TypeAttributes.Abstract|Mono.Cecil.TypeAttributes.Sealed,module.TypeSystem.Object);module.Types.Add(type);
 var hits=new FieldDefinition("Hits",Mono.Cecil.FieldAttributes.Public|Mono.Cecil.FieldAttributes.Static,module.TypeSystem.Int32);type.Fields.Add(hits);
 var update=new MethodDefinition("DoUpdate",Mono.Cecil.MethodAttributes.Public|Mono.Cecil.MethodAttributes.Static,module.TypeSystem.Void);update.Parameters.Add(new ParameterDefinition(module.TypeSystem.Boolean));type.Methods.Add(update);
 var il=update.Body.GetILProcessor();var exit=Instruction.Create(OpCodes.Ret);
 il.Append(Instruction.Create(OpCodes.Ldarg_0));il.Append(Instruction.Create(OpCodes.Brfalse,exit));il.Append(Instruction.Create(OpCodes.Ldc_I4_1));il.Append(Instruction.Create(OpCodes.Stsfld,hits));il.Append(Instruction.Create(OpCodes.Ret));il.Append(exit);
 using var stream=new MemoryStream();a.Write(stream);return stream.ToArray();
}
foreach(var modern in new[]{true,false}) {
 var bytes=PortableBridge.PrepareIlAssembly(Fixture(modern?"tModLoader":"Terraria"));
 using(var a=AssemblyDefinition.ReadAssembly(new MemoryStream(bytes))) {
 var ends=a.MainModule.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Count(i=>i.Operand is MethodReference call&&call.DeclaringType.FullName=="PocketRuntime.FramePerformance"&&call.Name=="End");
 if(ends!=(modern?2:0))throw new Exception("Timing must cover both exits, modern only");
 }
 if(!PortableBridge.PrepareIlAssembly(bytes).SequenceEqual(bytes))throw new Exception("Timing preparation is not idempotent");
 var assembly=System.Reflection.Assembly.Load(bytes);var main=assembly.GetType("Terraria.Main")!;var method=main.GetMethod("DoUpdate")!;
 method.Invoke(null,[false]);if((int)main.GetField("Hits")!.GetValue(null)!=0)throw new Exception("Branch behavior changed");
 method.Invoke(null,[true]);if((int)main.GetField("Hits")!.GetValue(null)!=1)throw new Exception("Fallthrough behavior changed");
}
Console.WriteLine("PASS timing covers both return paths, preserves execution, and excludes Legacy");

if(args.Length>=1) {
 using var resolver=new DefaultAssemblyResolver();
 resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
 if(args.Length>1){resolver.AddSearchDirectory(args[1]);foreach(var directory in Directory.EnumerateDirectories(args[1],"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(directory);}
 using var actual=AssemblyDefinition.ReadAssembly(args[0],new ReaderParameters{AssemblyResolver=resolver});
 var patch=typeof(PortableBridge).GetMethod("AddModernFrameTiming",BindingFlags.Static|BindingFlags.NonPublic)!;
 int n=(int)patch.Invoke(null,[actual.MainModule])!;
 var timed=actual.MainModule.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody&&m.Body.Instructions.Any(i=>i.Operand is MethodReference r&&r.DeclaringType.FullName=="PocketRuntime.FramePerformance"));
 foreach(var m in timed)Console.WriteLine("TIMED "+m.FullName);
 if(n<2)throw new Exception("Modern update/draw targets missing");
 using var stream=new MemoryStream();actual.Write(stream);if(args.Length>2){using var output=new FileStream(args[2],FileMode.CreateNew);stream.Position=0;stream.CopyTo(output);}
 Console.WriteLine("PASS actual game timing rewrite: "+n+" sections");
}
