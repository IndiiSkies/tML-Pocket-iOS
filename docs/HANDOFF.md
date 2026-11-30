# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-12-01 (Session 9: `P2.2` Complete)
> **Next Ticket ID:** `P2.3`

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
  - `external/tML-Pocket-Patches`: `6f73ba3269f590ab2560654d88de93018a1cf91f` (`Khuraie/tML-Pocket-Patches.git`, branch `opt/perf`, rebased onto `FireworkSky/tML-Pocket-Patches.git` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`)
- **Submodules Fork Status:**
  - `external/tML-Pocket-Patches` → forked to `Khuraie/tML-Pocket-Patches.git` on `opt/perf` (`6f73ba3269f590ab2560654d88de93018a1cf91f`, local `main` at `d9ef42e99f547778b7abd258d849ebcbd271cef6`; awaiting user push confirmation).
  - `external/FNA3D` → forked to `Khuraie/FNA3D.git` on `opt/perf` (`5719899abbac87b955b67aee6fe118ffa1ec9a9e`; awaiting user push confirmation).
  - `external/SDL` → **no fork needed**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` and applies `sdl-vulkan-optional-features.patch`, `sdl-vulkan-pipeline-cache.patch`, and `sdl-swappy-pacing.patch`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 9 (`P2.2`)

1. **Off-Screen Dust, Gore & World Particle Culling + Dust Budgets (`external/tML-Pocket-Patches/Performance/ParticleBudgetPatch.cs`):**
   - **Configurable Boss-Fight Dust Cap & Thermal Step-Down:** Hooks `Main.DoUpdateInWorld(Stopwatch)` when `MaxActiveDustBudget > 0 || ThermalAutoStepDown` to clamp `Main.maxDustToDraw` without overriding lower vanilla `gfxQuality` values. When `ThermalAutoStepDown` is enabled, scales configured dust budgets down to `75%` under `AndroidThermalPressure.Warm` and `50%` under `Throttling` (floored at `PerfConfig.MinDustBudget`), or applies soft caps of `4500` / `3000` when `MaxActiveDustBudget == 0`.
   - **Off-Screen Dust & World Particle Culling (`OffscreenDustCulling`):** Uses zoom-aware `Main.Camera.ScaledPosition`/`ScaledSize` (safely guarding `Main.GameViewMatrix != null` and falling back to `Main.screenPosition` / `screenWidth` / `screenHeight`) with `480px` padding (`1080px` for `DrawDust` special types `130..134`, `219..223`, `226`, `278`). Rejects off-screen spawns in `Dust.NewDust` (returning `Main.maxDust`), deactivates drifted off-screen dust before `Dust.UpdateDust`, and skips off-screen `ABasicParticle` draws in `ParticleRenderer.Draw` for `Main.ParticleSystem_World_BehindPlayers` and `Main.ParticleSystem_World_OverPlayers`.
   - **Off-Screen Gore Culling (`OffscreenGoreCulling`):** Rejects far off-screen spawns in `Gore.NewGore` (`480px` margin, returning `Main.maxGore`), decays/deactivates off-screen gores in `Gore.Update` (`320px` update-skip / `640px` deactivate), and installs `IlConflictGuard.TryInstallILHook` checks (`ParticleBudget.DrawGore` / `ParticleBudget.DrawGoreBehind`) on `Main.DrawGore` and `Main.DrawGoreBehind` to skip `LoadGore`/draw work for off-screen gores (`320px` margin).
2. **Configurable Lighting Refresh Cadence (`external/tML-Pocket-Patches/Performance/LightingBudgetPatch.cs`):**
   - Hooks `Main.DoUpdateInWorld(Stopwatch)` and `Main.DoLightTiles()` when `LightingUpdateBudget > 0 || ThermalAutoStepDown`.
   - Cadence `1` skips redundant `DoLightTiles()` passes on non-simulation render frames (such as 120 FPS interpolated frames where simulation runs at 60 Hz); cadences `2..4` run lighting every `N` simulation ticks (with thermal `Throttling` stepping up +1 up to `MaxLightingCadence`, or `1` when unconfigured).
   - Always runs `DoLightTiles()` immediately on `Main.renderNow`, camera jumps (`> max(128, offScreenRange * 0.75)` px), `Lighting.Mode` changes, menu/paused states, and first frame.
3. **Lifecycle Integration (`external/tML-Pocket-Patches/Performance/PerfPatchManager.cs`):**
   - Wired `ParticleBudgetPatch.Install(...)` and `LightingBudgetPatch.Install(...)` into `InstallModLifecyclePatches(PerfConfig)` so every hook installs after `ModContent.Load` and disposes cleanly on `ModLoader.Unload` / `Shutdown`, installing zero hooks when features are disabled in `PerfConfig.json`.

---

## 3. Verification & Benchmark Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (5 projects built in solution output, 0 warnings, 0 errors).
- **Formatting (`dotnet format whitespace external/tML-Pocket-Patches/MobileLauncher.Patches.csproj --no-restore --verify-no-changes --include Performance/ParticleBudgetPatch.cs Performance/LightingBudgetPatch.cs Performance/PerfPatchManager.cs`):** PASS (exit code 0).
- **P2.2 Self-Test (`P22SelfTest` scratch harness against `tModLoader.dll`):** PASS (`P22SelfTest: ALL CHECKS PASSED`) — verified dust budget thermal step-down math, viewport/zoom null-guard fallback, padded bounds & special dust margins, lighting cadence & teleport/camera-jump bypass, real `tModLoader.dll` `Main.DrawGore` & `Main.DrawGoreBehind` `IlConflictGuard` IL hook install/dispose, 0-hook install when config defaults are off, and off-screen `Dust.NewDust`/`Gore.NewGore`/`Gore.Update` culling.
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 27s`, including `verifyExternalSources` and `prepareLauncherAssets`).
- **`.\scripts\checks\check-apk.ps1 -ApkPath "android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk"`:** PASS (all required `.so`/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **Benchmarks:** Not measured on physical Android hardware in this session (no device attached); on-device modded boss-fight A/B capture (`scripts/perf/capture-profile.ps1`) remains to be run on device to guide `P2.3` hotspots.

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

- **Exact Next Ticket:** `P2.3` — *Zero-Allocation Hot-Loop Pooling & Tile-Draw Batching (Profile-Guided)* (see `docs/PERF_PLAN.md`).
- **Pending Push Note (Requires User Confirmation):** Local `main` and `opt/perf` commits exist in `c:\MTPort` (`main` at `5dd9db40`), `external/tML-Pocket-Patches` (`main` at `d9ef42e9`, `opt/perf` at `6f73ba3269f590ab2560654d88de93018a1cf91f`), and `external/FNA3D` (`opt/perf` at `5719899abbac87b955b67aee6fe118ffa1ec9a9e`). Do not push any repo without explicit confirmation.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P2.3`**.
