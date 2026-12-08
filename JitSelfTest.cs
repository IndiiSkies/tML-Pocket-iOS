#if RAL_MONO_JIT_EXPERIMENT
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace RotatingArtLauncher;

internal static class JitSelfTest
{
    internal static void Run()
    {
        // Ask from inside emitted code: a successful DynamicMethod alone also
        // works under Mono's interpreter and therefore does not prove JIT.
        var method = new DynamicMethod("RAL_JitProof", typeof(int), [typeof(int), typeof(int)]);
        var il = method.GetILGenerator();
        var compiled = il.DefineLabel();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Call, typeof(RuntimeFeature).GetProperty(nameof(RuntimeFeature.IsDynamicCodeCompiled))!.GetMethod!);
        il.Emit(OpCodes.Brtrue_S, compiled);
        il.Emit(OpCodes.Pop);
        il.Emit(OpCodes.Ldc_I4_M1);
        il.MarkLabel(compiled);
        il.Emit(OpCodes.Ret);
        var result = method.CreateDelegate<Func<int, int, int>>()(20, 22);
        Console.WriteLine($"RAL: emitted-code proof: {result} (42=JIT, -1=interpreter)");
        if (result is not (42 or -1))
            throw new InvalidOperationException("The emitted-code runtime check returned an unexpected result.");
    }
}
#endif
