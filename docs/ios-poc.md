# tML Pocket iOS (Milestone 2)

This is the iOS (`arm64`, iOS 15+) port of **tML Pocket Launcher** for running **tModLoader** on iPhone and iPad using:

- **.NET 11.0.0 CoreCLR (`ios-arm64`)** (`libcoreclr.dylib` + `libclrjit.dylib` RyuJIT, with CoreCLR interpreter fallback)
- **MonoMod 1.4 (`IosSystem`)** backed by signed W^X-safe native helpers in `libmain.dylib` (no `/tmp` dylib drops)
- **SDL3 + `sdl2-compat` + FNA3D (native Metal via SDL_GPU + MojoShader MSL) + FAudio (CoreAudio)**
- **Full React `ui/launcher` in `WKWebView`** bridged to `window.LauncherNative` (official GitHub tModLoader release downloader, mod & modpack manager, built-in patch toggles, local file browser, settings) + floating **`iOS JIT ●/○`** pill opening the native Diagnostics, Self-Test, Document Picker ZIP/`.tmod` importer, and 1-tap log export sheet

---

## 1. Building the `.ipa` on GitHub Actions (No Mac Required)

1. Push the branch containing `ios/`, `managed/MobileLauncher.Ios/`, and `.github/workflows/ios-build.yml` to GitHub.
2. Open **Actions -> Build iOS PoC IPA -> Run workflow**.
3. Wait for the `macos-15` job to finish (~6–10 minutes on first run; faster once the `.NET 11.0.0` runtime cache warms).
4. Download the **`tMLPocket-ios-poc-ipa`** artifact and unzip it to get **`tMLPocket-ios-unsigned.ipa`**.

---

## 2. Sideloading & Enabling JIT (Friend Testing Instructions)

### Option A: SideStore / AltStore + StikDebug (Recommended for stock iOS 17–26)
1. Sideload `tMLPocket-ios-unsigned.ipa` using **SideStore**, **AltStore**, or **LiveContainer**.
2. Install **StikDebug** (or **StikJIT**) + **LocalDevVPN** with your device's `.mobiledevicepairing` file.
3. Turn on LocalDevVPN, open **StikDebug**, and launch **tML Pocket** with JIT attached.
4. Confirm the top banner inside tML Pocket turns green: **`JIT: ACTIVE (CS_DEBUGGED)`**.

### Option B: TrollStore / Jailbreak
1. Install `tMLPocket-ios-unsigned.ipa` directly in TrollStore (the ad-hoc bundle already includes `get-task-allow` and `com.apple.developer.kernel.increased-memory-limit`).
2. Enable JIT for `tML Pocket` (or launch via TrollStore JIT enabler).

---

## 3. Two-Stage Test Checklist (Send Logs Back!)

### Stage 1: Runtime & Metal Self-Test (No Game Files Needed)
1. Launch **tML Pocket** with JIT enabled.
2. Note the **RAM Budget** line (e.g. `Available / Physical GB`) and confirm `JIT: ACTIVE`.
3. Tap **Run Runtime & Metal Self-Test**.
4. Verify every stage prints `[PASS]`:
   - `Native bridge` (display pixels + thermal state)
   - `MonoMod IosSystem hook` (`baseline=21 -> hooked=121 -> restored=21`)
   - `SDL2-compat/SDL3 init` (`video=uikit, audio=coreaudio`)
   - `FNA3D loaded` + `FNA3D Metal device created`
   - `FAudio loaded`
5. If **MonoMod** or **CoreCLR** crashes or fails on your iOS version/chip:
   - Re-open the app, switch **`W^X: RWX (0)`** <-> **`W^X: Dual-Map (1)`**, and re-run Self-Test.
   - You can also test **`Interpreter (No JIT)`** to isolate JIT vs. runtime issues.
6. Tap the **Share** icon (top right) or **Copy Logs to Clipboard** and send the full report back!

### Stage 2: Booting tModLoader
1. Supply your legally owned **tModLoader** release and **Terraria `Content`** folder in either of two ways:
   - **In-app:** Tap **Import tModLoader .zip** and **Import Terraria Content .zip**.
   - **Apple Files app:** Open **Files -> On My iPhone -> tML Pocket -> games/** and place:
     - `games/tmodloader/tModLoader.dll` (and its `Libraries/` folder)
     - `games/terraria/Content/Images/` (and the rest of `Content/`)
2. Tap the **Refresh** button (top right) until both show `READY`.
3. Tap **Launch tModLoader**.
4. If it crashes or stalls during load, re-open the app and tap **Share** — the exported report automatically appends the tail of `userdata/dotnet-runtime.log`.

---

## Known Limits
- Steam/GOG store downloaders and Steam Workshop integration are not yet wired on iOS (supply official tModLoader via the built-in GitHub release downloader or ZIP import, Terraria `Content` via ZIP import / Apple Files, and mods via `.tmod` import / Apple Files).
- Touch controls & performance/fullscreen patches (`MobileLauncher.Patches.dll` / `MobileLauncher.Gameplay.dll`) are bundled automatically when CI fetches official tML compile-only references; UIKit touch controls render procedurally without requiring Android Terraria APK sprite extraction.
- On devices without `com.apple.developer.kernel.increased-memory-limit` (e.g. free Apple ID sideloading), iOS Jetsam may cap RAM around ~1.4–2.5 GB; use **`Perf: Low-RAM`** and **`Scale: 80%` / `65%`** in the **`iOS JIT`** sheet (or Settings -> Managed Memory / Render Resolution) when testing modded setups.
