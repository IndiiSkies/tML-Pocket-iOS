# Pocket UI Bridge — Terraria 1.3 preview

A client-side tModLoader **0.11.8.11** mod. This is game-owned UI, not a native
inventory replica. `ItemSlot.Handle` operates on the actual player's bag and
coin/ammo arrays; hotbar taps change the actual selected slot on the game thread.
No engine, FNA, streaming helper or runtime changes are required.

Build from the pinned, staged preview game:

```sh
python3 scripts/build-pocket-bridge.py
```

Output: `Assets/Bridge/PocketUIBridge.tmod` (bundled by the launcher).
The launcher installs/updates this one mod before launching legacy tModLoader,
adds it to `Mods/enabled.json` on first installation, and preserves other mods
and subsequent manual enable/disable choices. Select **Pocket controls** to
activate the custom UI, or **Original controls** to retain vanilla inventory and
hotbar. Switching takes effect at the next game launch. Enable the mod manually
in tModLoader's Mods screen if you previously disabled it.

Implemented: two-column ten-slot hotbar, selected-slot highlight, 50 bag slots,
coins/ammo, engine item pickup/placement/stack handling, pointer/long-hold input
through the existing launcher controls, native safe-area insets, and no custom
UI in title menus or options. Engine slot textures/items are used directly.

Custom equipment, crafting and layout editor: **[not implemented]**.
The custom bag offers **Open vanilla inventory** for the complete original UI,
including equipment, crafting and mod-specific panels. That choice lasts until
the inventory is closed. Containers, shops and NPC dialogs retain vanilla UI.
This initial bridge does not claim complete Android inventory parity.

## File bridge, protocol 1

Files live under the game's save folder `PocketUIBridge/`; neither VM loads
objects or assemblies from the other VM. The game polls at most five times per
second at 60 FPS and performs commands from `PostUpdateInput` on its main thread.

* `enabled`: launcher-owned marker; present means Pocket UI is enabled.
* `insets`: launcher-owned `left|top|right|bottom` normalized safe-area fractions.
* `command`: optional UTF-8 `1|sequence|select|slot` or
  `1|sequence|inventory|0_or_1`. Monotonic sequence numbers, strict allowlist,
  bounded file size and slot checks prevent stale/invalid commands. Write a
  temporary file and rename it; do not edit it in place.
* `state`: game-owned `1|menu_or_world|inventory_0_or_1|selected_slot|x|y|w|h`.
  The rectangle describes the hotbar in normalized UI coordinates. Native input
  uses it to keep all rows tappable in Aim only mode. Snapshots older than two
  seconds are ignored. Missing snapshots fail back to the existing HUD routing.

Transient commands/state are cleared at each launch. The mod owns all item
interaction, rendering and conditional visibility. The bridge provides no
arbitrary reflection, code execution, inventory serialization or item spawning.
