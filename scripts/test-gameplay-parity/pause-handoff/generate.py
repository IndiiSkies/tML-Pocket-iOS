from pathlib import Path
import importlib.util
root=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('source',root/'scripts/modern-inventory-source.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
methods=[]
for file,name in [('NativeGameplayHooks.cs','DrawNativeOptions'),('NativeLiveControls.cs','SourceOptionsOpened')]:
 methods.append(m.method((root/'mods/PocketUIBridge'/file).read_text(),name))
out=root/'.artifacts/launcher-validation/pause-hooks.cs';out.parent.mkdir(parents=True,exist_ok=True)
out.write_text('using Terraria;using Microsoft.Xna.Framework.Graphics;public sealed partial class PocketUIBridge{\n'+'\n'.join(methods)+'\n}')
