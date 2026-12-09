#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT
xcrun swiftc Native/Launcher/PocketControlLayers.swift scripts/test-control-layers/main.swift -o "$temp/check"
"$temp/check"
