using Mono.Cecil;using Mono.Cecil.Cil;using System.Security.Cryptography;
string source=Path.GetFullPath(args[0]),output=Path.Combine(Path.GetTempPath(),"modern-fna-stream-"+Guid.NewGuid().ToString("N")+".dll");
string Hash()=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));var before=Hash();
try {
 PortableBridge.PrepareModernVanillaStreaming(source,output);if(Hash()!=before)throw new Exception("Source FNA changed");
 using var a=AssemblyDefinition.ReadAssembly(output);var mod=a.MainModule;
 var texture=mod.GetType("Microsoft.Xna.Framework.Graphics.Texture");var t2=mod.GetType("Microsoft.Xna.Framework.Graphics.Texture2D");
 if(!t2.Methods.Any(m=>m.IsConstructor&&m.Parameters.Count==4&&m.Parameters[3].ParameterType.FullName=="System.Action"))throw new Exception("Lazy constructor missing");
 if(!texture.Methods.Any(m=>m.Name=="AdoptDeferredTexture"))throw new Exception("Adoption missing");
 var read=mod.GetType("Microsoft.Xna.Framework.Content.Texture2DReader").Methods.Single(m=>m.Name=="Read");
 if(!read.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="TryRead"))throw new Exception("XNB defer hook missing");
 var dispose=texture.Methods.Single(m=>m.Name=="Dispose");if(dispose.Body.Instructions[2].OpCode!=OpCodes.Stfld||dispose.Body.Instructions[5].OpCode!=OpCodes.Brfalse)throw new Exception("Unmaterialized disposal not guarded");
 // Confirm image/metadata access remains lazy; only actual handle access materializes.
 var width=t2.Methods.Single(m=>m.Name=="get_Width");if(width.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="GetTextureHandle"))throw new Exception("Width eagerly loads texture");
 Console.WriteLine("PASS modern FNA streaming overlay: lazy constructor/binding/disposal, XNB hook, source unchanged");
 if(args.Length==2)File.Copy(output,args[1],false);
}finally{File.Delete(output);}
