#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT
xcrun swiftc Native/Launcher/PocketRadialGesture.swift Native/Launcher/PocketRawImage.swift Native/Launcher/PocketTextureManifest.swift scripts/test-pocket-textures/main.swift -o "$temp/check"
"$temp/check"
