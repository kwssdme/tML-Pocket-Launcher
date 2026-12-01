using System;
using Microsoft.Xna.Framework;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Terraria;
using Terraria.GameInput;

namespace MobileJoystick;

public class MobileTitleSystem : MobileSystem
{
	private delegate void PositionEntry(int slot, Vector2 size, int centerX, int top, int spacing, int[] xOffsets, int[] yOffsets, float[] scales);
	private bool titleFrame;
	private bool titleEditable;
	public override void PostUpdateInput() => MobileTitleEditor.Update();

	public override void Load()
	{
		// DISABLED: Do not replace the game's title screen UI.
		// if (Main.dedServ) return;
		// IL_Main.DrawMenu += PatchTitle;
		// On_Main.DrawMenu += DrawMenu;
	}

	public override void Unload()
	{
		// DISABLED: Do not replace the game's title screen UI.
		// if (Main.dedServ) return;
		MobileTitleEditor.Unload();
		// IL_Main.DrawMenu -= PatchTitle;
		// On_Main.DrawMenu -= DrawMenu;
	}

	private void PatchTitle(ILContext il)
	{
		var cursor = new ILCursor(il);
		if (!cursor.TryGotoNext(MoveType.Before, i => i.Operand is MethodReference method
			&& method.DeclaringType.FullName == "Terraria.ModLoader.UI.Interface" && method.Name == "AddMenuButtons")
			|| cursor.Prev?.Operand is not VariableDefinition count || count.VariableType.FullName != "System.Int32"
			|| !cursor.TryGotoNext(MoveType.After, i => i.MatchLdcI4(-1), i => i.MatchStfld<Main>("selectedMenu"))) {
			MobileControlsSession.Logger.Warn("Mobile title settings hook unavailable.");
			return;
		}

		cursor.Emit(OpCodes.Ldloc, count);
		cursor.EmitDelegate<Func<int, int>>(value => {
			if (!titleFrame || Main.menuMode != 0) return value;
			if (MobileTitleSettingsSystem.Active) return 0;
			titleEditable = value == MobileTitleLayout.Regions.Length && MobileJoystickConfig.Instance?.EnableMobileControls == true
				&& !PlayerInput.UsingGamepadUI;
			return value;
		});
		cursor.Emit(OpCodes.Stloc, count);

		// The game uses the same offsets and scales for text, hit testing and gamepad navigation.
		// Identify them from its menu position calculation, independently of local numbering.
		var geometry = new ILCursor(cursor);
		int centerX = -1, top = -1, spacing = -1, xs = -1, ys = -1, scales = -1, slot = -1, size = -1;
		if (!geometry.TryGotoNext(MoveType.After,
			i => i.Operand is FieldReference f && f.Name == "MenuItemPositions",
			i => i.MatchLdloc(out centerX), i => i.MatchLdloc(out xs), i => i.MatchLdloc(out slot), i => i.MatchLdelemI4(),
			i => i.MatchAdd(), i => i.MatchConvR4(), i => i.MatchLdloc(out top), i => i.MatchLdloc(out spacing),
			i => i.MatchLdloc(slot), i => i.MatchMul(), i => i.MatchAdd(), i => i.MatchConvR4(),
			i => i.MatchLdloc(out size), i => i.MatchLdfld<Vector2>("Y"), i => i.MatchLdloc(out scales),
			i => i.MatchLdloc(slot), i => i.MatchLdelemR4(), i => i.MatchMul(), i => i.MatchAdd(), i => i.MatchLdloc(out ys))
			|| !geometry.TryGotoPrev(MoveType.After,
				i => i.Operand is MethodReference method && method.Name == "MeasureString", i => i.MatchStloc(size))) {
			MobileControlsSession.Logger.Warn("Native title geometry unavailable; title editing disabled.");
			return;
		}
		foreach (int local in new[] { slot, size, centerX, top, spacing, xs, ys, scales })
			geometry.Emit(OpCodes.Ldloc, il.Body.Variables[local]);
		geometry.EmitDelegate<PositionEntry>(ApplyEntryLayout);
		geometryAvailable = true;
	}

	private bool geometryAvailable;

	private void ApplyEntryLayout(int slot, Vector2 size, int centerX, int top, int spacing, int[] xOffsets, int[] yOffsets, float[] scales)
	{
		if (!titleEditable || slot < 0 || slot >= MobileTitleLayout.Regions.Length) return;
		var region = MobileTitleLayout.Regions[slot];
		var profile = MobileTitleEditor.Draft ?? MobileJoystickConfig.Instance?.InterfaceLayout;
		bool customized = profile?.Has(region) == true;
		if (!MobileTitleEditor.Active && !customized) return;
		int width = Math.Max(1, (int)MathF.Round(size.X * scales[slot]));
		int height = Math.Max(1, (int)MathF.Round(50 * scales[slot])); // Native menu hit height.
		var defaults = new Rectangle(centerX + xOffsets[slot] - width / 2, top + spacing * slot + yOffsets[slot], width, height);
		MobileTitleLayout.RecordBounds(slot, defaults, Main.screenWidth, Main.screenHeight);
		if (!customized) return;
		var bounds = MobileTitleLayout.Bounds(region, Main.screenWidth, Main.screenHeight, profile);
		xOffsets[slot] += bounds.Center.X - defaults.Center.X;
		yOffsets[slot] += bounds.Top - defaults.Top;
		scales[slot] *= bounds.Width / (float)defaults.Width;
	}

	private void DrawMenu(On_Main.orig_DrawMenu orig, Main main, GameTime time)
	{
		MobileTitleEditor.BeginFrame();
		titleEditable = false;
		titleFrame = Main.gameMenu && Main.menuMode == 0;
		bool fromTitle = titleFrame && !MobileTitleSettingsSystem.Active;
		if (fromTitle && MobileTitleEditor.Active) {
			bool pressed = Main.mouseLeft;
			Main.mouseLeft = false;
			try { orig(main, time); }
			finally { Main.mouseLeft = pressed; }
		} else orig(main, time);
		if (UiTextureAssets.Available && fromTitle && Main.gameMenu && Main.menuMode == 11
			&& MobileJoystickConfig.Instance?.EnableMobileControls == true && !PlayerInput.UsingGamepadUI)
			MobileTitleSettingsSystem.Open();
		if (MobileTitleSettingsSystem.Active) {
			MobileTitleSettingsSystem.DrawOverlay();
			if (MobileTitleSettingsSystem.Active) MobileTitleEditor.AfterScreen(MobileInterfaceRegion.SettingsMenu);
		} else if (geometryAvailable && titleEditable && Main.gameMenu && Main.menuMode == 0) {
			MobileTitleEditor.AfterScreen(MobileInterfaceRegion.TitleSinglePlayer);
		}
	}
}
