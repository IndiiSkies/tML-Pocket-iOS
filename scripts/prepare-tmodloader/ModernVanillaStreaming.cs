using Mono.Cecil.Rocks;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static partial class PortableBridge
{
    public static void PrepareModernVanillaStreaming(string source,string output)=>DesktopPatches.PrepareModernVanillaStreaming(source,output);
}
internal static partial class DesktopPatches
{
    internal static void PrepareModernVanillaStreaming(string source,string output)
    {
        if(File.Exists(output))throw new IOException("Use a new modern texture overlay file.");
        using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(source))!);
        resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
        using var fna=AssemblyDefinition.ReadAssembly(source,new ReaderParameters{AssemblyResolver=resolver});
        if(fna.MainModule.GetType("Microsoft.Xna.Framework.Graphics.Texture").Fields.Any(f=>f.Name=="deferredUpload"))throw new IOException("Modern FNA already contains deferred texture support.");
        // Reuse the existing, pixel-preserving XR mechanism. The source file is
        // untouched; this separately verified overlay is for modern runtimes only.
        PatchLegacyFnaDeferredTextures(fna.MainModule,modern:true);
        // Modern FNA always queues a native texture disposal. A placeholder (or
        // the temporary source after adoption) has no native handle to queue.
        var texture=fna.MainModule.GetType("Microsoft.Xna.Framework.Graphics.Texture");
        var dispose=texture.Methods.Single(m=>m.Name=="Dispose");
        var baseCall=dispose.Body.Instructions.Single(i=>i.Operand is MethodReference m&&m.Name=="Dispose"&&m.DeclaringType.FullName=="Microsoft.Xna.Framework.Graphics.GraphicsResource");
        var baseStart=baseCall.Previous.Previous;
        if(baseStart.OpCode!=OpCodes.Ldarg_0||baseCall.Previous.OpCode!=OpCodes.Ldarg_1)throw new IOException("Unsupported modern FNA disposal layout.");
        var first=dispose.Body.Instructions[3];var il=dispose.Body.GetILProcessor();
        foreach(var ins in new[]{Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,texture.Fields.Single(f=>f.Name=="texture")),Instruction.Create(OpCodes.Brfalse,baseStart)})il.InsertBefore(first,ins);
        PatchVanillaTextures(fna.MainModule);
        AddModernUpdateBurstLimit(fna.MainModule);
        // Modern helper preserves XNB metadata before first upload too. Legacy
        // binaries and their exact archived helper remain unchanged.
        var read=fna.MainModule.GetType("Microsoft.Xna.Framework.Content.Texture2DReader").Methods.Single(m=>m.Name=="Read");
        var call=read.Body.Instructions.Single(i=>i.Operand is MethodReference m&&m.Name=="TryRead");
        var owner=new GenericInstanceType(fna.MainModule.ImportReference(typeof(PocketRuntime.ModernVanillaTextures<>)));
        owner.GenericArguments.Add(fna.MainModule.GetType("Microsoft.Xna.Framework.Graphics.Texture2D"));
        var template=fna.MainModule.ImportReference(typeof(PocketRuntime.ModernVanillaTextures<>).GetMethod("TryRead")!);
        var forward=new MethodReference(template.Name,template.ReturnType,owner);foreach(var p in template.Parameters)forward.Parameters.Add(new ParameterDefinition(p.ParameterType));call.Operand=forward;
        fna.Write(output,new WriterParameters{DeterministicMvid=true});
    }
    private static void AddModernUpdateBurstLimit(ModuleDefinition module)
    {
        var tick = module.GetType("Microsoft.Xna.Framework.Game")?.Methods
            .SingleOrDefault(m => m.Name == "Tick" && m.HasBody && !m.HasParameters);
        if (tick == null) return;

        var il = tick.Body.GetILProcessor();
        var branches = tick.Body.Instructions.Where(i =>
            (i.OpCode == OpCodes.Brtrue || i.OpCode == OpCodes.Brtrue_S) &&
            i.Operand is Instruction target && target.Offset < i.Offset &&
            i.Previous?.Operand is MethodReference compare &&
            compare.DeclaringType.FullName == "System.TimeSpan" &&
            compare.Name == "op_GreaterThanOrEqual").ToArray();
        if (branches.Length != 1) return;

        var branch = branches[0];
        var update = tick.Body.Instructions.LastOrDefault(i =>
            i.Offset < branch.Offset && i.Operand is MethodReference call &&
            call.DeclaringType.FullName == "Microsoft.Xna.Framework.Game" &&
            call.Name == "Update");
        // Match the verified FNA layout: increment local 1 immediately before
        // AssertNotDisposed and the fixed-step Update call.
        if (update == null || tick.Body.Variables.Count <= 1 ||
            tick.Body.Variables[1].VariableType.MetadataType != MetadataType.Int32)
            return;
        var increment = update;
        for (int i = 0; i < 6; i++) increment = increment?.Previous;
        if (increment?.OpCode != OpCodes.Stloc_1 ||
            increment.Previous?.OpCode != OpCodes.Add ||
            increment.Previous.Previous?.OpCode != OpCodes.Ldc_I4_1 ||
            increment.Previous.Previous.Previous?.OpCode != OpCodes.Ldloc_1)
            return;

        tick.Body.SimplifyMacros();
        var loopStart = (Instruction)branch.Operand;
        var afterLoop = branch.Next;
        branch.OpCode = OpCodes.Brfalse;
        branch.Operand = afterLoop;
        var count = Instruction.Create(OpCodes.Ldloc_1);
        var yield = Instruction.Create(OpCodes.Call, module.ImportReference(
            typeof(PocketRuntime.FramePerformance).GetMethod(nameof(PocketRuntime.FramePerformance.ShouldYieldToDraw))!));
        il.InsertAfter(branch, count);
        il.InsertAfter(count, yield);
        il.InsertAfter(yield, Instruction.Create(OpCodes.Brfalse, loopStart));
    }
}
