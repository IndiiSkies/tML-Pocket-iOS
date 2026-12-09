namespace Foundation { internal class NSBundle { public static NSBundle MainBundle => new(); public string BundlePath => ""; } }
namespace RotatingArtLauncher {
internal class InputProfile { public string Get(string key) => ""; }
internal static class CustomControls { public static bool IsPocket(string mode) => mode == "Pocket controls"; }
internal static class TModLoaderCompatibility { public static bool IsLegacy(string assembly) => false; public static string SaveDirectory(string assembly) => assembly; }
}
