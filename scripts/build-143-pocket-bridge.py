#!/usr/bin/env python3
"""Compile the shared PocketUIBridge source against the supported modern loader."""
import argparse,hashlib,json,re,subprocess,sys,importlib.util
from pathlib import Path
ROOT=Path(__file__).resolve().parent.parent
VERSION='2022.9.48.2'
EXPECTED_REFERENCE='0afebded50199c692e5ff3ae7c6841d67e2e75f5d7e236169b72935eb8a06494'
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--game',type=Path,required=True);a=p.parse_args()
game=a.game.resolve()
if hashlib.sha256((game/'tModLoader.dll').read_bytes()).hexdigest()!=EXPECTED_REFERENCE:p.error('Expected the prepared 1.4.3 compilation reference.')
stage=ROOT/'.artifacts/bridge-modern/build';stage.mkdir(parents=True,exist_ok=True)
sources=[]
for source in sorted((ROOT/'mods/PocketUIBridge').glob('*.cs'))+sorted((ROOT/'mods/PocketUIBridge/Upstream').glob('*.cs')):
 text=source.read_text()
 text=text.replace('On.Terraria.GameInput.LockOnHelper.','Terraria.GameInput.On_LockOnHelper.').replace('On.Terraria.UI.IngameFancyUI.','Terraria.UI.On_IngameFancyUI.').replace('On.Terraria.UI.UserInterface.','Terraria.UI.On_UserInterface.').replace('On.Terraria.Main.','Terraria.On_Main.').replace('On.Terraria.IngameOptions.','Terraria.On_IngameOptions.').replace('On.Terraria.Player.','Terraria.On_Player.')
 text=text.replace('PocketUIBridge : Mod\n','PocketUIBridge : ModSystem\n')
 if source.name=='NativeInventoryInput.cs':
  split=text.index('public sealed class PocketInventoryPlayer');text=text[:split]+re.sub(r'\bplayer\b','Player',text[split:])
 # API relocations keep shared layout and game-thread behavior intact.
 for old,new in {'fontDeathText':'Terraria.GameContent.FontAssets.DeathText.Value','fontMouseText':'Terraria.GameContent.FontAssets.MouseText.Value','inventoryBack14Texture':'Terraria.GameContent.TextureAssets.InventoryBack14.Value','inventoryBackTexture':'Terraria.GameContent.TextureAssets.InventoryBack.Value','magicPixel':'Terraria.GameContent.TextureAssets.MagicPixel.Value','SmartCursorEnabled':'Terraria.Main.SmartCursorIsUsed'}.items():
  text=text.replace('Main.'+old,new)
 for old,new in [('itemTexture','Item'),('npcHeadTexture','NpcHead'),('PVPTexture','Pvp')]:
  text=re.sub(r'Main\.'+old+r'\[([^\]]+)\]',r'Terraria.GameContent.TextureAssets.'+new+r'[\1].Value',text)
  text=text.replace('Main.'+old+'.Length','Terraria.GameContent.TextureAssets.'+new+'.Length')
 text=text.replace('Main.PlaySound(','Terraria.Audio.SoundEngine.PlaySound(').replace('.hideVisual','.hideVisibleAccessory').replace('.showItemIcon','.cursorItemIconEnabled')
 text=text.replace('Main.instance.mouseNPC=-1','Main.instance.SetMouseNPC(-1,-1)').replace('Main.instance.mouseNPC','Main.instance.mouseNPCIndex')
 text=text.replace('Main.instance.mouseNPCIndex=entry.Item2','Main.instance.SetMouseNPC(entry.Item1,entry.Item1<0?-1:Main.npc[entry.Item1].type)')
 text=text.replace('NPC.TypeToHeadIndex(npc.type)','Historical143.Head(npc)')
 text=text.replace('Main.instance.DrawPlayer(player.Player,Main.screenPosition,0,Vector2.Zero,0)','Main.PlayerRenderer.DrawPlayer(Main.Camera,player.Player,Main.screenPosition,0,Vector2.Zero,0,1)')
 text=text.replace('world.IsExpertMode','world.GameMode==1')
 text=text.replace('Main.LocalPlayer.ItemSpace(Main.recipe[selectedRecipe].createItem)','Main.LocalPlayer.ItemSpace(Main.recipe[selectedRecipe].createItem).CanTakeItemToPersonalInventory')
 text=text.replace('Main.LocalPlayer.GetItem(Main.myPlayer,Main.mouseItem,false,false)','Main.LocalPlayer.GetItem(Main.myPlayer,Main.mouseItem,GetItemSettings.InventoryUIToInventorySettingsShowAsNew)')
 text=text.replace('SourceInstance?.Logger','SourceInstance?.Mod.Logger')
 text=text.replace('Enum.GetNames<MobileInterfaceRegion>()','System.Enum.GetNames<MobileInterfaceRegion>()').replace('Enum.GetValues<Keys>()','System.Enum.GetValues<Keys>()')
 text=text.replace(', AssetRequestMode.ImmediateLoad','')
 if source.name=='NativeInputCompatibility.cs':
  text=text.replace('.active()','.HasTile').replace('Main.tile[x,y].type','Main.tile[x,y].TileType')
  text=re.sub(r'Terraria.ModLoader.NPCLoader.CanChat\(npc,npc.townNPC[^;]+;', 'Terraria.ModLoader.NPCLoader.CanChat(npc);',text)
 if source.name=='NativeRenderingCompatibility.cs':
  start=text.index('namespace Terraria.GameContent');end=text.index('namespace MobileJoystick',start)
  text=text[:start]+text[end:];text=text.replace('Terraria.GameContent.LegacyTextureRef','ModernTextureRef')
  text=text.replace('namespace MobileJoystick {','namespace MobileJoystick { internal sealed class ModernTextureRef {readonly Func<Texture2D> read;internal ModernTextureRef(Func<Texture2D> read){this.read=read;}public Texture2D Value=>read();}',1)
 if source.name=='NativeGameplayHooks.cs':
  for old,new in [('DrawInterface_Resources_Life','DrawLife'),('DrawInterface_Resources_Mana','DrawMana')]:
   text=text.replace('Terraria.On_Main.'+old,'Terraria.GameContent.UI.ResourceSets.On_ClassicPlayerResourcesDisplaySet.'+new)
  for operation in ['+=','-=']:
   marker='Terraria.GameContent.UI.ResourceSets.On_ClassicPlayerResourcesDisplaySet.DrawMana '+operation+' DrawSourceMana;'
   text=text.replace(marker,marker+'\n        Terraria.GameContent.UI.ResourceSets.On_FancyClassicPlayerResourcesDisplaySet.DrawLifeBar '+operation+' DrawModernFancyLife;\n        Terraria.GameContent.UI.ResourceSets.On_FancyClassicPlayerResourcesDisplaySet.DrawManaBar '+operation+' DrawModernFancyMana;')
 if source.name=='NativeHudLayout.cs':
  text=text.replace('Terraria.On_Main.orig_DrawInterface_Resources_Life original','Terraria.GameContent.UI.ResourceSets.On_ClassicPlayerResourcesDisplaySet.orig_DrawLife original,Terraria.GameContent.UI.ResourceSets.ClassicPlayerResourcesDisplaySet self').replace('Terraria.On_Main.orig_DrawInterface_Resources_Mana original','Terraria.GameContent.UI.ResourceSets.On_ClassicPlayerResourcesDisplaySet.orig_DrawMana original,Terraria.GameContent.UI.ResourceSets.ClassicPlayerResourcesDisplaySet self')
  text=text.replace('original()','original(self)').replace('int slot,int type,int x,int y','int slot,int x,int y').replace('original(text,slot,type,x,y)','original(text,slot,x,y)')
 if source.name=='MobileKeyboardBindings.cs':
  text=text.replace('using MonoMod.RuntimeDetour;','')
  start=text.index('\t[DllImport(');end=text.index('\tprivate static bool RouteBack()',start);text=text[:start]+text[end:]
  start=text.index('\tprivate static bool RouteBack()');end=text.index('\tprivate static int KeyGroup',start);text=text[:start]+text[end:]
  text=text.replace('backAsEscape = TakeAndroidBack() != 0 && Main.hasFocus && !RouteBack();','backAsEscape = false; // Native iOS supplies Escape.')
 text='using System.Linq;\n'+text
 text=text.replace('Main.SmartCursorWanted_Mouse','Main.SmartCursorWanted')
 text=text.replace('Main.ActiveNPCs','Main.npc.Where(npc=>npc.active)').replace('Main.ActiveProjectiles','Main.projectile.Where(projectile=>projectile.active)')
 text=text.replace('WorldGen.IsRope(', 'LegacyPlayer.IsRope(').replace('ItemID.Sets.GrassSeeds[item.type]','LegacyPlayer.IsGrassSeed(item.type)').replace('ItemID.AcornAxe','int.MinValue')
 text=text.replace('player.TrySwitchingLoadout(', 'LegacyPlayer.SwitchLoadout(player, ').replace('player.CurrentLoadoutIndex','0').replace('player.Loadouts.Length','1')
 text=text.replace('Terraria.GameContent.TownNPCProfiles.GetHeadIndexSafe(npc)','Historical143.Head(npc)')
 if source.name=='NativeInputCompatibility.cs':text=text.replace('Terraria.ModLoader.NPCLoader.CanChat(npc);','Terraria.ModLoader.NPCLoader.CanChat(npc,npc.townNPC||npc.type==105||npc.type==106||npc.type==123||npc.type==354||npc.type==376||npc.type==453||npc.type==579||npc.type==589);')
 else:text=text.replace('NPCLoader.CanChat(npc)','LegacyNpc.CanChat(npc)')
 if source.name=='MobileWorldInteraction.cs':
  start=text.index('\tinternal static void HoverOverNpcs(');end=text.index('\tinternal static Vector2 ToWorld',start)
  text=text[:start]+'// The 1.4.3 engine owns NPC hover.\n'+text[end:]
 text=re.sub(r'"(?:\\.|[^"\\])*"|\bPocketUIBridge\b',lambda m:m[0] if m[0].startswith(chr(34)) else 'PocketUIBridgeSystem',text)
 out=stage/source.name;out.write_text(text);sources.append(out)
(stage/'ModernEntry.cs').write_text((ROOT/'mods/PocketUIBridge/Modern/ModernEntry.cs').read_text())
sources.append(stage/'ModernEntry.cs')
keys=set()
for source in sources:
 keys.update(kind+'::'+method for kind,method in re.findall(r'((?:Terraria\.)[\w.]*On_\w+)\.(\w+)\s*[+-]=',source.read_text()))
(ROOT/'mods/PocketUIBridge/Modern/managed-hooks.txt').write_text('\n'.join(sorted(keys))+'\n')

(stage/'Historical143.cs').write_text('using Terraria; using Terraria.GameContent; internal static class Historical143 {internal static int Head(NPC npc) {ITownNPCProfile profile; if(TownNPCProfiles.Instance.GetProfile(npc,out profile))return profile.GetHeadTextureIndex(npc); var method=typeof(NPC).GetMethod("TypeToDefaultHeadIndex")??typeof(NPC).GetMethod("TypeToHeadIndex"); return method==null?0:(int)method.Invoke(null,new object[]{npc.type});}}')
sources.append(stage/'Historical143.cs')
refs=list((Path.home()/'.nuget/packages/microsoft.netcore.app.ref/8.0.30/ref/net8.0').glob('*.dll'))
for name in ['FNA','ReLogic','TerrariaHooks','Newtonsoft.Json','log4net']:
 choices=list((game/'Libraries').rglob(name+'.dll'));refs.append(game/(name+'.dll') if (game/(name+'.dll')).exists() else sorted(choices,key=lambda x:len(str(x)))[0])
refs.append(game/'tModLoader.dll')
sdkline=subprocess.check_output(['dotnet','--list-sdks'],text=True).strip().splitlines()[-1];v,base=sdkline.split(' ',1);csc=Path(base.strip('[]'))/v/'Roslyn/bincore/csc.dll'
subprocess.run(['dotnet',str(csc),'-nologo','-noconfig','-nostdlib+','-langversion:latest','-target:library','-deterministic+','-pathmap:'+str(stage)+'=/_/','-out:'+str(stage/'PocketUIBridge.dll'),*['-r:'+str(r) for r in refs],*map(str,sources)],check=True)

spec=importlib.util.spec_from_file_location('legacy_mods',ROOT/'scripts/legacy-mods/build.py');writer=importlib.util.module_from_spec(spec);spec.loader.exec_module(writer)
output=ROOT/'Assets/Bridge/143/PocketUIBridge.tmod';output.parent.mkdir(parents=True,exist_ok=True)
writer.write_mod(output,'PocketUIBridge','Pocket UI Bridge',(stage/'PocketUIBridge.dll').read_bytes(),side=1,loader_version=VERSION)
catalog=ROOT/'Assets/Bridge/packages.json';data=json.loads(catalog.read_text());data['packages']=[entry for entry in data['packages'] if VERSION not in entry['loaderVersions']]
data['packages'].append({'file':str(output.relative_to(ROOT/'Assets/Bridge')),'builtWith':VERSION,'loaderVersions':[VERSION],'sha256':hashlib.sha256(output.read_bytes()).hexdigest(),'portableSchema':1})
catalog.write_text(json.dumps(data,indent=2)+'\n')
print('Built',output,output.stat().st_size,'bytes')
