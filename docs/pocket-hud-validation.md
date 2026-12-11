# Modern PocketUIBridge HUD validation — December 11, 2026

The installed test runtime is tModLoader 2026.3.3.0 / Terraria 1.4.4.9 on the
iPhone 16 simulator. This is private Preview 0.1.27/build 48, not an Ather2D release.

`mods/PocketUIBridge/Modern/Source/MobileResourceLayoutSystem.cs` is the verbatim
Android implementation at commit `9a48e6cdb910adb9f49101e46be04107f11dc446`.
Its path and hash are recorded in `sources.json`. The modern build uses its
real-screen toolbar bounds, style-specific mana origin, resource transforms,
buff grid, Classic hover handling and information-display placement. On iOS,
Android's documented grouped horizontal-bar fallback replaces only its optional
IL boundary hook. Native editor region metadata is supplied separately.

Three additional managed hooks bring the runtime profile to 23. The existing
verified runtime patch is retained; `hud-runtime.json` is a second verified
incremental update for the known prior runtime. Each output is hashed before
replacement, original binaries are backed up, and the updated marker allows
retries and fresh prepared runtimes. Fresh 1.4.4 preparation uses
`modern-hud-hooks.txt`; 1.4.3 retains its existing hook profile and bridge.

The live fallback warning exposed an incompatible `Mod.Logger` method signature.
The modern adapter now writes that warning without depending on this ABI; a
regression test invokes the compiled logger against the actual runtime.

Live native XCUITest checks confirmed:

- Target lock enabled, acquired NPC 6, disabled fully and acquired a target again.
- Local team selection changed 0 → 1 → 2 → 3 → 0. Subsequent changes also worked
  with inventory autopause enabled, after the normal cooldown.
- The quick-potions upward gesture healed and created Potion Sickness (buff 21).
- A full simulator screenshot shows the active buff beside the hotbar, with
  health and mana clear of the toolbar and minimap.

A landscape notch covered the original inventory Craft action. UIKit safe-area
insets now enter Android's existing edge-padding constructor argument. Source
geometry remains unchanged, and larger user padding is retained. The reference
fixture checks that Craft and team hit rectangles remain inside the safe area
at 1278×589 and 2556×1179. Live testing of the final build also confirmed
team 0 → 2 → 0, closing the bag without Settings/Resume, and crafting three
torches with the Craft action visibly outside the right notch.

Tests also cover exact source geometry, style-specific mana origins, all 23
actual hook subscriptions, corrupt-runtime rejection, upgrade/retry, generated
inventory methods, renderer field accessors and managed RVAs, native protocol
validation, team cooldown and legacy target-lock behavior. Legacy and 1.4.3
bridge packages remain byte-identical to the prior package. The signed package
passes download-only frozen-XR verification and remains below 300,000,000 bytes.

Native evidence is archived locally under
`.artifacts/launcher-validation/hud-controls-xctest`. The original team and
inventory-autopause setting were restored. The pre-test world checkpoint was
restored after Save & exit to remove combat-test graves; the test world was
retained separately for diagnostics. Player/world/mod files were not deleted.

Physical-device gameplay, multiplayer packet delivery, other resource styles
and third-party resource overlays have not been exercised live in this pass.
