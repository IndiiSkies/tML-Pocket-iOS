# Native pause menu handoff

The original Terraria options menu could render while the native presenter waited for its next bridge snapshot/ownership lease. `DrawNativeOptions` previously suppressed that draw only after UIKit acknowledged ownership.

`NativePauseHandoff.cs` reserves native pause drawing synchronously, before opening options, for the existing source-based native UI. The normal native lease then takes over. The reservation expires after two seconds if presentation fails, retaining the existing vanilla fallback. Explicit native-page requests, disabled Pocket controls, title screens and closed options do not suppress vanilla drawing. Resume clears the reservation. No menu artwork, geometry or Android source behavior is redesigned.

All three bundled bridge families include the connector: legacy 0.11, Terraria 1.4.3 and modern 1.4.4. Existing automatically prepared releases receive a separate integrity-checked pause-only bridge cache. The updater copies four connector methods and reserves the existing options-opening paths; it retains each release's inventory/crafting/team implementations and runtime hooks. It validates target member references through the existing bridge preparation pipeline. Original preparation markers and private base packages stay intact; missing or corrupt upgrade caches regenerate.

## Validation

- Shared first-frame fixture executes the actual draw/open source methods, including drawing inside `Open` before native acknowledgement. It covers reservation, timeout, lease takeover/expiry, native fallback, closed options and disabled controls.
- Cached-release fixture adapts pre-fix packages for 0.11.8.10, 2022.9.48.2 and 2026.10.3.1, validates and JITs the changed methods, verifies inventory/crafting/team IL and runtime hashes remain unchanged, and checks reuse and corrupt-cache recovery.
- Existing gameplay parity, host bridge and modern runtime checks pass. Simulator and device builds complete with existing trim warnings.
- Live iPhone 16 simulator with installed tML 2026.3.3.0: actual settings-button input opens the existing native pause UI. A 2,579-frame recording contains no detected original vanilla options panel; the detector recognizes the prior vanilla screenshot as its positive control. The contact sheet shows the transition to the native panel. This is live coverage of that installed version, not a claim that every historical release or physical device was exercised.
- User progress was saved before testing; all 12 checkpoint player/world files and original configuration were restored after Save & exit. Mods were preserved and the required bridge remains enabled. The final simulator app was installed afterward.
- Signed download-only IPA passes the frozen XR43 runtime verifier and remains below 300,000,000 bytes; no game downloads are bundled. Existing IPAs are preserved.

Local evidence is under `.artifacts/launcher-validation/pause-handoff-xctest`; regression/build logs use the `pause-` prefix in its parent directory.
