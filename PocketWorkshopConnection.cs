using SteamKit2;
using SteamKit2.Discovery;
namespace RotatingArtLauncher.Workshop;

// Anonymous counterpart of upstream SteamSession.WithWorkshopConnectionAsync.
// The launcher never asks for, stores or forwards Steam credentials.
internal static class PocketWorkshopConnection
{
    private sealed class ConnectionTrace(string id) : IDebugListener, IDisposable {
        public string Diagnostic { get; private set; } = "Steam disconnected.";
        public void WriteLine(string category,string message) {
            if(!category.Contains(id,StringComparison.Ordinal))return;
            if(message.Contains("WebSocketException"))Diagnostic="Steam WebSocket handshake failed.";
            else if(message.Contains("AuthenticationException")||message.Contains("certificate",StringComparison.OrdinalIgnoreCase))Diagnostic="Steam TLS/certificate handshake failed.";
            else if(message.Contains("SocketException"))Diagnostic="Steam network connection was refused or interrupted.";
            else if(message.Contains("NameResolution"))Diagnostic="Steam DNS lookup failed.";
            try { lock(typeof(ConnectionTrace)) {
                string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"workshop-connection.log");
                if(File.Exists(file)&&new FileInfo(file).Length>128*1024)File.WriteAllText(file,"");
                File.AppendAllText(file,category+" "+message+"\n");
            }}catch(IOException){}

        }
        public void Dispose()=>DebugLog.RemoveListener(this);
    }
    private sealed class AnonymousMachineInfo : IMachineInfoProvider {
        public byte[]? GetMachineGuid()=>null;
        public byte[]? GetMacAddress()=>null;
        public byte[]? GetDiskId()=>null;
    }
    internal static async Task<T> Run<T>(Func<SteamClient,CancellationToken,Task<T>> operation, CancellationToken ct)
    {
        Exception? failure=null;
        foreach(var protocol in new[]{ProtocolTypes.WebSocket,ProtocolTypes.Tcp}) {
            ct.ThrowIfCancellationRequested();
            using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct);
            string identifier="pocket-ios-"+Guid.NewGuid().ToString("N");
            using var trace=new ConnectionTrace(identifier);DebugLog.Enabled=true;DebugLog.AddListener(trace);
            var client=new SteamClient(SteamConfiguration.Create(c=>c.WithProtocolTypes(protocol)
                .WithHttpClientFactory(_=>new HttpClient(new SocketsHttpHandler { ConnectTimeout=TimeSpan.FromSeconds(15) }) { Timeout=TimeSpan.FromSeconds(30) }).WithMachineInfoProvider(new AnonymousMachineInfo()).WithConnectionTimeout(TimeSpan.FromSeconds(15)).WithServerListProvider(new MemoryServerListProvider())),identifier);
            var callbacks=new CallbackManager(client);
            var connected=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var loggedOn=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var a=callbacks.Subscribe<SteamClient.ConnectedCallback>(_=>connected.TrySetResult());
            using var b=callbacks.Subscribe<SteamUser.LoggedOnCallback>(r=>{
                if(r.Result==EResult.OK)loggedOn.TrySetResult();else loggedOn.TrySetException(new IOException($"Steam anonymous sign-in failed: {r.Result}"));
            });
            using var d=callbacks.Subscribe<SteamClient.DisconnectedCallback>(_=>{
                connected.TrySetException(new IOException(trace.Diagnostic));loggedOn.TrySetException(new IOException(trace.Diagnostic));lifetime.Cancel();
            });
            var pump=Task.Run(()=>{while(!lifetime.IsCancellationRequested)callbacks.RunWaitCallbacks(TimeSpan.FromMilliseconds(100));});
            bool ready=false;
            try {
                client.Connect();await connected.Task.WaitAsync(TimeSpan.FromSeconds(25),ct);
                client.GetHandler<SteamUser>()!.LogOnAnonymous();await loggedOn.Task.WaitAsync(TimeSpan.FromSeconds(35),ct);
                ready=true;
                return await operation(client,lifetime.Token);
            } catch(Exception ex) when(!ready&&!ct.IsCancellationRequested) { failure=ex; }
            finally { lifetime.Cancel();client.Disconnect();await pump; }

        }
        throw new IOException("Could not connect to Steam Workshop. Check your connection and retry. "+failure?.Message,failure);
    }
}
