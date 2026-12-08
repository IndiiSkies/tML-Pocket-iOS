#!/usr/bin/env bash
# Experimental runtime only. Does not replace installed SDK packs or package an IPA.
set -euo pipefail
cd "$(dirname "$0")/.."
revision=6aa72daa24f66c01c3d7b6a32519e9d21396deec
archive_sha=d4bce924ecdf2208618f94ef962827a00d01f34f55150ee50542b3e25c443e67
work="$PWD/.artifacts/jit"
archive="$work/runtime-10.0.14.tar.gz"
source_dir="$work/runtime-$revision"
mkdir -p "$work"
if [[ ! -f "$archive" ]]; then
    curl --fail --location --show-error "https://github.com/dotnet/runtime/archive/$revision.tar.gz" -o "$archive.partial"
    mv "$archive.partial" "$archive"
fi
echo "$archive_sha  $archive" | shasum -a 256 --check
if [[ ! -f "$source_dir/.ral-extracted" ]]; then
    tar -xzf "$archive" -C "$work" --exclude='*/src/tests' --exclude='*/tests'
    touch "$source_dir/.ral-extracted"
fi
# The upstream device build removes the JIT through ENABLE_MINIMAL. Keep the
# interpreter and all other upstream options; change only that device setting.
python3 scripts/patch-mono-jit-runtime.py "$source_dir"
cd "$source_dir"
# Restore the frozen upstream build tools without changing their dependency graph.
# These tools are not bundled into the launcher.
./build.sh -subset mono.runtime -os ios -arch arm64 -configuration Release -p:NuGetAudit=false "$@"
library="$source_dir/artifacts/obj/mono/ios.arm64.Release/out/lib/libmonosgen-2.0.a"
python3 "$work/../../scripts/verify-mono-jit-library.py" "$library"
echo "Experimental Mono JIT library: $library"
