#!/usr/bin/env python3
"""Package the download-only launcher, preserving frozen runtime preparation files."""
import argparse,fnmatch,hashlib,json,pathlib,plistlib,shutil,subprocess,sys,tempfile,zipfile
repo=pathlib.Path(__file__).resolve().parent.parent
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('--app',required=True,type=pathlib.Path,help='Newly built native .app')
p.add_argument('--helper',type=pathlib.Path,help='Optional helper override; must match the archived baseline hash')
p.add_argument('--memory-helper',type=pathlib.Path,help='Opt-in bounded-upload helper matching low-memory-helper.json')
p.add_argument('--hdr-game',type=pathlib.Path,help='Approved HDR game executable; requires the complete HDR runtime')
p.add_argument('--hdr-runtime',type=pathlib.Path,help='Directory containing approved HDR runtime DLLs')
p.add_argument('--compatibility-ipa',required=True,type=pathlib.Path,help='Approved IPA supplying display/IL compatibility binaries')
p.add_argument('--sign',required=True)
p.add_argument('--entitlements',required=True,type=pathlib.Path)
p.add_argument('--provisioning-profile',type=pathlib.Path,help='Refreshed Preview profile; otherwise use the locally cached profile recorded for Preview')
p.add_argument('--output',required=True,type=pathlib.Path)
p.add_argument('--strip-host-symbols',action='store_true',help='Omit top-level managed debug symbols; preserve frozen game/runtime files')
p.add_argument('--include-bundled-games',action='store_true',help='Explicitly reproduce an older debug package with archived games')
a=p.parse_args();m=json.loads((repo/'scripts/legacy-baseline.json').read_text())
reference=repo/m['baseline']['ipa'];output=a.output.resolve()
if a.helper and a.memory_helper:p.error('Choose --helper or --memory-helper')
memory_profile=json.loads((repo/'scripts/low-memory-helper.json').read_text()) if a.memory_helper else None
if a.memory_helper and hashlib.sha256(a.memory_helper.read_bytes()).hexdigest()!=memory_profile['helper_sha256']:p.error('Memory helper does not match the reviewed low-memory profile')
if output==reference.resolve():p.error('The reference baseline must remain immutable')
channels=json.loads((repo/'scripts/launcher-channels.json').read_text())
if output in {(repo/i['path']).resolve() for i in channels['ather2d_ios_release']['artifacts']}:
 p.error('Preview must not overwrite a frozen Ather2D release artifact')
info=plistlib.loads((a.app/'Info.plist').read_bytes())
if info.get('CFBundleIdentifier')!=channels['preview']['bundle_id'] or info.get('CFBundleDisplayName')!=channels['preview']['name']:
 p.error('Private package must use the tModLoader Preview name and bundle ID')
profile=a.provisioning_profile
provisioning=channels['preview'].get('provisioning',{})
if profile is None and provisioning.get('profile_uuid'):
 for folder in [pathlib.Path.home()/'Library/Developer/Xcode/UserData/Provisioning Profiles',pathlib.Path.home()/'Library/MobileDevice/Provisioning Profiles']:
  candidate=folder/(provisioning['profile_uuid']+'.mobileprovision')
  if candidate.exists():profile=candidate;break
if provisioning.get('added_device_udid') and profile is None:
 p.error('The refreshed Preview profile is missing locally; provide --provisioning-profile')
if profile:
 provision=plistlib.loads(subprocess.check_output(['security','cms','-D','-i',str(profile)]))
 if not fnmatch.fnmatchcase(provision['ApplicationIdentifierPrefix'][0]+'.'+info['CFBundleIdentifier'],provision['Entitlements']['application-identifier']):p.error('Profile belongs to a different app')
 if provisioning.get('added_device_udid') and provisioning['added_device_udid'] not in provision.get('ProvisionedDevices',[]):p.error('Profile is missing the newly provisioned Preview device')
with tempfile.TemporaryDirectory(prefix='ral-baseline-package-') as directory:
 stage=pathlib.Path(directory);app=stage/'Payload'/a.app.name
 app.parent.mkdir();shutil.copytree(a.app,app,symlinks=True)
 prefix='Payload/RotatingArtLauncher.iOS.app/'
 with zipfile.ZipFile(reference) as z:
  for item in z.infolist():
   if not a.include_bundled_games or not item.filename.startswith(prefix+'BundledGames/') or item.is_dir() or any(part.startswith('._') for part in pathlib.PurePosixPath(item.filename).parts):continue
   relative=pathlib.PurePosixPath(item.filename.removeprefix(prefix));assert '..' not in relative.parts
   target=app/relative;target.parent.mkdir(parents=True,exist_ok=True)
   with z.open(item) as src,target.open('wb') as dst:shutil.copyfileobj(src,dst)
   mode=(item.external_attr>>16)&0o777
   if mode:target.chmod(mode)
  (app/'embedded.mobileprovision').write_bytes(z.read(prefix+'embedded.mobileprovision'))
 if profile:(app/'embedded.mobileprovision').write_bytes(profile.read_bytes())
 signing_entitlements=plistlib.loads(a.entitlements.read_bytes())
 profile_entitlements=plistlib.loads(subprocess.check_output(
  ['security','cms','-D','-i',str(app/'embedded.mobileprovision')]))['Entitlements']
 performance_entitlements=(
  'com.apple.developer.kernel.increased-memory-limit',
  'com.apple.developer.kernel.extended-virtual-addressing',
  'com.apple.developer.kernel.increased-debugging-memory-limit',
  'com.apple.developer.sustained-execution',
 )
 for key in performance_entitlements:
  if profile_entitlements.get(key) is True:
   signing_entitlements[key]=True
  else:
   signing_entitlements.pop(key,None)
 enabled=[key for key in performance_entitlements if signing_entitlements.get(key) is True]
 print('iOS performance entitlements authorized by profile:', ', '.join(enabled) or 'none', flush=True)
 resolved_entitlements=stage/'SigningEntitlements.plist'
 resolved_entitlements.write_bytes(plistlib.dumps(signing_entitlements))
 if not a.include_bundled_games:
  if any([a.helper,a.memory_helper,a.hdr_game,a.hdr_runtime]):raise ValueError('Runtime overrides require explicit bundled reproduction')
  shutil.rmtree(app/'BundledGames',ignore_errors=True)
  if json.loads((app/'Assets/installation-policy.json').read_text()).get('bundledGames') is not False:raise ValueError('Download-only installation policy is missing')
 else:
  (app/'Assets/installation-policy.json').write_text(json.dumps({'format':1,'bundledGames':True})+'\n')
  with zipfile.ZipFile(a.compatibility_ipa) as z:
   for name,key in [('tModLoader.Legacy.exe','allowed_game_sha256'),('MonoMod.RuntimeDetour.dll','detours_sha256')]:
    data=z.read(prefix+'BundledGames/tModLoader-1.3/'+name);digest=hashlib.sha256(data).hexdigest();expected=m[key]
    if not (digest in expected if isinstance(expected,list) else digest==expected):raise ValueError('Unapproved compatibility binary: '+name)
    (app/'BundledGames/tModLoader-1.3'/name).write_bytes(data)
  if a.helper:
   if hashlib.sha256(a.helper.read_bytes()).hexdigest()!=m['helper_sha256']:raise ValueError('Helper differs from archived XR baseline')
   shutil.copy2(a.helper,app/'BundledGames/tModLoader-1.3/LegacyTextureStreaming.dll')
  if a.memory_helper:
   shutil.copy2(a.memory_helper,app/'BundledGames/tModLoader-1.3/LegacyTextureStreaming.dll')
   (app/'Assets/low-memory-helper.json').write_text(json.dumps(memory_profile,indent=2)+'\n')
  if bool(a.hdr_game)!=bool(a.hdr_runtime):raise ValueError('HDR game and runtime must be provided together')
  if a.hdr_game:
   if hashlib.sha256(a.hdr_game.read_bytes()).hexdigest() not in m.get('hdr_game_sha256',[]):raise ValueError('Unapproved HDR game')
   shutil.copy2(a.hdr_game,app/'BundledGames/tModLoader-1.3/tModLoader.Legacy.exe')
   for name,digest in m['hdr_runtime_sha256'].items():
    data=(a.hdr_runtime/name).read_bytes()
    if hashlib.sha256(data).hexdigest()!=digest:raise ValueError('Unapproved HDR runtime: '+name)
    (app/'BundledGames/tModLoader-1.3'/name).write_bytes(data)
 if json.loads((app/'Assets/legacy-baseline.json').read_text())!=m:raise ValueError('Build the native app with the current baseline manifest')
 if a.strip_host_symbols:
  for symbols in app.glob('*.pdb'):symbols.unlink()
 subprocess.run(['xattr','-cr',str(app)],check=True)
 # Loose runtime dylibs are not covered as nested code by signing the outer
 # app. Detect every Mach-O image, sign leaves first, and verify them explicitly.
 macho_magic={bytes.fromhex(value) for value in ('feedface','cefaedfe','feedfacf','cffaedfe','cafebabe','bebafeca','cafebabf','bfbafeca')}
 native_images=[]
 for path in app.rglob('*'):
  if path.is_symlink() or not path.is_file():continue
  with path.open('rb') as stream:magic=stream.read(4)
  if magic in macho_magic:native_images.append(path)
 for path in native_images:
  if path==app/info['CFBundleExecutable']:continue
  subprocess.run(['codesign','--force','--sign',a.sign,'--timestamp=none',str(path)],check=True)
 for framework in sorted(app.rglob('*.framework'),key=lambda path:len(path.parts),reverse=True):
  subprocess.run(['codesign','--force','--sign',a.sign,'--timestamp=none',str(framework)],check=True)
 subprocess.run(['codesign','--force','--sign',a.sign,'--entitlements',str(resolved_entitlements),'--generate-entitlement-der','--timestamp=none',str(app)],check=True)
 for path in native_images:
  subprocess.run(['codesign','--verify','--strict',str(path)],check=True)
 print('Verified native code signatures:',len(native_images))
 subprocess.run(['codesign','--verify','--deep','--strict',str(app)],check=True)
 output.parent.mkdir(parents=True,exist_ok=True);pending=output.with_name(output.name+'.pending')
 if pending.exists():raise FileExistsError(pending)
 try:
  subprocess.run(['ditto','-c','-k','--keepParent',str(app.parent),str(pending)],check=True)
  subprocess.run([sys.executable,str(repo/'scripts/verify-legacy-baseline.py'),str(pending),*(['--memory-helper'] if a.memory_helper else [])],check=True)
  pending.replace(output)
 finally:
  if pending.exists():pending.unlink()
 print('Signed baseline package:',output)
