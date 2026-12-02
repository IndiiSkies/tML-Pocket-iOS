# tML-Pocket-Launcher Performance Optimization Plan (`opt/perf`)

> **Target Hardware Profile:** ARM64 Android (API 28+), primary tuning target Snapdragon 8 Gen 2 / Adreno 740 / 120 Hz display (MagicOS), applicable to all `arm64-v8a` devices.
> **Branch Strategy:** `main` strictly mirrors `upstream/main` (`FireworkSky/tML-Pocket-Launcher`). All fork work lives on `opt/perf`.
> **License & Hygiene:** `GPL-3.0-only`. Never copy, stage, or commit Terraria game files, XNB/XACT assets, Steam/GOG credentials, tokens, or machine-specific SDK files (`android/local.properties`). Always validate APKs with `.\scripts\checks\check-apk.ps1`.

---

## 1. Hard Guardrails (Enforced on Every Ticket)

1. **Asset & Credential Hygiene:** Never package game assets or commit local config/credentials. Verify every APK change with `.\scripts\checks\check-apk.ps1`.
2. **Upstream Rebase Isolation:** Confine edits to `external/FNA3D`, `external/SDL` (or SDL3 patch/source override in `android/native/CMakeLists.txt`), `external/tML-Pocket-Patches`, `android/` runtime/native build glue, `scripts/perf/`, and (when gated) `native/tml-kernels`. Do **not** touch `ui/launcher/` or `managed/MobileLauncher.Stores/` unless a ticket explicitly requires exposing a toggle/flag.
3. **16 GB RAM-Safe Builds (Windows):** Cap parallel jobs on every build: Gradle `--max-workers=2`, CMake/Ninja `-j 4`, MSBuild `-m:4`, Cargo `-j 4`.
4. **Zero Mod Breakage:** Preserve MonoMod `On_`/`IL_` compatibility for tModLoader Workshop mods. Every managed optimization MUST have an individual JSON toggle (safe-by-default) and follow `ModContent.Load` / `ModLoader.Unload` lifecycle ordering.
5. **No Speculative Rewrites:** Every ticket references verified paths and symbols from the repo audit below. Execute strictly **one ticket per session**.

---

## 2. Verified Baseline Architecture Audit (Session 0)

### 2.1 Submodules & Native Build Wiring

| Path | Upstream URL | Pinned Commit | Build Role & Fork Requirement |
| --- | --- | --- | --- |
| `external/SDL` | `https://github.com/RotatingArtDev/SDL.git` | `a11d64ff44fdeb22af604d7bc1c77e941bfd0d67` | Header include path in `android/native/CMakeLists.txt` (SDL3 itself is fetched via `FetchContent` zip `8cddfc209463...` and patched with `android/native/cmake/sdl-vulkan-optional-features.patch`, or overridden via `TML_SDL3_SOURCE_DIR`). Fork only if modifying SDL3 beyond CMake patches. |
| `external/FNA3D` | `https://github.com/Khuraie/FNA3D.git` (forked from `RotatingArtDev/FNA3D`) | `95939b8821da3382581fdf054e09370168a6b425` (`opt/perf`) | Built directly via `add_subdirectory` (`libFNA3D_sdl3.so`, SONAME `libFNA3D.so`, `-O2` even in Debug). Forked in Session 4 for `P1.1`; updated in Session 5 (`P1.2`) and Session 12 (`V2.2`). |
| `external/FNA3D/MojoShader` | `https://github.com/RotatingArtDev/mojoshader.git` | `860c6c1723d1522b6dc93a012339a49250e683a3` | Nested submodule under `external/FNA3D`. Fork only if SPIR-V / uniform-buffer changes in `MOJOSHADER_sdl*` are needed in `P1.1`. |
| `external/FAudio` | `https://github.com/RotatingArtDev/FAudio.git` | `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` | Built directly via `add_subdirectory` (`libFAudio_sdl3.so`, SONAME `libFAudio.so`, `XNASONG=ON`). **No fork needed yet** — `XNA_Song.c` already streams OGG via `stb_vorbis`. |
| `external/tML-Pocket-Patches` | `https://github.com/Khuraie/tML-Pocket-Patches.git` (forked from `FireworkSky/tML-Pocket-Patches`) | `cfbea433a1610735b6e59f5b02524e2a86e73fa8` (`opt/perf`) | Compiled into `MobileLauncher.Patches.dll` by `scripts/build/prepare-launcher.ps1`. Forked in Session 2 for `P0.2`; updated through `V4`–`V6` (`cfbea43`). |

> **Important Note (`scripts/checks/check-native-sources.ps1`):** Upstream pins exact commit SHAs for `external/SDL`, `external/FNA3D`, and `external/FAudio` in `scripts/checks/check-native-sources.ps1` (invoked by Gradle's `verifyExternalSources` task). Whenever a native submodule commit is intentionally advanced on our fork, update the corresponding revision entry in `check-native-sources.ps1` in the same ticket.

### 2.2 What Already Exists vs. Real Bottlenecks Found in Code

- **Already present upstream (do NOT duplicate):**
  - `android/native/cmake/sdl-vulkan-optional-features.patch` already backports `libsdl-org/SDL#13016` (`depth_clamping`, `clip_distance`, `indirect_draw_first_instance`), and `external/FNA3D/src/FNA3D_Driver_SDL.c:4303-4305` already sets all three to `false`.
  - `GameRuntime.kt:65` already forces `SDL_AUDIODRIVER=aaudio`, and `external/FAudio/src/XNA_Song.c` already streams `.ogg` via `stb_vorbis_get_samples_float_interleaved`.
  - `GameRuntime.kt:55-57` and `ImportedGameCompatibility.cs:106-131` already wire `TML_RENDER_RESOLUTION_PERCENT` (currently restricted to `60` or `75` in `AndroidDisplayResolution.cs:17`) and `TML_FIXED_2400_1080`.
  - `RuntimeLogging.cs` already hooks `AppDomain.CurrentDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException` into `dotnet-runtime.log`, and `NativeTombstone.kt` + `CrashDiagnostics.kt` already parse Android `debuggerd` tombstones and ANR traces.
  - `android/native/CMakeLists.txt:76-78` already compiles `SDL3-shared`, `SDL2`, `FNA3D`, and `mojoshader` with `-O2` in Debug builds so debug APKs are profileable at release native codegen speed.

- **Real bottlenecks confirmed in source:**
  1. **No CoreCLR diagnostics / GC / JIT tuning:** `GameRuntime.kt:34-66` sets no `DOTNET_DiagnosticPorts`, no `DOTNET_GCDynamicAdaptationMode`, no `SustainedLowLatency`, and no Tiered PGO / call-count tuning.
  2. **Double Chromium WebView residency during gameplay:** `MainActivity` owns a WebView in the main process, AND `GameActivity.onCreate()` unconditionally instantiates `GameOverlay` (a second Chromium `WebView` with suffix `"game"`) inside the `:game` process and keeps it resident (`visibility = GONE`) for the entire play session, burning ~150–300 MB RAM that heavy modpacks need to avoid `lmkd` kills.
  3. **Render-resolution & Vulkan present mismatch:** `FullscreenPresentPatch.cs` queries `EglSurfaceSize.TryGetCurrentSurfaceSize`, which only works under EGL/OpenGL ES 3; under `SDL_GPU` Vulkan it falls through to FNA default, and `AndroidDisplayResolution.Scale` hard-gates scaling to only `60` or `75`.
  4. **Adreno tile-GPU penalties in `FNA3D_Driver_SDL.c`:**
     - `SDLGPU_INTERNAL_BeginRenderPass` (`FNA3D_Driver_SDL.c:851-938`) unconditionally uses `SDL_GPU_STOREOP_STORE` on color and `SDL_GPU_LOADOP_LOAD` + `SDL_GPU_STOREOP_STORE` on depth/stencil (`FIXME` comments in upstream), forcing full GMEM ↔ DRAM tile loads/stores on every render-pass split.
     - `SDLGPU_INTERNAL_BindGraphicsPipeline` (`FNA3D_Driver_SDL.c:1804-1850`) unconditionally updates uniform buffers and dirties sampler/vertex/index bindings even when `pipeline == renderer->currentGraphicsPipeline`.
     - `SDLGPU_INTERNAL_FetchGraphicsPipeline` (`FNA3D_Driver_SDL.c:1781-1800`) caches pipelines only in an in-memory hash table — zero on-disk `VkPipelineCache` / SPIR-V persistence, causing shader-compilation stutter on every cold launch and new modded shader encounter.
     - `SDLGPU_SetVertexBufferData` / `SDLGPU_SetIndexBufferData` (`FNA3D_Driver_SDL.c:3493-3540`) set `cycle = false` on partial `SETDATAOPTIONS_NONE` updates (common in `SpriteBatch` dynamic buffers).
  5. **Busy-wait 120 Hz pacing & missing Android OS hints:** `external/tML-Pocket-Patches/FrameRate/FramePacer.cs` uses `Thread.Sleep` + `Thread.SpinWait(64)` with `PresentInterval.Immediate`, causing frame-time judder on 120 Hz displays without `Swappy` / `VK_GOOGLE_display_timing`. Neither `GameManager.setGameState`, ADPF `APerformanceHint`, nor `PowerManager.getThermalHeadroom` is wired yet.
  6. **No managed hot-loop optimization suite:** `external/tML-Pocket-Patches` currently has only Touch, Fullscreen, FrameRate (120 FPS), Hosting, and Compatibility patches — zero particle/dust/gore culling, pooling, or lighting/draw budget controls.

---

## 3. Ticketed Optimization Roadmap

### Phase 0 — Baseline, Profiling Harness & Zero-Gameplay-Risk Runtime Wins

#### `P0.1` — CoreCLR Diagnostics Port, Profiling Capture Script & Native Crash Signal Breadcrumbs
- **Status:** `[x] Done (Session 1)`
- **Files Touched:**
  - `android/app/src/main/java/app/com/tmlpocket/core/runtime/GameRuntime.kt`
  - `android/app/src/main/java/app/com/tmlpocket/core/platform/NativeCoreClr.kt`
  - `android/app/src/main/java/app/com/tmlpocket/feature/game/GameCrashReports.kt`
  - `android/native/include/logger.hpp`, `android/native/src/logger.cpp`, and `android/native/src/jni_entry.cpp` (async-signal-safe `SIGSEGV`/`SIGABRT`/`SIGBUS` breadcrumb handler that writes minimal crash context before chaining back to Android `debuggerd`)
  - `scripts/perf/capture-profile.ps1` (new)
- **Implementation Scope:**
  - In `BuildConfig.DEBUG` builds (gated by an opt-in preference/property or debug flag so release builds have zero overhead), enable `DOTNET_EnableDiagnostics=1` and `DOTNET_DiagnosticPorts=<cache>/dotnet-diag.sock,suspend=0` (or TCP loopback via `adb forward` compatible with `dotnet-dsrouter android`).
  - Add `scripts/perf/capture-profile.ps1` to automate: (1) `adb forward` / `dotnet-dsrouter`, (2) timed `dotnet-trace collect --format speedscope` (`.speedscope.json`), (3) `dotnet-gcdump collect`, (4) optional Perfetto (`adb shell perfetto`) trace capture, and (5) pulling `dotnet-runtime.log` + frame-time stats into `build/perf-captures/<timestamp>/` (gitignored).
  - Install a minimal async-signal-safe `sigaction` handler in `libmain.so` (using `SA_RESETHAND | SA_ONSTACK`) that flushes a short signal/fault/last-stage line into the game log fd before letting `debuggerd` generate the full tombstone already parsed by `NativeTombstone.kt`.
- **Verification Gate:**
  - `dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`
  - `.\scripts\checks\verify.ps1 -Android -Assemble` (with Gradle `--max-workers=2`)
  - `.\scripts\checks\check-apk.ps1` passes on `app-arm64-v8a-debug.apk`.
  - Verify `scripts/perf/capture-profile.ps1 -DryRun` parses cleanly and validates `adb`/`dotnet-trace`/`dotnet-gcdump` discovery.

#### `P0.2` — CoreCLR `.NET 10` GC & JIT Tuning (Zero Gameplay Logic Changes)
- **Status:** `[x] Done (Session 2)`
- **Files Touched:**
  - `.gitmodules` (repointed `external/tML-Pocket-Patches` to `https://github.com/Khuraie/tML-Pocket-Patches.git`)
  - `android/app/src/main/java/app/com/tmlpocket/core/runtime/GameRuntime.kt`
  - `scripts/perf/capture-profile.ps1` (`-PerfEnvSpec` / `-ClearPerfEnv` for A/B `cache/dotnet-perf.env` overrides)
  - `external/tML-Pocket-Patches/PatchSession.cs`
  - `external/tML-Pocket-Patches/Performance/GcTuningPatch.cs` (new)
  - `external/tML-Pocket-Patches/.gitignore` (new, ignores `bin/` and `obj/`)
- **Implementation Scope:**
  - Set `DOTNET_GCDynamicAdaptationMode=0` (disable DATAS heap shrinking so boss-fight allocation bursts don't thrash GC) and `DOTNET_gcServer=0` / `DOTNET_gcConcurrent=1` (explicit workstation background GC) in `GameRuntime.kt`, toggleable via `LauncherSettings` / env override.
  - Expose configurable Tiered Compilation / Dynamic PGO warm-up env knobs (`DOTNET_TieredCompilation=1`, `DOTNET_TieredPGO=1`, testable `DOTNET_TC_CallCountThreshold` / `DOTNET_TC_QuickJitForLoops=1`) for A/B profiling in `capture-profile.ps1`.
  - In `GcTuningPatch.cs` (opt-in toggle, safe-by-default), switch `GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency` while in active gameplay (`!Main.gameMenu && !Main.gamePaused`), restore `Interactive` on pause/menu, and trigger `GC.Collect(2, GCCollectionMode.Optimized, blocking: false)` on safe boundaries (world load completion, return to menu, boss death / pause transitions) so heap usage stays clear of Android `lmkd`.
- **Verification Gate:**
  - Managed build + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - On-device A/B capture (`P0.1` script) comparing Gen 2 blocking pause count, p95/p99 frame times, and peak RSS.

#### `P0.3` — WebView RAM Reclamation, Render-Resolution Scaling Audit & Audio Audit
- **Status:** `[x] Done (Session 3)`
- **Files Touched:**
  - `android/app/src/main/java/app/com/tmlpocket/feature/game/GameActivity.kt`
  - `android/app/src/main/java/app/com/tmlpocket/feature/game/GameOverlay.kt`
  - `android/app/src/main/java/app/com/tmlpocket/feature/launcher/ui/MainActivity.kt`
  - `android/app/src/main/java/app/com/tmlpocket/feature/launcher/LauncherSettings.kt`
  - `android/app/src/main/java/app/com/tmlpocket/core/runtime/GameRuntime.kt`
  - `managed/MobileLauncher.Bootstrap/Platform/AndroidDisplayResolution.cs`
  - `managed/MobileLauncher.Bootstrap/Compatibility/ImportedGameCompatibility.cs`
  - `external/tML-Pocket-Patches/Rendering/FullscreenPresentPatch.cs`
  - `external/tML-Pocket-Patches/PatchSession.cs`
- **Implementation Scope:**
  - **Evict idle WebView from `:game`:** Make `GameOverlay` lazily created only when a prompt or fatal error actually occurs (using lightweight native `Toast`/native `TextView` banner for notices and startup progress), and `release()` it once dismissed — reclaiming ~150–250 MB RAM inside `:game`.
  - **Trim launcher WebView on game launch:** Pause/trim `MainActivity`'s `WebView` (`web.onPause()`, `web.pauseTimers()`, `ComponentCallbacks2` trim or optional `finish()` after `:game` reaches first frame) so the background launcher process sheds renderer memory.
  - **Render-resolution scaling (70–85% / 720p–900p) + Vulkan check:** Expand `AndroidDisplayResolution.Scale` beyond the hardcoded `60 or 75` check to allow clean bounded percentages (e.g., 50–100% in 5% steps, default 75–80% preset for QHD+ displays), and verify `FullscreenPresentPatch.cs` handles SDL3/Vulkan drawable sizing cleanly without relying solely on `EglSurfaceSize`.
  - **Audio audit:** Verify `SDL_HINT_AUDIO_DEVICE_SAMPLE_FRAMES` (e.g., 512–1024 frames) on AAudio to prevent crackle under GC/CPU spikes, and audit tModLoader's managed mod music stream memory (`OGGAudioTrack` / `MP3AudioTrack` vs `SoundEffect`) to document/fix any full-track PCM retention.
- **Verification Gate:**
  - Managed unit check for `AndroidDisplayResolution.Scale` edge cases + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - Verify `adb shell dumpsys meminfo app.com.tmlpocket:game` RSS drop after removing idle `GameOverlay` WebView.

---

### Phase 1 — Layer 1: Native FNA3D & SDL3 Vulkan Optimization + Android OS Pacing

> **Prerequisite before `P1.1`:** Fork `RotatingArtDev/FNA3D` to `Khuraie/FNA3D` (and update `.gitmodules` + `scripts/checks/check-native-sources.ps1` when advancing commits). Keep `SDL3` changes as clean patches in `android/native/cmake/` (matching `sdl-vulkan-optional-features.patch`) whenever possible so upstream rebases stay trivial.

#### `P1.1` — FNA3D `SDL_GPU` Vulkan Audit: State-Bind Coalescing, Buffer Cycling & Custom `Effect` Shaders
- **Status:** `[x] Done (Session 4)`
- **Files Touched:**
  - `.gitmodules` (repointed `external/FNA3D` to `https://github.com/Khuraie/FNA3D.git`)
  - `external/FNA3D/src/FNA3D_Driver_SDL.c` (`796567831d905c8b496497258e2e6f378bdf36e1` on `opt/perf`)
  - `scripts/checks/check-native-sources.ps1` (updated pinned `external/FNA3D` SHA)
  - `android/native/cmake/sdl-vulkan-optional-features.patch` (audited; no missing Adreno/Mali/Xclipse optional feature gates)
- **Implementation Scope:**
  - Audit `SDLGPU_INTERNAL_FillProperties` and `sdl-vulkan-optional-features.patch` across Android Vulkan 1.1–1.3 drivers (confirm no unhandled required features fail device creation on Adreno/Mali/Xclipse).
  - Fix redundant state invalidation in `SDLGPU_INTERNAL_BindGraphicsPipeline` (`FNA3D_Driver_SDL.c:1804-1850`): do not unconditionally dirty sampler/vertex/index bindings or re-upload unchanged uniform buffers when `pipeline == renderer->currentGraphicsPipeline` and shader/uniforms are clean.
  - Audit `SDLGPU_SetVertexBufferData` / `SDLGPU_SetIndexBufferData` (`FNA3D_Driver_SDL.c:3480-3550`) for partial `SpriteBatch` dynamic buffer updates (`options == FNA3D_SETDATAOPTIONS_NONE`) and custom `Effect` shader constant/sampler binding bugs on `SDL_GPU` Vulkan.
- **Verification Gate:**
  - Native CMake ARM64 build (`-j 4`) + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - On-device Vulkan smoke test: main menu, world entry, water/distortion/lighting shaders, and modded `Effect` shaders render without corruption or Vulkan validation errors.

#### `P1.2` — Mobile Tile-GPU Render-Pass Efficiency & Persistent On-Disk Vulkan Pipeline Cache
- **Status:** `[x] Done (Session 5)`
- **Files Touched:**
  - `external/FNA3D/src/FNA3D_Driver_SDL.c` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e` on `opt/perf`)
  - `android/native/cmake/sdl-vulkan-pipeline-cache.patch` (new patch applied to FetchContent `SDL3` in `android/native/CMakeLists.txt`)
  - `android/native/cmake/ApplyPatchIdempotent.cmake` (new idempotent patch helper so incremental and clean FetchContent builds apply both SDL3 patches safely)
  - `android/native/CMakeLists.txt`
  - `android/app/src/main/java/app/com/tmlpocket/core/runtime/GameRuntime.kt` (pass cache path via env `TML_VULKAN_PIPELINE_CACHE`, A/B disableable via `TML_PERF_VULKAN_PIPELINE_CACHE=0`)
  - `scripts/checks/check-native-sources.ps1` (updated pinned `external/FNA3D` SHA)
- **Implementation Scope:**
  - **Tile-GPU load/store elimination:** In `SDLGPU_INTERNAL_BeginRenderPass` (`FNA3D_Driver_SDL.c:845-946`), avoid `SDL_GPU_LOADOP_LOAD` / `SDL_GPU_STOREOP_STORE` on depth/stencil attachments when depth/stencil is neither read nor written (e.g., standard 2D `SpriteBatch` passes with `DepthStencilState.None`) and avoid unnecessary render-pass splits on no-op state changes.
  - **Persistent `VkPipelineCache`:** Load a version/driver-UUID-validated `VkPipelineCache` blob from `${TML_ANDROID_CACHE}/vk_pipeline_cache.bin` on Vulkan device creation in `SDL_gpu_vulkan.c`, pass it to `vkCreateGraphicsPipelines`, and flush it asynchronously/safely on pause, world exit, and periodic warm-up completion so repeat launches and modded shader draws skip cold Adreno SPIR-V compilation stalls.
- **Verification Gate:**
  - Native CMake ARM64 build + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - Verify `vk_pipeline_cache.bin` is created and reloaded on second launch; verify Perfetto GPU frame time & shader-compile hitch reduction.

#### `P1.3` — Android ADPF (`APerformanceHint` + Thermal Headroom) & `GameManager.setGameState`
- **Status:** `[x] Done (Session 6)`
- **Files Touched:**
  - `android/app/src/main/AndroidManifest.xml` (`android:appCategory="game"`)
  - `android/app/src/main/java/app/com/tmlpocket/feature/game/GameActivity.kt`
  - `android/app/src/main/java/app/com/tmlpocket/core/platform/AndroidBridge.kt`
  - `android/app/src/main/java/app/com/tmlpocket/core/platform/NativeCoreClr.kt`
  - `android/native/src/adpf_manager.cpp` + `android/native/include/adpf_manager.hpp` (new)
  - `android/native/include/android_bridge.hpp`, `android/native/src/android_bridge.cpp`, and `android/native/CMakeLists.txt`
  - `managed/MobileLauncher.Bootstrap/Platform/IAndroidBridge.cs` & `JniAndroidBridge.cs` & `NullAndroidBridge.cs`
  - `external/tML-Pocket-Patches/Performance/AdpfPatch.cs` (new), `PatchSession.cs`, and `FrameRate/Patcher.cs` (`18ac06e53d2b412c1bde9986288db1cc2729c3c6` on `opt/perf`)
- **Implementation Scope:**
  - **Game State Hinting (API 33+):** Call `GameManager.setGameState(GameState(isLoading = true, MODE_GAMEPLAY_INTERRUPTIBLE))` during CoreCLR boot, mod loading, and world generation, then flip to `isLoading = false` once `hideStartupStatus()` / active gameplay begins.
  - **ADPF `APerformanceHint` (API 31+, dynamic `dlopen`/`dlsym` safe on API 28–30):** Create a performance hint session targeting the SDL/CoreCLR game render thread TID with target duration matching active FPS cap (`16.66 ms` at 60 FPS, `8.33 ms` at 120 FPS) and report actual frame work duration at frame end (`Present`).
  - **Thermal Headroom Polling (API 30+):** Poll `PowerManager.getThermalHeadroom(10)` every ~5 s (respecting Android's minimum polling interval), exposing a normalized thermal pressure level (`0=Normal`, `1=Warm`, `2=Throttling`) to `MobileLauncher.Patches` so `P2.2` / frame cap can step down gracefully before thermal cliff-drops hit.
- **Verification Gate:**
  - Managed build + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - Verify clean runtime no-op on API <31/33 and logcat confirmation of ADPF hint session + `setGameState` transitions on Snapdragon 8 Gen 2.

#### `P1.4` — Android Frame Pacing (`SwappyVk` / `SwappyGL`) for High-Refresh Displays
- **Status:** `[x] Done (Session 7)`
- **Files Touched:**
  - `android/gradle/libs.versions.toml` & `android/app/build.gradle.kts` (enable `prefab = true`, `-DANDROID_STL=c++_shared`, add `androidx.games:games-frame-pacing:2.1.3`)
  - `android/native/CMakeLists.txt` (link `games-frame-pacing::swappy_static` into `libmain.so`, apply `sdl-swappy-pacing.patch`)
  - `android/native/include/swappy_manager.hpp` & `android/native/src/swappy_manager.cpp` (new `SwappyVk` + `SwappyGL` manager with clean integer display-interval snapping, resume/load pacing reset, and `TML_PERF_SWAPPY=0` A/B switch)
  - `android/native/include/android_bridge.hpp`, `android/native/include/jni_entry.hpp`, `android/native/src/android_bridge.cpp`
  - `android/native/cmake/sdl-swappy-pacing.patch` (new idempotent SDL3 patch hooking `SDL_gpu_vulkan.c` and `SDL_androidgl.c` into `libmain.so` via `dlsym`)
  - `managed/MobileLauncher.Bootstrap/Platform/IAndroidBridge.cs`, `JniAndroidBridge.cs`, `NullAndroidBridge.cs`
  - `external/tML-Pocket-Patches/FrameRate/FramePacer.cs`, `FrameRate/Patcher.cs`, `PatchSession.cs` (`f782e268b60ccb45719faa6e3539f5ba4a1b7691` on `opt/perf`)
- **Implementation Scope:**
  - Integrate Google's Android Frame Pacing (`SwappyVk` for Vulkan `SDL_GPU` swapchain, `SwappyGL` for EGL/GLES3 fallback) to pace presents using `VK_GOOGLE_display_timing` / `EGL_ANDROID_presentation_time` and `VkFence` timestamps.
  - Lock onto clean integer display intervals (`120 / 90 / 60 / 45 / 40 / 30 Hz`) and disable the CPU spin-wait loop in `FramePacer.cs` whenever native Swappy pacing is active (keeping `FramePacer.cs` as automatic fallback if Swappy is unavailable).
  - Verify `scripts/checks/check-apk.ps1` DT_NEEDED closure passes with `Swappy` packaged/linked.
- **Verification Gate:**
  - `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - Measure frame-time variance (p95/p99 and jank count via `adb shell dumpsys gfxinfo app.com.tmlpocket`) at 60 Hz and 120 Hz.

---

### Phase 2 — Layer 2: Toggleable C# Hot-Loop Patches (`external/tML-Pocket-Patches`)

> **Prerequisite:** All Phase 2 tickets live inside our forked `external/tML-Pocket-Patches/Performance/` namespace, read a single `userdata/PerfConfig.json` with per-feature boolean/numeric toggles, install/uninstall on `ModContent.Load` / `ModLoader.Unload` (matching `FrameRate/Patcher.cs`), and run ONLY after `P0.1` real-device flamegraphs confirm the top managed hot spots.

#### `P2.1` — Modular Performance Patch Suite & Safe Config Framework
- **Status:** `[x] Done (Session 8)`
- **Files Touched:**
  - `external/tML-Pocket-Patches/PatchSession.cs`
  - `external/tML-Pocket-Patches/Performance/PerfConfig.cs` (new)
  - `external/tML-Pocket-Patches/Performance/PerfPatchManager.cs` (new)
  - `external/tML-Pocket-Patches/Performance/IlConflictGuard.cs` (new)
  - `external/tML-Pocket-Patches/Performance/GcTuningPatch.cs` (`IsInitialized` helper; `549fbcb2ca9f719a3f3096d97ceeeb9450dc35bc` on `opt/perf`)
  - `android/app/src/main/java/app/com/tmlpocket/feature/patches/PatchRepository.kt` (optional builtin toggle `mobile-perf`, defaults off)
- **Implementation Scope:**
  - Define `userdata/PerfConfig.json` (auto-created with safe defaults on first run) holding independent toggles for each optimization (`GcSustainedLowLatency`, `OffscreenDustCulling`, `OffscreenGoreCulling`, `MaxActiveDustBudget`, `LightingUpdateBudget`, `TileBatching`, `ThermalAutoStepDown`, `RustKernelsEnabled`).
  - Add `IlConflictGuard`: inspects target method IL / active detour chain metadata and gracefully skips installing an `ILHook` (falling back to safe `On_` hook or vanilla) with a clear log entry if a Workshop mod already mutated the target bytecode unexpectedly.
- **Verification Gate:**
  - Managed build + `dotnet format` + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - Self-test verifying malformed/missing `PerfConfig.json` falls back to safe defaults without crashing launch.

#### `P2.2` — Off-Screen Dust/Gore/Particle Culling & Configurable Boss-Fight Budgets
- **Status:** `[x] Done (Session 9)`
- **Files Touched:**
  - `external/tML-Pocket-Patches/Performance/ParticleBudgetPatch.cs` (new)
  - `external/tML-Pocket-Patches/Performance/LightingBudgetPatch.cs` (new)
  - `external/tML-Pocket-Patches/Performance/PerfPatchManager.cs` (`6f73ba3269f590ab2560654d88de93018a1cf91f` on `opt/perf`)
- **Implementation Scope:**
  - **Off-screen Dust & Gore culling:** Skip draw/cosmetic updates (never gameplay-affecting projectiles/NPCs!) for dust and gore strictly outside the padded camera viewport (`Main.screenPosition` ± margin).
  - **Configurable Dust cap & spawn throttling:** Under heavy boss fights (e.g., Calamity bullet-hell), enforce a configurable soft cap on purely visual `Main.dust` slots and optionally scale it down automatically when `P1.3` reports `ThermalPressure >= Warm`.
  - **Configurable Lighting update cadence:** Allow optional lighting refresh throttling (e.g., skip redundant lighting passes on non-simulation render frames when 120 FPS is enabled, since world state updates at 60 Hz!).
- **Verification Gate:**
  - Managed build + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.
  - On-device modded boss-fight benchmark (`P0.1` capture script) comparing FPS, p99 frame time, and verifying every toggle can be turned off cleanly.

#### `P2.3` — Zero-Allocation Hot-Loop Pooling & Tile-Draw Batching (Profile-Guided)
- **Status:** `[x] Done (Session 10)`
- **Files Touched:**
  - `external/tML-Pocket-Patches/Performance/HotLoopPoolingPatch.cs` (new)
  - `external/tML-Pocket-Patches/Performance/TileDrawBatchPatch.cs` (new)
  - `external/tML-Pocket-Patches/Performance/PerfConfig.cs` (`HotLoopPooling` and `SimdLightBlur` opt-in toggles, safe-off by default)
  - `external/tML-Pocket-Patches/Performance/PerfPatchManager.cs`
  - `external/tML-Pocket-Patches/Touch/TouchInputPatch.cs` & `Touch/Patcher.cs` (`f4161f73ff627958faa32beb3e5779d4e09f214f` on `opt/perf`)
- **Implementation Scope:**
  - Driven directly by `P0.1` real-device `.gcdump` + `.speedscope.json` captures (`20261130-234202` and `20261201-012902`): eliminated per-frame managed heap allocations and reflection/syscall overhead in touch/input polling (`TouchInputPatch` typed MonoMod hooks, `DynamicMethod` static setter for `TouchPanel.TouchDeviceExists`, `Patcher.ShouldTrace` closure guard), `MobileJoystick.UiTextureAssets.Available` (`5000 ms` TTL cache eliminating `510–771 ms` / `2.5–3.8%` `stat()` syscalls), `MobileExternalUiSystem.get_RecipeBrowserRoot` (`DynamicMethod` `ldsfld` eliminating `250–353 ms` reflection), `MobileCalamityUiSystem.get_CalamityPlayer` (cached `Type`/index lookup), `Main.DrawFPS` (stackalloc `Span<char>` cached string readout), and `IlConflictGuard`-guarded pooling of `TileDrawing.Draw`/`WallDrawing.DrawWalls` `Stopwatch` and `Main.RenderWalls` `DepthStencilState`.
  - Reduced redundant `SpriteBatch`/`TileBatch` GPU state breaks (`Effect.INTERNAL_applyEffect` was `6.9–8.3%`) in `TileDrawBatchPatch.cs`: deferred `TileBatch.Begin` render-state prep to non-empty `TileBatch.End`, replaced `GraphicsDevice.GetVertexBuffers()` array allocations in `TileBatch.DrawBatch`/`SortedDrawBatch` via `IlConflictGuard`, and skipped empty `SpriteSortMode.Immediate`/deferred passes in `TileDrawing.DrawEntities_HatRacks`, `DrawEntities_DisplayDolls`, and `DrawCustom` via `IlConflictGuard` with safe `On_` fallbacks.
  - Evaluated C# `Vector128<float>` SIMD (`SimdLightBlur`) on `LightMap.BlurPass`/`BlurLine` + `Array.Clear` on `LightMap.Clear` with 100% bit-exact parity across 41,616 cells (`1.08x` wall speedup + zero per-pass delegate allocations on host x64). Real-device modded traces show `LightingEngine.ProcessArea` is only `6.5–6.9%` (`LightMap.BlurLine` worker total `~1.5%`), `TileDrawing`/`TileBatch` `~2.7%`, and `Liquid` `~1.3%` — well below Phase 3's `>15%` flat-array threshold.
- **Verification Gate:**
  - Managed build + `dotnet format` + `P23SelfTest` + `:app:assembleDebug` + `.\scripts\checks\check-apk.ps1`.
  - On-device `.gcdump` + `dotnet-trace` A/B comparison with `PerfConfig.json` toggles enabled to quantify end-to-end Gen 0/1 allocation rate and frame-time delta.

---

### Phase 3 — Layer 3: Profile-Gated Rust Bulk-Buffer Kernels (`native/tml-kernels`)

> **HARD GATE — EVALUATED IN SESSION 10 (`P2.3`): NOT TRIGGERED (SKIPPED).** Real-device modded Calamity/Infernum/CalamityHunt/MagicStorage/HighFPSSupport captures (`20261130-234202` and `20261201-012902`, 20 s each) confirmed no contiguous flat-array subsystem approaches the `>15%` CPU/GC threshold (`LightingEngine.ProcessArea` = `6.5–6.9%` total including parallel wait, `LightMap.BlurLine` worker CPU `~1.5%`; `TileDrawing`/`TileBatch` `~2.7%`; `LiquidRenderer` + `Liquid.Update` `~1.3%`), even *before* enabling `P2.2` `LightingUpdateBudget` or `P2.3` `SimdLightBlur`. Keep Phase 3 skipped unless a future post-P2.3 on-device flamegraph crosses `>15%` on a contiguous flat-array kernel.

#### `P3.1` — `native/tml-kernels` Rust + `cargo-ndk` Scaffold (16 KB ELF Page-Aligned)
- **Status:** `[~] Skipped (Phase 3 Gate Not Triggered — Max Flat-Array Subsystem 6.9% < 15%)`
- **Files Touched:**
  - `native/tml-kernels/Cargo.toml` (new)
  - `native/tml-kernels/src/lib.rs` (new, strict `#[repr(C)]` blittable FFI, `sysconf(_SC_PAGESIZE)` page-size agnostic allocation)
  - `scripts/build/build-rust-kernels.ps1` (new, `cargo ndk -t arm64-v8a --platform 28 build --release -j 4` with `RUSTFLAGS="-C link-arg=-Wl,-z,max-page-size=16384"`)
  - `android/app/build.gradle.kts` (wire `jniLibs` + Gradle task)
  - `scripts/checks/check-apk.ps1` (add optional check for `libtml_kernels.so` presence & 16 KB `PT_LOAD` `p_align >= 16384` verification)
- **Implementation Scope:**
  - Install Rust `aarch64-linux-android` target + `cargo-ndk` only when gate is passed.
  - Scaffold `cdylib` producing `libtml_kernels.so` with strict `#[repr(C)]` ABI version handshake (`tml_kernels_abi_version()`), no panics across FFI (`catch_unwind` / `panic = "abort"`), and 16 KB ELF load-segment alignment (`llvm-readelf -l`).
- **Verification Gate:**
  - `cargo test` (host unit tests) + `build-rust-kernels.ps1` (`-j 4`) + `llvm-readelf -l` verifying `Align 0x4000` (16 KB) on all `LOAD` segments + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1`.

#### `P3.2` — Coarse-Grained Pinned-Buffer Kernel Integration with Vanilla/C# Fallback
- **Status:** `[~] Skipped (Phase 3 Gate Not Triggered)`
- **Files Touched:**
  - `native/tml-kernels/src/<subsystem>.rs` (exact flat-array kernel selected by `P0.1`–`P2.3` flamegraph)
  - `external/tML-Pocket-Patches/Performance/NativeKernelBridge.cs` (new, `LibraryImport` / `fixed` pinned buffers)
- **Implementation Scope:**
  - Coarse-grained FFI contract: **1–2 pinned-buffer calls per tick**, **zero per-entity P/Invoke calls**.
  - Automatic runtime fallback to vanilla/C# whenever `PerfConfig.RustKernelsEnabled == false`, `libtml_kernels.so` is absent, ABI version mismatches, or `IlConflictGuard` detects a mod `IL_`-editing the target subsystem.
- **Verification Gate:**
  - Bit-exact or tolerance-verified parity test against C# reference implementation + 16 KB ELF alignment check + `.\scripts\checks\verify.ps1 -Android -Assemble` + `.\scripts\checks\check-apk.ps1` + real-device before/after flamegraph delta.

---

### Phase V2 — Engine-Wide Boss-Fight Stability & Stable 60 FPS (`V2.1` – `V2.4`)

> **Motivation (Measured at Checkpoint #3 — Infernum Devourer of Gods, `20261201-052747`):**
> Normal world play is already locked at **60.2 FPS (`p50=16.62 ms, p99=16.63 ms, 0/125 drops`)**, RAM dropped **-658 MB** vs. stock, and GC pauses were cut in half (`15.3% → 7.4%`). Under worst-case multi-shader modded boss fights (e.g., DoG, Supreme Calamitas, Exo Mechs, Yharon, Infernum bosses), frames hit `Avg=24.85 ms` (`40.2 FPS`, `p50=16.62 ms`, `p95=33.23 ms`)—only **~2–4 ms** over the `16.67 ms` 60 Hz budget. Every V2 ticket below fixes an **engine-wide** bottleneck (FNA, FNA3D/MojoShader, ReLogic, Android runtime) so **every** boss fight and modded scene benefits—zero boss-specific hacks.

#### `V2.1` — Engine-Wide `SpriteBatch` Empty-Flush & Redundant `Effect.Apply` Elimination
- **Status:** `[x] Done (Session 11)`
- **Proven Hotspot (`20261201-052747`):** `SpriteBatch.FlushBatch()` (`23.4%` incl., `9.4%` self) + `Effect.INTERNAL_applyEffect()` (`14.3%` self); e.g. `CalamityPolarityNPC.PostDraw` spends `11.5%` in `End() → FlushBatch() → INTERNAL_applyEffect()` with `0.0%` actual `DrawIndexedPrimitives`, and `GameInterfaceLayer.Draw()` spends `2.6%`.
- **Files Touched:**
  - `external/tML-Pocket-Patches/Performance/PerfConfig.cs` (add `SpriteBatchFastPath` bool toggle, safe-off default)
  - `external/tML-Pocket-Patches/Performance/SpriteBatchFastPathPatch.cs` (new)
  - `external/tML-Pocket-Patches/Performance/PerfPatchManager.cs` (`86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd` on `opt/perf`)
- **Implementation Scope:**
  - Guarded `SpriteBatch.FlushBatch()` via `IlConflictGuard` (with safe `On_` fallback): when `numSprites == 0` and `sortMode != SpriteSortMode.Immediate`, returns immediately **before** `PrepRenderState()`, while explicitly preserving `TileBatch._spriteBatch` (both `Main.tileBatch` and any mod-created `TileBatch`) whose empty `Begin()`/`End()` intentionally preps GPU render state for `TileBatch.DrawBatch()`/`SortedDrawBatch()`.
  - Guarded `SpriteBatch.PrepRenderState()` via `IlConflictGuard` to elide redundant `spriteMatrixTransform` rewrites and `spriteEffectPass.Apply()` calls when the exact same `spriteEffect`, pass `0`, viewport dimensions, and bit-equal `transformMatrix` are already active on the `GraphicsDevice` (tracked across `Effect.INTERNAL_applyEffect`, `set_CurrentTechnique`, `Effect.Dispose`, `SpriteBatch.Dispose`, and `VideoPlayer.GL_pushState`/`GL_popState`), while still applying all 6 `GraphicsDevice` state setters and never skipping when a custom pixel-only shader inherits `SpriteVertexShader`/`MatrixTransform` after an effect switch.
  - Guarded `SpriteBatch.DrawPrimitives()` via `IlConflictGuard` to elide repeated single-pass plain `Effect` (`GetType() == typeof(Effect)`, `Passes.Count == 1`) re-applications across consecutive texture runs inside a single deferred/sorted `FlushBatch()` loop (never skipping in `Immediate` mode, multi-pass effects, or `Effect` subclasses).
  - Automatically disables `PrepRenderState`/`DrawPrimitives` effect-apply elision if any external mod has hooked `EffectPass.Apply()` or `Effect.INTERNAL_applyEffect()`.
- **Verification Gate:**
  - Managed Release build (0 warnings, 0 errors) + `dotnet format whitespace --verify-no-changes` + `V21SelfTest` against real `FNA.dll` & `tModLoader.dll` (`V21SelfTest: ALL CHECKS PASSED`, verifying empty `Begin`/`End` skip, `Immediate` preservation, `TileBatch._spriteBatch` preservation, unchanged vs changed matrix/viewport/effect `PrepRenderState` behavior, single-pass vs multi-pass/subclass/`Immediate` `DrawPrimitives` behavior, clean dispose restoration, and `IlConflictGuard` fallback on external hooks) + `:app:assembleDebug` + `.\scripts\checks\check-apk.ps1`.
- **Expected Gain:** **-8% to -14% main-thread CPU (~2.0–3.5 ms/frame)** across all multi-shader boss fights and UI layers.

#### `V2.2` — Native `FNA3D` Persistent Transfer-Buffer Mapping, `DiscardContents` `LOADOP_DONT_CARE` & `MojoShader` Effect Fast-Path
- **Status:** `[x] Done (Session 12)`
- **Proven Hotspot (`20261201-052747`):** Native half of `Effect.INTERNAL_applyEffect()` (`14.3%`), `SpriteBatch.FlushBatch()` / `UpdateVertexBuffer()` (`10.7%`), and `GraphicsDevice.SetRenderTargets()` (`2.9%`, `589 ms` across Luminance/Infernum/CalamityHunt pixelation & metaball render targets).
- **Files Touched:**
  - `external/FNA3D/src/FNA3D_Driver_SDL.c` (`95939b8821da3382581fdf054e09370168a6b425` on `opt/perf`; nested `MojoShader` submodule kept untouched)
  - `scripts/checks/check-native-sources.ps1` (updated pinned `external/FNA3D` SHA)
- **Implementation Scope:**
  - **Keep upload transfer buffer mapped across a copy pass (`SDLGPU_INTERNAL_SetBufferData` / `SDLGPU_INTERNAL_EndCopyPass`):** Lazily maps `renderer->bufferUploadBuffer` once per copy pass into `renderer->bufferUploadMappedPtr` (unmapping before cycling or `SDLGPU_INTERNAL_FlushUploadCommands`, and unmapping once in `SDLGPU_INTERNAL_EndCopyPass` and `SDLGPU_DestroyDevice`), while oversized temporary transfer buffers still map/unmap/release independently without disturbing `bufferUploadMappedPtr`.
  - **Honor `preserveTargetContents == 0` (`DiscardContents`) in `SDLGPU_SetRenderTargets`:** Tracks `renderer->discardColorOnNextPass` (placed below `clearColorValue` to preserve `fna3d-android-vulkan.patch` context cleanly) so `SDLGPU_INTERNAL_BeginRenderPass` emits `SDL_GPU_LOADOP_DONT_CARE` (and allows RT cycling) instead of `SDL_GPU_LOADOP_LOAD` on discardable offscreen targets, resets depth/stencil validity flags on discard, lets `SDLGPU_Clear` override discard with `SDL_GPU_LOADOP_CLEAR`, and clears `discardColorOnNextPass` once the first pass starts so subsequent pass splits on the same target still preserve contents (`LOADOP_LOAD`).
  - **Optimize `SDLGPU_ApplyEffect` & `SDLGPU_INTERNAL_UpdateUniformBuffers`:** Snapshots live non-`OBJECT` parameter bytes of `(current_vert_raw, current_pixl_raw)` per stage (`SDLGPU_INTERNAL_SyncShaderParamSnapshot`, safely bailing out on `is_preshader` shader arrays and invalidating on `BeginPassRestore`/`EndPassRestore`/`AddDisposeEffect`) to skip `MOJOSHADER_effectCommitChanges` and uniform updates completely when consecutive same-effect/technique/pass applies have identical parameter bytes; replaces monolithic `needUniformUpdate` with a per-stage `dirtyUniformStages` bitmask (`0x1` VS, `0x2` PS) so pixel-shader-only custom shaders skip VS uniform work; adds a zero-staging direct compare/push fast-path for single contiguous float/int uniforms (e.g., `SpriteEffect`'s 64-byte `MatrixTransform`) and pointer-swaps `uniformStagingBuffer` with `last*UniformData` on multi-uniform updates to eliminate the trailing full-buffer `SDL_memcpy`.
- **Verification Gate:**
  - Host C self-check (`clang -Wall -Wextra -Werror -O2`, `V22SelfTest: ALL CHECKS PASSED`) + managed Release build (0 warnings, 0 errors) + `check-native-sources.ps1` + `:app:assembleDebug` (0 warnings in `FNA3D_Driver_SDL.c`, `fna3d-android-vulkan.patch` applies cleanly) + `.\scripts\checks\check-apk.ps1`.
- **Expected Gain:** **-4% to -8% main-thread CPU (~1.0–2.0 ms/frame)** + lower Adreno 740 memory bandwidth & heat across all boss fights.

#### `V2.3` — Big.LITTLE Parallel Tuning, Lock-Free Hot Asset Lookups & Off-Screen Draw Culling
- **Status:** `[x] Done (Session 13)`
- **Proven Hotspot (`20261201-052747`):** `ManualResetEventSlim.Wait` (`2.7%`, Cortex-X3 main thread stalling on slow A510 efficiency cores in `FastParallel.For` during `LightMap.BlurPass` & `ExportToMiniMap`), `Monitor.Enter_Slowpath` (`4.9%`, including `AssetRepository.Request` `1.0%` called per-frame by mods during weather/boss draws), and `FullscreenPresentPatch.PresentPrefix` calling `EglSurfaceSize` every Vulkan frame (`0.3%`).
- **Files Touched:**
  - `external/tML-Pocket-Patches/Performance/PerfConfig.cs` (add `BigLittleParallelTuning`, `AssetLookupCache`, `OffscreenVisualDrawCulling` bool toggles, safe-off defaults)
  - `external/tML-Pocket-Patches/Performance/ParallelAndLockPatch.cs` (new)
  - `external/tML-Pocket-Patches/Performance/HotLoopPoolingPatch.cs` (route `OnLightMapBlurPass` through `ParallelAndLockPatch.For`)
  - `external/tML-Pocket-Patches/Performance/PerfPatchManager.cs` (lifecycle wiring for factory hooks, mod-lifecycle hooks, and unload/shutdown invalidation)
  - `external/tML-Pocket-Patches/Rendering/FullscreenPresentPatch.cs` (`57ef64bb2848bd153d3e0a5591ab878924c462d3` on `opt/perf`)
- **Implementation Scope:**
  - **Big.LITTLE `FastParallel.For` & `LightMap.BlurPass` tuning (`BigLittleParallelTuning`):** Hooks `ReLogic.Threading.FastParallel.For` (and routes `HotLoopPoolingPatch.OnLightMapBlurPass` through `ParallelAndLockPatch.For`) to cap worker slices to `<=3` on 6+ core big.LITTLE SoCs (`<=2` on 4–5 cores, inline on calling thread with zero allocations when `range < 96` or `ForceTasksOnCallingThread`), using a race-free pooled `ParallelBatch` of `IThreadPoolWorkItem` slices + `ManualResetEventSlim` with vanilla 10 s deadlock-timeout and exception-propagation parity.
  - **Lock-free read-through cache for already-loaded `AssetRepository.Request<T>` hits (`AssetLookupCache`):** Avoids unsafe CoreCLR `__Canon` shared-generic detours by introducing `CachedAssetRepository : AssetRepository` with standard virtual generic `override Asset<T> Request<T>` backed by a bounded `ConcurrentDictionary<string, IAsset>` fast path (serving already-`AssetState.Loaded` assets without taking `_requestLock` or running `AssetPathHelper.CleanPath`), wired via `IlConflictGuard`-guarded 1-instruction `newobj` factory swaps on `AssetInitializer.CreateAssetServices`, `Mod.PrepareAssets`, and `ModLoader.PrepareAssets`, with race-free invalidation on `SetSources`, `Dispose`, and `ModLoader.Unload`.
  - **Skip EGL surface probing under Vulkan `SDL_GPU` (`FullscreenPresentPatch.cs`):** Caches `SDL_GetCurrentVideoDriver() == "Android"` and locks `SurfaceBackend.SdlGpu` after confirming no EGL surface on `PresentPrefix` (re-checking on `ResetPrefix` / device or window handle changes), skipping per-frame `EglSurfaceSize.TryGetCurrentSurfaceSize` P/Invokes and throttling Vulkan `bridge.TryGetDisplaySize` JNI polling & unchanged `SDL_GL_GetDrawableSize` calls to `500 ms` intervals while preserving per-frame EGL queries under OpenGL ES 3.
  - **Safe draw-only off-screen visual culling (`OffscreenVisualDrawCulling`):** Strictly draw-only (never touches AI, collision, hitboxes, or `active` state), `IlConflictGuard`-guarded `±400 px` padded viewport culling for `Main.DrawProj` (never shrinking below vanilla `DrawScreenCheckFluff` for boss lasers/beams `>480`, `TrailCacheLength > 0`, `oldPos` trails, `scale >= 2`, `width/height >= 96`, `minion`/`sentry`/`bobber`, owner `heldProj`, or grapple/yoyo/flail/prism `aiStyle`s), `Main.DrawDust` (fixing vanilla's `±1000/±1050` overwrite while preserving `±1050 px` for special trail dusts `130–134`, `219–223`, `226`, `278`), plus conditional `Main.DrawGore`/`DrawGoreBehind` and `ParticleRenderer.Draw` when `OffscreenGoreCulling`/`OffscreenDustCulling` are not already active.
- **Verification Gate:**
  - Managed Release build (0 warnings, 0 errors) + `dotnet format whitespace --verify-no-changes` (0 issues across all 5 files) + `V23SelfTest` against real `tModLoader.dll`/`ReLogic.dll`/`FNA.dll` (`V23SelfTest: ALL CHECKS PASSED`, verifying `PerfConfig` safe-off defaults, `BigLittleParallelTuning` sizing/range/re-entrancy/exception/`LightMap.Blur` parity, `AssetLookupCache` multi-type `__Canon`-safe dispatch + lock-free hit proof while `_requestLock` is held + `ModLoader.Unload`/`Dispose` invalidation, `OffscreenVisualDrawCulling` boss-laser/trail/held protection + `IlConflictGuard` conflict skip, and `FullscreenPresentPatch` Vulkan EGL-skip & EGL-preservation) + `:app:assembleDebug` + `.\scripts\checks\check-apk.ps1`.
- **Expected Gain:** **-3% to -6% main-thread CPU (~0.8–1.5 ms/frame)** + eliminates random big.LITTLE micro-stutters across all bosses and biomes.

#### `V2.4` — Release-Ready Daily-Driver Packaging & Persistent `mobile-perf` Preset
- **Status:** `[x] Done (Session 14)`
- **Proven Hotspot:** Profiling builds run with `isDebuggable=true`, `isJniDebuggable=true`, and `DOTNET_EnableDiagnostics=1` / EventPipe overhead (~3–6% CPU/GC tax across every fight), and `mobile-perf` previously required manual `userdata/PerfConfig.json` edits or debug-only `cache/dotnet-perf.env` overrides to activate optimizations.
- **Files Touched:**
  - `android/app/src/main/java/app/com/tmlpocket/feature/patches/PatchRepository.kt` (updated `mobile-perf` builtin to `0.2.0` with daily-driver preset description; works identically in Release builds without `cache/dotnet-perf.env`)
  - `android/app/build.gradle.kts` (added non-debuggable `perfRelease` build type inheriting `release` with `isDebuggable = false`, `isJniDebuggable = false`, and `localReleaseSigning ?: signingConfigs.getByName("debug")` so local machines without a release keystore build an immediately installable daily-driver APK)
  - `external/tML-Pocket-Patches/Performance/PerfConfig.cs` & `Performance/PerfPatchManager.cs` (`7af6d5a7ac6a6bf1f4b7b15a375aa92065d79a9b` on `opt/perf`)
  - `scripts/build/build-perf-apk.ps1` (new — RAM-safe one-command builder for `debug`, `perfRelease`, and `release` APKs with JDK 21/`ANDROID_HOME` auto-discovery, `--max-workers=2`, `-j 4`, `-m:4`, automatic `check-apk.ps1`, and `-Install`)
- **Implementation Scope:**
  - Added `PerfConfig.CreateRecommendedPreset()` (enabling all 13 verified Phase 2/V2 optimizations with `MaxActiveDustBudget = 2000`, `LightingUpdateBudget = 1`, `RustKernelsEnabled = false`) and `LoadOrCreate(configPath, useRecommendedPreset)` with optional `"Preset": "recommended"` baseline support while never overwriting any existing user-edited `userdata/PerfConfig.json` (and preserving `CreateDefault()` safe-off behavior on malformed JSON or disabled suite).
  - Updated `PerfPatchManager` so disabled launches never pre-write an all-off `PerfConfig.json`, while enabling `mobile-perf` in the launcher UI cleanly materializes and activates the verified daily-driver preset on first run and preserves existing user edits on every subsequent run.
  - Added `perfRelease` buildType in `android/app/build.gradle.kts` and `scripts/build/build-perf-apk.ps1` (wrapping managed Release build `-m:4`, Gradle `--max-workers=2`, `CMAKE_BUILD_PARALLEL_LEVEL=4`, automatic `check-apk.ps1`, and optional `-Install`, never committing credentials or signing keys).
- **Verification Gate:**
  - Managed Release build (0 warnings, 0 errors) + `dotnet format whitespace --verify-no-changes` (0 issues) + PowerShell syntax check + `V24SelfTest` (`V24SelfTest: ALL CHECKS PASSED`) + `.\scripts\build\build-perf-apk.ps1` (`debug` 39.96 MB, `perfRelease` 36.91 MB, `release` 36.90 MB) + `aapt2`/`apksigner` confirming `perfRelease` is non-debuggable and signed + `.\scripts\checks\check-apk.ps1` (PASS on all three).
  - **Checkpoint #4 On-Device Verified (Honor Magic5 Pro `PGT-AN10`, Vulkan, Honor Game Space + Performance Mode):** Infernum DoG **locked 60 FPS** (up from `40.2 FPS`); 20-mod Infernum DoG + WotG + WoTM **`50 FPS`** (up from `33.8 FPS`) and **`~55 FPS`** with `b1nt1n/tOptimization`. Also added `android:isGame="true"` + `@xml/game_mode_config` (`supportsPerformanceGameMode="true"`, `supportsBatteryGameMode="true"`, `allowGameDownscaling="false"`, `allowGameFpsOverride="false"`).

#### `V3` — Mod-Compat Fast Paths, Engine Hot-Loop Caching & Launcher/Controls Zero-Alloc Cleanup
- **Status:** `[x] Done & On-Device Verified`
- **Proven Hotspot (`20261201-162248`):** Remaining ~10–13% main-thread CPU + 10+ idle GPU render passes/frame + 1 mid-frame Vulkan flush/frame on 20-mod Infernum DoG + WotG (`NoxusBoss`) + WoTM.
- **Files Touched:**
  - `external/tML-Pocket-Patches` (`9dcb8c5` → `34e16a4` → `bb9d9a1`): `Performance/ModCompatPerfPatch.cs`, `ModCompatPerfPatch.RenderTargets.cs`, `ModCompatPerfPatch.Systems.cs`, `EngineFastPathPatch.cs`, `AdpfPatch.cs`, `PerfPatchManager.cs`.
  - Launcher & controls: `managed/MobileLauncher.Bootstrap/Compatibility/ImportedGameCompatibility.cs`, `managed/MobileLauncher.Controls/{Controls/MobileJoystickLayout.cs, Input/MobileJoystickPlayer.cs, UI/Common/MobileExternalUiHitTesting.cs, UI/Common/MobileInterfaceLayoutProfile.cs, UI/Hud/MobileCalamityUiSystem.cs}`.
- **Implementation Scope:**
  - **Engine & ADPF (`EngineFastPathPatch.cs`, `AdpfPatch.cs`):** O(1) generation-stamped `NPC.FindFirstNPC`/`NPC.AnyNPCs` cache, `LegacyAudioSystem.UpdateCommonTrackTowardStopping` idle modded track skip, and 4-frame / >14 ms spike ADPF JNI reporting cadence.
  - **Launcher & Controls:** Direct typed `PlayerInput.MouseInput` hook, `MobileInterfaceLayoutProfile` cached region lookup, `MobileCalamityUiSystem` cached member delegates, `MobileJoystickLayout` cached layout key, `MobileJoystickPlayer` cached key bindings, and `MobileExternalUiHitTesting` cached `Type -> bool` lookup.
  - **Mod-Compat Fast Paths (`ModCompatPerfPatch*.cs`, all under `PerfConfig.ModCompatPerf`):** Empty pixelation RT skip (Luminance 4 RTs + CalamityMod 9 RTs), single-batch `DoGSky.DrawRiftToRenderTarget`, `CalamityGlobalNPC.ResetEffects` once-per-tick static boss reset guard, `CalamityGlobalNPC.PreDraw`/`PreAI` pooled debuff list & singleplayer `dashImmunityTime` fast path, `CalamityMod.ModLavaStyleSystem.UpdateRT` unchanged-input skip (4 RTs), `CalamityMod.WorldMiscUpdateSystem.HandleTileGrowth` boss-fight throttle, `CalamityHunt.TileEdgeHighlight.CombineTileTargets` idle RT skip, `Daybreak.ItemPreRenderer.PopulateTargets` visibility-gated refresh, `InfernumModeMusic.ExoMechMusicHandler` cached reflection, `InfernumMode.TileLightingSystem`/`TipsManager` guards, and `NoxusBoss` `GenesisGrassTargetManager` (8x MSAA mid-frame Vulkan flush skip) + `TileTargetManagers` reader-gated skips.
- **On-Device Verification (Honor Magic5 Pro `PGT-AN10`, Vulkan, `app-arm64-v8a-perfRelease.apk`):**
  - 20-mod Infernum DoG + WotG (`NoxusBoss`) + WoTM: `55 FPS` → `58 FPS` (Batch 1) → **60 FPS (`45–51 FPS` lows)**!

#### `V4`–`V6` — Async Audio Decode, Inline Prime-Core Lighting, Launcher Zero-Alloc Pooling & Single-Frame Spike Elimination
- **Status:** `[x] Done & On-Device Verified`
- **Proven Hotspots (`20261202-013309`):** `UpdateAudio` (~1,020 ms → 225 ms), `SceneMetrics` (~620 ms → 75 ms), `ManualResetEventSlim.Wait` big.LITTLE worker stalls on `<512`-tile lighting (~205 ms / 18 ms tail spikes), `WorldGen.TrySpawningTownNPC → CheckRoom` (`61.2 ms` freeze), `WorldGen.UpdateWorld_Inner` (`19.4 ms` bursts), `LiquidRenderer` dry-viewport passes (~315 ms), `CalamityGlobalNPC.PreDraw` worm body segments (~340 ms), `NoxusBoss.RiftEclipseIce` SyncProxy overhead (~218 ms), `HighFPSSupport.InterpolationHooks` when Motion Interpolation is OFF (~227 ms), and per-frame launcher `SetDisplayMode` reflection / HUD 5-pass border text / `MobileTouchInput` lock contention.
- **Files Touched:**
  - `external/tML-Pocket-Patches` (`cfbea43`): `Performance/AsyncAudioDecodePatch.cs`, `EngineFastPathPatch.cs`, `EngineFastPathPatch.V4.cs`, `ModCompatPerfPatch.cs`, `ModCompatPerfPatch.RenderTargets.V4.cs`, `ModCompatPerfPatch.Systems.cs`, `ModCompatPerfPatch.Tiles.cs`, `ModCompatPerfPatch.V5.cs`, `ParallelAndLockPatch.cs`, `PerfPatchManager.cs`.
  - Launcher & controls: `managed/MobileLauncher.Bootstrap/Compatibility/ImportedGameCompatibility.cs`, `managed/MobileLauncher.Controls/{Input/MobileTouchInput.cs, Input/MobileKeyboardBindings.cs, UI/Hud/MobilePerformanceHud.cs, UI/Hud/MobileResourceLayoutSystem.cs}`.
- **Implementation Scope:**
  - **V4 (`AsyncAudioDecodePatch`, `EngineFastPathPatch.V4`, `ModCompatPerfPatch.RenderTargets.V4`, `ModCompatPerfPatch.Tiles`):** Background OGG/music decode offloading, `SceneMetrics`/`AdjTiles`/`UpdateAudio` fast paths, idle mod render-target & tile-update skips.
  - **V5 (`ParallelAndLockPatch`, `EngineFastPathPatch`, `ModCompatPerfPatch`, `ModCompatPerfPatch.V5`, launcher/controls):** Raised `MinItemsPerWorker = 256` so `<512`-tile per-frame lighting runs 100% inline on the prime Cortex-X3 core (eliminating A510 scheduling stragglers and wake stalls); `Cloud.UpdateClouds` zero-alloc swap `ILHook`; dynamic `NoxusBoss.RiftEclipseIce` detour suspend; `HighFPSSupport` `MotionInterpolation` guard; `DoGSky`/`Solyn`/`Catalyst` empty `SpriteBatch` flush skips; strongly-typed `SetDisplayMode` hook with lazy cached bounds & non-redundant `SetFullscreen`; 2-pass drop-shadow `MobilePerformanceHud` with cached width; lock-free fast-path pooled `MobileTouchInput` (identical touch behavior); zero-LINQ pooled `MobileKeyboardBindings`; per-tick `MobileResourceLayoutSystem.Toolbar` cache.
  - **V6 (`EngineFastPathPatch.V4`, `ModCompatPerfPatch.Systems`, `ModCompatPerfPatch.V5`):** Singleplayer boss-fight defer on `WorldGen.TrySpawningTownNPC` and `0.25x` `WorldGen.GetWorldUpdateRate` (preserving wiring/TileEntities/liquids at 100% speed); `LiquidRenderer` dry-viewport skip with clean wet→dry clear; staggered periodic throttles across odd ticks; `CalamityGlobalNPC.PreDraw` off-screen & zero-buff worm body fast-skip.
- **On-Device Verification (Honor Magic5 Pro `PGT-AN10`, Vulkan, 21 mods, Performance Mode, Infernum DoG):**
  - **Direct A/B vs. Official Upstream Vanilla (`v0.1.15.1`):** **<40 FPS avg / 15–25 FPS lows** (vanilla) → **Stable 60 FPS / 40+ stable lows up to 52** (`V6`, `app-arm64-v8a-perfRelease.apk` `36.97 MB`, `check-apk.ps1` PASS; `V5` reached `48–54` lows).

---

## 4. Zero-Code Device-Side Tweaks (Snapdragon 8 Gen 2 / MagicOS)

Apply these directly on the phone right away for immediate gains with zero APK edits:
1. **MagicOS Background & Battery Exemption:** Settings → Battery → App launch → `tML Pocket Launcher` → **Manage manually** (enable *Auto-launch*, *Secondary launch*, *Run in background*) and set **Battery optimization** to **Not allowed**. Prevents MagicOS from killing the split `:game` process or a local multiplayer host when switching apps.
2. **Disable Virtual RAM Expansion (RAM Turbo / Swap):** If toggleable in system settings, turn it off so CoreCLR GC heap walks never stall on UFS flash page-ins.
3. **Thermal Headroom Control:** Avoid standard charging during heavy modded play; use bypass charging (if supported) or a clip-on cooler to keep battery temperature under ~40–42 °C so Cortex-X3 and Adreno 740 hold sustained clocks.
4. **In-Launcher Settings (Available Today):** Test `75%` render resolution (or `fixed1080p`) + **Vulkan** renderer in Launcher Settings once `P1.1`/`P1.2` land (on current baseline, compare Vulkan vs OpenGL ES 3 in your target modpack).
