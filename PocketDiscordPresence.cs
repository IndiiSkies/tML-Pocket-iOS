using Foundation;
using System.Runtime.InteropServices;
using System.Text;

namespace RotatingArtLauncher;

internal sealed partial class PocketLauncherViewController
{
#if RAL_DISCORD
    private enum DiscordStatus { SignedOut, Connecting, Connected, Failed, PublishingFailed }

    private NSTimer? discordTimer;
    private DiscordStatus discordStatus;
    private (string Details, string Mods, ulong Start)? discordActivity;
    private string? discordModsPath;
    private long discordNextModCheck;

    private string DiscordPresenceStatus => discordStatus.ToString();

    private void ToggleDiscordPresence()
    {
        if (discordStatus is DiscordStatus.Connecting or DiscordStatus.Connected or DiscordStatus.PublishingFailed)
        {
            DisconnectDiscord(1);
            discordStatus = DiscordStatus.SignedOut;
        }
        else
        {
            ConnectDiscord();
            discordStatus = DiscordStatus.Connecting;
        }

        StartDiscordTimer();
        Publish();
    }

    private void InitDiscordPresence()
    {
        if (!RestoreDiscord()) return;
        discordStatus = DiscordStatus.Connecting;
        StartDiscordTimer();
    }

    private void StartDiscordTimer()
    {
        discordTimer ??= NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromMilliseconds(200), timer =>
        {
            var status = TickDiscord();
            if (status != discordStatus)
            {
                bool connected = discordStatus is DiscordStatus.Connected or DiscordStatus.PublishingFailed;
                discordStatus = status;
                if (!connected && status == DiscordStatus.Connected)
                {
                    if (discordActivity != null) PublishDiscordActivity();
                    else ClearDiscord();
                }
                Publish();
            }
            RefreshDiscordMods();
            if (status == DiscordStatus.SignedOut)
            {
                timer.Invalidate();
                discordTimer = null;
            }
        });
    }

    private void BeginDiscordActivity(GameEntry game)
    {
        if (discordStatus is DiscordStatus.SignedOut or DiscordStatus.Failed) return;
        try
        {
            if (TModLoaderCompatibility.IsLauncherGame(game.AssemblyPath))
            {
                string version = PocketBridgePackages.LoaderVersion(game.AssemblyPath);
                discordModsPath = Path.Combine(TModLoaderCompatibility.SaveDirectory(game.AssemblyPath), "Mods");
                discordNextModCheck = 0;
                discordActivity = ($"tModLoader v{version}", "Reading enabled mods", DiscordClock());
                RefreshDiscordMods(publish: false);
            }
            else
            {
                discordActivity = (game.Title, "Vanilla Terraria", DiscordClock());
            }
            PublishDiscordActivity();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Could not prepare Discord activity: " + error.GetType().Name);
        }
    }

    private static ulong DiscordClock() => (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private void RefreshDiscordMods(bool publish = true)
    {
        if (discordModsPath is not { } path || discordActivity is not { } activity ||
            discordStatus is DiscordStatus.SignedOut or DiscordStatus.Failed ||
            Environment.TickCount64 < discordNextModCheck) return;

        discordNextModCheck = Environment.TickCount64 + 2000;
        string description;
        try
        {
            var names = Workshop.PocketModSelection.Enabled(path)
                .Where(name => !string.IsNullOrWhiteSpace(name) && !Workshop.PocketModSelection.Protected(name))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            description = FormatDiscordMods(names);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (activity.Mods != "Reading enabled mods") return;
            description = "Enabled mod list unavailable";
        }
        if (description == activity.Mods) return;
        discordActivity = (activity.Details, description, activity.Start);
        if (publish) PublishDiscordActivity();
    }

    private static string FormatDiscordMods(string[] names)
    {
        if (names.Length == 0) return "No enabled mods";
        var result = new StringBuilder();
        int bytes = 0;
        for (int index = 0; index < names.Length; index++)
        {
            string separator = index == 0 ? "" : ", ";
            int next = bytes + separator.Length + Encoding.UTF8.GetByteCount(names[index]);
            string remaining = index + 1 < names.Length ? $" +{names.Length - index - 1} more" : "";
            if (next + remaining.Length > 128)
                return result.Length == 0 ? $"{names.Length} enabled mods" : result.Append($" +{names.Length - index} more").ToString();

            result.Append(separator).Append(names[index]);
            bytes = next;
        }
        return result.ToString();
    }

    private void PublishDiscordActivity()
    {
        if (discordActivity is { } activity && discordStatus is DiscordStatus.Connected or DiscordStatus.PublishingFailed)
            PublishDiscord(activity.Details, activity.Mods, activity.Start);
    }

    private void DisposeDiscordPresence()
    {
        discordTimer?.Invalidate();
        discordTimer = null;
        if (discordStatus != DiscordStatus.SignedOut)
            DisconnectDiscord(0);
    }

    private void EndDiscordActivity()
    {
        if (discordActivity == null) return;
        discordActivity = null;
        discordModsPath = null;
        ClearDiscord();
    }

    [DllImport("__Internal", EntryPoint = "ral_discord_connect")]
    private static extern void ConnectDiscord();

    [DllImport("__Internal", EntryPoint = "ral_discord_disconnect")]
    private static extern void DisconnectDiscord(int forget);

    [DllImport("__Internal", EntryPoint = "ral_discord_restore")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RestoreDiscord();

    [DllImport("__Internal", EntryPoint = "ral_discord_tick")]
    private static extern DiscordStatus TickDiscord();

    [DllImport("__Internal", EntryPoint = "ral_discord_publish")]
    private static extern void PublishDiscord(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string details,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string mods, ulong start);

    [DllImport("__Internal", EntryPoint = "ral_discord_clear")]
    private static extern void ClearDiscord();
#else
    private string DiscordPresenceStatus => "Unavailable";
    private void InitDiscordPresence() { }
    private void ToggleDiscordPresence() { }
    private void BeginDiscordActivity(GameEntry game) { }
    private void EndDiscordActivity() { }
    private void DisposeDiscordPresence() { }
#endif
}
