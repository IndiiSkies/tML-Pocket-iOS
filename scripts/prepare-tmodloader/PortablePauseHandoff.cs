using Mono.Cecil;
using Mono.Cecil.Cil;

public static partial class PortableBridge
{
    // Refresh only the shared native pause connector in an already-adapted
    // private bridge. Keep its version-specific UI, hooks and runtime intact.
    public static void UpgradePauseHandoff(string template,string root,string loader,string output)
    {
        var fresh=ReadPackage(template);
        var installed=ReadPackage(Path.Combine(root,".pocket-PocketUIBridge.tmod"));
        static string Dll(Dictionary<string,byte[]> entries)=>entries.ContainsKey("PocketUIBridge.dll")?"PocketUIBridge.dll":"PocketUIBridge.All.dll";
        using var source=AssemblyDefinition.ReadAssembly(new MemoryStream(fresh.Entries[Dll(fresh.Entries)]));
        using var target=AssemblyDefinition.ReadAssembly(new MemoryStream(installed.Entries[Dll(installed.Entries)]));
        var from=source.MainModule.Types.Single(t=>t.Methods.Any(m=>m.Name=="DrawNativeOptions"));
        var into=target.MainModule.Types.Single(t=>t.FullName==from.FullName);
        var module=target.MainModule;
        if(!into.Fields.Any(f=>f.Name=="nativePauseHandoffUntil"))into.Fields.Add(new FieldDefinition("nativePauseHandoffUntil",FieldAttributes.Private,module.TypeSystem.Int64));
        string[] names=["BeginNativePauseHandoff","OwnsNativePauseAt","DrawNativeOptions","SourceOptionsOpened"];
        foreach(var method in from.Methods.Where(m=>names.Contains(m.Name))) {
            if(into.Methods.Any(m=>m.Name==method.Name))continue;
            var added=new MethodDefinition(method.Name,method.Attributes,module.ImportReference(method.ReturnType));
            foreach(var parameter in method.Parameters)added.Parameters.Add(new ParameterDefinition(parameter.Name,parameter.Attributes,module.ImportReference(parameter.ParameterType)));
            into.Methods.Add(added);
        }
        foreach(var method in from.Methods.Where(m=>names.Contains(m.Name))) {
            var replacement=into.Methods.Single(m=>m.Name==method.Name);
            replacement.Body=new MethodBody(replacement){InitLocals=method.Body.InitLocals,MaxStackSize=method.Body.MaxStackSize};
            if(method.Body.ExceptionHandlers.Count!=0)throw new IOException("Unexpected native pause connector exception handlers.");
            foreach(var variable in method.Body.Variables)replacement.Body.Variables.Add(new VariableDefinition(module.ImportReference(variable.VariableType)));
            var instructions=method.Body.Instructions.ToDictionary(i=>i,i=>Instruction.Create(OpCodes.Nop));
            foreach(var instruction in method.Body.Instructions) {
                var copy=instructions[instruction];copy.OpCode=instruction.OpCode;
                copy.Operand=instruction.Operand switch {
                    Instruction i=>instructions[i],Instruction[] items=>items.Select(i=>instructions[i]).ToArray(),
                    VariableDefinition v=>replacement.Body.Variables[v.Index],
                    ParameterDefinition p=>replacement.Parameters[p.Index],
                    FieldReference f when f.DeclaringType.FullName==from.FullName=>into.Fields.Single(x=>x.Name==f.Name),
                    MethodReference m when m.DeclaringType.FullName==from.FullName=>into.Methods.Single(x=>x.Name==m.Name&&x.Parameters.Count==m.Parameters.Count),
                    FieldReference f=>module.ImportReference(f),MethodReference m=>module.ImportReference(m),
                    TypeReference t=>module.ImportReference(t),var other=>other
                };
                replacement.Body.Instructions.Add(copy);
            }
        }
        // The bridge's own entry points also reserve before opening options,
        // even if the touch lease has not arrived (for example fancy-UI return).
        var begin=into.Methods.Single(m=>m.Name=="BeginNativePauseHandoff");
        foreach(var method in into.Methods.Where(m=>!m.IsStatic&&m.HasBody)) {
            foreach(var call in method.Body.Instructions.Where(i=>i.Operand is MethodReference m&&m.DeclaringType.FullName=="Terraria.IngameOptions"&&m.Name=="Open").ToArray()) {
                if(call.Previous?.Operand is MethodReference prior&&prior.Name==begin.Name&&prior.DeclaringType.FullName==into.FullName)continue;
                var il=method.Body.GetILProcessor();var reserve=Instruction.Create(OpCodes.Ldarg_0);
                // Branches targeting the old Open must include the reservation.
                foreach(var instruction in method.Body.Instructions) {
                    if(instruction.Operand==call)instruction.Operand=reserve;
                    else if(instruction.Operand is Instruction[] targets)for(int i=0;i<targets.Length;i++)if(targets[i]==call)targets[i]=reserve;
                }
                foreach(var handler in method.Body.ExceptionHandlers) {
                    if(handler.TryStart==call)handler.TryStart=reserve;if(handler.TryEnd==call)handler.TryEnd=reserve;
                    if(handler.HandlerStart==call)handler.HandlerStart=reserve;if(handler.HandlerEnd==call)handler.HandlerEnd=reserve;
                    if(handler.FilterStart==call)handler.FilterStart=reserve;
                }
                il.InsertBefore(call,reserve);il.InsertBefore(call,Instruction.Create(OpCodes.Call,begin));
                foreach(var instruction in method.Body.Instructions)instruction.OpCode=instruction.OpCode.Code switch {
                    Code.Br_S=>OpCodes.Br,Code.Brfalse_S=>OpCodes.Brfalse,Code.Brtrue_S=>OpCodes.Brtrue,
                    Code.Beq_S=>OpCodes.Beq,Code.Bge_S=>OpCodes.Bge,Code.Bge_Un_S=>OpCodes.Bge_Un,
                    Code.Bgt_S=>OpCodes.Bgt,Code.Bgt_Un_S=>OpCodes.Bgt_Un,Code.Ble_S=>OpCodes.Ble,
                    Code.Ble_Un_S=>OpCodes.Ble_Un,Code.Blt_S=>OpCodes.Blt,Code.Blt_Un_S=>OpCodes.Blt_Un,
                    Code.Bne_Un_S=>OpCodes.Bne_Un,Code.Leave_S=>OpCodes.Leave,_=>instruction.OpCode
                };
                method.Body.MaxStackSize=Math.Max(1,method.Body.MaxStackSize);
            }
        }
        using(var bytes=new MemoryStream()){target.Write(bytes,new WriterParameters{DeterministicMvid=true});installed.Entries[Dll(installed.Entries)]=bytes.ToArray();}
        var merged=output+".source";
        try {
            WritePackage(installed.Name,installed.Version,installed.Entries,loader,merged);
            // Verify every actual target member and rebind assembly identities
            // using the same path as initial preparation, before installing it.
            Prepare(merged,root,loader,output);
        } finally {File.Delete(merged);}
    }
}
