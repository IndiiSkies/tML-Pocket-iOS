# Native About and licenses

The About settings tab follows the sections and row layout in the Android launcher's `ui/launcher/src/features/settings.tsx` (`About`) and the links in `domain/project.ts`. It uses native SwiftUI panels, links and disclosure controls.

The identity and version section describes **TMLPocket on iOS**, using the installed bundle name/version/build, bundle identifier, iOS version, selected game and runtime. FireworkSky's author, upstream GitHub repository/contributors/getting-started guide, community (QQ and Discord), issues, sponsorship and contribution URLs are retained from the reference source. Credits retain FireworkSky, Aalt-hy, yu/MobileJoystick and RotatingartLauncher attribution. The supporter's empty state follows the source.

The **About & licenses** button opens a native sheet. Its 18 documents come from this project's root `LICENSE`, bundled `Assets/Notices` files and the Pocket controls license notices. Text is read from the application bundle and supports selection, so it works offline. It does not use the Android UI's dependency license catalog or fetch a webpage. The old library's About entry point also uses this native license content; the former `ather2d.com/info` web view has been removed. The existing optional analytics implementation is separate and has not been changed by this work.

No new log viewer or log format is included. Existing log actions and storage are unchanged, as requested.

## Validation

Simulator and device builds pass. Visible Simulator checks verified landscape and portrait About layouts, all source sections/credits, opening the native license sheet, reading the full project GPL text and SteamKit2 LGPL notice, Back navigation and Done dismissal. Repository/community/support URLs match the reference source. The signed package contains all 18 displayed documents byte-for-byte from this checkout. Five existing save/mod hashes remain unchanged.

Package: `dist/TMLPocket-0.1.27-48-native-about.ipa` (51,941,401 bytes). Frozen XR/download-only package verification passes. Existing signing coverage is unchanged.
