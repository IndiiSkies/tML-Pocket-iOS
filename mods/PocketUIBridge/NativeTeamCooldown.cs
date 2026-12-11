using System;

// A source-owned cooldown must also expire when the game update loop is paused
// or throttled. Clamp to elapsed UI time; never subtract twice from engine ticks.
internal sealed class NativeTeamCooldown
{
    double expires;
    int last;
    bool owned;
    internal int Begin(int ticks, double now)
    {
        last = Math.Max(0, ticks);
        expires = now + last;
        owned = last > 0;
        return last;
    }
    internal int Refresh(int ticks, double now)
    {
        if (!owned) return ticks;
        // A different engine/mod action may install a new cooldown. Leave it alone.
        if (ticks <= 0 || ticks > last) { owned = false; return ticks; }
        last = Math.Min(ticks, (int)Math.Max(0, Math.Ceiling(expires - now)));
        if (last == 0) owned = false;
        return last;
    }
}
