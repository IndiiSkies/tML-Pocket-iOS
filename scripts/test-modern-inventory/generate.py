from pathlib import Path
import importlib.util,re
root=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('inventory',root/'scripts/modern-inventory-source.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
stage=root/'.artifacts/launcher-validation/modern-inventory-fixture';stage.mkdir(exist_ok=True);source=m.generate(stage)[0].read_text()
names=['CaptureModernInventoryMouse','DrawLoadoutButton','VisibleModSlots','DrawModernSourceEquipment','DrawInventoryBuilderToggle']
(root/'.artifacts/launcher-validation/modern-inventory-methods.cs').write_text('public partial class PocketUIBridgeSystem {\n'+'\n'.join(m.method(source,n) for n in names)+'\n}')

drawing=(stage/"MobileItemDrawing.cs").read_text()
assert "UnsafeAccessor(" not in drawing and "extern ref" not in drawing, "tML eager JIT rejects zero-RVA extern accessors"
assert drawing.count("UiMatrixField.SetValue(null,")==2, "Source UI matrix save/restore lost"
print("PASS Android SpriteBatch accessors use managed bodies and preserve both matrix writes")

inventory=m.adapt((root/"mods/PocketUIBridge/NativeInventorySource.cs").read_text(),"NativeInventorySource.cs")
frame=m.method(inventory,"DrawSourceInventory")
assert frame.index("PlayerInput.SetZoom_Unscaled()")<frame.index("ReadInventoryPointer()")<frame.index("new MobileInventoryLayout(Main.screenWidth,Main.screenHeight)")
assert "finally {" in frame and frame.index("finally {")<frame.index("PlayerInput.SetZoom_UI()")<frame.index("Main.mouseX=mx")
print("PASS modern inventory uses Android unscaled screen/input scope and restores UI zoom in finally")

# HUD uses the exact pinned Android geometry and mana origin for each style.
spec=importlib.util.spec_from_file_location('hud',root/'scripts/modern-hud-source.py');hud=importlib.util.module_from_spec(spec);spec.loader.exec_module(hud)
original=(root/'mods/PocketUIBridge/Modern/Source/MobileResourceLayoutSystem.cs').read_text()
adapted=hud.generate(stage,m.method).read_text()
for name in ['Toolbar','BuffGrid','DefaultBounds','ResourcePlacement','DrawPlaced']:
 assert re.sub(r'(?m)^.*MobileMenuSystem.RecordHudRegion\([^\n]+\n','',m.method(original,name))==m.method(adapted,name), 'Android HUD behavior changed: '+name
assert '=> Math.Min(0f, 20f - (width - toolbar.Left + 12f) / Main.UIScale);' in adapted
assert 'MobileInterfaceRegion.Mana, 22f' in adapted and 'MobileInterfaceRegion.Mana, 30f' in adapted
keys=(root/'mods/PocketUIBridge/Modern/managed-hooks.txt').read_text()
for name in ['ClassicPlayerResourcesDisplaySet::TryToHover','HorizontalBarsPlayerResourcesDisplaySet::Draw','On_Main::DrawInterface_28_InfoAccs']:
 assert name in keys, 'HUD hook not prepared: '+name
assert 'horizontalHookAvailable=false' in adapted
print('PASS pinned Android HUD geometry, real-screen placement, style-specific mana origins, hover/info/bar hooks and upstream grouped-bar fallback')

logging=hud.adapt((root/'mods/PocketUIBridge/NativeInventorySource.cs').read_text(),'NativeInventorySource.cs')
assert 'SourceInstance?.Logger.Warn(message,error)' not in logging
print('PASS modern fallback logger avoids the incompatible Mod.Logger ABI; legacy logging is unchanged')

frame=m.method(hud.adapt(inventory,'NativeInventorySource.cs'),'DrawSourceInventory')
assert 'Math.Max(insets.X,insets.Z)*Main.screenWidth' in frame
assert 'MobileJoystickConfig.Instance.EdgePadding' in frame and 'Math.Max(.001f,viewportScale)' in frame
assert 'new MobileInventoryLayout(Main.screenWidth,Main.screenHeight,nativeEdgePadding)' in frame
print('PASS modern native safe insets use the existing Android edge-padding parameter and retain larger user padding')
