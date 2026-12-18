using RotatingArtLauncher;
var lines=new List<string>();using var writer=new NativeConsoleWriter(lines.Add);
writer.Write("partial");writer.Write(" line\r\nnext");writer.Flush();
if(!lines.SequenceEqual(new[]{"partial line","next"}))throw new Exception("Chunk/newline capture failed");
lines.Clear();writer.WriteLine(new string('x',10000));if(lines.Any(l=>l.Length>4096)||string.Concat(lines).Length!=10000)throw new Exception("Line bound lost content");
lines.Clear();Parallel.For(0,100,i=>writer.WriteLine("line "+i));if(lines.Count!=100||lines.Distinct().Count()!=100)throw new Exception("Concurrent lines interleaved");
Console.WriteLine("PASS native console capture: chunks, CRLF, flush, bounded long lines and concurrent writes");
