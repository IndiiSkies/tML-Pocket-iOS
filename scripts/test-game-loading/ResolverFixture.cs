namespace Terraria.ModLoader.Core;
internal static class AssemblyResolving
{
    static bool init;
    internal static void Init()
    {
        if (init) return;
        init = true;
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) => args.Name.StartsWith("PocketMissing",StringComparison.Ordinal)
            ? throw new InvalidOperationException("Desktop resolver intercepted the next engine") : null;
    }
}
