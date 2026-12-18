using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using PocketRuntime;
public static partial class PortableBridge
{
    private static int AddModernFrameTiming(ModuleDefinition module)
    {
        if (module.Assembly.Name.Name != "tModLoader") return 0;
        var sections = new (string Type, string Method, int Section)[] {
            ("Terraria.Main", "DoUpdate", 0), ("Terraria.Main", "DoDraw", 1),
            ("Terraria.Lighting", "LightTiles", 2), ("Terraria.Graphics.Light.LightMap", "Blur", 3),
            ("Terraria.GameContent.Drawing.TileDrawing", "Draw", 4),
            ("Terraria.Main", "DrawWalls", 5),
            ("Terraria.Main", "DrawPlayers", 6),
            ("Terraria.Main", "DrawNPCs", 7),
            ("Terraria.Main", "DrawProjectiles", 8),
            ("Terraria.Main", "DrawDust", 9),
            ("Terraria.Main", "DrawGore", 10),
            ("Terraria.Main", "DrawLiquid", 11)
        };
        int count = 0;
        foreach (var (type, name, section) in sections)
        foreach (var method in module.GetType(type)?.Methods.Where(m => m.Name == name && m.HasBody && m.ReturnType.MetadataType == MetadataType.Void).ToArray() ?? [])
        {
            if (method.CustomAttributes.Any(a => a.AttributeType.FullName == typeof(FrameTimedAttribute).FullName)) continue;
            if (method.Body.Instructions.Any(i => i.Operand is MethodReference call && call.DeclaringType.FullName == typeof(FramePerformance).FullName)) continue;
            var body = method.Body; body.SimplifyMacros(); var il = body.GetILProcessor();
            var started = new VariableDefinition(module.TypeSystem.Int64); body.Variables.Add(started); body.InitLocals = true;
            var first = body.Instructions[0];
            il.InsertBefore(first, Instruction.Create(OpCodes.Call, module.ImportReference(typeof(FramePerformance).GetMethod("Begin")!)));
            il.InsertBefore(first, Instruction.Create(OpCodes.Stloc, started));
            foreach (var ret in body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray()) {
                // Keep existing branch targets pointing at the timing epilogue.
                ret.OpCode = OpCodes.Ldloc; ret.Operand = started;
                var id = Instruction.Create(OpCodes.Ldc_I4, section); il.InsertAfter(ret, id);
                var end = Instruction.Create(OpCodes.Call, module.ImportReference(typeof(FramePerformance).GetMethod("End")!)); il.InsertAfter(id, end);
                il.InsertAfter(end, Instruction.Create(OpCodes.Ret));
            }
            method.CustomAttributes.Add(new CustomAttribute(module.ImportReference(typeof(FrameTimedAttribute).GetConstructor(Type.EmptyTypes)!)));
            count++;
        }
        return count;
    }
}
