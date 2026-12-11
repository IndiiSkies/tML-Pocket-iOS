namespace RotatingArtLauncher;
internal static class TModLoaderCompatibility {internal const string ProfileFile=".ral-tmodloader";internal static bool IsLegacy(string assembly)=>Path.GetFileName(assembly)=="tModLoader.Legacy.exe";}
