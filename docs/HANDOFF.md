# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 6 — `P1.3` Complete)
> **Next Ticket ID:** `P1.4`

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
  - `external/FNA3D`: `5719899abbac87b955b67aee6fe118ffa1ec9a9e` (`Khuraie/FNA3D.git`, branch `opt/perf`, forked from `RotatingArtDev/FNA3D.git` at `d8f5025adc24e0afdd2c747e2c93b7b03f34616d`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `18ac06e53d2b412c1bde9986288db1cc2729c3c6` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, forked from `FireworkSky/tML-Pocket-Patches.git` at `1264be068f0eec431636baedaa70a23ea6dc2154`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`18ac06e53d2b412c1bde9986288db1cc2729c3c6`, local commits awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`, local commits awaiting user push confirmation).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies `sdl-vulkan-optional-features.patch` + `sdl-vulkan-pipeline-cache.patch` via `ApplyPatchIdempotent.cmake`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 6 (`P1.3`)

1. **Native ADPF Manager (`android/native/include/adpf_manager.hpp`, `android/native/src/adpf_manager.cpp`, `android_bridge.hpp/.cpp`, `CMakeLists.txt`):**
   - Dynamically loads `APerformanceHint_getManager`, `createSession`, `updateTargetWorkDuration`, `reportActualWorkDuration`, `closeSession`, and optional `setThreads`/`getPreferredUpdateRateNanos` from `libandroid.so` via `dlopen`/`dlsym` on API 33+ (zero static symbol dependency on `APerformanceHint_*`, verified via `llvm-nm`; clean no-op on API 28–30; Java `PerformanceHintManager.Session` fallback on API 31–32).
   - Lazily binds the performance hint session to the live SDL/CoreCLR render thread TID (`gettid()`), updates target duration dynamically (`16.66 ms` at 60 FPS, `8.33 ms` at 120 FPS), skips reporting while paused or on multi-second stall outliers (`> 2s`), shuts down cleanly on `nativeClearBridgeActivity`, and honors `TML_PERF_ADPF=0` for A/B profiling.
   - Stores normalized thermal pressure (`0=Normal`, `1=Warm`, `2=Throttling`) and raw thermal headroom in lock-free `std::atomic`s exposed via `tml_pocket_bridge_get_thermal_pressure()` / `tml_pocket_bridge_get_thermal_headroom()` with zero JNI overhead on the game thread.
2. **Kotlin `GameManager.setGameState`, Thermal Polling & Lifecycle (`AndroidBridge.kt`, `GameActivity.kt`, `NativeCoreClr.kt`, `AndroidManifest.xml`):**
   - Added `android:appCategory="game"` on `<application>` in `AndroidManifest.xml`.
   - Wired API 33+ `GameManager.setGameState(GameState(isLoading, MODE_GAMEPLAY_INTERRUPTIBLE))` with deduplicated transitions and combined startup (`GameActivity.onCreate` → `hideStartupStatus`) + managed loading state so overlapping mod loads cannot prematurely clear loading mode.
   - Wired API 30+ `PowerManager.getThermalHeadroom(10)` polling (with API 29 `currentThermalStatus` fallback) on a strictly rate-limited 5 s interval (`>= 5000 ms` monotonic guard, active only while `GameActivity` is resumed), logging only on pressure transitions (`tMLPocketAdpf`) and pushing updates into native atomics.
   - Added `AndroidBridge.onActivityResumed` / `onActivityPaused` hooks in `GameActivity` to pause ADPF reporting and stop thermal polling when backgrounded.
3. **Managed Bridge & Patch Wiring (`IAndroidBridge.cs`, `JniAndroidBridge.cs`, `NullAndroidBridge.cs`, `external/tML-Pocket-Patches` commit `18ac06e`):**
   - Added `AndroidThermalPressure`, `AndroidGameStateMode`, `SetGameState`, `ReportFrameWorkDuration`, `GetThermalPressure`, and `GetThermalHeadroom` to `IAndroidBridge`, `JniAndroidBridge`, and `NullAndroidBridge`.
   - Added `external/tML-Pocket-Patches/Performance/AdpfPatch.cs`, wired `PatchSession.cs` and `FrameRate.Patcher.ActiveTargetFps` to measure per-frame CPU work duration (from first `Main.DoUpdate`/`Main.DoDraw` entry to right before `GraphicsDevice.Present`, excluding VSync/sleep wait), signal `isLoading = true/false` around `ModContent.Load`, `WorldGen.worldGenCallback`, and `WorldGen.playWorldCallBack` with ref-counted nesting, and expose `AdpfPatch.CurrentThermalPressure` / `MobileLauncher.ThermalPressure` for `P2.2`.

---

## 3. Verification & Benchmark Status

- **Native Source Pin Check (`.\scripts\checks\check-native-sources.ps1`):** PASS.
- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (5 projects, 0 warnings, 0 errors).
- **Host C++20 Self-Check (`test_p13_adpf.cpp` compiled with `clang++ -std=c++20 -Wall -Wextra -Werror`):** PASS (verified target duration clamping, invalid/stall actual duration rejection, thermal pressure clamping, and headroom/status classification edge cases including `NaN`/`Inf`).
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 52s`; 0 warnings in new/modified code).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all native libs/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **ELF Symbol Check (`llvm-nm -D libmain.so`):** PASS — all 6 new bridge/JNI symbols exported and zero static `UND` references to `APerformanceHint_*` (100% dynamic `dlsym`, safe on API 28–32).
- **On-Device ADPF & `setGameState` Logcat Verification (`PGT-AN10`, Snapdragon 8 Gen 2):** Not yet executed (awaiting user confirmation to install/test the debug APK and inspect `tMLPocketCoreClr` / `tMLPocketAdpf` logcat lines).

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

- **Exact Next Ticket:** `P1.4` — *Android Frame Pacing (`SwappyVk` / `SwappyGL`) for High-Refresh Displays* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local commits exist on `opt/perf` in `c:\MTPort`, `external/tML-Pocket-Patches` (`18ac06e53d2b412c1bde9986288db1cc2729c3c6`), and `external/FNA3D` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P1.4`**.
