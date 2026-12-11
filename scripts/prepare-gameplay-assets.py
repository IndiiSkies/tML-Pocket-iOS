#!/usr/bin/env python3
"""Prepare lossless native font pages from the pinned imported PC game."""
from pathlib import Path
import hashlib,json,struct,subprocess,zlib
ROOT=Path(__file__).resolve().parent.parent
GAME=ROOT/'.artifacts/debug-preview/staged/BundledGames/tModLoader-1.3'
RAW=ROOT/'.artifacts/gameplay-fonts'
OUT=ROOT/'.artifacts/native-gameplay-fonts'
def main():
    pin=json.loads((ROOT/'scripts/legacy-baseline.json').read_text())
    if hashlib.sha256((GAME/'FNA.dll').read_bytes()).hexdigest()!=pin['fna_sha256']:
        raise SystemExit('Expected the pinned FNA reference; the runtime must stay unchanged.')
    sources={font:hashlib.sha256((GAME/'Content/Fonts'/f'{font}.xnb').read_bytes()).hexdigest() for font in ['Death_Text','Mouse_Text']}
    cached=OUT/'sources.json'
    if cached.exists() and json.loads(cached.read_text()).get('sources')==sources:
        manifest=json.loads(cached.read_text())
        if all((OUT/p).exists() and hashlib.sha256((OUT/p).read_bytes()).hexdigest()==digest for p,digest in manifest['outputs'].items()):
            print('PASS: native font cache matches the pinned PC fonts');return
    subprocess.run(['dotnet','run','--project',str(ROOT/'scripts/export-gameplay-fonts'),'-c','Release','--',str(GAME),str(RAW)],check=True,stdout=subprocess.DEVNULL)
    outputs={}
    for font in sources:
        dest=OUT/font;dest.mkdir(parents=True,exist_ok=True)
        index=(RAW/font/'font.index').read_bytes();(dest/'font.index').write_bytes(index)
        outputs[f'{font}/font.index']=hashlib.sha256(index).hexdigest()
        for p in sorted((RAW/font).glob('*.rawimg')):
            data=p.read_bytes();packed=struct.pack('<I',len(data))+zlib.compress(data,9)
            target=dest/(p.name+'.zlib');target.write_bytes(packed)
            outputs[f'{font}/{target.name}']=hashlib.sha256(packed).hexdigest()
    cached.write_text(json.dumps({'sources':sources,'outputs':outputs,'format':'rawimg-zlib-length-prefix-v1'},indent=2)+'\n')
    print(f'Prepared {len(outputs)} lossless native font files, {sum((OUT/p).stat().st_size for p in outputs):,} bytes')
if __name__=='__main__':main()
