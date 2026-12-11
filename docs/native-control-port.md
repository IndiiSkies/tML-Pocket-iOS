# Source gameplay UI on the pinned iOS runtime

The native port follows `MobileLauncher.Gameplay` source, rather than designing
replacement menus. `Native/Gameplay/SOURCES.json` records the original file hashes
and the Swift translations. `mods/PocketUIBridge/Upstream` preserves 28 original
C# files verbatim; the bridge build adapts their API dependencies in temporary
files for the pinned Terraria 1.3 runtime. GPL attribution is bundled under
`Assets/Notices`.

## Presentation and game connections

Swift/UIKit owns player/world selection, pause/settings, the touch-control editor,
and the interface/individual-inventory-element editors. Their source geometry,
rounding, nine-slices, labels, bitmap-font metrics, pointer thresholds, histories,
preset copies, binding pickers and Apply/Discard behavior are retained. The
original 338 drawing recipes supply the artwork. Optional imported textures keep
precedence; no mobile Terraria APK is needed for this generated theme.

PocketUIBridge runs game access on the game thread: selection handlers and
portraits, settings and persistence, save/exit, ItemSlot transfers and equipment,
control actions, and read-only editor previews. Live controls retain the original
C# layout/rendering and action logic, including actual held-item sprites, while
native UIKit provides independent touch contacts. The inventory retains the
source layout and the pinned engine's item semantics. Session-bound ordered
messages, acknowledgements and touch leases prevent stale input and duplicate
commits. Editor previews suppress conflicting vanilla layers and item-use input.

The touch editor includes simple/advanced/custom modes, editable joystick/button/
radial controls, keyboard and registered mod bindings, presets, copies, movement,
size, history and transactional persistence. Merely opening Custom or previewing
a preset does not change the active layout. The interface editor includes region
and individual-element transforms, source PNG material limits, preview pages,
history, reset/defaults and Apply/Discard.

## Pinned-runtime fallbacks

The XR build-43 engine, helper, FNA, prepared hooks and full streaming remain
unchanged. This is private tModLoader Preview 0.1.27/build 48, not an Ather2D
release. No runtime upgrade or new native detours are used.

Terraria 1.3 lacks Journey, Bestiary, loadouts and modern creation/crafting/mod
layout APIs. Where the upstream replacement cannot run against the prepared
legacy hooks, the original engine screen remains in use or the upstream
unavailable setting is shown. This includes title/creation/multiplayer, legacy
crafting/container/shop flows and optional external HUD providers.
There are no fabricated replacement screens for those missing features.

## Verification and artifacts

Run `bash scripts/test-gameplay-parity/check.sh --with-game-fonts`. It compares
11,296 source-generated geometry cases, 108 nine-slices, 972 profile transforms
and 40 real ReLogic font measurements, and checks selection gestures, actual
bridge settings/request processing, editor history/persistence/bindings,
interface transforms, production inventory callbacks and UIKit touch transport.
These checks do not assert pixel identity for every device or missing 1.4 API.

Simulator integration exercises source selection, live controls, pause/settings,
control properties and binding pickers, Apply, interface drag/Undo, inventory
previews and real Save & exit. Validation logs live under ignored
`.artifacts/launcher-validation`. See `scripts/test-gameplay-parity/README.md`
for reproducible checks and the distinction between fixtures and app captures.

The new private package is
`dist/tModLoader-Preview-0.1.27-48-source-gameplay-ui.ipa`; the earlier native
controls IPA and frozen XR archive are preserved. Packaging verifies pinned
runtime hashes and the 300,000,000-byte ceiling.

## Inventory and selection regressions

Housing follows the source phone page using NPC.TypeToHeadIndex and the legacy
room-assignment APIs. Its cursor blocks world item use while selecting rooms.
The source Tools popup restores the ruler and quick-stack preference controls;
ruler state uses the real legacy builderAccStatus entry. Block Swap and loadout
switching remain unavailable on 1.3, with disabled original glyphs.

Native crafting/container fallbacks keep SDL item input and only retain touch
ownership for the original Bag/Settings toolbar. Opening a fallback cancels
mobile inventory drags and queued contacts immediately. Selector generations
reserve drawing before native presentation; source panels no longer wait for
portrait acknowledgements before drawing. The title-screen poll resets the
save guard, allowing Save & exit in subsequent worlds.

Bestiary is runtime-capability driven: the bridge probes the loaded game’s Bestiary entry points and UIState API instead of treating the launcher as 1.3-only. Missing APIs and invocation failures produce a detailed UIKit alert with runtime identity and cause, without dismissing the pause menu. Bridge errors for other source UI requests use the same alert path.

Crafting now uses MobileInventoryCrafting source layout and navigation through PocketUIBridge, including the original 40/5-cell modes, 12 categories, search, paging, selected output and held craft action. A native UIKit search prompt exchanges session-bound text with the game. Available recipe IDs are revalidated before the runtime craft entry point is invoked; the pinned runtime uses Main.CraftItem(Recipe), retaining Recipe.Create and tML craft hooks. Runtime ItemFilters are used when present; legacy item fields supply their category equivalents. The source crafting region is also editable. Legacy item tooltips remain game-rendered.

HUD alignment now uses the upstream MobileResourceLayoutSystem classic life/mana offsets and buff grid through the pinned managed draw hooks. Health reserves the toolbar width; mana starts below the toolbar; buffs begin beside the actual hotbar. Saved Life/Mana/Buffs region transforms include inverse hover-coordinate mapping. Legacy target lock scopes the gamepad usability gate to LockOnHelper.Update/Toggle only, restoring the original input mode in finally. It retains the engine’s target selection, range, line-of-sight and item eligibility rules.
