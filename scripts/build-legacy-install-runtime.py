#!/usr/bin/env python3
"""Build download-time deltas that reproduce the frozen XR runtime, without game content."""
import argparse,bz2,gzip,hashlib,json,struct,zipfile
from pathlib import Path
import bsdiff4
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--reference',type=Path,required=True);a=p.parse_args()
root=Path(__file__).resolve().parent.parent;m=json.loads((root/'scripts/legacy-baseline.json').read_text());baseline=root/m['baseline']['ipa']
sha=lambda b:hashlib.sha256(b).hexdigest()
if sha(baseline.read_bytes())!=m['baseline']['ipa_sha256']:raise ValueError('Frozen baseline archive changed')
source=a.reference.read_bytes()
if sha(source)!='036273c0344fa1953cfc6687b55e46acb7c02849208a8eca19969f66c577aee1':raise ValueError('Expected official macOS 0.11.8.11')
out=root/'Assets/Installation/0.11.8.11';out.mkdir(parents=True,exist_ok=True)
def number(b):return (-1 if b[7]&128 else 1)*int.from_bytes(b[:7]+bytes([b[7]&127]),'little')
entries=[];prefix='Payload/RotatingArtLauncher.iOS.app/BundledGames/tModLoader-1.3/'
with zipfile.ZipFile(baseline) as z:
 for item in z.infolist():
  if not item.filename.startswith(prefix):continue
  name=item.filename[len(prefix):]
  if '/' in name or name.startswith('.') or not name.endswith(('.dll','.exe')):continue
  new=z.read(item);old=source if name=='tModLoader.Legacy.exe' else b''
  patch=bsdiff4.diff(old,new);nc,nd=number(patch[8:16]),number(patch[16:24]);ctrl=bz2.decompress(patch[32:32+nc]);diff=bz2.decompress(patch[32+nc:32+nc+nd]);extra=bz2.decompress(patch[32+nc+nd:]);raw=bytearray(b'PKDP1'+struct.pack('<q',len(new)));di=ei=0
  for i in range(0,len(ctrl),24):
   x,y,seek=map(number,[ctrl[i:i+8],ctrl[i+8:i+16],ctrl[i+16:i+24]]);raw+=struct.pack('<qqq',x,y,seek)+diff[di:di+x]+extra[ei:ei+y];di+=x;ei+=y
  blob=gzip.compress(raw,mtime=0);(out/(name+'.delta.gz')).write_bytes(blob)
  entries.append(dict(file=name,kind='legacy' if old else 'empty',source=sha(old),target=sha(new),length=len(new),patch=name+'.delta.gz',patchSha256=sha(blob)))
(out/'runtime.json').write_text(json.dumps(dict(version='0.11.8.11',baselineArchiveSha256=m['baseline']['ipa_sha256'],sourceAssemblySha256=sha(source),files=entries),indent=2)+'\n')
print('Frozen XR preparation deltas:',sum(p.stat().st_size for p in out.iterdir()),'bytes; no game content included')
