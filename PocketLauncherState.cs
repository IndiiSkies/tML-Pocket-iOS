using System.Text.Json.Serialization;

namespace RotatingArtLauncher;

internal sealed record PocketGame(string Id, string Title, string Folder, bool Prepared, bool Legacy, bool Terraria);
internal sealed record PocketSetting(string Id, string Title, string Group, string Value, string[] Options);

internal sealed class PocketSnapshot
{
    public PocketGame[] Games { get; init; } = [];
    public string SelectedID { get; init; } = "";
    public PocketSetting[] Settings { get; init; } = [];
    public bool Busy { get; init; }
    public bool Launching { get; init; }
    public string Message { get; init; } = "";
    public bool JitAvailable { get; init; }
    public bool JitEnabled { get; init; }
    public string Runtime { get; init; } = "JITless";
    public string[] RuntimeModes { get; init; } = ["JITless"];
    public string DiscordPresence { get; init; } = "Unavailable";
    public string RuntimeNote { get; init; } = "";
    public string ModsError { get; init; } = "";
    public PocketMod[] Mods { get; init; } = [];
    public string Name { get; init; } = "TMLPocket";
    public string Version { get; init; } = "";
    public string Store { get; init; } = "{}";
    public string Workshop { get; init; } = "{}";
    public string WorkshopLoader { get; init; } = "";
    public string DataLocation { get; init; } = "";
}

internal sealed record PocketMod(string Id, string Name, long Bytes, string InternalName, string Version, bool Enabled, bool Locked, string? Error, string[] Dependencies);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PocketSnapshot))]
internal partial class PocketJsonContext : JsonSerializerContext;
