#!/usr/bin/env python3
"""Build the game-side UI bridge without changing the pinned game/runtime."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("legacy_mods", ROOT / "scripts/legacy-mods/build.py")
legacy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(legacy)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, default=ROOT / ".artifacts/debug-preview/staged/BundledGames/tModLoader-1.3")
    parser.add_argument("--output", type=Path, default=ROOT / "Assets/Bridge/PocketUIBridge.tmod")
    args = parser.parse_args()
    manifest = json.loads((ROOT / "scripts/legacy-baseline.json").read_text())
    game = args.game / "tModLoader.Legacy.exe"
    if hashlib.sha256(game.read_bytes()).hexdigest() not in manifest["allowed_game_sha256"]:
        parser.error("Expected the pinned 1.3 preview game (compile reference only).")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as temporary:
        dll = Path(temporary) / "PocketUIBridge.dll"
        # Compile original modern C# geometry against the pinned legacy API.
        # Only BCL/API spelling changes are applied to temporary compile inputs;
        # the checked-in upstream files stay byte-for-byte original.
        import re
        sdk_line = subprocess.check_output(["dotnet", "--list-sdks"], text=True).strip().splitlines()[-1]
        sdk_version, sdk_parent = sdk_line.split(" ", 1)
        csc = Path(sdk_parent.strip("[]")) / sdk_version / "Roslyn/bincore/csc.dll"
        mono = Path(subprocess.check_output(["pkg-config", "--variable=libdir", "mono-2"], text=True).strip()) / "mono/4.5"
        sources = sorted((ROOT / "mods/PocketUIBridge").glob("*.cs"))
        for source in sorted((ROOT / "mods/PocketUIBridge/Upstream").glob("*.cs")):
            text = source.read_text().replace("Terraria.Main.InGuideCraftMenu", "MobileJoystick.LegacyInventoryMain.InGuideCraftMenu")
            text = text.replace("Enum.GetNames<MobileInterfaceRegion>()", "Enum.GetNames(typeof(MobileInterfaceRegion))")
            text = text.replace("PlayerInput.RealScreenWidth", "Main.screenWidth").replace("PlayerInput.RealScreenHeight", "Main.screenHeight")
            text = text.replace("Main.MapScale", "Main.mapMinimapScale").replace("double.IsFinite(", "LegacyNumbers.IsFinite(")
            text = re.sub(r"(\b\w+)\[(\d+)\.\.\]", r"\1.Substring(\2)", text)
            text = text.replace("key[MobileKeyboardBindings.LauncherPrefix.Length..]", "key.Substring(MobileKeyboardBindings.LauncherPrefix.Length)")
            text = text.replace("float.IsFinite(", "LegacyNumbers.IsFinite(")
            text = text.replace("IsAir: false", "type: > 0").replace("Main.instance.LoadItem(", "LegacyAssets.LoadItem(")
            text = text.replace("player.QuickGrapple_GetItemToUse()", "LegacyAssets.GetGrapple(player)")
            text = text.replace("new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }", "new JsonLoadSettings()")
            text = text.replace("JObject.Load(text, new JsonLoadSettings())", "LegacyJson.LoadStrict(text)")
            text = text.replace("relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)", "relative.Split(new[]{Path.DirectorySeparatorChar}, StringSplitOptions.RemoveEmptyEntries)")
            text = text.replace("Main.RunOnMainThread(", "LegacyAssets.RunOnMainThread(").replace("Program.IsMainThread", "LegacyAssets.IsMainThread")


            text = text.replace("Enum.GetValues<Keys>()", "System.Enum.GetValues(typeof(Keys)).Cast<Keys>()")
            text = text.replace("Terraria.GameInput.Main.", "Terraria.Main.")
            text = text.replace("On_Main.", "On.Terraria.Main.").replace("On_Player.", "On.Terraria.Player.")
            text = text.replace("key.Contains('/')", "key.IndexOf('/') >= 0").replace("key.Split('/', 2)", "key.Split(new[]{'/'}, 2)")
            text = text.replace("Environment.TickCount64", "LegacyClock.Milliseconds").replace("Stopwatch.GetElapsedTime(", "LegacyClock.GetElapsedTime(")
            text = text.replace("Main.LocalPlayer.QuickGrapple_GetItemToUse()", "LegacyAssets.GetGrapple(Main.LocalPlayer)")
            text = text.replace("Main.SmartCursorWanted_Mouse", "Main.SmartCursorEnabled")
            text = text.replace("WorldGen.IsRope(", "LegacyPlayer.IsRope(").replace("player.ItemTimeIsZero", "(player.itemTime == 0)")
            text = text.replace("!Main.CreativeMenu.Enabled", "true /* Journey menu is absent in 1.3 */").replace("!Main.LocalPlayer.creativeInterface", "true").replace("!Main.LocalPlayer.tileEntityAnchor.InUse", "true")
            text = text.replace("player.TryOpeningFullscreenMap()", "LegacyPlayer.OpenMap(player)")
            text = text.replace("player.TrySwitchingLoadout(", "LegacyPlayer.SwitchLoadout(player, ").replace("player.CurrentLoadoutIndex", "0 /* no loadouts in 1.3 */").replace("player.Loadouts.Length", "1")
            text = text.replace("LockOnHelper.ForceUsability", "LegacyLockOn.ForceUsability")
            text = text.replace("ItemID.Sets.GrassSeeds[item.type]", "LegacyPlayer.IsGrassSeed(item.type)").replace("ItemID.AcornAxe", "int.MinValue /* item is absent in 1.3 */")
            text = text.replace("SoundEngine.PlaySound(", "Main.PlaySound(")
            text = text.replace(".HasTile", ".active()").replace(".TileType", ".type")
            text = text.replace("Main.HasSmartInteractTarget", "(Main.SmartInteractShowingGenuine || Main.SmartInteractShowingFake)")
            text = text.replace("player.cursorItemIconEnabled", "player.showItemIcon").replace("player.cursorItemIconID", "player.showItemIcon2")
            text = text.replace("using ReLogic.Content;", "").replace(", AssetRequestMode.ImmediateLoad", "")
            text = "using System.Linq;\n" + text
            text = text.replace("Main.ActiveNPCs", "Main.npc.Where(npc => npc.active)").replace("Main.ActiveProjectiles", "Main.projectile.Where(projectile => projectile.active)")
            text = text.replace("NPCLoader.CanChat(npc)", "LegacyNpc.CanChat(npc)").replace("NPCLoader.ModifyHoverBoundingBox(", "LegacyNpc.ModifyHoverBoundingBox(")
            text = text.replace("player.IsProjectileInteractibleAndInInteractionRange(projectile, ref center)", "false /* projectile interaction API is absent in 1.3 */")
            if source.name == "MobileWorldInteraction.cs":
                begin = text.index('\tinternal static void HoverOverNpcs(')
                end = text.index('\tinternal static Vector2 ToWorld', begin)
                text = text[:begin] + '// Legacy engine owns NPC hover; its 1.4 On slot is absent.\n' + text[end:]
            if source.name == "MobileKeyboardBindings.cs":
                text = text.replace("using MonoMod.RuntimeDetour;", "")
                begin = text.index('\t[DllImport(')
                end = text.index('\tprivate static bool RouteBack()', begin)
                text = text[:begin] + text[end:]
                begin = text.index('\tprivate static bool RouteBack()')
                end = text.index('\tprivate static int KeyGroup', begin)
                text = text[:begin] + text[end:]
                text = text.replace("backAsEscape = TakeAndroidBack() != 0 && Main.hasFocus && !RouteBack();", "backAsEscape = false; // iOS Escape is supplied by the native connector.")
                text = text.replace("char.IsAsciiDigit(name[1])", "name[1] >= '0' && name[1] <= '9'")
            adapted = Path(temporary) / source.name
            adapted.write_text(text)
            sources.append(adapted)
        subprocess.run(["dotnet", str(csc), "-nologo", "-noconfig", "-nostdlib+", "-langversion:latest", "-target:library", "-out:" + str(dll),
                        *["-r:" + str(mono / name) for name in ("mscorlib.dll", "System.dll", "System.Core.dll")],
                        *["-r:" + str(args.game / name) for name in ("tModLoader.Legacy.exe", "FNA.dll", "ReLogic.dll", "Newtonsoft.Json.dll", "TerrariaHooks.dll", "log4net.dll")],
                        *map(str, sources)], check=True)
        legacy.write_mod(args.output, "PocketUIBridge", "Pocket UI Bridge", dll.read_bytes(), side=1)
    if args.output.resolve() == (ROOT / "Assets/Bridge/PocketUIBridge.tmod").resolve():
        catalog = ROOT / "Assets/Bridge/packages.json"
        data = json.loads(catalog.read_text())
        entry = next(p for p in data["packages"] if p["file"] == "PocketUIBridge.tmod")
        entry["sha256"] = hashlib.sha256(args.output.read_bytes()).hexdigest()
        catalog.write_text(json.dumps(data, indent=2) + "\n")
    print(f"Built {args.output} ({args.output.stat().st_size:,} bytes)")

if __name__ == "__main__":
    main()
