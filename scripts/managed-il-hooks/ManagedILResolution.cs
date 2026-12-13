using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
namespace PocketRuntime;
public static partial class ManagedILHooks
{
    static readonly ConcurrentDictionary<Assembly,AssemblyLoadContext> GeneratedOwners=new();
    [ThreadStatic]static AssemblyLoadContext? BuildingOwner;
    [ThreadStatic]static bool ResolvingGenerated;
    static bool ResolutionInstalled;
    sealed class ResolutionScope:IDisposable {
        readonly AssemblyLoadContext? previous=BuildingOwner;
        internal ResolutionScope(AssemblyLoadContext owner){BuildingOwner=owner;if(!ResolutionInstalled){AppDomain.CurrentDomain.AssemblyResolve+=ResolveGenerated;ResolutionInstalled=true;}}
        public void Dispose()=>BuildingOwner=previous;
    }
    static Assembly? ResolveGenerated(object? sender,ResolveEventArgs args)
    {
        if(ResolvingGenerated)return null;
        AssemblyLoadContext? owner=BuildingOwner;
        if(args.RequestingAssembly!=null&&GeneratedOwners.TryGetValue(args.RequestingAssembly,out var known))owner=known;
        if(owner==null)return null;
        var name=new AssemblyName(args.Name);var loaded=owner.Assemblies.FirstOrDefault(a=>a.GetName().Name==name.Name);
        if(loaded!=null)return loaded;
        try{ResolvingGenerated=true;return owner.LoadFromAssemblyName(name);}catch(FileNotFoundException){return null;}finally{ResolvingGenerated=false;}
    }
    static void TrackGenerated(MethodInfo method,AssemblyLoadContext owner)
    {
        if(method is not DynamicMethod)GeneratedOwners[method.Module.Assembly]=owner;
    }
    static void EndResolution()
    {
        if(ResolutionInstalled){AppDomain.CurrentDomain.AssemblyResolve-=ResolveGenerated;ResolutionInstalled=false;}
        GeneratedOwners.Clear();BuildingOwner=null;
    }
}
