#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
parity_dir=$(mktemp -d -t gameplay-parity)
trap 'rm -rf "$parity_dir"' EXIT
dotnet run --project scripts/test-gameplay-parity/Reference.csproj -c Release > "$parity_dir/reference.json"
xcrun swiftc Native/Gameplay/PocketMobileGeometry.swift Native/Gameplay/PocketInterfaceProfile.swift Native/Gameplay/PocketInventoryLayout.swift scripts/test-gameplay-parity/main.swift -o "$parity_dir/check"
"$parity_dir/check" "$parity_dir/reference.json"
xcrun swiftc Native/Gameplay/PocketMobileGeometry.swift Native/Gameplay/PocketInterfaceProfile.swift Native/Gameplay/PocketMobileSelectionState.swift scripts/test-gameplay-parity/input/main.swift -o "$parity_dir/input"
"$parity_dir/input"
if [[ ${1:-} == --with-game-fonts ]]; then
    font_dir=${2:-.artifacts/gameplay-fonts}
    dotnet run --project scripts/test-gameplay-parity/fonts/ReferenceFonts.csproj -c Release -- "$font_dir" > "$parity_dir/fonts.json"
    xcrun swiftc Native/Gameplay/PocketMobileGeometry.swift Native/Gameplay/PocketInterfaceProfile.swift Native/Gameplay/PocketSelectionScene.swift Native/Gameplay/PocketMobileSelectionState.swift Native/Gameplay/PocketBitmapFont.swift scripts/test-gameplay-parity/fonts/main.swift -o "$parity_dir/fonts"
    "$parity_dir/fonts" "$parity_dir/fonts.json" "$font_dir"
fi
xcrun swiftc Native/Gameplay/PocketSourceControlsTransport.swift Native/Gameplay/PocketTouchEditorLayout.swift Native/Gameplay/PocketGameplayTransport.swift Native/Gameplay/PocketSettingsScene.swift Native/Gameplay/PocketMobileGeometry.swift Native/Gameplay/PocketInterfaceProfile.swift Native/Gameplay/PocketSelectionScene.swift Native/Gameplay/PocketMobileSelectionState.swift scripts/test-gameplay-parity/transport/main.swift -o "$parity_dir/transport"
"$parity_dir/transport"
dotnet run --project scripts/test-gameplay-parity/bridge/Bridge.csproj -c Release

xcrun swiftc Native/Gameplay/PocketMobileGeometry.swift Native/Gameplay/PocketInterfaceProfile.swift Native/Gameplay/PocketMobileSelectionState.swift Native/Gameplay/PocketSelectionScene.swift Native/Gameplay/PocketMenuInput.swift Native/Gameplay/PocketSettingsScene.swift Native/Gameplay/PocketTouchEditorLayout.swift Native/Gameplay/PocketTouchEditorScene.swift Native/Gameplay/PocketTouchEditorProperties.swift Native/Gameplay/PocketTouchEditorState.swift Native/Gameplay/PocketCustomControlValidation.swift scripts/test-gameplay-parity/editor/main.swift -o "$parity_dir/editor"
"$parity_dir/editor"

xcrun swiftc Native/Gameplay/PocketMobileGeometry.swift Native/Gameplay/PocketInterfaceProfile.swift Native/Gameplay/PocketInterfaceEditorState.swift Native/Gameplay/PocketInterfaceGestures.swift Native/Gameplay/PocketMobileSelectionState.swift Native/Gameplay/PocketMenuInput.swift Native/Gameplay/PocketSettingsScene.swift Native/Gameplay/PocketSelectionScene.swift scripts/test-gameplay-parity/interface-editor/main.swift -o "$parity_dir/interface-editor"
"$parity_dir/interface-editor"

dotnet run --project scripts/test-gameplay-parity/inventory-bridge/InventoryBridge.csproj -c Release

dotnet run --project scripts/test-gameplay-parity/touch-bridge/TouchBridge.csproj

dotnet run --project scripts/test-gameplay-parity/target-lock/TargetLock.csproj -c Release

dotnet run --project scripts/test-gameplay-parity/teams/Teams.csproj -c Release

python3 scripts/test-gameplay-parity/pause-handoff/generate.py
dotnet run --project scripts/test-gameplay-parity/pause-handoff/PauseHandoff.csproj -c Release
