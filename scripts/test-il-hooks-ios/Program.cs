using Foundation;
using UIKit;
using System.Reflection.Emit;
using System.Text.Json.Nodes;
using MonoMod.Utils;
using MonoMod.Cil;
UIApplication.Main(args,null,typeof(ProbeApp));
[Register("ProbeApp")]public sealed class ProbeApp:UIApplicationDelegate {
 public override UISceneConfiguration GetConfiguration(UIApplication app,UISceneSession session,UISceneConnectionOptions options)=>new("Probe",session.Role){DelegateClass=new ObjCRuntime.Class(typeof(ProbeScene))};
}
[Register("ProbeScene")]public sealed class ProbeScene:UIResponder,IUIWindowSceneDelegate {
 [Export("window")]public UIWindow? Window{get;set;}
 [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All,typeof(LegacyTextureStreaming.ManagedHookSlot))]
 [Export("scene:willConnectToSession:options:")]public void Connect(UIScene scene,UISceneSession session,UISceneConnectionOptions options){
  Window=new UIWindow((UIWindowScene)scene){RootViewController=new UIViewController()};Window.MakeKeyAndVisible();var result=new JsonObject();
  try{var method=new DynamicMethod("Probe",typeof(int),Type.EmptyTypes);var il=method.GetILGenerator();il.Emit(OpCodes.Ldc_I4,17);il.Emit(OpCodes.Ret);result["dynamicMethod"] = ((Func<int>)method.CreateDelegate(typeof(Func<int>)))();}catch(Exception e){result["dynamicError"]=e.ToString();}
  try{using var dmd=new DynamicMethodDefinition(typeof(ProbeScene).GetMethod(nameof(Original))!);using var context=new ILContext(dmd.Definition);var cursor=new ILCursor(context);cursor.GotoNext(i=>i.MatchLdcI4(7));cursor.Next.OpCode=Mono.Cecil.Cil.OpCodes.Ldc_I4;cursor.Next.Operand=29;var generated=dmd.Generate();result["modified"] = ((Func<int>)generated.CreateDelegate(typeof(Func<int>)))();result["original"]=Original();}catch(Exception e){result["ilError"]=e.ToString();}
  try {
   using var image=Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(ILFixture.Target).Assembly.Location);image.Name.Name="ILFixture.NativeGenerated";image.MainModule.GetType(typeof(ILFixture.Target).FullName).Methods.Single(m=>m.Name=="Body").Name="<RALOriginal>Value";
   GrassProbeBody.Copy(image.MainModule,Path.Combine(NSBundle.MainBundle.BundlePath,"grass-source.dll"));
   PortableBridge.PrepareIlTargets(image.MainModule);
   using var memory=new MemoryStream();image.Write(memory);var fixture=new IsolatedFixture().LoadFromStream(new MemoryStream(memory.ToArray())).GetType(typeof(ILFixture.Target).FullName!)!;fixture.GetMethod("Setup")!.Invoke(null,null);var target=fixture.GetMethod("Value")!;
   int Value()=>(int)target.Invoke(null,null)!;
   ILContext.Manipulator first=il=>{var c=new ILCursor(il);c.GotoNext(i=>i.MatchLdcI4(7));c.Next!.OpCode=Mono.Cecil.Cil.OpCodes.Ldc_I4;c.Next.Operand=29;};
   ILContext.Manipulator second=il=>{var c=new ILCursor(il);c.GotoNext(i=>i.MatchLdcI4(29));c.Next!.OpCode=Mono.Cecil.Cil.OpCodes.Ldc_I4;c.Next.Operand=41;};
   result["baseline"]=Value();PocketRuntime.ManagedILHooks.Modify(target,first);result["dispatcherModified"]=Value();PocketRuntime.ManagedILHooks.Modify(target,second);result["composed"]=Value();
   PocketRuntime.ManagedILHooks.Unmodify(target,second);result["secondRemoved"]=Value();PocketRuntime.ManagedILHooks.Unmodify(target,first);result["restored"]=Value();
   ILContext.Manipulator emitted=il=>{var c=new ILCursor(il);c.GotoNext(i=>i.MatchLdcI4(7));c.Remove();c.EmitDelegate<Func<int>>(()=>31);};
   var on=(Func<Func<int>,int>)(orig=>orig()+100);LegacyTextureStreaming.ManagedHookSlot.Add("ILFixture.Value",on);PocketRuntime.ManagedILHooks.Modify(target,emitted);result["emittedWithOn"]=Value();PocketRuntime.ManagedILHooks.Unmodify(target,emitted);result["onPreserved"]=Value();LegacyTextureStreaming.ManagedHookSlot.Remove("ILFixture.Value",on);
   var recursive=fixture.Assembly.GetType("ILFixture.RecursiveTerrainProbe")!;
   result["recursive1000"]=(int)recursive.GetMethod("Walk")!.Invoke(null,[1000])!;
   result["recursiveVisits"]=(int)recursive.GetField("Visits")!.GetValue(null)!;
   File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"probe-stage.txt"),"starting exact upstream SpreadGrass IL");
   var grass=fixture.Assembly.GetType("Terraria.WorldGen")!;
   if(File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"grass-warm"))) {
    var spread=grass.GetMethod("SpreadGrass")!;var color=Activator.CreateInstance(spread.GetParameters()[5].ParameterType);
    for(int n=0;n<1100;n++)spread.Invoke(null,[-1,-1,0,2,false,color]);
    result["grassWarmCalls"]=1100;
   }
   result["exactUpstreamGrass"]=(int)grass.GetMethod("RunGrassProbe")!.Invoke(null,null)!;
   var plain=fixture.Assembly.GetType("ILFixture.Plain")!;foreach(var member in plain.GetMethods(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.DeclaredOnly))foreach(var parameter in member.GetParameters())if(parameter.IsOptional)result["optionalParameterDefault"]=(int)parameter.DefaultValue!;var ctor=plain.GetConstructor([typeof(int)])!;PocketRuntime.ManagedILHooks.Modify(ctor,first);var obj=ctor.Invoke([2]);result["constructor"]= (int)plain.GetField("Number")!.GetValue(obj)!;PocketRuntime.ManagedILHooks.Unmodify(ctor,first);
   var staticType=fixture.Assembly.GetType("ILFixture.StaticFields")!;var staticCtor=staticType.TypeInitializer!;PocketRuntime.ManagedILHooks.Modify(staticCtor,first);result["staticConstructor"]=(int)staticType.GetField("Number")!.GetValue(null)!;PocketRuntime.ManagedILHooks.Unmodify(staticCtor,first);
   var ordinary=plain.GetMethod("Ordinary")!;PocketRuntime.ManagedILHooks.Modify(ordinary,first);result["unprepared"]=(int)ordinary.Invoke(obj,[2])!;PocketRuntime.ManagedILHooks.Unmodify(ordinary,first);
   var open=plain.GetMethod("Generic")!;PocketRuntime.ManagedILHooks.Modify(open,first);result["genericFuture"]=(int)open.MakeGenericMethod(typeof(string)).Invoke(obj,["a",2])!;PocketRuntime.ManagedILHooks.Unmodify(open,first);result["genericRestored"]=(int)open.MakeGenericMethod(typeof(string)).Invoke(obj,["a",2])!;
   var fail=plain.GetMethod("Failure")!;ILContext.Manipulator bad=_=>throw new InvalidOperationException("expected generic failure");PocketRuntime.ManagedILHooks.Modify(fail,bad);var failed=fail.MakeGenericMethod(typeof(string));try{failed.Invoke(obj,null);}catch(System.Reflection.TargetInvocationException error)when(error.InnerException?.Message=="expected generic failure"){result["genericFailureReported"]=true;}PocketRuntime.ManagedILHooks.Unmodify(fail,bad);result["genericFailureRecovery"]=(int)failed.Invoke(obj,null)!;
   var owner=new object();PocketRuntime.ManagedILHooks.Create(owner,target,first,null,null,false);result["manualBefore"]=Value();PocketRuntime.ManagedILHooks.Apply(owner);result["manualApplied"]=Value();PocketRuntime.ManagedILHooks.Dispose(owner);result["disposed"]=Value();
  }catch(Exception e){result["dispatchError"]=e.ToString();}
  File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"probe.json"),result.ToJsonString());
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public static int Original()=>7;
}

sealed class IsolatedFixture:System.Runtime.Loader.AssemblyLoadContext {protected override System.Reflection.Assembly? Load(System.Reflection.AssemblyName name)=>Assemblies.FirstOrDefault(a=>a.GetName().Name==name.Name)??Default.Assemblies.FirstOrDefault(a=>a.GetName().Name==name.Name);}
