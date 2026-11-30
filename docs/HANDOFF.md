# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 5 — `P1.2` Complete)
> **Next Ticket ID:** `P1.3`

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
  - `external/tML-Pocket-Patches`: `6a99b62e69f38cd51406b1195d96d713b99d7329` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, forked from `FireworkSky/tML-Pocket-Patches.git` at `1264be068f0eec431636baedaa70a23ea6dc2154`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`6a99b62e69f38cd51406b1195d96d713b99d7329`, local commits awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`, local commits awaiting user push confirmation).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies `sdl-vulkan-optional-features.patch` + `sdl-vulkan-pipeline-cache.patch` via `ApplyPatchIdempotent.cmake`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 5 (`P1.2`)

1. **Mobile Tile-GPU Render-Pass Efficiency (`external/FNA3D/src/FNA3D_Driver_SDL.c`, commit `5719899`):**
   - **Lazy depth/stencil attachment binding:** `SDLGPU_INTERNAL_BeginRenderPass` now takes `attachDepthStencil` and omits `depthStencilAttachmentInfo` (passing `NULL`) for 2D passes where `DepthStencilState` has both `depthBufferEnable == 0` and `stencilEnable == 0` (`SDLGPU_INTERNAL_DepthStencilStateActive`). This eliminates depth/stencil GMEM tile allocation, DRAM `LOAD_OP_LOAD`, DRAM `STORE_OP_STORE`, and depth image barriers across 2D `SpriteBatch` passes.
   - **Per-texture deferred depth/stencil clears & first-use `DONT_CARE`:** Moved depth/stencil clear tracking (`pendingDepthClear`, `pendingStencilClear`, `pendingClearDepth`, `pendingClearStencil`, `hasValidDepthContents`, `hasValidStencilContents`) onto `SDLGPU_TextureHandle`. Calling `Clear(TARGET | DEPTH | STENCIL)` on a 2D pass executes only the color clear and defers depth/stencil clears until a draw actually enables depth or stencil (preserving deferred clears even across `SetRenderTargets` switches). Fresh uncleared depth/stencil buffers use `SDL_GPU_LOADOP_DONT_CARE`, and stencil-less formats (`D16_UNORM`, etc.) use `DONT_CARE` for stencil load/store ops.
   - **Pipeline compatibility & mid-pass depth activation:** Tracked `activePassHasDepthStencil` in `SDLGPU_Renderer` and fed it into `GraphicsPipelineHash.hasDepthStencilAttachment` in `SDLGPU_INTERNAL_FetchGraphicsPipeline`. Switching from `DepthStencilState.None` to active depth/stencil splits the pass cleanly to attach depth/stencil; switching from active depth/stencil back to `None` stays in the current pass to avoid an extra color tile store/load.
   - **No-op `SetRenderTargets` & `Clear` coalescing:** `SDLGPU_SetRenderTargets` now compares full target/resolve/cube-face/sample-count/depth-stencil state and returns early when unchanged instead of forcing a render-pass split. `SDLGPU_INTERNAL_PrepareRenderPassClear` masks out depth/stencil clears when no depth/stencil attachment (or stencil aspect) is bound, and clears stale `nextRenderPass*` pointers in `SDLGPU_INTERNAL_FreeTextureHandle`.
2. **Persistent On-Disk `VkPipelineCache` (`android/native/cmake/sdl-vulkan-pipeline-cache.patch`, `ApplyPatchIdempotent.cmake`, `CMakeLists.txt`, `GameRuntime.kt`):**
   - Added a 48-byte versioned cache header (`VKPC` magic, format version, `vendorID`, `deviceID`, `driverVersion`, `apiVersion`, 16-byte `pipelineCacheUUID`, payload size, and `SDL_crc32` checksum) in `SDL_gpu_vulkan.c` with automatic fallback to an empty `VkPipelineCache` if incompatible, corrupt, or rejected by the driver.
   - Wired `renderer->pipelineCache` into both `vkCreateGraphicsPipelines` and `vkCreateComputePipelines`.
   - Added safe non-blocking background persistence (`SDL_CreateThread` triggered on present submits after a 3s warm-up quiet window or every 32 new pipelines / 15s, skipping UFS writes when size+CRC32 are unchanged, with atomic `.tmp` write + `SDL_RenamePath` and 60s error backoff), plus synchronous flush on `SDL_EVENT_WILL_ENTER_BACKGROUND` / `SDL_EVENT_DID_ENTER_BACKGROUND` / `SDL_EVENT_TERMINATING` via `SDL_AddEventWatch` and final thread join + flush in `VULKAN_DestroyDevice`.
   - Added `android/native/cmake/ApplyPatchIdempotent.cmake` so `FetchContent` applies both SDL3 patches cleanly on both clean and incremental builds.
   - Wired `TML_VULKAN_PIPELINE_CACHE=${cacheDir}/vk_pipeline_cache.bin` in `GameRuntime.kt` (disableable for A/B profiling via `TML_PERF_VULKAN_PIPELINE_CACHE=0`).
   - Updated pinned `external/FNA3D` SHA in `scripts/checks/check-native-sources.ps1`.

---

## 3. Verification & Benchmark Status

- **Native Source Pin Check (`.\scripts\checks\check-native-sources.ps1`):** PASS (`external/FNA3D` verified at `5719899abbac87b955b67aee6fe118ffa1ec9a9e`).
- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (6 projects, 0 warnings, 0 errors).
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 44s`; verified both SDL3 patches applied cleanly via `ApplyPatchIdempotent.cmake`, 0 warnings in our FNA3D/SDL3 changes, and `libSDL3.so` contains compiled `TML_VULKAN_PIPELINE_CACHE` / save paths).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all native libs/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **Host C Self-Check (`test_p12_vulkan_opt.c` compiled with `clang -std=c11 -Wall -Wextra -Werror`):** PASS (all 8 test scenarios covering 2D depth-elision, no-op `SetRenderTargets`, deferred depth/stencil clears across target switches, `DONT_CARE`/`LOAD`/`CLEAR` transitions, D16 stencil-less ops, and `VKPC` header/CRC32/UUID/driver-version validation).
- **On-Device Vulkan Cache & Tile-GPU Capture (`PGT-AN10`, API 36):** Not yet executed (left untouched pending user confirmation to install/test the debug APK and verify `vk_pipeline_cache.bin` reload + Perfetto GPU frame time).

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

- **Exact Next Ticket:** `P1.3` — *Android ADPF (`APerformanceHint` + Thermal Headroom) & `GameManager.setGameState`* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local commits exist on `opt/perf` in `c:\MTPort`, `external/tML-Pocket-Patches` (`6a99b62e69f38cd51406b1195d96d713b99d7329`), and `external/FNA3D` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P1.3`**.
