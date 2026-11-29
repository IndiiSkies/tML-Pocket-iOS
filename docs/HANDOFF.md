# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-11-29 (Session 1 — `P0.1` Complete)
> **Next Ticket ID:** `P0.2`

---

## 1. Git & Submodule State

- **Workspace:** `c:\MTPort`
- **Active Branch:** `opt/perf` (branched cleanly off `main`)
- **Remotes:**
  - `origin`: `https://github.com/Khuraie/tML-Pocket-Launcher.git` (forked from upstream)
  - `upstream`: `https://github.com/FireworkSky/tML-Pocket-Launcher.git`
- **Pinned Commits (unchanged in Session 1):**
  - Repo `main` base: `f4c31113e8f4e71f80e9775c7d492467524fd218`
  - `external/SDL`: `a11d64ff44fdeb22af604d7bc1c77e941bfd0d67` (`RotatingArtDev/SDL.git`)
  - `external/FNA3D`: `d8f5025adc24e0afdd2c747e2c93b7b03f34616d` (`RotatingArtDev/FNA3D.git`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `1264be068f0eec431636baedaa70a23ea6dc2154` (`FireworkSky/tML-Pocket-Patches.git`)
- **Submodules Requiring Separate Forks Before Modification:**
  - `external/tML-Pocket-Patches` → **fork to `Khuraie/tML-Pocket-Patches` before `P0.2` / `P2.1`** (next ticket!).
  - `external/FNA3D` → fork to `Khuraie/FNA3D` before `P1.1` / `P1.2` (also update pinned SHA in `scripts/checks/check-native-sources.ps1` when advancing).
  - `external/SDL` → **no fork needed yet**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies patches from `android/native/cmake/`.
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Completed Changes in Session 1 (`P0.1`)

1. **Debug-Only CoreCLR Diagnostics Port (`GameRuntime.kt`):**
   - Added `configureDiagnostics()` gated strictly by `BuildConfig.DEBUG` (zero overhead/no-op in release builds).
   - Opt-in via `cache/dotnet-diag.port` (written/removed via `adb shell run-as app.com.tmlpocket` by `scripts/perf/capture-profile.ps1`) or preference `dotnetDiagnostics=true`.
   - Sets `DOTNET_EnableDiagnostics=1` and `DOTNET_DiagnosticPorts` (default `127.0.0.1:9000,nosuspend,connect`, compatible with `adb reverse tcp:9000 tcp:9001` + `dotnet-dsrouter`).
2. **Async-Signal-Safe Native Crash Breadcrumbs (`logger.hpp`, `logger.cpp`, `jni_entry.cpp`, `NativeCoreClr.kt`, `GameCrashReports.kt`):**
   - Installed `SA_SIGINFO | SA_ONSTACK | SA_RESETHAND` handler for `SIGSEGV`, `SIGABRT`, and `SIGBUS` in `libmain.so` (`JNI_OnLoad`).
   - Maintains a dedicated lock-free `crash_log_fd` kept stable across `game-process.log` rotations via `dup2`, plus double-buffered lock-free `crash_stage_buffers` updated via `NativeCoreClr.nativeSetCrashStage()` from `GameCrashReports`.
   - On fatal signal, writes one async-signal-safe `[fatal-signal]` line (automatically prioritized by `CrashDiagnostics.processLog()`) using pure stack formatting + `write()`, then restores and chains to the saved Android `debuggerd` handler so full tombstones remain intact for `NativeTombstone.kt`.
3. **Profiling Capture Script (`scripts/perf/capture-profile.ps1`):**
   - Automates opt-in flag toggling (`-EnableDiagnostics` / `-DisableDiagnostics`), `adb reverse` + `dotnet-dsrouter server-server`, timed `dotnet-trace collect --format speedscope`, `dotnet-gcdump collect`, optional Perfetto (`-IncludePerfetto`), and pulling `dotnet-runtime.log`, `game-process.log`, `dumpsys gfxinfo framestats`, and `dumpsys meminfo` into gitignored `build/perf-captures/<timestamp>/`.
   - Supports `-DryRun` for tool discovery (`adb`, `dotnet-dsrouter`, `dotnet-trace`, `dotnet-gcdump`) and plan validation without a device attached.

---

## 3. Verification & Benchmark Status

- **Managed Build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`):** PASS (0 warnings, 0 errors).
- **Android ARM64 Debug APK (`:app:assembleDebug` with `--max-workers=2`, JDK 21, `ANDROID_HOME=C:\Android\Sdk`, `CMAKE_BUILD_PARALLEL_LEVEL=4`):** PASS (`BUILD SUCCESSFUL in 41s`).
- **`.\scripts\checks\check-apk.ps1`:** PASS (all native libs/assets present, zero game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).
- **`.\scripts\perf\capture-profile.ps1 -DryRun`:** PASS (`adb` discovered; host `.NET` global tools `dotnet-dsrouter`, `dotnet-trace`, `dotnet-gcdump` are not yet installed and can be added via `dotnet tool install -g ...` before on-device capture).
- **Benchmark / Profile Deltas:** Not yet measured (Session 1 builds the `P0.1` capture harness; no device attached during build verification).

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

---

## 5. Next Session Entry Point

- **Exact Next Ticket:** `P0.2` — *CoreCLR `.NET 10` GC & JIT Tuning (Zero Gameplay Logic Changes)* (see `docs/PERF_PLAN.md`).
- **Prerequisite for `P0.2`:** Fork `FireworkSky/tML-Pocket-Patches` → `Khuraie/tML-Pocket-Patches` (and repoint `external/tML-Pocket-Patches` in `.gitmodules` / submodule remote) before editing `PatchSession.cs` or adding `Performance/GcTuningPatch.cs`.
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P0.2`**.
