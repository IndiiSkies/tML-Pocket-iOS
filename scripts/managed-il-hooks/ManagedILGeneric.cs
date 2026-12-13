using System.Reflection;
namespace PocketRuntime;
public static partial class ManagedILHooks
{
    static readonly Dictionary<MethodBase,List<Delegate>> OpenModifiers=[];
    static readonly HashSet<MethodBase> GenericTargets=[];
    static bool Matches(MethodBase pattern,MethodBase closed)
    {
        if(pattern.Module!=closed.Module||pattern.MetadataToken!=closed.MetadataToken)return false;
        var a=pattern.DeclaringType!.GetGenericArguments();var b=closed.DeclaringType!.GetGenericArguments();
        if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(!a[i].ContainsGenericParameters&&a[i]!=b[i])return false;
        if(pattern is MethodInfo p&&closed is MethodInfo c){a=p.GetGenericArguments();b=c.GetGenericArguments();for(int i=0;i<a.Length;i++)if(!a[i].ContainsGenericParameters&&a[i]!=b[i])return false;}
        return true;
    }
    static Delegate[] Effective(State state,IEnumerable<Delegate> local)=>OpenModifiers.Where(p=>Matches(p.Key,state.Target!)).SelectMany(p=>p.Value).Concat(local).ToArray();
    public static void RegisterGenericTarget(MethodBase method)
    {
        lock(Gate){if(method.ContainsGenericParameters)throw new InvalidOperationException("Generic dispatcher did not resolve concrete type arguments: "+method);if(!GenericTargets.Add(method)&&States.TryGetValue(method,out var registered)&&registered.Active)return;if(!OpenModifiers.Keys.Any(p=>Matches(p,method)))return;var state=Get(method);var modifiers=Effective(state,state.Modifiers);if(modifiers.Length>0)Publish(state,Build(state,modifiers),true);}
    }
    static void ChangeOpen(MethodBase method,Delegate manipulator,bool add)
    {
        if(!add&&!OpenModifiers.ContainsKey(method))return;
        if(!method.CustomAttributes.Any(a=>a.AttributeType.FullName==typeof(ManagedILTargetAttribute).FullName))throw new PlatformNotSupportedException("Generic IL target was loaded without a managed dispatcher: "+method);
        var previous=OpenModifiers.TryGetValue(method,out var list)?list:[];var next=previous.ToList();if(add)next.Add(manipulator);else{int index=next.FindLastIndex(m=>m.Equals(manipulator));if(index<0)return;next.RemoveAt(index);}
        OpenModifiers[method]=next;
        try {RebuildOpenTargets(method);}
        catch{if(previous.Count==0)OpenModifiers.Remove(method);else OpenModifiers[method]=previous;throw;}
        if(next.Count==0)OpenModifiers.Remove(method);
    }
    static void RebuildOpenTargets(MethodBase method)
    {
        foreach(var target in GenericTargets.Where(t=>Matches(method,t)).ToArray())_=Get(target);
        var updates=States.Values.Where(s=>s.Target!=null&&Matches(method,s.Target)).Select(s=>{var modifiers=Effective(s,s.Modifiers);return (State:s,Body:modifiers.Length==0?s.Baseline:Build(s,modifiers),Active:modifiers.Length>0);}).ToArray();
        foreach(var update in updates)Publish(update.State,update.Body,update.Active);
    }
    static bool Applied(MethodBase method,Delegate manipulator)=>method.ContainsGenericParameters?OpenModifiers.TryGetValue(method,out var list)&&list.Contains(manipulator):States.TryGetValue(method,out var state)&&state.Modifiers.Contains(manipulator);
}
