# Performance Fork Session Handoff (`opt/perf`)

> **Last Updated:** 2026-11-29 (Session 0 — Audit, Baseline APK Verified & Planning)
> **Next Ticket ID:** `P0.1`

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
  - `external/FNA3D`: `d8f5025adc24e0afdd2c747e2c93b7b03f34616d` (`RotatingArtDev/FNA3D.git`)
  - `external/FNA3D/MojoShader`: `860c6c1723d1522b6dc93a012339a49250e683a3` (`RotatingArtDev/mojoshader.git`)
  - `external/FAudio`: `c370ada0eedcab8d9c270b5c5fc2274f4e7f3ec6` (`RotatingArtDev/FAudio.git`)
  - `external/tML-Pocket-Patches`: `1264be068f0eec431636baedaa70a23ea6dc2154` (`FireworkSky/tML-Pocket-Patches.git`)
- **Submodules Requiring Separate Forks Before Modification:**
  - `external/tML-Pocket-Patches` → fork to `Khuraie/tML-Pocket-Patches` before `P0.2` / `P2.1`.
  - `external/FNA3D` → fork to `Khuraie/FNA3D` before `P1.1` / `P1.2` (also update pinned SHA in `scripts/checks/check-native-sources.ps1` when advancing).
  - `external/SDL` → **no fork needed yet**; `android/native/CMakeLists.txt` fetches SDL3 via `FetchContent` (`8cddfc209463...`) and applies patches from `android/native/cmake/` (prefer adding small CMake patch files over forking SDL3 unless changes grow large).
  - `external/FAudio` → **no fork needed yet** (`XNA_Song.c` already streams OGG via `stb_vorbis`).

---

## 2. Verified Toolchain & Reference Environment

| Tool / Component | Required | Installed / Verified | Status |
| --- | --- | --- | --- |
| `.NET SDK` | `10.0.101+` (`global.json`) | `10.0.102` (`MSBuild 18.0.7`) | PASS |
| `Java (JDK)` | **JDK 21** (`jvmToolchain(21)`) | `C:\Tools\jdk-21` (`Temurin 21.0.13.1+2 LTS`) — pass `JAVA_HOME=C:\Tools\jdk-21` / `-Porg.gradle.java.installations.paths=C:\Tools\jdk-21` (system `JAVA_HOME` remains `C:\Tools\jdk-25`) | PASS |
| `Android SDK` | Platform `37` | `C:\Android\Sdk\platforms\android-37.0` (rev 2); User `ANDROID_HOME` & `ANDROID_SDK_ROOT` set to `C:\Android\Sdk` | PASS |
| `Android NDK` | `30.0.14904198 rc1` | `C:\Android\Sdk\ndk\30.0.14904198` | PASS |
| `CMake` | `3.22.1` | `C:\Android\Sdk\cmake\3.22.1` | PASS |
| `Node.js` / `npm` | `22+` | `v24.11.1` / `npm 11.6.2` | PASS |
| `Python` | `3.10+` | `3.14.0` | PASS |
| `adb` | Any current | `1.0.41` (`37.0.1` in `C:\Android\Sdk\platform-tools`) | PASS |
| `cargo` / `cargo-ndk` | Phase 3 only (gated) | `rustup` present, no toolchain installed (intentionally deferred until Phase 3 gate) | DEFERRED |
| Local tModLoader ref | Terraria `1.4.4.9` / tML `2026.09.3.1` | `C:\Program Files (x86)\Steam\steamapps\common\tModLoader` (`1.4.4.9+2026.09.3.1`) | PASS |
| CoreCLR runtime archive | `10.0.4` | `android/app/src/main/assets/runtime/dotnet.tar.xz` verified by `check-runtime.ps1` | PASS |

---

## 3. Baseline Build Verification Status — ALL GREEN

- `.\scripts\build\prepare-game-references.ps1 -TmlRoot "C:\Program Files (x86)\Steam\steamapps\common\tModLoader"` → **PASS** (compile-only refs staged in gitignored `build/game-references/`).
- `.\scripts\checks\check-runtime.ps1` → **PASS**.
- `.\scripts\checks\check-native-sources.ps1` → **PASS** (all 3 pinned native submodules verified).
- Managed build (`dotnet build MobileLauncher.slnx -c Release -m:4 "-p:DirectoryBuildPropsPath=C:\MTPort\managed\Directory.Build.props"`) → **PASS** (6 projects, 0 errors, 0 warnings).
- **Android ARM64 Debug APK (`:app:assembleDebug`)** → **PASS** (`BUILD SUCCESSFUL in 3m 59s`, RAM-safe `--max-workers=2` + `CMAKE_BUILD_PARALLEL_LEVEL=4`), output at `android/app/build/outputs/apk/debug/app-arm64-v8a-debug.apk`.
- **`.\scripts\checks\check-apk.ps1`** → **PASS** (all required `lib/arm64-v8a/*.so`, launcher/control/UI/runtime assets present, zero Terraria game resources packaged, `libmain` & converter `DT_NEEDED` closure verified).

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

## 5. Completed Changes in Session 0

- Forked `FireworkSky/tML-Pocket-Launcher` → `Khuraie/tML-Pocket-Launcher`, cloned into `c:\MTPort`, configured `upstream`, branched `opt/perf` off `main`, initialized all submodules recursively.
- Installed portable Temurin JDK 21 (`C:\Tools\jdk-21`), configured `ANDROID_HOME=C:\Android\Sdk`, installed NDK `30.0.14904198 rc1` and Android SDK Platform `37.0` (rev 2).
- Verified clean end-to-end baseline ARM64 debug APK build + `check-apk.ps1` pass.
- Authored `docs/PERF_PLAN.md` (atomic tickets `P0.1`–`P3.2` + zero-code Snapdragon 8 Gen 2 / MagicOS tweaks) and `docs/HANDOFF.md`.
- Zero source/code edits made in Session 0.

---

## 6. Next Session Entry Point

- **Exact Next Ticket:** `P0.1` — *CoreCLR Diagnostics Port, Profiling Capture Script & Native Crash Signal Breadcrumbs* (see `docs/PERF_PLAN.md`).
- **Pre-flight in Next Session:** Read `docs/HANDOFF.md` and `docs/PERF_PLAN.md`, run `git status` and `git submodule status`, then execute **only `P0.1`**.
