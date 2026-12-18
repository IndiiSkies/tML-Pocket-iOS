#!/usr/bin/env bash
set -euo pipefail
root=$1
runtime=$2
output=$3
case "$runtime" in
    ios-arm64) sdk=iphoneos; target=arm64-apple-ios16.0 ;;
    iossimulator-arm64) sdk=iphonesimulator; target=arm64-apple-ios16.0-simulator ;;
    *) exit 2 ;;
esac
mkdir -p "$(dirname "$output")"
xcrun --sdk "$sdk" clang++ -std=c++20 -fvisibility=default -target "$target" \
    -isysroot "$(xcrun --sdk "$sdk" --show-sdk-path)" -I "$root/include" \
    -c Native/DiscordPresence.cpp -o "$output.o"
xcrun --sdk "$sdk" libtool -static -o "$output" "$output.o"
