using System.Security.Cryptography;

namespace RotatingArtLauncher;

internal static class TModLoaderCompatibility
{
    public const string Profile = "tModLoader-2026.03.3.0-ios-v1";
    public const string LegacyProfile = "tModLoader-0.11.8.11-ios-v1";
    public const string LegacyExecutable = "tModLoader.Legacy.exe";
    public const string ProfileFile = ".ral-tmodloader";
    public const string TerrariaHash = "BB3BC934282F14C5FB53C1C97565784EACA29A6F97A692B984163A2CB5AB85BA";

    public static bool IsLegacy(string assembly) =>
        Path.GetFileName(assembly).Equals(LegacyExecutable, StringComparison.OrdinalIgnoreCase);

    public static bool IsLauncherGame(string assembly) => IsLegacy(assembly) ||
        Path.GetFileName(assembly).Equals("tModLoader.dll", StringComparison.OrdinalIgnoreCase);

    public static string SaveDirectory(string assembly) {
        string folder=IsLegacy(assembly)?"tModLoader-1.3":"tModLoader";
        var metadata=Path.Combine(Path.GetDirectoryName(assembly)!,".pocket-install.json");
        if(File.Exists(metadata)) {
            using var json=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(metadata));
            if(json.RootElement.TryGetProperty("saveFolder",out var field)) {
                var value=field.GetString()??"";
                if(!System.Text.RegularExpressions.Regex.IsMatch(value,@"\AtModLoader-[0-9]+(?:\.[0-9]+){2,3}\z"))throw new IOException("Invalid per-version save folder.");
                folder=value;
            }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),folder);
    }

    public static bool IsPrepared(string assembly)
    {
        if (!IsLauncherGame(assembly))
            return false;
        var profile = Path.Combine(Path.GetDirectoryName(assembly)!, ProfileFile);
        if(!File.Exists(profile))return false;
        string value=File.ReadAllText(profile).Trim();
        return value==(IsLegacy(assembly)?LegacyProfile:Profile)||value.StartsWith("tModLoader-",StringComparison.Ordinal)&&value.EndsWith("-ios-v2",StringComparison.Ordinal)&&Version.TryParse(value[11..^7],out _);
    }

    public static void EnsureDataFolders(string assembly)
    {
        string[] folders = IsLegacy(assembly)
            ? ["Mods", "Players", "Worlds", "Mod Configs", "Mod Sources", "TexturePacks"]
            : ["Mods", "Players", "Worlds", "ModConfigs", "ResourcePacks"];
        foreach (var folder in folders)
            Directory.CreateDirectory(Path.Combine(SaveDirectory(assembly), folder));
    }

    public static bool Validate(string assembly)
    {
        if (!IsLauncherGame(assembly))
            return false;

        var folder = Path.GetDirectoryName(assembly)!;
        if (!IsPrepared(assembly))
            throw new InvalidOperationException("Prepare this tModLoader installation with the launcher’s iOS preparation tool.");

        var vanilla = Path.GetFullPath(Path.Combine(folder, "..", "Terraria"));
        if (!IsLegacy(assembly))
            RequireModernContent(vanilla);

        if (IsLegacy(assembly))
            RequireLegacyContent(folder, prepared: true);
        EnsureDataFolders(assembly);
        return true;
    }

    internal static void RequireLegacyContent(string root, bool prepared = false)
    {
        var texture = Path.Combine(root, "Content", "Images", "UI", "HotbarRadial_0.xnb");
        if (File.Exists(texture)) return;
        string action = "In Games → Terraria, choose Use beside a complete Terraria 1.4 installation.";
        if (prepared)
            action += " Then download Legacy v0.11.8.11 again and choose Use beside the rebuilt tModLoader installation.";
        throw new InvalidOperationException("Legacy tModLoader is missing the HotbarRadial_0 texture. " + action);
    }

    internal static void RequireModernContent(string root)
    {
        string? version = null;
        bool verified = false;
        var metadata = Path.Combine(root, ".pocket-install.json");
        if (File.Exists(metadata))
        {
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(metadata));
            var entry = json.RootElement;
            if (entry.TryGetProperty("version", out var value) &&
                value.ValueKind == System.Text.Json.JsonValueKind.String)
                version = value.GetString();
            verified = entry.TryGetProperty("steamVerified", out var flag) &&
                flag.ValueKind == System.Text.Json.JsonValueKind.True;
        }

        if (Directory.Exists(Path.Combine(root, "Content", "Images")) &&
            ((verified && version?.StartsWith("1.4.", StringComparison.Ordinal) == true) ||
             IsSupportedTerraria(Path.Combine(root, "Terraria.exe"))))
            return;

        string current = version == null ? "" : $" The active Terraria version is {version}.";
        throw new InvalidOperationException(
            "This tModLoader release requires verified Terraria 1.4 game assets." + current +
            " Open Games → Terraria → Installed versions and choose Use on a Terraria 1.4 installation, then try again.");
    }

    public static bool IsSupportedTerraria(string path)
    {
        if (!File.Exists(path))
            return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)) == TerrariaHash;
    }
}
