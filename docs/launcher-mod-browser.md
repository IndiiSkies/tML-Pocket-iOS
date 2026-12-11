# Native launcher Mod Browser

The Mods → Download page and Home → Get mods use native SwiftUI. The catalog follows `ui/launcher/src/features/native/workshop.tsx` from the local tML Pocket reference: three-column cards, text search, 11 sort modes, time/category/version/language filters, 21-item paging, detail view and dependency download choice.

`PocketWorkshopService.cs` and `PocketSteamCdnPool.cs` are ports of the reference `managed/MobileLauncher.Stores/WorkshopService.cs` and `SteamCdnPool.cs`, retaining Steam unified-message requests, anonymous Workshop queries, direct/content-manifest downloads, CDN retries and hashes. `PocketWorkshopConnection.cs` adapts anonymous WebSocket/TCP session lifetime to this launcher. The client uses an explicit session identifier and a narrow, reproducible SteamKit 3.5.0 constructor adaptation (`scripts/prepare-workshop`) replacing the unsupported `Process.StartTime` probe with client creation time, a machine-info provider with no desktop hardware probes, and excludes macOS-only framework link declarations. No credentials or external helper process are required. Steam may deny content access; the launcher shows the returned error and offers local import through the existing Installed tab.

`PocketWorkshopInstaller.cs` adapts Android `TmodReader` and `WorkshopContentInstaller`: bounded archive extraction, SHA-1 and TMOD identity validation, compatible loader selection and atomic mod-file replacement. The current preview remains on its pinned runtime; imported newer games use their own loader assembly version. An incompatible Workshop package is rejected with available loader versions, rather than installed into the wrong game. Downloaded assemblies are not loaded by the launcher. Existing source gameplay patches are not replaced.

Downloads are sequential, with cancellation and progress. The user chooses only the selected mod or required dependencies. Installed dependencies remain installed if a later download fails; the error states this. Enable mods using the game's Mods menu. This implementation does not sign in, subscribe a Steam account, automatically enable mods, or change game runtimes.

Run `dotnet run --project scripts/test-workshop/Workshop.csproj` for deterministic filter, path, integrity and installation tests. Add `-- --live --download` to exercise the anonymous catalog, details and a small CDN download into a disposable test directory.

Validation on the iOS simulator: live front page with thumbnails; Recipe Browser text search; fetched item details; real 1.36 MB Workshop download with progress; visible rejection listing four available modern loader versions for the selected 0.11.8.11 game; global Downloads panel reflects the failure. Desktop live tests also validate and install a downloaded modern package into an isolated temporary folder. Dependency graph downloads and all 11 sort modes were not individually exercised in the simulator.

## Terraria 1.3 / SGKoi archive

Legacy profiles now default to the public [SGKoi T1 archive](https://mirror.sgkoi.dev/t1/). Selecting the 1.3 version filter in the Steam view also switches to this archive. The source menu permits explicit archive or Steam selection; newer profiles still default to Steam. Steam's 1.3 tag filter is not used as a substitute for the legacy mod catalog.

The adapter uses the archive's own `/api/t1/mods` contract: `name`, `sort` (`name`, `popular`, `updated`), `side`, and zero-based `page`. Its historical download count is an all-time measure, not a Steam subscription count. The archive page has 40 entries; its entries map into the existing native grid and use `sgkoi:` IDs so details/downloads cannot be sent to Steam accidentally. Archived-file availability, saved loader/mod versions, side and dependency metadata are shown. Missing archived files remain visible but cannot be downloaded.

Downloads use HTTPS on `mirror.sgkoi.dev`, validate redirects and declared file size, then verify the TMOD hash and internal name/version before the existing compatible-loader/atomic installer commits the file. Required dependencies are fetched recursively when chosen. Existing compatible dependencies are reused; dependencies installed before a later failure remain available. Game loading, enabling mods and the pinned binaries are unchanged.

`dotnet run --project scripts/test-workshop/Workshop.csproj -- --mirror-live` verifies the empty legacy search, page 2 and side filters, actual RecipeBrowser 0.8.9.1 for loader 0.11.8.3, and RecipeBrowserToMagicStorage with its dependencies in a temporary mod directory targeting 0.11.8.11. This verifies catalog/download/install behavior; it does not claim game execution compatibility for every archived mod.

Simulator verification: blank 1.3/all-time historical search displayed 7,861 entries; the Recipe Browser detail showed v0.8.9.1 / tModLoader 0.11.8.3; native download/install completed successfully (503,153 bytes). The test download was preserved outside the mod library and the original library contents restored. No mod was enabled and no game session was started.

The final installed simulator build also passed the exact reported path: choose Steam, leave search blank, set Period to All time, then choose version 1.3. The view switches to SGKoi and displays 7,861 legacy entries. Steam browsing itself remains functional.

Installed mods can be enabled or disabled in the launcher. Selection is saved atomically to the selected game's `Mods/enabled.json`, using TMOD internal names. Enabling also enables installed required dependencies; disabling a requirement disables its selected dependents. Missing or outdated requirements produce an error without changing the file. PocketUIBridge and MobileJoystick remain enabled. Invalid configuration is preserved and reported. Changes apply on the next mod load.

PocketUIBridge packages are selected through `Assets/Bridge/packages.json` for the detected loader version. Entries list explicitly tested loader versions, the TMOD build version and SHA-256; no cross-release compatibility is inferred from a filename or by rewriting a TMOD header. The bridge build script refreshes the bundled legacy package hash. Both supported targets, 0.11.8.11 and 2026.03.3.0, have separate compiled packages. The modern adapter uses ModSystem/ModPlayer, modern asset and inventory APIs, and managed UI hooks. Detection reads the tModLoader build in AssemblyInformationalVersion (the assembly version itself is Terraria 1.4.4.9). Existing recognized prepared modern games receive a verified, retry-safe managed-hook update automatically before loading; exact originals are retained in .pocket-bridge-backup. Fresh preparations include these hooks directly. Unrecognized modified modern binaries must be prepared again. The pinned legacy runtime is unchanged.


To rebuild the modern package, use the official v2026.03.3.0 release references (tModLoader.dll SHA-256 6b5a2c6ac52b056fa8803622e371cfb57c3b94e3527888445cae12c8a63274d8):

```
python3 scripts/build-modern-pocket-bridge.py --game <official-modern-folder>
dotnet run --project scripts/prepare-tmodloader -- --modern-bridge-hooks <prepared-modern>/tModLoader.dll <official-modern>/Libraries/TerrariaHooks/0.0.0.0/TerrariaHooks.dll mods/PocketUIBridge/Modern/managed-hooks.txt <new-patched-folder>
python3 scripts/build-modern-bridge-runtime.py --prepared <known-prepared-modern> --patched <new-patched-folder> --reference <official-modern-folder>
```

The final build-time step requires bsdiff4; runtime patches use only the built-in GZip reader. The build uses .NET 8 reference assemblies and does not re-label the legacy DLL as modern. The legacy build script retains its original target and package bytes.
