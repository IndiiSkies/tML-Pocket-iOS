using RotatingArtLauncher;
using System.Runtime.InteropServices;
var output=args[0];int chars=0;long nativeAccepted=0;Native.GetNonBlocking(1,out var before);
using(var capture=new PocketProcessCapture((channel,value)=>Interlocked.Add(ref chars,value.Length))) {
 var bytes=System.Text.Encoding.UTF8.GetBytes(new string('N',4096));
 for(int i=0;i<256;i++){Console.WriteLine(new string('M',4096));var written=Native.write(1,bytes,(nuint)bytes.Length);if(written>0)nativeAccepted+=(long)written;}
 var deadline=DateTime.UtcNow.AddSeconds(5);while(Volatile.Read(ref chars)<1048832+nativeAccepted&&DateTime.UtcNow<deadline)Thread.Sleep(10);
}
Native.GetNonBlocking(1,out var after);if(before!=after)throw new Exception("Console mode not restored");
if(chars!=1048832+nativeAccepted)throw new Exception("Captured logs differ from accepted output");
// Simulate the runtime holding a lock which prevents the managed reader from
// processing more native compiler output. A full native pipe must not block.
using var entered=new ManualResetEventSlim();using var release=new ManualResetEventSlim();int delayedChars=0;long delayedAccepted=0;
using(var delayedCapture=new PocketProcessCapture((channel,value)=>{entered.Set();release.Wait();Interlocked.Add(ref delayedChars,value.Length);})) {
 var block=System.Text.Encoding.UTF8.GetBytes(new string('D',4096));
 delayedAccepted+=(long)Native.write(1,block,(nuint)block.Length);
 if(!entered.Wait(2000))throw new Exception("Native capture did not begin");
 var timer=System.Diagnostics.Stopwatch.StartNew();
 for(int i=0;i<1024;i++){var written=Native.write(1,block,(nuint)block.Length);if(written>0)delayedAccepted+=(long)written;}
 if(timer.ElapsedMilliseconds>2000)throw new Exception("Blocked native reader stalled writer");
 release.Set();var deadline=DateTime.UtcNow.AddSeconds(3);while(delayedChars<delayedAccepted&&DateTime.UtcNow<deadline)Thread.Sleep(10);
}
if(delayedChars!=delayedAccepted)throw new Exception("Accepted delayed output lost");
File.WriteAllText(output,System.Text.Json.JsonSerializer.Serialize(new{captured=chars,managed=1048832,nativeAccepted,delayedAccepted}));
static class Native {[DllImport("libSystem.Native",EntryPoint="SystemNative_FcntlGetIsNonBlocking")]internal static extern int GetNonBlocking(nint fd,out int value);[DllImport("libSystem.B.dylib")]internal static extern nint write(int fd,byte[] bytes,nuint count);}
