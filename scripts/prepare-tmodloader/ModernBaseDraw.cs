using Mono.Cecil;
using Mono.Cecil.Cil;

public static partial class PortableBridge
{
    private static void PreserveModernBaseDrawCall(ModuleDefinition module)
    {
        if (module.Assembly.Name.Name != "tModLoader") return;
        var main = module.GetType("Terraria.Main");
        if (main is null) return;

        var baseCalls = main.Methods
            .Where(method => method.HasBody && method.Name is ("DoDraw" or "<RALOriginal>DoDraw"))
            .SelectMany(method => method.Body.Instructions)
            .Where(instruction => instruction.OpCode == OpCodes.Call &&
                instruction.Operand is MethodReference
                {
                    HasThis: true,
                    Name: "Draw",
                    DeclaringType.FullName: "Microsoft.Xna.Framework.Game",
                    ReturnType.MetadataType: MetadataType.Void
                } call &&
                call.Parameters.Count == 1 &&
                call.Parameters[0].ParameterType.FullName == "Microsoft.Xna.Framework.GameTime")
            .ToArray();
        if (baseCalls.Length == 0) return;

        // A Cecil-generated IL hook body no longer belongs to the derived
        // type. Keep the protected nonvirtual base call inside Terraria.Main.
        var baseDraw = (MethodReference)baseCalls[0].Operand;
        var bridge = new MethodDefinition("<RAL>CallBaseDraw",
            MethodAttributes.Public | MethodAttributes.Static, module.TypeSystem.Void);
        bridge.Parameters.Add(new ParameterDefinition("self", ParameterAttributes.None, main));
        bridge.Parameters.Add(new ParameterDefinition("gameTime", ParameterAttributes.None,
            baseDraw.Parameters[0].ParameterType));
        main.Methods.Add(bridge);

        var il = bridge.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Call, baseDraw);
        il.Emit(OpCodes.Ret);
        foreach (var instruction in baseCalls)
            instruction.Operand = bridge;
    }
}
