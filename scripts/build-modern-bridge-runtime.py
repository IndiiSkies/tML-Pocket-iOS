#!/usr/bin/env python3
"""Build compact verified deltas for the known prepared modern runtime.
Requires bsdiff4 in the build environment; generated patches need only GZip at runtime.
"""
import argparse,hashlib,struct,bz2,gzip,json
from pathlib import Path
import bsdiff4
ROOT=Path(__file__).resolve().parent.parent
p=argparse.ArgumentParser();p.add_argument('--prepared',type=Path,required=True);p.add_argument('--patched',type=Path,required=True);p.add_argument('--reference',type=Path,required=True);p.add_argument('--overlay',action='store_true');a=p.parse_args()
out=ROOT/'Assets/Bridge/2026.3.3.0';out.mkdir(parents=True,exist_ok=True)
def number(b):return (-1 if b[7]&128 else 1)*int.from_bytes(b[:7]+bytes([b[7]&127]),'little')
def digest(b):return hashlib.sha256(b).hexdigest()
entries=[]
for filename,oldpath in [('tModLoader.dll',a.prepared/'tModLoader.dll'),('TerrariaHooks.dll',(a.prepared/'TerrariaHooks.dll' if a.overlay else a.reference/'Libraries/TerrariaHooks/0.0.0.0/TerrariaHooks.dll')),('LegacyTextureStreaming.dll',a.prepared/'LegacyTextureStreaming.dll')]:
 old=oldpath.read_bytes();new=(a.patched/filename).read_bytes();patch=bsdiff4.diff(old,new)
 nc,nd,size=map(number,[patch[8:16],patch[16:24],patch[24:32]])
 control=bz2.decompress(patch[32:32+nc]);diff=bz2.decompress(patch[32+nc:32+nc+nd]);extra=bz2.decompress(patch[32+nc+nd:]);raw=bytearray(b'PKDP1'+struct.pack('<q',len(new)));di=ei=0
 for i in range(0,len(control),24):
  x,y,z=map(number,[control[i:i+8],control[i+8:i+16],control[i+16:i+24]])
  raw+=struct.pack('<qqq',x,y,z)+diff[di:di+x]+extra[ei:ei+y];di+=x;ei+=y
 patchname=filename+('.hud.delta.gz' if a.overlay else '.delta.gz');compressed=gzip.compress(raw,mtime=0);(out/patchname).write_bytes(compressed)
 entries.append({'file':filename,'source':digest(old),'target':digest(new),'patch':patchname,'patchSha256':digest(compressed),'length':len(new)})
 print(filename,len(compressed),'patch bytes')
(out/('hud-runtime.json' if a.overlay else 'runtime.json')).write_text(json.dumps({'loader':'2026.3.3.0','hooks':(ROOT/'mods/PocketUIBridge/Modern/managed-hooks.txt').read_text().splitlines(),'files':entries},indent=2)+'\n')
