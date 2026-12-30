namespace RotatingArtLauncher;

internal sealed record PocketActionChoice(string Id, string Label, string Binding, string Artwork, bool Supported = true, string Detail = "");
internal sealed record PocketEditorPayload(List<ControlPlacement> Controls, List<ControlPlacement> Simple, List<ControlPlacement> Advanced, PocketActionChoice[] Actions,
    List<List<ControlPlacement>> Presets, int ActivePreset);
internal sealed record PocketEditorDocument(List<List<ControlPlacement>> Presets, int ActivePreset);

// The action browser only enables inputs already supplied by this launcher.
internal static class PocketControlActions
{
    public static readonly PocketActionChoice[] All =
    [
        new("Jump", "Jump", "Space", "Jump"), new("Use", "Use item", "Mouse Left", "Use"),
        new("Interact", "Right click", "Mouse Right", "Interact"), new("Grapple", "Grapple", "E", "custom:grapple"),
        new("Heal", "Quick heal", "H", "Heal"), new("Mana", "Quick mana", "J", "custom:mana"),
        new("Buff", "Quick buff", "B", "custom:buff"), new("Mount", "Quick mount", "R", "custom:mount"),
        new("SmartCursor", "Smart cursor", "Left Ctrl", "custom:smart-cursor"),
        new("AutoSelect", "Auto select", "Left Shift", "custom:auto-select"),
        new("Inventory", "Inventory", "Escape", "Inventory"), new("Map", "Map", "M", "Map"),
        new("Minimap", "Map style", "Tab", "custom:minimap"), new("Chat", "Chat", "Return", "custom:chat"),
        new("ZoomIn", "Zoom in", "=", "custom:zoom-in"), new("ZoomOut", "Zoom out", "-", "custom:zoom-out"),
        new("AimMode", "Aim mode", "", "Aim mode"), new("Pause", "Menu", "", "Pause"),
        new("ShowKeyboard", "Show keyboard", "", "custom:keyboard"), new("EditControls", "Control panel", "", "custom:editor"),
        new("Unbound", "Unbound", "", "custom:unbound"),
        new("SmartInteract", "Smart interact", "", "Interact", false, "Separate smart-interact game action"),
        new("TargetLock", "Lock", "", "custom:unbound", false, "Target-lock game hook"),
        new("SwapUseInteract", "Swap use/interact", "", "custom:unbound", false, "Use-profile game hook"),
        new("CycleUseProfile", "Cycle use profile", "", "custom:unbound", false, "Use-profile game hook"),
        new("QuickPotions", "Quick potions wheel", "", "custom:quick-potions"),
        new("Loadout1", "Loadout 1", "", "Inventory", false, "Not available in Terraria 1.3"),
        new("Loadout2", "Loadout 2", "", "Inventory", false, "Not available in Terraria 1.3"),
        new("Loadout3", "Loadout 3", "", "Inventory", false, "Not available in Terraria 1.3"),
        new("SwitchLoadout", "Switch loadout", "", "Inventory", false, "Not available in Terraria 1.3"),
        new("Performance", "Performance display", "", "custom:unbound", false, "Native performance HUD")
    ];
    public static string Artwork(ControlPlacement placement) => All.FirstOrDefault(x => x.Id == placement.Action)?.Artwork ?? placement.Id;
}
