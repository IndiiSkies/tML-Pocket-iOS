using System.Diagnostics;
using Terraria;

public sealed partial class PocketUIBridge
{
    // Reserve the options draw synchronously, before UIKit's asynchronous
    // presentation/lease round trip. An absent native presenter still falls
    // back to Terraria after the same bounded two-second lease interval.
    long nativePauseHandoffUntil;
    void BeginNativePauseHandoff()
    {
        nativePauseHandoffUntil = Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency;
    }
    bool OwnsNativePauseAt(long now) => enabled && uiPage!="native" && !Main.gameMenu &&
        Main.ingameOptionsWindow && (now < nativePauseHandoffUntil ||
        nativeUiOwned && now < nativeUiExpires);
}
