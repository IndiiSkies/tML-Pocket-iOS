using MobileJoystick;using Microsoft.Xna.Framework.Input.Touch;
var root=Path.Combine(Path.GetTempPath(),"pocket-touch-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);PocketUIBridge.SourceInputRoot=root;
var queue=Path.Combine(root,"ui-touch-input");Directory.CreateDirectory(queue);string token=Guid.NewGuid().ToString("N");long serial=0;
void Lease(string c){File.WriteAllText(Path.Combine(root,"ui-touch-lease"),PocketUIBridge.SourceInputSession+"|"+c);}
void Event(int id,string phase,float x=.1f,float y=.2f,string connection=null,string session=null){var n=++serial;File.WriteAllText(Path.Combine(queue,n.ToString("D20")+".txt"),$"{session??PocketUIBridge.SourceInputSession}|{connection??token}|{n}|{id}|{phase}|{x.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{y.ToString(System.Globalization.CultureInfo.InvariantCulture)}");}
void Check(bool value,string label){if(!value)throw new Exception(label);}
try {
 Lease(token);Event(1,"down");Event(1,"up",.3f,.4f);MobileTouchInput.BeginFrame();var s=MobileTouchInput.GetState();Check(s.Count==1&&s[0].State==TouchLocationState.Pressed,"fast tap press retained");
 MobileTouchInput.BeginFrame();s=MobileTouchInput.GetState();Check(s[0].State==TouchLocationState.Released&&s[0].Position.X==300,"fast tap release retained");MobileTouchInput.BeginFrame();Check(MobileTouchInput.GetState().Count==0,"released removed");
 Event(2,"down");Event(3,"down");MobileTouchInput.BeginFrame();Check(MobileTouchInput.GetState().Count==2,"independent fingers");Event(2,"move",.5f);Event(3,"cancel");MobileTouchInput.BeginFrame();s=MobileTouchInput.GetState();Check(s[0].Position.X==500&&s[1].State==TouchLocationState.Invalid,"move and cancellation");
 string old=token;token=Guid.NewGuid().ToString("N");Lease(token);Event(4,"down",connection:old);Event(5,"down",session:Guid.NewGuid().ToString("N"));Event(6,"bogus");Event(7,"down",float.NaN);MobileTouchInput.BeginFrame();Check(MobileTouchInput.GetState().Count==0,"new connection resets and rejects old invalid messages");
 for(int i=0;i<18;i++)Event(i,"down");MobileTouchInput.BeginFrame();Check(MobileTouchInput.GetState().Count==16,"bounded contacts");
 File.SetLastWriteTimeUtc(Path.Combine(root,"ui-touch-lease"),DateTime.UtcNow.AddSeconds(-3));MobileTouchInput.BeginFrame();Check(!MobileTouchInput.Live&&MobileTouchInput.GetState().Count==0,"expired lease resets contacts");
 Console.WriteLine("PASS: actual UIKit touch connector preserves fast-tap edges, independent contacts, movement, cancellation, session/connection isolation, finite coordinates, contact limit and expired-lease reset");
}finally{Directory.Delete(root,true);}
public static class PocketUIBridge {public static string SourceInputRoot;public static string SourceInputSession="0123456789abcdef0123456789abcdef";}
namespace Terraria {public static class Main {public static int screenWidth=1000,screenHeight=600;}}
namespace MobileJoystick {static class LegacyNumbers {internal static bool IsFinite(float n)=>float.IsFinite(n);}}
