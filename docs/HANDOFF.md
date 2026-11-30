# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 4 — `P1.1` Complete)
> **Next Ticket ID:** `P1.2`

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
  - `external/FNA3D`: `796567831d905c8b496497258e2e6f378bdf36e1` (`Khuraie/FNA3D.git`, branch `opt/perf`, forked from `RotatingArtDev/FNA3D.git` at `d8f5025adc24e0afdd2c747e2c93b7b03f34616d`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `6a99b62e69f38cd51406b1195d96d713b99d7329` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, forked from `FireworkSky/tML-Pocket-Patches.git` at `1264be068f0eec431636baedaa70a23ea6dc2154`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`6a99b62e69f38cd51406b1195d96d713b99d7329`, local commits awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`796567831d905c8b496497258e2e6f378bdf36e1`, local commit awaiting user push confirmation).
  - `external/SDL` → **no fork needed yet**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies patches from `android/native/cmake/` (keep `P1.2` `VkPipelineCache` as a patch in `android/native/cmake/sdl-vulkan-pipeline-cache.patch`).
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 4 (`P1.1`)

1. **Forked `external/FNA3D` & Audited Vulkan Device Creation (`SDL_gpu_vulkan.c`, `sdl-vulkan-optional-features.patch`, `SDLGPU_INTERNAL_FillProperties`):**
   - Forked `RotatingArtDev/FNA3D` to `Khuraie/FNA3D`, repointed `.gitmodules`, created local branch `opt/perf`, and updated the pinned SHA in `scripts/checks/check-native-sources.ps1`.
   - Verified `SDL_gpu_vulkan.c` with `sdl-vulkan-optional-features.patch` requires only `VK_KHR_swapchain`, `VK_KHR_maintenance1`, `independentBlend`, `imageCubeArray`, and `samplerAnisotropy` while gating `depthClamp`, `shaderClipDistance`, and `drawIndirectFirstInstance` to `false` via `SDLGPU_INTERNAL_FillProperties` and querying `fillModeNonSolid` / `multiDrawIndirect` optionally. No additional patch changes were needed for Adreno/Mali/Xclipse Vulkan 1.1–1.3 drivers.
2. **State-Bind Coalescing & Pipeline/Dynamic-State Fixes (`external/FNA3D/src/FNA3D_Driver_SDL.c`):**
   - Fixed `SDLGPU_INTERNAL_BindDeferredState` never clearing `needVertexSamplerBind`, `needFragmentSamplerBind`, or `needVertexBufferBind` after binding, and removed unconditional dirtying in `SDLGPU_VerifySampler`, `SDLGPU_VerifyVertexSampler`, and `SDLGPU_ApplyVertexBufferBindings`.
   - Fixed `SDLGPU_SetBlendFactor` comparing `uint8_t` (`0..255`) against `float` (`0..1`), which previously invalidated `needNewGraphicsPipeline` on every `SetBlendState` call; decoupled dynamic states (`blendFactor` and `stencilReference`) from pipeline invalidation and pipeline hashing, aligned `EndRenderPass` `currentBlendConstants` reset to SDL_GPU's `(1,1,1,1)` default, added the missing `sampleCount` equality check in `GraphicsPipelineHashTable_Fetch`, and replaced per-lookup `SDL_malloc`/`SDL_free` in `SDLGPU_INTERNAL_FetchGraphicsPipeline` with stack arrays.
   - Decoupled uniform uploads (`needUniformUpdate`) from `SDLGPU_INTERNAL_BindGraphicsPipeline` and `SDLGPU_ApplyEffect` (plus `BeginPassRestore`/`EndPassRestore`), stopping redundant pipeline lookups and vertex/index/sampler rebinds when `pipeline == currentGraphicsPipeline` or shaders are unchanged.
   - Added per-command-buffer vertex/fragment uniform packing & byte-equality caching (`SDLGPU_INTERNAL_UpdateUniformBuffers`, zero-padding `MOJOSHADER_UNIFORM_BOOL` slots for deterministic `memcmp`) to skip identical `SDL_PushGPU*UniformData` pushes without modifying the nested `MojoShader` submodule.
   - Tracked `indexElementSize` alongside `indexBufferBinding.buffer` and `boundVertexBufferCount` / `bound*SamplerSlots` per render pass so SDL_GPU's debug-mode `CheckGraphicsBindings` contract and multi-slot shader transitions stay valid.
3. **Dynamic Buffer Cycling & Partial `SETDATAOPTIONS_NONE` Safety (`external/FNA3D/src/FNA3D_Driver_SDL.c`):**
   - Added `renderSubmitGeneration` / `SDLGPU_BufferHandle.lastDrawGeneration` tracking: partial `FNA3D_SETDATAOPTIONS_NONE` updates (`dataLen < size`) flush commands only when the target buffer was already drawn in the current `renderCommandBuffer` (preventing `uploadCommandBuffer`-before-`renderCommandBuffer` corruption while preserving untouched bytes), with zero flush on `DISCARD`, `NOOVERWRITE`, full-buffer `NONE` (`offset == 0 && dataLen == size`), or undrawn buffers.
   - Added lock-free `pendingBufferCycleRebind` / `pendingTextureCycleRebind` atomics so cycled `SDL_GPUBuffer` / `SDL_GPUTexture` handles always rebind their new active Vulkan handle on the next draw; guarded zero-length buffer uploads and cleared cached sampler/buffer slots on texture/buffer disposal.
4. **Custom `Effect` Sparse Sampler & Dummy-Type Hardening (`external/FNA3D/src/FNA3D_Driver_SDL.c`):**
   - Fixed `SDLGPU_VerifySampler` / `SDLGPU_VerifyVertexSampler` indexing `pd->samplers[index]` directly instead of matching `pd->samplers[i].index == index`, and added `SDLGPU_INTERNAL_SyncDummySamplerTypes` so unbound slots match 2D/3D/Cube sampler types when switching to custom modded `Effect` shaders.

---

## 3. Verification & Benchmark Status

- **Native Source Pin Check (`.\scripts\checks\check-native-sources.ps1`):** PASS (`external/FNA3D` verified at `796567831d905c8b496497258e2e6f378bdf36e1`).
- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (6 projects, 0 warnings, 0 errors).
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 31s`; 0 warnings in `FNA3D_Driver_SDL.c`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all native libs/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **Host C Self-Check (`test_p11_sdlgpu.c` compiled with `clang -Wall -Wextra -Werror`):** PASS (sparse sampler lookup, `BOOL`-padded uniform packing determinism, blend-factor float equality, buffer cycle/flush decision logic).
- **On-Device Vulkan Smoke Test (`PGT-AN10`, API 36):** Not yet executed (device attached, left untouched pending user confirmation to install/test the debug APK).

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

- **Exact Next Ticket:** `P1.2` — *Mobile Tile-GPU Render-Pass Efficiency & Persistent On-Disk Vulkan Pipeline Cache* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local commits exist on `opt/perf` in `c:\MTPort`, `external/tML-Pocket-Patches` (`6a99b62e69f38cd51406b1195d96d713b99d7329`), and `external/FNA3D` (`796567831d905c8b496497258e2e6f378bdf36e1`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P1.2`**.
