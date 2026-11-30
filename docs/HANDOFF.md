# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 8: `P2.1` Complete)
> **Next Ticket ID:** `P2.2`

---

## 1. Git & Submodule State

- **Workspace:** `c:\MTPort`
- **Active Branch:** `opt/perf` (branched cleanly off `main` at `5dd9db4028cc30c134742be060c364c6f25ba15b`)
- **Remotes:**
  - `origin`: `https://github.com/Khuraie/tML-Pocket-Launcher.git` (forked from upstream)
  - `upstream`: `https://github.com/FireworkSky/tML-Pocket-Launcher.git`
- **Pinned Commits:**
  - Repo `main` base: `5dd9db4028cc30c134742be060c364c6f25ba15b` (`upstream/main`, `v0.1.15+`)
  - `external/SDL`: `a11d64ff44fdeb22af604d7bc1c77e941bfd0d67` (`RotatingArtDev/SDL.git`)
  - `external/FNA3D`: `5719899abbac87b955b67aee6fe118ffa1ec9a9e` (`Khuraie/FNA3D.git`, branch `opt/perf`, forked from `RotatingArtDev/FNA3D.git` at `d8f5025adc24e0afdd2c747e2c93b7b03f34616d`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `549fbcb2ca9f719a3f3096d97ceeeb9450dc35bc` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`549fbcb2ca9f719a3f3096d97ceeeb9450dc35bc`, local `main` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`; awaiting user push confirmation).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 8 (`P2.1`)

1. **Safe Per-Feature Config (`external/tML-Pocket-Patches/Performance/PerfConfig.cs`):**
   - Added `PerfConfig` persisted at `userdata/PerfConfig.json` (resolved via `Main.SavePath` when available, `XDG_CONFIG_HOME` / `HOME` under `TML_ANDROID=1`, or `<FilesDirectory>/userdata`).
   - Auto-creates `PerfConfig.json` on first run with safe-by-default values for all 8 toggles: `GcSustainedLowLatency` (`false`), `OffscreenDustCulling` (`false`), `OffscreenGoreCulling` (`false`), `MaxActiveDustBudget` (`0` = vanilla; positive clamped to `100..6000`), `LightingUpdateBudget` (`0` = vanilla; positive clamped to `1..4`), `TileBatching` (`false`), `ThermalAutoStepDown` (`false`), and `RustKernelsEnabled` (`false`).
   - Parses JSON field-by-field via `JsonDocument` (allowing comments and trailing commas) so missing, empty, non-object, corrupt JSON, or per-field type/range errors log `[MobilePerfConfig]` diagnostics and fall back cleanly to safe defaults without crashing launch.
2. **MonoMod Detour & IL Conflict Guard (`external/tML-Pocket-Patches/Performance/IlConflictGuard.cs`):**
   - Inspects `DetourManager.GetDetourInfo(target)` (`ILHooks` and `Detours` under `WithLock()`) to detect active external mod hooks outside `MobileLauncher.*` assemblies.
   - Provides `TryInstallILHook(...)` and `HasExpectedPattern(...)`: if an external `ILHook` is already applied or target IL bytecode does not match expectations, aborts cleanly without mutating IL, logs `[MobilePerfGuard]`, and invokes the caller's safe `On_` fallback or degrades to vanilla.
3. **Modular Lifecycle Coordinator (`external/tML-Pocket-Patches/Performance/PerfPatchManager.cs`, `GcTuningPatch.cs`, `PatchSession.cs`):**
   - Added `PerfPatchManager` wired from `PatchSession.Initialize` / `Dispose`, always ensuring `userdata/PerfConfig.json` exists and activating `ModContent.Load` / `ModLoader.Unload` lifecycle hooks (`priority: 950`) when `mobile-perf` is enabled in `TML_MOBILE_PATCHES` or `TML_PERF_SUITE=1` (for A/B profiling).
   - Added `GcTuningPatch.IsInitialized` so `PerfPatchManager` can safely manage `GcSustainedLowLatency` on `ModContent.Load` / `ModLoader.Unload` / `Shutdown` without conflicting with `TML_PERF_GC_TUNING=1` or `mobile-perf-gc`.
4. **Builtin Optional Patch Toggle (`android/app/src/main/java/app/com/tmlpocket/feature/patches/PatchRepository.kt`):**
   - Added optional builtin patch `"mobile-perf"` (`required = false`, defaults off) so users can toggle the Layer 2 performance suite from the Launcher's Patches tab (`TML_MOBILE_PATCHES`).

---

## 3. Verification & Benchmark Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (6 projects, 0 warnings, 0 errors).
- **Formatting (`dotnet format whitespace external/tML-Pocket-Patches/MobileLauncher.Patches.csproj --no-restore --verify-no-changes --include Performance/PerfConfig.cs Performance/IlConflictGuard.cs Performance/PerfPatchManager.cs Performance/GcTuningPatch.cs PatchSession.cs`):** PASS (exit code 0).
- **P2.1 Self-Test (`PerfSuiteSelfTest`):** PASS — verified missing `PerfConfig.json` auto-creation, empty/corrupt/non-object JSON fallback, partial/mixed-type/out-of-range clamping, `PerfPatchManager` disabled initialization, `IlConflictGuard` clean IL hook install/dispose, unexpected-IL-layout abort + `On_` fallback, and external dynamic-assembly `ILHook` conflict detection + `On_` fallback.
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 40s`, including `verifyExternalSources` and `prepareLauncherAssets`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all required `.so`/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **Benchmarks:** Not run on device in `P2.1` (pure config/guard/lifecycle scaffold with all optimizations defaulting off; on-device modded boss-fight benchmark is gated on `P2.2`).

---

## 4. Exact Verified Build Commands (Use in Every Session)

```powershell
# 1. Managed verification (RAM-safe)
dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"

# 2. Android ARM64 debug APK build (RAM-safe)
$env:JAVA_HOME = "C:\Tools\jdk-21"
$env:PATH = "C:\Tools\jdk-21\bin;$env:PATH"
$env:ANDROID_HOME = "C:\Android\Sdk"
$env:ANDROID_SDK_ROOT = "C:\Android\Sdk"
$env:CMAKE_BUILD_PARALLEL_LEVEL = "4"
Push-Location android
.\gradlew.bat --console=plain --max-workers=2 "-Porg.gradle.java.installations.paths=C:\Tools\jdk-21" :app:assembleDebug
Pop-Location

# 3. Mandatory APK hygiene & DT_NEEDED check
.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"
```

### Known Upstream Baseline Script Quirks (`5dd9db40`)
- `scripts/checks/check-layout.ps1:13` currently rejects upstream's own `android/app/src/main/java/app/com/tmlpocket/feature/installation/GameStorage.kt` (`import android.content.Context` / `android.os.Environment`).
- `scripts/checks/verify.ps1:12` invokes `dotnet build MobileLauncher.slnx -c Release` without `-p:DirectoryBuildPropsPath=...`, which fails on `external/tML-Pocket-Patches/MobileLauncher.Patches.csproj`; use the explicit managed + Gradle + `check-apk.ps1` commands above unless a ticket explicitly fixes `verify.ps1`.
- `dotnet format whitespace MobileLauncher.slnx --no-restore --verify-no-changes` reports pre-existing tab-indentation whitespace diffs in upstream `managed/MobileLauncher.Controls/` and CRLF line endings in `external/tML-Pocket-Patches/`; scope format verification to modified files with `--include`.

---

## 5. Next Session Entry Point

- **Exact Next Ticket:** `P2.2` — *Off-Screen Dust/Gore/Particle Culling & Configurable Boss-Fight Budgets* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `549fbcb2ca9f719a3f3096d97ceeeb9450dc35bc`), and `external/FNA3D` (`opt/perf` at `5719899abbac87b955b67aee6fe118ffa1ec9a9e`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P2.2`**.
