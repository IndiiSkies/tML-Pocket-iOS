# Modern managed hook compatibility

Modern preparation previously converted only PocketUIBridge's required HookGen events. Ordinary mod subscriptions such as HERO's Mod's `Terraria.On_Player.ChatColor` therefore fell through into the rejected native RuntimeDetour implementation.

Preparation now applies the existing managed-wrapper/ManagedHookSlot mechanism to every supported modern `On_` event. It generates 9,192 hooks for the tested 2026.3.3.0 / Terraria 1.4.4.9 runtime and 8,153 for 2022.9.48.2 / Terraria 1.4.3.6. The original game body remains the original delegate; subscriptions build managed delegate chains and removal restores the chain. Existing prepared wrappers are detected and retained without wrapping them twice. Additional registration batches have distinct names.

Constructor hooks, generic targets, value-type receivers and methods without a managed body remain explicitly guarded. This is broad managed On-hook support, not support for native detours or arbitrary ILHook modifications. Mod version eligibility does not guarantee every mod's APIs, assets or native dependencies are available.

## Existing installations

Preparation runs on a background task so the native loading animation remains responsive. The one-time full upgrade can take several minutes under JITless execution; its verified marker skips generation on later launches. Before loading a game assembly, the launcher validates the prepared runtime's recorded hashes and upgrades the modern hook surface. A versioned marker avoids repeat generation. Staged outputs are hashed and validated before replacement. The original runtime files are retained in `.pocket-bridge-backup`; a commit journal can complete an interrupted multi-file replacement. Saves, mod packages and controls are not rewritten by this migration. Legacy 1.3 returns before migration and retains the frozen engine and helper.

New portable 1.4.x preparations generate the full surface immediately and record its schema and hashes. Known pinned modern preparation receives the same upgrade on its first launch.

## Logging dependency correction

Modern preparation was substituting the preparation tool's log4net 3.3 library for games referencing log4net 2.0.8. HERO's Mod also references 2.0.8; the mismatched runtime binding surfaced as `Mod.get_Logger()` missing during unloading. Preparation now locates the selected release's library by exact assembly identity and applies the existing iOS settings-access patch to that library. Migration backs up and records the logging dependency along with game/hooks/helper files. The launcher also adds the actual assembly defining Mod.Logger's return type to tML's existing mod-context redirect map; otherwise a mod can bind a different copy through the default context even when the on-disk versions match. Legacy logging files are unchanged.

## Verification

`dotnet run --project scripts/test-modern-managed-hooks/TestModernManagedHooks.csproj -- <prepared-modern-runtime>` tests real prepared assemblies in an isolated temporary directory. It checks all generated hook subscriptions/removals, invokes Player.ChatColor through a managed callback, tests idempotence, rejects a corrupt helper before changing the game, and reconstructs an interrupted commit to verify recovery. The legacy bypass is checked without opening a legacy binary. The test harness adapts the IL-only legacy Steamworks PE machine field for desktop CoreCLR inspection; production iOS Mono retains its existing loader behavior.

Both 1.4.3 and 1.4.4 real-assembly hook tests passed. Simulator gameplay validation and final package checks are recorded separately in `.artifacts/launcher-validation/full-hooks-*`.

Installed simulator validation: HERO's Mod 0.4.18 (built for 2025.9.3.0) completed content loading and PostSetupContent on 2026.3.3.0, with PocketUIBridge enabled. The logger redirect was observed in the process log; neither the original detour exception nor MissingMethodException occurred. The game returned from its main-menu Exit action with a normal-exit marker. No world was loaded. Existing five player/world/required-bridge hashes were unchanged. The mod remains enabled. Evidence: `full-hooks-herosmod-simulator.log`.

The final host loading tests preserve older session assembly identities and unrelated AppDomain handlers. The CoreCLR game-host project builds with the shared dependency helper included; actual JIT gameplay was not retested. Simulator/device builds and download-only IPA baseline verification pass. Physical-device mod loading remains untested.
