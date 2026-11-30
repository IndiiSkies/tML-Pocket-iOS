# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 11 — `V2.1` Complete)
> **Next Ticket ID:** `V2.2`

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
  - `external/tML-Pocket-Patches`: `86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd`, local `main` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`; awaiting user push confirmation).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 11 (`V2.1`)

### Target Hotspot (Checkpoint #3 Infernum DoG Profile, `20261201-052747`)
- `SpriteBatch.FlushBatch()` accounted for `23.4%` inclusive (`9.4%` self) and `Effect.INTERNAL_applyEffect()` `14.3%` self (`11.5%` from `CalamityPolarityNPC.PostDraw` empty `End() → FlushBatch() → PrepRenderState() → INTERNAL_applyEffect()` flushes with `0.0%` draws, plus `2.6%` in `GameInterfaceLayer.Draw()`).
- Inspection of `FNA.dll` + `mojoshader_effects.c` also confirmed:
  1. `Terraria.Graphics.TileBatch` intentionally calls `_spriteBatch.Begin(...); _spriteBatch.End();` with `0` sprites solely to run `PrepRenderState()` before direct `GraphicsDevice.DrawIndexedPrimitives(...)` calls — so `TileBatch._spriteBatch` MUST be exempted from empty-flush skipping.
  2. Pixel-shader-only custom `.fx` shaders inherit `SpriteVertexShader` and `MatrixTransform` from the previously bound `SpriteEffect` via `MOJOSHADER_effectBeginPass` (`getBoundShaders`) — so `PrepRenderState()` may only skip `spriteMatrixTransform` + `spriteEffectPass.Apply()` when the exact same `spriteEffect`, pass `0`, viewport dimensions, and bit-equal `transformMatrix` are already active on the `GraphicsDevice`.

### Code Changes (`external/tML-Pocket-Patches` @ `86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd`)
1. **Opt-In Config Toggle (`Performance/PerfConfig.cs`):**
   - Added backwards-compatible `SpriteBatchFastPath` (`bool`, default `false`) to `PerfConfig`, `LoadOrCreate`, and `ToSummary()` (`spriteBatchFast=on/off`).
2. **Engine-Wide `SpriteBatch` Fast-Path Patch (`Performance/SpriteBatchFastPathPatch.cs`):**
   - **Empty `FlushBatch()` Elimination (`TryApplyEmptyFlushGuard` + `OnFlushBatchFallback`):** Guarded via `IlConflictGuard.TryInstallILHook` on `SpriteBatch.FlushBatch()` (with safe `On_` fallback). When `numSprites == 0` and `sortMode != SpriteSortMode.Immediate` and the batch is not a `TileBatch._spriteBatch` (`Main.tileBatch._spriteBatch` fast-path + `TileBatch.Begin` tracking for mod-created `TileBatch` instances), returns immediately before `PrepRenderState()`. Zero helper call overhead on non-empty flushes (`ldfld numSprites; brtrue.s`).
   - **Redundant `spriteEffectPass.Apply()` Elision (`TryApplyPrepRenderStateFastPath`):** Guarded via `IlConflictGuard.TryInstallILHook` on `SpriteBatch.PrepRenderState()`. Still updates all 6 `GraphicsDevice` render states (`BlendState`, `SamplerStates[0]`, `DepthStencilState`, `RasterizerState`, `SetVertexBuffer`, `Indices`), then elides `spriteMatrixTransform` rewrite and `spriteEffectPass.Apply()` (`FNA3D_ApplyEffect` + `PipelineCache.BeginApply*()`) when the exact same `spriteEffect`, pass `0`, viewport dimensions, and bit-equal 64-byte `transformMatrix` are already active on the `GraphicsDevice`.
   - **Single-Pass Custom `Effect` Re-Apply Elision Inside `FlushBatch()` (`TryApplyDrawPrimitivesCustomEffectFastPath`):** Guarded via `IlConflictGuard.TryInstallILHook` on `SpriteBatch.DrawPrimitives(Texture, int, int)`. Inside a single deferred/sorted `FlushBatch()` loop, elides repeated `pass.Apply()` calls across consecutive texture runs for plain single-pass `Effect` instances (`GetType() == typeof(Effect)`, `Passes.Count == 1`, already active at pass `0` and same `TechniquePointer`). Never skips in `SpriteSortMode.Immediate`, multi-pass effects, or `Effect` subclasses.
   - **Exact Effect State Tracking & Mod Conflict Safety:** Tracks active effect via `Effect.INTERNAL_applyEffect`, invalidates cleanly on `Effect.set_CurrentTechnique`, `Effect.Dispose(bool)`, `SpriteBatch.Dispose(bool)`, `VideoPlayer.GL_pushState`/`GL_popState`, and `ModLoader.Unload` (`StateResetDisposable`). Automatically disables `PrepRenderState`/`DrawPrimitives` effect-apply elision if an external mod has detoured `EffectPass.Apply()` or `Effect.INTERNAL_applyEffect()`.
3. **Lifecycle Wiring (`Performance/PerfPatchManager.cs`):**
   - Wired `SpriteBatchFastPathPatch.Install(config)` into `InstallModLifecyclePatches(PerfConfig)` (`ModContent.Load` / `ModLoader.Unload`), installing zero hooks when `SpriteBatchFastPath == false`.

---

## 3. Verification Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (0 warnings, 0 errors).
- **Formatting (`dotnet format whitespace external/tML-Pocket-Patches/MobileLauncher.Patches.csproj --no-restore --verify-no-changes --include Performance/PerfConfig.cs Performance/PerfPatchManager.cs Performance/SpriteBatchFastPathPatch.cs`):** PASS (exit code 0).
- **V2.1 Self-Test (`V21SelfTest` Release harness against real `FNA.dll` & `tModLoader.dll`):** PASS (`V21SelfTest: ALL CHECKS PASSED`) — verified:
  - `PerfConfig.SpriteBatchFastPath` safe-off default, legacy JSON compatibility, and 0-hook install when disabled;
  - All 3 `IlConflictGuard` IL hooks (`SpriteBatch.FlushBatch`, `SpriteBatch.PrepRenderState`, `SpriteBatch.DrawPrimitives`) install cleanly (`emptyFlush=il, prepApplyFast=on, customEffectFast=on`);
  - Empty `Deferred`/`Texture` `Begin`/`End` skips `PrepRenderState()` and `Effect.Apply()` completely (`0` calls);
  - `SpriteSortMode.Immediate` still runs `PrepRenderState()` in `Begin`;
  - `TileBatch._spriteBatch` empty `Begin`/`End` is preserved and runs `PrepRenderState()` normally;
  - Identical `PrepRenderState` calls skip redundant `spriteEffectPass.Apply()` while still updating `BlendState`, whereas changed `transformMatrix`, changed `Viewport`, external `Effect.Apply()`, or `Effect.Dispose()` all force matrix rewrite + `Apply()`;
  - Single-pass plain custom `Effect` applies once across 3 consecutive texture runs in one `FlushBatch()`, re-applies on the next `FlushBatch()`, and never skips for `Immediate` mode, multi-pass effects, or `Effect` subclasses;
  - Clean hook disposal restores vanilla behavior;
  - `IlConflictGuard` cleanly degrades `FlushBatch` to its `On_` fallback under an external `ILHook` (still skipping empty flushes) and disables effect-apply elision under an external `EffectPass.Apply` hook.
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 29s`, including `verifyExternalSources` and `prepareLauncherAssets`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all required `.so`/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **On-Device Benchmark Delta:** Not yet re-captured on device in Session 11 (Checkpoint #3 baseline `20261201-052747` remains the reference for Phase V2; enable `"SpriteBatchFastPath": true` in `userdata/PerfConfig.json` when testing on device).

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

- **Roadmap Status:** Phases 0–2 (`P0.1`–`P2.3`) and `V2.1` are complete (Phase 3 skipped per >15% gate). Remaining Phase V2 tickets: `V2.2`, `V2.3`, `V2.4`.
- **Exact Next Ticket:** `V2.2` — *Native `FNA3D` Persistent Transfer-Buffer Mapping, `DiscardContents` `LOADOP_DONT_CARE` & `MojoShader` Effect Fast-Path* (see `docs/PERF_PLAN.md`; remember to update pinned `external/FNA3D` SHA in `scripts/checks/check-native-sources.ps1` after committing `external/FNA3D`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `86acb75d5c84ad153aaaa8776f6a6c96a5bd83fd`), and `external/FNA3D` (`opt/perf` at `5719899abbac87b955b67aee6fe118ffa1ec9a9e`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `V2.2`**.
