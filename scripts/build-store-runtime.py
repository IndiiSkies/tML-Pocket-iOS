#!/usr/bin/env python3
"""Build verified offline iOS preparation deltas for the supported GitHub release."""
import argparse,bz2,gzip,hashlib,json,struct
from pathlib import Path
import bsdiff4
p=argparse.ArgumentParser();p.add_argument('--reference',type=Path,required=True);p.add_argument('--prepared',type=Path,required=True);p.add_argument('--terraria',type=Path,required=True);a=p.parse_args()
root=Path(__file__).resolve().parent.parent;out=root/'Assets/Installation/2026.3.3.0';out.mkdir(parents=True,exist_ok=True)
def number(b):return (-1 if b[7]&128 else 1)*int.from_bytes(b[:7]+bytes([b[7]&127]),'little')
def sha(b):return hashlib.sha256(b).hexdigest()
items=[('tModLoader.dll','game','tModLoader.dll'),('ReLogic.dll','game','Libraries/ReLogic/1.0.0/ReLogic.dll'),('MonoMod.RuntimeDetour.dll','game','Libraries/monomod.runtimedetour/25.3.2/lib/net8.0/MonoMod.RuntimeDetour.dll'),('FNA.dll','terraria','FNA.dll'),('TerrariaHooks.dll','game','Libraries/TerrariaHooks/0.0.0.0/TerrariaHooks.dll'),('LegacyTextureStreaming.dll','empty',''),('log4net.dll','empty','')];entries=[]
for target,kind,path in items:
 old=b'' if kind=='empty' else ((a.reference if kind=='game' else a.terraria)/path).read_bytes();new=(a.prepared/target).read_bytes();patch=bsdiff4.diff(old,new);nc,nd=number(patch[8:16]),number(patch[16:24]);ctrl=bz2.decompress(patch[32:32+nc]);diff=bz2.decompress(patch[32+nc:32+nc+nd]);extra=bz2.decompress(patch[32+nc+nd:]);raw=bytearray(b'PKDP1'+struct.pack('<q',len(new)));di=ei=0
 for i in range(0,len(ctrl),24):
  x,y,z=map(number,[ctrl[i:i+8],ctrl[i+8:i+16],ctrl[i+16:i+24]]);raw+=struct.pack('<qqq',x,y,z)+diff[di:di+x]+extra[ei:ei+y];di+=x;ei+=y
 blob=gzip.compress(raw,mtime=0);(out/(target+'.delta.gz')).write_bytes(blob);entries.append({'file':target,'kind':kind,'path':path,'source':sha(old),'target':sha(new),'length':len(new),'patch':target+'.delta.gz','patchSha256':sha(blob)});print(target,len(blob))
(out/'runtime.json').write_text(json.dumps({'version':'2026.3.3.0','files':entries,'hooks':(root/'mods/PocketUIBridge/Modern/managed-hooks.txt').read_text().splitlines()},indent=2)+'\n')
