#!/usr/bin/env python3
"""Build the game-side UI bridge without changing the pinned game/runtime."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("legacy_mods", ROOT / "scripts/legacy-mods/build.py")
legacy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(legacy)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, default=ROOT / ".artifacts/debug-preview/staged/BundledGames/tModLoader-1.3")
    parser.add_argument("--output", type=Path, default=ROOT / "Assets/Bridge/PocketUIBridge.tmod")
    args = parser.parse_args()
    manifest = json.loads((ROOT / "scripts/legacy-baseline.json").read_text())
    game = args.game / "tModLoader.Legacy.exe"
    if hashlib.sha256(game.read_bytes()).hexdigest() not in manifest["allowed_game_sha256"]:
        parser.error("Expected the pinned 1.3 preview game (compile reference only).")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as temporary:
        dll = Path(temporary) / "PocketUIBridge.dll"
        subprocess.run(["mcs", "-sdk:4.5", "-target:library", "-out:" + str(dll),
                        *["-r:" + str(args.game / name) for name in ("tModLoader.Legacy.exe", "FNA.dll", "ReLogic.dll")],
                        str(ROOT / "mods/PocketUIBridge/PocketUIBridge.cs")], check=True)
        legacy.write_mod(args.output, "PocketUIBridge", "Pocket UI Bridge", dll.read_bytes(), side=1)
    print(f"Built {args.output} ({args.output.stat().st_size:,} bytes)")

if __name__ == "__main__":
    main()
