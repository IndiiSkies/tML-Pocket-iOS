#!/usr/bin/env python3
"""Stage the pinned local Terraria 1.3 Preview payload without tracking game files."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import shutil
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=ROOT / '.artifacts/debug-preview/preview-base.ipa')
    parser.add_argument('--output', type=Path, default=ROOT / '.artifacts/debug-preview/staged')
    parser.add_argument('--cache', action='store_true', help='Keep a private local copy for subsequent builds')
    args = parser.parse_args()
    expected = json.loads((ROOT / 'scripts/launcher-channels.json').read_text())['preview']['artifact_sha256']
    with args.source.open('rb') as stream:
        if hashlib.file_digest(stream, 'sha256').hexdigest() != expected:
            raise ValueError('Debug source must be the pinned Preview IPA; do not substitute another runtime')
    subprocess.run([sys.executable, str(ROOT / 'scripts/verify-legacy-baseline.py'), str(args.source)], check=True)
    if args.cache:
        cached = ROOT / '.artifacts/debug-preview/preview-base.ipa'
        cached.parent.mkdir(parents=True, exist_ok=True)
        if cached.resolve() != args.source.resolve():
            shutil.copyfile(args.source, cached)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=args.output.parent, prefix='staging-') as temp:
        stage = Path(temp)
        count = 0
        with zipfile.ZipFile(args.source) as archive:
            prefix = 'Payload/RotatingArtLauncher.iOS.app/BundledGames/tModLoader-1.3/'
            for item in archive.infolist():
                if not item.filename.startswith(prefix) or item.is_dir():
                    continue
                relative = PurePosixPath(item.filename[len(prefix):])
                if relative.is_absolute() or '..' in relative.parts:
                    raise ValueError('Invalid bundled game path')
                if any(part.startswith('._') for part in relative.parts):
                    continue
                target = stage / 'BundledGames/tModLoader-1.3' / relative
                target.parent.mkdir(parents=True, exist_ok=True)
                with archive.open(item) as source, target.open('wb') as destination:
                    shutil.copyfileobj(source, destination)
                count += 1
        game = stage / 'BundledGames/tModLoader-1.3'
        if not (game / 'tModLoader.Legacy.exe').is_file() or not (game / '.ral-tmodloader').is_file():
            raise ValueError('Missing prepared Terraria 1.3 Preview payload')
        (stage / 'staged.json').write_text(json.dumps({'source_sha256': expected, 'files': count}) + '\n')
        if args.output.exists():
            shutil.rmtree(args.output)
        shutil.move(str(stage), args.output)
    print(f'Staged {count} pinned Terraria 1.3 Preview files in {args.output}')


if __name__ == '__main__':
    main()
