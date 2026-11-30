# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 14 — `V2.4` Complete; All Roadmap Tickets Done)
> **Next Ticket ID:** `None` (All Phase 0–2 & Phase V2 tickets complete; ready for Checkpoint #4 on-device verification & user push confirmation)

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
  - `external/FNA3D`: `95939b8821da3382581fdf054e09370168a6b425` (`Khuraie/FNA3D.git`, branch `opt/perf`, forked from `RotatingArtDev/FNA3D.git` at `d8f5025adc24e0afdd2c747e2c93b7b03f34616d`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `7af6d5a7ac6a6bf1f4b7b15a375aa92065d79a9b` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`7af6d5a7ac6a6bf1f4b7b15a375aa92065d79a9b`, local `main` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`95939b8821da3382581fdf054e09370168a6b425`; awaiting user push confirmation).
  - `external/FNA3D/MojoShader` → **no fork needed**.
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 14 (`V2.4`)

### Target Problem
- Profiling builds run with `isDebuggable=true`, `isJniDebuggable=true`, and `DOTNET_EnableDiagnostics=1` / EventPipe overhead (~3–6% CPU/GC tax), and enabling `mobile-perf` in the launcher UI previously loaded an all-off `PerfConfig.json` unless manually edited or paired with debug-only `cache/dotnet-perf.env`.

### Code Changes
1. **Verified Daily-Driver `mobile-perf` Preset (`external/tML-Pocket-Patches` @ `7af6d5a7ac6a6bf1f4b7b15a375aa92065d79a9b`):**
   - `Performance/PerfConfig.cs`: Added `CreateRecommendedPreset()` enabling all 13 verified Phase 2 / V2 optimizations (`GcSustainedLowLatency`, `OffscreenDustCulling`, `OffscreenGoreCulling`, `MaxActiveDustBudget = 2000`, `LightingUpdateBudget = 1`, `TileBatching`, `SpriteBatchFastPath`, `HotLoopPooling`, `SimdLightBlur`, `BigLittleParallelTuning`, `AssetLookupCache`, `OffscreenVisualDrawCulling`, `ThermalAutoStepDown`; `RustKernelsEnabled = false`). Added `LoadOrCreate(configPath, useRecommendedPreset)` and optional `"Preset": "recommended"` baseline support for omitted keys, while never overwriting any existing user-edited `userdata/PerfConfig.json` and falling back safely to `CreateDefault()` on malformed/empty JSON.
   - `Performance/PerfPatchManager.cs`: Stopped pre-creating an all-off `PerfConfig.json` when `mobile-perf` is disabled, and wired `Initialize` and `OnModContentLoad` to load/create with `useRecommendedPreset: true` when `mobile-perf` is enabled so toggling `mobile-perf` on in the launcher works out-of-the-box in Release builds without clobbering user edits.
2. **Launcher Builtin Patch Metadata (`android/app/src/main/java/app/com/tmlpocket/feature/patches/PatchRepository.kt`):**
   - Updated `mobile-perf` builtin (`0.2.0`) description to document automatic activation of the verified mobile optimization preset and per-feature editing in `userdata/PerfConfig.json` (works in Release without `cache/dotnet-perf.env`).
3. **Non-Debuggable Daily-Driver Build Type (`android/app/build.gradle.kts`):**
   - Added `perfRelease` build type inheriting `release` (`isDebuggable = false`, `isJniDebuggable = false`, `BuildConfig.DEBUG = false`, CMake `RelWithDebInfo` stripped binaries) with `signingConfig = localReleaseSigning ?: signingConfigs.getByName("debug")` so local machines without `~/.android/tml-pocket-release/signing.properties` produce an immediately `adb install -r`-compatible daily-driver APK (preserving existing saves/mods when upgrading over debug builds). Kept upstream `release` build type untouched.
4. **One-Command RAM-Safe APK Builder (`scripts/build/build-perf-apk.ps1`):**
   - Auto-discovers JDK 21 (`C:\Tools\jdk-21` or `JAVA_HOME`) and `ANDROID_HOME`, enforces MSBuild `-m:4`, Gradle `--max-workers=2`, and `CMAKE_BUILD_PARALLEL_LEVEL=4`, runs `check-apk.ps1` automatically, and supports default (`debug`), `-Release` (`release` if local release keystore exists, else `perfRelease`), `-PerfRelease`, `-UnsignedRelease`, `-Install`, and `-DeviceSerial`. Never writes or commits signing keys/credentials.

---

## 3. Verification Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (0 warnings, 0 errors).
- **Whitespace Formatting (`dotnet format whitespace --no-restore --verify-no-changes --include ...` on modified `.cs` files):** PASS (0 issues).
- **PowerShell Script Syntax (`scripts/build/build-perf-apk.ps1`):** PASS (`PS syntax OK`).
- **`V24SelfTest` (against real `MobileLauncher.Patches.dll`, `MobileLauncher.Bootstrap.dll`, `tModLoader.dll`, `ReLogic.dll`, `FNA.dll`):** PASS (`V24SelfTest: ALL CHECKS PASSED`) — verified `CreateDefault()` safe-off parity, `CreateRecommendedPreset()` values, `LoadOrCreate` backwards compatibility, first-run preset creation, zero clobbering of user-edited `PerfConfig.json` (including explicit all-off and `"Preset": "recommended"` overrides), malformed JSON safe-off fallback, and `PerfPatchManager` disabled (no file created) vs enabled (preset materialized & clean shutdown).
- **Debug APK (`.\scripts\build\build-perf-apk.ps1`):** PASS (`BUILD SUCCESSFUL in 46s`, `app-arm64-v8a-debug.apk` `39.96 MB`, `check-apk.ps1` PASS).
- **Non-Debuggable Daily-Driver APK (`.\scripts\build\build-perf-apk.ps1 -Release -SkipManagedBuild`):** PASS (`BUILD SUCCESSFUL in 3m 44s`, `app-arm64-v8a-perfRelease.apk` `36.91 MB`, `lintVitalPerfRelease` PASS, `check-apk.ps1` PASS; `aapt2 dump badging` confirms `application-debuggable` is absent and `apksigner verify` confirms valid signature).
- **Raw Release APK (`.\scripts\build\build-perf-apk.ps1 -UnsignedRelease -SkipManagedBuild`):** PASS (`BUILD SUCCESSFUL in 1m 30s`, `app-arm64-v8a-release-unsigned.apk` `36.90 MB`, `lintVitalRelease` PASS, `check-apk.ps1` PASS).
- **On-Device Benchmark Delta (Checkpoint #4):** Not run in Session 14 because no Android device was connected (`adb devices` empty). Ready for on-device install & Checkpoint #4 benchmark (calm world + DoG + SCal/Exo Mechs/Yharon on `app-arm64-v8a-perfRelease.apk` with diagnostics disabled and `mobile-perf` enabled in launcher UI).

---

## 4. Exact Verified Build Commands

```powershell
# 1. One-command non-debuggable daily-driver APK (recommended for play & Checkpoint #4)
.\scripts\build\build-perf-apk.ps1 -Release
# With immediate ADB install over existing debug install:
.\scripts\build\build-perf-apk.ps1 -Release -Install

# 2. One-command Debug profiling APK (for dotnet-trace / dotnet-gcdump)
.\scripts\build\build-perf-apk.ps1

# 3. Raw upstream :app:assembleRelease check
.\scripts\build\build-perf-apk.ps1 -UnsignedRelease -SkipManagedBuild
```

### Known Upstream Baseline Script Quirks (`5dd9db40`)
- `scripts/checks/check-layout.ps1:13` rejects upstream's own `android/app/src/main/java/app/com/tmlpocket/feature/installation/GameStorage.kt` (`import android.content.Context` / `android.os.Environment`).
- `scripts/checks/verify.ps1:12` invokes `dotnet build MobileLauncher.slnx -c Release` without `-p:DirectoryBuildPropsPath=...`, which fails on `external/tML-Pocket-Patches/MobileLauncher.Patches.csproj`; use `.\scripts\build\build-perf-apk.ps1` above.
- `dotnet format whitespace MobileLauncher.slnx --no-restore --verify-no-changes` reports pre-existing tab-indentation whitespace diffs in upstream `managed/MobileLauncher.Controls/` and CRLF line endings in `external/tML-Pocket-Patches/`; scope format verification to modified files with `--include`.

---

## 5. Next Session Entry Point

- **Roadmap Status:** All roadmap tickets are complete (`P0.1`–`P0.3`, `P1.1`–`P1.4`, `P2.1`–`P2.3`, `V2.1`–`V2.4`; Phase 3 `P3.1`–`P3.2` skipped per >15% hard gate).
- **Recommended Next Action (Checkpoint #4 On-Device Verification):**
  1. Connect phone via USB/ADB and install `app-arm64-v8a-perfRelease.apk` (`.\scripts\build\build-perf-apk.ps1 -Release -Install -SkipManagedBuild`).
  2. Enable **性能优化套件 (`mobile-perf`)** in Launcher → Patches (if an older all-off `userdata/PerfConfig.json` exists from Sessions 8–10, delete it once so the V2.4 recommended preset auto-generates on launch).
  3. Test calm world + Devourer of Gods + another heavy boss (SCal / Exo Mechs / Yharon) with diagnostics disabled and confirm stable 60 FPS pacing (`adb shell dumpsys SurfaceFlinger --latency` / `gfxinfo`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `7af6d5a7ac6a6bf1f4b7b15a375aa92065d79a9b`), and `external/FNA3D` (`opt/perf` at `95939b8821da3382581fdf054e09370168a6b425`). Do not push any repo without explicit confirmation.
