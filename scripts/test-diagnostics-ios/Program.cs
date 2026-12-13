using Foundation;
using UIKit;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.IO.Compression;
using RotatingArtLauncher;

UIApplication.Main(args,null,typeof(DiagnosticsDelegate));
[Register("DiagnosticsDelegate")]
public sealed class DiagnosticsDelegate:UIApplicationDelegate
{
    public override UISceneConfiguration GetConfiguration(UIApplication application,UISceneSession session,UISceneConnectionOptions options)=>new("Diagnostics",session.Role){DelegateClass=new ObjCRuntime.Class(typeof(DiagnosticsSceneDelegate))};
}
[Register("DiagnosticsSceneDelegate")]
public sealed class DiagnosticsSceneDelegate:UIResponder,IUIWindowSceneDelegate
{
    [Export("window")]public UIWindow? Window{get;set;}
    [Export("scene:willConnectToSession:options:")]
    public void Connect(UIScene scene,UISceneSession sceneSession,UISceneConnectionOptions options)
    {
        Window=new UIWindow((UIWindowScene)scene){RootViewController=new UIViewController()};Window.MakeKeyAndVisible();
        var output=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"validation.json");
        try {
            var recovery=NSProcessInfo.ProcessInfo.Arguments.Contains("--recover");PocketDiagnostics.Initialize();
            if(recovery) {
                var session=PocketDiagnostics.Pending??throw new Exception("No interrupted run recovered");
                var report=File.ReadAllText(Path.Combine(PocketDiagnostics.Journal.DirectoryFor(session),"report.log"));
                if(!report.Contains("interrupted-unknown"))throw new Exception("Incorrect interrupted status");
                File.WriteAllText(output,new JsonObject{["passed"]=true,["recovered"]=session}.ToJsonString());
            } else {
                var game=new GameEntry("Synthetic diagnostic fixture",typeof(DiagnosticsDelegate).Assembly.Location);
                var session=PocketDiagnostics.Begin(game,new InputProfile());PocketDiagnostics.Runtime("JITless","Mono interpreter","Metal");PocketDiagnostics.Stage("Synthetic validation — no game launched");
                Console.WriteLine("IOS-MANAGED-CAPTURE-OK");var bytes=Encoding.UTF8.GetBytes("IOS-NATIVE-CAPTURE-OK\n");Native.write(2,bytes,(nuint)bytes.Length);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--native-abort")) {
                    File.WriteAllText(output,new JsonObject{["nativeCrashPrepared"]=true,["session"]=session}.ToJsonString());
                    Thread.Sleep(100);Native.abort();
                }
                PocketDiagnostics.Finish(null,new InvalidOperationException("SYNTHETIC-MANAGED-FAILURE"));
                var folder=PocketDiagnostics.Journal.DirectoryFor(session);var metadata=JsonNode.Parse(File.ReadAllText(Path.Combine(folder,"session.json")))!;
                var report=File.ReadAllText(Path.Combine(folder,"report.log"));
                foreach(var marker in new[]{"IOS-MANAGED-CAPTURE-OK","IOS-NATIVE-CAPTURE-OK","SYNTHETIC-MANAGED-FAILURE","JITless"})if(!report.Contains(marker))throw new Exception("Missing "+marker);
                if(string.IsNullOrWhiteSpace(metadata["specs"]?["model"]?.ToString()))throw new Exception("Device model missing");
                var archive=PocketDiagnostics.Archive(session,game);using(var zip=ZipFile.OpenRead(archive))if(zip.GetEntry("session.json")==null)throw new Exception("Bad ZIP");
                var gameArchive=PocketDiagnostics.GameArchive(game);
                using(var zip=ZipFile.OpenRead(gameArchive)) {
                    foreach(var name in new[]{"recent-logs.txt","session.json","game-process.log"})if(zip.GetEntry(name)==null)throw new Exception("Game export missing "+name);
                    if(!Path.GetFileName(gameArchive).StartsWith("tML-game-"))throw new Exception("Incorrect game export name");
                }
                using(var zip=ZipFile.OpenRead(PocketDiagnostics.LauncherArchive())) {
                    if(zip.GetEntry("report.txt")==null||zip.GetEntry("device.json")==null)throw new Exception("Launcher export missing summary");
                }
                if(PocketDiagnostics.LatestCrash()!=session)throw new Exception("Latest crash selection failed");
                PocketDiagnostics.Dismiss(session);var pending=PocketDiagnostics.Begin(game,new InputProfile());PocketDiagnostics.Stage("Synthetic interrupted-run recovery fixture");
                File.WriteAllText(output,new JsonObject{["passed"]=true,["managedSession"]=session,["interruptedSession"]=pending,["archive"]=Path.GetFileName(archive),["device"]=metadata["device"]!.DeepClone()}.ToJsonString());
            }
        }catch(Exception error){File.WriteAllText(output,new JsonObject{["passed"]=false,["error"]=error.ToString()}.ToJsonString());}
    }
}
static class Native{[DllImport("libSystem.B.dylib")]internal static extern nint write(int fd,byte[] bytes,nuint count);[DllImport("libSystem.B.dylib")]internal static extern void abort();}
namespace RotatingArtLauncher {
 internal sealed record GameEntry(string Title,string AssemblyPath);
 internal sealed class InputProfile{public string Get(string id,string fallback="")=>id=="Runtime"?"Automatic":fallback;}
 internal static class TModLoaderCompatibility{public static string SaveDirectory(string path)=>Path.Combine(Path.GetDirectoryName(path)!,"NoGameData");}
 internal static class SdlInput{public static uint FrameSerial()=>0;}
}
