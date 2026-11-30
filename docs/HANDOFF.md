# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 13 — `V2.3` Complete)
> **Next Ticket ID:** `V2.4`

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
  - `external/tML-Pocket-Patches`: `57ef64bb2848bd153d3e0a5591ab878924c462d3` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`57ef64bb2848bd153d3e0a5591ab878924c462d3`, local `main` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`95939b8821da3382581fdf054e09370168a6b425`; awaiting user push confirmation).
  - `external/FNA3D/MojoShader` → **no fork needed**.
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 13 (`V2.3`)

### Target Hotspot (Checkpoint #3 Infernum DoG Profile, `20261201-052747`)
- `ManualResetEventSlim.Wait` (`2.7%`, Cortex-X3 main thread stalling on slow A510 efficiency cores in `FastParallel.For` during `LightMap.BlurPass` & `ExportToMiniMap`), `Monitor.Enter_Slowpath` (`4.9%`, including per-frame `AssetRepository.Request` `1.0%`), and `FullscreenPresentPatch.PresentPrefix` probing `EglSurfaceSize` + JNI `getDisplaySize` on every Vulkan frame (`0.3%`).

### Code Changes (`external/tML-Pocket-Patches` @ `57ef64bb2848bd153d3e0a5591ab878924c462d3`)
1. **`PerfConfig.cs`:**
   - Added safe-off boolean toggles `BigLittleParallelTuning`, `AssetLookupCache`, and `OffscreenVisualDrawCulling` (parsed in `LoadOrCreate` and reported in `ToSummary()`).
2. **Big.LITTLE Parallel Tuning (`Performance/ParallelAndLockPatch.cs`, `Performance/HotLoopPoolingPatch.cs`):**
   - Hooks `ReLogic.Threading.FastParallel.For` (and routes `HotLoopPoolingPatch.OnLightMapBlurPass` through `ParallelAndLockPatch.For`) to cap worker slices to `<=3` on 6+ core big.LITTLE SoCs (`<=2` on 4–5 cores, zero-allocation inline execution on calling thread when `range < 96` or `ForceTasksOnCallingThread`).
   - Uses a race-free pooled `ParallelBatch` (`IThreadPoolWorkItem` slices + `ManualResetEventSlim` with explicit `_done` publish after `Set()`) preserving vanilla 10 s deadlock timeout and exception-propagation semantics.
3. **Lock-Free Read-Through `AssetRepository.Request<T>` Cache (`Performance/ParallelAndLockPatch.cs`, `Performance/PerfPatchManager.cs`):**
   - Verified on .NET 10 that MonoMod `Hook` rejects generic methods and `ILHook` on a closed generic `Request<Texture2D>` corrupts shared CoreCLR `__Canon` instantiations (`Request<string>` returning `Asset<Texture2D>`).
   - Solved cleanly with standard C# virtual generic dispatch: `CachedAssetRepository : AssetRepository` overrides `Request<T>` with a bounded (`8192` entries/repo) `ConcurrentDictionary<string, IAsset>` read-through fast path for already-`AssetState.Loaded` assets (skipping `_requestLock` and `AssetPathHelper.CleanPath` allocations across every generic type `T`), installed via `IlConflictGuard`-guarded 1-instruction `newobj` factory swaps on `AssetInitializer.CreateAssetServices`, `Mod.PrepareAssets`, and `ModLoader.PrepareAssets`.
   - Race-free invalidation on `SetSources` (`_reloading` guard), `Dispose`, `ModLoader.Unload`, and `PerfPatchManager.Shutdown`.
4. **Skip EGL Probing & Throttle JNI Display Polling Under Vulkan (`Rendering/FullscreenPresentPatch.cs`):**
   - Caches `SDL_GetCurrentVideoDriver() == "Android"` and locks `SurfaceBackend.SdlGpu` after `PresentPrefix` confirms no EGL surface while `bridge.TryGetDisplaySize` succeeds (invalidating on `ResetPrefix` or device/window change).
   - Eliminates per-frame `libEGL.so` P/Invokes and throttles Vulkan `bridge.TryGetDisplaySize` JNI calls & unchanged `SDL_GL_GetDrawableSize` checks to `500 ms` intervals while preserving per-frame EGL queries under OpenGL ES 3.
5. **Safe Draw-Only Off-Screen Visual Culling (`Performance/ParallelAndLockPatch.cs`):**
   - Strictly draw-only (never touches AI, collision, hitboxes, or `active` state) and `IlConflictGuard`-guarded across `Main.DrawProj`, `Main.DrawDust`, and (when `OffscreenGoreCulling` / `OffscreenDustCulling` are not already active) `Main.DrawGore`, `Main.DrawGoreBehind`, and `ParticleRenderer.Draw`.
   - Tightens ordinary small projectile & dust draw margins to a generous `±400 px` padded scaled viewport while explicitly protecting boss lasers/beams (`DrawScreenCheckFluff > 480`), `TrailCacheLength > 0`, active `oldPos` trails, large boss sprites (`scale >= 2` or `width/height >= 96`), `minion`/`sentry`/`bobber`, owner `heldProj`, grapple/yoyo/flail/prism `aiStyle`s, and special trail dusts (`130–134`, `219–223`, `226`, `278` at `±1050 px`).

---

## 3. Verification Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (0 warnings, 0 errors).
- **Whitespace Formatting (`dotnet format whitespace --no-restore --verify-no-changes --include ...` across all 5 touched `.cs` files):** PASS (0 issues).
- **`V23SelfTest` (against real `MobileLauncher.Patches.dll`, `tModLoader.dll`, `ReLogic.dll`, `FNA.dll`):** PASS (`V23SelfTest: ALL CHECKS PASSED`) — verified `PerfConfig` safe-off defaults/JSON/summary, `BigLittleParallelTuning` worker sizing/range parity/re-entrancy/exception safety/`LightMap.Blur` parity, `AssetLookupCache` multi-type `__Canon`-safe dispatch + lock-free proof while `_requestLock` is held + `ModLoader.Unload`/`Dispose` invalidation + 3/3 factory ILHooks, `OffscreenVisualDrawCulling` boss-laser/trail/held safety + `IlConflictGuard` conflict skip, and `FullscreenPresentPatch` Vulkan EGL-skip & EGL preservation.
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 34s`; `MobileLauncher.Patches.dll` compiled and packaged cleanly).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all required `.so`/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **On-Device Benchmark Delta:** Not yet re-captured on device in Session 13 (Checkpoint #3 baseline `20261201-052747` remains the reference; Checkpoint #4 full on-device verification is scheduled in `V2.4`).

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

- **Roadmap Status:** Phases 0–2 (`P0.1`–`P2.3`), `V2.1`, `V2.2`, and `V2.3` are complete (Phase 3 skipped per >15% gate). Remaining Phase V2 ticket: `V2.4`.
- **Exact Next Ticket:** `V2.4` — *Release-Ready Daily-Driver Packaging & Persistent `mobile-perf` Preset* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `57ef64bb2848bd153d3e0a5591ab878924c462d3`), and `external/FNA3D` (`opt/perf` at `95939b8821da3382581fdf054e09370168a6b425`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `V2.4`**.
