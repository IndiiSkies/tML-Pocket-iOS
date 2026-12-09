# Native Pocket launcher

The app now opens `PocketLauncherViewController`, which embeds a SwiftUI
`UIHostingController`. The interface is rebuilt from Pocket's retained React
sources: the tModLoader palette, star background, forest cover, navigation rail
and compact bottom navigation, dashboard, launch dock, edition cards, Mods,
Controls and Settings. The original art and exported wordmark are bundled as
images. React, JavaScript and a web view are not used to render this launcher.
The existing About information screen still opens its existing web content.

## Backend connections

Swift sends an action through a C callback to the managed controller. The managed
adapter accepts only refresh, folder import, game selection, launch, local mod
import, per-game setting changes, supported runtime selection and About. It
validates game IDs and setting values before calling existing APIs. File paths
from the UI are never used as action destinations.

- The library, bundled-game preparation and Files folder picker use `GameLibrary`.
- Launch uses the existing `GameRuntime.Run` and `InputProfile`, including the
  current compatibility behavior, orientation request and window restoration.
- Import Mods accepts local `.tmod` files through `GameLibrary.ImportMod` for a
  selected prepared game. Enable those mods inside the game; the launcher does
  not expose fake installed-mod metadata or enable lists.
- Controls, touch/controller bindings and display settings use the existing
  per-game profile file and SDL binding validation. Render-scale presets and
  custom 0.5–3.0 values keep the existing storage format. Game-specific settings
  only appear for games that support them.
- Legacy profiles expose and persist both JITless and JIT. Device builds include
  the original staged CoreCLR backend when available; the existing Mac helper
  still enables JIT. Simulator builds retain the preference and explain why JIT
  execution requires a physical device. They never silently launch JITless for
  a JIT-selected profile.
- The original visual control editor is available from Controls. Diagnostics
  reads and shares existing game logs. Installed mods lists real local files;
  enable/configuration, Mod Browser and ModPacks remain available in the game.
- Theme and motion preferences are stored natively. Reduce Motion is respected.
- Starting a game displays Pocket's full-screen campfire splash. Its original
  eight-frame pixel strip runs as a native Core Animation contents animation
  (960 ms per loop), including while managed startup is busy. Launcher motion
  preferences and Reduce Motion stop the fire on its first frame. The overlay
  uses the real launch message; it does not invent ownership checks, progress
  percentages or log access. The existing launch-return/failure path clears it.

Native store accounts, downloads, Workshop, package/ZIP conversion, launcher-only
dependency/pack management, optional patches, custom backgrounds, renderer plugins and other missing
features display `[not implemented]`. Those surfaces do not call Pocket services
or substitute an unrelated operation. Import folder is a separate supported
action; a Steam/GOG resource-import card is not connected to folder import.

## Build and signing

Local debug builds can embed the existing pinned Terraria 1.3 Preview payload.
Run `python3 scripts/prepare-debug-preview.py --source /path/to/pinned-preview.ipa --cache`
once. The source must match the Preview archive hash and pass baseline
verification. It is copied into ignored `.artifacts/debug-preview`; game files
are never added to Git. Subsequent local builds automatically include that
payload. `-p:RALIncludeBundledPreview=false` explicitly builds without it.

On first run, the existing bundled-game installer prepares the local copy without
replacing existing game folders or saves. The launch dock defaults to the bundled
profile, labeled **tModLoader preview**, unless the user explicitly selected
another installed game. Launch calls the same existing `GameRuntime.Run` directly;
no store login, separate Terraria download or manual import is required.

For an already-built bundled debug app, run
`python3 scripts/package-preview-prerelease.py --debug-bundled --app /path/to/RotatingArtLauncher.iOS.app --output dist`.
This creates a separate `-swiftui-debug-bundled.ipa`, refuses to overwrite an
existing artifact, and checks the pinned runtime/assets and 300,000,000-byte
limit. It supports the existing JITless build as well as a dual-runtime build.
The archived source IPA and Ather2D release artifacts stay unchanged.

The bundled debug follow-up was verified with all 16,351 staged files in the
device app. The packaged IPA passed `verify-legacy-baseline.py`. On a simulator,
the existing installer automatically created the local Terraria 1.3 game folder;
the dashboard showed 3 / 3 ready and selected **tModLoader preview** with Launch
available, without using the import flow. Physical-device gameplay remains a
separate check after sideloading the debug IPA.

Use the existing `bash scripts/build-ios.sh <runtime>` entry point. The project
automatically runs `scripts/build-swift-launcher.sh` before native reference
resolution to compile `PocketLauncher.framework` for the same architecture and
platform as the managed app. SwiftUI requires the existing iOS 16 minimum.
Device, arm64 simulator and x64 simulator targets are supported by the build
script. Only device arm64 and simulator arm64 were compiled during this change.

The Swift exports are public C symbols and callbacks remain rooted for their
native lifetime. Snapshots use System.Text.Json source generation, avoiding
reflection-dependent serialization in the trimmed iOS app. Disconnect removes
the callback before its managed context is freed. Unchanged snapshots are not
republished by the runtime-status timer; images use UIKit's image cache.

Packaging signs nested frameworks before the app. An unsigned simulator build
(`EnableCodeSigning=false`) also needs its runtime dylibs and framework signed
before installation; signing only the outer `.app` is insufficient. The simulator
checks used a temporary copy outside the Documents sync folder to avoid Finder
metadata being reattached while signing.

XR baseline/channel manifests, runtime/game code, native graphics code and
existing game content are unchanged. No original archive or Ather2D release IPA
has been overwritten. This change does not claim a performance benchmark or a
new device-qualified game build.

## Validation

Run `bash scripts/test-pocket-launcher/check.sh` for the managed-to-Swift wire
contract test. It serializes with reflection disabled and compiles a Swift
decoder against the production models, checking game selection IDs, Unicode,
settings and runtime state.

`scripts/test-pocket-launcher/fixture` is a synthetic .NET entry point with no
game code or assets. Build it, copy its DLL into a folder in a test simulator's
Documents, then use the app's Import folder picker. Launch writes
`launcher-smoke-result.txt` in the imported game directory. Changing an input
setting should update that folder's existing `.ios-controls.json` file.
This exercises the real Swift → managed callback → library/profile/runtime path.

On December 9, 2026, both arm64 iOS and arm64 simulator app builds completed.
The existing BCL/Newtonsoft trimming warnings remain; the new wire contract does
not depend on reflection. The JIT-conditional managed code also passed an isolated
compile check. The production packaging signer passed deep signature verification
with the new Swift framework. Sideloading entitlements were removed from the test
copy before simulator launch.

The iPad simulator check imported the synthetic fixture through the native folder
picker, launched it from the dock, returned to the launcher, and verified its
success marker on disk. Changing On-screen controls to Off in SwiftUI updated
the existing per-game profile file. iPad and phone layouts were inspected, as
were the game cards and the unavailable-feature labels. The custom-controls,
inventory-press and managed/native render-scale regressions passed.

Physical-device gameplay, HDR output and JIT activation still need device
validation after signing an appropriate private package. The UI uses native
menus, pickers and system fonts; platform typography and system sheets differ
from the browser version, and untranslated/unsupported features are labeled.

## Native Pocket controls port

Controls → Control system selects **Original controls** (the default) or
**Pocket controls** per game. Original bindings/layout remain in `CustomControls`;
Pocket uses `PocketCustomControls` in the same existing profile file. Switching
modes never migrates or overwrites the other layout.

Pocket's `defaultControls`, normalized placement and `ButtonSurface` appearance
fields are adapted to the native UIKit overlay/editor. The initial layout offers
move/aim sticks, jump, use, interact, aim mode, inventory, pause, heal, map,
grapple, mount and smart cursor using existing SDL bindings. Hold empty space to
add a keyboard/mouse hotkey button; tap a button to edit its key/label, duplicate
it, or change width, height, circle/rectangle shape, background opacity and colors.
Sticks expose appearance/size. Drag to move, remove through the Pocket control menu (× for Original controls), and restore from the
header. Appearance changes are applied in gameplay as well as the editor.
Save/close persists to the active mode's layout, including the in-game editor.

This is a native first port rather than a web view. Radial menus, custom polygon
and texture artwork, game HUD region editing and actions that depend on Pocket's
game patches remain `[not implemented]`. It does not load their game code or
change the pinned Terraria runtime.

### Pocket control skin

The Pocket mode now decorates its native controls with the upstream vector skin:
colored button bases, action glyphs, joystick ring and separate moving thumb.
`PocketControlSkin.swift` draws vector PDF layers with Core Graphics, owned by a
noninteractive Swift UIView behind the existing native hit targets. The editor
and gameplay use the same decoration, including button press highlights. Original
controls keep their original appearance. Each Pocket control's appearance sheet
selects Pocket skin or Custom colors; both choices are persisted per control.

The SVG sources are vendored beside the Swift renderer. Regenerate the 19 PDF
layers with `python3 scripts/export-pocket-control-art.py` (requires librsvg's
`rsvg-convert`). Source: Pocket commit `95b4588`, `touch-icons.svg` and selected
`interface-art.svg` groups. Notices are bundled in `Assets/PocketControls`.
No Pocket game assembly or game patch is required to draw these controls.
