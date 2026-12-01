using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoMod.RuntimeDetour;
using Terraria;
using Terraria.UI;

namespace MobileJoystick;

// Native bag slots (including modded equipment) have their own UI-space layout.
internal sealed class MobileNativeInventorySlots : MobileSystem
{
    private delegate void DrawSlot(SpriteBatch batch, Item[] items, int context, int index, Vector2 point, Color light);
    private static readonly List<Rectangle> slots = new();
    private static bool recording;
    private Hook slotHook;

    public override void Load()
    {
        // DISABLED: Do not record native inventory slots for touch.
        // if (Main.dedServ) return;
        // var draw = typeof(ItemSlot).GetMethod(nameof(ItemSlot.Draw), new[] { typeof(SpriteBatch), typeof(Item[]), typeof(int), typeof(int), typeof(Vector2), typeof(Color) });
        // slotHook = new Hook(draw, (Action<DrawSlot, SpriteBatch, Item[], int, int, Vector2, Color>)RecordSlot);
        // On_Main.DrawInventory += RecordInventory;
    }

    public override void Unload()
    {
        if (!Main.dedServ) On_Main.DrawInventory -= RecordInventory;
        slotHook?.Dispose();
        slots.Clear();
        recording = false;
    }

    private static void RecordInventory(On_Main.orig_DrawInventory orig, Main main)
    {
        slots.Clear();
        recording = MobileJoystickInput.InventoryGameplayControls && !MobileInventorySystem.Active;
        try { orig(main); }
        finally { recording = false; }
    }

    private static void RecordSlot(DrawSlot orig, SpriteBatch batch, Item[] items, int context, int index, Vector2 point, Color light)
    {
        if (recording) {
            float scale = Main.UIScale;
            int size = (int)Math.Ceiling(52f * Main.inventoryScale * scale);
            slots.Add(new Rectangle((int)Math.Floor(point.X * scale), (int)Math.Floor(point.Y * scale), size, size));
        }
        orig(batch, items, context, index, point, light);
    }

    internal static bool Contains(Vector2 point)
    {
        if (!Main.playerInventory || MobileInventorySystem.Active) return false;
        foreach (Rectangle slot in slots) if (slot.Contains(point.ToPoint())) return true;
        return false;
    }
}
