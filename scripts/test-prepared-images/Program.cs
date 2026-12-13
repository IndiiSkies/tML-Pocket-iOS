using RotatingArtLauncher;
using System.Text.Json.Nodes;
var root=Path.Combine(Path.GetTempPath(),"pocket-image-cache-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
try {
 string source=Path.Combine(root,"Dependency.dll");File.WriteAllBytes(source,[1,2,3]);int calls=0;
 byte[] Prepare(byte[] b){calls++;return b.Concat(new byte[]{7}).ToArray();}
 var first=GamePreparedImages.Select(source,"runtime-a",Prepare);
 if(!File.ReadAllBytes(first).SequenceEqual(new byte[]{1,2,3,7}))throw new Exception("Wrong prepared image");
 if(GamePreparedImages.Select(source,"runtime-a",_=>throw new Exception("Cached library was re-prepared"))!=first||calls!=1)throw new Exception("Cache hit failed");
 _=GamePreparedImages.Select(source,"runtime-b",Prepare);if(calls!=2)throw new Exception("Runtime context not isolated");
 File.WriteAllBytes(source,[4,5]);_=GamePreparedImages.Select(source,"runtime-a",Prepare);if(calls!=3)throw new Exception("Changed input not re-prepared");
 File.WriteAllBytes(source,[1,2,3]);File.WriteAllBytes(first,[99]);
 try{GamePreparedImages.Select(source,"runtime-a",Prepare);throw new Exception("Tampered cache accepted");}catch(IOException e)when(e.Message.Contains("integrity")){}
 string game=Path.Combine(root,"tModLoader.dll");File.WriteAllBytes(game,[6]);
 var libs=Path.Combine(root,"Libraries");Directory.CreateDirectory(libs);File.WriteAllBytes(Path.Combine(libs,"Microsoft.CodeAnalysis.dll"),[1]);var native=Path.Combine(libs,"runtimes");Directory.CreateDirectory(native);File.WriteAllBytes(Path.Combine(native,"Microsoft.CodeAnalysis.dll"),[9]);
 int before=calls;GamePreparedImages.WarmCompilerLibraries(game,Prepare);if(calls!=before+1)throw new Exception("Compiler prewarm did not exclude runtime-specific duplicates");
 GamePreparedImages.WarmCompilerLibraries(game,_=>throw new Exception("Warm cache re-prepared"));
 Console.WriteLine("PASS preparation reuse, source/runtime invalidation, integrity rejection and compiler prewarm");
} finally {Directory.Delete(root,true);}
