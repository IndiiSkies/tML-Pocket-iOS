using System.Reflection;
using System.Runtime.Loader;
using MobileLauncher.Bootstrap.Platform;
using MobileLauncher.Host;

var gameRoot = Environment.GetEnvironmentVariable("TML_ANDROID_GAME_ROOT")
    ?? Directory.GetCurrentDirectory();
var cacheRoot = Environment.GetEnvironmentVariable("TML_ANDROID_CACHE")
    ?? Path.Combine(gameRoot, "cache");
var isIos = OperatingSystem.IsIOS() ||
    !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TML_IOS"));
var isAndroid = OperatingSystem.IsAndroid() ||
    !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ANDROID_ROOT"));
var interpModeRaw = Environment.GetEnvironmentVariable("DOTNET_InterpMode");
var isNoJit = isIos && !string.IsNullOrWhiteSpace(interpModeRaw) && interpModeRaw != "0";
var isSelfTest = isIos && args.Contains("--ios-selftest", StringComparer.Ordinal);

Directory.CreateDirectory(cacheRoot);
RuntimeLogging.Initialize(gameRoot);
Environment.SetEnvironmentVariable("TML_ANDROID_FILES", gameRoot);

// The launcher ships its own mobile detour libraries, independently of the game package.
var compatibilityRoot = Path.Combine(AppContext.BaseDirectory, isIos ? "MonoMod.iOS" : "MonoMod.Android");
if (isIos && !Directory.Exists(compatibilityRoot))
{
    compatibilityRoot = AppContext.BaseDirectory;
}

Environment.SetEnvironmentVariable("MONOMOD_PATH", compatibilityRoot);
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    // In iOS No-JIT game launches, let GameAssemblyResolver serve the Cecil-patched
    // MonoMod.RuntimeDetour.dll from the No-JIT cache before falling back to MonoMod.iOS.
    if (isNoJit && !isSelfTest &&
        string.Equals(name.Name, "MonoMod.RuntimeDetour", StringComparison.OrdinalIgnoreCase))
    {
        return null;
    }

    var path = Path.Combine(compatibilityRoot, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};

Assembly? iosAssembly = null;
try
{
    if (isIos)
    {
        var iosPath = Path.Combine(AppContext.BaseDirectory, "MobileLauncher.Ios.dll");
        if (File.Exists(iosPath))
        {
            iosAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(iosPath);
            iosAssembly.GetType("MobileLauncher.Ios.IosPlatformSetup", throwOnError: true)!
                .GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static)!
                .Invoke(null, null);
        }
    }

    if (isIos && args.Contains("--ios-selftest", StringComparer.Ordinal))
    {
        if (iosAssembly is null)
        {
            Console.Error.WriteLine("[MobileLauncher.Host] MobileLauncher.Ios.dll is missing.");
            return 2;
        }

        var selfTestResult = iosAssembly.GetType("MobileLauncher.Ios.IosSelfTest", throwOnError: true)!
            .GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);
        return selfTestResult is int code ? code : 0;
    }
}
catch (Exception exception)
{
    Console.Error.WriteLine($"iOS platform setup / self-test failed: {exception}");
    return 1;
}

var assemblyPath = Environment.GetEnvironmentVariable("TML_TMODLOADER_ASSEMBLY")
    ?? throw new InvalidOperationException("No imported tModLoader package was selected.");
var contentRoot = Environment.GetEnvironmentVariable("TML_ANDROID_CONTENT")
    ?? throw new InvalidOperationException("No imported Terraria Content directory was selected.");

IAndroidBridge bridge = (isAndroid || isIos)
    ? new JniAndroidBridge(gameRoot, cacheRoot)
    : new NullAndroidBridge(gameRoot, cacheRoot);

try
{
    if (!File.Exists(assemblyPath) || !Directory.Exists(Path.Combine(contentRoot, "Images")))
    {
        throw new InvalidOperationException("The imported tModLoader or Terraria package is incomplete.");
    }

    bridge.SetStartupStatus(
        "正在进入游戏",
        isNoJit ? "正在准备无 JIT 补丁缓存并加载 tModLoader…" : "正在加载 tModLoader，等待游戏画面…",
        -1);
    return new MobileLauncher.Bootstrap.GameBootstrap(bridge).LaunchManagedGame(assemblyPath, args);
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Imported tModLoader startup failed: {exception}");
    bridge.SetStartupStatus("Startup failed", exception.ToString(), 0);
    return 1;
}
