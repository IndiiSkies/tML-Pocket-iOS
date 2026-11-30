# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-11-30 (Session 2 — `P0.2` Complete)
> **Next Ticket ID:** `P0.3`

---

## 1. Git & Submodule State

- **Workspace:** `c:\MTPort`
- **Active Branch:** `opt/perf` (branched cleanly off `main`)
- **Remotes:**
  - `origin`: `https://github.com/Khuraie/tML-Pocket-Launcher.git` (forked from upstream)
  - `upstream`: `https://github.com/FireworkSky/tML-Pocket-Launcher.git`
- **Pinned Commits:**
  - Repo `main` base: `f4c31113e8f4e71f80e9775c7d492467524fd218`
  - `external/SDL`: `a11d64ff44fdeb22af604d7bc1c77e941bfd0d67` (`RotatingArtDev/SDL.git`)
  - `external/FNA3D`: `d8f5025adc24e0afdd2c747e2c93b7b03f34616d` (`RotatingArtDev/FNA3D.git`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `3fb86ef1f5c4c11a66302b73080c10499e84d4b8` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, forked from `FireworkSky/tML-Pocket-Patches.git` at `1264be068f0eec431636baedaa70a23ea6dc2154`)
- **Submodules Requiring Separate Forks Before Modification:**
  - `external/tML-Pocket-Patches` → **forked in Session 2** (`https://github.com/Khuraie/tML-Pocket-Patches.git`, `.gitmodules` updated and synced; `opt/perf` branch committed locally, awaiting user push confirmation).
  - `external/FNA3D` → fork to `Khuraie/FNA3D` before `P1.1` / `P1.2` (also update pinned SHA in `scripts/checks/check-native-sources.ps1` when advancing).
  - `external/SDL` → **no fork needed yet**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies patches from `android/native/cmake/`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 2 (`P0.2`)

1. **Forked & Repointed `external/tML-Pocket-Patches`:**
   - Created GitHub fork `Khuraie/tML-Pocket-Patches`, updated `.gitmodules` and synced submodule remotes (`origin` → `Khuraie/tML-Pocket-Patches.git`, `upstream` → `FireworkSky/tML-Pocket-Patches.git`), created `opt/perf` branch off `1264be068f0eec431636baedaa70a23ea6dc2154`, and added `.gitignore` (`bin/`, `obj/`).
2. **CoreCLR `.NET 10` GC & Tiered JIT/PGO Tuning (`GameRuntime.kt`, `capture-profile.ps1`):**
   - Added `configureGcAndJit()` in `GameRuntime.kt` setting `DOTNET_GCDynamicAdaptationMode=0`, `DOTNET_gcServer=0`, `DOTNET_gcConcurrent=1`, `DOTNET_TieredCompilation=1`, `DOTNET_TieredPGO=1`, and `DOTNET_TC_QuickJitForLoops=1` by default, with toggleable `LauncherSettings` preferences (`gcTuning`, `jitTieredPgo`, `jitCallCountThreshold` formatted as CoreCLR hex `DOTNET_TC_CallCountThreshold`, `gcSustainedLowLatency`, and per-knob overrides), `Os.getenv` overrides, and debug-only `cache/dotnet-perf.env` overrides (`BuildConfig.DEBUG`).
   - Added `-PerfEnvSpec` and `-ClearPerfEnv` to `scripts/perf/capture-profile.ps1` so A/B experiments (`DOTNET_*` / `TML_PERF_*`) can be toggled via `adb shell run-as` without rebuilding.
3. **Opt-In Safe-Boundary GC Patch (`external/tML-Pocket-Patches/Performance/GcTuningPatch.cs`, `PatchSession.cs`):**
   - Safe-by-default (`TML_PERF_GC_TUNING=0` unless opted in via `gcSustainedLowLatency=true`, `TML_PERF_GC_TUNING=1`, or `mobile-perf-gc`).
   - Switches `GCSettings.LatencyMode` to `GCLatencyMode.SustainedLowLatency` during active gameplay (`!Main.dedServ && !Main.gameMenu && !Main.gamePaused`), restores `GCLatencyMode.Interactive` on pause/menu/world-exit/unload/shutdown (safely catching `InvalidOperationException` if unsupported), and triggers debounced `GC.Collect(2, GCCollectionMode.Optimized, blocking: false)` on safe boundaries (`ModContent.Load`, `ModLoader.Unload`, `WorldGen.FinishPlayWorld`, `WorldGen.SaveAndQuitCallBack`, menu/pause transitions, and boss death in `NPC.checkDead`).

---

## 3. Verification & Benchmark Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (0 warnings, 0 errors).
- **C# Whitespace Check (`dotnet format whitespace external/tML-Pocket-Patches/MobileLauncher.Patches.csproj --no-restore --verify-no-changes --include Performance/GcTuningPatch.cs PatchSession.cs`):** PASS.
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 1m 1s`).
- **`.\scripts\checks\check-apk.ps1`:** PASS (all native libs/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified; `MobileLauncher.Patches.Performance.GcTuningPatch` verified in packaged `MobileLauncher.Patches.dll`).
- **`.\scripts\perf\capture-profile.ps1 -DryRun -PerfEnvSpec "DOTNET_GCDynamicAdaptationMode=0;TML_PERF_GC_TUNING=1"`:** PASS.
- **Benchmark / Profile Deltas:** Not yet measured (no Android device attached during Session 2; on-device A/B comparison pending device run).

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

### Known Upstream Baseline Script Quirks (`f4c31113`)
- `scripts/checks/check-layout.ps1:13` currently rejects upstream's own `android/app/src/main/java/app/com/tmlpocket/feature/installation/GameStorage.kt` (`import android.content.Context` / `android.os.Environment`).
- `scripts/checks/verify.ps1:12` invokes `dotnet build MobileLauncher.slnx -c Release` without `-p:DirectoryBuildPropsPath=...`, which fails on `external/tML-Pocket-Patches/MobileLauncher.Patches.csproj`; use the explicit managed + Gradle + `check-apk.ps1` commands above unless a ticket explicitly fixes `verify.ps1`.
- `dotnet format whitespace MobileLauncher.slnx --no-restore --verify-no-changes` reports pre-existing tab-indentation whitespace diffs in upstream `managed/MobileLauncher.Controls/`; scope format verification to modified files with `--include`.

---

## 5. Next Session Entry Point

- **Exact Next Ticket:** `P0.3` — *WebView RAM Reclamation, Render-Resolution Scaling Audit & Audio Audit* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local commits exist on `opt/perf` in both `c:\MTPort` and `external/tML-Pocket-Patches` (`3fb86ef1f5c4c11a66302b73080c10499e84d4b8`). Do not push either repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P0.3`**.
