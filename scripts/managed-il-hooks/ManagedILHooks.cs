using System.Reflection.Emit;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
namespace PocketRuntime;

// MonoMod performs the IL editing/generation. Prepared managed dispatch replaces
// the original delegate; no native code, trampolines or page permissions change.
public static partial class ManagedILHooks
{
    const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    sealed class State {
        internal object? Slot;internal FieldInfo? BodyField;internal MethodBase? Target; internal required Delegate Baseline; internal Delegate? Link;
        internal object? Publish;internal required MethodInfo Original;internal required string Key;internal Delegate? PassThrough;internal bool Active;internal bool Building;internal readonly List<Delegate> Modifiers=[];
        // Keep MonoMod reference scopes alive for delegates emitted by manipulators.
        internal readonly List<object> Generations=[];
    }
    static readonly object Gate=new();static readonly Dictionary<MethodBase,State> States=[];
    public static void Modify(MethodBase method,Delegate manipulator)
    {
        ArgumentNullException.ThrowIfNull(method);ArgumentNullException.ThrowIfNull(manipulator);
        lock(Gate){if(method.ContainsGenericParameters){try{ChangeOpen(method,manipulator,true);}catch(PlatformNotSupportedException)when(IsLegacy(method.Module.Assembly)||IsLegacyManipulator(manipulator)){Console.Error.WriteLine($"RAL: unsupported Legacy IL hook for {method}; original method unchanged.");}return;}State state;try{state=Get(method);}catch(PlatformNotSupportedException)when(IsLegacy(method.Module.Assembly)||IsLegacyManipulator(manipulator)){Console.Error.WriteLine($"RAL: unsupported Legacy IL hook for {method}; original method unchanged.");return;}var next=state.Modifiers.Append(manipulator).ToArray();var changed=Build(state,Effective(state,next));Publish(state,changed,true);state.Modifiers.Add(manipulator);}
    }
    static bool IsLegacy(Assembly assembly)=>assembly.GetName() is {Name:"Terraria",Version:{Major:1,Minor:3}};
    static bool IsLegacyManipulator(Delegate manipulator)
    {
        var api=manipulator.GetType().GetMethod("Invoke")?.GetParameters().FirstOrDefault()?.ParameterType.Assembly;
        return api!=null&&AssemblyLoadContext.GetLoadContext(api)?.Assemblies.Any(IsLegacy)==true;
    }
    public static void Unmodify(MethodBase method,Delegate manipulator)
    {
        lock(Gate){if(method.ContainsGenericParameters){ChangeOpen(method,manipulator,false);return;}if(!States.TryGetValue(method,out var state))return;int index=state.Modifiers.FindLastIndex(m=>m.Equals(manipulator));if(index<0)return;var next=state.Modifiers.Where((_,i)=>i!=index).ToArray();var effective=Effective(state,next);var changed=effective.Length==0?state.Baseline:Build(state,effective);Publish(state,changed,effective.Length>0);state.Modifiers.RemoveAt(index);}
    }
    public static void Clear()
    {
        lock(Gate){OpenModifiers.Clear();foreach(var state in States.Values){Publish(state,state.Baseline,false);state.Modifiers.Clear();}foreach(var entry in Leases)entry.Value.Applied=false;}
    }
    public static void EndSession()
    {
        lock(Gate){Clear();foreach(var state in States.Values)foreach(var generation in state.Generations)(generation as IDisposable)?.Dispose();States.Clear();GenericTargets.Clear();Leases.Clear();Orders.Clear();Sequences.Clear();AssemblyPreparer=null;EndResolution();}
    }
    static void Publish(State state,Delegate original,bool active)
    {
        // BindPublished rebuilds existing On-hook chains around the new IL body.
        if(state.BodyField!=null){state.BodyField.SetValue(null,active?original:null);state.Active=active;return;}
        var type=state.Slot!.GetType();var hooks=type.GetField("hooks",Flags)!.GetValue(state.Slot)!;
        lock(hooks){
            if(!active&&state.Active)Invoke(type.GetMethod("Remove")!,null,[state.Key,state.PassThrough]);
            Invoke(type.GetMethod("BindPublished")!,state.Slot,[original,state.Link,state.Publish]);
            if(active&&!state.Active)Invoke(type.GetMethod("Add")!,null,[state.Key,state.PassThrough]);
            state.Active=active;
        }
    }
    static State Get(MethodBase method)
    {
        if(States.TryGetValue(method,out var known))return known;
        var unprepared=Unprepared(method);if(unprepared!=null){unprepared.Target=method;States[method]=unprepared;return unprepared;}
        var context=AssemblyLoadContext.GetLoadContext(method.Module.Assembly)!;
        var helper=context.LoadFromAssemblyName(new AssemblyName("LegacyTextureStreaming"));var type=helper.GetType("LegacyTextureStreaming.ManagedHookSlot",true)!;
        var prepared = (IReadOnlyDictionary<string, Type>)type.GetField("Prepared", Flags)!.GetValue(null)!;
        var declaringType = method.DeclaringType;
        var parameterTypes = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
        string? legacyKey = declaringType is null ? null :
            $"On.{declaringType.FullName!.Replace('+', '/')}::{method.Name}";
        string? modernKey = declaringType is null ? null :
            $"{declaringType.Namespace}.On_{declaringType.Name}::{method.Name}";

        State? state = null;
        foreach (string? key in new[] { legacyKey, modernKey })
        {
            if (key is not null && prepared.TryGetValue(key, out var binder))
                state = MatchBinder(key, binder);
            if (state is not null) break;
        }

        if (state is null)
        {
            // Older registries and overloaded HookGen aliases may use different keys.
            foreach (var (key, binder) in prepared)
            {
                if (key == legacyKey || key == modernKey) continue;
                state = MatchBinder(key, binder);
                if (state is not null) break;
            }
        }
        if (state is not null)
        {
            state.Target = method;
            return States[method] = state;
        }

        State? MatchBinder(string key, Type binder)
        {
            var thunk = binder.GetMethod("Original", Flags);
            var body = thunk?.GetMethodBody()?.GetILAsByteArray();
            if (body is null) return null;
            for (int i = 0; i + 4 < body.Length; i++)
            {
                if (body[i] != 0x28) continue;
                MethodInfo? original;
                try
                {
                    original = thunk!.Module.ResolveMethod(BitConverter.ToInt32(body, i + 1)) as MethodInfo;
                    if (original is null || original.DeclaringType != declaringType || original.Name != "<RALOriginal>" + method.Name ||
                        !original.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameterTypes)) continue;
                }
                catch (Exception error) when (error is ArgumentException or TypeLoadException or FileNotFoundException)
                {
                    // An unrelated prepared wrapper can reference types absent on iOS.
                    continue;
                }

                Invoke(binder.GetMethod("Initialize", Flags)!, null, []);
                var slot = Invoke(type.GetMethod("For")!, null, [key])!;
                return new State
                {
                    Key = key,
                    PassThrough = Transparent(binder.GetField("Callback", Flags)!.FieldType),
                    Slot = slot,
                    Baseline = (Delegate)type.GetField("original", Flags)!.GetValue(slot)!,
                    Link = (Delegate)type.GetField("link", Flags)!.GetValue(slot)!,
                    Publish = type.GetField("publish", Flags)!.GetValue(slot),
                    Original = original
                };
            }
            return null;
        }

        throw new PlatformNotSupportedException($"IL hook target has no prepared managed dispatcher: {method.DeclaringType?.FullName}.{method.Name}. The assembly was loaded without IL preparation; already-loaded framework, native and hook-infrastructure methods cannot be retrofitted under JITless.");
    }
    static Delegate Transparent(Type hookType)
    {
        var invoke=hookType.GetMethod("Invoke")!;var parameters=invoke.GetParameters().Select(p=>p.ParameterType).ToArray();
        var method=new DynamicMethod("ILBodyDispatch",invoke.ReturnType,parameters,typeof(ManagedILHooks).Module,true);var il=method.GetILGenerator();
        for(short i=0;i<parameters.Length;i++)il.Emit(OpCodes.Ldarg,i);
        il.Emit(OpCodes.Callvirt,parameters[0].GetMethod("Invoke")!);il.Emit(OpCodes.Ret);return method.CreateDelegate(hookType);
    }
    static Delegate Build(State state,Delegate[] modifiers)
    {
        if(state.Building)throw new InvalidOperationException("An IL manipulator cannot recursively modify its own target.");
        state.Building=true;object? dmd=null,context=null;
        var owner=AssemblyLoadContext.GetLoadContext(state.Original.Module.Assembly)!;using var resolution=new ResolutionScope(owner);
        try {
            modifiers=Ordered(modifiers);
            var ilType=modifiers[0].GetType().GetMethod("Invoke")!.GetParameters().Single().ParameterType;
            if(ilType.FullName!="MonoMod.Cil.ILContext")throw new ArgumentException("Expected a MonoMod ILContext manipulator.");
            var dmdType=ilType.Assembly.GetType("MonoMod.Utils.DynamicMethodDefinition",true)!;
            dmd=Activator.CreateInstance(dmdType,[state.Original])!;
            var definition=dmdType.GetField("Definition",Flags)?.GetValue(dmd)??dmdType.GetProperty("Definition",Flags)!.GetValue(dmd)!;
            definition.GetType().GetProperty("Name")!.SetValue(definition,state.Target?.Name??state.Original.Name.Replace("<RALOriginal>","",StringComparison.Ordinal));
            context=Activator.CreateInstance(ilType,Flags,null,[definition],null)!;
            // Older MonoMod defaults to a Nop reference bag. RuntimeDetour
            // normally supplies this bag for EmitDelegate / inline references.
            var bag=ilType.Assembly.GetType("MonoMod.Cil.RuntimeILReferenceBag")?.GetField("Instance",Flags)?.GetValue(null);
            if(bag!=null)ilType.GetField("ReferenceBag",Flags)?.SetValue(context,bag);
            var apply=ilType.GetMethod("Invoke",Flags)!;
            foreach(var modifier in modifiers)Invoke(apply,context,[modifier]);
            var generate=dmdType.GetMethods().FirstOrDefault(m=>m.Name=="Generate"&&!m.IsGenericMethod&&m.GetParameters().Length==0)??dmdType.GetMethods().Single(m=>m.Name=="Generate"&&!m.IsGenericMethod&&m.GetParameters().Length==1);
            var generated=(MethodInfo)Invoke(generate,dmd,generate.GetParameters().Length==0?[]:[null])!;
            TrackGenerated(generated,owner);
            var result=generated.CreateDelegate(state.Baseline.GetType());state.Generations.Add(dmd);state.Generations.Add(context);return result;
        }catch{(context as IDisposable)?.Dispose();(dmd as IDisposable)?.Dispose();throw;}finally{state.Building=false;}
    }
    static object? Invoke(MethodInfo method,object? target,object?[] arguments)
    {
        try{return method.Invoke(target,arguments);}catch(TargetInvocationException e)when(e.InnerException!=null){ExceptionDispatchInfo.Capture(e.InnerException).Throw();throw;}
    }
}
