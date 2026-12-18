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
    private static long lastStateRead;
    private static int stateFlags;
    internal static string? NativeUiRoot => statePath is null ? null : Path.GetDirectoryName(statePath);
    internal const string ModName = "PocketUIBridge";

    public static void Prepare(string assembly, InputProfile profile)
    {
        statePath = null; hotbar = null; stateFlags = 0; lastStateRead = 0;
        bool pocket = CustomControls.IsPocket(profile.Get("ControlStyle"));
        if (!TModLoaderCompatibility.IsLauncherGame(assembly)) return;
        var loader = PocketBridgePackages.LoaderVersion(assembly);
        PocketModernBridgeRuntime.Prepare(assembly, Foundation.NSBundle.MainBundle.BundlePath, loader);
        PocketModernManagedHooks.Prepare(assembly);
        string source;
        try { source = PocketBridgePackages.Select(Foundation.NSBundle.MainBundle.BundlePath, loader, assembly); }
        catch (PocketBridgeUnavailableException) when (!pocket) {
            // Do not let a bridge left in the shared modern Mods directory fail
            // later inside tModLoader with an opaque incompatible-mod dialog.
            var mods = Path.Combine(TModLoaderCompatibility.SaveDirectory(assembly), "Mods");
            var selection = Path.Combine(mods, "enabled.json");
            if (File.Exists(Path.Combine(mods, ModName + ".tmod")) && File.Exists(selection)) {
                using var document = JsonDocument.Parse(File.ReadAllBytes(selection));
                if (document.RootElement.EnumerateArray().Any(v => v.GetString() == ModName)) throw;
            }
            return;
        }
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

    public static bool NativeMenuRequested()
    {
        if (NativeUiRoot is not { } root) return false;
        try
        {
            var path = Path.Combine(root, "ui-state.json");
            if (File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddSeconds(-2) || new FileInfo(path).Length > 512 * 1024) return false;
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var value = document.RootElement;
            return value.GetProperty("version").GetInt32() == 2 &&
                value.GetProperty("session").GetString() == File.ReadAllText(Path.Combine(root, "ui-session")) &&
                value.GetProperty("world").GetBoolean() && value.GetProperty("paused").GetBoolean() &&
                value.GetProperty("present").GetBoolean() && value.GetProperty("page").GetString() == "pause";
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (KeyNotFoundException) { return false; }
    }

    public static string? NativeSelectionRequested()
    {
        if (NativeUiRoot is not { } root) return null;
        try {
            var path = Path.Combine(root, "ui-state.json");
            if (File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddSeconds(-2) || new FileInfo(path).Length > 512 * 1024) return null;
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var value = document.RootElement;
            if (value.GetProperty("version").GetInt32() != 2 || value.GetProperty("session").GetString() != File.ReadAllText(Path.Combine(root, "ui-session")) || value.GetProperty("page").GetString() != "selection") return null;
            return value.GetProperty("session").GetString() + ":" + value.GetProperty("selectionId").GetString();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    public static string? TakeNativeUtility() {
        if(NativeUiRoot is not { } root)return null;
        try{var path=Path.Combine(root,"ui-utility");if(!File.Exists(path)||new FileInfo(path).Length>128||File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddSeconds(-2))return null;var parts=File.ReadAllText(path).Split('|');File.Delete(path);return parts.Length==2&&parts[0]==File.ReadAllText(Path.Combine(root,"ui-session"))&&parts[1] is "ShowKeyboard" or "PointerTrackpad" or "PointerDirect"?parts[1]:null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    public static bool MobileInventoryActive()
    {
        if (NativeUiRoot is not { } root) return false;
        try { var path = Path.Combine(root,"ui-inventory"); return File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddSeconds(-2) && File.ReadAllText(path) == File.ReadAllText(Path.Combine(root,"ui-session")) + "|1"; }
        catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
    public static bool HitMobileInventory(double x, double y)
    {
        if (NativeUiRoot is not { } root) return false;
        try
        {
            var path = Path.Combine(root, "ui-control-layout.json");
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > 256 * 1024 ||
                file.LastWriteTimeUtc < DateTime.UtcNow.AddSeconds(-2)) return false;
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var layout = document.RootElement;
            if (layout.GetProperty("session").GetString() != File.ReadAllText(Path.Combine(root, "ui-session")))
                return false;
            double px = x * layout.GetProperty("width").GetInt32();
            double py = y * layout.GetProperty("height").GetInt32();
            foreach (var region in layout.GetProperty("blocked").EnumerateArray())
            {
                double left = region.GetProperty("x").GetInt32(), top = region.GetProperty("y").GetInt32();
                if (px >= left && py >= top && px < left + region.GetProperty("width").GetInt32() &&
                    py < top + region.GetProperty("height").GetInt32()) return true;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            JsonException or InvalidOperationException or FormatException or KeyNotFoundException) { }
        return false;
    }

    private static long inventoryInputSequence;
    public static void InventoryPointer(string finger, string phase, double x, double y)
    {
        if (NativeUiRoot is not { } root || phase is not ("down" or "move" or "up" or "cancel")) return;
        try {
            var queue = Path.Combine(root,"ui-inventory-input"); Directory.CreateDirectory(queue);
            if (Directory.GetFiles(queue,"*.txt").Length >= (phase == "move" ? 56 : 64)) return;
            var sequence = Math.Max(inventoryInputSequence + 1, DateTime.UtcNow.Ticks); inventoryInputSequence = sequence;
            var value = FormattableString.Invariant($"{File.ReadAllText(Path.Combine(root,"ui-session"))}|{sequence}|{finger}|{phase}|{Math.Clamp(x,0,1):R}|{Math.Clamp(y,0,1):R}|1");
            var file = Path.Combine(queue,sequence.ToString("D20") + ".txt");File.WriteAllText(file+".pending",value);File.Move(file+".pending",file,true);
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public static bool SaveAndExit() => statePath is not null && SendMenuCommand(statePath, "save-exit");
    public static bool OpenAchievements() => statePath is not null && SendMenuCommand(statePath, "achievements");
    internal static bool SendMenuCommand(string snapshot, string command)
    {
        if (command is not ("save-exit" or "achievements")) return false;
        try
        {
            if (File.GetLastWriteTimeUtc(snapshot) < DateTime.UtcNow.AddSeconds(-2)) return false;
            var fields = File.ReadAllText(snapshot).Split('|');
            if (fields.Length < 8 || fields[0] != "1" || fields[1] != "world") return false;
            var path = Path.Combine(Path.GetDirectoryName(snapshot)!, "command");
            File.WriteAllText(path + ".pending", $"1|{DateTime.UtcNow.Ticks}|{command}|1");
            File.Move(path + ".pending", path, true);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static int StateFlags()
    {
        if (statePath is null) return 0;
        if (Environment.TickCount64 - lastStateRead < 100) return stateFlags;
        lastStateRead = Environment.TickCount64; stateFlags = 0;
        try
        {
            if (File.GetLastWriteTimeUtc(statePath) < DateTime.UtcNow.AddSeconds(-2)) return 0;
            var fields = File.ReadAllText(statePath).Split('|');
            if (fields.Length == 10 && fields[0] == "1" && fields[1] == "world" &&
                fields[8] is "0" or "1" && fields[9] is "0" or "1")
                    stateFlags = 16 | (fields[8] == "1" ? 4 : 0) | (fields[9] == "1" ? 8 : 0);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return stateFlags;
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
                if ((fields.Length != 8 && fields.Length != 10) || fields[0] != "1" || fields[1] != "world" || fields[2] != "0") return false;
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
        // Pocket controls require the bridge even if tML disabled it after a load error.
        // With Pocket controls off, preserve the user's enabled-mod selection.
        if (firstInstall || enabled)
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
        // Every native gameplay request belongs to this one launch. A prior
        // process cannot replay settings changes or consume a new acknowledgement.
        var queue = Path.Combine(bridge, "ui-requests");
        Directory.CreateDirectory(queue);
        foreach (var request in Directory.GetFiles(queue)) File.Delete(request);
        File.WriteAllText(Path.Combine(bridge, "ui-session"), Guid.NewGuid().ToString("N"));
        foreach (var transient in new[] { "ui-state.json", "ui-state.tmp", "ui-lease", "ui-inventory", "ui-touch-lease", "ui-touch-ready", "ui-control-layout.json", "ui-utility" }) File.Delete(Path.Combine(bridge, transient));
        var inventoryQueue = Path.Combine(bridge,"ui-inventory-input");
        if (Directory.Exists(inventoryQueue)) foreach (var request in Directory.GetFiles(inventoryQueue)) File.Delete(request);
        var sourceQueue=Path.Combine(bridge,"ui-touch-input");if(Directory.Exists(sourceQueue))foreach(var request in Directory.GetFiles(sourceQueue))File.Delete(request);
        // Commands and state are session-scoped; never replay a previous launch.
        foreach (var file in new[] { "command", "state", "state.tmp" }) File.Delete(Path.Combine(bridge, file));
    }
}
