using System.Text.Json;
using System.Text.Json.Serialization;

namespace RotatingArtLauncher;

internal sealed record ControlPlacement
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Binding { get; set; } = "";
    public string Action { get; set; } = "";
    public bool ShowWhenInventory { get; set; } = true;
    public double X { get; set; } = .5;
    public double Y { get; set; } = .5;
    public bool Hidden { get; set; }
    public bool Custom { get; set; }
    // Pocket appearance sizes are fractions of the viewport's shorter side.
    public bool UseArtwork { get; set; } = true;
    public double Width { get; set; }
    public double Height { get; set; }
    public string Shape { get; set; } = "CIRCLE";
    public double Opacity { get; set; } = .35;
    public string Background { get; set; } = "2A2A2A";
    public string Foreground { get; set; } = "FFFFFF";
}

internal static class CustomControls
{
    public static bool IsPocket(string mode) => mode == "Pocket controls";
    public static string StorageKey(string mode) => IsPocket(mode) ? PocketPresetKey(1) : "CustomControls";
    public static string PocketPresetKey(int preset) => $"PocketCustomControls{Math.Clamp(preset, 1, 4)}";
    public static int ActivePocketPreset(InputProfile profile) =>
        int.TryParse(profile.Get("PocketCustomPreset", "1"), out var value) ? Math.Clamp(value, 1, 4) : 1;
    public static string PocketStored(InputProfile profile, int preset)
    {
        var value = profile.Get(PocketPresetKey(preset));
        if (preset == 1 && value.Length == 0) value = profile.Get("PocketCustomControls");
        return value;
    }
    public static List<ControlPlacement> PocketPreset(InputProfile profile, int preset, IEnumerable<ControlPlacement>? initial = null)
    {
        var stored = PocketStored(profile, preset);
        if (stored.Length > 0) return PocketLayout(stored);
        return preset == 1 && initial is not null ? initial.Select(x => x with { }).ToList() : PocketDefaults();
    }
    private static double Dimension(double value) => double.IsFinite(value) && value > 0 ? Math.Clamp(value, .04, .6) : 0;
    private static string Color(string? value, string fallback) => value is { Length: 6 } && value.All(Uri.IsHexDigit) ? value : fallback;

    // Native port of Pocket controls-editor.tsx defaultControls / controlBounds.
    // Only actions supplied by our existing SDL input path are included.
    public static List<ControlPlacement> PocketDefaults(bool simple = false, bool legacyGeometry = false)
    {
        const double width = 1920, height = 1080, scale = 1.8;
        var left = Math.Max(width * .19, 166 * scale + 9 * scale);
        var right = width - Math.Max(width * .145, 166 * scale + 9 * scale);
        var stickY = height - 104 * scale - 9 * scale;
        var items = new List<ControlPlacement>();
        Add("Move stick", "Move", "", left, stickY, 132 * scale);
        Add("Aim stick", "Aim", "", right, stickY, 132 * scale);
        Add("Jump", "Jump", "Space", right + 122 * scale, stickY - 84 * scale, 64 * scale);
        Add("Use", "Use", "Mouse Left", right - 126 * scale, stickY + 7 * scale, 50 * scale);
        Add("Interact", "Interact", "Mouse Right", left - 106 * scale, stickY - 84 * scale, 64 * scale);
        Add("Aim mode", "Aim + use", "", left - 96 * scale, stickY + 80 * scale, 48 * scale);
        Add("Inventory", "Inventory", "Escape", 110, 70, 68);
        Add("Pause", "Pause", "", 110, legacyGeometry ? 150 : 427, 68);
        Add("Heal", "Heal", "H", left + 110 * scale, stickY - 84 * scale, 64 * scale);
        Add("Map", "Map", "M", width - 60, legacyGeometry ? 60 : 180, 64);
        Add("custom:grapple", "Grapple", "E", right - 106 * scale, stickY - 84 * scale, 64 * scale, true);
        Add("custom:mount", "Mount", "R", right + 126 * scale, stickY + 7 * scale, 48 * scale, true);
        Add("custom:smart-cursor", "Smart cursor", "Left Ctrl", right + 104 * scale, stickY + 80 * scale, 48 * scale, true);
        if (!simple)
        {
            Add("custom:mana", "Mana", "J", left + 128 * scale, stickY + 7 * scale, 48 * scale, true);
            Add("custom:buff", "Buff", "B", left + 106 * scale, stickY + 80 * scale, 48 * scale, true);
        }
        Add("custom:keyboard", "Keyboard", "", 75, 245, 64, true);
        items[^1].Action = "ShowKeyboard"; items[^1].ShowWhenInventory = true;
        Add("custom:editor", "Controls", "", 75, 330, 64, true);
        items[^1].Action = "EditControls"; items[^1].ShowWhenInventory = true;
        Add("custom:chat", "Chat", "Return", width - 215, legacyGeometry ? 60 : 180, 64, true);
        Add("custom:minimap", "Map style", "Tab", width - 138, legacyGeometry ? 60 : 180, 64, true);
        return items;
        void Add(string id, string label, string binding, double x, double y, double size, bool custom = false)
        {
            var normalized = Normalize(x, y, 0, 0, width, height, size, size);
            items.Add(new ControlPlacement { Id = id, Label = label, Binding = binding, Custom = custom,
                X = normalized.X, Y = normalized.Y, Width = size / height, Height = size / height, ShowWhenInventory = id is "Inventory" or "Pause" });
        }
    }

    public static List<ControlPlacement> PocketLayout(string json)
    {
        if (json.Length == 0) return PocketDefaults();
        var saved = Read(json);
        // An empty/invalid serialized layout must not blank the player's HUD.
        // The editor never writes an empty preset, so restore safe defaults.
        if (saved.Count == 0) return PocketDefaults();
        if (!json.Contains("\"ShowWhenInventory\"", StringComparison.Ordinal))
            foreach (var item in saved.Where(x => !x.Custom)) item.ShowWhenInventory = item.Id is "Inventory" or "Pause";
        // Add the previously omitted toolbar/actions to recognizable old defaults.
        // Never replace positions, bindings or explicitly hidden controls.
        if (new[] { "Move stick", "Aim stick", "Jump", "custom:grapple" }.All(id => saved.Any(x => x.Id == id)))
            foreach (var item in PocketDefaults().Where(x => new[] { "custom:mana", "custom:buff", "custom:keyboard", "custom:editor", "custom:chat", "custom:minimap" }.Contains(x.Id)))
                if (!saved.Any(x => x.Id == item.Id)) saved.Add(item);
        // Only migrate untouched coordinates from our previous generated preset.
        // User-positioned, resized, hidden and rebound controls keep their choices.
        var oldDefaults = PocketDefaults(legacyGeometry: true);
        var newDefaults = PocketDefaults();
        foreach (var item in saved)
        {
            var old = oldDefaults.FirstOrDefault(x => x.Id == item.Id);
            var next = newDefaults.FirstOrDefault(x => x.Id == item.Id);
            if (old is not null && next is not null && Math.Abs(item.X - old.X) < 0.000001 && Math.Abs(item.Y - old.Y) < 0.000001 &&
                Math.Abs(item.Width - old.Width) < 0.000001 && Math.Abs(item.Height - old.Height) < 0.000001)
            { item.X = next.X; item.Y = next.Y; }
        }
        return saved;
    }

    public static List<ControlPlacement> Read(string json)
    {
        try
        {
            var items = JsonSerializer.Deserialize(json, CustomControlsJsonContext.Default.ListControlPlacement);
            return (items ?? []).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Id))
                .Select(x => x with { X = Clamp(x.X), Y = Clamp(x.Y), Label = x.Label ?? x.Id, Binding = x.Binding ?? "", Action = x.Action ?? "",
                    Width = Dimension(x.Width), Height = Dimension(x.Height), Opacity = double.IsFinite(x.Opacity) ? Math.Clamp(x.Opacity, .05, 1) : .35,
                    Shape = x.Shape == "RECTANGLE" ? "RECTANGLE" : "CIRCLE", Background = Color(x.Background, "2A2A2A"), Foreground = Color(x.Foreground, "FFFFFF") })
                .GroupBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Last()).ToList();
        }
        catch (JsonException) { return []; }
    }

    public static string Write(IEnumerable<ControlPlacement> items) => JsonSerializer.Serialize(items.ToList(), CustomControlsJsonContext.Default.ListControlPlacement);
    public static double Clamp(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : .5;

    public static (double X, double Y) Center(ControlPlacement item, double left, double top,
        double width, double height, double controlWidth, double controlHeight)
    {
        return (left + controlWidth / 2 + Clamp(item.X) * Math.Max(0, width - controlWidth),
            top + controlHeight / 2 + Clamp(item.Y) * Math.Max(0, height - controlHeight));
    }

    public static (double X, double Y) Normalize(double x, double y, double left, double top,
        double width, double height, double controlWidth, double controlHeight) =>
        (Clamp((x - left - controlWidth / 2) / Math.Max(1, width - controlWidth)),
         Clamp((y - top - controlHeight / 2) / Math.Max(1, height - controlHeight)));
}

internal static class Hotkey
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = "Left Ctrl", ["Control"] = "Left Ctrl", ["Shift"] = "Left Shift",
        ["Alt"] = "Left Alt", ["Option"] = "Left Alt", ["Cmd"] = "Left GUI",
        ["Command"] = "Left GUI", ["Win"] = "Left GUI", ["Esc"] = "Escape",
        ["Enter"] = "Return", ["PgUp"] = "PageUp", ["Page Up"] = "PageUp",
        ["PgDn"] = "PageDown", ["Page Down"] = "PageDown", ["Del"] = "Delete",
        ["Ins"] = "Insert", ["Left Arrow"] = "Left", ["Right Arrow"] = "Right",
        ["Up Arrow"] = "Up", ["Down Arrow"] = "Down"
    };

    public static int[] Parse(string text, Func<string, int> parseKey)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException("Choose a key or hotkey.");
        var keys = new List<int>();
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (part.Length == 0) throw new FormatException("Separate keys with +, for example Ctrl+Shift+R. Use Plus for the + key.");
            if (part.Equals("Plus", StringComparison.OrdinalIgnoreCase))
            {
                Add("Left Shift"); Add("=");
            }
            else Add(Aliases.GetValueOrDefault(part, part));
        }
        return keys.Distinct().ToArray();

        void Add(string name)
        {
            var key = parseKey(name);
            if (key == 0) throw new FormatException($"Unknown key: {name}");
            keys.Add(key);
        }
    }
}

[JsonSerializable(typeof(List<ControlPlacement>))]
[JsonSerializable(typeof(PocketEditorPayload))]
[JsonSerializable(typeof(PocketEditorDocument))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
internal partial class CustomControlsJsonContext : JsonSerializerContext { }
