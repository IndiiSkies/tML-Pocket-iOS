using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RotatingArtLauncher;

// Port of upstream nativeStartGameLog's pipe capture; leaves signal handlers alone.
internal sealed class PocketProcessCapture:IDisposable
{
    private sealed class Pipe(int target, int original, int originalNonBlocking)
    {
        private readonly object gate = new();
        private bool closed;
        internal int Target => target;
        internal Thread Worker { get; set; } = null!;
        internal void RestoreTarget() => dup2(original, target);

        internal void Mirror(byte[] bytes, int count)
        {
            lock (gate)
            {
                // Console mirroring is best effort. The device reader may have detached.
                if (!closed && count > 0) _ = write(original, bytes, (nuint)count);
            }
        }

        internal void Close()
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                SetNonBlocking(original, originalNonBlocking);
                close(original);
            }
        }
    }

    private readonly List<Pipe> pipes = [];
    private readonly Action<string,string> append;
    private volatile bool stopping;
    private readonly TextWriter originalOut=Console.Out;
    private readonly TextWriter originalError=Console.Error;
    [StructLayout(LayoutKind.Sequential)]private struct PollFd { public int fd;public short events;public short revents; }
    [DllImport("libSystem.B.dylib")]private static extern int pipe([Out]int[] fds);
    [DllImport("libSystem.B.dylib")]private static extern int dup(int fd);
    [DllImport("libSystem.B.dylib")]private static extern int dup2(int from,int to);
    [DllImport("libSystem.B.dylib")]private static extern int close(int fd);
    // Use the runtime shim: direct variadic fcntl P/Invoke has a different arm64 ABI.
    [DllImport("libSystem.Native",EntryPoint="SystemNative_FcntlGetIsNonBlocking",SetLastError=true)]private static extern int GetNonBlocking(nint fd,out int value);
    [DllImport("libSystem.Native",EntryPoint="SystemNative_FcntlSetIsNonBlocking",SetLastError=true)]private static extern int SetNonBlocking(nint fd,int value);
    [DllImport("libSystem.B.dylib")]private static extern nint write(int fd,byte[] bytes,nuint count);
    [DllImport("libSystem.B.dylib")]private static extern int poll(ref PollFd fd,nuint count,int milliseconds);
    [DllImport("libSystem.B.dylib")]private static extern int fflush(IntPtr stream);
    internal PocketProcessCapture(Action<string,string> append)
    {
        this.append=append;
        try {
            originalOut.Flush();originalError.Flush();fflush(IntPtr.Zero);Start(1,"stdout");Start(2,"stderr");
            Console.SetOut(new CaptureWriter(value=>Managed(1,"stdout",value,originalOut)));
            Console.SetError(new CaptureWriter(value=>Managed(2,"stderr",value,originalError)));
        }catch{Dispose();throw;}
    }
    private void Start(int target,string channel)
    {
        var fds=new int[2];if(pipe(fds)!=0)throw new IOException("Could not create process log pipe.");
        // Native runtime code can log while holding a lock needed by managed
        // capture workers. It must never wait for that worker to drain the pipe.
        if(SetNonBlocking(fds[1],1)<0){close(fds[0]);close(fds[1]);throw new IOException("Could not make native log capture nonblocking.");}
        var original=dup(target);
        if(original<0||dup2(fds[1],target)<0){close(fds[0]);close(fds[1]);if(original>=0)close(original);throw new IOException("Could not redirect process log stream.");}
        close(fds[1]);
        var gotFlags=GetNonBlocking(original,out var originalNonBlocking);
        if(gotFlags<0||SetNonBlocking(original,1)<0) {
            dup2(original,target);close(fds[0]);close(original);
            throw new IOException("Could not make console mirroring nonblocking.");
        }
        var connection = new Pipe(target, original, originalNonBlocking);
        var worker=new Thread(()=> {
            try {
                using var stream=new FileStream(new SafeFileHandle((IntPtr)fds[0],true),FileAccess.Read,4096,false);
                var buffer=new byte[4096];var chars=new char[4096];var decoder=Encoding.UTF8.GetDecoder();
                var descriptor=new PollFd{fd=fds[0],events=1};
                while(true) {
                    var ready=poll(ref descriptor,1,100);
                    if(ready<0)break;
                    if(ready==0){if(stopping)break;continue;}
                    var count=stream.Read(buffer,0,buffer.Length);if(count==0)break;
                    // Preserve the original console sink without writing back into the pipe.
                    var size=decoder.GetChars(buffer,0,count,chars,0,false);if(size>0)append(channel,new string(chars,0,size));
                    connection.Mirror(buffer,count);
                }
            }catch(Exception e){append("diagnostics","Process log capture stopped: "+e.Message);}
        }){IsBackground=true,Name="Pocket diagnostic "+channel};
        connection.Worker = worker;
        pipes.Add(connection);
        worker.Start();
    }
    private void Managed(int target,string channel,string value,TextWriter fallback)
    {
        if(stopping){fallback.Write(value);return;}
        var connection = pipes.First(p => p.Target == target);
        var bytes=Encoding.UTF8.GetBytes(value);append(channel,value);connection.Mirror(bytes,bytes.Length);
    }
    private sealed class CaptureWriter(Action<string> write):TextWriter
    {
        public override Encoding Encoding=>Encoding.UTF8;
        public override void Write(string? value){if(value!=null)write(value);}
        public override void Write(char value)=>write(value.ToString());
        public override void WriteLine(string? value)=>write((value??"")+Environment.NewLine);
    }
    public void Dispose()
    {
        if(stopping)return;
        Console.SetOut(originalOut);Console.SetError(originalError);fflush(IntPtr.Zero);
        foreach (var pipe in pipes) pipe.RestoreTarget();
        stopping = true;
        // Both readers share a deadline. A slow log write cannot consume the
        // process-exit watchdog budget, and a late reader cannot reuse a closed fd.
        long deadline = Environment.TickCount64 + 250;
        foreach (var pipe in pipes)
        {
            int remaining = (int)Math.Max(0, deadline - Environment.TickCount64);
            if (remaining > 0) pipe.Worker.Join(remaining);
            pipe.Close();
        }
    }
}
