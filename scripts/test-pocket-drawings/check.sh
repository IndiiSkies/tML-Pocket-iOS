#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
binary=$(mktemp -t pocket-drawings)
trap 'rm -f "$binary"' EXIT
xcrun swiftc Native/Launcher/PocketDrawnArtwork.swift Native/Launcher/PocketTextureManifest.swift scripts/test-pocket-drawings/main.swift -o "$binary"
"$binary"
