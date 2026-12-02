#!/usr/bin/env bash
set -euo pipefail

RUNTIME_VERSION="${IOS_DOTNET_RUNTIME_VERSION:-11.0.0}"
OUT_DIR="${1:?Usage: fetch-ios-runtime.sh <output-dir>}"
CACHE_DIR="${IOS_CACHE_DIR:-build/ios-cache}"
NUPKG="${CACHE_DIR}/Microsoft.NETCore.App.Runtime.ios-arm64.${RUNTIME_VERSION}.nupkg"
URL="https://api.nuget.org/v3-flatcontainer/microsoft.netcore.app.runtime.ios-arm64/${RUNTIME_VERSION}/microsoft.netcore.app.runtime.ios-arm64.${RUNTIME_VERSION}.nupkg"

mkdir -p "${CACHE_DIR}" "${OUT_DIR}/native" "${OUT_DIR}/bcl"

if [[ ! -f "${NUPKG}" ]]; then
    echo "[iOS Runtime] Downloading Microsoft.NETCore.App.Runtime.ios-arm64 ${RUNTIME_VERSION}..."
    curl -fsSL "${URL}" -o "${NUPKG}.tmp"
    mv "${NUPKG}.tmp" "${NUPKG}"
else
    echo "[iOS Runtime] Using cached ${NUPKG}"
fi

TMP_EXTRACT="$(mktemp -d)"
trap 'rm -rf "${TMP_EXTRACT}"' EXIT

unzip -q -o "${NUPKG}" \
    "runtimes/ios-arm64/native/*.dylib" \
    "runtimes/ios-arm64/lib/net*/*.dll" \
    -d "${TMP_EXTRACT}"

# Copy runtime native dylibs (exclude desktop debugger-only dac/dbi dylibs).
for dylib in "${TMP_EXTRACT}"/runtimes/ios-arm64/native/*.dylib; do
    base="$(basename "${dylib}")"
    case "${base}" in
        libmscordaccore.dylib|libmscordbi.dylib)
            continue
            ;;
        *)
            cp -f "${dylib}" "${OUT_DIR}/native/${base}"
            ;;
    esac
done

# Copy managed BCL assemblies (omit the 250 MB R2R dylib so the IPA stays compact).
BCL_SRC="$(find "${TMP_EXTRACT}/runtimes/ios-arm64/lib" -maxdepth 1 -type d -name 'net*' | head -n 1)"
if [[ -z "${BCL_SRC}" ]]; then
    echo "[iOS Runtime] ERROR: Could not locate managed BCL folder in runtime pack." >&2
    exit 1
fi
cp -f "${BCL_SRC}"/*.dll "${OUT_DIR}/bcl/"

echo "[iOS Runtime] Prepared $(ls "${OUT_DIR}/native" | wc -l | tr -d ' ') native dylibs and $(ls "${OUT_DIR}/bcl" | wc -l | tr -d ' ') BCL DLLs."
