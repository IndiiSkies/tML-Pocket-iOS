# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-11-30 (Session 3 — `P0.3` Complete)
> **Next Ticket ID:** `P1.1`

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
  - `external/tML-Pocket-Patches`: `6a99b62e69f38cd51406b1195d96d713b99d7329` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, forked from `FireworkSky/tML-Pocket-Patches.git` at `1264be068f0eec431636baedaa70a23ea6dc2154`)
- **Submodules Requiring Separate Forks Before Modification:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`6a99b62e69f38cd51406b1195d96d713b99d7329`, local commits awaiting user push confirmation).
  - `external/FNA3D` → **fork to `Khuraie/FNA3D` before `P1.1` / `P1.2`** (update `.gitmodules` and pinned SHA in `scripts/checks/check-native-sources.ps1` when advancing).
  - `external/SDL` → **no fork needed yet**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies patches from `android/native/cmake/`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 3 (`P0.3`)

1. **Evicted Idle Chromium WebView from `:game` (`GameActivity.kt`, `GameOverlay.kt`):**
   - Removed unconditional `GameOverlay` instantiation in `GameActivity.onCreate()` (retaining only `WebView.setDataDirectorySuffix("game")`).
   - Added `ensureOverlay()` to instantiate `GameOverlay` lazily only for interactive prompts (`showTextPrompt`, `messageboxShowMessageBox`) or fatal errors (`showLibraryLoadError`, `main()` failure), passing buffered `startupHistory`.
   - Added `releaseOverlayIfIdle()` (posted after `finishPrompt` when `!interactive`) and a `disposed` guard in `onRenderProcessGone` so dismissing a prompt tears down and destroys the `WebView`.
   - Replaced WebView-backed notices in `GameActivity.showGameNotice()` with a lightweight native `TextView` banner (`noticeBanner`).
2. **Trimmed Background Launcher WebView (`MainActivity.kt`):**
   - Added `GameActivity.RESULT_FIRST_FRAME` signal in `hideStartupStatus()` -> `launchProgressReceiver()` and `MainActivity.onStop()` to call `pauseLauncherWebView()` (`web.onPause()`, `web.pauseTimers()`, `web.clearCache(false)`), plus `onTrimMemory(TRIM_MEMORY_UI_HIDDEN+)` RAM cache clearing and `resumeLauncherWebView()` in `onResume()`.
3. **Render-Resolution Scaling & Vulkan `SDL_GPU` Present Synchronization (`AndroidDisplayResolution.cs`, `ImportedGameCompatibility.cs`, `LauncherSettings.kt`, `GameRuntime.kt`, `FullscreenPresentPatch.cs`, `PatchSession.cs`):**
   - Expanded `AndroidDisplayResolution.Scale` and `LauncherSettings` (`renderResolutionPercent`) from `{60, 75}` to bounded 5% steps in `50..100` (`IsValidScalePercent`, clamping negative/small dimensions safely), added `RecommendPercentForDisplay` (default `80%` on QHD+ `>= 1400 px` short side when unset), and wired `"auto"` / env override support in `ImportedGameCompatibility.cs` and `GameRuntime.kt`.
   - Updated `FullscreenPresentPatch.ResetPrefix` and `PresentPrefix` (passing `IAndroidBridge`) to fall back to `bridge.TryGetDisplaySize` when `EglSurfaceSize` is unavailable (`SDL_GPU` Vulkan), keeping SDL window size synchronized across scaled backbuffers while letting `SDLGPU_SwapBuffers` blit cleanly to the acquired Vulkan swapchain texture.
4. **Audio Audit & AAudio Buffer Headroom (`GameRuntime.kt` + tModLoader / SDL3 / FAudio inspection):**
   - Verified in `SDL_aaudio.c` / `SDL_audio.c` that AAudio enables `AAUDIO_PERFORMANCE_MODE_LOW_LATENCY` without `SDL_AUDIO_DEVICE_SAMPLE_FRAMES`; wired `SDL_AUDIO_DEVICE_SAMPLE_FRAMES=1024` (configurable `256..4096` via `audioSampleFrames`, `Os.getenv`, or `dotnet-perf.env`) in `GameRuntime.kt`.
   - Audited `tModLoader.dll` (`MusicLoader`, `TmodFile.CacheFiles`, `OGGAudioTrack`, `MP3AudioTrack`, `ASoundEffectBasedAudioTrack`): entries >128 KiB are skipped from `cachedBytes` and streamed via `EntryReadStream` + `DynamicSoundEffectInstance` in 4 KiB chunks (`byte[4096]` + `float[2048]`), with no full-track PCM retention.

---

## 3. Verification & Benchmark Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (0 warnings, 0 errors).
- **C# Whitespace Check (`dotnet format whitespace ... --no-restore --verify-no-changes --include ...` on modified files in `MobileLauncher.Patches` & `MobileLauncher.Bootstrap`):** PASS.
- **Managed Unit Check (`AndroidDisplayResolution` edge cases — 23 assertions covering 5% steps, invalid values, QHD+ preset, `minWidth`/`minHeight` clamping, small displays, negative min dims, and invalid display size exception):** PASS.
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 1m`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all native libs/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **On-Device `dumpsys meminfo app.com.tmlpocket:game` / Benchmark Deltas:** Not yet measured (no Android device attached during Session 3; `adb devices` empty).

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

- **Exact Next Ticket:** `P1.1` — *FNA3D `SDL_GPU` Vulkan Audit: State-Bind Coalescing, Buffer Cycling & Custom `Effect` Shaders* (see `docs/PERF_PLAN.md`).
- **Prerequisite Before `P1.1`:** Fork `RotatingArtDev/FNA3D` to `Khuraie/FNA3D` (repoint `.gitmodules` and update the pinned `external/FNA3D` SHA in `scripts/checks/check-native-sources.ps1` when committing FNA3D changes).
- **Pending Push Note (Requires User Confirmation):** Local commits exist on `opt/perf` in both `c:\MTPort` and `external/tML-Pocket-Patches` (`6a99b62e69f38cd51406b1195d96d713b99d7329`). Do not push either repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P1.1`**.
