# Managed IL hooks on iOS

The launcher now prepares verified, content-addressed IL overlays before launching tModLoader. The installed game, original RuntimeDetour library, frozen XR helper, streaming settings, and archived IPAs are retained byte-for-byte. The manifest is published atomically after all overlay hashes have been checked. Changing the selected runtime invalidates the cache. Vanilla Terraria does not use this preparation.

`ManagedILHooks` uses the selected runtime's own MonoMod `DynamicMethodDefinition`, `ILContext`, and manipulators. It generates an executable managed body under the interpreter and publishes its typed delegate through the existing prepared method dispatcher. This is actual IL execution, not an ignored subscription. Existing On hooks are rebuilt around the modified original; removing the final IL hook restores the original while retaining On hooks.

Supported entry points:

- HookGen `IL_` events through `HookEndpointManager.Modify` / `Unmodify`.
- `Terraria.ModLoader.MonoModHooks.Modify` where that API exists.
- Direct `ILHook` constructors using method/expression targets, automatic/manual application, undo, disposal, and finalizer cleanup.
- Multiple manipulators, emitted delegates, config ordering (priority, before/after), and legacy mutable ordering properties.

All manipulators are replayed from the original copied body when the chain changes. Failed manipulators and ordering cycles do not publish a partial body. Older MonoMod receives its `RuntimeILReferenceBag` for inline references. Manipulators run through `ILContext.Invoke` so labels are normalized by MonoMod. Reference scopes remain alive until the game session ends so emitted delegates remain valid. Session teardown clears hooks and disposes generated scopes.

## Compatibility limits

The launcher now adds dispatchers for constructors, generic methods/types, structs and ordinary unprepared game/mod/dependency methods before they load. See [expanded target support](expanded-managed-il-targets.md). Framework code already loaded by iOS/.NET, native methods without managed bodies, varargs, byref-return targets and ref-struct receivers remain outside this preload mechanism. Modern unsupported targets raise a descriptive exception; unsupported 1.3 targets retain the archived warning-and-continue fallback. Native detours, native factory/HookInfo inspection and legacy `GenerateTrampoline` remain unavailable. This does not make every mod compatible with iOS.

The original legacy runtime is still reconstructed from its frozen installation deltas. The additive overlay extends supported IL targets only at launch; it does not replace frozen binaries. Mod assembly redirects bind MonoMod and Cecil to the selected game context, preventing the launcher's different Cecil version from changing opcode type identities. The bridge has no compile-time dependency on a MonoMod version, and resolves the ILContext/DMD API from the actual manipulator assembly.

## Validation

- `dotnet run --project scripts/test-managed-il-hooks/TestILHooks.csproj`: genuine IL changes, multiple manipulators, restoration, EmitDelegate, simultaneous On hooks, failed edit atomicity, ordering and cycles, actual patched RuntimeDetour ILHook lifecycle and HookGen endpoints.
- The same overlay/lifecycle test against the archived legacy RuntimeDetour DLL.
- Native iOS simulator interpreter probes in `scripts/test-il-hooks-ios` and `scripts/test-il-hooks-legacy-ios`: both modern and archived MonoMod execute the modified methods, compose/remove patches and apply/dispose manual hooks with no native detour or JIT.
- `scripts/test-il-game`: temporary validation mod passed against installed 2026.3.3.0 with HERO's Mod 0.4.18 and PocketUIBridge enabled. Applied an actual `Player.ChatColor` IL edit with EmitDelegate, removed it, checked original restoration, and verified direct ILHook apply/undo/reapply/dispose. The game completed mod loading and returned normally to the launcher. The probe was removed and the original enabled list restored.
- Preserved all five recorded player/world/required-bridge hashes; verified the base game hash still matches the preexisting managed-hook manifest.
- Game loading tests reject corrupt overlays and overlays belonging to a changed runtime; the frozen legacy game also successfully produces an overlay.
- Signed download-only IPA passes `scripts/verify-legacy-baseline.py`; no bundled game content is added.

Physical-device execution and arbitrary third-party IL mods have not been exhaustively tested.
