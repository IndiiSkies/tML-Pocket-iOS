#!/usr/bin/env python3
"""Verify the user's pinned Legacy runtime and <=300 MB private iPhone package."""
import argparse, gzip, hashlib, json, pathlib, plistlib, struct, zipfile
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('ipa',type=pathlib.Path)
parser.add_argument('--memory-helper',action='store_true',help='Verify the opt-in bounded-upload helper profile')
a=parser.parse_args()
m=json.loads((pathlib.Path(__file__).parent/'legacy-baseline.json').read_text())
def check(value,message):
 if not value:raise SystemExit(message)
check(a.ipa.stat().st_size<=m['max_ipa_bytes'],'IPA exceeds 300,000,000 bytes')
with zipfile.ZipFile(a.ipa) as z:
 roots=[n.removesuffix('Info.plist') for n in z.namelist() if n.startswith('Payload/') and n.count('/')==2 and n.endswith('.app/Info.plist')]
 check(len(roots)==1,'Expected one app payload')
 root=roots[0];game=root+'BundledGames/tModLoader-1.3/'
 marker=root+'Assets/legacy-baseline.json'
 if marker in z.namelist():
  check(json.loads(z.read(marker))==m,'Embedded baseline manifest differs from the required baseline')
 else:
  check(hashlib.sha256(z.read(root+'RotatingArtLauncher.iOS.dll')).hexdigest()==m['launcher_sha256'],'Unmarked package does not contain the archived XR launcher')
 policy=root+'Assets/installation-policy.json'
 download_only=policy in z.namelist() and json.loads(z.read(policy)).get('bundledGames') is False
 if download_only:
  check(not any(n.startswith(root+'BundledGames/') for n in z.namelist()),'Download-only package contains bundled games')
  check(not any(root+n in z.namelist() for n in ['Terraria.exe','tModLoader.dll','tModLoader.Legacy.exe']),'Download-only package contains a root game executable')
  assets=root+'Assets/Installation/0.11.8.11/'
  manifest=json.loads(z.read(assets+'runtime.json'))
  check(manifest['baselineArchiveSha256']==m['baseline']['ipa_sha256'],'Legacy preparation baseline changed')
  source=pathlib.Path(__file__).resolve().parent.parent/'.artifacts/auto-preparation/v0.11.8.11/tModLoader.app/Contents/MacOS/tModLoader.exe'
  original=source.read_bytes()
  check(hashlib.sha256(original).hexdigest()==manifest['sourceAssemblySha256'],'Official legacy reference changed')
  required={'FNA.dll':m['fna_sha256'],'TerrariaHooks.dll':m['hooks_sha256'],'MonoMod.RuntimeDetour.dll':m['detours_sha256'],'LegacyTextureStreaming.dll':m['helper_sha256']}
  targets={}
  for entry in manifest['files']:
   patch=z.read(assets+entry['patch']);check(hashlib.sha256(patch).hexdigest()==entry['patchSha256'],'Legacy delta integrity failed')
   old=original if entry['kind']=='legacy' else b''
   check(hashlib.sha256(old).hexdigest()==entry['source'],'Legacy delta source mismatch')
   raw=gzip.decompress(patch);check(raw[:5]==b'PKDP1' and struct.unpack_from('<q',raw,5)[0]==entry['length'],'Invalid legacy delta header')
   result=bytearray();cursor=13;position=0
   while len(result)<entry['length']:
    diff,extra,seek=struct.unpack_from('<qqq',raw,cursor);cursor+=24
    check(diff>=0 and extra>=0 and diff+extra>0 and len(result)+diff+extra<=entry['length'],'Invalid legacy delta bounds')
    result.extend((raw[cursor+i]+(old[position+i] if 0<=position+i<len(old) else 0))&255 for i in range(diff));cursor+=diff;position+=diff
    result.extend(raw[cursor:cursor+extra]);cursor+=extra;position+=seek
   check(cursor==len(raw) and hashlib.sha256(result).hexdigest()==entry['target'],'Legacy delta output mismatch')
   targets[entry['file']]=entry['target']
  check(all(targets.get(n)==h for n,h in required.items()),'Legacy runtime pins changed')
  check(targets.get('tModLoader.Legacy.exe') in m['allowed_game_sha256'],'Prepared game differs from frozen XR runtime')
  game_hash=targets['tModLoader.Legacy.exe']
 else:
  for name,key in [('FNA.dll','fna_sha256'),('TerrariaHooks.dll','hooks_sha256'),('MonoMod.RuntimeDetour.dll','detours_sha256')]:
   check(hashlib.sha256(z.read(game+name)).hexdigest()==m[key],name+' differs from the required baseline')
  game_hash=hashlib.sha256(z.read(game+'tModLoader.Legacy.exe')).hexdigest()
  check(game_hash in m['allowed_game_sha256'],'Game executable contains changes outside the approved baseline')
  if game_hash in m.get('hdr_game_sha256',[]):
   for name,digest in m['hdr_runtime_sha256'].items():
    check(hashlib.sha256(z.read(game+name)).hexdigest()==digest,'Missing or mismatched HDR runtime: '+name)
  if 'helper_sha256' in m:
   helper_hash=m['helper_sha256']
   if a.memory_helper:
    profile=json.loads((pathlib.Path(__file__).parent/'low-memory-helper.json').read_text())
    check(json.loads(z.read(root+'Assets/low-memory-helper.json'))==profile,'Memory profile marker differs from the reviewed profile')
    helper_hash=profile['helper_sha256']
   check(hashlib.sha256(z.read(game+'LegacyTextureStreaming.dll')).hexdigest()==helper_hash,'Streaming helper differs from the selected XR profile')
  for key,prefixes in [('graphics_index_sha256',('Images/','Fonts/')),('audio_index_sha256',('Sounds/','Wave Bank.xwb','Sound Bank.xsb'))]:
   rows=[]
   for i in z.infolist():
    if i.is_dir() or not i.filename.startswith(game+'Content/') or '/._' in i.filename:continue
    name=i.filename.removeprefix(game+'Content/')
    if name.startswith(prefixes):rows.append((name,i.file_size,i.CRC))
   check(hashlib.sha256(json.dumps(sorted(rows),separators=(',',':')).encode()).hexdigest()==m[key],key+' differs from the approved assets/audio')
 info=plistlib.loads(z.read(root+'Info.plist'))
 if game_hash in m.get('hdr_game_sha256',[]):
  check(info.get('CFBundleDisplayName') in ('tModLoader Preview','TMLPocket') and info.get('CFBundleIdentifier') in ('com.ralaunch.tmltest','com.ral.tmlpocketios'),'HDR preview is incorrectly labeled as Ather2D')
 check({'UIInterfaceOrientationPortrait','UIInterfaceOrientationLandscapeLeft','UIInterfaceOrientationLandscapeRight'}<=set(info['UISupportedInterfaceOrientations']),'Supported iPhone orientations were restricted')
 check(z.testzip() is None,'Archive integrity check failed')
 print('PASS download-only package; reconstructed frozen XR runtime; no game assets bundled' if download_only else 'PASS pinned '+m['baseline']['version']+'/build-'+str(m['baseline']['build'])+' runtime, streaming helper, On hooks, IL fallback, unchanged graphics/audio and orientations')
 print('IPA:',a.ipa.stat().st_size,'bytes; package build',info['CFBundleVersion'])
