namespace Foundation { internal class NSBundle { public static NSBundle MainBundle => new(); public static string Root=""; public string BundlePath => Root; } }
namespace RotatingArtLauncher {
internal class InputProfile { public string Style=""; public string Get(string key) => Style; }
internal static class CustomControls { public static bool IsPocket(string mode) => mode == "Pocket controls"; }
internal static class TModLoaderCompatibility { public const string ProfileFile=".ral-tmodloader"; public static bool IsLauncherGame(string assembly)=>true; public static bool IsLegacy(string assembly) => Path.GetFileName(assembly)=="tModLoader.Legacy.exe"; public static string SaveDirectory(string assembly) => Path.Combine(Path.GetDirectoryName(assembly)!,"save"); }
}
