using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;

// Runs in the game's VM. Never reflect inventory into the launcher's VM.
public sealed class PocketUIBridge : Mod
{
    bool enabled, vanillaInventory;
    string root;
    int tick;
    long sequence;
    Vector4 hotbarBounds, insets;
    public override void Load()
    {
        if (Main.dedServ) return;
        root = Path.Combine(Main.SavePath, "PocketUIBridge");
        Directory.CreateDirectory(root);
        enabled = File.Exists(Path.Combine(root, "enabled"));
    }
    public override void PostUpdateInput()
    {
        if (Main.dedServ || root == null) return;
        if (!Main.playerInventory) vanillaInventory = false;
        // The file protocol works with both separate CoreCLR and Mono runtimes.
        if (++tick % 12 != 0) return;
        try
        {
            string insetPath = Path.Combine(root, "insets");
            if (File.Exists(insetPath) && new FileInfo(insetPath).Length <= 256)
            {
                string[] values = File.ReadAllText(insetPath).Split('|');
                float[] parsed = new float[4];
                bool valid = values.Length == 4;
                for (int i = 0; valid && i < 4; i++)
                    valid = float.TryParse(values[i], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed[i]) &&
                        !float.IsNaN(parsed[i]) && !float.IsInfinity(parsed[i]) && parsed[i] >= 0 && parsed[i] <= 0.3f;
                if (valid) insets = new Vector4(parsed[0], parsed[1], parsed[2], parsed[3]);
            }
            string path = Path.Combine(root, "command");
            if (File.Exists(path) && new FileInfo(path).Length <= 128)
            {
                string[] fields = File.ReadAllText(path).Split('|');
                long next;
                int slot;
                if (fields.Length == 4 && fields[0] == "1" && long.TryParse(fields[1], out next) && next > sequence)
                {
                    sequence = next;
                    if (!Main.gameMenu && Main.LocalPlayer != null)
                    {
                        if (fields[2] == "select" && int.TryParse(fields[3], out slot) && slot >= 0 && slot < 10)
                            Main.LocalPlayer.selectedItem = slot;
                        else if (fields[2] == "inventory" && (fields[3] == "0" || fields[3] == "1"))
                            Main.playerInventory = fields[3] == "1";
                    }
                }
            }
            string state = "1|" + (Main.gameMenu ? "menu" : "world") + "|" +
                (Main.playerInventory ? "1" : "0") + "|" + Main.LocalPlayer.selectedItem.ToString(CultureInfo.InvariantCulture) + "|" +
                hotbarBounds.X.ToString("R", CultureInfo.InvariantCulture) + "|" + hotbarBounds.Y.ToString("R", CultureInfo.InvariantCulture) + "|" +
                hotbarBounds.Z.ToString("R", CultureInfo.InvariantCulture) + "|" + hotbarBounds.W.ToString("R", CultureInfo.InvariantCulture);
            File.WriteAllText(Path.Combine(root, "state.tmp"), state);
            string destination = Path.Combine(root, "state");
            // Single game-thread writer; native readers tolerate an absent snapshot.
            if (File.Exists(destination)) File.Delete(destination);
            File.Move(Path.Combine(root, "state.tmp"), destination);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    bool CanDraw()
    {
        return enabled && !Main.gameMenu && !Main.ingameOptionsWindow && !Main.hideUI && Main.LocalPlayer != null && !Main.LocalPlayer.dead;
    }
    bool CustomInventory()
    {
        // Keep complete engine UI for containers, shops and NPC services.
        return CanDraw() && Main.playerInventory && !vanillaInventory &&
            Main.LocalPlayer.chest == -1 && Main.npcShop == 0 && Main.npcChatText == "" && !Main.ingameOptionsWindow;
    }
    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        if (!CanDraw()) return;
        int hotbar = layers.FindIndex(layer => layer.Name == "Vanilla: Hotbar");
        if (hotbar >= 0 && !Main.playerInventory)
            layers[hotbar] = new LegacyGameInterfaceLayer("PocketUIBridge: Hotbar", DrawHotbar, InterfaceScaleType.UI);
        int inventory = layers.FindIndex(layer => layer.Name == "Vanilla: Inventory");
        if (inventory >= 0 && CustomInventory())
            layers[inventory] = new LegacyGameInterfaceLayer("PocketUIBridge: Inventory", DrawInventory, InterfaceScaleType.UI);
    }
    void Slot(Item[] items, int index, int context, Vector2 point, float scale, bool select)
    {
        float old = Main.inventoryScale;
        Main.inventoryScale = scale;
        try
        {
            Rectangle bounds = new Rectangle((int)point.X, (int)point.Y, (int)(52 * scale), (int)(52 * scale));
            Vector2 mouse = new Vector2(Main.mouseX, Main.mouseY);
            if (bounds.Contains((int)mouse.X, (int)mouse.Y))
            {
                Main.LocalPlayer.mouseInterface = true;
                if (select)
                {
                    if (Main.mouseLeft && Main.mouseLeftRelease) Main.LocalPlayer.selectedItem = index;
                    ItemSlot.MouseHover(items, context, index);
                }
                else ItemSlot.Handle(items, context, index);
            }
            ItemSlot.Draw(Main.spriteBatch, items, context, index, point, Color.White);
            if (select && Main.LocalPlayer.selectedItem == index)
            {
                Color color = new Color(255, 220, 75);
                Main.spriteBatch.Draw(Main.magicPixel, new Rectangle(bounds.X, bounds.Y, bounds.Width, 2), color);
                Main.spriteBatch.Draw(Main.magicPixel, new Rectangle(bounds.X, bounds.Bottom - 2, bounds.Width, 2), color);
                Main.spriteBatch.Draw(Main.magicPixel, new Rectangle(bounds.X, bounds.Y, 2, bounds.Height), color);
                Main.spriteBatch.Draw(Main.magicPixel, new Rectangle(bounds.Right - 2, bounds.Y, 2, bounds.Height), color);
            }
        }
        finally { Main.inventoryScale = old; }
    }
    bool DrawHotbar()
    {
        if (!CanDraw() || Main.playerInventory) return true;
        float scale = Math.Min(0.85f, (Main.screenHeight * (1 - insets.Y - insets.W) - 100) / 280f);
        Vector2 origin = new Vector2(82 + insets.X * Main.screenWidth, 42 + insets.Y * Main.screenHeight);
        hotbarBounds = new Vector4(origin.X / Main.screenWidth, origin.Y / Main.screenHeight,
            112 * scale / Main.screenWidth, 280 * scale / Main.screenHeight);
        for (int i = 0; i < 10; i++)
            Slot(Main.LocalPlayer.inventory, i, ItemSlot.Context.HotbarItem,
                origin + new Vector2((i % 2) * 56 * scale, (i / 2) * 56 * scale), scale, true);
        return true;
    }
    bool DrawInventory()
    {
        if (!CustomInventory()) return true;
        float width = Main.screenWidth * (1 - insets.X - insets.Z);
        float height = Main.screenHeight * (1 - insets.Y - insets.W);
        float scale = Math.Min(0.85f, Math.Min((width - 104) / 720f, (height - 125) / 300f));
        Vector2 origin = new Vector2(82 + insets.X * Main.screenWidth, 44 + insets.Y * Main.screenHeight);
        Player player = Main.LocalPlayer;
        for (int i = 0; i < 50; i++)
            Slot(player.inventory, i, ItemSlot.Context.InventoryItem, origin + new Vector2(i % 10, i / 10) * (56 * scale), scale, false);
        for (int i = 0; i < 4; i++)
        {
            Slot(player.inventory, 50 + i, ItemSlot.Context.InventoryCoin, origin + new Vector2(10, i) * (56 * scale), scale, false);
            Slot(player.inventory, 54 + i, ItemSlot.Context.InventoryAmmo, origin + new Vector2(11, i) * (56 * scale), scale, false);
        }
        // Equipment, crafting and mod-specific inventory panels remain available in vanilla.
        Vector2 label = origin + new Vector2(0, 12 + 5 * 56 * scale);
        Utils.DrawBorderString(Main.spriteBatch, "Custom equipment / crafting [not implemented]", label, Color.White, 0.7f);
        label.Y += 24;
        Utils.DrawBorderString(Main.spriteBatch, "Open vanilla inventory >", label, Color.Yellow, 0.7f);
        Vector2 mouse = new Vector2(Main.mouseX, Main.mouseY);
        if (new Rectangle((int)origin.X, (int)label.Y, (int)Math.Min(width - 40, 470), 32).Contains((int)mouse.X, (int)mouse.Y))
        {
            player.mouseInterface = true;
            if (Main.mouseLeft && Main.mouseLeftRelease) { vanillaInventory = true; Main.mouseLeftRelease = false; }
        }
        return true;
    }
}
