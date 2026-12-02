#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "${REPO_ROOT}"

BUILD_ROOT="${IOS_BUILD_ROOT:-${REPO_ROOT}/build/ios}"
NATIVE_BUILD="${BUILD_ROOT}/native"
RUNTIME_STAGE="${BUILD_ROOT}/runtime-stage"
MANAGED_STAGE="${BUILD_ROOT}/managed-stage"
PAYLOAD_DIR="${BUILD_ROOT}/Payload"
APP_DIR="${PAYLOAD_DIR}/tMLPocket.app"
IPA_PATH="${BUILD_ROOT}/tMLPocket-ios-unsigned.ipa"

JOBS="$(sysctl -n hw.ncpu 2>/dev/null || echo 4)"
IOS_SDK="$(xcrun --sdk iphoneos --show-sdk-path)"

echo "=== [1/6] Fetching .NET iOS ARM64 CoreCLR runtime ==="
bash ios/scripts/fetch-ios-runtime.sh "${RUNTIME_STAGE}"

echo "=== [2/6] Building managed assemblies (Host, Bootstrap, iOS, optional Patches/Controls) ==="
rm -rf "${MANAGED_STAGE}"
mkdir -p "${MANAGED_STAGE}/launcher/MonoMod.iOS"

dotnet publish managed/MobileLauncher.Host/MobileLauncher.Host.csproj \
    -c Release -o "${MANAGED_STAGE}/host-pub"
dotnet publish managed/MobileLauncher.Ios/MobileLauncher.Ios.csproj \
    -c Release -o "${MANAGED_STAGE}/ios-pub"

cp -f "${MANAGED_STAGE}/host-pub/MobileLauncher.Host.dll" "${MANAGED_STAGE}/launcher/"
cp -f "${MANAGED_STAGE}/host-pub/MobileLauncher.Bootstrap.dll" "${MANAGED_STAGE}/launcher/"
cp -f "${MANAGED_STAGE}/host-pub/MobileLauncher.Host.deps.json" "${MANAGED_STAGE}/launcher/" || true
cp -f "${MANAGED_STAGE}/host-pub/MobileLauncher.Host.runtimeconfig.json" "${MANAGED_STAGE}/launcher/" || true

cp -f "${MANAGED_STAGE}/ios-pub/MobileLauncher.Ios.dll" "${MANAGED_STAGE}/launcher/"
for dll in "${MANAGED_STAGE}/ios-pub"/*.dll; do
    base="$(basename "${dll}")"
    if [[ "${base}" != "MobileLauncher.Ios.dll" ]]; then
        cp -f "${dll}" "${MANAGED_STAGE}/launcher/MonoMod.iOS/${base}"
    fi
done

if [[ -f "${REPO_ROOT}/build/game-references/tModLoader.dll" ]]; then
    echo "Found compile-only game references; building MobileLauncher.Patches & MobileLauncher.Controls..."
    if dotnet build external/tML-Pocket-Patches/MobileLauncher.Patches.csproj -c Release -p:TargetFramework=net10.0 -o "${MANAGED_STAGE}/patches-pub"; then
        cp -f "${MANAGED_STAGE}/patches-pub/MobileLauncher.Patches.dll" "${MANAGED_STAGE}/launcher/"
    else
        echo "WARNING: MobileLauncher.Patches build failed; continuing without optional patches."
    fi
    if dotnet build managed/MobileLauncher.Controls/MobileLauncher.Controls.csproj -c Release -o "${MANAGED_STAGE}/controls-pub"; then
        cp -f "${MANAGED_STAGE}/controls-pub/MobileLauncher.Controls.dll" "${MANAGED_STAGE}/launcher/"
    else
        echo "WARNING: MobileLauncher.Controls build failed; continuing without optional touch overlay."
    fi
else
    echo "No build/game-references/tModLoader.dll found; building minimal vertical-slice PoC (Patches/Controls optional)."
fi

echo "=== [3/6] Cross-compiling iOS native stack (SDL3 Metal, sdl2-compat, FNA3D Metal, FAudio, libmain) ==="
cmake -S ios/native -B "${NATIVE_BUILD}" \
    -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_SYSTEM_NAME=iOS \
    -DCMAKE_OSX_SYSROOT=iphoneos \
    -DCMAKE_OSX_ARCHITECTURES=arm64 \
    -DCMAKE_OSX_DEPLOYMENT_TARGET=15.0 \
    -DCMAKE_MACOSX_RPATH=ON \
    -DCMAKE_INSTALL_NAME_DIR="@rpath"

cmake --build "${NATIVE_BUILD}" --target main FNA3D FAudio-shared SDL2 SDL3-shared -j "${JOBS}"

echo "=== [4/6] Assembling tMLPocket.app bundle and normalizing @rpath install names ==="
rm -rf "${PAYLOAD_DIR}" "${IPA_PATH}"
mkdir -p "${APP_DIR}/Frameworks" "${APP_DIR}/runtime/bcl" "${APP_DIR}/launcher"

# Copy CoreCLR native dylibs + BCL
cp -f "${RUNTIME_STAGE}/native/"*.dylib "${APP_DIR}/Frameworks/"
cp -f "${RUNTIME_STAGE}/bcl/"*.dll "${APP_DIR}/runtime/bcl/"

# Copy managed launcher + MonoMod.iOS
cp -R "${MANAGED_STAGE}/launcher/"* "${APP_DIR}/launcher/"

# Locate and copy our built native dylibs (dereferencing symlinks into real Mach-O binaries).
copy_native_dylib() {
    local pattern="$1"
    local dest_name="$2"
    local found
    found="$(find "${NATIVE_BUILD}" -type f -name "${pattern}" ! -path '*/CMakeFiles/*' | head -n 1)"
    if [[ -z "${found}" ]]; then
        found="$(find "${NATIVE_BUILD}" -name "${pattern}" ! -path '*/CMakeFiles/*' | head -n 1)"
    fi
    if [[ -z "${found}" ]]; then
        echo "ERROR: Built native library matching '${pattern}' not found under ${NATIVE_BUILD}" >&2
        exit 1
    fi
    cp -fL "${found}" "${APP_DIR}/Frameworks/${dest_name}"
    echo "  Bundled ${dest_name} <- ${found}"
}

copy_native_dylib "libSDL3*.dylib" "libSDL3.0.dylib"
copy_native_dylib "libSDL2*.dylib" "libSDL2.dylib"
copy_native_dylib "libFNA3D*.dylib" "libFNA3D.dylib"
copy_native_dylib "libFAudio*.dylib" "libFAudio.dylib"
copy_native_dylib "libmain.dylib" "libmain.dylib"

# Normalize install names & dependency paths on every bundled dylib so no host paths remain.
normalize_dylib() {
    local dylib="$1"
    local base
    base="$(basename "${dylib}")"
    chmod u+w "${dylib}"
    install_name_tool -id "@rpath/${base}" "${dylib}"
    while IFS= read -r dep; do
        [[ -z "${dep}" ]] && continue
        case "${dep}" in
            /System/*|/usr/lib/*|@executable_path/*|@loader_path/*)
                ;;
            @rpath/libSDL3.dylib|@rpath/libSDL3.*.dylib)
                if [[ "${dep}" != "@rpath/libSDL3.0.dylib" ]]; then
                    echo "  Rewriting ${base}: ${dep} -> @rpath/libSDL3.0.dylib"
                    install_name_tool -change "${dep}" "@rpath/libSDL3.0.dylib" "${dylib}"
                fi
                ;;
            @rpath/*)
                ;;
            *)
                local dep_base
                dep_base="$(basename "${dep}")"
                if [[ "${dep_base}" == libSDL3*.dylib ]]; then
                    dep_base="libSDL3.0.dylib"
                elif [[ "${dep_base}" == libSDL2*.dylib ]]; then
                    dep_base="libSDL2.dylib"
                elif [[ "${dep_base}" == libFNA3D*.dylib ]]; then
                    dep_base="libFNA3D.dylib"
                elif [[ "${dep_base}" == libFAudio*.dylib ]]; then
                    dep_base="libFAudio.dylib"
                fi
                echo "  Rewriting ${base}: ${dep} -> @rpath/${dep_base}"
                install_name_tool -change "${dep}" "@rpath/${dep_base}" "${dylib}"
                ;;
        esac
    done < <(otool -L "${dylib}" | tail -n +2 | awk '{print $1}')
}

for dylib in "${APP_DIR}/Frameworks/"*.dylib; do
    normalize_dylib "${dylib}"
done

echo "=== [5/6] Compiling Swift iOS PoC application ==="
xcrun --sdk iphoneos swiftc \
    -target arm64-apple-ios15.0 \
    -sdk "${IOS_SDK}" \
    -O \
    -import-objc-header "${REPO_ROOT}/ios/native/include/ios_host.h" \
    -L "${APP_DIR}/Frameworks" \
    -lmain \
    -Xlinker -rpath -Xlinker @executable_path/Frameworks \
    -framework UIKit \
    -framework Foundation \
    -framework UniformTypeIdentifiers \
    -framework Compression \
    "${REPO_ROOT}/ios/app/AppDelegate.swift" \
    "${REPO_ROOT}/ios/app/LauncherViewController.swift" \
    "${REPO_ROOT}/ios/app/ZipExtractor.swift" \
    -o "${APP_DIR}/tMLPocket"

cp -f "${REPO_ROOT}/ios/app/Info.plist" "${APP_DIR}/Info.plist"
printf 'APPL????' > "${APP_DIR}/PkgInfo"

# Verify zero non-system host paths in the main executable or Frameworks.
echo "=== Verifying Mach-O load commands ==="
otool -L "${APP_DIR}/tMLPocket"
for dylib in "${APP_DIR}/Frameworks/libmain.dylib" "${APP_DIR}/Frameworks/libFNA3D.dylib" "${APP_DIR}/Frameworks/libFAudio.dylib" "${APP_DIR}/Frameworks/libSDL2.dylib" "${APP_DIR}/Frameworks/libSDL3.0.dylib"; do
    echo "--- $(basename "${dylib}") ---"
    otool -L "${dylib}"
done

# Ad-hoc sign frameworks and app bundle with entitlements (TrollStore honors these directly;
# SideStore/AltStore/LiveContainer re-sign with the user's certificate during sideloading).
for dylib in "${APP_DIR}/Frameworks/"*.dylib; do
    codesign --force --sign - "${dylib}"
done
codesign --force --sign - --entitlements "${REPO_ROOT}/ios/app/entitlements.plist" "${APP_DIR}"

echo "=== [6/6] Packaging unsigned IPA ==="
(cd "${BUILD_ROOT}" && zip -qry "${IPA_PATH}" Payload)
ls -lh "${IPA_PATH}"
echo "Built iOS IPA: ${IPA_PATH}"
