using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

public static partial class PortableBridge
{
    private static void AddLegacyRecipeDiagnostics(ModuleDefinition module)
    {
        var write = module.ImportReference(typeof(Console).GetMethod(nameof(Console.WriteLine), [typeof(string)])!);
        var phases = new (string Type, string Method, string Label)[]
        {
            ("Terraria.ModLoader.ModContent", "SetupRecipes", "Recipe initialization"),
            ("Terraria.Recipe", "SetupRecipes", "Recipe setup and material classification"),
            ("Terraria.Recipe", "SetupRecipeGroups", "Recipe groups"),
            ("Terraria.ModLoader.RecipeHooks", "AddRecipes", "Mod recipe registration"),
            ("Terraria.ModLoader.RecipeHooks", "PostAddRecipes", "Mod post-registration"),
            ("Terraria.Item", "PopulateMaterialCache", "Material cache")
        };

        foreach (var (type, name, label) in phases)
        {
            var method = module.GetType(type)?.Methods.SingleOrDefault(candidate =>
                candidate.Name == name && candidate.HasBody && candidate.ReturnType.MetadataType == MetadataType.Void);
            if (method is null) continue;
            method.Body.SimplifyMacros();
            var il = method.Body.GetILProcessor();
            var entry = method.Body.Instructions[0];
            il.InsertBefore(entry, Instruction.Create(OpCodes.Ldstr, $"RAL recipe: begin {label}"));
            il.InsertBefore(entry, Instruction.Create(OpCodes.Call, write));

            foreach (var exit in method.Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ret).ToArray())
            {
                // Keep branches and exception-handler boundaries targeting this instruction.
                exit.OpCode = OpCodes.Ldstr;
                exit.Operand = $"RAL recipe: completed {label}";
                var log = Instruction.Create(OpCodes.Call, write);
                il.InsertAfter(exit, log);
                il.InsertAfter(log, Instruction.Create(OpCodes.Ret));
            }
            method.Body.OptimizeMacros();
        }
    }
}
