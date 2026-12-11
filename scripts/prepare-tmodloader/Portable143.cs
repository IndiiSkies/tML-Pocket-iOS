using Mono.Cecil;
using Mono.Cecil.Cil;
using LegacyTextureStreaming;

internal static partial class DesktopPatches
{
    internal static void PortableLegacy(string source,string fna,string output) {
        PatchLegacy(source,fna,output,["*"],false);
        File.Copy(typeof(RawTextureLoader).Assembly.Location,Path.Combine(output,"LegacyTextureStreaming.dll"),true);
    }
    internal static void Apply143(string source,string reLogic,string fnaPath,string detourPath,string output) {
        using var resolver=new DefaultAssemblyResolver();foreach(var dir in Directory.EnumerateDirectories(Path.Combine(Path.GetDirectoryName(source)!,"Libraries"),"*",SearchOption.AllDirectories))resolver.AddSearchDirectory(dir);
        using var assembly=AssemblyDefinition.ReadAssembly(source,new ReaderParameters{AssemblyResolver=resolver});var mod=assembly.MainModule;
        MethodDefinition Get(string type,string name,int? count=null)=>mod.GetType(type)?.Methods.Single(m=>m.Name==name&&(count==null||m.Parameters.Count==count))??throw new IOException("Missing 1.4.3 runtime method: "+type+"::"+name);
        void OmitOptional(MethodDefinition m,string name){foreach(var i in m.Body.Instructions.Where(i=>i.Operand is MethodReference r&&r.FullName.Contains(name,StringComparison.Ordinal)).ToArray()){if(((MethodReference)i.Operand).Parameters.Count!=0)throw new IOException("Desktop call signature changed: "+name);Nop(i);}}
        var launch=mod.EntryPoint;
        // Older releases place MonoLaunch in the global namespace. Its static
        // initializer runs even when Main's desktop bootstrap is replaced.
        var nativePlatform=launch.DeclaringType.Methods.SingleOrDefault(m=>m.Name=="get_NativePlatformDir");
        if(nativePlatform!=null)Rewrite(nativePlatform,Instruction.Create(OpCodes.Ldstr,"OSX"),Instruction.Create(OpCodes.Ret));
        Rewrite(launch,Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldc_I4_1),Instruction.Create(OpCodes.Call,Get("Terraria.Program","LaunchGame",2)),Instruction.Create(OpCodes.Ret));
        var error=mod.ImportReference(typeof(InvalidOperationException).GetConstructor([typeof(string)])!);
        Rewrite(Get("Terraria.ModLoader.Engine.ErrorReporting","FatalExit",1),Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Newobj,error),Instruction.Create(OpCodes.Throw));
        Rewrite(Get("Terraria.ModLoader.Engine.ErrorReporting","FatalExit",2),Instruction.Create(OpCodes.Ldarg_1),
            Instruction.Create(OpCodes.Call,mod.ImportReference(typeof(System.Runtime.ExceptionServices.ExceptionDispatchInfo).GetMethod("Capture")!)),
            Instruction.Create(OpCodes.Callvirt,mod.ImportReference(typeof(System.Runtime.ExceptionServices.ExceptionDispatchInfo).GetMethod("Throw",Type.EmptyTypes)!)),Instruction.Create(OpCodes.Ret));
        OmitOptional(Get("Terraria.Program","LaunchGame",2),"ControlledFolderAccessSupport::CheckFileSystemAccess");
        Rewrite(Get("Terraria.Program","AttemptSupportHighDPI"),Instruction.Create(OpCodes.Ret));
        Rewrite(Get("Terraria.Program","StartForceLoad"),Instruction.Create(OpCodes.Ldc_I4_1),Instruction.Create(OpCodes.Stsfld,mod.GetType("Terraria.Program").Fields.Single(f=>f.Name=="LoadedEverything")),Instruction.Create(OpCodes.Ret));
        foreach(var m in mod.GetType("Terraria.Program").Methods.Where(m=>m.Name=="ForceJITOnMethod"))Rewrite(m,Instruction.Create(OpCodes.Ret));
        var jit=mod.GetType("Terraria.ModLoader.Core.AssemblyManager")?.Methods.SingleOrDefault(m=>m.Name=="ForceJITOnMethod");
        if(jit!=null)foreach(var call in jit.Body.Instructions.Where(i=>i.Operand is MethodReference r&&r.DeclaringType.FullName=="System.Runtime.CompilerServices.RuntimeHelpers"&&r.Name=="PrepareMethod").ToArray()){Nop(call.Previous.Previous);Nop(call.Previous);Nop(call);}
        Rewrite(Get("Terraria.ModLoader.Engine.InstallVerifier","Startup"),Instruction.Create(OpCodes.Ret));
        InitializeOfflineSocial(Get("Terraria.Social.SocialAPI","Initialize"));
        var engine=Get("Terraria.ModLoader.ModLoader","EngineInit");foreach(var name in new[]{"UpdateFileAssociation","UpdateFolderShortcuts","MonoModHooks::Initialize","FNAFixes::Init","ZipExtractFix::Init"})OmitOptional(engine,name);
        OmitOptional(Get("Terraria.ModLoader.Logging","LogStartup"),"LoggingHooks::Init");
        OmitOptional(Get("Terraria.ModLoader.Logging","LogStartup"),"FNALogging::RedirectLogs");
        OmitOptional(Get("Terraria.ModLoader.Logging","Init"),"FNALogging::RedirectLogs");
        foreach(var name in new[]{"FirstChanceExceptionHandler"})foreach(var m in mod.GetType("Terraria.ModLoader.Logging").Methods.Where(m=>m.Name==name))Rewrite(m,Instruction.Create(OpCodes.Ret));
        var redirects=mod.GetType("Terraria.ModLoader.Core.AssemblyManager/AssemblyRedirects");
        if(redirects!=null) {
            var ctor=redirects.Methods.Single(m=>m.Name==".cctor");var map=ctor.Body.Instructions.Last(i=>i.OpCode==OpCodes.Stsfld&&i.Operand is FieldReference f&&f.Name=="_redirects");
            while(map.Next!=null)ctor.Body.GetILProcessor().Remove(map.Next);ctor.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
        }
        var archive=mod.GetType("Terraria.ModLoader.Core.TmodFile");foreach(var m in archive.Methods.Where(m=>m.HasBody))foreach(var i in m.Body.Instructions.Where(i=>i.OpCode==OpCodes.Newobj&&i.Operand is MethodReference r&&r.DeclaringType.FullName=="Ionic.Zlib.DeflateStream").ToArray()){Nop(i.Previous);i.Operand=mod.ImportReference(typeof(ArchiveInflateStream).GetConstructor([typeof(Stream)])!);}
        var reset=mod.GetType("Terraria.ModLoader.Core.LoaderUtils")?.Methods.SingleOrDefault(m=>m.Name=="ResetStaticMembers");
        if(reset!=null)Rewrite(reset,Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Call,mod.ImportReference(typeof(PortableReflection).GetMethod(nameof(PortableReflection.ResetStaticMembers))!)),Instruction.Create(OpCodes.Ret));
        var open=Get("Terraria.Utils","OpenToURL");Rewrite(open,Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,mod.ImportReference(typeof(LegacyPlatform).GetMethod(nameof(LegacyPlatform.OpenWebLink))!)),Instruction.Create(OpCodes.Ret));
        foreach(var name in new[]{"Add","Modify"})foreach(var m in mod.GetType("Terraria.ModLoader.MonoModHooks").Methods.Where(m=>m.Name==name))Rewrite(m,Instruction.Create(OpCodes.Ldstr,DetourError),Instruction.Create(OpCodes.Newobj,mod.ImportReference(typeof(PlatformNotSupportedException).GetConstructor([typeof(string)])!)),Instruction.Create(OpCodes.Throw));
        var ctorGame=Get("Terraria.Main",".ctor",0);var old=ctorGame.Body.Instructions.Single(i=>i.Operand is MethodReference r&&r.DeclaringType.FullName=="Microsoft.Xna.Framework.Game"&&r.Name==".ctor");
        var replacement=new MethodReference(".ctor",mod.TypeSystem.Void,((MethodReference)old.Operand).DeclaringType){HasThis=true};old.OpCode=OpCodes.Pop;old.Operand=null;ctorGame.Body.GetILProcessor().InsertAfter(old,Instruction.Create(OpCodes.Call,replacement));
        var settings=Get("Terraria.Main","LoadSettings");
        var displays=settings.Body.Instructions.Single(i=>i.Operand is MethodReference r&&r.Name=="SDL_GetNumVideoDisplays");
        var loopEnd=displays.Next;var loopBody=loopEnd.Operand as Instruction??throw new IOException("Display enumeration loop changed.");
        var first=loopBody.Previous.Previous.Previous;var last=loopEnd.Next;
        if(first.OpCode!=OpCodes.Ldc_I4_0||loopBody.Previous.OpCode.FlowControl!=FlowControl.Branch)throw new IOException("Display enumeration initializer changed.");
        for(var i=first;i!=last;i=i.Next)Nop(i);first.OpCode=OpCodes.Br;first.Operand=last;
        settings.Body.Variables.Single(v=>v.VariableType.FullName=="SDL2.SDL/SDL_DisplayMode").VariableType=mod.TypeSystem.Int32;
        var memory=mod.GetType("Terraria.ModLoader.Core.MemoryTracking");if(memory!=null)foreach(var m in memory.Methods.Where(m=>m.Name is "InGameUpdate" or "Finish"))Rewrite(m,Instruction.Create(OpCodes.Ret));
        RestoreTileBufferUpload(mod,fnaPath);ApplyHudSafeArea(mod);FitWorldMapTargets(mod);
        // Current desktop Terraria distributes a streaming wave bank. Older
        // tML used the in-memory constructor, which never becomes prepared for
        // that bank. Use the same streaming constructor as newer upstream tML.
        var audio=mod.GetType("Terraria.Audio.LegacyAudioSystem");
        if(audio!=null)foreach(var constructor in audio.Methods.Where(m=>m.IsConstructor&&m.HasBody)) {
            foreach(var call in constructor.Body.Instructions.Where(i=>i.OpCode==OpCodes.Newobj&&i.Operand is MethodReference r&&r.DeclaringType.FullName=="Microsoft.Xna.Framework.Audio.WaveBank"&&r.Parameters.Count==2).ToArray()) {
                var original=(MethodReference)call.Operand;var streaming=new MethodReference(".ctor",mod.TypeSystem.Void,original.DeclaringType){HasThis=true};
                foreach(var parameter in original.Parameters)streaming.Parameters.Add(new ParameterDefinition(parameter.ParameterType));
                streaming.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Int32));streaming.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Int16));
                constructor.Body.GetILProcessor().InsertBefore(call,Instruction.Create(OpCodes.Ldc_I4_0));constructor.Body.GetILProcessor().InsertBefore(call,Instruction.Create(OpCodes.Ldc_I4,512));call.Operand=streaming;
            }
        }
        Write(assembly,Path.Combine(output,"tModLoader.dll"));
        using var logic=AssemblyDefinition.ReadAssembly(reLogic,new ReaderParameters{AssemblyResolver=resolver});Rewrite(logic.MainModule.GetType("ReLogic.OS.IWindowService").Methods.Single(m=>m.Name=="SetIcon"),Instruction.Create(OpCodes.Ret));Write(logic,Path.Combine(output,"ReLogic.dll"));
        PatchFna(fnaPath,logic,Path.Combine(output,"FNA.dll"));RejectRuntimeDetours143(detourPath,Path.Combine(output,"MonoMod.RuntimeDetour.dll"));
        using var logger=AssemblyDefinition.ReadAssembly(Path.Combine(AppContext.BaseDirectory,"log4net.dll"));Rewrite(logger.MainModule.GetType("log4net.Util.SystemInfo").Methods.Single(m=>m.Name=="GetAppSetting"),Instruction.Create(OpCodes.Ldnull),Instruction.Create(OpCodes.Ret));Write(logger,Path.Combine(output,"log4net.dll"));
        File.Copy(typeof(RawTextureLoader).Assembly.Location,Path.Combine(output,"LegacyTextureStreaming.dll"),true);
    }
    static void InitializeOfflineSocial(MethodDefinition social) {
        var mod=social.Module;var type=social.DeclaringType;var original=social.Body.Instructions.ToArray();
        var modules=type.Fields.Single(f=>f.Name=="_modules");var mode=type.Fields.Single(f=>f.Name=="_mode");
        var createList=new MethodReference(".ctor",mod.TypeSystem.Void,modules.FieldType){HasThis=true};
        var instructions=new List<Instruction>{Instruction.Create(OpCodes.Newobj,createList),Instruction.Create(OpCodes.Stsfld,modules),Instruction.Create(OpCodes.Ldc_I4_0),Instruction.Create(OpCodes.Stsfld,mode)};
        var joins=original.SingleOrDefault(i=>i.OpCode==OpCodes.Stsfld&&i.Operand is FieldReference f&&f.Name=="JoinRequests");
        if(joins!=null) {
            instructions.Add(Instruction.Create(OpCodes.Newobj,(MethodReference)joins.Previous.Operand));instructions.Add(Instruction.Create(OpCodes.Stsfld,(FieldReference)joins.Operand));
            var callback=original.SingleOrDefault(i=>i.OpCode==OpCodes.Ldftn&&i.Operand is MethodReference m&&m.DeclaringType.Name=="ServerJoinRequestsManager"&&m.Name=="Update");
            var subscribe=original.SingleOrDefault(i=>i.Operand is MethodReference m&&m.Name=="add_OnTickForInternalCodeOnly");
            if(callback!=null&&subscribe!=null)instructions.AddRange([Instruction.Create(OpCodes.Ldsfld,(FieldReference)joins.Operand),Instruction.Create(OpCodes.Ldftn,(MethodReference)callback.Operand),Instruction.Create(OpCodes.Newobj,(MethodReference)callback.Next.Operand),Instruction.Create(OpCodes.Call,(MethodReference)subscribe.Operand)]);
        }
        instructions.Add(Instruction.Create(OpCodes.Ret));Rewrite(social,instructions.ToArray());
    }
    static void RejectRuntimeDetours143(string source,string output) {
        using var a=AssemblyDefinition.ReadAssembly(source);var mod=a.MainModule;
        foreach(var type in mod.Types.Where(t=>t.Namespace=="MonoMod.RuntimeDetour"&&t.Name is "Hook" or "ILHook" or "NativeDetour" or "Detour"))foreach(var m in type.Methods.Where(m=>m.IsConstructor&&m.HasBody)) {
            var call=m.Body.Instructions.FirstOrDefault(i=>i.Operand is MethodReference r&&r.DeclaringType.FullName=="System.Object"&&r.Name==".ctor");if(call==null)continue;
            Rewrite(m,Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,(MethodReference)call.Operand),Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,mod.ImportReference(typeof(GC).GetMethod(nameof(GC.SuppressFinalize))!)),Instruction.Create(OpCodes.Ldstr,DetourError),Instruction.Create(OpCodes.Newobj,mod.ImportReference(typeof(PlatformNotSupportedException).GetConstructor([typeof(string)])!)),Instruction.Create(OpCodes.Throw));
        }Write(a,output);
    }
}
