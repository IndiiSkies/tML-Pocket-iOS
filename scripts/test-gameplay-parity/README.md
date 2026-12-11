# Original gameplay UI conformance

These checks execute original Android `MobileLauncher.Gameplay` C# methods and
compare the Swift translation, including Float32 arithmetic and integer rounding.
They do not establish full application parity or verify every engine interaction.

Run geometry, nine-slice, profile-transform and selection-input checks:

```sh
bash scripts/test-gameplay-parity/check.sh
```

To verify bitmap-font metrics against the imported game's actual ReLogic.dll:

```sh
dotnet run --project scripts/export-gameplay-fonts -c Release -- \
  .artifacts/debug-preview/staged/BundledGames/tModLoader-1.3 .artifacts/gameplay-fonts
bash scripts/test-gameplay-parity/check.sh --with-game-fonts
```

The exporter reads the imported PC assets; no mobile APK is required. Font pages
remain local generated game assets under ignored `.artifacts`. Runtime reads are
lazy through the renderer's bounded cache; this does not modify engine loading.

`reference/sources.json` pins upstream source hashes. Reference stubs replace
external dependencies, not the tested geometry methods. Profile tests use
verbatim extracted methods with dependency-only stubs. Inventory references use
the original default config; explicit saved-profile transformations are tested
separately. External HUD region providers and horizontal-hotbar config scenarios
are not yet covered by inventory conformance fixtures.

Native pause render fixture (Core Graphics and the actual game bitmap fonts):

```sh
xcrun swiftc Native/Gameplay/*.swift Native/Launcher/PocketDrawnArtwork.swift \
  Native/Launcher/PocketRawImage.swift scripts/test-gameplay-parity/render/main.swift \
  -o /tmp/gameplay-render-check
/tmp/gameplay-render-check
```

Output: `.artifacts/launcher-validation/source-pause-native.png`.
The fixture contains the original pause draw commands on a transparent world
background. It is not a screenshot of an installed application.

## Integration status

The source pause/settings controller now exchanges session-bound, ordered
requests and snapshots with PocketUIBridge. Saving settings, Save & exit,
Achievements and return from Achievements run on the game thread. Selection
invokes existing engine list-item handlers; character/world portraits remain
engine-rendered beneath transparent native portrait regions, without GPU
readback. The native renderer uses the game's bitmap fonts and original recipes.

The staged bridge is `.artifacts/launcher-validation/PocketUIBridge-source-port.tmod`.
The bundled bridge and simulator application now include this integration.
Full simulator checks are recorded separately from compilation/geometry checks.
Player/world selection, live source controls, native pause and Save & exit have
been exercised against the pinned game; Save & exit reached world validation.
Control properties, keyboard/action picker navigation, Apply and restoration of
the active Advanced mode were checked in the simulator. Interface region and
individual-slot drags, Undo, Apply, inventory-preview layer suppression and the
pause preview were checked against the live bridge. A real inventory drag moved
the copper shortsword from bag slot 14 back into hotbar slot 1 through ItemSlot.
Normal inventory also hides the resource bars, minimap and legacy Settings button
using the upstream layer rules; this was rechecked in the refreshed installation.
Temporary Autopause testing was reverted and the world was saved before updates.

The touch editor uses the original toolbar, property panels, pickers, draft
history, deferred preset copies and transactional Apply. Its native UIKit touch
connector feeds the original control input/rendering code compiled against the
pinned 1.3 runtime. Bindings include actual registered legacy mod hotkeys and
upstream keyboard labels. The interface editor exchanges original element
geometry and full layout/material profiles with the bridge; custom PNGs follow
the source limits and premultiplication rules. Inventory uses the original
layout and the pinned engine's ItemSlot operations.

The pinned runtime has no 1.4 creation UI classes, Journey, Bestiary, loadouts,
or optional 1.4 mod layout providers. Those paths retain the source's native
engine fallback (or source unavailable setting), rather than creating substitute
screens. Title/creation/multiplayer stay with the engine where no corresponding
prepared legacy hook exists. Runtime files and streaming remain pinned.

`check.sh` also runs the editor draft/gesture/persistence tests. Passing source
geometry/font/input tests does not assert pixel identity on every device or
availability of screens requiring missing 1.4 APIs.

## Inventory interaction regressions

The production inventory pointer tests now include simulator/desktop mouse
press/release edges as well as direct touch. This covers taps completed between
draws, pointer ownership, cancellation and release on entering native fallbacks.
The bridge processor also tests Save & exit across successive world sessions.
Housing uses the original phone layout with legacy NPC/room APIs. Crafting keeps
the pinned engine fallback, with SDL item input and the source Bag/Settings
toolbar retained. Ruler/quick-stack tools are restored; 1.4-only Block Swap and
loadout switching use disabled original glyphs.

The inventory-fix device package is `dist/tModLoader-Preview-0.1.27-48-inventory-fixes.ipa`. Simulator mouse checks exercised housing and returning through Bag without the Settings workaround. First-tap player/world selection passed after adding the source idle release sample. The final crafting toolbar interface-layer change compiled and passed bridge input checks; its final on-screen close cycle has not been verified.

Bestiary capability tests exercise a missing API, an available runtime UIState API, and an API exception. Missing/failed actions retain pause and report the loaded runtime and exact cause through the snapshot error shown by UIKit. These tests do not establish binary compatibility with every game runtime.

The native transport regression explicitly submits Bestiary through the production Swift allowlist. A bridge-only test previously missed its rejection as invalidRequest; transport failures now show a UIKit error instead of immediately dismissing to the engine menu.

Simulator verification of the corrected installation: clicking Bestiary visibly presented “Game action failed”, the detected v1.3.5.3 runtime, and the missing Bestiary API details. This verifies the UIKit presentation path in addition to the native transport and bridge tests.
Dismissing the alert returned to the source pause menu; Save & exit then returned to the title screen.

## Crafting page validation

The source crafting grid replaces the previous whole-tab engine fallback. The simulator exercised 40-cell and 5-cell modes, recipe selection, a Wood Platform craft (wood 24 → 23; platforms 2 → 4), native search text entry, matching-recipe filtering, clearing search and the original category picker. Category selection and pagination were not exercised in this final run. The real runtime craft entry point preserves Recipe.Create and mod callbacks. Source geometry/input regressions and bridge/simulator/device builds passed; the package preserves the pinned XR runtime. Original inventory Autopause was restored and the world saved after testing. Legacy recipe tooltips and guide/NPC services retain their engine paths.

## HUD placement and target-lock regressions

Production HUD metrics are checked at 25 viewport/UI-scale combinations for health/toolbar separation, mana clearance and buff origin/column limits. Production target-lock hooks are checked for mouse/keyboard/gamepad restoration, exception cleanup, toggle handling, and unchanged disabled/title/non-native behavior. These tests do not replace a real combat target-acquisition check.
The simulator controls preview showed health clear of the toolbar and mana below its top buttons. No active-buff or combat target-acquisition visual check was performed in that run. The world was saved afterward.

## Team selection cooldown

Production `NativeTeamCooldown` tests cover successive selections, expiry while engine ticks stall, no double decrement during normal ticks or repeated draws, and leaving an externally replaced cooldown alone. Source PvP geometry, player eligibility and packet IDs remain unchanged. The UI clock caps only cooldowns started by the source picker; tooltips show remaining seconds.
