using System.Diagnostics;
namespace PocketRuntime;

[AttributeUsage(AttributeTargets.Method)]
public sealed class FrameTimedAttribute : Attribute { }

// Opt-in coarse measurements, never compiler/method-call tracing.
public static class FramePerformance
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("RAL_MEASURE_FRAMES") == "1";
    private static readonly string[] Names = ["update", "draw", "lighting", "light blur", "tiles",
        "walls", "players", "NPCs", "projectiles", "dust", "gore", "liquids"];
    private static readonly long[] Ticks = new long[Names.Length], Counts = new long[Names.Length], Max = new long[Names.Length], Reported = new long[Names.Length];
    private static readonly bool LimitUpdateBurst =
        Environment.GetEnvironmentVariable("RAL_LIMIT_UPDATE_BURST") == "1";

    // Yield to drawing after four steps, retaining FNA's accumulated time.
    public static bool ShouldYieldToDraw(int updates) => LimitUpdateBurst && updates >= 4;

    public static long Begin() => Enabled ? Stopwatch.GetTimestamp() : 0;
    public static void End(long start, int section)
    {
        if (start == 0 || (uint)section >= Names.Length) return;
        long now = Stopwatch.GetTimestamp(), elapsed = now - start;
        lock (Ticks)
        {
            Ticks[section] += elapsed; Counts[section]++; Max[section] = Math.Max(Max[section], elapsed);
            if (Reported[section] == 0) Reported[section] = now;
            if (now - Reported[section] < 5 * Stopwatch.Frequency) return;
            Console.WriteLine($"RAL CPU {Names[section]}: avg={Ticks[section] * 1000.0 / Stopwatch.Frequency / Counts[section]:F2}ms max={Max[section] * 1000.0 / Stopwatch.Frequency:F2}ms calls={Counts[section]}");
            Ticks[section] = Counts[section] = Max[section] = 0; Reported[section] = now;
        }
    }
}
