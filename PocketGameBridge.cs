using System.Text.Json;

namespace RotatingArtLauncher;

// File IPC deliberately crosses VM boundaries: no game references or object handles
// are passed to UIKit/.NET, and all item mutations stay on the mod's game thread.
internal static class PocketGameBridge
{
    private static string? statePath;
    private static long lastRead;
    private static string? lastInsets;
    private static double[]? hotbar;
    internal const string ModName = "PocketUIBridge";

    public static void Prepare(string assembly, InputProfile profile)
    {
        statePath = null; hotbar = null;
        if (!TModLoaderCompatibility.IsLegacy(assembly)) return;
        var source = Path.Combine(Foundation.NSBundle.MainBundle.BundlePath, "Assets", "Bridge", ModName + ".tmod");
        if (!File.Exists(source)) throw new IOException("The bundled Pocket UI bridge is missing.");
        statePath = Path.Combine(TModLoaderCompatibility.SaveDirectory(assembly), ModName, "state");
        hotbar = null; lastRead = 0; lastInsets = null;
        PrepareDirectory(TModLoaderCompatibility.SaveDirectory(assembly), File.ReadAllBytes(source),
            CustomControls.IsPocket(profile.Get("ControlStyle")));
    }

    public static void UpdateInsets(double left, double top, double right, double bottom)
    {
        if (statePath is null) return;
        string value = FormattableString.Invariant($"{left:R}|{top:R}|{right:R}|{bottom:R}");
        if (value == lastInsets) return;
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(statePath)!, "insets");
            File.WriteAllText(path + ".pending", value);
            File.Move(path + ".pending", path, true);
            lastInsets = value;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static bool HitHotbar(double x, double y)
    {
        if (statePath is null) return false;
        if (Environment.TickCount64 - lastRead >= 100)
        {
            lastRead = Environment.TickCount64;
            hotbar = null;
            try
            {
                if (File.GetLastWriteTimeUtc(statePath) < DateTime.UtcNow.AddSeconds(-2)) return false;
                var fields = File.ReadAllText(statePath).Split('|');
                if (fields.Length != 8 || fields[0] != "1" || fields[1] != "world" || fields[2] != "0") return false;
                var values = new double[4];
                for (int i = 0; i < 4; i++)
                    if (!double.TryParse(fields[i + 4], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out values[i]) || !double.IsFinite(values[i]) || values[i] < 0 || values[i] > 1) return false;
                hotbar = values;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return hotbar is { } r && x >= r[0] && y >= r[1] && x < r[0] + r[2] && y < r[1] + r[3];
    }

    internal static void PrepareDirectory(string save, byte[] mod, bool enabled)
    {
        var mods = Path.Combine(save, "Mods");
        var bridge = Path.Combine(save, ModName);
        Directory.CreateDirectory(mods);
        Directory.CreateDirectory(bridge);
        var destination = Path.Combine(mods, ModName + ".tmod");
        bool firstInstall = !File.Exists(destination);
        byte[]? enabledBytes = null;
        var enabledPath = Path.Combine(mods, "enabled.json");
        if (firstInstall)
        {
            var names = new List<string>();
            if (File.Exists(enabledPath))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(enabledPath));
                foreach (var item in document.RootElement.EnumerateArray())
                    names.Add(item.GetString() ?? throw new IOException("Invalid enabled mod name."));
            }
            if (!names.Contains(ModName, StringComparer.Ordinal)) names.Add(ModName);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartArray();
                foreach (var name in names) writer.WriteStringValue(name);
                writer.WriteEndArray();
            }
            enabledBytes = stream.ToArray();
        }
        // Validate existing settings before touching the installed bridge.
        File.WriteAllBytes(destination + ".pending", mod);
        File.Move(destination + ".pending", destination, true);
        if (enabledBytes is not null)
        {
            File.WriteAllBytes(enabledPath + ".pending", enabledBytes);
            File.Move(enabledPath + ".pending", enabledPath, true);
        }
        var flag = Path.Combine(bridge, "enabled");
        if (enabled) File.WriteAllText(flag, "1");
        else File.Delete(flag);
        // Commands and state are session-scoped; never replay a previous launch.
        foreach (var file in new[] { "command", "state", "state.tmp" }) File.Delete(Path.Combine(bridge, file));
    }
}
