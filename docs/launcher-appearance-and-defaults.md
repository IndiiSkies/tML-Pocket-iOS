# TMLPocket launcher defaults, appearance and identity

The current private launcher is named **TMLPocket**, bundle ID `com.ral.tmlpocketios`. It remains v0.1.27/build 48 over the pinned XR43 engine; this does not rename or replace the frozen Ather2D release IPAs.

The icon is the unmodified 1024 × 1024 white cog/tree PNG from upstream `docs/branding/tml-pocket-launcher/current/pocket-launcher-1024.png`, also used for the launcher brand image. Existing notices continue to cover upstream artwork.

## Downloads, controls and imports

Steam Workshop and SGKoi downloads use `InstallDownloaded`, which validates the package and enables it through the existing dependency-aware selection transaction. Installed requirements enable together, unrelated selections remain intact, and missing requirements produce a visible error instead of enabling a broken dependency graph. Local imports use the same dependency-aware enabling through `InstallImported`. Re-importing a disabled mod enables it again; installed required launcher patches are retained in `enabled.json`.

New input profiles default to Pocket controls. Explicit saved Original controls choices and their separate layouts remain intact. Automatic and JITless can be selected for all games. JIT remains limited to the existing Legacy backend and requires the appropriate device build/helper; this change does not claim JIT support for modern engines.

Local mod import no longer silently ignores a vanilla selection: it selects the sole installed tML target or asks which tML installation to use. The picker accepts generic items (including unknown `.tmod` UTIs), then validates `.tmod` content, hash, identity and loader compatibility. Files in the app's own container do not need a security-scope grant; real access failures are reported by coordinated reading. The same access correction applies to local game-folder import. Required launcher patches cannot be replaced by importing an alternate filename.

## Native appearance

SwiftUI uses the source colors, theme modes and material styles from `styles.css`, `tml-theme.css`, `liquid-glass.css` and `liquid-material.css`: Terraria, Glass and Liquid Glass. UIKit/SwiftUI provide native materials; iOS 26 uses native Liquid Glass with a material fallback on older iOS. Tint, material strength, highlights and transparency are adjustable. Native glass manages refraction/dispersion rather than recreating the source browser SVG shader.

The navigation follows `launcher-layout.css`, `navigation.css` and `handheld.css`: compact landscape uses an 82-point rail without a brand tile; wider layouts use the source rail sizes. Glass selection uses a pill; Terraria selection retains its source rim. Navigation is not drawn as an outlined settings panel. Header titles and tabs use compact source spacing; narrow screens place tabs beneath the header. Portrait keeps bottom navigation. Decorative surfaces do not participate in hit testing, and selection no longer uses a shared moving geometry layer.

Backgrounds support theme default, the original 55%-lightened custom-tint gradient, coordinated local image import and muted looping local video. Imported media is stored in Application Support; video pauses when the UIKit application becomes inactive, when launching, or with motion disabled. Custom GIF/WebP loading art is decoded with ImageIO and animated through a UIKit image view so it can continue during managed startup. Reduce Motion uses the still frame. The default remains the original eight-frame campfire, and restoration/removal are available in Appearance.

Imports validate before replacing existing artwork. Images/animations are limited to 20 MB; video to 256 MB. Background images are downsampled to 2048 px and loading frames to 256 px, with a 240-frame limit. Native file errors appear on screen.

## Identity and signing

Changing bundle ID creates a separate iOS sandbox. The existing simulator app was saved/exited and retained. Its data was copied into TMLPocket with all 14 player/world/mod hashes verified. This is a simulator migration, not a claim that a new physical-device app can automatically read another app's private sandbox. Existing Keychain service/group compatibility is retained under the same developer team.

The available wildcard development profile signs the new ID and covers **20 devices**. The previous app-specific profile covered 22 and cannot sign the new bundle ID; two newer device registrations need a refreshed compatible profile. The channel manifest records both profiles and this coverage difference, rather than treating the old profile as compatible. Previous signed IPAs remain untouched.

## Validation

Managed fixtures cover downloaded-mod enabling and re-download, preservation of prior selection, dependency enabling, local import enabling and required-patch preservation, Pocket-control defaults and explicit-choice preservation, plus the existing Workshop/resource/world regression suite. Simulator/device builds pass. Native media tests execute the actual Swift importer for image downsampling, GIF/WebP frame decoding, video validation, invalid-file preservation and removal. A failed video test exposed extensionless temporary files; validation now uses a movie extension. Live simulator checks confirmed the compact rail/header, theme switching to Liquid Glass, enabled Automatic/JITless runtime choices, and native Files picker presentation. XCTest accessibility queries confirmed selected navigation destinations; its captures during rotation were unreliable, so final visual checks used the visible Simulator window. Live UI evidence and import/navigation checks are recorded under `.artifacts/launcher-validation/tmlpocket-*` and `/tmp/tmlpocket-ui`.

Final navbar build: `dist/TMLPocket-0.1.27-48-launcher-navigation.ipa`; simulator and device compilation pass, frozen-runtime package verifier passes. This was superseded by the verified local-import fix below.

## Verified local mod import (2026-12-11)

The mod picker now requests an import copy (`asCopy: true`) instead of opening the original document in place. An explicitly retained `UIDocumentPickerDelegate` forwards the selected URL array into the existing validated installer and remains alive until processing completes. Cancellation releases the picker state; errors are presented by filename and successful imports refresh Installed immediately.

In the visible Simulator, selecting `AAA.tmod` and pressing Open dismissed Files, reported **Imported 1 of 1 mods**, and displayed **TMLPocket Import Smoke** in Installed under its internal identity, `TMLPocketImportSmoke.tmod`. The installed 399 bytes matched the source SHA-256 `a6acd425ef2e1695542dbe022f0d3eb0a2533963adc70d9fca5a9172164b1fab`. Re-importing that file together with `AAB-invalid.tmod` reported **Imported 1 of 2 mods** and the explicit invalid-TMOD error. The valid file stayed identical, no invalid mod was installed, and no `.import-*` staging files remained. Test files were removed afterward; user mods/saves and required patches were preserved. These checks validate installation, not gameplay loading of the metadata-only test fixture.

Simulator and device builds pass. The packaged fix is `dist/TMLPocket-0.1.27-48-local-import.ipa`; the existing 20-device signing coverage remains unchanged.

## Local imports enabled by default

`GameLibrary.ImportMod` now calls `InstallImported`, sharing the downloaded-mod enable transaction. Successful local imports and re-imports are enabled automatically with their installed required dependencies; an enable failure reports that the package was imported but could not be enabled. Unrelated selection is preserved and installed protected launcher patches, including PocketUIBridge, are retained in `enabled.json`.

The simulator Files import completed with the test mod's switch on and persisted `["PocketUIBridge", "TMLPocketImportSmoke"]`. The test fixture and its selection were removed afterward, retaining PocketUIBridge. Managed tests cover re-import of a disabled mod, existing selections, dependencies, and bridge preservation. Simulator/device builds and the frozen-runtime package verification pass. Package: `dist/TMLPocket-0.1.27-48-import-enabled.ipa`.

## Completed appearance verification (2026-12-11)

Compared the actual Android launcher CSS and animation store with the native implementation. Corrected Glass dark tokens, Liquid edge opacity, Terraria star colors and 155-degree gradient stops, the 130-degree tint gradient, and image/tint readability washes. Native materials remain the platform equivalent of the browser glass shader.

Visible simulator checks covered Terraria, Glass and Liquid Glass in light/dark modes; System mode; image, tint and looping video backgrounds; GIF and WebP selection and changing frames; motion-off still frames; original campfire restoration; invalid animation errors; portrait and both landscape orientations. Removed the unused 59-point safe-area margin opposite the cutout while preserving cutout clearance and the upstream 82-point compact rail. Native menus now follow the selected theme.

The media picker imports a copy through a retained UIKit document-picker delegate, fixing selection that previously stalled. UIKit application lifecycle notifications keep background video playing in the native host. UIKit image-view playback fixes custom animation first-frame freezes. The campfire uses the source eight frames over 960 ms and source emblem sizing. The preview dismiss control no longer overlaps a profile badge.

Native media regression checks passed image downsampling and alpha preservation, GIF/WebP decoding, video validation, invalid-file preservation, cleanup, playback beyond one cycle and motion-off stopping. Simulator/device builds pass. Tests restored System/Liquid Glass/default background/original campfire with motion enabled and removed generated fixtures; game saves, mods and the required bridge were retained.

Verified package: `dist/TMLPocket-0.1.27-48-appearance-verified.ipa` (51,503,266 bytes). Frozen XR runtime/download-only package verification passes.

Portrait navigation anchors its controls to the physical bottom edge rather than the home-indicator safe-area boundary. In portrait upside down it keeps controls above the bottom cutout and fills that reserved strip with the navigation theme color. Landscape cutout handling remains separate.

Bottom-edge follow-up: the completed launcher-level inversion now supports upside-down use on notched iPhones, whose native scene excludes this orientation ([Apple TN3192](https://developer.apple.com/documentation/technotes/tn3192-migrating-your-app-from-the-deprecated-uirequiresfullscreen-key)). The launcher window rotates, including native pop-up menus, with UIKit retaining touch coordinate conversion. The transform resets before gameplay and when disconnecting. Entering inversion from landscape requests portrait scene geometry first. The effective top/bottom inset difference is swapped for this fallback, keeping the entire navigation button row above the physical cutout. Native upside-down scenes on supported devices retain their normal handling.

Visible iPhone 16 Simulator verification covered normal portrait, inverted portrait, both landscape directions, landscape directly into inversion, navigation taps and native pop-up menu selection. Terraria, Glass and Liquid Glass fill the bottom notch strip. The landscape rail uses its same material through the leading/top/bottom safe-area strips, avoiding the former abrupt boundary beside the notch. Normal portrait remains flush to the physical bottom. The original theme selection was restored after checks.

Verified rotation package: `dist/TMLPocket-0.1.27-48-navbar-rotation.ipa` (51,886,501 bytes). Simulator and device builds pass; frozen XR download-only package validation passes. Existing save/mod hashes are unchanged.
