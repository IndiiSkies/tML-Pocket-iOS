# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 12 — `V2.2` Complete)
> **Next Ticket ID:** `V2.3`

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
  - `external/tML-Pocket-Patches`: `86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd`, local `main` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`95939b8821da3382581fdf054e09370168a6b425`; awaiting user push confirmation).
  - `external/FNA3D/MojoShader` → **no fork needed** (`V2.2` effect parameter snapshot & dirty-stage fast-path lives cleanly inside `FNA3D_Driver_SDL.c`).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 12 (`V2.2`)

### Target Hotspot (Checkpoint #3 Infernum DoG Profile, `20261201-052747`)
- Native half of `Effect.INTERNAL_applyEffect()` (`14.3%`), `SpriteBatch.FlushBatch()` / `UpdateVertexBuffer()` (`10.7%`), and `GraphicsDevice.SetRenderTargets()` (`2.9%`, `589 ms` across Luminance/Infernum/CalamityHunt pixelation & metaball render targets).

### Code Changes (`external/FNA3D` @ `95939b8821da3382581fdf054e09370168a6b425` + `scripts/checks/check-native-sources.ps1`)
1. **Persistent Transfer-Buffer Mapping Across Copy Pass (`external/FNA3D/src/FNA3D_Driver_SDL.c`):**
   - Added `bufferUploadMappedPtr` and `SDLGPU_INTERNAL_UnmapBufferUploadBuffer()`.
   - `SDLGPU_INTERNAL_SetBufferData` now maps `renderer->bufferUploadBuffer` lazily once per copy pass (re-mapping only on cycle or `SDLGPU_INTERNAL_FlushUploadCommands`, with `NULL`-map guards) and unmaps once in `SDLGPU_INTERNAL_EndCopyPass` (and defensively in `SDLGPU_DestroyDevice`). Oversized temporary transfer buffers continue to map/unmap/release independently without disturbing `bufferUploadMappedPtr`.
   - Verified compatibility with upstream `android/native/cmake/fna3d-android-vulkan.patch` lazy `BeginCopyPass` / `FlushUploadCommands` flow.
2. **Honor `preserveTargetContents == 0` (`DiscardContents`) (`external/FNA3D/src/FNA3D_Driver_SDL.c`):**
   - Added `discardColorOnNextPass` (placed after `clearColorValue` so `fna3d-android-vulkan.patch` applies cleanly with zero patch edits).
   - `SDLGPU_SetRenderTargets` now honors `preserveTargetContents == 0`: marks `discardColorOnNextPass = 1` and invalidates depth/stencil valid flags (`hasValidDepthContents`, `hasValidStencilContents`, pending clears) so `SDLGPU_INTERNAL_BeginRenderPass` emits `SDL_GPU_LOADOP_DONT_CARE` (and enables RT cycling) instead of `SDL_GPU_LOADOP_LOAD`.
   - `SDLGPU_Clear` overrides discard with `SDL_GPU_LOADOP_CLEAR`; `SDLGPU_INTERNAL_BeginRenderPass` clears `discardColorOnNextPass = 0` so mid-frame pass splits on the same target preserve drawn contents (`SDL_GPU_LOADOP_LOAD`).
3. **`SDLGPU_ApplyEffect` Parameter Snapshot & `SDLGPU_INTERNAL_UpdateUniformBuffers` Fast-Path (`external/FNA3D/src/FNA3D_Driver_SDL.c`):**
   - Replaced monolithic `needUniformUpdate` with per-stage `dirtyUniformStages` bitmask (`0x1` VS, `0x2` PS) so pixel-shader-only custom shaders do not force vertex uniform re-packing/comparison.
   - Added `SDLGPU_INTERNAL_SyncShaderParamSnapshot()` / `SDLGPU_INTERNAL_CaptureEffectParamSnapshot()` to snapshot non-`OBJECT` parameter bytes of `(current_vert_raw, current_pixl_raw)` per stage: consecutive same-effect/technique/pass applies with identical parameter bytes skip `MOJOSHADER_effectCommitChanges` and uniform updates completely; single-stage parameter edits dirty only that stage. Safely bails out on `is_preshader` shader arrays and invalidates on `BeginPassRestore`, `EndPassRestore`, and `AddDisposeEffect`.
   - Added `SDLGPU_INTERNAL_PushStageUniforms()` with a zero-staging direct `memcmp`/push fast-path for single contiguous float/int uniforms (e.g., `SpriteEffect` 64-byte `MatrixTransform`), pointer-swapping `uniformStagingBuffer` with `last*UniformData` on multi-uniform updates to eliminate the trailing full-buffer `SDL_memcpy`, and reusing `renderer->currentVertexShader`/`currentFragmentShader` without re-querying MojoShader.
4. **Native Source Pin (`scripts/checks/check-native-sources.ps1`):**
   - Updated pinned `external/FNA3D` SHA to `95939b8821da3382581fdf054e09370168a6b425`.

---

## 3. Verification Status

- **Host C Self-Check (`clang -Wall -Wextra -Werror -O2` on `v22_self_check.c`):** PASS (`V22SelfTest: ALL CHECKS PASSED`) — verified persistent transfer-buffer map/cycle/flush/oversized-temp/idempotent-unmap invariants, `DiscardContents` `LOADOP_DONT_CARE` vs `LOADOP_CLEAR` vs mid-frame `LOADOP_LOAD` & depth/stencil reset, and `ApplyEffect` param snapshot / per-stage `dirtyUniformStages` / single-uniform direct push / `is_preshader` fallback.
- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (6 projects, 0 warnings, 0 errors).
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 31s`; `fna3d-android-vulkan.patch` applied cleanly; 0 warnings in `FNA3D_Driver_SDL.c`).
- **`.\scripts\checks\check-native-sources.ps1`:** PASS (`external/FNA3D` verified at `95939b8821da3382581fdf054e09370168a6b425`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all required `.so`/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **On-Device Benchmark Delta:** Not yet re-captured on device in Session 12 (Checkpoint #3 baseline `20261201-052747` remains the reference for Phase V2; native `V2.2` optimizations are always active under `SDL_GPU` Vulkan).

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

- **Roadmap Status:** Phases 0–2 (`P0.1`–`P2.3`), `V2.1`, and `V2.2` are complete (Phase 3 skipped per >15% gate). Remaining Phase V2 tickets: `V2.3`, `V2.4`.
- **Exact Next Ticket:** `V2.3` — *Big.LITTLE Parallel Tuning, Lock-Free Hot Asset Lookups & Off-Screen Draw Culling* (see `docs/PERF_PLAN.md`; all managed toggles in `external/tML-Pocket-Patches/Performance/` must default safe-off and obey `ModContent.Load` / `ModLoader.Unload` + `IlConflictGuard`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd`), and `external/FNA3D` (`opt/perf` at `95939b8821da3382581fdf054e09370168a6b425`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `V2.3`**.
