#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
source_transport_dir=$(mktemp -d -t pocket-source-transport)
trap 'rm -rf "$source_transport_dir"' EXIT
xcrun swiftc -swift-version 5 Native/Gameplay/PocketSourceTransport.swift scripts/test-source-transport/main.swift -o "$source_transport_dir/check"
"$source_transport_dir/check"
dotnet run --project scripts/test-gameplay-parity/touch-bridge/TouchBridge.csproj -c Release
