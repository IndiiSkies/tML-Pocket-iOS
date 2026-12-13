# Terraria resource packs and worlds

Mods → Resources exposes Terraria's Steam Workshop catalog (application 105600) in native SwiftUI. The existing Download tab continues to use the tModLoader catalog (1281930) or the legacy SGKoi archive. The selected installed tModLoader game determines the data folder; downloading a resource does not switch versions or alter mods.

The resource browser follows `ui/launcher/src/features/native/workshop.tsx`: resource-pack/world type selection, the original Terraria category tags and union filters, sort/time range, search or item-ID lookup, three-column results, details, paging, Steam link, progress, cancellation and displayed failures. Mods retain their dependency download choices. Resource installs ask before replacing a previous copy of the same item, since downloaded worlds may have been edited.

Installation follows Android `WorkshopContentInstaller.kt` at source revision `9a48e6cdb910adb9f49101e46be04107f11dc446`. It reads the downloaded `workshop.json` ContentType; packs require `pack.json` and install under `ResourcePacks/<safe title> [id]`. Worlds require exactly one `.wld`, and its matching `.twld` is installed beside it under `Worlds/<safe title> [id]`. A stale `.twld` is removed when its replacement world has none. Single enclosing archive directories are flattened, matching Android. Pack replacements and world/sidecar replacements retain rollback backups until commit succeeds.

The port bounds archive entry counts and expanded size, rejects traversal/absolute/duplicate paths and symbolic links, and checks cancellation before committing. It checks world format against the selected runtime's `Terraria.Main.curRelease` constant through PE metadata, without loading the game assembly. Terraria 1.3 has no resource-pack support; the browser explains this and permits pack installation after selecting a 1.4+ game. World downloads remain available when their format is compatible. Packs are enabled in the game's resource-pack menu; downloaded worlds appear in its world list.

This flow currently targets installed tModLoader data directories, including legacy and per-version modern directories. It does not change vanilla Terraria's save-path conventions.

## Validation

The Workshop fixture tests the actual resource installer: both category unions, complete pack structure/replacement, world/sidecar pairing and stale-sidecar removal, version rejection before replacement, manifest/type validation, path traversal and duplicate/symlink rejection, cancellation and preservation of existing content. Actual prepared runtimes expose world formats 194 (legacy), 248 (1.4.3) and 279 (1.4.4). Existing mod-selection, dependency, legacy compatibility, hash and mod-installation checks remain part of the fixture.

`dotnet run --project scripts/test-workshop/Workshop.csproj -- --resources-live` additionally queries the real Terraria Workshop, reads details, downloads via Steam CDN and installs a real pack and world into temporary data folders. These temporary test contents are removed afterward.

Native iPhone 16/iOS 26 simulator validation on installed tML 2026.3.3.0 exercised the Resources screen, game selection, item-ID lookup, pack confirmation/download/install, world selection/confirmation/download/install and cancelling a replacement world download. The real test items were Axolotl replaces Baby Shark pet (2468248842) and Builder's Workshop (Master) (2440377616). Cancellation left the installed world byte-identical. All 14 pre-existing player/world/mod files retained their SHA-256 hashes; only the test pack/world were removed afterward. No player or world was launched during these launcher tests.

Simulator and device builds pass. The private download-only IPA passes the frozen XR43 baseline verifier; all three required bridge packages remain unchanged. Physical-device downloads and the other runtime families' in-game resource-pack activation were not exercised in this pass. Native evidence and build/test logs are under `.artifacts/launcher-validation/resource-*` and `resources-*`.

The final installed simulator build also passed item-ID search with keyboard dismissal and resource-type switching without retaining the previous detail card. Only explicit search submissions perform ID lookups; category/type changes issue fresh catalog queries, as in the source browser.

Runtime IL inspection additionally confirms that AssetInitializer reads resource packs from `Main.SavePath/ResourcePacks`, matching the selected tML save-directory destination.

## Cross-release mod compatibility correction (2026-12-11)

The installer previously required matching year/month components. This incorrectly rejected an older 1.4.4 mod (for example 2025.9.3.0) when installing into 2026.3.3.0, even if the Workshop ZIP contained it alongside newer builds. Installation and update checks now share Android `WorkshopContentInstaller.sameLoaderBranch`: separate legacy (<0.12), 1.4.3 (<2022.10), unsupported transition, and 1.4.4 (>=2023.3.85) streams, requiring the mod's loader build to be no newer than the active loader.

Reference: FireworkSky/tML-Pocket-Launcher commit `00322cb10c3ecdc8e515004420f2ecffd2f31827`, `android/app/src/main/java/app/com/tmlpocket/feature/mods/WorkshopContentInstaller.kt`. This changes package eligibility, not the game's runtime APIs or assembly headers. The existing archive selector chooses the newest eligible build.

Regression coverage reproduces the observed archive containing 2022.9.47.30, 2025.7.3.1, 2025.9.3.0 and 2026.7.3.0: selected runtime 2026.3.3.0 now installs 2025.9.3.0. A 2026.7.3.0-only package remains rejected, and legacy/1.4.3 packages cannot cross into 1.4.4. The error now explains that the selected installed runtime, rather than the catalog filter, controls installation. Existing mods are preserved on rejection.

The reported simulator installation's prepared-runtime record identifies 2026.3.3.0. Fancy Health Bar's reported 2026.7.3.0-only package is newer than this installation; the correction does not mislabel or force-install that package.
