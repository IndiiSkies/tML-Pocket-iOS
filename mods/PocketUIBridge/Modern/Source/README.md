# Modern inventory and HUD source

These GPL-3.0 files are copied verbatim from MobileLauncher.Gameplay, pinned by
`sources.json` to Android checkout 9a48e6cdb910adb9f49101e46be04107f11dc446.
`scripts/modern-inventory-source.py` extracts the original equipment, loadout,
mod-slot paging and builder-toggle methods into the 1.4.4 bridge build.
`scripts/modern-hud-source.py` imports `MobileResourceLayoutSystem.cs`, preserving
its real-screen toolbar reservation, resource-style origins, buff grid, hover
handling and information-display placement. Android's existing grouped-bar
fallback is used because the optional IL boundary hooks cannot run on iOS.
Only editor hit-region metadata is omitted; native editors use `DefaultBounds`.
The logging adapter avoids the prepared runtime's incompatible `Mod.Logger` ABI.

The modern inventory frame uses Android's raw Mouse.GetState samples and
PlayerInput.SetZoom_Unscaled/SetZoom_UI scope so drawing and hit tests use the
same physical pixels. Legacy/1.4.3 screen/input behavior is not changed.
UIKit safe insets are converted to physical pixels and supplied through the
original inventory layout's edge-padding argument, respecting larger user
padding. No individual control positions or Android layout formulas are replaced.

Only existing bridge names for materials, touch contacts and item-slot gestures
are adapted. The original mod-slot callbacks and SpriteBatch save/restore code
remain game-side. The Android native SpriteBatch detour is omitted on iOS; no
new native detours are installed. Android UnsafeAccessor externs become cached
reflection accessors to the same fields because tML eager JIT rejects zero-RVA
methods. Source files remain unmodified, and build-time
hash checks reject drift. No replacement UI layout is introduced.

The legacy and 1.4.3 build paths do not import this directory. They retain their
existing supported-API implementations and absent-feature fallbacks. Newer 1.4.4
releases still go through the launcher's actual-API compatibility checks.

Behavior checks: `dotnet run --project scripts/test-modern-inventory -- /path/to/prepared/game .artifacts/bridge-modern/build/PocketUIBridge.dll`.
These execute generated Android methods against test doubles and check private
field accessors in actual game/FNA metadata, and require managed method bodies
for every compiled renderer accessor; native interaction checks are separate.
