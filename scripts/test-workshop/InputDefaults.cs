using RotatingArtLauncher;
namespace RotatingArtLauncher {internal sealed record GameEntry(string Title,string AssemblyPath);}
static class InputDefaults {
 internal static void Run(string root) {
  var game=new GameEntry("Test",Path.Combine(root,"tModLoader.dll"));
  var profile=InputProfile.Load(game);
  if(profile.Get("ControlStyle")!="Pocket controls")throw new Exception("New profiles must use Pocket controls");
  profile.Save("Jump","Space");
  if(InputProfile.Load(game).Get("ControlStyle")!="Pocket controls")throw new Exception("Default not persisted with profile");
  profile.Save("ControlStyle","Original controls");
  if(InputProfile.Load(game).Get("ControlStyle")!="Original controls")throw new Exception("Explicit Original controls selection overwritten");
  Console.WriteLine("PASS Pocket controls default and persistence; explicit Original controls preserved");
 }
}
