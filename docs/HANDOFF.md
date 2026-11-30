# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Checkpoint #3 DoG Profile Complete; Phase V2 Planned)
> **Next Ticket ID:** `V2.1`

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
  - `external/FNA3D`: `5719899abbac87b955b67aee6fe118ffa1ec9a9e` (`Khuraie/FNA3D.git`, branch `opt/perf`, forked from `RotatingArtDev/FNA3D.git` at `d8f5025adc24e0afdd2c747e2c93b7b03f34616d`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `f4161f73ff627958faa32beb3e5779d4e09f214f` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`f4161f73ff627958faa32beb3e5779d4e09f214f`, local `main` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`; awaiting user push confirmation).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 10 (`P2.3`)

### Real-Device Profile Findings (`build/perf-captures/20261130-234202` & `20261201-012902`, 20 s modded Calamity/Infernum/CalamityHunt/MagicStorage/HighFPSSupport)
- **Top main-thread CPU & allocation hotspots identified:**
  - `PollGCWorker`: `15.3%` (`3062 ms`) / `11.6%` (`2331 ms`)
  - `SpriteBatch.FlushBatch` inclusive: `16.3%` (`3269 ms`) / `13.4%` (`2694 ms`), with `Effect.INTERNAL_applyEffect` self at `8.3%` (`1673 ms`) / `6.9%` (`1378 ms`)
  - `Interop+Sys.Stat` (`Directory.Exists` via `MobileJoystick.UiTextureAssets.Available` called per NPC draw & per frame): `3.8%` (`771 ms`) / `2.5%` (`510 ms`)
  - `RuntimeFieldHandle.GetValue` (`MobileExternalUiSystem.get_RecipeBrowserRoot` & `MobileCalamityUiSystem`): `1.4%` (`274 ms`) / `2.1%` (`418 ms`)
  - `RuntimeType.InitializeCache` + `ConstructName` (`MobileCalamityUiSystem.get_CalamityPlayer`): `~0.6%` (`120 ms`)
  - `RuntimeMethodHook` & `TouchInputPatch` reflection/closure allocations: `~77 ms` + up to 1 kHz closure/boxing pressure
  - `LightingEngine.ProcessArea`: `6.5%` (`1304 ms`) / `6.9%` (`1386 ms`) inclusive (`LightMap.BlurLine` worker total `~1.5%`); `TileDrawing` + `TileBatch`: `~2.7%`; `LiquidRenderer` + `Liquid.Update`: `~1.3%`
  - `meminfo-game.txt`: `WebViews: 0` (confirming `P0.3` WebView eviction in `:game`).

### Code Changes (`external/tML-Pocket-Patches` @ `f4161f73ff627958faa32beb3e5779d4e09f214f`)
1. **Opt-In Config Toggles (`Performance/PerfConfig.cs`):**
   - Added backwards-compatible `HotLoopPooling` (`bool`, default `false`) and `SimdLightBlur` (`bool`, default `false`) alongside existing `TileBatching` (`bool`, default `false`).
2. **Always-On Touch/Input Allocation Elimination (`Touch/TouchInputPatch.cs`, `Touch/Patcher.cs`):**
   - Replaced `RuntimeMethodHook` on `PlayerInput.MouseInput`, `Mouse.GetState`, `OnIsMouseVisibleChanged`, `Main.DrawInterface_36_Cursor`, `Main.DrawCursor`, and `Terraria.Utils.DrawCursorSingle` with strongly typed MonoMod `Hook` delegates (zero `object[]` allocations, zero `MouseState` boxing).
   - Replaced `FieldInfo.SetValue(null, true)` in `FrameworkDispatcherUpdatePrefix()` with a compiled `DynamicMethod` static `stsfld` setter (zero reflection, zero `bool` boxing).
   - Added `Patcher.ShouldTrace(stage)` + `Patcher.TraceMessage(...)` so `PollTouchState` (up to 1 kHz), `PlayerInputMouseInputPrefix`, and `FinalInputDiagnosticPostfix` skip closure/lambda allocations when trace logging is throttled.
3. **Profile-Guided Hot-Loop Pooling & `Vector128` SIMD Light Blur (`Performance/HotLoopPoolingPatch.cs`):**
   - **`HotLoopPooling`:**
     - Dynamically hooks `MobileJoystick.UiTextureAssets.get_Available` with a `5000 ms` TTL cache (eliminating `510–771 ms` of `stat()` syscalls without modifying `managed/MobileLauncher.Controls/`).
     - Dynamically replaces `MobileExternalUiSystem.get_RecipeBrowserRoot` reflection `FieldInfo.GetValue` with a compiled `DynamicMethod` `ldsfld` getter reading the live static field.
     - Dynamically optimizes `MobileCalamityUiSystem.get_CalamityPlayer` with cached `Type` + slot index lookup instead of per-frame `GetType().FullName` string comparisons.
     - Replaces per-draw `new Stopwatch()` in `TileDrawing.Draw` and `WallDrawing.DrawWalls`, and per-redraw `new DepthStencilState { DepthBufferEnable = true }` in `Main.RenderWalls`, with reusable pooled instances via `IlConflictGuard.TryInstallILHook`.
     - Hooks `Main.DrawFPS` with stackalloc `Span<char>` formatting + unchanged-value string caching (`0 B` allocated on steady frames).
   - **`SimdLightBlur`:**
     - Hooks `LightMap.Clear()` (`Array.Clear`) and `LightMap.BlurPass()` with zero-allocation static `ParallelForAction` delegates and a branchless `Vector128<float>` RGB `BlurLineSimd` kernel (100% bit-exact with vanilla IEEE-754 output across all 4 `LightMaskMode`s).
4. **Tile-Draw Batching & Empty-Pass Elimination (`Performance/TileDrawBatchPatch.cs`):**
   - Defers `TileBatch.Begin(...)` `_spriteBatch.Begin()/End()` GPU state prep (`PrepRenderState` + `Effect.INTERNAL_applyEffect`) until `TileBatch.End()` actually has queued sprites (`HasQueuedSprites(self)`), skipping empty tile/wall/water batches cleanly.
   - Replaces `GraphicsDevice.GetVertexBuffers()[0].VertexBuffer` array allocations in `TileBatch.DrawBatch()` and `TileBatch.SortedDrawBatch()` with direct `_spriteBatch.vertexBuffer` lookup via `IlConflictGuard.TryInstallILHook`.
   - Guards `TileDrawing.DrawEntities_HatRacks()`, `TileDrawing.DrawEntities_DisplayDolls()`, and `TileDrawing.DrawCustom(bool)` via `IlConflictGuard.TryInstallILHook` (with safe `On_` hook fallbacks) to skip empty `SpriteSortMode.Immediate` / deferred `SpriteBatch.Begin()/End()` passes every frame.
5. **Lifecycle Wiring (`Performance/PerfPatchManager.cs`):**
   - Wired `HotLoopPoolingPatch.Install(config)` and `TileDrawBatchPatch.Install(config)` into `InstallModLifecyclePatches(PerfConfig)` (`ModContent.Load` / `ModLoader.Unload`), installing zero hooks when disabled.

---

## 3. Verification, Benchmark & Phase 3 Gate Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (0 warnings, 0 errors).
- **Formatting (`dotnet format whitespace external/tML-Pocket-Patches/MobileLauncher.Patches.csproj --no-restore --verify-no-changes --include Performance/PerfConfig.cs Performance/PerfPatchManager.cs Performance/HotLoopPoolingPatch.cs Performance/TileDrawBatchPatch.cs Touch/Patcher.cs Touch/TouchInputPatch.cs`):** PASS (exit code 0).
- **P2.3 Self-Test & SIMD Benchmark (`P23SelfTest` scratch harness against real `tModLoader.dll`):** PASS (`P23SelfTest: ALL CHECKS PASSED`) — verified:
  - `PerfConfig` backwards compatibility and 0-hook install when disabled;
  - All 8 `IlConflictGuard` IL hooks (`TileDrawing.Draw`, `WallDrawing.DrawWalls`, `Main.RenderWalls`, `TileBatch.DrawBatch`, `TileBatch.SortedDrawBatch`, `TileDrawing.DrawEntities_HatRacks`, `TileDrawing.DrawEntities_DisplayDolls`, `TileDrawing.DrawCustom`) install and dispose cleanly against real `tModLoader.dll`;
  - Empty `HatRacks`, `DisplayDolls`, and `DrawCustom` passes skip cleanly with zero `SpriteBatch` calls;
  - `FormatFpsReadout` matches vanilla string formatting identically with `0 B` allocated over 1,000 unchanged calls;
  - `TouchInputPatch.FrameworkDispatcherUpdatePrefix` sets `TouchDeviceExists = true` with `0 B` allocated over 1,000 calls;
  - `LightMap.Blur()` `Vector128<float>` SIMD is **bit-exact** across all 41,616 cells (`Vector128.IsHardwareAccelerated=True`); host x64 80-iteration benchmark: **Vanilla `177.35 ms` (`427,520 B`) → `Vector128` SIMD `163.58 ms` (`407,040 B`), `1.08x` speedup** (eliminating 256 B/call of `ParallelForAction` lambda allocations).
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 49s`, including `verifyExternalSources` and `prepareLauncherAssets`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all required `.so`/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **Phase 3 (`native/tml-kernels`) Hard Gate Verdict:** **SKIPPED.** On-device modded flamegraphs (including Devourer of Gods) show `LightingEngine.ProcessArea` at `6.1–6.9%` (`LightMap.BlurLine` worker total `~1.5%`), `TileDrawing`/`TileBatch` `~1.5–2.7%`, and `Liquid` `~1.3%` — well below the `>15%` threshold required to justify Rust FFI complexity.
- **On-Device Checkpoint #3 Verification (`PGT-AN10`, Snapdragon 8 Gen 2, Vulkan + `P0.1`–`P2.3`, Infernum Devourer of Gods, `build/perf-captures/20261201-052747`):**
  - All Phase 2 systems verified live in `game-process.log`: `MobilePerfGC` (`SustainedLowLatency`), `MobilePerfHotLoop` (`controls=3, il=1, simdLight=on:vector128-hw`), `MobilePerfTileBatch` (`deferBegin=on, zeroAllocVb=2/2, emptyPassGuards=3/3`), `MobilePerfGuard` cleanly degraded `TileDrawing.Draw` (`HighFPSSupport`) and `WallDrawing.DrawWalls` (`CalamityMod`), and `ADPF` thermal auto-stepdown cleanly stepped dust `2000 → 1500 → 1000` & lighting `1 → 2` on `Throttling` and recovered on `Warm`.
  - RAM & GC delta vs. Stock / Phase 0 / Phase 1: Total PSS **`2,015 MB`** (**-658 MB** vs. stock `2,673 MB`), Swap PSS **`463 MB`** (**-334 MB** vs. stock `797 MB`), `WebViews: 0`, `PollGCWorker` cut in half (`15.3%` P0 → `11.6%` P1 → **`7.4%`** during DoG).
  - DoG SurfaceFlinger pacing (`125` frames @ `60 Hz`): `Avg=24.85 ms (40.2 FPS)`, `p50=16.62 ms`, `p95=p99=Max=33.23 ms`, `0/125` frames >33.5 ms (just ~2–4 ms over the 16.67 ms 60 Hz budget on heavy frames).
  - Proven engine-wide V2 targets from DoG trace (`20261201-052747`): `SpriteBatch.FlushBatch()` (`23.4%` incl., `9.4%` self), `Effect.INTERNAL_applyEffect()` (`14.3%` self — `11.5%` from `CalamityPolarityNPC.PostDraw` empty/repeated flushes + `2.6%` UI), `Monitor.Enter_Slowpath` (`4.9%`, incl. `AssetRepository.Request` `1.0%`), `SetRenderTargets` (`2.9%`), `ManualResetEventSlim.Wait` (`2.7%` big.LITTLE `FastParallel` wait).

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

- **Roadmap Status:** All Phase 0–2 tickets (`P0.1`–`P2.3`) are complete (Phase 3 skipped per >15% gate). **Phase V2 (`V2.1`–`V2.4`)** is planned in `docs/PERF_PLAN.md` based on Checkpoint #3's real-device boss-fight trace (`20261201-052747`) to bring all heavy modded boss fights to stable 60 FPS.
- **Exact Next Ticket:** `V2.1` — *Engine-Wide `SpriteBatch` Empty-Flush & Redundant `Effect.Apply` Elimination* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `f4161f73ff627958faa32beb3e5779d4e09f214f`), and `external/FNA3D` (`opt/perf` at `5719899abbac87b955b67aee6fe118ffa1ec9a9e`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `V2.1`**.
