using Microsoft.Xna.Framework;
using ReLogic.Graphics;
using System.Text.Json;
using System.Reflection;
var results=new List<object>();
foreach(var name in new[]{"Death_Text","Mouse_Text"}){
 using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(args[0],name,"font.json")));var r=doc.RootElement;
 var font=new DynamicSpriteFont(r.GetProperty("spacing").GetSingle(),r.GetProperty("lineSpacing").GetInt32(),(char)r.GetProperty("fallback").GetInt32());
 var entries=r.GetProperty("glyphs").EnumerateObject().ToArray();
 Rectangle Rect(JsonElement a){var n=a.EnumerateArray().Select(v=>v.GetInt32()).ToArray();return new(n[0],n[1],n[2],n[3]);}
 var groups=entries.GroupBy(e=>e.Value.GetProperty("page").GetInt32()).OrderBy(g=>g.Key).ToArray();
 var pageType=typeof(DynamicSpriteFont).Assembly.GetType("ReLogic.Graphics.FontPage",true)!;
 var pages=Array.CreateInstance(pageType,groups.Length);
 for(int i=0;i<groups.Length;i++){
 var g=groups[i];
 var page=Activator.CreateInstance(pageType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{null!,g.Select(e=>Rect(e.Value.GetProperty("glyph"))).ToList(),g.Select(e=>Rect(e.Value.GetProperty("padding"))).ToList(),g.Select(e=>(char)int.Parse(e.Name)).ToList(),g.Select(e=>{var k=e.Value.GetProperty("kerning").EnumerateArray().Select(v=>v.GetSingle()).ToArray();return new Vector3(k[0],k[1],k[2]);}).ToList()},null);
 pages.SetValue(page,i);
 }
 typeof(DynamicSpriteFont).GetMethod("SetPages",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(font,new object[]{pages});
 foreach(var text in new[]{"", "Select Player", "Select World", "Resume", "Game controls", "Save & exit", "Classic", "100 HP", "20 MP", "Created: 12/9/2026", "Back", "New", "A", "W\nij", "a\r\nb", "  hello ", "a\tb", "玩家 αβγ 日本語", "😀", "a\u2000b"}){
 var size=font.MeasureString(text);results.Add(new{name,text,x=size.X,y=size.Y});
 }
}
Console.Write(JsonSerializer.Serialize(results));
