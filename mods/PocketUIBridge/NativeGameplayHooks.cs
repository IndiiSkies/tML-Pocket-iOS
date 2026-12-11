using Microsoft.Xna.Framework.Graphics;
using Terraria;

public sealed partial class PocketUIBridge
{
    bool nativeHookSubscribed;
    void SubscribeNativeUi()
    {
        if (nativeHookSubscribed) return;
        // This is one of the pinned managed On slots. No IL manipulation or
        // native detour is introduced; unload restores the original subscriber.
        On.Terraria.Main.DrawInterface_Resources_Life += DrawSourceLife;
        On.Terraria.Main.DrawInterface_Resources_Mana += DrawSourceMana;
        On.Terraria.Main.DrawInterface_Resources_Buffs += DrawSourceBuffs;
        On.Terraria.Main.DrawBuffIcon += DrawSourceBuffIcon;
        On.Terraria.GameInput.LockOnHelper.Update += UpdateSourceTargetLock;
        On.Terraria.GameInput.LockOnHelper.Toggle += ToggleSourceTargetLock;
        On.Terraria.IngameOptions.Open += SourceOptionsOpened;
        On.Terraria.IngameOptions.Draw += DrawNativeOptions;
        On.Terraria.UI.IngameFancyUI.Close += CloseNativeFancy;
        On.Terraria.Main.DrawMenu += DrawNativeSelectionMenu;
        On.Terraria.UI.UserInterface.Draw += DrawNativeSelectionState;
        On.Terraria.UI.UserInterface.Update += UpdateNativeSelectionState;
        On.Terraria.Main.Draw+=SourceAfterDraw;
        On.Terraria.Main.DrawCursor+=SourceDrawCursor;
        On.Terraria.Main.DrawThickCursor+=SourceDrawCursorBorder;
        On.Terraria.Main.DoUpdate_HandleInput+=SourceKeyboardInput;
        On.Terraria.Player.QuickGrapple+=SourceGrappleInput;
        On.Terraria.Player.LookForTileInteractions+=SourceInteractionInput;
        nativeHookSubscribed = true;
    }
    void UnsubscribeNativeUi()
    {
        if (nativeHookSubscribed) {
            On.Terraria.Main.DrawInterface_Resources_Life -= DrawSourceLife;
            On.Terraria.Main.DrawInterface_Resources_Mana -= DrawSourceMana;
            On.Terraria.Main.DrawInterface_Resources_Buffs -= DrawSourceBuffs;
            On.Terraria.Main.DrawBuffIcon -= DrawSourceBuffIcon;
            On.Terraria.GameInput.LockOnHelper.Update -= UpdateSourceTargetLock;
            On.Terraria.GameInput.LockOnHelper.Toggle -= ToggleSourceTargetLock;
            On.Terraria.Main.Draw-=SourceAfterDraw;
            On.Terraria.Main.DrawCursor-=SourceDrawCursor;
            On.Terraria.Main.DrawThickCursor-=SourceDrawCursorBorder;
            On.Terraria.Main.DoUpdate_HandleInput-=SourceKeyboardInput;
            On.Terraria.Player.QuickGrapple-=SourceGrappleInput;
            On.Terraria.Player.LookForTileInteractions-=SourceInteractionInput;
            On.Terraria.IngameOptions.Open -= SourceOptionsOpened;
            On.Terraria.IngameOptions.Draw -= DrawNativeOptions;
            On.Terraria.UI.IngameFancyUI.Close -= CloseNativeFancy;
            On.Terraria.Main.DrawMenu -= DrawNativeSelectionMenu;
            On.Terraria.UI.UserInterface.Draw -= DrawNativeSelectionState;
            On.Terraria.UI.UserInterface.Update -= UpdateNativeSelectionState;
        }
        nativeHookSubscribed = false;
        nativeUiOwned = false;
        DisposeNativePortraits();
        DisposeEditorPreview();
    }
    bool OwnsSelectionUi { get { return enabled && IsNativeSelection && !selectionFallback && (System.Diagnostics.Stopwatch.GetTimestamp()<selectionHandoffUntil || nativeUiOwned && System.Diagnostics.Stopwatch.GetTimestamp()<nativeUiExpires); } }
    void DrawNativeSelectionMenu(On.Terraria.Main.orig_DrawMenu original, Main main, Microsoft.Xna.Framework.GameTime time)
    {
        var previousSelection=selectionGeneration;PrepareNativeSelection();
        if(previousSelection!=selectionGeneration)PollNativeUi();
        original(main,time);DrawNativePortraits();
    }
    void DrawNativeSelectionState(On.Terraria.UI.UserInterface.orig_Draw original, Terraria.UI.UserInterface self, SpriteBatch batch, Microsoft.Xna.Framework.GameTime time)
    {
        if(self!=Main.MenuUI || !OwnsSelectionUi)original(self,batch,time);
    }
    void UpdateNativeSelectionState(On.Terraria.UI.UserInterface.orig_Update original, Terraria.UI.UserInterface self, Microsoft.Xna.Framework.GameTime time)
    {
        if(self!=Main.MenuUI || !OwnsSelectionUi)original(self,time);
        else if(self.CurrentState!=null)self.CurrentState.Update(time);
    }
    void CloseNativeFancy(On.Terraria.UI.IngameFancyUI.orig_Close original)
    {
        original();RestoreNativeAfterFancy();
    }
    void DrawNativeOptions(On.Terraria.IngameOptions.orig_Draw original, Main main, SpriteBatch batch)
    {
        if (!enabled || !nativeUiOwned || System.Diagnostics.Stopwatch.GetTimestamp() >= nativeUiExpires || Main.gameMenu) original(main, batch);
        if(enabled&&nativeUiOwned&&System.Diagnostics.Stopwatch.GetTimestamp()<nativeUiExpires&&!Main.gameMenu){Main.LocalPlayer.mouseInterface=true;Main.LocalPlayer.controlUseItem=Main.LocalPlayer.controlUseTile=false;}
        DrawEditorPreview();
        DrawSourceInterfacePreview();
    }
}
