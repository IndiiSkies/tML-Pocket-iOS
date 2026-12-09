#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT
dotnet run --project scripts/test-pocket-launcher/TestPocketLauncher.csproj -c Release -- "$temp/state.json"
xcrun swiftc Native/Launcher/LauncherModels.swift scripts/test-pocket-launcher/DecodeSnapshot.swift -o "$temp/decode"
"$temp/decode" "$temp/state.json"
