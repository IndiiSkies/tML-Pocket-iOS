#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
runtime=${1:?Expected runtime identifier}
output=${2:?Expected output framework path}
case "$runtime" in
    ios-arm64) sdk=iphoneos; target=arm64-apple-ios16.0 ;;
    iossimulator-arm64) sdk=iphonesimulator; target=arm64-apple-ios16.0-simulator ;;
    iossimulator-x64) sdk=iphonesimulator; target=x86_64-apple-ios16.0-simulator ;;
    *) echo "Unsupported runtime: $runtime" >&2; exit 2 ;;
esac
mkdir -p "$output/Modules/PocketLauncher.swiftmodule"
catalog="$(mktemp -d)"
trap 'rm -rf "$catalog"' EXIT
python3 scripts/generate-launcher-catalog.py \
    Native/Launcher/{PocketLauncherLanguage,PocketLauncherView,PocketAppearance,PocketAbout,PocketWorkshopView,PocketNativeEditor,CampfireSplash}.swift PocketLauncherViewController.cs \
    > "$catalog/LauncherCatalog.swift"
xcrun --sdk "$sdk" swiftc -parse-as-library -swift-version 5 -O \
    -target "$target" -sdk "$(xcrun --sdk "$sdk" --show-sdk-path)" \
    -module-name PocketLauncher -emit-library -emit-module \
    -emit-module-path "$output/Modules/PocketLauncher.swiftmodule/$target.swiftmodule" \
    -Xlinker -install_name -Xlinker @rpath/PocketLauncher.framework/PocketLauncher \
    -framework SwiftUI -framework UIKit \
    Native/Gameplay/*.swift Native/Launcher/PocketRadialGesture.swift Native/Launcher/PocketRadialOverlay.swift Native/Launcher/PocketDrawnArtwork.swift Native/Launcher/PocketRawImage.swift Native/Launcher/PocketTexturePack.swift Native/Launcher/PocketTextureManifest.swift Native/Launcher/PocketNativeEditor.swift Native/Launcher/PocketControlLayers.swift Native/Launcher/PocketControlSkin.swift Native/Launcher/PocketWorkshopView.swift Native/Launcher/LauncherModels.swift Native/Launcher/LauncherBridge.swift Native/Launcher/PocketAbout.swift Native/Launcher/PocketAppearance.swift Native/Launcher/CampfireSplash.swift Native/Launcher/PocketLauncherView.swift Native/Launcher/PocketLauncherLanguage.swift "$catalog/LauncherCatalog.swift" \
    -o "$output/PocketLauncher"
cat > "$output/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>PocketLauncher</string>
<key>CFBundleIdentifier</key><string>com.ralaunch.launcherui</string>
<key>CFBundleName</key><string>PocketLauncher</string>
<key>CFBundlePackageType</key><string>FMWK</string>
<key>CFBundleShortVersionString</key><string>1.0</string>
<key>CFBundleVersion</key><string>1</string>
<key>MinimumOSVersion</key><string>16.0</string>
</dict></plist>
PLIST
