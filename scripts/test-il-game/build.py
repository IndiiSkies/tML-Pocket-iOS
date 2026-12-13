from pathlib import Path
import subprocess,importlib.util
root=Path(__file__).resolve().parents[2];stage=root/'.artifacts/il-game-probe';stage.mkdir(exist_ok=True)
source=(root/'scripts/test-il-game/PocketILProbe.cs').read_text()
(stage/'Probe.cs').write_text(source)
game=root/'.artifacts/bridge-modern/reference';refs=list((Path.home()/'.nuget/packages/microsoft.netcore.app.ref/8.0.30/ref/net8.0').glob('*.dll'))+[game/'tModLoader.dll']
for name in ['FNA','ReLogic','MonoMod.Utils','MonoMod.RuntimeDetour','Mono.Cecil','log4net']:
 refs.append(sorted((game/'Libraries').rglob(name+'.dll'),key=lambda p:len(str(p)))[0])
v,b=subprocess.check_output(['dotnet','--list-sdks'],text=True).strip().splitlines()[-1].split(' ',1);csc=Path(b.strip('[]'))/v/'Roslyn/bincore/csc.dll'
subprocess.run(['dotnet',str(csc),'-nologo','-noconfig','-nostdlib+','-target:library','-out:'+str(stage/'PocketILProbe.dll'),*['-r:'+str(p) for p in refs],str(stage/'Probe.cs')],check=True)
spec=importlib.util.spec_from_file_location('writer',root/'scripts/legacy-mods/build.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);m.write_mod(stage/'PocketILProbe.tmod','PocketILProbe','Temporary IL validation',(stage/'PocketILProbe.dll').read_bytes(),side=1,loader_version='2026.3.3.0')
