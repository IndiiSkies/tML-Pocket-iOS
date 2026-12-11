using System.Reflection;
using System.Text;
if(args.Length != 2) throw new ArgumentException("Usage: ExportGameplayFonts <game-directory> <output-directory>");
var game=Path.GetFullPath(args[0]);
var destination=Path.GetFullPath(args[1]);
Directory.CreateDirectory(destination);
var asm=Assembly.LoadFrom(Path.Combine(game,"FNA.dll"));var type=asm.GetType("Microsoft.Xna.Framework.Content.LzxDecoder",true)!;
foreach(var font in new[]{"Death_Text","Mouse_Text"}){
 using var input=File.OpenRead(Path.Combine(game,"Content/Fonts",font+".xnb"));using var header=new BinaryReader(input);
 var magic=header.ReadBytes(6);var total=header.ReadInt32();var expanded=header.ReadInt32();Console.WriteLine($"{font}: {total} -> {expanded}");
 using var output=new MemoryStream(expanded);var decoder=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{16},null)!;var method=type.GetMethod("Decompress",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)!;
 while(input.Position<input.Length){int a=input.ReadByte(),b=input.ReadByte();if(b<0)break;int frame=32768,block=(a<<8)|b;if(a==255){frame=(b<<8)|input.ReadByte();block=(input.ReadByte()<<8)|input.ReadByte();}if(frame==0||block==0)break;
 long end=input.Position+block;int code=(int)method.Invoke(decoder,new object[]{input,block,output,frame})!;if(code!=0)throw new Exception("LZX "+code);input.Position=end;}
 if(output.Length!=expanded)throw new Exception($"size {output.Length} vs {expanded}");output.Position=0;using var r=new BinaryReader(output,Encoding.UTF8,true);
 int types=r.Read7BitEncodedInt();for(int i=0;i<types;i++){r.ReadString();r.ReadInt32();}r.Read7BitEncodedInt();r.Read7BitEncodedInt();
 float spacing=r.ReadSingle();int lineSpacing=r.ReadInt32();char fallback=r.ReadChar();int pages=r.ReadInt32();Console.WriteLine($"spacing {spacing} lines {lineSpacing} default {fallback} pages {pages}");
 var glyphs=new Dictionary<int,FontGlyph>();var root=Path.Combine(destination,font);Directory.CreateDirectory(root);
 int[][] Rects(){r.Read7BitEncodedInt();int n=r.ReadInt32();return Enumerable.Range(0,n).Select(_=>new[]{r.ReadInt32(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32()}).ToArray();}
 for(int page=0;page<pages;page++){
 r.Read7BitEncodedInt();int format=r.ReadInt32(),w=r.ReadInt32(),h=r.ReadInt32(),levels=r.ReadInt32();Console.WriteLine($"page {page}: format {format} {w}x{h} levels {levels}");
 for(int mip=0;mip<levels;mip++){int len=r.ReadInt32();byte[] pixels=r.ReadBytes(len);if(mip==0){if(format!=0) {
 var utility=asm.GetType("Microsoft.Xna.Framework.Graphics.DxtUtil",true)!;
 string decoderName=format switch {4=>"DecompressDxt1",5=>"DecompressDxt3",6=>"DecompressDxt5",_=>throw new Exception("Font pixel format "+format)};
 pixels=(byte[])utility.GetMethod(decoderName,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(byte[]),typeof(int),typeof(int)},null)!.Invoke(null,new object[]{pixels,w,h})!;
 }
 if(pixels.Length!=w*h*4)throw new Exception("Font texture size");using var raw=new BinaryWriter(File.Create(Path.Combine(root,page+".rawimg")));raw.Write(1);raw.Write(w);raw.Write(h);raw.Write(pixels);}}
 var bounds=Rects();var padding=Rects();r.Read7BitEncodedInt();int count=r.ReadInt32();var chars=Enumerable.Range(0,count).Select(_=>r.ReadChar()).ToArray();r.Read7BitEncodedInt();int kernCount=r.ReadInt32();var kerning=Enumerable.Range(0,kernCount).Select(_=>new[]{r.ReadSingle(),r.ReadSingle(),r.ReadSingle()}).ToArray();
 if(count!=bounds.Length||count!=padding.Length||count!=kernCount)throw new Exception("Glyph table count");
 for(int i=0;i<count;i++)glyphs[(int)chars[i]]=new FontGlyph(page,bounds[i],padding[i],kerning[i]);
 }
 using(var binary=new BinaryWriter(File.Create(Path.Combine(root,"font.index")))){
 binary.Write(0x31464250);binary.Write(spacing);binary.Write(lineSpacing);binary.Write((ushort)fallback);binary.Write((ushort)pages);binary.Write(glyphs.Count);
 foreach(var pair in glyphs.OrderBy(p=>p.Key)){
 binary.Write((ushort)pair.Key);binary.Write((ushort)pair.Value.page);
 foreach(int n in pair.Value.glyph)binary.Write(checked((short)n));
 foreach(int n in pair.Value.padding)binary.Write(checked((short)n));
 foreach(float n in pair.Value.kerning)binary.Write(n);
 }}
 File.WriteAllText(Path.Combine(root,"font.json"),System.Text.Json.JsonSerializer.Serialize(new{spacing,lineSpacing,fallback=(int)fallback,pages,glyphs}));
 Console.WriteLine($"Exported {glyphs.Count} glyphs; consumed {output.Position}/{output.Length}");
}

record FontGlyph(int page,int[] glyph,int[] padding,float[] kerning);
