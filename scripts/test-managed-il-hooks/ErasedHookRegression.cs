using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Reflection;
internal static class ErasedHookRegression
{
    internal static void Run()
    {
        using var image=AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("tModLoader",new Version(1,0)),"tModLoader",ModuleKind.Dll);
        var m=image.MainModule;
        var owner=new TypeDefinition("Fixture","Sound",Mono.Cecil.TypeAttributes.Public|Mono.Cecil.TypeAttributes.Class,m.TypeSystem.Object);m.Types.Add(owner);
        var value=new TypeDefinition("","Defaults",Mono.Cecil.TypeAttributes.NestedPrivate|Mono.Cecil.TypeAttributes.Sealed|Mono.Cecil.TypeAttributes.SequentialLayout,m.ImportReference(typeof(ValueType)));owner.NestedTypes.Add(value);
        var number=new FieldDefinition("Number",Mono.Cecil.FieldAttributes.Public,m.TypeSystem.Int32);value.Fields.Add(number);
        var original=new MethodDefinition("<RALOriginal>Create",Mono.Cecil.MethodAttributes.Public|Mono.Cecil.MethodAttributes.Static,m.TypeSystem.Int32);original.Parameters.Add(new ParameterDefinition(value));owner.Methods.Add(original);
        var il=original.Body.GetILProcessor();il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Ldfld,number);il.Emit(OpCodes.Ret);
        var callback=new TypeDefinition("Fixture","Callback",Mono.Cecil.TypeAttributes.Public|Mono.Cecil.TypeAttributes.Sealed,m.ImportReference(typeof(MulticastDelegate)));m.Types.Add(callback);
        var ctor=new MethodDefinition(".ctor",Mono.Cecil.MethodAttributes.Public|Mono.Cecil.MethodAttributes.SpecialName|Mono.Cecil.MethodAttributes.RTSpecialName,m.TypeSystem.Void){ImplAttributes=Mono.Cecil.MethodImplAttributes.Runtime};ctor.Parameters.Add(new ParameterDefinition(m.TypeSystem.Object));ctor.Parameters.Add(new ParameterDefinition(m.TypeSystem.IntPtr));callback.Methods.Add(ctor);
        var callbackInvoke=new MethodDefinition("Invoke",Mono.Cecil.MethodAttributes.Public|Mono.Cecil.MethodAttributes.Virtual|Mono.Cecil.MethodAttributes.NewSlot,m.TypeSystem.Int32){ImplAttributes=Mono.Cecil.MethodImplAttributes.Runtime};callbackInvoke.Parameters.Add(new ParameterDefinition(m.ImportReference(typeof(ValueType))));callback.Methods.Add(callbackInvoke);
        var chain=new FieldDefinition("Chain",Mono.Cecil.FieldAttributes.Public|Mono.Cecil.FieldAttributes.Static,callback);owner.Fields.Add(chain);
        var wrapper=new MethodDefinition("Create",Mono.Cecil.MethodAttributes.Public|Mono.Cecil.MethodAttributes.Static,m.TypeSystem.Int32);wrapper.Parameters.Add(new ParameterDefinition(value));owner.Methods.Add(wrapper);
        il=wrapper.Body.GetILProcessor();var fallback=Instruction.Create(OpCodes.Pop);il.Emit(OpCodes.Ldsfld,chain);il.Emit(OpCodes.Dup);il.Emit(OpCodes.Brfalse,fallback);il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Callvirt,callbackInvoke);il.Emit(OpCodes.Ret);il.Append(fallback);il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Call,original);il.Emit(OpCodes.Ret);
        var bridge=new TypeDefinition("","<RALHook>Fixture",Mono.Cecil.TypeAttributes.NestedPrivate|Mono.Cecil.TypeAttributes.Class,m.TypeSystem.Object);owner.NestedTypes.Add(bridge);
        var trampoline=new MethodDefinition("Original",Mono.Cecil.MethodAttributes.Public|Mono.Cecil.MethodAttributes.Static,m.TypeSystem.Int32);trampoline.Parameters.Add(new ParameterDefinition(m.ImportReference(typeof(ValueType))));bridge.Methods.Add(trampoline);il=trampoline.Body.GetILProcessor();il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Call,original);il.Emit(OpCodes.Ret);
        var first=PortableBridge.RepairModernErasedHookArguments(m);var second=PortableBridge.RepairModernErasedHookArguments(m);if(first!=2||second!=0)throw new Exception($"Erased hook repair missing or not idempotent: {first}, {second}, value={value.IsValueType}");
        using var bytes=new MemoryStream();image.Write(bytes);
        var loaded=System.Reflection.Assembly.Load(bytes.ToArray());var type=loaded.GetType("Fixture.Sound")!;var structType=type.GetNestedType("Defaults",BindingFlags.NonPublic)!;var arg=Activator.CreateInstance(structType)!;structType.GetField("Number")!.SetValue(arg,17);
        int Call()=> (int)type.GetMethod("Create")!.Invoke(null,[arg])!;
        if(Call()!=17)throw new Exception("Original fallback changed");
        Func<ValueType,int> handler=v=>(int)v.GetType().GetField("Number")!.GetValue(v)!+2;
        type.GetField("Chain")!.SetValue(null,Delegate.CreateDelegate(loaded.GetType("Fixture.Callback")!,handler.Target,handler.Method));
        if(Call()!=19)throw new Exception("Boxed hook dispatch failed");
        if((int)type.GetNestedType("<RALHook>Fixture",BindingFlags.NonPublic)!.GetMethod("Original")!.Invoke(null,[arg])! !=17)throw new Exception("Original trampoline unboxing failed");
        image.Name.Name="tModLoader.Legacy";if(PortableBridge.RepairModernErasedHookArguments(m)!=0)throw new Exception("Legacy changed");
        Console.WriteLine("PASS CoreCLR erased struct hooks: fallback, boxed delegate, unboxed original, idempotence, Legacy exclusion");
    }
}
