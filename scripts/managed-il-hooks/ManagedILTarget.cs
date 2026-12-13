using System.Reflection;
namespace PocketRuntime;
[AttributeUsage(AttributeTargets.Method|AttributeTargets.Constructor)]
public sealed class ManagedILTargetAttribute(Type dispatcher,string original):Attribute
{
    public Type Dispatcher {get;}=dispatcher;
    public string Original {get;}=original;
}
public static partial class ManagedILHooks
{
    public static Func<byte[],byte[]>? AssemblyPreparer {get;set;}
    public static byte[] PrepareAssembly(byte[] image)=>AssemblyPreparer?.Invoke(image)??image;
    public static Assembly LoadLegacyMod(byte[] image,byte[]? symbols,Type gameJsonType)
    {
        var owner=System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(gameJsonType.Assembly)!;
        var loader=owner.LoadFromAssemblyName(new AssemblyName("LegacyTextureStreaming")).GetType("LegacyTextureStreaming.LegacyModAssemblyLoader",true)!;
        return (Assembly)Invoke(loader.GetMethod("Load")!,null,[PrepareAssembly(image),null,gameJsonType])!;
    }
    static State? Unprepared(MethodBase target)
    {
        var attribute=target.CustomAttributes.FirstOrDefault(a=>a.AttributeType.FullName==typeof(ManagedILTargetAttribute).FullName);
        if(attribute==null)return null;
        var holder=(Type)attribute.ConstructorArguments[0].Value!;
        var args=(target.DeclaringType?.GetGenericArguments()??[]).Concat(target is MethodInfo method?method.GetGenericArguments():[]).ToArray();
        if(args.Length>0)holder=holder.MakeGenericType(args);
        var original=target.DeclaringType!.GetMethod((string)attribute.ConstructorArguments[1].Value!,Flags)!;
        if(original.IsGenericMethodDefinition)original=original.MakeGenericMethod(((MethodInfo)target).GetGenericArguments());
        var field=holder.GetField("Body",Flags)!;var baseline=original.CreateDelegate(field.FieldType);
        return new State{Key=target.ToString()!,Original=original,Baseline=baseline,BodyField=field};
    }
}
