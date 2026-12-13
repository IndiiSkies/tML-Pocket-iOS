using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
namespace RotatingArtLauncher;

internal static class GameSharedDependencies
{
    internal static void Bind(Assembly game)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var redirects=game.GetType("Terraria.ModLoader.Core.AssemblyManager+AssemblyRedirects");
        if(redirects?.GetField("_redirects",flags)?.GetValue(null) is not IDictionary map)return;
        // ILContext, ILCursor and Cecil opcodes must cross mod-context boundaries
        // with the same identity. Falling back to the launcher's Cecil version
        // makes valid Emit(OpCode) calls fail with MissingMethodException.
        var context=AssemblyLoadContext.GetLoadContext(game)!;
        foreach(var name in new[]{"ManagedILHooks","MonoMod.Utils","MonoMod.RuntimeDetour","MonoMod.Core","MonoMod.Backports","MonoMod.ILHelpers","Mono.Cecil","Mono.Cecil.Rocks","Mono.Cecil.Mdb","Mono.Cecil.Pdb"}) {
            try {var assembly=context.LoadFromAssemblyName(new AssemblyName(name));map[name]=assembly;}
            catch(FileNotFoundException) { } // This library is absent in some older runtimes.
        }
        // A mod context must use the exact assembly which defines the game's
        // public API return type, rather than a second copy with the same name.
        var logger=game.GetType("Terraria.ModLoader.Mod")?.GetProperty("Logger",flags)?.PropertyType.Assembly;
        if(logger!=null) {
            map[logger.GetName().Name!]=logger;
            Console.WriteLine($"RAL: Shared mod logging API: {logger.FullName}");
        }
    }
}
