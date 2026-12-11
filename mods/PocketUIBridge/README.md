# PocketUIBridge for the pinned legacy runtime

PocketUIBridge connects native iOS menus and direct UIKit touch contacts to the
actual MobileLauncher.Gameplay control and inventory systems. The upstream files
in `Upstream/` are kept verbatim; `scripts/build-pocket-bridge.py` adapts their
API references at compilation for the pinned Terraria 1.3.5.3/tModLoader runtime.
`Native/Gameplay/SOURCES.json` records source paths and SHA-256 provenance.

Native menus use the upstream layout, bitmap fonts, drawing recipes, selection
handlers, settings, touch editor and interface editor. The bridge renders live
items, characters, equipment and control previews using the game textures. It
executes gameplay actions and item transfers on the game thread. It does not
need the mobile Terraria APK, GPU readback, new native detours or changed FNA.

The touch editor preserves complete presets, imported metadata, bindings,
radials, draft history and deferred copies. Apply is acknowledged after atomic
persistence. Interface editing uses original region/element placement, history,
and source PNG size/format rules. Custom materials are premultiplied on upload.
The native touch connector keeps per-contact press/release edges and rejects
stale sessions/connections. A missing native lease restores the engine path.

The supported inventory uses source bag/equipment/coins/ammo/PvP geometry and
legacy engine ItemSlot callbacks. Housing adapts the source phone page to the legacy NPC APIs. Containers, shops,
other paths without matching APIs retain the real engine UI.
Feature availability belongs to the loaded runtime, not the launcher: the pinned
1.3 runtime lacks Journey, Bestiary and modern loadouts. Bestiary now probes the
loaded game API (including BestiaryUI/OpenUIState), opens it when available, and
otherwise returns a verbose on-screen error with runtime identity and cause.
Bridge action errors remain on the pause screen and are presented once per request. No substitute
creation, multiplayer or title menu is invented for absent prepared hooks.

Save & exit calls `WorldGen.SaveAndQuit` on the game thread. Achievements uses
`IngameFancyUI.OpenAchievements` and restores the source pause page on return.

The file bridge lives under the game's `PocketUIBridge/` save directory. Native
requests are allowlisted, ordered, bounded and bound to a fresh launch session.
Transient ownership leases expire; persistent controls/options/interface JSON
remain separate from saves. UIKit and the game VM never share managed objects.

Build and verify:

```
python3 scripts/build-pocket-bridge.py --output .artifacts/launcher-validation/PocketUIBridge-source-port.tmod
bash scripts/test-gameplay-parity/check.sh --with-game-fonts
```

Compilation and source parity tests are separate from end-to-end simulator
validation. See `scripts/test-gameplay-parity/README.md` for the current evidence.

The crafting tab uses the source grid/actions instead of native-inventory fallback. Search is UIKit text entry; items, recipe availability, crafting and mod callbacks remain on the game thread.
