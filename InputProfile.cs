using System.Text.Json;

namespace RotatingArtLauncher;

internal sealed class InputProfile
{
    internal const string TextureCompressionUnderPressure = "Under memory pressure";
    internal static readonly string[] TextureMemoryModes =
        ["Automatic", TextureCompressionUnderPressure, "Compress", "Full precision",
         "RGBA4444", "ASTC 4×4", "ASTC 6×6", "ASTC 8×8"];

    internal static string TexturePackingMode(string value) => value switch
    {
        "RGBA4444" => "1",
        "ASTC 4×4" => "4",
        "ASTC 6×6" => "6",
        "ASTC 8×8" => "8",
        _ => "0"
    };

    public static readonly (string Id, string Label, string Default)[] TouchBindings =
    [
        ("Left", "Move left", "A"), ("Right", "Move right", "D"),
        ("Up", "Move up", "W"), ("Down", "Move down", "S"),
        ("Jump", "Jump", "Space"), ("Use", "Use", "Mouse Left"),
        ("Interact", "Interact", "Mouse Right"), ("Inventory", "Inventory", "Escape"),
        ("Heal", "Heal", "H"), ("Map", "Map", "M"),
        ("SmartCursor", "Smart cursor", "Left Ctrl"), ("Minimap", "Toggle minimap", "Tab")
    ];

    public static readonly string[] ControllerButtons =
        ["A", "B", "X", "Y", "LB", "RB", "LT", "RT", "D-pad Up", "D-pad Down",
         "D-pad Left", "D-pad Right", "Left Stick", "Right Stick", "Menu"];

    private readonly string path;
    private readonly Dictionary<string, string> values;

    private InputProfile(string path, Dictionary<string, string> values)
    {
        this.path = path;
        this.values = values;
    }

    public static InputProfile Load(GameEntry game)
    {
        var path = Path.Combine(Path.GetDirectoryName(game.AssemblyPath)!,
            $".{Path.GetFileName(game.AssemblyPath)}.ios-controls.json");
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(path))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(path));
                if (document.RootElement.ValueKind == JsonValueKind.Object)
                    foreach (var item in document.RootElement.EnumerateObject())
                        if (item.Value.ValueKind == JsonValueKind.String)
                            values[item.Name] = item.Value.GetString()!;
            }
            catch (JsonException error)
            {
                Console.Error.WriteLine($"Invalid controls file: {error.Message}");
            }
        }
        values.TryAdd("ControlStyle", "Pocket controls");
        return new InputProfile(path, values);
    }

    public string Get(string id, string fallback = "") => values.GetValueOrDefault(id, fallback);

    public void Save(string id, string value) => SaveMany(new Dictionary<string, string>(StringComparer.Ordinal) { [id] = value });

    public void SaveMany(IReadOnlyDictionary<string, string> changes)
    {
        var updated = new Dictionary<string, string>(values, StringComparer.Ordinal);
        foreach (var item in changes) updated[item.Key] = item.Value;
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = File.Create(temporary))
            using (var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                foreach (var item in updated) writer.WriteString(item.Key, item.Value);
                writer.WriteEndObject();
            }
            File.Move(temporary, path, overwrite: true);
            foreach (var item in changes) values[item.Key] = item.Value;
        }
        finally { File.Delete(temporary); }
    }
}
