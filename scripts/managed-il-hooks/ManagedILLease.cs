using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
namespace PocketRuntime;
public static partial class ManagedILHooks
{
    sealed class Lease {
        internal required MethodBase Method;internal required Delegate Manipulator;internal object? Config;internal object? Factory;internal required Delegate Adapter;internal bool Applied;internal bool Disposed;
        public void Run(object context){try{Manipulator.DynamicInvoke(context);}catch(TargetInvocationException e)when(e.InnerException!=null){System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();}}
    }
    sealed record Ordering(string Id,int Priority,string[] Before,string[] After);
    static readonly ConditionalWeakTable<object,Lease> Leases=new();
    static readonly ConditionalWeakTable<Delegate,Ordering> Orders=new();
    static object? Read(object? config,string name)=>config?.GetType().GetProperty(name,Flags)?.GetValue(config)??config?.GetType().GetField(name,Flags)?.GetValue(config);
    public static void Create(object owner,object source,Delegate manipulator,object? config,object? factory,bool apply)
    {
        var method=source as MethodBase ?? (source as Delegate)?.Method;
        if(method==null){var expression=source as System.Linq.Expressions.Expression;while(expression is System.Linq.Expressions.LambdaExpression lambda)expression=lambda.Body;while(expression is System.Linq.Expressions.UnaryExpression unary)expression=unary.Operand;method=expression switch {System.Linq.Expressions.MethodCallExpression call=>call.Method,System.Linq.Expressions.MemberExpression{Member:PropertyInfo property}=>property.GetMethod,_=>null};}
        if(method==null)throw new ArgumentException("IL hook source must identify a method.");ArgumentNullException.ThrowIfNull(manipulator);
        var ilType=manipulator.GetType().GetMethod("Invoke")!.GetParameters().Single().ParameterType;
        var adapter=new DynamicMethod("ManagedILLease",typeof(void),[typeof(Lease),ilType],typeof(ManagedILHooks).Module,true);var gen=adapter.GetILGenerator();gen.Emit(OpCodes.Ldarg_0);gen.Emit(OpCodes.Ldarg_1);gen.Emit(OpCodes.Callvirt,typeof(Lease).GetMethod(nameof(Lease.Run))!);gen.Emit(OpCodes.Ret);
        var lease=new Lease{Method=method,Manipulator=manipulator,Config=config,Factory=factory,Adapter=null!};lease.Adapter=adapter.CreateDelegate(manipulator.GetType(),lease);
        var ordering=new Ordering(Read(config,"ID")?.ToString()??manipulator.Method.DeclaringType?.Assembly.GetName().Name??"anonymous",Convert.ToInt32(Read(config,"Priority")??0),(Read(config,"Before") as IEnumerable<string>)?.ToArray()??[],(Read(config,"After") as IEnumerable<string>)?.ToArray()??[]);
        Orders.Add(lease.Adapter,ordering);Leases.Add(owner,lease);Sequences.Add(owner,new SequenceValue(unchecked((uint)Interlocked.Increment(ref Sequence))));
        if(apply&&Read(config,"ManualApply") is not true)Apply(owner);
    }
    public static void Apply(object owner){lock(Gate){var lease=Leases.GetValue(owner,_=>throw new ObjectDisposedException("ILHook"));if(lease.Disposed)throw new ObjectDisposedException("ILHook");if(lease.Applied)return;Modify(lease.Method,lease.Adapter);lease.Applied=Applied(lease.Method,lease.Adapter);}}
    public static void Undo(object owner){lock(Gate){if(!Leases.TryGetValue(owner,out var lease)||!lease.Applied)return;Unmodify(lease.Method,lease.Adapter);lease.Applied=false;}}
    public static void Dispose(object owner){lock(Gate){if(!Leases.TryGetValue(owner,out var lease)||lease.Disposed)return;Undo(owner);lease.Disposed=true;GC.SuppressFinalize(owner);}}
    public static bool IsApplied(object owner)=>Leases.TryGetValue(owner,out var lease)&&lease.Applied&&!lease.Disposed;
    public static bool IsValid(object owner)=>Leases.TryGetValue(owner,out var lease)&&!lease.Disposed;
    public static MethodBase Method(object owner)=>Leases.GetValue(owner,_=>throw new ObjectDisposedException("ILHook")).Method;
    public static Delegate Manipulator(object owner)=>Leases.GetValue(owner,_=>throw new ObjectDisposedException("ILHook")).Manipulator;
    public static object? Factory(object owner)=>Leases.GetValue(owner,_=>throw new ObjectDisposedException("ILHook")).Factory;
    public static void Finalized(object owner){try{Dispose(owner);}catch(Exception error){Console.Error.WriteLine("IL hook finalizer cleanup failed: "+error.Message);}}
    public static void CheckDisposed(object owner){if(!IsValid(owner))throw new ObjectDisposedException("ILHook");}
    public static object? Config(object owner)=>Leases.GetValue(owner,_=>throw new ObjectDisposedException("ILHook")).Config;
    static Delegate[] Ordered(Delegate[] modifiers)
    {
        var order=modifiers.Select(m=>Orders.TryGetValue(m,out var value)?value:new Ordering(m.Method.DeclaringType?.Assembly.GetName().Name??"anonymous",0,[],[])).ToArray();
        var edges=Enumerable.Range(0,modifiers.Length).Select(_=>new HashSet<int>()).ToArray();
        for(int i=0;i<order.Length;i++)for(int j=0;j<order.Length;j++)if(i!=j&&(order[i].Before.Contains(order[j].Id)||order[j].After.Contains(order[i].Id)))edges[i].Add(j);
        var remaining=Enumerable.Range(0,modifiers.Length).ToHashSet();var result=new List<Delegate>();
        while(remaining.Count>0){var ready=remaining.Where(i=>!remaining.Any(j=>edges[j].Contains(i))).OrderByDescending(i=>order[i].Priority).ThenBy(i=>i).ToArray();if(ready.Length==0)throw new InvalidOperationException("Cyclic IL hook ordering constraints.");int next=ready[0];remaining.Remove(next);result.Add(modifiers[next]);}
        return result.ToArray();
    }
}

public static partial class ManagedILHooks
{
    static int Sequence;
    static readonly ConditionalWeakTable<object,SequenceValue> Sequences=new();
    sealed record SequenceValue(uint Value);
    static Lease GetLease(object owner)=>Leases.GetValue(owner,_=>throw new ObjectDisposedException("ILHook"));
    static Ordering GetOrder(object owner)=>Orders.GetValue(GetLease(owner).Adapter,_=>new Ordering("anonymous",0,[],[]));
    public static int Index(object owner){var lease=GetLease(owner);lock(Gate)return States.TryGetValue(lease.Method,out var state)?Array.IndexOf(Ordered(state.Modifiers.ToArray()),lease.Adapter):-1;}
    public static int MaxIndex(object owner){var lease=GetLease(owner);lock(Gate)return States.TryGetValue(lease.Method,out var state)?state.Modifiers.Count-1:-1;}
    public static uint GlobalIndex(object owner)=>Sequences.GetValue(owner,_=>new SequenceValue(unchecked((uint)Interlocked.Increment(ref Sequence)))).Value;
    public static int Priority(object owner)=>GetOrder(owner).Priority;
    public static string Id(object owner)=>GetOrder(owner).Id;
    public static IEnumerable<string> Before(object owner)=>GetOrder(owner).Before.ToArray();
    public static IEnumerable<string> After(object owner)=>GetOrder(owner).After.ToArray();
    public static void SetPriority(object owner,int value)=>SetOrder(owner,GetOrder(owner) with{Priority=value});
    public static void SetId(object owner,string value)=>SetOrder(owner,GetOrder(owner) with{Id=value});
    public static void SetBefore(object owner,IEnumerable<string> value)=>SetOrder(owner,GetOrder(owner) with{Before=value?.ToArray()??[]});
    public static void SetAfter(object owner,IEnumerable<string> value)=>SetOrder(owner,GetOrder(owner) with{After=value?.ToArray()??[]});
    static void SetOrder(object owner,Ordering next)
    {
        lock(Gate){var lease=GetLease(owner);var previous=GetOrder(owner);Orders.Remove(lease.Adapter);Orders.Add(lease.Adapter,next);try{if(lease.Applied){if(lease.Method.ContainsGenericParameters){RebuildOpenTargets(lease.Method);}else{var state=Get(lease.Method);Publish(state,Build(state,Effective(state,state.Modifiers)),true);}}}catch{Orders.Remove(lease.Adapter);Orders.Add(lease.Adapter,previous);throw;}}
    }
}
