# Launcher replacement

The active iOS application is RotatingartLauncher, imported from commit
`1f69e3d07df2a9c4c6f68a4cd8c95fdcac86a47a`. The other merge parent is the corrected
Khuraie-based tML-Pocket-iOS fork at `95b4588`. This deliberately replaces the
parent application's architecture rather than mixing the two game hosts.

Build `RotatingArtLauncher.iOS.csproj` with `bash scripts/build-ios.sh ios-arm64`.
The native build needs Xcode, the .NET 10 iOS workload, CMake and Ninja. Simulator
builds use `iossimulator-arm64` or `iossimulator-x64`. The active source, controls,
library, import path, compatibility code and companion are from RotatingartLauncher.

Pocket's React launcher UI, Swift launcher shell and store/Workshop services are
retained under `reference/pocket-launcher` for incremental porting. These are
reference sources, not a second executable app. The active project explicitly
compiles only root C# files; its resources do not include the reference tree.
The retained Swift shell calls Pocket native APIs which are intentionally absent.
It cannot be built or connected to our host without a future bridge implementation.

Pocket's game, gameplay patches, managed bootstrap, native game host, runtime,
Android app and original package/release workflows are excluded from this tree.
Its complete original tree remains accessible through the first merge parent.
No Pocket game binary or content is imported. The source launcher's existing
runtime integration remains intact; this is not a migration to Pocket's engine.

## Incremental feature work

The launcher UI has since been rebuilt in SwiftUI and connected to the existing
backend. See [native launcher notes](swiftui-launcher.md). The original Pocket
sources remain reference-only; their game host has not been adopted.

- Keep the current native launcher functional as each feature is ported.
- Compare Pocket's library/download interface with `LibraryViewController.cs`
  and `GameLibrary.cs`, then port individual import and library improvements.
- Port store authentication, downloads and Workshop support from the reference
  services behind explicit native launcher operations before exposing UI actions.
- Evaluate the React interface separately; adopting it requires a bridge to our
  library and runtime APIs. No Pocket game host should be introduced to enable it.
- Verify controls, settings, saved data and launch behavior on a device after each
  integration. Feature parity is future work, not a claim of this merge.

## Packaging boundaries

The Preview identity remains `com.ralaunch.tmltest`, v0.1.27/build 48, with the XR
build-43 baseline and approved extensions in `scripts/legacy-baseline.json`.
Ather2D release IPAs and the original source checkout are untouched.
Private packages must satisfy the existing 300,000,000-byte limit and baseline
verification. No local IPAs, game content, credentials or provisioning profiles
were copied into this checkout.

The imported Preview workflow is manual-only and uploads build artifacts; its
release-publishing job has been removed. It still requires the existing pinned
`preview-build-inputs/preview-base.ipa` private build input in the destination
repository. That asset has not been uploaded or configured by this merge.
Local archived packaging inputs likewise remain in the original checkout.
No IPA build, publication or device validation is implied by source integration.

`docs/replace-parent-integration.json` records provenance and the exact retained
Pocket files. Their license and third-party notices accompany the reference tree.

## Validation of this integration

- Managed iOS compile: `dotnet build RotatingArtLauncher.iOS.csproj -t:Compile -c Release -r iossimulator-arm64 -p:EnableCodeSigning=false` passed with zero warnings and errors. This does not link the native libraries or produce an IPA.
- Custom controls, inventory press and render-scale C# regression programs passed.
- Native render-scale Python checks passed.
- Retained Pocket files were compared byte-for-byte with their parent commit.
- Active root launcher C# files, baseline/channel manifests and project rules were compared byte-for-byte with the source checkout.
- Confirmed Pocket host/game directories and IPA files are absent, reference C# is excluded from compilation, and the Preview workflow has no push trigger or release-publishing job.
- The imported tree contains existing whitespace in source and third-party notices; the integration-specific changes pass whitespace checks.

Full native linking, IPA verification and device gameplay remain untested.
