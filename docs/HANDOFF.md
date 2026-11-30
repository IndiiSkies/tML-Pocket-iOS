# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Upstream Sync onto `5dd9db40` / `v0.1.15+`; Phase 1 Complete)
> **Next Ticket ID:** `P2.1`

---

## 1. Git & Submodule State

- **Workspace:** `c:\MTPort`
- **Active Branch:** `opt/perf` (branched cleanly off `main`)
- **Remotes:**
  - `origin`: `https://github.com/Khuraie/tML-Pocket-Launcher.git` (forked from upstream)
  - `upstream`: `https://github.com/FireworkSky/tML-Pocket-Launcher.git`
- **Pinned Commits:**
  - Repo `main` base: `5dd9db4028cc30c134742be060c364c6f25ba15b` (`upstream/main`, `v0.1.15+`)
  - `external/SDL`: `a11d64ff44fdeb22af604d7bc1c77e941bfd0d67` (`RotatingArtDev/SDL.git`)
  - `external/FNA3D`: `5719899abbac87b955b67aee6fe118ffa1ec9a9e` (`Khuraie/FNA3D.git`, branch `opt/perf`, forked from `RotatingArtDev/FNA3D.git` at `d8f5025adc24e0afdd2c747e2c93b7b03f34616d`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `cb6a3faad8351324eb0e30eba6aeb43cba4c4487` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`cb6a3faad8351324eb0e30eba6aeb43cba4c4487`, local `main` fast-forwarded to `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`, unchanged upstream pin `d8f5025adc24e0afdd2c747e2c93b7b03f34616d`; awaiting user push confirmation).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch` via `ApplyPatchIdempotent.cmake`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 7 (`P1.4`)

1. **Prefab & Swappy Static Integration (`android/gradle/libs.versions.toml`, `android/app/build.gradle.kts`, `android/native/CMakeLists.txt`):**
   - Enabled `buildFeatures.prefab = true`, added `-DANDROID_STL=c++_shared` to match the existing `libc++_shared.so` linkage across `libmain.so`/`libdotnethost.so`, and added `androidx.games:games-frame-pacing:2.1.3` (`Swappy 2.1.2`).
   - Linked `games-frame-pacing::swappy_static` statically into `libmain.so` via `find_package(games-frame-pacing REQUIRED CONFIG)` — zero extra `.so` files packaged in the APK and zero new `DT_NEEDED` entries on `libmain.so` (preserving `:stores` process independence and `check-apk.ps1` closure).
2. **Native Swappy Manager (`android/native/include/swappy_manager.hpp`, `android/native/src/swappy_manager.cpp`, `android_bridge.hpp/.cpp`, `jni_entry.hpp`):**
   - Implemented unified `SwappyVk` and `SwappyGL` lifecycle management in `libmain.so`, exporting `tml_swappy_*` symbols for dynamic `dlsym` resolution from `libSDL3.so` (avoiding circular `DT_NEEDED`) and `tml_pocket_bridge_is_frame_pacing_active()` / `tml_pocket_bridge_set_target_frame_rate(int)` for managed P/Invoke.
   - Snaps requested target FPS (`120 / 90 / 60 / 45 / 40 / 30 Hz`) onto clean integer multiples of the device's active or supported display refresh periods (within ±5% tolerance for fractional modes like `59.94`/`119.88 Hz`, clamping above-panel targets to native refresh without forcing 60 FPS down to 45 Hz on fixed 90 Hz panels).
   - Enables Swappy auto-swap-interval, auto-pipeline-mode, and a 30 FPS max auto-swap floor (`33.33 ms`); resets frame-pacing history on resume from pause (`nativeSetAdpfPaused(false)`) and loading completion (`setGameState(isLoading=0)`); supports `TML_PERF_SWAPPY=0` (or `false`/`off`) for A/B profiling.
3. **Idempotent SDL3 Swappy Patch (`android/native/cmake/sdl-swappy-pacing.patch`):**
   - **Vulkan (`SDL_gpu_vulkan.c`):** Queries `SwappyVk_determineDeviceExtensions` (enabling `VK_GOOGLE_display_timing` when available) with properly pre-allocated `VK_MAX_EXTENSION_NAME_SIZE + 1` extension buffers before `vkCreateDevice`, registers `unifiedQueue`/`queueFamilyIndex`, forces `VK_PRESENT_MODE_FIFO_KHR` when SwappyVk is enabled, initializes `SwappyVk` + `SwappyVk_setWindow` with `SDL_PROP_WINDOW_ANDROID_WINDOW_POINTER`, routes `vkQueuePresentKHR` through `SwappyVk_queuePresent`, and cleans up via `SwappyVk_destroySwapchain`/`SwappyVk_destroyDevice`.
   - **OpenGL ES (`SDL_androidgl.c`):** Eagerly initializes `SwappyGL` on `Android_GLES_CreateContext`, routes non-OSMesa `Android_GLES_SwapWindow` swaps through `SwappyGL_swap` (updating `ANativeWindow*` across surface recreations and falling back cleanly to `SDL_EGL_SwapBuffers` if unavailable/disabled), and destroys on `Android_GLES_DestroyContext`.
4. **Managed Bridge & `FrameRate` Patch (`IAndroidBridge.cs`, `JniAndroidBridge.cs`, `NullAndroidBridge.cs`, `external/tML-Pocket-Patches` commit `cb6a3fa`):**
   - Added `IsFramePacingActive` and `SetTargetFrameRate(int fps)` to `IAndroidBridge`, `JniAndroidBridge`, and `NullAndroidBridge`.
   - Updated `PatchSession.cs`, `FrameRate/FramePacer.cs`, and `FrameRate/Patcher.cs` to attach the bridge, sync target FPS (`60` default / `120` foreground with `mobile-framerate`), keep `PresentInterval.One` + `SynchronizeWithVerticalRetrace = true` when Swappy is active, and bypass the CPU `Thread.Sleep`/`Thread.SpinWait(64)` loop in `FramePacer.cs` (automatically falling back to `FramePacer` + `PresentInterval.Immediate` whenever Swappy is unavailable or disabled via `TML_PERF_SWAPPY=0`).

### Upstream Sync Summary (`f4c31113` → `5dd9db40`, `v0.1.15+`)
- Fast-forwarded local `main` strictly to `upstream/main` (`5dd9db4028cc30c134742be060c364c6f25ba15b`) and rebased `opt/perf` cleanly onto `main` while preserving all `P0.1`–`P1.4` optimizations alongside upstream's `v0.1.15+` features (in-game control layout editor rejoin, `cpu_scheduling.cpp`, `monomod_jit.cpp`, Xiaomi CoreCLR startup fallback, GLES target discard, Vulkan→GLES fallback + diagnostics, and launcher UI updates).
- Rebased `external/tML-Pocket-Patches` `opt/perf` cleanly onto upstream's new pinned commit `d9ef42e99f547778b7abd258d849ebcbd271cef6` → new tip `cb6a3faad8351324eb0e30eba6aeb43cba4c4487`. `external/FNA3D`, `external/SDL`, and `external/FAudio` did not move upstream.
- Ordered `GameRuntime.configureXiaomiStartup()` after `configureDiagnostics()` and `configureGcAndJit()` so Xiaomi CoreCLR init-failure recovery still overrides GC/JIT defaults when triggered.
- Adapted two context hunks in upstream's new `android/native/cmake/fna3d-android-vulkan.patch` (`SDLGPU_Renderer` struct and `SDLGPU_INTERNAL_SetBufferData`) so both `fna3d-android-vulkan.patch` and `fna3d-android-gles.patch` apply cleanly on top of our forked `external/FNA3D` (`5719899`).
- Pinned `externalNativeBuild.cmake.version` in `android/app/build.gradle.kts` back to `"3.22.1"` (matching `android/native/CMakeLists.txt` minimum and Android SDK's published CMake package, since Android SDK does not ship `3.28.3`) and refreshed `ui/launcher/node_modules` via `npm ci` for upstream's new `react-colorful` dependency.

---

## 3. Verification & Benchmark Status

- **Native Source Pin Check (`.\scripts\checks\check-native-sources.ps1`):** PASS (`SDL`, `FNA3D` `5719899`, `FAudio`).
- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (5 projects, 0 warnings, 0 errors).
- **Host C++20 Self-Check (`test_p14_swappy.cpp`, Session 7):** PASS (verified FPS clamping, env parsing, and clean display-interval math across 120 Hz, 90 Hz, 60 Hz, multi-mode, fractional 119.88 Hz, and fallback refresh periods).
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 1m 25s`, post-rebase on `5dd9db40`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (exact 9 `.so` libs, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified, post-rebase on `5dd9db40`).
- **On-Device Checkpoint #2 Verification (`PGT-AN10`, Snapdragon 8 Gen 2, Vulkan + `v0.1.15+`):** **PASS** (after fixing `SwappyVk_setAutoSwapInterval(false)` / `SwappyGL_setAutoSwapInterval(false)` in `android/native/src/swappy_manager.cpp` to prevent sticky 60 → 30 FPS auto-halving on MagicOS 60 Hz panels).
  - Verified live: `Loaded Vulkan pipeline cache (69625 bytes)` from `cache/vk_pipeline_cache.bin`, `[MobilePerfADPF] Ready: frameTiming=on, gameState=on, thermal=on`, `WebViews: 0`.
  - SurfaceFlinger frame pacing (`125` consecutive frames at `60.0 Hz`): `Avg=16.62 ms`, `p50=16.62 ms`, `p95=16.63 ms`, `p99=16.63 ms`, `Max=16.63 ms`, **0/125 spikes >20 ms, 0/125 dropped frames**.
  - Phase 0 (`20261130-234202`) → Phase 1 (`20261201-012902`) 20s `dotnet-trace` delta: `Main.Draw` `58.3% → 51.3%` (`-7.0%`), `SpriteBatch.FlushBatch` `16.3% → 13.4%` (`-2.9%`), `GraphicsDevice.Present` `7.7% → 6.5%` (`-1.2%`), `RenderTiles` `2.7% → 1.5%` (`-1.2%`), `PollGCWorker` `15.3% → 11.6%` (`-3.6%`), `:game` Total PSS `2,738 MB → 2,201 MB`, Swap PSS `797 MB` (stock) → `544 MB`, Battery `38.0 °C → 36.0 °C`.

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
- `dotnet format whitespace MobileLauncher.slnx --no-restore --verify-no-changes` reports pre-existing tab-indentation whitespace diffs in upstream `managed/MobileLauncher.Controls/` and CRLF line endings in `external/tML-Pocket-Patches/`; scope format verification to modified root managed files with `--include`.

---

## 5. Next Session Entry Point

- **Exact Next Ticket:** `P2.1` — *Modular Performance Patch Suite & Safe Config Framework* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and rebased `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `cb6a3faad8351324eb0e30eba6aeb43cba4c4487`), and `external/FNA3D` (`opt/perf` at `5719899abbac87b955b67aee6fe118ffa1ec9a9e`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P2.1`**.
