using System.Text;
namespace RotatingArtLauncher;

// Mobile Console can have a null sink in the hosted runtime. Forward complete,
// bounded lines through the launcher's existing nonblocking native capture.
internal sealed class NativeConsoleWriter(Action<string> sink) : TextWriter
{
    private readonly StringBuilder pending=new();
    private readonly object gate=new();
    public override Encoding Encoding=>Encoding.UTF8;
    public override void Write(char value)
    {
        lock(gate)
        {
            if(value=='\n'){Emit();return;}
            if(value!='\r')pending.Append(value);
            if(pending.Length>=4096)Emit();
        }
    }
    public override void Write(string? value){if(value!=null)lock(gate)foreach(char c in value)Write(c);}
    public override void WriteLine(string? value){lock(gate){Write(value);Emit();}}
    public override void Flush(){lock(gate)if(pending.Length>0)Emit();}
    private void Emit(){sink(pending.ToString());pending.Clear();}
}
