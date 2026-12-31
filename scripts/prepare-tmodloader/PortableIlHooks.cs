using Mono.Cecil;
using Mono.Cecil.Cil;
using PocketRuntime;
public static partial class PortableBridge
{
    public static void PrepareIlHooks(string gamePath,string detourPath,string output)
    {
        if(Directory.Exists(output))throw new IOException("Use a new IL overlay staging directory.");Directory.CreateDirectory(output);
        using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(gamePath)!);resolver.AddSearchDirectory(Path.GetDirectoryName(detourPath)!);
        var libraries=Path.Combine(Path.GetDirectoryName(gamePath)!,"Libraries");if(Directory.Exists(libraries))foreach(var directory in Directory.EnumerateDirectories(libraries,"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(directory);
        resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
        using var game=AssemblyDefinition.ReadAssembly(gamePath,new ReaderParameters{AssemblyResolver=resolver});using var detours=AssemblyDefinition.ReadAssembly(detourPath,new ReaderParameters{AssemblyResolver=resolver});
        static MethodReference Method(ModuleDefinition module,string name)=>module.ImportReference(typeof(ManagedILHooks).GetMethod(name)!);
        static void Forward(MethodDefinition method,string name){method.Body=new MethodBody(method);var il=method.Body.GetILProcessor();il.Append(Instruction.Create(OpCodes.Ldarg_0));il.Append(Instruction.Create(OpCodes.Ldarg_1));il.Append(Instruction.Create(OpCodes.Call,Method(method.Module,name)));il.Append(Instruction.Create(OpCodes.Ret));}
        var endpoints=detours.MainModule.GetType("MonoMod.RuntimeDetour.HookGen.HookEndpointManager")??throw new IOException("Missing HookEndpointManager.");
        foreach(var method in endpoints.Methods.Where(m=>m.Name is "Modify" or "Unmodify")) {
            if(!method.IsStatic||method.Parameters.Count!=2||method.Parameters[0].ParameterType.FullName!="System.Reflection.MethodBase"||method.Parameters[1].ParameterType.FullName!="System.Delegate")throw new IOException("Unsupported IL endpoint signature: "+method.FullName);
            Forward(method,method.Name);
        }
        var hook=detours.MainModule.GetType("MonoMod.RuntimeDetour.ILHook")??throw new IOException("Missing ILHook type.");
        foreach(var staticCtor in hook.Methods.Where(m=>m.IsConstructor&&m.IsStatic)){staticCtor.Body=new MethodBody(staticCtor);staticCtor.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));}
        foreach(var ctor in hook.Methods.Where(m=>m.IsConstructor&&!m.IsStatic)) {
            var source=ctor.Parameters.FirstOrDefault(p=>p.ParameterType.FullName.StartsWith("System.Reflection.Method",StringComparison.Ordinal)||p.ParameterType.FullName.StartsWith("System.Linq.Expressions.Expression",StringComparison.Ordinal));
            if(source==null){ctor.Body=new MethodBody(ctor);var bad=ctor.Body.GetILProcessor();bad.Append(Instruction.Create(OpCodes.Ldstr,"IL hooks require a managed method body."));bad.Append(Instruction.Create(OpCodes.Newobj,detours.MainModule.ImportReference(typeof(PlatformNotSupportedException).GetConstructor([typeof(string)])!)));bad.Append(Instruction.Create(OpCodes.Throw));continue;}
            var manip=ctor.Parameters.Single(p=>p.ParameterType.FullName=="MonoMod.Cil.ILContext/Manipulator");
            var config=ctor.Parameters.FirstOrDefault(p=>p.Name.Equals("config",StringComparison.OrdinalIgnoreCase));var factory=ctor.Parameters.FirstOrDefault(p=>p.Name.Equals("factory",StringComparison.OrdinalIgnoreCase));var apply=ctor.Parameters.FirstOrDefault(p=>p.ParameterType.MetadataType==MetadataType.Boolean);
            ctor.Body=new MethodBody(ctor);var il=ctor.Body.GetILProcessor();il.Append(Instruction.Create(OpCodes.Ldarg_0));il.Append(Instruction.Create(OpCodes.Call,detours.MainModule.ImportReference(typeof(object).GetConstructor(Type.EmptyTypes)!)));
            il.Append(Instruction.Create(OpCodes.Ldarg_0));il.Append(Instruction.Create(OpCodes.Ldarg,source));il.Append(Instruction.Create(OpCodes.Ldarg,manip));
            void Optional(ParameterDefinition? parameter){if(parameter==null)il.Append(Instruction.Create(OpCodes.Ldnull));else{il.Append(Instruction.Create(OpCodes.Ldarg,parameter));var value=parameter.ParameterType;if(value is ByReferenceType reference){value=reference.ElementType;il.Append(Instruction.Create(OpCodes.Ldobj,value));}if(value.IsValueType)il.Append(Instruction.Create(OpCodes.Box,value));}}
            Optional(config);Optional(factory);il.Append(apply==null?Instruction.Create(OpCodes.Ldc_I4_1):Instruction.Create(OpCodes.Ldarg,apply));il.Append(Instruction.Create(OpCodes.Call,Method(detours.MainModule,"Create")));il.Append(Instruction.Create(OpCodes.Ret));
        }
        foreach(var method in hook.Methods.Where(m=>!m.IsConstructor&&m.HasBody)) {
            string? forward=method.Name switch {"Apply"=>"Apply","Undo"=>"Undo","Free"=>"Dispose","Dispose"=>"Dispose","Finalize"=>"Finalized","CheckDisposed"=>"CheckDisposed","get_IsValid"=>"IsValid","get_IsApplied"=>"IsApplied","get_Index"=>"Index","get_MaxIndex"=>"MaxIndex","get_GlobalIndex"=>"GlobalIndex","get_Priority"=>"Priority","set_Priority"=>"SetPriority","get_ID"=>"Id","set_ID"=>"SetId","get_Before"=>"Before","set_Before"=>"SetBefore","get_After"=>"After","set_After"=>"SetAfter","get_Method"=>"Method","get_Manipulator"=>"Manipulator","MonoMod.RuntimeDetour.IILHook.get_Manip"=>"Manipulator","get_Config"=>"Config","MonoMod.RuntimeDetour.IDetourBase.get_Factory"=>"Factory",_=>null};
            if(forward==null){if(method.IsPublic){method.Body=new MethodBody(method);var il=method.Body.GetILProcessor();il.Append(Instruction.Create(OpCodes.Ldstr,"Native IL hook inspection is unavailable for managed interpreter hooks: "+method.Name));il.Append(Instruction.Create(OpCodes.Newobj,detours.MainModule.ImportReference(typeof(PlatformNotSupportedException).GetConstructor([typeof(string)])!)));il.Append(Instruction.Create(OpCodes.Throw));}continue;}
            method.Body=new MethodBody(method);var generator=method.Body.GetILProcessor();generator.Append(Instruction.Create(OpCodes.Ldarg_0));if(method.Name.StartsWith("set_",StringComparison.Ordinal))generator.Append(Instruction.Create(OpCodes.Ldarg_1));var call=Method(detours.MainModule,forward);generator.Append(Instruction.Create(OpCodes.Call,call));
            if(method.ReturnType.FullName!=call.ReturnType.FullName&&method.ReturnType.MetadataType!=MetadataType.Void)generator.Append(Instruction.Create(method.ReturnType.IsValueType?OpCodes.Unbox_Any:OpCodes.Castclass,method.ReturnType));generator.Append(Instruction.Create(OpCodes.Ret));
        }
        var api=game.MainModule.GetType("Terraria.ModLoader.MonoModHooks");
        if(api!=null)foreach(var method in api.Methods.Where(m=>m.Name=="Modify")) {
            if(method.Parameters.Count!=2||method.Parameters[0].ParameterType.FullName!="System.Reflection.MethodBase")throw new IOException("Unsupported mod IL hook API.");Forward(method,"Modify");
        }
        var loader=game.MainModule.GetType("Terraria.ModLoader.ModLoader");var unload=loader?.Methods.SingleOrDefault(m=>m.Name=="Unload");
        if(unload?.HasBody==true)unload.Body.GetILProcessor().InsertBefore(unload.Body.Instructions[0],Instruction.Create(OpCodes.Call,Method(game.MainModule,"Clear")));
        var clear=endpoints.Methods.SingleOrDefault(m=>m.Name=="Clear"&&m.Parameters.Count==0);
        if(clear?.HasBody==true)clear.Body.GetILProcessor().InsertBefore(clear.Body.Instructions[0],Instruction.Create(OpCodes.Call,Method(detours.MainModule,"Clear")));
        // Rewrite mod bytes before their first load, preserving packages on disk.
        foreach(var method in game.MainModule.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody).ToArray()) {
            if(method.DeclaringType.FullName.Contains("AssemblyManager/ModLoadContext",StringComparison.Ordinal)&&method.Name=="LoadAssembly"&&method.Parameters.Count==2&&method.Parameters.All(p=>p.ParameterType.FullName=="System.Byte[]")) {
                var processor=method.Body.GetILProcessor();var first=method.Body.Instructions[0];
                foreach(var instruction in new[]{Instruction.Create(OpCodes.Ldarg,method.Parameters[0]),Instruction.Create(OpCodes.Call,Method(game.MainModule,"PrepareAssembly")),Instruction.Create(OpCodes.Starg,method.Parameters[0]),Instruction.Create(OpCodes.Ldnull),Instruction.Create(OpCodes.Starg,method.Parameters[1])})processor.InsertBefore(first,instruction);
            }
            foreach(var instruction in method.Body.Instructions)if(instruction.Operand is MethodReference called&&called.DeclaringType.FullName=="LegacyTextureStreaming.LegacyModAssemblyLoader"&&called.Name=="Load")instruction.Operand=Method(game.MainModule,"LoadLegacyMod");
        }
        // Preserve the upstream callback and returned Task, changing only its worker stack.
        foreach(var method in game.MainModule.GetTypes().Where(t=>t.FullName=="Terraria.WorldGen").SelectMany(t=>t.Methods).Where(m=>m.HasBody&&m.Name.Contains("CreateNewWorld")))
            foreach(var instruction in method.Body.Instructions)
                if(instruction.Operand is MethodReference call&&call.DeclaringType.FullName=="System.Threading.Tasks.TaskFactory"&&call.Name=="StartNew"&&call.Parameters.Count==2&&call.Parameters[0].ParameterType.FullName=="System.Action`1<System.Object>"&&call.Parameters[1].ParameterType.FullName=="System.Object") {
                    instruction.OpCode=OpCodes.Call;
                    instruction.Operand=Method(game.MainModule,"StartWorldGeneration");
                    Console.WriteLine("Prepared dedicated world generation worker: "+method.FullName);
                }
        // Do not inline tile-access dispatch into the recursive terrain frame.
        // Mono's optimizing interpreter otherwise expands these instrumented
        // value-type helpers at every call site, multiplying per-depth storage.
        var worldGen=game.MainModule.GetType("Terraria.WorldGen");
        var grassBodies=worldGen?.Methods.Where(m=>m.HasBody&&(m.Name=="<RALOriginal>SpreadGrass"||m.Name=="SpreadGrass")) .ToArray()??[];
        var accessors=new HashSet<MethodDefinition>();
        foreach(var body in grassBodies)
            foreach(var called in body.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>()) {
                if(called.DeclaringType.FullName is not ("Terraria.Tile" or "Terraria.Tilemap"))continue;
                var owner=game.MainModule.GetType(called.DeclaringType.FullName);
                var definition=owner?.Methods.SingleOrDefault(m=>m.FullName==called.FullName);
                if(definition!=null)accessors.Add(definition);
            }
        foreach(var accessor in accessors)accessor.ImplAttributes|=MethodImplAttributes.NoInlining;
        Console.WriteLine("Prepared recursive terrain accessor inline barriers: "+accessors.Count);
        // The interpreter has its own fixed-size evaluation stack. A forwarding
        // wrapper must not retain another frame for every recursive original call.
        foreach(var method in game.MainModule.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody&&m.DeclaringType.FullName=="Terraria.WorldGen"&&m.Name=="SpreadGrass"&&!m.IsConstructor&&!m.HasThis&&m.Parameters.All(p=>p.ParameterType is not ByReferenceType and not PointerType))) {
            var body=method.Body;
            if(body.ExceptionHandlers.Count!=0||body.Variables.Count!=0)continue;
            foreach(var instruction in body.Instructions.ToArray())
                if(instruction.OpCode==OpCodes.Call&&instruction.Operand is MethodReference called&&called.Name.StartsWith("<RALOriginal>",StringComparison.Ordinal)&&instruction.Next?.OpCode==OpCodes.Ret&&instruction.Previous?.OpCode!=OpCodes.Tail)
                    body.GetILProcessor().InsertBefore(instruction,Instruction.Create(OpCodes.Tail));
        }
        if (game.Name.Name == "Terraria" && game.Name.Version is { Major: 1, Minor: 3 })
        {
            AddLegacyRecipeDiagnostics(game.MainModule);
            IsolateLegacyAudioLogging(game.MainModule);
            ExposeLegacyTileDrawDependencies(game.MainModule);
        }
        PreserveModernBaseDrawCall(game.MainModule);
        Console.WriteLine("Prepared modern frame timing: "+AddModernFrameTiming(game.MainModule));
        Console.WriteLine("Prepared additional IL targets: "+PrepareIlTargets(game.MainModule));
        game.Write(Path.Combine(output,Path.GetFileName(gamePath)),new WriterParameters{DeterministicMvid=true});detours.Write(Path.Combine(output,"MonoMod.RuntimeDetour.dll"),new WriterParameters{DeterministicMvid=true});
    }

    // Calamity clones this body outside Terraria's assembly. Mono on iOS
    // enforces access to private and protected members in the generated body.
    private static void ExposeLegacyTileDrawDependencies(ModuleDefinition module)
    {
        var main = module.GetType("Terraria.Main");
        var draw = main?.Methods.SingleOrDefault(method => method.Name == "<RALOriginal>DrawTiles");
        if (draw?.HasBody != true) return;

        var references = draw.Body.Instructions.Select(instruction => instruction.Operand)
            .OfType<MemberReference>().Where(reference => reference.DeclaringType?.FullName == main!.FullName)
            .Select(reference => reference.FullName).ToHashSet(StringComparer.Ordinal);
        string[] methods = ["GetTreeVariant", "DrawTileCracks", "LoadArmorHead", "LoadArmorLegs", "LoadArmorBody"];
        foreach (var method in main!.Methods.Where(method => methods.Contains(method.Name) && references.Contains(method.FullName)))
            method.IsPublic = true;
        foreach (var field in main.Fields.Where(field => field.Name == "_tileFrameSeed" && references.Contains(field.FullName)))
            field.IsPublic = true;
        Console.WriteLine("Prepared Legacy draw-tile member access for generated IL hooks.");
    }

    // MonoMod copies UpdateAudio into a generated method. Keep the desktop
    // log4net member references in the original game module and call a helper
    // whose signature uses only framework types.
    private static void IsolateLegacyAudioLogging(ModuleDefinition module)
    {
        var main = module.GetType("Terraria.Main");
        var audio = main?.Methods.FirstOrDefault(method => method.Name == "<RALOriginal>UpdateAudio" && method.HasBody)
            ?? main?.Methods.FirstOrDefault(method => method.Name == "UpdateAudio" && method.HasBody);
        if (audio is null) return;

        var logger = audio.Body.Instructions.FirstOrDefault(instruction =>
            instruction.OpCode == OpCodes.Call && instruction.Operand is MethodReference getter &&
            getter.DeclaringType.FullName == "Terraria.ModLoader.Logging" && getter.Name == "get_Terraria" &&
            instruction.Next?.Operand is "Legacy audio playback failed" &&
            (instruction.Next.Next?.OpCode.Code is Code.Ldloc or Code.Ldloc_S or Code.Ldloc_0 or Code.Ldloc_1 or Code.Ldloc_2 or Code.Ldloc_3) &&
            instruction.Next.Next.Next?.Operand is MethodReference call &&
            call.DeclaringType.FullName == "log4net.ILog" && call.Name == "Error");
        if (logger is null) return;

        var message = logger.Next;
        var exception = message.Next;
        var error = exception.Next;
        var report = new MethodDefinition("<RALReportLegacyAudioFailure>",
            MethodAttributes.Private | MethodAttributes.Static, module.TypeSystem.Void);
        report.Parameters.Add(new ParameterDefinition("message", ParameterAttributes.None, module.TypeSystem.String));
        report.Parameters.Add(new ParameterDefinition("exception", ParameterAttributes.None, module.ImportReference(typeof(Exception))));
        main!.Methods.Add(report);
        var il = report.Body.GetILProcessor();
        il.Emit(OpCodes.Call, (MethodReference)logger.Operand);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Callvirt, (MethodReference)error.Operand);
        il.Emit(OpCodes.Ret);

        logger.OpCode = OpCodes.Nop;
        logger.Operand = null;
        error.OpCode = OpCodes.Call;
        error.Operand = report;
        Console.WriteLine("Isolated Legacy audio logging from the IL hook body.");
    }

}
