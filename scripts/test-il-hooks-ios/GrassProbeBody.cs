using Mono.Cecil;
using Mono.Cecil.Cil;
internal static class GrassProbeBody {
 internal static void Copy(ModuleDefinition destination,string sourcePath) {
  using var source=AssemblyDefinition.ReadAssembly(sourcePath);
  var src=source.MainModule.GetType("Terraria.WorldGen").Methods.Single(m=>m.Name=="SpreadGrass");
  var dst=destination.GetType("Terraria.WorldGen").Methods.Single(m=>m.Name=="SpreadGrass");
  TypeReference Type(TypeReference t)=>destination.GetType(t.FullName)??destination.ImportReference(t);
  dst.Body=new MethodBody(dst){InitLocals=src.Body.InitLocals,MaxStackSize=src.Body.MaxStackSize};
  foreach(var v in src.Body.Variables)dst.Body.Variables.Add(new VariableDefinition(Type(v.VariableType)));
  var map=src.Body.Instructions.ToDictionary(i=>i,i=>Instruction.Create(OpCodes.Nop));
  foreach(var ins in src.Body.Instructions){var copy=map[ins];copy.OpCode=ins.OpCode;copy.Operand=ins.Operand switch {
   Instruction next=>map[next], Instruction[] branches=>branches.Select(i=>map[i]).ToArray(),
   VariableDefinition v=>dst.Body.Variables[v.Index],ParameterDefinition p=>dst.Parameters[p.Index],
   MethodReference m when destination.GetType(m.DeclaringType.FullName) is {} owner=>owner.Methods.Single(x=>x.FullName==m.FullName),
   MethodReference m=>destination.ImportReference(m),
   FieldReference f when destination.GetType(f.DeclaringType.FullName) is {} owner=>owner.Fields.Single(x=>x.Name==f.Name),
   FieldReference f=>destination.ImportReference(f),TypeReference t=>Type(t),_=>ins.Operand};dst.Body.Instructions.Add(copy);}
  foreach(var h in src.Body.ExceptionHandlers)dst.Body.ExceptionHandlers.Add(new ExceptionHandler(h.HandlerType){TryStart=map[h.TryStart],TryEnd=h.TryEnd==null?null:map[h.TryEnd],HandlerStart=map[h.HandlerStart],HandlerEnd=h.HandlerEnd==null?null:map[h.HandlerEnd],FilterStart=h.FilterStart==null?null:map[h.FilterStart],CatchType=h.CatchType==null?null:Type(h.CatchType)});
 }
}
